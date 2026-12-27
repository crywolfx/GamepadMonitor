using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Threading;
using System.IO;
using System.Text;
namespace PadWatch {
public partial class MonitorForm {
    bool editing,writing,resuming;
    volatile bool focused,busy;
    Profile profile;
    byte[] draft;
    int selected;
    string notice="",loaded="";
    long levelStart=-1;
    readonly int[] order={4,5,7,8,10,11,12,13,14,15,6,9,0,2,3,1};
    readonly int[] masks={1,8,2,4,4096,8192,32,16384,32768,16,256,512,0,0,64,128};
    ToolStripMenuItem[] traySlots=new ToolStripMenuItem[4];
    bool Dirty {get{return profile!=null && draft!=null && !profile.Keys.SequenceEqual(draft);}}
    string Duration {
        get{
            if(!focused)return "后台已暂停";
            if(levelStart<0)return "等待刷新";
            TimeSpan span=TimeSpan.FromMilliseconds(Math.Max(0,clock.ElapsedMilliseconds-levelStart));
            return "本档已监测 "+(span.TotalMinutes<1?"不足 1 分钟":((int)span.TotalHours>0?(int)span.TotalHours+" 小时 ":"")+span.Minutes+" 分钟");
        }
    }
    void SetFocusState(bool active){
        if(focused==active)return;
        focused=active;levelStart=-1;if(!active)localNeutral=false;if(active && overview)inventoryDue=deltaDue=deskNext=padsDue=0;if(active && desk)deskNext=0;
        if(active && overview && !controlBusy && !managing && SelectedRow!=null &&
           (HasBrightness(SelectedRow) || HasSpeed(SelectedRow)))StartPanel(SelectedRow);
        if(!active){CancelDrag();StopStream();hub.Quit();reopen=true;state=new Pad();hasInput=false;slot=-1;}
        else{resuming=true;nextCheck=nextSlot=0;timer.Interval=16;}
        UpdateTitle();Invalidate();
    }
    void UpdateTitle(){
        if(tray==null || closing)return;
        if(overview){
            Text="星枢 ORBIT · 设备总览";
            string charge=String.Join("  ",catalog.Main.FindAll(x=>x.Value>=0).Take(4).Select(x=>x.Kind+" "+x.Level).ToArray());
            tray.Text=TrimText("星枢 · "+catalog.Main.Count+" 个设备 "+charge+(focused?"":" · 已暂停"),60);
            tray.Icon=Icon;return;
        }
        if(desk){
            var k=Chosen(false,false);var m=Chosen(true,false);
            Text="星枢 ORBIT 6.1.0 · 键盘与鼠标";
            tray.Text="星枢 ORBIT · 键盘 "+(k==null?"—":k.Level)+"  鼠标 "+(m==null?"—":m.Level)+(focused?"":" · 上次读取");
            tray.Icon=Icon;return;
        }
        tray.Icon=trayIcon??Icon;
        string s=focused?current.Summary:"已暂停  ·  "+(current.OK?"上次 "+current.Stamp.ToString("HH:mm")+" "+current.Battery:"等待刷新");
        tray.Text=TrimText(DeviceName+" · "+s,60);
        Text="星枢 ORBIT 6.1.0 · "+tray.Text+(focused?" · "+InputInfo:"");
    }
    void InitEditor(ContextMenuStrip menu){
        Activated+=delegate{SetFocusState(true);};
        Deactivate+=delegate{SetFocusState(false);};
        VisibleChanged+=delegate{if(!Visible)SetFocusState(false);};
        FormClosing+=delegate(object sender,FormClosingEventArgs e){
            if(e.CloseReason==CloseReason.WindowsShutDown || e.CloseReason==CloseReason.TaskManagerClosing)return;
            if(busy){e.Cancel=true;return;}
            if(!CanDiscard()){e.Cancel=true;return;}
            StopStream(); if(streamRunning){e.Cancel=true;closeAfterStream=true;profile=null;draft=null;}
        };
        var editorItem=menu.Items.Add("手柄按键映射",null,delegate{RestoreWindow();OpenEditor();});
        var group=new ToolStripMenuItem("切换板载配置");
        for(int i=0;i<4;i++){
            int id=i;
            traySlots[i]=new ToolStripMenuItem(SlotName(i).Replace("&","&&"),null,delegate{if(Dirty)RestoreWindow();StartAction(id,false,true);});
            group.DropDownItems.Add(traySlots[i]);
        }
        menu.Items.Add(group);
        menu.Items.Add("配置命名",null,delegate{RestoreWindow();RenameSlots();});
        menu.Opening+=delegate{editorItem.Enabled=!busy;group.Enabled=CanMap && padOutput==null && !localMap && !busy && !configLocked;};
    }
    bool CanDiscard(){
        return !Dirty || MessageBox.Show(this,"有未写入的改动，确定放弃吗？","按键映射",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
    }
    void OpenEditor(){
        if(desk || overview){ShowDesk(false);if(focused)ScanPads();}
        if(busy || editing)return;
        if(padOutput!=null && active!=null){EnterLocal();return;}
        if(!CanMap && active!=null && (!active.VendorPort || current.OK || mapInfo)){EnterLocal();return;}
        if(!CanMap){mapInfo=picker=true;pickerPage=0;nextSlot=nextCheck=0;details=false;Invalidate();return;}
        mapInfo=false;
        autoMode=true;editing=true;details=picker=false;selected=0;hover=0;StartAction(-1,false,false);
    }
    void LeaveEditor(){
        if(busy || !CanDiscard())return;
        localMap=false;localSource=-1;ForgetDraft();StopStream();editing=false;draft=null;profile=null;hover=0;nextSlot=nextCheck=0;Invalidate();
    }
    void ConfirmSave(){
        if(Guard() || !Dirty || busy)return;
        StopStream();
        StringBuilder msg=new StringBuilder("下列改动将写入手柄的 PC "+SlotName(profile.Slot)+"，退出程序后仍生效。\r\n\r\n");
        for(int i=0;i<24;i++)if(profile.Keys[i]!=draft[i])msg.AppendLine(Profile.Names[i]+"     "+Profile.Label(profile.Keys[i])+"  →  "+Profile.Label(draft[i]));
        msg.Append("\r\n请保持手柄连接，暂停使用其他配置软件。写入前会自动备份，是否继续？");
        if(MessageBox.Show(this,msg.ToString(),"写入手柄",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
            StartAction(-1,true,false);
    }
    void StartAction(int id,bool save,bool fromTray){
        if((save || id>=0 || Dirty) && Guard())return;
        if(padOutput!=null || localMap || !CanMap || busy || save && !Dirty || !save && !CanDiscard())return;
        Profile original=save?profile:null;
        byte[] changes=save?(byte[])draft.Clone():null;
        StopStream();busy=true;writing=save;
        if(!save){ForgetDraft();profile=null;draft=null;loaded="";}
        notice=save?"正在写入并核对，请保持连接…":id>=0?"正在切换到"+SlotName(id)+" 并读取映射…":"正在从手柄读取当前配置…";
        for(int i=0;i<4;i++)traySlots[i].Enabled=false;
        Invalidate();
        ThreadPool.QueueUserWorkItem(delegate{
            Profile result=null;string error=null;
            try{result=Device.Edit(id,original,changes);}catch(Exception ex){error=ex.Message;}
            try{BeginInvoke((Action)delegate{
                if(closing)return;
                busy=false;writing=false;
                for(int i=0;i<4;i++){traySlots[i].Enabled=true;traySlots[i].Checked=result!=null && result.Slot==i;}
                if(result!=null){
                    ForgetDraft();ResetEntry();profile=result;draft=(byte[])profile.Keys.Clone();loaded="";
                    notice=SlotName(profile.Slot)+(save?" 已写入，840 字节回读一致。":id>=0?" 已启用。":" 已读取。")+"  "+(save?"可从备份恢复按键。":"切换配置会立即影响手柄。");
                    if(save||id>=0)Log("手柄"+SlotName(profile.Slot)+(save?" 已写入并核对":" 已启用"));
                }else{
                    notice=save?"未确认保存，请检查提示后重新读取。":(id>=0?"切换未确认，请重新读取。":"读取失败。")+"  "+error.Split('\r','\n')[0];
                    if(save)MessageBox.Show(this,error,"无法确认写入",MessageBoxButtons.OK,MessageBoxIcon.Warning);
                }
                if(fromTray)tray.ShowBalloonTip(3000,"手柄监测",notice,result==null?ToolTipIcon.Warning:ToolTipIcon.Info);
                nextCheck=0;Invalidate();
            });}catch(InvalidOperationException){}
        });
    }
    static void StyleButton(Button b,bool primary){
        b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderSize=primary?0:1;b.FlatAppearance.BorderColor=Art.Ink(Line);
        b.ForeColor=Art.Ink(primary?Panel:White);b.BackColor=Art.Ink(primary?Blue:Panel);
        b.FlatAppearance.MouseOverBackColor=Art.Ink(primary?0x4438c6:0xe6e8ff);
    }
    void NamePreset(){
        if(Guard())return;
        using(Form f=new Form()){
            f.Text="另存为本地方案";f.FormBorderStyle=FormBorderStyle.FixedDialog;f.MinimizeBox=f.MaximizeBox=false;
            f.StartPosition=FormStartPosition.CenterParent;f.AutoScaleMode=AutoScaleMode.None;
            f.ClientSize=new Size((int)(390*zoom),(int)(172*zoom));f.BackColor=Art.Ink(Back);f.ForeColor=Art.Ink(White);
            f.Font=new Font("Microsoft YaHei UI",14*zoom,GraphicsUnit.Pixel);
            Label title=new Label(){Text="输入方案名，例如「竞速」或「动作游戏」",AutoSize=true};
            title.Location=new Point((int)(20*zoom),(int)(20*zoom));
            TextBox t=new TextBox(){MaxLength=28,BorderStyle=BorderStyle.FixedSingle};
            t.SetBounds((int)(20*zoom),(int)(58*zoom),(int)(350*zoom),(int)(34*zoom));
            Button ok=new Button(){Text="保存到电脑",DialogResult=DialogResult.OK,BackColor=Art.Ink(Blue),ForeColor=Art.Ink(Back),FlatStyle=FlatStyle.Flat};
            Button no=new Button(){Text="取消",DialogResult=DialogResult.Cancel,FlatStyle=FlatStyle.Flat};
            StyleButton(ok,true);StyleButton(no,false);
            no.SetBounds((int)(152*zoom),(int)(112*zoom),(int)(96*zoom),(int)(38*zoom));
            ok.SetBounds((int)(260*zoom),(int)(112*zoom),(int)(110*zoom),(int)(38*zoom));
            f.Controls.AddRange(new Control[]{title,t,no,ok});f.AcceptButton=ok;f.CancelButton=no;
            if(f.ShowDialog(this)!=DialogResult.OK)return;
            try{Presets.Export(t.Text,draft);loaded=t.Text.Trim();notice="方案已保存到电脑，尚未写入手柄。";}
            catch(Exception e){MessageBox.Show(this,e.Message,"未保存方案");}
        }
        Invalidate();
    }
    // Each preset follows the physical order M1 M2 M3 M4 LM RM C Z.
    internal static readonly string[] StarterNames={"动作 · 闪避与跳跃","射击 · 跳跃与蹲伏","竞速 · 降挡与升挡","扩展键全部默认"};
    internal static readonly byte[][] Starters={
        new byte[]{5,4,7,8,10,11,14,15},
        new byte[]{4,5,7,8,14,15,10,11},
        new byte[]{7,5,4,8,10,11,14,15},
        new byte[]{255,255,255,255,255,255,255,255}
    };
    void LoadDraft(string name,byte[] keys){
        if(Guard() || profile==null || busy || !CanDiscard())return;
        var before=(byte[])draft.Clone();string prior=loaded;
        ResetEntry();
        int locked=0;
        draft=(byte[])profile.Keys.Clone();
        for(int i=0;i<keys.Length;i++){
            if(Profile.Supported(profile.Keys[i]) && Profile.Supported(keys[i]))draft[i]=keys[i];else locked++;
        }
        loaded=name;DraftEdit(before,prior,"载入方案");
        notice=Dirty?"已载入草稿，点击「写入手柄」后生效。":"可用键位已与手柄一致。";
        if(locked>0)notice+="  已保留特殊映射。";
        Invalidate();
    }
    void Library(bool backup){
        if(profile==null)return;
        ContextMenuStrip menu=new ContextMenuStrip();menu.ShowImageMargin=false;
        menu.Font=new Font("Microsoft YaHei UI",13*zoom,GraphicsUnit.Pixel);
        menu.Closed+=delegate{BeginInvoke((Action)delegate{menu.Dispose();});};
        try{
            if(!backup){
                menu.Items.Add("内置方案 · 载入后可继续编辑").Enabled=false;
                for(int j=0;j<Starters.Length;j++){
                    int idx=j;
                    menu.Items.Add(StarterNames[idx],null,delegate{LoadDraft(StarterNames[idx],Starters[idx]);});
                }
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("我的方案").Enabled=false;
            }
            string[] files=Presets.List(backup,profile.Slot);
            if(files.Length==0)menu.Items.Add(backup?"本槽暂无写入记录":"用「另存方案」添加").Enabled=false;
            foreach(string file in files){
                string path=file,name=Path.GetFileNameWithoutExtension(file);
                menu.Items.Add(name.Replace("&","&&"),null,delegate{
                    try{
                        LoadDraft(name,Presets.Read(path,backup));
                    }catch(Exception e){MessageBox.Show(this,e.Message,"载入失败");}
                });
            }
        }catch(Exception e){menu.Dispose();MessageBox.Show(this,e.Message);return;}
        menu.Show(this,new Point((int)(zoom*(Rail+(backup?300:29))),(int)(zoom*580)),ToolStripDropDownDirection.AboveRight);
    }
    static bool Inside(int x,int y,int left,int top,int w,int h){return x>=left && x<left+w && y>=top && y<top+h;}
    int EditorHit(int x,int y){
        if(Inside(x,y,425,583,116,42))return 590;
        if(busy)return 0;
        if(Inside(x,y,27,70,120,46))return 8;
        if(Inside(x,y,748,70,125,46))return 9;
        if(Inside(x,y,628,73,110,40))return 58;
        for(int i=0;i<4;i++)if(Inside(x,y,154+i*118,73,110,40))return 10+i;
        if(profile==null)return 0;
        if(Inside(x,y,28,134,117,39))return 56;
        if(Inside(x,y,150,134,117,39))return 57;
        if(autoMode && y<540)return DiagramHit(x,y);
        for(int i=0;i<24;i++)if(Inside(x,y,44+i%4*100,238+i/4*48,92,41))return 70+i;
        if(Profile.Supported(profile.Keys[selected])){
            for(int j=0;j<16;j++)if(Inside(x,y,480+j%4*95,238+j/4*55,87,46))return 30+j;
            if(Inside(x,y,480,463,182,46))return 46;
            if(Inside(x,y,670,463,182,46))return 47;
        }
        if(Inside(x,y,28,583,122,42))return 50;
        if(Inside(x,y,160,583,123,42))return 51;
        if(Inside(x,y,293,583,120,42))return 52;
        if(Dirty && Inside(x,y,615,583,101,42))return 53;
        if(Dirty && Inside(x,y,728,583,144,42))return 54;
        return 0;
    }
    void EditorClick(int h){
        if(busy)return;
        if(h!=8 && h!=9 && h!=56 && h!=57 && h!=126 && Guard())return;
        bool changes=h>=30 && h<=47 || h==125 || h==53;
        byte[] before=changes && draft!=null?(byte[])draft.Clone():null;string prior=loaded;
        if(h==590){LeaveEditor();if(!editing)EnterLocal();return;}
        if(h==8)LeaveEditor();
        else if(h==9)StartAction(-1,false,false);
        else if(h==58)RenameSlots();
        else if(h>=10 && h<14){if(profile==null || profile.Slot!=h-10)StartAction(h-10,false,false);}
        else if(h>=70 && h<94){autoMode=false;ResetEntry();selected=h-70;}
        else if(h==56 || h==57){autoMode=h==56;ResetEntry();streamRetry=0;notice=autoMode?"请按下要修改的实体键。":"先点左侧按键，再点右侧目标。";}
        else if(h>=30 && h<=47){
            autoMode=false;ResetEntry();draft[selected]=h==46?(byte)255:h==47?profile.Keys[selected]:(byte)order[h-30];
            loaded="";notice=Dirty?"改动仅在草稿中。可另存为本地方案，或写入当前手柄配置。":"已与手柄配置一致。";
        }
        else if(h>=100 && h<124)ClickPhysical(h-100);
        else if(h==125){
            if(pending<0 && lastSource>=0)draft[lastSource]=profile.Keys[lastSource];
            ResetEntry();notice="已取消本条改动，可以继续按键。";
        }
        else if(h==126){autoMode=false;ResetEntry();notice="左侧显示各原键的当前映射。点击「按键录入」返回模拟手柄。";}
        else if(h==50)Library(false);
        else if(h==51)NamePreset();
        else if(h==52)Library(true);
        else if(h==53){ResetEntry();draft=(byte[])profile.Keys.Clone();loaded="";notice="已撤销本次编辑。";}
        else if(h==54)ConfirmSave();
        if(changes)DraftEdit(before,prior,h==53?"重置草稿":"按键映射");
        Invalidate();
    }
    void Btn(Art a,int id,string text,int x,int y,int w,int h,bool active=false,bool enabled=true){
        if(configLocked && (id>=10 && id<14 || id>=30 && id<=54 || id==58 || id==125 || id==206))enabled=false;
        bool over=enabled && !busy && hover==id;
        a.Box(x,y,w,h,9,!enabled?0xe9edf4:active?over?0x4237c6:Blue:over?0xe9eaff:0xffffff,!enabled?Line:active?Blue:over?0x8488ef:0xd8deef);
        a.Text(text,x+w/2,y+h/2,14,!enabled?0x79849a:active?Back:over?White:0x363d58,true,1);
    }
    bool Pressed(int id){
        return hasInput && (id==12?state.LT>30:id==13?state.RT>30:state.Down(masks[id]));
    }
    void Editor(Art a){
        a.Stroke(Blue,2,38,86,31,93,38,100);a.Text("返回监测",50,93,16,hover==8?White:Blue,true);
        Btn(a,58,"配置命名",628,73,110,40);
        for(int i=0;i<4;i++)Btn(a,10+i,SlotLabel(a,i),154+i*118,73,110,40,profile!=null && profile.Slot==i);
        Btn(a,9,"重新读取",748,73,124,40);
        if(profile==null){
            Btn(a,590,"本机映射",425,583,116,42,false,!busy);
            a.Box(28,140,844,395,16,Panel,Line);
            a.Text(busy?"正在连接手柄":"暂时无法编辑",450,288,23,White,true,1);
            a.Text(notice,450,340,15,busy?Blue:Orange,false,1);
            if(!busy)a.Text("请唤醒手柄并使用 PC 模式，然后点击「重新读取」。",450,385,14,Sub,false,1);
            return;
        }
        DrawKeys(a);
        string suffix=loaded==""?"":("   /   "+(loaded.Length>17?loaded.Substring(0,17)+"…":loaded));
        string line=entryMessage!="" && !busy?entryMessage:notice+suffix;
        a.Text(line.Length>56?line.Substring(0,55)+"…":line,30,557,14,busy||Dirty?Orange:Mint);
        Btn(a,590,"本机映射",425,583,116,42);
        Btn(a,50,"载入方案",28,583,122,42);Btn(a,51,"另存方案",160,583,123,42);Btn(a,52,"恢复备份",293,583,120,42);
        Btn(a,53,"重置草稿",615,583,101,42,false,Dirty);Btn(a,54,writing?"写入中…":"写入手柄",728,583,144,42,true,Dirty && !busy);
    }
}
}
