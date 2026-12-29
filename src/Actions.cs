using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading;
using System.Threading.Tasks;

namespace CodexLink;

internal partial class Dashboard
{
    void Theme()
    {
        dark = !dark;
        try
        {
            var f = System.IO.Path.Combine(store.Root, "dark.theme");
            if (dark)
            {
                Directory.CreateDirectory(store.Root);
                File.WriteAllText(f, "dark");
            }
            else if (File.Exists(f))
                File.Delete(f);
        }
        catch { Tell("本次外观已切换，未能保存偏好。"); }
        Draw();
    }
    void Run(Func<CancellationToken, Task> work, string caption)
    {
        if (!busy)
            _ = Work(work, caption);
    }
    async Task Work(Func<CancellationToken, Task> work, string caption)
    {
        if (busy)
            return;
        busy = true;
        cancel = new CancellationTokenSource();
        var token = cancel.Token;
        status = caption;
        Draw();
        try
        {
            await work(token);
        }
        catch (OperationCanceledException) { status = "等待已取消。保留上次完成的结果。"; }
        catch (Exception ex)
        {
            status = "操作未完成。请核对端口、配置和访问权限。";
            message="操作未完成，原有设置已保留或需检查。";
            if (IsLoaded)
                Tell(ex is InvalidOperationException && ex.Message.Length<120?ex.Message:status);
        }
        finally { busy = false; cancel.Dispose(); cancel = null; if (IsLoaded) Draw(); }
    }
    Task Refresh(bool net = false, bool upload = false, bool show = false) => Work(async ct =>
    {
        int preview = Chosen;
        var priorListener = info?.Listener(preview);
        Reload();
        if(settingsError&&net){message="配置需核对，已停止联网。";Tell(ProtectedReason);return;}
        catalog=loadCatalog(false);
        int desired = saved.Port;
        var local = await Task.Run(() => Machine.Inspect(desired), ct);
        ct.ThrowIfCancellationRequested();
        int selected = desired > 0 ? desired : local.Suggested;
        if (net && (preview != selected || priorListener != local.Listener(selected)))
        {
            info = local;
            scores=Array.Empty<Score>();
            report = null;
            status = "代理端口或监听进程已变化。未联网，请核对后重新检查。";
            Tell(status);
            return;
        }
        var progress = new Progress<string>(s => { if (busy && IsLoaded) { status = s; Draw(); } });
        var r=await Task.Run(()=>Diagnostic.Run(local,selected,saved,minutes,net,upload,progress,ct),ct);
        ct.ThrowIfCancellationRequested();
        info = local;
        report = r;
        scores=Array.Empty<Score>();message="";
        status = "检查完成 · " + (net && r.Service.Ms != null ? "仅使用已选本地代理" : "未发出外部测试请求") + " · " + r.Captured.ToString("HH:mm:ss");
        if (show){
            if(net)tab=0;
            Go(View.Diagnosis);
        }
    }, "正在核对安装和网络路径…");
    void Range(int duration)
    {
        if (report == null)
        {
            minutes = duration;
            _ = Refresh();
            return;
        }
        Run(async ct =>
        {
            var log = await Task.Run(() => Events.Scan(duration), ct);
            ct.ThrowIfCancellationRequested();
            minutes = duration;
            report = report with
            {
                Events = log,
                Minutes = duration
            };
            status = "仅刷新日志统计 · 未联网";
        }, "正在读取历史事件…");
    }
    async void ChooseTests()
    {
        var web = new CheckBox { Content = "检查两个服务地址的 HTTPS 响应", Foreground = Ink, FontSize = 14 };
        var up = new CheckBox { Content = "上传 1.5 MB 随机数据测速", Foreground = Ink, FontSize = 14 };
        web.Unchecked += (_, _) => up.IsChecked = false;
        up.Checked += (_, _) => web.IsChecked = true;
        var pane = Col(Text("默认只检查应用、网关、代理端口和本机日志。可选的联网请求将经过 " + PortText + "。", 14, Muted), Space(web, 0, 15), Space(up, 0, 12),
            Space(Notice("目标与数据", "chatgpt.com、codex-cloud-backend.chatgpt.com 接收匿名请求。可选的上传目标为 speed.cloudflare.com。端点可见出口 IP，可能产生流量费用。不会发送聊天、密钥或文件。"), 0, 16));
        if (await Ask("选择检查项目", pane, "开始检查"))
            _ = Refresh(web.IsChecked == true, up.IsChecked == true, true);
    }
    internal static void SaveReport(string file,string data)
    {
        if(!Compat.Full(file)||!file.EndsWith(".json",StringComparison.OrdinalIgnoreCase)||
            file.IndexOf(':',2)>=0)throw new InvalidDataException();
        using var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        using var writer=new StreamWriter(stream,new System.Text.UTF8Encoding(false));
        writer.Write(data);
    }
    async void Export()
    {
        if(report==null)return;
        string data=report.Export();
        var location=new TextBox{
            Text=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                "CodexLink-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+".json"),
            TextWrapping=TextWrapping.Wrap,Padding=new Thickness(9),FontSize=13,Background=Back,
            Foreground=Ink,BorderBrush=Edge
        };
        var preview=new TextBox{ Text=data,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,BorderThickness=new Thickness(0),
            Background=Paper,Foreground=Muted,FontSize=12,FontFamily=new FontFamily("Consolas, Microsoft YaHei UI") };
        string hint="仅保存到本机。可修改完整路径，不覆盖已有文件。";
        while(IsLoaded){
            var pane=Col(Text("保存位置",14,Ink,true),Space(location,0,8),Space(Text(hint,12,Muted),0,7),
                Space(Text("报告预览",14,Ink,true),0,16,0,7),preview);
            if(!await Ask("导出脱敏报告",pane,"保存 JSON"))return;
            try{
                SaveReport(location.Text.Trim(),data);
                Tell("报告已保存到\n"+location.Text.Trim());
                return;
            }catch{
                pane.Children.Clear();
                hint="保存失败，请更换路径或文件名。须使用已有目录和新的 .json 文件。";
            }
        }
    }
}
