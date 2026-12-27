using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace PadWatch {
public partial class MonitorForm {
    static void VerifyUpdate(bool condition,string name){
        if(!condition)throw new Exception(name);
        Console.WriteLine("PASS "+name);
    }
    static OrbitRelease Json(string value){
        using(var s=new MemoryStream(Encoding.UTF8.GetBytes(value)))return OrbitRelease.Parse(s);
    }
    [STAThread]static int Main(){
        string folder=Path.Combine(OrbitSwap.Dir,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try{
            string json=@"{""tag_name"":""v8.1.12"",""draft"":false,""prerelease"":false,""assets"":[{""name"":""Orbit.exe"",""state"":""uploaded"",""size"":3500000,""digest"":""sha256:"+new string('a',64)+@""",""browser_download_url"":""https://github.com/crywolfx/GamepadMonitor/releases/download/v8.1.12/Orbit.exe""}]}";
            VerifyUpdate(Json(json).Version==new Version(8,1,12,0),"numeric GitHub version");
            foreach(var test in new[]{"github.com","sha256:","v8.1.12","3500000","false"}){
                bool rejected=false;
                try{Json(json.Replace(test,test=="false"?"true":test=="3500000"?"100":"invalid"));}catch{rejected=true;}
                VerifyUpdate(rejected,"reject invalid release "+test);
            }
            string old=Path.Combine(folder,"Orbit.exe"),stage=Path.Combine(folder,"stage"),macro=Path.Combine(folder,"macros.tsv");
            File.WriteAllText(old,"old");File.WriteAllText(stage,"new");File.WriteAllText(macro,"config");
            try{OrbitSwap.Replace(stage,old,()=>false);}catch(IOException){}
            VerifyUpdate(File.ReadAllText(old)=="old" && File.ReadAllText(macro)=="config","failed launch restores old version");
            OrbitSwap.Replace(stage,old,()=>true);
            VerifyUpdate(File.ReadAllText(old)=="new" && File.ReadAllText(macro)=="config" && Directory.GetFiles(folder).Length==3,"replacement keeps settings and removes old executable");
            var r=Json(json);r.Binary.size=3;
            bool fail=false;try{r.Verify(old);}catch(InvalidDataException){fail=true;}
            VerifyUpdate(fail,"reject tampered binary");
            using(var w=new MonitorForm(null)){
                VerifyUpdate(w.Hit(42-Rail,504)==506 && w.UpdateLabel=="检查更新","sidebar check for updates");
                w.offered=r;
                VerifyUpdate(w.UpdateLabel.Contains("8.1.12"),"update badge");
                w.configLocked=true;VerifyUpdate(!w.SafeToUpdate(),"lock inhibits install");
                w.configLocked=false;
                w.localSource=2;VerifyUpdate(!w.SafeToUpdate(),"pending input prevents replacement");
            }
            var h=new Hub{Extras=1<<17,Hat=2,Buttons=1UL<<63};
            var sample=new Pad{Buttons=4096,LT=168,LX=31000};
            var map=new Dictionary<int,int>{{0,1},{1,0},{6,7},{19,4}};
            var p=PadMap.Translate(sample,h,map);
            VerifyUpdate(p.Buttons==(8192|256) && p.LT==0 && p.RT==168 && p.LX==31000,"swap, paddle and trigger remap without cascade");
            VerifyUpdate(PadMap.Down(95,p,h) && PadMap.Down(97,p,h),"raw button 64 and first hat");
            var log=new List<MacroEngine.Input>();
            using(var output=new PadOutput{Rules=new Dictionary<int,int>{{0,321},{1,321},{2,257}}}){
                output.Sender.Deliver=items=>{log.AddRange(items);return (uint)items.Length;};
                output.Sender.Held=k=>false;
                output.Emit(new Pad(),(IntPtr)1);output.Emit(sample,(IntPtr)1);output.Emit(sample,(IntPtr)1);
                output.Emit(new Pad{Buttons=8192},(IntPtr)1);
                VerifyUpdate(log.Count==1 && log[0].vk==65,"shared keyboard target held once");
                output.Emit(sample,(IntPtr)2);
                VerifyUpdate(log.Count==2 && log[1].keyFlags==2,"release on focus switch, no replay");
                output.Emit(new Pad(),(IntPtr)2);output.Emit(new Pad{Buttons=16384},(IntPtr)2);
            }
            VerifyUpdate(log.Count==4 && log[2].mouseFlags==2 && log[3].mouseFlags==4,"release mouse on output stop");
            return 0;
        }catch(Exception e){Console.WriteLine(e);return 1;}
        finally{foreach(string file in Directory.GetFiles(folder))File.Delete(file);Directory.Delete(folder);}
    }
}
}
