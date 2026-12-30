// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Microsoft.Win32;

internal sealed partial class Aurora {
    bool needsSetup;
    internal Func<string,List<string>,List<Runtime.Part>> CheckParts=Runtime.Missing;
    CancellationTokenSource download;
    List<Runtime.Part> parts;
    void SetupEvents(){
        Window.ContentRendered+=delegate{if(engine==null && download==null)ShowSetup();};
        Btn("Later").Click+=delegate{
            if(download!=null){download.Cancel();return;}
            DismissSetup();
        };
        Btn("Get").Click+=delegate{Install();};
        Btn("Import").Click+=delegate{
            var box=new TextBox {
                Margin=new Thickness(20),Padding=new Thickness(12),TextWrapping=TextWrapping.Wrap,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,IsReadOnly=true,
                Background=ColorOf("#112030"),Foreground=ColorOf("#E0EFF8"),FontSize=14,
                Text=String.Join("\n\n",parts.GroupBy(p=>p.Url).Select(g=>
                    (g.First().Name.Contains("/openrr/")?"OpenRR 0.2.4":String.Join("  ·  ",g.Select(p=>System.IO.Path.GetFileName(p.Name))))+
                    "\n"+g.Key+"\nSHA-256  "+g.First().PackageHash)) };
            new Window {Title=I18n.T("Larp-Aurora   /   官方组件来源"),Owner=Window,Background=ColorOf("#0B121C"),
                Width=Math.Min(665,Window.Width),Height=Math.Min(430,Window.Height),
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=box}.ShowDialog();
        };
    }
    void OfferSetup(){
        Text("Engine").Text=I18n.T("需要准备运行组件");
        UI<Ellipse>("Dot").Fill=ColorOf("#FFAD72");
        Text("Action").Text=I18n.T("准备组件");
        Btn("Launch").IsEnabled=true;
        Note(I18n.T("运行组件未就绪"),I18n.T("点击右侧按钮下载或导入"));
    }
    void DismissSetup(bool installed=false){
        UI<Grid>("Setup").Visibility=Visibility.Collapsed;
        if(editing){
            UI<Grid>("Options").IsEnabled=true;
            if(!installed){undoSelection();return;}
            Remember();
            return;
        }
        UI<Grid>("Main").IsEnabled=true;
        Refresh();
    }
    static string Size(long bytes){return (bytes/1048576.0).ToString("0.0")+" MiB";}
    internal void ShowSetup(){
        if(download!=null)return;
        try{
            var prefs=new Preferences(session.Config);
            var needed=GraphicsOptions.Needed(prefs);
            if(session.OpenRR && prefs.Get("graphics","upscaler","fsr")=="fsr")needed.Add("OpenNrRrRuntime.dll");
            parts=Runtime.Missing(session.Root,needed);
        }
        catch(Exception e){needsSetup=true;Error(e);OfferSetup();return;}
        needsSetup=parts.Count>0;
        if(!needsSetup){DismissSetup();return;}
        PromptParts(parts);
    }
    void PromptParts(List<Runtime.Part> missing){
        parts=missing;
        if(editing)UI<Grid>("Options").IsEnabled=false;
        UI<Grid>("Main").IsEnabled=false;
        UI<Grid>("Setup").Visibility=Visibility.Visible;
        Text("SetupTitle").Text=I18n.T("准备运行组件");
        Text("SetupInfo").Text=String.Format(I18n.T("需安装或修复 {0} 个文件，预计下载 {1}。确认后会替换校验不符的文件。"),parts.Count,Size(Runtime.Total(parts)));
        var groups=parts.Select(p=>p.Name.Contains("/openrr/")?"OpenRR 0.2.4":p.Name.Contains("/xess/")?"Intel XeSS":p.Name.Contains("/dlss/")?"NVIDIA DLSS":p.Name.Contains("/fsr/")?"AMD FSR":p.Name.Contains("D3D12")?"DirectX 12":p.Name.Contains("SDL3")?I18n.T("SDL3 手柄支持"):"Visual C++").Distinct();
        Text("Part").Text=String.Join("   ·   ",groups);
        Text("Part").ToolTip=String.Join("\n",parts.Select(p=>p.Name));
        UI<Border>("PartBar").Width=0;
        Text("PartNote").Text=I18n.T("等待确认   /   组件将随便携目录一起保留");
        Btn("Later").Content=editing?T("取消"):T("稍后");
        Btn("Later").ToolTip=editing?T("返回并撤销选择"):null;
        Btn("Get").Focus();
    }
    async void Install(){
        if(download!=null || parts==null)return;
        Btn("Get").IsEnabled=Btn("Import").IsEnabled=false;
        Btn("Later").Content=I18n.T("取消");
        Text("SetupTitle").Text=I18n.T("下载并校验");
        Text("PartNote").Text=I18n.T("正在准备…");
        download=new CancellationTokenSource();
        var token=download.Token;
        List<Runtime.Part> batch=parts;
        double total=Runtime.Total(batch);
        string error=null;
        try{
            await Task.Run(()=>Runtime.Install(session.Root,batch,(label,n)=>{
                Window.Dispatcher.Invoke(new Action(delegate{
                    Text("Part").Text=n>=total?I18n.T("正在校验并安装组件"):I18n.T("正在从官方源下载运行组件");
                    Text("Part").ToolTip=label;
                    Text("PartNote").Text=Size(n)+"  /  "+Size((long)total)+"    "+(n/total).ToString("P0");
                    UI<Border>("PartBar").Width=522*n/total;
                }));
            },token));
        }catch(Exception e){error=token.IsCancellationRequested?I18n.T("已取消，已校验的文件将保留。"):e.Message;}
        finally{
            download.Dispose();download=null;
            Btn("Later").Content=I18n.T("稍后");
            Btn("Get").IsEnabled=Btn("Import").IsEnabled=true;
        }
        if(editing){
            if(token.IsCancellationRequested){
                DismissSetup();
                Text("Advice").Text=T("已取消，保留原设置。");
                return;
            }
            if(error==null){
                try{DismissSetup(true);return;}catch(Exception ex){undoSelection();Error(ex);return;}
            }
            PromptParts(batch);
        }else ShowSetup();
        if(error!=null && (editing || needsSetup)){
            Text("PartNote").Text=error;Text("PartNote").ToolTip=error;
            Text("SetupTitle").Text=I18n.T("安装未完成，请重试或使用离线包");
        }
    }
}
