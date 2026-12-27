using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Collections.Generic;

namespace PadWatch {
public partial class MonitorForm {
    // Native protocol IDs. Rear view follows the physical labels, with RT at left.
    struct Zone {
        public int id,x,y,w,h;
        public Zone(int key,int px,int py,int width,int height){
            id=key;x=px+(key==12 || key==13 || key>=18?487:55);y=py+221;w=width;h=height;
        }
    }
    static readonly Zone[] zones={
        new Zone(10,85,21,76,23),new Zone(11,275,21,76,23),
        new Zone(14,79,79,57,57),new Zone(15,219,131,57,57),
        new Zone(0,130,112,20,18),new Zone(1,148,130,18,20),
        new Zone(2,130,148,20,18),new Zone(3,112,130,18,20),
        new Zone(6,142,78,37,20),new Zone(9,218,78,37,20),
        new Zone(4,273,102,26,26),new Zone(5,298,77,26,26),
        new Zone(7,248,77,26,26),new Zone(8,273,52,26,26),
        new Zone(16,279,136,25,25),new Zone(17,306,116,25,25),
        new Zone(13,78,20,48,32),new Zone(23,130,23,44,26),
        new Zone(22,230,23,44,26),new Zone(12,282,20,48,32),
        new Zone(18,104,97,54,32),new Zone(19,256,97,54,32),
        new Zone(20,110,139,64,28),new Zone(21,250,139,64,28)
    };

    int DiagramHit(int x,int y){
        foreach(Zone z in zones)if(Math.Abs(x-z.x)<=z.w/2+2 && Math.Abs(y-z.y)<=z.h/2+2)return 100+z.id;
        if(Inside(x,y,766,481,105,42))return 125;
        if(Inside(x,y,630,481,125,42))return 126;
        return 0;
    }
    void ClickPhysical(int id){
        if(downMask!=0){entryMessage="请先松开手柄上的按键。";return;}
        bool wasReady=ready;
        ready=true;neutral=true;OnPhysical(1<<id);OnPhysical(0);ready=wasReady;
    }
    static void Body(Art a,int x,bool back){
        Graphics g=a.g;GraphicsState save=g.Save();g.TranslateTransform(x,221);
        using(GraphicsPath path=new GraphicsPath()){
            path.AddBezier(180,35,135,35,126,29,84,29);
            path.AddBezier(84,29,53,29,42,44,32,77);
            path.AddBezier(32,77,17,120,2,172,11,199);
            path.AddBezier(11,199,20,222,46,220,65,199);
            path.AddBezier(65,199,92,171,98,164,124,164);
            path.AddLine(124,164,236,164);
            path.AddBezier(236,164,262,164,268,171,295,199);
            path.AddBezier(295,199,314,220,340,222,349,199);
            path.AddBezier(349,199,358,172,343,120,328,77);
            path.AddBezier(328,77,318,44,307,29,276,29);
            path.AddBezier(276,29,234,29,225,35,180,35);
            path.CloseFigure();
            using(var brush=new LinearGradientBrush(new Point(0,27),new Point(0,214),Art.Ink(back?0x494e79:0x606590),Art.Ink(0x242845)))g.FillPath(brush,path);
            using(Pen pen=new Pen(Art.Ink(0x383d66),1.5f))g.DrawPath(pen,path);
        }
        for(int i=0;i<2;i++){
            GraphicsState side=g.Save();
            if(i==1){g.TranslateTransform(360,0);g.ScaleTransform(-1,1);}
            if(back){
                using(GraphicsPath handle=new GraphicsPath()){
                    handle.AddBezier(78,32,38,36,35,85,22,124);
                    handle.AddBezier(22,124,7,177,4,210,33,214);
                    handle.AddBezier(33,214,57,215,72,179,98,169);
                    handle.AddBezier(98,169,64,147,62,76,78,32);
                    using(Brush b=new SolidBrush(Art.Ink(0x202d40)))g.FillPath(b,handle);
                }
                a.Stroke(0x526887,1.4f,78,33,68,100,78,147,97,169);
                a.Box(102,49,15,24,6,0x172338,0x546984);
                a.Box(104,51,11,11,4,0x72829c);
            }else{
                a.Stroke(0x57708e,1,17,182,41,127,55,114);
                a.Stroke(0x253750,2,112,33,174,91);
                a.Stroke(0x87a7ff,2,120,34,165,74);
            }
            for(int r=0;r<6;r++)for(int c=0;c<5;c++)a.Dot(42+c*5-r*1.3f,153+r*6,1,0x435571);
            g.Restore(side);
        }
        if(back){
            a.Box(139,37,82,38,8,0x2a3a52,0x526684);a.Box(167,61,26,5,2,0x162236);
            a.Box(160,91,40,16,7,0x121c2e,0x536d91);a.Box(174,92,12,14,4,0x70839f);
            for(int i=-1;i<=1;i++)a.Dot(180+10*i,123,2.5f,0xb7a675,0x142034);
            a.Box(151,144,23,8,4,0x101928,0x485f7a);a.Box(186,144,23,8,4,0x101928,0x485f7a);
        }else{
            a.Dot(180,65,14,0x142139,0x5775a4);
            a.Stroke(Blue,2,171,66,175,66,178,59,182,71,185,64,188,64);
            a.Dot(130,130,30,0x101a2b,0x506888);
            a.Box(119,104,22,52,6,0x394b66);a.Box(104,119,52,22,6,0x394b66);
            a.Dot(130,130,5,0x293d58);a.Box(166,105,28,4,2,Blue);
        }
        g.Restore(save);
    }
    void PhysicalButton(Art a,Zone z){
        int id=z.id,k=Profile.Source(id),x=z.x,y=z.y;
        bool held=(downMask&(1<<id))!=0,chosen=pending==k || pending<0 && lastSource==k;
        bool target=pending<0 && lastTarget==id,over=hover==100+id;
        int face=held?Mint:chosen?Blue:target?0x435191:over?0x465e81:0x142035;
        int ink=held || chosen?Panel:0xe9edff;
        int border=held?0xaeffed:chosen?0xccdaff:target||over?Blue:0x687f9f;
        string title=Profile.Names[k];
        if(id>=14 && id<=15){
            a.Dot(x,y,30,0x172134,border,1.6f);a.Dot(x,y,26,0x0b1421,0x4f6788);
            float dx=(id==14?state.LX:state.RX)*9f/32768,dy=-(id==14?state.LY:state.RY)*9f/32768;
            a.Dot(x+dx,y+dy,18,face,border,1.5f);a.Dot(x+dx,y+dy,14,face,held?Back:0x456187);
            a.Num(title,x+dx,y+dy,11,ink,true,1);
        }else if(id<4){
            GraphicsState saved=a.g.Save();a.g.TranslateTransform(x,y);a.g.RotateTransform(id*90);
            if(held || chosen || target || over)a.Box(-10,-9,20,18,4,face,border);
            a.Stroke(ink,2,-4,2,0,-2,4,2);a.g.Restore(saved);
        }else if(id==4||id==5||id==7||id==8||id==16||id==17){
            int color=id==4?0x80e6b7:id==5?0xff939e:id==7?0x91c6ff:id==8?0xffda84:0xf4f5ff;
            a.Dot(x,y,z.w/2,face,border,held?2:1.3f);
            a.Num(title,x,y,14,chosen||held?Back:color,true,1);
        }else{
            GraphicsState saved=a.g.Save();a.g.TranslateTransform(x,y);
            if(id>=18 && id<=21)a.g.RotateTransform(id==18?9:id==19?-9:id==20?-12:12);
            if(id==12||id==13 || id==10 || id==11)a.g.RotateTransform((id==12||id==11)?6:-6);
            a.Box(-z.w/2,-z.h/2,z.w,z.h,Math.Min(12,z.h/2),face,border);
            if(id>=18 && id<=21)a.Stroke(held||chosen?Back:0x354a69,1.6f,-z.w/2+9,z.h/2-5,z.w/2-9,z.h/2-5);
            a.Num(title,0,id>=18 && id<=21?-1:0,id==6||id==9?10:13,ink,true,1);a.g.Restore(saved);
        }
    }
    void Diagram(Art a){
        a.Box(28,186,413,281,15,Panel,Line);a.Box(459,186,413,281,15,Panel,Line);
        a.Text("正面",47,208,15,White,true);a.Text("背面",478,208,15,White,true);
        a.Text("摇杆按下为 L3 / R3",423,208,12,Sub,false,2);
        a.Text("扳机、侧肩键与背键",854,208,12,Sub,false,2);
        Body(a,55,false);Body(a,487,true);
        foreach(Zone z in zones)PhysicalButton(a,z);
        List<int> keys=Enumerable.Range(0,24).Where(k=>draft[k]!=255 || draft[k]!=profile.Keys[k])
            .OrderByDescending(k=>k==lastSource).ThenByDescending(k=>draft[k]!=profile.Keys[k]).ToList();
        if(keys.Count==0)a.Text("按下原键，松开后按目标键。也可点选图中的按键。",31,503,14,Sub);
        for(int i=0;i<Math.Min(4,keys.Count);i++){
            int k=keys[i],x=28+141*i;
            bool dirty=draft[k]!=profile.Keys[k];
            a.Box(x,485,133,37,9,dirty?0xfff0db:0xe9edff,dirty?0xffd5a5:Line);
            a.Text(Profile.Names[k]+"  →  "+Profile.Label(draft[k]),x+66,503,13,dirty?Orange:Blue,true,1);
        }
        if(keys.Count>4)a.Text("+"+(keys.Count-4),600,504,13,Sub);
        Btn(a,126,"全部映射",630,483,125,41);
        Btn(a,125,pending>=0?"取消本条":"撤销本条",766,483,106,41,false,pending>=0 || lastSource>=0 && draft[lastSource]!=profile.Keys[lastSource]);
    }
}
}
