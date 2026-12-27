using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace PadWatch {
public partial class MonitorForm {
    bool localMap,localNeutral,localError,localRecord=true;
    int localSlot,localSource=-1,ruleTop,rolling;
    string localPath="",localNote="";
    PadMap padMap=new PadMap();
    PadOutput padOutput;
    readonly Timer padTimer=new Timer{Interval=10};
    Dictionary<int,int> LocalRules {get{return padMap.Slots[localSlot];}}
    void InitLocal(ContextMenuStrip menu){
        var stop=menu.Items.Add("关闭手柄输出",null,delegate{StopPad("已关闭手柄输出");});
        menu.Opening+=delegate{stop.Visible=padOutput!=null;};
        padTimer.Tick+=delegate{
            try{if(padOutput!=null)padOutput.Tick();}
            catch(Exception ex){StopPad(ex.Message);}
        };
        FormClosed+=delegate{StopPad("");padTimer.Dispose();};
    }
    void StopPad(string note){
        padTimer.Stop();
        if(padOutput!=null){padOutput.Dispose();padOutput=null;}
        if(note!=""){localNote=note;Say(note);}
    }
    void TogglePad(){
        if(padOutput!=null){StopPad("已关闭手柄输出");return;}
        if(Guard() || localError || LocalRules.Count==0 || !hasInput)return;
        bool virtualPad=LocalRules.Values.Any(x=>x<PadMap.Key);
        if(virtualPad && !System.IO.File.Exists(System.IO.Path.Combine(Environment.SystemDirectory,"drivers","ViGEmBus.sys"))){
            using(var service=Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\ViGEmBus")){
                if(service==null){localNote="未检测到 ViGEmBus。可将手柄目标改为键鼠，或切换至纯键鼠配置。";Invalidate();return;}
            }
        }
        if(virtualPad && active.Id==0){Say("虚拟手柄需使用 SDL 设备接口");return;}
        if(engine.Enabled && LocalRules.Values.Any(k=>k>=256 && macros.Any(m=>m.Trigger==k-256))){
            Say("目标键与当前宏冲突，请先关闭宏");return;
        }
        var next=new PadOutput();
        try{
            next.Start(active,localSlot,LocalRules);
            padOutput=next;localSource=-1;padTimer.Start();JournalChanged();
            localNote=virtualPad?"已启用，请在游戏中选择虚拟 Xbox 360 手柄，避免双重输入。":"已启用。切换至游戏后生效，可在托盘关闭。";
        }catch(Exception e){next.Dispose();localNote="无法启用 · "+TrimText(e.Message,43);}
    }
    void EnterLocal(){
        if(active==null || busy)return;
        editing=localMap=true;mapInfo=picker=details=false;profile=null;draft=null;
        localPath=PadMap.FileFor(active);
        localSlot=padOutput!=null && PadMap.FileFor(padOutput.Source)==localPath?padOutput.Slot:0;
        localSource=-1;ruleTop=rolling=0;localNeutral=localError=false;localRecord=true;
        try{padMap=PadMap.Read(localPath);localNote="自动保存到本机。仅启用后在其他窗口输出，不屏蔽实体手柄。";}
        catch{localError=true;padMap=new PadMap();localNote="配置读取失败，为保护原文件已暂停编辑。";}
        hover=0;timer.Interval=16;Invalidate();
    }
    void LocalTick(){
        if(timer.Interval!=16)timer.Interval=16;
        if(reopen){
            reopen=false;
            var match=hub.Scan().Where(d=>Equivalent(active,d)).ToArray();
            if(match.Length==1){active=match[0];hub.Open(active);}
            else{hasInput=false;state=new Pad();localSource=-1;Invalidate();return;}
            localNeutral=false;
        }
        hub.Pump();Pad sample;
        bool ok=hub.Read(active,out sample);
        if(active.Id!=0 && hub.joystick==IntPtr.Zero)ok=false;
        if(ok!=hasInput || sample.Packet!=state.Packet)Invalidate();
        hasInput=ok;state=sample;
        if(!ok){localNeutral=false;return;}
        int key=PadMap.Single(state,hub,active.Standard);
        if(key==-1)localNeutral=true;
        else{
            if(localNeutral && key>=0 && localRecord && !localError && !configLocked && padOutput==null)TakeLocal(key);
            localNeutral=false;
        }
    }
    void ApplyLocal(PadMap map,string path,int which){
        map.Save(path);
        if(padOutput!=null && PadMap.FileFor(padOutput.Source)==path)StopPad("配置已变化，请重新启用");
        if(path==localPath){padMap=map;localSlot=which;localSource=-1;ruleTop=Math.Min(ruleTop,Math.Max(0,LocalRules.Count-6));localNote="已保存到本机 · 支持撤销和重做";}
    }
    void TakeLocal(int key){
        if(Guard() || localError || padOutput!=null)return;
        if(localSource<0){if(key<100)localSource=key;Invalidate();return;}
        if(key>=16 && key<PadMap.Key){Say("请选择标准手柄键或键鼠目标");return;}
        ChangeLocal(localSource,key);
    }
    void ChangeLocal(int source,int target){
        if(Guard() || localError || padOutput!=null)return;
        var before=padMap;var after=before.Copy();int which=localSlot;string path=localPath;
        var rules=after.Slots[which];int currentKey;
        if(target<0)rules.Remove(source);
        else if(rules.TryGetValue(source,out currentKey) && currentKey==target){localSource=-1;Invalidate();return;}
        else rules[source]=target;
        try{
            ApplyLocal(after,path,which);
            Remember((target<0?"移除映射 · ":"本机映射 · ")+PadMap.Label(source),redo=>ApplyLocal(redo?after:before,path,which));
            if(target>=0)ruleTop=Math.Max(0,Array.IndexOf(rules.Keys.ToArray(),source)-5);
        }catch{Say("未能保存，请检查文件夹写入权限");}
        Invalidate();
    }
    void LocalKey(KeyEventArgs e){
        if(e.KeyCode==Keys.Escape){if(localSource>=0)localSource=-1;else LeaveEditor();Invalidate();return;}
        if(localSource>=0 && e.Modifiers==Keys.None && Macro.Valid(e.KeyValue,false) && !Macro.Mouse(e.KeyValue)){
            e.SuppressKeyPress=true;TakeLocal(PadMap.Key+e.KeyValue);
        }
    }
    void PickLocal(){
        var menu=new ContextMenuStrip{ShowImageMargin=false};
        Action<string,IEnumerable<int>> group=(title,keys)=>{
            var list=new ToolStripMenuItem(title);
            foreach(int key in keys){int v=key;list.DropDownItems.Add(PadMap.Label(v),null,delegate{TakeLocal(v);});}
            menu.Items.Add(list);
        };
        if(localSource<0 && !active.Standard){
            for(int n=0;n<hub.ButtonCount;n+=16)group("按钮 "+(n+1)+" – "+Math.Min(hub.ButtonCount,n+16),Enumerable.Range(32+n,Math.Min(16,hub.ButtonCount-n)));
            group("方向帽",Enumerable.Range(96,4));
        }else{
            group(localSource<0?"标准按键":"虚拟手柄 · 需要 ViGEmBus",Enumerable.Range(0,16));
            if(localSource<0)group("背键与功能键",Enumerable.Range(16,12));
            else{
                group("鼠标",Macro.KeysList.Where(Macro.Mouse).Select(k=>256+k));
                group("字母",Enumerable.Range(65,26).Select(k=>256+k));
                group("数字",Enumerable.Range(48,10).Select(k=>256+k));
                group("功能键",Enumerable.Range(112,24).Select(k=>256+k));
                group("其他键",Macro.KeysList.Where(k=>!Macro.Mouse(k) && (k<48 || k>135)).Select(k=>256+k));
            }
        }
        menu.Closed+=delegate{BeginInvoke((Action)delegate{menu.Dispose();});};
        menu.Show(this,new Point((int)((Rail+70)*zoom),(int)(486*zoom)),ToolStripDropDownDirection.AboveRight);
    }
    void ScrollRules(int delta){
        rolling+=delta;
        ruleTop=Math.Max(0,Math.Min(Math.Max(0,LocalRules.Count-6),ruleTop-rolling/120));
        rolling%=120;Invalidate();
    }
    static readonly int[] PadX={280,302,258,280,86,273,86,273,80,230,143,217,130,146,130,114};
    static readonly int[] PadY={91,69,69,47,20,20,1,1,69,116,67,67,100,116,132,116};
    int LocalHit(int x,int y){
        if(Inside(x,y,28,69,115,46))return 8;
        for(int i=0;i<4;i++)if(Inside(x,y,154+i*118,73,110,40))return 10+i;
        if(Inside(x,y,628,73,110,40))return 58;
        if(Inside(x,y,748,73,124,40))return 60;
        if(Inside(x,y,712,580,160,44))return 601;
        if(CanMap && Inside(x,y,28,580,130,44))return 602;
        if(Inside(x,y,50,477,190,39))return 603;
        if(Inside(x,y,250,477,160,39))return 604;
        if(Inside(x,y,318,145,98,34))return 605;
        for(int i=0;i<6 && i+ruleTop<LocalRules.Count;i++)
            if(Inside(x,y,473,199+i*52,377,48))return (x>=800?620:610)+i;
        if(active.Standard || localSource>=0){
            for(int i=0;i<16;i++)if(Inside(x,y,50+PadX[i]-(i==4||i==5||i==6||i==7?28:10),197+PadY[i]-9,i>=4 && i<=7?56:21,19))return 650+i;
        }else{
            for(int i=0;i<hub.ButtonCount;i++)if(Inside(x,y,55+i%8*44,192+i/8*26,39,24))return 700+i;
        }
        return 0;
    }
    void LocalClick(int h){
        if(h==8){LeaveEditor();return;}
        if(h==60){LeaveEditor();picker=true;pickerPage=0;Invalidate();return;}
        if(h==601){TogglePad();Invalidate();return;}
        if(h==602 && CanMap){if(padOutput!=null){Say("请先关闭手柄输出");return;}LeaveEditor();OpenEditor();return;}
        if(h==0 || Guard())return;
        if(h==58){RenameSlots();return;}
        if(padOutput!=null){Say("请先关闭当前手柄输出");return;}
        if(localError)return;
        if(h>=10 && h<14){localSlot=h-10;localSource=-1;ruleTop=0;}
        if(h==603)PickLocal();
        if(h==604)localSource=-1;
        if(h==605){localRecord=!localRecord;localSource=-1;if(!localRecord)PickLocal();}
        if(h>=610 && h<616)localSource=LocalRules.Keys.ElementAt(ruleTop+h-610);
        if(h>=620 && h<626)ChangeLocal(LocalRules.Keys.ElementAt(ruleTop+h-620),-1);
        if(h>=650 && h<666)TakeLocal(h-650);
        if(h>=700 && h<764)TakeLocal(h-700+PadMap.Raw);
        Invalidate();
    }
    void LocalEditor(Art a){
        bool enabled=padOutput!=null,edit=!configLocked && !localError && !enabled;
        a.Stroke(Blue,2,38,86,31,93,38,100);a.Text("返回监测",50,93,16,hover==8?White:Blue,true);
        for(int i=0;i<4;i++)Btn(a,10+i,SlotLabel(a,i),154+i*118,73,110,40,i==localSlot,edit);
        Btn(a,58,"配置命名",628,73,110,40);Btn(a,60,"选择手柄",748,73,124,40);
        a.Box(28,133,405,403,16,Panel,Line);a.Box(450,133,422,403,16,Panel,Line);
        a.Dot(55,162,4,hasInput?Mint:Orange);
        a.Text(FitDesk(a,active.Name,234,16),69,162,16,White,true);
        Btn(a,605,localRecord?"按键录入":"手动选择",318,145,95,34,localRecord,edit);
        if(active.Standard || localSource>=0){
            a.Controller(230,297,state,active.Standard?hub.Labels:null);
            for(int i=0;i<16;i++)if(localSource==i || hover==650+i){
                using(var pen=new Pen(Art.Ink(Blue),2.5f))a.g.DrawEllipse(pen,36+PadX[i],183+PadY[i],28,28);
            }
        }else{
            for(int i=0;i<hub.ButtonCount;i++){
                int x=55+i%8*44,y=192+i/8*26;bool down=PadMap.Down(32+i,state,hub);
                a.Box(x,y,39,24,6,down?Mint:hover==700+i?0xdedfff:Back);
                a.Num((i+1).ToString(),x+19,y+12,13,down?Panel:White,true,1);
            }
        }
        int pressed=PadMap.Single(state,hub,active.Standard);
        string line=!hasInput?"等待输入 · 可重新选择手柄":pressed>=0?"按下  "+PadMap.Label(pressed):pressed==-2?"请松开其他按键":
            localSource<0?(localRecord?"按下原键，或点击图中的按键":"点击手柄图，或从列表选原键"):PadMap.Label(localSource)+"   →   按目标键，或选择键鼠";
        a.Text(line,230,421,16,hasInput?White:Orange,true,1);
        a.Text(localSource<0?"按下后松开，再按目标键":"也可直接按键盘，按 Esc 取消",230,449,13,Sub,false,1);
        Btn(a,603,localSource<0?"手动选择原键":"选择目标键",50,477,190,39,true,edit);
        Btn(a,604,"取消本条",250,477,160,39,false,edit && localSource>=0);
        a.Text("本机映射",474,162,18,White,true);
        a.Text(LocalRules.Count>6?(ruleTop+1)+" – "+Math.Min(ruleTop+6,LocalRules.Count)+" / "+LocalRules.Count+"  ·  滚轮查看更多":LocalRules.Count+" 条  ·  自动保存",847,162,13,Sub,false,2);
        a.Stroke(Line,1,474,188,848,188);
        if(LocalRules.Count==0){
            a.Text("等待第一条映射",661,313,19,White,true,1);
            a.Text("例如  A  →  空格   或   RB  →  鼠标左键",661,355,14,Sub,false,1);
            a.Text("手柄目标需已有 ViGEmBus 驱动",661,390,13,Muted,false,1);
        }
        int row=0;
        foreach(var pair in LocalRules.Skip(ruleTop).Take(6)){
            int y=222+row*52;
            a.Box(472,y-22,378,45,9,hover==610+row?0xeeeeff:Back);
            a.Text(PadMap.Label(pair.Key),489,y,15,White,true);
            a.Text("→",599,y,18,Muted);
            a.Text((pair.Value<256?"手柄  ":"")+PadMap.Label(pair.Value),642,y,15,Blue,true);
            a.Text("移除",825,y,13,hover==620+row?Red:Sub,false,1);row++;
        }
        a.Text(FitDesk(a,localNote,830,14),30,557,14,localError || localNote.Contains("未")?Orange:Sub);
        if(CanMap)Btn(a,602,"板载映射",28,580,130,44);
        a.Text(enabled?FitDesk(a,"输出中 · "+TrimText(padOutput.Source.Name,15)+" / "+SlotName(padOutput.Slot),510,14):
            LocalRules.Values.Any(k=>k<256)?"手柄目标需 ViGEmBus · 游戏中选择虚拟手柄":"键鼠输出无需额外驱动",CanMap?176:30,602,14,enabled?Mint:Sub,true);
        Btn(a,601,enabled?"关闭手柄输出":"启用本机映射",712,580,160,44,true,enabled || edit && hasInput && LocalRules.Count>0);
    }
}
}
