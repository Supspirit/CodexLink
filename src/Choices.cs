using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
namespace CodexLink;

internal partial class Dashboard
{
    void Quick(){
        message="";
        _=Refresh(true,true,false);
    }
    async void PickNodes(bool repair){
        var available=loadCatalog(true);
        if(available.Nodes.Count==0||LocalCore.Binary()==null){
            Tell("当前没有可用的本地 Clash Verge 节点或内核。请检查安装及订阅，仍可使用一键诊断。");return;
        }
        string desc=$"将比较本机缓存中 {available.Nodes.Count} 条候选线路，并在可用时对比当前代理。跳过公告、不兼容项和重复项。";
        var pane=Col(Text(desc,14,Ink,true),
            Space(Text("先测两项服务，再复测入围节点。最多对 4 条线路分别上传 1.5 MB 随机数据。可能需要几分钟，可随时取消。",13,Muted),0,12),
            Space(Text("使用本机 Clash Verge 内核单独测试，不改全局节点。测试访问 chatgpt.com、codex-cloud-backend.chatgpt.com 和 speed.cloudflare.com。节点和服务可见连接来源。",13,Muted),0,12));
        if(!await Ask(repair?"修复前先比较线路":"节点优选",pane,"开始优选"))return;
        Run(async ct=>{
            var local=await Task.Run(()=>Machine.Inspect(saved.Port),ct);
            ct.ThrowIfCancellationRequested();
            var current=local.Listener(saved.Port>0?saved.Port:local.Suggested);
            if(settingsError||current!=null&&!Diagnostic.Approved(current,saved,current.Port))current=null;
            var progress=new Progress<string>(s=>{if(IsLoaded&&busy){status=s;Draw();}});
            var entries=await Task.Run(()=>Ranking.Run(available.Nodes,current,
                current?.Process=="verge-mihomo"?available.Current:"本地代理",progress,ct),ct);
            ct.ThrowIfCancellationRequested();
            scores=entries;ranked=DateTime.UtcNow;catalog=available;info=local;
            status="优选完成";
            var best=Score.Best(entries);
            message=best==null?"暂无完整通过测试的线路。":best.Key==""?"建议继续使用当前 Clash 线路。":"优选完成，请查看排名。";
            if(IsLoaded)Go(View.Ranking);
        },"准备独立测速…");
    }
    void ShowRanking(){if(scores.Length>0)Go(View.Ranking);}
    StackPanel RankingPage(){
        if(scores.Length==0)return Col(Notice("暂无结果","请返回首页重新优选。"));
        var best=Score.Best(scores);
        bool outdated=DateTime.UtcNow-ranked>TimeSpan.FromMinutes(15);
        var title=outdated?"结果已过期，请重新优选。":best==null?"本轮没有可靠推荐":best.Key==""?"推荐继续跟随 Clash":"推荐  "+best.Name;
        var rows=Col();
        foreach(var n in scores.OrderByDescending(x=>x==best)){
            var row=Col(Text((n.Key==""?"[Clash] ":"")+n.Name,13,Ink,true),
                Space(Text(n.Delay+"   ·   "+n.Stability+"   ·   上传 "+Score.Speed(n.Upload),12,Muted),0,4));
            var label=n==best&&!outdated?"推荐":n.Reliable?"通过":"未入选";
            if(rows.Children.Count>0)rows.Children.Add(Rule());
            rows.Children.Add(Space(GridOf("27 * A",Text((rows.Children.Count/2+1).ToString("00"),12,Muted),Space(row,0,0,8),Badge(label,!n.Reliable)),0,10,0,10));
        }
        return Col(Notice(title,$"共 {scores.Length} 条线路，{scores.Count(n=>n.Reliable)} 条完整通过。仅推荐，不切换全局节点。",best==null||outdated),
            Card(rows,13),Space(Text("优先比较上传用时，再看响应和波动。未入围的线路不会上传测速。",12,Muted),0,12));
    }
}
