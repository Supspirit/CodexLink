using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace CodexLink;

internal sealed class RouteNode
{
    public string Key { get; }
    public string Name { get; }
    internal readonly Dictionary<string,object> Options;
    public RouteNode(string label,Dictionary<string,object> options){
        Options=options;
        Name=label;
        using var sha=SHA256.Create();
        var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(options));
        Key=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
    }
    public override string ToString()=> Name;
}
internal sealed class Catalog
{
    internal const int Limit=120;
    public List<RouteNode> Nodes=new();
    public string Current="跟随 Clash";
    public int Skipped;
    public static string Folder=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
         "io.github.clash-verge-rev.clash-verge-rev");
    internal static string Read(string file){
        var fi=new FileInfo(file);
        if(!fi.Exists || fi.Length>6*1024*1024 || (fi.Attributes & FileAttributes.ReparsePoint)!=0)return "";
        return File.ReadAllText(file);
    }
    // Only consume local cached files explicitly named by the profile index. Never resolve a subscription URL.
    public static Catalog Load(bool includeOther=true){
        var result=new Catalog();
        try {
            string active=Read(Path.Combine(Folder,"clash-verge.yaml"));
            result.Parse(active);
            if(result.Nodes.Count==1 && result.Skipped==0 && Regex.IsMatch(active,@"(?m)^- MATCH,"))
                result.Current=result.Nodes[0].Name+" · 配置";
            if(!includeOther) return result;
            var profiles=Path.Combine(Folder,"profiles");
            if(!Directory.Exists(profiles)||(File.GetAttributes(profiles)&FileAttributes.ReparsePoint)!=0)return result;
            foreach(Match m in Regex.Matches(Read(Path.Combine(Folder,"profiles.yaml")),
               @"(?m)^[ \t]+file:[ \t]*['""]?([a-zA-Z0-9_-]+\.ya?ml)['""]?[ \t]*\r?$")){
                if(result.Nodes.Count>=Limit) break;
                try { result.Parse(Read(Path.Combine(profiles,m.Groups[1].Value))); } catch(IOException){}
            }
        } catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException){}
        return result;
    }
    internal static string Clean(string text){
        string t=text.Trim();
        if(t.Length>=2&&t[0]=='"' &&t[t.Length-1]=='"')
            return new JavaScriptSerializer().Deserialize<string>(t);
        if(t.Length>=2&&t[0]=='\''&&t[t.Length-1]=='\'') return t.Substring(1,t.Length-2).Replace("''","'");
        return t;
    }
    static IEnumerable<string> Flow(string value){
        int start=0;char quoted='\0';
        for(int i=0;i<value.Length;i++){
            char c=value[i];
            if(quoted!='\0'){
                if(quoted=='"'&&c=='\\') i++;
                else if(c==quoted)quoted='\0';
            } else if(c=='\''||c=='"')quoted=c;
            else if(c==','){yield return value.Substring(start,i-start);start=i+1;}
        }
        if(quoted!='\0')throw new FormatException();
        yield return value.Substring(start);
    }
    static readonly HashSet<string> Fields=new(
       ("name type server port tls servername sni client-fingerprint uuid udp cipher alterId flow network password security " +
        "encryption packet-encoding obfs obfs-password tfo reality-opts public-key short-id support-x25519mlkem768 " +
        "ws-opts path headers Host grpc-opts grpc-service-name alpn fingerprint up down skip-cert-verify").Split(' '));
    static void Field(Dictionary<string,object> dict,string field){
        int split=field.IndexOf(':');
        if(split<1)throw new FormatException();
        string k=Clean(field.Substring(0,split)),v=Clean(field.Substring(split+1));
        if(!Fields.Contains(k)||dict.ContainsKey(k)||v.Length>2048||v.Any(char.IsControl))throw new FormatException();
        if(k=="skip-cert-verify"){dict[k]=false;return;}
        if(k=="port"||k=="alterId"){dict[k]=int.Parse(v);return;}
        if(k is "tls" or "udp" or "tfo" or "support-x25519mlkem768"){dict[k]=bool.Parse(v);return;}
        if(k=="alpn"&&v.StartsWith("[")&&v.EndsWith("]")){dict[k]=Flow(v.Substring(1,v.Length-2)).Select(Clean).ToArray();return;}
        if(v.StartsWith("{")||v.StartsWith("[")||v.StartsWith("*")||v.StartsWith("&")) throw new FormatException();
        dict[k]=v;
    }
    // Reject unrecognised YAML structures. Construct a fresh, restricted JSON object rather than executing raw YAML.
    static Dictionary<string,object> Decode(List<string> lines){
        var map=new Dictionary<string,object>();
        var first=lines[0].Trim();
        if(first.StartsWith("{")&&first.EndsWith("}")&&lines.Count==1){
            foreach(var part in Flow(first.Substring(1,first.Length-2)))Field(map,part);
        }else{
            int indent=lines[0].Length-lines[0].TrimStart().Length;
            var levels=new Stack<(int Offset, Dictionary<string,object> Map)>();
            levels.Push((indent,map));
            foreach(var l in lines){
                int at=l.Length-l.TrimStart().Length;
                while(levels.Count>1&&levels.Peek().Offset>at)levels.Pop();
                if(at!=levels.Peek().Offset)throw new FormatException();
                var parent=levels.Peek().Map;
                var part=l.Trim();
                if(part.EndsWith(":")){
                    string k=part.Substring(0,part.Length-1);
                    if(k is not ("reality-opts" or "ws-opts" or "grpc-opts" or "headers"))throw new FormatException();
                    var sub=new Dictionary<string,object>();parent[k]=sub;levels.Push((at+2,sub));
                } else Field(parent,part);
            }
        }
        return map;
    }
    internal void Parse(string yaml){
        var rows=new List<string>();int depth=-1;
        void Finish(){
            if(rows.Count==0)return;
            try{
                var opts=Decode(rows);
                if(!opts.TryGetValue("type",out var type)||type is not ("vless" or "vmess" or "ss" or "trojan" or "hysteria2" or "tuic" or "anytls")
                   ||!opts.TryGetValue("server",out var host)||host is not string address||Uri.CheckHostName(address)==UriHostNameType.Unknown
                   ||!opts.TryGetValue("port",out var port)||port is not int p||p<1||p>65535)throw new FormatException();
                string name=opts["name"].ToString();
                if(name.Length==0 || name.Length>55 || Regex.IsMatch(name,@"(?i)流量|重置|到期|过期|更新订阅|公告|重启路由|剩余|网址|官网|套餐|失效|客服|最新修改|请使用|请勿|https?[:：]|://|www\.|\.com\b|\.net\b|expire|traffic|@|[a-z0-9_-]{28,}"))throw new FormatException();
                opts.Remove("name");
                opts["skip-cert-verify"]=false;
                var n=new RouteNode(name,opts);
                if(!Nodes.Any(x=>x.Key==n.Key)) Nodes.Add(n);
            }catch(Exception ex) when(ex is FormatException or ArgumentException or KeyNotFoundException or OverflowException or InvalidOperationException){Skipped++;}
            finally{rows.Clear();}
        }
        bool inside=false;
        foreach(var raw in yaml.Split('\n')){
            string l=raw.TrimEnd();
            if(!inside){if(l=="proxies:")inside=true;continue;}
            string t=l.TrimStart();
            if(t.Length==0||t.StartsWith("#"))continue;
            int ind=l.Length-t.Length;
            if(ind==0&&!t.StartsWith("- "))break;
            if(t.StartsWith("- ") && (depth<0||ind==depth)){
                Finish();if(Nodes.Count>=Limit)return;
                depth=ind;
                rows.Add(new string(' ',depth+2)+t.Substring(2));
            }else if(rows.Count>0)rows.Add(l);
        }
        Finish();
    }
    public RouteNode? Find(string? key)=>Nodes.FirstOrDefault(n=>n.Key==key);
}
