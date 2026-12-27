using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
namespace PadWatch {
internal sealed class DeskDevice {
    internal string Name="",Link="",Source="",Path="",Key="";
    internal bool Mouse;
    internal int Percent=-1,Millivolts,State=-1;
    internal string Status { get {
        if(Percent<0)return "电量未上报";
        return State==0?"电池供电":State==1?"充电中":State==2?"已充满":"电量已读取";
    }}
    internal string Level {get{return Percent<0?"—":(Millivolts>0?"≈ ":"")+Percent+"%";}}
    internal void Identify(byte[] a){
        if(a==null || a.Length<21 || a[0]!=0 || a[1]!=170 || a[8]!=85)return;
        int product=0;
        if(a[2]==16 && a[10]==176 && a[11]==54)product=a[12]+256*a[13];
        if(a[2]==18){
            if(a[9]==170 && a[10]==187 && a[11]==176 && a[12]==54)product=a[13]+256*a[14];
            else product=a[20]==103?0x3009:a[20]==101?0x3004:a[20]==102?0x302b:a[20]==151?0x3012:0;
        }
        if(product==0x3009)Name="PMO Wave75";
        if(product==0x3004)Name="PMO Aurora 80";
        if(product==0x302b)Name="PMO P75";
        if(product==0x3012)Name="PMO 80";
    }
    internal bool ParseRdm(byte[] a,bool via){
        if(a==null || a.Length<11 || a[0]!=0)return false;
        if(via){
            if(a[1]!=8 || a[2]!=0 || a[3]!=7 || a[4]<1 || a[4]>100)return false;
            Percent=a[4];Source="VIA 电量";return true;
        }
        if(a[1]!=170 || a[2]!=48 || a[3]!=0 || a[4]!=0 || a[8]!=85 || a[9]>100)return false;
        Percent=a[9];Source="键盘上报";return true;
    }
    internal bool ParseLogi(byte[] a,int feature){
        if(a==null || a.Length!=20 || a[0]!=17 || a[1]!=1)return false;
        if(feature==0x1001){
            int mv=a[4]*256+a[5],flags=a[6];
            if(mv<3000 || mv>4400)return false;
            Millivolts=mv;
            // Piecewise estimate for a single cell, not a firmware percentage.
            int[] voltage={3500,3650,3710,3751,3780,3811,3859,3922,3990,4065,4186};
            Percent=100;
            for(int i=1;i<voltage.Length;i++)if(mv<=voltage[i]){
                Percent=Math.Max(0,(int)Math.Round(10.0*(i-1)+10.0*(mv-voltage[i-1])/(voltage[i]-voltage[i-1])));break;
            }
            State=(flags&128)==0?0:(flags&7)==0?1:(flags&7)==1?2:-1;
            Source=mv+" mV · 电压估算";return true;
        }
        if((feature!=0x1004 && feature!=0x1000)||a[4]>100 || a[4]==0 && feature==0x1000)return false;
        Percent=a[4];State=a[6]==0?0:a[6]==1 || a[6]==2?1:a[6]==3?2:-1;Source="HID++ 电量";return true;
    }
}
public static partial class Device {
    [DllImport(H,CharSet=CharSet.Unicode)] static extern bool HidD_GetProductString(SafeFileHandle h,StringBuilder text,int length);
    static byte[] Ask(SafeFileHandle h,byte[] request,int timeout,Predicate<byte[]> match){
        if(Transfer(h,request,true,250)!=request.Length)return null;
        var clock=System.Diagnostics.Stopwatch.StartNew();
        while(clock.ElapsedMilliseconds<timeout){
            var reply=new byte[request.Length];
            if(Transfer(h,reply,false,Math.Max(1,timeout-(int)clock.ElapsedMilliseconds))!=reply.Length)return null;
            if(match(reply))return reply;
        }
        return null;
    }
    static byte[] Hidpp(SafeFileHandle h,byte index,byte function,byte hi,byte lo){
        byte[] a=new byte[20];a[0]=17;a[1]=1;a[2]=index;a[3]=(byte)(function*16+13);a[4]=hi;a[5]=lo;
        return Ask(h,a,1400,b=>b[0]==17 && b[1]==1 && b[2]==index && b[3]==a[3]);
    }
    static void MousePower(SafeFileHandle h,DeskDevice d){
        foreach(int f in new[]{0x1001,0x1004,0x1000}){
            byte[] feature=Hidpp(h,0,0,16,(byte)f);
            if(feature==null && f==0x1001)feature=Hidpp(h,0,0,16,1);
            if(feature==null)return;
            if(feature[4]==0)continue;
            if(f==0x1004){
                var caps=Hidpp(h,feature[4],0,0,0);
                if(caps==null || (caps[5]&2)==0)continue;
            }
            if(!d.ParseLogi(Hidpp(h,feature[4],(byte)(f==0x1004?1:0),0,0),f))continue;
            var name=Hidpp(h,0,0,0,5);
            if(name==null || name[4]==0)return;
            var size=Hidpp(h,name[4],0,0,0);
            if(size==null || size[4]<1 || size[4]>48)return;
            var bytes=new List<byte>();
            while(bytes.Count<size[4]){
                var chunk=Hidpp(h,name[4],1,(byte)bytes.Count,0);
                if(chunk==null)return;
                bytes.AddRange(chunk.Skip(4).Take(size[4]-bytes.Count));
            }
            string label=Encoding.UTF8.GetString(bytes.ToArray()).Trim();
            if(label.Length>0 && !label.Any(char.IsControl))d.Name="罗技 "+label.Replace(" Gaming Mouse","");
            return;
        }
    }
    static byte[] ReadRdm(SafeFileHandle h,int n,byte cmd,int len){
        byte[] q=new byte[n];q[1]=170;q[2]=cmd;q[5]=(byte)(cmd==48?24:len);
        return Ask(h,q,cmd==17?260:1100,b=>b[0]==0 && b[1]==170 && b[2]==cmd && b[3]==0 && b[4]==0);
    }
    static void KeyboardPower(SafeFileHandle h,DeskDevice d,int n){
        int length=n-9;
        try{
            var start=ReadRdm(h,n,16,length);
            if(start==null && n==33){length=26;start=ReadRdm(h,n,16,length);}
            if(start!=null && start[8]==85){
                d.Identify(start);
                if(d.Name.StartsWith("无线键盘"))d.Identify(ReadRdm(h,n,18,length));
                if(d.ParseRdm(ReadRdm(h,n,48,length),false))return;
            }
        }finally{ReadRdm(h,n,17,length);}
        var q=new byte[n];q[1]=8;q[3]=7;
        d.ParseRdm(Ask(h,q,650,b=>b[0]==0 && b[1]==8 && b[2]==0 && b[3]==7),true);
    }
    internal static List<DeskDevice> DeskScan(){
        var devices=new List<DeskDevice>();
        Guid g;HidD_GetHidGuid(out g);uint size;
        if(CM_Get_Device_Interface_List_SizeW(out size,ref g,null,0)!=0 || size<1)return devices;
        char[] list=new char[size];
        if(CM_Get_Device_Interface_ListW(ref g,null,list,size,0)!=0)return devices;
        foreach(string path in new string(list).Split('\0')){
            if(path.Length==0)continue;
            string id=path.ToUpperInvariant();
            bool logi=id.Contains("VID_046D&PID_C539");
            bool rdm=id.Contains("VID_36B0&PID_") && new[]{"3002","3009","3004","302B","3012"}.Any(x=>id.Contains("VID_36B0&PID_"+x+"&MI_01"));
            if(id.Contains("VID_37D7&") || id.Contains("FEIZHI_VIRTUAL") || id.Contains("VID_046D&PID_C232"))continue;
            using(var h=CreateFileW(path,0,3,IntPtr.Zero,3,0,IntPtr.Zero)){
                IntPtr p;if(h.IsInvalid || !HidD_GetPreparsedData(h,out p))continue;
                var c=new byte[128];try{if(HidP_GetCaps(p,c)!=0x110000)continue;}finally{HidD_FreePreparsedData(p);}
                int up=BitConverter.ToUInt16(c,2),u=BitConverter.ToUInt16(c,0),n=BitConverter.ToUInt16(c,4),o=BitConverter.ToUInt16(c,6);
                var d=new DeskDevice{Path=path};
                if(logi || rdm){
                    if(logi && !(up==0xff00 && u==2 && n==20 && o==20))continue;
                    if(rdm && !(up==0xff60 && u==97 && (n==33 || n==65) && n==o))continue;
                    d.Mouse=logi;d.Name=logi?"罗技 LIGHTSPEED":"无线键盘";
                    if(rdm)d.Name=id.Contains("PID_3009")?"PMO Wave75":id.Contains("PID_3002")?"无线键盘 · 36B0:3002":"PMO 键盘";
                    d.Link=logi || id.Contains("PID_3002")?"2.4 GHz":"USB";
                    d.Source="请唤醒设备或检查固件支持";
                    using(var port=CreateFileW(path,0xc0000000,3,IntPtr.Zero,3,0x40000000,IntPtr.Zero)){
                        if(port.IsInvalid)d.Source="电量接口不可用";
                        else if(logi)MousePower(port,d);else KeyboardPower(port,d,n);
                    }
                    devices.Add(d);continue;
                }
                if(up!=1 || (u!=6 && u!=2) || new[]{"3002","3004","302B","3009","3012"}.Any(x=>id.Contains("VID_36B0&PID_"+x)))continue;
                d.Mouse=u==2;
                var label=new StringBuilder(128);
                HidD_GetProductString(h,label,256);
                d.Name=label.ToString().Trim();
                if(d.Name.Length==0 || d.Name.Equals("Hid Device",StringComparison.OrdinalIgnoreCase))d.Name=d.Mouse?"标准鼠标":"标准键盘";
                int percent;d.Link=Bus.Inspect(path,out percent);d.Percent=percent;
                if(d.Link=="")d.Link="HID";
                d.Source=percent>=0?"Windows 蓝牙":"系统未提供电池信息";
                d.Key=d.Name+d.Link+d.Mouse+percent;
                string root=Inventory.FromPath(path);
                if(root!="")d.Key=root;
                if(!devices.Any(x=>x.Key==d.Key))devices.Add(d);
            }
        }
        return devices.OrderByDescending(d=>d.Percent>=0).ThenByDescending(d=>d.Link=="2.4 GHz").ThenBy(d=>d.Path).ToList();
    }
}
}
