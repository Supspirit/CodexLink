using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace CodexLink;
internal partial class Dashboard
{
    Border Rule()=>new Border{Height=1,Background=Edge};
    Border Group(params FrameworkElement[] entries){
        var rows=Col();
        foreach(var entry in entries){
            if(rows.Children.Count>0)rows.Children.Add(Rule());
            rows.Children.Add(Space(entry,0,10,0,10));
        }
        var card=Card(rows);
        card.Padding=new Thickness(14,3,14,3);
        return Space(card,0,0,0,11);
    }
    Grid Line(string icon,string name,string note,FrameworkElement? end=null){
        var label=Col(Text(name,14,Ink,true));
        if(note.Length>0)label.Children.Add(Space(Text(note,12,Muted),0,4));
        return GridOf("27 * A",Glyph(icon,Strong,16),Space(label,0,0,8),end??new Border());
    }
    Grid Tabs(){
        return GridOf("* * *",new[]{"服务测试","重试记录","本机环境"}.Select((name,i)=>
            Space(TaskButton(name,()=>{tab=i;Draw(0);},tab==i,"",true),i==0?0:3,0,i==2?0:3)).ToArray());
    }
    StackPanel DiagnosisPage(){
        var r=report;
        var body=Col(Space(Tabs(),0,0,0,12));
        if(settingsError)body.Children.Add(Notice("配置已保护",ProtectedReason,true));
        if(r==null){
            body.Children.Add(Notice("还没有检查结果","刷新可查看本机状态，也可以选择检查项目。"));
        }else if(tab==0){
            body.Children.Add(Notice(r.Head,r.Detail,r.NetworkError||r.Slow||r.Proxy!="可连接"||r.Events.Retries>0));
            Grid Probe(string icon,string title,Result result){
                var detail=result.Status.HasValue?"HTTP "+result.Status:"";
                if(result.Ms.HasValue)detail+=(detail==""?"":"  ·  ")+result.Ms+" ms";
                if(ReferenceEquals(result,r.Upload)&&result.Ok)detail+="  ·  "+Score.Speed(result);
                return Line(icon,title,detail,Badge(result.State,!result.Ok&&result.State!="未测"));
            }
            body.Children.Add(Group(
                Probe("\uE753","ChatGPT 服务",r.Service),
                Probe("\uE968","Codex 云端",r.Cloud),
                Probe("\uE898","单连接上传",r.Upload)));
            body.Children.Add(Space(Text("401 或 405 表示服务有响应，账号状态未验证。上传测试使用 1.5 MB 随机数据，耗时含建连和等待响应。",12,Muted),0,0,0,14));
        }else if(tab==1){
            var log=r.Events;
            var tabs=RowOf();
            foreach(var pair in new[]{(30,"30 分"),(60,"1 时"),(1440,"24 时")}){
                var button=TaskButton(pair.Item2,()=>Range(pair.Item1),minutes==pair.Item1,"",true);
                button.Padding=new Thickness(8,4,8,4);
                tabs.Children.Add(Space(button,4));
            }
            var chart=Col(GridOf("* A",Text(log.Available?$"重试 {log.Retries} 次":"暂无记录",15,Ink,true),tabs));
            if(log.Available){
                chart.Children.Add(Chart(log));
                chart.Children.Add(GridOf("* A",Text($"{minutes} 分钟前",11,Muted),Text("现在",11,Muted)));
                chart.Children.Add(Space(Rule(),0,12,0,10));
                chart.Children.Add(GridOf("* A",Text($"回退 HTTP  {log.Fallbacks} 次",13,Muted),Text($"约 80 秒中断  {log.Near80} 次",13,log.Near80>0?Alert:Muted,true)));
            }
            body.Children.Add(Space(Card(chart,14),0,0,0,11));
            string history=log.Seconds.Length==0?"暂无可配对的间隔样本。":"最近的间隔（秒）  "+string.Join("  ·  ",log.Seconds.Skip(Math.Max(0,log.Seconds.Length-10)))+"。";
            body.Children.Add(Notice("本机所有会话",log.Available?
                history+"按轮次关联握手和中断，无法确定断开方。"+(log.Capped?"仅含最近 3000 项相关事件。":""):
                "日志缺失或格式不兼容，无法判断是否存在重试。"));
        }else{
            body.Children.Add(Group(
                Line("\uE7F4","Codex 桌面端",r.HasApp?"已识别安装":"未识别安装",Badge(r.Running?"运行中":"未运行")),
                Line("\uE701","网卡与网关","可用接口 "+(r.Adapter?"已检测":"未检测")+"  ·  默认网关 "+(r.Gateway?"已检测":"未检测")),
                Line("\uE968","本地代理",PortText+"  ·  "+(info?.Listener(Chosen)?.Description??"未监听"),Badge(r.Proxy,r.Proxy!="可连接")),
                Line("\uE839","活动连接",$"当前端口 {r.PathCount} 条  ·  其他非回环 IPv4 {r.External} 条",TaskButton("管理端口",()=>Go(View.Settings),false,"",true))));
            body.Children.Add(Space(Text("统计包含桌面与 CLI 进程。端口处于监听状态时，仍需联网测试验证服务响应。",12,Muted),0,0,0,12));
        }
        var export=TaskButton("导出报告",Export,false,"\uE896");
        export.IsEnabled=!busy&&r!=null;
        body.Children.Add(GridOf("* *",Space(TaskButton("选择检查",ChooseTests,true,"\uE9D9"),0,0,5),Space(export,5)));
        if(r!=null)body.Children.Add(Space(Text($"检查时间  {r.Captured:HH:mm:ss}   ·   刷新只检查本机",12,Muted),0,9));
        return body;
    }
    FrameworkElement UndoRow()=>Line("\uE777","最近一次改动",saved.CanUndo?"仅还原上一次代理变更":"暂无可撤销的记录",
        saved.CanUndo?TaskButton("撤销改动",Undo,false,"",true):null);
    StackPanel Preferences(){
        var body=Col();
        if(settingsError)body.Children.Add(Notice("配置已保护",ProtectedReason,true));
        var edit=TaskButton("检查端口",()=>Configure(true),false,"",true);
        edit.IsEnabled=!busy&&!settingsError;
        body.Children.Add(Group(
            Line("\uE968","Codex 自动优化",settingsError?"需要人工核对":saved.Enabled?(saved.Managed?"已保存到 .env":"已识别现有配置"):saved.Partial?"变量不完整":"尚未启用",Switch()),
            Line("\uE839","本机代理",PortText+"  ·  "+(info?.Listener(Chosen)?.Process??"未监听"),edit),
            UndoRow()));
        body.Children.Add(Group(
            Line("\uE8B7","配置位置",store.Target),
            Line("\uE713","设置与隐私","外观、诊断记录与快照",TaskButton("查看设置",()=>Go(View.Privacy),false,"",true))));
        body.Children.Add(Notice("使用原来的 Codex 图标", "修改后等任务结束，完整退出并重新打开 Codex。代理需保持运行，助手可以退出。"));
        return body;
    }
    StackPanel PrivacyPage(){
        return Col(Group(
            Line("\uE9D5","本次诊断记录","仅保留在本窗口",TaskButton("清除记录",()=>{
                report=null;scores=Array.Empty<Score>();catalog=loadCatalog(false);
                message="";status="";Draw();Tell("本次诊断与排名已清除。代理设置和撤销记录保持不变。");
            },false,"",true)),
            Line("\uE8B7","快照位置",store.Root),
            Line("\uE72E","本地加密","仅备份相关代理设置，使用当前 Windows 用户加密。")),
            Notice("联网与隐私","打开助手只检查本机。主动诊断和优选会访问服务，测速每条上传 1.5 MB 随机数据。不会上传会话或账号。"),
            Space(Text("代理变量供新启动的 Codex 后台和继承变量的子进程使用。删除助手会保留 .env。如需恢复，请先关闭优化或撤销改动。",12,Muted),0,0,0,12),
            Text("CodexLink Lite   0.3.1    ·    Windows x64",12,Strong,true));
    }
}
