using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;

internal static class RuntimeDependencyContract
{
    // Inspect compiled owned binaries, including helper libraries. This is a
    // conservative assembly surface, not a claim about every reachable path.
    internal static void Write(string output,string[] paths)
    {
        var reports=new List<object>();
        foreach(string path in paths)
        {
            byte[] bytes=File.ReadAllBytes(path);
            using var stream=new MemoryStream(bytes,false);using var pe=new PEReader(stream);
            var reader=pe.GetMetadataReader();var assembly=reader.GetAssemblyDefinition();
            string Type(EntityHandle handle)=>handle.Kind switch
            {
                HandleKind.TypeReference=>Reference((TypeReferenceHandle)handle),
                HandleKind.TypeDefinition=>Definition((TypeDefinitionHandle)handle),
                HandleKind.TypeSpecification=>"GENERIC_OR_COMPOUND_TYPE/"+System.Reflection.Metadata.Ecma335.MetadataTokens.GetToken(handle),
                _=>handle.Kind.ToString()
            };
            string Reference(TypeReferenceHandle h)
            {
                var t=reader.GetTypeReference(h);string ns=reader.GetString(t.Namespace),name=reader.GetString(t.Name);
                return t.ResolutionScope.Kind==HandleKind.TypeReference?Reference((TypeReferenceHandle)t.ResolutionScope)+"+"+name:
                    string.IsNullOrEmpty(ns)?name:ns+"."+name;
            }
            string Definition(TypeDefinitionHandle h)
            {
                var t=reader.GetTypeDefinition(h);string ns=reader.GetString(t.Namespace),name=reader.GetString(t.Name);
                return t.GetDeclaringType().IsNil?(string.IsNullOrEmpty(ns)?name:ns+"."+name):Definition(t.GetDeclaringType())+"+"+name;
            }
            var members=reader.MemberReferences.Select(h=>reader.GetMemberReference(h))
                .Where(m=>m.GetKind()==MemberReferenceKind.Method)
                .Select(m=>(Type:Type(m.Parent),Member:reader.GetString(m.Name))).Distinct().ToArray();
            static string? Category(string type,string member)
            {
                if(type.StartsWith("System.Net.",StringComparison.Ordinal)||
                    type.Contains("cAlgo.API",StringComparison.Ordinal)&&
                    (type.Contains("Http",StringComparison.Ordinal)||type.Contains("WebSocket",StringComparison.Ordinal)))return "TRANSPORT";
                if(type is "System.IO.File" or "System.IO.Directory" or "System.IO.FileStream" or "System.IO.StreamReader" or "System.IO.StreamWriter"||
                    type.StartsWith("System.IO.MemoryMappedFiles.",StringComparison.Ordinal))return "FILESYSTEM";
                if(type.StartsWith("System.Diagnostics.Process",StringComparison.Ordinal))return "PROCESS";
                if(type.StartsWith("System.Reflection.Assembly",StringComparison.Ordinal)&&member.StartsWith("Load",StringComparison.Ordinal)||
                    type=="System.Runtime.Loader.AssemblyLoadContext"&&member.StartsWith("Load",StringComparison.Ordinal))return "DYNAMIC_ASSEMBLY";
                if(type.Contains("LocalStorage",StringComparison.Ordinal)||member=="get_LocalStorage")return "LOCAL_STORAGE";
                if(type=="System.Environment"&&member.StartsWith("GetEnvironmentVariable",StringComparison.Ordinal))return "ENVIRONMENT_CONFIGURATION";
                return null;
            }
            var surfaces=members.Select(m=>new{m.Type,m.Member,Category=Category(m.Type,m.Member)})
                .Where(m=>m.Category is not null).OrderBy(m=>m.Category).ThenBy(m=>m.Type).ThenBy(m=>m.Member).ToArray();
            var imports=reader.MethodDefinitions.Select(h=>(Handle:h,Method:reader.GetMethodDefinition(h)))
                .Where(x=>(x.Method.Attributes&MethodAttributes.PinvokeImpl)!=0)
                .Select(x=>new{Type=Definition(x.Method.GetDeclaringType()),Member=reader.GetString(x.Method.Name)}).ToArray();
            reports.Add(new{File=Path.GetFileName(path),Sha256=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
                Name=reader.GetString(assembly.Name),AssemblyReferences=reader.AssemblyReferences.Select(h=>reader.GetAssemblyReference(h))
                    .Select(a=>new{Name=reader.GetString(a.Name),Version=a.Version.ToString()}).ToArray(),
                ReferencedMethodIdentities=members.Length,DependencySurfaces=surfaces,NativeImports=imports,
                NativeApiMethods=members.Where(m=>m.Type.StartsWith("cAlgo.API",StringComparison.Ordinal))
                    .OrderBy(m=>m.Type).ThenBy(m=>m.Member).Select(m=>new{m.Type,m.Member}).ToArray(),
                GenericParentMethodReferences=members.Count(m=>m.Type.StartsWith("GENERIC_OR_COMPOUND_TYPE/",StringComparison.Ordinal))});
        }
        File.WriteAllText(output,JsonSerializer.Serialize(new{Study="NATIVE_COMPILED_RUNTIME_DEPENDENCY_SURFACES_1",
            Assemblies=reports,OwnedLibrariesIncluded=true,ProductCodeExecuted=false,CallGraphCertified=false,
            ExternalFrameworkInternalsCertified=false,RuntimeIndependenceCertified=false,CloudCertified=false},
            new JsonSerializerOptions{WriteIndented=true}));
    }
}
