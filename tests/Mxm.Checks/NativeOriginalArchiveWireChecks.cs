using System.Text.Json;
using Mxm.Core;

internal static class NativeOriginalArchiveWireChecks
{
    static Ucp1Checkpoint Empty()
        =>JsonSerializer.Deserialize<Ucp1Checkpoint>(new NativeUnifiedPortfolioEngine("JOINT").Checkpoint())!;
    internal static void Run(Action<bool,string> check)
    {
        var state=Empty();string raw=new string('x',NativeHistoricalCheckpointJson.ChunkCharacters-1)+"\U0001F4C8"+"TAIL";
        string json=JsonSerializer.Serialize(state with {OriginalDecisionArchive=raw});
        using var doc=JsonDocument.Parse(json);
        check(doc.RootElement.GetProperty("OriginalDecisionArchive").ValueKind==JsonValueKind.Array&&
            JsonSerializer.Deserialize<Ucp1Checkpoint>(json)!.OriginalDecisionArchive==raw,
            "the actual Core checkpoint property fragments original archives and rejoins exact Unicode without the historical wrapper");
        check(JsonSerializer.Deserialize<Ucp1Checkpoint>(JsonSerializer.Serialize(state with {OriginalDecisionArchive="LEGACY"}))!
            .OriginalDecisionArchive=="LEGACY","legacy scalar original-memory checkpoint text remains readable");
    }
    internal static object LargeRegression()
    {
        // These are the observed scalar lengths, intentionally opaque synthetic
        // wire data rather than purported native decision archives.
        var records=new System.Collections.Generic.List<object>();
        foreach(int length in new[]{168_804_564,172_308_826})
        {
            var watch=System.Diagnostics.Stopwatch.StartNew();string raw=new('x',length);
            string json=JsonSerializer.Serialize(Empty() with {OriginalDecisionArchive=raw});
            double write=watch.Elapsed.TotalMilliseconds;watch.Restart();
            string restored=JsonSerializer.Deserialize<Ucp1Checkpoint>(json)!.OriginalDecisionArchive!;
            double read=watch.Elapsed.TotalMilliseconds;
            if(restored.Length!=length||restored!=raw)throw new InvalidOperationException("LARGE_ORIGINAL_ARCHIVE_WIRE_REGRESSION");
            using var process=System.Diagnostics.Process.GetCurrentProcess();process.Refresh();
            records.Add(new{Characters=length,TotalSerializedCharacters=json.Length,SerializeMs=write,RestoreMs=read,
                PeakWorkingSetBytes=process.PeakWorkingSet64,ExactRoundTrip=true});
        }
        return new{Study="ORIGINAL_ARCHIVE_OBSERVED_LENGTH_REGRESSION",SyntheticOpaqueWireData=true,
            Results=records,Orders=0,CloudActivated=false};
    }
}
