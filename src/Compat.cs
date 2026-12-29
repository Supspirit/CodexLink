using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Reflection;
[assembly: AssemblyVersion("0.3.1.0")]
[assembly: AssemblyProduct("CodexLink Lite")]
[assembly: AssemblyDescription("CodexLink 轻量网络助手")]
namespace System.Runtime.CompilerServices { internal static class IsExternalInit {} }
namespace CodexLink {
    internal static class Compat {
        public static string Exe => Assembly.GetExecutingAssembly().Location;
        internal static bool Full(string p) => !string.IsNullOrWhiteSpace(p) && p.Length >= 3 && p[1] == ':' && (p[2] == '\\' || p[2] == '/');
        internal static string Utf8(IntPtr ptr) {
            if(ptr == IntPtr.Zero) return "";
            int n=0;
            while(n<512 && Marshal.ReadByte(ptr,n)!=0) n++;
            byte[] bytes=new byte[n];
            Marshal.Copy(ptr, bytes, 0,n);
            return Encoding.UTF8.GetString(bytes);
        }
        public static async Task ConnectAsync(this TcpClient client, System.Net.IPAddress address, int port, CancellationToken token) {
            using var registration=token.Register(client.Close);
            try { await client.ConnectAsync(address,port).ConfigureAwait(false); }
            finally { token.ThrowIfCancellationRequested(); }
        }
    }
}
