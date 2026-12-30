// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Collections.Generic;

internal sealed partial class Aurora {
    Preferences prefs;
    bool loading,editing,qualityChanged,profileChanged,fgChanged;
    readonly List<Action> translations=new List<Action>();
    static string T(string s){return I18n.T(s);}
    void Collect(DependencyObject parent){
        var tb=parent as TextBlock;
        var button=parent as Button;
        var element=parent as FrameworkElement;
        if(tb!=null){
            string text=tb.Text;
            if(I18n.Has(text))translations.Add(delegate{tb.Text=T(text);});
            return;
        }
        if(button!=null && button.Content is string) {
            string label=(string)button.Content;
            translations.Add(delegate{button.Content=T(label);});
        }
        if(element!=null && element.ToolTip is string){
            string tip=(string)element.ToolTip;
            translations.Add(delegate{element.ToolTip=T(tip);});
        }
        foreach(object child in LogicalTreeHelper.GetChildren(parent))
            if(child is DependencyObject)Collect((DependencyObject)child);
    }
    void UpdatePluginNote(){
        string label="";
        if(UI<CheckBox>("RedOtter").IsChecked==true){
            string route=session.PluginRoute();
            if(route=="")label=T("未检测到插件");
            else if(route=="mixed")label=T("检测到多个代理");
            else if(route=="winmm" && !String.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LARP_MFG_UNLOCKER_DLL")))
                label=T("外部 MFG 冲突");
            else label=route;
        }
        Text("PluginNote").Text=label;
    }
    void Language(string tag) {
        I18n.English=tag=="en";
        I18n.Traditional=tag=="zh-TW";
        foreach(var apply in translations)apply();
        UpdatePluginNote();
    }
    void ReadLanguage(){
        try{Language(session.Language());}
        catch(Exception ex){Language("en");Error(ex);}
    }
    ComboBox Box(string id){return UI<ComboBox>(id);}
    string Choice(string id){var item=Box(id).SelectedItem as ComboBoxItem;return item==null?"":(string)item.Tag;}
    void Pick(string id,string key){
        var box=Box(id);
        foreach(ComboBoxItem item in box.Items)if((string)item.Tag==key){box.SelectedItem=item;return;}
        box.SelectedIndex=box.Items.Add(new ComboBoxItem{Tag=key,Content=key});
    }
    void Fill(string id,string selected,params string[] values){
        var box=Box(id);box.Items.Clear();
        foreach(string value in values){
            string[] pair=value.Split('|');
            box.Items.Add(new ComboBoxItem{Tag=pair[0],Content=pair.Length==1?value:T(pair[1])});
        }
        Pick(id,selected);
    }
    void Populate() {
        loading=true;
        try {
            string lang=Choice("Language");
            if(lang=="")lang=prefs.Get("graphics.game","language","zh-CN");
            lang=Session.DisplayLanguage(lang);
            Language(lang);
            Fill("Language",lang,"zh-CN|简体中文","zh-TW|繁體中文","en|English");
            Fill("Resolution",Current("Resolution","display","resolution","match_monitor"),
                "match_monitor|跟随显示器","1280x720|1280 × 720","1664x936|1664 × 936","1920x1080|1920 × 1080","1920x1200|1920 × 1200",
                "2560x1080|2560 × 1080","2560x1440|2560 × 1440","2560x1600|2560 × 1600","3440x1440|3440 × 1440","3840x1600|3840 × 1600",
                "3840x2160|3840 × 2160","5120x1440|5120 × 1440","5120x2160|5120 × 2160");
            Fill("WindowMode",Current("WindowMode","display","window_mode","borderless"),
                "borderless|无边框","fullscreen|全屏","windowed|窗口");
            string vs=Current("Sync","display","vsync","false");
            Fill("Sync",vs=="true"||vs=="1"||vs=="on"?"true":"false","false|关闭","true|开启");
            Fill("Profile",Current("Profile","meta","profile","custom"),"custom|自定义","ps5_pro|PS5 Pro","series_x|Series X","series_s|Series S","low_spec_8gb|低显存 · 8 GB","high_end_pc|高性能 PC");
            GraphicsMenu();
            Fill("Quality",Current("Quality","graphics","upscaler_mode","quality"),"native|原生","ultra-quality|超高质量","quality|质量","balanced|平衡","perf|性能","ultra-perf|极致性能");
            Fill("Cap",Current("Cap","display","frame_rate","0"),"0|不限制","30","40","45","60","72","75","90","100","120","144","165","180","240");
            foreach(string id in new[]{"Blur","Dof"}){
                string key=id=="Blur"?"motion_blur":"depth_of_field";
                string value=Current(id,"graphics",key,"true");
                Fill(id,value=="false" || value=="off" || value=="0"?"false":"true","false|关闭","true|开启");
            }
            Availability();
        }finally{loading=false;}
    }
    string Current(string id,string section,string key,string fallback){
        return Choice(id)==""?prefs.Get(section,key,fallback):Choice(id);
    }
    CheckBox Rr {get{return UI<CheckBox>("OpenRR");}}
    internal static bool SupportedModel(string path){
        if(!File.Exists(path))return false;
        var v=System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
        if(v.FileMajorPart!=310)return false;
        return v.FileMinorPart==7 && v.FileBuildPart==128 ||
            v.FileMinorPart==9 && (v.FileBuildPart==0 || v.FileBuildPart==1 || v.FileBuildPart==16);
    }
    bool ChooseModel(){
        string file=Path.Combine(session.Root,@"bin\openrr\nvngx_dlssd.dll");
        if(SupportedModel(file) || (!File.Exists(file) && SupportedModel(Path.Combine(session.Root,@"bin\dlss\nvngx_dlssd.dll"))))return true;
        var picker=new Microsoft.Win32.OpenFileDialog {
            Title=T("导入自备的 nvngx_dlssd.dll（310.7.128、310.9.0、310.9.1 或 310.9.16）"),
            Filter="nvngx_dlssd.dll|nvngx_dlssd.dll",CheckFileExists=true
        };
        if(picker.ShowDialog(Window)!=true)return false;
        if(!SupportedModel(picker.FileName) || !String.Equals(Path.GetFileName(picker.FileName),"nvngx_dlssd.dll",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(T("不支持此文件，请选择兼容版本的 nvngx_dlssd.dll。"));
        if(File.Exists(file) && MessageBox.Show(Window,T("替换便携目录中的旧文件？")+"\n"+file,"OpenRR",
                MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return false;
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.Copy(picker.FileName,tmp);
            if(File.Exists(file))File.Replace(tmp,file,null);
            else File.Move(tmp,file);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
        return true;
    }
    void Availability(){
        Rr.IsEnabled=GraphicsOptions.Backend(Choice("Upscaler"))=="fsr";
        if(!Rr.IsEnabled)Rr.IsChecked=false;
        bool off=Choice("Upscaler")=="off";
        Box("Quality").IsEnabled=!off;
        if(off && Choice("Multiplier")!="off"){Pick("Multiplier","off");fgChanged=true;}
        Box("Frames").IsEnabled=!off;
        Box("Multiplier").IsEnabled=!off && Choice("Frames")!="off";
        Text("Advice").Text=Rr.IsChecked==true?T("OpenRR 接管重建和超分。预热或不可用时使用 FSR，按 F9 查看实际状态。"):off?T("启用超分后可开启帧生成，原生模式保留输出分辨率。"):
            Choice("Frames")=="mvfg"?T("MVFG 使用运动矢量生成中间帧。高倍数可能增加延迟和画面瑕疵。"):
            GraphicsOptions.MaxFactor(Choice("Frames"))==2?T("当前设备与引擎支持 2×。选择 MVFG 可使用更高倍数。"):
            Choice("Profile")=="ps5_pro"?T("PS5 Pro 使用高质量纹理、反射和水面。保存后可在首页确认。"):
            T("FSR 版本按显卡支持情况回退。XeSS 和 DLSS 首次使用时下载。");
    }
    static readonly string[] Fields={"Language","Resolution","WindowMode","Sync","Profile","Upscaler","Quality","Frames","Multiplier","Cap","Blur","Dof"};
    // Snapshot the last accepted draft. Declining one component must not lose
    // unrelated edits or write an uninstalled backend into the saved profile.
    Action undoSelection;
    void Remember(){
        var values=Array.ConvertAll(Fields,id=>Choice(id));
        bool fg=fgChanged,quality=qualityChanged,profile=profileChanged,rr=Rr.IsChecked==true;
        undoSelection=delegate{
            loading=true;
            try{
                for(int i=0;i<Fields.Length;i++){
                    if(Fields[i]=="Multiplier")Factors(values[i],false);
                    else Pick(Fields[i],values[i]);
                }
                Rr.IsChecked=rr;
                fgChanged=fg;qualityChanged=quality;profileChanged=profile;
                Availability();
            }finally{loading=false;}
        };
    }
    void CheckDraft(){
        try{
            string up=Choice("Upscaler");
            string fg=up=="off" || Choice("Multiplier")=="off"?"off":GraphicsOptions.Backend(Choice("Frames"));
            var optional=GraphicsOptions.Needed(up,fg);
            if(Rr.IsChecked==true)optional.Add("OpenNrRrRuntime.dll");
            if(up!="off"){
                var missing=CheckParts(session.Root,optional);
                if(missing.Count>0){PromptParts(missing);return;}
            }
            Remember();
        }catch(Exception ex){undoSelection();Error(ex);}
    }
    void InitSettings(){
        Collect(Window);
        Rr.Checked+=delegate{
            if(loading || !editing)return;
            try{
                if(!ChooseModel()){undoSelection();return;}
                Availability();
                CheckDraft();
            }catch(Exception ex){undoSelection();Error(ex);}
        };
        Rr.Unchecked+=delegate{if(!loading && editing){Availability();Remember();}};
        UI<CheckBox>("RedOtter").Checked+=delegate{UpdatePluginNote();};
        UI<CheckBox>("RedOtter").Unchecked+=delegate{UpdatePluginNote();};
        ReadLanguage();
        Btn("Settings").Click+=delegate{
            if(engine!=null || editing)return;
            try{
                prefs=new Preferences(session.Config);
                loading=true;
                foreach(string field in Fields)Box(field).Items.Clear();
                UI<CheckBox>("Diagnostics").IsChecked=session.Diagnostics;
                UI<CheckBox>("RedOtter").IsChecked=session.RedOtter;
                Rr.IsChecked=session.OpenRR;
                profileChanged=qualityChanged=fgChanged=false;
                Populate();
                editing=true;
                Remember();
                UI<Grid>("Main").IsEnabled=false;
                UI<Grid>("Options").Visibility=Visibility.Visible;
                Box("Language").Focus();
            }catch(Exception ex){Error(ex);}finally{loading=false;}
        };
        Btn("CancelOptions").Click+=delegate{HideOptions();};
        Btn("SaveOptions").Click+=delegate{try{SaveOptions();}catch(Exception ex){Error(ex);}};
        Box("Language").SelectionChanged+=delegate{if(!loading && editing){Populate();Remember();}};
        Box("Profile").SelectionChanged+=delegate{
            if(loading || !editing)return;
            loading=true;
            profileChanged=true;
            string profile=Choice("Profile");
            if(profile!="custom"){
                Pick("Upscaler","fsr");Pick("Frames","fsr");Factors("2x",true);
                Pick("Quality",profile=="series_x"||profile=="low_spec_8gb"?"quality":"balanced");
                fgChanged=qualityChanged=true;
            }
            Availability();loading=false;
            if(profile=="custom")Remember();else CheckDraft();
        };
        foreach(string id in new[]{"Sync","Cap","Blur","Dof","Resolution","WindowMode"})
            Box(id).SelectionChanged+=delegate{if(!loading && editing)Remember();};
        foreach(string id in new[]{"Upscaler","Quality","Frames","Multiplier"})Box(id).SelectionChanged+=delegate(object sender,SelectionChangedEventArgs e){
            if(loading || !editing)return;
            loading=true;
            qualityChanged=true;
            if(sender==Box("Frames"))Factors(Choice("Multiplier"),true);
            if(sender==Box("Frames") || sender==Box("Multiplier"))fgChanged=true;
            Availability();loading=false;
            if(sender==Box("Quality") || (sender==Box("Multiplier") && Choice("Multiplier")=="off"))Remember();else CheckDraft();
        };
    }
    void SaveOptions(){
        if(!editing || engine!=null || download!=null || UI<Grid>("Setup").Visibility==Visibility.Visible)return;
        string profile=Choice("Profile");
        if(profileChanged && profile!="custom")prefs.Profile(profile);
        string mode=Choice("Quality"),sr=Choice("Upscaler"),choice=Choice("Frames");
        string up=sr=="fsr3"||sr=="fsr4"?"fsr":sr;
        string backend=GraphicsOptions.Backend(choice);
        string fg=Choice("Multiplier");
        if(profileChanged || qualityChanged) {
            if(profile=="custom" || up!=prefs.Get("graphics","upscaler","fsr") ||
                mode!=prefs.Get("graphics","upscaler_mode","quality") || fg!=prefs.Get("graphics","fg_multiplier","off") ||
                (fgChanged && backend!=prefs.Get("graphics","fg_backend","off")))
                prefs.Set("meta","profile","custom");
            prefs.Set("graphics","upscaler",up);
            prefs.Set("graphics","upscaler_mode",mode);
            if(fgChanged){
                prefs.Set("graphics","fg_backend",backend);
                prefs.Set("graphics","fg_multiplier",fg);
            }
        }
        prefs.Set("graphics.game","language",Choice("Language"));
        prefs.Set("display","resolution",Choice("Resolution"));
        prefs.Set("display","window_mode",Choice("WindowMode"));
        prefs.Raw("display","vsync",Choice("Sync"));
        int cap;
        if(Int32.TryParse(Choice("Cap"),out cap) && cap>=0 && cap<=1000)prefs.Raw("display","frame_rate",cap.ToString());
        prefs.Raw("graphics","motion_blur",Choice("Blur"));
        prefs.Raw("graphics","depth_of_field",Choice("Dof"));
        prefs.Save();
        bool oldDiag=session.Diagnostics,oldPlugin=session.RedOtter,oldRr=session.OpenRR;
        session.OpenRR=Rr.IsChecked==true && up=="fsr";
        session.Diagnostics=UI<CheckBox>("Diagnostics").IsChecked==true;
        session.RedOtter=UI<CheckBox>("RedOtter").IsChecked==true;
        string oldSr=session.FsrSr,oldFg=session.FsrFg;
        session.FsrSr=GraphicsOptions.Major(sr);
        session.FsrFg=GraphicsOptions.Major(choice);
        try{session.Save();}catch{session.OpenRR=oldRr;session.Diagnostics=oldDiag;session.RedOtter=oldPlugin;session.FsrSr=oldSr;session.FsrFg=oldFg;throw;}
        HideOptions();
        if(needsSetup)ShowSetup();
    }
    void HideOptions(){
        editing=false;UI<Grid>("Options").Visibility=Visibility.Collapsed;
        UI<Grid>("Main").IsEnabled=true;
        ReadLanguage();Refresh();Btn("Settings").Focus();
    }
}
