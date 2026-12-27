using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
namespace PadWatch {
internal static partial class Maintenance {
    internal static string Plan(Item x){
        if(!Valid(Target(x)))return "";
        if(x.Error==28)return "匹配驱动";
        if(CanEnable(x))return "启用";
        if((x.Error==10 || x.Error==43) && CanCycle(x))return "重启设备";
        return "";
    }
    internal static string Encode(IEnumerable<Item> batch){
        return Convert.ToBase64String(Encoding.Unicode.GetBytes(String.Join("\n",batch.Select(x=>x.Error+"|"+Target(x)))));
    }
    internal static List<Item> Resolve(string encoded,List<Node> present){
        var items=new List<Item>();
        foreach(string spec in Encoding.Unicode.GetString(Convert.FromBase64String(encoded)).Split('\n')){
            int sep=spec.IndexOf('|'),err;
            if(sep<=0 || !Int32.TryParse(spec.Substring(0,sep),out err))return null;
            string id=spec.Substring(sep+1);
            if(!Valid(id) || items.Count>=32 || items.Any(x=>x.Id==id))return null;
            var n=present.FirstOrDefault(d=>d.Id==id && d.Error==err);
            if(n!=null && Plan(Item.Single(n))!="")items.Add(Item.Single(n));
        }
        return items;
    }
    internal static int ExecuteBatch(List<Item> batch){
        string arg=Encode(batch);
        if(arg.Length>30000)return 87;
        var start=new ProcessStartInfo(Application.ExecutablePath,"--repair "+arg){
            UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory};
        using(var p=Process.Start(start)){if(p==null)return 1;p.WaitForExit();return p.ExitCode;}
    }
    internal static int RepairEntry(string encoded){
        try{
            var batch=Resolve(encoded,Inventory.Scan());
            if(batch==null || batch.Count==0)return 1167;
            int result=0;
            foreach(var row in batch){
                if(Status(row.Id)!=row.Error)continue;
                try{
                    int code=row.Error==28?MissingDriver(row.Id):Run(Primary(row),row);
                    if(code!=0 && result!=3010)result=code;
                }catch{if(result!=3010)result=1;}
            }
            if(result!=3010){
                var missing=batch.Where(x=>x.Error==28 && Status(x.Id)==28).ToList();
                if(missing.Count>0)result=DriverSource.Update(missing);
            }
            return result;
        }catch{return 87;}
    }
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("newdev.dll",SetLastError=true)]static extern bool DiInstallDevice(IntPtr owner,IntPtr set,ref DevInfo info,IntPtr driver,uint flags,out bool reboot);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("setupapi.dll",SetLastError=true)]static extern bool SetupDiBuildDriverInfoList(IntPtr set,ref DevInfo info,uint type);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("setupapi.dll",SetLastError=true)]static extern bool SetupDiSelectBestCompatDrv(IntPtr set,ref DevInfo info);
    static int MissingDriver(string id){
        if(Status(id)!=28)return 0;
        IntPtr set=SetupDiCreateDeviceInfoList(IntPtr.Zero,IntPtr.Zero);
        if(set==new IntPtr(-1))return Marshal.GetLastWin32Error();
        try{
            DevInfo info=new DevInfo{Size=Marshal.SizeOf(typeof(DevInfo))};
            if(!SetupDiOpenDeviceInfoW(set,id,IntPtr.Zero,0,ref info))return Marshal.GetLastWin32Error();
            if(!SetupDiBuildDriverInfoList(set,ref info,2) || !SetupDiSelectBestCompatDrv(set,ref info))
                return 1168;
            if(Status(id)!=28)return 0;
            bool reboot;
            if(!DiInstallDevice(IntPtr.Zero,set,ref info,IntPtr.Zero,0,out reboot))return Marshal.GetLastWin32Error();
            return reboot?3010:0;
        }finally{SetupDiDestroyDeviceInfoList(set);}
    }
}
public partial class MonitorForm {
    bool repairing;
    internal static string RepairSummary(int code,int total,int fixedCount,int missing){
        if(code==1223)return "已取消修复";
        string result="复检 "+total+" 项  ·  正常 "+fixedCount+"  ·  仍异常 "+(total-fixedCount-missing)+(missing==0?"":"  ·  离线 "+missing);
        if(code==3010)return result+"  ·  保存工作后请自行重启";
        if(fixedCount!=total)result+=code==12029?"  ·  下载未通过，请检查网络或手动更新":"  ·  请查看设备属性或手动更新驱动";
        return result;
    }
    void QuickRepair(Item selected){
        if(controlBusy || Guard())return;
        var issues=(selected==null?catalog.Issues:new List<Item>{selected}).Where(x=>x.Error>0).ToList();
        var batch=issues.Where(x=>Maintenance.Plan(x)!="").Take(32).ToList();
        if(batch.Count==0){
            if(selected==null){ChangeFilter(3);query.Clear();ForceOverview();}
            string hint=issues.Count==0?"未发现需要修复的 Windows 设备错误":"此类问题需在设备属性中手动处理";
            if(selected==null)message=hint;else Note(hint);Invalidate();return;
        }
        string details=String.Join("\n",batch.Select(x=>Maintenance.Plan(x)+"   ·   "+TrimText(x.Name,29)));
        string msg=details+"\n\n仅处理以上 "+batch.Count+" 项，跳过 "+(issues.Count-batch.Count)+" 项。";
        if(batch.Any(x=>x.Error==28))msg+="\n将按硬件 ID 匹配本机和 Windows 更新中的驱动，安装后复检。";
        if(batch.Any(x=>x.Error!=28))msg+="\n重启设备可能短暂中断网络、蓝牙或输入。";
        msg+="\n需要管理员权限，不会自动重启电脑。继续吗？";
        if(MessageBox.Show(this,msg,"一键修复",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
        if(selected==null){ChangeFilter(3);query.Clear();}
        controlBusy=repairing=true;inventoryRevision++;message="正在修复 "+batch.Count+" 个设备，请稍候…";Note(message);
        ThreadPool.QueueUserWorkItem(delegate{
            int rc=1;
            try{rc=Maintenance.ExecuteBatch(batch);}catch(System.ComponentModel.Win32Exception e){rc=e.NativeErrorCode;}catch{}
            List<Node> list=null;int ok=0,missing=0;
            try{
                for(int n=0;n<5;n++){
                    list=Inventory.Scan();ok=missing=0;
                    foreach(var x in batch){
                        var node=list.FirstOrDefault(v=>v.Id==Maintenance.Target(x));
                        if(node==null)missing++;else if(node.Error==0)ok++;
                    }
                    if(ok==batch.Count || rc!=0)break;
                    Thread.Sleep(450);
                }
            }catch{list=null;}
            ReturnUI(delegate{
                controlBusy=repairing=false;
                message=list==null?"暂时无法复检，请刷新":RepairSummary(rc,batch.Count,ok,missing);
                if(list!=null){nodes=list;stamp=DateTime.Now.ToString("HH:mm:ss");Rebuild();}
                inventoryDue=0;Note(openId!="" && selected!=null && openId==selected.Id?message:"");
            });
        });
    }
}
}
