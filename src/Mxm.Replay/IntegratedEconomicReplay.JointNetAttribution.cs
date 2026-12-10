using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Mxm.Core;

internal static partial class IntegratedEconomicReplay
{
    const string NetAttributionStudy="OWNER_JOINT_NET_ATTRIBUTION_1";
    static readonly string[] NAttributionBookModes={
        "NET_PRIOR","NET_PRIOR_CONTEXT_GRID","NET_CONTEXT_PRIOR_GRID",
        "NET_PRIOR_FIXED_PRICE","NET_CONTEXT_FIXED_PRICE","NET_LONG_PRIOR","NET_SHORT_PRIOR",
        "ENDPOINT_PRIOR_FUND_SEPARATED"};
    sealed record NSelectionAudit(string Phase,int H,string Symbol,long At,string Model,int Rows,int Days,
        decimal EffectiveRows,decimal EffectiveDays,int CandidateCount,int DistinctEconomicTargets,
        decimal MaximumObservationWeight,int LeaveDayWinnerChanges,int LeaveDayFits,
        decimal LeaveDayMinimumSelectedMean,decimal LeaveDayMaximumSelectedMean,
        decimal LargestAbsoluteDayContribution,decimal LargestAbsoluteObservationContribution,
        decimal ContextToPriorWeightMinimum,decimal ContextToPriorWeightMaximum,
        int SelectedSide,decimal SelectedTarget,decimal SelectedRisk,decimal ExpectedNet,decimal StandardError);
    static string NGeometryKey(JGeometry g)=>FormattableString.Invariant($"{g.Side}|{g.Target}|{g.Risk}");
    static decimal NEss(IEnumerable<decimal> weights)
    {
        var w=weights.ToArray();decimal mass=w.Sum();
        return mass==0m?0m:mass*mass/w.Sum(x=>x*x);
    }
    static NSelectionAudit NSelectionWitness(JWeighted[] weights,JWeighted[] priorWeights,Dictionary<long,NHistory> history,
        NForecast[] candidates,NForecast chosen,long at,string phase,int h,string symbol,string model)
    {
        var values=candidates.Select(f=>weights.Select(w=>{
            var y=JRealize(w.Path,f.Geometry.Side,f.Geometry.Target,f.Geometry.Risk);
            return (Day:(w.Path.AvailableAt+EurOffset)/InfoDay,w.Weight,
                Net:history[w.Path.State.Origin].Money.Values[(f.Geometry.Side,y.Step,2)].Net,Step:y.Step);
        }).ToArray()).ToArray();
        int chosenIndex=Array.IndexOf(candidates,chosen);
        if(chosenIndex<0)throw new InvalidDataException("ATTRIBUTION_CHOSEN_NOT_IN_GRID");
        var selected=values[chosenIndex];var days=selected.Select(x=>x.Day).Distinct().OrderBy(x=>x).ToArray();
        var signatures=values.Select((a,i)=>candidates[i].Geometry.Side+"|"+string.Join(",",a.Select(x=>x.Step))).Distinct().Count();
        int changes=0;var selectedMeans=new List<decimal>();
        foreach(long omit in days)
        {
            var fits=candidates.Select((f,i)=>{
                var left=values[i].Where(x=>x.Day!=omit).ToArray();decimal mass=left.Sum(x=>x.Weight);
                var dayMeans=left.GroupBy(x=>x.Day).Select(g=>(Mean:g.Sum(x=>x.Weight*x.Net)/g.Sum(x=>x.Weight),Weight:g.Sum(x=>x.Weight))).ToArray();
                return f with {Net=left.Sum(x=>x.Weight*x.Net)/mass,Uncertainty=NClusterStandardError(dayMeans)};
            }).ToArray();
            var winner=NBest(fits,1m);
            if(NGeometryKey(winner.Geometry)!=NGeometryKey(chosen.Geometry))changes++;
            var same=fits[chosenIndex];selectedMeans.Add(same.Net);
        }
        decimal total=selected.Sum(x=>x.Weight);
        decimal[] ratios=weights.Select((w,i)=>w.Weight/priorWeights[i].Weight).ToArray();
        return new(phase,h,symbol,at,model,weights.Length,days.Length,NEss(weights.Select(w=>w.Weight)),
            NEss(selected.GroupBy(x=>x.Day).Select(g=>g.Sum(x=>x.Weight))),candidates.Length,signatures,
            weights.Max(w=>w.Weight)/total,changes,days.Length,selectedMeans.Min(),selectedMeans.Max(),
            selected.GroupBy(x=>x.Day).Max(g=>Math.Abs(g.Sum(x=>x.Weight*x.Net)/total)),
            selected.Max(x=>Math.Abs(x.Weight*x.Net/total)),ratios.Min(),ratios.Max(),
            chosen.Geometry.Side,chosen.Geometry.Target,chosen.Geometry.Risk,chosen.Net,chosen.Uncertainty);
    }
    static (string,NForecast)[] NAttributionControls(JWeighted[] cw,JWeighted[] pw,Dictionary<long,NHistory> history,
        JGeometry[] contextGrid,NForecast[] contextEstimates,JGeometry price,decimal margin,long at,string phase,int h,
        string symbol,List<NSelectionAudit> audit)
    {
        var priorGrid=NGrid(pw);
        var prior=priorGrid.Select(g=>NEstimate(pw,history,g,at)).ToArray();
        // Re-estimate the SAME physical thresholds under the other measure.
        // The common prior grid is independent of current contextual weighting.
        var contextOnPrior=priorGrid.Select(g=>NEstimate(cw,history,JEstimate(cw,g.Side,g.Target,g.Risk),at)).ToArray();
        var priorOnContext=contextGrid.Select(g=>NEstimate(pw,history,JEstimate(pw,g.Side,g.Target,g.Risk),at)).ToArray();
        var netPrior=NBest(prior,margin);var netContext=NBest(contextEstimates,margin);
        audit.Add(NSelectionWitness(pw,pw,history,prior,netPrior,at,phase,h,symbol,"NET_PRIOR"));
        audit.Add(NSelectionWitness(cw,pw,history,contextEstimates,netContext,at,phase,h,symbol,"NET_CONTEXT"));
        return new[]{
            ("NET_PRIOR",netPrior),
            ("NET_PRIOR_CONTEXT_GRID",NBest(priorOnContext,margin)),
            ("NET_CONTEXT_PRIOR_GRID",NBest(contextOnPrior,margin)),
            ("NET_PRIOR_FIXED_PRICE",NEstimate(pw,history,JEstimate(pw,price.Side,price.Target,price.Risk),at)),
            ("NET_CONTEXT_FIXED_PRICE",NEstimate(cw,history,price,at)),
            ("NET_LONG_PRIOR",NBest(prior.Where(f=>f.Geometry.Side==1),margin)),
            ("NET_SHORT_PRIOR",NBest(prior.Where(f=>f.Geometry.Side==-1),margin)),
            ("ENDPOINT_PRIOR_FUND_SEPARATED",NEstimate(cw,history,JChoose(pw,true),at,true)),
            ("NET_CONTEXT",netContext),
            ("NET_PRODUCTIVITY",NBest(contextEstimates,margin,true)),
            ("MATCHED_PRICE_CONTEXT",NEstimate(cw,history,price,at))};
    }
    sealed record NFrozenBook(string Policy,int Cost,JsonElement[] Curve,JsonElement[] Decisions,LedgerClosedFragment[] Closed,JsonElement[] Unresolved);
    sealed record NMoneyBridge(decimal Gross,decimal Spread,decimal Slippage,decimal Conversion,decimal Commission,decimal SignedFunding,decimal Net);
    static NMoneyBridge NBridge(LedgerQuote entry,LedgerQuote exit,int side,decimal units,decimal entrySlip,decimal exitSlip,decimal signedFunding)
    {
        decimal ep=NativeExecutableEconomics.EntryPrice(entry,side,entrySlip);
        decimal xp=NativeExecutableEconomics.ExitPrice(side>0?exit.Bid:exit.Ask,side,exitSlip);
        var p=NativeExecutableEconomics.ClosedPriceMoney(entry,exit,side,units,ep,xp,entrySlip,exitSlip);
        decimal fee=NativeFundedLedger.Fee(entry,units,side)+NativeFundedLedger.Fee(exit,units,-side);
        return new(p.Gross,p.Spread,p.Slippage,p.Conversion,fee,signedFunding,p.Converted-fee+signedFunding);
    }
    static decimal NStressedFunding(decimal signed,int cost)=>signed<0m?signed*(1m+cost/2m):signed;
    static (long At,string Symbol,int H) NPositionOrigin(string id)
    {
        var parts=id.Split('/');
        return(long.Parse(parts[2],CultureInfo.InvariantCulture),parts[3],int.Parse(parts[4].AsSpan(1),CultureInfo.InvariantCulture));
    }
    static object NReadFrozenAnatomy(EerInput input,EerEvidence evidence,NRow[] rows,string frozen,string outdir)
    {
        var book=JsonSerializer.Deserialize<NFrozenBook>(File.ReadAllBytes(Path.Combine(frozen,"book-NET_CONTEXT-S2.json")),Json)!;
        var lookup=rows.Where(r=>r.Model=="NET_CONTEXT").ToDictionary(r=>(r.At,r.Symbol,r.H));
        var trades=book.Closed.Select(f=>{
            var r=lookup[NPositionOrigin(f.PositionId)];
            if(!r.Selected||f.Units!=input.Markets.Single(m=>m.Market.Name==f.Symbol).Market.DatedDevelopment!.Contract.MinimumUnits)
                throw new InvalidDataException("FROZEN_TRADE_ORIGIN_AND_MINIMUM_UNITS");
            return (Trade:f,Row:r);
        }).ToArray();
        foreach(var d in book.Decisions)
        {
            var r=lookup[(d.GetProperty("At").GetInt64(),d.GetProperty("Symbol").GetString()!,d.GetProperty("H").GetInt32())];
            if(d.GetProperty("ExpectedNet").GetDecimal()!=r.Forecast.Net)throw new InvalidDataException("FROZEN_CONTEXT_FORECAST_REPRODUCTION");
        }
        object Aggregate((LedgerClosedFragment Trade,NRow Row)[] a)=>new{
            Count=a.Length,Gross=a.Sum(t=>t.Trade.GrossEur),Net=a.Sum(t=>t.Trade.NetEur),
            Positive=a.Count(t=>t.Trade.NetEur>0m),Negative=a.Count(t=>t.Trade.NetEur<0m),
            SelectedMean=a.Length==0?(decimal?)null:a.Average(t=>t.Trade.NetEur),
            MeanWinner=a.Any(t=>t.Trade.NetEur>0m)?a.Where(t=>t.Trade.NetEur>0m).Average(t=>t.Trade.NetEur):(decimal?)null,
            MeanLoser=a.Any(t=>t.Trade.NetEur<0m)?a.Where(t=>t.Trade.NetEur<0m).Average(t=>t.Trade.NetEur):(decimal?)null,
            ProfitFactor=a.Any(t=>t.Trade.NetEur<0m)?a.Sum(t=>Math.Max(0m,t.Trade.NetEur))/-a.Sum(t=>Math.Min(0m,t.Trade.NetEur)):(decimal?)null,
            FinancingCredits=a.Sum(t=>Math.Max(0m,-t.Trade.FinancingEur)),
            FinancingDebits=a.Sum(t=>Math.Max(0m,t.Trade.FinancingEur))};
        var top=trades.OrderByDescending(t=>t.Trade.NetEur).Take(10).ToArray();
        var topIds=top.Select(t=>t.Trade.PositionId).ToHashSet(StringComparer.Ordinal);
        var bridge=new List<object>();var risk=new List<object>();
        var clocks=input.Tapes.SelectMany(t=>t.Quotes.Select(q=>q.At)).Distinct().OrderBy(t=>t).ToArray();
        foreach(var (f,r) in trades)
        {
            var market=input.Markets.Single(m=>m.Market.Name==f.Symbol);var terms=market.Market.DatedDevelopment!;
            var g=r.Forecast.Geometry;int side=g.Side;
            long? diagnosticExit=r.Actual is null?null:r.At+r.Actual.Step*InfoHour;
            var q0=NCurrent(evidence,market,r.At,2,side);var qd=diagnosticExit is long dx?NCurrent(evidence,market,dx,2,side,heldExit:true):null;
            var qa=NCurrent(evidence,market,f.OpenedAt,2,side);var qb=NCurrent(evidence,market,f.ClosedAt,2,side,heldExit:true);
            if(q0 is null||qa is null||qb is null)
            {bridge.Add(new{f.PositionId,Supported=false,Reason="MATCHED_DIAGNOSTIC_OR_QUOTE_TARGET_UNKNOWN"});continue;}
            decimal planned=q0.LiquidationSlippagePerSide??0m;
            NMoneyBridge? baseline=null,entry=null,exit=null;
            var actual=NBridge(qa,qb,side,f.Units,planned,qb.LiquidationSlippagePerSide??0m,-f.FinancingEur);
            if(Math.Abs(actual.Net-f.NetEur)>1e-15m)throw new InvalidDataException("FROZEN_ACTUAL_QUOTE_POLICY_MONETARY_BRIDGE");
            if(qd is not null&&r.Money2 is not null)
            {
                baseline=NBridge(q0,qd,side,f.Units,planned,qd.LiquidationSlippagePerSide??0m,r.Money2.Funding);
                entry=NBridge(qa,qd,side,f.Units,planned,qd.LiquidationSlippagePerSide??0m,r.Money2.Funding);
                exit=NBridge(qa,qb,side,f.Units,planned,qb.LiquidationSlippagePerSide??0m,r.Money2.Funding);
                if(Math.Abs(baseline.Net-r.Money2.Net)>1e-15m)throw new InvalidDataException("FROZEN_BAR_TARGET_MONETARY_BRIDGE");
            }
            decimal stop=r.State.Anchor-side*g.Risk*r.State.Scale,target=r.State.Anchor+side*g.Target*r.State.Scale;
            var bracket=NativeExecutableEconomics.Bracket(qa,side,f.Units,stop,target,planned,qa.LiquidationSlippagePerSide??0m);
            decimal reserve=Math.Max(r.Forecast.ObservedWorstLoss,bracket.RiskEur);
            long? requestAt=null;LedgerQuote? requestQuote=null;string cause="UNRESOLVED";
            foreach(long at in clocks.Where(at=>at>f.OpenedAt&&at<f.ClosedAt))
            {
                var q=NCurrent(evidence,market,at,2,side,heldExit:true);if(q is null)continue;
                decimal px=side>0?q.Bid:q.Ask;
                bool adverse=side>0?px<=stop:px>=stop,favorable=side>0?px>=target:px<=target;
                bool horizon=at>=r.State.Origin+r.H*InfoHour+EurOffset;
                if(!adverse&&!favorable&&!horizon)continue;
                requestAt=at;requestQuote=q;cause=adverse?"OBSERVED_ADVERSE":favorable?"OBSERVED_FAVORABLE":"REGISTERED_HORIZON";break;
            }
            bridge.Add(new{f.PositionId,Supported=baseline is not null,Side=side,DirectionConcordant=true,r.At,f.OpenedAt,f.ClosedAt,DiagnosticExit=diagnosticExit,
                EntryDelayMs=f.OpenedAt-r.At,ExitClockDifferenceMs=f.ClosedAt-diagnosticExit,
                DurationDifferenceMs=(f.ClosedAt-f.OpenedAt)-(diagnosticExit-r.At),
                RequestAt=requestAt,RequestToFillMs=requestAt.HasValue?f.ClosedAt-requestAt.Value:(long?)null,ExitCause=cause,
                DiagnosticNet=r.Money2?.Net,ActualNet=f.NetEur,EntryEffect=entry?.Net-baseline?.Net,ExitEffect=exit?.Net-entry?.Net,
                FundingEffect=actual.Net-exit?.Net,NetDifference=f.NetEur-r.Money2?.Net,
                GrossDifference=f.GrossEur-r.Money2?.Gross,SpreadDifference=f.SpreadEur-r.Money2?.Spread,
                SlippageDifference=f.SlippageEur-r.Money2?.Slippage,ConversionDifference=f.ConversionEur-r.Money2?.Conversion,
                CommissionDifference=f.CommissionsEur-r.Money2?.Commission,
                PredictedExpectedNet=r.Forecast.Net,r.Forecast.Uncertainty,
                DiagnosticTargetCertifiesQuotePolicyForecast=false});
            if(-f.NetEur>reserve)
            {
                decimal stopped=NativeExecutableEconomics.EstimateNet(qa,qb,side,f.Units,bracket.Entry,stop,qb.LiquidationSlippagePerSide??0m)-f.FinancingEur;
                decimal actualExit=NativeExecutableEconomics.ExitPrice(side>0?qb.Bid:qb.Ask,side,qb.LiquidationSlippagePerSide??0m);
                decimal? requestNet=requestQuote is null?null:NBridge(qa,requestQuote,side,f.Units,planned,
                    requestQuote.LiquidationSlippagePerSide??0m,-f.FinancingEur).Net;
                risk.Add(new{f.PositionId,Side=side,stop,target,bracket.Entry,ActualExit=actualExit,FillBracketRisk=bracket.RiskEur,
                    HistoricalWorst=r.Forecast.ObservedWorstLoss,FillReserve=reserve,ActualLoss=-f.NetEur,Overrun=-f.NetEur-reserve,
                    NetAtStopWithActualExitCosts=stopped,AtRequestNetWithActualFunding=requestNet,RequestAt=requestAt,f.ClosedAt,
                    DelayAndQuoteSamplingAreControllableResearchAssumptions=true,
                    GapOrLiquidityLossNotGuaranteedBound=true,MultiplierAndVolumeChanged=false,
                    ObservedStopQuote=requestQuote,ActualExitQuote=qb});
            }
        }
        var markAudit=new List<object>();int recovered=0;
        var markEvidence=new EerEvidence(input){MarketTimeFx=true};
        foreach(var point in book.Curve.Where(p=>p.GetProperty("ConditionalEquityEur").ValueKind==JsonValueKind.Null))
        {
            long at=point.GetProperty("At").GetInt64();
            var held=trades.Where(t=>t.Trade.OpenedAt<=at&&at<t.Trade.ClosedAt).ToArray();
            if(held.Length!=point.GetProperty("Held").GetInt32())throw new InvalidDataException("FROZEN_58_HELD_IDENTITY");
            decimal floating=0m;bool complete=true;var receipts=new List<object>();
            foreach(var (f,r) in held)
            {
                var receipt=markEvidence.InspectHeldMark(f.Symbol,at,1m,true);receipts.Add(new{f.PositionId,Receipt=receipt});
                if(receipt.Quote is not { } q){complete=false;continue;}
                var market=input.Markets.Single(m=>m.Market.Name==f.Symbol);
                var entry=NCurrent(evidence,market,f.OpenedAt,2,r.Forecast.Geometry.Side)??throw new InvalidDataException("FROZEN_ENTRY_AUTHORITY_UNKNOWN");var original=NCurrent(evidence,market,r.At,2,r.Forecast.Geometry.Side)??throw new InvalidDataException("FROZEN_DECISION_AUTHORITY_UNKNOWN");
                decimal ep=NativeExecutableEconomics.EntryPrice(entry,r.Forecast.Geometry.Side,original.LiquidationSlippagePerSide??0m);
                decimal xp=NativeExecutableEconomics.ExitPrice(r.Forecast.Geometry.Side>0?q.Bid:q.Ask,r.Forecast.Geometry.Side,q.LiquidationSlippagePerSide??0m);
                floating+=NativeFundedLedger.ConvertQuote(q,r.Forecast.Geometry.Side*f.Units*(xp-ep))-NativeFundedLedger.Fee(q,f.Units,-r.Forecast.Geometry.Side);
            }
            decimal? eq=complete&&point.GetProperty("FundingKnown").GetBoolean()?point.GetProperty("CashEur").GetDecimal()+floating:null;
            if(eq.HasValue)recovered++;
            markAudit.Add(new{At=at,ConditionalEquity=eq,Held=held.Length,Receipts=receipts,
                RecoveryNotExecutableFrame=true,EquityLowerBound=(decimal?)null,PriorPeakUpperBound=(decimal?)null});
        }
        File.WriteAllBytes(Path.Combine(outdir,"frozen-target-bridge.json"),JsonSerializer.SerializeToUtf8Bytes(bridge,Json));
        File.WriteAllBytes(Path.Combine(outdir,"frozen-risk-overrun.json"),JsonSerializer.SerializeToUtf8Bytes(risk,Json));
        File.WriteAllBytes(Path.Combine(outdir,"frozen-equity-58-identities.json"),JsonSerializer.SerializeToUtf8Bytes(markAudit,Json));
        return new{
            FrozenPolicy=book.Policy,book.Cost,OriginalTradeCount=book.Closed.Length,ForecastsReproduced=book.Decisions.Length,
            Original=Aggregate(trades),ByInstrument=trades.GroupBy(t=>t.Trade.Symbol).Select(g=>new{Symbol=g.Key,Metrics=Aggregate(g.ToArray())}),
            ByDirection=trades.GroupBy(t=>t.Row.Forecast.Geometry.Side).Select(g=>new{Side=g.Key,Metrics=Aggregate(g.ToArray())}),
            ByPhase=trades.GroupBy(t=>t.Row.Phase).Select(g=>new{Phase=g.Key,Metrics=Aggregate(g.ToArray())}),
            ByPhaseInstrumentDirection=trades.GroupBy(t=>(t.Row.Phase,t.Trade.Symbol,t.Row.Forecast.Geometry.Side)).Select(g=>new{g.Key.Phase,g.Key.Symbol,g.Key.Side,Metrics=Aggregate(g.ToArray())}),
            ByEntryDay=trades.GroupBy(t=>t.Trade.OpenedAt/InfoDay).Select(g=>new{Day=g.Key,Metrics=Aggregate(g.ToArray())}),
            ByUtcFourHourSession=trades.GroupBy(t=>(DateTimeOffset.FromUnixTimeMilliseconds(t.Trade.OpenedAt).Hour/4)*4).Select(g=>new{UtcHourFrom=g.Key,Metrics=Aggregate(g.ToArray())}),
            ByKnownDirectionalState=trades.GroupBy(t=>Math.Sign(t.Row.State.Features[0]??0m)).Select(g=>new{FirstCausalFeatureSign=g.Key,Metrics=Aggregate(g.ToArray())}),
            Top10=top.Select(t=>new{t.Trade.PositionId,t.Trade.Symbol,t.Trade.NetEur,Side=t.Row.Forecast.Geometry.Side}),
            RemainingAccountingOnly=Aggregate(trades.Where(t=>!topIds.Contains(t.Trade.PositionId)).ToArray()),
            TailRemovalIsAlternativePolicy=false,InstrumentOrRegimeSelectedRetrospectively=false,
            UnknownEquityMoments=markAudit.Count,ConditionallyRecoveredEquityMoments=recovered,
            PriorUnknown1160NotRescanned=true,GlobalDrawdownCertified=false,
            TargetBridgeFile="frozen-target-bridge.json",RiskOverrunFile="frozen-risk-overrun.json",
            UnknownEquityFile="frozen-equity-58-identities.json",OriginalPolicyReplayed=false};
    }
    static object NAttributionPairs(NRow[] rows)
    {
        return rows.GroupBy(r=>(r.Phase,r.H)).Select(group=>{
            var cohorts=group.GroupBy(r=>(r.At,r.Symbol)).ToArray();
            object Pair(string left,string right)=>new{Left=left,Right=right,Available=cohorts.Length,
                DifferentDirection=cohorts.Count(g=>g.Single(r=>r.Model==left).Forecast.Geometry.Side!=g.Single(r=>r.Model==right).Forecast.Geometry.Side),
                DifferentGeometry=cohorts.Count(g=>NGeometryKey(g.Single(r=>r.Model==left).Forecast.Geometry)!=NGeometryKey(g.Single(r=>r.Model==right).Forecast.Geometry)),
                DifferentSelection=cohorts.Count(g=>g.Single(r=>r.Model==left).Selected!=g.Single(r=>r.Model==right).Selected),
                KnownBoth=cohorts.Count(g=>g.Single(r=>r.Model==left).Money2 is not null&&g.Single(r=>r.Model==right).Money2 is not null),
                SameTargetMseComparableOnlyWhenDirectionAndExitMatch=true};
            return new{group.Key.Phase,group.Key.H,Pairs=new[]{
                Pair("NET_PRIOR","NET_CONTEXT_PRIOR_GRID"),
                Pair("NET_PRIOR_CONTEXT_GRID","NET_CONTEXT"),
                Pair("NET_PRIOR_FIXED_PRICE","NET_CONTEXT_FIXED_PRICE"),
                Pair("NET_PRIOR","NET_PRIOR_CONTEXT_GRID"),Pair("NET_CONTEXT_PRIOR_GRID","NET_CONTEXT")},
                IndividualSelection=group.GroupBy(r=>(r.Model,r.Symbol)).Select(g=>new{g.Key.Model,g.Key.Symbol,
                    PredecisionAvailable=g.Count(),Selected=g.Count(r=>r.Selected),
                    KnownFuture=g.Count(r=>r.Money2 is not null),SelectedKnownFuture=g.Count(r=>r.Selected&&r.Money2 is not null),
                    SelectedUnknownFuture=g.Count(r=>r.Selected&&r.Money2 is null),
                    NoIndividualSelectionOnKnownPopulation=g.Where(r=>r.Money2 is not null).All(r=>r.Selected)})};
        }).ToArray();
    }
    static int NFinishAttribution(EerInput input,EerEvidence evidence,NRow[] rows,NSelectionAudit[] audits,string frozen,
        string planPath,string sourcePath,string output,Stopwatch watch,Dictionary<string,long> coverage)
    {
        var dir=Path.GetDirectoryName(Path.GetFullPath(output))!;Directory.CreateDirectory(dir);
        var anatomy=NReadFrozenAnatomy(input,evidence,rows,frozen,dir);
        var reports=rows.GroupBy(r=>(r.Phase,r.H,r.Model)).Select(g=>new{g.Key.Phase,g.Key.H,g.Key.Model,Metrics=NMetrics(g.ToArray())}).ToArray();
        File.WriteAllBytes(Path.Combine(dir,"selection-audit.json"),JsonSerializer.SerializeToUtf8Bytes(audits,Json));
        File.WriteAllBytes(Path.Combine(dir,"selected-opportunities.json"),JsonSerializer.SerializeToUtf8Bytes(rows.Where(r=>r.Selected).Select(r=>new{
            r.Phase,r.H,r.Model,r.Symbol,r.At,r.Forecast.Geometry.Side,r.Forecast.Geometry.Target,r.Forecast.Geometry.Risk,
            r.Forecast.Net,r.Forecast.Uncertainty,r.Forecast.LatestEvidenceAt,r.Selected,r.Margin,r.ReservedRisk,
            ActualStep=r.Actual?.Step,DiagnosticNet=r.Money2?.Net}),Json));
        File.WriteAllBytes(Path.Combine(dir,"opportunity-summary.json"),JsonSerializer.SerializeToUtf8Bytes(new{
            Study=NetAttributionStudy,SourceSha256=FactorialFileSha(sourcePath),Reports=reports,
            FrozenAnatomy=anatomy,PairedAttribution=NAttributionPairs(rows),Coverage=coverage,
            OpportunityStageCompleted=true,PortfolioStageCompleted=false,OriginalPoliciesReplayed=0,Orders=0,CloudActivated=false},Json));
        var books=NRunBooks(input,evidence,rows,dir,NAttributionBookModes);
        var calibration=rows.Where(r=>r.Money2 is not null).GroupBy(r=>(r.Phase,r.H,r.Model,r.Symbol)).Select(g=>new{
            g.Key.Phase,g.Key.H,g.Key.Model,g.Key.Symbol,Count=g.Count(),
            MeanForecast=g.Average(r=>r.Forecast.Net),MeanTarget=g.Average(r=>r.Money2!.Net),
            MeanError=g.Average(r=>r.Forecast.Net-r.Money2!.Net),MeanReportedSE=g.Average(r=>r.Forecast.Uncertainty),
            PrequentialDays=g.GroupBy(r=>r.At/InfoDay).Select(d=>new{Day=d.Key,N=d.Count(),
                MeanError=d.Average(r=>r.Forecast.Net-r.Money2!.Net),MeanSE=d.Average(r=>r.Forecast.Uncertainty)}),
            OwnTargetOnly=true,ComparingMseAcrossDifferentTargetsPermitted=false,IndependentCoverageCertified=false});
        File.WriteAllBytes(output,JsonSerializer.SerializeToUtf8Bytes(new{
            Study=NetAttributionStudy,SourceSha256=FactorialFileSha(sourcePath),ProtocolSha256=FactorialFileSha(planPath),
            RegistrationSha256=FactorialFileSha("ops/joint-net-attribution-20261207.json"),
            Reports=reports,PairedAttribution=NAttributionPairs(rows),FrozenAnatomy=anatomy,CommonBooks=books,
            SelectionAudit=audits.GroupBy(a=>(a.Phase,a.H,a.Model)).Select(g=>new{g.Key.Phase,g.Key.H,g.Key.Model,Decisions=g.Count(),
                MeanCandidates=g.Average(a=>(decimal)a.CandidateCount),MeanDistinctTargets=g.Average(a=>(decimal)a.DistinctEconomicTargets),
                MinimumEffectiveRows=g.Min(a=>a.EffectiveRows),MeanEffectiveRows=g.Average(a=>a.EffectiveRows),
                MinimumEffectiveDays=g.Min(a=>a.EffectiveDays),MeanEffectiveDays=g.Average(a=>a.EffectiveDays),
                LeaveDayWinnerChanges=g.Sum(a=>a.LeaveDayWinnerChanges),LeaveDayFits=g.Sum(a=>a.LeaveDayFits),
                MinimumContextToPriorWeight=g.Min(a=>a.ContextToPriorWeightMinimum),MaximumContextToPriorWeight=g.Max(a=>a.ContextToPriorWeightMaximum)}),
            PrequentialOwnTargetCalibration=calibration,Coverage=coverage,
            ExistingControls=jsonFrozenSummary(frozen),NativeSeconds=watch.Elapsed.TotalSeconds,
            PeakWorkingSetBytes=Process.GetCurrentProcess().PeakWorkingSet64,
            SourceRange=new{input.Start,input.End},AllPeriodsAlreadyExposed=true,
            SameSampleMaximumNotConfidenceBound=true,LeaveDaySensitivityIsNotIndependentQualification=true,
            ParametersChosenFromNewOutcomes=false,ContextKernelChanged=false,
            OriginalCompletedPolicyBooksReplayed=0,PriorRelativeInvestigationReexecuted=false,
            GlobalDrawdownCertified=false,IndependentConfirmation=false,SourceBrokerRequests=0,Orders=0,CloudActivated=false},Json));
        return 0;
    }
    static JsonElement jsonFrozenSummary(string frozen)
    {
        using var doc=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(frozen,"summary.json")));
        return doc.RootElement.GetProperty("CommonBooks").Clone();
    }
}
