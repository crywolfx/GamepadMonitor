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
        menu.Opening+=delegate{toggleMacros.Enabled=engine.Enabled || !configLocked && macros.Count!=0 && !macroError;};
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
        if(Guard())return;
        if(padOutput!=null && padOutput.Rules.Values.Any(k=>k>=256 && macros.Any(m=>m.Trigger==k-256))){Say("请先关闭冲突的手柄输出");return;}
        if(macros.Count==0 || macroError){if(!macroError)macroNote="请先新建宏。";Invalidate();return;}
        if(MessageBox.Show(this,"将全局启用 "+macros.Count+" 条宏。所有键盘和鼠标共享触发键，已绑定的键会占用原功能。松开触发键后执行。切换窗口可中止当前序列。\n\n按 Ctrl + Alt + Pause 或从托盘可随时关闭。确认启用？","启用键鼠宏",MessageBoxButtons.OKCancel,MessageBoxIcon.Information,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
        try{engine.Enable(Handle,macros);}catch(Exception ex){macroNote=ex.Message;Invalidate();}
    }
    void EditMacro(int index,bool remove){
        if(Guard() || macroError || index>=macros.Count)return;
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
            CommitMacros(next,(remove?"移除宏":src==null?"新建宏":"编辑宏")+" · "+TrimText((remove?src:next[index]).Name,12),Macro.FilePath);macroPage=Math.Max(0,Math.Min(index,macros.Count-1))/4;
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
    void DeskButton(Art a,int h,string s,int x,int y,int w,bool primary){
        if(configLocked && (h==461 || h==306 || h==305 && !engine.Enabled)){
            a.Box(x,y,w,36,9,0xe7eaf2);a.Text(s,x+w/2,y+18,14,Muted,true,1);return;
        }
        a.Box(x,y,w,36,9,primary?(hover==h?0x4238c9:Blue):hover==h?0xe3e7fc:0xf2f4fc,primary?0:0xd9dfee);
        a.Text(s,x+w/2,y+18,14,primary?Back:White,true,1);
    }
    void DeviceSketch(Art a,int x,int y,bool mouse,int accent){
        var s=a.g.Save();a.g.TranslateTransform(x,y);a.g.RotateTransform(-12);
        if(mouse){
            a.Box(-26,-38,55,82,26,0xb8ded7);
            a.Box(-27,-41,54,80,26,0xf9fffe,0x6eaba2);
            a.Stroke(0x94beb8,1,0,-40,0,-5);
            a.Box(-5,-31,10,21,5,0xd2ede8);a.Box(-3,-29,6,15,3,accent);
            a.Stroke(0x83bdb3,1,-26,-8,-9,-4,9,-4,26,-8);
            a.Box(-29,-7,3,12,1,accent);a.Box(-29,8,3,10,1,accent);
            a.g.DrawEllipse(System.Drawing.Pens.LightSeaGreen,-7,13,14,9);
            a.Dot(0,17,2,accent);
        }else{
            a.Box(-63,-26,126,60,8,0xc5c9ed);a.Box(-64,-30,128,60,8,0xfafaff,0x9a9fde);
            for(int r=0;r<5;r++)for(int i=0;i<11;i++){
                if(r==4 && i>=4 && i<8 || r==0 && i==10)continue;
                int kx=(int)Math.Round(-58+i*10.7f);
                int ky=-24+r*10;
                int w=r==4 && i==3?51:9;
                a.Box(kx,ky,w,8,2,r==0 && i==0 || r==3 && i==10?accent:r==4 && i==3?0xb8bdf5:0xdce0f8);
            }
            a.Dot(53,-20,4.5f,accent);a.Dot(53,-20,2,Panel);
        }
        a.g.Restore(s);
    }
    void DeskCard(Art a,bool mouse,int x){
        var d=Chosen(mouse,false);int count=gear.Count(v=>v.Mouse==mouse);
        int col=mouse?Mint:Blue;
        int surface=mouse?0xe2f6f3:0xeaeaff;
        a.Box(x,132,414,176,18,surface,mouse?0xc6e9e2:0xd8dafa);
        a.Text(FitDesk(a,d==null?(mouse?"鼠标":"键盘"):d.Name,count>1?258:350,18),x+21,162,18,White,true);
        a.Text(d==null?(scanning?"正在识别…":"未发现设备"):d.Link+"   ·   "+d.Status,x+22,190,13,Sub);
        if(count>1)a.Text("切换 ›",x+392,161,14,Blue,true,2);
        DeviceSketch(a,x+322,222,mouse,col);
        a.Num(d==null?"—":d.Level,x+20,238,34,White,true);
        a.Text(FitDesk(a,d==null?"":d.Source,mouse?151:106,12),x+(mouse?281:240),244,12,Sub,false,2);
        a.Box(x+22,276,370,7,4,mouse?0xc7e6df:0xd5d7f6);
        if(d!=null && d.Percent>0)a.Box(x+22,276,370*d.Percent/100f,7,4,d.Percent<=20?Orange:col);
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
        a.Text("键鼠与宏",28,92,23,White,true);
        a.Text(scanning?"正在读取设备…":!focused?"已暂停":deskStamp+"    ·    前台每分钟刷新",158,95,13,Sub);
        DeskButton(a,302,scanning?"读取中":"刷新电量",754,75,118,false);
        DeskCard(a,false,28);DeskCard(a,true,458);
        a.Text("我的宏",28,351,21,White,true);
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
            a.Box(46,y-14,184,28,7,0xe7ebff);a.Text(FitDesk(a,Macro.KeyName(m.Trigger),166,13),138,y,13,Blue,true,1);
            a.Text(TrimText(m.Name,12),249,y,14,White,true);
            a.Text(FitDesk(a,m.Summary,221,13),433,y,13,Sub);
            a.Text(m.Steps.Count+" 步  × "+m.Repeat,734,y,13,Muted,false,2);
            a.Text("编辑",770,y,14,configLocked?Muted:Blue,true,1);a.Text("移除",830,y,14,configLocked?Muted:hover==321+i*2?Red:Sub,false,1);
        }
        a.Text(TrimText(configLocked?"配置已锁定 · 已启用的宏可随时停用":macroNote,46),30,612,13,macroError?Orange:Sub);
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
