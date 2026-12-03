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
        return new{Study="ORIGINAL_MEMORY_LOSSLESS_SCALE_1",Synthetic=true,Results=results,Calibration=CalibrationBenchmark(),
            CloudPersistentStorageCertified=false,Orders=0,CloudActivated=false};
    }
    static object[] CalibrationBenchmark()
    {
        const long day=86_400_000L;var output=new List<object>();
        foreach(int count in new[]{1000,10000,100000})
        {
            var learner=new NativeOriginalForecastFeedback();var watch=Stopwatch.StartNew();
            for(int i=0;i<count;i++)
            {
                long at=(1L+i/1000)*day+i%1000+1;
                string symbol="X"+(i%32),family="F"+(i%3),episode="ep"+i;
                var raw=new NativeEurPayoff(10,5,2m,1m,1.8m,.8m,.6m,-1m,3m);
                var receipt=new NativeOriginalDecisionMemory().Append(new("SCALE/S0",episode,episode,at,symbol,family,1,
                    "FILL","FILLED",1m,1m,.1m,0m,null,new string('a',64),at-1,NativeOriginalPrediction.From(raw),null));
                learner.Observe(receipt,new("SCALE/S0",episode,symbol,family,1,at,at+1,at+2,1m,1m,3m,2m,true,"SYNTHETIC"));
            }
            double ingest=watch.Elapsed.TotalMilliseconds;
            var query=new NativeEurPayoff(10,5,2m,1m,1.8m,.8m,.6m,-1m,3m);
            object Measure(string basis)
            {
                watch.Restart();decimal checksum=0m;
                for(int n=0;n<64;n++)checksum+=learner.Adjust(query,"SCALE/S0","X"+(n%32),"F"+(n%3),1,"FILL",
                    (2L+count/1000)*day,1m,.1m,null,new(LookbackDays:0,MinimumDays:1,PriorDays:0m,ErrorBasis:basis)).NetMeanEur;
                return new {Basis=basis,Queries=64,ElapsedMs=watch.Elapsed.TotalMilliseconds,Checksum=checksum};
            }
            var legacy=Measure("EFFECTIVE_RESIDUAL_V1");var rawBasis=Measure("RAW_BASELINE_V2");
            output.Add(new{MatureStageLabels=count,IngestMs=ingest,Cohorts=96,LegacyScan=legacy,IndexedRawBasis=rawBasis,
                FixedSyntheticBiasR=1m,FullHistoryQueryable=true});
        }
        return output.ToArray();
    }
}
