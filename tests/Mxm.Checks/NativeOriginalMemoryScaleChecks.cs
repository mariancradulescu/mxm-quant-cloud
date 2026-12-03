using System.Diagnostics;
using System.Text.Json;
using Mxm.Core;

internal static class NativeOriginalMemoryScaleChecks
{
    static NativeOriginalDecision Row(int i)=>new("SYNTHETIC_SCALE/S0","op/"+i,null,i+1L,"X","F",1,
        "ADMISSION","WAIT_COMMON_CAPITAL",1m,1m,.1m,0m,2m,new string('a',64),i,
        NativeOriginalPrediction.From(new NativeEurPayoff(10,5,2m,1m,1.9m,.9m,.6m,-1m,3m)),null);
    internal static void Run(Action<bool,string> check)
    {
        var plain=new NativeOriginalDecisionMemory();var compact=new NativeOriginalDecisionMemory();compact.EnableCompaction();
        for(int i=0;i<600;i++){plain.Append(Row(i));compact.Append(Row(i));}
        check(JsonSerializer.Serialize(plain.Snapshot())==JsonSerializer.Serialize(compact.Snapshot()),
            "compressed original memory conserves every receipt payload hash and sequence across chunk boundaries");
        var json=compact.CompressedArchive()!;
        var restored=NativeOriginalDecisionMemory.RestoreArchive(json,600,"SYNTHETIC_SCALE/S0",Array.Empty<string>());
        check(JsonSerializer.Serialize(restored.Snapshot())==JsonSerializer.Serialize(plain.Snapshot())&&
            restored.CompressedArchive()==json,"compressed archive restarts exactly without truncating information");
        restored.Append(Row(600));compact.Append(Row(600));
        check(restored.CompressedArchive()==compact.CompressedArchive(),"compressed original memory appends the identical chain after restart");
        var legacy=NativeOriginalDecisionMemory.Restore(plain.Snapshot(),600);legacy.EnableCompaction();
        check(JsonSerializer.Serialize(legacy.Snapshot())==JsonSerializer.Serialize(plain.Snapshot()),
            "legacy full-array original checkpoints remain readable and can migrate losslessly");
        bool rejected=false;
        try{NativeOriginalDecisionMemory.RestoreArchive(json,599,"SYNTHETIC_SCALE/S0",Array.Empty<string>());}catch(ArgumentException){rejected=true;}
        check(rejected,"compressed archive cannot import future decisions");
        var held=new NativeOriginalDecisionMemory();held.EnableCompaction();
        for(int i=0;i<600;i++)held.Append(Row(i) with {EpisodeId="held",Stage="MANAGEMENT",Decision="HOLD",Prediction=null});
        var footprint=JsonSerializer.SerializeToElement(held.Footprint());
        check(footprint.GetProperty("ActiveReceipts").GetInt32()==0&&held.Snapshot().Length==600,
            "long HOLD paths stay in full research archive without retaining every management JSON in the operational episode index");
    }
    internal static object Benchmark()
    {
        var results=new List<object>();
        foreach(int count in new[]{1000,10000,100000})
        {
            GC.Collect();long start=GC.GetTotalMemory(true);var watch=Stopwatch.StartNew();
            var memory=new NativeOriginalDecisionMemory();memory.EnableCompaction();
            for(int i=0;i<count;i++)memory.Append(Row(i));
            double append=watch.Elapsed.TotalMilliseconds;watch.Restart();
            string archive=memory.CompressedArchive()!;double serialization=watch.Elapsed.TotalMilliseconds;watch.Restart();
            var copy=NativeOriginalDecisionMemory.RestoreArchive(archive,count,"SYNTHETIC_SCALE/S0",Array.Empty<string>());
            double restore=watch.Elapsed.TotalMilliseconds;
            results.Add(new{Rows=count,AppendMs=append,SerializeMs=serialization,RestoreAndFullIntegrityMs=restore,
                ArchiveUtf8Bytes=System.Text.Encoding.UTF8.GetByteCount(archive),
                ManagedBytes=GC.GetTotalMemory(true)-start,Footprint=copy.Footprint(),CompleteResearchArchive=true});
        }
        return new{Study="ORIGINAL_MEMORY_LOSSLESS_SCALE_1",Synthetic=true,Results=results,
            CloudPersistentStorageCertified=false,Orders=0,CloudActivated=false};
    }
}
