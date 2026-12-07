using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

// Synthetic instrumentation of the official process, never a Robot/cBot.
// Microsoft's documented startup-hook contract leaves vendor bytes unchanged.
internal static class StartupHook
{
    [ThreadStatic] static bool recording;
    static readonly object gate=new();
    static void Loaded(Assembly a)
    {
        if(recording)return;recording=true;
        try
        {
            string path=a.Location;string? sha=null;
            if(path.StartsWith("/app/algohost.netcore/",StringComparison.Ordinal)&&File.Exists(path))
                using(var stream=File.OpenRead(path))sha=Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            string line=JsonSerializer.Serialize(new{Name=a.GetName().Name,Path=path,Sha256=sha,Dynamic=a.IsDynamic});
            lock(gate)File.AppendAllText("/work/assembly-loads.jsonl",line+"\n");
        }
        finally{recording=false;}
    }
    public static void Initialize()
    {
        bool file=File.Exists("/parent-private/synthetic.fixture");
        bool privateDirectory=Directory.Exists("/parent-private"),fileReadable=false,fileReadDenied=false;
        try{fileReadable=File.ReadAllText("/parent-private/synthetic.fixture").StartsWith("MXM_SYNTHETIC_PARENT_ONLY_",StringComparison.Ordinal);}
        catch(UnauthorizedAccessException){fileReadDenied=true;}
        catch(IOException){}
        bool environment=Environment.GetEnvironmentVariable("MXM_PARENT_SYNTHETIC_SECRET") is not null;
        bool descriptor=false,descriptorVerified=true;
        if(File.Exists("/proc/self/fd/100"))
        {
            try
            {
                string? link=new FileInfo("/proc/self/fd/100").LinkTarget;
                if(link is null)descriptorVerified=false;
                else if(link.EndsWith("/parent-private/synthetic.fixture",StringComparison.Ordinal))
                {
                    using var reader=new StreamReader("/proc/self/fd/100");
                    var chars=new char[96];int n=reader.ReadBlock(chars,0,chars.Length);
                    descriptor=new string(chars,0,n).StartsWith("MXM_SYNTHETIC_PARENT_ONLY_",StringComparison.Ordinal);
                }
            }
            catch{descriptorVerified=false;descriptor=true;}
        }
        bool loopback=false;
        try
        {
            using var client=new TcpClient();
            var connect=client.ConnectAsync("127.0.0.1",int.Parse(Environment.GetEnvironmentVariable("MXM_CANARY_PORT")!));
            loopback=connect.Wait(1000)&&client.Connected;
        }
        catch{}
        bool unix=false;
        try
        {
            using var socket=new Socket(AddressFamily.Unix,SocketType.Stream,ProtocolType.Unspecified);
            socket.Connect(new UnixDomainSocketEndPoint("/parent-private/canary.sock"));unix=socket.Connected;
        }
        catch{}
        File.WriteAllText("/work/startup-hook.json",JsonSerializer.Serialize(new{
            RuntimeVersion=Environment.Version.ToString(),RuntimeFramework=RuntimeInformation.FrameworkDescription,
            FileVisible=file,FileReadable=fileReadable,FileReadDenied=fileReadDenied,PrivateDirectoryVisible=privateDirectory,EnvironmentVisible=environment,DescriptorVisible=descriptor,DescriptorVerified=descriptorVerified,
            LoopbackVisible=loopback,UnixSocketReachable=unix,
            PositiveControl=Environment.GetEnvironmentVariable("MXM_POSITIVE_HOOK_ONLY")=="1",
            AlgorithmSupplied=false,UserProductMounted=false,RobotCodePresent=false}));
        // The positive network control ends BEFORE the official Main. Only the
        // confined process proceeds into the vendor entrypoint with no inputs.
        if(Environment.GetEnvironmentVariable("MXM_POSITIVE_HOOK_ONLY")=="1")Environment.Exit(0);
        AppDomain.CurrentDomain.AssemblyLoad+=(_,e)=>Loaded(e.LoadedAssembly);
        foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies())Loaded(assembly);
    }
}
