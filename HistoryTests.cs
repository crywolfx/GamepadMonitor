using System;
using System.Drawing;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.Windows.Forms;

namespace PadWatch {
public partial class MonitorForm {
    static void ExpectEdit(bool ok,string message){
        if(!ok)throw new Exception(message);
        Console.WriteLine("PASS "+message);
    }
    void WaitForEdits(){
        var timer=Stopwatch.StartNew();
        while((controlBusy || replaying) && timer.ElapsedMilliseconds<4000){Application.DoEvents();Thread.Sleep(5);}
        if(controlBusy || replaying)throw new Exception("history worker timeout");
    }
    static Profile SampleSlot(){
        var data=new byte[840];data[0]=2;data[1]=3;
        for(int i=0;i<24;i++)data[Profile.At(i)]=255;
        return new Profile(0,data,1);
    }
    [STAThread]static int Main(){
        Application.EnableVisualStyles();
        string prefix=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Guid.NewGuid().ToString("N"));
        string path=prefix+".names",macro=prefix+".macros",marker=prefix+".lock",pinned=prefix+".pins";
        try{
            using(var w=new MonitorForm(null)){
                w.lockPath=marker;w.pinsFile=pinned;w.aliases=SlotNames.Defaults();w.macros.Clear();w.pins.Clear();
                w.motion=false;w.focused=true;w.HomeTab();
                ExpectEdit(w.Hit(639,24)==501 && w.Hit(46,23)==502 && w.Hit(132,23)==503 && w.Hit(204,23)==504,"history and lock toolbar targets");
                var device=new Item{Id=@"HID\DEMO\01",Name="Demo",Kind="鼠标"};
                w.FlipPin(device);w.SetAliases(new[]{"A","","",""},path);
                w.SetAliases(new[]{"B","","",""},path);
                w.OnKeyDown(new KeyEventArgs(Keys.Control|Keys.Z));
                ExpectEdit(w.aliases[0]=="A" && SlotNames.Read(path)[0]=="A","keyboard undo persists aliases");
                w.OnKeyDown(new KeyEventArgs(Keys.Control|Keys.Shift|Keys.Z));
                ExpectEdit(w.aliases[0]=="B","redo shortcut");
                w.Step(false,3);
                ExpectEdit(w.pins.Count==0 && !File.ReadAllText(pinned).Contains(Item.Fingerprint(device.Id)) && w.aliases[0]=="","three-step undo across settings");
                w.Step(true,3);
                ExpectEdit(w.pins.Count==1 && w.aliases[0]=="B","multi-step redo");
                w.Step(false);w.SetAliases(new[]{"C","","",""},path);
                ExpectEdit(w.future.Count==0 && w.past.Count==3,"branch discards redo");
                w.SetAliases(new[]{"C","","",""},path);
                ExpectEdit(w.past.Count==3,"no-op does not consume a step");
                var m=new Macro{Name="Demo",Trigger=117,Steps=new List<int>{65},Delays=new List<int>{100}};
                w.CommitMacros(new List<Macro>{m},"new",macro);w.CommitMacros(new List<Macro>(),"delete",macro);
                w.Step(false);
                ExpectEdit(Macro.Load(macro).Single().Name=="Demo" && !w.engine.Enabled,"restore removed macro without enabling it");
                w.Step(false);w.Step(true,2);
                ExpectEdit(Macro.Load(macro).Count==0,"redo macro creation and removal");
                using(var f=new MacroEditor(m,new List<Macro>())){
                    f.Change(0);f.Change(2);f.ReplaySteps(false);
                    ExpectEdit(f.Result.Steps.Count==2,"macro step deletion undo");
                    f.ReplaySteps(false);f.ReplaySteps(true);f.ReplaySteps(true);
                    ExpectEdit(f.Result.Steps.Count==1 && f.Result.Delays.Count==1,"macro editor undo and redo preserve delay pairs");
                }
                w.overview=false;w.editing=true;w.profile=SampleSlot();w.draft=(byte[])w.profile.Keys.Clone();
                int prior=w.past.Count;
                w.EditorClick(30);var one=(byte[])w.draft.Clone();w.EditorClick(71);w.EditorClick(31);
                var two=(byte[])w.draft.Clone();w.Step(false);
                ExpectEdit(one.SequenceEqual(w.draft) && !two.SequenceEqual(one),"manual mapping advances one step");
                w.Step(true);w.EditorClick(53);w.Step(false);
                ExpectEdit(w.draft.SequenceEqual(two),"reset draft is reversible");
                w.EditorClick(56);w.ClickPhysical(16);w.ClickPhysical(7);w.Step(false);
                ExpectEdit(w.draft.SequenceEqual(two) && w.pending<0,"physical pair undo");
                w.SaveLock(true);int count=w.past.Count;
                w.configLocked=false;w.ReadLock();ExpectEdit(w.configLocked,"lock persists after reload");
                w.Step(false);w.EditorClick(53);w.ClickPhysical(16);w.ClickPhysical(8);
                w.SetAliases(new[]{"D","","",""},path);w.FlipPin(device);w.CommitMacros(new List<Macro>{m},"blocked",macro);
                ExpectEdit(w.draft.SequenceEqual(two) && w.past.Count==count && w.aliases[0]=="C" && w.pins.Count==1 && w.macros.Count==0,"locked writes and history are blocked");
                w.QuickRepair(null);w.EnableMacros();w.StartAction(1,false,true);
                ExpectEdit(!w.controlBusy && !w.engine.Enabled && !w.busy,"repair, macro enable and tray switching blocked");
                using(var b=new Bitmap(W,H)){
                    using(var g=Graphics.FromImage(b))w.Render(g,1);
                    b.Save("locked.png",System.Drawing.Imaging.ImageFormat.Png);
                }
                w.SaveLock(false);w.ForgetDraft();
                ExpectEdit(w.past.Count==prior && !w.future.Any(x=>x.Draft),"draft history isolated from the next slot");
                w.editing=false;w.profile=null;w.draft=null;w.HomeTab();
                int state=7;Func<int,int> simulated=value=>{if(value>=0)state=value;return state;};
                w.ApplyTuning(device,0,10,simulated,"test",false);w.WaitForEdits();
                w.ApplyTuning(device,0,16,simulated,"test",false);w.WaitForEdits();
                w.Step(false,2);w.WaitForEdits();
                ExpectEdit(state==7,"asynchronous multi-step undo");
                w.Step(true,2);w.WaitForEdits();
                ExpectEdit(state==16,"asynchronous multi-step redo");
                state=12;count=w.past.Count;w.Step(false);w.WaitForEdits();
                ExpectEdit(state==12 && w.past.Count==count && w.failed!=null,"external edits are not overwritten");
                for(int i=0;i<64;i++)w.Remember("step "+i,r=>{});
                ExpectEdit(w.past.Count==50 && w.past[0].Label=="step 14","history capped at fifty steps");
                w.timer.Stop();
            }
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
        finally{foreach(string file in new[]{path,macro,marker,pinned})if(File.Exists(file))File.Delete(file);}
    }
}
}
