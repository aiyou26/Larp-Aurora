// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading;
using System.Reflection;
using System.Linq;

internal static class Test {
    static void Expect(bool ok,string what) {
        if(!ok)throw new InvalidOperationException(what);
        Console.WriteLine("OK "+what);
    }
    static void Render(Window window,string name) {
        var root=(FrameworkElement)window.Content;
        root.Measure(new Size(960,610));root.Arrange(new Rect(0,0,960,610));root.UpdateLayout();
        var image=new RenderTargetBitmap(960,610,96,96,PixelFormats.Pbgra32);
        image.Render(root);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
        using(var f=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name+".png"))) encoder.Save(f);
    }
    static void Click(Aurora shell,string name){
        ((Button)shell.Window.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    static void Choose(Aurora shell,string name,string value){
        var box=(ComboBox)shell.Window.FindName(name);
        box.SelectedItem=box.Items.Cast<ComboBoxItem>().Single(item=>(string)item.Tag==value);
    }
    [STAThread]
    static int Main(string[] args){
        try {
            // The test process stands in for the engine. Never run a title in this test.
            if(args.Length>0 && args[0]=="run"){
                var flag=Array.IndexOf(args,"--progress-file");
                if(flag<0 || !File.Exists(args[1]) || !args.Contains("--execute") || !args.Contains("series-s"))return 2;
                string path=args[flag+1];
                File.WriteAllText(path,"{\"pid\":"+Process.GetCurrentProcess().Id+",\"phase\":\"prewarm\",\"done\":9,\"total\":12}");
                Console.WriteLine("Probe only");Thread.Sleep(1400);return 0;
            }
            var app=new Application();
            string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Aurora test "+Guid.NewGuid().ToString("N"));
            if(args.Length==2 && args[0]=="verify-runtime"){
                if(args[1]!="online" && args[1]!="online-all"){
                    Expect(Runtime.Missing(args[1]).Count==0,"all package DLL hashes match");
                    return 0;
                }
                string destination=Path.Combine(root,"verified");
                var missing=Runtime.Missing(destination);
                Expect(missing.Count==8,"pinned manifest");
                var bad=new Runtime.Part{Name=missing[0].Name,Size=1,Digest="",Packed=2,PackageHash=""};
                bool refused=false;
                try{Runtime.Extract(destination,bad,new byte[]{3,0},CancellationToken.None);}
                catch(IOException){refused=true;} catch(InvalidDataException){refused=true;}
                Expect(refused && !File.Exists(bad.At(destination)),"reject invalid bytes before publishing");
                
                var requested=args[1]=="online"?missing.OrderBy(p=>p.Packed).Take(1).ToList():missing;
                string last="";
                Runtime.Install(destination,requested,(s,n)=>{if(last!=s){Console.WriteLine(s);last=s;}},CancellationToken.None);
                Expect(Runtime.Missing(destination).Count==8-requested.Count,"verified runtime file count");
                return 0;
            }
            Directory.CreateDirectory(root);
            foreach(var culture in new[]{"zh-CN","zh-SG","zh-TW","zh-HK","zh-MO","zh-Hant","zh-Hant-HK","zh-CHT","en-US","fr-FR"}){
                var path=Path.Combine(root,culture);
                Directory.CreateDirectory(path);
                var initial=new Session(path);
                int reads=0;
                string expected=culture=="zh-CN" || culture=="zh-SG"?"zh-CN":culture.StartsWith("zh")?"zh-TW":"en";
                Expect(initial.EnsureLanguage(()=>{reads++;return culture;})==expected && reads==1,"first UI language "+culture);
                var moved=new Session(path);
                Expect(moved.EnsureLanguage(()=>{throw new Exception("re-detected");})==expected,"saved default "+culture);
                var settings=new Preferences(initial.Config);
                string manual=expected=="en"?"zh-TW":expected=="zh-TW"?"zh-CN":"en";
                settings.Set("graphics.game","language",manual);settings.Save();
                Expect(moved.EnsureLanguage(()=>{throw new Exception("re-detected");})==manual,"manual language "+culture);
            }
            var model=new Session(root);
            Expect(model.Missing!="","missing engine detected");
            Directory.CreateDirectory(Path.Combine(root,@"bin\D3D12"));
            File.Copy(Assembly.GetExecutingAssembly().Location,model.Engine);
            File.WriteAllText(Path.Combine(root,@"bin\D3D12\D3D12Core.dll"),"test only");
            string sub=Path.Combine(root,"测试 & Demo","Content");
            Directory.CreateDirectory(sub);
            string sample=Path.Combine(sub,"Example Game.exe");
            string manifest=Path.Combine(sub,"MicrosoftGame.config");
            File.WriteAllText(sample,"test only");
            File.WriteAllText(manifest,"<Game xmlns='urn:test'><ExecutableList><Executable Name='Example Game.exe'/></ExecutableList></Game>");
            var first=new Aurora(model); Render(first.Window,"home");
            string release="V"+typeof(Aurora).Assembly.GetName().Version.ToString(2);
            Expect(first.Window.Title.EndsWith(release) &&
                ((TextBlock)first.Window.FindName("ReleaseByline")).Text==release+"  ·  by Aiyou","release caption matches assembly");
            var setup=new Aurora(new Session(root));
            setup.ShowSetup();Render(setup.Window,"setup");
            first.Select(Path.GetDirectoryName(sub));
            ((RadioButton)first.Window.FindName("SeriesS")).IsChecked=true;
            var again=new Session(root);
            var loaded=new Aurora(again);
            Expect(again.Game==sample && again.SeriesS,"restart restores exe, console, Unicode and spaces");
            Expect(Session.Resolve(manifest)==sample,"config resolves exact executable");
            File.WriteAllText(manifest,"<Game><Executable Name='..\\..\\bin\\larp.exe'/></Game>");
            bool rejected=false;
            try{Session.Resolve(manifest);}catch(IOException){rejected=true;}
            Expect(rejected,"reject config outside directory");
            Directory.CreateDirectory(Path.Combine(root,@"bin\fsr"));
            foreach(string name in new[]{"loader","upscaler"})
                File.WriteAllText(Path.Combine(root,@"bin\fsr\amd_fidelityfx_"+name+"_dx12.dll"),"test only");
            var plan=again.Prepare();
            Expect(!again.OpenRR && plan.EnvironmentVariables["LARP_AURORA_OPENRR"]=="0","OpenRR opt-in");
            var rrParts=Runtime.OpenRrParts().ToList();
            Expect(rrParts.Count==435 && rrParts.All(p=>p.Name.StartsWith("bin/openrr/") && !p.Name.Contains("..") && !p.Name.Contains("nvngx_dlssd")) &&
                Runtime.Total(rrParts)==11875365,"OpenRR package, no proprietary model");
            string rrZip=Environment.GetEnvironmentVariable("AURORA_TEST_OPENRR_ZIP");
            if(!String.IsNullOrEmpty(rrZip)){
                string rrRoot=Path.Combine(root,"openrr-test");
                var rrFiles=File.ReadAllBytes(rrZip);
                Runtime.InstallPackage(rrRoot,rrParts,rrFiles,System.Threading.CancellationToken.None);
                Expect(rrParts.All(p=>p.Valid(rrRoot)),"OpenRR verified offline install");
                rrFiles[0]^=1;
                bool refusedRr=false;
                try{Runtime.InstallPackage(rrRoot,rrParts,rrFiles,System.Threading.CancellationToken.None);}catch(InvalidDataException){refusedRr=true;}
                Expect(refusedRr,"OpenRR corrupt archive rejected");
            }
            again.OpenRR=true;again.Save();
            var rrSaved=new Session(root);rrSaved.Restore();
            Expect(rrSaved.OpenRR && again.Prepare().EnvironmentVariables["LARP_AURORA_OPENRR"]=="1","OpenRR persistence and launch");
            again.OpenRR=false;again.Save();
            Expect(!again.Diagnostics && !again.RedOtter && plan.WorkingDirectory==again.Root,"V0.2 defaults");
            // Use empty placeholder files in a separate fixture. Never start a process there.
            var addon=new Session(Path.Combine(root,"addon"));
            string home=Path.GetDirectoryName(addon.Engine);
            Directory.CreateDirectory(Path.Combine(home,@"OptiScaler\plugins"));
            Action<string> touch=p=>File.WriteAllText(Path.Combine(home,p),"fixture");
            Func<ProcessStartInfo> probe=()=>{
                var pi=new ProcessStartInfo(addon.Engine){WorkingDirectory=addon.Root,UseShellExecute=false};
                pi.EnvironmentVariables.Remove("LARP_MFG_UNLOCKER_DLL");
                pi.EnvironmentVariables["LARP_MFG_UNLOCKER"]="auto";
                addon.ConfigureCompatibility(pi);return pi;
            };
            touch("winmm.dll");
            addon.RedOtter=true;
            Expect(probe().WorkingDirectory==addon.Root,"ordinary winmm not reclassified");
            touch(@"OptiScaler\plugins\dlssnr-amd.asi");touch("OptiScaler.ini");
            var proxy=probe();
            Expect(proxy.WorkingDirectory==home && proxy.EnvironmentVariables["LARP_MFG_UNLOCKER"]=="0","WinMM route");
            var explicitMfg=new ProcessStartInfo(addon.Engine){WorkingDirectory=addon.Root,UseShellExecute=false};
            explicitMfg.EnvironmentVariables["LARP_MFG_UNLOCKER_DLL"]="custom.dll";
            addon.ConfigureCompatibility(explicitMfg);
            Expect(explicitMfg.WorkingDirectory==addon.Root && addon.CompatibilityStatus=="external MFG conflict","explicit MFG respected");
            addon.RedOtter=false;
            Expect(probe().WorkingDirectory==addon.Root,"opt-out");
            addon.RedOtter=true;
            touch("dxgi.dll");
            Expect(probe().WorkingDirectory==addon.Root && addon.PluginRoute()=="mixed","ambiguous proxy pair");
            File.Delete(Path.Combine(home,"winmm.dll"));
            var dx=probe();
            Expect(dx.WorkingDirectory==home && dx.EnvironmentVariables["LARP_MFG_UNLOCKER"]=="auto","DXGI route");
            File.Delete(Path.Combine(home,@"OptiScaler\plugins\dlssnr-amd.asi"));
            touch("dlssnr-amd.asi");
            Expect(probe().WorkingDirectory==home && addon.PluginRoute()=="standalone","standalone route");
            foreach(string key in new[]{"LARP_CACHE_DIR","LARP_PIPELINE_CACHE_DIR","LARP_FSR_PATH","LARP_SDL_PATH","TEMP","TMP"}){
                string expected=Path.Combine(root,"bin");
                if(key=="LARP_FSR_PATH")expected=Path.Combine(expected,"fsr");
                else if(key!="LARP_SDL_PATH"){
                    expected=Path.Combine(expected,"cache");
                    if(key=="LARP_PIPELINE_CACHE_DIR")expected=Path.Combine(expected,"pipelines");
                    if(key=="TEMP" || key=="TMP")expected=Path.Combine(expected,"temp");
                }
                Expect(plan.EnvironmentVariables[key]==expected,"portable "+key);
            }
            Expect(File.Exists(Path.Combine(root,@"data\launcher.xml")),"portable path storage");
            loaded.Launch();
            for(int i=0;i<60 && !File.Exists(again.Progress);i++)Thread.Sleep(20);
            Thread.Sleep(60);loaded.Check();
            Expect(File.ReadAllText(again.Config).StartsWith(Session.Defaults),"first launch seeds classic and keyboard driving");
            Expect(File.ReadAllText(again.Config).Contains("upscaler = \"fsr\""),"FSR selected with runtime present");
            Expect(((TextBlock)loaded.Window.FindName("State")).Text.Contains("75"),"real process launch and progress");
            Render(loaded.Window,"progress");loaded.Check(); Render(loaded.Window,"progress");
            Thread.Sleep(1500);loaded.Check();
            Expect(((TextBlock)loaded.Window.FindName("State")).Text=="游戏已退出","normal exit and capture");
            ((Button)loaded.Window.FindName("Keys")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Render(loaded.Window,"keys");
            File.WriteAllText(again.Config,"[controls]\npreset = \"custom\"\n");
            again.Prepare();
            Expect(File.ReadAllText(again.Config).Contains("custom"),"existing bindings preserved");
            File.AppendAllText(again.Config,"# retain\n[graphics.game]\nlanguage = \"zh-CN\" # UI\n[display]\nresolution = \"1920x1080\"\n[overrides]\nLARP_TEST = \"user\"\n");
            var panel=new Aurora(again);
            Click(panel,"Settings");
            Choose(panel,"Upscaler","fsr4");
            Expect(((Grid)panel.Window.FindName("Setup")).Visibility==Visibility.Visible && ((TextBlock)panel.Window.FindName("Part")).Text.Contains("FSR"),"missing FSR prompts immediately");
            Click(panel,"Later");
            Choose(panel,"Upscaler","xess");
            Expect(((Grid)panel.Window.FindName("Setup")).Visibility==Visibility.Visible &&
                ((TextBlock)panel.Window.FindName("Part")).Text.Contains("XeSS"),"missing upscaler prompts on selection");
            Render(panel.Window,"missing-xess");
            Click(panel,"Later");
            Expect(((Grid)panel.Window.FindName("Options")).IsEnabled &&
                ((Grid)panel.Window.FindName("Options")).Visibility==Visibility.Visible,"cancel returns to draft");
            Choose(panel,"Frames","xess");
            Expect(((Grid)panel.Window.FindName("Setup")).Visibility==Visibility.Visible,"missing FG prompts immediately");
            Click(panel,"Later");
            panel.CheckParts=(dir,list)=>new System.Collections.Generic.List<Runtime.Part>();
            Choose(panel,"Blur","false");Choose(panel,"Dof","false");Choose(panel,"Cap","90");
            Choose(panel,"Frames","mvfg");Choose(panel,"Multiplier","6x");
            Expect(((ComboBox)panel.Window.FindName("Multiplier")).Items.Count==6,"MVFG allows off and 2x-6x");
            Choose(panel,"Frames","fsr4");
            Expect(((ComboBox)panel.Window.FindName("Multiplier")).Items.Count==2,"FSR multiplier capped at 2x");
            Choose(panel,"Resolution","2560x1440");
            Choose(panel,"Profile","ps5_pro");
            Render(panel.Window,"options");
            ((CheckBox)panel.Window.FindName("Diagnostics")).IsChecked=true;
            ((CheckBox)panel.Window.FindName("RedOtter")).IsChecked=true;
            Choose(panel,"Language","en");
            Expect(((TextBlock)panel.Window.FindName("PluginNote")).Text=="Plugin not detected","missing plugin feedback");
            Render(panel.Window,"options-en");
            Expect(I18n.T("02 画质与特效")=="02    Image quality","localized settings headings");
            Click(panel,"SaveOptions");
            Expect(((TextBlock)panel.Window.FindName("GfxSummary")).Text.Contains("PS5 Pro"),"PS5 Pro on Home");
            Render(panel.Window,"home-en");
            var p2=again.Prepare();
            var read=new Preferences(again.Config);
            Expect(p2.Arguments.EndsWith("--lang en") && p2.EnvironmentVariables["LARP_LANGUAGE"]==null && p2.EnvironmentVariables["LARP_AURORA_FSR"]=="1","engine sees language and FSR profiles");
            Expect(read.Get("graphics","motion_blur","")=="false" && read.Get("graphics","depth_of_field","")=="false" && read.Get("display","frame_rate","")=="90","cap and camera preferences after language and profile changes");
            Expect(read.Get("graphics","fg_multiplier","")=="2x" && read.Get("graphics","fg_backend","")=="fsr","PS5 Pro uses AMD frame generation");
            Expect(read.Get("graphics","upscaler_mode","")=="balanced" && read.Get("raw_block","texture_quality","")=="high","PS5 Pro scene and texture profile");
            Expect(read.Get("display","resolution","")=="2560x1440" && read.Get("meta","profile","")=="ps5_pro","resolution and profile round trip");
            Expect(File.ReadAllText(again.Config).Contains("# UI") && read.Get("overrides","LARP_TEST","")=="user" && read.Get("controls","preset","")=="custom","bindings, comments, overrides stay intact");
            File.Copy(again.Config,Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"roundtrip.toml"),true);
            var persisted=new Session(root);persisted.Restore();
            Expect(persisted.RedOtter && persisted.Diagnostics && Path.GetDirectoryName(persisted.Prepare().EnvironmentVariables["LARP_FLIGHT_RECORDER"])==persisted.Logs,"diagnostics and compatibility saved");
            var other=new Aurora(new Session(root));
            Expect(((TextBlock)other.Window.FindName("Action")).Text=="Start game","English after restart");
            Click(other,"Keys");Render(other.Window,"keys-en");Click(other,"Back");
            Click(other,"Settings");Choose(other,"Upscaler","off");
            Expect(!((ComboBox)other.Window.FindName("Frames")).IsEnabled,"no generation without upscaling");
            Choose(other,"Language","zh-TW");
            Expect(((ComboBox)other.Window.FindName("Language")).Items.Count==3 && I18n.T("简体中文")=="简体中文" && I18n.T("繁體中文")=="繁體中文","two Chinese variants and English");
            Expect(I18n.T("启动游戏")=="啟動遊戲","traditional preview");
            Render(other.Window,"options-hant");
            Click(other,"SaveOptions");
            var hant=new Aurora(new Session(root));
            Expect(((TextBlock)hant.Window.FindName("Action")).Text=="啟動遊戲","traditional after restart");
            Expect(new Session(root).Language()=="zh-TW","traditional language persisted");
            Click(hant,"Keys");Render(hant.Window,"keys-hant");Click(hant,"Back");
            Expect(I18n.T("Tab + 滚轮")=="Tab + 滾輪" && I18n.T("Q + 滚轮")=="Q + 滾輪","traditional wheel labels");
            Click(other,"Settings");Choose(other,"Language","zh-CN");Click(other,"SaveOptions");
            Expect(new Preferences(again.Config).Get("graphics","fg_multiplier","")=="off","frame generation disabled");
            Click(other,"Settings");Choose(other,"Language","en");Click(other,"CancelOptions");
            Expect(!I18n.English,"cancel restores language");
            var gfx=new Aurora(again);Click(gfx,"Settings");
            gfx.CheckParts=(dir,list)=>new System.Collections.Generic.List<Runtime.Part>();
            Choose(gfx,"Upscaler","fsr4");Choose(gfx,"Frames","fsr3");Click(gfx,"SaveOptions");
            var check=new Session(root);check.Restore();var args2=check.Prepare();
            Expect(check.FsrSr=="4" && check.FsrFg=="3" && args2.EnvironmentVariables["LARP_AURORA_FSR_SR"]=="4"
                && args2.EnvironmentVariables["LARP_AURORA_FSR_FG"]=="3","separate SR and FG provider requests survive restart");
            Click(gfx,"Settings");Choose(gfx,"Upscaler","xess");Choose(gfx,"Frames","xess");Click(gfx,"SaveOptions");
            var xe=new Preferences(check.Config);
            Expect(xe.Get("graphics","upscaler","")=="xess" && xe.Get("graphics","fg_backend","")=="xess"
                && xe.Get("graphics","fg_multiplier","")=="2x","XeSS and XeFG mappings");
            Expect(GraphicsOptions.Needed(xe).Count==3,"XeSS dependencies scoped to selected settings");
            Expect(Runtime.Missing(root,GraphicsOptions.Needed(xe)).Count(p=>p.Name.Contains("/xess/"))==3,"optional manifest");
            Expect(GraphicsOptions.Backend("dlss_ngx")=="dlss_ngx","DLSS NGX backend");
            Click(gfx,"Settings");Choose(gfx,"Frames","xess");Choose(gfx,"Multiplier","2x");
            Choose(gfx,"Upscaler","fsr4");Render(gfx.Window,"multi");
            Click(gfx,"SaveOptions");var multiSession=new Session(root);multiSession.Restore();
            var xc=new Preferences(multiSession.Config);
            Expect(xc.Get("graphics","fg_multiplier","")=="2x" && xc.Get("graphics","fg_backend","")=="xess"
                && xc.Get("graphics","upscaler","")=="fsr" && multiSession.FsrSr=="4","FSR 4 with XeSS 2x persists");
            Click(gfx,"Settings");Choose(gfx,"Frames","mvfg");Choose(gfx,"Multiplier","4x");Click(gfx,"SaveOptions");
            var multi=new Preferences(check.Config);
            Expect(multi.Get("graphics","fg_backend","")=="mvfg" && multi.Get("graphics","fg_multiplier","")=="4x","MVFG independent multiplier saved");
            var stale=new Preferences(again.Config);
            File.AppendAllText(again.Config,"# concurrent change\n");
            bool conflict=false;
            try{stale.Save();}catch(IOException){conflict=true;}
            Expect(conflict && File.ReadAllText(again.Config).Contains("# concurrent change"),"do not overwrite concurrent changes");
            File.Move(sample,sample+".moved");
            var lost=new Aurora(new Session(root));
            Expect(((TextBlock)lost.Window.FindName("Action")).Text=="选择游戏","missing path prompts reselection");
            File.Move(sample+".moved",sample);
            File.WriteAllText(Path.Combine(root,".larp-root"),"test");
            bool stopped=false;
            try{again.Prepare();}catch(IOException){stopped=true;}
            Expect(stopped,"guard against writing runtime data in a source tree");
            return 0;
        } catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}

