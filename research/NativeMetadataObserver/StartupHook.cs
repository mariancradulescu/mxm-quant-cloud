using System.Security.Cryptography;
using System.Text.Json;
internal static class StartupHook
{
    static object Snapshot(string stage)=>new{Stage=stage,Pid=Environment.ProcessId,Path=Environment.ProcessPath,
        Runtime=Environment.Version.ToString(),BinarySha256=Environment.ProcessPath is string p?Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))).ToLowerInvariant():null,
        Profile=File.ReadAllText("/proc/self/attr/current").Trim(),
        LoadedProbeAssemblies=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetName().Name)
            .Where(n=>n is not null&&(n.Contains("MetadataLoad",StringComparison.Ordinal)||n.Contains("MetadataWitness",StringComparison.Ordinal))).ToArray()};
    static void Save(string stage)
    {
        string root=Environment.GetEnvironmentVariable("MXM_METADATA_TRACE")??throw new InvalidOperationException("METADATA_TRACE_REQUIRED");
        Directory.CreateDirectory(root);
        File.WriteAllBytes(Path.Combine(root,Environment.ProcessId+"-"+stage+".json"),JsonSerializer.SerializeToUtf8Bytes(Snapshot(stage)));
    }
    public static void Initialize(){Save("START");AppDomain.CurrentDomain.ProcessExit+=(_,_)=>Save("EXIT");}
}
