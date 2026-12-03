using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;

// Diagnostic only. Read actual PE metadata without executing product code.
// No vendor writer, patch, authentication or cBot instance is used here.
static object Inspect(string path)
{
    using var stream=File.OpenRead(path);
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
    if(target is null)throw new InvalidDataException("ACTUAL_ASSEMBLY_FRAMEWORK_MISSING");
    return new {File=Path.GetFileName(path),Sha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant(),
        Name=reader.GetString(assembly.Name),Version=assembly.Version.ToString(),TargetFramework=target,
        References=reader.AssemblyReferences.Select(h=>reader.GetAssemblyReference(h)).Select(a=>new{Name=reader.GetString(a.Name),Version=a.Version.ToString()}).ToArray()};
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
