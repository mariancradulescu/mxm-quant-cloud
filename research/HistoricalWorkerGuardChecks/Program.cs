using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;
using Mxm.Cloud;
static class Program
{
    static void Need(bool condition,string message){if(!condition)throw new InvalidDataException(message);}
    static object Inspect(string path,bool algorithm)
    {
        using var stream=File.OpenRead(path);using var pe=new PEReader(stream);var md=pe.GetMetadataReader();
        var rows=new List<(string Name,string? Key,string? Value)>();
        foreach(var handle in md.GetAssemblyDefinition().GetCustomAttributes())
        {
            var a=md.GetCustomAttribute(handle);if(a.Constructor.Kind!=HandleKind.MemberReference)continue;
            var member=md.GetMemberReference((MemberReferenceHandle)a.Constructor);
            if(member.Parent.Kind!=HandleKind.TypeReference)continue;
            string name=md.GetString(md.GetTypeReference((TypeReferenceHandle)member.Parent).Name);
            if(name is not ("TargetFrameworkAttribute" or "AssemblyMetadataAttribute"))continue;
            var blob=md.GetBlobReader(a.Value);Need(blob.ReadUInt16()==1,"ASSEMBLY_ATTRIBUTE_PROLOGUE");
            string? first=blob.ReadSerializedString();string? second=name=="AssemblyMetadataAttribute"?blob.ReadSerializedString():null;
            rows.Add((name,first,second));
        }
        Need(rows.Count(x=>x.Name=="TargetFrameworkAttribute"&&x.Key==".NETCoreApp,Version=v10.0")==1,"EXACT_NATIVE_MODULE_FRAMEWORK");
        if(algorithm)Need(rows.Count(x=>x.Name=="AssemblyMetadataAttribute"&&x.Key=="MXM_HISTORICAL_WORKER_VALIDATION"&&x.Value=="true")==1,
            "HISTORICAL_PROFILE_MUST_BE_EMBEDDED_IN_COMPILED_MODULE");
        return new{File=Path.GetFileName(path),Sha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant(),
            Module=md.GetGuid(md.GetModuleDefinition().Mvid),Framework=".NETCoreApp,Version=v10.0",HistoricalProfile=algorithm};
    }
    static int Main(string[] args)
    {
        const string tf=".NETCoreApp,Version=v10.0";var runtime=new Version(10,0,9);
        foreach(string mode in new[]{"SilentBacktesting","VisualBacktesting","Optimization"})
            Need(NativeHistoricalWorkerGuard.Assess(mode,tf,tf,runtime,true).Allowed,"HISTORICAL_MODE_ALLOWED");
        foreach(string mode in new[]{"RealTime","","UNKNOWN"})
            Need(!NativeHistoricalWorkerGuard.Assess(mode,tf,tf,runtime,true).Allowed,"NONHISTORICAL_MODE_REJECTED");
        Need(!NativeHistoricalWorkerGuard.Assess("SilentBacktesting",".NETCoreApp,Version=v8.0",tf,runtime,true).Allowed&&
            !NativeHistoricalWorkerGuard.Assess("SilentBacktesting",tf,".NETCoreApp,Version=v8.0",runtime,true).Allowed&&
            !NativeHistoricalWorkerGuard.Assess("SilentBacktesting",tf,tf,new Version(8,0),true).Allowed,
            "MIXED_RUNTIME_OR_OLD_MODULE_REJECTED");
        Need(NativeHistoricalWorkerGuard.Assess("RealTime",tf,tf,runtime,false).Allowed,"LEGACY_OBSERVATION_PROFILE_PRESERVED");
        Need(args.Length==3,"NATIVE_PROFILE_INSPECTION_ARGUMENTS");
        var receipt=new{Study="OWNER_NATIVE_HISTORICAL_WORKER_GUARD_1",ModeChecksPassed=true,
            Algorithm=Inspect(args[0],true),Core=Inspect(args[1],false),ComponentRuntime=Environment.Version.ToString(),
            ActualOfficialWorkerExecuted=false,OnStartExecuted=false,AuthenticationRepeated=false,RealCredentialsUsed=false,
            CredentialIsolationCertified=false,SourceBrokerRequests=0,Orders=0,CloudActivated=false};
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(args[2]))!);
        File.WriteAllText(args[2],JsonSerializer.Serialize(receipt));Console.WriteLine(JsonSerializer.Serialize(receipt));return 0;
    }
}
