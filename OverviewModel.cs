using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Text.RegularExpressions;
namespace PadWatch {
internal class Item {
    internal string Id="",Name="",Kind="",Link="",Note="",Level="",Source="",Key="",Class="";
    internal int Error,Value=-1,Rank=10,Route;
    internal string Path="";
    internal bool Receiver,Audio,Default,Active,Pin,Wireless;
    internal List<Node> Endpoints=new List<Node>();
    internal List<string> Channels=new List<string>();
    internal bool Low {get{return Value>=0 && Value<=20;}}
    internal bool Alert {get{return Error!=0 || Low;}}
    internal string Status {get{
        if(Error!=0)return Error==22?"已禁用":"错误 "+Error;
        if(Low)return "低电量";
        if(Receiver)return Note=="待唤醒"?"待唤醒":"接收器接入";
        if(Default)return "系统默认";
        return Active?"已连接":"系统可见";
    }}
    internal string Why {get{
        switch(Error){
            case 10:return "Windows 无法启动该设备。";
            case 14:return "需要重启电脑才能使设备正常工作。";
            case 18:return "Windows 要求重新安装设备驱动。";
            case 31:case 39:return "Windows 无法加载此设备的驱动。";
            case 22:return "Windows 已禁用此设备。";
            case 28:return "Windows 未安装该设备的驱动。";
            case 43:return "设备已报告问题，Windows 已将其停止。";
        }
        if(Error!=0)return "Windows 报告设备问题，代码 "+Error+"。";
        if(Receiver)return "接收器已接入，尚未确认无线设备在线。请唤醒后刷新。";
        if(Low)return "设备电量较低，请及时补充电量。";
        return Note!=""?Note:"系统已枚举该设备，当前未报告错误。";
    }}
    internal void SetPower(DeskDevice d){
        Value=d.Percent;Source=d.Source;Level=d.Percent<0?"":d.Level;
        Receiver=d.Link=="2.4 GHz" && d.Percent<0;
        Wireless=d.Link=="2.4 GHz" || d.Link=="蓝牙";
        if(d.Percent>=0)Note=d.State>=0?d.Status:d.Source;
        else if(Receiver)Note=d.Source.Contains("待唤醒")?"待唤醒":"电量未上报";
    }
    internal static string Fingerprint(string id){
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(id))).Replace("-","").Substring(0,24);
    }
    internal static string KindOf(Node n){
        switch(n.Class){
            case "Monitor":return "显示器";case "Keyboard":return "键盘";case "Mouse":return "鼠标";
            case "Bluetooth":return "蓝牙";case "MEDIA":case "AudioEndpoint":return n.Role=="麦克风"?"麦克风":"音频";
            case "DiskDrive":case "Volume":return "存储";case "Camera":case "Image":return "影像";
            case "Printer":case "PrintQueue":return "打印";case "Net":return "网络";case "Display":return "显卡";
            case "HIDClass":return "输入";case "USB":return "USB";case "WPD":return "便携设备";
            default:return "系统";
        }
    }
    internal static Item Single(Node n){
        var x=new Item{Id=n.Id,Name=n.Name,Kind=KindOf(n),Class=n.Class,Link=n.Link,Error=n.Error,Default=n.Default,Active=n.Role!="",
            Audio=n.Class=="AudioEndpoint" || n.Class=="MEDIA",Note=n.Role!=""?Channel(n):n.Class};
        if(n.Role!="")x.Endpoints.Add(n);
        if(n.Error==28 && DriverSource.Description(n.Id)!=""){
            x.Name=DriverSource.Description(n.Id);x.Source="缺少驱动 · "+n.Class;
            if(x.Name.StartsWith("Realtek"))x.Kind="网络";
        }
        if(n.Power>=0){x.Value=n.Power;x.Level=x.Value+"%";x.Source="Windows 电量属性";}
        if(x.Link==""){
            string bus=n.Id.Split('\\')[0];
            x.Link=bus=="SWD"?"软件接口":bus=="DISPLAY"?"显示接口":bus=="BTHENUM"?"蓝牙":bus;
        }
        if(n.Error!=0 && x.Source=="" && (x.Name==n.Class+" 设备" || x.Name=="Unknown device")){
            var fields=n.Id.Split('\\');
            if(fields.Length>1 && (fields[0]=="ACPI" || fields[0]=="PCI"))x.Name=fields[0]+" · "+fields[1].Split('&')[0];
        }
        x.Wireless=x.Link=="蓝牙";return x;
    }
    internal static string Channel(Node n){return (n.Default?"默认":"")+n.Role+(n.Audio==""?"":" "+n.Audio);}
}
internal sealed class Catalog {
    internal List<Item> Main=new List<Item>(),All=new List<Item>(),Sound=new List<Item>(),Issues=new List<Item>();
    internal List<Item> Filter(int tab,string term){
        IEnumerable<Item> rows=tab==1?Main.Where(x=>x.Wireless||x.Value>=0):tab==2?Sound:tab==3?Issues:tab==4?All:Main;
        string q=term.Trim();
        if(q!="")rows=rows.Where(x=>(x.Name+" "+x.Link+" "+x.Kind+" "+x.Note+" "+x.Status+" "+x.Class+" "+x.Source).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0);
        return rows.ToList();
    }
    static bool Has(string s,string value){return s.IndexOf(value,StringComparison.OrdinalIgnoreCase)>=0;}
    static bool Generic(string s){return Has(s,"Composite Device") || Has(s,"HID Device") || Has(s,"复合设备");}
    internal static Catalog Combine(List<Node> nodes,List<DeskDevice> gear,DeskDevice phones,List<Item> pads,HashSet<string> pins){
        var c=new Catalog();var roots=new HashSet<string>();
        foreach(var node in nodes){
            var a=Item.Single(node);
            c.All.Add(a);
            if(a.Error>0)c.Issues.Add(a);
            if(node.Role!="")c.Sound.Add(a);
        }
        foreach(var pad in pads){c.Main.Add(pad);if(pad.Key!="")roots.Add(pad.Key);}
        foreach(var d in gear){
            string id=d.Key;
            if(id=="" || !nodes.Any(device=>device.Root==id) || roots.Contains(id))continue;
            if(id.StartsWith("ROOT\\") || id.Contains("VID_37D7&") || id.Contains("VID_0B05&PID_1AFA"))continue;
            var n=nodes.FirstOrDefault(v=>v.Id==id)??nodes.First(v=>v.Root==id);
            var x=new Item{Id=id,Name=d.Name,Kind=d.Mouse?"鼠标":"键盘",Class=n.Class,Link=d.Link=="HID" && n.Link!=""?n.Link:d.Link,
                Active=true,Rank=d.Link=="2.4 GHz"?(d.Mouse?2:3):7,Path=d.Path,Route=d.Mouse?3:2,Error=n.Error};
            x.SetPower(d);if(id.Contains("VID_36B0&PID_3002") && d.Name.Contains("36B0"))x.Name="无线键盘 · 36B0";
            c.Main.Add(x);roots.Add(id);
        }
        foreach(var group in nodes.GroupBy(d=>d.Root)){
            if(roots.Contains(group.Key))continue;
            var n=group.FirstOrDefault(z=>z.Id==group.Key)??group.First();
            var audio=group.Where(a=>a.Role!="").OrderBy(z=>z.Role=="输出"?0:1).ToList();
            bool usb=n.Id.StartsWith("USB\\VID_") && !n.Id.Contains("&MI_") && !n.Id.Contains("LAMPARRAY");
            bool bt=n.Link=="蓝牙" && (n.Id.StartsWith("BTHENUM\\DEV_") || n.Id.StartsWith("BTHLE\\DEV_"));
            if(usb && (Has(n.Name,"Hub") || Has(n.Name,"集线器")))continue;
            if(!usb && !bt && !new[]{"Monitor","Camera","Image","Printer","DiskDrive","Bluetooth"}.Contains(n.Class)
                && !audio.Any(z=>z.Default) && !(n.Class=="PrintQueue" && !Has(n.Name,"PDF") && !Has(n.Name,"XPS")))continue;
            if(n.Class=="PrintQueue" && (n.Id.Contains("PRINTENUM\\PRINTQUEUES") || Has(n.Name,"根打印") || Has(n.Name,"Root Print")))continue;
            if(n.Class=="Bluetooth" && !usb && !bt && !n.Id.StartsWith("PCI\\"))continue;
            var x=Item.Single(n);x.Active=true;x.Note="";
            if(usb && pads.Any(p=>p.Key=="" && p.Class.Length>0 && n.Id.Contains(p.Class)))continue;
            if(usb && n.Id.Contains("VID_37D7&PID_2401") && pads.Any(p=>p.Class=="VID_37D7&PID_2401"))continue;
            if(n.Id.Contains("VID_0B05&PID_1AFA")){
                x.Kind="耳机";x.Link="2.4 GHz";x.Name="ROG Delta II";x.Rank=1;x.Wireless=true;x.Audio=true;x.Receiver=true;
                if(phones!=null && phones.Key==group.Key)x.SetPower(phones);
            }else if(n.Id.Contains("VID_046D&PID_C539") || n.Id.Contains("VID_36B0&PID_3002")){
                bool mouse=n.Id.Contains("VID_046D");
                x.Kind=mouse?"鼠标":"键盘";x.Name=mouse?"罗技 LIGHTSPEED":"无线键盘 · 36B0";
                x.Link="2.4 GHz";x.Rank=mouse?2:3;x.Receiver=true;x.Wireless=true;x.Route=mouse?3:2;
            }else if(n.Class=="Monitor"){
                x.Name=Regex.Replace(n.Name,@"^(Generic Monitor|通用监视器)\s*\((.+)\)$","$2");
                x.Rank=5;x.Link="显示接口";
            }else if(n.Class=="Bluetooth"){x.Rank=6;x.Kind="蓝牙";}
            else if(audio.Count>0){
                x.Audio=true;x.Rank=audio.Any(a=>a.Default)?4:8;
                x.Kind=Has(n.Name,"Headset") || Has(n.Name,"耳机")?"耳机":audio.All(a=>a.Role=="麦克风")?"麦克风":"音频";
                if(Generic(x.Name))x.Name=audio[0].Name;
                if(!usb && !bt)x.Link="系统音频";
            }else if(group.Any(z=>z.Class=="Keyboard") || group.Any(z=>z.Class=="Mouse")){
                bool key=group.Any(z=>z.Class=="Keyboard");x.Kind=key?"键盘":"鼠标";
                if(Generic(x.Name))x.Name=key?"标准键盘":"标准鼠标";
                x.Route=key?2:3;x.Rank=7;
            }else if(group.Any(z=>z.Class=="Camera" || z.Class=="Image"))x.Kind="影像";
            else if(group.Any(z=>z.Class=="DiskDrive")){x.Kind="存储";x.Name=group.First(z=>z.Class=="DiskDrive").Name;}
            if(audio.Count>0){
                x.Endpoints=audio;x.Channels=audio.Select(Item.Channel).ToList();x.Default=audio.Any(z=>z.Default);
                if(x.Note=="")x.Note=String.Join(" · ",x.Channels.Take(2).ToArray());
            }
            var power=group.FirstOrDefault(z=>z.Power>=0);
            if(x.Value<0 && power!=null){x.Value=power.Power;x.Level=power.Power+"%";x.Source="Windows 电量属性";}
            c.Main.Add(x);roots.Add(group.Key);
        }
        foreach(var raw in c.All){
            raw.Pin=pins.Count>0 && pins.Contains(Item.Fingerprint(raw.Id));
            if(raw.Pin && !c.Main.Any(existing=>existing.Id==raw.Id))c.Main.Add(raw);
        }
        foreach(var row in c.Main){
            row.Pin=pins.Contains(Item.Fingerprint(row.Id));
            if(row.Low && !c.Issues.Any(v=>v.Id==row.Id))c.Issues.Add(row);
        }
        c.Main=c.Main.OrderByDescending(x=>x.Pin).ThenBy(x=>x.Rank).ThenBy(x=>x.Name).ToList();
        c.Sound=c.Sound.OrderByDescending(x=>x.Default).ThenBy(x=>x.Kind).ThenBy(x=>x.Name).ToList();
        c.All=c.All.OrderBy(x=>x.Kind).ThenBy(x=>x.Name).ToList();
        c.Issues=c.Issues.OrderByDescending(x=>x.Low).ThenBy(x=>x.Error).ThenBy(x=>x.Name).ToList();
        return c;
    }
}
}
