using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
namespace PadWatch {
public partial class MonitorForm {
    readonly Hub hub=new Hub();
    List<Controller> devices=new List<Controller>();
    Controller active,previous;
    class Snapshot {
        public int drops;
        public List<Reading> samples;
        public List<string> messages;
    }
    readonly Dictionary<string,Snapshot> saved=new Dictionary<string,Snapshot>();
    static string RecordKey(Controller c){
        return c.SerialFreeId+" / "+(c.Path!=""?c.Path:c.Slot>=0?"slot "+c.Slot:c.Key)+" / "+c.Name;
    }
    void KeepHistory(){
        if(active==null)return;
        if(saved.Count>=24)saved.Remove(saved.Keys.First());
        saved[RecordKey(active)]=new Snapshot{drops=disconnections,samples=history.ToList(),messages=events.ToList()};
    }
    void LoadHistory(Controller d){
        if(d==null)return;
        events.Clear();history.Clear();disconnections=0;
        Snapshot data;
        if(saved.TryGetValue(RecordKey(d),out data)){
            events.AddRange(data.messages);history.AddRange(data.samples);disconnections=data.drops;
        }
    }
    string DiagnosticName{get{return active!=null?active.Name:previous==null?"手柄监测":previous.Name;}}
    int selection,pickerPage;
    bool picker,reopen,mapInfo;
    string DeviceName {get{return active==null?"等待连接":active.Name;}}
    string InputName {get{return active==null?"待连接":active.Input;}}
    bool CanMap {get{return active!=null && active.VendorPort && current.OK && current.Firmware=="7.1.5.4";}}
    bool IsGeneric {get{return active!=null?!active.VendorPort:previous==null || !previous.VendorPort;}}
    string Metric {get{return IsGeneric?"输入在线率":"查询应答率";}}
    static string TrimText(string s,int n){return s.Length<=n?s:s.Substring(0,n-1)+"…";}
    static bool Equivalent(Controller a,Controller b){
        if(a==null || b==null || a.Vendor!=b.Vendor || a.Product!=b.Product || a.VendorPort!=b.VendorPort)return false;
        if(a.Path.Length>0 && b.Path.Length>0)return String.Equals(a.Path,b.Path,StringComparison.OrdinalIgnoreCase);
        return a.Name==b.Name && a.Slot==b.Slot;
    }
    void ScanPads(){
        bool init=reopen;reopen=false;
        var found=hub.Scan();
        bool changed=devices.Count!=found.Count || !devices.Select(c=>c.Identity).SequenceEqual(found.Select(c=>c.Identity));
        devices=found;
        if(pickerPage*4>=devices.Count)pickerPage=0;
        Controller same=active==null?null:found.Find(c=>c.Identity==active.Identity && c.VendorPort==active.VendorPort);
        if(same==null && init && active!=null && found.Count(c=>Equivalent(active,c))==1)same=found.Find(c=>Equivalent(active,c));
        if(same==null){
            if(active!=null && !init){
                Log(TrimText(active.Name,30)+" 已断开");if(hasInput)disconnections++;
                if(history.Count==0 || history[history.Count-1].OK){
                    history.Add(new Reading{Generic=IsGeneric,Reason="设备已断开",Stamp=DateTime.Now});
                    if(history.Count>30)history.RemoveAt(0);
                }
            }
            if(found.Count>0 || active!=null)SelectPad(found.FirstOrDefault());
            else if(history.Count==0){current=new Reading{Generic=true,Reason=hub.Enabled?"正在等待手柄":"XInput 模式 · "+hub.Error};UpdateTitle();}
        }else{
            bool restart=init || same.Id!=active.Id || (same.Id!=0 && hub.joystick==IntPtr.Zero);
            active=same;slot=same.Slot;
            if(restart)hub.Open(same);
        }
        if(changed||init)Invalidate();
    }
    void SelectPad(Controller d){
        KeepHistory();if(active!=null)previous=active;
        selection++;active=d;slot=d==null?-1:d.Slot;
        hub.Open(d);state=new Pad();hasInput=false;nextCheck=0;levelStart=-1;
        lastGood=null;lowWarned=false;LoadHistory(d);copyUntil=0;
        current=new Reading{Generic=IsGeneric,Reason=d==null?"正在等待手柄":"正在读取设备"};
        if(iconBars!=-1){
            Icon old=trayIcon;trayIcon=Art.IconFor(-1);tray.Icon=trayIcon;iconBars=-1;
            if(old!=null)old.Dispose();
        }
        for(int i=0;i<4;i++)traySlots[i].Checked=false;
        if(d!=null)Log("已选择 "+TrimText(d.Name,35));
        UpdateTitle();Invalidate();
    }
    void MappingInfo(Art a){
        a.Stroke(Blue,2,38,85,31,92,38,99);a.Text("返回监测",50,92,16,hover==201?White:Blue,true);
        a.Text("按键映射",179,92,19,White,true);
        Btn(a,202,"重新检测",752,73,120,39);
        a.Box(28,128,844,254,15,Panel,Line);
        string reason=active==null?"请连接黑武士 5 Pro":!active.Vader?"当前手柄仅支持输入监测":
            !active.VendorPort?"未找到唯一的飞智配置接口":!current.OK?"正在等待手柄响应":"当前固件暂不支持映射";
        string note=active==null?"可使用 USB 数据线或 2.4 GHz 接收器。":!active.Vader?"蓝牙兼容模式和其他品牌手柄无法使用飞智配置接口。":
            !active.VendorPort?"请只保留一个接口，然后重新检测。":!current.OK?"请唤醒手柄。若持续无响应，请退出其他配置软件。":
            "当前固件为 "+current.Firmware+"，支持的版本为 7.1.5.4。";
        a.Text(CanMap?"已就绪 · 黑武士 5 Pro":reason,450,192,23,CanMap?Mint:White,true,1);
        a.Text(CanMap?"按下原键，松开后再按目标键。也可以用鼠标选择。":note,450,238,15,Sub,false,1);
        Btn(a,205,CanMap?"进入按键录入":"查看手柄列表",264,285,194,46,true);
        Btn(a,206,"配置命名",472,285,164,46);
        Guide(a,403);
    }
    int PickerHit(int x,int y){
        if(Inside(x,y,24,65,147,52))return 201;
        if(Inside(x,y,752,65,120,52))return 202;
        if(mapInfo)return Inside(x,y,264,285,194,46)?205:Inside(x,y,472,285,164,46)?206:0;
        if(pickerPage>0 && Inside(x,y,640,74,42,38))return 203;
        if((pickerPage+1)*4<devices.Count && Inside(x,y,691,74,42,38))return 204;
        for(int i=0;i<4 && i+pickerPage*4<devices.Count;i++)if(Inside(x,y,28,128+i*66,844,60))return 210+i;
        return 0;
    }
    void PickerClick(int h){
        if(h==201)picker=mapInfo=false;
        if(h==206)RenameSlots();
        if(h==205){
            mapInfo=false;pickerPage=0;
            if(CanMap){picker=false;OpenEditor();}
        }
        if(h==202){nextSlot=0;nextCheck=0;}
        if(h==203)pickerPage--;
        if(h==204)pickerPage++;
        if(h>=210 && h<214){
            int k=pickerPage*4+h-210;
            if(k<devices.Count){
                if(active==null || devices[k].Identity!=active.Identity)SelectPad(devices[k]);
                picker=false;
            }
        }
        hover=0;Invalidate();
    }
    void Guide(Art a,int y){
        a.Box(28,y,844,206,16,Panel,Line);
        a.Text("连接指南",52,y+30,17,White,true);
        string[] methods={"USB 有线","蓝牙","2.4 GHz 接收器"};
        string[] desc={"使用支持数据传输的 USB 线。在 PC 模式下连接，程序会自动检测。",
            "在 Windows 里配对为游戏手柄。黑武士 5 Pro 可能显示为 Xbox Wireless Controller。",
            "插入对应的接收器并唤醒手柄。若同时使用 USB 线，建议先拔下闲置接收器。"};
        for(int i=0;i<3;i++){
            a.Text(methods[i],52,y+69+33*i,14,Blue,true);a.Text(desc[i],203,y+69+33*i,14,Sub);
        }
        a.Stroke(Line,1,51,y+157,848,y+157);
        a.Text(hub.Enabled?"通用手柄可监测输入。飞智板载映射需要已识别的黑武士 5 Pro 有线或接收器接口及适配固件。":"仅 XInput 可用。请检查程序目录写权限及 SDL3.dll 的版本。",52,y+180,13,hub.Enabled?Muted:Orange);
    }
    void Picker(Art a){
        if(mapInfo){MappingInfo(a);return;}
        a.Stroke(Blue,2,38,85,31,92,38,99);a.Text("返回监测",50,92,16,hover==201?White:Blue,true);
        a.Text("已检测到 "+devices.Count+" 个设备",180,92,15,Sub);
        if(devices.Count>4){Btn(a,203,"‹",640,74,42,38,false,pickerPage>0);Btn(a,204,"›",691,74,42,38,false,(pickerPage+1)*4<devices.Count);}
        Btn(a,202,"重新检测",752,73,120,39);
        if(devices.Count==0){
            a.Box(28,128,844,254,15,Panel,Line);
            a.Text("暂未发现游戏手柄",450,229,23,White,true,1);
            a.Text("连接后会自动出现在这里，也可用 Windows 的 joy.cpl 检查输入。",450,277,15,Sub,false,1);
        }
        for(int i=0;i<4 && i+4*pickerPage<devices.Count;i++){
            int k=i+4*pickerPage,y=128+i*66;
            Controller c=devices[k];bool on=active!=null && c.Identity==active.Identity;
            a.Box(28,y,844,60,11,on?0x213250:hover==210+i?0x27344a:Panel,on?Blue:Line);
            a.Num((k+1).ToString("00"),51,y+30,16,on?Blue:Muted,true);
            a.Text(TrimText(c.Name,33),96,y+18,15,White,true);
            string link=on && current.OK?current.Link:Bus.Label(c,0);
            a.Text(c.Input+"    /    "+link+"    "+c.SerialFreeId,96,y+41,13,Sub);
            a.Text(on?"当前监测":"选择此手柄",845,y+30,14,on?Mint:Blue,true,2);
        }
        Guide(a,403);
    }
    void Head(Art a){
        string title=DeviceName;float size=24;
        using(Font f=new Font("Microsoft YaHei UI",size,FontStyle.Bold,GraphicsUnit.Pixel)){
            while(title.Length>1 && a.g.MeasureString(title,f).Width>315)title=title.Substring(0,title.Length-1);
            if(title!=DeviceName)title+="…";
            int pos=32+(int)a.g.MeasureString(title,f).Width;
            a.Text(title,28,91,size,White,true);
            int c=focused && (hasInput||current.OK)?Mint:Orange;
            string status=!focused?"已暂停":active==null?"搜索中":Status;
            a.Box(pos,78,93,27,14,c==Mint?0x15332f:0x3e3024);a.Dot(pos+14,91.5f,3.5f,c);
            a.Text(status,pos+24,91,13,c,true);
        }
        string sub=active==null?"支持 USB 有线、蓝牙和无线接收器":current.Reason;
        if(active!=null && current.OK)sub=current.Link+"    /    "+(IsGeneric?InputName+"    "+active.SerialFreeId:
            "手柄固件  "+current.Firmware+(current.Dongle==""?"":"    /    接收器固件  "+current.Dongle));
        a.Text(sub,29,124,14,Sub);
        Btn(a,60,"手柄列表  "+devices.Count,479,79,125,40,devices.Count>1);
        Btn(a,7,"按键映射",616,79,128,40,true);
    }
    void GenericBattery(Art a){
        int pct=current.Percent;
        if(pct>=0){
            a.Num(pct+"%",49,232,46,White,true);
            a.Text(current.Source,418,183,13,Blue,true,2);
            a.Text(!focused?"上次读数":current.Power>=0?current.Charge:"系统读数",418,238,14,Sub,false,2);
            a.Box(52,278,365,14,5,0x304057);a.Box(52,278,365*pct/100f,14,5,pct<=20?Orange:Mint);
        }else if(current.Level>=0){
            a.Text(current.Battery,51,233,31,White,true);a.Text("XInput 电量档位",418,235,14,Sub,false,2);
            for(int i=0;i<3;i++)a.Box(52+i*123,278,118,14,4,i<current.Level?current.Level==1?Orange:Mint:Line);
        }else{
            a.Num("—",49,230,38,Sub,true);
            a.Text(!focused?"已暂停":current.Power>=0?current.Charge:"未上报电量",418,232,15,Sub,true,2);
            a.Text("可继续查看按键、摇杆与连接状态。",51,284,14,Muted);
        }
    }
    void Raw(Art a){
        a.Text("原始按钮信号",52,368,17,White,true);
        a.Text("方向帽  "+(hub.Hat==0?"居中":hub.Hat.ToString()),848,366,14,Sub,false,2);
        a.Text("按钮按设备编号显示",51,399,13,Sub);
        for(int i=0;i<hub.ButtonCount;i++){
            int x=52+(i%16)*30,y=420+i/16*36;
            bool on=(hub.Buttons&(1UL<<i))!=0;
            a.Box(x,y,26,28,6,on?Mint:0x202f46);a.Num((i+1).ToString(),x+13,y+14,12,on?Back:Sub,true,1);
        }
        for(int i=0;i<hub.AxisCount;i++){
            int x=555+i/6*150,y=403+i%6*29;
            a.Num("Axis "+(i+1),x,y,13,Sub);a.Num(hub.Axes[i].ToString(),x+132,y,14,White,true,2);
        }
    }
    void Live(Art a){
        if(active!=null && !active.Standard){Raw(a);return;}
        a.Text("实时输入",52,368,17,White,true);
        a.Text(focused?InputInfo:"监测已暂停",848,368,13,hasInput?Mint:Orange,false,2);
        a.Controller(450,464,state,hub.Labels);Axis(a,52,true);Axis(a,662,false);
        if(hub.Extras!=0){
            string[] extra={"功能键","右背键 1","左背键 1","右背键 2","左背键 2","触控板","功能键 2","功能键 3","功能键 4","功能键 5","功能键 6"};
            string down=(hub.Extras&32)!=0?"Home":"";
            for(int i=0;i<extra.Length;i++)if((hub.Extras&(1<<(15+i)))!=0)down+="  "+extra[i];
            a.Text(TrimText(down.Trim(),34),450,575,13,Mint,true,1);
        }
    }
}
}
