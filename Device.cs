using System;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace PadWatch {
public class Reading {
    public bool OK, Present, Generic;
    public int Percent=-1,Level=-1;
    public string Source="";
    public int Numeric {get{return Percent>=0?Percent:Bars<0?-1:Bars*20;}}
    public bool HasPower {get{return Numeric>=0 || Level>=0;}}
    public string Reason = "正在查找手柄", Link = "", Firmware = "", Dongle = "";
    public int Bars = -1, Power = -1;
    public double Ms;
    public DateTime Stamp;
    public string Charge { get { return Power==1?"充电中":Power==2?"已充满":Power==0?"电池供电":"状态未知"; } }
    public string Battery { get { return Numeric>=0?Numeric+"%":Level>=0?new string[]{"极低","低","中","高"}[Level]:"电量未知"; } }
    public string Summary { get {return OK?Link+"  "+(Bars>=0?"约":"")+Battery+(Power>=0?"  "+Charge:""):Reason;} }
}
[StructLayout(LayoutKind.Sequential)]
public struct Pad {
    public uint Packet;
    public ushort Buttons;
    public byte LT,RT;
    public short LX,LY,RX,RY;
    public bool Down(int mask){return (Buttons&mask)!=0;}
}
public static partial class Device {
    const string K="kernel32.dll", H="hid.dll", X="xinput1_4.dll";
    [DllImport(X)] static extern uint XInputGetState(int i,out Pad p);
    [DllImport(X, EntryPoint="#108")] static extern uint Caps(int version,int index,int flags,[Out] byte[] caps);
    public static int Locate(){
        int found=-1;
        try{
            byte[] caps=new byte[64];
            for(int i=0;i<4;i++){
                Pad p;
                if(XInputGetState(i,out p)==0 && Caps(1,i,0,caps)==0 &&
                   BitConverter.ToUInt16(caps,20)==0x37D7 && BitConverter.ToUInt16(caps,22)==0x2401){
                    if(found!=-1)return -2;
                    found=i;
                }
            }
        }catch(EntryPointNotFoundException){return -3;}catch(DllNotFoundException){return -3;}
        return found;
    }
    public static bool Poll(int index,out Pad p){
        p=new Pad();
        return index>=0 && XInputGetState(index,out p)==0;
    }
    [DllImport(H)] static extern void HidD_GetHidGuid(out Guid g);
    [DllImport(H)] static extern bool HidD_GetPreparsedData(SafeFileHandle h,out IntPtr p);
    [DllImport(H)] static extern bool HidD_FreePreparsedData(IntPtr p);
    [DllImport(H)] static extern int HidP_GetCaps(IntPtr p,[Out] byte[] caps);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern int CM_Get_Device_Interface_List_SizeW(out uint size,ref Guid g,string id,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)] static extern int CM_Get_Device_Interface_ListW(ref Guid g,string id,[Out] char[] paths,uint size,uint flags);
    [DllImport(K,CharSet=CharSet.Unicode,SetLastError=true)] static extern SafeFileHandle CreateFileW(string path,uint access,uint share,IntPtr sa,uint mode,uint flags,IntPtr template);
    [DllImport(K,SetLastError=true)] static extern bool ReadFile(SafeFileHandle h,IntPtr buf,int size,out int got,IntPtr ov);
    [DllImport(K,SetLastError=true)] static extern bool WriteFile(SafeFileHandle h,IntPtr buf,int size,out int got,IntPtr ov);
    [DllImport(K,SetLastError=true)] static extern bool GetOverlappedResult(SafeFileHandle h,IntPtr ov,out int got,bool wait);
    [DllImport(K)] static extern bool CancelIoEx(SafeFileHandle h,IntPtr ov);
    static int Transfer(SafeFileHandle h,byte[] buf,bool write,int limit){
        using(ManualResetEvent ev=new ManualResetEvent(false)){
            IntPtr ov=Marshal.AllocHGlobal(32);
            GCHandle pin=GCHandle.Alloc(buf,GCHandleType.Pinned);
            try{
                for(int i=0;i<32;i+=4)Marshal.WriteInt32(ov,i,0);
                Marshal.WriteIntPtr(ov,2*IntPtr.Size+8,ev.SafeWaitHandle.DangerousGetHandle());
                int n;
                bool done=write?WriteFile(h,pin.AddrOfPinnedObject(),buf.Length,out n,ov):
                                ReadFile(h,pin.AddrOfPinnedObject(),buf.Length,out n,ov);
                if(done)return n;
                if(Marshal.GetLastWin32Error()!=997)return -1;
                if(!ev.WaitOne(limit)){
                    CancelIoEx(h,ov);
                    GetOverlappedResult(h,ov,out n,true);
                    return 0;
                }
                return GetOverlappedResult(h,ov,out n,true)?n:-1;
            }finally{pin.Free();Marshal.FreeHGlobal(ov);}
        }
    }
    static string Version(byte a,byte b){return String.Format("{0}.{1}.{2}.{3}",a>>4,a&15,b>>4,b&15);}
    // The first byte is the Windows report ID. Only parse a single Vader 5 Pro info reply.
    public static bool Parse(byte[] a,Reading r){
        if(a.Length!=33 || a[0]!=0 || a[1]!=0x5a || a[2]!=0xa5 || a[3]!=1 ||
           a[4]!=1 || a[5]!=0 || a[6]!=0x82 || a[7]>2 || (a[16]==0 && a[17]==0))return false;
        int b=a[12]&15, mode=a[12]>>4;
        if(b<=5 && mode<=2){r.Bars=b;r.Power=mode;}
        r.Firmware=Version(a[16],a[17]);
        if(a[18]!=0 || a[19]!=0)r.Dongle=Version(a[18],a[19]);
        if(r.Link=="")r.Link=(a[7]==2 || r.Dongle!="")?"2.4 GHz 接收器":"USB 有线";
        r.OK=true;r.Reason="已响应";return true;
    }
    static string Find(Reading r){
            Guid g;HidD_GetHidGuid(out g);
            uint size;
            r.Reason="无法枚举 HID 设备";
            if(CM_Get_Device_Interface_List_SizeW(out size,ref g,null,0)!=0 || size<1)return null;
            char[] list=new char[size];
            if(CM_Get_Device_Interface_ListW(ref g,null,list,size,0)!=0)return null;
            string target=null;
            r.Reason="未找到手柄或接收器";
            foreach(string path in new string(list).Split('\0')){
                if(path.IndexOf("hid#vid_37d7&pid_2401",StringComparison.OrdinalIgnoreCase)<0)continue;
                r.Present=true;
                r.Reason="未找到电量接口";
                using(SafeFileHandle h=CreateFileW(path,0,3,IntPtr.Zero,3,0,IntPtr.Zero)){
                    IntPtr p;
                    if(h.IsInvalid || !HidD_GetPreparsedData(h,out p))continue;
                    try{
                        byte[] c=new byte[128];
                        if(HidP_GetCaps(p,c)!=0x110000)continue;
                        int up=BitConverter.ToUInt16(c,2);
                        if(up==0xffee)r.Link="2.4 GHz 接收器";
                        if(up==0xffef)r.Link="USB 有线";
                        if(up!=0xffa0 || BitConverter.ToUInt16(c,0)!=1 ||
                           BitConverter.ToUInt16(c,4)!=33 || BitConverter.ToUInt16(c,6)!=33)continue;
                        if(target!=null){r.Reason="检测到多个接口，请只连接一只手柄";return null;}
                        target=path;
                    }finally{HidD_FreePreparsedData(p);}
                }
            }
            return target;
    }
    public static readonly object Gate=new object();
    public static Reading Check(){lock(Gate)return ReadInfo();}
    static Reading ReadInfo(){
        Reading r=new Reading();
        try{
            string target=Find(r);
            if(target==null)return r;
            using(SafeFileHandle h=CreateFileW(target,0xc0000000,3,IntPtr.Zero,3,0x40000000,IntPtr.Zero)){
                if(h.IsInvalid){r.Reason="电量接口被占用或不可用";return r;}
                // GET_INFO only. Never acquire the gamepad or send any settings.
                byte[] request=new byte[33],answer=new byte[33];
                request[1]=0x5a;request[2]=0xa5;request[3]=1;request[4]=2;request[5]=3;
                Stopwatch sw=Stopwatch.StartNew();
                if(Transfer(h,request,true,300)!=33){r.Reason="无法发送状态查询";return r;}
                r.Reason="手柄未应答";
                while(sw.ElapsedMilliseconds<650){
                    int got=Transfer(h,answer,false,Math.Max(1,650-(int)sw.ElapsedMilliseconds));
                    if(got<=0)break;
                    if(got==33 && Parse(answer,r)){r.Ms=sw.Elapsed.TotalMilliseconds;break;}
                    if(answer[3]==1)r.Reason="设备回复无法识别";
                }
            }
        }catch(Exception e){r.Reason="接口错误 "+e.GetType().Name;}
        finally{r.Stamp=DateTime.Now;}
        return r;
    }
}
}

