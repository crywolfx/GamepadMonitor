using System;
using System.Drawing;
using System.Linq;
namespace PadWatch {
public partial class MonitorForm {
    static string PanelTitle(Item x){
        if(x.Error>0)return "故障诊断   /   代码 "+x.Error;
        if(x.Audio)return x.Endpoints.Count>1?"耳机与麦克风   /   独立混音":"音频通道   /   音量与静音";
        switch(x.Kind){
            case "手柄":return "手柄   /   按键与映射";
            case "鼠标":return "鼠标   /   指针与滚动";
            case "键盘":return "键盘   /   重复与延迟";
            case "显示器":return "显示器   /   环境亮度";
            case "存储":return "存储   /   容量与分区";
            case "网络":return "网络   /   连接管理";
            case "蓝牙":return "蓝牙   /   配对与连接";
            case "影像":return "摄像头   /   图像与权限";
            default:return x.Kind+"   /   设备控制";
        }
    }
    static int Minimum(Item r,int ch){return r.Kind=="鼠标" && ch==0?1:0;}
    static int Maximum(Item r,int ch){return r.Kind=="鼠标"?(ch==0?20:12):r.Kind=="键盘"?(ch==0?31:3):100;}
    static int SliderValue(Item row,int ch,int x){
        int lo=Minimum(row,ch),hi=Maximum(row,ch);
        return lo+(int)Math.Round(Math.Max(0,Math.Min(1,(x-481)/248.0))*(hi-lo));
    }
    static string SliderTarget(Item r,int ch){
        return HasSpeed(r)||HasBrightness(r)?r.Kind:r.Endpoints[ch].Id;
    }
    int ReadValue(Item r,int ch){return HasSpeed(r)||HasBrightness(r)?ch==0?settingValue:secondaryValue:r.Endpoints[ch].Volume;}
    void SetValue(Item row,int ch,int value){
        if(controlBusy || row.Error!=0 || ch>=ControlCount(row) || ReadValue(row,ch)<0 || value<Minimum(row,ch) || value>Maximum(row,ch))return;
        if(HasSpeed(row) || HasBrightness(row)){
            Schedule(row,delegate{
                int actual=HasBrightness(row)?DeviceControls.Brightness(row.Id,0,value):
                    ch==0?DeviceControls.Speed(row.Kind=="鼠标",0,value):DeviceControls.Secondary(row.Kind=="鼠标",value);
                ReturnUI(delegate{if(openId==row.Id){if(ch==0)settingValue=actual;else secondaryValue=actual;}});
                if(actual<0)return "无法确认亮度，请检查显示器 DDC/CI。";
                return HasBrightness(row)?"已读取显示器亮度 · "+actual+"%":"Windows 已应用到所有"+row.Kind+"。";
            },false);
        }else{
            string endpoint=row.Endpoints[ch].Id;
            Schedule(row,()=>AudioInfo.Adjust(endpoint,1000,false,value),true);
        }
    }
    static string ValueLabel(Item r,int i,int v){
        if(v<0)return r.Kind=="鼠标" && i==1?"整页":"—";
        if(r.Kind=="鼠标")return i==0?v+" / 20":v+" 行";
        if(r.Kind=="键盘")return i==0?v+" / 31":(v+1)*250+" ms";
        return v+"%";
    }
    void DrawDeviceSettings(Art a,Item r){
        int count=ControlCount(r);
        bool input=HasSpeed(r),display=HasBrightness(r);
        for(int i=0;i<count;i++){
            int y=208+60*i,h=480+i*3;
            Node ep=input || display?null:r.Endpoints[i];
            bool dragging=dragMode==2+i;
            int value=dragging?dragValue:ReadValue(r,i),lo=Minimum(r,i),hi=Maximum(r,i);
            bool disabled=value<0 || controlBusy;
            string name=display?"屏幕亮度":r.Kind=="键盘"?i==0?"重复速度":"重复延迟":r.Kind=="鼠标"?i==0?"指针速度":"滚轮步长":(ep.Default?"默认":"")+ep.Role;
            int hue=display?Orange:input?Blue:i==1?0xc1acff:Jade;
            a.Text(name,474,y+13,14,White,true);
            a.Num(ValueLabel(r,i,value),639,y+13,14,disabled?Muted:hue,true,2);
            foreach(int k in new[]{0,1}){
                int x=655+50*k;a.Box(x,y,42,26,7,hover==h+k?0x334960:0x223149);
                a.Text(k==0?"−":"＋",x+21,y+13,14,disabled?Muted:White,true,1);
            }
            float pos=248*Math.Min(1,Math.Max(0,(value-lo)/(float)(hi-lo)));
            a.Box(481,y+38,248,6,3,0x334258);
            if(value>=0){
                a.Box(481,y+38,pos,6,3,hue);
                a.Dot(481+pos,y+41,dragging || hover==495+i?8:6,hue,Back,1);
                a.Dot(481+pos,y+41,2,Panel);
            }
            if(ep!=null)PanelButton(a,h+2,ep.Muted?"取消静音":"静音",761,y+7,107,ep.Muted,false,disabled);
            else a.Text(display?"DDC/CI":r.Kind=="键盘"?i==0?"慢 → 快":"短 → 长":i==0?"慢 → 快":"每次滚动",816,y+25,13,Sub,false,1);
        }
        if(display){
            for(int i=0;i<3;i++)PanelButton(a,487+i,new[]{"夜间  25%","办公  55%","明亮  85%"}[i],473+i*134,271,126,false,false,settingValue<0 || controlBusy);
        }else if(count==0 && r.Route==1){
            var s=a.g.Save();a.g.TranslateTransform(563,264);a.g.ScaleTransform(.46f,.46f);a.Controller(0,0,new Pad());a.g.Restore(s);
            a.Text("输入测试与按键映射",669,236,15,White,true);
            a.Text("进入手柄页查看实时按键",669,266,13,Sub);
            a.Text("支持的型号可编辑板载配置",669,291,13,Sub);
        }else if(count==0){
            string detail=r.Kind=="存储"?"查看磁盘分区、可用容量和存储清理选项。":r.Kind=="影像"?"调节相机画面或管理应用访问权限。":
                r.Kind=="蓝牙"?"配对外设或管理已有蓝牙连接。":r.Kind=="网络"?"管理网络连接、适配器和网络属性。":
                r.Kind=="打印"?"管理打印队列、默认打印机和打印首选项。":r.Why;
            a.Text(FitDesk(a,detail,390,14),473,231,14,White);
            a.Text(FitDesk(a,r.Source!=""?r.Source:r.Class+"   ·   "+r.Link,390,14),473,268,14,Sub);
        }else if(count==1)a.Text(FitDesk(a,r.Why,390,14),473,285,14,Sub);
        string hint=dragMode>=2?"松开应用更改，按 Esc 取消。":input?"Windows 全局设置，影响所有"+r.Kind+"。":display?"拖动调节亮度，或选择环境预设。":
            r.Audio && count>0?"拖动滑块设置音量，静音开关独立生效。":r.Receiver?"接收器接入，等待设备唤醒。":"快捷操作";
        a.Text(r.Low?"电量偏低，请及时充电。":hint,473,329,13,r.Low?Orange:Muted);
    }
}
}
