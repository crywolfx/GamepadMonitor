using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Threading;
using System.IO;
using System.Runtime.InteropServices;
namespace PadWatch {
public partial class MonitorForm {
    bool overview,inventoryBusy,deltaBusy,controllerBusy;
    bool motion=SystemInformation.IsMenuAnimationEnabled;
    long inventoryDue,deltaDue,deltaStarted=-7000,inventoryStarted=-7000,padsDue;
    long slide=-999,drawerTime=-999,turn=-999;
    int filter;
    const int Rows=7;
    string message="",stamp="正在检测",openId="";
    TextBox query;
    DeskDevice delta;
    List<Node> nodes=new List<Node>();
    List<Item> pads=new List<Item>(),visibleItems=new List<Item>();
    Catalog catalog=new Catalog();
    HashSet<string> pins=new HashSet<string>();
    string pinsFile=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"orbit-pins.txt");
    static readonly string[] filters={"常用设备","无线与电池","音频通道","需关注","全部设备"};
    bool Working {get{return inventoryBusy||scanning||deltaBusy||controllerBusy;}}
    [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="SendMessageW")]
    static extern IntPtr SetCue(IntPtr h,int msg,IntPtr w,string cue);
    void InitOverview(ContextMenuStrip menu){
        try{if(File.Exists(pinsFile) && new FileInfo(pinsFile).Length<8192)pins=new HashSet<string>(File.ReadAllLines(pinsFile).Where(s=>s.Length==24));}catch{}
        menu.Items.Add("设备总览",null,delegate{RestoreWindow();HomeTab();});
        menu.Items.Add("手柄监测",null,delegate{RestoreWindow();ShowDesk(false);});
        query=new TextBox{Visible=false,BorderStyle=BorderStyle.None,MaxLength=60,AccessibleName="搜索设备",
            ForeColor=Art.Ink(White),BackColor=Art.Ink(Panel),Font=new Font("Microsoft YaHei UI",14*zoom,GraphicsUnit.Pixel)};
        query.SetBounds((int)((Rail+557)*zoom),(int)(82*zoom),(int)(144*zoom),(int)(24*zoom));
        query.TextChanged+=delegate{ScrollTo(0,false);FilterItems();};
        query.GotFocus+=delegate{Invalidate();};query.LostFocus+=delegate{Invalidate();};
        Controls.Add(query);query.HandleCreated+=delegate{SetCue(query.Handle,0x1501,IntPtr.Zero,"搜索设备   Ctrl+F");};
        Shown+=delegate{HomeTab();};
    }
    void HomeTab(){
        leavingPanel=false;
        if(busy)return;
        if(editing){LeaveEditor();if(editing)return;}
        if(!overview){hub.Quit();reopen=true;}else{query.Clear();filter=0;ScrollTo(0,false);FilterItems();}
        desk=picker=details=mapInfo=false;overview=true;hover=0;openId="";query.Visible=true;ActiveControl=null;
        inventoryDue=deltaDue=padsDue=deskNext=0;
        Animate();UpdateTitle();Invalidate();
    }
    void ExitOverview(){
        CancelDrag();
        overview=false;leavingPanel=false;ReleaseFrames();openId="";query.Visible=false;hover=0;reopen=true;
        Animate();
    }
    void Animate(){
        slide=clock.ElapsedMilliseconds;timer.Interval=16;
    }
    float Ease(long since,int duration){
        if(frozen || !motion)return 1;
        double left=1-Math.Min(1,Math.Max(0,(clock.ElapsedMilliseconds-since)/(double)duration));return (float)(1-left*left*left);
    }
    void FilterItems(){
        listVersion++;
        visibleItems=catalog.Filter(filter,query==null?"":query.Text);
        if(scrollGoal>MaximumScroll || scrollY>MaximumScroll)ScrollTo(Math.Min(scrollGoal,MaximumScroll),false);
        if(openId!="" && !visibleItems.Any(x=>x.Id==openId)){CancelDrag();openId="";query.Visible=overview;}
        Invalidate();
    }
    void Rebuild(){
        catalog=Catalog.Combine(nodes,gear,delta,pads,pins);
        FilterItems();if(overview)UpdateTitle();
    }
    void FlipPin(Item item){
        if(Guard())return;
        var before=pins;var next=new HashSet<string>(pins);
        string id=Item.Fingerprint(item.Id);
        if(!next.Remove(id))next.Add(id);
        try{
            SavePins(next);
            Remember((next.Contains(id)?"置顶 · ":"取消置顶 · ")+TrimText(item.Name,12),r=>SavePins(r?next:before));
        }catch{Say("置顶保存失败，请检查目录权限");}
    }
    void SavePins(HashSet<string> next){
        string tmp=pinsFile+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllLines(tmp,next.ToArray());
            if(File.Exists(pinsFile))File.Replace(tmp,pinsFile,null);else File.Move(tmp,pinsFile);
            pins=next;message="";
        }
        finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch{}}
        ClosePanel();ScrollTo(0,false);Rebuild();
    }
    void ReturnUI(Action a){
        try{BeginInvoke((Action)delegate{if(!closing)a();});}catch(InvalidOperationException){}
    }
    int inventoryRevision;
    void ScanInventory(long now){
        int revision=inventoryRevision;
        inventoryBusy=true;inventoryStarted=now;inventoryDue=now+15000;
        ThreadPool.QueueUserWorkItem(delegate{
            List<Node> list=null;
            try{if(focused)list=Inventory.Scan();}catch{}
            ReturnUI(delegate{
                inventoryBusy=false;
                if(!overview || !focused || revision!=inventoryRevision){Invalidate();return;}
                if(list==null){stamp="无法刷新";Invalidate();return;}
                if(nodes.Count==0)turn=clock.ElapsedMilliseconds;
                nodes=list;stamp=DateTime.Now.ToString("HH:mm:ss");Rebuild();
            });
        });
    }
    void ScanDelta(long now){
        deltaBusy=true;deltaStarted=now;deltaDue=now+60000;
        ThreadPool.QueueUserWorkItem(delegate{
            DeskDevice d=null;
            try{if(focused){d=Device.HeadsetPower();if(d!=null)d.Key=Inventory.FromPath(d.Path);}}catch{}
            ReturnUI(delegate{deltaBusy=false;delta=d;if(overview)Rebuild();});
        });
    }
    void RefreshControllers(long now){
        padsDue=now+12000;
        var next=new List<Item>();
        try{
            hub.Pump();
            foreach(var pad in hub.Scan()){
                var x=new Item{Id="PAD:"+pad.Identity,Kind="手柄",Name=pad.Name,Rank=0,Path=pad.Identity,Route=1,
                    Key=Inventory.FromPath(pad.Path),Class=pad.Vendor==0?"":String.Format("VID_{0:X4}&PID_{1:X4}",pad.Vendor,pad.Product)};
                if(!pad.VendorPort){
                    hub.Open(pad);Pad stateNow;x.Active=hub.Read(pad,out stateNow);
                    ApplyPad(x,hub.Sample(pad,x.Active));hub.Close();
                }else{
                    x.Link="飞智接口";x.Note="正在读取";
                    var last=pads.FirstOrDefault(z=>z.Id==x.Id);
                    if(last!=null){x.Value=last.Value;x.Level=last.Level;x.Link=last.Link;x.Source=last.Source;x.Active=last.Active;x.Receiver=last.Receiver;x.Note=last.Note;}
                    controllerBusy=true;
                    ThreadPool.QueueUserWorkItem(delegate{
                        Reading r=null;
                        try{lock(Device.Gate)if(focused && overview && !busy)r=Device.Check();}catch{}
                        ReturnUI(delegate{
                            controllerBusy=false;
                            if(r==null || !overview)return;
                            ApplyPad(x,r);Rebuild();
                        });
                    });
                }
                next.Add(x);
            }
        }catch{message="手柄扫描失败，可在手柄页重新检测。";}
        pads=next;Rebuild();
    }
    static void ApplyPad(Item x,Reading r){
        x.Link=r.Link==""?"手柄接口":r.Link.Replace(" 接收器","");
        x.Wireless=x.Link.Contains("无线") || x.Link.Contains("蓝牙") || x.Link.Contains("2.4");
        x.Receiver=!r.OK && r.Present;x.Active=r.OK;
        x.Value=r.OK?r.Numeric:-1;x.Level=r.OK && r.HasPower?(r.Bars>=0?"≈ ":"")+r.Battery:"";
        x.Source=r.Generic?r.Source:"飞智专用接口 · 每档约 20%";
        x.Note=r.OK?(r.Power<0?"输入在线":r.Charge):r.Reason;
    }
    void OverviewTick(long now){
        if(!controlBusy && now>=inventoryDue && !inventoryBusy && now-inventoryStarted>=1200)ScanInventory(now);
        if(now>=deltaDue && !deltaBusy && now-deltaStarted>=3500)ScanDelta(now);
        RefreshDesk(false);
        if(now>=padsDue && (!motion || !leavingPanel && now-Math.Max(slide,Math.Max(drawerTime,turn))>=275) && !controllerBusy && !checking && !streamRunning)RefreshControllers(now);
        timer.Interval=200;
        if(Working && !frameQueued)Invalidate();
    }
    void ForceOverview(){
        if(SelectedRow!=null && !controlBusy && !managing)StartPanel(SelectedRow);
        if(Working){inventoryDue=0;return;}
        message="";inventoryDue=deltaDue=padsDue=deskNext=0;turn=clock.ElapsedMilliseconds;timer.Interval=16;Invalidate();
    }
    void ClosePanel(){
        CancelDrag();
        if(openId!="" && motion && drawerCache!=null){leavingPanel=true;closeTime=clock.ElapsedMilliseconds;startFraction=Ease(drawerTime,195);}
        openId="";query.Visible=overview;ActiveControl=null;hover=0;Invalidate();}
    void PageBy(int offset){if(openId=="")ScrollTo(scrollGoal+offset*Rows*56,true);}
    void ChangeFilter(int index){filter=index;ScrollTo(0,false);turn=clock.ElapsedMilliseconds;timer.Interval=16;ClosePanel();leavingPanel=false;FilterItems();}
    void OpenPanel(Item x){ScrollTo(scrollY,false);leavingPanel=false;openId=x.Id;StartPanel(x);query.Visible=false;drawerTime=clock.ElapsedMilliseconds;timer.Interval=16;Invalidate();}
    void Jump(Item x){
        if(x.Route==1){ShowDesk(false);ScanPads();var match=devices.FirstOrDefault(c=>c.Identity==x.Path);if(match!=null)SelectPad(match);}
        else if(x.Route>=2){
            if(x.Path!=""){if(x.Route==2)keyboardId=x.Path;else mouseId=x.Path;}
            ShowDesk(true);
        }else if(x.Audio && filter!=2){ChangeFilter(2);query.Clear();}
        else{ChangeFilter(4);query.Text=TrimText(x.Name,56).TrimEnd('…');}
    }
    int OverviewHit(int x,int y){
        if(openId!=""){
            if(x<442 || y<55 || (x>=824 && y<120))return 460;
            if(Ease(drawerTime,195)<0.96f)return 0;
            return PanelHit(x,y);
        }
        if(y>=71 && y<=112 && x>=748 && x<=872)return 401;
        if(y>=71 && y<=112 && x>=520 && x<=731)return x>700 && query.Text!=""?402:403;
        if(x>=729 && x<872 && y>=119 && y<=155)return controlBusy?0:405;
        if(y>=121 && y<=160)for(int i=0;i<5;i++)if(x>=FilterX[i] && x<FilterX[i+1])return 410+i;
        if(x>=27 && x<=873 && y>=193 && y<585){
            if(x>=854 && MaximumScroll>0)return 453;
            int row=(y-193+scrollY%56)/56;
            if(row+FirstRow<visibleItems.Count)return 430+row;
        }
        return 0;
    }
    void OverviewClick(int h){
        if(h>=470){PanelClick(h);return;}
        if(h==401)ForceOverview();
        if(h==402)query.Clear();if(h==403)query.Focus();
        if(h>=410 && h<415)ChangeFilter(h-410);
        if(h==405)QuickRepair(null);
        if(h>=430 && h<438)OpenPanel(visibleItems[FirstRow+h-430]);
        if(h==460)ClosePanel();
        if(h==461 || h==462){
            var item=visibleItems.FirstOrDefault(a=>a.Id==openId);
            if(item==null)return;
            if(h==461)FlipPin(item);else Jump(item);
        }
    }
    protected override void OnMouseWheel(MouseEventArgs e){
        base.OnMouseWheel(e);if(localMap){ScrollRules(e.Delta);return;}if(overview && e.Delta!=0 && openId=="" && dragMode==0)ScrollTo(scrollGoal-e.Delta*84.0/120,true);
    }
    void OverviewKey(KeyEventArgs e){
        if(e.Control && e.KeyCode==Keys.F){ClosePanel();query.Focus();query.SelectAll();}
        else if(e.KeyCode==Keys.F5)ForceOverview();
        else if(e.KeyCode==Keys.Escape && dragMode!=0)CancelDrag();
        else if(e.KeyCode==Keys.Home && !query.Focused && openId=="")ScrollTo(0,true);
        else if(e.KeyCode==Keys.End && !query.Focused && openId=="")ScrollTo(MaximumScroll,true);
        else if(e.KeyCode==Keys.PageDown)PageBy(1);
        else if(e.KeyCode==Keys.PageUp)PageBy(-1);
        else if(e.KeyCode==Keys.Escape){if(openId!="")ClosePanel();else if(query.Text!="")query.Clear();else if(query.Focused)ActiveControl=null;else Hide();}
        else if(e.Control && e.KeyCode==Keys.M)OpenEditor();
        else if(e.Control && e.KeyCode==Keys.T)TopMost=!TopMost;
        else if(e.KeyCode==Keys.Enter && visibleItems.Count>0 && openId=="")OpenPanel(visibleItems[FirstRow]);
        else return;
        e.SuppressKeyPress=true;
    }
}
}
