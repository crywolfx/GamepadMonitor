using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Windows.Forms;
using System.Runtime.InteropServices;
namespace PadWatch {
internal sealed class Macro {
    internal string Name="";
    internal int Trigger,Repeat=1;
    internal List<int> Steps=new List<int>();
    internal List<int> Delays=new List<int>();
    internal static readonly int[] KeysList=Enumerable.Range(65,26).Concat(Enumerable.Range(48,10))
        .Concat(Enumerable.Range(112,24)).Concat(new[]{8,9,13,32,33,34,35,36,37,38,39,40,45,46,186,187,188,189,190,191,192,219,220,221,222,4,5,6,1,2,250,251}).ToArray();
    internal static bool Mouse(int key){int k=key&255;return k<=6 || k>=250;}
    internal static string KeyName(int key){
        int k=key&255;string name;
        switch(k){
            case 1:name="鼠标左键";break;case 2:name="鼠标右键";break;
            case 4:name="鼠标中键";break;case 5:name="侧键 1";break;case 6:name="侧键 2";break;
            case 250:name="滚轮向上";break;case 251:name="滚轮向下";break;
            case 8:name="退格";break;case 13:name="回车";break;case 32:name="空格";break;
            default:name=k>=48&&k<=57?((char)k).ToString():((Keys)k).ToString();break;
        }
        return ((key&512)!=0?"Ctrl + ":"")+((key&256)!=0?"Alt + ":"")+((key&1024)!=0?"Shift + ":"")+name;
    }
    internal string Summary {get{return String.Join("  →  ",Steps.Select(KeyName).ToArray());}}
    internal static bool Valid(int key,bool trigger){
        if(key<=0 || key>2047 || !KeysList.Contains(key&255))return false;
        if(!trigger)return true;
        if(Mouse(key))return key>=4 && key<=6;
        return key>=256 || ((key&255)>=112 && (key&255)<=135);
    }
    internal static void Validate(IList<Macro> items){
        if(items.Count>40)throw new InvalidDataException("最多保存 40 条宏。");
        var triggers=new HashSet<int>();
        foreach(var m in items){
            if(m.Name.Trim()=="" || m.Name.Length>24 || m.Name.Any(Char.IsControl))throw new InvalidDataException("请填写 1 到 24 个字符的宏名称。");
            if(!Valid(m.Trigger,true))throw new InvalidDataException("触发键请选择 F 键、带修饰键的组合键、鼠标中键或侧键。");
            if(!triggers.Add(m.Trigger))throw new InvalidDataException("触发键重复，请更换其中一个。");
            if(m.Repeat<1 || m.Repeat>10 || m.Steps.Count<1 || m.Steps.Count>32 || m.Delays.Count!=m.Steps.Count ||
               m.Steps.Any(x=>!Valid(x,false)) || m.Delays.Any(x=>x<10 || x>5000))throw new InvalidDataException("每条宏需 1 到 32 步，每步间隔 10 到 5000 毫秒，重复 1 到 10 次。");
            if(m.Delays.Sum()*m.Repeat>60000)throw new InvalidDataException("单次执行时间请控制在 60 秒以内。");
        }
        if(items.Any(m=>m.Steps.Any(k=>!Mouse(k) && triggers.Contains(k))))throw new InvalidDataException("动作与键盘触发键冲突，请避免循环触发。");
    }
    internal static string FilePath {get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"macros.tsv");}}
    internal static void Save(string path,List<Macro> items){
        Validate(items);
        var lines=items.Select(m=>m.Name+"\t"+m.Trigger+"\t"+m.Repeat+"\t"+String.Join(",",m.Steps.Select((v,i)=>v+"."+m.Delays[i]).ToArray())).ToArray();
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllLines(temp,lines,new UTF8Encoding(false,true));
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal static List<Macro> Load(string path){
        var list=new List<Macro>();
        if(!File.Exists(path))return list;
        if(new FileInfo(path).Length>65536)throw new InvalidDataException();
        foreach(var line in File.ReadAllLines(path,Encoding.UTF8)){
            var p=line.Split('\t');if(p.Length!=4)throw new InvalidDataException();
            var m=new Macro{Name=p[0],Trigger=int.Parse(p[1]),Repeat=int.Parse(p[2])};
            foreach(string part in p[3].Split(',')){
                var a=part.Split('.');if(a.Length!=2)throw new InvalidDataException();
                m.Steps.Add(int.Parse(a[0]));m.Delays.Add(int.Parse(a[1]));
            }
            list.Add(m);
        }
        Validate(list);return list;
    }
}
internal sealed class MacroEngine {
    [StructLayout(LayoutKind.Explicit,Size=40)]
    internal struct Input {
        [FieldOffset(0)]internal uint type;
        [FieldOffset(8)]internal ushort vk;
        [FieldOffset(16)]internal int data;
        [FieldOffset(20)]internal int mouseFlags;
        [FieldOffset(12)]internal int keyFlags;
    }
    delegate IntPtr MouseProc(int n,IntPtr w,IntPtr l);
    [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr h,int id,int modifiers,int key);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr h,int id);
    [DllImport("user32.dll")]static extern uint SendInput(int count,Input[] inputs,int size);
    [DllImport("user32.dll")]static extern IntPtr SetWindowsHookExW(int id,MouseProc fn,IntPtr mod,uint thread);
    [DllImport("user32.dll")]static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")]static extern IntPtr CallNextHookEx(IntPtr hook,int n,IntPtr w,IntPtr l);
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint process);
    [DllImport("kernel32.dll")]static extern uint GetCurrentProcessId();
    [DllImport("kernel32.dll")]static extern IntPtr GetModuleHandleW(IntPtr s);
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]static extern bool PostMessageW(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
    const int Base=0x5500;
    internal const int MouseEvent=0x8000+618;
    readonly Timer timer=new Timer();
    readonly HashSet<int> swallowed=new HashSet<int>();
    MouseProc proc;
    IntPtr hook,window,target;
    List<Macro> active=new List<Macro>();
    Macro current;
    int position,wait;
    internal Func<IntPtr> Foreground=GetForegroundWindow;
    internal Func<int,bool> Held=key=>GetAsyncKeyState(key)<0;
    internal Func<Input[],uint> Deliver=inputs=>SendInput(inputs.Length,inputs,40);
    internal bool Enabled{get{return window!=IntPtr.Zero;}}
    internal Action<string> Changed;
    internal MacroEngine(){timer.Tick+=delegate{Advance();};proc=MouseHandler;}
    void Notify(string s){if(Changed!=null)Changed(s);}
    internal static Input[] Build(int code){
        int key=code&255;
        var a=new List<Input>();
        if((code&512)!=0)a.Add(new Input{type=1,vk=17});
        if((code&256)!=0)a.Add(new Input{type=1,vk=18});
        if((code&1024)!=0)a.Add(new Input{type=1,vk=16});
        var mods=a.ToArray();
        if(!Macro.Mouse(key)){
            int ext=(key>=33 && key<=40 || key==45 || key==46)?1:0;
            a.Add(new Input{type=1,vk=(ushort)key,keyFlags=ext});a.Add(new Input{type=1,vk=(ushort)key,keyFlags=ext|2});
        }else if(key>=250)a.Add(new Input{mouseFlags=2048,data=key==250?120:-120});
        else{
            int down=key==1?2:key==2?8:key==4?32:128;
            int x=key==5?1:key==6?2:0;
            a.Add(new Input{mouseFlags=down,data=x});a.Add(new Input{mouseFlags=down*2,data=x});
        }
        for(int i=mods.Length-1;i>=0;i--)a.Add(new Input{type=1,vk=mods[i].vk,keyFlags=2});
        return a.ToArray();
    }
    internal static bool Outside(IntPtr hwnd){
        uint pid;return hwnd!=IntPtr.Zero && GetWindowThreadProcessId(hwnd,out pid)!=0 && pid!=GetCurrentProcessId();
    }
    IntPtr MouseHandler(int n,IntPtr w,IntPtr l){
        int msg=w.ToInt32();
        if(n>=0 && (msg==0x207 || msg==0x208 || msg==0x20b || msg==0x20c) && (Marshal.ReadInt32(l,12)&1)==0){
            int key=msg<=0x208?4:4+((Marshal.ReadInt32(l,8)>>16)&0xffff);
            if(msg==0x208 || msg==0x20c){
                if(swallowed.Remove(key))return (IntPtr)1;
            }else{
                int idx=active.FindIndex(m=>m.Trigger==key);
                if(idx>=0){
                    IntPtr dest=GetForegroundWindow();
                    if(Outside(dest) && PostMessageW(window,MouseEvent,(IntPtr)(Base+idx+1),dest)){
                        swallowed.Add(key);return (IntPtr)1;
                    }
                }
            }
        }
        return CallNextHookEx(hook,n,w,l);
    }
    internal void Enable(IntPtr hwnd,List<Macro> items){
        Disable();Macro.Validate(items);if(items.Count==0)throw new InvalidOperationException("请先新建宏。");
        window=hwnd;
        try{
            if(!RegisterHotKey(hwnd,Base,0x4003,0x13))throw new InvalidOperationException("停止键 Ctrl + Alt + Pause 被占用。");
            foreach(var m in items){
                int key=m.Trigger;
                if(!Macro.Mouse(key) && !RegisterHotKey(hwnd,Base+active.Count+1,0x4000|(key>>8),key&255))
                    throw new InvalidOperationException(Macro.KeyName(key)+" 被其他程序占用。");
                active.Add(m);
            }
            if(active.Any(m=>Macro.Mouse(m.Trigger))){
                hook=SetWindowsHookExW(14,proc,GetModuleHandleW(IntPtr.Zero),0);
                if(hook==IntPtr.Zero)throw new InvalidOperationException("鼠标触发器不可用。");
            }
        }catch{Disable();throw;}
        Notify("已启用 · 按 Ctrl + Alt + Pause 可关闭全部宏");
    }
    internal void Disable(){
        timer.Stop();current=null;
        if(hook!=IntPtr.Zero)UnhookWindowsHookEx(hook);
        if(Enabled)for(int i=0;i<=active.Count;i++)UnregisterHotKey(window,Base+i);
        active.Clear();swallowed.Clear();hook=window=IntPtr.Zero;
        Notify("宏已关闭");
    }
    internal void Trigger(int id,IntPtr dest){
        if(!Enabled)return;
        if(id==Base){Disable();return;}
        int i=id-Base-1;
        if(i<0 || i>=active.Count || current!=null)return;
        target=GetForegroundWindow();
        if(!Outside(target) || (dest!=IntPtr.Zero && dest!=target))return;
        Start(active[i],target);
    }
    internal void Start(Macro item,IntPtr destination){
        target=destination;current=item;position=wait=0;timer.Interval=15;timer.Start();
    }
    void Halt(string label){timer.Stop();current=null;Notify(label);}
    internal void Advance(){
        timer.Stop();
        if(current==null)return;
        if(target!=Foreground()){Halt("窗口已切换，本次宏已停止");return;}
        if(position>=current.Steps.Count*current.Repeat){Halt("执行完成 · "+current.Name);return;}
        if(new[]{16,17,18,91,92,current.Trigger&255}.Any(Held)){
            if(position!=0 || ++wait>140){Halt("按键未松开，已取消");return;}
            timer.Interval=15;timer.Start();return;
        }
        int i=position++%current.Steps.Count;
        var inputs=Build(current.Steps[i]);
        uint sent=Deliver(inputs);
        if(sent!=inputs.Length){
            if(sent>0){var up=inputs.Where(x=>x.type==1?(x.keyFlags&2)!=0:(x.mouseFlags&0x154)!=0).ToArray();if(up.Length>0)Deliver(up);}
            Halt("目标窗口未接受全部操作，本次宏已停止");return;
        }
        timer.Interval=current.Delays[i];timer.Start();
    }
}
}
