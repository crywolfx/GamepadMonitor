using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Linq;
namespace PadWatch {
public partial class MonitorForm {
    [DllImport("dwmapi.dll")]static extern int DwmFlush();
    bool frameQueued,frozen,leavingPanel;
    long listVersion,closeTime=-1000;
    Bitmap pageCache,drawerCache;
    string pageToken="",drawerToken="";
    float startFraction;
    void ReleaseFrames(){
        ClearTiles();
        if(pageCache!=null)pageCache.Dispose();
        if(drawerCache!=null)drawerCache.Dispose();
        pageCache=drawerCache=null;pageToken=drawerToken="";
    }
    // One pending compositor wait at most. No spinning or global timer changes.
    void QueueFrame(){
        if(frameQueued || !motion || closing || !focused || !Visible)return;
        long now=clock.ElapsedMilliseconds;
        bool anim=now-slide<230 || overview && (now-turn<230 || (openId!="" && now-drawerTime<210) || leavingPanel || scrolling);
        bool spinner=overview && openId=="" && Working;
        if(!anim && !spinner)return;
        frameQueued=true;
        ThreadPool.QueueUserWorkItem(delegate{
            if(!anim)Thread.Sleep(18);
            long start=clock.ElapsedMilliseconds;
            try{DwmFlush();}catch(ExternalException){}
            if(clock.ElapsedMilliseconds-start<2)Thread.Sleep(3);
            ReturnUI(delegate{
                frameQueued=false;
                if(!focused || !Visible)return;
                if(!anim && overview && openId=="" && Working)
                    Invalidate(new Rectangle((int)(752*zoom),(int)(75*zoom),(int)(33*zoom),(int)(34*zoom)));
                else Invalidate();
            });
        });
    }
    void CachePage(){
        string key=listVersion+"|"+(hover<430 || hover==453?hover:0)+"|"+focused+"|"+query.Focused+"|"+Working+"|"+TopMost+"|"+message+"|"+stamp+"|"+controlBusy;
        if(pageCache!=null && pageCache.Size!=ClientSize)ReleaseFrames();
        if(pageCache!=null && pageToken==key)return;
        if(pageCache==null)pageCache=new Bitmap(ClientSize.Width,ClientSize.Height,PixelFormat.Format32bppPArgb);
        frozen=true;
        try{using(var g=Graphics.FromImage(pageCache))Render(g,zoom);pageToken=key;}
        finally{frozen=false;}
    }
    void CacheDrawer(Item row){
        string key=listVersion+"|"+row.Id+"|"+hover+"|"+controlEpoch;
        if(drawerCache!=null && drawerToken==key)return;
        if(drawerCache==null)drawerCache=new Bitmap(ClientSize.Width-(int)(442*zoom),ClientSize.Height-(int)(53*zoom),PixelFormat.Format32bppPArgb);
        using(var g=Graphics.FromImage(drawerCache)){
            g.Clear(Art.Ink(Panel));g.ScaleTransform(zoom,zoom);g.TranslateTransform(-442,-53);
            DrawControls(new Art(g),row);
        }
        drawerToken=key;
    }
    void PaintDashboard(Graphics g){
        AdvanceScroll();
        CachePage();
        var mode=g.CompositingMode;g.CompositingMode=CompositingMode.SourceCopy;
        long now=clock.ElapsedMilliseconds;
        int shift=motion && now-turn<200 && openId==""?(int)Math.Round(14*zoom*(1-Ease(turn,200))):0;
        if(shift>0){
            int x=(int)(30*zoom),y=(int)(194*zoom),bottom=(int)(584*zoom);
            var save=g.Save();
            g.ExcludeClip(new Rectangle(x,y,(int)(840*zoom),bottom-y));g.DrawImageUnscaled(pageCache,0,0);g.Restore(save);
            save=g.Save();g.SetClip(new Rectangle(x,y,(int)(840*zoom),bottom-y),CombineMode.Intersect);
            using(var b=new SolidBrush(Art.Ink(0x121a27)))g.FillRectangle(b,x,y,(int)(840*zoom),shift);
            g.DrawImageUnscaled(pageCache,0,shift);g.Restore(save);
        }else g.DrawImageUnscaled(pageCache,0,0);
        g.CompositingMode=mode;
        var st=g.Save();g.ScaleTransform(zoom,zoom);
        var art=new Art(g);RefreshSymbol(art);
        DrawList(art,shift/zoom,true);
        if(motion && now-slide<210){
            float amount=Ease(slide,210)*42;
            art.Box(314,40,46,4,0,0x151e2b);art.Box(337-amount/2,41,amount,2,1,Jade);
        }
        g.Restore(st);
        if(openId!=""){
            var row=visibleItems.FirstOrDefault(v=>v.Id==openId);
            if(row!=null)CacheDrawer(row);
        }
        if(drawerCache!=null && (openId!="" || leavingPanel)){
            float p=leavingPanel?startFraction*(1-Ease(closeTime,145)):Ease(drawerTime,195);
            int y=(int)(53*zoom);
            if(p>0){
                int left=(int)Math.Round((442+458*(1-p))*zoom);
                using(var b=new SolidBrush(Color.FromArgb((int)(140*p),4,9,17)))g.FillRectangle(b,0,y,left,ClientSize.Height-y);
                g.CompositingMode=CompositingMode.SourceCopy;
                g.DrawImageUnscaled(drawerCache,left,y);g.CompositingMode=mode;
            }else if(leavingPanel)leavingPanel=false;
        }else leavingPanel=false;
    }
    void RefreshSymbol(Art a){
        var st=a.g.Save();a.g.TranslateTransform(768,91);
        if(Working && motion)a.g.RotateTransform((clock.ElapsedMilliseconds%950)*360f/950);
        using(var pen=new Pen(Art.Ink(Jade),1.65f))a.g.DrawArc(pen,-7,-7,14,14,-27,303);
        a.Stroke(Jade,1.6f,2,-3,7,-3,7,-8);a.g.Restore(st);
    }
}
}
