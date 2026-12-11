using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;

internal static class WorkerChannelContract
{
    // Read the next official endpoint boundary without starting it or inventing
    // an IPC session. Never export vendor bodies, literals, credentials or code.
    public static void Write(string output,string path)
    {
        byte[] bytes=File.ReadAllBytes(path);
        using var stream=new MemoryStream(bytes,false);using var pe=new PEReader(stream);
        var r=pe.GetMetadataReader();
        string Type(EntityHandle h)=>h.Kind switch {
            HandleKind.TypeDefinition=>Definition((TypeDefinitionHandle)h),
            HandleKind.TypeReference=>Reference((TypeReferenceHandle)h),
            _=>h.Kind.ToString()};
        string Definition(TypeDefinitionHandle h)
        {
            var t=r.GetTypeDefinition(h);var parent=t.GetDeclaringType();
            return !parent.IsNil?Definition(parent)+"+"+r.GetString(t.Name):
                r.GetString(t.Namespace)+"."+r.GetString(t.Name);
        }
        string Reference(TypeReferenceHandle h)
        {
            var t=r.GetTypeReference(h);
            return t.ResolutionScope.Kind==HandleKind.TypeReference?
                Reference((TypeReferenceHandle)t.ResolutionScope)+"+"+r.GetString(t.Name):
                r.GetString(t.Namespace)+"."+r.GetString(t.Name);
        }
        EntityHandle Underlying(EntityHandle h)=>h.Kind==HandleKind.MethodSpecification?
            Underlying(r.GetMethodSpecification((MethodSpecificationHandle)h).Method):h;
        string Entity(EntityHandle raw)
        {
            var h=Underlying(raw);
            if(h.Kind==HandleKind.MethodDefinition){var m=r.GetMethodDefinition((MethodDefinitionHandle)h);return Definition(m.GetDeclaringType())+"."+r.GetString(m.Name);}
            if(h.Kind==HandleKind.MemberReference){var m=r.GetMemberReference((MemberReferenceHandle)h);return Type(m.Parent)+"."+r.GetString(m.Name);}
            if(h.Kind==HandleKind.FieldDefinition){var f=r.GetFieldDefinition((FieldDefinitionHandle)h);return r.GetString(f.Name);}
            return Type(h);
        }
        var opcodes=typeof(OpCodes).GetFields(BindingFlags.Public|BindingFlags.Static).Where(f=>f.FieldType==typeof(OpCode))
            .Select(f=>(OpCode)f.GetValue(null)!).ToDictionary(o=>unchecked((ushort)o.Value));
        var roots=r.TypeDefinitions.Where(h=>Definition(h)=="cTrader.Automate.Host.NetCore.Endpoint")
            .SelectMany(h=>r.GetTypeDefinition(h).GetMethods()).Where(h=>r.GetString(r.GetMethodDefinition(h).Name)=="Run").ToArray();
        if(roots.Length==0)throw new InvalidDataException("OFFICIAL_WORKER_ENDPOINT_NOT_FOUND");
        var queue=new Queue<MethodDefinitionHandle>(roots);var seen=new HashSet<MethodDefinitionHandle>();
        var methods=new List<object>();var external=new SortedSet<string>(StringComparer.Ordinal);bool bounded=false;
        while(queue.Count>0)
        {
            var handle=queue.Dequeue();if(!seen.Add(handle))continue;
            if(seen.Count>128){bounded=true;break;}
            var method=r.GetMethodDefinition(handle);
            if(method.RelativeVirtualAddress==0)continue;
            byte[] il=pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!;
            var calls=new List<string>();var operands=new List<string>();int literals=0,indirect=0;
            using var br=new BinaryReader(new MemoryStream(il,false));
            while(br.BaseStream.Position<br.BaseStream.Length)
            {
                byte first=br.ReadByte();ushort code=first==0xfe?(ushort)(0xfe00|br.ReadByte()):first;
                if(!opcodes.TryGetValue(code,out var op))throw new InvalidDataException("WORKER_CHANNEL_OPCODE");
                if(op.OperandType is OperandType.InlineMethod or OperandType.InlineTok or OperandType.InlineType or OperandType.InlineField)
                {
                    var h=Underlying(MetadataTokens.EntityHandle(br.ReadInt32()));string identity=Entity(h);operands.Add(identity);
                    if(op.OperandType==OperandType.InlineMethod)
                    {
                        calls.Add(identity);
                        if(h.Kind==HandleKind.MethodDefinition)queue.Enqueue((MethodDefinitionHandle)h);
                        else external.Add(identity);
                    }
                    continue;
                }
                switch(op.OperandType)
                {
                    case OperandType.InlineNone:break;
                    case OperandType.InlineString:br.ReadInt32();literals++;break;
                    case OperandType.ShortInlineBrTarget:case OperandType.ShortInlineI:case OperandType.ShortInlineVar:br.ReadByte();break;
                    case OperandType.InlineVar:br.ReadUInt16();break;
                    case OperandType.InlineI:case OperandType.InlineBrTarget:case OperandType.ShortInlineR:br.ReadInt32();break;
                    case OperandType.InlineSig:br.ReadInt32();indirect++;break;
                    case OperandType.InlineI8:case OperandType.InlineR:br.ReadInt64();break;
                    case OperandType.InlineSwitch:int n=br.ReadInt32();for(int i=0;i<n;i++)br.ReadInt32();break;
                    default:throw new InvalidDataException("WORKER_CHANNEL_OPERAND");
                }
            }
            methods.Add(new{Method=Entity(handle),SignatureHex=Convert.ToHexString(r.GetBlobBytes(method.Signature)),
                Parameters=method.GetParameters().Select(h=>r.GetParameter(h)).Select(p=>new{Name=r.GetString(p.Name),Sequence=p.SequenceNumber}).ToArray(),
                BodySha256=Convert.ToHexString(SHA256.HashData(il)).ToLowerInvariant(),Calls=calls.Distinct().OrderBy(x=>x).ToArray(),
                ReferencedOperands=operands.Distinct().OrderBy(x=>x).ToArray(),LiteralCount=literals,LiteralsExported=false,IndirectCalls=indirect});
        }
        string[] transport=external.Where(x=>x.Contains("Pipe",StringComparison.OrdinalIgnoreCase)||x.Contains("Socket",StringComparison.OrdinalIgnoreCase)||
            x.Contains("Channel",StringComparison.OrdinalIgnoreCase)||x.Contains("StandardInput",StringComparison.OrdinalIgnoreCase)||
            x.Contains("StandardOutput",StringComparison.OrdinalIgnoreCase)||x.Contains("MemoryMapped",StringComparison.OrdinalIgnoreCase)).ToArray();
        File.WriteAllText(output,JsonSerializer.Serialize(new{Study="OFFICIAL_WORKER_PARENT_CHANNEL_CONTRACT_1",
            Assembly=Path.GetFileName(path),Sha256=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
            RootMethods=roots.Select(h=>Entity(h)).ToArray(),Methods=methods,ExternalMethodIdentities=external,TransportEvidenceCalls=transport,
            TraversalBudgetReached=bounded,CallGraphCertified=false,ExternalImplementationsInspected=false,
            VendorBodiesExported=false,VendorFilesPatched=false,ProductCodeExecuted=false,AlgorithmLoaded=false,
            ParentChannelSessionFabricated=false,ActualAlgorithmWorkerExecuted=false,OnStartExecuted=false,
            CredentialIsolationCertified=false,RealCredentialsUsed=false,AuthenticationRepeated=false,Orders=0,CloudActivated=false},
            new JsonSerializerOptions{WriteIndented=true}));
    }
}
