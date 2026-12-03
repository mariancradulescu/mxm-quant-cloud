using System.Text.Json;
using Mxm.Core;

internal static class NativeCompleteStateLossChecks
{
    const long Day=86_400_000L;
    static readonly string[] Contexts={"FLAT","HELD","PENDING","MANAGEMENT","BEFORE_FILL","AFTER_FILL",
        "ADAPTIVE_HISTORY","DRAWDOWN","INCOMPLETE_MONEY"};
    static NativeReconstructibleOutcome[] Rows()=>Enumerable.Range(1,24).Select(i=>
        new NativeReconstructibleOutcome("OWNED_BOOK/S1",new string('a',64),new string('b',64),
            new("ep"+i,i%3==0?"Y":"X","F",1,i*Day,i*Day+10,i*Day+20,
                i%4==0?-2m:1m,2m,"AUTHENTIC_SOURCE_NATIVE_FINANCED_REPLAY"))).ToArray();
    internal static object Evidence()
    {
        var source=Rows();var results=new List<object>();
        for(int i=0;i<Contexts.Length;i++)
        {
            long at=(8L+i*2)*Day;
            var before=new NativeCausalMonetaryCalibration();
            foreach(var r in source.Where(x=>x.Outcome.AvailableAt<at))before.Observe(r.Outcome);
            var uninterrupted=before.Estimate("X","F",1,at);
            // Drop the actual model object. The reconstruction receives only
            // independently supplied source records, never its checkpoint/RAM.
            before=null!;
            var coverage=new NativeReconstructionCoverage("OWNED_BOOK/S1",Day,Day,at,true,new string('c',64));
            var rebuilt=NativeReconstructibleMonetaryCalibration.Rebuild(source.Reverse(),coverage,"X","F",1,at);
            results.Add(new{PlannedOperationalContext=Contexts[i],PortfolioContextSimulated=false,At=at,ExactMonetaryForecast=uninterrupted==rebuilt.Forecast,
                Result=rebuilt,Component="CAUSAL_MONETARY_CALIBRATION_ONLY",
                PositionAndRiskRecoveryCertified=false,PeakDrawdownRecoveryCertified=false});
        }
        return new{Study="COMPLETE_LOCAL_STATE_LOSS_COMPONENT_1",Synthetic=true,Results=results,LossScope="MONETARY_MODEL_OBJECT_ONLY",
            CompleteBrokerAdapterCertified=false,Orders=0,CloudActivated=false};
    }
    internal static void Run(Action<bool,string> check)
    {
        var evidence=JsonSerializer.SerializeToElement(Evidence());
        check(evidence.GetProperty("Results").EnumerateArray().All(r=>r.GetProperty("ExactMonetaryForecast").GetBoolean()),
            "after total local model loss the same monetary estimator rebuilds exact forecasts at multiple causal restart clocks");
        var rows=Rows();long at=20*Day;var coverage=new NativeReconstructionCoverage("OWNED_BOOK/S1",Day,Day,at,true,new string('c',64));
        var full=NativeReconstructibleMonetaryCalibration.Rebuild(rows,coverage,"X","F",1,at);
        var futurePoison=rows.Select(x=>x.Outcome.AvailableAt>=at?x with {Outcome=x.Outcome with {NetEur=999999m}}:x).ToArray();
        var poison=NativeReconstructibleMonetaryCalibration.Rebuild(futurePoison,coverage,"X","F",1,at);
        check(full.Forecast==poison.Forecast&&full.StateSha256==poison.StateSha256,
            "future outcomes remain unknown when historical time is treated as the algorithm present after restart");
        var duplicate=NativeReconstructibleMonetaryCalibration.Rebuild(rows.Concat(rows),coverage,"X","F",1,at);
        check(duplicate.Forecast==full.Forecast&&duplicate.StateSha256==full.StateSha256&&duplicate.ExactDuplicatesExcluded==full.Accepted,
            "reconstruction deduplicates exact episode copies without multiplying monetary training evidence");
        var conflict=rows.Append(rows[0] with {Outcome=rows[0].Outcome with {NetEur=10m}});
        check(NativeReconstructibleMonetaryCalibration.Rebuild(conflict,coverage,"X","F",1,at).Forecast is null,
            "conflicting historical economic identity prevents reconstruction rather than choosing a favourable copy");
        check(NativeReconstructibleMonetaryCalibration.Rebuild(rows,coverage with {Complete=false},"X","F",1,at).Forecast is null&&
            NativeReconstructibleMonetaryCalibration.Rebuild(rows.Select(x=>x with {ReservedRiskSourceSha256=""}),coverage,"X","F",1,at).Forecast is null,
            "missing official history coverage or original reserved-risk provenance never becomes reconstructed learning");
        var mixed=NativeReconstructibleMonetaryCalibration.Rebuild(rows.Concat(rows.Select(x=>x with {BookDomain="ALTERNATIVE/S2"})),coverage,"X","F",1,at);
        check(mixed.Forecast==full.Forecast&&mixed.Accepted==full.Accepted&&mixed.OtherDomainsExcluded==rows.Length,
            "cost scenarios and alternative capital books remain separate during total-state-loss reconstruction");
        check(!full.RequiresPreviousLocalState&&!full.ReconstructsOriginalPredictions&&!full.FullPortfolioRecoveryCertified,
            "reconstructible monetary statistics do not claim recovery of lost original forecasts financial peak or the complete product");
    }
}
