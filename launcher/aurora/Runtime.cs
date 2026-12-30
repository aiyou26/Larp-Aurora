// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Reflection;
using System.Net;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Threading;
using System.Collections.Generic;

// Only pinned publisher endpoints and explicitly named files are accepted.
// Packages are verified before extraction; the final DLL is checked again.
internal static class Runtime {
    internal sealed class Part {
        public string Name, Url, PackageHash, Entry, Digest;
        public int Packed, Size;
        public string At(string root){return Path.Combine(root,Name.Replace('/','\\'));}
        public bool Valid(string root) {
            var file=new FileInfo(At(root));
            if(!file.Exists || file.Length!=Size)return false;
            using(var input=file.OpenRead())return Hash(input)==Digest;
        }
    }
    internal static string Hash(Stream input) {
        using(var sha=new SHA256Cng())return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
    }
    public static List<Part> Missing(string root){return Missing(root,null);}
    internal static List<Part> Missing(string root,List<string> optional){
        var missing=new List<Part>();
        foreach(string catalog in optional==null?new[]{"runtime.txt"}:new[]{"runtime.txt","optional.txt"})
        using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(catalog))){
            string row;
            while((row=reader.ReadLine())!=null){
                var p=row.Split('|');
                var part=new Part {Name=p[0],Url=p[1],Packed=int.Parse(p[2]),PackageHash=p[3],Entry=p[4],Size=int.Parse(p[5]),Digest=p[6]};
                if(catalog=="optional.txt" && !optional.Contains(Path.GetFileName(part.Name)))continue;
                if(!part.Valid(root))missing.Add(part);
            }
        }
        if(optional!=null && optional.Contains("OpenNrRrRuntime.dll")){
            foreach(var part in OpenRrParts())if(!part.Valid(root))missing.Add(part);
        }
        return missing;
    }
    internal static IEnumerable<Part> OpenRrParts(){
        using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("openrr.txt"))){
            var package=reader.ReadLine().Split('|');
            string row;
            while((row=reader.ReadLine())!=null){
                var p=row.Split('|');
                yield return new Part{Name="bin/openrr/"+p[0],Entry=p[0],Size=int.Parse(p[1]),Digest=p[2],
                    Url=package[0],Packed=int.Parse(package[1]),PackageHash=package[2]};
            }
        }
    }
    static bool PublicHost(Uri url){
        if(url.Scheme!="https" || !url.IsDefaultPort || url.UserInfo!="")return false;
        switch(url.Host.ToLowerInvariant()){
            case "github.com": case "release-assets.githubusercontent.com":
            case "objects.githubusercontent.com": case "raw.githubusercontent.com":
            case "download.visualstudio.microsoft.com": case "api.nuget.org":
            case "globalcdn.nuget.org": return true;
            default:return false;
        }
    }
    internal static byte[] Fetch(Part part,Action<long> report,CancellationToken stop) {
        byte[] data=new byte[part.Packed];
        using(var target=new MemoryStream(data,true))FetchTo(part,target,report,stop);
        return data;
    }
    // Larger bundles stream directly into a portable staging file.
    internal static void FetchTo(Part part,Stream target,Action<long> report,CancellationToken stop){
        var buffer=new byte[65536];
        int used=0;
        for(int attempt=0;attempt<4;attempt++){
            stop.ThrowIfCancellationRequested();
            try {
                Uri url=new Uri(part.Url);
                for(int hop=0;hop<5;hop++){
                    if(!PublicHost(url))throw new InvalidDataException(I18n.T("下载地址不属于已批准的官方源。"));
                    var request=(HttpWebRequest)WebRequest.Create(url);
                    request.UserAgent="Larp-Aurora/1.0";
                    request.AllowAutoRedirect=false;
                    request.Timeout=30000;request.ReadWriteTimeout=35000;
                    if(used>0)request.AddRange(used);
                    using(stop.Register(request.Abort))
                    using(var response=(HttpWebResponse)request.GetResponse()){
                        int code=(int)response.StatusCode;
                        if(code>=300 && code<400){url=new Uri(url,response.Headers["Location"]);continue;}
                        if(code==200){used=0;target.Position=0;}
                        else if(code!=206 || !String.Equals(response.Headers["Content-Range"],
                            "bytes "+used+"-"+(part.Packed-1)+"/"+part.Packed,StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException(I18n.T("无法验证断点续传的文件范围。"));
                        if(response.ContentLength>=0 && response.ContentLength!=part.Packed-used)
                            throw new InvalidDataException(I18n.T("官方文件长度与清单不同，下载已停止。"));
                        using(var stream=response.GetResponseStream()){
                            while(used<part.Packed){
                                stop.ThrowIfCancellationRequested();
                                int read=stream.Read(buffer,0,Math.Min(65536,part.Packed-used));
                                if(read==0)throw new EndOfStreamException();
                                target.Write(buffer,0,read);used+=read;report(used);
                            }
                        }
                        return;
                    }
                }
                throw new InvalidDataException(I18n.T("重定向次数过多。"));
            }catch(WebException){stop.ThrowIfCancellationRequested();if(attempt==3)throw;}
             catch(IOException){stop.ThrowIfCancellationRequested();if(attempt==3)throw;}
            stop.WaitHandle.WaitOne(800*(1+attempt));
        }
        throw new IOException(I18n.T("连接失败。"));
    }
    internal static void Extract(string root,Part part,byte[] package,CancellationToken stop){
        ExtractChecked(root,part,package,stop,false);
    }
    static void ExtractChecked(string root,Part part,byte[] package,CancellationToken stop,bool verified){
        string path=part.At(root);
        string temp=Path.Combine(Path.GetDirectoryName(path),Path.GetRandomFileName());
        using(var source=new MemoryStream(package,false)){
            if(package.Length!=part.Packed || (!verified && Hash(source)!=part.PackageHash))
                throw new InvalidDataException(part.Name+I18n.T(" 下载文件校验失败。"));
            source.Position=0;
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            try{
                using(var archive=part.Entry.Length==0?null:new ZipArchive(source,ZipArchiveMode.Read,true))
                using(var input=archive==null?(Stream)source:archive.GetEntry(part.Entry).Open())
                using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                    byte[] buf=new byte[65536];
                    int n;
                    while((n=input.Read(buf,0,buf.Length))!=0) {
                        stop.ThrowIfCancellationRequested();
                        if(output.Length+n>part.Size)throw new InvalidDataException(part.Name+I18n.T(" 超出预期大小。"));
                        output.Write(buf,0,n);
                    }
                    output.Position=0;
                    if(output.Length!=part.Size || Hash(output)!=part.Digest)
                        throw new InvalidDataException(part.Name+I18n.T(" 解包校验失败。"));
                }
                stop.ThrowIfCancellationRequested();
                if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }
    internal static void InstallPackage(string root,IEnumerable<Part> group,byte[] bytes,CancellationToken stop){
        string digest;
        using(var input=new MemoryStream(bytes,false))digest=Hash(input);
        foreach(var part in group){
            stop.ThrowIfCancellationRequested();
            if(part.PackageHash!=digest)throw new InvalidDataException(part.Name+I18n.T(" 下载文件校验失败。"));
            ExtractChecked(root,part,bytes,stop,true);
        }
    }
    public static long Total(IEnumerable<Part> list){
        return list.GroupBy(p=>p.Url).Sum(group=>(long)group.First().Packed);
    }
    public static void Install(string root,List<Part> list,Action<string,long> report,CancellationToken stop){
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        long progress=0;
        var options=new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism=3,CancellationToken=stop };
        try{
            System.Threading.Tasks.Parallel.ForEach(list.GroupBy(p=>p.Url),options,group=>{
                stop.ThrowIfCancellationRequested();
                Part first=group.First();
                string label=Path.GetFileName(new Uri(first.Url).LocalPath);
                long sent=0;
                report(label,Interlocked.Read(ref progress));
                var bytes=Fetch(first,n=>{
                    if(n-sent>=262144 || n==first.Packed){
                        long sum=Interlocked.Add(ref progress,n-sent);
                        sent=n;report(label,sum);
                    }
                },stop);
                InstallPackage(root,group,bytes,stop);
            });
        }catch(AggregateException e){throw new IOException(e.Flatten().InnerExceptions.First().Message,e);}
    }
}
