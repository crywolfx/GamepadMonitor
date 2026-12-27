using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
namespace PadWatch {
public partial class MonitorForm {
    sealed class Edit {
        internal string Label;
        internal bool Draft;
        internal Action<bool,Action<bool>> Run;
    }
    readonly List<Edit> past=new List<Edit>(),future=new List<Edit>();
    bool configLocked,replaying;
    Edit failed;
    int journalVersion;
    string lockPath=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"orbit-lock.txt");
    string feedback="";
    long feedbackUntil;
    bool Occupied {get{return controlBusy || busy || replaying || dragMode!=0;}}
    void JournalChanged(){journalVersion++;controlEpoch++;Invalidate();}
    void Say(string text){
        feedback=text;feedbackUntil=clock.ElapsedMilliseconds+3100;JournalChanged();
    }
    bool Guard(){
        if(replaying || controlBusy){Say("请等待当前操作完成");return true;}
        if(!configLocked)return false;
        Say("配置已锁定，请先解锁");return true;
    }
    void InitGuard(ContextMenuStrip menu){
        ReadLock();
        var item=menu.Items.Add("锁定配置",null,delegate{RestoreWindow();ToggleGuard();});
        menu.Opening+=delegate{item.Text=configLocked?"解锁配置…":"锁定配置";item.Enabled=!Occupied;};
    }
    internal static bool LockedFile(string path){
        try{return File.Exists(path) && File.ReadAllText(path).Trim()!="0";}
        catch{return true;}
    }
    void ReadLock(){configLocked=LockedFile(lockPath);}
    void SaveLock(bool value){
        string tmp=lockPath+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(tmp,value?"1":"0");
            if(File.Exists(lockPath))File.Replace(tmp,lockPath,null);else File.Move(tmp,lockPath);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
        configLocked=value;
        if(value){localSource=-1;CancelDrag();StopStream();ResetEntry();}
        Say(value?"配置已锁定，监测仍在运行":"已解锁配置");
    }
    void ToggleGuard(){
        if(Occupied){Say("请先完成当前操作");return;}
        if(configLocked && MessageBox.Show(this,"解锁后可修改映射、宏、设备参数和驱动设置。","解锁配置",MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.OK)return;
        try{SaveLock(!configLocked);}catch{Say("无法保存锁定状态，请检查目录权限");}
    }
    void Record(string label,Action<bool,Action<bool>> action,bool draftOnly=false){
        if(replaying || configLocked)return;
        past.Add(new Edit{Label=label,Run=action,Draft=draftOnly});
        if(past.Count>50)past.RemoveAt(0);
        future.Clear();failed=null;JournalChanged();
    }
    void Remember(string label,Action<bool> action,bool draftOnly=false){
        Record(label,delegate(bool redo,Action<bool> done){action(redo);done(true);},draftOnly);
    }
    void ForgetDraft(){
        past.RemoveAll(e=>e.Draft);future.RemoveAll(e=>e.Draft);JournalChanged();
    }
    void Step(bool redo,int count=1){
        if(Guard() || Occupied)return;
        var source=redo?future:past;var dest=redo?past:future;
        if(source.Count==0){Say(redo?"没有可重做的操作":"没有可撤销的操作");return;}
        var change=source.Last();replaying=true;
        Action<bool> finish=delegate(bool ok){
            replaying=false;
            if(!ok){failed=change;Say("未完成，请检查设备连接或当前设置");return;}
            failed=null;
            if(source.Remove(change))dest.Add(change);
            if(count>1 && source.Count>0){Step(redo,count-1);return;}
            Say((redo?"已重做 · ":"已撤销 · ")+change.Label);
        };
        try{change.Run(redo,finish);}
        catch(Exception ex){failed=change;replaying=false;Say("未完成 · "+TrimText(ex.Message,18));}
    }
    void HistoryMenu(){
        var menu=new ContextMenuStrip{ShowImageMargin=false};
        foreach(bool redo in new[]{false,true}){
            var list=redo?future:past;
            if(redo)menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add((redo?"可重做":"可撤销")+"   "+list.Count+" 步").Enabled=false;
            int index=0;
            foreach(var entry in list.AsEnumerable().Reverse().Take(8)){
                int n=++index;
                var item=menu.Items.Add((redo?"重做 ":"撤销 ")+n+" 步   ·   "+entry.Label.Replace("&","&&"));
                item.Enabled=!Occupied && !configLocked;
                if(item.Enabled)item.Click+=delegate{
                    if(n==1 || MessageBox.Show(this,"将依次"+(redo?"重做":"撤销")+n+" 步，遇到无法恢复的设置会停止。","操作记录",
                        MessageBoxButtons.OKCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.OK)Step(redo,n);
                };
            }
            if(failed!=null && list.LastOrDefault()==failed && !configLocked && !Occupied)
                menu.Items.Add("跳过失败的记录（不修改设备）",null,delegate{list.Remove(failed);failed=null;JournalChanged();});
        }
        menu.Closed+=delegate{BeginInvoke((Action)delegate{menu.Dispose();});};
        menu.Show(this,new System.Drawing.Point((int)((Rail+190)*zoom),(int)(46*zoom)));
    }
    void DraftEdit(byte[] before,string oldName,string label){
        if(before==null || draft==null || draft.SequenceEqual(before))return;
        var after=(byte[])draft.Clone();string name=loaded;var owner=profile;
        Remember(label,delegate(bool redo){
            if(!editing || profile!=owner)throw new InvalidOperationException("草稿已切换");
            ResetEntry();draft=(byte[])(redo?after:before).Clone();loaded=redo?name:oldName;
            notice=(redo?"已重做":"已撤销")+" · "+label+"，写入手柄后生效。";
        },true);
    }
    void SaveMacros(List<Macro> next,string path){
        if(engine.Enabled)engine.Disable();
        Macro.Save(path,next);macros=next;
        macroPage=Math.Min(macroPage,Math.Max(0,(next.Count-1)/4));
        macroNote="已保存到本机 · 点击「启用宏」生效";
    }
    void CommitMacros(List<Macro> next,string label,string path){
        if(Guard())return;
        var before=macros;SaveMacros(next,path);
        Remember(label,redo=>SaveMacros(redo?next:before,path));
    }
    // Read the actual value immediately before changing it. A later external
    // change or disconnected device must not be overwritten by undo.
    void Tune(Item row,int channel,int requested,bool mute){
        if(Guard() || controlBusy)return;
        bool mouse=row.Kind=="鼠标",speed=HasSpeed(row),display=HasBrightness(row);
        bool sound=!speed && !display;
        string target=sound?row.Endpoints[channel].Id:row.Id;
        string name=sound?row.Endpoints[channel].Role+(mute?"静音":"音量"):display?"屏幕亮度":
            mouse?(channel==0?"指针速度":"滚轮步长"):(channel==0?"重复速度":"重复延迟");
        Func<int,int> access=delegate(int value){
            if(sound){
                int actual=-1;
                AudioInfo.Adjust(target,mute && value>=0?0:1000,value==1,mute?-1:value,
                    (level,muted)=>actual=mute?(muted?1:0):level);
                return actual;
            }
            if(display)return DeviceControls.Brightness(target,0,value);
            return channel==0?DeviceControls.Speed(mouse,0,value):DeviceControls.Secondary(mouse,value);
        };
        ApplyTuning(row,channel,requested,access,name,sound);
    }
    void ApplyTuning(Item row,int channel,int requested,Func<int,int> access,string name,bool sound){
        if(Guard())return;
        bool speed=HasSpeed(row),mouse=row.Kind=="鼠标";
        Action<int> show=delegate(int value){
            if(openId!=row.Id || sound)return;
            if(channel==0)settingValue=value;else secondaryValue=value;
        };
        int before=-1,after=-1;
        Schedule(row,delegate{
            before=access(-1);
            if(before<0 || speed && channel==1 && mouse && before>12)throw new InvalidOperationException("原设置超出范围，请用系统设置调整");
            after=access(requested);
            if(after<0)throw new InvalidOperationException("未能确认设备读数");
            return name+"已调整"+(speed?" · 适用于全部"+row.Kind:"");
        },sound,delegate(bool ok){
            if(!ok)return;
            show(after);
            if(before==after)return;
            Record(TrimText(row.Name,10)+" · "+name+"  "+before+" → "+after,delegate(bool redo,Action<bool> done){
                int expected=redo?before:after,value=redo?after:before,actual=-1;
                Schedule(row,delegate{
                    actual=access(-1);
                    if(actual!=expected)throw new InvalidOperationException("设置已在其他位置改变，已停止覆盖");
                    actual=access(value);
                    if(actual!=value)throw new InvalidOperationException("设备未确认目标值");
                    return name+"已恢复";
                },sound,delegate(bool success){if(actual>=0)show(actual);done(success);});
            });
        });
    }
}
}
