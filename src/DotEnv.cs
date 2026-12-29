using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace CodexLink;
internal record Profile(int Port=0,string Owner="",bool Enabled=false,bool Partial=false,string Revision="",bool Managed=false,bool CanUndo=false);

internal sealed class EnvDoc
{
    internal static readonly string[] Keys={"HTTP_PROXY","HTTPS_PROXY","NODE_USE_ENV_PROXY","NO_PROXY"};
    internal const string Local="localhost,127.0.0.1,::1,[::1],.localhost,.local";
    internal readonly bool Exists,Bom;
    internal readonly string Hash;
    internal readonly string[] Lines;
    internal readonly Dictionary<string,int> Rows=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,string> values=new(StringComparer.OrdinalIgnoreCase);
    static readonly UTF8Encoding Utf=new(false,true);
    static readonly Regex Assign=new(@"^(?<head>[ \t]*(?:export[ \t]+)?(?<key>[a-zA-Z_][\w.]*)[ \t]*=[ \t]*)(?<q>['""]?)(?<v>[^'""]*?)\k<q>(?<end>[ \t]*(?:#.*)?(?:\r?\n)?\z)");
    internal static string Digest(byte[] b){
        using var sha=SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","");
    }
    static byte[] Encode(bool bom,IEnumerable<string> lines){
        return Utf.GetBytes((bom?"\uFEFF":"")+string.Concat(lines));
    }
    internal EnvDoc(byte[]? bytes){
        Exists=bytes!=null;
        Hash=bytes==null?"missing":Digest(bytes);
        string all=Utf.GetString(bytes??Array.Empty<byte>());
        Bom=all.Length>0&&all[0]=='\uFEFF';
        if(Bom)all=all.Substring(1);
        if(all.Length>1048576||all.Contains("\0")||Regex.IsMatch(all,@"\r(?!\n)"))throw new InvalidDataException();
        Lines=Regex.Matches(all,@"[^\r\n]*(?:\r?\n|\z)").Cast<Match>().Where(m=>m.Length>0).Select(m=>m.Value).ToArray();
        for(int i=0;i<Lines.Length;i++){
            var text=Lines[i].Trim();
            if(text==""||text.StartsWith("#"))continue;
            var head=Regex.Match(text,@"^(?:export\s+)?([a-zA-Z_][\w.]*)\s*=\s*(.*)$");
            if(!head.Success)throw new InvalidDataException();
            var name=head.Groups[1].Value.ToUpperInvariant();
            string raw=head.Groups[2].Value;
            if(raw.EndsWith("\\")||((raw.StartsWith("'")||raw.StartsWith("\""))&&
                !Regex.IsMatch(raw,@"^(?:'(?:[^'\\]|\\.)*'|""(?:[^""\\]|\\.)*"")\s*(?:#.*)?$")))
                throw new InvalidDataException();
            if(name=="ALL_PROXY")throw new InvalidDataException();
            if(!Keys.Contains(name))continue;
            if(Lines[i].Length>4096)throw new InvalidDataException();
            var m=Assign.Match(Lines[i]);
            if(!m.Success||Rows.ContainsKey(name))throw new InvalidDataException();
            string value=m.Groups["v"].Value;
            if(name=="NODE_USE_ENV_PROXY"){
                if(value!="1"&&value!="0")throw new InvalidDataException();
            }else if(name=="NO_PROXY"){
                if(!Regex.IsMatch(value,@"^[a-zA-Z0-9_.:, \[\]*/-]*$")||value.Split(',').Any(x=>x.Trim()=="*"))throw new InvalidDataException();
            }else if(!Regex.IsMatch(value,@"^http://(?:127\.0\.0\.1|localhost):\d{1,5}/?$",RegexOptions.IgnoreCase)||PortOf(value)==0)
                throw new InvalidDataException();
            Rows[name]=i;values[name]=value;
        }
    }
    static int PortOf(string v)=>Uri.TryCreate(v,UriKind.Absolute,out var u)&&u.Port>=1&&u.Port<=65535?u.Port:0;
    string Value(string k)=>values.TryGetValue(k,out var v)?v:"";
    string[] Bypass=>Value("NO_PROXY").Split(',').Select(x=>x.Trim()).Where(x=>x.Length>0).ToArray();
    internal int Port=>Math.Max(PortOf(Value("HTTP_PROXY")),PortOf(Value("HTTPS_PROXY")));
    internal bool Enabled=>Port>0&&PortOf(Value("HTTP_PROXY"))==PortOf(Value("HTTPS_PROXY"))&&Value("NODE_USE_ENV_PROXY")=="1"
        &&Local.Split(',').All(k=>Bypass.Contains(k,StringComparer.OrdinalIgnoreCase));
    internal bool Partial=>!Enabled&&Rows.Keys.Any(k=>k!="NO_PROXY");
    internal Frame Capture()=>new Frame{
        Exists=Exists,Bom=Bom,Hash=Hash,
        Parts=Rows.Values.OrderBy(i=>i).Select(i=>new Row{Index=i,Text=Lines[i]}).ToArray()
    };
    internal EnvDoc Restore(Frame f){
        var lines=Lines.Where((l,i)=>!Rows.ContainsValue(i)&&!f.DetachedComments.Contains(i)).ToList();
        foreach(var part in f.Parts)lines.Insert(part.Index,part.Text);
        if(!f.Exists&&lines.Count>0)throw new InvalidDataException();
        var result=new EnvDoc(f.Exists?Encode(f.Bom,lines):null);
        if(result.Hash!=f.Hash)throw new InvalidDataException();
        return result;
    }
    internal EnvDoc Set(int port){
        if(port<1||port>65535)throw new ArgumentOutOfRangeException();
        string end=Lines.FirstOrDefault(x=>x.EndsWith("\n"))?.EndsWith("\r\n")==false?"\n":"\r\n";
        string address="http://127.0.0.1:"+port;
        var bypass=Bypass.Concat(Local.Split(',')).Distinct(StringComparer.OrdinalIgnoreCase);
        var data=new[]{address,address,"1",string.Join(",",bypass)};
        var updated=Lines.ToArray();var add=new List<string>();
        for(int i=0;i<Keys.Length;i++){
            string key=Keys[i];
            if(Rows.TryGetValue(key,out var index)){
                var m=Assign.Match(updated[index]);var v=m.Groups["v"];
                updated[index]=updated[index].Substring(0,v.Index)+data[i]+updated[index].Substring(v.Index+v.Length);
            }else add.Add(key+"="+data[i]+end);
        }
        var result=new EnvDoc(Encode(Bom,add.Concat(updated)));
        if(!result.Enabled||result.Port!=port)throw new InvalidDataException();
        return result;
    }
    // Pre-existing scheme: retain custom exclusions, never remove unrelated lines or the existing file.
    internal EnvDoc Off(Frame previous){
        if(!Enabled)throw new InvalidOperationException("仅允许关闭已识别的完整代理设置。");
        var remove=new HashSet<int>(Rows.Values);
        if(Bypass.Except(Local.Split(','),StringComparer.OrdinalIgnoreCase).Any())remove.Remove(Rows["NO_PROXY"]);
        var remaining=new List<string>();
        var detached=new List<int>();
        for(int i=0;i<Lines.Length;i++){
            if(!remove.Contains(i)){remaining.Add(Lines[i]);continue;}
            int marker=Lines[i].IndexOf('#');
            if(marker<0)continue;
            detached.Add(remaining.Count);
            remaining.Add(Lines[i].Substring(marker));
        }
        previous.DetachedComments=detached.ToArray();
        return new EnvDoc(Encode(Bom,remaining));
    }
    internal byte[] Bytes()=>Encode(Bom,Lines);
}
