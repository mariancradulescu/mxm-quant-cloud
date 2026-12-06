using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    const string FrozenFundingEquityStudy="OWNER_AUTHENTIC_FUNDING_EQUITY_SOURCE_1";
    sealed record FrozenFundingQuery(string Stage,long At,string Symbol,int Side,decimal Units,string? PositionId,long? EconomicOpenedAt,
        string? EpisodeId,decimal RiskEur,decimal? KnownExecutionCostEur,decimal? FundingCeilingEur,NativeOriginalDecisionCapital? Capital,decimal? RequestedCloseUnits);
    sealed record FrozenFundingQueryFile(string Id,int Cost,string ScenarioId,FrozenFundingQuery[] Queries,NativeFundingExposure[] Windows);
    sealed record FrozenEquityPosition(string PositionId,string Symbol,int Side,decimal Units,decimal EntryPrice,long EntryAt,decimal EntrySlippage);
    sealed record FrozenEquityQuery(long At,decimal CashEur,decimal? OriginalRawEquityEur,decimal? FundingCeilingEur,
        int Held,int Pending,decimal? UsedMarginEur,string Reason,FrozenEquityPosition[] Positions);
    sealed record FrozenEquityQueryFile(string Id,int Cost,string ScenarioId,FrozenEquityQuery[] Queries,long OriginalUnknownCount,long HeldRosterMismatchCount,decimal? KnownSampledPeak);
    sealed partial class EerEvidence
    {
        public NativeFundingOfferEvidence[] FrozenEconomicOffers(Ucp1MarketFrame frame,EerStream stream,
            IEnumerable<NativeFundingExposure> held,long at,string scenario,decimal stress)
            =>EconomicFundingOffers(frame,stream,held,at,scenario,stress);
        public string FrozenOfferSourceReason(EerStream stream,long at,int side,decimal units,long opened,long required,bool held)
        {
            if(stream.Source.Market.DatedDevelopment is not { } terms)return "NO_CONTRACT";
            if(terms.Contract.ObservedAtUtcMs<=0||terms.Contract.ObservedAtUtcMs>at||
                terms.Contract.ObservedAtUtcMs>opened)return "CONTRACT_NOT_CAUSAL_OR_EFFECTIVE";
            if(!held&&!DatedMargins(terms).Any(x=>x.Side==side&&x.Units==units))return "NO_MARGIN_VOLUME_EVIDENCE";
            if(stream.AtOrAfter(at+1L,at) is not long next||stream.AtOrAfter(at+EurStep,at) is not long minCovered)
                return "NO_OFFICIAL_MANAGEMENT_AND_COVERAGE_CLOCK";
            long? through=stream.AtOrAfter(Math.Max(at+EurStep,required),at);
            if(through is not long end||end<next||end<minCovered)return "NO_OFFICIAL_REQUIRED_HORIZON";
            try
            {
                var clocks=NativeBrokerContractCosts.ObservedDailySwapChargeClocks(terms.Contract,at,end,side,units,terms.AccountSwapFree,opened);
                if(clocks is null)return "CHARGE_CLOCK_OR_TERMS_UNKNOWN";
                if(clocks.Length==0)return "NO_CHARGE_CLOCK_PROVEN";
                if(terms.Contract.QuoteAsset=="EUR"&&terms.Contract.SwapCalculationType is 0 or 2)return "FIXED_EUR_CHARGE_CANDIDATE";
                return "FUTURE_PRICE_OR_FX_REQUIRED_UNBOUNDED";
            }
            catch(ArgumentException){return "CONTRACT_ARGUMENTS_UNSUPPORTED";}
        }
    }
    static void FrozenSourceNeed(bool ok,string code){if(!ok)throw new InvalidDataException(code);}
    static void FrozenCount(Dictionary<string,long> d,string key)=>d[key]=d.GetValueOrDefault(key)+1;
    static decimal FrozenFloating(FrozenEquityPosition p,LedgerQuote q)
    {
        decimal liquidation=NativeExecutableEconomics.ExitPrice(p.Side>0?q.Bid:q.Ask,p.Side,q.LiquidationSlippagePerSide??p.EntrySlippage);
        return NativeFundedLedger.ConvertQuote(q,p.Side*p.Units*(liquidation-p.EntryPrice))-NativeFundedLedger.Fee(q,p.Units,-p.Side);
    }
    public static int FrozenFundingEquityProof()
    {
        var q=new LedgerQuote("X",100,99m,101m,1m,1m,.1m,0m,1m){LiquidationSlippagePerSide=1m};
        var p=new FrozenEquityPosition("P","X",1,2m,100m,90,1m);
        FrozenSourceNeed(FrozenFloating(p,q)==-4.2m,"FROZEN_LIQUIDATION_LITERAL");
        FrozenSourceNeed(300m+FrozenFloating(p,q)-.5m==295.3m,"FROZEN_LIQUIDATION_CEILING_LITERAL");
        Console.WriteLine("FROZEN_SOURCE_NATIVE_LITERAL_OK");return 0;
    }
    sealed class FrozenFundingTally
    {
        public long Requested,FrameKnown,LegacyKnown,TypedKnown,BothKnown,NewOnly,LegacyOnly,Neither,
            LegacyZero,TypedZero,OriginalRecordedKnown,OriginalRecordedExact,RequestedRemainderNotExecution;
        public decimal LegacyDebitSum,TypedDebitSum,PairedDebitDelta;
        public Dictionary<string,long> Reasons=new(StringComparer.Ordinal),SourceReasons=new(StringComparer.Ordinal);
    }
    public static int RunFrozenFundingEquitySource(string sourcePath,string planPath,string tapePath,string queryDir,string output)
    {
        const string sourceHash="6aff5270b394a4599ef64bd8531f861c5d540438dd93289046155ebd5810245d";
        const string planHash="3d62b52a5823702dfc074ec859f2cd1977ad5a2d2c2edbd2feb3f0f4a6b2a86c";
        FrozenSourceNeed(FactorialFileSha(sourcePath)==sourceHash&&FactorialFileSha(planPath)==planHash,"FROZEN_SOURCE_ORIGINAL_SHA");
        EerInput input;using(var file=File.OpenRead(sourcePath))input=JsonSerializer.Deserialize<EerInput>(file,Json)!;
        var plan=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(planPath),Json)!;
        FrozenSourceNeed(input.ProtocolSha256==plan.SourceProtocolSha256&&input.EvidenceManifestSha256==plan.EvidenceManifestSha256&&
            plan.Study=="MONETARY_INDEPENDENT_NET_COMPONENT_1"&&input.Start==plan.Start&&input.End==plan.End&&input.Markets.Length==7,
            "FROZEN_SOURCE_PLAN_BINDING");
        using var tape=new EerProtectionTape(tapePath);
        var source=new EerEvidence(input){MarketTimeFx=true,ValuationTape=tape,MinimumFundingHorizonMs=3_600_000L};
        var streams=input.Markets.ToDictionary(x=>x.Market.Name,x=>new EerStream(x),StringComparer.Ordinal);
        var reports=new List<object>();var recoveryWitnesses=new List<object>();var riskWitnesses=new List<object>();
        foreach(string file in Directory.GetFiles(queryDir,"*-funding.json").OrderBy(x=>x,StringComparer.Ordinal))
        {
            var f=JsonSerializer.Deserialize<FrozenFundingQueryFile>(File.ReadAllBytes(file),Json)!;
            var eq=JsonSerializer.Deserialize<FrozenEquityQueryFile>(File.ReadAllBytes(file.Replace("-funding.json","-equity.json")),Json)!;
            decimal stress=f.Cost/2m;
            FrozenSourceNeed(f.Id==eq.Id&&f.Cost==eq.Cost&&f.ScenarioId==eq.ScenarioId&&f.ScenarioId==EerHash(planHash+"|"+FormattableString.Invariant($"{stress:G29}"))&&
                f.Cost is 0 or 2&&plan.Variants.Any(v=>v.Id==f.Id)&&eq.Queries.Length+eq.HeldRosterMismatchCount==eq.OriginalUnknownCount,
                "FROZEN_QUERY_DOMAIN");
            var funding=new Dictionary<(string Stage,long Horizon),FrozenFundingTally>();
            Ucp1MarketFrame? Frame(string symbol,long at,string stage)
            {
                var stream=streams[symbol];
                var frame=source.Frame(stream,at,f.ScenarioId,stress,general:true);
                if(frame is not null)return frame;
                if(stage=="FILL")return source.IntentEntryMark(tape,stream,at,f.ScenarioId,stress);
                // Protection quote has an exact original tick and contract/FX
                // witness, but is not a legacy new-entry funding frame.
                return stage is "ADMISSION"?null:source.ProtectionMark(tape,stream.Source,at,stress);
            }
            void Assess(FrozenFundingQuery q,decimal units,string stage,bool proposedRemainder)
            {
                var stream=streams[q.Symbol];
                var frame=Frame(q.Symbol,q.At,q.Stage);
                bool held=q.PositionId is not null;
                long opened=q.EconomicOpenedAt??q.At;
                FrozenSourceNeed(q.At>=input.Start&&q.At<input.End&&q.Side is -1 or 1&&units>0m&&opened<=q.At,
                    "FROZEN_QUERY_CAUSAL_IDENTITY");
                var positions=held?new[]{new NativeFundingExposure(q.PositionId!,q.Symbol,q.Side,q.Units,q.At,0m,false,null,null,null)
                    {EconomicOpenedAt=opened,ScenarioId=f.ScenarioId}}:Array.Empty<NativeFundingExposure>();
                var typed=frame is null?null:frame with {FundingOffers=source.FrozenEconomicOffers(frame,stream,positions,q.At,f.ScenarioId,stress)};
                foreach(long horizon in new[]{0L,3_600_000L,14_400_000L})
                {
                    if(!funding.TryGetValue((stage,horizon),out var t))funding[(stage,horizon)]=t=new();
                    t.Requested++;if(proposedRemainder)t.RequestedRemainderNotExecution++;
                    long required=horizon==0?0:q.At+horizon;
                    if(frame is null){t.Neither++;FrozenCount(t.Reasons,"NO_MONETARY_FRAME");continue;}
                    t.FrameKnown++;
                    var old=NativePortfolioFunding.DiagnoseOffer(frame,q.Side,units,q.At,f.ScenarioId,required);
                    var next=NativePortfolioFunding.DiagnoseEconomicOffer(typed!,q.Side,units,q.At,f.ScenarioId,required,q.PositionId,opened);
                    // The actual debit APIs must agree with diagnostics.
                    FrozenSourceNeed(old.DebitEur==NativePortfolioFunding.OfferDebit(frame,q.Side,units,q.At,f.ScenarioId,required)&&
                        next.DebitEur==NativePortfolioFunding.EconomicOfferDebit(typed!,q.Side,units,q.At,f.ScenarioId,required,q.PositionId,opened),
                        "FROZEN_FUNDING_DIAGNOSTIC_PARITY");
                    FrozenCount(t.Reasons,"LEGACY/"+old.Reason);FrozenCount(t.Reasons,"TYPED/"+next.Reason);
                    FrozenCount(t.SourceReasons,source.FrozenOfferSourceReason(stream,q.At,q.Side,units,opened,required,held));
                    if(old.DebitEur is decimal l){t.LegacyKnown++;t.LegacyDebitSum+=l;if(l==0m)t.LegacyZero++;}
                    if(next.DebitEur is decimal n){t.TypedKnown++;t.TypedDebitSum+=n;if(n==0m)t.TypedZero++;}
                    if(old.DebitEur is decimal lo&&next.DebitEur is decimal ne){t.BothKnown++;t.PairedDebitDelta+=ne-lo;}
                    else if(next.DebitEur.HasValue)t.NewOnly++;
                    else if(old.DebitEur.HasValue)t.LegacyOnly++;
                    else t.Neither++;
                    if(horizon==0&&!held&&!proposedRemainder&&q.FundingCeilingEur is decimal recorded)
                    {t.OriginalRecordedKnown++;if(old.DebitEur==recorded)t.OriginalRecordedExact++;}
                }
            }
            foreach(var q in f.Queries.OrderBy(q=>q.At).ThenBy(q=>q.Symbol,StringComparer.Ordinal))
            {
                Assess(q,q.Units,q.Stage,false);
                if(q.Stage=="REDUCE"&&q.RequestedCloseUnits is decimal reduction&&reduction>0m&&reduction<q.Units)
                    Assess(q,q.Units-reduction,"REDUCE_REQUESTED_REMAINDER",true);
            }
            var opening=f.Queries.Where(q=>q.Stage=="FILL"&&q.EpisodeId is not null).GroupBy(q=>q.EpisodeId!,StringComparer.Ordinal)
                .ToDictionary(g=>g.Key,g=>g.Select(q=>q.At).Distinct().ToArray(),StringComparer.Ordinal);
            var windows=new Dictionary<string,long>();decimal modeledDelta=0m,matchedDelta=0m;
            foreach(var group in f.Windows.GroupBy(w=>w.PositionId,StringComparer.Ordinal))
            {
                NativeFundingExposure? prior=null;
                foreach(var w in group.OrderBy(w=>w.FromExclusive))
                {
                    FrozenCount(windows,"WINDOWS");
                    if(prior is not null&&prior.ClosedAt==w.FromExclusive){FrozenCount(windows,"CONTIGUOUS_WINDOWS");if(prior.Units!=w.Units)FrozenCount(windows,"CONTIGUOUS_CHANGED_VOLUME");}
                    prior=w;
                    if(w.ClosedAt is not long through){FrozenCount(windows,"OPEN_WINDOW_NOT_SETTLED_BY_PROBE");continue;}
                    if(!opening.TryGetValue(w.PositionId,out var opens)||opens.Length!=1||opens[0]>w.FromExclusive){FrozenCount(windows,"ORIGINAL_OPEN_UNKNOWN");continue;}
                    long opened=opens[0];var stream=streams[w.Symbol];
                    if(stream.Source.Market.DatedDevelopment is not { } terms){FrozenCount(windows,"WINDOW_CONTRACT_UNKNOWN");continue;}
                    decimal? Stressed(decimal? a)=>a is decimal x?(x<0m?x*(1m+stress):x):null;
                    var old=Stressed(source.ModeledFunding(terms,w,through));
                    var revised=Stressed(source.ModeledFunding(terms,w with{EconomicOpenedAt=opened},through));
                    if(old is decimal a&&revised is decimal b)
                    {
                        FrozenCount(windows,"BOTH_MODELED");modeledDelta+=b-a;if(a!=b)FrozenCount(windows,"ECONOMIC_OPEN_CHANGES_MODELED_FUNDING");
                        if(w.ExactInLedger&&a==w.BookedSignedEur){FrozenCount(windows,"ORIGINAL_BOOKED_AMOUNT_EXACT");matchedDelta+=b-a;}
                        else if(w.ExactInLedger)FrozenCount(windows,"ORIGINAL_BOOKED_AMOUNT_NOT_REPRODUCED");
                    }
                    else FrozenCount(windows,"WINDOW_MODEL_UNKNOWN");
                }
            }
            var riskCoverage=new Dictionary<string,long>();decimal reconstructedRisk=0m,anticipatedCost=0m,impliedGap=0m;
            using(var riskDoc=JsonDocument.Parse(File.ReadAllBytes(file.Replace("-funding.json","-risk.json"))))
            foreach(var row in riskDoc.RootElement.EnumerateArray())
            {
                FrozenCount(riskCoverage,"REQUESTED");
                var fills=row.GetProperty("Fill").Deserialize<LedgerEvent[]>(Json)!;
                var requests=row.GetProperty("Request").Deserialize<LedgerEvent[]>(Json)!;
                if(fills.Length!=1||requests.Length!=1){FrozenCount(riskCoverage,"ORIGINAL_FILL_OR_REQUEST_NOT_UNIQUE");continue;}
                var fill=fills[0];var request=requests[0];var trip=row.GetProperty("Trip");
                if(fill.At!=trip.GetProperty("OpenAt").GetInt64()||fill.Units!=trip.GetProperty("Units").GetDecimal())
                {FrozenCount(riskCoverage,"ORIGINAL_FILL_IDENTITY_MISMATCH");continue;}
                // Original attached quote if present, otherwise the original exact
                // source paths. Never replace a missing stop by the final stop.
                var candidates=fill.Quotes.Where(q=>q.Symbol==fill.Symbol&&q.At==fill.At).ToList();
                var stream=streams[fill.Symbol];
                var intentMark=source.IntentEntryMark(tape,stream,fill.At,f.ScenarioId,stress);
                var decisionMark=source.Frame(stream,fill.At,f.ScenarioId,stress,general:true);
                foreach(var mark in new[]{intentMark,decisionMark})
                    if(mark is not null&&mark.Quote.At==fill.At)candidates.Add(mark.Quote);
                var quotes=candidates.Distinct().Where(q=>NativeExecutableEconomics.EntryPrice(q,fill.Side,request.SlippagePerSide)==fill.ExecutionPrice&&
                    NativeFundedLedger.Fee(q,fill.Units,fill.Side)==fill.FeeEur).ToArray();
                if(quotes.Length!=1){FrozenCount(riskCoverage,quotes.Length==0?"NO_FILL_QUOTE_MATCH":"AMBIGUOUS_FILL_QUOTE");continue;}
                FrozenCount(riskCoverage,"ENTRY_PRICE_AND_FEE_MATCH");
                var stopElement=row.GetProperty("Stop");
                if(stopElement.ValueKind!=JsonValueKind.Number){FrozenCount(riskCoverage,"ORIGINAL_INITIAL_STOP_UNAVAILABLE");continue;}
                decimal stop=stopElement.GetDecimal();
                if(stop<=0m){FrozenCount(riskCoverage,"INVALID_ORIGINAL_STOP");continue;}
                var q=quotes[0];decimal entry=fill.ExecutionPrice;decimal slip=q.LiquidationSlippagePerSide??request.SlippagePerSide;
                decimal width=q.Ask-q.Bid;
                var exit=fill.Side>0?q with{Bid=stop,Ask=stop+width}:q with{Ask=stop,Bid=stop-width};
                if(exit.Bid<=0m){FrozenCount(riskCoverage,"STOP_SPREAD_GEOMETRY_UNKNOWN");continue;}
                decimal executable=NativeExecutableEconomics.ExitPrice(stop,fill.Side,slip);
                var parts=NativeExecutableEconomics.ClosedPriceMoney(q,exit,fill.Side,fill.Units,entry,executable,request.SlippagePerSide,slip);
                decimal fees=NativeFundedLedger.Fee(q,fill.Units,fill.Side)+NativeFundedLedger.Fee(q,fill.Units,-fill.Side);
                decimal bracket=-NativeExecutableEconomics.EstimateNet(q,q,fill.Side,fill.Units,entry,stop,slip);
                decimal cost=parts.Spread+parts.Slippage+parts.Conversion+fees;
                decimal gross=-parts.Gross;
                var reserve=trip.GetProperty("EconomicEntry").GetProperty("ReservedRiskEur").GetDecimal();
                var debitEl=row.GetProperty("ReserveDebit");decimal? debit=debitEl.ValueKind==JsonValueKind.Number?debitEl.GetDecimal():null;
                decimal mult=row.GetProperty("StopReserveMultiplier").GetDecimal();
                decimal? gap=debit.HasValue?reserve-bracket*mult-debit.Value:null;
                FrozenCount(riskCoverage,"INITIAL_STOP_AND_SOURCE_FILL_RECONSTRUCTED");
                reconstructedRisk+=bracket;anticipatedCost+=cost;if(gap.HasValue){FrozenCount(riskCoverage,"IMPLIED_GAP_COMPUTABLE");impliedGap+=gap.Value;}
                riskWitnesses.Add(new{f.Id,f.Cost,fill.PositionId,OriginalFill=fill,OriginalRequest=request,Quote=q,OriginalInitialStop=stop,
                    ExpectedStopGrossLossEur=gross,ExpectedSpreadEur=parts.Spread,ExpectedSlippageEur=parts.Slippage,
                    ExpectedConversionEur=parts.Conversion,ExpectedFeesEur=fees,ExpectedBracketRiskEur=bracket,
                    CostIdentityResidualEur=bracket-gross-cost,ReservedRiskEur=reserve,ReservedFundingEur=debit,Multiplier=mult,
                    ImpliedGapReserveEur=gap,OverrunEur=row.GetProperty("Overrun").GetDecimal(),ExplicitGapReserveIndependentlyCertified=false,
                    CausalAttributionCertified=false});
            }
            var equity=new Dictionary<string,long>();decimal? peak=eq.KnownSampledPeak;long recovered=0;decimal? minRecovered=null;
            foreach(var q in eq.Queries.OrderBy(q=>q.At))
            {
                FrozenCount(equity,"REQUESTED");
                if(q.Positions.Length!=q.Held||q.Positions.Any(p=>p.EntryAt>q.At||p.Units<=0m||p.EntryPrice<=0m))
                    {FrozenCount(equity,"HELD_BASIS_UNKNOWN");continue;}
                decimal raw=q.CashEur;var quotes=new List<LedgerQuote>();bool valid=true;
                if(q.OriginalRawEquityEur is decimal already)raw=already;
                else foreach(var p in q.Positions)
                {
                    var mark=Frame(p.Symbol,q.At,"HELD");
                    if(mark is null||mark.Quote.At!=q.At){FrozenCount(equity,"EXACT_LIQUIDABLE_MARK_UNAVAILABLE");valid=false;break;}
                    quotes.Add(mark.Quote);raw+=FrozenFloating(p,mark.Quote);
                }
                if(!valid)continue;
                FrozenCount(equity,"RAW_LIQUIDATION_KNOWN");
                if(q.FundingCeilingEur is not decimal ceiling){FrozenCount(equity,"FUNDING_CEILING_UNKNOWN");continue;}
                decimal value=raw-ceiling;recovered++;if(peak is null||value>peak){peak=value;FrozenCount(equity,"NEW_KNOWN_PEAK");}
                if(minRecovered is null||value<minRecovered)minRecovered=value;
                recoveryWitnesses.Add(new{f.Id,f.Cost,q.At,q.CashEur,Positions=q.Positions,Quotes=quotes,RawEquityEur=raw,
                    FundingCeilingEur=ceiling,RecoveredConditionalEquityEur=value});
            }
            reports.Add(new{f.Id,f.Cost,QueryPopulation=f.Queries.Length,Funding=funding.Select(g=>new{g.Key.Stage,g.Key.Horizon,
                g.Value.Requested,g.Value.FrameKnown,g.Value.LegacyKnown,g.Value.TypedKnown,g.Value.BothKnown,g.Value.NewOnly,g.Value.LegacyOnly,g.Value.Neither,
                g.Value.LegacyZero,g.Value.TypedZero,g.Value.LegacyDebitSum,g.Value.TypedDebitSum,g.Value.PairedDebitDelta,g.Value.OriginalRecordedKnown,
                g.Value.OriginalRecordedExact,g.Value.RequestedRemainderNotExecution,g.Value.Reasons,g.Value.SourceReasons}).ToArray(),
                Windows=windows,WindowModeledSignedDeltaEur=modeledDelta,ExactOriginalBookedSubsetSignedDeltaEur=matchedDelta,
                Risk=new{Coverage=riskCoverage,ReconstructedBracketSumEur=reconstructedRisk,ReconstructedAnticipatedCostSumEur=anticipatedCost,ImpliedGapSumEur=impliedGap,CompleteCausalAttributionCertified=false},
                Equity=new{OriginalUnknown=eq.OriginalUnknownCount,eq.HeldRosterMismatchCount,Recovered=recovered,RemainingUnknown=eq.OriginalUnknownCount-recovered,
                    OriginalKnownPeak=eq.KnownSampledPeak,UpdatedKnownSampledPeak=peak,MinRecovered=minRecovered,Reasons=equity,
                    GlobalDrawdownCertified=false},
                FullPortfolioCounterfactualCertified=false,HistoricalTariffCertified=false});
        }
        FrozenSourceNeed(reports.Count==4,"FROZEN_FOUR_BOOK_ROSTER");
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{Study=FrozenFundingEquityStudy,SourceSha256=sourceHash,
            ProtocolSha256=planHash,Reports=reports,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,
            IndependentConfirmation=false,CapitalAndNetPortfolioEffectCertified=false},Json));
        File.WriteAllBytes(output+".private",JsonSerializer.SerializeToUtf8Bytes(recoveryWitnesses,Json));
        File.WriteAllBytes(output+".risk-private",JsonSerializer.SerializeToUtf8Bytes(riskWitnesses,Json));
        return 0;
    }
}
