namespace Mxm.Core;

// The ledger owns every unresolved historical interval/point and its actual
// cash and Held roster. Evidence supplies only covered quote extrema and
// the contractual schedule, not a caller-selected cumulative peak.
public sealed record NativePeakRecoveryPosition(string Id,string Symbol,int Side,decimal Units,decimal Entry);
public sealed record NativePeakRecoverySource(long From,long Through,string BookHash,long KnownAt,
    string SourceIdentity,NativePeakPositionInterval[] Positions,bool ScheduleComplete);
public sealed record NativePeakRecoveryGap(string Identity,long From,long Through,string BookHash,
    string Reason,decimal CashEur,NativePeakRecoveryPosition[] Positions,NativePeakRecoverySource? Source,
    string[] OutstandingChargeKeys);
public sealed record NativePeakRecoveryReceipt(long RecoveredAt,string BookHash,string[] GapIdentities,
    string[] SettledChargeKeys,decimal PreservedUpperEur,decimal ReconstructedUpperEur,
    decimal PositiveLateChargeUpperEur,string[] SourceIdentities,string Identity,NativePeakRecoveryGap[] ReconstructedGaps)
{
    public bool BrokerContinuousDrawdownCertified=>false;
}

public sealed partial class NativeFundedLedger
{
    static bool PeakHash(string? s)=>s is {Length:64}&&s.All(Uri.IsHexDigit);
    NativePeakRecoveryPosition[] PeakRecoveryRoster()=>state.Positions.Values.OrderBy(x=>x.Id,StringComparer.Ordinal)
        .Select(p=>new NativePeakRecoveryPosition(p.Id,p.Symbol,p.Side,p.Units,p.EntryPrice??
            throw new InvalidOperationException("PEAK_RECOVERY_ENTRY_MISSING"))).ToArray();
    string[] UnsettledPeakChargeKeys()=>FundingChargeSnapshot().Where(x=>!x.SignedDeltaEur.HasValue)
        .Select(x=>x.Key).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
    static string GapIdentity(long from,long through,string book,string reason,decimal cash,
        NativePeakRecoveryPosition[] positions,string[] debts)=>NativeActionTargets.Hash(new{From=from,Through=through,
            Book=book,Reason=reason,Cash=cash,Positions=positions,Debts=debts});
    NativePeakRecoveryGap MakePeakRecoveryGap(long from,long through,string reason,NativePeakRecoverySource? source)
    {
        var roster=PeakRecoveryRoster();var debts=UnsettledPeakChargeKeys();
        return new(GapIdentity(from,through,state.EventChainHash,reason,state.CashEur,roster,debts),
            from,through,state.EventChainHash,reason,state.CashEur,roster,source,debts);
    }
    void AppendPeakRecoveryGap(NativePeakRecoveryGap gap)
    {
        var gaps=state.PeakRecoveryGaps??new();
        if(gaps.Count>0&&gaps[^1].Identity==gap.Identity)throw new InvalidOperationException("DUPLICATE_PEAK_RECOVERY_GAP");
        gaps.Add(gap);state=state with{PeakRecoveryGaps=gaps};
    }
    static bool ValidRecoverySource(NativePeakRecoveryGap g,NativePeakRecoverySource s,long now)
    {
        if(s.From!=g.From||s.Through!=g.Through||s.BookHash!=g.BookHash||s.KnownAt<g.Through||s.KnownAt>now||
            !PeakHash(s.SourceIdentity)||!s.ScheduleComplete||s.Positions.Length!=g.Positions.Length||
            s.Positions.Select(p=>p.PositionId).Distinct(StringComparer.Ordinal).Count()!=s.Positions.Length)return false;
        foreach(var p in g.Positions)
        {
            var w=s.Positions.SingleOrDefault(x=>x.PositionId==p.Id);
            if(w is null||w.Symbol!=p.Symbol||w.Side!=p.Side||w.Units!=p.Units||w.EntryPrice!=p.Entry||
                w.FavorableQuotePrice<=0m||w.PositiveQuoteToEurUpper<=0m||w.PositiveFundingUpperEur<0m||
                !PeakHash(w.SourceIdentity))return false;
        }
        return true;
    }
    // Called at the actual stream interval boundary even while funding is
    // outstanding. A price envelope does not settle a debt; it is retained
    // with an exact historical book identity for later reconciliation.
    internal bool StagePeakRecoverySource(long from,long through,NativePeakPositionInterval[] witnesses,
        bool scheduleComplete,string sourceIdentity)
    {
        if(!state.TrackPeakRecovery||state.Clock!=from||state.LastFinalizedClock!=from||through<=from||
            state.StagedRecoverySource is not null)return false;
        var source=new NativePeakRecoverySource(from,through,state.EventChainHash,through,sourceIdentity,witnesses,scheduleComplete);
        var gap=MakePeakRecoveryGap(from,through,"EXPOSED_INTERVAL",null);
        if(!ValidRecoverySource(gap,source,through))return false;
        state=state with{StagedRecoverySource=source};return true;
    }
    NativePeakRecoverySource? CapturePeakRecoveryPoint(long at,bool fundingComplete,bool? contractualScheduleComplete)
    {
        // If a schedule outside the ledger is unresolved, this point cannot
        // infer its resolution from a new quote. Known unique charge debts
        // are recoverable after their exact settlement.
        if(!fundingComplete&&(FundingChargeAuthorityKnown||contractualScheduleComplete!=true))return null;
        var ws=new List<NativePeakPositionInterval>();
        foreach(var p in PeakRecoveryRoster())
        {
            LedgerQuote q;
            try{q=Quote(state.Quotes,p.Symbol,at);}catch(InvalidOperationException){return null;}
            ws.Add(new(p.Id,p.Symbol,p.Side,p.Units,p.Entry,p.Side>0?q.Bid:q.Ask,
                Math.Max(q.EurCredit,q.EurDebit),0m,NativeActionTargets.Hash(new{Book=state.EventChainHash,Quote=q,p.Id})));
        }
        return new(at,at,state.EventChainHash,at,NativeActionTargets.Hash(new{Book=state.EventChainHash,Clock=at,Positions=ws}),ws.ToArray(),true);
    }
    internal bool HasPendingPeakRecovery=>state.TrackPeakRecovery&&state.ContinuousPeakUnbounded&&
        state.PeakRecoveryGaps is {Count:>0};
    internal int PendingPeakRecoveryGapCount=>state.PeakRecoveryGaps?.Count??0;
    internal bool IsPeakRecoveryClock(long at)=>state.Clock==at;
    // The source envelope is not executable equity. Bind it to the actual
    // ledger point before the stream advances, retaining the exact roster.
    internal NativePeakRecoverySource? CaptureCoveredPeakRecoveryPoint(long at,
        NativePeakPositionInterval[] witnesses,string sourceIdentity)
    {
        if(!state.TrackPeakRecovery||state.Clock!=at)return null;
        var source=new NativePeakRecoverySource(at,at,state.EventChainHash,at,sourceIdentity,witnesses,true);
        var gap=MakePeakRecoveryGap(at,at,"FINALIZED_POINT",null);
        return ValidRecoverySource(gap,source,at)?source:null;
    }
    public NativePeakRecoveryGap[] UnresolvedPeakRecoveryGaps()=>state.PeakRecoveryGaps?.Select(g=>g with{
        Positions=g.Positions.ToArray(),OutstandingChargeKeys=g.OutstandingChargeKeys.ToArray(),
        Source=g.Source is null?null:g.Source with{Positions=g.Source.Positions.ToArray()}}).ToArray()??Array.Empty<NativePeakRecoveryGap>();
    public NativePeakRecoveryReceipt[] PeakRecoveryHistory()=>state.PeakRecoveryReceipts?.Select(r=>r with{
        GapIdentities=r.GapIdentities.ToArray(),SettledChargeKeys=r.SettledChargeKeys.ToArray(),SourceIdentities=r.SourceIdentities.ToArray(),ReconstructedGaps=r.ReconstructedGaps.Select(g=>g with{Positions=g.Positions.ToArray(),OutstandingChargeKeys=g.OutstandingChargeKeys.ToArray(),Source=g.Source is null?null:g.Source with{Positions=g.Source.Positions.ToArray()}}).ToArray()}).ToArray()??Array.Empty<NativePeakRecoveryReceipt>();
    // Recovery is a monetary-history reconstruction, never a flag setter.
    // Missing source intervals may be supplied by the existing authenticated
    // source adapter only. Every gap is covered, all unique obligations are
    // settled, and the same ledger cash, event chain, Held/Pending and observed
    // peak/DD remain unchanged. The retained upper never decreases.
    internal NativePeakRecoveryReceipt? ReconstructCumulativePeak(long at,bool currentFundingKnown,
        IReadOnlyDictionary<string,NativePeakRecoverySource>? recovered=null)
    {
        if(!state.TrackPeakRecovery||!state.ContinuousPeakUnbounded||state.Clock!=at||
            !currentFundingKnown||!FundingChargeAuthorityKnown||Summary(at).LiquidationEquityEur is not decimal eq||
            state.PeakRecoveryGaps is not {Count:>0} gaps||state.StagedPeakInterval is not null||
            state.StagedRecoverySource is not null)return null;
        if(recovered is not null&&recovered.Keys.Any(id=>!gaps.Any(g=>g.Identity==id)))return null;
        var charges=FundingChargeSnapshot().ToDictionary(x=>x.Key,StringComparer.Ordinal);
        var sources=new List<NativePeakRecoverySource>();
        var prior=state.PeakRecoveryReceipts??new();
        var counted=prior.SelectMany(r=>r.SettledChargeKeys).ToHashSet(StringComparer.Ordinal);
        // Positive credits booked later could have raised a past peak.
        // Add them conservatively to the preserved prefix upper as well as
        // every affected interval. Never subtract debits to lower the bound.
        var late=charges.Values.Where(c=>c.SettledAt>c.ChargeAt&&!counted.Contains(c.Key)).ToArray();
        decimal positive=late.Sum(c=>Math.Max(0m,c.SignedDeltaEur!.Value));
        decimal preserved=Math.Max(state.ModelContinuousPeakUpperEur??state.InitialCashEur,
            Math.Max(state.ObservedPeakEur,state.UnderwritingPeakFloorEur??0m));
        decimal upper;
        try
        {
            upper=Math.Max(eq,preserved+positive);
            foreach(var gap in gaps)
            {
                if(gap.OutstandingChargeKeys.Any(k=>!charges.TryGetValue(k,out var c)||!c.SignedDeltaEur.HasValue))return null;
                var source=recovered is not null&&recovered.TryGetValue(gap.Identity,out var supplied)?supplied:gap.Source;
                if(source is null||!ValidRecoverySource(gap,source,at))return null;
                decimal floating=source.Positions.Sum(w=>Math.Max(0m,w.Side*w.Units*(w.FavorableQuotePrice-w.EntryPrice))*w.PositiveQuoteToEurUpper);
                decimal funding=source.Positions.Sum(w=>w.PositiveFundingUpperEur);
                // All settled positive charges applicable to the gap, including
                // those registered only at its terminal clock, are accounted
                // for even when the captured price-only receipt had no amount.
                decimal historical=charges.Values.Where(c=>c.ChargeAt<=gap.Through&&c.SettledAt>=gap.From)
                    .Sum(c=>Math.Max(0m,c.SignedDeltaEur!.Value));
                upper=Math.Max(upper,gap.CashEur+floating+funding+historical);
                sources.Add(source);
            }
        }
        catch(OverflowException){return null;}
        var ids=gaps.Select(g=>g.Identity).ToArray();var settled=late.Select(c=>c.Key).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        var sourceIds=sources.Select(s=>s.SourceIdentity).ToArray();
        string identity=NativeActionTargets.Hash(new{At=at,Book=state.EventChainHash,Gaps=ids,Charges=settled,Preserved=preserved,Upper=upper,Positive=positive,Sources=sourceIds});
        var receipt=new NativePeakRecoveryReceipt(at,state.EventChainHash,ids,settled,preserved,upper,positive,sourceIds,identity,
            gaps.Select((g,i)=>g with{Source=sources[i]}).ToArray());
        var history=prior.Append(receipt).ToList();
        state=state with{ContinuousPeakUnbounded=false,ModelContinuousPeakUpperEur=upper,
            PeakRecoveryGaps=new(),PeakRecoveryReceipts=history,
            UnderwritingPeakFloorEur=Math.Max(state.UnderwritingPeakFloorEur??0m,upper)};
        return receipt;
    }
    void ValidatePeakRecoveryState()
    {
        if(!state.TrackPeakRecovery)
        {
            if(state.PeakRecoveryGaps is not null||state.PeakRecoveryReceipts is not null||state.StagedRecoverySource is not null)
                throw new ArgumentException("PEAK_RECOVERY_CHECKPOINT_DOMAIN");
            return;
        }
        if(!state.FinalizeClockSampling||!state.SeparateObservedPeakBoundFromMissingSamples||state.MonetaryDomain!="MODEL_REPLAY")
            throw new ArgumentException("PEAK_RECOVERY_CHECKPOINT_DOMAIN");
        var gaps=state.PeakRecoveryGaps??new();
        var receipts=state.PeakRecoveryReceipts??new();
        if(state.ContinuousPeakUnbounded!=(gaps.Count>0)||gaps.Select(g=>g.Identity).Distinct().Count()!=gaps.Count||
            receipts.SelectMany(r=>r.GapIdentities).Concat(gaps.Select(g=>g.Identity)).Distinct().Count()!=
            receipts.Sum(r=>r.GapIdentities.Length)+gaps.Count)
            throw new ArgumentException("PEAK_RECOVERY_CHECKPOINT_GAP_IDENTITY");
        foreach(var gap in gaps)
            if(gap.From<0||gap.Through<gap.From||gap.Through>state.Clock||!PeakHash(gap.BookHash)||
                gap.Reason is not ("EXPOSED_INTERVAL" or "FINALIZED_POINT")||
                gap.Identity!=GapIdentity(gap.From,gap.Through,gap.BookHash,gap.Reason,gap.CashEur,gap.Positions,gap.OutstandingChargeKeys)||
                gap.Positions.Any(p=>p.Side is not (1 or -1)||p.Units<=0m||p.Entry<=0m)||
                gap.Source is not null&&!ValidRecoverySource(gap,gap.Source,state.Clock))
                throw new ArgumentException("PEAK_RECOVERY_CHECKPOINT_SOURCE");
        foreach(var r in receipts)
            if(r.RecoveredAt>state.Clock||r.ReconstructedUpperEur<r.PreservedUpperEur||r.GapIdentities.Length==0||
                r.SourceIdentities.Length!=r.GapIdentities.Length||!PeakHash(r.BookHash)||
                !r.ReconstructedGaps.Select(g=>g.Identity).SequenceEqual(r.GapIdentities)||
                !r.ReconstructedGaps.Select(g=>g.Source?.SourceIdentity).SequenceEqual(r.SourceIdentities)||
                r.ReconstructedGaps.Any(g=>g.Source is null||!ValidRecoverySource(g,g.Source,r.RecoveredAt)||
                    g.Identity!=GapIdentity(g.From,g.Through,g.BookHash,g.Reason,g.CashEur,g.Positions,g.OutstandingChargeKeys))||
                r.Identity!=NativeActionTargets.Hash(new{At=r.RecoveredAt,Book=r.BookHash,Gaps=r.GapIdentities,Charges=r.SettledChargeKeys,
                    Preserved=r.PreservedUpperEur,Upper=r.ReconstructedUpperEur,Positive=r.PositiveLateChargeUpperEur,Sources=r.SourceIdentities})||
                state.UnderwritingPeakFloorEur<r.ReconstructedUpperEur)
                throw new ArgumentException("PEAK_RECOVERY_CHECKPOINT_RECEIPT");
        if(state.StagedRecoverySource is {} staged)
        {
            var g=MakePeakRecoveryGap(staged.From,staged.Through,"EXPOSED_INTERVAL",null);
            if(staged.From!=state.Clock||!ValidRecoverySource(g,staged,staged.Through))
                throw new ArgumentException("PEAK_RECOVERY_CHECKPOINT_STAGED");
        }
    }
}
