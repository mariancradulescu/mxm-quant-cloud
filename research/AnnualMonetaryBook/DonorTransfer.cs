using Mxm.Core;
internal static partial class Program
{
    // Reconstruct on the original annual H1, never transplant a 2026 fit to 2024.
    static Frozen[] TransferDonorForecasts(string work,Manifest m,Frozen[] source,
        Dictionary<(string Symbol,long At),long> maturity,Dictionary<(string Symbol,int H,long At),long>? extra,
        long from,string output,bool localOnly=false,bool jointDiagnostic=false)
    {
        NativeDonorCorrection.SelfTest();
        var series=Read<Input>(Path.Combine(work,m.H1)).Series;
        var panel=new NativePartialPricePanel(series);
        var atClock=new Dictionary<long,Dictionary<string,double>>();
        foreach(var s in series)
            foreach(var b in s.Bars)
            {
                if(b.Open<=0||b.Close<=0||b.CloseAt-b.OpenAt!=Hour)continue;
                if(!atClock.TryGetValue(b.CloseAt,out var row)){row=new(StringComparer.Ordinal);atClock.Add(b.CloseAt,row);}
                row.Add(s.Symbol,(double)((b.Close-b.Open)/b.Open));
            }
        var changes=new Dictionary<(string,int,long,string),Frozen>();
        var receipts=new List<object>();var jointReceipts=new List<object>();
        if(jointDiagnostic)NativeJointResidualRidge.SelfTest();
        foreach(var group in source.Where(x=>x.Target=="Endpoint"&&x.Adaptive is not null).GroupBy(x=>(x.Symbol,x.H)))
        {
            var engine=new NativeDonorCorrection();var localEngine=localOnly?new NativeDonorCorrection():null;
            var keys=series.Where(s=>s.Symbol!=group.Key.Symbol).SelectMany(s=>new[]{"H1:"+s.Symbol+":0","H1:"+s.Symbol+":1"}).ToArray();
            var ridgeLocal=jointDiagnostic?new NativeJointResidualRidge(Array.Empty<string>(),30,.05):null;
            var ridgeLocalFast=jointDiagnostic?new NativeJointResidualRidge(Array.Empty<string>(),7,.05):null;
            var ridgeSlow=jointDiagnostic?new NativeJointResidualRidge(keys,30,.05):null;
            var ridgeFast=jointDiagnostic?new NativeJointResidualRidge(keys,7,.05):null;
            foreach(var f in group.OrderBy(x=>x.At))
            {
                if(f.H is not (1 or 2)||f.At%Hour!=15000||f.Adaptive is not {} original||
                    original.LatestTrainingAt>=f.At||f.LatestFeedbackAt>=f.At||
                    panel.State(f.Symbol,f.At-15000,f.At) is not {} state)continue;
                var features=new List<NativeDonorCorrection.Feature>();
                foreach(long lag in new[]{0L,Hour})
                    if(atClock.TryGetValue(state.Origin-lag,out var row))
                        foreach(var (key,value) in row)
                            if(key!=f.Symbol)features.Add(new("H1:"+key+":"+(lag/Hour),key,value*(double)(state.Anchor/state.Scale)));
                long end=state.Origin+f.H*Hour;
                long known=0;bool bound=f.H==1?maturity.TryGetValue((f.Symbol,f.At),out known):
                    extra is not null&&extra.TryGetValue((f.Symbol,f.H,f.At),out known);
                decimal? actual=bound?panel.Label(state,f.H,end).Endpoint:null;
                var p=engine.Observe(f.At,Math.Max(end,known),(double)state.Features[0]!.Value,(double)original.Mean,
                    features.ToArray(),actual is decimal y?(double)y:null);
                var local=localEngine?.Observe(f.At,Math.Max(end,known),(double)state.Features[0]!.Value,(double)original.Mean,
                    Array.Empty<NativeDonorCorrection.Feature>(),actual is decimal ly?(double)ly:null);
                // No future label availability test participates in apply.
                bool apply=p.Ready&&p.Selected.Length>0&&p.PositiveProbability.HasValue&&p.LatestMaturity<f.At;
                if(localOnly&&local?.PositiveProbability is null)apply=false;
                var selectedPrediction=localOnly?local!:p;
                if(apply)
                    changes.Add((f.Symbol,f.H,f.At,f.Target),f with{Adaptive=original with{Mean=(decimal)selectedPrediction.Adaptive,
                        PositiveProbability=(decimal)selectedPrediction.PositiveProbability!.Value,LatestTrainingAt=Math.Max(original.LatestTrainingAt,selectedPrediction.LatestMaturity)},
                        SelectionSource=localOnly?"CAUSAL_LOCAL_RESIDUAL_MATCHED_DONOR_MASK":"CAUSAL_DONOR_RESIDUAL_TRANSFER_V2"});
                if(jointDiagnostic)
                {
                    var jointActual=actual is decimal label?(double?)label:null;
                    var featureArray=features.ToArray();
                    var r0=ridgeLocal!.Observe(f.At,Math.Max(end,known),(double)state.Features[0]!.Value,(double)original.Mean,Array.Empty<NativeDonorCorrection.Feature>(),jointActual);
                    var r3=ridgeLocalFast!.Observe(f.At,Math.Max(end,known),(double)state.Features[0]!.Value,(double)original.Mean,Array.Empty<NativeDonorCorrection.Feature>(),jointActual);
                    var r1=ridgeSlow!.Observe(f.At,Math.Max(end,known),(double)state.Features[0]!.Value,(double)original.Mean,featureArray,jointActual);
                    var r2=ridgeFast!.Observe(f.At,Math.Max(end,known),(double)state.Features[0]!.Value,(double)original.Mean,featureArray,jointActual);
                    if(f.At>=from&&f.At<m.Until)
                        jointReceipts.Add(new{f.Symbol,f.H,f.At,Original=(double)original.Mean,IndividualDonor=p.Adaptive,IndividualApplied=apply,
                            Local=r0,Local7=r3,Joint30=r1,Joint7=r2,Actual=jointActual,ActualAvailableAt=bound?(long?)Math.Max(end,known):null});
                }
                if(f.At>=from&&f.At<m.Until)
                    receipts.Add(new{f.Symbol,f.H,f.At,FrozenMean=original.Mean,LocalResidualMean=p.Local,
                        AdaptiveMean=p.Adaptive,Applied=apply,p.LatestMaturity,p.MatureRows,p.Selected,ActualEndpoint=actual,
                        ActualAvailableAt=bound?(long?)Math.Max(end,known):null,OriginalTrainingAt=original.LatestTrainingAt});
            }
        }
        Write(Path.Combine(output,localOnly?"local-transfer-receipts.json":"donor-transfer-receipts.json"),receipts);
        if(jointDiagnostic)Write(Path.Combine(output,"joint-ridge-transfer-receipts.json"),jointReceipts);
        return source.Select(f=>changes.GetValueOrDefault((f.Symbol,f.H,f.At,f.Target),f)).ToArray();
    }
}
