using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
namespace PadWatch {
public partial class MonitorForm {
    int scrollY,scrollOrigin,dragMode,dragValue,thumbGrab;
    string dragId="",dragTarget="";
    double scrollGoal;
    long scrollStart,tileVersion=-1;
    bool scrolling;
    int FirstRow {get{return scrollY/56;}}
    int MaximumScroll {get{return Math.Max(0,(visibleItems.Count-Rows)*56);}}
    int ThumbHeight {get{return Math.Max(28,380*Rows/Math.Max(Rows,visibleItems.Count));}}
    int ThumbTop {get{return 199+(int)Math.Round((380-ThumbHeight)*scrollY/(double)Math.Max(1,MaximumScroll));}}
    readonly Dictionary<int,Bitmap> tiles=new Dictionary<int,Bitmap>();
    void ClearTiles(){foreach(var b in tiles.Values)b.Dispose();tiles.Clear();}
    void ScrollTo(double target,bool animate){
        scrollGoal=Math.Max(0,Math.Min(MaximumScroll,target));
        scrolling=motion && animate && (int)Math.Round(scrollGoal)!=scrollY;
        scrollStart=clock.ElapsedMilliseconds;scrollOrigin=scrollY;
        if(!scrolling)scrollY=(int)Math.Round(scrollGoal);
        if(hover>=430 && hover<438)hover=0;
        Invalidate();
    }
    void AdvanceScroll(){
        if(!scrolling)return;
        float u=Ease(scrollStart,145);
        scrollY=(int)Math.Round(scrollOrigin+(scrollGoal-scrollOrigin)*u);
        scrolling=u<1 && scrollY!=(int)Math.Round(scrollGoal);
    }
    void DrawList(Art a,float shift,bool cached){
        if(tileVersion!=listVersion || tiles.Count>28){ClearTiles();tileVersion=listVersion;}
        var state=a.g.Save();a.g.SetClip(new Rectangle(31,193,826,392),CombineMode.Intersect);
        for(int i=0;i<=Rows && FirstRow+i<visibleItems.Count;i++){
            int index=FirstRow+i,top=193+i*56-scrollY%56;
            var row=visibleItems[index];bool hot=!scrolling && openId=="" && hover==430+i;
            if(!cached){DrawRow(a,row,index,top+28,hot);continue;}
            int key=index*2+(hot?1:0);Bitmap b;
            if(!tiles.TryGetValue(key,out b)){
                b=new Bitmap((int)Math.Ceiling(826*zoom),(int)Math.Ceiling(56*zoom),PixelFormat.Format32bppPArgb);
                using(var g=Graphics.FromImage(b)){
                    g.Clear(Art.Ink(Panel));g.ScaleTransform(zoom,zoom);g.TranslateTransform(-31,0);
                    DrawRow(new Art(g),row,index,28,hot);
                }
                tiles.Add(key,b);
            }
            var saved=a.g.Save();a.g.ResetTransform();a.g.CompositingMode=CompositingMode.SourceCopy;
            a.g.DrawImageUnscaled(b,(int)Math.Round((Rail+31)*zoom),(int)Math.Round((top+shift)*zoom));a.g.Restore(saved);
        }
        a.g.Restore(state);
        if(MaximumScroll>0){
            a.Box(858,199,6,380,3,0xeff1f8);
            a.Box(858,ThumbTop,6,ThumbHeight,3,dragMode==1 || hover==453?Jade:0xb9c2d5);
        }
        string range=visibleItems.Count==0?"0 项":(FirstRow+1)+" – "+Math.Min(visibleItems.Count,(scrollY+391)/56+1)+"   /   "+visibleItems.Count;
        a.Num(range,857,615,14,Sub,true,2);
    }
    bool BeginDrag(int h,int x,int y){
        if(h==453 && MaximumScroll>0){
            dragMode=1;thumbGrab=y>=ThumbTop && y<=ThumbTop+ThumbHeight?y-ThumbTop:ThumbHeight/2;
        }else if((h==495 || h==496) && SelectedRow!=null && !controlBusy){
            if(Guard())return true;
            dragMode=h-493;dragId=openId;dragTarget=SliderTarget(SelectedRow,dragMode-2);
        }else return false;
        controlEpoch++;Invalidate();Capture=true;UpdateDrag(x,y);return true;
    }
    bool UpdateDrag(int x,int y){
        if(dragMode==0)return false;
        if(dragMode==1){
            ScrollTo((y-199-thumbGrab)*(double)MaximumScroll/Math.Max(1,380-ThumbHeight),false);return true;
        }
        int channel=dragMode-2;Item row=SelectedRow;
        if(!DragValid(row,channel)){CancelDrag();return true;}
        int next=SliderValue(row,channel,x);
        if(next!=dragValue){dragValue=next;controlEpoch++;Invalidate();}
        return true;
    }
    bool DragValid(Item row,int channel){
        return !configLocked && row!=null && row.Id==dragId && !controlBusy && !managing && channel<ControlCount(row) &&
               SliderTarget(row,channel)==dragTarget && ReadValue(row,channel)>=0;
    }
    void CancelDrag(){
        if(dragMode==0)return;
        dragMode=0;dragId=dragTarget="";Capture=false;controlEpoch++;Invalidate();
    }
    protected override void OnMouseCaptureChanged(EventArgs e){
        base.OnMouseCaptureChanged(e);if(!Capture)CancelDrag();
    }
    protected override void OnMouseUp(MouseEventArgs e){
        if(dragMode!=0 && e.Button==MouseButtons.Left){
            UpdateDrag((int)(e.X/zoom)-Rail,(int)(e.Y/zoom));
            var row=SelectedRow;int channel=dragMode-2;
            bool commit=channel>=0 && DragValid(row,channel);
            int value=dragValue;CancelDrag();
            if(commit && value!=ReadValue(row,channel))SetValue(row,channel,value);
        }
        base.OnMouseUp(e);
    }
}
}
