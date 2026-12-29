using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace CodexLink;
internal sealed class Score
{
    public readonly string Name,Key;
    public readonly int Port;
    public readonly List<long> Times=new();
    public int Attempts;
    public Result Upload=Result.None;
    public Score(string key,string label,int port){Key=key;Name=label;Port=port;}
    public long Median{get{if(Times.Count==0)return long.MaxValue;var sorted=Times.OrderBy(x=>x).ToArray();return (sorted[(sorted.Length-1)/2]+sorted[sorted.Length/2])/2;}}
    public double Jitter=>Times.Count<2?0:Times.Max()-Times.Min();
    public bool Reliable=>Times.Count==Attempts && Attempts>=4 && Upload.Ok && Upload.Ms>0;
    public double Cost=>Reliable?Upload.Ms!.Value+Median*.65+Jitter*.35:double.PositiveInfinity;
    public string Delay=>Times.Count==0?"未测通":Median+" ms";
    public string Stability=>Attempts==0?"未测":Times.Count+"/"+Attempts+" 次通过";
    public static string Speed(Result r)=>r.Ok&&r.Ms>0?(1500d/r.Ms.Value).ToString("0.00")+" MB/s":r.State=="未测"?"未测":r.State;
    public static Score? Best(IEnumerable<Score> all){
        var sorted=all.Where(n=>n.Reliable).OrderBy(n=>n.Cost).ToList();
        var current=sorted.FirstOrDefault(s=>s.Key=="");
        if(current!=null&&current.Cost<=sorted[0].Cost*1.12)return current;
        return sorted.FirstOrDefault();
    }
}
internal static class Ranking
{
    public const string Api="https://chatgpt.com/backend-api/codex/responses";
    public const string Cloud="https://codex-cloud-backend.chatgpt.com/";
    public const string SpeedUrl="https://speed.cloudflare.com/__up";
    public static async Task<Score[]> Run(List<RouteNode> nodes,PortInfo? current,string label,IProgress<string> progress,CancellationToken ct){
        using var core=await LocalCore.Start(nodes,ct);
        var list=nodes.Select((n,i)=>new Score(n.Key,n.Name,core.Ports[i])).ToList();
        if(current!=null)list.Insert(0,new Score("",label,current.Port));
        bool Owned(Score n)=>n.Key!=""?core.Owns(n.Port):Machine.Connections().Any(r=>r.State==2&&r.Owner==current!.Owner&&r.Port==current.Port);
        async Task<Result> Probe(Score n,string target,bool up){
            ct.ThrowIfCancellationRequested();
            if(!Owned(n))return new Result("监听变化");
            using var timer=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timer.CancelAfter(up?55000:8500);
            try{return await Diagnostic.Request(n.Port,target,up,timer.Token);}
            catch(OperationCanceledException) when(!ct.IsCancellationRequested){return new Result("超时");}
        }
        async Task Round(Score n){
            foreach(var url in new[]{Api,Cloud}){
                var response=await Probe(n,url,false);n.Attempts++;
                if(response.Ok&&response.Ms.HasValue)n.Times.Add(response.Ms.Value);
                else break;
            }
        }
        using var slots=new SemaphoreSlim(5);
        int complete=0;
        await Task.WhenAll(list.Select(async n=>{
            await slots.WaitAsync(ct);
            try {await Round(n);}
            finally{slots.Release();progress.Report($"初测  {Interlocked.Increment(ref complete)} / {list.Count}");}
        }));
        var next=list.Where(r=>r.Times.Count==2).OrderBy(r=>r.Median).Take(6).ToList();
        if(list[0].Key=="" &&list[0].Times.Count==2&&!next.Contains(list[0]))next.Add(list[0]);
        progress.Report("复测服务响应和波动…");
        await Task.WhenAll(next.Select(Round));
        var finalists=next.Where(n=>n.Times.Count==4).OrderBy(n=>n.Median+n.Jitter/2).Take(3).ToList();
        if(list[0].Key=="" &&list[0].Times.Count==4&&!finalists.Contains(list[0]))finalists.Add(list[0]);
        for(int i=0;i<finalists.Count;i++){
            progress.Report($"单独测速  {i+1} / {finalists.Count}");
            finalists[i].Upload=await Probe(finalists[i],SpeedUrl,true);
        }
        ct.ThrowIfCancellationRequested();
        return list.OrderBy(n=>n.Cost).ThenByDescending(n=>n.Times.Count).ThenBy(n=>n.Median).ToArray();
    }
}
