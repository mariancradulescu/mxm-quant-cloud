using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Mxm.Core;

public sealed partial class NativeFundedLedger
{
    // One ordinary JSON document, with a structured, streamed payload instead
    // of an escaped single token. The header binds the exact UTF-8 bytes.
    // Temporary streams are research I/O, not product runtime dependencies.
    const string StreamHeaderPrefix="{\"Format\":\"MXM_NATIVE_LEDGER_STREAM_V1\",";
    const string PayloadSuffix=",\"Payload\":";
    static readonly byte[] StreamTail=Encoding.ASCII.GetBytes("\n}");
    internal long CheckpointClock=>state.Clock;
    internal string[] CheckpointPendingIds()=>state.Pending.Keys.ToArray();

    public void WriteCheckpoint(System.IO.Stream destination)
    {
        if(!destination.CanWrite||!destination.CanSeek||!destination.CanRead||destination.Position!=0)
            throw new ArgumentException("NATIVE_LEDGER_STREAM_DESTINATION");
        destination.SetLength(0);
        string header=StreamHeaderPrefix+"\"MaximumStalenessMs\":"+maximumStalenessMs.ToString(System.Globalization.CultureInfo.InvariantCulture)+
            ",\"Sha256\":\""+new string('0',64)+"\""+PayloadSuffix+"\n";
        destination.Write(Encoding.ASCII.GetBytes(header));
        long start=destination.Position;
        JsonSerializer.Serialize(destination,state);
        long end=destination.Position;
        destination.Write(StreamTail);
        destination.Flush();
        string hash=HashRange(destination,start,end-start);
        destination.Position=header.IndexOf(new string('0',64),StringComparison.Ordinal);
        destination.Write(Encoding.ASCII.GetBytes(hash));
        destination.Position=end+StreamTail.Length;
        destination.Flush();
    }
    static string HashRange(System.IO.Stream stream,long start,long length)
    {
        stream.Position=start;
        using var bounded=new PayloadStream(stream,length);
        return Convert.ToHexString(SHA256.HashData(bounded)).ToLowerInvariant();
    }
    public static NativeFundedLedger RestoreCheckpoint(System.IO.Stream source)
    {
        if(!source.CanRead||!source.CanSeek||source.Position!=0)
            throw new ArgumentException("NATIVE_LEDGER_STREAM_SOURCE");
        var marker=Encoding.ASCII.GetBytes(StreamHeaderPrefix);
        byte[] probe=new byte[marker.Length];
        int n=0;
        while(n<probe.Length){int read=source.Read(probe,n,probe.Length-n);if(read==0)break;n+=read;}
        source.Position=0;
        if(n!=probe.Length||!probe.AsSpan().SequenceEqual(marker))
        {
            using var text=new System.IO.StreamReader(source,Encoding.UTF8,true,65536,leaveOpen:true);
            return Restore(text.ReadToEnd());
        }
        var header=new StringBuilder();
        for(int i=0;i<512;i++)
        {
            int b=source.ReadByte();
            if(b==10)break;
            if(b<0||b>127||i==511)throw new ArgumentException("NATIVE_LEDGER_STREAM_HEADER");
            header.Append((char)b);
        }
        string line=header.ToString();
        if(!line.StartsWith(StreamHeaderPrefix,StringComparison.Ordinal)||!line.EndsWith(PayloadSuffix,StringComparison.Ordinal))
            throw new ArgumentException("NATIVE_LEDGER_STREAM_HEADER");
        using var doc=JsonDocument.Parse(line[..^PayloadSuffix.Length]+"}");
        var root=doc.RootElement;
        long staleness=root.GetProperty("MaximumStalenessMs").GetInt64();
        string expected=root.GetProperty("Sha256").GetString()??"";
        if(expected.Length!=64||!expected.All(Uri.IsHexDigit))throw new ArgumentException("NATIVE_LEDGER_CHECKPOINT_HASH");
        long start=source.Position,length=source.Length-start-StreamTail.Length;
        if(length<=0)throw new ArgumentException("NATIVE_LEDGER_STREAM_LENGTH");
        source.Position=source.Length-StreamTail.Length;
        foreach(byte b in StreamTail)if(source.ReadByte()!=b)throw new ArgumentException("NATIVE_LEDGER_STREAM_TAIL");
        if(HashRange(source,start,length)!=expected)throw new ArgumentException("NATIVE_LEDGER_CHECKPOINT_HASH");
        source.Position=start;
        using var payload=new PayloadStream(source,length);
        var restored=JsonSerializer.Deserialize<LedgerState>(payload,Options)
            ??throw new ArgumentException("NATIVE_LEDGER_CHECKPOINT_STATE");
        if(payload.Remaining!=0)throw new ArgumentException("NATIVE_LEDGER_STREAM_LENGTH");
        return RestoreState(restored,staleness);
    }
    // Bounded view does not dispose the source or allocate by file size.
    sealed class PayloadStream:System.IO.Stream
    {
        readonly System.IO.Stream source;
        public long Remaining{get;private set;}
        internal PayloadStream(System.IO.Stream source,long length){this.source=source;Remaining=length;}
        public override int Read(byte[] buffer,int offset,int count)=>Read(buffer.AsSpan(offset,count));
        public override int Read(Span<byte> buffer)
        {
            if(Remaining==0||buffer.Length==0)return 0;
            int n=source.Read(buffer[..(int)Math.Min(Remaining,buffer.Length)]);
            if(n==0)throw new System.IO.EndOfStreamException("NATIVE_LEDGER_STREAM_TRUNCATED");
            Remaining-=n;return n;
        }
        public override bool CanRead=>true;
        public override bool CanSeek=>false;
        public override bool CanWrite=>false;
        public override long Length=>throw new NotSupportedException();
        public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override void Flush(){}
        public override long Seek(long offset,System.IO.SeekOrigin origin)=>throw new NotSupportedException();
        public override void SetLength(long value)=>throw new NotSupportedException();
        public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
    }
}
