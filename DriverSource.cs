using System;
using System.Collections.Generic;
using System.Linq;
namespace PadWatch {
// Let Windows Update choose applicable signed drivers. No custom installers or package URLs.
internal static class DriverSource {
    static readonly string[][] names={
        new[]{@"ACPI\AMDI0052","AMD 系统配置包"},
        new[]{@"ACPI\AMDI0101","AMD 3D V-Cache 性能优化"},
        new[]{@"ACPI\AMDI0204","AMD 应用兼容性数据库"},
        new[]{@"PCI\VEN_1022&DEV_1649","AMD PSP 安全处理器"},
        new[]{@"PCI\VEN_10EC&DEV_8922&SUBSYS_892210EC","Realtek 8922AE Wi-Fi 7"}
    };
    internal static string Description(string id){
        if(!Maintenance.Valid(id))return "";
        string key=id.Substring(0,id.LastIndexOf('\\'));
        var pair=names.FirstOrDefault(d=>key.Equals(d[0],StringComparison.OrdinalIgnoreCase) ||
            d[0].StartsWith("PCI") && key.StartsWith(d[0]+"&",StringComparison.OrdinalIgnoreCase));
        return pair==null?"":pair[1];
    }
    // Only the model ID goes into a catalog search, never an instance suffix.
    internal static string Model(string id){
        if(!Maintenance.Valid(id))return "";
        string key=id.Substring(0,id.LastIndexOf('\\')).ToUpperInvariant();
        var pair=names.FirstOrDefault(d=>key.Equals(d[0],StringComparison.OrdinalIgnoreCase) ||
            d[0].StartsWith("PCI") && key.StartsWith(d[0]+"&",StringComparison.OrdinalIgnoreCase));
        if(pair!=null)return pair[0];
        var m=System.Text.RegularExpressions.Regex.Match(key,@"^(PCI\\VEN_[0-9A-F]{4}&DEV_[0-9A-F]{4}|USB\\VID_[0-9A-F]{4}&PID_[0-9A-F]{4}|ACPI\\[A-Z0-9]{6,9})(?:&|$)");
        return m.Success?m.Groups[1].Value:"";
    }
    internal static bool Unique(string target,string hardwareId,List<Node> nodes){
        if(String.IsNullOrWhiteSpace(hardwareId) || !Maintenance.Valid(target))return false;
        var hits=nodes.Where(n=>n.Hardware.Contains(hardwareId,StringComparer.OrdinalIgnoreCase)).Take(2).ToList();
        return hits.Count==1 && hits[0].Id==target && hits[0].Error==28;
    }
    static dynamic Create(string type){return Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update."+type,true));}
    internal static int Update(List<Item> pending){
        if(pending.Count==0)return 0;
        dynamic session=Create("Session");
        session.ClientApplicationID="ORBIT Device Repair";
        dynamic result=session.CreateUpdateSearcher().Search("IsInstalled=0 and IsHidden=0 and Type='Driver'");
        var nodes=Inventory.ScanCore(true);
        dynamic list=Create("UpdateColl");
        var selected=new Dictionary<string,object>();
        foreach(var row in pending){
            dynamic best=null;
            foreach(dynamic candidate in result.Updates){
                string hw=(string)candidate.DriverHardwareID;
                // Interactive-capable updates can still install silently. Disallow
                // license prompts and let ForceQuiet reject any required dialog.
                if(!Unique(row.Id,hw,nodes) || !candidate.EulaAccepted || candidate.IsBeta)continue;
                if(best==null || (DateTime)candidate.DriverVerDate>(DateTime)best.DriverVerDate)best=candidate;
            }
            if(best!=null){list.Add(best);selected.Add(row.Id,best);}
        }
        if(selected.Count==0)return 1168;
        dynamic download=session.CreateUpdateDownloader();download.Updates=list;download.Download();
        dynamic ready=Create("UpdateColl");
        nodes=Inventory.ScanCore(true);
        foreach(var entry in selected){
            dynamic update=entry.Value;
            if(update.IsDownloaded && Unique(entry.Key,(string)update.DriverHardwareID,nodes))ready.Add(update);
        }
        if(ready.Count==0)return 12029;
        dynamic installer=session.CreateUpdateInstaller();
        if(installer.RebootRequiredBeforeInstallation)return 3010;
        installer.Updates=ready;installer.AllowSourcePrompts=false;installer.ForceQuiet=true;
        dynamic done=installer.Install();
        return done.RebootRequired?3010:(int)done.ResultCode==2?0:1;
    }
}
}
