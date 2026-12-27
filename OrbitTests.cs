using System;
using System.Drawing;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Windows.Forms;
namespace PadWatch {
public partial class MonitorForm {
    static void Require(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);}
    void CaptureOverview(string name){
        using(var image=new Bitmap(W,H)){
            using(var g=Graphics.FromImage(image))Render(g,1);
            image.Save(name+".png",System.Drawing.Imaging.ImageFormat.Png);
        }
    }
    [STAThread]static int Main(){
        Application.EnableVisualStyles();
        string file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Guid.NewGuid().ToString("N")+".txt");
        try{
            byte[] a=new byte[64];a[0]=204;a[1]=18;a[2]=7;a[5]=255;a[6]=170;
            Require(Device.DeltaValue(a,7)==-2,"Delta II standby signature");
            a[5]=0;a[6]=83;Require(Device.DeltaValue(a,7)==83 && Device.DeltaValue(a,8)<0,"battery report with matching key");
            a[6]=125;Require(Device.DeltaValue(a,7)==-1 && Device.DeltaValue(new byte[5],7)<0,"invalid level or length");
            a[2]=8;a[5]=1;Require(Device.DeltaValue(a,8)==1,"explicit charging");
            a[5]=0;Require(Device.DeltaValue(a,8)==0,"discharging");
            a[5]=2;Require(Device.DeltaValue(a,8)<0,"unknown charge state");
            using(var w=new MonitorForm(null)){
                w.pinsFile=file;w.motion=false;w.focused=true;w.HomeTab();
                Require(w.overview && !w.desk && w.Hit(78-Rail,118)==400,"opens on overview");
                const string audio=@"USB\VID_0B05&PID_1AFA\TEST",kb=@"USB\VID_36B0&PID_3002\TEST",mouse=@"USB\VID_046D&PID_C539\TEST";
                w.nodes.Add(new Node{Root=audio,Id=audio,Name="Demo headset",Class="USB",Link="USB"});
                w.nodes.Add(new Node{Root=audio,Id="ep1",Name="耳机 (ROG Delta II)",Class="AudioEndpoint",Role="输出",Audio="45%",Volume=45,Link="USB"});
                w.nodes.Add(new Node{Root=audio,Id="ep2",Name="麦克风 (ROG Delta II)",Class="AudioEndpoint",Role="麦克风",Audio="静音",Volume=72,Muted=true,Link="USB",Default=true});
                w.nodes.Add(new Node{Root=kb,Id=kb,Name="Keyboard receiver",Class="USB",Link="USB"});
                w.nodes.Add(new Node{Root=mouse,Id=mouse,Name="Mouse receiver",Class="USB",Link="USB"});
                w.nodes.Add(new Node{Root="display",Id="display",Name="Generic Monitor (Studio 27)",Class="Monitor"});
                w.nodes.Add(new Node{Root="speakers",Id="speakers",Name="桌面扬声器",Class="AudioEndpoint",Role="输出",Default=true,Audio="32%"});
                w.nodes.Add(new Node{Root="capture",Id="capture",Name="Studio Camera",Class="Camera",Link="USB"});
                w.nodes.Add(new Node{Root="audio",Id="audio",Name="虚拟通道",Class="AudioEndpoint",Role="输出",Audio="70%"});
                w.nodes.Add(new Node{Root="storage",Id="storage",Name="Portable SSD",Class="DiskDrive",Link="USB"});
                w.nodes.Add(new Node{Root="test",Id="test",Name="Test",Class="System"});
                w.delta=new DeskDevice{Key=audio,Link="2.4 GHz",Percent=83,Source="耳机上报",State=0};
                w.gear.Add(new DeskDevice{Key=mouse,Name="罗技 G Pro Wireless",Mouse=true,Link="2.4 GHz",Percent=68,Millivolts=3910,State=0});
                w.gear.Add(new DeskDevice{Key=kb,Name="PMO Wave75",Link="2.4 GHz",Percent=18,Source="键盘上报"});
                var pad=new Item{Name="黑武士 5 Pro",Id="pad",Kind="手柄",Route=1,Rank=0,Class="VID_37D7&PID_2401"};
                ApplyPad(pad,new Reading{Link="2.4 GHz 接收器",Power=0,Bars=4,OK=true});
                w.pads.Add(pad);w.stamp="09:42:18";w.Rebuild();
                Require(w.catalog.Main.Count==8 && w.catalog.Sound.Count==4 && w.catalog.All.Count==11,"separate grouped and full counts");
                Require(w.catalog.Main.Count(v=>v.Id==audio)==1 && w.catalog.Main[1].Channels.Count==2,"headphone and microphone share a device");
                Require(w.catalog.Issues.Count==1 && w.catalog.Issues[0].Low,"low battery");
                Require(w.catalog.Filter(1,"").Count==4 && w.catalog.Filter(0,"rog").Count==1,"wireless filter and search");
                w.CaptureOverview("overview");
                w.OverviewClick(w.Hit(122,275));
                Require(w.openId==audio,"detail panel");
                w.CaptureOverview("overview-detail");
                w.OverviewClick(461);
                Require(w.catalog.Main.First().Id==audio && File.Exists(file) && !File.ReadAllText(file).Contains("VID"),"persistent pin without raw identifier");
                w.ChangeFilter(4);w.query.Text="虚拟";Require(w.visibleItems.Count==1,"find virtual device");
                w.OpenPanel(w.visibleItems[0]);w.OverviewClick(461);
                Require(w.catalog.Main.Any(x=>x.Id=="audio" && x.Pin),"pin a virtual endpoint");
                w.query.Clear();w.PageBy(1);Require(w.scrollY==w.MaximumScroll && w.scrollY>0,"keyboard scroll");
                w.nodes.RemoveAll(n=>n.Root==audio);w.Rebuild();
                Require(!w.catalog.Main.Any(x=>x.Id==audio),"unplug removes stale status");
                w.nodes.Add(new Node{Id="bad",Root="bad",Error=10,Class="Bluetooth",Name="Test adapter"});w.Rebuild();
                Require(w.catalog.Issues.Any(x=>x.Error==10 && x.Why.Contains("启动")),"device issue diagnosis");
                w.SetFocusState(false);w.ShowDesk(true);Require(w.desk && !w.overview,"keyboard view");
                w.ShowDesk(false);Require(!w.desk && !w.overview,"controller view");
                w.HomeTab();w.SetFocusState(false);w.Tick();Require(!w.inventoryBusy && !w.deltaBusy,"paused in background");
                w.timer.Stop();
            }
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
        finally{if(File.Exists(file))File.Delete(file);}
    }
}
}
