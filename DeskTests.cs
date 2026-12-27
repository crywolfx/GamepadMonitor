using System;
using System.Linq;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Runtime.InteropServices;
namespace PadWatch {
public partial class MonitorForm {
    static void Expect(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);}
    static bool Reject(Action fn){try{fn();return false;}catch(InvalidDataException){return true;}}
    static Macro Example(string label,int trigger,int[] keys,int count){
        return new Macro{Name=label,Trigger=trigger,Steps=keys.ToList(),Delays=keys.Select(k=>100).ToList(),Repeat=count};
    }
    [STAThread]static int Main(){
        var path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Guid.NewGuid()+".tsv");
        try{
            Application.EnableVisualStyles();
            byte[] data=new byte[33];data[1]=170;data[2]=48;data[8]=85;data[9]=84;
            var k=new DeskDevice{Name="PMO Wave75",Link="2.4 GHz",Path="keyboard"};
            var model=new DeskDevice();
            var info=new byte[33];info[1]=170;info[2]=18;info[8]=85;info[9]=170;info[10]=187;info[11]=176;info[12]=54;info[13]=9;info[14]=48;
            model.Identify(info);Expect(model.Name=="PMO Wave75","paired keyboard identity");
            Expect(k.ParseRdm(data,false) && k.Percent==84 && k.State==-1,"PMO status without assumed charging");
            data[9]=255;Expect(!k.ParseRdm(data,false),"invalid percentage");
            data[9]=2;data[8]=15;Expect(!k.ParseRdm(data,false),"PMO failure");
            data[1]=8;data[2]=0;data[3]=7;data[4]=61;
            Expect(new DeskDevice().ParseRdm(data,true),"VIA status");
            var mouse=new DeskDevice{Name="罗技 G Pro Wireless",Link="2.4 GHz",Mouse=true,Path="mouse"};
            byte[] reply=new byte[20];reply[0]=17;reply[1]=1;reply[4]=15;reply[5]=82;
            Expect(mouse.ParseLogi(reply,0x1001) && mouse.Millivolts==3922 && mouse.Percent==70 && mouse.State==0,"HID++ voltage and discharge");
            reply[6]=128;var sample=new DeskDevice();
            Expect(sample.ParseLogi(reply,0x1001) && sample.State==1,"charging indication");
            reply[6]=129;Expect(sample.ParseLogi(reply,0x1001) && sample.State==2,"charge complete");
            reply[4]=reply[5]=0;Expect(!sample.ParseLogi(reply,0x1001),"reject invalid voltage");
            var items=new List<Macro>{Example("复制并粘贴",5,new[]{579,598},1),Example("连续下滚",119,new[]{251},3),
                Example("切换标签页",6,new[]{521},1),Example("查找选中文字",512+117,new[]{579,582,598},1)};
            Macro.Save(path,items);
            var copy=Macro.Load(path);
            Expect(copy.Count==4 && copy[0].Steps.SequenceEqual(items[0].Steps) && copy[1].Repeat==3 && copy[0].Name==items[0].Name,"macro storage");
            Expect(Reject(()=>Macro.Validate(items.Concat(new[]{items[0]}).ToList())),"duplicate trigger");
            Expect(Reject(()=>Macro.Validate(new[]{Example("循环",119,new[]{119},1)})),"recursive hotkey");
            Expect(Reject(()=>Macro.Validate(new[]{Example("无效",65,new[]{70},1)})),"plain typing is not a trigger");
            Expect(Reject(()=>Macro.Validate(new[]{Example("过长",119,new int[33],1)})),"size cap");
            Expect(MacroEditor.Chord(Keys.Control|Keys.C)==579 && Macro.KeyName(579)=="Ctrl + C","chord encoding");
            var events=MacroEngine.Build(579);
            Expect(Marshal.SizeOf(typeof(MacroEngine.Input))==40 && events.Select(x=>x.vk).SequenceEqual(new ushort[]{17,67,67,17}) &&
                events.Select(x=>x.keyFlags).SequenceEqual(new[]{0,0,2,2}),"balanced keyboard events");
            Expect(MacroEngine.Build(5).Select(x=>x.mouseFlags).SequenceEqual(new[]{128,256}) && MacroEngine.Build(251)[0].data==-120 &&
                MacroEngine.Build(1)[1].mouseFlags==4,"X button, wheel, left button");
            var calls=new List<MacroEngine.Input[]>();
            IntPtr target=(IntPtr)42;
            bool held=true;
            var runner=new MacroEngine{Foreground=()=>target,Held=key=>held,Deliver=batch=>{calls.Add(batch);return (uint)batch.Length;}};
            runner.Start(items[1],target);runner.Advance();Expect(calls.Count==0,"wait for release");
            held=false;for(int i=0;i<5;i++)runner.Advance();
            Expect(calls.Count==3 && calls.All(a=>a[0].data==-120),"bounded repeat playback");
            runner.Start(items[0],target);runner.Advance();target=(IntPtr)43;runner.Advance();
            Expect(calls.Count==4 && calls.Last()[1].vk==67,"cancel playback when target changes");
            runner.Start(items[0],target);runner.Disable();runner.Advance();Expect(calls.Count==4,"manual stop");
            using(var w=new MonitorForm(null)){
                w.desk=true;w.focused=true;w.gear.Add(k);w.gear.Add(mouse);w.macros=copy;w.deskStamp="14:32:08 更新";
                Expect(!w.engine.Enabled && w.Chosen(true,false)==mouse && w.Chosen(false,false)==k && w.Hit(74-Rail,260)==301 && w.Hit(812,351)==306 && w.Hit(765,411)==320,"disabled by default and hit testing");
                using(var b=new Bitmap(W,H)){using(var g=Graphics.FromImage(b))w.Render(g,1);b.Save("desk.png",System.Drawing.Imaging.ImageFormat.Png);}
                w.SetFocusState(false);w.RefreshDesk(true);Expect(!w.scanning,"no background polling");
                using(var editor=new MacroEditor(items[0],items.Skip(1).ToList())){
                    using(var b=new Bitmap(editor.Width,editor.Height)){using(var g=Graphics.FromImage(b)){g.Clear(editor.BackColor);foreach(Control c in editor.Controls){using(var part=new Bitmap(c.Width,c.Height)){c.DrawToBitmap(part,new Rectangle(0,0,c.Width,c.Height));g.DrawImageUnscaled(part,c.Left,c.Top);}}}b.Save("edit-macro.png",System.Drawing.Imaging.ImageFormat.Png);}
                    Expect(editor.Result.Steps.Count==2,"macro editor opens populated");
                }
            }
            return 0;
        }catch(Exception ex){Console.WriteLine(ex);return 1;}finally{if(File.Exists(path))File.Delete(path);}
    }
}
}
