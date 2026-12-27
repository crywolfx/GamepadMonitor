using System;
using System.ComponentModel;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace PadWatch {
internal static partial class AudioInfo {
    // -5/+5 change the endpoint scalar, 0 requests an explicit mute state, 1000 reads only.
    internal static string Adjust(string id,int step,bool mute,int target=-1,Action<int,bool> read=null){
        if(target>100 || target< -1)throw new ArgumentOutOfRangeException();
        if(step!=1000 && step!=0 && step!=-5 && step!=5)throw new ArgumentException();
        var list=(AudioList)new MMDevices();
        try{
            for(int flow=0;flow<2;flow++){
                Collection devices;if(list.All(flow,1,out devices)!=0)continue;
                try{
                    uint count;devices.Count(out count);
                    for(uint i=0;i<count;i++){
                        Endpoint ep=null;object o=null;
                        try{
                            devices.Item(i,out ep);string current;ep.GetId(out current);
                            if(!String.Equals(id,@"SWD\MMDEVAPI\"+current,StringComparison.OrdinalIgnoreCase))continue;
                            Guid iid=typeof(Volume).GUID;
                            if(ep.Activate(ref iid,23,IntPtr.Zero,out o)!=0)throw new InvalidOperationException("该音频通道不支持音量控制");
                            Volume v=(Volume)o;
                            bool muted;float level;v.Level(out level);
                            if(target>=0)v.SetLevel(target/100f,IntPtr.Zero);
                            else if(step==0)v.SetMute(mute,IntPtr.Zero);
                            else if(step!=1000)v.SetLevel(Math.Min(1f,Math.Max(0f,level+step/100f)),IntPtr.Zero);
                            v.Level(out level);v.Muted(out muted);
                            if(read!=null)read((int)Math.Round(100*level),muted);
                            return (flow==0?"输出":"麦克风")+" "+Math.Round(100*level)+"%"+(muted?" · 已静音":" · 未静音");
                        }finally{Release(o);Release(ep);}
                    }
                }finally{Release(devices);}
            }
            throw new InvalidOperationException("通道已断开，请刷新后重试");
        }finally{Release(list);}
    }
}
internal static class DeviceControls {
    [DllImport("user32.dll",EntryPoint="SystemParametersInfoW",SetLastError=true)]
    static extern bool Get(uint action,uint n,out int data,uint f);
    [DllImport("user32.dll",EntryPoint="SystemParametersInfoW",SetLastError=true)]
    static extern bool Set(uint action,uint n,IntPtr data,uint f);
    internal static int Change(int value,int step,int min,int max){return Math.Min(max,Math.Max(min,value+step));}
    internal static int Secondary(bool mouse,int target=-1){
        int level;
        if(target>=0){
            if(target>(mouse?12:3))throw new ArgumentOutOfRangeException();
            if(!Set(mouse?105u:23u,(uint)target,IntPtr.Zero,3))throw new Win32Exception();
        }
        if(!Get(mouse?104u:22u,0,out level,0))throw new Win32Exception();
        return level;
    }
    internal static int Speed(bool mouse,int step,int target=-1){
        int level;
        if(!Get(mouse?0x70u:10u,0,out level,0))throw new Win32Exception();
        if(step==0 && target<0)return level;
        int next=Change(target<0?level:target,step,mouse?1:0,mouse?20:31);
        if(!(mouse?Set(0x71,0,(IntPtr)next,3):Set(11,(uint)next,IntPtr.Zero,3)))throw new Win32Exception();
        return Speed(mouse,0);
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Display {public int cb;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string label;public int flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string id;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string key;}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct MonitorInfo {public int cb;public System.Drawing.Rectangle monitor,work;public int flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string name;}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Physical {public IntPtr handle;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string name;}
    delegate bool EnumProc(IntPtr h,IntPtr dc,IntPtr rect,IntPtr param);
    [DllImport("user32.dll")]static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr clip,EnumProc callback,IntPtr param);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool GetMonitorInfoW(IntPtr h,ref MonitorInfo info);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern bool EnumDisplayDevicesW(string name,uint index,ref Display display,uint flags);
    [DllImport("dxva2.dll")]static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr logical,out uint count);
    [DllImport("dxva2.dll")]static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr logical,uint count,[Out] Physical[] list);
    [DllImport("dxva2.dll")]static extern bool DestroyPhysicalMonitor(IntPtr handle);
    [DllImport("dxva2.dll")]static extern bool GetMonitorBrightness(IntPtr h,out uint min,out uint current,out uint max);
    [DllImport("dxva2.dll")]static extern bool SetMonitorBrightness(IntPtr h,uint value);
    internal static int Brightness(string id,int step,int target=-1){
        if(target>100 || target< -1)throw new ArgumentOutOfRangeException();
        var found=new List<IntPtr>();
        EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,delegate(IntPtr h,IntPtr dc,IntPtr r,IntPtr param){
            var info=new MonitorInfo{cb=Marshal.SizeOf(typeof(MonitorInfo))};if(!GetMonitorInfoW(h,ref info))return true;
            var display=new Display{cb=Marshal.SizeOf(typeof(Display))};
            int active=0;bool match=false;
            for(uint n=0;EnumDisplayDevicesW(info.name,n,ref display,1);n++){
                if((display.flags&1)==0)continue;
                active++;
                if(display.id!=null && display.id.StartsWith(@"\\?\"+id.Replace('\\','#')+"#",StringComparison.OrdinalIgnoreCase))match=true;
            }
            if(match && active==1)found.Add(h);
            return true;
        },IntPtr.Zero);
        uint count;var list=new Physical[1];
        if(found.Count!=1 || !GetNumberOfPhysicalMonitorsFromHMONITOR(found[0],out count) || count!=1 ||
           !GetPhysicalMonitorsFromHMONITOR(found[0],1,list))return -1;
        var handle=list[0].handle;
        try{
            uint min,level,max;
            if(!GetMonitorBrightness(handle,out min,out level,out max) || max<=min || level>max || level<min)return -1;
            if(step!=0 || target>=0){
                int delta=Math.Max(1,(int)Math.Round((max-min)*Math.Abs(step)/100.0));
                uint request=(uint)Change((int)level,step>0?delta:-delta,(int)min,(int)max);
                if(target>=0)request=min+(uint)Math.Round((max-min)*(target/100.0));
                if(!SetMonitorBrightness(handle,request) || !GetMonitorBrightness(handle,out min,out level,out max) || max<=min)return -1;
            }
            return (int)Math.Round(100.0*(level-min)/(max-min));
        }finally{DestroyPhysicalMonitor(handle);}
    }
}
}
