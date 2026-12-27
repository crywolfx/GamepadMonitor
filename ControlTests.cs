using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
namespace PadWatch {
public partial class MonitorForm {
    static void CheckUI(bool ok,string label){
        if(!ok)throw new Exception(label);
        Console.WriteLine("PASS "+label);
    }
    // Only synthetic devices. No elevation, input injection, or hardware changes.
    [STAThread]static int Main(){
        Application.EnableVisualStyles();
        try{
            const string id=@"USB\VID_1234&PID_5678\DEMO";
            var device=new Item{Id=id,Class="Bluetooth",Kind="蓝牙",Error=10,Name="蓝牙适配器",Link="USB"};
            CheckUI(Maintenance.Primary(device)==Command.Restart,"code 10 offers scoped restart");
            CheckUI(Maintenance.Arguments(Command.Restart,id)=="/restart-device \""+id+"\"" &&
                Maintenance.Arguments(Command.Scan,id)=="/scan-devices /instanceid \""+id+"\"","scoped hardware commands");
            CheckUI(!Maintenance.Valid(id+"\" /force") && !Maintenance.Valid(id+"\n") && !Maintenance.Valid("") &&
                Maintenance.DriverEntry(new[]{"--update-driver","!!"})==87,"reject malformed targets");
            device.Error=43;
            CheckUI(Maintenance.Primary(device)==Command.Restart && Actions(device,true).Length==8,"code 43 recovery actions");
            device.Error=22;
            CheckUI(Maintenance.Primary(device)==Command.Enable && !Actions(device,true).Contains(Command.Disable),"enable a disabled adapter");
            device.Class="Keyboard";
            CheckUI(Maintenance.CanEnable(device) && !Maintenance.CanCycle(device),"keyboard recovery without disabling input");
            device.Class="System";device.Error=10;
            CheckUI(!Actions(device,true).Contains(Command.Disable) && Maintenance.Primary(device)==Command.Properties,"critical node protection");
            device.Error=28;
            CheckUI(Actions(device,false)[0]==Command.Driver && Actions(device,false).Contains(Command.Optional),"missing driver recovery");
            CheckUI(Maintenance.Result(Command.Restart,0,10,10).Contains("仍") && Maintenance.Result(Command.Restart,0,10,0).Contains("复检通过"),"recovery requires a new status");
            CheckUI(Maintenance.Result(Command.Driver,1223,28,0).Contains("取消") && Maintenance.Result(Command.Enable,0,22,-1).Contains("无法确认"),"cancellation and missing device");
            CheckUI(DeviceControls.Change(20,1,1,20)==20 && DeviceControls.Change(0,-1,0,31)==0,"system setting bounds");
            using(var w=new MonitorForm(null)){
                w.motion=false;w.focused=true;w.HomeTab();
                w.nodes.Add(new Node{Id=id,Root=id,Name="蓝牙适配器",Class="Bluetooth",Link="USB",Error=10});
                w.nodes.Add(new Node{Id=@"PCI\VEN_1111&DEV_2222\DEMO",Name="网络控制器",Class="其他",Error=28});
                w.Rebuild();w.ChangeFilter(3);w.stamp="09:42:18";
                w.OverviewClick(w.Hit(64,221));
                CheckUI(w.SelectedRow.Id==id && w.Hit(530,320)==470,"problem row opens suggested action");
                using(var img=new Bitmap(w.ClientSize.Width,w.ClientSize.Height))
                using(var g=Graphics.FromImage(img)){
                    w.PaintDashboard(g);var cached=w.pageCache;var panel=w.drawerCache;
                    CheckUI(cached!=null && panel!=null,"first paint caches both layers");
                    img.Save("repair.png",System.Drawing.Imaging.ImageFormat.Png);
                    w.PaintDashboard(g);
                    CheckUI(cached==w.pageCache && panel==w.drawerCache,"repeat paint retains layers");
                    w.OverviewClick(w.Hit(523,418));
                    CheckUI(w.managing && w.Hit(754,260)==471 && w.Hit(753,398)==477,"all eight advanced actions reachable");
                    w.OverviewClick(w.Hit(743,562));CheckUI(!w.managing,"return from repair page");
                    w.motion=true;w.drawerTime=-900;w.ClosePanel();
                    CheckUI(w.leavingPanel,"animated close");
                    w.ChangeFilter(4);w.PaintDashboard(g);
                    CheckUI(!w.leavingPanel && w.openId=="","rapid filter switches clear the overlay");
                    var ep=new Item{Audio=true,Kind="音频",Id=@"SWD\MMDEVAPI\DEMO"};
                    ep.Endpoints.Add(new Node{Volume=80});ep.Endpoints.Add(new Node{Volume=22});
                    w.visibleItems.Add(ep);w.OpenPanel(ep);w.drawerTime=-900;
                    CheckUI(w.Hit(719,235)==481 && w.Hit(835,290)==485 && w.Hit(688,288)==483,"endpoint-specific volume and mute hits");
                    w.controlBusy=true;
                    CheckUI(w.Hit(719,235)==0 && w.Hit(520,364)==0,"prevent duplicate commands");w.controlBusy=false;
                    w.ClosePanel();w.OpenPanel(w.visibleItems.First(x=>x.Id==id));w.nodes[0].Error=0;w.Rebuild();
                    CheckUI(w.SelectedRow.Error==0 && w.Hit(540,317)==0,"rebuild replaces stale repair actions");
                    w.nodes.RemoveAt(0);w.Rebuild();CheckUI(w.openId=="","unplug closes active controls");
                    w.ReleaseFrames();CheckUI(w.pageCache==null && w.drawerCache==null,"release cached bitmaps");
                }
                w.OnMouseDown(new MouseEventArgs(MouseButtons.Left,1,(int)(872*w.zoom),(int)(25*w.zoom),0));
                CheckUI(!w.IsDisposed && !w.closing && !w.Visible && w.tray.ContextMenuStrip.Items.Cast<ToolStripItem>().Any(m=>m.Text=="退出星枢"),"close button keeps tray exit available");
                w.timer.Stop();
            }
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
}
