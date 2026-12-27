// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Path=System.IO.Path;

[assembly: System.Reflection.AssemblyCompany("Aiyou")]
[assembly: System.Reflection.AssemblyProduct("Larp-Aurora")]
[assembly: System.Reflection.AssemblyTitle("Larp-Aurora Launcher")]
[assembly: System.Reflection.AssemblyCopyright("Aurora modifications © 2026 Aiyou. Original authors credited in licenses.")]
internal sealed partial class Aurora {
    public readonly Window Window;
    readonly Session session;
    Process engine;
    StreamWriter log;
    readonly object gate=new object();
    readonly DispatcherTimer clock=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(350) };
    bool saved, ready;
    string progressText;
    static Brush ColorOf(string hex){return (Brush)new BrushConverter().ConvertFromString(hex);}
    T UI<T>(string name) where T:class {return Window.FindName(name) as T;}
    TextBlock Text(string name){return UI<TextBlock>(name);}
    Button Btn(string name){return UI<Button>(name);}
    void Note(string title,string detail){
        Text("State").Text=title;Text("Detail").Text=detail;
        Text("Detail").ToolTip=detail;
    }
    void Error(Exception error) {
        MessageBox.Show(Window,error.Message,"Larp-Aurora",MessageBoxButton.OK,MessageBoxImage.Warning);
    }
    void GuideColumn(string heading, params string[] lines) {
        var box=new StackPanel {Margin=new Thickness(0,0,19,0)};
        box.Children.Add(new TextBlock{Text=heading,FontSize=17,FontWeight=FontWeights.Bold,Foreground=ColorOf("#79EAD0"),Margin=new Thickness(0,0,0,12)});
        foreach(string s in lines){
            string[] a=s.Split('|');
            var grid=new Grid { Height=37 };
            grid.Children.Add(new TextBlock {Text=a[0],VerticalAlignment=VerticalAlignment.Center,Foreground=ColorOf("#C5D5E0")});
            grid.Children.Add(new Border {
                Background=ColorOf("#203446"), CornerRadius=new CornerRadius(5),
                Padding=new Thickness(9,4,9,4),VerticalAlignment=VerticalAlignment.Center,
                HorizontalAlignment=HorizontalAlignment.Right,
                Child=new TextBlock{Text=a[1],FontSize=13}
            });
            box.Children.Add(grid);
        }
        UI<Panel>("Columns").Children.Add(box);
    }
    void Guide(bool show){
        UI<Grid>("Guide").Visibility=show?Visibility.Visible:Visibility.Collapsed;
        foreach(string id in new[]{"Titlebar","Browse","Launch","SeriesX","SeriesS"}) UI<UIElement>(id).IsEnabled=!show && (engine==null || id=="Titlebar");
        if(show) Btn("Back").Focus(); else {Refresh();Btn("Keys").Focus();}
    }
    public Aurora(Session model) {
        session=model;
        using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
            Window=(Window)XamlReader.Load(input);
        string release="V"+Assembly.GetExecutingAssembly().GetName().Version.ToString(2);
        Window.Title+=" "+release;
        Text("ReleaseByline").Text=release+"  ·  by Aiyou";
        Rect work=SystemParameters.WorkArea;
        double scale=Math.Min(1.0,Math.Min((work.Width-28)/960,(work.Height-28)/610));
        Window.Width=960*scale; Window.Height=610*scale;
        using(var file=Assembly.GetExecutingAssembly().GetManifestResourceStream("sky.png")){
            var image=new System.Windows.Media.Imaging.BitmapImage();
            image.BeginInit();image.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            image.StreamSource=file;image.EndInit();image.Freeze();
            UI<Image>("Scene").Source=image;
        }
        GuideColumn("01   步行","移动|W A S D","奔跑 / 蹲伏|Shift / Ctrl","跳跃|Space","上下车 / 互动|F / E","武器切换|Tab + 滚轮","掩体|Q","瞄准 / 射击|右键 / 左键","近战|B / 中键");
        GuideColumn("02   驾驶","加速 / 制动|W / S","转向|A / D","手刹|Space","鸣笛 / 灯光|E / H","武器切换|Tab + 滚轮","载具菜单 / 翻页|Q + 滚轮","向后看|C","离开载具|F");
        GuideColumn("03   飞行","增加 / 减少油门|W / S","偏航（机头转向）|A / D","滚转（机翼倾斜）|Num 4 / 6","压低 / 拉起机头|Num 8 / 5","起落架|G","开火|左键 / Space / Num 0","鼠标操纵|按住右键","武器切换|Tab (LB)");
        try {session.Restore();saved=session.Game!="";} catch(Exception){ saved=false; }
        UI<RadioButton>(session.SeriesS?"SeriesS":"SeriesX").IsChecked=true;
        foreach(string id in new[]{"SeriesX","SeriesS"})
            UI<RadioButton>(id).Checked+=delegate{session.SeriesS=UI<RadioButton>("SeriesS").IsChecked==true;Persist();Refresh();};
        UI<Grid>("Titlebar").MouseLeftButtonDown+=delegate(object s,MouseButtonEventArgs e){
            if(e.LeftButton==MouseButtonState.Pressed)Window.DragMove();
        };
        Btn("Quit").Click+=delegate{Window.Close();};
        Btn("Mini").Click+=delegate{Window.WindowState=WindowState.Minimized;};
        Btn("Keys").Click+=delegate{Guide(true);};
        Btn("Back").Click+=delegate{Guide(false);};
        Btn("Logs").Click+=delegate{
            try {Directory.CreateDirectory(session.Logs); Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"\""+session.Logs+"\""){UseShellExecute=true});}
            catch(Exception e){Error(e);}
        };
        Btn("Browse").Click+=delegate{Browse();};
        Btn("Launch").Click+=delegate{if(needsSetup)ShowSetup();else if(File.Exists(session.Game))Launch();else Browse();};
        Window.PreviewKeyDown+=delegate(object s,KeyEventArgs e){
            if(e.Key==Key.Escape && UI<Grid>("Setup").Visibility==Visibility.Visible){
                if(download!=null)download.Cancel();else DismissSetup();
                e.Handled=true;return;
            }
            if(e.Key==Key.Escape && editing){if(download!=null){download.Cancel();return;}if(!Array.Exists(Fields,id=>Box(id).IsDropDownOpen)){HideOptions();e.Handled=true;}return;}
            if(e.Key==Key.Escape && UI<Grid>("Guide").IsVisible){Guide(false);e.Handled=true;}
        };
        Window.DragOver+=delegate(object s,DragEventArgs e){
            e.Effects=engine==null && !editing && !UI<Grid>("Setup").IsVisible && !UI<Grid>("Guide").IsVisible && e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;
            e.Handled=true;
        };
        Window.Drop+=delegate(object s,DragEventArgs e) {
            if(engine!=null || editing || UI<Grid>("Setup").IsVisible || UI<Grid>("Guide").IsVisible)return;
            var list=e.Data.GetData(DataFormats.FileDrop) as string[];
            if(list!=null && list.Length==1) Select(list[0]);
        };
        Window.Closing+=delegate(object s,System.ComponentModel.CancelEventArgs e){
            if(download!=null){e.Cancel=true;download.Cancel();return;}
            if(engine!=null){e.Cancel=true;Window.WindowState=WindowState.Minimized;}
        };
        InitSettings();
        SetupEvents();
        Window.Activated+=delegate{if(engine==null && !editing && !UI<Grid>("Guide").IsVisible)Refresh();};
        clock.Tick+=delegate{Check();};
        Refresh();
    }
    void Persist(){
        try { session.Save();saved=true; } catch(Exception e){saved=false; Error(e);}
    }
    internal void Select(string selected) {
        try {session.Game=Session.Resolve(selected);progressText=null;Persist();Refresh();}
        catch(Exception e){Error(e);}
    }
    void Browse(){
        var d=new OpenFileDialog {Title=I18n.T("选择游戏主程序或 MicrosoftGame.config"),CheckFileExists=true,
            Filter=I18n.T("游戏主程序或配置|*.exe;MicrosoftGame.config|游戏主程序|*.exe|游戏配置|MicrosoftGame.config")};
        if(File.Exists(session.Game))d.InitialDirectory=Path.GetDirectoryName(session.Game);
        if(d.ShowDialog(Window)==true)Select(d.FileName);
    }
    void Refresh(){
        bool exists=File.Exists(session.Game), empty=String.IsNullOrEmpty(session.Game), running=engine!=null;
        string missing=session.Missing;
        Btn("Settings").IsEnabled=!running;
        bool ok=missing=="";
        UpdateSummary();
        Text("Engine").Text=ok?I18n.T("引擎就绪   ·   x64"):I18n.T("缺少 ")+missing;
        UI<Ellipse>("Dot").Fill=ColorOf(ok?"#6EF5CC":"#FFAD72");
        Text("Saved").Text=empty?I18n.T("选择后自动保存"):(saved?I18n.T("已保存到便携目录"):I18n.T("路径未保存"));
        Text("Game").Text=empty?I18n.T("选择游戏主程序，或将游戏目录拖到这里"):session.Game;
        Text("Game").ToolTip=empty?null:session.Game;
        Text("Game").Foreground=ColorOf(exists?"#EFF7FF":empty?"#B5C9D8":"#FFB68A");
        Text("Hint").Text=empty?I18n.T("支持 .exe 和 MicrosoftGame.config"):exists?Path.GetFileName(session.Game)+I18n.T("    ·    下次启动将自动载入此路径"):I18n.T("未找到上次选择的主程序，请重新选择。");
        Btn("Browse").Content=empty?I18n.T("浏览文件"):I18n.T("更改位置");
        Text("Action").Text=running?I18n.T("运行中"):exists?I18n.T("启动游戏"):I18n.T("选择游戏");
        Btn("Launch").IsEnabled=!running && (ok || !exists);
        Btn("Browse").IsEnabled=UI<RadioButton>("SeriesX").IsEnabled=UI<RadioButton>("SeriesS").IsEnabled=!running;
        Btn("Quit").ToolTip=running?I18n.T("运行中，点击最小化"):(I18n.English?"Close":I18n.T("关闭"));
        if(!running) {
            UI<Border>("Track").Visibility=Visibility.Collapsed;
            if(!ok)Note(I18n.T("引擎文件不完整"),I18n.T("请保留整个 bin 目录并完整解压"));
            else if(String.IsNullOrEmpty(progressText)) Note(exists?I18n.T("准备就绪"):I18n.T("等待选择游戏"),I18n.T("首次启动会建立着色器缓存"));
            else Note(progressText,I18n.T("查看日志目录中的 engine.log"));
        }
        if(needsSetup)OfferSetup();
    }
    void Print(object sender,DataReceivedEventArgs e){
        if(e.Data==null)return;
        lock(gate){if(log!=null) try {log.WriteLine(e.Data);} catch(IOException){} }
    }
    void EndLog(){
        lock(gate){ if(log!=null){try{log.Dispose();}catch(IOException){} log=null;} }
    }
    internal void Launch(){
        if(engine!=null)return;
        if(needsSetup){ShowSetup();return;}
        try{
            var info=session.Prepare();
            var next=new Process{StartInfo=info};
            string logPath=Path.Combine(session.Logs,"engine.log");
            log=new StreamWriter(logPath,false,new UTF8Encoding(false)){AutoFlush=true};
            if(session.RedOtter)log.WriteLine("[Aurora] RedOtter compatibility = "+session.CompatibilityStatus);
            next.OutputDataReceived+=Print;
            next.ErrorDataReceived+=Print;
            if(!next.Start()) throw new IOException(I18n.T("无法启动引擎。"));
            engine=next; ready=false;progressText=null;
            clock.Start();Refresh();Note(I18n.T("正在启动引擎"),I18n.T("等待引擎报告进度"));
            engine.BeginOutputReadLine();engine.BeginErrorReadLine();
        }catch(Exception e){
            if(engine==null)EndLog();
            Error(e);
        }
    }
    internal void Check(){
        if(engine==null)return;
        if(engine.HasExited){
            clock.Stop();
            engine.WaitForExit();
            int code=engine.ExitCode;
            engine.Dispose(); engine=null;EndLog();ReadLanguage();
            progressText=code==0?I18n.T("游戏已退出"):I18n.T("引擎已退出   ·   0x")+code.ToString("X8");
            if(Window.WindowState==WindowState.Minimized)Window.WindowState=WindowState.Normal;
            Refresh();return;
        }
        if(ready)return;
        var p=session.ReadProgress(engine.Id);
        if(p==null)return;
        if(p.phase=="window_ready"){
            ready=true;
            Note(I18n.T("游戏运行中"),I18n.T("F10 打开设置   ·   F9 切换性能显示"));
            UI<Border>("Track").Visibility=Visibility.Collapsed;
            return;
        }
        string stage=p.phase=="prewarm"?I18n.T("预热着色器"):p.phase=="loading_cache"?I18n.T("读取缓存"):I18n.T("正在启动引擎");
        if(p.total>0){
            double portion=Math.Max(0,Math.Min(1.0,(double)p.done/p.total));
            Note(stage+"    "+portion.ToString("P0"),p.done.ToString("N0")+"  /  "+p.total.ToString("N0"));
            var track=UI<Border>("Track");
            track.Visibility=Visibility.Visible; UI<Border>("Meter").Width=portion*track.ActualWidth;
        }else{ UI<Border>("Track").Visibility=Visibility.Collapsed; Note(stage,I18n.T("等待引擎报告进度")); }
    }
    [STAThread]
    static int Main(){
        try{
            bool created;
            using(var guard=new Mutex(true,@"Local\LarpAuroraDesktop",out created)){
                if(!created){MessageBox.Show(I18n.T("启动器已在运行，请从任务栏切换。"),"Larp-Aurora");return 0;}
                var session=new Session(AppDomain.CurrentDomain.BaseDirectory);
                var app=new Application();
                return app.Run(new Aurora(session).Window);
            }
        }catch(Exception e){MessageBox.Show(e.Message,"Larp-Aurora");return 1;}
    }
}
