using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace CodexLink;

internal record Result(string State, long? Ms = null, int? Status = null)
{
    public static Result None => new("未测");
    public bool Ok => State == "可达" || State == "完成";
    public string Label => State + (Status.HasValue ? " · HTTP " + Status : "") + (Ms.HasValue ? " · " + Ms + " ms" : "");
}
internal record Report(DateTime Captured, int Minutes, bool HasApp, bool Running, bool Adapter, bool Gateway, int PathCount, int External,
 string Proxy, Summary Events, Result Service, Result Cloud, Result Upload)
{
    public bool Slow => Upload.State == "超时" || Upload.Ok && Upload.Ms >= 20000;
    public bool NetworkError => new[] { Service, Cloud, Upload }.Any(t => !t.Ok && t.State != "未测");
    public string Head => Proxy != "可连接" ? "本地代理需要检查" : Slow ? "上传耗时较长" : NetworkError ? "部分联网检查未通过" : !HasApp ? "未识别 Codex 安装" : !Events.Available ? "日志暂不可用" : Events.Retries > 0 ? "近期出现重连" : Service.Ok ? "服务测试通过" : "本地检查完成";
    public string Detail => Proxy != "可连接" ? "请核对代理进程和端口。未通过其他线路发送请求。" :
        Slow ? "上传偏慢可能放大长会话的重传成本，建议分时复测。" : NetworkError ? "请展开各项结果，区分证书、超时及服务返回状态。" :
        !HasApp ? "可继续诊断本地代理。请核对桌面端安装渠道。" :
        !Events.Available ? "未取得兼容的日志数据，其他检查仍可使用。" :
        Events.Near80 > 0 ? $"发现 {Events.Near80} 次握手后约 80 秒中断的关联记录，无法确认断开方。" :
        Events.Retries > 0 ? "发现历史重试事件，不能据此判断当前线路已断开。" :
        !Service.Ok ? "仅完成本机检查，外部服务状态未知。" : "服务地址有响应，未验证账号状态或模型调用。";
    public string Export()
    {
        // 明确列出允许共享的值。不要序列化 LocalInfo、异常对象或原始日志。
        static object Probe(Result r) => new
        {
            state = r.State switch
            {
                "未测" or "可达" or "完成" or "超时" or "证书或 TLS 失败" or "代理连接失败" or "解析失败" or "连接失败" or "响应异常" or "测试失败" => r.State,
                _ => "未知"
            },
            milliseconds = r.Ms,
            code = r.Status
        };
        return new JavaScriptSerializer().Serialize(new
        {
            version = "0.3.1",
            windowMinutes = Minutes,
            appFound = HasApp,
            appRunning = Running,
            networkAvailable = Adapter,
            gateway = Gateway,
            proxyReachable = Proxy == "可连接",
            observedLoopbackConnections = PathCount,
            otherIPv4Connections = External,
            history = Events.Available ? new
            {
                Events.Retries,
                Events.Fallbacks,
                Events.Near80,
                Events.Capped
            } : null,
            service = Probe(Service),
            cloud = Probe(Cloud),
            upload = Probe(Upload)
        });
    }
}
internal static class Diagnostic
{
    public static bool Approved(PortInfo? listener, Profile cfg, int port) =>
        listener != null && listener.Process != "未知进程" && (cfg.Port == port && cfg.Owner.Length > 0 ?
         listener.Process.Equals(cfg.Owner, StringComparison.OrdinalIgnoreCase) : listener.Trusted);
    internal static async Task<Result> Request(int port, string endpoint, bool upload, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(upload ? 65 : 12));
        try
        {
            using var handler = new HttpClientHandler
            {
                Proxy = new WebProxy(new Uri("http://127.0.0.1:" + port), false),
                UseProxy = true,
                AllowAutoRedirect = false,
                UseCookies = false,
                UseDefaultCredentials = false,
                MaxResponseHeadersLength = 32
            };
            using var client = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
            using var req = new HttpRequestMessage(upload ? HttpMethod.Post : HttpMethod.Get, endpoint);
            req.Headers.UserAgent.ParseAdd("CodexLink/0.3.1");
            if (upload)
            {
                byte[] data=new byte[1500000];
                using(var generator=RandomNumberGenerator.Create()) generator.GetBytes(data);
                req.Content = new ByteArrayContent(data);
                req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            }
            using var response = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            int code = (int)response.StatusCode;
            bool ok = response.IsSuccessStatusCode || (!upload && code is 401 or 405);
            return new(ok ? upload ? "完成" : "可达" : "响应异常", sw.ElapsedMilliseconds, code);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new("超时", sw.ElapsedMilliseconds); }
        catch (HttpRequestException e)
        {
            ct.ThrowIfCancellationRequested();
            return new((e.InnerException as WebException)?.Status switch
            {
                WebExceptionStatus.TrustFailure or WebExceptionStatus.SecureChannelFailure => "证书或 TLS 失败",
                WebExceptionStatus.ProxyNameResolutionFailure => "代理连接失败",
                WebExceptionStatus.NameResolutionFailure => "解析失败",
                _ => "连接失败"
            }, sw.ElapsedMilliseconds);
        }
        catch (Exception) when (!ct.IsCancellationRequested) { return new("测试失败", sw.ElapsedMilliseconds); }
    }
    public static async Task<Report> Run(LocalInfo info, int port, Profile cfg, int minutes, bool online, bool upload, IProgress<string> stage, CancellationToken ct)
    {
        stage.Report("检查本地监听和网关");
        bool adapter = NetworkInterface.GetIsNetworkAvailable(), gateway = false;
        try
        {
            gateway = NetworkInterface.GetAllNetworkInterfaces().Any(i => i.OperationalStatus == OperationalStatus.Up && i.GetIPProperties().GatewayAddresses.Count > 0);
        }
        catch { }
        var l = info.Listener(port);
        bool allowed = Approved(l, cfg, port);
        string proxy = l == null ? "未监听" : !allowed ? "进程待核实" : await Machine.CanConnect(port, ct) ? "可连接" : "无法连接";
        ct.ThrowIfCancellationRequested();
        stage.Report("读取重连事件");
        var log = Events.Scan(minutes);
        var service = Result.None;
        var cloud = Result.None;
        var speed = Result.None;
        if (online && proxy == "可连接")
        {
            bool Same() => Machine.Listeners(Machine.Connections(), Machine.SystemPort()).Any(y => y.Port == port && y.Owner == l!.Owner);
            foreach (int i in upload ? new[] { 0, 1, 2 } : new[] { 0, 1 })
            {
                ct.ThrowIfCancellationRequested();
                if (!Same())
                {
                    proxy = "监听发生变化";
                    break;
                }
                stage.Report(new[] { "检查服务连接", "检查云端连接", "上传 1.5 MB 随机数据" }[i]);
                var r = await Request(port, new[] { "https://chatgpt.com/backend-api/codex/responses", "https://codex-cloud-backend.chatgpt.com/", "https://speed.cloudflare.com/__up" }[i], i == 2, ct);
                if (i == 0)
                    service = r;
                else if (i == 1)
                    cloud = r;
                else
                    speed = r;
            }
        }
        ct.ThrowIfCancellationRequested();
        return new(DateTime.Now, minutes, info.App != null, info.Running, adapter, gateway, info.ProxySockets, info.OtherSockets, proxy, log, service, cloud, speed);
    }
}
