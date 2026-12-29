using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace CodexLink;

internal record LogEvent(long Time, string Turn, string Kind);
internal record Summary(bool Available, int Retries, int Fallbacks, int[] Seconds, int[] Bins, bool Capped = false)
{
    internal static readonly Summary Missing = new(false, 0, 0, Array.Empty<int>(), new int[12]);
    public int Near80 => Seconds.Count(n => n >= 78 && n <= 82);
}
internal static class Events
{
    const string Dll = "winsqlite3.dll";
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string file, out IntPtr db, int flags, IntPtr v);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int len, out IntPtr stmt, IntPtr tail);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_step(IntPtr stmt);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_finalize(IntPtr stmt);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern int sqlite3_close(IntPtr db);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern long sqlite3_column_int64(IntPtr stmt, int col);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr sqlite3_column_text(IntPtr stmt, int col);
    internal static Summary Pair(IEnumerable<LogEvent> input, long now, int minutes, bool capped = false)
    {
        var open = new Dictionary<string, long>();
        var durations = new List<int>();
        var bins = new int[12];
        int retries = 0, backs = 0;
        foreach (var e in input)
        {
            long age = now - e.Time;
            if (age < 0 || age >= 60 * minutes)
                continue;
            bool valid = e.Turn.Length > 0;
            if (e.Kind == "open")
            {
                if (valid)
                    open[e.Turn] = e.Time;
                continue;
            }
            if (e.Kind == "retry")
            {
                retries++;
                bins[11 - (int)(age * 12 / (60 * minutes))]++;
            }
            else if (e.Kind == "fallback")
                backs++;
            else
            {
                if (valid)
                    open.Remove(e.Turn);
                continue;
            }
            if (valid && open.TryGetValue(e.Turn, out var from) && open.Remove(e.Turn) && e.Time >= from && e.Time - from <= 600)
                durations.Add((int)(e.Time - from));
        }
        return new(true, retries, backs, durations.ToArray(), bins, capped);
    }
    internal static Summary Scan(int minutes = 30, string? folder = null)
    {
        IntPtr db = IntPtr.Zero, stmt = IntPtr.Zero;
        try
        {
            if (minutes is not (30 or 60 or 1440))
                return Summary.Missing;
            var dir = folder ?? Environment.GetEnvironmentVariable("CODEX_HOME") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
            if (!Directory.Exists(dir) || !Compat.Full(dir) || dir.StartsWith(@"\\"))
                return Summary.Missing;
            var path = Directory.EnumerateFiles(dir, "logs_*.sqlite").Where(f => Regex.IsMatch(Path.GetFileName(f), @"^logs_\d+\.sqlite$")).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if (path == null || sqlite3_open_v2(path, out db, 1, IntPtr.Zero) != 0)
                return Summary.Missing;
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            // 只输出时间、事件类型和限定的关联字段，不返回日志正文、聊天文本或路径。
            string sql = $@"SELECT ts,thread_id,
              CASE WHEN instr(feedback_log_body,'turn.id=')>0 THEN substr(feedback_log_body,instr(feedback_log_body,'turn.id=')+8,38) ELSE '' END,
              CASE WHEN target='codex_core::responses_retry' THEN 'retry'
                 WHEN target='codex_core::client' THEN 'fallback' ELSE 'open' END
              FROM logs WHERE ts >= {now - 60L * minutes}
              AND (target='codex_core::responses_retry'
              OR (target='codex_core::client' AND instr(feedback_log_body,'falling back to HTTP')>0)
              OR (target='codex_api::endpoint::responses_websocket' AND instr(feedback_log_body,'status=101')>0
                  AND instr(feedback_log_body,'websocket.warmup=true')=0))
              ORDER BY id DESC LIMIT 3001";
            if (sqlite3_prepare_v2(db, sql, -1, out stmt, IntPtr.Zero) != 0)
                return Summary.Missing;
            string S(int col) => Compat.Utf8(sqlite3_column_text(stmt, col)) ?? "";
            int rc;
            var rows = new List<LogEvent>();
            while ((rc = sqlite3_step(stmt)) == 100)
            {
                var thread = S(1);
                var id = S(2).TrimStart('"');
                string turn = id.Length >= 36 && Guid.TryParseExact(id.Substring(0, 36), "D", out var t) && Guid.TryParse(thread, out var th) ? th.ToString("N") + t.ToString("N") : "";
                rows.Add(new(sqlite3_column_int64(stmt, 0), turn, S(3)));
            }
            if (rc != 101)
                return Summary.Missing;
            return Pair(rows.Take(3000).Reverse(), now, minutes, rows.Count > 3000);
        }
        catch { return Summary.Missing; }
        finally { if (stmt != IntPtr.Zero) sqlite3_finalize(stmt); if (db != IntPtr.Zero) sqlite3_close(db); }
    }
}
