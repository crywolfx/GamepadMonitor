using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace PadWatch {
internal enum Command { Properties, Driver, Restart, Enable, Disable, Scan, Settings, Optional, Recheck, Copy, More, Back, Sound, Jump, Quick, Specific, Catalog }
internal static partial class Maintenance {
    [StructLayout(LayoutKind.Sequential)]
    struct DevInfo {internal int Size;internal Guid ClassGuid;internal uint Instance;internal UIntPtr Reserved;}
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("setupapi.dll",SetLastError=true)]static extern IntPtr SetupDiCreateDeviceInfoList(IntPtr guid,IntPtr owner);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("setupapi.dll",SetLastError=true,CharSet=CharSet.Unicode)]static extern bool SetupDiOpenDeviceInfoW(IntPtr set,string id,IntPtr parent,uint flags,ref DevInfo info);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("setupapi.dll")]static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("newdev.dll",SetLastError=true)]static extern bool DiShowUpdateDevice(IntPtr window,IntPtr set,ref DevInfo info,uint flags,out bool reboot);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("devmgr.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern void DeviceProperties_RunDLLW(IntPtr owner,IntPtr module,string args,int show);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]static extern int CM_Locate_DevNodeW(out uint dev,string id,uint flags);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("cfgmgr32.dll")]static extern int CM_Get_DevNode_Status(out uint status,out uint problem,uint dev,uint flags);
    internal static bool Valid(string id){
        return !String.IsNullOrEmpty(id) && id.Length<512 && id.IndexOf('\\')>0 && !id.EndsWith("\\") &&
            !id.StartsWith("/") && !id.StartsWith("-") && !id.Any(c=>char.IsControl(c)||c=='"'||c=='/');
    }
    internal static int Status(string id){
        uint dev,flags,problem;
        if(!Valid(id) || CM_Locate_DevNodeW(out dev,id,0)!=0 || CM_Get_DevNode_Status(out flags,out problem,dev,0)!=0)return -1;
        return (int)problem;
    }
    internal static string Target(Item x){return x.Route==1?x.Key:x.Id;}
    internal static bool CanCycle(Item x){
        return Valid(Target(x)) && new[]{"Bluetooth","Camera","Image","Printer","MEDIA","Net","AudioEndpoint"}.Contains(x.Class);
    }
    internal static bool CanEnable(Item x){
        return x.Error==22 && Valid(Target(x)) && (CanCycle(x) || new[]{"Mouse","Keyboard","HIDClass","Monitor","PrintQueue","WPD"}.Contains(x.Class));
    }
    internal static Command Primary(Item x){
        if(CanEnable(x))return Command.Enable;
        if(x.Error==10 || x.Error==43 || x.Error==14)return CanCycle(x) && x.Error!=14?Command.Restart:Command.Properties;
        if(x.Error==28 || x.Error==31 || x.Error==39 || x.Error==18 || x.Error==1)return Command.Driver;
        if(x.Error!=0)return Command.Properties;
        if(x.Route>0)return Command.Jump;
        return Command.Settings;
    }
    internal static string Caption(Command c,Item x){
        switch(c){
            case Command.Properties:return "设备属性";
            case Command.Catalog:return "复制微软目录链接";
            case Command.Quick:return "一键修复";
            case Command.Specific:return Specific(x,false);
            case Command.Driver:return "更新驱动";
            case Command.Restart:return "重启设备";
            case Command.Enable:return "启用设备";
            case Command.Disable:return "禁用设备";
            case Command.Scan:return "扫描硬件";
            case Command.Optional:return "可选驱动更新";
            case Command.Copy:return "复制诊断";
            case Command.Recheck:return "重新检测";
            case Command.More:return "管理与修复";
            case Command.Back:return "返回控制";
            case Command.Sound:return "音频通道";
            case Command.Jump:return x.Route==1?"手柄与映射":"键鼠宏";
            default:
                switch(x.Kind){
                    case "手柄":return "游戏控制器";case "鼠标":return "鼠标设置";case "键盘":return "键盘设置";
                    case "蓝牙":return "蓝牙设置";case "网络":return "网络设置";
                    case "存储":return "磁盘管理";case "打印":return "打印设置";
                    case "影像":return "访问权限";case "显示器":case "显卡":return "显示设置";
                    default:return x.Audio?"声音设置":"设备管理器";
                }
        }
    }
    static void OpenSystem(string file,string args=""){
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,file),args){UseShellExecute=true});
    }
    internal static string Specific(Item x,bool uri){
        switch(x.Kind){
            case "存储":return uri?"storagesense":"容量与清理";
            case "蓝牙":return uri?"connecteddevices":"配对与已连接设备";
            case "影像":return uri?"camera":"相机画面";
            case "网络":
                bool wifi=x.Name.IndexOf("wi-fi",StringComparison.OrdinalIgnoreCase)>=0 || x.Name.IndexOf("wifi",StringComparison.OrdinalIgnoreCase)>=0 || x.Name.Contains("无线");
                return wifi?(uri?"network-wifi":"无线网络"):(uri?"network-advancedsettings":"高级网络设置");
            case "显示器":case "显卡":return uri?"display-advanced":"分辨率与刷新率";
            default:return "";
        }
    }
    internal static void OpenSettings(Item x,bool optional){
        string uri="";
        if(optional)uri="windowsupdate-optionalupdates";
        else switch(x.Kind){
            case "手柄":OpenSystem("control.exe","joy.cpl");return;
            case "鼠标":uri="mousetouchpad";break;
            case "键盘":OpenSystem("control.exe","keyboard");return;
            case "蓝牙":uri="bluetooth";break;
            case "网络":uri="network-status";break;
            case "存储":OpenSystem("diskmgmt.msc");return;
            case "打印":uri="printers";break;
            case "影像":uri="privacy-webcam";break;
            case "显示器":case "显卡":uri="display";break;
            default:if(x.Audio)uri="sound";else{OpenSystem("devmgmt.msc");return;}break;
        }
        Process.Start(new ProcessStartInfo("ms-settings:"+uri){UseShellExecute=true});
    }
    internal static void Properties(IntPtr hwnd,string id){
        if(Status(id)<0)throw new InvalidOperationException("找不到该设备。请重新检测。");
        DeviceProperties_RunDLLW(hwnd,IntPtr.Zero,"/DeviceId "+(id.Contains(" ")?"\""+id+"\"":id),1);
    }
    // A dedicated update wizard instance never initializes SDL, macros or the tray.
    internal static int DriverEntry(string[] args){
        if(args.Length==2 && args[0]=="--repair")return RepairEntry(args[1]);
        if(args.Length!=2 || args[0]!="--update-driver")return 87;
        try{
            string id=Encoding.Unicode.GetString(Convert.FromBase64String(args[1]));
            if(Status(id)<0)return 1167;
            IntPtr set=SetupDiCreateDeviceInfoList(IntPtr.Zero,IntPtr.Zero);
            if(set==new IntPtr(-1))return Marshal.GetLastWin32Error();
            try{
                DevInfo info=new DevInfo{Size=Marshal.SizeOf(typeof(DevInfo))};
                if(!SetupDiOpenDeviceInfoW(set,id,IntPtr.Zero,0,ref info))return Marshal.GetLastWin32Error();
                bool reboot;
                if(!DiShowUpdateDevice(IntPtr.Zero,set,ref info,0,out reboot))return Marshal.GetLastWin32Error();
                if(reboot){
                    MessageBox.Show("驱动更新需要重启电脑。请保存工作后自行重启。","星枢 ORBIT");
                    return 3010;
                }
                return 0;
            }finally{SetupDiDestroyDeviceInfoList(set);}
        }catch(Exception){return 87;}
    }
    internal static string Arguments(Command op,string id){
        if(!Valid(id))throw new ArgumentException("设备标识无效。");
        string arg=" \""+id+"\"";
        switch(op){
            case Command.Enable:return "/enable-device"+arg;
            case Command.Disable:return "/disable-device"+arg;
            case Command.Restart:return "/restart-device"+arg;
            case Command.Scan:return "/scan-devices /instanceid"+arg;
            case Command.Driver:return "--update-driver "+Convert.ToBase64String(Encoding.Unicode.GetBytes(id));
            default:throw new ArgumentException("无效操作");
        }
    }
    internal static string Warning(Command op,Item x){
        string impact=op==Command.Driver?"将打开此设备的 Windows 驱动更新向导。请在向导内选择驱动，更新可能暂时中断设备。":
          op==Command.Scan?"Windows 将扫描该设备下的硬件变化，可能配置新发现的设备。":
          op==Command.Enable?"Windows 将重新启用这个设备。":
          op==Command.Disable?"禁用后设备将不可用，直到你手动重新启用。":"操作期间设备及关联连接会暂时中断。";
        if(x.Class=="Net" || x.Class=="Bluetooth")impact+="\n可能断开网络、远程会话或无线键鼠。请确保有其他操作方式。";
        return x.Name+"\n"+Target(x)+"\n\n"+impact+"\n\n需要管理员权限。是否继续？";
    }
    internal static int Run(Command op,Item x){
        string id=Target(x);
        if((op==Command.Restart || op==Command.Disable) && !CanCycle(x))return 5;
        if(op==Command.Enable && !CanEnable(x))return 5;
        if(Status(id)<0)return 1167;
        string file=op==Command.Driver?Application.ExecutablePath:Path.Combine(Environment.SystemDirectory,"pnputil.exe");
        var start=new ProcessStartInfo(file,Arguments(op,id)){WorkingDirectory=Environment.SystemDirectory,UseShellExecute=true,Verb="runas",WindowStyle=op==Command.Driver?ProcessWindowStyle.Normal:ProcessWindowStyle.Hidden};
        using(var child=Process.Start(start)){
            if(child==null)return 1;
            child.WaitForExit();return child.ExitCode;
        }
    }
    internal static string Result(Command op,int code,int before,int after){
        if(code==1223)return "已取消操作";
        if(code==3010 || after==14)return "请保存工作后自行重启电脑，再重新检测";
        if(code!=0)return "操作未完成 · 返回码 "+code+"，请检查权限或设备属性";
        if(after<0)return "暂未找到该设备，无法确认结果";
        if(op==Command.Disable && after==22)return "设备已禁用，可在此重新启用";
        if(op==Command.Disable)return "未能确认已禁用，请查看设备属性";
        if(after!=0)return "重新检测仍报告代码 "+after+"，请查看设备属性或更新驱动";
        return before>0?"复检通过 · Windows 已不再报告该错误":"操作完成 · Windows 未报告错误";
    }
}
}
