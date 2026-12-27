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
    int controlEpoch,settingValue=-1;
    string controlNote="";
    Item SelectedRow {get{return visibleItems.FirstOrDefault(v=>v.Id==openId);}}
    static bool HasSpeed(Item x){return x.Kind=="键盘" || x.Kind=="鼠标";}
    static bool HasBrightness(Item x){return x.Class=="Monitor";}
    void Note(string text){controlNote=text;controlEpoch++;Invalidate();}
    void StartPanel(Item row){
        managing=false;settingValue=-1;controlNote="";controlEpoch++;
        if(HasSpeed(row)){
            try{settingValue=DeviceControls.Speed(row.Kind=="鼠标",0);}catch{}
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
                buttons.Add(row.Error==28?Command.Optional:Command.Driver);
                buttons.Add(Command.Recheck);
            }else{
                if(row.Audio)buttons.Add(Command.Sound);
                else if(row.Route>0)buttons.Add(Command.Settings);
                else if(Maintenance.CanCycle(row))buttons.Add(Command.Restart);
                else buttons.Add(Command.Driver);
            }
            buttons.Add(Command.Properties);buttons.Add(Command.More);
        }
        return buttons.Distinct().ToArray();
    }
    static int ActionTop(Item x,bool more){return more?244:x.Error!=0?307:353;}
    static int ControlCount(Item x){
        if(x.Error!=0)return 0;
        if(HasSpeed(x)||HasBrightness(x))return 1;
        return Math.Min(x.Endpoints.Count,2);
    }
    int PanelHit(int x,int y){
        var row=SelectedRow;if(row==null)return 0;
        if(x<472 || x>=870)return 0;
        if(y>=547 && y<585)return x<621?461:492;
        if(controlBusy)return 0;
        if(!managing){
            for(int i=0;i<ControlCount(row);i++){
                if(y<216+60*i || y>=252+60*i)continue;
                if(HasSpeed(row)||HasBrightness(row)){if(settingValue<0)return 0;}
                else if(row.Endpoints[i].Volume<0)return 0;
                if(x>=653 && x<701)return 480+3*i;
                if(x>=706 && x<754)return 481+3*i;
                if(x>=761 && !HasSpeed(row) && !HasBrightness(row) && row.Endpoints.Count>i)return 482+3*i;
            }
        }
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
            if(h>=480 && h<486){Adjust(row,(h-480)/3,(h-480)%3);return;}
            var items=Actions(row,managing);
            if(h<470 || h>=470+items.Length)return;
            RunPanel(row,items[h-470]);
        }catch(Exception ex){Note("未完成 · "+ex.Message);}
    }
    void Adjust(Item x,int channel,int button){
        int dir=button==0?-1:1;
        if(HasSpeed(x)){
            bool mouse=x.Kind=="鼠标";
            settingValue=DeviceControls.Speed(mouse,dir);
            Note(mouse?"已调整 Windows 指针速度，适用于全部鼠标":"已调整 Windows 按键重复速度，适用于全部键盘");
            return;
        }
        if(HasBrightness(x)){
            if(settingValue<0){Note("正在读取或此显示器不支持亮度控制。");return;}
            Schedule(x,delegate{
                int value=DeviceControls.Brightness(x.Id,5*dir);
                ReturnUI(delegate{if(openId==x.Id)settingValue=value;});
                return value<0?"未能确认亮度，请检查显示器 DDC/CI 设置":"显示器亮度已读取 · "+value+"%";
            },false);
            return;
        }
        if(channel>=x.Endpoints.Count)return;
        var ep=x.Endpoints[channel];
        if(ep.Volume<0){Note("通道不支持调节，请打开声音设置。");return;}
        Schedule(x,()=>AudioInfo.Adjust(ep.Id,button==2?0:dir*5,!ep.Muted),true);
    }
    void Schedule(Item row,Func<string> action,bool refresh){
        if(refresh)inventoryRevision++;
        controlBusy=true;Note("正在处理，请稍候…");
        ThreadPool.QueueUserWorkItem(delegate{
            string result;
            try{result=action();}
            catch(Win32Exception e){result=e.NativeErrorCode==1223?"已取消操作":"Windows 未完成操作 · 代码 "+e.NativeErrorCode;}
            catch(Exception e){result="未完成 · "+TrimText(e.Message,35);}
            List<Node> updated=null;
            if(refresh)try{updated=Inventory.Scan();}catch{}
            ReturnUI(delegate{
                controlBusy=false;
                if(refresh && updated==null){inventoryDue=0;result+=" · 请重新刷新";}
                if(updated!=null){nodes=updated;stamp=DateTime.Now.ToString("HH:mm:ss");inventoryDue=clock.ElapsedMilliseconds+15000;Rebuild();}
                if(openId==row.Id){if(updated!=null && SelectedRow.Error!=row.Error)managing=false;Note(result);}
                else{message=TrimText(row.Name,16)+" · "+TrimText(result,30);Note("");}
            });
        });
    }
    void RunPanel(Item row,Command command){
        string id=Maintenance.Target(row);
        switch(command){
            case Command.Settings:case Command.Optional:Maintenance.OpenSettings(row,command==Command.Optional);return;
            case Command.More:managing=true;Note("");return;
            case Command.Sound:
                ChangeFilter(2);query.Clear();
                if(row.Endpoints.Count>0){int index=visibleItems.FindIndex(v=>v.Id==row.Endpoints[0].Id);if(index>=0)page=index/Rows;}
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
        int fill=disabled?0x1c2636:danger?(hover==id?0x663342:0x442834):primary?(hover==id?0x94f1dc:Jade):hover==id?0x334960:0x223149;
        a.Box(x,y,width,36,9,fill);
        a.Text(text,x+width/2,y+18,14,disabled?Muted:danger?Red:primary?Back:White,true,1);
    }
    void DrawControls(Art a,Item row){
        a.Box(442,53,458,595,0,Panel);a.Stroke(Line,1,442,53,442,647);
        a.Text(managing?"管理与修复":"设备控制",473,86,15,Sub,true);a.Text("×",849,86,23,White,false,1);
        Symbol(a,row.Kind,473,119,Jade);
        a.Text(FitDesk(a,row.Name,352,19),515,132,19,White,true);
        a.Text(FitDesk(a,row.Kind+"   ·   "+row.Link+"   ·   "+row.Status,282,14),473,173,14,row.Alert?Orange:Sub);
        a.Text(row.Level,867,172,17,row.Low?Orange:Jade,true,2);
        a.Stroke(Line,1,473,196,868,196);
        if(managing){
            a.Text(FitDesk(a,Maintenance.Target(row),390,14),473,220,14,Sub);
        }else if(row.Error!=0){
            a.Text(FitDesk(a,row.Why,393,14),473,223,14,Orange,true);
            string remedy=row.Error==14?"保存工作并自行重启电脑，之后再重新检测。":row.Error==28?"在更新向导中搜索匹配驱动，或查看可选更新。":
                row.Error==22?"启用设备后重新检查 Windows 状态。":
                Maintenance.CanCycle(row)?"先重启该设备，若仍异常再检查驱动。":"请先查看该设备的 Windows 属性及驱动。";
            a.Text(remedy,473,256,14,White);
            a.Text(FitDesk(a,Maintenance.Target(row),390,13),473,282,13,Muted);
        }else{
            int count=ControlCount(row);
            for(int i=0;i<count;i++){
                int y=216+60*i,id=480+i*3;
                bool speed=HasSpeed(row),brightness=HasBrightness(row);
                string text;
                bool can;
                if(speed || brightness){
                    string title=brightness?"亮度":row.Kind=="鼠标"?"指针速度":"重复速度";
                    text=title+"    "+(settingValue<0?"—":settingValue+(brightness?"%":row.Kind=="鼠标"?" / 20":" / 31"));can=settingValue>=0;
                    a.Text(brightness?"DDC/CI":"系统全局",817,y+18,13,Sub,false,1);
                }else{
                    Node ep=row.Endpoints[i];can=ep.Volume>=0;
                    text=(ep.Default?"默认":"")+ep.Role+"   "+(can?ep.Volume+"%":"—");
                    PanelButton(a,id+2,ep.Muted?"取消静音":"静音",761,y,107,ep.Muted,false,!can||controlBusy);
                }
                a.Text(text,473,y+18,15,White,true);
                PanelButton(a,id,"−",653,y,48,false,false,!can||controlBusy);
                PanelButton(a,id+1,"＋",706,y,48,false,false,!can||controlBusy);
            }
            if(count==0){
                a.Text(FitDesk(a,row.Why,386,14),473,230,14,White);
                a.Text(FitDesk(a,row.Source!=""?row.Source:"可在设备属性中管理当前设备及驱动。",386,14),473,266,14,Sub);
            }else if(count==1)a.Text(FitDesk(a,HasSpeed(row)?"此设置对同类键鼠全局生效。":HasBrightness(row)?"每次调节约 5%，需显示器支持 DDC/CI。":row.Why,390,14),473,281,14,Sub);
            a.Text(row.Receiver?"接收器已接入，设备在线状态尚未确认。":row.Low?"电量偏低，请及时充电。":row.Audio?"音量与静音作用于对应 Windows 通道。":"快捷操作",473,327,13,row.Low?Orange:Muted);
        }
        int top=ActionTop(row,managing);
        Command[] commands=Actions(row,managing);
        for(int i=0;i<commands.Length;i++){
            Command c=commands[i];
            PanelButton(a,470+i,Maintenance.Caption(c,row),i%2==0?473:679,top+47*(i/2),189,!managing && i==0,c==Command.Disable,controlBusy);
        }
        a.Text(FitDesk(a,controlNote!=""?controlNote:managing?"更新驱动和硬件扫描可能需要管理员权限。":!Maintenance.Valid(Maintenance.Target(row))?"当前接口未提供独立的 Windows 设备标识。":"点击「管理与修复」可检查驱动、扫描硬件。",389,13),473,510,13,controlNote==""?Muted:Orange);
        a.Stroke(Line,1,473,532,868,532);
        DeskButton(a,461,row.Pin?"取消置顶":"置顶设备",473,548,141,false);
        DeskButton(a,492,managing?"返回设备控制":"返回列表",630,548,238,false);
        a.Text("Esc  返回总览",473,614,13,Muted);
    }
}
}
