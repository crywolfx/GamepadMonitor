using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.IO;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace PadWatch {
public sealed class Profile {
    public readonly byte Slot;
    public readonly byte[] Data;
    public readonly ushort Revision;
    public readonly byte[] Keys;
    public static readonly string[] Names={"M1","M2","M3","M4","LM","RM","C","Z","方向上","方向右","方向下","方向左","A","B","View","X","Y","Menu","LB","RB","LT","RT","L3","R3"};
    public static readonly string[] Options={"方向上","方向右","方向下","方向左","A","B","View","X","Y","Menu","LB","RB","LT","RT","L3","R3"};
    public static int Source(int id){return id<16?8+id:(id+6)%8;}
    public static int At(int i){return 13+(i<8?16+(i+2)%8:i-8)*3;}
    public static bool Supported(int v){return v==255 || v>=0 && v<16;}
    public static string Label(int v){return v==255?"默认":v==32?"宏":v==254?"键鼠":v>=0 && v<16?Options[v]:"自定义";}
    public Profile(byte slot,byte[] data,ushort revision){
        if(slot>3 || data.Length!=840 || data[0]!=2 || data[1]!=3)throw new IOException("无法识别此配置格式，已停止。");
        Slot=slot;Data=data;Revision=revision;Keys=Extract(data);
    }
    public static byte[] Extract(byte[] data){
        byte[] keys=new byte[24];for(int i=0;i<24;i++)keys[i]=data[At(i)];return keys;
    }
    public byte[] Patch(byte[] draft){
        if(draft==null || draft.Length!=24 || draft.SequenceEqual(Keys))throw new IOException("没有要保存的改动。");
        byte[] result=(byte[])Data.Clone();
        for(int i=0;i<24;i++)if(draft[i]!=Keys[i]){
            if(!Supported(Keys[i]) || !Supported(draft[i]))throw new IOException("当前版本会保留特殊映射。");
            result[At(i)]=draft[i];
        }
        int tag;
        do{tag=new Random(Guid.NewGuid().GetHashCode()).Next(1,65535);}while(tag==Revision || tag==BitConverter.ToUInt16(Data,225));
        result[225]=(byte)tag;result[226]=(byte)(tag>>8);
        return result;
    }
}
public static class Presets {
    static string Folder(bool backup){
        string root=Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory);
        for(DirectoryInfo dir=new DirectoryInfo(root);dir!=null;dir=dir.Parent)
            if((dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("请将程序移动到普通目录。");
        string path=Path.Combine(root,backup?"写入前备份":"映射方案");
        if(Directory.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new IOException("请使用普通目录存放方案。");
        return path;
    }
    public static string[] List(bool backups,int slot){
        string folder=Folder(backups);
        if(!Directory.Exists(folder))return new string[0];
        var list=Directory.GetFiles(folder,backups?"P"+(slot+1)+"_*.bin":"*.v5map").Where(f=>(File.GetAttributes(f)&FileAttributes.ReparsePoint)==0);
        return backups?list.OrderByDescending(f=>f).ToArray():list.OrderBy(f=>f).ToArray();
    }
    public static void Export(string name,byte[] keys){
        name=name.Trim();
        if(name.Length==0 || name.Length>28 || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || name.EndsWith(".") || name.StartsWith("."))throw new IOException("方案名请用 1 到 28 个文字或数字。");
        if(keys.Length!=24 || keys.Any(v=>!Profile.Supported(v)))throw new IOException("有宏或键鼠映射的方案无法直接导出。");
        string path=Path.Combine(Folder(false),name+".v5map");
        Persist(path,Encoding.UTF8.GetBytes("VADER5/1\r\n"+String.Join("\r\n",Enumerable.Range(0,24).Select(i=>Profile.Names[i]+"="+keys[i]))+"\r\n"));
    }
    static void Persist(string path,byte[] data){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        if(File.Exists(path))throw new IOException("同名文件已存在，请换一个名字。");
        using(FileStream fs=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){fs.Write(data,0,data.Length);fs.Flush(true);}
        if(!File.ReadAllBytes(path).SequenceEqual(data))throw new IOException("文件校验失败。");
    }
    public static string Backup(Profile p){
        string path=Path.Combine(Folder(true),"P"+(p.Slot+1)+"_"+DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff")+".bin");
        Persist(path,p.Data);return path;
    }
    public static byte[] Read(string path,bool backup){
        if(new FileInfo(path).Length>2048)throw new IOException("文件长度错误。");
        if(backup){
            byte[] d=File.ReadAllBytes(path);
            return new Profile(0,d,0).Keys;
        }
        string[] lines=File.ReadAllLines(path);byte[] keys=new byte[24];
        if(lines.Length!=25 || lines[0]!="VADER5/1")throw new IOException("方案格式不匹配。");
        for(int i=0;i<24;i++){
            string[] pair=lines[i+1].Split('=');
            if(pair.Length!=2 || pair[0]!=Profile.Names[i] || !byte.TryParse(pair[1],out keys[i]) || !Profile.Supported(keys[i]))
                throw new IOException("方案中有无效键位。");
        }
        return keys;
    }
}
public static partial class Device {
    [DllImport(H)] static extern bool HidD_SetNumInputBuffers(SafeFileHandle file,int count);
    internal interface IWire {
        void Send(byte cmd, params byte[] args);
        byte[] Next(byte cmd,int timeout);
    }
    internal static byte[] Frame(byte cmd,params byte[] args){
        if(!((cmd==1||cmd==16||cmd==161)&&args.Length==0 || cmd==17 && args.Length==5 && args[0]==255 && args[1]<2 && args[2]==255 && args[3]==255 && args[4]==255 || cmd==162 && args.Length==1 && args[0]<4 ||
             cmd==163 && args.Length==2 && args[0]<4 && args[1]==20 ||
             cmd==164 && args.Length==4 && args[0]<4 && args[1]==0 && args[2]==42 && args[3]==20 ||
             cmd==165 && args.Length==21 && args[0]<42 || cmd==166 && args.Length==2))
            throw new IOException("无效的映射命令。");
        byte[] b=new byte[33];b[1]=90;b[2]=165;b[3]=cmd;b[4]=(byte)(2+args.Length);
        Array.Copy(args,0,b,5,args.Length);
        for(int i=3;i<5+args.Length;i++)b[5+args.Length]+=b[i];
        return b;
    }
    sealed class Wire:IWire {
        readonly SafeFileHandle file;
        readonly bool wireless;
        public Wire(SafeFileHandle h,bool radio){file=h;wireless=radio;HidD_SetNumInputBuffers(h,128);}
        public void Send(byte cmd,params byte[] args){
            byte[] data=Frame(cmd,args);
            if(Transfer(file,data,true,650)!=33)throw new IOException("发送失败，请检查手柄连接。");
        }
        public byte[] Next(byte cmd,int timeout){
            Stopwatch sw=Stopwatch.StartNew();byte[] input=new byte[33];
            while(sw.ElapsedMilliseconds<timeout){
                int n=Transfer(file,input,false,Math.Max(1,timeout-(int)sw.ElapsedMilliseconds));
                if(n<0)throw new IOException("手柄连接已中断。");
                if(n==0)break;
                if(n!=33 || input[0]!=0 || input[1]!=90 || input[2]!=165 || input[3]!=cmd)continue;
                int sum=0;for(int i=3;i<32;i++)sum+=input[i];
                if((byte)sum!=input[32] && !(cmd==1 && wireless && input[6]==130 && input[7]==2 && input[16]==113 && input[17]==84))
                    throw new IOException("设备回复校验失败。");
                if(cmd!=163 && (input[4]!=1 || input[5]!=0))throw new IOException("应答格式不符。");
                return input;
            }
            throw new IOException("未收到回复，请唤醒手柄后重试。");
        }
    }
    internal class Session {
        readonly IWire wire;
        public Session(IWire w){wire=w;}
        internal byte[] Ask(byte cmd,params byte[] args){
            if(cmd==1 || cmd==16 || cmd==161){
                wire.Send(cmd,args);
                try{return wire.Next(cmd,650);}catch(IOException){Thread.Sleep(120);}
            }
            wire.Send(cmd,args);return wire.Next(cmd,cmd==166?10000:1600);
        }
        public void Identify(){
            Reading r=new Reading();
            if(!Parse(Ask(1),r) || r.Firmware!="7.1.5.4")throw new IOException("映射仅适配黑武士 5 Pro 固件 7.1.5.4。");
        }
        byte Active(out ushort tag){
            byte[] versions=Ask(161);byte id=versions[6];
            if(id>3)throw new IOException("请先将手柄切换到 PC 模式。");
            tag=BitConverter.ToUInt16(versions,7+2*id);return id;
        }
        void Match(int id){
            ushort ignored;
            if(Active(out ignored)!=id)throw new IOException("当前配置已改变，请重新读取。");
        }
        public void Switch(int id){
            if(id<0 || id>3)throw new IOException("配置编号无效。");
            ushort ignored;
            if(Active(out ignored)!=id){Ask(162,(byte)id);Thread.Sleep(220);Match(id);}
        }
        public Profile Read(int expected){
            ushort tag,after;byte id=Active(out tag);
            if(expected>=0 && expected!=id)throw new IOException("手柄已切换配置，请重新读取。");
            wire.Send(163,id,20);
            byte[] data=new byte[840];bool[] present=new bool[42];Stopwatch sw=Stopwatch.StartNew();
            for(int j=0;j<42;j++){
                if(sw.ElapsedMilliseconds>3500)throw new IOException("读取超时。");
                byte[] b=wire.Next(163,950);int i=b[5];
                if(b[4]!=42 || i>=42 || present[i] || b[6]!=id)throw new IOException("收到异常配置包，已停止。");
                present[i]=true;Array.Copy(b,7,data,i*20,20);
            }
            if(Active(out after)!=id || after!=tag)throw new IOException("读取时配置发生了变化。");
            return new Profile(id,data,tag);
        }
        void Upload(byte id,byte[] data){
            Ask(164,id,0,42,20);
            for(byte i=0;i<42;i++){
                byte[] packet=new byte[21];packet[0]=i;Array.Copy(data,20*i,packet,1,20);
                Ask(165,packet);
            }
            Match(id);Ask(166,data[225],data[226]);Thread.Sleep(270);
        }
        public Profile Save(Profile original,byte[] draft,Func<Profile,string> backup){
            byte[] patch=original.Patch(draft);byte slot=original.Slot;
            Profile fresh=Read(slot);
            if(fresh.Revision!=original.Revision || !fresh.Data.SequenceEqual(original.Data))
                throw new IOException("配置已被其他程序修改，请重读后再编辑。");
            string path=backup(fresh);
            Match(slot);
            try{
                Upload(slot,patch);
                Profile verified=Read(slot);
                if(!verified.Data.SequenceEqual(patch) || verified.Revision!=BitConverter.ToUInt16(patch,225))throw new IOException("写入后的配置与预期不符。");
                return verified;
            }catch(IOException ex){
                string status="无法确认手柄状态，请重新读取并检查备份。";
                try{
                    Thread.Sleep(300);
                    Profile check=Read(slot);
                    if(check.Data.SequenceEqual(patch) && check.Revision==BitConverter.ToUInt16(patch,225))return check;
                    if(check.Data.SequenceEqual(original.Data) && check.Revision==original.Revision)status="原配置未改变。";
                    else if((check.Revision==original.Revision || check.Revision==BitConverter.ToUInt16(patch,225)) &&
                        Enumerable.Range(0,840).All(i=>check.Data[i]==original.Data[i] || check.Data[i]==patch[i]) &&
                        BitConverter.ToUInt16(original.Data,225)==original.Revision && original.Revision!=65535){
                        Upload(slot,original.Data);
                        Profile restored=Read(slot);
                        if(restored.Data.SequenceEqual(original.Data) && restored.Revision==original.Revision)status="已恢复原配置并核对。";
                    }
                }catch(IOException){}
                throw new IOException(ex.Message+"\r\n"+status+"\r\n写入前备份保存在 "+path);
            }
        }
    }
    public static Profile Edit(int switchTo,Profile original,byte[] draft){
        lock(Gate){
            Reading r=new Reading();string path=Find(r);
            if(path==null)throw new IOException(r.Reason);
            using(SafeFileHandle h=CreateFileW(path,0xc0000000,3,IntPtr.Zero,3,0x40000000,IntPtr.Zero)){
                if(h.IsInvalid)throw new IOException("映射接口不可用，请退出其他配置软件。");
                Session session=new Session(new Wire(h,r.Link=="2.4 GHz 接收器"));
                session.Identify();
                if(original!=null)return session.Save(original,draft,Presets.Backup);
                if(switchTo>=0)session.Switch(switchTo);
                try{return session.Read(switchTo);}
                catch(IOException){Thread.Sleep(180);return session.Read(switchTo);}
            }
        }
    }
}
}


