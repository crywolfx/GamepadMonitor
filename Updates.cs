using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace PadWatch {
[DataContract] internal class OrbitAsset {
    [DataMember] internal string name=null,state=null,digest=null,browser_download_url=null;
    [DataMember] internal long size=0;
}
[DataContract] internal class OrbitRelease {
    [DataMember(IsRequired=true)] internal string tag_name=null;
    [DataMember(IsRequired=true)] internal bool draft=false,prerelease=false;
    [DataMember(IsRequired=true)] internal OrbitAsset[] assets=null;
    internal const string Repo="crywolfx/GamepadMonitor";
    internal const string Page="https://github.com/"+Repo+"/releases";
    internal static readonly Version Current=typeof(OrbitRelease).Assembly.GetName().Version;
    internal Version Version;
    internal OrbitAsset Binary;
    internal static OrbitRelease Parse(Stream json){
        var r=(OrbitRelease)new DataContractJsonSerializer(typeof(OrbitRelease)).ReadObject(json);
        if(r==null || r.draft || r.prerelease || !Regex.IsMatch(r.tag_name??"",@"\Av\d{1,5}\.\d{1,5}\.\d{1,5}\z"))throw new InvalidDataException();
        r.Version=new Version(r.tag_name.Substring(1)+".0");
        r.Binary=r.assets.Single(a=>a.name=="Orbit.exe");
        var b=r.Binary;
        if(b.state!="uploaded" || b.size<2800000 || b.size>67108864 ||
           b.browser_download_url!=Page+"/download/"+r.tag_name+"/Orbit.exe" ||
           !Regex.IsMatch(b.digest??"",@"\Asha256:[a-fA-F0-9]{64}\z"))throw new InvalidDataException();
        return r;
    }
    static void Fetch(string url,Stream output,long limit){
        ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        for(int i=0;i<4;i++){
            var req=(HttpWebRequest)WebRequest.Create(url);
            req.UserAgent="Orbit-Windows/"+Current.ToString(3);
            req.Timeout=req.ReadWriteTimeout=20000;req.AllowAutoRedirect=false;
            req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            using(var res=(HttpWebResponse)req.GetResponse()){
                if((int)res.StatusCode>=300 && (int)res.StatusCode<400){
                    var uri=new Uri(res.ResponseUri,res.Headers["Location"]);
                    if(uri.Scheme!="https" || !uri.IsDefaultPort || uri.UserInfo!="" ||
                       !(uri.Host=="github.com" || uri.Host.EndsWith(".githubusercontent.com",StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException();
                    url=uri.AbsoluteUri;continue;
                }
                if(res.StatusCode!=HttpStatusCode.OK || res.ContentLength>limit)throw new InvalidDataException();
                using(var input=res.GetResponseStream()){
                    var buffer=new byte[65536];int n;
                    while((n=input.Read(buffer,0,buffer.Length))>0){
                        if((limit-=n)<0)throw new InvalidDataException();
                        output.Write(buffer,0,n);
                    }
                }
                return;
            }
        }
        throw new InvalidDataException();
    }
    internal static OrbitRelease Latest(){
        using(var json=new MemoryStream()){
            Fetch("https://api.github.com/repos/"+Repo+"/releases/latest",json,1048576);
            json.Position=0;return Parse(json);
        }
    }
    internal static string Hash(string path){
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
        using(var input=File.OpenRead(path))using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","");
    }
    internal void Verify(string file){
        if(new FileInfo(file).Length!=Binary.size || !String.Equals("sha256:"+Hash(file),Binary.digest,StringComparison.OrdinalIgnoreCase)
            || FileVersionInfo.GetVersionInfo(file).ProductName!="星枢 ORBIT" ||
            System.Reflection.AssemblyName.GetAssemblyName(file).Version!=Version)throw new InvalidDataException("更新包校验失败");
    }
    internal void Download(string file){
        if(Version<=Current)throw new InvalidDataException();
        using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))Fetch(Binary.browser_download_url,output,Binary.size);
        Verify(file);
    }
}
// The verified new binary coordinates replacement only after the old process exits.
internal static class OrbitSwap {
    internal static string Dir {get{return AppDomain.CurrentDomain.BaseDirectory;}}
    internal static string Stage(string id){return Path.Combine(Dir,".orbit-"+id+".exe");}
    static string Signal(string id){return @"Local\OrbitUpdate_"+id;}
    internal static bool Token(string id){return Regex.IsMatch(id,@"\A[0-9a-f]{32}\z");}
    static Process Start(string exe,string args){
        return Process.Start(new ProcessStartInfo(exe,args){WorkingDirectory=Dir,UseShellExecute=false});
    }
    internal static void Begin(string id,OrbitRelease release,bool tray){
        string stage=Stage(id);
        using(var f=File.OpenRead(stage)){
            release.Verify(stage);
            using(var gate=new EventWaitHandle(false,EventResetMode.AutoReset,Signal(id)))
            using(var child=Start(stage,(tray?"--orbit-swap-tray ":"--orbit-swap ")+id+" "+Process.GetCurrentProcess().Id)){
                if(!gate.WaitOne(8000))throw new IOException("更新助手未能启动");
            }
        }
    }
    internal static void Replace(string stage,string target,Func<bool> boot){
        string temp=stage+".new",prior=stage+".previous";
        if(File.Exists(prior) || File.Exists(temp))throw new IOException();
        try{
            File.Copy(stage,temp);
            if(HashDiff(temp,stage))throw new InvalidDataException();
            File.Replace(temp,target,prior);
            try{
                if(HashDiff(target,stage) || !boot())throw new IOException("启动失败");
            }catch{
                File.Replace(prior,target,null);throw;
            }
            try{File.Delete(prior);}catch(IOException){}catch(UnauthorizedAccessException){}
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static bool HashDiff(string a,string b){return OrbitRelease.Hash(a)!=OrbitRelease.Hash(b);}
    internal static int Apply(string[] args){
        if(args.Length!=3 || !Token(args[1]) || Stage(args[1])!=Application.ExecutablePath)return 2;
        string id=args[1],stage=Stage(id),target;
        try{
            using(var gate=EventWaitHandle.OpenExisting(Signal(id)))
            using(var parent=Process.GetProcessById(int.Parse(args[2]))){
                target=parent.MainModule.FileName;
                if(!String.Equals(Path.GetDirectoryName(target),Path.GetDirectoryName(stage),StringComparison.OrdinalIgnoreCase) ||
                    !target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) || (File.GetAttributes(target)&FileAttributes.ReparsePoint)!=0 ||
                    FileVersionInfo.GetVersionInfo(target).ProductName!="星枢 ORBIT" ||
                    System.Reflection.AssemblyName.GetAssemblyName(target).Version>=OrbitRelease.Current)return 3;
                string original=OrbitRelease.Hash(target);
                gate.Set();
                if(!parent.WaitForExit(30000) || OrbitRelease.Hash(target)!=original)return 4;
                try{
                    Replace(stage,target,delegate{
                        using(var next=Start(target,(args[0]=="--orbit-swap-tray"?"--orbit-ready-tray ":"--orbit-ready ")+id)){
                            for(int i=0;i<200;i++){
                                if(gate.WaitOne(100))return true;
                                if(next.HasExited)return false;
                            }
                            return !next.HasExited;
                        }
                    });
                    return 0;
                }catch{
                    if(File.Exists(target) && OrbitRelease.Hash(target)==original)Start(target,"--orbit-restored "+id);
                    else MessageBox.Show("更新中断，请从 GitHub 重新下载 Orbit.exe。原有配置仍保存在程序目录。","星枢 ORBIT");
                    return 5;
                }
            }
        }catch{return 6;}
    }
    internal static void Complete(string id){
        if(!Token(id))return;
        try{using(var gate=EventWaitHandle.OpenExisting(Signal(id)))gate.Set();}catch(WaitHandleCannotBeOpenedException){}
        ThreadPool.QueueUserWorkItem(delegate{
            for(int i=0;i<40;i++){
                Thread.Sleep(250);
                try{
                    string file=Stage(id);
                    if(!File.Exists(file) || FileVersionInfo.GetVersionInfo(file).ProductName!="星枢 ORBIT")return;
                    File.Delete(file);return;
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        });
    }
}
public partial class MonitorForm {
    OrbitRelease offered;
    bool updating,fetching;
    string updateNote="";
    long dueUpdate=4000;
    string UpdateLabel {get{return updating?"更新中…":fetching?"检查中…":offered!=null?"一键更新 "+offered.tag_name:"检查更新";}}
    void InitUpdates(ContextMenuStrip menu){
        var check=menu.Items.Add("检查更新",null,delegate{RestoreWindow();CheckUpdates(true);});
        menu.Opening+=delegate{check.Text=UpdateLabel;check.Enabled=!fetching && !updating;};
        FormClosing+=delegate(object s,FormClosingEventArgs e){
            if(updating && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Say("更新下载中，请稍候");}
        };
    }
    void CheckUpdates(bool manual){
        if(updating || fetching)return;
        if(manual && offered!=null){InstallUpdate();return;}
        fetching=true;dueUpdate=clock.ElapsedMilliseconds+21600000;JournalChanged();
        ThreadPool.QueueUserWorkItem(delegate{
            OrbitRelease r=null;
            try{r=OrbitRelease.Latest();}catch{}
            ReturnUI(delegate{
                fetching=false;
                if(r!=null)offered=r.Version>OrbitRelease.Current?r:null;
                updateNote=r==null?"无法验证 GitHub 版本，请稍后重试":offered!=null?"可更新至 "+r.tag_name+" · 点击左下角更新":"已是最新版本 · v"+OrbitRelease.Current.ToString(3);
                if(manual || offered!=null)Say(updateNote);else JournalChanged();
            });
        });
    }
    bool SafeToUpdate(){
        if(Guard())return false;
        if(Occupied || streamRunning || Dirty || localSource>=0 || pending>=0 || engine.Enabled || padOutput!=null || !Enabled){
            Say("请先结束编辑、设备操作、宏和手柄输出");return false;
        }
        return true;
    }
    void InstallUpdate(){
        if(!SafeToUpdate())return;
        var release=offered;string id=Guid.NewGuid().ToString("N"),stage=OrbitSwap.Stage(id);
        updating=true;Say("正在下载并校验 "+release.tag_name);
        ThreadPool.QueueUserWorkItem(delegate{
            bool ok=false;
            try{release.Download(stage);ok=true;}catch{}
            ReturnUI(delegate{
                updating=false;
                if(ok && SafeToUpdate()){
                    try{OrbitSwap.Begin(id,release,!Visible);Close();return;}
                    catch{Say("更新助手启动失败，请检查目录权限");}
                }
                if(!ok){offered=null;Say("下载或校验失败，旧版未改动");}
                try{File.Delete(stage);}catch{}
            });
        });
    }
}
}
