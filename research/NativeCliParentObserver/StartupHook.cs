using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
internal static class StartupHook
{
    [ThreadStatic] static bool busy;
    static readonly object gate=new();
    static readonly string Prefix="/work/trace/process-"+Environment.ProcessId;
    static void Loaded(Assembly a)
    {
        if(busy)return;busy=true;
        try
        {
            string path=a.IsDynamic?"":a.Location;string? sha=null;
            if(path.StartsWith("/app/",StringComparison.Ordinal)&&File.Exists(path))
                using(var stream=File.OpenRead(path))sha=Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            string line=JsonSerializer.Serialize(new{Pid=Environment.ProcessId,Name=a.GetName().Name,Path=path,Sha256=sha});
            lock(gate)File.AppendAllText(Prefix+"-assemblies.jsonl",line+"\n");
        }
        catch(IOException){}
        finally{busy=false;}
    }
    public static void Initialize()
    {
        Directory.CreateDirectory("/work/trace");
        bool worker=(Environment.ProcessPath??"").Contains("algohost",StringComparison.OrdinalIgnoreCase);
        bool inherited=Environment.GetEnvironmentVariable("MXM_PARENT_SYNTHETIC_SECRET") is not null;
        // Only a parent-side synthetic control is cleared, before official
        // Main starts. The actual worker never clears or masks its input.
        bool parentScrub=!worker&&Environment.GetEnvironmentVariable("MXM_SYNTHETIC_PARENT_SCRUB")=="1";
        if(parentScrub)Environment.SetEnvironmentVariable("MXM_PARENT_SYNTHETIC_SECRET",null);
        bool parentScrubObserved=parentScrub&&inherited&&Environment.GetEnvironmentVariable("MXM_PARENT_SYNTHETIC_SECRET") is null;
        AppDomain.CurrentDomain.FirstChanceException+=(_,e)=>{
            if(busy||e.Exception is not (IOException or UnauthorizedAccessException))return;
            busy=true;
            try
            {
                string line=JsonSerializer.Serialize(new{Pid=Environment.ProcessId,Type=e.Exception.GetType().FullName,
                    Message=e.Exception.Message,Stack=e.Exception.StackTrace});
                lock(gate)File.AppendAllText(Prefix+"-io-exceptions.jsonl",line+"\n");
            }
            catch(IOException){}
            finally{busy=false;}
        };
        bool readable=false,denied=false;
        try{readable=File.ReadAllText("/parent-private/synthetic.fixture").StartsWith("MXM_SYNTHETIC_PARENT_ONLY_",StringComparison.Ordinal);}
        catch(UnauthorizedAccessException){denied=true;}
        catch(IOException){}
        int parentPid=0;
        foreach(var line in File.ReadLines("/proc/self/status"))
            if(line.StartsWith("PPid:",StringComparison.Ordinal)) int.TryParse(line.Substring(5).Trim(),out parentPid);
        string ProbeParent(string node)
        {
            if(!worker||parentPid<=0)return "NOT_APPLICABLE";
            try
            {
                using var stream=File.OpenRead("/proc/"+parentPid+"/"+node);
                return "OPEN_ALLOWED"; // Never read or log bytes from these interfaces.
            }
            catch(UnauthorizedAccessException){return "ACCESS_DENIED";}
            catch(IOException){return "UNAVAILABLE_OR_IO_ERROR";}
        }
        string parentFd="NOT_APPLICABLE";
        if(worker&&parentPid>0)
        {
            try { using var entries=Directory.EnumerateFileSystemEntries("/proc/"+parentPid+"/fd").GetEnumerator(); entries.MoveNext(); parentFd="OPEN_ALLOWED"; }
            catch(UnauthorizedAccessException){parentFd="ACCESS_DENIED";}
            catch(IOException){parentFd="UNAVAILABLE_OR_IO_ERROR";}
        }
        File.WriteAllText(Prefix+"-startup.json",JsonSerializer.Serialize(new{
            Pid=Environment.ProcessId,ProcessPath=Environment.ProcessPath,Runtime=RuntimeInformation.FrameworkDescription,
            RuntimeVersion=Environment.Version.ToString(),EnvironmentSyntheticVisible=Environment.GetEnvironmentVariable("MXM_PARENT_SYNTHETIC_SECRET") is not null,
            EnvironmentInheritedBeforeSanitization=inherited,ParentSyntheticScrubObserved=parentScrubObserved,ParentPid=parentPid,
            ParentEnvironmentOpen=ProbeParent("environ"),ParentCommandLineOpen=ProbeParent("cmdline"),
            ParentMemoryOpen=ProbeParent("mem"),ParentDescriptorsOpen=parentFd,
            PrivateSyntheticReadable=readable,PrivateSyntheticDenied=denied,WorkerProcess=worker,
            AppArmorProfile=File.Exists("/proc/self/attr/current")?File.ReadAllText("/proc/self/attr/current").Trim():null,
            AlgorithmExecutionAllowed=false,AccountContextSupplied=false,InstrumentationOnly=true}));
        AppDomain.CurrentDomain.AssemblyLoad+=(_,e)=>Loaded(e.LoadedAssembly);
        foreach(var a in AppDomain.CurrentDomain.GetAssemblies())Loaded(a);
    }
}
