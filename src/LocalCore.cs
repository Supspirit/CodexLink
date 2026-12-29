using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Net;
using System.Net.Sockets;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace CodexLink;

// An isolated child core, owned by a kill-on-close job. Only loopback HTTP listeners are created.
internal sealed class LocalCore : IDisposable
{
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr attr,string? name);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job,int kind,IntPtr memory,int bytes);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job,IntPtr process);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    Process? child;
    IntPtr job;
    string? temp;
    public int[] Ports=Array.Empty<int>();
    public int Id=>child?.Id??0;
    public bool Owns(int port)=>child!=null&&!child.HasExited && Machine.Connections().Any(r=>r.Local==0x0100007f && r.Port==port && r.Owner==Id && r.State==2);
    public static string? Binary(){
        var file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Clash Verge","verge-mihomo.exe");
        if(File.Exists(file))return file;
        return null;
    }
    internal static string Config(IList<RouteNode> nodes,int[] ports){
        var outbound=new List<Dictionary<string,object>>();
        var inbound=new List<object>();
        for(int i=0;i<nodes.Count;i++){
            string label="out"+i;
            var copy=new Dictionary<string,object>(nodes[i].Options){["name"]=label,["skip-cert-verify"]=false};
            outbound.Add(copy);
            inbound.Add(new {name="in"+i,type="http",listen="127.0.0.1",port=ports[i],proxy=label});
        }
        var conf=new Dictionary<string,object>{
            ["mode"]="rule",["allow-lan"]=false,["log-level"]="silent",["ipv6"]=false,
            ["proxies"]=outbound,["listeners"]=inbound,["rules"]=new[]{"MATCH,REJECT"},
            ["profile"]=new Dictionary<string,object>{{"store-selected",false},{"store-fake-ip",false}}
        };
        return new JavaScriptSerializer().Serialize(conf);
    }
    static int[] Reserve(int n){
        var sockets=new List<TcpListener>();
        try{
            for(int i=0;i<n;i++){var s=new TcpListener(IPAddress.Loopback,0);s.Start();sockets.Add(s);}
            return sockets.Select(s=>((IPEndPoint)s.LocalEndpoint).Port).ToArray();
        }finally{foreach(var s in sockets)s.Stop();}
    }
    public static async Task<LocalCore> Start(IList<RouteNode> nodes,CancellationToken ct){
        var host=new LocalCore();
        try{
            ct.ThrowIfCancellationRequested();
            var file=Binary()??throw new InvalidOperationException();
            if(nodes.Count<1||nodes.Count>Catalog.Limit)throw new InvalidOperationException();
            host.Ports=Reserve(nodes.Count);
            host.temp=Path.Combine(Path.GetTempPath(),"CodexLink-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(host.temp);
            var si=new ProcessStartInfo(file,"-d \""+host.temp+"\" -f -"){
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=host.temp,
                RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
            };
            foreach(string k in new[]{"HTTP_PROXY","HTTPS_PROXY","ALL_PROXY","EXTERNAL_CONTROLLER","EXTERNAL_UI","SAFE_PATHS","SKIP_SAFE_PATH_CHECK"})si.EnvironmentVariables.Remove(k);
            host.job=CreateJobObject(IntPtr.Zero,null);
            if(host.job==IntPtr.Zero)throw new InvalidOperationException();
            // JOBOBJECT_EXTENDED_LIMIT_INFORMATION layout on x64.
            IntPtr limit=Marshal.AllocHGlobal(144);
            try {
                Marshal.Copy(new byte[144],0,limit,144);
                Marshal.WriteInt32(limit,16,0x2000);
                if(!SetInformationJobObject(host.job,9,limit,144))throw new InvalidOperationException();
            }finally{Marshal.FreeHGlobal(limit);}
            var proc=host.child=Process.Start(si)!;
            if(!AssignProcessToJobObject(host.job,proc.Handle))throw new InvalidOperationException();
            proc.BeginOutputReadLine();proc.BeginErrorReadLine();
            byte[] json=Encoding.UTF8.GetBytes(Config(nodes,host.Ports));
            using(var pipe=proc.StandardInput.BaseStream)await pipe.WriteAsync(json,0,json.Length,ct).ConfigureAwait(false);
            var elapsed=Stopwatch.StartNew();
            while(elapsed.ElapsedMilliseconds<6800&&!proc.HasExited){
                ct.ThrowIfCancellationRequested();
                var listeners=Machine.Connections().Where(r=>r.Owner==proc.Id&&r.State==2).ToArray();
                if(listeners.Any(r=>r.Local!=0x0100007f))throw new InvalidOperationException();
                if(host.Ports.All(p=>listeners.Any(r=>r.Port==p)))return host;
                await Task.Delay(90,ct).ConfigureAwait(false);
            }
            throw new InvalidOperationException();
        }catch(OperationCanceledException){host.Dispose();throw;}
        catch(Exception e){host.Dispose();throw new InvalidOperationException("无法启动独立测试，请检查 Clash Verge 内核和本地节点格式。原有代理未变。",e);}
    }
    public void Dispose(){
        if(job!=IntPtr.Zero){CloseHandle(job);job=IntPtr.Zero;}
        if(child!=null){
            try{if(!child.WaitForExit(600)){child.Kill();child.WaitForExit(1500);}}catch{}
            child.Dispose();child=null;
        }
        if(temp==null)return;
        try{
            foreach(string name in new[]{"cache.db","config.yaml"}){
                var file=Path.Combine(temp,name);
                if(File.Exists(file))File.Delete(file);
            }
            Directory.Delete(temp,false);
        }catch{}
        temp=null;
    }
}
