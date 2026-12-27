using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Threading;
using System.ComponentModel;
namespace PadWatch {
public partial class MonitorForm {
    bool managing,controlBusy;
    int controlEpoch,settingValue=-1,secondaryValue=-1;
    string controlNote="";
    Item SelectedRow {get{return visibleItems.FirstOrDefault(v=>v.Id==openId);}}
    static bool HasSpeed(Item x){return x.Kind=="键盘" || x.Kind=="鼠标";}
    static bool HasBrightness(Item x){return x.Class=="Monitor";}
    void Note(string text){controlNote=text;controlEpoch++;Invalidate();}
    void StartPanel(Item row){
        managing=false;settingValue=secondaryValue=-1;controlNote="";controlEpoch++;
        if(HasSpeed(row)){
            try{settingValue=DeviceControls.Speed(row.Kind=="鼠标",0);secondaryValue=DeviceControls.Secondary(row.Kind=="鼠标");}catch{}
        }
        if(HasBrightness(row)){
            int epoch=controlEpoch;
            ThreadPool.QueueUserWorkItem(delegate{
                int value=-1;try{value=DeviceControls.Brightness(row.Id,0);}catch{}
                ReturnUI(delegate{if(openId==row.Id && controlEpoch==epoch){
                    settingValue=value;Note(value<0?"显示器未提供 DDC/CI 亮度，可用显示设置。":"");
                }});
            });
        }
    }
    internal static Command[] Actions(Item row,bool more){
        bool valid=Maintenance.Valid(Maintenance.Target(row));
        var buttons=new List<Command>();
        if(!valid)return new[]{row.Route>0?Command.Jump:Command.Settings,Command.Recheck,Command.Copy};
        if(more){
            if(Maintenance.CanCycle(row) || Maintenance.CanEnable(row)){
                if(row.Error==22)buttons.Add(Command.Enable);
                else{buttons.Add(Command.Restart);buttons.Add(Command.Disable);}
            }
            buttons.AddRange(new[]{Command.Driver,Command.Optional,Command.Scan,Command.Properties,Command.Copy,Command.Recheck});
        }else{
            buttons.Add(Maintenance.Primary(row));
            if(row.Error!=0){
                buttons.Add(row.Error==28?(DriverSource.Model(row.Id)!=""?Command.Catalog:Command.Optional):Command.Driver);
                buttons.Add(Command.Recheck);
            }else{
                if(row.Audio)buttons.Add(Command.Sound);
                else if(row.Route>0)buttons.Add(Command.Settings);
                else if(Maintenance.Specific(row,false)!="")buttons.Add(Command.Specific);
                else if(Maintenance.CanCycle(row))buttons.Add(Command.Restart);
                else buttons.Add(Command.Driver);
            }
            buttons.Add(Command.Properties);buttons.Add(Command.More);
            if(Maintenance.Plan(row)!="")buttons.Insert(0,Command.Quick);
        }
        return buttons.Distinct().ToArray();
    }
    static int ActionTop(Item x,bool more){return more?244:x.Error!=0?307:353;}
    static int ControlCount(Item x){
        if(x.Error!=0)return 0;
        if(HasSpeed(x))return 2;
        if(HasBrightness(x))return 1;
        return Math.Min(x.Endpoints.Count,2);
    }
    int PanelHit(int x,int y){
        var row=SelectedRow;if(row==null)return 0;
        if(x<472 || x>=870)return 0;
        if(y>=547 && y<585)return x<621?461:492;
        if(controlBusy)return 0;
        if(!managing){
            for(int i=0;i<ControlCount(row);i++){
                if(y<207+60*i || y>=264+60*i)continue;
                if(y>=238+60*i && x>=473 && x<=739 && ReadValue(row,i)>=0)return 495+i;
                if(HasSpeed(row)||HasBrightness(row)){if(settingValue<0)return 0;}
                else if(row.Endpoints[i].Volume<0)return 0;
                if(ReadValue(row,i)<0)return 0;
                if(x>=653 && x<701 && y<238+60*i)return 480+3*i;
                if(x>=706 && x<754 && y<238+60*i)return 481+3*i;
                if(x>=761 && !HasSpeed(row) && !HasBrightness(row) && row.Endpoints.Count>i)return 482+3*i;
            }
        }
        if(!managing && HasBrightness(row) && settingValue>=0 && row.Error==0 && y>=271 && y<307)return 487+Math.Min(2,(x-472)/134);
        int offset=y-ActionTop(row,managing);
        if(offset<0 || offset%47>=36 || x>=662 && x<679)return 0;
        int idx=offset/47*2+(x>=679?1:0);
        return idx<Actions(row,managing).Length?470+idx:0;
    }
    void PanelClick(int h){
        Item row=SelectedRow;if(row==null)return;
        if(h==492){if(managing){managing=false;Note("");}else ClosePanel();return;}
        if(controlBusy)return;
        try{
            if(h>=480 && h<490 && Guard())return;
            if(h>=487 && h<=489 && HasBrightness(row)){SetValue(row,0,new[]{25,55,85}[h-487]);return;}
            if(h>=480 && h<486){Adjust(row,(h-480)/3,(h-480)%3);return;}
            var items=Actions(row,managing);
            if(h<470 || h>=470+items.Length)return;
            RunPanel(row,items[h-470]);
        }catch(Exception ex){Note("未完成 · "+ex.Message);}
    }
    void Adjust(Item x,int channel,int button){
        if(channel>=ControlCount(x))return;
        if(button==2 && !HasSpeed(x) && !HasBrightness(x)){
            var ep=x.Endpoints[channel];
            Tune(x,channel,ep.Muted?0:1,true);return;
        }
        int old=ReadValue(x,channel);
        if(old>=0)SetValue(x,channel,DeviceControls.Change(old,button==0?-1:1,Minimum(x,channel),Maximum(x,channel)));
    }
    void Schedule(Item row,Func<string> action,bool refresh,Action<bool> finished=null){
        if(refresh)inventoryRevision++;
        controlBusy=true;Note("正在处理，请稍候…");
        ThreadPool.QueueUserWorkItem(delegate{
            string result;bool ok=false;
            try{result=action();ok=true;}
            catch(Win32Exception e){result=e.NativeErrorCode==1223?"已取消操作":"Windows 未完成操作 · 代码 "+e.NativeErrorCode;}
            catch(Exception e){result="未完成 · "+TrimText(e.Message,35);}
            List<Node> updated=null;
            if(refresh)try{updated=Inventory.Scan();}catch{}
            ReturnUI(delegate{
                controlBusy=false;
                if(refresh && updated==null){inventoryDue=0;result+=" · 请重新刷新";}
                if(updated!=null){nodes=updated;stamp=DateTime.Now.ToString("HH:mm:ss");inventoryDue=clock.ElapsedMilliseconds+15000;Rebuild();}
                if(finished!=null)finished(ok);
                if(openId==row.Id){if(updated!=null && SelectedRow.Error!=row.Error)managing=false;Note(result);}
                else{message=TrimText(row.Name,16)+" · "+TrimText(result,30);Note("");}
            });
        });
    }
    void RunPanel(Item row,Command command){
        string id=Maintenance.Target(row);
        if(command!=Command.Copy && command!=Command.Catalog && command!=Command.Recheck && command!=Command.Jump &&
            command!=Command.More && command!=Command.Sound && Guard())return;
        switch(command){
            case Command.Settings:case Command.Optional:Maintenance.OpenSettings(row,command==Command.Optional);return;
            case Command.More:managing=true;Note("");return;
            case Command.Catalog:
                string model=DriverSource.Model(row.Id);
                if(model!=""){
                    Clipboard.SetText("https://www.catalog.update.microsoft.com/Search.aspx?q="+Uri.EscapeDataString(model));
                    Note("已复制微软更新目录链接，粘贴到浏览器查找驱动。");
                }
                return;
            case Command.Quick:QuickRepair(row);return;
            case Command.Specific:
                string uri=Maintenance.Specific(row,true);
                if(uri!="")System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:"+uri){UseShellExecute=true});
                return;
            case Command.Sound:
                ChangeFilter(2);query.Clear();
                if(row.Endpoints.Count>0){int index=visibleItems.FindIndex(v=>v.Id==row.Endpoints[0].Id);if(index>=0)ScrollTo(index*56,false);}
                return;
            case Command.Jump:Jump(row);return;
            case Command.Properties:Maintenance.Properties(Handle,id);inventoryDue=0;return;
            case Command.Copy:
                Clipboard.SetText(row.Name+"\r\n"+row.Kind+" / "+row.Class+" / "+row.Link+"\r\n"+row.Status+"\r\n"+row.Why+
                    "\r\n设备实例 "+id);
                Note("已复制诊断信息，含设备实例标识。");return;
            case Command.Recheck:
                deltaDue=deskNext=padsDue=0;
                Schedule(row,delegate{
                    if(!Maintenance.Valid(id))return "已请求重新检测手柄";
                    int now=Maintenance.Status(id);
                    return now<0?"未检测到此设备":now==0?"Windows 当前没有报告错误":"复检结果 · 代码 "+now;
                },true);return;
        }
        if(MessageBox.Show(this,Maintenance.Warning(command,row),Maintenance.Caption(command,row),
            MessageBoxButtons.OKCancel,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
        Schedule(row,delegate{
            int before=Maintenance.Status(id);
            if(before<0)return "设备已离线，请重新检测。";
            if(before!=row.Error)return "设备状态已变化，请重新选择操作。";
            int rc=Maintenance.Run(command,row);
            int after=Maintenance.Status(id);
            if(rc==0 && command!=Command.Disable){
                for(int i=0;i<6 && (after<0 || before!=0 && after==before);i++){
                    Thread.Sleep(400);after=Maintenance.Status(id);
                }
            }
            return Maintenance.Result(command,rc,before,after);
        },true);
    }
    void PanelButton(Art a,int id,string text,int x,int y,int width,bool primary,bool danger,bool disabled){
        if(configLocked && id>=480)disabled=true;
        int fill=disabled?0xf2f3f7:danger?(hover==id?0xffdce1:0xffe9ec):primary?(hover==id?0x3c34c9:Jade):hover==id?0xe0e3fd:0xeff1fa;
        a.Box(x,y,width,36,9,fill);
        a.Text(text,x+width/2,y+18,14,disabled?Muted:danger?Red:primary?Back:White,true,1);
    }
    void DrawControls(Art a,Item row){
        a.Box(442,53,458,595,0,Panel);a.Stroke(Line,1,442,53,442,647);
        a.Text(managing?"管理与修复":PanelTitle(row),473,86,15,Jade,true);a.Text("×",849,86,23,White,false,1);
        a.Box(470,111,42,42,12,row.Alert?0xffefdd:0xeeeefe);
        Symbol(a,row.Kind,478,119,row.Alert?Orange:Jade);
        a.Text(FitDesk(a,row.Name,338,19),523,132,19,White,true);
        a.Text(FitDesk(a,row.Kind+"   ·   "+row.Link+"   ·   "+row.Status,282,14),473,173,14,row.Alert?Orange:Sub);
        a.Text(row.Level,867,172,17,row.Low?Orange:Jade,true,2);
        a.Stroke(Line,1,473,196,868,196);
        if(managing){
            a.Text(FitDesk(a,Maintenance.Target(row),390,14),473,220,14,Sub);
        }else if(row.Error!=0){
            a.Text(FitDesk(a,row.Why,393,14),473,223,14,Orange,true);
            string remedy=row.Error==14?"保存工作并自行重启电脑，之后再重新检测。":row.Error==28?"先匹配本机驱动，缺失时再查询 Windows 更新。":
                row.Error==22?"启用设备后重新检查 Windows 状态。":
                Maintenance.CanCycle(row)?"先重启该设备，若仍异常再检查驱动。":"请先查看该设备的 Windows 属性及驱动。";
            a.Text(remedy,473,256,14,White);
            a.Text(FitDesk(a,Maintenance.Target(row),390,13),473,282,13,Muted);
        }else{
            DrawDeviceSettings(a,row);
        }
        int top=ActionTop(row,managing);
        Command[] commands=Actions(row,managing);
        for(int i=0;i<commands.Length;i++){
            Command c=commands[i];
            PanelButton(a,470+i,Maintenance.Caption(c,row),i%2==0?473:679,top+47*(i/2),189,!managing && i==0,c==Command.Disable,controlBusy || configLocked && c!=Command.More && c!=Command.Recheck && c!=Command.Jump && c!=Command.Copy && c!=Command.Sound && c!=Command.Catalog);
        }
        a.Text(FitDesk(a,configLocked?"配置已锁定，解锁后可调节参数。":controlNote!=""?controlNote:managing?"更新驱动和硬件扫描可能需要管理员权限。":!Maintenance.Valid(Maintenance.Target(row))?"当前接口未提供独立的 Windows 设备标识。":"点击「管理与修复」可检查驱动、扫描硬件。",389,13),473,510,13,controlNote==""?Muted:Orange);
        a.Stroke(Line,1,473,532,868,532);
        DeskButton(a,461,row.Pin?"取消置顶":"置顶设备",473,548,141,false);
        DeskButton(a,492,managing?"返回设备控制":"返回列表",630,548,238,false);
        a.Text(configLocked?"已锁定 · 仅可查看":"Esc  返回总览",473,614,13,Muted);
    }
}
}
