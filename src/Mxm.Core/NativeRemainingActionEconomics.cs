using System;
using System.Collections.Generic;
using System.Linq;
namespace Mxm.Core;

// A current cash-incremental liquidation reference for the held fragment only.
// Entry fees and financing already posted to portfolio cash are not future costs.
public sealed record NativeRemainingMoneyState(LedgerPosition Position,LedgerQuote CurrentMark,
    long DecisionAt,long KnownAt,string EvidenceIdentity,decimal MinimumUnits,decimal UnitStep)
{
    // Allocated share of cash already posted through CLOSED_FUNDING_SETTLEMENT.
    // It is not in the position's on-time FinancingRemaining.
    public decimal BookedLateFundingAllocatedToHeld {get;init;}
}
public sealed record NativeRemainingActionPath(string PathIdentity,string PositionIdentity,string ComparisonKey,
    string EvidenceIdentity,long SourceOrigin,long AvailableAt,decimal Weight,
    decimal ClosedUnits,decimal ResidualUnits,LedgerQuote? CloseProjection,LedgerQuote? ResidualExitProjection,
    decimal? FutureSignedFunding,decimal? AdditionalUnembeddedDebit,decimal? CompetingCapitalValue,
    bool IndividualActionSupported,bool ConditionalProjectionOnly,bool HistoricalPolicyContinuationOnly=false);
public sealed record NativeRemainingPathMoney(string PathIdentity,decimal Weight,decimal IncrementalNet,
    decimal CompetingCapitalValue,decimal ExitCommissions,decimal FutureSignedFunding,decimal AdditionalDebit);
public sealed record NativeRemainingValueDistribution(string PositionIdentity,string ComparisonKey,long DecisionAt,
    string Action,decimal ClosedUnits,decimal ResidualUnits,decimal CurrentLiquidationIncrement,
    int Paths,int DistinctOrigins,int MaturityDays,long LatestAvailableAt,decimal EffectivePaths,
    decimal ExpectedIncrementalNet,decimal ExpectedCompetingCapitalValue,decimal ExpectedUtility,
    decimal ExpectedExitCommissions,decimal ExpectedFutureSignedFunding,decimal ExpectedAdditionalDebit,
    decimal PositiveProbability,decimal NegativeProbability,decimal ZeroProbability,
    decimal? MeanGainGivenWin,decimal? MeanLossGivenLoss,decimal? ConditionalRewardRisk,
    decimal? NetProfitFactor,decimal Q10,decimal Q50,decimal Q90,decimal WorstProjectedIncrementalLoss,
    NativeRemainingPathMoney[] Distribution)
{
    public bool IsCertifiedStatisticalBound=>false;
    public bool IsGuaranteedFill=>false;
}
public sealed record NativeLifetimeAdverseEvidence(string PositionIdentity,string Symbol,int Side,decimal Units,
    decimal? AdverseAllInNetEur,long KnownAt,string EvidenceIdentity,
    bool SameHeldFragmentAndCompleteMonetaryBasis);
public sealed record NativeResidualDownside(decimal CurrentLifetimeNetEur,decimal AdverseLifetimeNetEur,
    decimal AdditionalDownsideEur)
{
    public bool IsCertifiedLossBound=>false;
}

public static class NativeRemainingActionEconomics
{
    static bool QuoteValid(LedgerQuote q,string symbol,int side)=>side is (1 or -1)&&q.Symbol==symbol&&q.At>0&&
        q.HasExecutableMonetaryOperands()&&q.LiquidationSlippagePerSide is decimal slip&&slip>=0m&&
        NativeExecutableEconomics.ExecutableExitPriceOrUnknown(side>0?q.Bid:q.Ask,side,slip).HasValue;
    static bool OnGrid(decimal units,decimal min,decimal step)=>units>=min&&units/step==decimal.Truncate(units/step);
    static bool StateValid(NativeRemainingMoneyState s)
    {
        var p=s.Position;
        return s.DecisionAt>0&&s.KnownAt>0&&s.KnownAt<=s.DecisionAt&&s.CurrentMark.At==s.DecisionAt&&
            !string.IsNullOrWhiteSpace(s.EvidenceIdentity)&&!string.IsNullOrWhiteSpace(p.Id)&&
            p.EntryAt>0&&p.EntryAt<=s.DecisionAt&&p.Side is 1 or -1&&p.EntryPrice is >0m&&
            p.MonetaryDomain=="MODEL_REPLAY"&&p.EntryFeeRemaining>=0m&&p.EntryConversionRemaining>=0m&&s.MinimumUnits>0m&&s.UnitStep>0m&&
            OnGrid(p.Units,s.MinimumUnits,s.UnitStep)&&QuoteValid(s.CurrentMark,p.Symbol,p.Side);
    }
    static decimal Liquidation(LedgerPosition p,LedgerQuote q,decimal units)=>
        NativeExecutableEconomics.LiquidationIncremental(q,p.Side,units,p.EntryPrice!.Value);

    // Prior all-in net and the held-fragment mark must have exactly the same
    // position/volume/cost basis. This is a modeled downside, never a stop guarantee.
    public static NativeResidualDownside? RebaseAdverseLifetimeNet(NativeRemainingMoneyState s,NativeLifetimeAdverseEvidence e)
    {
        var p=s.Position;
        if(!StateValid(s)||e.PositionIdentity!=p.Id||e.Symbol!=p.Symbol||e.Side!=p.Side||e.Units!=p.Units||
            e.KnownAt<=0||e.KnownAt>s.DecisionAt||string.IsNullOrWhiteSpace(e.EvidenceIdentity)||
            !e.SameHeldFragmentAndCompleteMonetaryBasis||e.AdverseAllInNetEur is not decimal adverse)return null;
        decimal current=CurrentLifetimeNet(s);
        return RebaseLifetimeDifference(current,adverse);
    }

    // A prior conditional entry-life reserve is not a bound from the current
    // liquidation equity. Protect accrued gains without treating an unrealized
    // loss as permission to release the existing reserve. Unknown funding or
    // current valuation must not create headroom. This remains a conditional
    // reserve proxy, not a certified all-in future loss bound.
    public static decimal? ConservativeCurrentReserve(NativeRemainingMoneyState? s,
        decimal entryLifeReserve,bool fundingThroughDecisionKnown)
    {
        if(s is null||!StateValid(s)||entryLifeReserve<=0m||!fundingThroughDecisionKnown)return null;
        return Math.Max(entryLifeReserve,RebaseLifetimeDifference(CurrentLifetimeNet(s),-entryLifeReserve).AdditionalDownsideEur);
    }

    // Cash reconciliation includes the booked entry conversion separately.
    // These functions are also used by frozen modeled-fact readback.
    public static decimal CurrentLifetimeNet(NativeRemainingMoneyState s)
    {
        if(!StateValid(s))throw new ArgumentException("REMAINING_STATE_MONETARY_BASIS");
        return CurrentLifetimeNet(s.Position,s.CurrentMark)+s.BookedLateFundingAllocatedToHeld;
    }
    public static decimal CurrentLifetimeNet(LedgerPosition p,LedgerQuote q)
    {
        if(p.MonetaryDomain!="MODEL_REPLAY"||p.EntryPrice is not >0m||p.Units<=0m||
            p.EntryFeeRemaining<0m||p.EntryConversionRemaining<0m||!QuoteValid(q,p.Symbol,p.Side)||q.At<p.EntryAt)
            throw new ArgumentException("REMAINING_LIFETIME_MONETARY_BASIS");
        return Liquidation(p,q,p.Units)-p.EntryFeeRemaining-p.EntryConversionRemaining+p.FinancingRemaining;
    }
    public static NativeResidualDownside RebaseLifetimeDifference(decimal currentLifetimeNet,decimal adverseLifetimeNet)
        =>new(currentLifetimeNet,adverseLifetimeNet,Math.Max(0m,currentLifetimeNet-adverseLifetimeNet));

    // The paths are supplied by a causal information model, not manufactured
    // by this function. Their quote clocks are hypothetical execution clocks;
    // all path evidence must mature strictly before the current decision.
    // Unknown funding, fees or competing capital value remain unknown.
    // Partial exits price their own fee floors independently.
    public static NativeRemainingValueDistribution? Evaluate(NativeRemainingMoneyState s,
        IEnumerable<NativeRemainingActionPath> paths)
    {
        if(!StateValid(s))return null;
        var p=s.Position;
        var rows=paths.OrderBy(x=>x.PathIdentity,StringComparer.Ordinal).ToArray();
        if(rows.Length==0)return null;
        if(rows.Select(x=>x.PathIdentity).Distinct(StringComparer.Ordinal).Count()!=rows.Length)
            throw new ArgumentException("REMAINING_DUPLICATE_PATH_IDENTITY");
        var first=rows[0];
        decimal close=first.ClosedUnits,residual=first.ResidualUnits;
        if(close<0m||residual<0m||close+residual!=p.Units||
            (close>0m&&!OnGrid(close,s.MinimumUnits,s.UnitStep))||
            (residual>0m&&!OnGrid(residual,s.MinimumUnits,s.UnitStep))||
            string.IsNullOrWhiteSpace(first.ComparisonKey))return null;
        string action=residual==0m?"CLOSE":close==0m?"HOLD":"REDUCE";
        decimal current=Liquidation(p,s.CurrentMark,p.Units);
        var money=new List<NativeRemainingPathMoney>();
        foreach(var x in rows)
        {
            if(x.PositionIdentity!=p.Id||x.ComparisonKey!=first.ComparisonKey||
                x.ClosedUnits!=close||x.ResidualUnits!=residual||string.IsNullOrWhiteSpace(x.PathIdentity)||
                string.IsNullOrWhiteSpace(x.EvidenceIdentity)||x.SourceOrigin<=0||x.SourceOrigin>=x.AvailableAt||
                x.AvailableAt>=s.DecisionAt||x.Weight<=0m||!x.IndividualActionSupported||
                !x.ConditionalProjectionOnly||x.HistoricalPolicyContinuationOnly||
                x.FutureSignedFunding is not decimal funding||x.AdditionalUnembeddedDebit is not decimal extra||extra<0m||
                x.CompetingCapitalValue is not decimal competing||competing<0m)return null;
            bool ValidLeg(LedgerQuote? q,decimal units)=>units==0m?q is null:
                q is not null&&QuoteValid(q,p.Symbol,p.Side)&&q.At>=s.DecisionAt;
            if(!ValidLeg(x.CloseProjection,close)||!ValidLeg(x.ResidualExitProjection,residual)||
                (close>0m&&residual>0m&&x.ResidualExitProjection!.At<=x.CloseProjection!.At))return null;
            decimal Settlement(LedgerQuote? q,decimal units)=>units==0m?0m:Liquidation(p,q!,units);
            decimal Fee(LedgerQuote? q,decimal units)=>units==0m?0m:NativeFundedLedger.Fee(q!,units,-p.Side);
            // Both legs are incremental to the same already-booked cash.
            // Their spread, slippage, conversion and exit fees are embedded.
            // The whole-position current liquidation is removed exactly once.
            decimal net=Settlement(x.CloseProjection,close)+Settlement(x.ResidualExitProjection,residual)+funding-extra-current;
            money.Add(new(x.PathIdentity,x.Weight,net,competing,
                Fee(x.CloseProjection,close)+Fee(x.ResidualExitProjection,residual),funding,extra));
        }
        decimal mass=money.Sum(x=>x.Weight);
        decimal Mean(Func<NativeRemainingPathMoney,decimal> f)=>money.Sum(x=>x.Weight*f(x))/mass;
        decimal win=money.Where(x=>x.IncrementalNet>0m).Sum(x=>x.Weight),
            loss=money.Where(x=>x.IncrementalNet<0m).Sum(x=>x.Weight),
            flat=money.Where(x=>x.IncrementalNet==0m).Sum(x=>x.Weight);
        decimal gains=money.Sum(x=>x.Weight*Math.Max(0m,x.IncrementalNet)),
            losses=money.Sum(x=>x.Weight*Math.Max(0m,-x.IncrementalNet));
        decimal? meanGain=win>0m?gains/win:null,meanLoss=loss>0m?losses/loss:null;
        decimal Quantile(decimal q)
        {
            decimal accumulated=0m;
            foreach(var x in money.OrderBy(x=>x.IncrementalNet).ThenBy(x=>x.PathIdentity,StringComparer.Ordinal))
            {accumulated+=x.Weight;if(accumulated>=mass*q)return x.IncrementalNet;}
            return money.Max(x=>x.IncrementalNet);
        }
        return new(p.Id,first.ComparisonKey,s.DecisionAt,action,close,residual,current,rows.Length,
            rows.Select(x=>x.SourceOrigin).Distinct().Count(),rows.Select(x=>x.AvailableAt/86400000L).Distinct().Count(),
            rows.Max(x=>x.AvailableAt),mass*mass/money.Sum(x=>x.Weight*x.Weight),
            Mean(x=>x.IncrementalNet),Mean(x=>x.CompetingCapitalValue),Mean(x=>x.IncrementalNet-x.CompetingCapitalValue),
            Mean(x=>x.ExitCommissions),Mean(x=>x.FutureSignedFunding),Mean(x=>x.AdditionalDebit),
            win/mass,loss/mass,flat/mass,meanGain,meanLoss,
            meanGain.HasValue&&meanLoss is >0m?meanGain.Value/meanLoss.Value:null,
            losses>0m?gains/losses:null,Quantile(.1m),Quantile(.5m),Quantile(.9m),
            Math.Max(0m,-money.Min(x=>x.IncrementalNet)),money.ToArray());
    }
}
