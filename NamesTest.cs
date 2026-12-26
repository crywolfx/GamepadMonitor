using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
namespace PadWatch{
public partial class MonitorForm{
    [STAThread]static int Main(){
        Application.EnableVisualStyles();
        string file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-"+Guid.NewGuid().ToString("N")+".txt");
        try{
            using(var window=new MonitorForm(null)){
                byte[] data=new byte[840];data[0]=2;data[1]=3;
                for(int i=0;i<24;i++)data[Profile.At(i)]=255;
                window.profile=new Profile(1,data,0);window.draft=(byte[])window.profile.Keys.Clone();
                window.editing=true;
                string[] names={"动作","赛车 & F1","这是一条比较长的自定义配置名称",""};
                window.SetAliases(names,file);
                if(!names.SequenceEqual(SlotNames.Read(file)) || window.Dirty || window.EditorHit(679,96)!=58 ||
                   window.traySlots[1].Text!="配置 2 · 赛车 && F1" || window.SlotName(3)!="配置 4")return 1;
                window.SetAliases(new string[]{"新名称","  修剪空格  ","",""},file);
                if(SlotNames.Read(file)[1]!="修剪空格")return 2;
                bool invalid=false;
                try{SlotNames.Save(file,new string[]{"a\r\nb","","",""});}catch(InvalidDataException){invalid=true;}
                if(!invalid || SlotNames.Read(file)[1]!="修剪空格")return 3;
                window.SetAliases(SlotNames.Defaults(),file);
                if(!SlotNames.Read(file).SequenceEqual(SlotNames.Defaults()) || window.traySlots[1].Text!="配置 2")return 4;
                Console.WriteLine("PASS slot naming, tray, reload, reset, validation and no mapping mutation");
            }
            return 0;
        }finally{if(File.Exists(file))File.Delete(file);}
    }
}
}
