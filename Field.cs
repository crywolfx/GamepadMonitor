using System;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Threading;
namespace PadWatch {
public partial class MonitorForm{
    void ScreenTest(string id){
        using(Bitmap b=new Bitmap(W,H)){using(Graphics g=Graphics.FromImage(b))Render(g,1);b.Save(id+".png",System.Drawing.Imaging.ImageFormat.Png);}
    }
    static Controller FakeVader(string path,bool gamepad){return new Controller{Key=path,Vendor=0x37d7,Product=0x2401,Path=path,Standard=gamepad,Name="黑武士 5 Pro"};}
    static void Require(bool b,string title){if(!b)throw new Exception(title);Console.WriteLine("PASS "+title);}
    [STAThread]static void Main(){
        Application.EnableVisualStyles();
        var primary=FakeVader("XInput#0",true);
        var x=FakeVader("0",true);x.Slot=0;
        var result=Hub.Merge(new List<Controller>{primary,FakeVader("HID#VID_37D7&PID_2401&MI_01",false),FakeVader("HID#VID_37D7&PID_2401&MI_03",false)},new List<Controller>{x},true,true);
        Require(result.Count==1 && result[0].VendorPort && result[0].Slot==0,"composite HID and XInput merged");
        var other=FakeVader("XInput#1",true);
        result=Hub.Merge(new List<Controller>{FakeVader("XInput#0",true),other},new List<Controller>(),false,true);
        Require(result.Count==2 && !result.Any(z=>z.VendorPort),"two real input endpoints remain distinct");
        using(var w=new MonitorForm(null)){
            w.Opacity=0;w.ShowInTaskbar=false;
            w.SetFocusState(true);
            w.OpenEditor();Require(w.mapInfo && w.picker && !w.editing,"offline mapping help opens");
            w.ScreenTest("why");w.PickerClick(201);
            int n=0,phase=0;
            var t=new System.Windows.Forms.Timer(){Interval=250};
            t.Tick+=delegate{
                n++;
                if(n>90){
                    t.Stop();Console.WriteLine("TIMEOUT "+w.Text+" "+w.notice+" "+w.entryMessage);Environment.ExitCode=1;w.Close();return;
                }
                if(phase==0 && w.CanMap && w.hasInput){
                    Require(w.devices.Count==1 && w.active.VendorPort && w.slot==0,"one physical Vader, correct input + battery provider");
                    Console.WriteLine("LIVE "+w.Text);
                    w.ScreenTest("field");
                    Require(w.Hit(666,98)==7,"visible mapping button hit");
                    w.OpenEditor();phase++;
                }else if(phase==1 && w.ready && w.profile!=null){
                    Require(!w.Dirty && w.autoMode && w.editing,"physical mapping read and raw entry ready");
                    Console.WriteLine("Slot "+(w.profile.Slot+1));w.ScreenTest("fieldEditor");
                    w.LeaveEditor();phase++;
                }else if(phase==2 && !w.streamRunning && !w.checking && w.history.Count>=2){
                    Console.WriteLine("AFTER "+w.Text);Require(w.current.OK && w.current.Bars>=0 && w.CanMap,"returned to battery display");
                    w.SetFocusState(false);w.ScreenTest("fieldPaused");phase++;
                    t.Stop();w.Close();
                }
            };
            t.Start();Application.Run(w);
        }
    }
}
}

