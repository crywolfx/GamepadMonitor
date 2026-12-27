using System;
using System.Drawing;
using System.Windows.Forms;

namespace PadWatch {
public partial class MonitorForm {
    const int White=Art.White,Sub=Art.Sub,Muted=Art.Muted,Blue=Art.Blue,Mint=Art.Mint,
              Orange=Art.Orange,Panel=Art.Panel,Line=Art.Line,Back=Art.Back,Red=Art.Red;
    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);if(overview)PaintDashboard(e.Graphics);else Render(e.Graphics,zoom);
        QueueFrame();
    }
    void Render(Graphics gr,float scale){
        gr.Clear(Art.Ink(Back));gr.ScaleTransform(scale,scale);Art a=new Art(gr);
        a.Box(0.5f,0.5f,W-1,H-1,9,Back,Line);
        a.Logo(24,8,36);a.Text("星枢",69,26,17,White,true);a.Num("ORBIT",111,26,15,Jade,true);
        if(hover>0 && hover<4)a.Box(hover==1?745:hover==2?804:851,7,42,36,8,Line);
        int pin=TopMost?Mint:hover==1?White:Sub;
        a.Stroke(pin,1.6f,761,18,771,18,769,20,769,25,773,29,759,29,763,25,763,20,761,18);
        a.Stroke(pin,1.6f,766,29,766,34);
        a.Stroke(hover==2?White:Sub,1.5f,818,26,830,26);
        a.Stroke(hover==3?White:Sub,1.6f,866,20,878,32);a.Stroke(hover==3?White:Sub,1.6f,878,20,866,32);
        a.Stroke(0x212c3d,1,1,52,899,52);
        Tabs(a);
        if(overview)OverviewPage(a);else if(desk)DesktopPage(a);else if(editing)Editor(a);else if(picker)Picker(a);else if(details)Records(a);else Home(a);
    }
    void Home(Art a){
        Head(a);
        a.Box(756,79,116,40,10,hover==4?0x31466c:0x202f4b,0x374d72);
        using(Pen pen=new Pen(Art.Ink(Blue),1.8f))a.g.DrawArc(pen,774,92,14,14,-38,288);
        a.Stroke(Blue,1.7f,782,95,787,95,787,90);
        a.Text(checking?"刷新中":"立即刷新",801,99,14,Blue,true);
        if(active==null){
            a.Box(28,151,844,202,16,Panel,Line);
            var transform=a.g.Save();a.g.TranslateTransform(239,252);a.g.ScaleTransform(.87f,.87f);a.Controller(0,0,new Pad());a.g.Restore(transform);
            a.Text("连接手柄后自动开始监测",448,213,21,White,true);
            a.Text("可查看实时按键、摇杆和扳机，",449,258,15,Sub);
            a.Text("设备提供电量时也会在这里显示。",449,285,15,Sub);
            Guide(a,372);
            a.Text(!focused?"已暂停，回到前台自动搜索":previous==null?"正在检测已连接的控制器…":TrimText(previous.Name,34)+" 已断开，正在等待连接…",30,614,13,Muted);
            if(history.Count>0)a.Text("连接记录  ›",864,614,14,Blue,true,2);
            return;
        }
        a.Box(28,151,414,168,16,Panel,Line);
        a.Box(458,151,414,168,16,Panel,Line);
        a.Box(51,176,20,12,3,Panel,Blue);a.Box(54,179,11,6,1,Blue);a.Box(73,179,2,6,1,Blue);
        a.Text("手柄电量",85,182,16,White,true);
        if(IsGeneric)GenericBattery(a);else{
        int batteryColor=current.Bars<0?Muted:current.Bars<=1?Orange:Mint;
        if(current.Bars>=0)a.Text("约",52,240,18,Sub,true);
        a.Num(current.Bars>=0?current.Battery:"—",current.Bars>=0?78:49,232,46,White,true);
        if(current.Bars>=0){
            if(focused && current.Power==1){
                a.Stroke(batteryColor,2,352,175,345,183,352,183,349,190,358,180,351,180,352,175);
            }
            a.Text(focused?current.Charge:"上次读数",418,182,14,focused?batteryColor:Muted,true,2);
            a.Text(current.Bars+" / 5 格",418,225,15,White,true,2);
            a.Text(Duration,418,250,13,Sub,false,2);
        }else{
            a.Text(lastGood==null?"等待电量上报":"上次 "+lastGood.Stamp.ToString("HH:mm:ss")+"  ·  "+lastGood.Battery,418,238,14,Sub,false,2);
        }
        for(int i=0;i<5;i++)a.Box(52+74*i,278,69,14,4,i<current.Bars?batteryColor:0x304057);
        }
        a.Stroke(Blue,2,481,182,486,182,490,175,495,189,499,182,504,182);
        a.Text("连接监测",515,182,16,White,true);
        a.Text("最近 "+history.Count+(IsGeneric?" 次采样":" 次查询"),848,182,13,Sub,false,2);
        a.Num(Rate,479,232,46,White,true);
        a.Text(Metric,848,229,14,Sub,false,2);
        a.Text(successes+" 次成功   /   "+(history.Count-successes)+" 次失败",848,253,13,Muted,false,2);
        for(int i=0;i<30;i++){
            int index=i+history.Count-30;
            a.Box(482+12.3f*i,277,8.9f,16,3,index<0?0x304057:history[index].OK?Blue:Red);
        }
        a.Box(28,335,844,258,16,Panel,Line);
        Live(a);
        int footColor=current.OK?Muted:Orange;
        a.Dot(33,619,3.5f,current.OK && focused?Mint:Orange);
        string msg=current.Stamp==DateTime.MinValue?"正在检测手柄":(current.OK?"更新于 ":"查询于 ")+current.Stamp.ToString("HH:mm:ss");
        if(IsGeneric)msg+="    ·    前台每 5 秒记录在线状态";
        else if(!current.OK && history.Count!=0)msg+=current.Present?"    ·    请唤醒手柄，或退出占用接口的软件":"    ·    请插入接收器或 USB 数据线";
        else msg+="    ·    前台每 5 秒查询";
        if(!focused){msg="后台已暂停查询    ·    "+(current.OK?"上次更新 "+current.Stamp.ToString("HH:mm:ss"):"回到前台自动刷新");footColor=Orange;}
        a.Text(msg,46,619,13,footColor);
        a.Text("连接记录",849,619,14,hover==5?White:Blue,true,2);
        a.Stroke(hover==5?White:Blue,1.8f,862,614,867,619,862,624);
    }
    void Axis(Art a,int x,bool left){
        int t=left?state.LT:state.RT;
        int u=left?state.LX:state.RX,v=left?state.LY:state.RY;
        a.Text(left?"LT  左扳机":"RT  右扳机",x,417,14,Sub,true);
        a.Num(hasInput?Math.Round(t*100/255.0)+"%":"—",x+185,417,16,White,true,2);
        a.Box(x,438,185,7,4,0x304057);a.Box(x,438,185*t/255f,7,4,Mint);
        a.Text(left?"左摇杆":"右摇杆",x,482,14,Sub,true);
        for(int i=0;i<2;i++){
            int px=x+i*97;
            a.Box(px,502,88,38,8,0x101826,0x263247);
            a.Num(i==0?"X":"Y",px+11,521,13,Blue,true);
            double value=(i==0?u:v)/32768.0;
            a.Num(hasInput?(Math.Abs(value)<0.005?"0.00":value.ToString("0.00")):"—",px+78,521,15,White,false,2);
        }
    }
    void Records(Art a){
        a.Stroke(Blue,2,38,94,31,101,38,108);
        a.Text("返回监测",50,101,16,hover==5?White:Blue,true);
        a.Box(750,81,122,40,10,hover==6?0x31466c:0x202f4b,0x374d72);
        a.Text(copyUntil>0?"已复制":"复制诊断信息",811,101,14,Blue,true,1);
        a.Box(28,147,844,143,16,Panel,Line);
        string[] titles={Metric,IsGeneric?"数据来源":"本次应答耗时","输入断开次数","游戏输入"};
        string[] data={Rate,IsGeneric?InputName:current.OK?current.Ms.ToString("0.0")+" ms":"—",disconnections+" 次",hasInput?"在线":"未连接"};
        for(int i=0;i<4;i++){
            int x=54+i*211;a.Text(titles[i],x,177,14,Sub);a.Text(data[i],x,215,23,White,true);
        }
        a.Text(IsGeneric?"每 5 秒检查一次当前手柄能否读取输入。此指标不代表无线信号强度、丢包率或游戏延迟。":"统计最近 30 次设备状态查询。应答耗时包含系统处理时间，无法据此推算游戏延迟、丢包率或无线信号强度。",54,261,13,Sub);
        a.Box(28,306,844,287,16,Panel,Line);
        a.Text("状态变化    /    "+TrimText(DiagnosticName,28),53,338,16,White,true);a.Text("最近 6 条",846,338,13,Sub,false,2);
        if(events.Count==0)a.Text("尚无状态变化",54,390,14,Muted);
        for(int i=0;i<Math.Min(6,events.Count);i++){
            a.Stroke(Line,1,52,362+i*37,848,362+i*37);
            a.Num(events[i].Substring(0,8),54,381+i*37,14,Sub);
            a.Text(TrimText(events[i].Substring(11),48),163,381+i*37,14,i==0?Blue:White);
        }
        a.Text("记录仅保留在本次运行期间。复制的诊断信息包含设备状态和最近查询，不包含按键内容。",30,619,13,Muted);
    }
}
}
