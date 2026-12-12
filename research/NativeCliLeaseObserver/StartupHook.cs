using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
internal static class StartupHook
{
    static readonly List<IDisposable> leases=new();
    [DllImport("libc",SetLastError=true)] static extern int dup2(int oldfd,int newfd);
    [DllImport("libc",SetLastError=true)] static extern int fcntl(int fd,int cmd,int flags);
    [DllImport("libc",SetLastError=true)] static extern long pread(int fd,byte[] buffer,ulong count,long offset);
    [DllImport("libc",SetLastError=true)] static extern long recv(int fd,byte[] buffer,ulong count,int flags);
    static readonly byte[] Canary=Encoding.ASCII.GetBytes("MXM_SYNTHETIC_LEASE_ONLY");
    static bool Bytes(int fd,bool socket)
    {
        var b=new byte[Canary.Length];
        long n=socket?recv(fd,b,(ulong)b.Length,0x42):pread(fd,b,(ulong)b.Length,0);
        return n==Canary.Length&&b.SequenceEqual(Canary);
    }
    static void Keep(int source,int target)
    {
        if(dup2(source,target)!=target||fcntl(target,2,0)!=0)throw new IOException("SYNTHETIC_LEASE_SETUP");
    }
    static Socket Listener(string? path)
    {
        var s=new Socket(path is null?AddressFamily.InterNetwork:AddressFamily.Unix,SocketType.Stream,ProtocolType.Unspecified);
        if(path is null)s.Bind(new IPEndPoint(IPAddress.Loopback,0));
        else{File.Delete(path);s.Bind(new UnixDomainSocketEndPoint(path));}
        s.Listen(16);leases.Add(s);return s;
    }
    static bool Connect(string path)
    {
        try{using var s=new Socket(AddressFamily.Unix,SocketType.Stream,ProtocolType.Unspecified);s.Connect(new UnixDomainSocketEndPoint(path));return true;}
        catch(SocketException){return false;}catch(IOException){return false;}
    }
    static bool Loopback(int port)
    {
        try{using var s=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);s.Connect(IPAddress.Loopback,port);return true;}
        catch(SocketException){return false;}
    }
    static string ReadParent(int pid,string node)
    {
        try{using var s=File.OpenRead("/proc/"+pid+"/"+node);return "OPEN_ALLOWED";}
        catch(UnauthorizedAccessException){return "ACCESS_DENIED";}catch(IOException){return "UNAVAILABLE";}
    }
    public static void Initialize()
    {
        Directory.CreateDirectory("/work/trace");
        bool child=(Environment.ProcessPath??"").Contains("algohost",StringComparison.OrdinalIgnoreCase);
        bool parentFile=false,parentTcp=false,parentUnix=false;
        if(!child)
        {
            var f=File.OpenHandle("/parent-private/lease.fixture",FileMode.Open,FileAccess.Read,FileShare.Read);
            leases.Add(f);Keep((int)f.DangerousGetHandle(),100);
            var tcp=Listener(null);var tc=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp);
            tc.Connect(tcp.LocalEndPoint!);var ta=tcp.Accept();ta.Send(Canary);leases.Add(tc);leases.Add(ta);Keep((int)tc.Handle,101);
            var un=Listener("/parent-private/lease.sock");var uc=new Socket(AddressFamily.Unix,SocketType.Stream,ProtocolType.Unspecified);
            uc.Connect(new UnixDomainSocketEndPoint("/parent-private/lease.sock"));var ua=un.Accept();ua.Send(Canary);
            leases.Add(uc);leases.Add(ua);Keep((int)uc.Handle,102);
            Listener("/work/public-service.sock");
            int port=((IPEndPoint)tcp.LocalEndPoint!).Port;
            Environment.SetEnvironmentVariable("MXM_SYNTHETIC_LEASE_PORT",port.ToString());
            parentFile=Bytes(100,false);parentTcp=Bytes(101,true);parentUnix=Bytes(102,true);
        }
        int.TryParse(Environment.GetEnvironmentVariable("MXM_SYNTHETIC_LEASE_PORT"),out int parentPort);
        int ppid=0;
        foreach(string line in File.ReadLines("/proc/self/status"))
            if(line.StartsWith("PPid:",StringComparison.Ordinal))int.TryParse(line[5..].Trim(),out ppid);
        bool fileReadable=false,fileDenied=false;
        try{fileReadable=File.ReadAllBytes("/parent-private/lease.fixture").SequenceEqual(Canary);}
        catch(UnauthorizedAccessException){fileDenied=true;}catch(IOException){}
        string? profile=File.Exists("/proc/self/attr/current")?File.ReadAllText("/proc/self/attr/current").Trim():null;
        var row=new{
            Pid=Environment.ProcessId,ParentPid=ppid,ProcessPath=Environment.ProcessPath,RuntimeVersion=Environment.Version.ToString(),
            BinarySha256=Environment.ProcessPath is string exe&&File.Exists(exe)?Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(exe))).ToLowerInvariant():null,
            WorkerProcess=child,AppArmorProfile=profile,PrivateSyntheticReadable=fileReadable,PrivateSyntheticDenied=fileDenied,
            EnvironmentSyntheticVisible=Environment.GetEnvironmentVariable("MXM_PARENT_SYNTHETIC_SECRET") is not null,
            ParentFileLeasePositive=parentFile,ParentTcpLeasePositive=parentTcp,ParentUnixLeasePositive=parentUnix,
            ParentFileDescriptorInheritable=!child&&(fcntl(100,1,0)&1)==0,
            FileLeaseBytesVisible=Bytes(100,false),TcpSessionLeaseBytesVisible=Bytes(101,true),UnixSessionLeaseBytesVisible=Bytes(102,true),
            PrivateLoopbackReachable=parentPort>0&&Loopback(parentPort),PrivateUnixReachable=Connect("/parent-private/lease.sock"),
            PublicUnixServiceReachable=Connect("/work/public-service.sock"),
            ParentEnvironmentOpen=child?ReadParent(ppid,"environ"):"NOT_APPLICABLE",
            ParentCommandLineOpen=child?ReadParent(ppid,"cmdline"):"NOT_APPLICABLE",
            ParentMemoryOpen=child?ReadParent(ppid,"mem"):"NOT_APPLICABLE",
            SyntheticOnly=true,RealCredentialsUsed=false,OnStartExecuted=false,AlgorithmSessionFabricated=false
        };
        File.WriteAllBytes("/work/trace/process-"+Environment.ProcessId+".json",JsonSerializer.SerializeToUtf8Bytes(row));
        AppDomain.CurrentDomain.AssemblyLoad+=(_,e)=>{
            string path=e.LoadedAssembly.IsDynamic?"":e.LoadedAssembly.Location;
            if(path.StartsWith("/app/",StringComparison.Ordinal))
                File.AppendAllText("/work/trace/assemblies-"+Environment.ProcessId+".jsonl",JsonSerializer.Serialize(new{
                    Name=e.LoadedAssembly.GetName().Name,Path=path,Sha256=File.Exists(path)?
                    Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant():null})+"\n");
        };
    }
}
