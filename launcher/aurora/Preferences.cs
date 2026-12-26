// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Reflection;
using System.Collections.Generic;
using System.Text.RegularExpressions;

// Target the engine's scalar options, keeping other sections, comments and bindings intact.
internal sealed class Preferences {
    readonly List<string> lines;
    readonly string original, path, newline;
    static readonly Regex Section=new Regex(@"^\s*\[([A-Za-z0-9_.-]+)\]\s*(?:#.*)?$");
    static readonly Regex Pair=new Regex(@"^(\s*([A-Za-z0-9_-]+)\s*=\s*)(""[^""]*""|'[^']*'|[^\s#]+)(\s*(?:#.*)?)$");
    static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
    public Preferences(string file) {
        path=file;
        original=File.Exists(file)?File.ReadAllText(file,Utf8):null;
        string source=original??(Session.Defaults+"\r\n[graphics]\r\nupscaler = \"fsr\"\r\nupscaler_mode = \"quality\"\r\nfg_backend = \"off\"\r\nfg_multiplier = \"off\"\r\n");
        newline=source.Contains("\r\n")?"\r\n":"\n";
        lines=source.Replace("\r\n","\n").Split('\n').ToList();
    }
    int Locate(string group,string key,out int end) {
        int found=-1; end=-1;
        bool inside=false;
        for(int i=0;i<lines.Count;i++){
            string line=lines[i];
            if(line.TrimStart().StartsWith("[")){
                var header=Section.Match(line);
                inside=header.Success && header.Groups[1].Value==group;
                if(inside){
                    if(end!=-1)throw new InvalidDataException("Duplicate ["+group+"]");
                    end=i+1;
                }
            } else if(inside) {
                var m=Pair.Match(line);
                if(m.Success && m.Groups[2].Value==key){
                    if(found!=-1)throw new InvalidDataException("Duplicate "+group+"."+key);
                    found=i;
                }else if(!m.Success && Regex.IsMatch(line,@"^\s*"+Regex.Escape(key)+@"\s*="))
                    throw new InvalidDataException("Unsupported "+group+"."+key);
                if(!String.IsNullOrWhiteSpace(line))end=i+1;
            }
        }
        return found;
    }
    public string Get(string group,string key,string fallback) {
        int end;
        int i=Locate(group,key,out end);
        return i<0?fallback:Pair.Match(lines[i]).Groups[3].Value.Trim('"','\'');
    }
    public void Set(string group,string key,string value) {
        Raw(group,key,"\""+value+"\"");
    }
    public void Raw(string group,string key,string value) {
        int end;
        int i=Locate(group,key,out end);
        if(i>=0) {
            var m=Pair.Match(lines[i]);
            if(value==null)lines.RemoveAt(i);
            else lines[i]=m.Groups[1].Value+value+m.Groups[4].Value;
        } else if(value!=null) {
            if(end<0) {
                if(lines.Count>0 && lines.Last()!="")lines.Add("");
                lines.Add("["+group+"]"); end=lines.Count;
            }
            lines.Insert(end,key+" = "+value);
        }
    }
    public void Profile(string name) {
        using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("profiles.txt"))) {
            bool active=false;string group="",line;
            while((line=reader.ReadLine())!=null){
                if(line.StartsWith("@")){
                    if(active)break;
                    active=line.Substring(1)==name;continue;
                }
                if(!active || line=="")continue;
                if(line.StartsWith("-")){
                    string[] k=line.Substring(1).Split('|');Raw(k[0],k[1],null);continue;
                }
                if(line.StartsWith("[")){group=line.Trim('[',']');continue;}
                var m=Pair.Match(line);
                if(!m.Success)throw new InvalidDataException(line);
                Raw(group,m.Groups[2].Value,m.Groups[3].Value);
            }
            if(!active)throw new InvalidDataException(name);
        }
        Set("meta","profile",name);
    }
    public void Save() {
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(tmp,String.Join(newline,lines).TrimEnd('\r','\n')+newline,Utf8);
            if(original==null)File.Move(tmp,path);
            else {
                if(File.ReadAllText(path,Utf8)!=original)
                    throw new IOException(I18n.T("配置已更新，请重新打开设置。"));
                File.Replace(tmp,path,null);
            }
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
