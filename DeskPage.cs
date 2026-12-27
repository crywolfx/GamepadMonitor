using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Drawing;
using System.Threading;

namespace PadWatch {
public partial class MonitorForm {
    bool desk,scanning,macroError;
    int macroPage;
    long deskNext,deskLast=-6000;
    string deskStamp="尚未查询",macroNote="默认关闭 · 仅在本次运行中启用";
    string keyboardId="",mouseId="";
    List<DeskDevice> gear=new List<DeskDevice>();
    List<Macro> macros=new List<Macro>();
    MacroEngine engine=new MacroEngine();
    ToolStripMenuItem toggleMacros;
    void InitDesk(ContextMenuStrip menu){
        try{macros=Macro.Load(Macro.FilePath);}catch{macroError=true;macroNote="宏文件读取失败，已停用。请检查 macros.tsv 后重启。";}
        menu.Items.Add("键鼠电量与宏",null,delegate{RestoreWindow();ShowDesk(true);});
        toggleMacros=new ToolStripMenuItem("启用键鼠宏",null,delegate{EnableMacros();});
        menu.Items.Add(toggleMacros);
        menu.Opening+=delegate{toggleMacros.Enabled=macros.Count!=0 && !macroError;};
        engine.Changed=delegate(string msg){
            macroNote=msg;toggleMacros.Text=engine.Enabled?"关闭全部宏":"启用键鼠宏";Invalidate();
        };
        FormClosed+=delegate{engine.Disable();};
    }
    protected override void WndProc(ref Message m){
        if(m.Msg==0x219 && overview){inventoryDue=deskNext=deltaDue=padsDue=clock.ElapsedMilliseconds+650;}
        if(engine!=null && (m.Msg==0x312 || m.Msg==MacroEngine.MouseEvent)){
            engine.Trigger(m.WParam.ToInt32(),m.Msg==0x312?IntPtr.Zero:m.LParam);return;
        }
        base.WndProc(ref m);
    }
    void EnableMacros(){
        if(engine.Enabled){engine.Disable();return;}
        if(macros.Count==0 || macroError){if(!macroError)macroNote="请先新建宏。";Invalidate();return;}
        if(MessageBox.Show(this,"将全局启用 "+macros.Count+" 条宏。所有键盘和鼠标共享触发键，已绑定的键会占用原功能。松开触发键后执行。切换窗口可中止当前序列。\n\n按 Ctrl + Alt + Pause 或从托盘可随时关闭。确认启用？","启用键鼠宏",MessageBoxButtons.OKCancel,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
        try{engine.Enable(Handle,macros);}catch(Exception ex){macroNote=ex.Message;Invalidate();}
    }
    void EditMacro(int index,bool remove){
        if(macroError || index>=macros.Count)return;
        if(engine.Enabled)engine.Disable();
        var next=new List<Macro>(macros);
        Macro src=index<0?null:next[index];
        if(index>=0)next.RemoveAt(index);
        if(remove){
            if(MessageBox.Show(this,"移除宏「"+src.Name+"」？","移除宏",MessageBoxButtons.OKCancel,MessageBoxIcon.Question)!=DialogResult.OK)return;
        }else using(var f=new MacroEditor(src,next)){
            if(f.ShowDialog(this)!=DialogResult.OK)return;
            if(index<0)index=next.Count;
            next.Insert(index,f.Result);
        }
        try{
            Macro.Save(Macro.FilePath,next);macros=next;macroPage=Math.Max(0,Math.Min(index,macros.Count-1))/4;
            macroNote="已保存到本机 · 点击「启用宏」生效";
        }catch(Exception ex){macroNote="保存失败 · "+TrimText(ex.Message,30);}
        Invalidate();
    }
    void ShowDesk(bool show){
        if(busy)return;
        if(editing){LeaveEditor();if(editing)return;}
        ExitOverview();details=picker=mapInfo=false;desk=show;hover=0;
        if(desk){hub.Quit();reopen=true;deskNext=0;RefreshDesk(false);}
        else{nextSlot=nextCheck=0;resuming=true;}
        UpdateTitle();Invalidate();
    }
    void RefreshDesk(bool force){
        long now=clock.ElapsedMilliseconds;
        if(!focused || (!desk && !overview) || scanning || now-deskLast<3500 || (!force && now<deskNext))return;
        scanning=true;deskLast=now;Invalidate();
        ThreadPool.QueueUserWorkItem(delegate{
            List<DeskDevice> found=null;
            try{found=Device.DeskScan();foreach(var d in found)d.Key=Inventory.FromPath(d.Path);}catch{}
            try{BeginInvoke((Action)delegate{
                scanning=false;
                if(closing)return;
                gear=found??new List<DeskDevice>();deskStamp=found==null?"查询失败":DateTime.Now.ToString("HH:mm:ss")+" 更新";
                deskNext=clock.ElapsedMilliseconds+60000;
                if(overview)Rebuild();else if(desk){Invalidate();UpdateTitle();}
            });}catch(InvalidOperationException){}
        });
    }
    DeskDevice Chosen(bool mouse,bool cycle){
        string id=mouse?mouseId:keyboardId;
        var all=gear.Where(d=>d.Mouse==mouse).ToList();
        if(all.Count==0)return null;
        int idx=all.FindIndex(d=>d.Path==id);
        var device=all[cycle?(idx<0?1:idx+1)%all.Count:Math.Max(idx,0)];
        if(cycle){if(mouse)mouseId=device.Path;else keyboardId=device.Path;}
        return device;
    }
    void Tabs(Art a){
        a.Box(278,8,345,36,10,0x151e2b);
        int selected=overview?0:desk?2:1;
        for(int i=0;i<3;i++){
            int x=281+i*113,h=i==0?400:i==1?300:301;
            bool on=i==selected;
            if(on || hover==h)a.Box(x,11,113,30,8,on?0x23403f:Line);
            a.Text(i==0?"总览":i==1?"手柄":"键鼠与宏",x+56,26,14,on?Jade:Sub,true,1);
        }
        float w=Ease(slide,210)*42;
        a.Box(337+113*selected-w/2,41,w,2,1,Jade);
    }
    void DeskButton(Art a,int h,string s,int x,int y,int w,bool primary){
        a.Box(x,y,w,36,9,primary?(hover==h?0xb1c7ff:Blue):hover==h?0x314566:0x202e43,primary?0:0x34445c);
        a.Text(s,x+w/2,y+18,14,primary?Back:White,true,1);
    }
    void Glyph(Art a,int x,int y,bool mouse){
        int tint=mouse?Mint:Blue;
        a.Box(x,y,52,52,15,mouse?0x153532:0x223452);
        if(mouse){
            a.Box(x+16,y+9,20,33,10,0x153532,tint);a.Stroke(tint,1.4f,x+26,y+10,x+26,y+23);
            a.Box(x+24,y+15,4,7,2,tint);
            a.Stroke(tint,1,x+16,y+24,x+36,y+24);
        }else{
            a.Box(x+8,y+15,36,23,5,0x223452,tint);
            for(int j=0;j<2;j++)for(int i=0;i<5;i++)a.Box(x+12+i*6,y+19+j*5,4,3,1,tint);
            a.Box(x+18,y+30,16,3,1,tint);
        }
    }
    void DeskCard(Art a,bool mouse,int x){
        var d=Chosen(mouse,false);int count=gear.Count(v=>v.Mouse==mouse);
        int col=mouse?Mint:Blue;
        a.Box(x,132,414,176,16,Panel,Line);
        Glyph(a,x+20,151,mouse);
        string label=d==null?(mouse?"鼠标":"键盘"):d.Name;
        using(Font f=new Font("Microsoft YaHei UI",17,FontStyle.Bold,GraphicsUnit.Pixel)){
            while(label.Length>1 && a.g.MeasureString(label,f).Width>(count>1?219:288))label=label.Substring(0,label.Length-1);
            if(d!=null && label!=d.Name)label+="…";
        }
        a.Text(label,x+86,164,17,White,true);
        a.Text(d==null?(scanning?"正在识别…":"未发现设备"):d.Link+"   ·   "+d.Status,x+86,190,13,Sub);
        if(count>1)a.Text("切换 ›",x+392,164,14,Blue,true,2);
        a.Num(d==null?"—":d.Level,x+21,240,34,White,true);
        a.Text(d==null?"":d.Source,x+392,245,13,Sub,false,2);
        a.Box(x+22,275,370,8,4,0x2a384d);
        if(d!=null && d.Percent>0)a.Box(x+22,275,370*d.Percent/100f,8,4,d.Percent<=20?Orange:col);
    }
    static string FitDesk(Art a,string text,int max,int size){
        using(var font=new Font("Microsoft YaHei UI",size,FontStyle.Bold,GraphicsUnit.Pixel)){
            if(a.g.MeasureString(text,font).Width<=max)return text;
            int lo=0,hi=text.Length;
            while(lo<hi){
                int mid=(lo+hi+1)/2;
                if(a.g.MeasureString(text.Substring(0,mid)+"…",font).Width<=max)lo=mid;else hi=mid-1;
            }
            if(lo>0 && char.IsHighSurrogate(text[lo-1]))lo--;
            return text.Substring(0,lo)+"…";
        }
    }
    void DesktopPage(Art a){
        a.Text("键鼠电量",28,92,23,White,true);
        a.Text(scanning?"正在读取设备…":!focused?"已暂停":deskStamp+"    ·    前台每分钟刷新",158,95,13,Sub);
        DeskButton(a,302,scanning?"读取中":"刷新电量",754,75,118,false);
        DeskCard(a,false,28);DeskCard(a,true,458);
        a.Text("键鼠宏",28,351,21,White,true);
        a.Dot(126,352,4,engine.Enabled?Mint:Muted);
        a.Text(engine.Enabled?"运行中":"已关闭",139,352,14,engine.Enabled?Mint:Sub,true);
        a.Text("全部键盘与鼠标共享",219,352,13,Muted);
        DeskButton(a,305,engine.Enabled?"关闭宏":"启用宏",624,333,110,false);
        DeskButton(a,306,"＋  新建宏",746,333,126,true);
        a.Box(28,387,844,192,15,Panel,Line);
        if(macros.Count==0){
            a.Text("把常用操作组合成一个快捷键",450,447,19,White,true,1);
            a.Text("例如，用鼠标侧键依次执行 Ctrl + C、等待 100 毫秒、Ctrl + V",450,487,14,Sub,false,1);
            a.Text("新建第一条宏  ›",450,531,15,Blue,true,1);
        }
        for(int i=0;i<4 && macroPage*4+i<macros.Count;i++){
            Macro m=macros[macroPage*4+i];int y=411+i*48;
            if(i>0)a.Stroke(Line,1,46,y-24,853,y-24);
            a.Box(46,y-14,184,28,7,0x233452);a.Text(FitDesk(a,Macro.KeyName(m.Trigger),166,13),138,y,13,Blue,true,1);
            a.Text(TrimText(m.Name,12),249,y,14,White,true);
            a.Text(FitDesk(a,m.Summary,221,13),433,y,13,Sub);
            a.Text(m.Steps.Count+" 步  × "+m.Repeat,734,y,13,Muted,false,2);
            a.Text("编辑",770,y,14,Blue,true,1);a.Text("移除",830,y,14,hover==321+i*2?Red:Sub,false,1);
        }
        a.Text(TrimText(macroNote,46),30,612,13,macroError?Orange:Sub);
        if(macros.Count>4){
            a.Text("‹ 上页",680,612,14,Blue,true);a.Num((macroPage+1)+" / "+((macros.Count+3)/4),777,612,14,White,true,1);a.Text("下页 ›",868,612,14,Blue,true,2);
        }
    }
    int DeskHit(int x,int y){
        if(y>=75 && y<=111 && x>=754 && x<=872)return 302;
        if(y>=132 && y<=308 && x>=28 && x<=872 && (x<=442 || x>=458) && gear.Count(d=>d.Mouse==(x>=458))>1)return x>=458?304:303;
        if(y>=333 && y<=369 && x>=624 && x<=872)return x<741?305:306;
        if(macros.Count==0 && y>=510 && y<=553 && x>=370 && x<=530)return 306;
        if(macros.Count>4 && y>=590 && y<=632 && x>=670)return x<777?307:308;
        if(y>=387 && y<579 && x>=28 && x<=872 && macroPage*4+(y-387)/48<macros.Count)return 320+2*((y-387)/48)+(x>=803?1:0);
        return 0;
    }
    void DeskClick(int h){
        if(h==302)RefreshDesk(true);
        if(h==303 || h==304){Chosen(h==304,true);UpdateTitle();}
        if(h==305)EnableMacros();if(h==306)EditMacro(-1,false);
        if(h==307 && macroPage>0)macroPage--;if(h==308 && (macroPage+1)*4<macros.Count)macroPage++;
        if(h>=320 && h<328)EditMacro(macroPage*4+(h-320)/2,h%2==1);
        Invalidate();
    }
}
}
