using System;
namespace Mxm.Core;

// A realized research label from a separately specified held-action recipe.
// It is not a forecast and cannot enter a decision before its maturation.
// All money is incremental to the same decision-time liquidation, not
// incremental to the historical policy's later close.
public sealed record NativeObservedHeldState(string PositionIdentity,string Symbol,int Side,decimal Units,
    decimal EntryPrice,long OpenedAt,long Origin,long DecisionAt,LedgerQuote CurrentMark,
    decimal MinimumUnits,decimal UnitStep,string SourceIdentity);
public sealed record NativeObservedRemainingLabel(string Identity,string ComparisonKey,string PositionIdentity,
    long Origin,long DecisionAt,long AvailableAt,string Action,decimal ClosedUnits,decimal ResidualUnits,
    long? FirstExitAt,long? ResidualExitAt,decimal CurrentLiquidationIncrement,
    decimal IncrementalPriceAndExitCosts,decimal? FutureSignedFunding,decimal? IncrementalNet,
    string FirstExitReason,string ResidualExitReason)
{
    public bool ConditionalModeledOutcome=>true;
    public bool ActualBrokerExecutionCertified=>false;
    public bool CapitalOpportunityPriceKnown=>false;
    public bool MatureAt(long at)=>AvailableAt<at&&IncrementalNet.HasValue;
}

public static class NativeRemainingObservedSettlement
{
    static bool ValidQuote(LedgerQuote q,string symbol,int side)=>q.Symbol==symbol&&q.At>0&&
        q.HasExecutableMonetaryOperands()&&q.LiquidationSlippagePerSide is decimal slip&&slip>=0m&&
        NativeExecutableEconomics.ExecutableExitPriceOrUnknown(side>0?q.Bid:q.Ask,side,slip).HasValue;
    public static NativeObservedRemainingLabel? Settle(NativeObservedHeldState s,string identity,string comparisonKey,
        decimal closed,decimal residual,LedgerQuote? firstExit,LedgerQuote? residualExit,
        decimal? firstSignedFunding,decimal? residualSignedFunding,
        string firstReason,string residualReason,bool completeProtectionPath)
    {
        bool Grid(decimal units)=>units>=s.MinimumUnits&&units/s.UnitStep==decimal.Truncate(units/s.UnitStep);
        if(string.IsNullOrWhiteSpace(s.PositionIdentity)||string.IsNullOrWhiteSpace(s.SourceIdentity)||
            string.IsNullOrWhiteSpace(identity)||string.IsNullOrWhiteSpace(comparisonKey)||!completeProtectionPath||
            s.Side is not (1 or -1)||s.EntryPrice<=0m||s.OpenedAt<=0||s.Origin<=0||s.Origin>=s.DecisionAt||
            s.OpenedAt>=s.DecisionAt||s.MinimumUnits<=0m||s.UnitStep<=0m||!Grid(s.Units)||
            s.CurrentMark.At!=s.DecisionAt||!ValidQuote(s.CurrentMark,s.Symbol,s.Side)||
            closed<0m||residual<0m||closed+residual!=s.Units||(closed>0m&&!Grid(closed))||(residual>0m&&!Grid(residual)))
            return null;
        bool Leg(decimal units,LedgerQuote? q,decimal? funding,string reason)=>units==0m?q is null&&funding==0m:
            q is not null&&q.At>s.DecisionAt&&ValidQuote(q,s.Symbol,s.Side)&&!string.IsNullOrWhiteSpace(reason);
        if(!Leg(closed,firstExit,firstSignedFunding,firstReason)||!Leg(residual,residualExit,residualSignedFunding,residualReason)||
            (closed>0m&&residual>0m&&residualExit!.At<=firstExit!.At))return null;
        decimal Liquidation(LedgerQuote q,decimal units)=>NativeExecutableEconomics.LiquidationIncremental(q,s.Side,units,s.EntryPrice);
        decimal current=Liquidation(s.CurrentMark,s.Units);
        decimal price=(closed==0m?0m:Liquidation(firstExit!,closed))+
            (residual==0m?0m:Liquidation(residualExit!,residual))-current;
        decimal? fundingTotal=firstSignedFunding+residualSignedFunding;
        return new(identity,comparisonKey,s.PositionIdentity,s.Origin,s.DecisionAt,
            Math.Max(firstExit?.At??0L,residualExit?.At??0L),residual==0m?"CLOSE":closed==0m?"HOLD":"REDUCE",
            closed,residual,firstExit?.At,residualExit?.At,current,price,fundingTotal,price+fundingTotal,
            firstReason,residualReason);
    }
}
