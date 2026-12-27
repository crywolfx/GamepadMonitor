using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

namespace PadWatch {
public partial class MonitorForm {
    static readonly int[] Sections={400,300,505,301};
    static readonly string[] SectionNames={"设备总览","手柄监测","按键映射","键鼠与宏"};
    static readonly int[] SectionY={95,145,195,245};
    int ShellHit(int x,int y){
        if(x<0){
            for(int i=0;i<4;i++)if(Inside(x+Rail,y,13,SectionY[i],150,44))return Sections[i];
            if(Inside(x+Rail,y,14,484,148,40))return 506;
            if(Inside(x+Rail,y,14,531,148,46))return 501;
            return y<56?-1:0;
        }
        if(x>848)return 3;if(x>799)return 2;if(x>741)return 1;
        if(y>=6 && y<=47){
            if(x>=24 && x<103)return 502;
            if(x>=103 && x<180)return 503;
            if(x>=186 && x<267)return 504;
            if(x>=615 && x<=730)return 501;
        }
        return -1;
    }
    static void LockMark(Art a,float x,float y,int c,bool shut){
        var s=a.g.Save();a.g.TranslateTransform(x,y);
        using(var p=new Pen(Art.Ink(c),1.65f)){
            if(shut)a.g.DrawArc(p,-5,-10,10,12,180,180);
            else a.g.DrawArc(p,-5,-10,11,11,180,150);
        }
        a.Stroke(c,1.65f,-5,-4,-5,-2);if(shut)a.Stroke(c,1.65f,5,-4,5,-2);
        using(var p=new Pen(Art.Ink(c),1.65f))using(var path=Art.Shape(-7,-2,14,11,2.4f))a.g.DrawPath(p,path);
        a.Stroke(c,1.7f,0,2,0,5);a.g.Restore(s);
    }
    static void NavMark(Art a,int i,float x,float y,int c){
        var s=a.g.Save();a.g.TranslateTransform(x,y);
        using(var p=new Pen(Art.Ink(c),1.65f)){
            if(i==0)for(int q=0;q<4;q++)using(var path=Art.Shape(-9+11*(q%2),-9+11*(q/2),7,7,2))a.g.DrawPath(p,path);
            if(i==1){
                using(var b=new GraphicsPath()){
                    b.AddBezier(-10,5,-8,-10,-7,-7,0,-7);b.AddBezier(0,-7,7,-7,8,-10,10,5);
                    b.AddBezier(10,5,10,10,6,8,3,4);b.AddLine(3,4,-3,4);b.AddBezier(-3,4,-6,8,-10,10,-10,5);a.g.DrawPath(p,b);
                }
                a.Stroke(c,1.4f,-6,-1,-2,-1);a.Stroke(c,1.4f,-4,-3,-4,1);a.Dot(3,0,1,c);a.Dot(6,-2,1,c);
            }
            if(i==2){
                a.Stroke(c,1.7f,-8,-5,8,-5,4,-9);a.Stroke(c,1.7f,8,-5,4,-1);
                a.Stroke(c,1.7f,8,5,-8,5,-4,9);a.Stroke(c,1.7f,-8,5,-4,1);
            }
            if(i==3){
                using(var path=Art.Shape(-10,-7,20,14,3))a.g.DrawPath(p,path);
                for(int k=0;k<5;k++)a.Dot(-6+3*k,-2,0.95f,c);a.Stroke(c,1.6f,-4,2,4,2);
            }
        }
        a.g.Restore(s);
    }
    Bitmap orbitScene;
    void Cosmos(Art a){
        int width=(int)Math.Ceiling(Rail*zoom),height=(int)Math.Ceiling(213*zoom);
        if(orbitScene==null){
            orbitScene=new Bitmap(width,height,System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using(var g=Graphics.FromImage(orbitScene)){
                g.ScaleTransform(zoom,zoom);var art=new Art(g);
                var s=g.Save();g.TranslateTransform(66,121);g.RotateTransform(-31);
                for(int i=0;i<25;i++){
                    float rx=93+i*2,ry=24+i*2.55f;
                    using(var pen=new Pen(Color.FromArgb(138-4*i,123,146,255),.85f))g.DrawEllipse(pen,-rx,-ry,rx*2,ry*2);
                    g.RotateTransform(1.65f);
                }
                g.Restore(s);
                using(var path=new GraphicsPath()){
                    path.AddEllipse(48,70,74,74);
                    using(var br=new LinearGradientBrush(new Point(64,71),new Point(104,140),Art.Ink(0xaebdff),Art.Ink(0x25288c))){
                        br.InterpolationColors=new ColorBlend{Colors=new[]{Art.Ink(0xc9d5ff),Art.Ink(0x7566fa),Art.Ink(0x353390),Art.Ink(0x202344)},Positions=new[]{0f,.36f,.75f,1f}};
                        g.FillPath(br,path);
                    }
                }
                s=g.Save();g.TranslateTransform(84,111);g.RotateTransform(-28);
                using(var p=new Pen(Art.Ink(0xc6d3ff),1.65f))g.DrawArc(p,-74,-18,148,36,-29,237);
                art.Dot(71,5,4.3f,0xffbe72);g.Restore(s);
                foreach(var pt in new[]{new Point(33,64),new Point(145,153),new Point(121,35)}){
                    art.Stroke(0xc9cfff,1,pt.X-3,pt.Y,pt.X+3,pt.Y);art.Stroke(0xc9cfff,1,pt.X,pt.Y-3,pt.X,pt.Y+3);
                }
                art.Dot(35,174,2.2f,0xace2ff);
            }
        }
        a.g.DrawImage(orbitScene,0,305,Rail,213);
    }
    void Workspace(Art a){
        a.Box(0,0,Rail,H,0,0x181b33);
        a.Logo(19,18,40);a.Num("ORBIT",69,36,23,0xffffff,true);
        a.Text("工作区",25,78,12,0x959cbf,true);
        int selected=overview?0:desk?3:editing || mapInfo?2:1;
        for(int i=0;i<4;i++){
            int y=SectionY[i],tint=selected==i?0xffffff:0xc3c9e3;
            if(selected==i || hover==Sections[i])a.Box(13,y,150,44,11,selected==i?0x5657e9:0x282e50);
            NavMark(a,i,36,y+22,tint);a.Text(SectionNames[i],60,y+21.5f,15,tint,selected==i);
            if(selected==i)a.Dot(146,y+22,2.5f,0xc9cfff);
        }
        Cosmos(a);
        a.Box(14,484,148,40,10,offered!=null?0x4f52d5:hover==506?0x30385b:0x232841);
        if(offered==null){
            a.Stroke(0xbcc8ff,1.6f,36,495,36,507,31,502);a.Stroke(0xbcc8ff,1.6f,36,507,41,502);
            a.Stroke(0xbcc8ff,1.6f,29,509,29,512,43,512,43,509);
        }
        a.Text(UpdateLabel,offered==null?57:88,504,offered==null?14:13,0xf2f4ff,true,offered==null?0:1);
        a.Box(14,531,148,46,11,configLocked?0x37316a:hover==501?0x30385b:0x232841);
        LockMark(a,36,554,configLocked?0xffcb87:0xaab7de,configLocked);
        a.Text(configLocked?"配置已锁定":"锁定配置",57,553,14,0xf0f2ff,true);
        a.Stroke(0x343952,1,20,594,155,594);
        a.Dot(27,619,3.5f,padOutput!=null || focused?0x6ce6be:0xb7bed8);a.Text(padOutput!=null?"映射中":focused?"监测中":"已暂停",39,618,12,0xd4dbf9);
        a.Num("v"+OrbitRelease.Current.ToString(2),152,618,12,0x9da5ca,true,2);
        a.g.TranslateTransform(Rail,0);
        a.Box(0,0,900,53,0,Panel);a.Stroke(Line,1,0,52,899,52);
        for(int i=0;i<2;i++){
            int x=25+i*78,ink=configLocked || (i==0?past:future).Count==0?0x919bb0:White;
            if(hover==502+i)a.Box(x,9,74,34,8,0xeff1fa);
            var state=a.g.Save();a.g.TranslateTransform(x+16,26);if(i==1)a.g.ScaleTransform(-1,1);
            a.Stroke(ink,1.7f,-3,-7,-8,-2,-3,3);a.Stroke(ink,1.7f,-8,-2,1,-2);
            using(var p=new Pen(Art.Ink(ink),1.7f))a.g.DrawArc(p,-4,-2,11,10,-90,166);
            a.g.Restore(state);a.Text(i==0?"撤销":"重做",x+34,26,14,ink);
        }
        a.Stroke(Line,1,180,16,180,36);
        if(hover==504)a.Box(186,9,81,34,8,0xeff1fa);
        a.Text("记录",197,26,14,Sub);a.Num(past.Count.ToString(),241,26,13,Blue,true,1);
        a.Stroke(Sub,1.4f,253,24,257,28,261,24);
        if(feedback!="")a.Text(FitDesk(a,feedback,307,13),288,26,13,Blue,true);
        int accent=configLocked?0xa44f0b:Mint;
        a.Box(615,10,115,32,16,configLocked?0xffeee0:0xe3f6f0);
        LockMark(a,636,26,accent,configLocked);
        a.Text(configLocked?"点击解锁":"允许编辑",654,26,13,accent,true);
        if(hover>0 && hover<4)a.Box(hover==1?745:hover==2?804:851,7,42,36,8,hover==3?0xffe9ec:0xeef0fa);
        int pin=TopMost?Blue:hover==1?White:Sub;
        a.Stroke(pin,1.6f,761,18,771,18,769,20,769,25,773,29,759,29,763,25,763,20,761,18);
        a.Stroke(pin,1.6f,766,29,766,34);
        a.Stroke(Sub,1.5f,818,26,830,26);
        a.Stroke(hover==3?Red:Sub,1.6f,866,20,878,32);a.Stroke(hover==3?Red:Sub,1.6f,878,20,866,32);
    }
}
}
