using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace CodexLink;
internal partial class Dashboard
{
    const string Author="Supspirit";
    const string RepoUrl="https://github.com/"+Author+"/CodexLink";
    // Open a fixed HTTPS destination only on an explicit click.
    Action<string> openProject=url=>{
        using var browser=Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
    };
    FrameworkElement Credit(){
        var by=RowOf(Text("作者",12,Muted),Space(Text("@"+Author,13,Ink,true),5));
        var star=new Path{Data=Geometry.Parse("M8,1 L10.2,5.5 15.2,6.2 11.6,9.7 12.45,14.7 8,12.3 3.55,14.7 4.4,9.7 .8,6.2 5.8,5.5 Z"),
            Stroke=Accent,StrokeThickness=1.6,StrokeLineJoin=PenLineJoin.Round,Width=16,Height=16,
            VerticalAlignment=VerticalAlignment.Center};
        var link=TaskButton("去 GitHub 点个 Star",()=>{
            try{openProject(RepoUrl);}
            catch{Tell("未能打开默认浏览器。请手动访问\n"+RepoUrl);}
        },false,"",true);
        link.ToolTip="打开 "+RepoUrl+"\n喜欢这个工具？在仓库右上角点击 Star 即可。";
        link.Padding=new Thickness(4,0,1,0);
        link.Background=link.BorderBrush=Brushes.Transparent;
        link.Content=RowOf(star,Space(Text("去 GitHub 点个 Star",13,Ink,true),6),Space(Glyph("\uE8A7",Muted,11),6));
        link.MouseEnter+=(_,_)=>star.Fill=Accent;
        link.MouseLeave+=(_,_)=>star.Fill=Brushes.Transparent;
        return GridOf("* A",by,link);
    }
}
