using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Threading;
using System.Threading.Tasks;

namespace CodexLink;
internal static class Ports
{
    internal static PortInfo? Recommend(LocalInfo? local, Profile current){
        if(local==null)return null;
        var system=local.Candidates.FirstOrDefault(p=>p.Registered&&p.Recognized);
        var previous=local.Listener(current.Port);
        if(previous!=null&&current.Owner.Length>0&&previous.Process==current.Owner&&!previous.Recognized)return previous;
        if(system!=null)return system;
        if(previous!=null&&previous.Recognized)return previous;
        var known=local.Candidates.Where(p=>p.Recognized).ToArray();
        return known.Length==1?known[0]:null;
    }
}
internal partial class Dashboard
{
    string ProtectedReason=>externalEdit?".env 已在工具外改动，旧快照无法安全还原。请保留现有文件，按使用说明核对后重新建立快照。":"未写入 .env。请核对文件权限、重复变量、自定义代理、编码或外部改动。保留原文件和快照。";
    const string ScopeNote="仅影响新启动的 Codex 后台及继承变量的子进程。正在运行的任务不变。";
    readonly Func<bool,Catalog> loadCatalog;
    Catalog catalog=new();
    Score[] scores=Array.Empty<Score>();
    DateTime ranked;
    string message="";
    string BaseLabel=>info?.Listener(Chosen)?.Process=="verge-mihomo"?catalog.Current:Chosen==0?"未检测到":"本地代理";
    bool PortChanged=>saved.Enabled&&Ports.Recommend(info,saved) is PortInfo p && p.Port!=saved.Port;
    async void Fix(){
        if(settingsError){Go(View.Settings);return;}
        if(saved.Partial||PortChanged||report?.Proxy!="可连接"){Configure(false);return;}
        if(report.NetworkError||report.Slow){PickNodes(true);return;}
        if(await Confirm("入口配置正常。是否复查两个服务并上传 1.5 MB 随机数据？不会修改代理设置。"))Quick();
    }
    async void ToggleAuto(){
        if(!saved.Enabled){Configure(false);return;}
        string what=saved.Managed?"关闭本工具的代理设置。若启用前已有完整同款配置，也会一并关闭。":"检测到原有的四项配置。将移除这组代理设置，额外的绕过地址会保留。";
        if(await Confirm("关闭 Codex 自动优化？\n"+what+"\n"+store.Target+"\n其余变量保留。可撤销此次操作。\n"+ScopeNote))
            Commit(saved,0,"",()=>true,false);
    }
    async void Undo(){
        if(saved.CanUndo&&await Confirm("仅还原最近一次变更前的代理设置？\n"+store.Target+"\n还原后请确认对应的代理仍在运行。\n"+ScopeNote))
            Commit(saved,0,"",()=>true,true);
    }
    void Commit(Profile expected,int port,string owner,Func<bool> validate,bool undo){
        try{
            saved=store.Apply(expected,port,owner,validate,undo);
            report=null;scores=Array.Empty<Score>();
            message=(undo?"已撤销。":saved.Enabled?"设置已保存。":"优化已关闭。")+"完整退出并重开 Codex 后生效。";
            status=message;
            if(IsLoaded)Tell(message);
        }catch{
            Reload();status=message="无法确认写入。请核对文件、代理和备份状态。";
            if(IsLoaded)Tell("设置已变化、复查未通过或文件不可写。请刷新本地检查后再试。");
        }
        if(IsLoaded)Draw();
    }
    void Configure(bool manual){
        if(settingsError){Tell(ProtectedReason);return;}
        var expected=saved;
        Run(async ct=>{
            var local=await Task.Run(()=>Machine.Inspect(expected.Port),ct);
            ct.ThrowIfCancellationRequested();
            if(!IsLoaded)return;
            info=local;
            var suggestion=Ports.Recommend(local,expected);
            int port=suggestion?.Port??0;
            if(manual||port==0){
                var edit=new TextBox{Text=port>0?port.ToString():"",MaxLength=5,Background=Back,Foreground=Ink,BorderBrush=Edge,Padding=new Thickness(8),FontSize=16};
                if(!await Ask("本机代理端口",Col(Text("请先打开代理软件，再填写 127.0.0.1 的 HTTP 或混合代理端口。请勿填写控制端口。",13,Muted),
                    Space(edit,0,12)), "核对端口"))return;
                if(!int.TryParse(edit.Text,out port)||port<1||port>65535){Tell("端口应为 1 至 65535 的整数。");return;}
            }
            var listener=local.Listener(port);
            if(listener==null||listener.Process=="未知进程"||!await Machine.CanConnect(port,ct)){
                Tell("端口尚未监听。请检查代理软件，未修改 .env。");return;
            }
            if(!listener.Registered||!listener.Recognized){
                if(!await Confirm("监听进程为 "+listener.Process+"。确认它是可信 HTTP 代理后，可通过它向 chatgpt.com 发出一次匿名 HTTPS 请求核对协议。"))return;
                var result=await Diagnostic.Request(port,Ranking.Api,false,ct);
                if(!result.Ok){Tell("端口未通过 HTTPS 验证，保留原设置。");return;}
            }
            ct.ThrowIfCancellationRequested();
            if(expected.Enabled&&expected.Port==port&&expected.Owner.Length>0&&expected.Owner!=listener.Process){
                Tell("监听程序与原记录不同。请先检查软件变动，再手动关闭并重新启用。");return;
            }
            if(expected.Enabled&&expected.Port==port){Tell("现有四项配置已匹配该端口，无需重复写入。");return;}
            string title=expected.Enabled||expected.Partial?"修复代理设置":"启用 Codex 自动优化";
            string change=expected.Port>0?expected.Port+" → "+port:port.ToString();
            if(!await Confirm(title+"？\n"+store.Target+"\n\n本机端口  "+change+" · "+listener.Process+
                "\nHTTP_PROXY 和 HTTPS_PROXY 使用本机代理。\nNODE_USE_ENV_PROXY 设为 1。\nNO_PROXY 保留原列表并补充本地地址。\n\n"+ScopeNote+"\n不改系统代理和快捷方式。可撤销。"))return;
            ct.ThrowIfCancellationRequested();
            bool Valid()=>Machine.Listeners(Machine.Connections(),Machine.SystemPort()).Any(p=>p==listener);
            Commit(expected,port,listener.Process,Valid,false);
        },"正在核对本机代理…");
    }
}
