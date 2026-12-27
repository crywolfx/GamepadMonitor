using System;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory | DllImportSearchPath.System32)]
namespace PadWatch {
internal class Controller {
    public int Id,Vendor,Product,Slot=-1;
    public bool Standard,VendorPort,Virtual;
    public string Name="",Path="",Transport="",Key="";
    public bool Vader {get{return Vendor==0x37d7 && Product==0x2401 && !Virtual;}}
    public string SerialFreeId {get{return Vendor==0 && Product==0?"":Vendor.ToString("X4")+":"+Product.ToString("X4");}}
    public string Input {get{return Id!=0?(Standard?"SDL 手柄":"原始输入"):Slot>=0?"XInput "+(Slot+1):"设备接口";}}
    public string Identity {get{return Key+"|"+Vendor+"|"+Product+"|"+Path;}}
}
public static partial class Device {
    [DllImport(X)]static extern uint XInputGetBatteryInformation(int slot,byte type,out ushort power);
    internal static List<Controller> XDevices(){
        var list=new List<Controller>();
        try{
            for(int i=0;i<4;i++){
                Pad p;if(!Poll(i,out p))continue;
                byte[] c=new byte[64];
                try{if(Caps(1,i,0,c)!=0)continue;}catch(EntryPointNotFoundException){}
                int vid=BitConverter.ToUInt16(c,20),pid=BitConverter.ToUInt16(c,22);
                var d=new Controller{Slot=i,Name="XInput 手柄 "+(i+1),Standard=true,Vendor=vid,Product=pid,Key="x"+i};
                if(d.Vader)d.Name="飞智游戏手柄";
                list.Add(d);
            }
        }catch(DllNotFoundException){}
        return list;
    }
    internal static bool HasPort(){try{return Find(new Reading())!=null;}catch{return false;}}
    internal static void XPower(int index,Reading r){
        ushort p;if(index<0 || XInputGetBatteryInformation(index,0,out p)!=0)return;
        int t=p&255,k=p>>8;
        if((t==2||t==3) && k<4){r.Level=k;r.Power=0;r.Source="XInput 电量档位";}
    }
}
internal static class Bus {
    const string CM="cfgmgr32.dll";
    [StructLayout(LayoutKind.Sequential)]struct Prop {public Guid id;public uint n;}
    [DllImport(CM,CharSet=CharSet.Unicode)]static extern int CM_Locate_DevNodeW(out uint node,string id,uint f);
    [DllImport(CM)]static extern int CM_Get_Parent(out uint parent,uint child,uint f);
    [DllImport(CM,CharSet=CharSet.Unicode)]static extern int CM_Get_Device_IDW(uint node,StringBuilder buf,int size,uint flags);
    [DllImport(CM,CharSet=CharSet.Unicode)]static extern int CM_Get_DevNode_PropertyW(uint node,ref Prop p,out uint type,[Out] byte[] data,ref uint size,uint f);
    static Prop battery=new Prop{id=new Guid("104ea319-6ee2-4701-bd47-8ddbf425bbe5"),n=2};
    internal static bool IsBT(string s){
        return s.StartsWith("BTH",StringComparison.OrdinalIgnoreCase)||s.IndexOf("00001124-0000-1000",StringComparison.OrdinalIgnoreCase)>=0 ||
            s.IndexOf("00001812-0000-1000",StringComparison.OrdinalIgnoreCase)>=0 || s.IndexOf("BLUETOOTH",StringComparison.OrdinalIgnoreCase)>=0;
    }
    internal static string Inspect(string path,out int percent){
        percent=-1;
        if(String.IsNullOrWhiteSpace(path))return "";
        bool bt=IsBT(path);
        string[] parts=path.Split('#');
        if(parts.Length>=3){
            string prefix=parts[0].Substring(parts[0].LastIndexOf('\\')+1);
            string id=prefix+"\\"+parts[1]+"\\"+parts[2];
            uint n;int level=-1;
            if(CM_Locate_DevNodeW(out n,id,0)==0){
                for(int i=0;i<10;i++){
                    var name=new StringBuilder(512);
                    if(CM_Get_Device_IDW(n,name,512,0)!=0)break;
                    string text=name.ToString();bt|=IsBT(text);
                    if(text.StartsWith("USB\\",StringComparison.OrdinalIgnoreCase))break;
                    if(text.StartsWith("BTH\\MS_",StringComparison.OrdinalIgnoreCase))break;
                    byte[] data=new byte[4];uint type,len=4;
                    if(level<0 && CM_Get_DevNode_PropertyW(n,ref battery,out type,data,ref len,0)==0 && type==3 && len==1 && data[0]<=100)level=data[0];
                    uint parent;if(CM_Get_Parent(out parent,n,0)!=0)break;n=parent;
                }
            }
            if(bt)percent=level;
        }
        return bt?"蓝牙":"";
    }
    internal static string Label(Controller c,int state){
        if(c.Virtual)return "虚拟设备";
        if(c.Transport!="")return c.Transport;
        if(c.Vendor==0x045e && (c.Product==0x02e0||c.Product==0x02fd||c.Product==0x0b13||c.Product==0x0b22))return "蓝牙兼容模式";
        return state==2?"无线":state==1?"有线 / USB 接口":"连接方式未上报";
    }
}
internal static class SDL {
    const string Lib="SDL3.dll";
    [DllImport(Lib)]internal static extern byte SDL_InitSubSystem(uint flags);
    [DllImport(Lib)]internal static extern void SDL_QuitSubSystem(uint f);
    [DllImport(Lib)]internal static extern byte SDL_SetHint(string name,string value);
    [DllImport(Lib)]internal static extern void SDL_UpdateJoysticks();
    [DllImport(Lib)]internal static extern void SDL_FlushEvents(uint first,uint last);
    [DllImport(Lib)]internal static extern IntPtr SDL_GetJoysticks(out int count);
    [DllImport(Lib)]internal static extern void SDL_free(IntPtr p);
    [DllImport(Lib)]internal static extern IntPtr SDL_GetJoystickNameForID(int id);
    [DllImport(Lib)]internal static extern IntPtr SDL_GetJoystickPathForID(int id);
    [DllImport(Lib)]internal static extern ushort SDL_GetJoystickVendorForID(int id);
    [DllImport(Lib)]internal static extern ushort SDL_GetJoystickProductForID(int id);
    [DllImport(Lib)]internal static extern int SDL_GetJoystickTypeForID(int id);
    [DllImport(Lib)]internal static extern byte SDL_IsGamepad(int id);
    [DllImport(Lib)]internal static extern byte SDL_IsJoystickVirtual(int id);
    [DllImport(Lib)]internal static extern IntPtr SDL_OpenGamepad(int id);
    [DllImport(Lib)]internal static extern IntPtr SDL_OpenJoystick(int id);
    [DllImport(Lib)]internal static extern IntPtr SDL_GetGamepadJoystick(IntPtr h);
    [DllImport(Lib)]internal static extern void SDL_CloseGamepad(IntPtr h);
    [DllImport(Lib)]internal static extern void SDL_CloseJoystick(IntPtr h);
    [DllImport(Lib)]internal static extern byte SDL_JoystickConnected(IntPtr h);
    [DllImport(Lib)]internal static extern short SDL_GetGamepadAxis(IntPtr h,int a);
    [DllImport(Lib)]internal static extern byte SDL_GetGamepadButton(IntPtr h,int a);
    [DllImport(Lib)]internal static extern int SDL_GetNumJoystickAxes(IntPtr h);
    [DllImport(Lib)]internal static extern int SDL_GetNumJoystickButtons(IntPtr h);
    [DllImport(Lib)]internal static extern int SDL_GetNumJoystickHats(IntPtr h);
    [DllImport(Lib)]internal static extern short SDL_GetJoystickAxis(IntPtr h,int a);
    [DllImport(Lib)]internal static extern byte SDL_GetJoystickButton(IntPtr h,int a);
    [DllImport(Lib)]internal static extern byte SDL_GetJoystickHat(IntPtr h,int a);
    [DllImport(Lib)]internal static extern int SDL_GetJoystickConnectionState(IntPtr h);
    [DllImport(Lib)]internal static extern int SDL_GetJoystickPowerInfo(IntPtr h,out int percent);
    [DllImport(Lib)]internal static extern int SDL_GetGamepadButtonLabel(IntPtr h,int button);
    [DllImport(Lib)]internal static extern IntPtr SDL_GetError();
    internal static string Str(IntPtr ptr){
        if(ptr==IntPtr.Zero)return "";int len=0;while(len<1024 && Marshal.ReadByte(ptr,len)!=0)len++;
        byte[] b=new byte[len];Marshal.Copy(ptr,b,0,len);return Encoding.UTF8.GetString(b).Replace("\r"," ").Replace("\n"," ").Trim();
    }
}
internal sealed class Hub {
    internal static bool Background;
    internal bool Enabled;
    internal string Error="";
    internal IntPtr joystick,gamepad;
    internal string[] Labels={"A","B","X","Y"};
    internal int Extras;
    internal ulong Buttons;
    internal int Hat,AxisCount,ButtonCount;
    internal short[] Axes=new short[12];
    readonly int[] masks={4096,8192,16384,32768,32,0,16,64,128,256,512,1,2,4,8};
    uint packet;
    Pad old;
    bool attempted;
    internal void Init(){
        if(attempted)return;
        attempted=true;
        try{
            if(!EmbeddedSDL.Ready()){Error="SDL3.dll 校验失败";return;}
            SDL.SDL_SetHint("SDL_JOYSTICK_HIDAPI_FLYDIGI","0");
            SDL.SDL_SetHint("SDL_JOYSTICK_ENHANCED_REPORTS","auto");
            SDL.SDL_SetHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS",Background?"1":"0");
            SDL.SDL_SetHint("SDL_JOYSTICK_ASYNC","0");
            Enabled=SDL.SDL_InitSubSystem(0x2000)!=0;
            if(!Enabled)Error=SDL.Str(SDL.SDL_GetError());
        }catch(Exception e){Error=e.GetType().Name;}
    }
    internal void Pump(){
        if(Enabled){SDL.SDL_UpdateJoysticks();SDL.SDL_FlushEvents(0,65535);}
    }
    internal List<Controller> Scan(){
        Init();Pump();
        var list=new List<Controller>();
        var x=Device.XDevices();
        if(Enabled){
            int count;IntPtr array=SDL.SDL_GetJoysticks(out count);
            if(array!=IntPtr.Zero)try{
                for(int i=0;i<count;i++){
                    int id=Marshal.ReadInt32(array,i*4);
                    bool standard=SDL.SDL_IsGamepad(id)!=0;
                    int type=SDL.SDL_GetJoystickTypeForID(id);
                    if(!standard && type!=0 && type!=1 && type!=8)continue;
                    var c=new Controller{Id=id,Key="s"+id,Name=SDL.Str(SDL.SDL_GetJoystickNameForID(id)),Path=SDL.Str(SDL.SDL_GetJoystickPathForID(id)),
                        Vendor=SDL.SDL_GetJoystickVendorForID(id),Product=SDL.SDL_GetJoystickProductForID(id),Standard=standard,Virtual=SDL.SDL_IsJoystickVirtual(id)!=0};
                    if(c.Name=="")c.Name="游戏控制器 "+(i+1);
                    if(c.Vader)c.Name="飞智游戏手柄";
                    int ignore;c.Transport=Bus.Inspect(c.Path,out ignore);
                    list.Add(c);
                }
            }finally{SDL.SDL_free(array);}
        }
        return Merge(list,x,Device.HasPort(),Enabled);
    }
    internal static List<Controller> Merge(List<Controller> list,List<Controller> x,bool vendor,bool sdlEnabled){
        // The Vader exposes non-gamepad HID collections beside its XInput interface.
        // These are configuration/marker endpoints; they must not count as controllers.
        list.RemoveAll(c=>c.Vader && !c.Standard && (c.Path.IndexOf("&MI_",StringComparison.OrdinalIgnoreCase)>=0 ||
            c.Path.IndexOf("&IG_",StringComparison.OrdinalIgnoreCase)<0 && x.Any(t=>t.Vader)));
        foreach(Controller c in x){
            var match=list.Where(a=>!a.Virtual && a.Vendor==c.Vendor && a.Product==c.Product).ToArray();
            if(match.Length==1 && x.Count(a=>a.Vendor==c.Vendor && a.Product==c.Product)==1)match[0].Slot=c.Slot;
            else if(match.Length==0 && (c.Vader || list.Count==0 || list.All(a=>a.Virtual) || !sdlEnabled || list.Count<x.Count))list.Add(c);
        }
        if(vendor && x.Count(a=>a.Vader)<=1 && list.Count(a=>a.Vader)==1)list.First(a=>a.Vader).VendorPort=true;
        if(vendor && !list.Any(a=>a.Vader))list.Add(new Controller{Name="飞智游戏手柄",Key="vader",Vendor=0x37d7,Product=0x2401,VendorPort=true,Standard=true});
        return list.OrderBy(a=>a.VendorPort && (a.Slot>=0||a.Id!=0)?0:a.Id!=0||a.Slot>=0?1:2).ToList();
    }
    internal void Open(Controller c){
        Close();
        if(c==null || c.Id==0 || !Enabled)return;
        if(c.Standard)gamepad=SDL.SDL_OpenGamepad(c.Id);
        joystick=gamepad!=IntPtr.Zero?SDL.SDL_GetGamepadJoystick(gamepad):SDL.SDL_OpenJoystick(c.Id);
        if(joystick==IntPtr.Zero)return;
        if(gamepad==IntPtr.Zero)c.Standard=false;
        AxisCount=Math.Min(Axes.Length,Math.Max(0,SDL.SDL_GetNumJoystickAxes(joystick)));
        ButtonCount=Math.Min(64,Math.Max(0,SDL.SDL_GetNumJoystickButtons(joystick)));
        if(gamepad!=IntPtr.Zero){
            string[] map={"","A","B","X","Y","×","○","□","△"};
            for(int i=0;i<4;i++){int v=SDL.SDL_GetGamepadButtonLabel(gamepad,i);if(v>0 && v<map.Length)Labels[i]=map[v];}
        }
    }
    internal void Close(){
        if(gamepad!=IntPtr.Zero)SDL.SDL_CloseGamepad(gamepad);
        else if(joystick!=IntPtr.Zero)SDL.SDL_CloseJoystick(joystick);
        joystick=gamepad=IntPtr.Zero;Buttons=0;Hat=Extras=AxisCount=ButtonCount=0;
        Array.Clear(Axes,0,Axes.Length);Labels=new string[]{"A","B","X","Y"};
    }
    internal void Quit(){Close();if(Enabled)SDL.SDL_QuitSubSystem(0x2000);Enabled=false;attempted=false;}
    internal static short Flip(short v){return v==short.MinValue?short.MaxValue:(short)-v;}
    internal static byte Pull(short v){return (byte)Math.Max(0,((int)v*255+16383)/32767);}
    internal bool Read(Controller c,out Pad p){
        p=new Pad();if(c==null)return false;
        if(joystick==IntPtr.Zero)return Device.Poll(c.Slot,out p);
        if(SDL.SDL_JoystickConnected(joystick)==0)return false;
        bool dirty=false;
        if(gamepad!=IntPtr.Zero){
            int extras=0;
            for(int i=0;i<26;i++)if(SDL.SDL_GetGamepadButton(gamepad,i)!=0){
                if(i<masks.Length)p.Buttons|=(ushort)masks[i];
                if(i==5 || i>=15)extras|=1<<i;
            }
            dirty=extras!=Extras;Extras=extras;
            p.LX=SDL.SDL_GetGamepadAxis(gamepad,0);p.LY=Flip(SDL.SDL_GetGamepadAxis(gamepad,1));
            p.RX=SDL.SDL_GetGamepadAxis(gamepad,2);p.RY=Flip(SDL.SDL_GetGamepadAxis(gamepad,3));
            p.LT=Pull(SDL.SDL_GetGamepadAxis(gamepad,4));p.RT=Pull(SDL.SDL_GetGamepadAxis(gamepad,5));
        }else{
            ulong b=0;
            for(int i=0;i<ButtonCount;i++)if(SDL.SDL_GetJoystickButton(joystick,i)!=0)b|=1UL<<i;
            int hat=SDL.SDL_GetNumJoystickHats(joystick)>0?SDL.SDL_GetJoystickHat(joystick,0):0;
            dirty=Buttons!=b || Hat!=hat;Buttons=b;Hat=hat;
            for(int i=0;i<AxisCount;i++){short v=SDL.SDL_GetJoystickAxis(joystick,i);dirty|=Axes[i]!=v;Axes[i]=v;}
        }
        if(dirty || old.Buttons!=p.Buttons || old.LX!=p.LX || old.LY!=p.LY || old.RX!=p.RX || old.RY!=p.RY || old.LT!=p.LT || old.RT!=p.RT)packet++;
        p.Packet=packet;old=p;return true;
    }
    internal static void Power(Reading r,int power,int pct,int system){
        if(power==1)r.Power=0;else if(power==3)r.Power=1;else if(power==4)r.Power=2;
        if(system>=0 && system<=100){r.Percent=system;r.Source="Windows 蓝牙";}
        else if((power==1 || power==3 || power==4) && pct>=0 && pct<=100){r.Percent=pct;r.Source="设备上报";}
        else if(power==2)r.Source="未提供电池数据";
    }
    internal Reading Sample(Controller c,bool online){
        var r=new Reading{OK=online,Present=online,Stamp=DateTime.Now,Reason="等待手柄连接",Generic=true};
        if(c==null || !online)return r;
        int pct=-1,state=0,power=0,system=-1;
        if(joystick!=IntPtr.Zero){
            state=SDL.SDL_GetJoystickConnectionState(joystick);
            power=SDL.SDL_GetJoystickPowerInfo(joystick,out pct);
            Bus.Inspect(c.Path,out system);
        }
        r.Link=Bus.Label(c,state);
        // XInput's "wired" flag describes the USB endpoint, including wireless receivers.
        // SDL 3.4.22 converts that flag to charging. Never treat it as proof of charge.
        if(c.Vader){r.Source="等待飞智电量接口";return r;}
        if(c.Path.StartsWith("XInput#",StringComparison.OrdinalIgnoreCase)){
            if(system>=0)Power(r,0,-1,system);
            else if(c.Slot>=0)Device.XPower(c.Slot,r);
            return r;
        }
        Power(r,power,pct,system);
        if(system<0 && c.Slot>=0 && (r.Percent<0 || c.Vendor==0x045e) && r.Power<1){
            Device.XPower(c.Slot,r);if(r.Level>=0)r.Percent=-1;
        }
        return r;
    }
}
}
