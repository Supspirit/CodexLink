using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace CodexLink;
internal sealed class Row { public int Index; public string Text=""; }
internal sealed class Frame
{
    public bool Exists,Bom;
    public string Hash="";
    public Row[] Parts=Array.Empty<Row>();
    public int[] DetachedComments=Array.Empty<int>();
}
internal sealed class Change
{
    public Frame Previous=new();
    public Frame? Baseline,PriorBaseline;
    public string Next="",Owner="",PriorOwner="";
    public bool CanUndo;
}
internal sealed class ExternalEditException:IOException {}
internal sealed class EnvironmentStore
{
    public string Root{get;}
    public string Home{get;}
    public string Target=>Path.Combine(Home,".env");
    string State=>Path.Combine(Root,"change.bin");
    string Journal=>Path.Combine(Root,"pending.bin");
    readonly byte[] entropy;
    internal EnvironmentStore(string home,string settings){
        if(!Compat.Full(home)||!Compat.Full(settings))throw new InvalidDataException();
        Home=Path.GetFullPath(home).TrimEnd('\\');
        entropy=Encoding.UTF8.GetBytes("CodexLink/3/"+Home.ToUpperInvariant());
        Root=Path.Combine(settings,EnvDoc.Digest(entropy).Substring(0,20));
    }
    public static EnvironmentStore Default(){
        var home=Environment.GetEnvironmentVariable("CODEX_HOME");
        if(string.IsNullOrWhiteSpace(home))home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
        return new EnvironmentStore(home!,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexLink","Env"));
    }
    static void CheckPath(string p){
        if((File.Exists(p)||Directory.Exists(p))&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
            throw new IOException("路径为重定向链接，已停止修改。");
    }
    internal EnvDoc Read(){
        CheckPath(Home); CheckPath(Target);
        if(!Directory.Exists(Home)||Directory.Exists(Target))throw new InvalidDataException();
        if(!File.Exists(Target))return new EnvDoc(null);
        if(new FileInfo(Target).Length>1048576)throw new InvalidDataException();
        return new EnvDoc(File.ReadAllBytes(Target));
    }
    static void Atomic(string path,byte[] data,bool replace){
        string tmp=Path.Combine(Path.GetDirectoryName(path)!,".cl-"+Guid.NewGuid().ToString("N")+".tmp");
        try{
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                stream.Write(data,0,data.Length);stream.Flush(true);
            }
            CheckPath(path);
            if(replace)File.Replace(tmp,path,null);
            else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    Change? Load(string path){
        CheckPath(Root);CheckPath(path);
        if(!File.Exists(path))return null;
        if(new FileInfo(path).Length>524288)throw new InvalidDataException();
        byte[] raw=ProtectedData.Unprotect(File.ReadAllBytes(path),entropy,DataProtectionScope.CurrentUser);
        return new JavaScriptSerializer().Deserialize<Change>(Encoding.UTF8.GetString(raw))??throw new InvalidDataException();
    }
    void Save(string path,Change c){
        var raw=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(c));
        Atomic(path,ProtectedData.Protect(raw,entropy,DataProtectionScope.CurrentUser),File.Exists(path));
    }
    // If interrupted after the file replacement, use the matching pending record for undo.
    Change? Match(EnvDoc doc){
        var pending=Load(Journal);
        if(pending?.Next==doc.Hash)return pending;
        var change=Load(State);
        if(change?.Next==doc.Hash)return change;
        if(change?.Baseline!=null||pending!=null&&pending.Previous.Hash!=doc.Hash)
            throw new ExternalEditException();
        return null;
    }
    static Profile Describe(EnvDoc doc,Change? change)=>new Profile(doc.Port,change?.Owner??"",doc.Enabled,doc.Partial,
        doc.Hash,change?.Baseline!=null,change?.CanUndo==true);
    public Profile Get(){
        var doc=Read();return Describe(doc,Match(doc));
    }
    public Profile Apply(Profile preview,int port,string owner,Func<bool> verify,bool undo=false){
        using var guard=new Mutex(false,@"Local\CodexLink.Env.v3");
        try{if(!guard.WaitOne(1500))throw new IOException("另一窗口正在保存，请重试。");}catch(AbandonedMutexException){}
        try{
            var before=Read();
            var last=Match(before);
            if(Describe(before,last)!=preview)throw new IOException("预览后配置已变化，未覆盖。请刷新后重试。");
            var next=new Change {Previous=before.Capture(),PriorBaseline=last?.Baseline,PriorOwner=last?.Owner??"",CanUndo=!undo};
            EnvDoc after;
            if(undo){
                if(last==null||!last.CanUndo)throw new IOException("没有可撤销的变更。");
                after=before.Restore(last.Previous);
                next.Baseline=last.PriorBaseline;next.Owner=last.PriorOwner;
            }else if(port==0){
                after=last?.Baseline!=null?before.Restore(last.Baseline):before;
                if(after.Enabled)after=after.Off(next.Previous);
            }else{
                if(string.IsNullOrEmpty(owner))throw new InvalidDataException();
                after=before.Set(port);
                next.Baseline=last?.Baseline??before.Capture();
                next.Owner=owner;
            }
            if(before.Hash==after.Hash)return preview;
            next.Next=after.Hash;
            if(!verify())throw new IOException("监听已变化，未修改配置。");
            Directory.CreateDirectory(Root);CheckPath(Root);
            if(last!=null&&File.Exists(Journal))Save(State,last);
            Save(Journal,next);
            if(Read().Hash!=before.Hash)throw new IOException("文件已变化，请重新核对。");
            try{
                if(after.Exists)Atomic(Target,after.Bytes(),before.Exists);
                else File.Delete(Target);
                if(Read().Hash!=next.Next||!verify())throw new IOException("复查未通过，已请求回滚。");
                Save(State,next);
            }catch{
                if(Read().Hash==next.Next){
                    if(before.Exists)Atomic(Target,before.Bytes(),after.Exists);
                    else File.Delete(Target);
                }
                if(Read().Hash==before.Hash&&File.Exists(Journal))File.Delete(Journal);
                throw;
            }
            try{File.Delete(Journal);}catch(IOException){}catch(UnauthorizedAccessException){}
            return Get();
        }finally{guard.ReleaseMutex();}
    }
}
