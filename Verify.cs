using System;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Threading;
using System.Diagnostics;
namespace PadWatch{
public partial class MonitorForm{
 static void Check(bool yes){if(!yes)throw new Exception("assert failed");}
 sealed class Fake:Device.IWire{
    public byte active=1;public byte[][] slots=new byte[4][];public byte[] pending;
    public int saves,writes,index;public bool interrupt;public bool corrupt; public bool missing;public bool noSwitch;
    public Fake(Profile sample){for(int i=0;i<4;i++)slots[i]=(byte[])sample.Data.Clone();}
    public void Send(byte cmd,params byte[] args){
        byte[] b=Device.Frame(cmd,args);
        Check(b.Length==33 && (byte)b.Skip(3).Take(b[4]).Sum(x=>(int)x)==b[3+b[4]]);
        if(cmd==162 && !noSwitch)active=args[0];
        if(cmd==163)index=0;
        if(cmd==164){pending=new byte[840];writes++;}
        if(cmd==165){
            if(interrupt && args[0]==12){interrupt=false;throw new IOException("中途失败");}
            Array.Copy(args,1,pending,args[0]*20,20);
        }
        if(cmd==166){saves++;slots[active]=pending;if(corrupt){corrupt=false;slots[active][Profile.At(2)]=255;}}
    }
    public byte[] Next(byte cmd,int timeout){
        byte[] b=new byte[33];b[3]=cmd;b[4]=1;
        if(cmd==161){
            b[6]=active;
            for(int i=0;i<4;i++)Array.Copy(slots[i],225,b,7+i*2,2);
        }
        if(cmd==163){b[4]=42;b[5]=(byte)(missing?0:index);b[6]=active;Array.Copy(slots[active],index++*20,b,7,20);}
        return b;
    }
 }
 static bool Fails(Action act){try{act();return false;}catch(IOException){return true;}}
 void Snap(string path){
    using(Bitmap b=new Bitmap(W,H)){using(Graphics g=Graphics.FromImage(b)){Render(g,1);}b.Save(path+".png",System.Drawing.Imaging.ImageFormat.Png);}
 }
 [STAThread]static void Main(){
    try{Run();Console.WriteLine("PASS");}catch(Exception ex){Console.WriteLine(ex);Environment.ExitCode=1;}
 }
 static void Run(){
    Application.EnableVisualStyles();byte[] bytes=new byte[840];bytes[0]=2;bytes[1]=3;bytes[225]=25;bytes[226]=154;
    for(int k=0;k<24;k++)bytes[Profile.At(k)]=255;
    bytes[Profile.At(0)]=11;bytes[Profile.At(1)]=14;
    Profile actual=new Profile(1,bytes,39449);
    Console.WriteLine("Simulated profile "+(actual.Slot+1)+" "+BitConverter.ToString(actual.Keys));
    using(var w=new MonitorForm(null)){
        w.SetFocusState(true);
        w.SelectPad(new Controller{Name="黑武士 5 Pro",VendorPort=true,Standard=true,Vendor=0x37d7,Product=0x2401,Slot=0});
        w.hasInput=true;w.Receive(new Reading{OK=true,Stamp=DateTime.Now,Firmware="7.1.5.4",Bars=4,Power=1,Link="USB 有线"});
        Check(w.CanMap);w.devices.Add(w.active);w.aliases=new string[]{"竞速","动作","射击",""};w.Snap("v2home");w.editing=true;w.profile=actual;w.draft=(byte[])actual.Keys.Clone();
        w.notice="配置 "+(actual.Slot+1)+" 已读取。  切换配置会立即影响手柄。";w.OnPhysical(0);w.Snap("v2edit");w.LoadDraft(StarterNames[0],Starters[0]);Check(w.Dirty && w.draft.Take(8).SequenceEqual(Starters[0]));w.EditorClick(53);Check(!w.Dirty);
        for(int id=0;id<24;id++)Check(Profile.At(Profile.Source(id))==13+id*3);
        w.OnPhysical(1<<20);w.Snap("v2first");Check(w.pending==2);
        w.OnPhysical((1<<20)|16);Check(w.pending==2 && w.draft[2]==255);w.OnPhysical(0);
        w.OnPhysical(16);Check(w.draft[2]==4);w.OnPhysical(0);
        w.OnPhysical(1<<22);w.OnPhysical(0);w.OnPhysical(1<<18);w.OnPhysical(0);Check(w.pending==4);
        w.OnPhysical(1<<11);Check(w.draft[4]==11 && w.draft[2]==4 && w.pending<0);w.Snap("v2draft");w.OnPhysical(0);
        w.EditorClick(57);w.EditorClick(w.EditorHit(360,303));w.EditorClick(w.EditorHit(515,253));Check(!w.autoMode && w.selected==7 && w.draft[7]==4);
        w.OnPhysical(1<<19);w.OnPhysical(0);Check(w.pending<0);
        w.EditorClick(56);w.OnPhysical(1<<4);w.OnPhysical(0);w.OnPhysical(1<<5);w.OnPhysical(0);Check(w.draft[12]==5);
        byte[] raw=new byte[33];raw[14]=1;raw[16]=100;Check(Device.PhysicalMask(raw,0)==(1<<16 | 1<<12));
        w.EditorClick(53);Check(!w.Dirty);
        foreach(Zone z in zones)Check(w.DiagramHit(z.x,z.y)==100+z.id);
        w.EditorClick(w.EditorHit(591,318));w.EditorClick(w.EditorHit(328,323));
        Check(w.draft[0]==4);w.EditorClick(125);Check(!w.Dirty);
        w.SetFocusState(false);w.nextCheck=0;for(int i=0;i<20;i++)w.Tick();Check(!w.checking && !w.hasInput && w.nextCheck==0);
        w.editing=false;w.Snap("v2paused");
    }
    var f=new Fake(actual);var s=new Device.Session(f);
    for(int i=0;i<4;i++){s.Switch(i);Check(s.Read(i).Slot==i);}
    f.noSwitch=true;Check(Fails(()=>s.Switch(1)));f.noSwitch=false;
    s.Switch(1);f.missing=true;Check(Fails(()=>s.Read(1)));f.missing=false;
    byte[] changes=(byte[])actual.Keys.Clone();
    for(int i=0;i<24;i++)changes[i]=(byte)((i+2)%16);
    string key=DateTime.Now.ToString("HHmmssfff");
    Presets.Export(key,changes);Check(Presets.Read(Presets.List(false,1).First(k=>k.Contains(key)),false).SequenceEqual(changes));
    Check(Fails(()=>Presets.Export(key,changes)));
    Check(Fails(()=>s.Save(actual,changes,x=>{throw new IOException();})) && f.writes==0);
    f.slots[1][502]=3;Check(Fails(()=>s.Save(actual,changes,Presets.Backup)) && f.writes==0);f.slots[1][502]=actual.Data[502];
    var file=Presets.Backup(actual);
    Check(Presets.Read(file,true).SequenceEqual(actual.Keys));
    f.interrupt=true;Check(Fails(()=>s.Save(actual,changes,x=>file)) && f.saves==0);
    f.corrupt=true;Check(Fails(()=>s.Save(actual,changes,x=>file)) && f.saves==2 && s.Read(1).Data.SequenceEqual(actual.Data));
    Profile result=s.Save(actual,changes,x=>file);
    Check(result.Keys.SequenceEqual(changes) && f.saves==3);
    for(int i=0;i<840;i++)if(i!=225 && i!=226 && !Enumerable.Range(0,24).Any(j=>Profile.At(j)==i))Check(actual.Data[i]==result.Data[i]);
    Check(f.slots[0].SequenceEqual(actual.Data) && f.slots[2].SequenceEqual(actual.Data) && f.slots[3].SequenceEqual(actual.Data));
    Check(Fails(()=>Device.Frame(0xff)));
    Console.WriteLine("4 slots | 24 keys, physical pairs and manual mode | presets | missing packet | switch refusal | backup failure | rollback | stale data | byte verification | focus pause");
 }
}
}


