using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
namespace PadWatch {
internal sealed class Node {
    internal string Id="",Name="",Class="",Link="",Root="",Description="",Role="",Audio="";
    internal int Error,Power=-1;
    internal bool Default,Muted;
    internal int Volume=-1;
    internal string[] Hardware=new string[0];
}
internal static class Inventory {
    const string CM="cfgmgr32.dll";
    [DllImport(CM)]static extern int CM_Get_Device_ID_List_SizeW(out uint n,IntPtr filter,uint flags);
    [DllImport(CM,CharSet=CharSet.Unicode)]static extern int CM_Get_Device_ID_ListW(IntPtr filter,[Out] char[] list,uint n,uint flags);
    [DllImport(CM,CharSet=CharSet.Unicode)]static extern int CM_Locate_DevNodeW(out uint dev,string id,uint flags);
    [DllImport(CM)]static extern int CM_Get_DevNode_Status(out uint status,out uint problem,uint dev,uint flags);
    [DllImport(CM)]static extern int CM_Get_Parent(out uint parent,uint dev,uint flags);
    [DllImport(CM,CharSet=CharSet.Unicode)]static extern int CM_Get_Device_IDW(uint dev,StringBuilder b,int count,uint flags);
    [DllImport(CM)]static extern int CM_Get_DevNode_Registry_PropertyW(uint dev,uint prop,out uint type,[Out]byte[] data,ref uint n,uint flags);
    [StructLayout(LayoutKind.Sequential)]struct Prop {public Guid id;public uint num;}
    [DllImport(CM)]static extern int CM_Get_DevNode_PropertyW(uint dev,ref Prop prop,out uint type,[Out]byte[] data,ref uint n,uint flags);
    static Prop busName=new Prop{id=new Guid("540b947e-8b40-45bc-a8a2-6a0b894cbda2"),num=4};
    static Prop battery=new Prop{id=new Guid("104ea319-6ee2-4701-bd47-8ddbf425bbe5"),num=2};
    static string Name(uint dev,uint field){
        uint type,n=2048;byte[] b=new byte[n];
        int err=field==0?CM_Get_DevNode_PropertyW(dev,ref busName,out type,b,ref n,0):
            CM_Get_DevNode_Registry_PropertyW(dev,field,out type,b,ref n,0);
        return err==0 && n>1 && n<=b.Length?Encoding.Unicode.GetString(b,0,(int)n).TrimEnd('\0').Trim():"";
    }
    static string Root(uint dev,string id,out string link){
        link="";
        string result=id;
        for(int depth=0;depth<10;depth++){
            if(id.StartsWith("USB\\VID_") && !id.Contains("&MI_") && !id.Contains("&LAMPARRAY")){
                link="USB";return id;
            }
            if(id.StartsWith("BTHENUM\\DEV_") || id.StartsWith("BTHLE\\DEV_")){link="蓝牙";return id;}
            if(id.StartsWith("USBSTOR\\"))link="USB";
            if(id.StartsWith("PCI\\") || id.StartsWith("ACPI\\") || id.StartsWith("HTREE\\"))break;
            uint parent;if(CM_Get_Parent(out parent,dev,0)!=0)break;dev=parent;
            var b=new StringBuilder(512);if(CM_Get_Device_IDW(dev,b,b.Capacity,0)!=0)break;
            id=b.ToString().ToUpperInvariant();
        }
        return result;
    }
    internal static string FromPath(string path){
        var p=path.Split('#');if(p.Length<3)return "";
        string id=(p[0].Substring(p[0].LastIndexOf('\\')+1)+"\\"+p[1]+"\\"+p[2]).ToUpperInvariant();
        uint dev;string link;
        return CM_Locate_DevNodeW(out dev,id,0)==0?Root(dev,id,out link):id;
    }
    internal static List<Node> Scan(){return ScanCore(false);}
    internal static List<Node> ScanCore(bool ids){
        uint len;char[] all=null;
        for(int i=0;i<3;i++){
            if(CM_Get_Device_ID_List_SizeW(out len,IntPtr.Zero,256)!=0 || len==0 || len>16000000)break;
            all=new char[len];if(CM_Get_Device_ID_ListW(IntPtr.Zero,all,len,256)==0)break;all=null;
        }
        if(all==null)throw new InvalidOperationException("设备列表暂不可用");
        var nodes=new List<Node>();
        foreach(string path in new string(all).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries)){
            uint dev,status,problem;
            if(CM_Locate_DevNodeW(out dev,path,0)!=0 || CM_Get_DevNode_Status(out status,out problem,dev,0)!=0)continue;
            var d=new Node{Id=path.ToUpperInvariant(),Class=Name(dev,8),Name=Name(dev,13),Error=(int)problem};
            if(ids)d.Hardware=(Name(dev,2)+"\0"+Name(dev,3)).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries);
            d.Description=Name(dev,1);if(d.Name=="")d.Name=d.Description;
            if(d.Class=="")d.Class="其他";
            if(d.Id.StartsWith("USB\\VID_") && !d.Id.Contains("&MI_") && !d.Id.Contains("&LAMPARRAY")){
                string bus=Name(dev,0);
                if(bus!="" && (d.Name=="" || d.Name.Contains("Composite") || d.Name.Contains("复合")))d.Name=bus;
            }
            if(d.Name=="")d.Name=d.Class+" 设备";
            d.Root=Root(dev,d.Id,out d.Link);
            if(d.Link=="蓝牙" || d.Class=="Bluetooth" || d.Class=="AudioEndpoint"){
                uint type,n=4;var data=new byte[n];
                if(CM_Get_DevNode_PropertyW(dev,ref battery,out type,data,ref n,0)==0 && type==3 && n==1 && data[0]<=100)d.Power=data[0];
            }
            nodes.Add(d);
        }
        try{AudioInfo.Label(nodes);}catch(COMException){}catch(InvalidCastException){}
        return nodes;
    }
}
// Only explicit user commands change endpoint volume. No recording or playback.
internal static partial class AudioInfo {
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]class MMDevices {}
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    interface AudioList {
        [PreserveSig]int All(int flow,uint state,out Collection devices);
        [PreserveSig]int Default(int flow,int role,out Endpoint device);
    }
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
    interface Collection {void Count(out uint count);void Item(uint index,out Endpoint device);}
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    interface Endpoint {
        [PreserveSig]int Activate(ref Guid iid,int cls,IntPtr args,[MarshalAs(UnmanagedType.IUnknown)]out object result);
        void Unused();
        void GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
    }
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    interface Volume {
        void A();void B();void C();void D();void SetLevel(float value,IntPtr context);void F();
        void Level(out float scalar);
        void H();void I();void J();void K();void SetMute([MarshalAs(UnmanagedType.Bool)]bool value,IntPtr context);
        void Muted([MarshalAs(UnmanagedType.Bool)]out bool mute);
    }
    static void Release(object value){if(value!=null && Marshal.IsComObject(value))Marshal.ReleaseComObject(value);}
    internal static void Label(List<Node> nodes){
        var list=(AudioList)new MMDevices();
        try{
            for(int flow=0;flow<=1;flow++){
                string def="";Endpoint primary=null;
                try{if(list.Default(flow,1,out primary)==0)primary.GetId(out def);}finally{Release(primary);}
                Collection devices;if(list.All(flow,1,out devices)!=0)continue;
                try{
                    uint total;devices.Count(out total);
                    for(uint i=0;i<total;i++){
                        Endpoint ep=null;object volume=null;
                        try{
                            devices.Item(i,out ep);string id;ep.GetId(out id);
                            var node=nodes.Find(x=>x.Class=="AudioEndpoint" && x.Id.EndsWith("\\"+id,StringComparison.OrdinalIgnoreCase));
                            if(node==null)continue;
                            node.Default=id==def;
                            node.Role=flow==0?"输出":"麦克风";

                            Guid iid=typeof(Volume).GUID;
                            if(ep.Activate(ref iid,23,IntPtr.Zero,out volume)!=0)continue;
                            float scalar;bool mute;var meter=(Volume)volume;
                            meter.Level(out scalar);meter.Muted(out mute);
                            node.Muted=mute;node.Volume=(int)Math.Round(scalar*100);node.Audio=mute?"静音":Math.Round(scalar*100)+"%";
                        }catch(COMException){}finally{Release(volume);Release(ep);}
                    }
                }finally{Release(devices);}
            }
        }finally{Release(list);}
    }
}
}
