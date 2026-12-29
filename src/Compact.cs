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
        b.Background=Brushes.Transparent;b.BorderBrush=Brushes.Transparent;
        b.Padding=new Thickness(0);
        var dot=new Ellipse{Width=18,Height=18,Fill=Snow,HorizontalAlignment=saved.Enabled?HorizontalAlignment.Right:HorizontalAlignment.Left};
        var track=Box(dot,saved.Enabled?Accent:BrushOf("#889D99"),3,14);
        track.Width=45;track.Height=24;
        b.Content=RowOf(Space(Text(settingsError?"待核对":saved.Enabled?"开启":"关闭",13,Strong,true),0,0,9),track);
        b.IsEnabled=!busy&&!settingsError;
        b.ToolTip=saved.Enabled?"预览并关闭 .env 优化":"预览 Codex 专属代理设置";
        return b;
    }
    Grid Stat(string glyph,string label,string value,bool warn=false)
    {
        var name=Text(value,14,warn?Alert:Ink,true);
        name.TextWrapping=TextWrapping.NoWrap; name.TextTrimming=TextTrimming.CharacterEllipsis;name.ToolTip=value;
        name.HorizontalAlignment=HorizontalAlignment.Right;
        var row=GridOf("28 83 *",Glyph(glyph,Strong,15),Text(label,13,Muted),name);
        row.MinHeight=34;return row;
    }
    void SmallPage()
    {
        var r=report;
        var header=GridOf("A * A",new Image{Source=Icon,Width=31,Height=31},
            Space(Text("CodexLink Lite",18,Ink,true),10),TaskButton("高级设置",()=>Go(View.Settings),false,"\uE713",true));
        bool incomplete=saved.Partial;
        bool portError=r!=null&&(r.Proxy!="可连接"||PortChanged);
        bool network=r!=null&&(r.NetworkError||r.Slow);
        bool repair=incomplete||portError||scores.Length==0&&(network || r?.Events.Retries>0&&r.Service.Ms==null);
        bool online=r!=null&&r.Service.Ok&&r.Cloud.Ok;
        string headline=busy?status:settingsError?"配置已保护":incomplete?"代理配置不完整":portError?(PortChanged?"代理端口已变化":"本地代理未就绪"):
            scores.Length>0?"节点优选完成":r?.Slow==true?"上传较慢":r?.NetworkError==true?"部分测试未通过":
            info?.App==null?"尚未识别 Codex":online?"网络检查通过":r?.Events.Retries>0?"近期出现重连":"本机检查正常";
        string advice=busy?"可以取消，当前连接不受影响。":settingsError?"请在高级设置中查看原因。":incomplete?"请检查并补齐 Codex 代理设置。":
            portError?"请确认 Clash 已打开，助手可核对端口。":scores.Length>0?message:network?"可以对比其他节点，线路由你决定。":
            message!=""?message:online?"两个服务均有响应。":r?.Events.Retries>0?"请复查服务响应和上传速度。":"运行诊断，测量服务响应和上传速度。";
        var title=Col(Text(headline,19,Snow,true),Space(Text(advice,12.5,BrushOf("#D0EEE3")),0,5));
        FrameworkElement tail=busy?Btn("取消",()=>cancel?.Cancel(),false,"",true):settingsError?TaskButton("查看",()=>Go(View.Settings),false,"",true):repair?TaskButton("一键修复",Fix,false,"",true):Glyph(online?"\uE73E":"\uE9D9",Mint,26);
        var hero=Box(GridOf("* A",Space(title,0,0,9),tail),new LinearGradientBrush(BrushOf("#086858").Color,BrushOf("#103733").Color,19),17,14);
        var sampled=scores.FirstOrDefault(q=>q.Key=="");
        string route=BaseLabel;
        if(route.Length>27){var label=new System.Globalization.StringInfo(route);route=label.SubstringByTextElements(0,Math.Min(16,label.LengthInTextElements))+"…";}
        var probes=new[]{r?.Service,r?.Cloud}.Where(x=>x!=null&&x.Ms.HasValue).ToArray();
        string stable=sampled?.Stability??(probes.Length==0?"待诊断":probes.Count(p=>p!.Ok)+" / "+probes.Length+" 次通过");
        string delay=sampled?.Delay??(r?.Service.Ok==true?r.Service.Ms+" ms":r?.Service.State??"未测");
        var meters=Card(Col(
            Stat("\uE968","当前节点",route),
            Stat("\uE9D9","服务响应",delay),
            Stat("\uE898","上传速度",Score.Speed(sampled?.Upload??r?.Upload??Result.None),r?.Slow==true),
            Stat("\uE8EC","连接稳定性",stable),
            Space(new Border{Height=1,Background=Edge},0,6,0,5),
            GridOf("* A",Text("Codex 自动优化",14,Ink,true),Switch())),14);
        var scan=TaskButton("一键诊断",Quick,true,"\uE9D9");
        scan.IsEnabled=!busy&&!settingsError;
        var pick=TaskButton("节点优选",()=>PickNodes(false),false,"\uE8AB");
        scan.Height=pick.Height=43;
        var actions=GridOf("* *",Space(scan,0,0,5),Space(pick,5));
        var fine=Text("诊断将匿名请求两个服务，并上传 1.5 MB 随机数据。",12,Muted);
        var more=TaskButton("详细诊断",()=>Go(View.Diagnosis),false,"",true);
        var results=RowOf();
        if(scores.Length>0)results.Children.Add(Space(TaskButton("查看排名",ShowRanking,false,"",true),0,0,7));
        results.Children.Add(more);
        var footer=GridOf("* A",Text(r==null?"仅本机设置":$"检查完成 · {r.Captured:HH:mm}",12,Muted),results);
        var view=Space(Col(header,Space(hero,0,14,0,11),meters,Space(actions,0,13),Space(fine,0,9),Space(footer,0,13)),20,16,20,12);
        scroll=Scroller(view);
        Content=scroll;
    }
}
