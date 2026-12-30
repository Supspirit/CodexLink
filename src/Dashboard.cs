using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Threading;
using System.Threading.Tasks;

namespace CodexLink;

internal partial class Dashboard : Window
{
    readonly EnvironmentStore store;
    Profile saved = new();
    LocalInfo? info;
    Report? report;
    enum View { Home, Diagnosis, Settings, Privacy, Ranking }
    View page;
    int minutes=30, tab;
    readonly System.Collections.Generic.Stack<(View Page,double Offset)> history=new();
    ScrollViewer? scroll;
    TaskCompletionSource<bool>? prompt;
    string status = "";
    bool busy, settingsError, externalEdit;
    CancellationTokenSource? cancel;
    internal Dashboard(EnvironmentStore settings, Func<bool,Catalog>? source=null)
    {
        store = settings;
        loadCatalog=source??Catalog.Load;
        Title = "CodexLink";
        System.Windows.Shell.WindowChrome.SetWindowChrome(this,new System.Windows.Shell.WindowChrome {
            CaptionHeight=49,ResizeBorderThickness=new Thickness(0),GlassFrameThickness=new Thickness(0),
            CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false
        });
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        using(var icon=typeof(Dashboard).Assembly.GetManifestResourceStream("CodexLink.ico"))
            Icon = BitmapDecoder.Create(icon,BitmapCreateOptions.None,BitmapCacheOption.OnLoad).Frames
                .OrderBy(f=>Math.Abs(f.PixelWidth-64)).First();
        try
        {
            dark = File.Exists(System.IO.Path.Combine(store.Root, "dark.theme"));
        }
        catch { }
        Background = Back;
        ResizeMode = ResizeMode.CanMinimize;
        Width = Math.Min(460, SystemParameters.WorkArea.Width * .96);
        Height = Math.Min(540, SystemParameters.WorkArea.Height * .96);
        Reload();
        Draw();
        Loaded += async (_, _) => await Refresh();
        Closing += (_, _) => {
            cancel?.Cancel();
            prompt?.TrySetResult(false);
        };
        PreviewKeyDown += (_,e) => {
            if(e.Key!=Key.Escape)return;
            e.Handled=true;
            EscapePage();
        };
    }
    void Reload()
    {
        externalEdit=false;
        try
        {
            saved = store.Get();
            settingsError = false;
        }
        catch(Exception ex) { externalEdit=ex is ExternalEditException; settingsError = true; saved = new(); }
    }
    int Chosen => saved.Port > 0 ? saved.Port : info?.Suggested ?? 0;
    string PortText => Chosen > 0 ? "127.0.0.1:" + Chosen : "尚未识别端口";
    Button TaskButton(string text, Action fn, bool primary = false, string ico = "", bool compact = false)
    {
        var b = Btn(text, fn, primary, ico, compact);
        b.IsEnabled = !busy;
        return b;
    }
    void EscapePage()
    {
        if(prompt!=null)Finish(false);
        else if(busy)cancel?.Cancel();
        else BackPage();
    }
    internal void UnexpectedError(){
        cancel?.Cancel();
        if(prompt!=null)Finish(false);
        Tell("操作未完成，请核对文件权限和本地配置。");
    }
    void Go(View target)
    {
        if(prompt!=null)return;
        if(page==target){Draw(0);return;}
        history.Push((page,scroll?.VerticalOffset??0));
        page=target;
        Draw(0);
    }
    void BackPage()
    {
        if(busy||prompt!=null||history.Count==0)return;
        var entry=history.Pop();
        page=entry.Page;
        Draw(entry.Offset);
    }
    ScrollViewer Scroller(FrameworkElement content)=>new ScrollViewer {
        Content=content, Background=Back, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Focusable=false
    };
    void Draw(double? position=null)
    {
        if(prompt!=null)return;
        double offset=position??scroll?.VerticalOffset??0;
        Background=Back;
        if(page==View.Home) SmallPage();
        else {
            var title=page switch {
                View.Diagnosis=>"详细诊断",View.Settings=>"高级设置",
                View.Privacy=>"设置与隐私",_=>"节点排名"
            };
            var back=TaskButton("返回",BackPage,false,"\uE72B",true);
            var label=Text(title,17,Ink,true);
            label.HorizontalAlignment=HorizontalAlignment.Center;
            var action=busy?Btn("取消",()=>cancel?.Cancel(),false,"",true):
                page==View.Ranking?TaskButton("重测",()=>PickNodes(false),false,"\uE72C",true):
                page==View.Privacy?TaskButton(dark?"浅色":"深色",Theme,false,dark?"\uE706":"\uE708",true):
                TaskButton("刷新",()=>_=Refresh(),false,"\uE72C",true);
            foreach(var nav in new[]{back,action}){
                nav.Background=nav.BorderBrush=Brushes.Transparent;
                nav.Padding=new Thickness(2,3,2,3);
            }
            var top=GridOf("A * A",back,label,action);
            var body=page switch {
                View.Diagnosis=>DiagnosisPage(), View.Settings=>Preferences(),
                View.Privacy=>PrivacyPage(),_=>RankingPage()
            };
            var layout=new DockPanel{Background=Back};
            var head=Space(top,20,6,20,6);
            DockPanel.SetDock(head,Dock.Top);
            layout.Children.Add(head);
            if(busy){
                var progress=Space(Text(status,13,Strong,true),20,0,20,10);
                DockPanel.SetDock(progress,Dock.Top);
                layout.Children.Add(progress);
            }
            scroll=Scroller(Space(body,20,1,20,15));
            layout.Children.Add(scroll);
            Mount(layout);
        }
        if(offset>0)scroll?.ScrollToVerticalOffset(offset);
    }
    // In-window decisions replace the current content. No secondary window or nested message loop.
    Task<bool> Ask(string title,FrameworkElement child,string action,bool information=false)
    {
        if(!IsLoaded||prompt!=null)return Task.FromResult(false);
        var pending=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        prompt=pending;
        var panel=new DockPanel{Margin=new Thickness(20,18,20,18)};
        var heading=Space(GridOf("30 *",Glyph(information?"\uEA18":"\uE8BD",Strong,19),Text(title,18,Ink,true)),0,0,0,16);
        DockPanel.SetDock(heading,Dock.Top);
        panel.Children.Add(heading);
        var accept=Btn(action,()=>Finish(true),true);
        var buttons=information?(FrameworkElement)accept:GridOf("* *",Space(Btn("取消",()=>Finish(false)),0,0,5),Space(accept,5));
        DockPanel.SetDock(buttons,Dock.Bottom);
        panel.Children.Add(Space(buttons,0,12));
        panel.Children.Add(Scroller(Card(child,16)));
        Mount(panel);
        return pending.Task;
    }
    void Finish(bool accept)
    {
        var pending=prompt;
        if(pending==null)return;
        prompt=null;
        Draw();
        pending.TrySetResult(accept);
    }
    void Tell(string message)=>_=Ask("操作提示",Text(message,14), "知道了",true);
    Task<bool> Confirm(string message)=>Ask("确认操作",Text(message,14),"确认");
}
