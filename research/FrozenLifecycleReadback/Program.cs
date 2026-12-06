using System.Text.Json;
using Mxm.Core;

// No Advance(), new order, alternative book or broker source is invoked.
// Restores only an authenticated terminal historical checkpoint and reads
// original receipts, conditional financial outcomes and ledger facts.
static void Need(bool condition,string code){if(!condition)throw new InvalidDataException(code);}
static string Kind(string decision)=>decision.Split('/')[0];
static void Add(Dictionary<string,long> d,string key,long n=1)=>d[key]=d.GetValueOrDefault(key)+n;
static decimal? SumKnown(IEnumerable<decimal?> values)
{
    var a=values.ToArray();return a.All(x=>x.HasValue)?a.Sum(x=>x!.Value):null;
}
static string FundingIndicator(Ucp1CurvePoint x)
{
    var f=x.FundingCapital;
    if(f is null)return "NO_FUNDING_CAPITAL";
    if(f.ScenarioId is null)return "NOT_CONDITIONAL_SCENARIO";
    if(f.ConditionalUnmodeledDebitCeilingEur is null)return "CEILING_NULL";
    return f.ConditionalUnmodeledDebitCeilingEur.Value==0m?"CEILING_KNOWN_ZERO":"CEILING_KNOWN_POSITIVE";
}
// The original generator's nullable count is NOT the debit ceiling.
// A known ceiling intentionally yields null for this count.
static string OriginalUnboundedCountClass(Ucp1CurvePoint x)
{
    var f=x.FundingCapital;
    if(f is null)return "NULL_FUNDING_CAPITAL_ABSENT";
    if(f.ScenarioId is null)return "NOT_APPLICABLE_NO_SCENARIO";
    if(f.ConditionalUnmodeledDebitCeilingEur.HasValue)return "NULL_NOT_APPLICABLE_CEILING_KNOWN";
    return f.OutstandingHeldWindows+f.OutstandingClosedWindows==0?"KNOWN_ZERO":"KNOWN_POSITIVE";
}
static (decimal? Gross,decimal? Spread,decimal? Slip,decimal? Conversion,decimal? Fee,decimal? Risk,decimal? Entry) StopComponents(
    LedgerQuote q,int side,decimal units,decimal stop,decimal entrySlippage)
{
    decimal slip=q.LiquidationSlippagePerSide??entrySlippage;
    decimal width=q.Ask-q.Bid;
    var exit=side>0?q with{Bid=stop,Ask=stop+width}:q with{Ask=stop,Bid=stop-width};
    if(exit.Bid<=0m)return (null,null,null,null,null,null,null);
    decimal entry=NativeExecutableEconomics.EntryPrice(q,side,entrySlippage);
    decimal executable=NativeExecutableEconomics.ExitPrice(stop,side,slip);
    var parts=NativeExecutableEconomics.ClosedPriceMoney(q,exit,side,units,entry,executable,entrySlippage,slip);
    return (-parts.Gross,parts.Spread,parts.Slippage,parts.Conversion,
        NativeFundedLedger.Fee(q,units,side)+NativeFundedLedger.Fee(q,units,-side),
        -NativeExecutableEconomics.EstimateNet(q,q,side,units,entry,stop,slip),entry);
}
if(args is ["--check"])
{
    var q=new LedgerQuote("TEST",100,99m,101m,1m,1m,0m,0m,1m){LiquidationSlippagePerSide=1m};
    var p=StopComponents(q,1,1m,95m,1m);
    Need(p.Risk==8m&&p.Gross==4m&&p.Spread==2m&&p.Slip==2m&&p.Conversion==0m&&p.Fee==0m,"FROZEN_STOP_COST_LITERAL");
    var q2=q with{EurDebit=1.1m};
    var p2=StopComponents(q2,1,1m,95m,1m);
    Need(p2.Risk==8.8m&&p2.Gross+p2.Spread+p2.Slip+p2.Conversion+p2.Fee==p2.Risk,"FROZEN_STOP_ASYMMETRIC_FX_LITERAL");
    Need(FundingIndicator(new(1,300m,null,null,1,0,0))=="NO_FUNDING_CAPITAL","FROZEN_EQUITY_NULL_LITERAL");
    Console.WriteLine("FROZEN_LIFECYCLE_LITERAL_PROOF_OK");return;
}
if(args.Length!=4)throw new ArgumentException("FROZEN_LIFECYCLE_ARGUMENTS");
try
{
    var expectedId=args[1];var cost=int.Parse(args[2],System.Globalization.CultureInfo.InvariantCulture);
    Need(expectedId is "COMPONENT_NET_COMPLETE_PATH" or "COMPONENT_NET_RECONCILED_PATH"&&cost is 0 or 2,"FROZEN_SCOPE");
    using var stream=File.OpenRead(args[0]);
    var book=NativeUnifiedPortfolioEngine.RestoreHistoricalEurCheckpoint(stream);
    var profile=book.CaptureCoreState(includeTrace:false,includeOriginalArchive:false).EurDevelopmentProfile!;
    var options=profile.OriginalDecisionFeedback!;
    Need(options.UseIndependentComponents&&options.AdjustNet&&!options.AdjustGross&&!options.AdjustProbability&&
        options.Stages=="BOTH"&&options.ErrorBasis=="RAW_BASELINE_V2"&&options.Context=="LOCAL"&&
        options.UseReconciledMonetaryWithIncompletePath==(expectedId=="COMPONENT_NET_RECONCILED_PATH"),
        "FROZEN_FEEDBACK_OPTIONS");
    Need(book.FundingScenarioId is not null,"FROZEN_FUNDING_DOMAIN");
    var trips=book.CompleteModelTrips;var settled=book.ReconciledModelEpisodes.ToDictionary(x=>x.PositionId,StringComparer.Ordinal);
    var overruns=trips.Where(t=>t.EconomicEntry is not null&&settled.GetValueOrDefault(t.PositionId)?.Evidence.ClosedNetEur is decimal n&&-n>t.EconomicEntry.ReservedRiskEur).ToArray();
    int expected=(cost,expectedId) switch{(0,"COMPONENT_NET_COMPLETE_PATH")=>3,(0,_)=>4,(2,_)=>5,_=>throw new InvalidDataException("FROZEN_SCENARIO")};
    Need(overruns.Length==expected,"FROZEN_OVERRUN_COUNT");
    var ids=overruns.Select(t=>t.PositionId).ToHashSet(StringComparer.Ordinal);
    var admissions=book.EurOpportunityReceipts.Where(o=>o.Decision is "LONG_PENDING" or "SHORT_PENDING").ToArray();
    var facts=book.OriginalModelEvents;
    var riskFacts=facts.Where(x=>ids.Contains(x.PositionId)).GroupBy(x=>x.PositionId).ToDictionary(x=>x.Key,x=>x.ToArray(),StringComparer.Ordinal);
    var receiptByRisk=new Dictionary<(string Id,string Stage),List<NativeOriginalDecision>>();
    var receiptCounts=new Dictionary<string,long>();
    var managementActions=new Dictionary<long,string>();
    var filled=new List<(NativeOriginalDecision D,NativeOriginalDecisionReceipt Receipt)>();
    var labelReceiptIds=new HashSet<long>();
    var closedIds=trips.Select(t=>t.PositionId).ToHashSet(StringComparer.Ordinal);
    var fundingQueries=new List<object>();var queryCounts=new Dictionary<string,long>();
    var managementFirst=new Dictionary<string,int>(StringComparer.Ordinal);
    var afterReduce=new HashSet<string>(StringComparer.Ordinal);
    void FundingQuery(NativeOriginalDecision d,string stage,long? opened,string? position,decimal? requestedClose=null)
    {
        fundingQueries.Add(new{Stage=stage,d.At,d.Symbol,d.Side,d.Units,PositionId=position,EconomicOpenedAt=opened,
            EpisodeId=d.EpisodeId,d.RiskEur,d.KnownExecutionCostEur,d.FundingCeilingEur,d.Capital,RequestedCloseUnits=requestedClose});
        Add(queryCounts,stage);
    }
    foreach(var receipt in book.ReadOriginalDecisions())
    {
        var d=NativeOriginalDecisionMemory.Read(receipt);
        Add(receiptCounts,d.Stage+"/ROWS");
        Add(receiptCounts,d.Stage+"/"+Kind(d.Decision));
        if(d.Prediction is not null)Add(receiptCounts,d.Stage+"/FORECAST");
        if(d.Prediction?.Target=="WHOLE_EPISODE")Add(receiptCounts,d.Stage+"/WHOLE_EPISODE_TARGET");
        if(d.EpisodeId is { } pid&&closedIds.Contains(pid)&&d.Stage is "ADMISSION" or "FILL")
        {
            Add(receiptCounts,d.Stage+"/CLOSED_EPISODE");
            if(settled.ContainsKey(pid))Add(receiptCounts,d.Stage+"/RECONCILED_EPISODE");
            labelReceiptIds.Add(receipt.Sequence);
        }
        if(d.Stage=="FILL")filled.Add((d,receipt));
        if(d.Stage=="ADMISSION"&&d.Decision is "LONG_PENDING" or "SHORT_PENDING")
            FundingQuery(d,"ADMISSION",d.At,null);
        if(d.Stage=="FILL"&&d.Decision=="FILLED")
            FundingQuery(d,"FILL",d.At,null);
        if(d.Stage=="MANAGEMENT"&&d.EpisodeId is { } mid&&d.ManagementBasis is { } mb)
        {
            string action=Kind(d.Decision);
            int before=managementFirst.GetValueOrDefault(mid);
            managementFirst[mid]=before+1;
            bool nextAfterReduce=afterReduce.Remove(mid);
            if(action=="REDUCE")afterReduce.Add(mid);
            if(before<2||action is "REDUCE" or "CLOSE"||nextAfterReduce)
                FundingQuery(d,action=="REDUCE"?"REDUCE":action=="CLOSE"?"CLOSE":
                    nextAfterReduce?"AFTER_REDUCE":before==0?"HELD_FIRST":"HELD_NEXT",
                    mb.Position.EntryAt,mb.Position.Id,mb.RequestedCloseUnits);
        }
        if(d.Stage=="MANAGEMENT")managementActions[receipt.Sequence]=Kind(d.Decision);
        if(d.EpisodeId is { } id&&ids.Contains(id)&&d.Stage is "ADMISSION" or "FILL")
        {
            var key=(id,d.Stage);if(!receiptByRisk.TryGetValue(key,out var rows))receiptByRisk[key]=rows=new();
            rows.Add(d);
        }
    }
    var riskRows=new List<object>();var riskCoverage=new Dictionary<string,long>();
    var totals=new Dictionary<string,List<decimal?>>();
    void Record(string k,decimal? v){if(!totals.TryGetValue(k,out var l))totals[k]=l=new();l.Add(v);}
    foreach(var t in overruns)
    {
        var e=t.EconomicEntry!;var net=settled[t.PositionId].Evidence.ClosedNetEur!.Value;
        var admission=admissions.Where(a=>a.At==e.DecisionAt&&a.Symbol==t.Symbol&&a.Family==t.Family&&a.Side==t.Side).ToArray();
        var ff=riskFacts[t.PositionId];var requests=ff.Where(x=>x.Kind=="REQUEST_OPEN").ToArray();var fills=ff.Where(x=>x.Kind=="OPEN_FILL").ToArray();
        var closes=ff.Where(x=>x.Kind=="CLOSE_FILL").ToArray();var funding=ff.Where(x=>x.Kind is "FINANCING" or "CLOSED_FUNDING_SETTLEMENT").ToArray();
        var ad=receiptByRisk.GetValueOrDefault((t.PositionId,"ADMISSION"))??new();
        var fi=receiptByRisk.GetValueOrDefault((t.PositionId,"FILL"))??new();
        var forecast=e.FundedFillForecast;
        decimal? reserveDebit=forecast?.FundingCeilingEur??(fi.Count==1?fi[0].FundingCeilingEur:null);
        decimal? stop=admission.Length==1?admission[0].ProtectiveStop:null;
        decimal? expectedGross=null,expectedSpread=null,expectedSlip=null,expectedConversion=null,expectedFee=null,bracketRisk=null,entry=null;
        decimal? gapResidual=null,stopMoneyResidual=null,stopCostIdentityResidual=null,realizedFundingSigned=null,financingResidual=null;
        decimal? expectedRiskExtra=null,actualGrossLoss=null,actualSpread=null,actualSlip=null,actualConversion=null,actualFee=null;
        LedgerQuote? quote=null;
        if(fills.Length==1&&requests.Length==1&&stop.HasValue&&fills[0].Units==t.Units&&fills[0].At==t.OpenAt)
        {
            var qs=fills[0].Quotes.Where(q=>q.Symbol==t.Symbol&&q.At<=fills[0].At).ToArray();
            if(qs.Length==1)
            {
                quote=qs[0];
                var b=StopComponents(quote,t.Side,t.Units,stop.Value,requests[0].SlippagePerSide);
                (expectedGross,expectedSpread,expectedSlip,expectedConversion,expectedFee,bracketRisk,entry)=b;
                if(entry!=fills[0].ExecutionPrice){Add(riskCoverage,"ENTRY_PRICE_MISMATCH");bracketRisk=null;}
                if(bracketRisk.HasValue)
                {
                    Add(riskCoverage,"BRACKET_AT_FILL_RECONSTRUCTED");
                    stopCostIdentityResidual=bracketRisk-SumKnown(new[]{expectedGross,expectedSpread,expectedSlip,expectedConversion,expectedFee});
                    if(reserveDebit.HasValue)
                    {
                        gapResidual=e.ReservedRiskEur-bracketRisk*profile.StopReserveMultiplier-reserveDebit;
                        expectedRiskExtra=e.ReservedRiskEur-bracketRisk;
                        Add(riskCoverage,"RESERVE_RESIDUAL_COMPUTABLE");
                    }
                }
            }
        }
        var c=t.Integrated;
        if(c is not null)
        {
            actualGrossLoss=-t.GrossEur;actualSpread=c.SpreadEur;actualSlip=c.SlippageEur;actualConversion=c.ConversionEur;actualFee=c.CommissionsEur;
            var costs=actualSpread+actualSlip+actualConversion+actualFee;
            financingResidual=net-t.GrossEur+costs;
            realizedFundingSigned=funding.Sum(x=>x.SignedFinancingEur);
            if(financingResidual==realizedFundingSigned)Add(riskCoverage,"FUNDING_RESIDUAL_MATCHES_EPISODE_EVENTS");
            if(bracketRisk.HasValue&&expectedRiskExtra.HasValue)
            {
                // Anticipated execution costs are already in bracket risk.
                // Compare actual-minus-expected components, never add all
                // actual costs on top of a reservation already containing them.
                var diff=actualGrossLoss-expectedGross+actualSpread-expectedSpread+actualSlip-expectedSlip+
                    actualConversion-expectedConversion+actualFee-expectedFee-financingResidual-expectedRiskExtra;
                stopMoneyResidual=(-net-e.ReservedRiskEur)-diff;
            }
        }
        decimal overrun=-net-e.ReservedRiskEur;
        Record("ReservedRiskAtAdmissionEur",e.AdmissionReservedRiskEur);Record("ReservedRiskAtFillEur",e.ReservedRiskEur);
        Record("ExpectedStopLossIncludingCostsEur",bracketRisk);Record("ExpectedGrossStopLossEur",expectedGross);
        Record("ExpectedSpreadEur",expectedSpread);Record("ExpectedSlippageEur",expectedSlip);Record("ExpectedConversionEur",expectedConversion);Record("ExpectedFeesEur",expectedFee);
        Record("ActualGrossLossEur",actualGrossLoss);Record("ActualSpreadEur",actualSpread);Record("ActualSlippageEur",actualSlip);Record("ActualConversionEur",actualConversion);Record("ActualFeesEur",actualFee);
        Record("ReservedFundingEur",reserveDebit);Record("ReconciledFundingArithmeticSignedEur",financingResidual);Record("FundingEventsSignedEur",realizedFundingSigned);
        Record("ImpliedGapReserveResidualEur",gapResidual);Record("ReserveAboveExpectedBracketEur",expectedRiskExtra);
        Record("OverrunEur",overrun);Record("ExactArithmeticResidualEur",stopMoneyResidual);Record("ExpectedCostIdentityResidualEur",stopCostIdentityResidual);
        Record("VolumeRequested",requests.Length==1?requests[0].Units:null);Record("VolumeFilled",fills.Length==1?fills[0].Units:null);
        if(closes.Length>1)Add(riskCoverage,"MULTIPLE_CLOSE_FRAGMENTS");
        if(t.StopExecution is not null)Add(riskCoverage,"STOP_EXECUTION_WITNESS");
        riskRows.Add(new{Trip=t,Settlement=settled[t.PositionId],Admission=admission,AdmissionReceipt=ad,FillReceipt=fi,Request=requests,Fill=fills,Close=closes,Funding=funding,
            Quote=quote,Forecast=forecast,Stop=stop,ExpectedGross=expectedGross,ExpectedSpread=expectedSpread,ExpectedSlippage=expectedSlip,
            ExpectedConversion=expectedConversion,ExpectedCommission=expectedFee,ExpectedBracketRisk=bracketRisk,ReserveDebit=reserveDebit,
            StopReserveMultiplier=profile.StopReserveMultiplier,ImpliedGapReserveResidual=gapResidual,ExplicitGapReserveIndependentlyRecovered=false,
            RealizedFundingSigned=realizedFundingSigned,FinancingArithmeticResidual=financingResidual,StopCostIdentityResidual=stopCostIdentityResidual,
            MonetaryDifferenceResidual=stopMoneyResidual,Overrun=overrun,CausalAttributionCertified=false});
    }
    var curves=book.CommonBookEquityPath;
    var equityClasses=new Dictionary<string,long>();var indicatorClasses=new Dictionary<string,long>();var originalCountClasses=new Dictionary<string,long>();
    var equityGroups=new Dictionary<string,long>();int ix=0;long lastFact=-1;
    var held=new Dictionary<string,(string Symbol,int Side,decimal Units,decimal EntryPrice,long EntryAt,decimal EntrySlippage)>(StringComparer.Ordinal);
    var equityQueries=new List<object>();
    var marks=new Dictionary<string,long>(StringComparer.Ordinal);
    long unknown=0;decimal? knownPeak=null;long unknownBeforePeak=0;long heldMismatch=0;
    foreach(var x in curves)
    {
        while(ix<facts.Length&&facts[ix].At<=x.At)
        {
            var f=facts[ix++];Need(f.At>=lastFact,"FROZEN_FACT_ORDER");lastFact=f.At;
            foreach(var q in f.Quotes)marks[q.Symbol]=q.At;
            if(f.Kind=="OPEN_FILL")held.Add(f.PositionId,(f.Symbol,f.Side,f.Units,f.ExecutionPrice,f.At,f.SlippagePerSide));
            if(f.Kind=="CLOSE_FILL"&&held.TryGetValue(f.PositionId,out var p))
            {var remain=p.Units-f.Units;if(remain==0m)held.Remove(f.PositionId);else held[f.PositionId]=(p.Symbol,p.Side,remain,p.EntryPrice,p.EntryAt,p.EntrySlippage);}
        }
        if(x.FundingCapital?.ConditionalEquityEur is decimal known)
        {if(knownPeak is null||known>knownPeak){knownPeak=known;unknownBeforePeak=unknown;}continue;}
        unknown++;
        var indicator=FundingIndicator(x);Add(indicatorClasses,indicator);Add(originalCountClasses,OriginalUnboundedCountClass(x));
        string first=x.EquityEur is null?"LEDGER_LIQUIDATION_UNKNOWN":x.FundingCapital is null?"FUNDING_CAPITAL_ABSENT":
            x.FundingCapital.ScenarioId is null?"NO_SCENARIO":x.FundingCapital.ConditionalUnmodeledDebitCeilingEur is null?
            "FUNDING_CEILING_UNKNOWN":"OTHER_CONDITIONAL_EQUITY_UNKNOWN";
        Add(equityClasses,first);
        if(held.Count!=x.Held){heldMismatch++;Add(equityGroups,first+"/HELD_ROSTER_MISMATCH");continue;}
        if(first=="LEDGER_LIQUIDATION_UNKNOWN")
        {
            string marksClass=held.Values.Any(p=>!marks.ContainsKey(p.Symbol))?"NO_QUOTE_IN_PREFIX":
                held.Values.Any(p=>marks[p.Symbol]>x.At)?"QUOTE_AFTER_CLOCK":
                held.Values.Any(p=>marks[p.Symbol]<x.At)?"LAST_QUOTE_PRECEDES_CLOCK":"ALL_HELD_QUOTES_AT_CLOCK";
            Add(equityGroups,first+"/"+marksClass);
        }
        Add(equityGroups,first+"/HELD_"+x.Held);
        // The known cash and held entry basis are immutable ledger facts.
        // Missing quotes/FX/costs still require independently bound source.
        equityQueries.Add(new{x.At,x.CashEur,OriginalRawEquityEur=x.EquityEur,
            FundingCeilingEur=x.FundingCapital?.ConditionalUnmodeledDebitCeilingEur,
            x.Held,x.Pending,x.UsedMarginEur,Reason=first,Positions=held.Select(p=>new{PositionId=p.Key,p.Value.Symbol,
                p.Value.Side,p.Value.Units,p.Value.EntryPrice,p.Value.EntryAt,p.Value.EntrySlippage}).ToArray()});
    }
    var errors=book.OriginalForecastErrors().Where(e=>e.Stage is "ADMISSION" or "FILL").ToArray();
    Need(errors.Select(x=>x.DecisionSequence).Distinct().Count()==errors.Length,"FROZEN_LABEL_DUPLICATE");
    var labelStatus=errors.GroupBy(x=>(x.Stage,x.Status)).Select(g=>new{g.Key.Stage,g.Key.Status,Rows=g.Count(),
        NetKnown=g.Count(e=>e.NetErrorEur.HasValue),RawNetKnown=g.Count(e=>e.Decomposition?.RawNetErrorEur.HasValue==true)}).ToArray();
    var cohort=errors.Where(e=>e.Stage=="FILL").GroupBy(e=>(e.BookDomain,e.Symbol,e.Family,e.Side,e.Stage)).ToDictionary(g=>g.Key,g=>g.ToArray());
    var funnel=new Dictionary<string,long>();var rejected=new Dictionary<string,long>();
    decimal directSum=0,absoluteDirect=0,capSum=0,absoluteCap=0,finalSum=0,absoluteFinal=0;
    long supportMatch=0,supportMismatch=0,active=0,shifted=0,gateChanged=0;
    const long day=86_400_000;
    foreach(var (d,receipt) in filled)
    {
        Add(funnel,"01_FILL_RECEIPTS");
        if(d.Prediction?.OriginalPayoffJson is not { } json){Add(rejected,"NO_ORIGINAL_FORECAST");continue;}
        Add(funnel,"02_FORECAST");
        if(d.Prediction.Target!="WHOLE_EPISODE"){Add(rejected,"TARGET_MISMATCH");continue;}
        Add(funnel,"03_WHOLE_EPISODE");
        if(d.RiskEur<=0m||d.Units<=0m||d.KnownExecutionCostEur is null||d.FundingCeilingEur is null){Add(rejected,"QUERY_MONETARY_BASIS_UNAVAILABLE");continue;}
        Add(funnel,"04_QUERY_MONETARY_BASIS");
        var p=JsonSerializer.Deserialize<NativeEurPayoff>(json)!;
        var pool=cohort.GetValueOrDefault((d.BookDomain,d.Symbol,d.Family,d.Side,d.Stage))??Array.Empty<NativeOriginalDecisionError>();
        // These are eventual authenticated label receipts, not an online
        // assertion of their earlier availability; filter maturity strictly.
        Add(funnel,"05_EXACT_COHORT_LABEL_APPEARANCES",pool.Length);
        var scored=pool.Where(e=>e.Status=="RECONCILED"&&e.RiskEur>0m).ToArray();
        Add(funnel,"06_COMPATIBLE_EPISODE_STAGE_VOLUME_RISK_APPEARANCES",scored.Length);
        var labeled=scored.Where(e=>e.NetErrorEur.HasValue&&e.Decomposition?.RawNetErrorEur.HasValue==true).ToArray();
        Add(funnel,"07_NET_LABEL_APPEARANCES",labeled.Length);
        var mature=labeled.Where(e=>e.AvailableAt<d.At).ToArray();Add(funnel,"08_MATURED_APPEARANCES",mature.Length);
        var window=mature.Where(e=>options.LookbackDays==0||e.AvailableAt>=d.At-(long)options.LookbackDays*day).ToArray();
        Add(funnel,"09_WINDOW_APPEARANCES",window.Length);
        var daily=window.GroupBy(e=>e.AvailableAt/day).Select(g=>g.Average(e=>e.Decomposition!.RawNetErrorEur!.Value/e.RiskEur)).ToArray();
        Add(funnel,"10_DISTINCT_DAY_APPEARANCES",daily.Length);
        if(daily.Length>=options.MinimumDays)Add(funnel,"11_MINIMUM_DAYS_QUERIES");
        else Add(rejected,"INSUFFICIENT_DISTINCT_DAYS");
        decimal? rebuilt=daily.Length>=options.MinimumDays?daily.Sum()/(daily.Length+options.PriorDays):null;
        var fb=p.OriginalFeedback;
        var axis=fb?.ComponentSupport?.Net;
        // Exact comparison when a stored active axis supplies the oracle.
        if(axis is not null&&axis.Shift.HasValue)
        {
            if(axis.Shift==rebuilt&&axis.Days==daily.Length&&axis.Episodes==window.Length) supportMatch++;
            else supportMismatch++;
        }
        else if(rebuilt.HasValue)supportMismatch++;
        else supportMatch++;
        if(fb is null)continue;
        active++;
        if(fb.NetShiftEur!=0m)shifted++;
        decimal direct=(axis?.Shift??0m)*d.RiskEur;
        decimal grossDelta=fb.GrossShiftEur;
        Need(grossDelta==0m,"FROZEN_NET_ONLY_GROSS_SHIFT");
        decimal cap=p.NetMeanEur-(fb.RawNetEur+direct);
        directSum+=direct;absoluteDirect+=Math.Abs(direct);capSum+=cap;absoluteCap+=Math.Abs(cap);
        finalSum+=fb.NetShiftEur;absoluteFinal+=Math.Abs(fb.NetShiftEur);
        Add(funnel,"12_ACTIVE_FEEDBACK");
        if(direct!=0m)Add(funnel,"13_DIRECT_NET_NONZERO");
        if(cap!=0m)Add(funnel,"14_CAP_NONZERO");
        if(fb.NetShiftEur!=0m)Add(funnel,"15_FINAL_NET_NONZERO");
        if(fb.RawPayoff is { } raw&&((raw.NetLowerEur>0m)!=(p.NetLowerEur>0m)))gateChanged++;
    }
    var management=book.OriginalManagementLabels();
    var managementSummary=management.GroupBy(x=>(Action:managementActions.GetValueOrDefault(x.DecisionSequence,"UNKNOWN"),x.Status,x.Target))
        .Select(g=>new{g.Key.Action,g.Key.Status,g.Key.Target,Rows=g.Count(),KnownRemaining=g.Count(x=>x.RemainingNetVsLiquidateEur.HasValue),
            TargetMatched=g.Count(x=>x.PredictionTargetMatched),PredictionErrorKnown=g.Count(x=>x.PredictionErrorEur.HasValue)}).ToArray();
    var windows=book.FundingExposureSnapshot();
    var fundingSummary=windows.GroupBy(x=>(Held:x.ClosedAt is null,x.EvidenceClass)).Select(g=>new{g.Key.Held,g.Key.EvidenceClass,Windows=g.Count(),
        EconomicOpenKnown=g.Count(x=>x.EconomicOpenedAt.HasValue),BookedSignedEur=g.Sum(x=>x.BookedSignedEur)}).ToArray();
    var report=new{Id=expectedId,Cost=cost,CheckpointRestored=true,TerminalLedgerEventHash=book.ModelSummary.EventChainHash,
        Risk=new{Occurrences=overruns.Length,Coverage=riskCoverage,Components=totals.ToDictionary(x=>x.Key,x=>new{Known=x.Value.Count(v=>v.HasValue),Sum=SumKnown(x.Value)}),
            NoDoubleCostAddition=true,ExpectedStopDecompositionConvention="SAME_FILL_SPREAD_AND_FX_AT_EXECUTABLE_STOP_NOT_FUTURE_SPREAD_WITNESS",GapReserveIndependentlyCertified=false,CausalAttributionCertified=false},
        Equity=new{Rows=curves.Length,Unknown=unknown,FirstUnknown=equityClasses,FundingState=indicatorClasses,OriginalUnboundedCountReconstructed=originalCountClasses,OriginalWireFieldAbsenceInspected=false,OriginalGeneratorSerializesNullableField=true,MarkGroups=equityGroups,
            HeldRosterMismatches=heldMismatch,ProtectedEquityQueryCount=equityQueries.Count,KnownSampledPeak=knownPeak,UnknownRowsBeforeLastKnownPeak=unknownBeforePeak,EquityRecovered=0,GlobalDrawdownCertified=false},
        Learning=new{ReceiptCounts=receiptCounts,LabelStatus=labelStatus,ClosedStageReceiptPopulation=labelReceiptIds.Count,
            FillQueryFunnel=funnel,FillRejected=rejected,ReconstructedSupportMatches=supportMatch,ReconstructedSupportMismatches=supportMismatch,
            Active=active,Shifted=shifted,DirectNetSum=directSum,DirectNetAbsolute=absoluteDirect,GrossShift=0m,
            CapEffectSum=capSum,CapEffectAbsolute=absoluteCap,FinalNetSum=finalSum,FinalNetAbsolute=absoluteFinal,
            NetLowerGateSignChanges=gateChanged,FullDecisionCounterfactualCertified=false,Management=managementSummary,
            ReconstructedSupportIsNotIngestionTimestampProof=true,StatelessRestartCertified=false},
        Funding=new{Windows=fundingSummary,ProtectedQueryCounts=queryCounts,AuthenticNewOfferFramesAvailable=false,NewFundingPathValidated=false},
        OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=false,IndependentConfirmation=false};
    File.WriteAllBytes(args[3],JsonSerializer.SerializeToUtf8Bytes(report));
    File.WriteAllBytes(args[3]+".private",JsonSerializer.SerializeToUtf8Bytes(riskRows));
    // These are actual receipts and financial window identities, not invented
    // held or REDUCE queries. One compact extraction avoids another full
    // checkpoint transfer for the source-bound funding validation.
    File.WriteAllBytes(args[3]+".equity",JsonSerializer.SerializeToUtf8Bytes(new{Id=expectedId,Cost=cost,ScenarioId=book.FundingScenarioId,
        Queries=equityQueries,OriginalUnknownCount=unknown,HeldRosterMismatchCount=heldMismatch,KnownSampledPeak=knownPeak,
        SourceBrokerRequests=0,Orders=0,CloudActivated=false}));
    File.WriteAllBytes(args[3]+".funding",JsonSerializer.SerializeToUtf8Bytes(new{Id=expectedId,Cost=cost,ScenarioId=book.FundingScenarioId,
        Queries=fundingQueries,Windows=windows,Selection="ALL_ACCEPTED_ADMISSIONS_FILLED; FIRST_TWO_MANAGEMENT_AND_ALL_REDUCE_CLOSE_AND_NEXT_AFTER_REDUCE",
        SourceBrokerRequests=0,Orders=0,CloudActivated=false}));
}
catch(Exception e)
{
    // Do not leak protected identities, prices or JSON in public runner logs.
    Console.Error.WriteLine("FROZEN_LIFECYCLE_READBACK_FAILED "+e.GetType().Name);
    Environment.ExitCode=1;
}
