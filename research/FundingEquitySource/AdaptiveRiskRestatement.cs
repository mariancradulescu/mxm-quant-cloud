using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    const string AdaptiveRiskRestatementStudy="OWNER_ADAPTIVE_FUNDED_EQUITY_RESERVE_RESTATEMENT_1";
    const string AdaptiveRiskPolicy="ADAPTIVE_DOMAIN_VOLUME_REGIME_COMPONENT_UTILITY_RISK";

    static long AdaptiveRiskTriggerAt(JsonElement record)=>record.GetProperty("NativeTriggerAt").GetInt64();
    public static void AdaptiveRiskSerializationProof()
    {
        long trigger;
        using(var doc=JsonDocument.Parse("""{"NativeTriggerAt":123456789}"""))
            trigger=AdaptiveRiskTriggerAt(doc.RootElement);
        // No retained JsonElement survives document disposal.
        var serialized=JsonSerializer.SerializeToUtf8Bytes(new{NativeTriggerAt=trigger},Json);
        using var readback=JsonDocument.Parse(serialized);
        FrozenSourceNeed(readback.RootElement.GetProperty("NativeTriggerAt").GetInt64()==123456789,
            "ADAPTIVE_RISK_SERIALIZATION_AFTER_DISPOSAL");
    }
    
    // Read-only restatement of previously unknown valuation clocks; original
    // policy, fills, cash and known equity are conserved. No execution rights.
    public static int RunAdaptiveRiskRestatement(string manifestPath,string output)
    {
        var manifest=JsonSerializer.Deserialize<RManifest>(File.ReadAllBytes(manifestPath),Json)!;
        FrozenSourceNeed(manifest.Study==AdaptiveRemainingLabelStudy&&manifest.FrozenRevision==AdaptiveFrozenRevision&&
            manifest.Sources.Length==2,"ADAPTIVE_RISK_SOURCE_SCOPE");
        Directory.CreateDirectory(output);
        var reports=new List<object>();var witnesses=new List<object>();var overruns=new List<object>();
        foreach(var spec in manifest.Sources)
        {
            FrozenSourceNeed(FactorialFileSha(spec.Source)==spec.SourceSha256,"ADAPTIVE_RISK_SOURCE_SHA");
            var input=JsonSerializer.Deserialize<EerInput>(File.ReadAllBytes(spec.Source),Json)!;
            using var tape=new EerProtectionTape(spec.TickDirectory);
            var evidence=new EerEvidence(input){MarketTimeFx=true,ValuationTape=tape,RecoverAlternateOfficialFx=true};
            foreach(int cost in new[]{0,2})
            {
                string path=Path.Combine(manifest.FrozenDirectory,spec.Label,"book-"+AdaptiveRiskPolicy+"-S"+cost+".json");
                using var doc=JsonDocument.Parse(File.ReadAllBytes(path));var root=doc.RootElement;
                var book=root.Deserialize<RBook>(Json)!;
                FrozenSourceNeed(book.Policy==AdaptiveRiskPolicy&&book.Cost==cost,"ADAPTIVE_RISK_BOOK_IDENTITY");
                var opens=book.Fills.Where(f=>f.Kind=="OPEN_FILL").ToDictionary(f=>f.Id,StringComparer.Ordinal);
                var closes=book.Fills.Where(f=>f.Kind=="CLOSE_FILL").ToDictionary(f=>f.Id,StringComparer.Ordinal);
                var closed=root.GetProperty("Closed").Deserialize<LedgerClosedFragment[]>(Json)!;
                FrozenSourceNeed(closed.All(f=>f.CompletesRoundTrip)&&closed.Select(f=>f.PositionId).Distinct().Count()==closed.Length&&
                    closes.Count==closed.Length&&opens.Count==closes.Count+book.Unresolved.Length,"ADAPTIVE_RISK_FILL_ROSTER");
                var reasons=new Dictionary<string,long>();int unknown=0,recovered=0,fresh=0,exact=0,conditional=0,rawKnown=0;
                decimal peak=300m,maxDd=0m;long prior=-1;
                foreach(var clock in root.GetProperty("Curve").EnumerateArray())
                {
                    long at=clock.GetProperty("At").GetInt64();
                    FrozenSourceNeed(at>=prior,"ADAPTIVE_RISK_CLOCK_ORDER");prior=at;
                    decimal? equity=clock.GetProperty("ConditionalEquityEur").ValueKind==JsonValueKind.Number?
                        clock.GetProperty("ConditionalEquityEur").GetDecimal():null;
                    if(equity is null)
                    {
                        unknown++;
                        bool fundingKnown=clock.GetProperty("FundingKnown").GetBoolean();
                        var held=opens.Values.Where(f=>f.At<=at&&(!closes.TryGetValue(f.Id,out var close)||close.At>at)).ToArray();
                        FrozenSourceNeed(held.Length==clock.GetProperty("Held").GetInt32(),"ADAPTIVE_RISK_HELD_ROSTER");
                        evidence.BeginHistoricalClock();
                        var marks=held.Select(f=>evidence.InspectHeldMark(f.Quote.Symbol,at,cost/2m,includeQuote:true)).ToArray();
                        foreach(var mark in marks)FrozenCount(reasons,mark.Status);
                        decimal cash=clock.GetProperty("CashEur").GetDecimal();
                        decimal? raw=marks.All(x=>x.Quote is not null)?
                            cash+held.Select((f,i)=>NativeExecutableEconomics.LiquidationIncremental(marks[i].Quote!,f.Side,f.Units,f.Price)).Sum():null;
                        if(raw is not null)rawKnown++;
                        if(!fundingKnown)FrozenCount(reasons,"FUNDING_UNRECONCILED");
                        if(raw is not null&&fundingKnown)
                        {
                            equity=raw;recovered++;
                            bool allFresh=marks.All(x=>x.Status is "AUTHENTIC_FRESH_PAIR" or "AUTHENTIC_COMPOSED_FRESH_SIDES");
                            if(allFresh)fresh++;else conditional++;
                            if(marks.All(x=>x.BidAt==at&&x.AskAt==at))exact++;
                        }
                        witnesses.Add(new{Source=spec.Label,Cost=cost,At=at,Held=held.Length,FundingKnown=fundingKnown,
                            RawLiquidationEur=raw,RecoveredConditionalEquityEur=equity,
                            Marks=marks.Select(x=>new{x.Symbol,x.At,x.Status,x.BidAt,x.AskAt,x.EvidenceSha256}),ExecutionCertified=false});
                    }
                    if(equity is decimal value){peak=Math.Max(peak,value);maxDd=Math.Max(maxDd,1m-value/peak);}
                }
                if(spec.Label=="CURRENT_EXPOSED"&&cost==0)FrozenSourceNeed(unknown==37,"ADAPTIVE_RISK_RECENT_S0_UNKNOWN_ROSTER");
                var closeRecords=root.GetProperty("Fills").EnumerateArray().Where(x=>x.GetProperty("Kind").GetString()=="CLOSE_FILL")
                    .ToDictionary(x=>x.GetProperty("Id").GetString()!,StringComparer.Ordinal);
                int overrunCount=0;decimal overrunTotal=0m;
                foreach(var fragment in closed)
                {
                    var o=opens[fragment.PositionId];var c=closes[fragment.PositionId];var record=closeRecords[fragment.PositionId];
                    decimal reserve=record.GetProperty("ReservedRisk").GetDecimal();
                    decimal excess=-fragment.NetEur-reserve;
                    if(excess<=0m)continue;
                    overrunCount++;overrunTotal+=excess;
                    FrozenSourceNeed(o.Units==c.Units&&c.Units==fragment.Units&&o.Side==c.Side&&c.At==fragment.ClosedAt,
                        "ADAPTIVE_RISK_OVERRUN_POSITION_IDENTITY");
                    decimal actual=NativeExecutableEconomics.EstimateNet(o.Quote,c.Quote,o.Side,o.Units,o.Price,c.Price,0m)-fragment.FinancingEur;
                    decimal hypothetical=NativeExecutableEconomics.EstimateNet(o.Quote,c.Quote,o.Side,o.Units,o.Price,c.Stop,
                        c.Quote.LiquidationSlippagePerSide??0m)-fragment.FinancingEur;
                    bool identity=Math.Abs(actual-fragment.NetEur)<=0.00000001m;
                    decimal? stopReferenceExcess=identity?-hypothetical-reserve:null;
                    decimal? exitDisplacement=identity?hypothetical-actual:null;
                    overruns.Add(new{Source=spec.Label,Cost=cost,fragment.PositionId,fragment.Symbol,o.Side,o.Units,
                        OpenAt=o.At,RequestedAt=c.RequestedAt,CloseAt=c.At,DelayMs=c.At-c.RequestedAt,
                        NativeStop=record.GetProperty("NativeStop").GetBoolean(),NativeTriggerAt=AdaptiveRiskTriggerAt(record),
                        FundingReconciledAtClose=record.GetProperty("FundingReconciled").GetBoolean(),
                        RecordedNet=fragment.NetEur,ReconstructedNet=actual,MonetaryIdentity=identity,ReserveEur=reserve,ExcessEur=excess,
                        StopReferenceNetEur=identity?hypothetical:(decimal?)null,StopReferenceExcessEur=stopReferenceExcess,
                        ExitDisplacementEur=exitDisplacement,StopReferenceIsCounterfactual=true,GuaranteedStopExecution=false});
                }
                reports.Add(new{Source=spec.Label,Cost=cost,OriginalUnknown=unknown,RecoveredConditionalEquity=recovered,
                    RemainingUnknown=unknown-recovered,RawLiquidationKnown=rawKnown,AllFresh=fresh,AllExact=exact,Conditional=conditional,
                    RestatedMaximumKnownSampledDrawdown=maxDd,ReconciledFinalNetOverrunCount=overrunCount,
                    ReconciledFinalNetOverrunEur=overrunTotal,Reasons=reasons,GlobalDrawdownCertified=false});
            }
        }
        File.WriteAllBytes(Path.Combine(output,"summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{
            Study=AdaptiveRiskRestatementStudy,ManifestSha256=FactorialFileSha(manifestPath),FrozenRevision=manifest.FrozenRevision,
            Reports=reports,OriginalKnownEquityChanged=0,OriginalPoliciesReplayed=0,OriginalPredictorsRefitted=0,
            Orders=0,SourceBrokerRequests=0,CloudActivated=false,IndependentConfirmation=false,GlobalDrawdownCertified=false},Json));
        File.WriteAllBytes(Path.Combine(output,"valuation-witnesses.json"),JsonSerializer.SerializeToUtf8Bytes(witnesses,Json));
        File.WriteAllBytes(Path.Combine(output,"reserve-decomposition.json"),JsonSerializer.SerializeToUtf8Bytes(overruns,Json));
        return 0;
    }
}
