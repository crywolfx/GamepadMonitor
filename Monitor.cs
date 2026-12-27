using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using Timer=System.Windows.Forms.Timer;

namespace PadWatch {
public partial class MonitorForm: Form {
    const int Rail=176,W=Rail+900,H=648;
    float zoom;
    Timer timer=new Timer();
    NotifyIcon tray;
    Icon trayIcon;
    int iconBars=-2;
    Reading current=new Reading(), lastGood;
    readonly List<Reading> history=new List<Reading>();
    readonly List<string> events=new List<string>();
    Stopwatch clock=Stopwatch.StartNew();
    long nextCheck,nextSlot,lastManual=-5000,copyUntil;
    bool checking,lowWarned,details,closing,hasInput;
    int slot=-1,disconnections,hover;
    Pad state;
    string tip="";
    ToolTip tips=new ToolTip(){InitialDelay=350,ReshowDelay=200,AutoPopDelay=9000};
    EventWaitHandle wake;
    [DllImport("user32.dll")]static extern bool ReleaseCapture();
    [DllImport("user32.dll")]static extern IntPtr SendMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
    [DllImport("dwmapi.dll")]static extern int DwmSetWindowAttribute(IntPtr h,int attr,ref int val,int size);

    public MonitorForm(EventWaitHandle evt){
        wake=evt;
        Text="星枢 ORBIT 6.1.0";Name="PadWatch";
        FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.CenterScreen;
        DoubleBuffered=true;BackColor=Art.Ink(Art.Back);AutoScaleMode=AutoScaleMode.None;
        using(Graphics g=CreateGraphics()){
            Rectangle area=Screen.FromPoint(Cursor.Position).WorkingArea;
            zoom=Math.Min(g.DpiX/96f,Math.Min((area.Width-24f)/W,(area.Height-24f)/H));
            ClientSize=new Size((int)Math.Ceiling(W*zoom),(int)Math.Ceiling(H*zoom));
            Location=new Point(area.X+(area.Width-Width)/2,area.Y+(area.Height-Height)/2);
            StartPosition=FormStartPosition.Manual;
        }
        Icon=Art.IconFor(-1);
        int corner=2;DwmSetWindowAttribute(Handle,33,ref corner,4);
        tray=new NotifyIcon(){Text="星枢 ORBIT",Icon=Icon};
        ContextMenuStrip menu=new ContextMenuStrip();
        menu.Items.Add("显示监测窗口",null,delegate{RestoreWindow();});
        InitOverview(menu);InitDesk(menu);
        InitEditor(menu);InitGuard(menu);InitUpdates(menu);InitLocal(menu);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("退出星枢",null,delegate{Close();});
        tray.ContextMenuStrip=menu;
        tray.MouseClick+=delegate(object sender,MouseEventArgs e){if(e.Button==MouseButtons.Left)RestoreWindow();};
        tray.BalloonTipClicked+=delegate{RestoreWindow();};
        KeyPreview=true;
        timer.Tick+=delegate{Tick();};
        Shown+=delegate{StartTray();};
        FormClosed+=delegate{closing=true;timer.Stop();ReleaseFrames();if(orbitScene!=null)orbitScene.Dispose();hub.Quit();tray.Visible=false;tray.Dispose();menu.Dispose();if(trayIcon!=null)trayIcon.Dispose();tips.Dispose();};
    }
    void StartTray(){tray.Visible=true;timer.Interval=16;timer.Start();Tick();}
    internal void StartHidden(){HomeTab();StartTray();FormClosed+=delegate{Application.ExitThread();};}
    internal void Updated(string id,bool restored){
        OrbitSwap.Complete(id);Say(restored?"新版启动失败，已恢复之前的版本":"已更新至 v"+OrbitRelease.Current.ToString(3));
    }
    void RestoreWindow(){
        Show();WindowState=FormWindowState.Normal;Activate();BringToFront();timer.Interval=16;nextSlot=0;
        if((DateTime.Now-current.Stamp).TotalSeconds>=5)nextCheck=0; else nextCheck=Math.Min(nextCheck,clock.ElapsedMilliseconds+5000);
    }
    void Log(string msg){events.Insert(0,DateTime.Now.ToString("HH:mm:ss")+"   "+msg);if(events.Count>100)events.RemoveAt(100);}
    void Manual(){
        long now=clock.ElapsedMilliseconds;
        if(focused && !busy && !checking && now-lastManual>=1500 && (history.Count==0 || (DateTime.Now-current.Stamp).TotalMilliseconds>=1000)){
            lastManual=now;nextCheck=nextSlot=0;Tick();Invalidate();
        }
    }
    void Tick(){
        if(feedback!="" && clock.ElapsedMilliseconds>=feedbackUntil){feedback="";JournalChanged();}
        if(wake!=null && wake.WaitOne(0))RestoreWindow();
        long now=clock.ElapsedMilliseconds;
        if(now>=dueUpdate && wake!=null)CheckUpdates(false);
        bool visible=Visible && WindowState==FormWindowState.Normal;
        if(!focused || !visible){
            if(timer.Interval!=350)timer.Interval=350;
            return;
        }
        if(localMap){LocalTick();return;}
        if(overview){OverviewTick(now);return;}
        if(desk){timer.Interval=300;RefreshDesk(false);return;}
        int period=visible && !details?16:visible?150:450;
        if(timer.Interval!=period)timer.Interval=period;
        if(now>=nextSlot && !editing && !busy){
            ScanPads();nextSlot=now+1250;
        }
        if(editing && now>=nextSlot){
            slot=Device.Locate();nextSlot=now+1250;
        }
        hub.Pump();
        Pad p;bool available=editing?Device.Poll(slot,out p):hub.Read(active,out p);
        bool changed=available!=hasInput || p.Packet!=state.Packet;
        if(available!=hasInput){
            if(!available && !resuming){disconnections++;Log("游戏输入断开");}
            else if(available && (!resuming || history.Count==0))Log("游戏输入已连接   ·   "+InputName);
            hasInput=available;nextCheck=0;UpdateTitle();
        }
        resuming=false;
        state=available?p:new Pad();
        if(changed && visible && !details && (!editing || autoMode))Invalidate();
        if(copyUntil!=0 && now>copyUntil){copyUntil=0;Invalidate();}
        if(streamRunning && ready && now-rawActivity>60000){
            StopStream();streamRetry=long.MaxValue;entryMessage="60 秒未按键，录入已暂停。点击「按键录入」继续。";Invalidate();
        }
        if(!configLocked && editing && profile!=null && !busy && !streamRunning && !checking && now>=streamRetry)StartStream();
        if(!busy && !checking && !streamRunning && !editing && now>=nextCheck){
            if(active==null){nextCheck=now+2000;return;}
            if(!active.VendorPort){Receive(hub.Sample(active,hasInput));return;}
            int key=selection;
            checking=true;
            if(visible && history.Count==0)Invalidate();
            ThreadPool.QueueUserWorkItem(delegate{
                Reading r=null;
                lock(Device.Gate)if(focused && !busy)r=Device.Check();
                try{BeginInvoke((Action)delegate{if(!closing && r!=null && key==selection && focused)Receive(r);else checking=false;});}
                catch(InvalidOperationException){}
            });
        }
    }
    void Receive(Reading r){
        checking=false;
        nextCheck=clock.ElapsedMilliseconds+(Visible?5000:15000);
        if(!focused || !r.OK || r.Bars<0)levelStart=-1;
        else if(levelStart<0 || current.Bars!=r.Bars || current.Power!=r.Power || (r.Stamp-current.Stamp).TotalSeconds>20)levelStart=clock.ElapsedMilliseconds;
        if(history.Count==0 || r.Summary!=current.Summary)Log(r.Summary);
        history.Add(r);if(history.Count>30)history.RemoveAt(0);
        current=r;
        if(r.OK && r.HasPower)lastGood=r;
        int bars=r.OK?r.Numeric:-1;
        if(bars!=iconBars){
            Icon old=trayIcon;trayIcon=Art.IconFor(bars);tray.Icon=trayIcon;iconBars=bars;
            if(old!=null)old.Dispose();
        }
        UpdateTitle();
        if(((bars>=0 && bars<=20) || (r.Level>=0 && r.Level<=1)) && r.Power==0){
            if(!lowWarned)tray.ShowBalloonTip(5500,"手柄电量较低","当前电量 "+r.Battery+"，请及时充电。",ToolTipIcon.Warning);
            lowWarned=true;
        }else if(bars>20 || r.Level>1 || r.Power>=1)lowWarned=false;
        if(Visible)Invalidate();
    }
    int successes{get{return history.FindAll(delegate(Reading r){return r.OK;}).Count;}}
    string Rate{get{return history.Count==0?"—":Math.Round(100.0*successes/history.Count)+"%";}}
    string InputInfo{get{return hasInput?InputName+"  ·  输入在线":slot==-2?"检测到多个手柄":slot==-3?"无法识别输入槽位":"等待游戏输入";}}
    string Status{get{return current.OK && hasInput?"已连接":hasInput?"输入在线":current.OK?"有应答":history.Count==0?"检测中":current.Present?"待唤醒":"未连接";}}
    void CopyInfo(){
        StringBuilder b=new StringBuilder(DiagnosticName+"  /  "+(active==null?(previous==null?"":previous.SerialFreeId):active.SerialFreeId)+"\r\n");
        b.AppendLine(current.Summary+"  ·  "+InputInfo);
        if(current.OK && !current.Generic)b.AppendLine("固件 "+current.Firmware+"   接收器 "+current.Dongle);
        b.AppendLine(Metric+" "+Rate+"    输入断开 "+disconnections+" 次");
        foreach(string e in events)b.AppendLine(e);
        b.AppendLine("最近查询（从新到旧）");
        for(int i=history.Count-1;i>=0;i--){
            Reading r=history[i];
            b.AppendLine(r.Stamp.ToString("HH:mm:ss")+"  "+r.Summary+(r.OK && !r.Generic?"   "+r.Ms.ToString("0.0")+" ms":""));
        }
        try{Clipboard.SetText(b.ToString());copyUntil=clock.ElapsedMilliseconds+1600;Invalidate();}
        catch(ExternalException){MessageBox.Show("剪贴板正忙，请稍后再试。");}
    }
    int Hit(int x,int y){
        if(y<53 || x<0)return ShellHit(x,y);
        if(overview)return OverviewHit(x,y);
        if(desk)return DeskHit(x,y);
        if(localMap)return LocalHit(x,y);
        if(editing)return EditorHit(x,y);
        if(picker)return PickerHit(x,y);
        if(details){
            if(y>=83 && y<=123 && x<184)return 5;
            if(y>=83 && y<=123 && x>=746)return 6;
        }else{
            if(x>=476 && x<610 && y>=75 && y<=126)return 60;
            if(x>610 && x<748 && y>=75 && y<=126)return 7;
            if(x>749 && x<876 && y>=75 && y<=126)return 4;
            if(x>=750 && y>=595 && (active!=null || history.Count>0))return 5;
        }
        return 0;
    }
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);int x=(int)(e.X/zoom)-Rail,y=(int)(e.Y/zoom),h=Hit(x,y);
        if(UpdateDrag(x,y))return;
        if(hover!=h){hover=h;Cursor=h>0?Cursors.Hand:Cursors.Default;Invalidate();}
        string t=h==1?"窗口置顶  Ctrl+T":h==2?"最小化到系统托盘":h==3?"收起到托盘 · 右键托盘图标可退出":h==4?"重新查询手柄  F5":h==7?"按键映射  Ctrl+M":"";
        if(h==506)t=offered!=null?"校验后原位更新并重启，保留本地配置":updateNote==""?"从 GitHub 检查新版本":updateNote;
        if(h==501)t="锁定或解锁配置  Ctrl+Shift+L";
        if(h==502)t=(past.Count==0?"撤销":"撤销 "+past.Last().Label)+"  Ctrl+Z";
        if(h==503)t=(future.Count==0?"重做":"重做 "+future.Last().Label)+"  Ctrl+Y";
        if(h==504)t="本次运行的操作记录";
        if(editing && h>=10 && h<14)t=SlotName(h-10);
        if(h==58 || h==206)t="编辑四个本地名称  F2";
        if(h>=100 && h<124)t=Profile.Names[Profile.Source(h-100)]+"    ·    点击模拟按下";
        if(!overview && !desk && active!=null && !details && !editing && !picker && y>=150 && y<=319){
            if(x>=460 && x<874)t=IsGeneric?"最近 30 次采样时，能读到此设备输入的比例。无法换算为信号强度。":"接收器或手柄对状态查询的有效应答比例，最多统计最近 30 次。无法换算成无线信号强度或游戏丢包率。";
            if(x>=26 && x<440)t=IsGeneric?"优先显示 Windows 蓝牙电量或设备报告的电量，无法读取时显示未知。":"电量按 5 格上报，每格约 20%。充电状态由手柄提供。";
        }
        if(tip!=t){tip=t;tips.SetToolTip(this,t);}
    }
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);hover=0;Invalidate();}
    protected override void OnMouseDown(MouseEventArgs e){
        base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;
        int h=Hit((int)(e.X/zoom)-Rail,(int)(e.Y/zoom));
        if(overview && BeginDrag(h,(int)(e.X/zoom)-Rail,(int)(e.Y/zoom)))return;
        if(h==506){CheckUpdates(true);return;}
        if(h==501){ToggleGuard();return;}
        if(h==502 || h==503){Step(h==503);return;}
        if(h==504){HistoryMenu();return;}
        if(h==505){OpenEditor();return;}
        if(h==-1){ReleaseCapture();SendMessage(Handle,0xA1,(IntPtr)2,IntPtr.Zero);}
        else if(h==1){TopMost=!TopMost;Invalidate();}
        else if(h==2 || h==3)Hide();
        else if(h==400)HomeTab();
        else if(h==300 || h==301)ShowDesk(h==301);
        else if(localMap)LocalClick(h);
        else if(overview)OverviewClick(h);
        else if(desk)DeskClick(h);
        else if(picker)PickerClick(h);
        else if(h==60){mapInfo=false;picker=true;pickerPage=0;hover=0;nextSlot=0;Invalidate();}
        else if(h==4)Manual();
        else if(h==5){details=!details;hover=0;Invalidate();}
        else if(h==6)CopyInfo();
        else if(h==7)OpenEditor();
        else if(editing)EditorClick(h);
    }
    protected override void OnKeyDown(KeyEventArgs e){
        base.OnKeyDown(e);
        if(e.Control && e.Shift && e.KeyCode==Keys.L){e.SuppressKeyPress=true;ToggleGuard();return;}
        if(e.Control && !e.Alt && (e.KeyCode==Keys.Z || e.KeyCode==Keys.Y) && !query.Focused){
            e.SuppressKeyPress=true;Step(e.KeyCode==Keys.Y || e.Shift);return;
        }
        if(e.Control && e.KeyCode==Keys.D1){HomeTab();return;}
        if(e.Control && e.KeyCode==Keys.D2){ShowDesk(false);return;}
        if(e.Control && e.KeyCode==Keys.K){ShowDesk(true);return;}
        if(overview){OverviewKey(e);return;}
        if(desk){
            if(e.KeyCode==Keys.F5)RefreshDesk(true);
            if(e.KeyCode==Keys.Escape)ShowDesk(false);
            if(e.Control && e.KeyCode==Keys.N)EditMacro(-1,false);
            if(e.Control && e.KeyCode==Keys.M)OpenEditor();
            if(e.Control && e.KeyCode==Keys.T)TopMost=!TopMost;
            return;
        }
        if(e.KeyCode==Keys.F2 && (!localMap || localSource<0))RenameSlots();
        if(localMap){LocalKey(e);return;}
        if(e.KeyCode==Keys.F5){if(editing)StartAction(-1,false,false);else Manual();}
        if(e.Control && e.KeyCode==Keys.M)OpenEditor();
        if(e.KeyCode==Keys.Escape){if(picker)picker=mapInfo=false;else if(editing && pending>=0){ResetEntry();}else if(editing)LeaveEditor();else if(details)details=false;else Hide();}
        if(e.Control && e.KeyCode==Keys.T)TopMost=!TopMost;
        if(!editing && !picker && e.Control && e.KeyCode==Keys.L)details=!details;
        Invalidate();
    }
}
static class Program {
    [DllImport("user32.dll")]static extern bool SetProcessDPIAware();
    [STAThread] static void Main(string[] args){
        if(args.Length>0 && (args[0]=="--orbit-swap" || args[0]=="--orbit-swap-tray")){Environment.ExitCode=OrbitSwap.Apply(args);return;}
        bool hidden=args.Length==1 && args[0]=="--tray";
        bool updated=args.Length==2 && (args[0]=="--orbit-ready-tray" || args[0]=="--orbit-ready" || args[0]=="--orbit-restored") && OrbitSwap.Token(args[1]);
        if(!hidden && !updated && args.Length!=0 && MonitorForm.LockedFile(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"orbit-lock.txt"))){Environment.ExitCode=5;return;}
        if(!hidden && !updated && args.Length!=0){Environment.ExitCode=Maintenance.DriverEntry(args);return;}
        bool first;
        using(EventWaitHandle wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Orbit_Desktop_Stable",out first)){
            if(!first){if(!hidden)wake.Set();return;}
            SetProcessDPIAware();Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            using(var window=new MonitorForm(wake)){
                if(updated && args[0]=="--orbit-ready-tray"){hidden=true;window.Updated(args[1],false);}
                else if(updated)window.Shown+=delegate{window.Updated(args[1],args[0]=="--orbit-restored");};
                if(hidden){window.StartHidden();Application.Run();}else Application.Run(window);
            }
        }
    }
}
}
