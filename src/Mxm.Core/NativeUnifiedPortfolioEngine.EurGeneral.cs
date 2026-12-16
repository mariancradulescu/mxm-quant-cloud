using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Mxm.Core;

public sealed partial class NativeUnifiedPortfolioEngine
{
    public const string EurGeneralProbe = "EUR_GENERAL_PROBE";
    public const string EurGeneralSelect = "EUR_GENERAL_SELECT";
    public const string EurGeneralPooled = "EUR_GENERAL_POOLED";
    public const string EurGeneralCash = "EUR_GENERAL_CASH";
    internal const string EurGeneralSchema = "EUR_GENERAL_V1";
    const int GeneralStateSize = 16;

    bool IsEurGeneral => policy is EurGeneralProbe or EurGeneralSelect or EurGeneralPooled or EurGeneralCash;

    internal Ucp1DecisionSignal[] DescribeEurGeneral(Ucp1MarketFrame market, long at,Ucp1Frame? sharedFrame=null)
    {
        if (market.Quote.At != at || market.EurTickSize is not decimal tick || !Cpe1Usable(market, at))
            return Array.Empty<Ucp1DecisionSignal>();
        NativeIntegratedCandidate[] candidates;
        if(eurDevelopmentProfile is {ComponentProfiles:{ } components} root)
        {
            NativeIntegratedCandidate[] Geometry(NativeEurDevelopmentProfile p)
            {
                NativeSourceForecast? fine=null;
                if(p.UseRecentComplementaryTimeframes&&p.EconomicMechanism==NativeEconomicMechanisms.Activity&&
                    p.PredictiveSignalSource=="ORTHOGONAL_AMPLITUDE"&&sharedFrame?.InformationalTimeframes is { } information&&
                    NativeEconomicMechanisms.Window(market,NativeBarTimeframe.H1,at) is { } h)
                {
                    var selected=NativeComplementaryTimeframes.Predict(information,at).SingleOrDefault(x=>x.Symbol==market.Symbol);
                    if(selected is {SelectedMask:>0,SelectedTimeframes.Length:>0}&&h.Bars[^1].CloseAt==selected.OriginAt&&
                        h.Bars[^1].Close==selected.AnchorPrice)
                        fine=selected.Fit;
                }
                var rows=NativeEconomicMechanisms.Describe(p.EconomicMechanism!,market,at,p.DistributionTargetRanges,sharedFrame,
                    p.EconomicGeometryTimeframe,p.EconomicStopRanges,p.AnchorEconomicGeometryToClosedStructure,
                    p.EconomicStructureLookbackBars,p.ConfirmEconomicEntryOnM5,p.Pav1TransitionBars,p.UseRangeNormalizedPav1,
                    p.PredictiveSignalSource,complementaryOverride:fine);
                if(fine is not null&&rows.Length>0)Count("RECENT_FINE_ACTUAL_GEOMETRY_OCCURRENCE");
                return rows;
            }
            candidates=components.Prepend(root).SelectMany(Geometry).ToArray();
        }
        else if(eurDevelopmentProfile is {CompeteEconomicFamilies:true} joint)
            candidates=NativeEconomicMechanisms.All.Where(x=>x!=NativeEconomicMechanisms.Scored)
                .SelectMany(x=>NativeEconomicMechanisms.Describe(x,market,at,
                    x==NativeEconomicMechanisms.Activity&&joint.CompetitiveV33TargetRanges>0m?joint.CompetitiveV33TargetRanges:joint.DistributionTargetRanges,sharedFrame,
                    joint.EconomicGeometryTimeframe,joint.EconomicStopRanges,joint.AnchorEconomicGeometryToClosedStructure,
                    joint.EconomicStructureLookbackBars,joint.ConfirmEconomicEntryOnM5,
                    signalSource:joint.CompetitiveOpportunitySource is "RANGE_RETEST" or "BOTH"&&x==NativeEconomicMechanisms.Range?"RANGE_RETEST":
                        joint.CompetitiveOpportunitySource is "REPAIR_TURN" or "BOTH"&&x==NativeEconomicMechanisms.Equilibrium?"EQUILIBRIUM_REJECTION":
                        joint.CompetitiveOpportunitySource is "REPAIR_TURN" or "BOTH"&&x==NativeEconomicMechanisms.Intermarket?"INTERMARKET_REPAIR_TURN":null,
                    naturalReverseTarget:joint.CompetitiveReverseNaturalTarget)).ToArray();
        else if(eurDevelopmentProfile is {EconomicMechanism:{ } mechanism} distinct)
            candidates=NativeEconomicMechanisms.Describe(mechanism,market,at,distinct.DistributionTargetRanges,sharedFrame,
                distinct.EconomicGeometryTimeframe,distinct.EconomicStopRanges,distinct.AnchorEconomicGeometryToClosedStructure,
                distinct.EconomicStructureLookbackBars,distinct.ConfirmEconomicEntryOnM5,distinct.Pav1TransitionBars,distinct.UseRangeNormalizedPav1,distinct.PredictiveSignalSource);
        else if(eurDevelopmentProfile is {UseAvailableContext:true} profile)
        {
            if(ObservedWindow(market,NativeBarTimeframe.M5,at) is not { } m5||
                ObservedWindow(market,NativeBarTimeframe.M15,at) is null||
                m5.Bars[^1].CloseAt!=market.M5[^1].CloseAt)
                return Array.Empty<Ucp1DecisionSignal>();
            candidates=NativeGeneralOpportunity.Geometries(market,tick,m5.Bars,
                ObservedWindow(market,NativeBarTimeframe.H1,at)?.Bars??Array.Empty<NativeClosedMarketBar>(),
                profile.DistributionTargetRanges);
        }
        else
        {
            if (NativeClosedMarketContext.CoverageWindows.Where(w => w.Timeframe <= NativeBarTimeframe.H1)
                .Any(w => ObservedWindow(market, w.Timeframe, at) is null))
                return Array.Empty<Ucp1DecisionSignal>();
            candidates=NativeGeneralOpportunity.Describe(market,tick).Select(x=>x.Signal).ToArray();
        }
        if(eurDevelopmentProfile is {IncludeRecoveredEconomicFamilies:true} recovery)
            candidates=candidates.Concat(NativeRecoveredEconomicMechanisms.Describe(market,sharedFrame,at,recovery)).ToArray();
        if(eurDevelopmentProfile is {RequireEconomicBoundaryEdge:true} edge)
            candidates=candidates.Where(g=>
            {
                var q=market.Quote;
                int side=g.Side;
                decimal now=side>0?q.Bid:q.Ask,entry=side>0?q.Ask:q.Bid,units=market.Contract.MinimumUnits;
                if(BoundaryForecast(market,at,side,now,g.Stop,g.Target,edge,"ENTRY") is not { } value)return false;
                if(NativePortfolioFunding.OfferDebit(market,side,units,at,FundingScenarioId,at+value.HorizonMs) is not decimal carry)
                {Count("BOUNDARY_ENTRY_UNFUNDED_FORECAST_HORIZON");return false;}
                if(NativeExecutableEconomics.EstimateNetOrUnknown(q,q,side,units,entry,now,
                    q.LiquidationSlippagePerSide??market.SlippagePerSideQuote) is not decimal immediate)
                {Count("BOUNDARY_ENTRY_EXECUTABLE_PRICE_UNKNOWN");return false;}
                // The configured causal path horizon must cover current round-trip
                // economics. Lifecycle labels and final portfolio still decide.
                return (value.Mean-value.Sem)*units+immediate-carry>0m;
            }).ToArray();
        var general=candidates.Select(geometry =>
        {
            decimal origin = market.M5[^1].Close;
            return new Ucp1DecisionSignal(market.Symbol, geometry.Family, geometry.Side,
                geometry.Volatility, origin, Math.Abs(geometry.Target - origin), geometry.DecisionBar)
            { GeneralGeometry = geometry };
        });
        return (eurDevelopmentProfile is { IncludeRecoveredStructure:true }
            ?general.Concat(Ucp1CausalSignals.Describe(market,at)):general).ToArray();
    }

    static NativeBarWindow? ObservedWindow(Ucp1MarketFrame market, NativeBarTimeframe timeframe, long at)
        => market.ClosedBars is { } context && context.DecisionAt == at
            ? context.Windows.SingleOrDefault(w => w.Timeframe == timeframe && w.Ready &&
                w.Bars.Length >= 2 && w.Bars.All(b => b.CloseAt < at))
            : null;

    static decimal WindowMove(NativeBarWindow window)
    {
        var bars = window.Bars;
        decimal range = bars.Max(b => b.High) - bars.Min(b => b.Low);
        return range > 0m ? (bars[^1].Close - bars[0].Open) / range : 0m;
    }

    static decimal?[] DescribeGeneralState(Ucp1MarketFrame market, Ucp1Frame frame, int side)
    {
        var state = new decimal?[GeneralStateSize];
        int i = 0;
        foreach (var requirement in NativeClosedMarketContext.CoverageWindows)
        {
            var w = ObservedWindow(market, requirement.Timeframe, frame.At);
            if (w is not null)
            {
                state[i] = side * WindowMove(w);
                decimal last = w.Bars[^1].High - w.Bars[^1].Low;
                decimal previous = w.Bars.Take(w.Bars.Length - 1).Average(b => b.High - b.Low);
                if (last + previous > 0m)
                    state[i + 1] = (last - previous) / (last + previous);
            }
            i += 2;
        }

        if (ObservedWindow(market, NativeBarTimeframe.M1, frame.At) is { } minute)
        {
            decimal total = minute.Bars.Sum(b => (decimal)b.TickVolume);
            if (total > 0m)
                state[i] = side * minute.Bars.Sum(b => Math.Sign(b.Close - b.Open) * (decimal)b.TickVolume) / total;
        }
        if (ObservedWindow(market, NativeBarTimeframe.H1, frame.At) is { } hourly && market.OfficialAssetClass is not null)
        {
            var peers = frame.Markets.Where(p => p.Symbol != market.Symbol && p.OfficialAssetClass == market.OfficialAssetClass)
                .Select(p => ObservedWindow(p, NativeBarTimeframe.H1, frame.At)).OfType<NativeBarWindow>()
                .Where(p => p.ExpectedCloseAt == hourly.ExpectedCloseAt).ToArray();
            if (peers.Length > 0)
                state[i + 1] = side * (WindowMove(hourly) - peers.Average(WindowMove)) / 2m;
        }
        return state;
    }

    // Mean closed-bar true range relative to the preceding close; no forming bar.
    // Preserve missingness and avoid treating absolute points across assets as comparable.
    static decimal?[] DescribeRelativeVolatility(Ucp1MarketFrame market,long at)
    {
        return NativeClosedMarketContext.CoverageWindows.Select(r=>
        {
            var w=ObservedWindow(market,r.Timeframe,at);
            if(w is null||w.Bars.Take(w.Bars.Length-1).Any(b=>b.Close<=0m))return (decimal?)null;
            return w.Bars.Skip(1).Select((bar,i)=>
            {
                decimal prior=w.Bars[i].Close;
                return Math.Max(bar.High-bar.Low,Math.Max(Math.Abs(bar.High-prior),Math.Abs(bar.Low-prior)))/prior;
            }).Average();
        }).ToArray();
    }

    // Recover the useful V3.3 closed-bar impulse and relative tick activity
    // without its old categorical thresholds or BPS objective. Each timeframe
    // remains distinct and unavailable windows stay missing.
    internal static decimal?[] DescribeClosedBarActivity(Ucp1MarketFrame market,long at,int side)
    {
        var result=new List<decimal?>(14);
        foreach(var req in NativeClosedMarketContext.CoverageWindows)
        {
            var w=ObservedWindow(market,req.Timeframe,at);
            if(w is null){result.Add(null);result.Add(null);continue;}
            var last=w.Bars[^1];
            var prior=w.Bars[^2];
            decimal range=Math.Max(last.High-last.Low,
                Math.Max(Math.Abs(last.High-prior.Close),Math.Abs(last.Low-prior.Close)));
            decimal priorVolume=w.Bars.Take(w.Bars.Length-1).Average(b=>(decimal)b.TickVolume);
            decimal sum=last.TickVolume+priorVolume;
            result.Add(range>0m?side*(last.Close-prior.Close)/range:null);
            result.Add(sum>0m?(last.TickVolume-priorVolume)/sum:null);
        }
        return result.ToArray();
    }

    static string ProbeKey(NativeEurOpportunity offer)
    {
        var key = FormattableString.Invariant($"{offer.At}|{offer.Symbol}|{offer.Family}|{offer.Side}|{offer.Units:G29}");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
    }

    // The extra charge is positive signed H1 co-movement, measured only on
    // common already-closed intervals. The ordinary stop sum grants no offset
    // for negative correlation or unavailable evidence.
    static decimal SignedHourlyCoMovement(Ucp1MarketFrame a, int sideA, Ucp1MarketFrame b, int sideB, long at)
    {
        var left = ObservedWindow(a, NativeBarTimeframe.H1, at);
        var right = ObservedWindow(b, NativeBarTimeframe.H1, at);
        if (left is null || right is null) return 0m;
        var samples = left.Bars.Join(right.Bars, x => (x.OpenAt, x.CloseAt), x => (x.OpenAt, x.CloseAt),
            (x, y) => (X: sideA * (x.Close - x.Open) / x.Open,
                       Y: sideB * (y.Close - y.Open) / y.Open)).ToArray();
        if (samples.Length < 3) return 0m;
        decimal meanX = samples.Average(x => x.X), meanY = samples.Average(x => x.Y);
        decimal x2 = 0m, y2 = 0m, xy = 0m;
        foreach (var (x, y) in samples)
        {
            decimal dx = x - meanX, dy = y - meanY;
            x2 += dx * dx;
            y2 += dy * dy;
            xy += dx * dy;
        }
        return (xy > 0m && x2 > 0m && y2 > 0m)
            ? (decimal)Math.Min(1d, (double)xy / (Math.Sqrt((double)x2) * Math.Sqrt((double)y2))) : 0m;
    }

    void AllocateGeneralEur(Ucp1Frame frame, LedgerSummary book, NativeFundingCapital capital,
        NativePendingCapitalGate.Commitment[] held, List<NativePendingCapitalGate.Commitment> pending,
        List<EurCandidate> choices, Action<EurCandidate> admit, Action<NativeEurOpportunity,string> trace,
        bool relationalCommon=false)
    {
        var markets = frame.Markets.ToDictionary(x => x.Symbol, StringComparer.Ordinal);
        var relation = new Dictionary<(string,int,string,int),decimal>();
        decimal CoMovement(EurCandidate a, Ucp1MarketFrame b, int side)
        {
            var key = (a.Market.Symbol, a.Signal.Side, b.Symbol, side);
            if (!relation.TryGetValue(key, out decimal value))
            {
                value = SignedHourlyCoMovement(a.Market, a.Signal.Side, b, side, frame.At);
                relation.Add(key, value);
            }
            return value;
        }

        NativePendingCapitalGate.Commitment Reserve(EurCandidate item, string id)
            => new(id, item.Market.Symbol, item.Receipt.Units, item.Market.Quote.MarginPerUnit,
                item.Geometry.InitialRiskEur, item.Signal.Family, true);

        decimal CorrelatedRisk(EurCandidate candidate,IEnumerable<NativePendingCapitalGate.Commitment> commitments,
            string preview="",EurCandidate? first=null)
        {
            decimal extra=0m;
            foreach(var open in commitments)
            {
                if(!markets.TryGetValue(open.Symbol,out var peer))continue;
                int side=open.PositionId==preview?first!.Signal.Side:plans[open.PositionId].Side;
                extra+=CoMovement(candidate,peer,side)*Math.Min(candidate.Geometry.InitialRiskEur,open.ReservedStopRiskEur);
            }
            return extra;
        }

        string? Rejection(EurCandidate candidate, EurCandidate? first = null)
        {
            // Preview an alternative without releasing any held or pending
            // exposure. No volume or risk is reused until an actual close fill.
            const string preview = "GENERAL_PREVIEW";
            var projected = first is null ? new List<NativePendingCapitalGate.Commitment>(pending) :
                pending.Append(Reserve(first, preview)).ToList();
            var gate=AssessEurCandidate(capital,book,held,projected,candidate,
                CorrelatedRisk(candidate,held.Concat(projected),preview,first));
            if (!gate.IsFinanceable) return EurRejectedCapital(gate.Status, book, capital);

            const string next = "GENERAL_NEXT";
            projected.Add(Reserve(candidate, next));
            var quote = candidate.Market.Quote;
            var check = NativePostFillCapitalGuard.Assess(capital.ResearchAdmissionEquityEur, held, projected,
                next, candidate.Signal.Side, quote, candidate.Market.SlippagePerSideQuote,
                candidate.Receipt.NextManagementFundingCeilingEur!.Value, quote.LiquidationSlippagePerSide);
            if (!check.Allowed||check.ProjectedPostFillLiquidationEquityEur is not decimal projectedEquity) return "WAIT_" + check.Reason;
            if(eurDevelopmentProfile?.ReserveMarginForStopRisk==true&&
                !NativePendingCapitalGate.StopAdjustedMarginFits(projectedEquity,
                    check.TotalReservedMarginEur,gate.ReservedRiskAfterEur))return "WAIT_STOP_ADJUSTED_POST_FILL_MARGIN";
            return !OwnerRiskAuthority.StrictlyAboveDrawdownFloor(
                Math.Min(projectedEquity,
                    check.PreFillLiquidationEquityEur-gate.ReservedRiskAfterEur),book.ObservedPeakEur)
                ? "WAIT_DRAWDOWN_RISK_BUDGET" : null;
        }

        if(eurDevelopmentProfile?.UseCompetitiveAsymmetricManagement==true)
        {
            // Same one-hour forecast horizon. A prospective close does not
            // release margin or authorize a replacement fill.
            var heldPaths=new List<(string Id,string Family,NativeEurPayoff Path)>();
            foreach(var exposure in model.Ledger.PositionSnapshot())
            {
                if(!markets.TryGetValue(exposure.Symbol,out var current)||!plans.TryGetValue(exposure.Id,out var prior)||
                    prior.Integrated is not { } geometry||!Cpe1Usable(current,frame.At)||fundingReserves is null||fundingReserves.IsOutstanding(exposure.Id)||
                    HeldFundingDebit(current,exposure,exposure.Units,frame.At,frame.At+3_600_000L) is null)continue;
                if(NativeEconomicMechanisms.AsymmetricPathPayoff(current,frame.At,exposure.Side,exposure.Units,0m,geometry.Stop,geometry.Target) is { } path)
                    heldPaths.Add((exposure.Id,prior.Family,path));
            }
            if(heldPaths.Count>0)
            {
                var alternative=heldPaths.OrderBy(h=>2m*h.Path.GrossMeanEur-h.Path.GrossLowerEur).First();
                decimal upper=2m*alternative.Path.GrossMeanEur-alternative.Path.GrossLowerEur;
                for(int i=0;i<choices.Count;i++)
                {
                    var c=choices[i];var carry=NativePortfolioFunding.OfferDebit(c.Market,c.Signal.Side,c.Receipt.Units,frame.At,FundingScenarioId,frame.At+3_600_000L);
                    if(carry is null)continue;
                    var candidate=NativeEconomicMechanisms.AsymmetricPathPayoff(c.Market,frame.At,c.Signal.Side,c.Receipt.Units,
                        c.Receipt.KnownRoundTripCostEur+carry.Value,c.Geometry.Stop,c.Geometry.Target);
                    if(candidate is null)continue;
                    decimal delta=candidate.NetLowerEur-upper;
                    Count(delta>0m&&candidate.NetLowerEur>0m?"COMPETITIVE_PATH_CANDIDATE_DOMINATES_OBSERVED_HELD":"COMPETITIVE_PATH_NO_ABSOLUTE_DOMINANCE");
                    choices[i]=c with {Receipt=c.Receipt with {HeldPathComparison=new(alternative.Id,alternative.Family,
                        candidate.NetLowerEur,upper,candidate.NetMeanEur,alternative.Path.GrossMeanEur,delta,false)}};
                }
            }
        }
        var productivity=eurDevelopmentProfile?.RealizableSurfaceMode=="MULTI_RELATIVE_ADAPTIVE"&&choices.Count>0?
            NativeEconomicProductivityFeedback.Estimate(NativeEconomicProductivityFeedback.Reconstruct(CompleteModelTrips,ReconciledModelEpisodes,frame.At),frame.At)
                .ToDictionary(x=>(x.Family,x.Side)):null;
        decimal Net(EurCandidate candidate)
        {
            if(relationalCommon)return candidate.Receipt.RelationalPayoff!.NetLowerEur;
            var payoff=candidate.Receipt.Payoff!;
            if(payoff.MultiHorizonSurface is { } horizon)
            {
                // Dimensionless preference from matured funded resource
                // productivity, not a second NET forecast or a hard veto.
                decimal factor=productivity?.GetValueOrDefault((candidate.Signal.Family,candidate.Signal.Side))?.RelativeAllocationFactor??1m;
                return horizon.AllocationUtilityEur*factor;
            }
            if(eurDevelopmentProfile?.LifecycleEstimator=="MATCHED_CONTEXT_PEER"&&payoff.RelativeNetLowerR is decimal relative)
                return Math.Max(0m,payoff.NetLowerEur+Math.Min(0m,relative*candidate.Geometry.InitialRiskEur));
            return payoff.NetLowerEur;
        }
        if(relationalCommon && eurDevelopmentProfile?.RelationalAllocationMode is { } mode)
        {
            var ordered=mode=="ORIGINAL_GREEDY"?choices.OrderBy(x=>ProbeKey(x.Receipt),StringComparer.Ordinal):
                choices.OrderByDescending(Net).ThenBy(x=>ProbeKey(x.Receipt),StringComparer.Ordinal);
            foreach(var item in ordered)
            {
                if(Rejection(item) is { } reason){trace(item.Receipt,reason);continue;}
                if(mode=="PROXY_GREEDY"&&Net(item)<=0m){trace(item.Receipt,"WAIT_RELATIONAL_PROXY_NONPOSITIVE");continue;}
                admit(item);
            }
            return;
        }
        decimal Value(EurCandidate candidate)
        {
            if(eurDevelopmentProfile?.UseAdaptiveAllocation!=true)return Net(candidate);
            var risk=candidate.Geometry.InitialRiskEur+CorrelatedRisk(candidate,held.Concat(pending));
            return Net(candidate)/risk;
        }
        if(relationalCommon||eurDevelopmentProfile?.UseJointMonetaryAllocation==true||eurDevelopmentProfile?.OptimizeTransitionNetVolume==true||
            eurDevelopmentProfile?.CompeteEconomicFamilies==true)
        {
            // Preview whole financeable sets under the same held+pending
            // and post-fill protections. A requested close never frees cash.
            bool Feasible(EurCandidate candidate,IReadOnlyList<EurCandidate> previous)
            {
                var projected=new List<NativePendingCapitalGate.Commitment>(pending);
                var sides=new Dictionary<string,int>(StringComparer.Ordinal);
                for(int i=0;i<previous.Count;i++)
                {
                    string id="JOINT_PREVIEW_"+i;
                    projected.Add(Reserve(previous[i],id));
                    sides.Add(id,previous[i].Signal.Side);
                }
                decimal extra=0m;
                foreach(var exposure in held.Concat(projected))
                {
                    if(!markets.TryGetValue(exposure.Symbol,out var peer))continue;
                    int side=sides.TryGetValue(exposure.PositionId,out int simulated)?simulated:plans[exposure.PositionId].Side;
                    extra+=CoMovement(candidate,peer,side)*Math.Min(candidate.Geometry.InitialRiskEur,exposure.ReservedStopRiskEur);
                }
                var gate=AssessEurCandidate(capital,book,held,projected,candidate,extra);
                if(!gate.IsFinanceable)return false;
                const string next="JOINT_NEXT";
                projected.Add(Reserve(candidate,next));
                var q=candidate.Market.Quote;
                var guard=NativePostFillCapitalGuard.Assess(capital.ResearchAdmissionEquityEur,held,projected,
                    next,candidate.Signal.Side,q,candidate.Market.SlippagePerSideQuote,
                    candidate.Receipt.NextManagementFundingCeilingEur!.Value,q.LiquidationSlippagePerSide);
                return guard.Allowed&&guard.ProjectedPostFillLiquidationEquityEur is decimal projectedEquity&&
                    (eurDevelopmentProfile?.ReserveMarginForStopRisk!=true||
                    NativePendingCapitalGate.StopAdjustedMarginFits(projectedEquity,
                        guard.TotalReservedMarginEur,gate.ReservedRiskAfterEur))&&
                    OwnerRiskAuthority.StrictlyAboveDrawdownFloor(Math.Min(projectedEquity,
                        guard.PreFillLiquidationEquityEur-gate.ReservedRiskAfterEur),book.ObservedPeakEur);
            }
            for(int i=choices.Count-1;i>=0;i--)
                if(Rejection(choices[i]) is { } reason)
                {trace(choices[i].Receipt,reason);choices.RemoveAt(i);}
            if(relationalCommon||eurDevelopmentProfile!.UseResourceFrontierAllocation)
            {
                // Funded path expected shortfall diversifies the search. It is
                // not substituted for the actual reserved risk or deducted
                // from NET a second time. No credit for closing a held trade.
                var frontier=NativeResourceFrontier.Search(choices,x=>x.Market.Symbol,Net,
                    x=>x.Receipt.Units*x.Market.Quote.MarginPerUnit,
                    x=>Math.Max(x.Geometry.InitialRiskEur,Math.Max(0m,-((relationalCommon?x.Receipt.RelationalPayoff:x.Receipt.Payoff)?.ExpectedShortfallEur??0m)))+
                        CorrelatedRisk(x,held.Concat(pending)),Feasible,8);
                // Bounded oracle is diagnostic, not a second NET forecast or
                // release authority. Exhausted budget leaves a rigorous interval.
                var certificate=NativeResourceFrontier.Certify(choices,x=>x.Market.Symbol,Net,Feasible,frontier,128);
                foreach(var item in frontier.Items)
                {
                    if(Rejection(item) is { } reason){trace(item.Receipt,reason);continue;}
                    decimal alternate=frontier.AlternativeWithoutSymbolEur[item.Market.Symbol];
                    admit(item with {Receipt=item.Receipt with {ResourceAllocation=new(
                        frontier.ValueEur,alternate,frontier.ValueEur-alternate,frontier.MarginEur,
                        frontier.RiskProxyEur,frontier.ExploredStates,false){ConditionalAdditiveBounds=certificate.Exclusions[item.Market.Symbol]}}});
                }
                foreach(var item in choices.Where(x=>!frontier.Items.Contains(x)))
                    trace(item.Receipt,"WAIT_RESOURCE_FRONTIER_ALTERNATIVE");
                return;
            }
            // Allocation utility, not a second NET forecast or a risk offset.
            // Identical signed exposures share the same economic move; count
            // their positive forecast only in proportion to new information.
            decimal MarginalValue(IReadOnlyList<EurCandidate> items)
                =>items.Sum(c=>
                {
                    decimal risk=c.Geometry.InitialRiskEur;
                    if(risk<=0m)return 0m;
                    decimal common=CorrelatedRisk(c,held.Concat(pending));
                    common+=items.Where(x=>!ReferenceEquals(x,c)).Sum(x=>CoMovement(c,x.Market,x.Signal.Side)*
                        Math.Min(risk,x.Geometry.InitialRiskEur));
                    return Net(c)/(1m+common/risk);
                });
            var selected=NativeEurMonetaryAllocation.Search(choices,x=>x.Market.Symbol,Net,Feasible,
                eurDevelopmentProfile.JointMonetarySearchWidth>0?eurDevelopmentProfile.JointMonetarySearchWidth:8,
                eurDevelopmentProfile.UseMarginalCoMovementAllocation?MarginalValue:null);
            if(eurDevelopmentProfile.UseMarginalCoMovementAllocation)
                Count(selected.ValueEur<selected.Items.Sum(Net)?"MARGINAL_ALLOCATION_COMMON_EXPOSURE_DISCOUNT":"MARGINAL_ALLOCATION_NO_OBSERVED_REDUNDANCY");
            foreach(var item in selected.Items)
            {
                if(Rejection(item) is { } reason){trace(item.Receipt,reason);continue;}
                admit(item);
            }
            foreach(var item in choices.Where(x=>!selected.Items.Contains(x)))
                trace(item.Receipt,"WAIT_JOINT_MONETARY_ALTERNATIVE");
            return;
        }
        while (choices.Count > 0)
        {
            for (int i = choices.Count - 1; i >= 0; i--)
                if (Rejection(choices[i]) is { } reason)
                {
                    trace(choices[i].Receipt, reason);
                    choices.RemoveAt(i);
                }
            if (choices.Count == 0) break;
            var ordered = choices.OrderByDescending(Value).ToArray();
            var winner = ordered[0];
            decimal best = 0m, displacement = 0m;
            foreach (var item in ordered)
            {
                var competing = ordered.FirstOrDefault(x => x != item);
                var companion = ordered.FirstOrDefault(x => x.Market.Symbol != item.Market.Symbol &&
                    Rejection(x, item) is null);
                decimal attainable = Value(item) + (companion is null ? 0m : Value(companion));
                if (attainable <= best) continue;
                winner = item;
                best = attainable;
                displacement = (competing is null ? 0m : Net(competing)) -
                    (companion is null ? 0m : Net(companion));
            }
            admit(winner with { Receipt = winner.Receipt with { DisplacedAlternativeEur = displacement } });
            choices.Remove(winner);
        }
    }

    NativeModelCloseInstruction? ManageGeneralEur(Ucp1Plan plan, LedgerPosition position,
        Ucp1MarketFrame market, Ucp1Frame frame, NativeFundingCapital? capital, decimal price, decimal displacement,
        out NativeOriginalPrediction? prediction)
    {
        prediction=null;
        var familyProfile=eurDevelopmentProfile?.ComponentFor(plan.Family);
        var geometry = plan.Integrated!;
        var q = market.Quote;
        int side = position.Side;
        decimal residual = side * (geometry.Target - price);
        if(familyProfile?.EconomicMechanism is not null)
        {
            if(residual<=0m)return new("INTEGRATED_MECHANISM_TARGET",position.Units);
            // A remaining-value comparison requires an executable current
            // reference. Global/structural protection has priority in the
            // caller; an existing protective intent is serviced by SIR1.
            if(NativeExecutableEconomics.LiquidationIncrementalOrUnknown(q,side,position.Units,
                position.EntryPrice??plan.Entry,position.SlippagePerSide) is null)
            {Count("EUR_MANAGEMENT_EXECUTABLE_REFERENCE_UNKNOWN");return null;}
            string? management=geometry.SelectedEconomicManagement??familyProfile.EconomicManagement;
            (decimal Mean,decimal Sem,int Count)? consensus=null;
            if(familyProfile.UseMultiscaleBoundaryManagement)
            {
                var fast=NativeEconomicMechanisms.BoundaryDistributionEur(market,frame.At,side,price,geometry.Stop,geometry.Target,
                    "M15",3,2,true,4);
                var slow=NativeEconomicMechanisms.BoundaryDistributionEur(market,frame.At,side,price,geometry.Stop,geometry.Target,
                    "H1",3,2,true,1);
                consensus=NativeEconomicMechanisms.ConsensusBoundary(fast,slow,frame.At);
                Count(consensus.HasValue?"MULTISCALE_MANAGEMENT_BOTH_SUPPORTED":"MULTISCALE_MANAGEMENT_ORIGINAL_FALLBACK");
                if(consensus.HasValue)management=NativeEconomicMechanisms.BoundaryReduce;
            }
            if(familyProfile.CaptureBoundaryInformation is { } captureInfo)
            {
                var slow=NativeEconomicMechanisms.BoundaryDistributionEur(market,frame.At,side,price,geometry.Stop,geometry.Target,
                    "H1",3,2,true,1);
                if(captureInfo=="H1")
                    consensus=slow is {Days:>=2,Count:>=3,HorizonMs:3_600_000L}&&slow.Through<frame.At
                        ?(slow.Mean,slow.Sem,slow.Count):null;
                else
                {
                    var fast=NativeEconomicMechanisms.BoundaryDistributionEur(market,frame.At,side,price,geometry.Stop,geometry.Target,
                        "M15",3,2,true,4);
                    consensus=NativeEconomicMechanisms.ConsensusBoundary(fast,slow,frame.At);
                }
                Count("CAPTURE_INFORMATION_"+captureInfo+"_"+(consensus.HasValue?"SUPPORTED":"ORIGINAL_FALLBACK"));
                // The original CAPTURE_VALUE decision rule remains unchanged.
            }
            if(familyProfile.UseHeldIncrementalValue)
            {
                // Keep native stop and original target checks untouched. This
                // is a separate management ablation; no reserve release or
                // execution is assumed on issuance of the close intent.
                if(fundingReserves is null||fundingReserves.IsOutstanding(position.Id)||position.EntryPrice is not decimal heldEntryPrice)
                {Count("HELD_INCREMENTAL_OUTSTANDING_OR_UNKNOWN");return null;}
                var values=NativeRealizableOpportunitySurface.Remaining(market,frame.At,side,position.Units,heldEntryPrice,
                    q.LiquidationSlippagePerSide??position.SlippagePerSide,geometry.Stop,geometry.Target,
                    familyProfile.DayPenalty,FundingScenarioId,UsesEconomicFundingIdentity?position.Id:null,
                    UsesEconomicFundingIdentity?position.EntryAt:null);
                foreach(var heldHorizonValue in values)
                {
                    Count("HELD_INCREMENTAL_PRICE_SUPPORT/"+heldHorizonValue.Resolution);
                    Count("HELD_INCREMENTAL_FUNDING/"+heldHorizonValue.Resolution+"/"+(heldHorizonValue.FundingDebitCeilingEur.HasValue?"KNOWN":"UNKNOWN"));
                }
                string action=NativeHeldIncrementalValue.Decision(values,frame.At);
                Count("HELD_INCREMENTAL_"+action);Count("HELD_INCREMENTAL_FAMILY/"+plan.Family+"/"+action);
                if(CaptureOriginalMemory&&values.Length>0)
                    prediction=new("HELD_INCREMENTAL_SIGNED_FX_PRICE","REMAINING_VS_LIQUIDATE_NOW",
                        null,null,null,null,null,values.Max(v=>v.Through),null,System.Text.Json.JsonSerializer.Serialize(values));
                if(action=="CLOSE_NEGATIVE_OPTIMISTIC_PRICE_UPPER")
                    return new("INTEGRATED_HELD_INCREMENTAL_PRICE_CLOSE",position.Units);
                return null;
            }
            if(management=="BRACKET")return null;
            if(familyProfile.RealizableSurfaceMode is { } surface)
            {
                // Current liquidation is the zero incremental surfacePayoff reference.
                // Previously paid fees are sunk; future costs remain unknown.
                var surfaceCarry=HeldFundingDebit(market,position,position.Units,frame.At,frame.At+3_600_000L);
                if(surfaceCarry is null){Count("REALIZABLE_SURFACE_MANAGEMENT_UNKNOWN_CEILING");return null;}
                var surfacePayoff=NativeRealizableOpportunitySurface.Estimate(market,frame.At,side,position.Units,geometry.Stop,geometry.Target,
                    0m,surfaceCarry.Value,surface,familyProfile.DayPenalty);
                if(surfacePayoff?.OpportunitySurface is not { } surfaceDistribution){Count("REALIZABLE_SURFACE_MANAGEMENT_UNSUPPORTED");return null;}
                if(CaptureOriginalMemory)prediction=NativeOriginalPrediction.From(surfacePayoff,"REMAINING_VS_LIQUIDATE_NOW");
                // Do not infer the central funding cost. CLOSE uses only the
                // optimistic gross sensitivity, independently of the ceiling.
                if(surfaceDistribution.OptimisticGrossUpperEur<0m)
                {Count("REALIZABLE_SURFACE_MANAGEMENT_CLOSE");return new("INTEGRATED_REALIZABLE_SURFACE_CLOSE",position.Units);}
                Count("REALIZABLE_SURFACE_MANAGEMENT_HOLD");return null;
            }
            if(NativeReconstructibleInnovation.IsSource(familyProfile.PredictiveSignalSource))
            {
                var forecast=frame.ContextualH1Sources is { } sources?
                    NativeReconstructibleInnovation.Forecast(sources,market.Symbol,frame.At,familyProfile.PredictiveSignalSource!):null;
                if(forecast is null){Count("RECONSTRUCTIBLE_REMAINING_MODEL_UNAVAILABLE");return null;}
                if(familyProfile.UseInnovationNetManagement)
                {
                    decimal? innovationCarry=HeldFundingDebit(market,position,position.Units,frame.At,forecast.ValidUntil);
                    if(NativeReconstructibleInnovation.IsRankSource(familyProfile.PredictiveSignalSource))
                    {
                        // Compare current executable liquidation with the conditional bid path;
                        // unknown central funding/exit/opportunity costs remain unknown.
                        var v=NativeInnovationRemainingValue.CompareLiquidation(forecast,frame.At,q.Bid,q.Ask,side,position.Units,q.EurCredit,q.EurDebit,innovationCarry,null);
                        if(v is null){Count("RANK_CONTINUATION_UNAVAILABLE");return null;}
                        decimal optimistic=NativeFundedLedger.ConvertQuote(q,side*position.Units*(forecast.AnchorPrice+
                            (side>0?forecast.EmpiricalUpperPriceChange:forecast.EmpiricalLowerPriceChange)-q.Bid));
                        // Conservative ceiling is NOT the expected financing debit. Close
                        // only on adverse empirical path even before incremental costs.
                        if(v.GrossIncrementEur<0m&&optimistic<0m)
                        {Count("RANK_CONTINUATION_EMPIRICAL_ADVERSE_CLOSE");return new("INTEGRATED_RANK_CONTINUATION_CLOSE",position.Units);}
                        Count("RANK_CONTINUATION_HOLD");return null;
                    }
                    var innovationValue=NativeInnovationRemainingValue.Estimate(forecast,frame.At,q.Bid,side,position.Units,q.EurCredit,q.EurDebit,innovationCarry);
                    if(innovationValue is null){Count("INNOVATION_NET_REMAINING_DEBIT_UNKNOWN");return null;}
                    if(CaptureOriginalMemory)prediction=new("RECONSTRUCTIBLE_CONDITIONAL_NET_REMAINING","REMAINING_VS_LIQUIDATE_NOW",
                        innovationValue.GrossIncrementEur,innovationValue.NetAfterDebitCeilingEur,null,null,null,forecast.OriginAt,
                        forecast.ValidUntil-forecast.OriginAt,null){UncertaintyEur=innovationValue.ResidualDispersionEur};
                    if(innovationValue.NetAfterDebitCeilingEur<=0m)
                    {Count("INNOVATION_NET_REMAINING_NONPOSITIVE_CLOSE");return new("INTEGRATED_INNOVATION_NET_REMAINING_CLOSE",position.Units);}
                    Count("INNOVATION_NET_REMAINING_HOLD");return null;
                }
                decimal innovationRemaining=NativeFundedLedger.ConvertQuote(q,side*position.Units*forecast.MeanPriceChange);
                decimal innovationUncertainty=position.Units*forecast.MeanUncertainty*q.EurDebit;
                if(CaptureOriginalMemory)prediction=new("RECONSTRUCTIBLE_PRICE_REMAINING","REMAINING_VS_LIQUIDATE_NOW",
                    innovationRemaining,null,null,null,null,forecast.Through,3_600_000L,null){UncertaintyEur=innovationUncertainty};
                // Entry costs are sunk. A future financing ceiling is not a guaranteed cost.
                // Legacy mean plus SEM heuristic; not a predictive upper bound and not remaining NET.
                if(innovationRemaining+innovationUncertainty<0m)
                {Count("RECONSTRUCTIBLE_REMAINING_NEGATIVE_UPPER_CLOSE");return new("INTEGRATED_RECONSTRUCTIBLE_REMAINING_CLOSE",position.Units);}
                Count("RECONSTRUCTIBLE_REMAINING_HOLD");return null;
            }
            if(management=="BRACKET")return null;
            if(familyProfile.UseCompetitiveAsymmetricManagement&&fundingReserves is not null&&!fundingReserves.IsOutstanding(position.Id)&&
                HeldFundingDebit(market,position,position.Units,frame.At,frame.At+3_600_000L) is not null&&
                NativeEconomicMechanisms.AsymmetricPathPayoff(market,frame.At,side,position.Units,0m,geometry.Stop,geometry.Target) is { } commonPath)
            {
                if(CaptureOriginalMemory)prediction=NativeOriginalPrediction.From(commonPath,"REMAINING_VS_LIQUIDATE_NOW");
                // A winner is not closed solely for having a positive P/L.
                if(2m*commonPath.GrossMeanEur-commonPath.GrossLowerEur<0m)
                {Count("COMPETITIVE_ASYMMETRIC_FULL_CLOSE");return new("INTEGRATED_COMPETITIVE_ASYMMETRIC_CLOSE",position.Units);}
                Count("COMPETITIVE_ASYMMETRIC_HOLD");return null;
            }
            if(management==NativeEconomicMechanisms.AsymmetricPathHold)
            {
                if(fundingReserves is null||fundingReserves.IsOutstanding(position.Id)||
                    HeldFundingDebit(market,position,position.Units,frame.At,frame.At+3_600_000L) is null)return null;
                var path=NativeEconomicMechanisms.AsymmetricPathPayoff(market,frame.At,side,position.Units,0m,geometry.Stop,geometry.Target);
                if(path is null){Count("ASYMMETRIC_HOLD_UNSUPPORTED");return null;}
                if(CaptureOriginalMemory)prediction=NativeOriginalPrediction.From(path,"REMAINING_VS_LIQUIDATE_NOW");
                // Compare prospective movement against liquidation now. Entry
                // fees are sunk; a carry ceiling is not a guaranteed debit.
                if(2m*path.GrossMeanEur-path.GrossLowerEur<0m)
                {Count("ASYMMETRIC_FULL_CLOSE_NEGATIVE_UPPER");return new("INTEGRATED_ASYMMETRIC_FULL_CLOSE",position.Units);}
                Count("ASYMMETRIC_HOLD_UPSIDE_NOT_DOMINATED");return null;
            }
            if(management==NativeEconomicMechanisms.MarginalHoldClose)
            {
                // Compare HOLD to current executable liquidation over each
                // available closed-bar horizon. No forced horizon exit, no
                // repeat charge for entry fees, no fabricated future credit.
                var estimates=new[]{"M15","H1"}.Select(tf=>NativeEconomicMechanisms.BoundaryDistributionEur(
                    market,frame.At,side,price,geometry.Stop,geometry.Target,tf,minimumSamples:3,minimumDays:2)).OfType<NativeEconomicMechanisms.BoundaryEstimate>().ToArray();
                if(estimates.Length==0){Count("MARGINAL_HOLD_NO_PATH_SUPPORT");return null;}
                if(CaptureOriginalMemory)prediction=new("MARGINAL_MULTIHORIZON","REMAINING_VS_LIQUIDATE_NOW",
                    null,null,null,null,null,estimates.Max(v=>v.Through),null,System.Text.Json.JsonSerializer.Serialize(estimates));
                if(estimates.Any(v=>HeldFundingDebit(market,position,position.Units,frame.At,
                    frame.At+v.HorizonMs) is null)){Count("MARGINAL_HOLD_UNKNOWN_FUNDING");return null;}
                if(fundingReserves is null||fundingReserves.IsOutstanding(position.Id))return null;
                // A debit ceiling is not an actual future charge. Demand
                // negative price continuation even before subtracting it.
                if(estimates.All(v=>v.Mean+v.Sem<0m))
                {Count("MARGINAL_FULL_CLOSE_NEGATIVE_UPPER");return new("INTEGRATED_MECHANISM_MARGINAL_FULL_CLOSE",position.Units);}
                Count("MARGINAL_HOLD_NOT_DOMINATED");return null;
            }
            bool boundary=consensus.HasValue||management is NativeEconomicMechanisms.BoundaryValue or NativeEconomicMechanisms.BoundaryReduce;
            string? tf=familyProfile.EconomicManagementTimeframe??familyProfile.EconomicGeometryTimeframe;
            var projected=boundary&&!consensus.HasValue?BoundaryForecast(market,frame.At,side,price,geometry.Stop,geometry.Target,familyProfile,"MANAGEMENT"):null;
            bool distribution=familyProfile.UsePathDistributionManagement;
            (decimal Mean,decimal Sem,int Count)? estimate=consensus??(distribution?
                NativeDistributionLifecycle.Continuation(market,frame.At,side):boundary?
                projected is null?null:(projected.Mean,projected.Sem,projected.Count):
                familyProfile.UseNormalizedManagement?NativeEconomicMechanisms.NormalizedContinuation(market,frame.At,tf,familyProfile.Pav1TransitionBars):
                NativeEconomicMechanisms.Continuation(market,frame.At,tf,familyProfile.Pav1TransitionBars));
            if(familyProfile.UseNormalizedManagement)
                Count("PAV1_STAGE_MANAGEMENT_"+tf+"_"+(estimate is null?"UNSUPPORTED":"SUPPORTED"));
            decimal? debit=HeldFundingDebit(market,position,position.Units,frame.At,
                distribution||consensus.HasValue?frame.At+3_600_000L:projected is null?0:frame.At+projected.HorizonMs);
            if(boundary&&debit is null)Count("BOUNDARY_MANAGEMENT_UNFUNDED_FORECAST_HORIZON");
            if(debit is null||estimate is not { } transition)return null;
            // Preserve the original decimal operation order for all frozen
            // management policies. Only the new boundary mode is in EUR/unit.
            decimal change=side*transition.Mean*position.Units;
            decimal grossValue=boundary?transition.Mean*position.Units:change*(change>=0m?q.EurCredit:q.EurDebit);
            decimal value=grossValue-debit.Value;
            decimal uncertainty=boundary?transition.Sem*position.Units:transition.Sem*position.Units*q.EurDebit;
            if(CaptureOriginalMemory)prediction=new("MANAGEMENT/"+management,"REMAINING_VS_LIQUIDATE_NOW",
                grossValue,value,null,null,null,projected?.Through,projected?.HorizonMs,null){UncertaintyEur=uncertainty};
            decimal uncertaintyEur=boundary?transition.Sem:transition.Sem*q.EurDebit;
            if(management is NativeEconomicMechanisms.MonetaryReduce or NativeEconomicMechanisms.BoundaryReduce)
            {
                // Do not use differences of funding ceilings as a guaranteed
                // monetary saving. First compare actual common-book constraints.
                decimal best=0m,closeUnits=0m;
                if(!geometry.Reduced&&fundingReserves is not null&&!fundingReserves.IsOutstanding(position.Id)&&
                    capital?.ResearchAdmissionEquityEur is decimal equity&&equity>0m&&capital.HeldMarginEur.HasValue&&
                    !model.Ledger.PendingSnapshot().Any(x=>x.Kind=="REQUEST_CLOSE"))
                {
                    var commitments=Cpe1Commitments(false,frame).Concat(Cpe1Commitments(true,frame)).ToArray();
                    var own=commitments.SingleOrDefault(x=>x.PositionId==position.Id);
                    if(own is not null&&own.Units==position.Units)
                    {
                        decimal otherMargin=commitments.Where(x=>x.PositionId!=position.Id).Sum(x=>x.MarginEur);
                        decimal otherRisk=commitments.Where(x=>x.PositionId!=position.Id).Sum(x=>x.ReservedStopRiskEur);
                        decimal floor=model.Ledger.Summary(frame.At).ObservedPeakEur*(1m-OwnerRiskAuthority.MaximumSystemDrawdown);
                        var offers=market.FundingOffers??Array.Empty<NativeFundingOfferEvidence>();
                        long? Horizon(decimal units)
                        {
                            var rows=offers.Where(f=>f.ScenarioId==FundingScenarioId&&f.Symbol==market.Symbol&&
                                f.Side==side&&f.Units==units&&f.AvailableAt>0&&f.AvailableAt<=frame.At&&
                                f.EffectiveFrom>0&&f.EffectiveFrom<=frame.At).Take(2).ToArray();
                            return rows.Length==1?rows[0].NextScheduledManagementAt:null;
                        }
                        long? fullHorizon=Horizon(position.Units);
                        decimal meanPerUnit=boundary?transition.Mean:Math.Min(side*transition.Mean,residual);
                        if(!boundary)meanPerUnit*=meanPerUnit>=0m?q.EurCredit:q.EurDebit;
                        decimal fullFee=Fee(q,position.Units,-side);
                        decimal slip=q.LiquidationSlippagePerSide??position.SlippagePerSide;
                        decimal stopDistance=Math.Max(0m,side*(price-geometry.Stop))+slip+geometry.GapReservePerUnitQuote;
                        decimal riskPerUnit=stopDistance*q.EurDebit;
                        decimal fullRisk=Math.Max(own.ReservedStopRiskEur,riskPerUnit*position.Units+fullFee+debit.Value);
                        foreach(decimal retainedUnits in offers.Select(f=>f.Units).Distinct().OrderBy(u=>u))
                        {
                            if(retainedUnits<=0m||retainedUnits>=position.Units||fullHorizon is null||
                                Horizon(retainedUnits)!=fullHorizon||EurMargin(market,side,retainedUnits,frame.At) is null)continue;
                            decimal close=position.Units-retainedUnits;
                            var remainderDebit=HeldFundingDebit(market,position,retainedUnits,frame.At,
                                consensus.HasValue?frame.At+3_600_000L:projected is null?0:frame.At+projected.HorizonMs);
                            if(remainderDebit is not decimal residualDebit)continue;
                            decimal residualFee=Fee(q,retainedUnits,-side);
                            // The common ledger releases booked risk proportionally.
                            // Do not accept a residual that exceeds that reserve.
                            decimal residualRisk=riskPerUnit*retainedUnits+residualFee+residualDebit;
                            decimal reservedResidual=own.ReservedStopRiskEur*retainedUnits/position.Units;
                            if(residualRisk>reservedResidual)continue;
                            var advantage=NativeEconomicMechanisms.ConstrainedReductionValue(position.Units,close,
                                market.Contract.MinimumUnits,market.Contract.MaximumUnits,market.Contract.VolumeStepUnits,
                                meanPerUnit,uncertaintyEur,residualDebit,fullFee,
                                Fee(q,close,-side),residualFee,equity,floor,otherMargin,otherRisk,own.MarginPerUnit,
                                fullRisk,reservedResidual);
                            if(advantage is decimal candidate&&candidate>best){best=candidate;closeUnits=close;}
                        }
                    }
                }
                if(closeUnits>0m)
                {
                    Count("EUR_MONETARY_REDUCE_FEASIBLE_POSITIVE_RESIDUAL");
                    return new(NativeSimulatedCloseLifecycle.AdaptiveContinuationReduction,closeUnits);
                }
                Count("EUR_MONETARY_REDUCE_NO_EVIDENCED_DOMINANCE");
                // For the new envelope, a funding ceiling is not a guaranteed
                // debit: require negative gross upper continuation for CLOSE.
                bool closeDominates=consensus.HasValue?value+uncertainty+debit.Value<0m:value+uncertainty<0m;
                if(consensus.HasValue)Count(closeDominates?"MULTISCALE_MANAGEMENT_CLOSE":"MULTISCALE_MANAGEMENT_HOLD");
                return closeDominates?new("INTEGRATED_MECHANISM_NEGATIVE_CONTINUATION",position.Units):null;
            }
            if(value+uncertainty<0m)
            {
                if(familyProfile.CaptureBoundaryInformation is not null)Count("CAPTURE_INFORMATION_NEGATIVE_UPPER_CLOSE");
                return new("INTEGRATED_MECHANISM_NEGATIVE_CONTINUATION",position.Units);
            }
            if((management=="CAPTURE_VALUE"||management==NativeEconomicMechanisms.BoundaryValue)&&position.EntryQuote is { } entry&&
                position.EntryPrice is decimal entryPrice)
            {
                // Immediate executable liquidation is the alternative to HOLD.
                // No future MFE is referenced and already paid entry costs are sunk.
                decimal? now=NativeExecutableEconomics.EstimateNetOrUnknown(entry,q,side,position.Units,
                    entryPrice,price,q.LiquidationSlippagePerSide??position.SlippagePerSide)+position.FinancingRemaining;
                if(now>0m&&value<=0m&&fundingReserves is not null&&!fundingReserves.IsOutstanding(position.Id))
                {
                    if(familyProfile.CaptureBoundaryInformation is not null)Count("CAPTURE_INFORMATION_PROFIT_CAPTURE_CLOSE");
                    return new("INTEGRATED_MECHANISM_CAPTURE_NONPOSITIVE_CONTINUATION",position.Units);
                }
            }
            if(familyProfile.CaptureBoundaryInformation is not null)Count("CAPTURE_INFORMATION_HOLD");
            if(boundary)return null; // no arbitrary minimum-lot reduction without portfolio dominance
            decimal minimum=market.Contract.MinimumUnits,volumeStep=market.Contract.VolumeStepUnits;
            decimal rest=position.Units-minimum;
            return value<0m&&!geometry.Reduced&&minimum>0m&&volumeStep>0m&&rest>=minimum&&(rest-minimum)%volumeStep==0m
                ?new(NativeSimulatedCloseLifecycle.AdaptiveContinuationReduction,minimum):null;
        }
        if (residual <= 0m)
            return ManageFundedTarget(plan, position, market, price, displacement);

        // Compare the remaining target with immediate liquidation; entry fees
        // and already earned P&L are sunk. No assumed fill or unknown carry.
        decimal? carry = HeldFundingDebit(market,position,position.Units,frame.At);
        decimal? remaining = residual * position.Units * q.EurCredit - carry;
        if(eurDevelopmentProfile?.UseAdaptiveManagement==true&&remaining is decimal upside&&displacement<0m&&
            ObservedWindow(market,NativeBarTimeframe.H1,frame.At) is { } hourly&&
            side*(hourly.Bars[^1].Close-hourly.Bars[0].Open)<0m)
        {
            // Value of continuing is measured against liquidation now. Entry
            // fees are sunk. Use executable liquidation costs at each boundary.
            decimal slip=q.LiquidationSlippagePerSide??position.SlippagePerSide;
            decimal? stop=NativeExecutableEconomics.ExecutableExitPriceOrUnknown(geometry.Stop,side,slip);
            decimal? current=NativeExecutableEconomics.ExecutableExitPriceOrUnknown(price,side,slip);
            decimal? downside=side*(current-stop)*position.Units*q.EurDebit+carry!.Value;
            // Do not return here: independent thesis/margin protection below
            // remains eligible even when economic comparison is unsupported.
            if(downside>0m&&upside<downside)
            {
                decimal lot=market.Contract.MinimumUnits,volumeStep=market.Contract.VolumeStepUnits;
                decimal rest=position.Units-lot;
                bool canReduce=!geometry.Reduced&&upside>0m&&lot>0m&&volumeStep>0m&&rest>=lot&&(rest-lot)%volumeStep==0m;
                return new(canReduce?NativeSimulatedCloseLifecycle.AdaptiveContinuationReduction:
                    NativeSimulatedCloseLifecycle.AdaptiveContinuationClose,canReduce?lot:position.Units);
            }
        }
        if (displacement < 0m && (remaining is <= 0m || side * (market.M15[^1].Close - plan.Equilibrium) <= 0m))
            return new("INTEGRATED_EUR_GENERAL_THESIS_LOST_VALUE", position.Units);

        if (capital?.ResearchAdmissionEquityEur is not > 0m || capital.HeldMarginEur is null ||
            capital.HeldMarginEur + capital.PendingOpenMarginEur <=
                capital.ResearchAdmissionEquityEur * NativePendingCapitalGate.MaximumMarginFraction ||
            displacement > 0m || model.Ledger.PendingSnapshot().Any(x => x.Kind == "REQUEST_CLOSE"))
            return null;

        decimal min = market.Contract.MinimumUnits, step = market.Contract.VolumeStepUnits;
        decimal remainingUnits = position.Units - min;
        return min > 0m && step > 0m && remainingUnits >= min && (remainingUnits - min) % step == 0m
            ? new(NativeSimulatedCloseLifecycle.MarginReduction, min)
            : new("INTEGRATED_EUR_GENERAL_MARGIN_PRESSURE", position.Units);
    }
    internal bool UsesEconomicFundingIdentity=>eurDevelopmentProfile?.UseEconomicFundingIdentity==true;
    decimal? HeldFundingDebit(Ucp1MarketFrame m,LedgerPosition position,decimal units,long at,long through=0)
        =>UsesEconomicFundingIdentity?
            NativePortfolioFunding.EconomicOfferDebit(m,position.Side,units,at,FundingScenarioId,through,position.Id,position.EntryAt):
            NativePortfolioFunding.OfferDebit(m,position.Side,units,at,FundingScenarioId,through);
}
