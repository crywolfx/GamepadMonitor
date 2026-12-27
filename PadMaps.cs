using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace PadWatch {
internal sealed class PadMap {
    internal const int Key=256,Raw=32,Hat=96;
    internal static readonly int[] Masks={4096,8192,16384,32768,256,512,0,0,64,128,32,16,1,8,2,4};
    static readonly string[] Names={"A","B","X","Y","LB","RB","LT","RT","LS","RS","Back","Start","↑","→","↓","←",
        "Home","功能键","右背键 1","左背键 1","右背键 2","左背键 2","触控板","功能键 2","功能键 3","功能键 4","功能键 5","功能键 6"};
    internal static string Label(int n){
        return n>=Key?Macro.KeyName(n-Key):n>=Hat?"方向 "+Names[12+n-Hat]:n>=Raw?"按钮 "+(n-Raw+1):Names[n];
    }
    internal static bool Down(int n,Pad p,Hub h){
        if(n>=Hat)return (h.Hat&(1<<(n-Hat)))!=0;
        if(n>=Raw)return (h.Buttons&(1UL<<(n-Raw)))!=0;
        if(n>=16)return (h.Extras&(1<<(n==16?5:n-2)))!=0;
        return n==6?p.LT>35:n==7?p.RT>35:p.Down(Masks[n]);
    }
    internal static int Single(Pad p,Hub h,bool standard){
        int key=-1;
        for(int i=standard?0:Raw;i<(standard?28:100);i++){
            if(!Down(i,p,h))continue;
            if(key!=-1)return -2;
            key=i;
        }
        return key;
    }
    internal static string FileFor(Controller d){
        var model=d.Vendor.ToString("X4")+"-"+d.Product.ToString("X4");
        if(d.Vendor==0 && d.Product==0)model+="-"+d.Slot;
        return Path.Combine(OrbitSwap.Dir,"orbit-pad-"+model+(d.Standard?"-std":"-raw")+".tsv");
    }
    internal readonly Dictionary<int,int>[] Slots=Enumerable.Range(0,4).Select(i=>new Dictionary<int,int>()).ToArray();
    internal PadMap Copy(){
        var copy=new PadMap();
        for(int i=0;i<4;i++)copy.Slots[i]=new Dictionary<int,int>(Slots[i]);
        return copy;
    }
    internal static PadMap Read(string file){
        var result=new PadMap();
        if(!File.Exists(file))return result;
        if(new FileInfo(file).Length>16384 || (File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
        foreach(var line in File.ReadAllLines(file)){
            string[] a=line.Split('\t');
            if(a.Length!=3)throw new InvalidDataException();
            int i=int.Parse(a[0]),source=int.Parse(a[1]),dest=int.Parse(a[2]);
            if(i<0 || i>=4 || source<0 || source>=28 && source<Raw || source>=100 || dest<0 ||
                dest>=16 && (dest<Key || dest>Key+255 || !Macro.Valid(dest-Key,false)))throw new InvalidDataException();
            result.Slots[i].Add(source,dest);
        }
        return result;
    }
    internal void Save(string file){
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllLines(tmp,Slots.SelectMany((slot,i)=>slot.Select(r=>i+"\t"+r.Key+"\t"+r.Value)));
            if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    // Always derive outputs from the physical sample, never from an earlier destination.
    internal static Pad Translate(Pad p,Hub h,Dictionary<int,int> rules){
        Pad next=p;
        foreach(int src in rules.Keys){
            if(src>=16)continue;
            if(src==6)next.LT=0;else if(src==7)next.RT=0;
            else next.Buttons=(ushort)(next.Buttons&~Masks[src]);
        }
        foreach(var r in rules){
            if(r.Value>=Key || !Down(r.Key,p,h))continue;
            byte amount=r.Key==6?p.LT:r.Key==7?p.RT:(byte)255;
            if(r.Value==6)next.LT=Math.Max(next.LT,amount);
            else if(r.Value==7)next.RT=Math.Max(next.RT,amount);
            else next.Buttons|=(ushort)Masks[r.Value];
        }
        return next;
    }
}
// Native client only. Never installs drivers or changes visibility of input devices.
internal sealed class XboxOutput:IDisposable {
    const string Dll="Orbit.ViGEmClient.dll";
    const uint Ok=0x20000000;
    [StructLayout(LayoutKind.Sequential)] struct Report {internal ushort buttons;internal byte lt,rt;internal short lx,ly,rx,ry;}
    [DllImport(Dll)]static extern IntPtr vigem_alloc();
    [DllImport(Dll)]static extern uint vigem_connect(IntPtr client);
    [DllImport(Dll)]static extern IntPtr vigem_target_x360_alloc();
    [DllImport(Dll)]static extern uint vigem_target_add(IntPtr client,IntPtr target);
    [DllImport(Dll)]static extern uint vigem_target_x360_update(IntPtr client,IntPtr target,Report data);
    [DllImport(Dll)]static extern uint vigem_target_remove(IntPtr client,IntPtr target);
    [DllImport(Dll)]static extern void vigem_target_free(IntPtr target);
    [DllImport(Dll)]static extern void vigem_disconnect(IntPtr client);
    [DllImport(Dll)]static extern void vigem_free(IntPtr client);
    IntPtr client,target;
    bool connected,attached;
    internal void Open(){
        EmbeddedSDL.VirtualClient();
        client=vigem_alloc();
        connected=client!=IntPtr.Zero && vigem_connect(client)==Ok;
        if(!connected)throw new IOException("未找到可用的 ViGEmBus，手柄输出未启用。可改用键鼠目标。");
        target=vigem_target_x360_alloc();
        attached=target!=IntPtr.Zero && vigem_target_add(client,target)==Ok;
        if(!attached)throw new IOException("没有可用的虚拟手柄槽位");
    }
    internal void Set(Pad p){
        var report=new Report{buttons=p.Buttons,lt=p.LT,rt=p.RT,lx=p.LX,ly=p.LY,rx=p.RX,ry=p.RY};
        if(vigem_target_x360_update(client,target,report)!=Ok)throw new IOException("虚拟手柄连接已断开");
    }
    public void Dispose(){
        if(attached)vigem_target_remove(client,target);
        if(target!=IntPtr.Zero)vigem_target_free(target);
        if(connected)vigem_disconnect(client);
        if(client!=IntPtr.Zero)vigem_free(client);
        client=target=IntPtr.Zero;connected=attached=false;
    }
}
internal sealed class PadOutput:IDisposable {
    internal readonly Hub Input=new Hub();
    internal Controller Source;
    internal Dictionary<int,int> Rules;
    internal int Slot;
    XboxOutput xbox;
    readonly HashSet<int> held=new HashSet<int>(),want=new HashSet<int>();
    internal MacroEngine Sender=new MacroEngine();
    IntPtr previous;
    bool armed;
    internal void Start(Controller d,int slot,Dictionary<int,int> rules){
        Source=d;Slot=slot;Rules=rules;
        Hub.Background=true;
        if(d.Id!=0){
            Input.Init();
            if(!Input.Enabled || SDL.SDL_SetHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS","1")==0)throw new IOException("无法开启后台手柄输入");
            Input.Open(d);
            if(Input.joystick==IntPtr.Zero)throw new IOException("请重新连接手柄");
        }
        Pad sample;Input.Pump();
        if(!Input.Read(d,out sample))throw new IOException("未收到当前手柄的信号");
        if(rules.Values.Any(x=>x<PadMap.Key)){xbox=new XboxOutput();xbox.Open();}
    }
    void Release(int key){
        var steps=MacroEngine.Build(key);
        if(steps.Length>1 && Sender.Deliver(new[]{steps[1]})!=1)throw new IOException("未能释放按键");
        held.Remove(key);
    }
    internal void Emit(Pad p,IntPtr destination){
        want.Clear();
        if(destination!=IntPtr.Zero){
            foreach(var pair in Rules){
                if(pair.Value>=PadMap.Key && PadMap.Down(pair.Key,p,Input))want.Add(pair.Value-PadMap.Key);
            }
        }
        if(previous!=destination){armed=false;previous=destination;}
        if(!armed){
            if(want.Count==0)armed=true;
            want.Clear();
        }
        if(held.Count>0)foreach(int key in held.ToArray())if(!want.Contains(key))Release(key);
        foreach(int key in want){
            if(held.Contains(key))continue;
            if(key<250 && Sender.Held(key))continue;
            if(Sender.Deliver(new[]{MacroEngine.Build(key)[0]})!=1)throw new IOException("目标窗口拒绝键鼠输入");
            held.Add(key);
        }
    }
    internal void Tick(){
        Pad p;Input.Pump();
        if(!Input.Read(Source,out p))throw new IOException("手柄断开，已停止映射");
        var dest=Sender.Foreground();
        if(!MacroEngine.Outside(dest))dest=IntPtr.Zero;
        Emit(p,dest);
        if(xbox!=null)xbox.Set(dest==IntPtr.Zero?new Pad():PadMap.Translate(p,Input,Rules));
    }
    public void Dispose(){
        foreach(int key in held.ToArray())try{Release(key);}catch(IOException){}
        if(xbox!=null)xbox.Dispose();
        Hub.Background=false;
        if(Input.Enabled)SDL.SDL_SetHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS","0");
        Input.Quit();
    }
}
}
