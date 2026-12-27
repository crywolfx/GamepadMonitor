using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace PadWatch {
internal static class SlotNames {
    internal const int Limit=20;
    internal const string FileName="profile-names.txt";
    internal static string Location {get{return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,FileName);}}
    internal static string[] Defaults(){return new string[]{"","","",""};}
    internal static string[] Clean(string[] names){
        if(names==null || names.Length!=4)throw new InvalidDataException("配置名称需要四个槽位。");
        var next=Defaults();
        for(int i=0;i<4;i++){
            string text=(names[i]??"").Trim();
            if(text.Length>Limit || text.Any(char.IsControl) || text.IndexOfAny(new char[]{'\u2028','\u2029'})>=0)
                throw new InvalidDataException("请为配置 "+(i+1)+" 输入单行名称，最多 20 个字符。");
            next[i]=text;
        }
        return next;
    }
    internal static string[] Read(string path){
        try{
            var f=new FileInfo(path);
            if(f.Exists && f.Length<2048 && (f.Attributes&FileAttributes.ReparsePoint)==0)
                return Clean(File.ReadAllLines(path,Encoding.UTF8));
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidDataException){}
        return Defaults();
    }
    internal static string[] Save(string path,string[] names){
        var next=Clean(names);
        if(File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("请使用普通文件保存配置名。");
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllLines(temp,next,new UTF8Encoding(false,true));
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }finally{if(File.Exists(temp))File.Delete(temp);}
        return next;
    }
}
public partial class MonitorForm {
    string[] aliases=SlotNames.Read(SlotNames.Location);
    string SlotName(int index){
        string name=aliases[index];
        return "配置 "+(index+1)+(name.Length==0?"":" · "+name);
    }
    string SlotLabel(Art a,int i){
        if(aliases[i]=="")return SlotName(i);
        string s=(i+1)+" · "+aliases[i];
        using(Font f=new Font("Microsoft YaHei UI",14,FontStyle.Bold,GraphicsUnit.Pixel)){
            if(a.g.MeasureString(s,f).Width<=99)return s;
            while(s.Length>1 && a.g.MeasureString(s+"…",f).Width>99){
                s=s.Substring(0,s.Length-1);
                if(s.Length>0 && char.IsHighSurrogate(s[s.Length-1]))s=s.Substring(0,s.Length-1);
            }
        }
        return s+"…";
    }
    void SetAliases(string[] names,string path){
        if(Guard())return;
        var old=aliases;ApplyAliases(names,path);var saved=aliases;
        if(!old.SequenceEqual(saved))Remember("配置命名",redo=>ApplyAliases(redo?saved:old,path));
    }
    void ApplyAliases(string[] names,string path){
        aliases=SlotNames.Save(path,names);
        for(int i=0;i<4;i++)traySlots[i].Text=SlotName(i).Replace("&","&&");
        if(editing)notice="配置名称已保存在本机。";
        Invalidate();
    }
    void RenameSlots(){
        if(busy || Guard())return;
        StopStream();
        using(Form f=new Form()){
            f.Text="配置命名";f.FormBorderStyle=FormBorderStyle.FixedDialog;
            f.MinimizeBox=f.MaximizeBox=false;f.ShowInTaskbar=false;f.StartPosition=FormStartPosition.CenterParent;
            f.AutoScaleMode=AutoScaleMode.None;
            f.ClientSize=new Size((int)(470*zoom),(int)(367*zoom));f.BackColor=Art.Ink(Back);f.ForeColor=Art.Ink(White);
            f.Font=new Font("Microsoft YaHei UI",14*zoom,GraphicsUnit.Pixel);
            var fields=new TextBox[4];
            Action<Control,int,int,int,int> add=(control,x,y,w,h)=>{
                control.SetBounds((int)(x*zoom),(int)(y*zoom),(int)(w*zoom),(int)(h*zoom));f.Controls.Add(control);
            };
            add(new Label{Text="自定义四个配置槽的名称",Font=new Font("Microsoft YaHei UI",18*zoom,FontStyle.Bold,GraphicsUnit.Pixel)},24,19,420,30);
            add(new Label{Text="仅保存在本机。留空可恢复默认名称，最多 20 个字符。",ForeColor=Art.Ink(Sub)},24,55,435,26);
            for(int i=0;i<4;i++){
                add(new Label{Text="配置 "+(i+1),ForeColor=Art.Ink(Blue)},25,97+i*48,79,28);
                fields[i]=new TextBox{AccessibleName="配置 "+(i+1),Text=aliases[i],MaxLength=SlotNames.Limit,BorderStyle=BorderStyle.FixedSingle,
                    BackColor=Art.Ink(Panel),ForeColor=Art.Ink(White),Font=new Font("Microsoft YaHei UI",16*zoom,GraphicsUnit.Pixel)};
                add(fields[i],108,92+i*48,337,33);
            }
            var reset=new Button{Text="恢复默认名",FlatStyle=FlatStyle.Flat};
            var cancel=new Button{Text="取消",FlatStyle=FlatStyle.Flat,DialogResult=DialogResult.Cancel};
            var save=new Button{Text="保存名称",FlatStyle=FlatStyle.Flat,ForeColor=Art.Ink(Back),BackColor=Art.Ink(Blue)};
            StyleButton(reset,false);StyleButton(cancel,false);StyleButton(save,true);
            add(reset,25,301,115,40);add(cancel,246,301,82,40);add(save,340,301,105,40);
            reset.Click+=delegate{foreach(var t in fields)t.Clear();fields[0].Focus();};
            save.Click+=delegate{
                try{SetAliases(fields.Select(t=>t.Text).ToArray(),SlotNames.Location);f.DialogResult=DialogResult.OK;}
                catch(Exception ex){MessageBox.Show(f,ex.Message,"名称保存失败",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
            };
            f.CancelButton=cancel;f.AcceptButton=save;
            f.Shown+=delegate{var t=fields[profile==null?0:profile.Slot];t.Focus();t.SelectAll();};
            f.ShowDialog(this);
        }
    }
}
}
