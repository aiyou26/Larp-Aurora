// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Web.Script.Serialization;

internal sealed class Session {
    public readonly string Root, Storage, Engine, Config, Progress, Logs;
    public string Game = "";
    public bool SeriesS, Diagnostics, RedOtter, OpenRR;
    public string FsrSr="auto", FsrFg="auto";
    static string VersionChoice(string value){return value=="3" || value=="4"?value:"auto";}
    public const string Defaults = "[meta]\r\nschema_version = 1\r\n\r\n[controls]\r\npreset = \"classic\"\r\nbindings_rev = 2\r\nkeyboard_driving = true\r\nkbm_enabled = true\r\nmixed_input = true\r\n";
    public Session(string root) {
        Root=Path.GetFullPath(root);
        Storage=Path.Combine(Root,"data");
        Engine=Path.Combine(Root,@"bin\larp.exe");
        Logs=Path.Combine(Root,"logs");
        Config=Path.Combine(Root,"Aurora.toml");
        if(!File.Exists(Config) && File.Exists(Path.Combine(Root,"lmb.toml")))
            Config=Path.Combine(Root,"lmb.toml");
        Progress=Path.Combine(Logs,"prewarm-progress.json");
    }
    public string Missing {
        get {
            foreach(string path in new[]{@"bin\larp.exe",@"bin\D3D12\D3D12Core.dll"})
                if(!File.Exists(Path.Combine(Root,path))) return path;
            return "";
        }
    }
    static XElement ReadXml(string file) {
        var settings=new XmlReaderSettings { DtdProcessing=DtdProcessing.Prohibit, XmlResolver=null, MaxCharactersInDocument=4194304 };
        using(var reader=XmlReader.Create(file,settings)) return XElement.Load(reader);
    }
    public static string Resolve(string selected) {
        string path=Path.GetFullPath(selected);
        if(Directory.Exists(path)) {
            string manifest=Path.Combine(path,"MicrosoftGame.config");
            path=File.Exists(manifest)?manifest:Path.Combine(path,"Content","MicrosoftGame.config");
        }
        if(!File.Exists(path)) throw new IOException(I18n.T("未找到游戏文件，请直接选择主程序 .exe。"));
        if(Path.GetFileName(path).Equals("MicrosoftGame.config",StringComparison.OrdinalIgnoreCase)) {
            string root=Path.GetDirectoryName(path).TrimEnd('\\')+"\\";
            var entries=ReadXml(path).Descendants()
                .Where(e=>e.Name.LocalName.Equals("Executable",StringComparison.OrdinalIgnoreCase))
                .Select(e=>(string)e.Attribute("Name"))
                .Where(n=>!String.IsNullOrWhiteSpace(n) && !Path.IsPathRooted(n) && n.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))
                .Select(n=>Path.GetFullPath(Path.Combine(root,n)))
                .Where(n=>n.StartsWith(root,StringComparison.OrdinalIgnoreCase) && File.Exists(n))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if(entries.Count!=1) throw new IOException(I18n.T("配置中没有唯一可用的游戏主程序，请直接选择所需的 .exe。"));
            path=entries[0];
        }
        string name=Path.GetFileName(path);
        if(!String.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase)
           || new[]{"larp.exe","larp-launcher.exe","Larp-Aurora.exe","larp-znver5.exe"}.Contains(name,StringComparer.OrdinalIgnoreCase))
            throw new IOException(I18n.T("请选择游戏本身的 .exe 文件。"));
        return path;
    }
    string StateFile { get { return Path.Combine(Storage,"launcher.xml"); } }
    public void Restore() {
        if(!File.Exists(StateFile)) return;
        XElement doc=ReadXml(StateFile);
        Game=(string)doc.Element("Game")??"";
        FsrSr=VersionChoice((string)doc.Element("FsrSr"));
        FsrFg=VersionChoice((string)doc.Element("FsrFg"));
        Diagnostics=(string)doc.Element("Diagnostics")=="1";
        OpenRR=(string)doc.Element("OpenRR")=="1";
        RedOtter=(string)doc.Element("RedOtter")=="1";
        SeriesS=(string)doc.Element("Console")=="series-s";
    }
    string Model { get {return SeriesS?"series-s":"series-x";} }
    public void Save() {
        Directory.CreateDirectory(Storage);
        string tmp=StateFile+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            new XElement("Aurora",new XElement("Game",Game),new XElement("Diagnostics",Diagnostics?"1":"0"),new XElement("RedOtter",RedOtter?"1":"0"),new XElement("OpenRR",OpenRR?"1":"0"),new XElement("Console",Model),new XElement("FsrSr",FsrSr),new XElement("FsrFg",FsrFg)).Save(tmp);
            if(File.Exists(StateFile)) File.Replace(tmp,StateFile,null);
            else File.Move(tmp,StateFile);
        } finally { if(File.Exists(tmp)) File.Delete(tmp); }
    }
    internal static string DisplayLanguage(string culture) {
        var parts=(culture??"").Trim().ToLowerInvariant().Split('-','_');
        if(parts[0]!="zh")return "en";
        return parts.Any(p=>p=="tw" || p=="hk" || p=="mo" || p=="hant" || p=="cht")?"zh-TW":"zh-CN";
    }
    // Resolve once, before the first window is drawn. Never overwrite a user's
    // persisted preference when the portable directory is moved to another PC.
    internal string EnsureLanguage(Func<string> windowsLanguage) {
        var prefs=new Preferences(Config);
        string saved=prefs.Get("graphics.game","language","").Trim();
        bool first=saved=="" || String.Equals(saved,"auto",StringComparison.OrdinalIgnoreCase);
        string tag=DisplayLanguage(first?windowsLanguage():saved);
        // Preserve other languages selected in the in-game menu.
        if(!first && (saved==tag || !saved.StartsWith("zh",StringComparison.OrdinalIgnoreCase)))return tag;
        prefs.Set("graphics.game","language",tag);
        prefs.Save();
        return tag;
    }
    internal string Language() {
        return EnsureLanguage(()=>System.Globalization.CultureInfo.CurrentUICulture.Name);
    }
    // Match an installed NR plugin AND its bridge beside the rendering executable.
    // Never infer ownership of winmm.dll from the filename alone.
    internal string PluginRoute() {
        string bin=Path.GetDirectoryName(Engine);
        bool direct=File.Exists(Path.Combine(bin,"dlssnr-amd.asi"));
        bool opti=File.Exists(Path.Combine(bin,@"OptiScaler\plugins\dlssnr-amd.asi"))
            && File.Exists(Path.Combine(bin,"OptiScaler.ini"));
        bool dxgi=File.Exists(Path.Combine(bin,"dxgi.dll"));
        bool winmm=File.Exists(Path.Combine(bin,"winmm.dll"));
        if(!direct && !opti)return "";
        if((direct && opti) || (dxgi && winmm))return "mixed";
        if(direct && dxgi)return "standalone";
        if(opti && winmm)return "winmm";
        if(opti && dxgi)return "dxgi";
        return "";
    }
    internal string CompatibilityStatus { get; private set; }
    internal void ConfigureCompatibility(ProcessStartInfo info) {
        CompatibilityStatus="off";
        if(!RedOtter)return;
        string route=PluginRoute();
        if(route=="" || route=="mixed"){
            CompatibilityStatus=route==""?"not detected":"ambiguous installation";
            return;
        }
        if(route=="winmm"){
            // The engine's automatic MFG discovery can claim a WinMM bridge.
            // Do not replace an explicitly configured external DLL.
            if(!String.IsNullOrWhiteSpace(info.EnvironmentVariables["LARP_MFG_UNLOCKER_DLL"])){
                CompatibilityStatus="external MFG conflict";
                return;
            }
            info.EnvironmentVariables["LARP_MFG_UNLOCKER"]="0";
        }
        // Resolve the plugin's relative resources like the upstream launcher.
        // The portable data, configuration and shader paths stay absolute.
        info.WorkingDirectory=Path.GetDirectoryName(Engine);
        CompatibilityStatus=route;
    }
    public ProcessStartInfo Prepare() {
        if(Missing!="") throw new IOException(I18n.T("缺少 ")+Missing+I18n.T("，请完整解压程序包。"));
        for(var dir=new DirectoryInfo(Root);dir!=null;dir=dir.Parent)
            if(File.Exists(Path.Combine(dir.FullName,".larp-root")))
                throw new IOException(I18n.T("引擎不允许把游戏缓存写入源码目录。请将整个便携包移到源码目录外再启动。"));
        string target=Resolve(Game);
        Directory.CreateDirectory(Logs);
        Directory.CreateDirectory(Storage);
        string cache=Path.Combine(Root,@"bin\cache");
        foreach(string folder in new[]{"shaders","pipelines","temp"}) Directory.CreateDirectory(Path.Combine(cache,folder));
        if(!File.Exists(Config))Language();
        var info=new ProcessStartInfo(Engine) {
            Arguments=String.Format("run \"{0}\" --execute --console {1} --config \"{2}\" --progress-file \"{3}\"",target,Model,Config,Progress),
            WorkingDirectory=Root, UseShellExecute=false, CreateNoWindow=true,
            RedirectStandardOutput=true, RedirectStandardError=true,
            StandardOutputEncoding=Encoding.UTF8, StandardErrorEncoding=Encoding.UTF8
        };
        info.EnvironmentVariables["LARP_CACHE_DIR"]=cache;
        info.EnvironmentVariables["LARP_PIPELINE_CACHE_DIR"]=Path.Combine(cache,"pipelines");
        info.EnvironmentVariables["LARP_FSR_PATH"]=Path.Combine(Root,@"bin\fsr");
        info.EnvironmentVariables["LARP_SDL_PATH"]=Path.Combine(Root,"bin");
        info.EnvironmentVariables["TEMP"]=info.EnvironmentVariables["TMP"]=Path.Combine(cache,"temp");
        info.EnvironmentVariables["LARP_AURORA_OPENRR"]=OpenRR && new Preferences(Config).Get("graphics","upscaler","fsr")=="fsr"?"1":"0";
        info.EnvironmentVariables["LARP_AURORA_FSR"]="1";
        info.EnvironmentVariables["LARP_AURORA_FSR_SR"]=VersionChoice(FsrSr);
        info.EnvironmentVariables["LARP_AURORA_FSR_FG"]=VersionChoice(FsrFg);
        foreach(string api in new[]{"xess","dlss"}){
            string folder=Path.Combine(Root,"bin",api);
            if(Directory.Exists(folder))info.EnvironmentVariables["LARP_"+api.ToUpperInvariant()+"_PATH"]=folder;
        }
        // Use the display seed only. A process environment override can lock the live F10 row.
        string tag=new Preferences(Config).Get("graphics.game","language","zh-CN");
        if(new[]{"zh-CN","en","de","fr","es","pt-BR","ru","pl","tr","zh-TW","auto"}.Contains(tag,StringComparer.OrdinalIgnoreCase))
            info.Arguments+=" --lang "+tag;
        info.EnvironmentVariables.Remove("LARP_LANGUAGE");
        info.EnvironmentVariables["LARP_CONFIG"]=Config;
        info.EnvironmentVariables["LARP_DATA_DIR"]=Path.Combine(Root,"data");
        if(Diagnostics)
            info.EnvironmentVariables["LARP_FLIGHT_RECORDER"]=Path.Combine(Logs,"flight-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff",System.Globalization.CultureInfo.InvariantCulture)+".log");
        ConfigureCompatibility(info);
        return info;
    }
    internal sealed class Phase {
        public int pid {get;set;}
        public string phase {get;set;}
        public long done {get;set;}
        public long total {get;set;}
    }
    public Phase ReadProgress(int pid) {
        try {
            using(var f=new FileStream(Progress,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                if(f.Length>16384) return null;
                using(var reader=new StreamReader(f)) {
                    var p=new JavaScriptSerializer().Deserialize<Phase>(reader.ReadToEnd());
                    return p!=null && p.pid==pid ? p : null;
                }
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {} catch(InvalidOperationException) {} catch(OverflowException) {} catch(FormatException) {}
        return null;
    }
}
