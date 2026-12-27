using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
namespace PadWatch {
public partial class MonitorForm {
    static readonly int[] FilterX={28,155,296,425,537,676};
    const int Jade=Blue;
    static void Symbol(Art a,string kind,float left,float top,int color){
        var save=a.g.Save();a.g.TranslateTransform(left,top);
        using(var pen=new Pen(Art.Ink(color),1.75f)){
            pen.StartCap=pen.EndCap=LineCap.Round;pen.LineJoin=LineJoin.Round;
            Action<int,int,int,int,int> box=(x,y,w,h,r)=>{using(var p=Art.Shape(x,y,w,h,r))a.g.DrawPath(pen,p);};
            switch(kind){
                case "手柄":
                    a.g.DrawBezier(pen,3,11,5,2,8,7,13,7);a.g.DrawBezier(pen,13,7,18,7,21,2,23,11);
                    a.g.DrawBezier(pen,23,11,28,25,22,24,17,18);a.Stroke(color,1.8f,17,18,9,18);
                    a.g.DrawBezier(pen,9,18,4,24,-2,25,3,11);
                    a.Stroke(color,1.7f,6,12,10,12);a.Stroke(color,1.7f,8,10,8,14);a.Dot(17,13,1.25f,color);a.Dot(20,10,1.25f,color);break;
                case "耳机":
                    a.g.DrawArc(pen,3,3,20,20,179,182);box(3,13,5,9,2);box(18,13,5,9,2);a.Stroke(color,1.6f,20,22,18,24,14,24);break;
                case "鼠标":
                    box(5,2,16,23,8);a.Stroke(color,1.6f,13,2,13,12);a.Stroke(color,1.5f,5,12,21,12);a.Stroke(color,2.4f,13,6,13,8);break;
                case "键盘":
                    box(1,5,24,17,4);for(int i=0;i<5;i++)for(int j=0;j<2;j++)a.Dot(5+i*4,10+j*4,1,color);
                    a.Stroke(color,1.7f,8,18,18,18);break;
                case "音频":
                    a.Stroke(color,1.7f,2,10,6,10,12,5,12,21,6,16,2,16,2,10);
                    a.g.DrawArc(pen,10,7,9,12,-65,130);a.g.DrawArc(pen,8,3,16,20,-55,110);break;
                case "麦克风":
                    box(9,2,8,14,4);a.g.DrawArc(pen,5,4,16,16,0,180);a.Stroke(color,1.6f,13,20,13,24);a.Stroke(color,1.6f,9,24,17,24);break;
                case "显示器":case "显卡":
                    box(1,4,24,15,3);a.Stroke(color,1.8f,13,19,13,23);a.Stroke(color,1.8f,8,23,18,23);break;
                case "蓝牙":a.Stroke(color,1.9f,5,7,19,19,12,25,12,1,19,7,5,19);break;
                case "存储":box(2,5,22,16,4);a.Stroke(color,1.6f,2,13,24,13);a.Dot(19,17,1.2f,color);break;
                case "网络":for(int i=0;i<3;i++)a.g.DrawArc(pen,1+i*4,4+i*4,24-8*i,24-8*i,221,98);a.Dot(13,20,2,color);break;
                case "影像":box(1,6,24,16,4);a.g.DrawEllipse(pen,8,9,10,10);a.Stroke(color,1.7f,8,6,9,3,17,3,18,6);break;
                case "搜索":a.g.DrawEllipse(pen,4,4,13,13);a.Stroke(color,1.8f,16,16,21,21);break;
                default:box(4,4,18,18,5);box(10,10,6,6,2);
                    foreach(int i in new[]{9,17}){a.Stroke(color,1.4f,1,i,4,i);a.Stroke(color,1.4f,22,i,25,i);a.Stroke(color,1.4f,i,1,i,4);a.Stroke(color,1.4f,i,22,i,25);}break;
            }
        }
        a.g.Restore(save);
    }
    void OverviewPage(Art a){
        a.Text("设备总览",28,92,24,White,true);
        int total=catalog.Main.Count;
        a.Dot(163,93,3.5f,focused?Jade:Muted);
        a.Text(!focused?"已暂停":total==0 && inventoryBusy?"正在发现设备":total+" 个设备   ·   "+catalog.Main.Count(x=>x.Value>=0)+" 个有电量数据",175,93,14,Sub);
        a.Box(519,72,212,38,10,Panel,query.Focused?Jade:Line);Symbol(a,"搜索",530,78,Muted);
        if(query.Text=="" && !query.Focused)a.Text("搜索设备   Ctrl+F",558,91,13,Muted);
        if(query.Text!="")a.Text("×",716,91,18,Sub,true,1);
        a.Box(745,72,127,38,10,hover==401?0xdee1ff:0xe8ebff,0xdddffd);
        if(!frozen)RefreshSymbol(a);
        a.Text(Working?"刷新中":"刷新设备",788,91,14,Jade,true);
        int failures=catalog.Issues.Count(d=>d.Error!=0);
        a.Box(729,119,143,36,10,controlBusy||configLocked?Line:hover==405?0x443aca:0x524ee2);
        a.Text(repairing?"修复中…":"一键修复"+(failures>0?"  "+failures:""),800,137,14,controlBusy||configLocked?Muted:Panel,true,1);
        int[] counts={total,catalog.Main.Count(x=>x.Wireless||x.Value>=0),catalog.Sound.Count,catalog.Issues.Count,catalog.All.Count};
        for(int i=0;i<5;i++){
            int x=FilterX[i];bool on=filter==i;
            int ink=on?Jade:hover==410+i?White:Sub;
            a.Text(filters[i],x,139,14,ink,on);
            int cx=x+filters[i].Length*14+19;
            a.Num(counts[i].ToString(),cx,139,13,i==3 && counts[i]>0?Orange:on?Jade:Muted,true,1);
            if(on)a.Box(x,156,filters[i].Length*14+30,3,1.5f,Jade);
        }
        a.Box(28,165,844,421,14,0xffffff,Line);
        a.Text("设备名称",49,179,12,Muted);a.Text("连接方式",330,179,12,Muted);
        a.Text("状态",461,179,12,Muted);a.Text(filter==2?"通道音量":"电量 / 详情",610,179,12,Muted);
        a.Stroke(Line,1,29,193,871,193);
        if(visibleItems.Count==0){
            a.Logo(422,290,56);
            a.Text(inventoryBusy?"正在整理设备…":query.Text!=""?"没有匹配的设备":filter==3?"没有需要关注的设备":"暂无设备",450,385,18,White,true,1);
            a.Text(query.Text!=""?"清空搜索或切换分类试试":"设备接入后会自动更新",450,421,14,Sub,false,1);
        }
        if(!frozen)DrawList(a,0,false);
        a.Text(message!=""?message:!focused?"后台已暂停 · 返回窗口后自动刷新":stamp+"   ·   "+(filter==4?"Windows 设备节点，包含虚拟接口和驱动":filter==3?"低电量与 Windows 设备问题":"点选设备进行控制或修复，滚轮连续滚动"),29,615,13,Muted);
        if(!frozen && openId!=""){
            var x=visibleItems.FirstOrDefault(m=>m.Id==openId);
            if(x!=null)InfoPanel(a,x);
        }
    }
    void DrawRow(Art a,Item x,int index,int y,bool hot){
            if(index>0)a.Stroke(0xe9edf6,1,47,y-28,853,y-28);
            if(hot)a.Box(33,y-25,834,50,8,0xf2f4ff);
            var state=a.g.Save();
            int hue=x.Kind=="手柄"?0x6354e9:x.Kind=="耳机"||x.Kind=="麦克风"?Jade:x.Kind=="鼠标"?0x2570c3:x.Kind=="键盘"?0xb16018:x.Kind=="音频"?0xc8446e:Blue;
            if(x.Error>0)hue=Orange;
            int tile=x.Kind=="鼠标"?0xe5f1ff:x.Kind=="键盘"||x.Error>0?0xffefde:x.Kind=="音频"?0xfce6ee:x.Kind=="耳机"?0xdef6ed:0xebeaff;
            a.Box(40,y-19,38,38,11,tile);
            if(x.Kind=="耳机" || x.Kind=="麦克风")hue=Mint;
            Symbol(a,x.Kind,46,y-13,hue);
            a.Text(FitDesk(a,x.Name,222,15),91,y-9,15,White,true);
            a.Text(x.Kind+(x.Pin?"   ·   已置顶":""),92,y+11,12,x.Pin?Jade:Muted);
            a.Text(FitDesk(a,x.Link,112,14),330,y,14,Sub);
            int ink=x.Alert?Orange:x.Receiver?Sub:x.Active?Mint:Sub;
            a.Box(452,y-13,Math.Max(79,35+x.Status.Length*13),26,13,x.Alert?0xfff0df:ink==Mint?0xe3f7f0:0xf0f2f8);
            a.Dot(465,y,3,ink);a.Text(x.Status,475,y,13,ink);
            if(x.Value>=0 && filter!=2){
                int c=x.Low?0xef9035:0x14a180;
                a.Num(x.Level,610,y,16,White,true);
                a.Box(693,y-4,116,8,4,0xe6ebf4);
                a.Box(693,y-4,116*x.Value/100f,8,4,c);
            }else if(x.Level!="" && filter!=2)a.Text(x.Level,610,y,14,White,true);
            else{
                string note=x.Error>0?x.Error==10?"无法启动 · 处理":x.Error==28?"缺少驱动 · 处理":"查看处理方式":x.Receiver?"电量未上报":
                    x.Note!=""?x.Note:x.Wireless?"电量未上报":x.Kind=="显示器"?"显示输出":x.Kind=="存储"?"系统已识别":"设备控制";
                a.Text(FitDesk(a,note,214,13),610,y,13,x.Alert?Orange:Sub);
            }
            a.Stroke(hot?Jade:Muted,1.55f,842,y-4,846,y,842,y+4);a.g.Restore(state);
    }
    void InfoPanel(Art a,Item x){
        using(var b=new SolidBrush(Color.FromArgb(82,26,32,61)))a.g.FillRectangle(b,0,53,900,595);
        DrawControls(a,x);
    }
}
}
