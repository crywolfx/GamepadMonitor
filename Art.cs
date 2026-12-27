using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.IO;

namespace PadWatch {
public class Art {
    public Graphics g;
    public static Color Ink(int n){return Color.FromArgb(255,n>>16,(n>>8)&255,n&255);}
    public const int White=0xf1f5ff, Sub=0xa6b4ca, Muted=0x8494ad, Mint=0x55e4bc, Blue=0x90adff,
        Back=0x0d121c, Panel=0x161e2c, Line=0x28354a, Orange=0xffbd78, Red=0xff8492;
    public Art(Graphics graphics){
        g=graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
        g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
    }
    public static GraphicsPath Shape(float x,float y,float w,float h,float r){
        GraphicsPath p=new GraphicsPath();
        float d=Math.Min(r*2,Math.Min(w,h));
        if(d<0.5f){p.AddRectangle(new RectangleF(x,y,w,h));return p;}
        p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);
        p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();return p;
    }
    public void Box(float x,float y,float w,float h,float r,int c,int outline=0){
        if(w<=0||h<=0)return;
        using(GraphicsPath p=Shape(x,y,w,h,r)){
            using(Brush b=new SolidBrush(Ink(c)))g.FillPath(b,p);
            if(outline!=0)using(Pen pen=new Pen(Ink(outline),1))g.DrawPath(pen,p);
        }
    }
    public void Dot(float x,float y,float r,int c,int edge=0,float width=1){
        using(Brush b=new SolidBrush(Ink(c)))g.FillEllipse(b,x-r,y-r,r*2,r*2);
        if(edge!=0)using(Pen p=new Pen(Ink(edge),width))g.DrawEllipse(p,x-r,y-r,r*2,r*2);
    }
    public void Stroke(int c,float width,params float[] v){
        PointF[] pts=new PointF[v.Length/2];for(int i=0;i<pts.Length;i++)pts[i]=new PointF(v[2*i],v[2*i+1]);
        using(Pen p=new Pen(Ink(c),width)){
            p.StartCap=p.EndCap=LineCap.Round;p.LineJoin=LineJoin.Round;g.DrawLines(p,pts);
        }
    }
    public void Text(string s,float x,float y,float sz,int c,bool bold=false,int align=0,string family="Microsoft YaHei UI"){
        using(Font f=new Font(family,sz,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel))
        using(Brush b=new SolidBrush(Ink(c)))
        using(StringFormat sf=new StringFormat(StringFormat.GenericTypographic)){
            sf.Alignment=(StringAlignment)align;sf.LineAlignment=StringAlignment.Center;
            sf.FormatFlags|=StringFormatFlags.NoWrap;
            g.DrawString(s,f,b,new PointF(x,y),sf);
        }
    }
    public void Num(string s,float x,float y,float sz,int c,bool bold=false,int align=0){
        Text(s,x,y,sz,c,bold,align,"Segoe UI");
    }
    public void Logo(float x,float y,float w){
        GraphicsState s=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(w/64,w/64);
        using(var body=Shape(2,2,60,60,16))
        using(var rim=new LinearGradientBrush(new PointF(0,0),new PointF(64,64),Ink(0xacf6ff),Ink(0x384fde)))
        using(var face=Shape(3,3,58,53,15))
        using(var glass=new LinearGradientBrush(new PointF(0,0),new PointF(61,61),Ink(0x42e5ea),Ink(0x5234d7))){
            glass.InterpolationColors=new ColorBlend{Colors=new[]{Ink(0x3ce4db),Ink(0x3693ff),Ink(0x5332dc)},Positions=new float[]{0f,.48f,1f}};
            g.FillPath(rim,body);g.FillPath(glass,face);
        }
        using(var cap=Shape(9,8,46,43,11))
        using(var dark=new LinearGradientBrush(new PointF(8,7),new PointF(56,53),Ink(0x213a78),Ink(0x101733)))
        using(var edge=new Pen(Color.FromArgb(140,215,251,255),1.1f)){
            g.FillPath(dark,cap);g.DrawPath(edge,cap);
        }
        using(var bolt=new GraphicsPath())
        using(var light=new LinearGradientBrush(new PointF(32,12),new PointF(32,48),Ink(0xffffff),Ink(0x57ffe0))){
            bolt.AddPolygon(new PointF[]{new PointF(32,14),new PointF(42,14),new PointF(34,26),new PointF(45,26),new PointF(25,46),new PointF(29,33),new PointF(19,33)});
            using(var glow=new Pen(Color.FromArgb(44,102,253,248),3f)){glow.LineJoin=LineJoin.Round;g.DrawPath(glow,bolt);}
            g.FillPath(light,bolt);
        }
        Stroke(0xacccff,1.6f,26,57.7f,38,57.7f);
        g.Restore(s);
    }
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    public static Icon IconFor(int bars){
        using(Bitmap b=new Bitmap(64,64)){
            using(Graphics gg=Graphics.FromImage(b)){
                Art a=new Art(gg);
                if(bars<0)a.Logo(0,0,64);
                else{
                    a.Box(0,2,64,60,14,0x152132,0x384c68);
                    a.Num(bars.ToString(),32,27,bars==100?32:40,White,true,1);
                    a.Box(9,48,46,6,3,0x42516b);a.Box(9,48,46*bars/100f,6,3,bars<=20?Orange:Mint);
                }
            }
            IntPtr h=b.GetHicon();
            try{using(Icon temp=Icon.FromHandle(h))return (Icon)temp.Clone();}
            finally{DestroyIcon(h);}
        }
    }
    void Stick(float x,float y,short ax,short ay,bool press){
        Dot(x,y,29,0x101621,0x536887,1.6f);
        Dot(x,y,25,0x0c1320,0x263752);
        float px=x+ax/32768f*10,py=y-ay/32768f*10;
        Dot(px,py,18,press?Mint:0x33415b,press?White:0x7992ba,1.5f);
        Dot(px,py,14,press?0x53cfb2:0x202e44,press?Mint:0x435875);
        Dot(px,py,2.6f,press?Back:Blue);
    }
    void Key(float x,float y,string name,bool down,int color){
        Dot(x,y,12,down?color:0x101827,down?White:0x43526a);
        Text(name,x,y-0.7f,13,down?Back:color,true,1);
    }
    public void Controller(float cx,float cy,Pad p,string[] names=null){
        if(names==null)names=new string[]{"A","B","X","Y"};
        GraphicsState save=g.Save();g.TranslateTransform(cx-180,cy-100);
        for(int side=0;side<2;side++){
            bool left=side==0;
            int x=left?54:241;bool pressed=p.Down(left?256:512);
            Box(x+8,0,51,27,10,(left?p.LT:p.RT)>0?Mint:0x34435d,0x4a607f);
            Box(x,8,65,25,9,pressed?Mint:0x27364d,0x597093);
            Num(left?"LB":"RB",x+32,16,11,pressed?Back:Sub,true,1);
        }
        using(GraphicsPath path=new GraphicsPath()){
            path.AddBezier(180,34,128,34,126,24,84,24);
            path.AddBezier(84,24,48,24,35,42,27,77);
            path.AddBezier(27,77,18,109,4,162,12,184);
            path.AddBezier(12,184,18,202,39,201,53,185);
            path.AddBezier(53,185,79,151,80,143,102,144);
            path.AddBezier(102,144,126,155,142,156,158,143);
            path.AddLine(158,143,202,143);
            path.AddBezier(202,143,218,156,234,155,258,144);
            path.AddBezier(258,144,280,143,281,151,307,185);
            path.AddBezier(307,185,321,201,342,202,348,184);
            path.AddBezier(348,184,356,162,342,109,333,77);
            path.AddBezier(333,77,325,42,312,24,276,24);
            path.AddBezier(276,24,234,24,232,34,180,34);
            path.CloseFigure();
            using(LinearGradientBrush grad=new LinearGradientBrush(new Point(0,23),new Point(0,196),Ink(0x354762),Ink(0x1a2537)))g.FillPath(grad,path);
            using(Pen line=new Pen(Ink(0x5e7495),1.4f))g.DrawPath(line,path);
        }
        Stroke(0x526587,1,22,168,36,119,53,101);
        Stroke(0x526587,1,338,168,324,119,307,101);
        Stick(80,69,p.LX,p.LY,p.Down(64));Stick(230,116,p.RX,p.RY,p.Down(128));
        Key(280,47,names[3],p.Down(32768),0xffd378);Key(258,69,names[2],p.Down(16384),0x85bcff);
        Key(302,69,names[1],p.Down(8192),0xff8b90);Key(280,91,names[0],p.Down(4096),0x7fe1b1);
        Dot(130,116,27,0x111a2a,0x4e6280);
        Box(122,94,16,44,4,0x384a64);Box(108,108,44,16,4,0x384a64);
        for(int i=0;i<4;i++){
            GraphicsState origin=g.Save();g.TranslateTransform(130,116);g.RotateTransform(i*90);
            int mask=new int[]{1,8,2,4}[i];
            if(p.Down(mask))Box(-8,-22,16,16,3,Mint);
            Stroke(p.Down(mask)?Back:Sub,1.6f,-3,-14,0,-17,3,-14);g.Restore(origin);
        }
        Dot(180,63,14,0x1b2638,0x546988);Stroke(Blue,2,171,64,175,64,178,57,182,69,185,62,188,62);
        for(int i=0;i<2;i++){
            int x=i==0?143:217;bool down=p.Down(i==0?32:16);
            Box(x-12,60,24,14,7,down?Mint:0x182233,0x506581);
            if(i==0){Stroke(down?Back:Sub,1.3f,x+4,67,x-4,67);Stroke(down?Back:Sub,1.3f,x-1,64,x-4,67,x-1,70);}
            else for(int j=0;j<3;j++)Stroke(down?Back:Sub,1,x-4,64+j*3,x+4,64+j*3);
        }
        Box(166,93,28,4,2,Blue);g.Restore(save);
    }
}
}
