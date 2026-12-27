using System;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading;
using System.IO;

namespace PadWatch {
public partial class MonitorForm{
    [StructLayout(LayoutKind.Explicit,Size=136)]
    struct Joy {
        [FieldOffset(0)]public uint size;
        [FieldOffset(4)]public ushort type;
        [FieldOffset(8)]public ushort vid;
        [FieldOffset(10)]public ushort pid;
        [FieldOffset(12)]public ushort axes;
        [FieldOffset(14)]public ushort buttons;
        [FieldOffset(18)]public ushort hats;
        [FieldOffset(28)]public uint mask;
        [FieldOffset(32)]public uint amask;
        [FieldOffset(40)]public IntPtr name;
    }
    [DllImport("SDL3.dll")]static extern int SDL_AttachVirtualJoystick(ref Joy j);
    [DllImport("SDL3.dll")]static extern byte SDL_DetachVirtualJoystick(int id);
    [DllImport("SDL3.dll")]static extern byte SDL_SetJoystickVirtualButton(IntPtr h,int key,byte value);
    [DllImport("SDL3.dll")]static extern byte SDL_SetJoystickVirtualAxis(IntPtr h,int axis,short value);
    [DllImport("SDL3.dll")]static extern byte SDL_SetJoystickVirtualHat(IntPtr h,int axis,byte value);
    static int Attach(string name,bool generic,ushort vid,ushort pid){
        Joy j=new Joy{size=136,type=(ushort)(generic?0:1),vid=vid,pid=pid,axes=6,buttons=22,hats=1,mask=0x3fffff,amask=63,name=Marshal.StringToHGlobalAnsi(name)};
        int id=SDL_AttachVirtualJoystick(ref j);
        Marshal.FreeHGlobal(j.name);
        if(id==0)throw new Exception(SDL.Str(SDL.SDL_GetError()));
        return id;
    }
    static void Assert(bool ok,string label){if(!ok)throw new Exception(label+" "+SDL.Str(SDL.SDL_GetError()));Console.WriteLine("PASS  "+label);}
    void Shot(string path){
        using(Bitmap b=new Bitmap(W,H)){using(Graphics g=Graphics.FromImage(b))Render(g,1);b.Save(path+".png",ImageFormat.Png);}
    }
    [STAThread]static void Main(){
        try{Application.EnableVisualStyles();using(var w=new MonitorForm(null)){w.CheckSuite();w.hub.Quit();}}
        catch(Exception e){Console.WriteLine(e);Environment.ExitCode=1;}
    }
    void CheckAllAxes(){
        int id=Attach("Full input test",false,0x1238,0x2233);
        ScanPads();SelectPad(devices.Single(d=>d.Id==id));Pad p;
        int[] expected={4096,8192,16384,32768,32,0,16,64,128,256,512,1,2,4,8};
        bool ok=true;
        for(int key=0;key<22;key++){
            SDL_SetJoystickVirtualButton(hub.joystick,key,1);hub.Pump();ok&=hub.Read(active,out p);
            ok &= key==5 || key>=15 ? hub.Extras==(1<<key) : p.Buttons==expected[key];
            SDL_SetJoystickVirtualButton(hub.joystick,key,0);hub.Pump();ok&=hub.Read(active,out p)&&p.Buttons==0&&hub.Extras==0;
        }
        Assert(ok,"22 individual keys, press and release");
        short[] values={-30000,-24576,16000,32767,0,32767};
        for(int k=0;k<6;k++)SDL_SetJoystickVirtualAxis(hub.joystick,k,values[k]);
        hub.Pump();hub.Read(active,out p);
        Assert(p.LX==-30000 && p.LY==24576 && p.RX==16000 && p.RY==-32767 && p.LT>=127 && p.LT<=128 && p.RT==255,"all six axes");
        SDL_DetachVirtualJoystick(id);hub.Pump();ScanPads();
    }
    void CheckSuite(){
        SetFocusState(true);ScanPads();Console.WriteLine("Initial devices: "+devices.Count+" "+hub.Error);
        Assert(hub.Enabled,"SDL initialization");if(active==null)Shot("wait");
        int id=Attach("Test Gamepad One",false,0x1234,0x1234);
        int id2=Attach("Test Gamepad Two",false,0x1235,0x1235);
        int id3=Attach("Unmapped joystick",true,0x1236,0x1236);
        ScanPads();Console.WriteLine(String.Join(" ; ",devices.Select(d=>d.Name+" "+d.Key+" "+d.Input)));
        Assert(devices.Count>=3,"three process-local virtual devices");
        SelectPad(devices.Single(d=>d.Id==id));
        Assert(hub.gamepad!=IntPtr.Zero,"gamepad open");
        IntPtr j=hub.joystick;
        SDL_SetJoystickVirtualButton(j,0,1);SDL_SetJoystickVirtualButton(j,10,1);SDL_SetJoystickVirtualButton(j,17,1);SDL_SetJoystickVirtualButton(j,14,1);
        SDL_SetJoystickVirtualAxis(j,0,17382);SDL_SetJoystickVirtualAxis(j,1,short.MinValue);SDL_SetJoystickVirtualAxis(j,4,32767);SDL_SetJoystickVirtualAxis(j,5,-32768);
        hub.Pump();Pad p;hasInput=hub.Read(active,out p);state=p;
        Console.WriteLine("state "+p.LX+" "+p.LY+" "+p.LT+" "+p.RT+" "+p.Buttons+" "+hub.Extras);
        Assert(hasInput && p.Down(4096)&&p.Down(512)&&p.Down(8)&&p.LX==17382&&p.LY==32767&&p.LT==255&&p.RT==0 && hub.Extras==(1<<17),"gamepad buttons, paddles, sticks and triggers");
        Receive(hub.Sample(active,true));Shot("testpad");picker=true;Shot("list");picker=false;
        Assert(!CanMap && !active.VendorPort,"no vendor commands for generic input");
        SelectPad(devices.Single(d=>d.Id==id2));hub.Pump();Assert(hub.Read(active,out p) && p.Buttons==0 && hub.Extras==0 && history.Count==0,"select second without leaking state");
        var battery=new Reading{Generic=true,OK=true,Link="蓝牙",Stamp=DateTime.Now};
        Hub.Power(battery,1,80,73);Receive(battery);
        Assert(battery.Percent==73 && battery.Power==0,"Windows Bluetooth property overrides coarse percentage");
        hasInput=true;Shot("batt");
        var absent=new Reading();Hub.Power(absent,2,100,-1);Assert(!absent.HasPower,"USB no-battery does not imply full");
        var charging=new Reading();Hub.Power(charging,3,42,-1);Assert(charging.Power==1 && charging.Percent==42,"charging state and percentage");
        Assert(Bus.IsBT("HID\\{00001124-0000-1000-8000-00805f9b34fb}")&&Bus.IsBT("BTHLEDEVICE\\test")&&!Bus.IsBT("USB\\VID_1234"),"classic BT and BLE identifiers");
        Assert(Bus.Label(new Controller{Vendor=0x045e,Product=0x02e0},1)=="蓝牙兼容模式","Vader native BT and Xbox identity kept generic");
        SelectPad(devices.Single(d=>d.Id==id));Assert(history.Count==1 && !history[0].HasPower,"separate history per device");
        SelectPad(devices.Single(d=>d.Id==id3));j=hub.joystick;
        SDL_SetJoystickVirtualButton(j,19,1);SDL_SetJoystickVirtualAxis(j,3,-11032);SDL_SetJoystickVirtualHat(j,0,3);hub.Pump();
        hasInput=hub.Read(active,out p);Receive(hub.Sample(active,hasInput));Shot("raw");
        Assert(!active.Standard && hasInput && (hub.Buttons&(1UL<<19))!=0 && hub.Hat==3 && hub.Axes[3]==-11032,"raw button #20, hat and axis");
        OpenEditor();Assert(localMap && !CanMap,"raw controller opens local editor");
        localPath=Path.Combine(OrbitSwap.Dir,Guid.NewGuid().ToString("N")+".tsv");
        try{
            padMap=new PadMap();
            SDL_SetJoystickVirtualButton(j,19,0);SDL_SetJoystickVirtualHat(j,0,0);LocalTick();
            SDL_SetJoystickVirtualButton(j,19,1);LocalTick();Assert(localSource==51,"raw source capture");
            LocalKey(new KeyEventArgs(Keys.Space));
            Assert(PadMap.Read(localPath).Slots[0][51]==288,"raw to keyboard recording");
        }finally{File.Delete(localPath);}
        LeaveEditor();
        SDL_DetachVirtualJoystick(id3);hub.Pump();ScanPads();Assert(devices.All(d=>d.Id!=id3) && active!=null,"hot unplug and device failover");
        SDL_DetachVirtualJoystick(id2);SDL_DetachVirtualJoystick(id);hub.Pump();ScanPads();Assert(devices.All(d=>!d.Virtual),"virtual device cleanup");
        Assert(saved.Values.Any(v=>v.drops>0 && !v.samples.Last().OK),"disconnect history retained");
        byte[] b=new byte[33];b[1]=90;b[2]=165;b[3]=1;b[4]=1;b[6]=130;b[7]=1;b[12]=0x14;b[16]=113;b[17]=84;
        var wire=new Reading();Assert(Device.Parse(b,wire)&&wire.Link=="USB 有线"&&wire.Power==1&&wire.Bars==4,"Vader USB example");
        b[7]=2;b[18]=4;b[19]=103;b[12]=4;var radio=new Reading();
        Assert(Device.Parse(b,radio)&&radio.Link=="2.4 GHz 接收器"&&radio.Power==0,"Vader receiver example");
        b[6]=128;Assert(!Device.Parse(b,new Reading()),"reject other model for mapping");
        SetFocusState(false);Assert(!hub.Enabled && hub.joystick==IntPtr.Zero,"background closes inputs");
        SetFocusState(true);ScanPads();Assert(hub.Enabled,"resume enumeration");
        int fresh=Attach("Reconnected test",false,0x1240,0x7777);
        ScanPads();SelectPad(devices.Single(d=>d.Id==fresh));
        Assert(!CanMap && active.Standard && hub.gamepad!=IntPtr.Zero,"new controller after foreground resume");
        OpenEditor();Assert(localMap && !CanMap,"standard controller opens local editor");
        localPath=Path.Combine(OrbitSwap.Dir,Guid.NewGuid().ToString("N")+".tsv");padMap=new PadMap();
        j=hub.joystick;
        try{
            LocalTick();SDL_SetJoystickVirtualButton(j,17,1);LocalTick();
            Assert(localSource==19,"paddle source capture");
            SDL_SetJoystickVirtualButton(j,17,0);LocalTick();SDL_SetJoystickVirtualButton(j,0,1);LocalTick();
            Assert(LocalRules[19]==0,"released then pressed target");
            TakeLocal(4);TakeLocal(288);Step(false,2);Assert(LocalRules.Count==0,"undo two local mappings");
            Step(true,2);Assert(PadMap.Read(localPath).Slots[0].Count==2,"redo two saved mappings");
            LocalClick(11);TakeLocal(1);TakeLocal(257);
            Assert(LocalRules.Count==1 && PadMap.Read(localPath).Slots[0].Count==2,"independent local slots");
            LocalClick(10);TakeLocal(5);TakeLocal(257);TakeLocal(2);TakeLocal(256+82);
            configLocked=true;TakeLocal(9);Assert(localSource==-1 && LocalRules.Count==4,"locked local input disabled");
            feedback="";configLocked=false;active.Name="Wireless Controller";aliases=new[]{"动作","竞速","射击",""};
            TakeLocal(0);Shot("local");localSource=-1;
            using(var output=new PadOutput()){
                output.Start(active,0,new System.Collections.Generic.Dictionary<int,int>{{0,288}});
                SetFocusState(false);output.Input.Pump();
                Pad routed;
                Assert(output.Input.Read(active,out routed) && routed.Down(4096),"selected SDL route survives dashboard pause");
                SetFocusState(true);LocalTick();
            }
        }finally{File.Delete(localPath);}
        LeaveEditor();
        SDL_DetachVirtualJoystick(fresh);hub.Pump();ScanPads();
        Controller usb=new Controller{Vendor=0x37d7,Product=0x2401,Name="飞智游戏手柄",VendorPort=true,Standard=true};
        SelectPad(usb);Receive(wire);Assert(CanMap,"recognized USB mapping interface with supported version");
        current.Firmware="7.2.0.0";Assert(!CanMap,"other firmware blocks writes");
        SelectPad(new Controller{Vendor=0x045e,Product=0x02e0,Name="Xbox Wireless Controller",Standard=true});
        Receive(radio);Assert(!CanMap,"Bluetooth device cannot inherit vendor mapping");
        CheckAllAxes();
    }
}
}
