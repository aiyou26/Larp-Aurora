// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Controls;

internal static class GraphicsOptions {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Device {
        public uint Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Description;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] public string Key;
    }
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string unused,uint index,ref Device device,uint flags);
    internal static readonly bool Nvidia=FindDevice("VEN_10DE"), Arc=FindDevice("Intel(R) Arc");
    static bool FindDevice(string token){
        for(uint i=0;i<128;i++){
            Device dev=new Device{Size=(uint)Marshal.SizeOf(typeof(Device))};
            if(!EnumDisplayDevices(null,i,ref dev,0))break;
            if((dev.Id+" "+dev.Description).IndexOf(token,StringComparison.OrdinalIgnoreCase)>=0)return true;
        }
        return false;
    }
    public static string Major(string choice){
        if(choice=="fsr3" || choice=="fsr3:2x")return "3";
        if(choice=="fsr4" || choice=="fsr4:2x")return "4";
        return "auto";
    }
    public static string FsrName(string major){return major=="3"?"fsr3":major=="4"?"fsr4":"fsr";}
    public static string Backend(string engine){
        return engine=="fsr3" || engine=="fsr4"?"fsr":engine;
    }
    public static int MaxFactor(string engine){
        if(engine=="mvfg")return 6;
        if(engine=="xess" && Arc)return 4;
        return engine=="off"?1:2;
    }
    public static List<string> Needed(Preferences prefs){
        string up=prefs.Get("graphics","upscaler","fsr");
        string fg=prefs.Get("graphics","fg_multiplier",prefs.Get("graphics","frame_generation","off"))=="off"
            ?"off":prefs.Get("graphics","fg_backend","off");
        return Needed(up,fg);
    }
    public static List<string> Needed(string up,string fg){
        var list=new List<string>();
        if(up=="xess")list.Add("libxess.dll");
        if(fg=="xess"){list.Add("libxess_fg.dll");list.Add("libxell.dll");}
        if(Nvidia && up=="dlss")list.Add("nvngx_dlss.dll");
        if(Nvidia && fg=="dlss_ngx")list.Add("nvngx_dlssg.dll");
        return list;
    }
}

internal sealed partial class Aurora {
    void GraphicsMenu(){
        string up=Current("Upscaler","graphics","upscaler","fsr");
        if(Choice("Upscaler")=="" && up=="fsr")up=GraphicsOptions.FsrName(session.FsrSr);
        Fill("Upscaler",up,"fsr|AMD FSR · 自动","fsr3|AMD FSR 3.1","fsr4|AMD FSR 4","xess|Intel XeSS","dlss|NVIDIA DLSS · RTX","off|关闭");
        string fg=Current("Frames","graphics","fg_backend","off");
        string factor=Current("Multiplier","graphics","fg_multiplier",prefs.Get("graphics","frame_generation","off"));
        if(Choice("Frames")=="" && fg=="fsr")fg=GraphicsOptions.FsrName(session.FsrFg);
        Fill("Frames",fg,"off|关闭","auto|自动选择","fsr|AMD FSR · 自动","fsr3|AMD FSR 3","fsr4|AMD FSR 4",
             "xess|Intel XeSS FG","mvfg|MVFG","dlss_ngx|DLSS FG · RTX 40+");
        Factors(factor,false);
        foreach(string id in new[]{"Frames","Upscaler"}){
            foreach(ComboBoxItem item in Box(id).Items){
                if(!((string)item.Tag).StartsWith("dlss",StringComparison.Ordinal) || GraphicsOptions.Nvidia)continue;
                item.IsEnabled=false;
                ToolTipService.SetShowOnDisabled(item,true);
                item.ToolTip=T("未检测到 NVIDIA 显卡。DLSS 需要兼容的 RTX 设备。");
            }
        }
    }
    void Factors(string factor,bool changed){
        string engine=Choice("Frames");
        int max=GraphicsOptions.MaxFactor(engine);
        var values=new List<string>{"off|关闭"};
        for(int i=2;i<=max;i++)values.Add(i+"x|"+i+"×");
        if(engine=="off")factor="off";
        else if(changed && (factor=="off" || !values.Exists(v=>v.StartsWith(factor+"|"))))factor="2x";
        Fill("Multiplier",factor,values.ToArray());
    }
    string ProfileText(string id){
        switch(id){
            case "ps5_pro":return "PS5 Pro";
            case "series_x":return "Series X";
            case "series_s":return "Series S";
            case "low_spec_8gb":return T("低显存 · 8 GB");
            case "high_end_pc":return T("高性能 PC");
            default:return T("自定义");
        }
    }
    void UpdateSummary(){
        string id="custom",up="fsr";
        try{
            var current=new Preferences(session.Config);
            id=current.Get("meta","profile","custom");
            up=current.Get("graphics","upscaler","fsr");
        }catch(IOException){}catch(InvalidDataException){}
        string label=up=="fsr"?(session.FsrSr=="3"?"FSR 3.1":session.FsrSr=="4"?"FSR 4":T("FSR 自动")):
            up=="xess"?"XeSS":up=="dlss"?"DLSS":up=="off"?T("关闭"):up;
        Text("GfxSummary").Text=T("画质预设")+"   "+ProfileText(id)+"     /     "+label;
    }
}
