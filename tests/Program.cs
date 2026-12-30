using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using CodexLink;

static class Checks
{
    static string root = "";
    static string F(string f) => Path.Combine(root, f);
    static int count;
    static void Expect(bool ok, string name)
    {
        if (!ok)
            throw new Exception("FAIL " + name);
        Console.WriteLine("PASS " + name);
        count++;
    }
    static void TestDecisions()
    {
        var catalog=new Catalog();
        catalog.Parse("proxies:\n- name: Alpha\n  type: vless\n  server: alpha.invalid\n  port: 443\n  skip-cert-verify: true\n  reality-opts:\n    public-key: placeholder\nproxy-groups:\n- name: bad");
        catalog.Parse("proxies:\n  - { name: '剩余流量', type: trojan, server: x.invalid, port: 443 }\n  - { name: 'Beta,1', type: trojan, server: y.invalid, port: 443, password: fake }\n  - { name: X, type: vless, server: z.invalid, port: 443, script: ignored }");
        Expect(catalog.Nodes.Count==2&&catalog.Skipped==2,"limits subscription format and filters announcements");
        var json=LocalCore.Config(catalog.Nodes,new[]{18923,18924});
        Expect(json.Contains("127.0.0.1")&&json.Contains("MATCH,REJECT")&&!json.Contains("Alpha")&&!json.Contains("true")&&!json.Contains("script"),"loopback configuration enforces TLS and excludes custom rules");
        var a=new Score("","current",100){Attempts=4,Upload=new Result("完成",3000)};
        var b=new Score("alt","candidate",101){Attempts=4,Upload=new Result("完成",2900)};
        foreach(var n in new[]{a,b})n.Times.AddRange(new long[]{90,100,110,105});
        Expect(Score.Best(new[]{a,b})==a,"prefer current when difference is small");
        b.Upload=new Result("完成",1000);
        Expect(Score.Best(new[]{a,b})==b,"faster reliable upload wins");
        a.Upload=new Result("响应异常",40,403);b.Attempts=5;
        Expect(Score.Best(new[]{a,b})==null,"reject failed and unstable probes");
        var port=new PortInfo(34567,1,"mihomo",true,true);
        var local=new LocalInfo("fixture",34567,new[]{port},0,0,0);
        var p=new Profile(45678,"old",true);
        Expect(Ports.Recommend(local,p)?.Port==port.Port,"repair selects registered listener");
        Expect(Ports.Recommend(local with{Candidates=new[]{port with{Recognized=false}}},p)==null,"no automatic use of unknown listener");
        var moved=local with{Candidates=new[]{port,port with{Port=45678,Registered=false}}};
        Expect(Ports.Recommend(moved,p with{Owner="mihomo"})?.Port==port.Port,"detect stale port");
        var multi=local with{Candidates=new[]{port with{Registered=false},port with{Port=34568,Registered=false}}};
        Expect(Ports.Recommend(multi,p)==null,"ambiguous listeners require selection");
    }
    static void TestEnvironment()
    {
        EnvironmentStore Case(string id,string? initial=null){
            var dir=Directory.CreateDirectory(F(id)).FullName;
            var result=new EnvironmentStore(dir,F("data"));
            if(initial!=null)File.WriteAllText(result.Target,initial,new System.Text.UTF8Encoding(false));
            return result;
        }
        bool Reject(Action action){try{action();return false;}catch{return true;}}
        string four="HTTP_PROXY=http://127.0.0.1:7897\nHTTPS_PROXY=http://127.0.0.1:7897\nNODE_USE_ENV_PROXY=1\nNO_PROXY="+EnvDoc.Local+"\n";
        var ui=Case("ui",four);
        var initial=ui.Get();
        Expect(initial.Enabled&&initial.Port==7897&&!initial.Managed&&!initial.CanUndo,"recognize existing four settings");
        Expect(!Directory.Exists(ui.Root)&&File.ReadAllText(ui.Target)==four,"reading causes no writes");
        var off=ui.Apply(initial,0,"",()=>true);
        Expect(!off.Enabled&&off.CanUndo&&File.ReadAllText(ui.Target)=="","explicitly disable unmanaged preset");
        var restored=ui.Apply(off,0,"",()=>true,true);
        Expect(restored.Enabled&&File.ReadAllText(ui.Target)==four&&!restored.CanUndo,"undo restores exact externally configured preset");
        var fresh=Case("fresh");
        var empty=fresh.Get();
        Expect(!File.Exists(fresh.Target)&&!empty.Enabled,"first run leaves .env absent");
        var on=fresh.Apply(empty,7897,"mihomo",()=>true);
        Expect(on.Managed&&on.Enabled&&on.Port==7897,"enable verified");
        Expect(File.ReadAllText(fresh.Target).Replace("\r\n","\n")==four,"four variables only");
        var newPort=fresh.Apply(on,8901,"mihomo",()=>true);
        Expect(newPort.Port==8901&&newPort.Managed,"port repair");
        var back=fresh.Apply(newPort,0,"",()=>true,true);
        Expect(back.Port==7897&&back.Managed,"undo port repair");
        var disabled=fresh.Apply(back,0,"",()=>true);
        Expect(!File.Exists(fresh.Target)&&!disabled.Enabled,"restore absent original");
        fresh.Apply(disabled,0,"",()=>true,true);
        Expect(fresh.Get().Enabled&&fresh.Get().Managed,"undo disabling recreated file");
        string other="# project settings\r\nAPP_COLOR=blue\nNO_PROXY = 'server.internal,example.org'  # keep\r\nNODE_USE_ENV_PROXY=0\nFLAG=42";
        var custom=Case("mixed","\uFEFF"+other);
        var bytes=File.ReadAllBytes(custom.Target);
        var pre=custom.Get();
        Expect(pre.Partial&&!pre.Enabled,"incomplete setup");
        var post=custom.Apply(pre,8123,"mihomo",()=>true);
        var changed=File.ReadAllText(custom.Target);
        Expect(changed.Contains("NO_PROXY = 'server.internal,example.org,localhost")&&changed.Contains("  # keep\r\n"),"merge custom exclusions and retain quotes/comments");
        Expect(changed.Contains("APP_COLOR=blue\n")&&changed.EndsWith("FLAG=42"),"unrelated keys and newline style preserved");
        Expect(!File.ReadAllText(Path.Combine(custom.Root,"change.bin")).Contains("server.internal"),"protected backup");
        custom.Apply(post,0,"",()=>true);
        Expect(bytes.SequenceEqual(File.ReadAllBytes(custom.Target)),"restore original bytes with BOM and no trailing newline");
        string notes="# intro\n"+four.Replace(":7897\n",":7897 # local proxy\n").TrimEnd()+",corp.invalid # custom\nOTHER=1";
        var annotated=Case("annotated",notes);
        var fixedPort=annotated.Apply(annotated.Get(),8899,"mihomo",()=>true);
        var corrected=File.ReadAllBytes(annotated.Target);
        var remove=annotated.Apply(fixedPort,0,"",()=>true);
        var clean=File.ReadAllText(annotated.Target);
        Expect(!remove.Enabled&&clean.StartsWith("# intro\n# local proxy\n# local proxy\nNO_PROXY=")&&clean.EndsWith(",corp.invalid # custom\nOTHER=1"),"preserve inline notes and extra exclusions when disabling");
        var revert=annotated.Apply(remove,0,"",()=>true,true);
        Expect(revert.Port==8899&&corrected.SequenceEqual(File.ReadAllBytes(annotated.Target)),"undo after port repair with annotations");
        var interrupted=Case("failed",four);
        int n=0;
        Expect(Reject(()=>interrupted.Apply(interrupted.Get(),5555,"mihomo",()=>++n==1))&&n==2&&File.ReadAllText(interrupted.Target)==four,"failed postcheck restores bytes");
        Expect(Reject(()=>interrupted.Apply(interrupted.Get(),5555,"mihomo",()=>false))&&File.ReadAllText(interrupted.Target)==four,"changed owner aborts");
        var snap=interrupted.Get();
        File.AppendAllText(interrupted.Target,"OTHER=ok");
        Expect(Reject(()=>interrupted.Apply(snap,5555,"mihomo",()=>true))&&File.ReadAllText(interrupted.Target).EndsWith("OTHER=ok"),"reject stale preview");
        var mixed=Case("external","FOO=1\n");
        var state=mixed.Apply(mixed.Get(),7897,"mihomo",()=>true);
        File.AppendAllText(mixed.Target,"# unrelated edit\n");
        Expect(Reject(()=>mixed.Apply(state,0,"",()=>true,true))&&File.ReadAllText(mixed.Target).Contains("unrelated edit"),"protect external change on undo");
        bool blocked=false;
        try{mixed.Get();}catch(ExternalEditException){blocked=true;}
        Expect(blocked,"explain external modifications independently");
        string[] invalid={"HTTP_PROXY=http://login@host.invalid:80","HTTP_PROXY=http://proxy.invalid:9999","ALL_PROXY=socks5://127.0.0.1:1080","HTTPS_PROXY=http://127.0.0.1:99999","NO_PROXY=*","X=\"multi\nHTTP_PROXY=local\nline\"","NO_PROXY=one\nno_proxy=two"};
        for(int i=0;i<invalid.Length;i++){
            var c=Case("bad"+i,invalid[i]);
            Expect(Reject(()=>c.Get())&&File.ReadAllText(c.Target)==invalid[i],"conflict protected "+i);
        }
        var charset=Case("charset");
        File.WriteAllBytes(charset.Target,new byte[]{0xff,0xfe,0x00});
        Expect(Reject(()=>charset.Get()),"unsupported encoding refused");
        var crash=Case("pending");
        var saved=crash.Apply(crash.Get(),7897,"mihomo",()=>true);
        File.Move(Path.Combine(crash.Root,"change.bin"),Path.Combine(crash.Root,"pending.bin"));
        Expect(crash.Get()==saved&&crash.Apply(saved,0,"",()=>true,true).Enabled==false,"recover interrupted state");
        Expect(!Directory.EnumerateFiles(root,"*.lnk",SearchOption.AllDirectories).Any(),"no shortcuts");
    }
    static void TestLogs()
    {
        var s = Events.Pair(new LogEvent[] { new(100, "a", "open"), new(110, "b", "open"), new(180, "a", "retry"), new(181, "a", "retry"), new(190, "b", "fallback"), new(193, "", "retry") }, 200, 30);
        Expect(s.Near80 == 2 && s.Retries == 3 && s.Fallbacks == 1 && s.Bins.Sum() == 3, "correlation across turns");
        string dir = F("missing");
        Expect(!Events.Scan(30, dir).Available && !Directory.Exists(dir), "no DB creation");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "logs_2.sqlite"), new string('X', 8192));
        Expect(!Events.Scan(30, dir).Available, "corrupt db degraded");
        var evil = new Result(@"SIMULATED-SECRET chat text 203.0.113.8 C:\Example\MockAccount\private.txt");
        var rep = new Report(DateTime.Now, 30, true, true, true, true, 0, 0, "SIMULATED-SECRET", s, evil, evil, new Result("完成", 42000, 200));
        Expect(!rep.Export().Contains("SIMULATED-SECRET") && !rep.Export().Contains("203.0.113") && rep.Slow, "export allowlist and slow upload");
        Expect(!rep.Export().Contains("MockAccount") && !rep.Export().Contains("private.txt") && !rep.Export().Contains("chat text"), "export omits user, path and conversation");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        bool cancelled = false;
        try
        {
            Diagnostic.Run(new(null, 0, Array.Empty<PortInfo>(), 0, 0, 0), 0, new(), 30, false, false, new Progress<string>(), cts.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) { cancelled = true; }
        Expect(cancelled, "cancel checks");
        var gate = new TcpListener(IPAddress.Loopback, 0);
        gate.Start();
        using var deadline = new CancellationTokenSource(5000);
        var req = Diagnostic.Request(((IPEndPoint)gate.LocalEndpoint).Port, "https://codexlink.invalid/diagnostic", false, deadline.Token);
        using (var socket = gate.AcceptTcpClientAsync().GetAwaiter().GetResult())
        {
            using var connection = socket.GetStream();
            var reader = new StreamReader(connection);
            var first = reader.ReadLine();
            while (!string.IsNullOrEmpty(reader.ReadLine()))
            {
            }
            var response=System.Text.Encoding.ASCII.GetBytes("HTTP/1.1 407 Proxy Authentication Required\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"); connection.Write(response,0,response.Length);
            Expect(first?.StartsWith("CONNECT codexlink.invalid:443 ") == true, "anonymous probe uses chosen proxy");
        }
        Expect(!req.GetAwaiter().GetResult().Ok, "proxy authentication not treated as success");
        using var running = new CancellationTokenSource();
        var stalled = Diagnostic.Request(((IPEndPoint)gate.LocalEndpoint).Port, "https://codexlink.invalid/diagnostic", false, running.Token);
        using (var peer = gate.AcceptTcpClientAsync().GetAwaiter().GetResult())
        {
            running.Cancel();
            try { if(Task.WhenAny(stalled, Task.Delay(4500)).Result!=stalled) throw new Exception("stalled"); stalled.GetAwaiter().GetResult(); }
            catch (OperationCanceledException) when (!deadline.IsCancellationRequested) { }
            Expect(stalled.IsCanceled, "in-flight proxy request cancelled");
        }
        gate.Stop();
    }
    static IEnumerable<T> Find<T>(DependencyObject p) where T : DependencyObject
    {
        if (p is T t)
            yield return t;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(p); i++)
        foreach (var c in Find<T>(VisualTreeHelper.GetChild(p, i)))
            yield return c;
    }
    static void TestView(EnvironmentStore store)
    {
        var app = new Application();
        var w = new Dashboard(store, _=>new Catalog{Current="本机代理"}) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, Top = -22000, Left = -22000 };
        string? opened=null;
        w.CaptureLink(url=>opened=url);
        Exception? fail = null;
        w.Loaded += async (_, _) =>
        {
            try
            {
                for (int i = 0; i < 120; i++)
                {
                    await Task.Delay(130);
                    if (w.Scanned)
                        break;
                }
                var original=(w.Width,w.Height,w.Top,w.Left,w.ActualWidth,w.ActualHeight);
                string Name(Button b)=>System.Windows.Automation.AutomationProperties.GetName(b);
                bool Has(string text)=>Find<TextBlock>(w).Any(t=>t.Text==text);
                async Task WaitFor(string name){
                    for(int i=0;i<150;i++){
                        await Task.Delay(40);
                        w.UpdateLayout();
                        if(Find<Button>(w).Any(b=>Name(b)==name&&b.IsEnabled))return;
                    }
                    throw new Exception("missing "+name);
                }
                int routes=0;
                void InPlace(string name){
                    routes++;
                    if(app.Windows.Count!=1||w.ResizeMode!=ResizeMode.CanMinimize||original!=(w.Width,w.Height,w.Top,w.Left,w.ActualWidth,w.ActualHeight))
                        throw new Exception("window changed at "+name);
                    if(Find<ScrollViewer>(w).Any(v=>v.ScrollableWidth>2&&v.HorizontalScrollBarVisibility!=ScrollBarVisibility.Hidden))
                        throw new Exception("horizontal overflow at "+name);
                }
                void Click(string name)
                {
                    var button = Find<Button>(w).First(b => System.Windows.Automation.AutomationProperties.GetName(b) == name);
                    if (!button.IsEnabled)
                        throw new Exception("disabled " + name);
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    w.UpdateLayout();InPlace(name);
                }
                Expect(w.Scanned, "real dashboard local scan");
                void Snap(string name)
                {
                    var content = (FrameworkElement)w.Content;
                    var img = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    img.Render(content);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(img));
                    using var file = File.Create(F(name + ".png"));
                    png.Save(file);
                }
                Expect(new[]{"一键诊断","节点优选","Codex 自动优化"}.All(n=>Find<Button>(w).Any(b=>System.Windows.Automation.AutomationProperties.GetName(b)==n)),"core actions");
                Snap("compact");
                Expect(Has("@Supspirit")&&opened==null,"author visible without opening any links");
                Click("去 GitHub 点个 Star");
                Expect(opened=="https://github.com/Supspirit/CodexLink","star opens only the official repository");
                w.MockHome(false);w.UpdateLayout();Snap("disconnected");
                Expect(Find<Button>(w).Any(b=>Name(b)=="一键修复")&&Has("本地代理未就绪"),"repair when listener unavailable");
                w.MockHome(true);w.UpdateLayout();Snap("connected");
                Expect(Has("服务测试通过")&&Has("126")&&Has("1.25"),"service and upload values");
                Expect(!Find<ScrollViewer>(w).Any(x=>x.ScrollableHeight>1),"default dashboard fits");
                Click("切换到深色");Snap("night");
                Click("切换到浅色");w.RestoreHome();w.UpdateLayout();
                w.CaptureLink(_=>throw new InvalidOperationException());
                Click("去 GitHub 点个 Star");
                Expect(Find<TextBlock>(w).Any(t=>t.Text.Contains("https://github.com/Supspirit/CodexLink")),"manual repository link if browser unavailable");
                Click("知道了");
                Expect(Find<TextBlock>(w).Any(t => t.Text == "CodexLink"),"compact default");
                var bytes=File.ReadAllBytes(store.Target);
                Click("详细诊断");
                Expect(Has("ChatGPT 服务")&&!Has("网络概览"),"inline diagnostics replaces large dashboard");
                Snap("diagnose");
                Click("重试记录");
                Click("1 时");await WaitFor("返回");
                Expect(Has("本机所有会话"),"log interval in place");
                w.SeedLogs();
                w.UpdateLayout();Snap("history");
                Expect(!Find<ScrollViewer>(w).Any(x=>x.ScrollableHeight>1),"retry chart fits default window");
                Click("本机环境");
                Expect(Has("活动连接"),"compact local environment");
                Click("管理端口");Expect(Has("高级设置"),"open port management");
                Click("检查端口");await WaitFor("核对端口");
                InPlace("manual port");
                Click("取消");await WaitFor("返回");
                Click("返回");Expect(Has("活动连接"),"return to selected diagnostic tab");
                Click("服务测试");
                Click("选择检查");
                Expect(Find<CheckBox>(w).Count()==2,"optional network checks");
                w.PressEscape();await Task.Delay(65);
                Expect(Has("ChatGPT 服务"),"escape cancels choices without a request");
                Click("导出报告");Expect(Has("报告预览"),"inline report preview");
                string dest=F("report.json");
                Find<TextBox>(w).First(b=>!b.IsReadOnly).Text=dest;
                Find<TextBox>(w).First(b=>!b.IsReadOnly).Text=F("report.txt");
                Click("保存 JSON");await WaitFor("保存 JSON");
                Expect(!File.Exists(F("report.txt"))&&Has("报告预览"),"invalid report target keeps preview open");
                Find<TextBox>(w).First(b=>!b.IsReadOnly).Text=dest;
                Click("保存 JSON");await WaitFor("知道了");
                Expect(File.ReadAllText(dest).Contains("0.3.2"),"save summary in temporary directory");
                Click("知道了");
                bool blocked=false;
                try{Dashboard.SaveReport(dest,"duplicate");}catch(IOException){blocked=true;}
                Expect(blocked&&File.ReadAllText(dest).Contains("0.3.2"),"never overwrite existing report");
                Click("返回");
                Click("高级设置");
                Snap("settings");
                Click("Codex 自动优化");
                Expect(Has("确认操作"),"inline switch confirmation");
                Click("取消");await Task.Delay(60);
                Expect(bytes.SequenceEqual(File.ReadAllBytes(store.Target)),"cancel preserves all settings");
                Click("查看设置");
                Click("深色");
                Expect(Has("本地加密")&&Has("CodexLink   0.3.2    ·    Windows x64"),"dark privacy page and version");
                Snap("privacy");
                Click("浅色");
                w.PressEscape();w.UpdateLayout();
                Expect(Has("高级设置"),"escape restores parent view");
                Click("返回");
                Click("节点优选");await WaitFor("知道了");
                Expect(Has("操作提示"),"no local candidates handled inline");
                Click("知道了");
                w.SeedScores();w.UpdateLayout();
                Click("查看排名");
                Expect(Has("节点排名")&&Has("推荐"),"inline rankings");
                Snap("ranking");
                var list=Find<ScrollViewer>(w).First();
                list.ScrollToEnd();w.UpdateLayout();await Task.Delay(70);
                Expect(list.ScrollableHeight>0&&list.VerticalOffset>0,"long rankings scroll inside window");
                Click("返回");
                Expect(Has("CodexLink")&&routes>=20,"home restored after "+routes+" steps without resizing or opening windows");
                w.Width=368;w.Height=405;
                await Task.Delay(80);
                original=(w.Width,w.Height,w.Top,w.Left,w.ActualWidth,w.ActualHeight);
                Click("详细诊断");Click("本机环境");Click("管理端口");Click("查看设置");Click("返回");Click("返回");Click("返回");
                Expect(Find<ScrollViewer>(w).First().ScrollableHeight>0,"reduced work area scrolls vertically");
                Expect(File.ReadAllBytes(store.Target).SequenceEqual(bytes),"navigation leaves proxy settings unchanged");
            }
            catch (Exception ex) { fail = ex; }
            finally { w.Close(); }
        };
        app.Run(w);
        if (fail != null)
            throw new Exception("View check "+fail.GetType().Name+": "+fail.Message);
    }
    [STAThread]
    static int Main(string[] args)
    {
        if(args.Length!=0)return 2;
        root=Path.Combine(Path.GetTempPath(),"CL032 test "+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("CODEX_HOME",root);
        Console.WriteLine("TestRoot="+root);
        try{
            TestDecisions();
            TestLogs();
            TestEnvironment();
            Expect(CodexLink.Program.Main(new[]{"--launch"})==2,"legacy launch argument rejected");
            TestView(new EnvironmentStore(F("ui"),F("data")));
            Console.WriteLine(count+" checks complete"); return 0;
        }catch(Exception e){Console.WriteLine(e.GetType().Name+" "+e.Message+" "+e.StackTrace);return 1;}
    }
}

namespace CodexLink
{
    internal partial class Dashboard
    {
        internal bool Scanned=>report!=null&&!busy;
        internal void CaptureLink(Action<string> visit)=>openProject=visit;
        Report? original;
        LocalInfo? originalInfo;
        internal void RestoreHome(){
            info=originalInfo;report=original;Draw();
        }
        internal void MockHome(bool ok){
            if(original==null){original=report;originalInfo=info;}
            info=new LocalInfo("Codex",7897,new[]{new PortInfo(7897,1,"mihomo",true,true)},0,0,0);
            report=new Report(DateTime.Today.AddHours(14).AddMinutes(32),30,true,true,true,true,1,0,
                ok?"可连接":"未监听",new Summary(true,ok?0:3,0,Array.Empty<int>(),ok?new int[12]:new[]{0,0,0,0,0,0,0,1,0,2,0,0}),
                ok?new Result("可达",126,401):Result.None,ok?new Result("可达",142,405):Result.None,ok?new Result("完成",1200,200):Result.None);
            Draw();
        }
        internal void SeedScores(){
            scores=Enumerable.Range(0,40).Select(i=>{
                var s=new Score(i==1?"":"id"+i,i==1?"当前线路":$"测试线路 {i+1:00}",12345){Attempts=4};
                if(i<4){
                    s.Times.AddRange(new long[]{130+i*30,120+i*30,124+i*30,137+i*30});
                    s.Upload=new Result("完成",1200+i*400);
                }
                return s;
            }).ToArray();
            ranked=DateTime.UtcNow;Draw();
        }
        internal void PressEscape()=>EscapePage();
        internal void SeedLogs(){
            report=report! with {Events=new Summary(true,9,1,new[]{80,19,49},new[]{1,0,0,1,0,2,0,1,3,1,0,0})};
            Draw();
        }
    }
}
