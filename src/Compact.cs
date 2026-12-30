using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CodexLink;

internal partial class Dashboard
{
    Button Switch()
    {
        var b=TaskButton("Codex 自动优化",ToggleAuto);
        b.Background=b.BorderBrush=Brushes.Transparent;
        b.Padding=new Thickness(2,0,2,0);
        var dot=new Ellipse{Width=16,Height=16,Fill=Brushes.White,HorizontalAlignment=saved.Enabled?HorizontalAlignment.Right:HorizontalAlignment.Left};
        var track=Box(dot,saved.Enabled?Accent:BrushOf("#868681"),3,12);
        track.Width=39;track.Height=22;
        var state=settingsError?"待核对":saved.Enabled?"已开启":"已关闭";
        b.Content=RowOf(Space(Text(state,12,Muted),0,0,10),track);
        b.IsEnabled=!busy&&!settingsError;
        b.ToolTip=saved.Enabled?"预览并关闭 .env 优化":"预览 Codex 专属代理设置";
        System.Windows.Automation.AutomationProperties.SetItemStatus(b,state);
        return b;
    }
    Button Link(string label,Action action)
    {
        var b=TaskButton(label,action,false,"",true);
        b.Content=RowOf(Text(label,13,Ink,true),Space(Glyph("\uE76C",Muted,10),6));
        b.Background=b.BorderBrush=Brushes.Transparent;
        b.Padding=new Thickness(3,2,2,2);
        return b;
    }
    FrameworkElement Metric(string title,string raw,string unit,bool warn=false)
    {
        bool empty=raw=="未测"||raw=="";
        if(raw.EndsWith(" "+unit))raw=raw.Substring(0,raw.Length-unit.Length-1);
        bool numeric=empty||raw.All(c=>char.IsDigit(c)||c=='.'||c==',');
        var value=Text(empty?"—":raw,numeric?26:15,empty?Muted:warn?Alert:Ink,true);
        value.FontFamily=new FontFamily("Segoe UI Variable Display, Segoe UI, Microsoft YaHei UI");
        value.TextWrapping=TextWrapping.NoWrap;
        var row=RowOf(value);
        if(numeric)row.Children.Add(Space(Text(unit,12,Muted),5,9));
        var fit=new Viewbox{Child=row,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,
            Height=37,HorizontalAlignment=HorizontalAlignment.Left};
        var label=Text(title,12,Muted);
        label.TextWrapping=TextWrapping.NoWrap;
        label.TextTrimming=TextTrimming.CharacterEllipsis;
        label.ToolTip=title;
        var metric=Col(label,Space(fit,0,2));
        metric.ToolTip=title+"  "+(empty?"未测":raw+(numeric?" "+unit:""));
        return metric;
    }
    void SmallPage()
    {
        var r=report;
        bool incomplete=saved.Partial;
        bool portError=r!=null&&(r.Proxy!="可连接"||PortChanged);
        bool network=r!=null&&(r.NetworkError||r.Slow);
        bool repair=incomplete||portError||scores.Length==0&&(network||r?.Events.Retries>0&&r.Service.Ms==null);
        bool online=r!=null&&r.Service.Ok&&r.Cloud.Ok;
        string headline=busy?status:settingsError?"配置已保护":incomplete?"代理设置不完整":portError?(PortChanged?"代理端口已变化":"本地代理未就绪"):
            scores.Length>0?"节点优选完成":r?.Slow==true?"上传较慢":r?.NetworkError==true?"部分测试未通过":
            info?.App==null?"尚未识别 Codex":online?"服务测试通过":r?.Events.Retries>0?"近期出现重连":r==null?"等待检查":"本机检查完成";
        string advice=busy?"可随时取消本次操作。":settingsError?"请在高级设置中查看原因。":incomplete?"请补齐 Codex 代理设置。":
            portError?(PortChanged?"核对新端口后再保存。":"请先打开代理软件并核对端口。"):scores.Length>0?message:network?"可以对比其他节点的表现。":
            message!=""?message:online?"两个服务地址均有响应。":r?.Events.Retries>0?"建议检查服务响应和上传速度。":
            info?.App==null?"仍可检查本机代理和网络。":"点击一键诊断，检查外部服务。";
        var title=Col();
        if(!repair&&!settingsError&&!busy)
            title.Children.Add(Space(Text(r==null?"仅检查本机":$"检查完成  {r.Captured:HH:mm}",12,Muted),0,0,0,4));
        title.Children.Add(Text(headline,busy?18:23,Ink,true));
        title.Children.Add(Space(Text(advice,13,Muted),0,5));
        if(!busy&&(settingsError||repair)){
            var fix=settingsError?Link("查看设置",()=>Go(View.Settings)):Link("一键修复",Fix);
            fix.Content=RowOf(Text(settingsError?"查看设置":"一键修复",13,Alert,true),Space(Glyph("\uE72A",Alert,13),6));
            fix.HorizontalAlignment=HorizontalAlignment.Left;
            title.Children.Add(fix);
        }
        title.VerticalAlignment=VerticalAlignment.Center;
        var visual=Connector(r==null?null:!portError);
        var hero=GridOf("5* 3*",Space(title,0,0,8),new Viewbox{Child=visual,StretchDirection=StretchDirection.DownOnly});
        hero.MinHeight=110;
        var sampled=scores.FirstOrDefault(q=>q.Key=="");
        var probes=new[]{r?.Service,r?.Cloud}.Where(x=>x!=null&&x.Ms.HasValue).ToArray();
        string stable=sampled?.Stability??(probes.Length==0?"尚未测试":probes.Count(p=>p!.Ok)+" / "+probes.Length+" 次通过");
        string delay=sampled?.Delay??(r?.Service.Ok==true?r.Service.Ms+" ms":r?.Service.State??"未测");
        var log=r?.Events;
        string range=minutes==30?"30 分钟":minutes==60?"1 小时":"24 小时";
        string retry=log?.Available==true?log.Retries.ToString():"";
        var retries=Metric("近 "+range+"重试",retry,"次",log?.Retries>0);
        if(log?.Available==false)retries.ToolTip="本机日志不可用，无法统计重试次数。";
        else if(log?.Capped==true)retries.ToolTip="仅含最近 3000 项相关事件。";
        var metrics=GridOf("* 1 * 1 *",
            Space(retries,0,0,7),
            new Border{Background=Edge,Height=46},
            Space(Metric("服务响应",delay,"ms"),17,0,5),
            new Border{Background=Edge,Height=46},
            Space(Metric("上传速度",Score.Speed(sampled?.Upload??r?.Upload??Result.None),"MB/s",r?.Slow==true),17));
        Grid Item(string name,FrameworkElement child,FrameworkElement? action=null){
            var row=GridOf("A * A",Space(Text(name,14,Ink),0,0,12),child,action??new Border());
            row.MinHeight=46;
            return row;
        }
        TextBlock Value(string text){
            var t=Text(text,13,Muted);
            t.TextWrapping=TextWrapping.NoWrap;t.TextTrimming=TextTrimming.CharacterEllipsis;
            t.ToolTip=text;t.HorizontalAlignment=HorizontalAlignment.Right;
            return t;
        }
        var route=Item("当前节点",Value(BaseLabel),scores.Length>0?Space(Link("查看排名",ShowRanking),9):null);
        var tests=Item("连通测试",Value(stable),Space(Link("详细诊断",()=>Go(View.Diagnosis)),10));
        var auto=Item("Codex 自动优化",new Border(),Switch());
        var scan=TaskButton("一键诊断",Quick,true,"\uE9D9");
        scan.IsEnabled=!busy&&!settingsError;
        var pick=TaskButton("节点优选",()=>PickNodes(false),false,"\uE8AB");
        var main=busy?Btn("取消",()=>cancel?.Cancel(),true):scan;
        var actions=GridOf("* *",Space(main,0,0,5),Space(pick,5));
        main.Height=pick.Height=44;

        var fine=Text("一键诊断会匿名访问两个服务，并上传 1.5 MB 随机数据。",12,Muted);

        var view=Space(Col(Space(hero,0,3,0,3),Rule(),Space(metrics,0,14,0,12),Rule(),
            route,Rule(),tests,Rule(),auto,Space(actions,0,12),Space(fine,0,10),Space(Rule(),0,15),Space(Credit(),0,5)),22,0,22,5);
        scroll=Scroller(view);
        Mount(scroll);
    }
}