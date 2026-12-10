using System.Security.Cryptography;
using System.Text.Json;
using Mxm.Core;

// Observer in the existing research host. It calls the unchanged native Fit
// and Project; no policy, portfolio, source adapter or order is executed.
internal static class StopSupportReadback
{
    sealed record Source(string Label,string Identity,NativeStopQuoteWitness[] Witnesses);
    sealed record Case(string Identity,string Source,string Symbol,int Side,int Cost,long At,string Role,
        long EntryAt,decimal Units,decimal EntryPrice,decimal Stop,decimal StoredReserve,LedgerQuote? FillQuote);
    sealed record Input(Source[] Sources,Case[] Cases);
    public static int Run(string input,string output)
    {
        var options=new JsonSerializerOptions{NumberHandling=System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString};
        using var file=File.OpenRead(input);string hash=Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();file.Position=0;
        var data=JsonSerializer.Deserialize<Input>(file,options)??throw new InvalidDataException("STOP_SUPPORT_INPUT");
        if(data.Sources.Length==0||data.Sources.Select(x=>x.Label).Distinct().Count()!=data.Sources.Length||
            data.Cases.Select(x=>x.Identity).Distinct().Count()!=data.Cases.Length||data.Cases.Length==0||
            data.Sources.Any(x=>x.Witnesses.Length==0||x.Witnesses.Any(w=>w.SourceIdentity!=x.Identity||
                !NativeStopQuoteScenarioRisk.ModelWitness(w))))throw new InvalidDataException("STOP_SUPPORT_SOURCE");
        var reports=new List<object>();
        foreach(var c in data.Cases)
        {
            var source=data.Sources.Single(x=>x.Label==c.Source);
            if(c.Side is not (1 or -1)||c.Cost is not (0 or 2)||c.At<=0||c.EntryAt<=0||c.Units<=0m||
                c.EntryPrice<=0m||c.Stop<=0m||c.StoredReserve<0m||c.Role is not ("ENTRY_DECISION_FIT_ONLY" or "ENTRY_FILL_EXACT_PROJECTION")||
                c.Role=="ENTRY_FILL_EXACT_PROJECTION"&&(c.FillQuote is null||c.At!=c.EntryAt||c.FillQuote.At!=c.At)||
                c.Role=="ENTRY_DECISION_FIT_ONLY"&&(c.FillQuote is not null||c.At>=c.EntryAt))
                throw new InvalidDataException("STOP_SUPPORT_CASE");
            var bank=source.Witnesses.Where(w=>w.Symbol==c.Symbol&&w.Side==c.Side).ToArray();
            var mature=bank.Where(w=>w.FillAt<c.At).ToArray();
            int conflicts=mature.GroupBy(w=>w.FillAt).Count(g=>g.Select(w=>(w.ExitBid,w.ExitAsk)).Distinct().Count()!=1);
            var allGroups=mature.GroupBy(w=>w.TriggerAt).OrderBy(g=>g.Key).ToArray();
            var groups=allGroups.TakeLast(168).ToArray();
            int days=groups.Select(g=>g.Max(w=>w.FillAt)/86400000L).Distinct().Count();
            var fit=NativeStopQuoteScenarioRisk.Fit(bank,source.Identity,c.Symbol,c.Side,c.Cost,c.At,true);
            var fullFit=NativeStopQuoteScenarioRisk.Fit(bank,source.Identity,c.Symbol,c.Side,c.Cost,c.At,true,maximumEvents:int.MaxValue);
            int fullDays=allGroups.Select(g=>g.Max(w=>w.FillAt)/86400000L).Distinct().Count();
            // Observation-only alternatives. The expanded cap depends on
            // available clocks/days, never on the winning realized outcome.
            int? supportCap=null;
            if(fullFit is not null)
                for(int n=168;n<=Math.Max(168,allGroups.Length);n++)
                    if(allGroups.TakeLast(n).Select(g=>g.Max(w=>w.FillAt)/86400000L).Distinct().Count()>=5)
                    {supportCap=n;break;}
            var expandedFit=supportCap is int cap?NativeStopQuoteScenarioRisk.Fit(bank,source.Identity,c.Symbol,
                c.Side,c.Cost,c.At,true,maximumEvents:cap):null;
            string status=conflicts>0?"CONTRADICTORY_MATURE_FILL_QUOTES":groups.Length<24?"INSUFFICIENT_MATURE_TRIGGERS":
                days<5?"INSUFFICIENT_MATURE_DAYS":"SUPPORTED_NATIVE_FIT";
            if((fit is not null)!=(status=="SUPPORTED_NATIVE_FIT"))throw new InvalidDataException("STOP_SUPPORT_NATIVE_GUARD_PARITY");
            NativeStopQuoteProjection? projection=null,fullProjection=null,expandedProjection=null;
            decimal? floor=null,fullFloor=null,expandedFloor=null;bool? stopAhead=null;
            if(c.FillQuote is {} q)
            {
                if(q.Symbol!=c.Symbol)throw new InvalidDataException("STOP_SUPPORT_QUOTE_SYMBOL");
                stopAhead=c.Side*((c.Side>0?q.Bid:q.Ask)-c.Stop)>0m;
                decimal plannedSlip=c.Side*(c.EntryPrice-(c.Side>0?q.Ask:q.Bid));
                if(plannedSlip<0m||NativeExecutableEconomics.EntryPrice(q,c.Side,plannedSlip)!=c.EntryPrice)
                    throw new InvalidDataException("STOP_SUPPORT_FILLED_ENTRY_PRICE");
                var position=new LedgerPosition("PROJECTION",c.Symbol,c.Side,c.Units,c.EntryPrice,c.EntryAt,0m,
                    q.MarginPerUnit,plannedSlip,q,0m);
                var state=new NativeRemainingMoneyState(position,q,c.At,c.At,source.Identity,c.Units,c.Units);
                decimal? Floor(NativeStopQuoteSupport? support,out NativeStopQuoteProjection? projected)
                {
                    projected=support is null?null:NativeStopQuoteScenarioRisk.Project(state,c.Stop,support,null,null);
                    return projected is null?null:Math.Max(0m,-NativeExecutableEconomics.EstimateNet(q,q,c.Side,c.Units,c.EntryPrice,
                        c.Side>0?q.Bid:q.Ask,q.LiquidationSlippagePerSide??0m)+projected.PriceCostDownside);
                }
                floor=Floor(fit,out projection);fullFloor=Floor(fullFit,out fullProjection);
                expandedFloor=Floor(expandedFit,out expandedProjection);
            }
            reports.Add(new{c.Identity,c.Source,c.Symbol,c.Side,c.Cost,c.At,c.Role,SourceIdentity=source.Identity,
                SourceWitnessRows=source.Witnesses.Length,InstrumentSideWitnessRows=bank.Length,
                MatureWitnessRows=mature.Length,ConflictingMatureFillClocks=conflicts,
                DistinctMatureTriggers=mature.Select(w=>w.TriggerAt).Distinct().Count(),RetainedTriggers=groups.Length,
                FullMatureDaysBeforeCap=fullDays,UncappedNativeFitSupported=fullFit is not null,
                UncappedLatestAvailableAt=fullFit?.LatestAvailableAt,
                SupportPreservingMaximumEvents=supportCap,ExpandedNativeFitSupported=expandedFit is not null,
                ExpandedRetainedTriggers=expandedFit?.Triggers,ExpandedRetainedDays=expandedFit?.Days,
                RetainedMaturityDays=days,Status=status,NativeFitSupported=fit is not null,
                LatestAvailableAt=fit?.LatestAvailableAt,ActualFillQuoteAvailable=c.FillQuote is not null,
                StopAheadOfCurrentExecutableSide=stopAhead,NativeProjectionSupported=projection is not null,
                NativePriceCostDownsideEur=projection?.PriceCostDownside,NativeGapAllowanceEur=projection?.GapAllowance,
                NativeEntryFloorEur=floor,StoredReserveEur=c.StoredReserve,
                EntryFloorAboveStoredReserveEur=floor is decimal f?Math.Max(0m,f-c.StoredReserve):(decimal?)null,
                UncappedNativeEntryFloorEur=fullFloor,UncappedNativeProjectionSupported=fullProjection is not null,
                ExpandedNativeEntryFloorEur=expandedFloor,
                ExpandedEntryFloorAboveStoredReserveEur=expandedFloor is decimal e?Math.Max(0m,e-c.StoredReserve):(decimal?)null,
                ExpandedNativeProjectionSupported=expandedProjection is not null,
                ExpandedWorstMatureTriggerAt=expandedProjection?.WorstTriggerAt,
                ParameterOnlyCounterfactual=true,ReserveAppliedToOriginalBook=false,
                WorstMatureTriggerAt=projection?.WorstTriggerAt,FundingDebitCeilingKnown=false,
                OriginalPerCallReceiptRecovered=false,FullPerCallCoverageCertified=false});
        }
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{InputSha256=hash,Reports=reports,
            PolicyEvaluations=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,
            GuaranteedStopBound=false,ContinuousDrawdownCertified=false},options));return 0;
    }
}
