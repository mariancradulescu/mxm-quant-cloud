using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    sealed record VCFActual(long Available,decimal Gross,decimal Net);
    sealed record VCFCalibrationResult(Dictionary<string,decimal> SelectedAdjustments,object Receipt);
    static VCFCalibrationResult VCFCalibrateSymbol(string archive,string source,string symbol,VCFScore[] scores,bool regime=false)
    {
        if(scores.Length==0)return new(new(StringComparer.Ordinal),new{Symbol=symbol,Scored=0});
        var ids=scores.ToDictionary(x=>x.Identity,StringComparer.Ordinal);
        var actuals=new Dictionary<string,VCFActual>(StringComparer.Ordinal);
        using var z=ZipFile.OpenRead(archive);
        byte[] Read(string name,string? expected=null)
        {
            var e=z.GetEntry(name)??throw new InvalidDataException("CALIBRATION_ZIP_MEMBER");
            using var s=e.Open();using var b=new MemoryStream();s.CopyTo(b);byte[] bytes=b.ToArray();
            if(expected is not null&&Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()!=expected)
                throw new InvalidDataException("CALIBRATION_MEMBER_SHA");
            return bytes;
        }
        var manifest=System.Text.Encoding.UTF8.GetString(Read("SHA256SUMS")).Split('\n',StringSplitOptions.RemoveEmptyEntries)
            .Select(l=>l.TrimEnd('\r')).ToDictionary(l=>l[64..].TrimStart(' ','*').Replace("./",""),l=>l[..64],StringComparer.Ordinal);
        string dir=source+"/symbols/"+NativeActionTargets.Hash(symbol)+"/";
        using var index=JsonDocument.Parse(Read(dir+"domain-index.json",manifest[dir+"domain-index.json"]));
        long domain=0,unscored=0,unsupported=0;
        foreach(var part in index.RootElement.EnumerateArray())
        {
            string name=part.GetProperty("File").GetString()!;
            if(Path.GetFileName(name)!=name||manifest[dir+name]!=part.GetProperty("Sha256").GetString())
                throw new InvalidDataException("CALIBRATION_DOMAIN_INDEX");
            using var rows=JsonDocument.Parse(Read(dir+name,manifest[dir+name]));
            if(rows.RootElement.GetArrayLength()!=part.GetProperty("Rows").GetInt32())throw new InvalidDataException("CALIBRATION_ROSTER");
            foreach(var row in rows.RootElement.EnumerateArray())
            {
                domain++;
                var a=row.GetProperty("Action");
                string id=a.GetProperty("Identity").GetString()!;
                if(!ids.TryGetValue(id,out var s)){unscored++;continue;}
                if(a.GetProperty("Symbol").GetString()!=symbol||a.GetProperty("Origin").GetInt64()!=s.Origin||
                    a.GetProperty("DecisionAt").GetInt64()!=s.estimate.At||a.GetProperty("Side").GetInt32()!=s.Side||
                    a.GetProperty("Units").GetDecimal()!=s.Units||a.GetProperty("Stop").GetDecimal()!=s.Stop||
                    a.GetProperty("Target").GetDecimal()!=s.Target||a.GetProperty("CostScenario").GetInt32()!=s.CostScenario||
                    a.GetProperty("ComparableTargetKey").GetString()!=s.ComparableTargetKey)
                    throw new InvalidDataException("CALIBRATION_ACTION_BINDING");
                if(!row.GetProperty("MonetaryObservationSupported").GetBoolean()){unsupported++;continue;}
                var y=row.GetProperty("Outcome");VCFActual value;
                if(y.ValueKind==JsonValueKind.Null)
                {
                    // A supported refusal is zero execution money, unlike
                    // missing/unknown outcome. Its refusal clock must mature.
                    value=new(row.GetProperty("RefusedAt").GetInt64(),0m,0m);
                }
                else
                {
                    if(!y.GetProperty("ProtectionPathComplete").GetBoolean()||!y.GetProperty("FundingComplete").GetBoolean()||
                        y.GetProperty("Identity").GetString()!=id)throw new InvalidDataException("CALIBRATION_OUTCOME_BINDING");
                    decimal g=y.GetProperty("Gross").GetDecimal(),n=y.GetProperty("Net").GetDecimal();
                    decimal check=g-y.GetProperty("Spread").GetDecimal()-y.GetProperty("Slippage").GetDecimal()-
                        y.GetProperty("Conversion").GetDecimal()-y.GetProperty("Commission").GetDecimal()+y.GetProperty("SignedFunding").GetDecimal();
                    if(Math.Abs(n-check)>.000000000001m)throw new InvalidDataException("CALIBRATION_NET_IDENTITY");
                    value=new(y.GetProperty("AvailableAt").GetInt64(),g,n);
                }
                if(value.Available<=s.estimate.At||!actuals.TryAdd(id,value))throw new InvalidDataException("CALIBRATION_ACTUAL_CLOCK_OR_DUPLICATE");
            }
        }
        var selected=new Dictionary<string,decimal>(StringComparer.Ordinal);
        long supportedFit=0,activeBlend=0,added=0,removed=0,missing=0;
        decimal netDelta=0m,grossDelta=0m;
        var strata=new List<object>();
        // Fixed physical symbol and exact direction/horizon/cost. The
        // cross-recipe/volume calibration is a hypothesis normalized by the
        // conservative observed margin; no risk or monetary label is scaled.
        foreach(var group in scores.GroupBy(s=>(s.Side,s.H,s.CostScenario)))
        {
            var bank=new NativeInstrumentIntentionCalibration();
            var regimeBank=new NativeRegimeComponentLearning();
            var regimePending=new PriorityQueue<NativeRegimeComponentFeedback,(long At,string Id)>();
            long regimeActive=0,fullActive=0;decimal grossSq=0m,grossCorrectedSq=0m;
            var pending=new PriorityQueue<NativeInstrumentIntentionFeedback,(long At,string Id)>();
            long fitted=0,blended=0,paired=0;decimal baselineSq=0m,calibratedSq=0m;
            // Group decisions: no outcome from the current origin can update
            // another geometry at the same origin.
            foreach(var clock in group.GroupBy(s=>s.estimate.At).OrderBy(g=>g.Key))
            {
                long at=clock.Key;
                while(pending.TryPeek(out var f,out var priority)&&priority.At<at)
                {pending.Dequeue();bank.Observe(f,at);}
                while(regimePending.TryPeek(out var rf,out var rp)&&rp.At<at)
                {regimePending.Dequeue();regimeBank.Observe(rf,at);}
                var fit=regime?null:bank.Estimate(at);
                var adaptive=regime?regimeBank.Estimate(at):null;
                foreach(var s in clock.OrderBy(s=>s.Identity,StringComparer.Ordinal))
                {
                    var e=s.estimate;decimal m=s.Volume.ConservativeMarginEur;
                    if(m<=0m||e.At!=s.Origin+EurOffset||e.LatestAvailableAt>=at||e.TargetKey!=s.ComparableTargetKey)
                        throw new InvalidDataException("CALIBRATION_FORECAST_BINDING");
                    if(fit is not null){supportedFit++;fitted++;}
                    decimal correction=regime?(adaptive?.Applied.LowerNet??0m)*m:fit?.LowerNetAdjustmentPerMargin*m??0m;
                    decimal value=e.LowerIntention+correction;
                    if(fit?.NetBlend>0m){activeBlend++;blended++;}
                    if(adaptive is not null){supportedFit++;fitted++;}
                    if(adaptive?.SelectedExpert=="REGIME"){regimeActive++;activeBlend++;blended++;}
                    if(adaptive?.SelectedExpert=="FULL"){fullActive++;activeBlend++;blended++;}
                    netDelta+=correction;grossDelta+=regime?(adaptive?.Applied.Gross??0m)*m:(fit?.GrossBlend*fit?.GrossCorrection*m)??0m;
                    // Preserve exact original selection when the learner has
                    // not produced an adjustment. A new positive candidate
                    // still requires actual geometry validation in the caller.
                    bool chosen=correction==0m?s.Selected:value>0m&&e.OccupiedMarginEurHours>0m;
                    if(chosen){selected.Add(s.Identity,value);if(!s.Selected)added++;}
                    else if(s.Selected)removed++;
                    if(!actuals.TryGetValue(s.Identity,out var y)){missing++;continue;}
                    decimal grossError=(y.Gross-e.FillProbability*e.Gross)/m,netError=(y.Net-e.IntentionNet)/m;
                    // Descriptive paired prediction error, not independent
                    // samples or funded profit. Forecast precedes maturation.
                    baselineSq+=netError*netError;
                    decimal err=netError-(regime?adaptive?.Applied.Net??0m:fit?.NetBlend*fit?.NetCorrection??0m);
                    grossSq+=grossError*grossError;
                    decimal ge=grossError-(regime?adaptive?.Applied.Gross??0m:fit?.GrossBlend*fit?.GrossCorrection??0m);grossCorrectedSq+=ge*ge;
                    calibratedSq+=err*err;paired++;
                    var feedback=new NativeInstrumentIntentionFeedback(s.Identity,s.Origin,at,y.Available,grossError,netError,
                        fit?.GrossCorrection,fit?.NetCorrection);
                    if(regime)regimePending.Enqueue(new(s.Identity,s.Origin,at,y.Available,grossError,netError,adaptive?.Full,adaptive?.Regime),(y.Available,s.Identity));
                    else pending.Enqueue(feedback,(y.Available,s.Identity));
                }
            }
            strata.Add(new{group.Key.Side,group.Key.H,group.Key.CostScenario,Rows=group.Count(),Fitted=fitted,
                ActiveBlend=blended,Paired=paired,BaselineNormalizedSquaredErrorSum=baselineSq,
                CalibratedNormalizedSquaredErrorSum=calibratedSq,OriginalGrossSquaredErrorSum=grossSq,CorrectedGrossSquaredErrorSum=grossCorrectedSq,
                RegimeExpertActive=regimeActive,FullExpertActive=fullActive,NotIndependentObservations=true});
        }
        return new(selected,new{Symbol=symbol,Scored=scores.Length,DomainAppearances=domain,Unscored=unscored,
            UnsupportedMatched=unsupported,ActualMatched=actuals.Count,MissingActual=missing,SupportedFit=supportedFit,
            ActiveBlend=activeBlend,AddedScoreCandidates=added,RemovedScoreCandidates=removed,
            SumLowerNetAdjustmentsNotPortfolioProfit=netDelta,SumGrossAdjustmentsNotPortfolioProfit=grossDelta,Strata=strata,
            OriginalLabelsRegenerated=0,ActualCostModelChanged=false,RegimeComponentCalibration=regime});
    }
}
