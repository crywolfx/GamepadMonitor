using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using Microsoft.Win32.SafeHandles;
namespace PadWatch {
public static partial class Device {
    internal static int PhysicalMask(byte[] b,int prior){
        int bits=b[12] | b[13]<<8 | b[14]<<16;
        for(int i=0;i<2;i++){
            int bit=1<<(12+i);
            if(b[16+i]>=((prior&bit)==0?55:20))bits|=bit;
        }
        return bits;
    }
    public static void Capture(Func<bool> stop,Action<int> changed){
        lock(Gate){
            if(stop())return;
            Reading info=new Reading();string path=Find(info);
            if(path==null)throw new IOException(info.Reason);
            using(SafeFileHandle h=CreateFileW(path,0xc0000000,3,IntPtr.Zero,3,0x40000000,IntPtr.Zero)){
                if(h.IsInvalid)throw new IOException("无法打开手柄，请退出占用接口的软件。");
                Wire wire=new Wire(h,info.Link=="2.4 GHz 接收器");
                Session session=new Session(wire);session.Identify();
                if(stop())return;
                byte[] flags=session.Ask(16);
                if(flags[7]>1 || flags[6]!=1)throw new IOException("当前上报模式不可用，请退出其他配置工具。");
                bool enable=flags[7]==0;
                if(stop())return;
                try{
                    if(enable)session.Ask(17,255,1,255,255,255);
                    int old=-1;
                    byte[] raw=new byte[33];Stopwatch idle=Stopwatch.StartNew();
                    while(!stop()){
                        int count=Transfer(h,raw,false,200);
                        if(count<0)throw new IOException("手柄已断开。");
                        if(count==33 && raw[0]==0 && raw[1]==90 && raw[2]==165 && raw[3]==239){
                            idle.Restart();
                            int bits=PhysicalMask(raw,Math.Max(0,old));
                            if(bits!=old){changed(bits);old=bits;}
                        }
                        if(idle.ElapsedMilliseconds>1600)throw new IOException("未收到实体按键，请重试或手动选择。");
                    }
                }finally{
                    if(enable){
                        bool restored=false;
                        for(int attempt=0;attempt<2 && !restored;attempt++){
                            try{session.Ask(17,255,0,255,255,255);}catch(IOException){}
                            try{restored=session.Ask(16)[7]==0;}catch(IOException){}
                        }
                        if(!restored)throw new IOException("未确认退出按键上报模式，请重新连接手柄。");
                    }
                }
            }
        }
    }
}
public partial class MonitorForm {
    bool autoMode=true,streamRunning,closeAfterStream,neutral,ready;
    volatile int streamId;
    int pending=-1,downMask,lastSource=-1,lastTarget=-1;
    long streamRetry,rawActivity;
    string entryMessage="",lastPressed="";
    void ResetEntry(){
        pending=-1;lastSource=lastTarget=-1;entryMessage="";lastPressed="";
        neutral=ready && downMask==0;
    }
    void StopStream(){
        streamId++;streamRetry=0;ready=false;neutral=false;pending=-1;downMask=0;
        lastPressed="";entryMessage="";
    }
    void StartStream(){
        streamRunning=true;ready=false;neutral=false;downMask=0;pending=-1;
        rawActivity=clock.ElapsedMilliseconds;int id=++streamId;
        ThreadPool.QueueUserWorkItem(delegate{
            string error=null;
            try{
                Device.Capture(()=>id!=streamId || !focused || closing,delegate(int bits){
                    BeginInvoke((Action)delegate{if(id==streamId && !closing && focused && editing && !busy)OnPhysical(bits);});
                });
            }catch(Exception e){error=e.Message;}
            try{
                BeginInvoke((Action)delegate{
                    streamRunning=false;ready=false;downMask=0;pending=-1;
                    if(closeAfterStream){Close();return;}
                    if(error!=null && (id==streamId || error.Contains("未确认退出"))){
                        streamRetry=long.MaxValue;
                        entryMessage=error+"  点击「按键录入」重试。";
                        if(error.Contains("未确认退出"))Log("未能确认恢复按键上报状态");
                    }
                    Invalidate();
                });
            }catch(InvalidOperationException){}
        });
    }
    string PhysNames(int bits){
        StringBuilder s=new StringBuilder();
        for(int i=0;i<24;i++)if((bits&(1<<i))!=0){
            if(s.Length>0)s.Append(" + ");s.Append(Profile.Names[Profile.Source(i)]);
        }
        return s.ToString();
    }
    void OnPhysical(int bits){
        if(configLocked || replaying || controlBusy)return;
        rawActivity=clock.ElapsedMilliseconds;downMask=bits;
        if(!ready){ready=true;neutral=false;if(bits!=0)entryMessage="请先松开手柄按键。";}
        if(bits==0){
            neutral=true;
            if(entryMessage=="请先松开手柄按键。")entryMessage="";
            Invalidate();return;
        }
        lastPressed=PhysNames(bits);
        if(!autoMode || !neutral){Invalidate();return;}
        neutral=false;
        if((bits&(bits-1))!=0){entryMessage="一次请按一个键，松开后重试。";Invalidate();return;}
        int id=0;while((bits&(1<<id))==0)id++;
        if(pending<0){
            selected=Profile.Source(id);lastTarget=-1;lastSource=selected;
            if(!Profile.Supported(profile.Keys[selected]))entryMessage="这个键已有宏或键鼠映射，已保留原设置。";
            else{
                pending=selected;
                entryMessage="已选中 "+Profile.Names[selected]+"。松开后按目标键，按 Esc 可取消这一条。";
            }
        }else if(id>=16){
            entryMessage="目标需要是标准手柄键。请松开后再按，例如 A、RB 或方向键。";
        }else{
            selected=pending;pending=-1;lastSource=selected;lastTarget=id;
            byte value=selected==id+8?(byte)255:(byte)id;
            bool already=draft[selected]==value;
            var before=(byte[])draft.Clone();string prior=loaded;
            draft[selected]=value;loaded="";DraftEdit(before,prior,"按键映射 · "+Profile.Names[selected]);
            entryMessage=(already?"已存在  ":"已录入  ")+Profile.Names[selected]+" → "+Profile.Label(value)+"。松开后可继续下一条，完成后点击「写入手柄」。";
        }
        Invalidate();
    }
    void DrawKeys(Art a){
        Btn(a,56,"按键录入",28,134,117,39,autoMode);
        Btn(a,57,"手动选择",150,134,117,39,!autoMode);
        string key=downMask!=0?PhysNames(downMask):lastPressed;
        if(key.Length>11)key=key.Substring(0,10)+"…";
        bool asleep=streamRetry==long.MaxValue;
        string stage=configLocked?"已锁定 · 仅供查看":!autoMode?"点击左侧原键，再选右侧目标键":!ready?(asleep?"点击「按键录入」继续":"正在连接按键接口…"):
            pending>=0?Profile.Names[pending]+"    →    请按目标键":lastTarget>=0?Profile.Names[lastSource]+"    →    "+Profile.Label(lastTarget)+"    ·    可继续录入":"请按原键，再按目标键";
        a.Text(stage,289,153,16,White,true);
        a.Box(643,134,229,39,9,downMask!=0?0xe2f6ef:Panel,downMask!=0?Mint:Line);
        a.Text(!ready?"实体键":downMask!=0?"正在按":"上次按键",655,153,13,Sub);
        a.Text(key==""?"—":key,857,153,key.Length>8?13:16,downMask!=0?Mint:Blue,true,2);
        if(autoMode){Diagram(a);return;}
        a.Box(28,189,427,346,15,Panel,Line);a.Box(465,189,407,346,15,Panel,Line);
        a.Text("原键与映射",45,214,16,White,true);
        int count=Enumerable.Range(0,24).Count(k=>draft[k]!=profile.Keys[k]);
        a.Text(count>0?count+" 项改动":"当前手柄配置",437,214,13,count>0?Orange:Sub,false,2);
        for(int i=0;i<24;i++){
            int x=44+i%4*100,y=238+i/4*48;
            int bit=i<8?16+(i+2)%8:i-8;
            bool chosen=i==selected,dirty=draft[i]!=profile.Keys[i],held=(downMask&(1<<bit))!=0;
            a.Box(x,y,92,41,8,held?0xe5f8ef:chosen?0xe8eaff:hover==70+i?0xeef1ff:0xf7f8fc,held?Mint:chosen?Blue:Line);
            a.Text(Profile.Names[i],x+8,y+20,i>=8 && i<=11?12:14,held?Mint:chosen?Blue:White,true);
            string target=draft[i]==255?"默认":Profile.Label(draft[i]);
            a.Text(target,x+84,y+20,12,dirty?Orange:draft[i]!=255?Blue:Muted,draft[i]!=255,2);
            if(dirty)a.Dot(x+85,y+6,2.3f,Orange);
        }
        a.Text(Profile.Names[selected]+"  映射到",481,214,16,White,true);
        a.Text(autoMode?"按键或点击目标":"点击选择目标",855,214,13,Sub,false,2);
        bool editable=Profile.Supported(profile.Keys[selected]);
        for(int i=0;i<16;i++){
            int x=480+i%4*95,y=238+i/4*55,v=order[i];
            Btn(a,30+i,Profile.Label(v),x,y,87,46,draft[selected]==v,editable);
            if((downMask&(1<<v))!=0)a.Dot(x+76,y+10,4,Mint,Back);
        }
        Btn(a,46,"恢复此键默认值",480,463,182,46,draft[selected]==255,editable);
        Btn(a,47,"撤销此键修改",670,463,182,46,false,editable && draft[selected]!=profile.Keys[selected]);
    }
}
}
