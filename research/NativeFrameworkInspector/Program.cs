using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;

if(args.Length>=3&&args[0]=="--runtime-dependencies")
{
    RuntimeDependencyContract.Write(args[1],args.Skip(2).ToArray());
    return;
}

if(args is ["--worker-channel",var channelOutput,var workerAssembly])
{
    WorkerChannelContract.Write(channelOutput,workerAssembly);
    return;
}

if(args is ["--entry-contract",var contractOutput,var bootstrap])
{
    WorkerEntryContract.Write(contractOutput,bootstrap);
    return;
}

// Diagnostic only. Read actual PE metadata without executing product code.
// No vendor writer, patch, authentication or cBot instance is used here.
static object Inspect(string path) => InspectBytes(File.ReadAllBytes(path),Path.GetFileName(path));
static object InspectBytes(byte[] bytes,string file)
{
    using var stream=new MemoryStream(bytes,false);
    using var pe=new PEReader(stream);
    var reader=pe.GetMetadataReader();
    var assembly=reader.GetAssemblyDefinition();string? target=null;
    foreach(var handle in assembly.GetCustomAttributes())
    {
        var attribute=reader.GetCustomAttribute(handle);
        if(attribute.Constructor.Kind!=HandleKind.MemberReference)continue;
        var member=reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
        if(member.Parent.Kind!=HandleKind.TypeReference)continue;
        var type=reader.GetTypeReference((TypeReferenceHandle)member.Parent);
        if(reader.GetString(type.Namespace)!="System.Runtime.Versioning"||reader.GetString(type.Name)!="TargetFrameworkAttribute")continue;
        var value=reader.GetBlobReader(attribute.Value);
        if(value.ReadUInt16()!=1)throw new InvalidDataException("FRAMEWORK_ATTRIBUTE_PROLOG");
        target=value.ReadSerializedString();
    }
    return new {File=file,Sha256=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
        Name=reader.GetString(assembly.Name),Version=assembly.Version.ToString(),TargetFramework=target,
        References=reader.AssemblyReferences.Select(h=>reader.GetAssemblyReference(h)).Select(a=>new{Name=reader.GetString(a.Name),Version=a.Version.ToString()}).ToArray()};
}
if(args.Length>=3 && args[0]=="--pe")
{
    File.WriteAllText(args[1],JsonSerializer.Serialize(new{Assemblies=args.Skip(2).Select(Inspect).ToArray(),
        ProductCodeExecuted=false},new JsonSerializerOptions{WriteIndented=true}));
    return;
}
if(args.Length>=4 && args[0]=="--bundle")
{
    string provider=Path.GetFullPath(args[2]);
    AssemblyLoadContext.Default.Resolving+=(_,name)=>File.Exists(Path.Combine(provider,name.Name+".dll"))?
        AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(provider,name.Name+".dll")):null;
    var readerAssembly=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(provider,"Core.AlgoFormat.Reader.dll"));
    var readerType=readerAssembly.GetType("Core.AlgoFormat.Reader.BundleReader",true)!;
    var contentType=readerAssembly.GetType("Core.AlgoFormat.Reader.BundleContentType",true)!;
    object runtime=Enum.Parse(contentType,"Runtime");
    var records=new List<object>();
    foreach(string path in args.Skip(3))
    {
        // Public provider reader only; no writer, private method or vendor patch.
        using var reader=(IDisposable)Activator.CreateInstance(readerType,new object?[]{path,null})!;
        object bundle=readerType.GetProperty("Bundle")!.GetValue(reader)!;
        object? target=bundle.GetType().GetProperty("TargetFramework")?.GetValue(bundle);
        var entries=(System.Collections.IEnumerable)readerType.GetMethod("EnumerateEntries")!.Invoke(reader,new[]{runtime})!;
        var assemblies=new List<object>();
        foreach(object entry in entries)
        {
            var contract=readerAssembly.GetType("Core.AlgoFormat.Reader.IBundleEntry",true)!;
            string name=(string)contract.GetProperty("RelativePath")!.GetValue(entry)!;
            if(!name.EndsWith(".dll",StringComparison.OrdinalIgnoreCase))continue;
            byte[] data=(byte[])contract.GetMethod("ReadToEnd")!.Invoke(entry,null)!;
            assemblies.Add(InspectBytes(data,name));
        }
        records.Add(new{File=Path.GetFileName(path),AlgoSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant(),
            Framework=target?.GetType().GetProperty("Moniker")?.GetValue(target)?.ToString(),Assemblies=assemblies});
    }
    File.WriteAllText(args[1],JsonSerializer.Serialize(new{Bundles=records,
        ProviderReaderSha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(readerAssembly.Location))).ToLowerInvariant(),
        PublicProviderReaderOnly=true,ProductCodeExecuted=false,VendorFilesPatched=false},new JsonSerializerOptions{WriteIndented=true}));
    return;
}
if(args.Length<3)throw new ArgumentException("output.json official-sdk-tools-folder assembly...");
string folder=Path.GetFullPath(args[1]);
AssemblyLoadContext.Default.Resolving+=(_,name)=>File.Exists(Path.Combine(folder,name.Name+".dll"))?
    AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder,name.Name+".dll")):null;
var primitives=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder,"Core.Domain.Primitives.dll"));
var framework=primitives.GetType("Core.Domain.Primitives.TargetFramework",true)!;
var resolve=framework.GetMethod("TryResolveByMoniker",BindingFlags.Public|BindingFlags.Static)!;
var monikers=new[]{"net6.0","net8.0","net10.0","net11.0"}.Select(moniker=>
{
    object?[] values={moniker,null};bool recognized=(bool)resolve.Invoke(null,values)!;
    return new{Moniker=moniker,RecognizedByThisOfficialPackage=recognized,
        ResolvedMoniker=recognized?framework.GetProperty("Moniker")!.GetValue(values[1])?.ToString():null};
}).ToArray();
File.WriteAllText(args[0],JsonSerializer.Serialize(new{Assemblies=args.Skip(2).Select(Inspect).ToArray(),
    OfficialPackageFrameworkRecognition=monikers,ProviderAssemblySha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(primitives.Location))).ToLowerInvariant(),
    ProductCodeExecuted=false,FrameworkRecognitionIsNotCloudCertification=true,Orders=0,CloudActivated=false},new JsonSerializerOptions{WriteIndented=true}));
