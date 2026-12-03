using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Mxm.Core;

internal static class NativeStreamingCheckpointChecks
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(var policy in new[]{NativeUnifiedPortfolioEngine.EurGeneralSelect,NativeUnifiedPortfolioEngine.EurGeneralCash})
        {
            var book=new NativeUnifiedPortfolioEngine(policy,fundingScenarioId:new string('a',64));
            book.EnableCompactCommonBookTrace();
            for(int i=1;i<=515;i++)book.Advance(new(1762128000000L+i*300000L,Array.Empty<Ucp1MarketFrame>()));
            string original=book.HistoricalEurCheckpoint();
            using var legacy=new MemoryStream();book.WriteHistoricalEurCheckpoint(legacy);
            check(System.Text.Encoding.UTF8.GetString(legacy.ToArray())==original,"unrelated historical commands retain the exact V1 disk schema and bytes");
            using var bytes=new MemoryStream();book.WriteHistoricalEurCheckpoint(bytes,structured:true);bytes.Position=0;
            var restored=NativeUnifiedPortfolioEngine.RestoreHistoricalEurCheckpoint(bytes);
            check(restored.HistoricalEurCheckpoint()==original,"V1 and streamed V2 restore identical financial accounting traces and causal histories");
            var next=new Ucp1Frame(1762128000000L+516*300000L,Array.Empty<Ucp1MarketFrame>());
            check(book.Advance(next)==restored.Advance(next)&&book.HistoricalEurCheckpoint()==restored.HistoricalEurCheckpoint(),
                "V2 continuation keeps one capital book and identical subsequent event chain");
        }
        var memory=new NativeOriginalDecisionMemory();memory.EnableCompaction();
        for(int i=0;i<1031;i++)memory.Append(new("STREAM/S0","op"+i,null,i+1L,"X","F",1,"ADMISSION","WAIT_COMMON_CAPITAL",
            1m,1m,.01m,0m,2m,new string('a',64),i,null,null));
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream))NativeHistoricalCheckpointJson.WriteProperties(writer,memory.CaptureArchive()!);
        check(stream.ToArray().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(memory.CaptureArchive())),
            "incremental compressed archive serialization preserves every gzip byte receipt and Unicode payload");
        stream.Position=0;var state=JsonSerializer.Deserialize<NativeOriginalDecisionMemory.Archive>(stream)!;
        var copy=NativeOriginalDecisionMemory.RestoreArchive(state,1031,"STREAM/S0",Array.Empty<string>());
        check(copy.CompressedArchive()==memory.CompressedArchive(),"structured archive validates all original receipt hashes and retains the complete chain");
        bool rejected=false;
        try{NativeOriginalDecisionMemory.RestoreArchive(state,1030,"STREAM/S0",Array.Empty<string>());}catch(ArgumentException){rejected=true;}
        check(rejected,"streamed archive never advances the reconstruction clock past authentic availability");
    }
    sealed class CountStream:Stream
    {
        internal long Bytes,MaximumWrite;
        public override void Write(byte[] buffer,int offset,int count){Bytes+=count;MaximumWrite=Math.Max(MaximumWrite,count);}
        public override void Flush(){}public override bool CanRead=>false;public override bool CanSeek=>false;public override bool CanWrite=>true;
        public override long Length=>Bytes;public override long Position{get=>Bytes;set=>throw new NotSupportedException();}
        public override int Read(byte[] b,int o,int c)=>throw new NotSupportedException();
        public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();public override void SetLength(long v)=>throw new NotSupportedException();
    }
    internal static object Benchmark()
    {
        // IO amplification fixture only: shared incompressible byte chunks.
        // This is explicitly not a valid trading or original-receipt archive.
        var chunk=new byte[64*1024];RandomNumberGenerator.Fill(chunk);
        var rows=new List<object>();
        foreach(int megabytes in new[]{16,64,192})
        {
            var archive=new NativeOriginalDecisionMemory.Archive("ORIGINAL_MEMORY_ARCHIVE_V2",
                new(megabytes*16*256,Enumerable.Repeat(chunk,megabytes*16).ToArray(),Array.Empty<NativeOriginalDecisionReceipt>()),0,"");
            GC.Collect();long start=GC.GetAllocatedBytesForCurrentThread();var watch=Stopwatch.StartNew();
            using var output=new CountStream();
            using(var writer=new Utf8JsonWriter(output))NativeHistoricalCheckpointJson.WriteProperties(writer,archive);
            rows.Add(new{LogicalCompressedBytes=(long)megabytes*1024*1024,output.Bytes,output.MaximumWrite,
                ThreadAllocatedBytes=GC.GetAllocatedBytesForCurrentThread()-start,Milliseconds=watch.Elapsed.TotalMilliseconds});
        }
        return new{Study="CHECKPOINT_STREAMING_IO_SCALE_1",Synthetic=true,ValidPortfolioArchive=false,Rows=rows,
            FullPortfolioRecoveryCertified=false,SingleCloudCbotMemoryMeasured=false,Orders=0,CloudActivated=false};
    }
}
