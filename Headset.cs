using System;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace PadWatch {
public static partial class Device {
    internal static int DeltaValue(byte[] data,int key){
        if(data==null || data.Length!=64 || data[0]!=0xcc || data[1]!=18 || data[2]!=key || data[3]!=0 || data[4]!=0)return -1;
        if(key==7 && data[5]==255 && data[6]==170)return -2;
        if(key==7 && data[6]<=100)return data[6];
        if(key==8 && data[5]<=1)return data[5];
        return -1;
    }
    static int DeltaRead(SafeFileHandle h,byte key){
        var q=new byte[64];q[0]=204;q[1]=18;q[2]=key;
        return DeltaValue(Ask(h,q,1100,b=>b[0]==204 && b[1]==18 && b[2]==key),key);
    }
    internal static DeskDevice HeadsetPower(){
        Guid g;HidD_GetHidGuid(out g);uint size;
        if(CM_Get_Device_Interface_List_SizeW(out size,ref g,null,0)!=0 || size<1)return null;
        char[] list=new char[size];
        if(CM_Get_Device_Interface_ListW(ref g,null,list,size,0)!=0)return null;
        string selected=null;
        foreach(string path in new string(list).Split('\0')){
            if(path.IndexOf("hid#vid_0b05&pid_1afa&mi_03&",StringComparison.OrdinalIgnoreCase)<0)continue;
            using(var h=CreateFileW(path,0,3,IntPtr.Zero,3,0,IntPtr.Zero)){
                IntPtr p;if(h.IsInvalid || !HidD_GetPreparsedData(h,out p))continue;
                var c=new byte[128];try{if(HidP_GetCaps(p,c)!=0x110000)continue;}finally{HidD_FreePreparsedData(p);}
                if(BitConverter.ToUInt16(c,0)!=1 || BitConverter.ToUInt16(c,2)!=0xff00 ||
                    BitConverter.ToUInt16(c,4)!=64 || BitConverter.ToUInt16(c,6)!=64)continue;
                if(selected!=null)return null;
                selected=path;
            }
        }
        if(selected==null)return null;
        var d=new DeskDevice{Path=selected,Name="ROG Delta II",Link="2.4 GHz",Source="接收器已接入 · 未收到电量"};
        using(var h=CreateFileW(selected,0xc0000000,3,IntPtr.Zero,3,0x40000000,IntPtr.Zero)){
            if(h.IsInvalid)return d;
            d.Percent=DeltaRead(h,7);
            if(d.Percent==-2){d.Percent=-1;d.Source="耳机待唤醒 · 接收器在线";}
            if(d.Percent>=0){d.State=DeltaRead(h,8);d.Source="耳机上报";}
        }
        return d;
    }
}
}
