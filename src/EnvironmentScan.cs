using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace CodexLink;

internal record PortInfo(int Port, int Owner, string Process, bool Registered, bool Recognized)
{
    public bool Trusted => Recognized || Registered;
    public string Description => Process + " · " + (Recognized ? "已知代理进程" : Registered ? "系统代理监听" : "其他监听程序");
}
internal record LocalInfo(string? App, int RegisteredPort, PortInfo[] Candidates, int Sessions, int ProxySockets, int OtherSockets)
{
    public bool Running => Sessions > 0;
    public PortInfo? Listener(int port) => Candidates.FirstOrDefault(p => p.Port == port);
    public int Suggested => Suggest(Candidates);
    internal static int Suggest(PortInfo[] candidates) => candidates.Where(p => p.Trusted).OrderByDescending(p => p.Registered).ThenByDescending(p => p.Port == 7897).FirstOrDefault()?.Port ?? 0;
}
internal static class Machine
{
    [DllImport("iphlpapi.dll")]
    static extern int GetExtendedTcpTable(IntPtr buffer, ref int size, bool sort, int family, int tableClass, int reserved);
    internal record TcpRow(int State, uint Local, int Port, uint Remote, int RemotePort, int Owner);
    internal static List<TcpRow> Connections()
    {
        const int AfInet = 2, OwnerPidAll = 5;
        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, false, AfInet, OwnerPidAll, 0);
        for (int tries = 0; tries < 3 && size > 0 && size < 64_000_000; tries++)
        {
            var p = Marshal.AllocHGlobal(size);
            try
            {
                int rv = GetExtendedTcpTable(p, ref size, false, AfInet, OwnerPidAll, 0);
                if (rv == 122)
                    continue;
                if (rv != 0)
                    break;
                int n = Marshal.ReadInt32(p);
                var rows = new List<TcpRow>();
                if (n < 0 || n > (size - 4) / 24)
                    break;
                for (int i = 0; i < n; i++)
                {
                    IntPtr q = p + 4 + i * 24;
                    int Port(int o) => Marshal.ReadByte(q, o) * 256 + Marshal.ReadByte(q, o + 1);
                    rows.Add(new(Marshal.ReadInt32(q), unchecked((uint)Marshal.ReadInt32(q, 4)), Port(8),
                      unchecked((uint)Marshal.ReadInt32(q, 12)), Port(16), Marshal.ReadInt32(q, 20)));
                }
                return rows;
            }
            finally { Marshal.FreeHGlobal(p); }
        }
        throw new InvalidOperationException("当前无法读取 IPv4 监听表。请稍后重试。");
    }
    internal static int SystemPort()
    {
        try
        {
            using var reg = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings");
            if (reg?.GetValue("ProxyEnable") is not int i || i == 0)
                return 0;
            string value = reg.GetValue("ProxyServer") as string ?? "";
            foreach (var part in value.Split(';').OrderByDescending(x => x.StartsWith("https=", StringComparison.OrdinalIgnoreCase)))
            {
                string addr = part.Trim();
                if (addr.Contains('='))
                {
                    var item = addr.Split(new[]{'='}, 2);
                    if (item[0].ToLowerInvariant() is not ("https" or "http"))
                        continue;
                    addr = item[1];
                }
                if (Uri.TryCreate(addr.Contains("://") ? addr : "http://" + addr, UriKind.Absolute, out var u)
                  && (u.Host == "127.0.0.1" || u.Host == "localhost") && u.Port > 0)
                    return u.Port;
            }
        }
        catch { }
        return 0;
    }
    static string NameOf(int id)
    {
        try
        {
            using var p = Process.GetProcessById(id);
            return p.ProcessName;
        }
        catch { return "未知进程"; }
    }
    public static PortInfo[] Listeners(List<TcpRow> rows, int registered)
    {
        var names = new Dictionary<int, string>();
        return rows.Where(z => z.State == 2 && (z.Local == 0x0100007f || z.Local == 0)).Select(z =>
        {
            if (!names.TryGetValue(z.Owner, out var n))
                names[z.Owner] = n = NameOf(z.Owner);
            return new PortInfo(z.Port, z.Owner, n, z.Port == registered, n.ToLowerInvariant() is "verge-mihomo" or "mihomo" or "clash" or "clash-meta" or "clash-win64");
        }).OrderByDescending(z => z.Registered).ThenByDescending(z => z.Recognized).ToArray();
    }
    internal static string? AppPath()
    {
        try
        {
            var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            start.Arguments = "-NoProfile -NonInteractive -Command \"[Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); (Get-AppxPackage -Name OpenAI.Codex -ErrorAction SilentlyContinue | Sort-Object Version -Descending | Select-Object -First 1).InstallLocation\"";
            using var p = Process.Start(start)!;
            Task<string> output = p.StandardOutput.ReadToEndAsync();
            var errors = p.StandardError.ReadToEndAsync();
            if (!p.WaitForExit(8000))
            {
                p.Kill();
                return null;
            }
            string dir = output.GetAwaiter().GetResult().Trim();
            if (!Compat.Full(dir) || !Path.GetFileName(dir).StartsWith("OpenAI.Codex_", StringComparison.OrdinalIgnoreCase))
                return null;
            foreach (var name in new[] { "ChatGPT.exe", "Codex.exe" })
            {
                string f = Path.Combine(dir, "app", name);
                if (File.Exists(f))
                    return f;
            }
        }
        catch { }
        return null;
    }
    internal static int[] Instances(string? app)
    {
        if (string.IsNullOrEmpty(app))
            return Array.Empty<int>();
        var ids = new List<int>();
        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(app)))
        {
            using (p)
                try
                {
                    if (p.SessionId == Process.GetCurrentProcess().SessionId && string.Equals(p.MainModule?.FileName, app, StringComparison.OrdinalIgnoreCase))
                        ids.Add(p.Id);
                }
                catch { }
        }
        return ids.ToArray();
    }
    internal static LocalInfo Inspect(int port)
    {
        var app = AppPath();
        var active = Instances(app);
        int reg = SystemPort();
        var rows = Connections();
        var listeners = Listeners(rows, reg);
        if (port == 0)
            port = LocalInfo.Suggest(listeners);
        var ids = new HashSet<int>(active);
        foreach (var p in Process.GetProcessesByName("codex"))
        {
            using (p)
                try
                {
                    if (p.SessionId == Process.GetCurrentProcess().SessionId)
                        ids.Add(p.Id);
                }
                catch { }
        }
        var connections = rows.Where(z => z.State == 5 && ids.Contains(z.Owner)).ToList();
        return new(app, reg, listeners, active.Length, connections.Count(x => x.Remote == 0x0100007f && x.RemotePort == port), connections.Count(x => (x.Remote & 255) != 127));
    }
    internal static async Task<bool> CanConnect(int port, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(1800);
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, port, timeout.Token);
            return true;
        }
        catch (Exception) when (!ct.IsCancellationRequested) { return false; }
    }
}
