using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;

internal static class WorkerEntryContract
{
    static string TypeName(MetadataReader r,EntityHandle h)=>h.Kind switch {
        HandleKind.TypeReference=>r.GetString(r.GetTypeReference((TypeReferenceHandle)h).Namespace)+"."+r.GetString(r.GetTypeReference((TypeReferenceHandle)h).Name),
        HandleKind.TypeDefinition=>r.GetString(r.GetTypeDefinition((TypeDefinitionHandle)h).Namespace)+"."+r.GetString(r.GetTypeDefinition((TypeDefinitionHandle)h).Name),
        _=>h.Kind.ToString()};
    static string Entity(MetadataReader r,int token)
    {
        var h=MetadataTokens.EntityHandle(token);
        if(h.Kind==HandleKind.MemberReference){var m=r.GetMemberReference((MemberReferenceHandle)h);return TypeName(r,m.Parent)+"."+r.GetString(m.Name);}
        if(h.Kind==HandleKind.MethodDefinition){var m=r.GetMethodDefinition((MethodDefinitionHandle)h);return TypeName(r,m.GetDeclaringType())+"."+r.GetString(m.Name);}
        if(h.Kind==HandleKind.MethodSpecification)return Entity(r,MetadataTokens.GetToken(r.GetMethodSpecification((MethodSpecificationHandle)h).Method));
        return TypeName(r,h);
    }
    public static void Write(string output,string path)
    {
        var bytes=File.ReadAllBytes(path);using var stream=new MemoryStream(bytes,false);using var pe=new PEReader(stream);
        var r=pe.GetMetadataReader();var map=typeof(OpCodes).GetFields(BindingFlags.Public|BindingFlags.Static)
            .Where(f=>f.FieldType==typeof(OpCode)).Select(f=>(OpCode)f.GetValue(null)!).ToDictionary(o=>unchecked((ushort)o.Value));
        int token=pe.PEHeaders.CorHeader!.EntryPointTokenOrRelativeVirtualAddress;
        var entry=(MethodDefinitionHandle)MetadataTokens.EntityHandle(token);var method=r.GetMethodDefinition(entry);
        var il=pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!;
        using var binary=new BinaryReader(new MemoryStream(il,false));var instructions=new List<object>();
        while(binary.BaseStream.Position<binary.BaseStream.Length)
        {
            long offset=binary.BaseStream.Position;byte first=binary.ReadByte();
            ushort value=first==0xfe?(ushort)(0xfe00|binary.ReadByte()):first;
            if(!map.TryGetValue(value,out var op))throw new InvalidDataException("WORKER_ENTRY_UNKNOWN_OPCODE");
            object? operand=op.OperandType switch {
                OperandType.InlineNone=>null,
                OperandType.InlineString=>r.GetUserString(MetadataTokens.UserStringHandle(binary.ReadInt32()&0xffffff)),
                OperandType.InlineMethod or OperandType.InlineTok or OperandType.InlineType or OperandType.InlineField=>Entity(r,binary.ReadInt32()),
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI=>(int)binary.ReadSByte(),
                OperandType.ShortInlineVar=>(int)binary.ReadByte(),
                OperandType.InlineVar=>(int)binary.ReadUInt16(),
                OperandType.InlineI or OperandType.InlineBrTarget or OperandType.InlineSig=>binary.ReadInt32(),
                OperandType.InlineI8=>binary.ReadInt64(),
                OperandType.ShortInlineR=>binary.ReadSingle(),
                OperandType.InlineR=>binary.ReadDouble(),
                OperandType.InlineSwitch=>Enumerable.Range(0,binary.ReadInt32()).Select(_=>binary.ReadInt32()).ToArray(),
                _=>throw new InvalidDataException("WORKER_ENTRY_UNSUPPORTED_OPERAND")};
            instructions.Add(new{Offset=offset,Operation=op.Name,Operand=operand});
        }
        File.WriteAllText(output,JsonSerializer.Serialize(new{File=Path.GetFileName(path),
            Sha256=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),EntryPoint=Entity(r,token),
            EntrySignatureHex=Convert.ToHexString(r.GetBlobBytes(method.Signature)),Instructions=instructions,
            ProductCodeExecuted=false,AlgorithmLoaded=false,NativeWorkerRuntimeQualified=false},
            new JsonSerializerOptions{WriteIndented=true}));
    }
}
