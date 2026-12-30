using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using System.Linq;

namespace CodexLink;
internal partial class Dashboard
{
    Button IconButton(string name, string symbol, Action run, bool close=false)
    {
        var b=Btn(name,run,false,"",true);
        b.Content=Glyph(symbol,Ink,close||name=="最小化"?11:16);
        b.ToolTip=name;
        b.Padding=new Thickness(0);
        b.Height=32;
        b.Width=34;
        b.Background=b.BorderBrush=Brushes.Transparent;
        WindowChrome.SetIsHitTestVisibleInChrome(b,true);
        b.MouseEnter+=(_,_)=>{b.Background=close?BrushOf("#C42B1C"):Edge; if(close)((TextBlock)b.Content).Foreground=Brushes.White;};
        b.MouseLeave+=(_,_)=>{b.Background=Brushes.Transparent; if(close)((TextBlock)b.Content).Foreground=Ink;};
        return b;
    }
    void Mount(FrameworkElement body)
    {
        var brand=Text("CodexLink",17,Ink,true);
        brand.FontFamily=new FontFamily("Segoe UI Variable Display, Segoe UI");
        brand.FontWeight=FontWeights.Bold;
        var mark=new Image{Source=Icon,Width=24,Height=24,VerticalAlignment=VerticalAlignment.Center};
        RenderOptions.SetBitmapScalingMode(mark,BitmapScalingMode.HighQuality);
        var settings=IconButton("高级设置","\uE713",()=>Go(View.Settings));
        settings.IsEnabled=prompt==null&&!busy&&page!=View.Settings&&page!=View.Privacy;
        var theme=IconButton(dark?"切换到浅色":"切换到深色",dark?"\uE706":"\uE708",Theme);
        theme.IsEnabled=prompt==null&&!busy;
        var tools=RowOf(theme,settings,Space(new Border{Width=1,Height=15,Background=Edge},7,0,7),
            IconButton("最小化","\uE921",()=>WindowState=WindowState.Minimized),IconButton("关闭","\uE8BB",Close,true));
        var top=GridOf("A * A",Space(mark,18,0,9),RowOf(brand,Space(Text("v0.3.2",11,Muted),8,3)),Space(tools,0,0,9));
        top.Height=49;
        var root=new DockPanel{Background=Back};
        DockPanel.SetDock(top,Dock.Top);
        root.Children.Add(top);
        var line=Rule();
        DockPanel.SetDock(line,Dock.Top);
        root.Children.Add(line);
        root.Children.Add(body);
        Content=new Border{BorderBrush=Edge,BorderThickness=new Thickness(1),Background=Back,Child=root};
    }
}