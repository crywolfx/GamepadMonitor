using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Collections.Generic;

namespace PadWatch {
internal sealed class MacroEditor:Form {
    internal Macro Result=new Macro();
    readonly TextBox title=new TextBox();
    readonly ComboBox trigger=new ComboBox(),action=new ComboBox();
    readonly CheckBox[] mods=new CheckBox[6];
    readonly NumericUpDown times=new NumericUpDown(),delay=new NumericUpDown();
    readonly ListBox list=new ListBox();
    readonly Button[] record=new Button[2];
    readonly Label hint=new Label();
    int listening=-1;
    sealed class Snapshot {
        internal int[] Steps,Delays;
        internal int Selection;
    }
    readonly List<Snapshot> undo=new List<Snapshot>(),redo=new List<Snapshot>();
    Button undoButton,redoButton;
    Snapshot SnapshotOfSteps(){
        return new Snapshot{Steps=Result.Steps.ToArray(),Delays=Result.Delays.ToArray(),Selection=list.SelectedIndex};
    }
    void SyncHistory(){
        undoButton.Enabled=undo.Count!=0;redoButton.Enabled=redo.Count!=0;
    }
    internal void ReplaySteps(bool forward){
        Listen(-1);
        var src=forward?redo:undo;var dst=forward?undo:redo;
        if(src.Count==0)return;
        dst.Add(SnapshotOfSteps());
        var target=src.Last();src.RemoveAt(src.Count-1);
        Result.Steps=target.Steps.ToList();Result.Delays=target.Delays.ToList();
        RefreshList(target.Selection);SyncHistory();
        hint.Text=forward?"已重做一步":"已撤销一步";
    }
    readonly List<Macro> others;
    internal static int Chord(Keys keys){
        return (int)(keys&Keys.KeyCode)+((keys&Keys.Control)!=0?512:0)+((keys&Keys.Shift)!=0?1024:0)+((keys&Keys.Alt)!=0?256:0);
    }
    static int MouseCode(MouseButtons key){
        return key==MouseButtons.Left?1:key==MouseButtons.Right?2:key==MouseButtons.Middle?4:key==MouseButtons.XButton1?5:key==MouseButtons.XButton2?6:0;
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys data){
        if(listening>=0){
            if((data&Keys.KeyCode)==Keys.Escape)Listen(-1);
            else if(Macro.KeysList.Contains((int)(data&Keys.KeyCode)))CaptureKey(Chord(data));
            return true;
        }
        if(!title.Focused && (data==(Keys.Control|Keys.Z) || data==(Keys.Control|Keys.Y) || data==(Keys.Control|Keys.Shift|Keys.Z))){
            ReplaySteps(data!=(Keys.Control|Keys.Z));return true;
        }
        return base.ProcessCmdKey(ref msg,data);
    }
    void Listen(int row){
        listening=row;
        for(int i=0;i<2;i++)record[i].Text=i==row?"等待按下…":"按键录入";
        hint.Text=row<0?"点「按键录入」后按键盘，或在该按钮上按鼠标键。":"在录入按钮上按鼠标键或按下键盘组合键，Esc 取消。";
    }
    void CaptureKey(int key){
        if(!Macro.Valid(key,listening==0)){hint.Text="触发请用 F 键、键盘组合键、鼠标中键或侧键。";return;}
        SetCombo(listening,key);Listen(-1);
    }
    void SetCombo(int row,int key){
        (row==0?trigger:action).SelectedIndex=Array.IndexOf(Macro.KeysList,key&255);
        for(int i=0;i<3;i++)mods[row*3+i].Checked=(key&new[]{512,256,1024}[i])!=0;
    }
    int Value(int row){
        int key=Macro.KeysList[(row==0?trigger:action).SelectedIndex];
        for(int i=0;i<3;i++)if(mods[row*3+i].Checked)key|=new[]{512,256,1024}[i];
        return key;
    }
    void RefreshList(int next){
        list.Items.Clear();
        for(int i=0;i<Result.Steps.Count;i++)list.Items.Add(String.Format("  {0:00}     {1,-25}   + {2} ms",i+1,Macro.KeyName(Result.Steps[i]),Result.Delays[i]));
        if(list.Items.Count>0)list.SelectedIndex=Math.Min(Math.Max(next,0),list.Items.Count-1);
    }
    internal void Change(int mode){
        var before=SnapshotOfSteps();
        Listen(-1);
        int i=list.SelectedIndex,n=Result.Steps.Count;
        if(mode==0){
            if(n>=32){hint.Text="最多可添加 32 步。";return;}
            Result.Steps.Add(Value(1));Result.Delays.Add((int)delay.Value);i=n;
        }else if(i<0)return;
        else if(mode==1){Result.Steps[i]=Value(1);Result.Delays[i]=(int)delay.Value;}
        else if(mode==2){Result.Steps.RemoveAt(i);Result.Delays.RemoveAt(i);}
        else{
            int j=i+(mode==3?-1:1);if(j<0 || j>=n)return;
            int key=Result.Steps[i],ms=Result.Delays[i];
            Result.Steps.RemoveAt(i);Result.Delays.RemoveAt(i);Result.Steps.Insert(j,key);Result.Delays.Insert(j,ms);i=j;
        }
        if(!Result.Steps.SequenceEqual(before.Steps) || !Result.Delays.SequenceEqual(before.Delays)){
            undo.Add(before);if(undo.Count>50)undo.RemoveAt(0);redo.Clear();SyncHistory();
        }
        RefreshList(i);
    }
    T Place<T>(T c,int x,int y,int w,int h)where T:Control{
        c.SetBounds(x,y,w,h);c.BackColor=Art.Ink(Art.Panel);c.ForeColor=Art.Ink(Art.White);
        Controls.Add(c);return c;
    }
    void Caption(string s,int x,int y,int w){
        var c=Place(new Label{Text=s,TextAlign=ContentAlignment.MiddleLeft},x,y,w,30);
        c.BackColor=BackColor;c.ForeColor=Art.Ink(Art.Sub);
    }
    Button Btn(string s,int x,int y,int w,bool primary){
        var b=Place(new Button{Text=s,FlatStyle=FlatStyle.Flat},x,y,w,34);
        b.FlatAppearance.BorderSize=primary?0:1;b.FlatAppearance.BorderColor=Art.Ink(Art.Line);
        if(primary){b.BackColor=Art.Ink(Art.Blue);b.ForeColor=BackColor;}
        return b;
    }
    void Row(int row,int y,ComboBox box){
        Caption(row==0?"触发键":"动作键",22,y,72);
        box.DropDownStyle=ComboBoxStyle.DropDownList;box.FlatStyle=FlatStyle.Flat;
        box.Items.AddRange(Macro.KeysList.Select(k=>(object)Macro.KeyName(k)).ToArray());
        Place(box,95,y,167,30);box.BackColor=Art.Ink(Art.Panel);box.ForeColor=Art.Ink(Art.White);
        for(int i=0;i<3;i++){
            var cb=Place(new CheckBox{Text=new[]{"Ctrl","Alt","Shift"}[i]},276+i*72,y,72,29);
            cb.BackColor=BackColor;mods[row*3+i]=cb;
        }
        var b=record[row]=Btn("按键录入",498,y-3,124,false);
        b.MouseDown+=delegate(object sender,MouseEventArgs e){
            if(listening==row)CaptureKey(MouseCode(e.Button));
            else if(e.Button==MouseButtons.Left)Listen(row);
        };
        b.MouseWheel+=delegate(object sender,MouseEventArgs e){if(listening==1)CaptureKey(e.Delta>0?250:251);};
        b.LostFocus+=delegate{if(listening==row)Listen(-1);};
    }
    internal MacroEditor(Macro src,List<Macro> remaining){
        others=remaining;
        Text=src==null?"星枢 ORBIT  ·  新建宏":"星枢 ORBIT  ·  编辑宏";
        Icon=Art.IconFor(-1);FormBorderStyle=FormBorderStyle.FixedDialog;MinimizeBox=MaximizeBox=ShowInTaskbar=false;
        StartPosition=FormStartPosition.CenterParent;AutoScaleMode=AutoScaleMode.None;
        Font=new Font("Microsoft YaHei UI",14,GraphicsUnit.Pixel);
        ClientSize=new Size(648,540);BackColor=Art.Ink(Art.Back);
        Caption("宏名称",22,20,70);title.MaxLength=24;title.BorderStyle=BorderStyle.FixedSingle;
        Place(title,95,22,282,30);Caption("重复次数",410,20,88);
        times.Minimum=1;times.Maximum=10;Place(times,500,22,122,30);
        Row(0,73,trigger);Row(1,125,action);
        Caption("步后间隔 (ms)",22,175,121);delay.Minimum=10;delay.Maximum=5000;delay.Increment=10;delay.Value=100;
        Place(delay,148,178,102,30);
        Btn("添加步骤",278,173,110,true).Click+=delegate{Change(0);};
        Btn("替换选中",398,173,110,false).Click+=delegate{Change(1);};
        Btn("移除",518,173,104,false).Click+=delegate{Change(2);};
        Place(list,24,225,480,185);list.BorderStyle=BorderStyle.None;list.IntegralHeight=false;
        list.Font=new Font("Segoe UI",15,GraphicsUnit.Pixel);
        list.DrawMode=DrawMode.OwnerDrawFixed;list.ItemHeight=38;
        list.DrawItem+=delegate(object sender,DrawItemEventArgs e){
            if(e.Index<0 || e.Index>=Result.Steps.Count)return;
            int i=e.Index;var saved=e.Graphics.Save();
            e.Graphics.TranslateTransform(e.Bounds.Left,e.Bounds.Top);float k=e.Bounds.Height/38f;e.Graphics.ScaleTransform(k,k);
            var a=new Art(e.Graphics);bool on=(e.State&DrawItemState.Selected)!=0;
            a.Box(0,0,e.Bounds.Width/k,38,0,on?0xe8eaff:Art.Panel);
            a.Num((i+1).ToString("00"),18,19,13,Art.Muted,true);
            a.Text(Macro.KeyName(Result.Steps[i]),62,19,14,on?Art.Blue:Art.White,true);
            a.Num("+ "+Result.Delays[i]+" ms",e.Bounds.Width/k-18,19,14,Art.Sub,false,2);
            a.g.Restore(saved);
        };
        list.SelectedIndexChanged+=delegate{int i=list.SelectedIndex;if(i>=0){SetCombo(1,Result.Steps[i]);delay.Value=Result.Delays[i];}};
        Btn("上移",518,225,104,false).Click+=delegate{Change(3);};
        Btn("下移",518,271,104,false).Click+=delegate{Change(4);};
        undoButton=Btn("撤销",518,329,104,false);redoButton=Btn("重做",518,375,104,false);
        undoButton.Click+=delegate{ReplaySteps(false);};redoButton.Click+=delegate{ReplaySteps(true);};SyncHistory();
        Place(hint,24,426,605,50);hint.ForeColor=Art.Ink(Art.Mint);hint.BackColor=BackColor;
        var cancel=Btn("取消",395,483,96,false);cancel.DialogResult=DialogResult.Cancel;CancelButton=cancel;
        Btn("保存宏",505,483,117,true).Click+=delegate{
            Result.Trigger=Value(0);Result.Name=title.Text.Trim();Result.Repeat=(int)times.Value;
            try{Macro.Validate(others.Concat(new[]{Result}).ToList());DialogResult=DialogResult.OK;}
            catch(Exception err){hint.Text=err.Message;}
        };
        Caption("每条最多 32 步，保存后需手动启用",24,485,361);
        SetCombo(0,src==null?119:src.Trigger);SetCombo(1,512+67);
        if(src!=null){
            title.Text=src.Name;times.Value=src.Repeat;Result.Steps.AddRange(src.Steps);Result.Delays.AddRange(src.Delays);RefreshList(0);
        }
        Listen(-1);
        Deactivate+=delegate{Listen(-1);};
        float scale;
        using(var g=CreateGraphics()){
            var area=Screen.FromPoint(Cursor.Position).WorkingArea;
            scale=Math.Min(g.DpiX/96f,Math.Min((area.Height-85)/540f,(area.Width-40)/648f));
        }
        if(Math.Abs(scale-1)>0.01){
            Scale(new SizeF(scale,scale));Font=new Font("Microsoft YaHei UI",14*scale,GraphicsUnit.Pixel);
            list.Font=new Font("Segoe UI",15*scale,GraphicsUnit.Pixel);list.ItemHeight=(int)(38*scale);
        }
    }
}
}
