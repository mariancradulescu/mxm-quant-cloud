namespace Mxm.Core;

public sealed record NativePeakPositionInterval(string PositionId,string Symbol,int Side,decimal Units,
    decimal EntryPrice,decimal FavorableQuotePrice,decimal PositiveQuoteToEurUpper,decimal PositiveFundingUpperEur,
    string SourceIdentity);
public sealed record NativeModelPeakIntervalReceipt(long From,long Through,string PreviousBookHash,
    decimal CashAtStartEur,decimal PositiveFundingUpperEur,decimal PositiveFloatingUpperEur,
    decimal EquityUpperEur,string EvidenceIdentity,NativePeakPositionInterval[] Positions)
{
    // Conditional source/model bound. Not a real broker tariff/continuous DD certificate.
    public bool BrokerContinuousPeakCertified=>false;
}
public sealed partial class NativeFundedLedger
{
    // Stage a bound on the just elapsed interval, before the next MARK. The
    // state, held units, direction, entry basis and cash are owned by the ledger.
    // The adapter must supply full source coverage, including every FX hop and
    // all eligible positive funding. Unknown data never becomes a zero debit.
    public NativeModelPeakIntervalReceipt? StageModelPeakInterval(long from,long through,
        NativePeakPositionInterval[] witnesses,bool sourceAndFundingComplete,string sourceIdentity)
    {
        if(!state.FinalizeClockSampling||state.MonetaryDomain!="MODEL_REPLAY"||
            state.Clock!=from||state.LastFinalizedClock!=from||through<=from||
            state.ContinuousPeakUnbounded&&!state.TrackPeakRecovery||state.HistoryEvidenceIncomplete&&!state.SeparateObservedPeakBoundFromMissingSamples||state.StagedPeakInterval is not null||
            !sourceAndFundingComplete||string.IsNullOrWhiteSpace(sourceIdentity)||
            witnesses.Length!=state.Positions.Count||
            witnesses.Select(w=>w.PositionId).Distinct(StringComparer.Ordinal).Count()!=witnesses.Length)
            return null;
        decimal funding=0m,floating=0m;
        try
        {
            foreach(var w in witnesses)
            {
                if(!state.Positions.TryGetValue(w.PositionId,out var p)||
                    p.Symbol!=w.Symbol||p.Side!=w.Side||p.Units!=w.Units||p.EntryPrice!=w.EntryPrice||
                    w.EntryPrice<=0m||w.FavorableQuotePrice<=0m||w.PositiveQuoteToEurUpper<=0m||
                    w.PositiveFundingUpperEur<0m||string.IsNullOrWhiteSpace(w.SourceIdentity))
                    return null;
                // Ignore all unfavorable floating amounts, slippage and
                // nonnegative exit charges, so the sum of separate favorable
                // extrema is an upper bound even without simultaneous maxima.
                floating+=Math.Max(0m,p.Side*p.Units*(w.FavorableQuotePrice-w.EntryPrice))*w.PositiveQuoteToEurUpper;
                funding+=w.PositiveFundingUpperEur;
            }
            var bound=new NativeModelPeakIntervalReceipt(from,through,state.EventChainHash,state.CashEur,
                funding,floating,state.CashEur+funding+floating,sourceIdentity,witnesses);
            state=state with{StagedPeakInterval=bound};
            return bound;
        }
        catch(OverflowException){return null;}
    }
}
