using System.Security.Cryptography;
using System.Text.Json;
namespace Mxm.Core;

public sealed record NativeAutonomousCandidate(string Identity,string Symbol,string Family,int Side,long DecisionAt,
    decimal Stop,decimal Target,decimal MinimumUnits,decimal MarginEstimateEur,decimal PlannedRiskEur,
    decimal PlannedRewardEur,decimal ImmediateRoundTripEur,string Status)
{
    public string RestartDecision {get;init;}="WAIT";
    public bool CanConsiderNewExposure {get;init;}
    public string? ConditionalPriceSource {get;init;}
    public decimal? ConditionalGrossLowerEur {get;init;}
    // Price proxy excludes execution friction. This distinct value is signed
    // conversion after projected spread/slippage and before commissions/carry.
    // Neither field certifies future execution or realized monetary return.
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public decimal? ConditionalExecutableGrossLowerEur {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeFxProjectionComparison? ConditionalExecutableFxMapping {get;init;}
    public decimal? ConditionalNetLowerAfterFundingCeilingEur {get;init;}
    public decimal? FundingDebitCeilingEur {get;init;}
    public string? ConditionalFundingScenarioId {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeOperationalFundingAuthority? OperationalFundingAuthority {get;init;}
}
public sealed record NativeAutonomousGeometryConfiguration(decimal TargetRanges,string Provenance)
{
    public static NativeAutonomousGeometryConfiguration ResearchIllustration=>new(2.5m,"INHERITED_UNQUALIFIED_RESEARCH_GEOMETRY_NOT_UNIVERSAL_POLICY");
}
// Witness of the actual Held trade side, independent of FX, fee, margin or
// a remaining-value forecast. A witnessed stop is not a broker fill.
public sealed record NativeHeldTradeSideObservation(string PositionId,string Symbol,int Side,long At,
    decimal? Bid,long BidAt,bool BidComplete,decimal? Ask,long AskAt,bool AskComplete,bool ClosePermitted);
public sealed record NativeHeldStopReview(string PositionId,string RequiredSide,long At,long? ObservedAt,
    bool RequiredSideKnown,bool? StopReached,bool ClosePermitted,string ConditionalAction)
{
    public bool ExecutionCertified=>false;
    public bool CapitalReleased=>false;
    public bool OrdersEnabled=>false;
}
public sealed record NativeAutonomousPositionValue(string Id,string Symbol,decimal NativeNetEur,
    decimal? StopDistanceEur,decimal? TargetDistanceEur,string RemainingValueStatus)
{
    public decimal? ConditionalRemainingGrossEur {get;init;}
    public decimal? MeanUncertaintyEur {get;init;}
    public long? ForecastThrough {get;init;}
    public NativeHeldHorizonValue[]? ConditionalHeldHorizons {get;init;}
    public string? ConditionalHeldDecision {get;init;}
    public string? ConditionalHeldFundingScenarioId {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NativeHeldStopReview? TradeSideProtection {get;init;}
}
public sealed record NativeAutonomousEconomicReport(long At,int Markets,int ReadyWindows,string[] Families,
    NativeAutonomousCandidate[] Candidates,NativeAutonomousPositionValue[] Positions,
    NativeInterruptionInventory Interruption,string[] Unknowns,bool OrdersEnabled=false)
{
    public NativeBrokerMonetaryStatistics? NativeExecutedLearning {get;init;}
    public NativeInnovationForecast[] ReconstructedPriceModels {get;init;}=Array.Empty<NativeInnovationForecast>();
    public NativeAutonomousGeometryConfiguration? GeometryConfiguration {get;init;}
    public NativeComplementaryTimeframePrediction[]? ComplementaryTimeframePredictions {get;init;}
    public string NativeFeedbackAuthority {get;init;}="ORIGINAL_RISK_AND_PREDICTION_NOT_RECONSTRUCTED_NO_MONETARY_RECALIBRATION";
    public NativeRestartDecisionGate? RestartGate {get;init;}
    public string SnapshotIdentitySha256 {get;init;}="";
    public string EconomicContextIdentitySha256 {get;init;}="";
    public string DecisionIdentitySha256 {get;init;}="";
}

// Progressive reuse of the existing economic source and execution accounting.
// No fresh EUR300 simulation is substituted for the recovered broker account.
// Geometry reward is NOT an expected monetary return or an adaptive forecast.
public static class NativeAutonomousEconomicContext
{
    static string Hash(object x)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(x))).ToLowerInvariant();
    public static NativeAutonomousEconomicReport Rebuild(NativeRecoverySnapshot account,Ucp1Frame frame,NativeAutonomousGeometryConfiguration? geometry=null,NativeRestartExposureReport? exposure=null,Ucp1MarketFrame[]? heldManagementMarkets=null,
        NativeHeldTradeSideObservation[]? heldTradeSides=null)
    {
        if(account.Currency!="EUR"||frame.At<account.At||frame.Markets.Any(x=>x.Quote.At!=frame.At)||
           frame.Markets.Select(x=>x.Symbol).Distinct(StringComparer.Ordinal).Count()!=frame.Markets.Length)
            throw new ArgumentException("AUTONOMOUS_ECONOMIC_SNAPSHOT_NOT_CAUSAL");
        var heldMarks=frame.ConditionalHoldingValuations??Array.Empty<LedgerQuote>();
        if(heldMarks.Any(q=>q.At!=frame.At||q.Bid<=0m||q.Ask<q.Bid||q.EurCredit<=0m||q.EurDebit<=0m||
            frame.Markets.Any(m=>m.Symbol==q.Symbol)||!account.Positions.Any(p=>p.Symbol==q.Symbol))||
            heldMarks.Select(q=>q.Symbol).Distinct(StringComparer.Ordinal).Count()!=heldMarks.Length)
            throw new ArgumentException("AUTONOMOUS_HELD_VALUATION_IDENTITY");
        // Separate Held-only monetary context from new-entry capital authority.
        // This is observation only, never an executable order or a competitor.
        var heldMarkets=(heldManagementMarkets??Array.Empty<Ucp1MarketFrame>())
            .OrderBy(m=>m.Symbol,StringComparer.Ordinal).ToArray();
        if(heldMarkets.Any(m=>m.Quote.At!=frame.At||m.Quote.Symbol!=m.Symbol||m.Contract.Symbol!=m.Symbol||
            m.Contract.ObservedAtUtcMs!=frame.At||!m.Quote.HasExecutableMonetaryOperands()||m.Quote.MarginPerUnit!=0m||
            frame.Markets.Any(x=>x.Symbol==m.Symbol)||heldMarks.Any(q=>q.Symbol==m.Symbol)||
            !account.Positions.Any(p=>p.Symbol==m.Symbol))||
            heldMarkets.Select(m=>m.Symbol).Distinct(StringComparer.Ordinal).Count()!=heldMarkets.Length)
            throw new ArgumentException("AUTONOMOUS_HELD_MANAGEMENT_IDENTITY");
        var tradeSides=(heldTradeSides??Array.Empty<NativeHeldTradeSideObservation>())
            .OrderBy(x=>x.PositionId,StringComparer.Ordinal).ToArray();
        if(tradeSides.Select(x=>x.PositionId).Distinct(StringComparer.Ordinal).Count()!=tradeSides.Length||
            tradeSides.Any(x=>x.At!=frame.At||x.Side is not (1 or -1)||
                !account.Positions.Any(p=>p.Id==x.PositionId&&p.Symbol==x.Symbol&&p.Side==x.Side)))
            throw new ArgumentException("AUTONOMOUS_HELD_TRADE_SIDE_IDENTITY");
        // Market acquisition order has no economic semantics. Canonicalize it
        // before binding the exact frame, preserving existing restart parity.
        var complementary=frame.InformationalTimeframes is null?null:NativeComplementaryTimeframes.Predict(frame.InformationalTimeframes,frame.At);
        frame=frame with {Markets=frame.Markets.OrderBy(m=>m.Symbol,StringComparer.Ordinal).ToArray(),
            ContextualH1Sources=frame.ContextualH1Sources?.OrderBy(m=>m.Symbol,StringComparer.Ordinal).ToArray(),
            ConditionalHoldingValuations=frame.ConditionalHoldingValuations?.OrderBy(q=>q.Symbol,StringComparer.Ordinal).ToArray(),
            InformationalTimeframes=frame.InformationalTimeframes?.OrderBy(s=>s.Symbol,StringComparer.Ordinal).ThenBy(s=>s.Timeframe).ToArray()};
        var gate=NativeRestartExposureReconciliation.DecisionGate(account,exposure);
        geometry??=NativeAutonomousGeometryConfiguration.ResearchIllustration;
        if(geometry.TargetRanges<=0m||string.IsNullOrWhiteSpace(geometry.Provenance))throw new ArgumentException("GEOMETRY_CONFIGURATION");
        string snapshot=NativeAutonomousRecovery.SnapshotIdentitySha256(account);
        string context=tradeSides.Length>0?
            Hash(new{Version="NATIVE_ECONOMIC_CONTEXT_3_HELD_TRADE_SIDE",Snapshot=snapshot,Frame=frame,Geometry=geometry,
                Reconciliation=exposure,HeldManagementMarkets=heldMarkets,HeldTradeSides=tradeSides}):
            heldMarkets.Length==0?
            Hash(new{Version="NATIVE_ECONOMIC_CONTEXT_1",Snapshot=snapshot,Frame=frame,Geometry=geometry,Reconciliation=exposure}):
            Hash(new{Version="NATIVE_ECONOMIC_CONTEXT_2_HELD_ONLY",Snapshot=snapshot,Frame=frame,Geometry=geometry,
                Reconciliation=exposure,HeldManagementMarkets=heldMarkets});
        var models=(frame.ContextualH1Sources??Array.Empty<NativeSourceSeries>()).SelectMany(m=>
            (string.IsNullOrWhiteSpace(m.AssetClass)?new[]{NativeReconstructibleInnovation.Peer,NativeReconstructibleInnovation.Shock}:
                new[]{NativeReconstructibleInnovation.Peer,NativeReconstructibleInnovation.Shock,NativeReconstructibleInnovation.RankTransition}).Select(source=>
                NativeReconstructibleInnovation.Forecast(frame.ContextualH1Sources!,m.Symbol,frame.At,source)))
            .OfType<NativeInnovationForecast>().Where(f=>NativeReconstructibleInnovation.IsFresh(f,frame.At)).ToArray();
        var bySymbol=complementary?.ToDictionary(x=>x.Symbol,StringComparer.Ordinal);
        var learned=NativeBrokerMonetaryLearning.Rebuild(account);
        var candidates=new List<NativeAutonomousCandidate>();
        foreach(var m in frame.Markets.OrderBy(x=>x.Symbol,StringComparer.Ordinal))
        {
            if(m.ClosedBars?.DecisionAt!=frame.At||m.Contract.MinimumUnits<=0m)continue;
            var information=frame.InformationalTimeframes?.Where(s=>s.Symbol==m.Symbol).ToArray();
            foreach(string family in NativeEconomicMechanisms.All.Where(x=>x!=NativeEconomicMechanisms.Scored))
            {
            var h=NativeEconomicMechanisms.Window(m,NativeBarTimeframe.H1,frame.At);
            var selected=bySymbol?.GetValueOrDefault(m.Symbol);
            bool useComplementary=selected is {SelectedMask:>0,SelectedTimeframes.Length:>0}&&family is (NativeEconomicMechanisms.Range or NativeEconomicMechanisms.Activity)&&
                h is not null&&h.Bars[^1].CloseAt==selected.OriginAt&&h.Bars[^1].Close==selected.AnchorPrice;
            foreach(var g in NativeEconomicMechanisms.Describe(family,m,frame.At,geometry.TargetRanges,frame,
                signalSource:useComplementary?"ORTHOGONAL_AMPLITUDE":null,complementaryOverride:useComplementary?selected!.Fit:null))
            {
                decimal u=m.Contract.MinimumUnits;
                decimal exitSlip=m.Quote.LiquidationSlippagePerSide??m.SlippagePerSideQuote;
                if(NativeExecutableEconomics.BracketOrUnknown(m.Quote,g.Side,u,g.Stop,g.Target,
                    m.SlippagePerSideQuote,exitSlip) is not { } bracket||
                    NativeExecutableEconomics.EstimateNetOrUnknown(m.Quote,m.Quote,g.Side,u,
                        bracket.Entry,g.Side>0?m.Quote.Bid:m.Quote.Ask,exitSlip) is not decimal immediate)
                    continue;
                var fundingAuthority=NativePortfolioFunding.OperationalOfferDebit(m,g.Side,u,frame.At,frame.At+3_600_000L);
                var carry=fundingAuthority.Debit;var fundingScenario=fundingAuthority.ScenarioId;
                // One common path population and signed FX projection. Carry
                // is a separate authority; zero is used internally only to
                // isolate the pre-carry price/fee mapping. No unknown NET.
                var mapping=NativeExecutableFxProjection.FromQuote(m.Quote,g.Side,u,m.SlippagePerSideQuote,exitSlip);
                var price=NativeRealizableOpportunitySurface.Estimate(m,frame.At,g.Side,u,g.Stop,g.Target,
                    mapping.StationaryDebitEur,carry??0m,"CONTEXT",1m,execution:mapping,information:information);
                decimal? executableGross=price?.FxProjection is null?null:
                    price.NetLowerEur+mapping.SeparateFeesEur+(carry??0m);
                decimal? funded=carry.HasValue&&price?.FxProjection is not null?price.NetLowerEur:null;
                candidates.Add(new(Hash(new {Version="NATIVE_COMMON_GEOMETRY_1",account.AccountBinding,
                    m.Symbol,g.Family,g.Side,g.DecisionBar,g.Stop,g.Target,Units=u}),m.Symbol,g.Family,g.Side,
                    g.DecisionBar,g.Stop,g.Target,u,m.Quote.MarginPerUnit*u,bracket.RiskEur,bracket.RewardEur,immediate,
                    "SHARED_CORE_GEOMETRY_CURRENT_CONTRACT_PLANNING_EXPECTATION_AND_CARRY_UNPROVEN")
                    {RestartDecision=gate.Decision,CanConsiderNewExposure=gate.CanConsiderNewExposure,
                     ConditionalPriceSource=useComplementary?"PAIRED_MULTIFRAME_AMPLITUDE":null,ConditionalGrossLowerEur=price?.GrossLowerEur,
                     ConditionalExecutableGrossLowerEur=executableGross,
                     ConditionalExecutableFxMapping=carry.HasValue?price?.FxProjection:null,
                     ConditionalNetLowerAfterFundingCeilingEur=funded,FundingDebitCeilingEur=carry,ConditionalFundingScenarioId=fundingScenario,OperationalFundingAuthority=fundingAuthority});
            }
            }
        }
        var values=account.Positions.Select(p=>
        {
            var market=frame.Markets.SingleOrDefault(x=>x.Symbol==p.Symbol)??
                heldMarkets.SingleOrDefault(x=>x.Symbol==p.Symbol);
            var q=market?.Quote??frame.ConditionalHoldingValuations?.SingleOrDefault(x=>x.Symbol==p.Symbol);
            decimal? Delta(decimal? destination)
            {
                if(q is null||destination is not decimal px)return null;
                decimal now=p.Side>0?q.Bid:q.Ask;
                return NativeFundedLedger.ConvertQuote(q,p.Side*p.Units*(px-now));
            }
            var forecast=models.SingleOrDefault(f=>f.Symbol==p.Symbol&&f.Source==NativeReconstructibleInnovation.Peer);
            var held=market is not null&&p.StopLoss is decimal stop&&p.TakeProfit is decimal target?
                NativeRealizableOpportunitySurface.Remaining(market,frame.At,p.Side,p.Units,p.EntryPrice,market.SlippagePerSideQuote,stop,target,1m,null,p.Id,p.EntryAt,frame.InformationalTimeframes?.Where(s=>s.Symbol==p.Symbol).ToArray(),operationalFunding:true):null;
            var side=tradeSides.SingleOrDefault(x=>x.PositionId==p.Id);
            NativeHeldStopReview? protection=null;
            if(side is not null)
            {
                bool buy=p.Side==1;
                long observed=buy?side.BidAt:side.AskAt;
                decimal? price=NativeFundingOperandAuthority.FreshTradeSide(frame.At,30000L,p.Side,
                    buy?side.Bid:side.Ask,observed,buy?side.BidComplete:side.AskComplete,
                    buy?side.Ask:side.Bid,buy?side.AskAt:side.BidAt);
                bool? touched=price is decimal px&&p.StopLoss is decimal stopPrice&&stopPrice>0m?
                    NativeExecutableEconomics.TradeStopReached(p.Side,px,stopPrice):null;
                protection=new(p.Id,buy?"BID":"ASK",frame.At,price.HasValue?observed:null,price.HasValue,touched,
                    side.ClosePermitted,touched==true?(side.ClosePermitted?"CLOSE":"WAIT"):"NO_OBSERVED_STOP");
            }
            return new NativeAutonomousPositionValue(p.Id,p.Symbol,p.NetEur,Delta(p.StopLoss),Delta(p.TakeProfit),
                forecast is null?"NATIVE_CURRENT_NET_EXPECTED_REMAINING_VALUE_UNKNOWN":
                    "CONDITIONAL_BID_PATH_CONSTANT_SPREAD_INCREMENT_VS_CLOSE_FUNDING_SLIPPAGE_AND_PATH_UNPROVEN")
            {ConditionalRemainingGrossEur=forecast is null||q is null?null:
                NativeInnovationRemainingValue.CompareLiquidation(forecast,frame.At,q.Bid,q.Ask,p.Side,p.Units,q.EurCredit,q.EurDebit,null,null)?.GrossIncrementEur,
             MeanUncertaintyEur=forecast is null||q is null?null:p.Units*forecast.MeanUncertainty*q.EurDebit,
             ForecastThrough=forecast?.Through,ConditionalHeldHorizons=held,
             ConditionalHeldDecision=protection?.StopReached==true?protection.ConditionalAction:
                held is null?null:NativeHeldIncrementalValue.Decision(held,frame.At),
             ConditionalHeldFundingScenarioId=held?.Select(h=>h.OperationalFundingScenarioId).FirstOrDefault(id=>id is not null),
             TradeSideProtection=protection};
        }).ToArray();
        var result=new NativeAutonomousEconomicReport(frame.At,frame.Markets.Length,frame.Markets.Sum(x=>x.ClosedBars?.Windows.Count(w=>w.Ready)??0),
            NativeEconomicMechanisms.All.Where(x=>x!=NativeEconomicMechanisms.Scored).ToArray(),
            candidates.OrderBy(x=>x.Symbol,StringComparer.Ordinal).ThenBy(x=>x.Family,StringComparer.Ordinal)
                .ThenBy(x=>x.Side).ToArray(),values,NativeInterruptionRisk.Assess(account),new[]{
                "LIFETIME_FLOATING_EQUITY_PEAK","ORIGINAL_UNCONFIRMED_INTENTS","ORIGINAL_MONETARY_ADAPTIVE_STATE",
                "EXPECTED_REMAINING_POSITION_VALUE","FUTURE_FUNDING_AND_EXECUTION","GLOBAL_DRAWDOWN_CERTIFICATION"})
            {NativeExecutedLearning=learned,ReconstructedPriceModels=models,GeometryConfiguration=geometry,RestartGate=gate,ComplementaryTimeframePredictions=complementary,
             SnapshotIdentitySha256=snapshot,EconomicContextIdentitySha256=context};
        return result with {DecisionIdentitySha256=Hash(new{Version="NATIVE_ECONOMIC_DECISION_1",Result=result})};
    }
}
