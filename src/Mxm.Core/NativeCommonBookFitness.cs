namespace Mxm.Core;

public sealed record NativeCommonBookFitnessRequest(long From,long To,string[] ExpectedSymbols,
    long DecisionStepMs=300_000,long DecisionOffsetMs=0);
public sealed record NativeSampledPathCoverage(long ExpectedClocks,long PresentExpectedClocks,
    long MissingClocks,int OffGridOrOutsideClocks,int DuplicateClocks,bool StrictlyOrdered,
    long FirstExpectedClock,long DecisionStepMs,long DecisionOffsetMs);
public sealed record NativeCommonBookFitnessInput(decimal InitialCapitalEur,LedgerSummary Book,
    Ucp1CurvePoint[] Curve,Ucp1Episode[] Trips,string[] ObservedSymbols,
    bool HeldPendingAndFillRevalidation,bool HistoricalFinancingKnown,int SourceUnknownClocks)
{
    public LedgerClosedFragment[]? ClosedFragments {get;init;}
    public LedgerClosedFundingSettlement[]? ClosedFunding {get;init;}
    public LedgerEvent[]? AppliedFillFacts {get;init;}
    public NativeCommonBookTerminalEvidence? TerminalMoney {get;init;}
}
public sealed record NativeCommonBookResearchDiagnostics(int CompleteIsoWeekCount,int WeeksBelowHard21,
    int AdditionalRoundTripsToMeetCompleteWeekCounts,decimal SampledDrawdownExcessAboveLimit,
    bool SampledDrawdownAtOrAboveLimit,int SourceUnknownClocks,bool HistoricalFinancingKnown,
    bool HeldPendingAndFillRevalidation,bool QualificationUnchanged=true);
public sealed record NativeCommonBookFitnessReceipt(double Score,bool SearchEligible,string[] Rejections,
    decimal? ConditionalLiquidationNetEur,decimal ConditionalClosedGrossEur,
    decimal ConditionalClosedNetEur,decimal? MaximumSampledDrawdown,
    int UnknownEquityClocks,Dictionary<string,int> CompleteIsoWeeks,string[] ObservedSymbols,
    string MonetaryDomain="MXM_SHARED_MODEL_BOOK",bool NativePlatformStatisticsUsed=false,
    bool ContinuousDrawdownCertified=false,bool IndependentConfirmation=false,bool Promoted=false,
    NativeSampledPathCoverage? PathCoverage=null,
    [property: System.Text.Json.Serialization.JsonIgnore] NativeCommonBookResearchDiagnostics? ResearchDiagnostics=null);

// Single common-book custom objective; mandatory gates are not penalty weights.
// A development score is not a continuous-risk or independent certificate.
public static partial class NativeCommonBookFitness
{
    public static NativeCommonBookFitnessReceipt Reject(string reason)=>new(double.MinValue,false,
        new[]{reason},null,0m,0m,null,0,new(),Array.Empty<string>());
    public static NativeCommonBookFitnessReceipt Evaluate(NativeCommonBookFitnessInput input,
        NativeCommonBookFitnessRequest request)
    {
        var reject=new List<string>();
        const long lastDate=253402300799999L;
        bool range=request.From>0&&request.To>request.From&&request.To<=lastDate&&
            request.DecisionStepMs>0&&request.DecisionStepMs<=lastDate&&
            request.DecisionOffsetMs>=0&&request.DecisionOffsetMs<request.DecisionStepMs;
        if(!range)return Reject("INVALID_RESEARCH_INTERVAL");
        var expected=request.ExpectedSymbols.Distinct(StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        var observed=input.ObservedSymbols.Distinct(StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        if(expected.Length<2||expected.Any(string.IsNullOrWhiteSpace)||!expected.SequenceEqual(observed))
            reject.Add("COMMON_PORTFOLIO_UNIVERSE_NOT_DEMONSTRATED");
        if(input.InitialCapitalEur!=OwnerRiskAuthority.InitialCapitalEur)reject.Add("INITIAL_CAPITAL_NOT_EUR300");
        // Nonpositive initial capital cannot establish a monetary drawdown denominator.
        if(input.InitialCapitalEur<=0m)return Reject("INITIAL_CAPITAL_NOT_POSITIVE");
        var curve=input.Curve;
        // A declared calendar decision grid, including WAIT clocks. Ordered
        // endpoints alone cannot prove its interior. This remains sampled
        // valuation; authentic quote gaps never imply executable liquidity.
        long firstClock=request.From+(request.DecisionOffsetMs-request.From%request.DecisionStepMs+
            request.DecisionStepMs)%request.DecisionStepMs;
        long expectedClocks=firstClock<request.To?1+(request.To-1-firstClock)/request.DecisionStepMs:0;
        var present=new HashSet<long>();int offGrid=0,duplicates=0;bool ordered=true;
        for(int i=0;i<curve.Length;i++)
        {
            long at=curve[i].At;
            if(i>0&&at<=curve[i-1].At)ordered=false;
            if(at<firstClock||at>=request.To||(at-firstClock)%request.DecisionStepMs!=0)offGrid++;
            else if(!present.Add(at))duplicates++;
        }
        var coverage=new NativeSampledPathCoverage(expectedClocks,present.Count,expectedClocks-present.Count,
            offGrid,duplicates,ordered,firstClock,request.DecisionStepMs,request.DecisionOffsetMs);
        if(expectedClocks==0||coverage.MissingClocks!=0||offGrid!=0||duplicates!=0||!ordered)
            reject.Add("INCOMPLETE_OR_INVALID_RESEARCH_PATH");
        int unknown=curve.Count(x=>x.EquityEur is null);
        if(unknown>0||input.Book.LiquidationEquityEur is null||input.Book.HistoryEvidenceIncomplete||input.SourceUnknownClocks>0)
            reject.Add("MONETARY_OR_SOURCE_PATH_UNKNOWN");
        if(!input.HistoricalFinancingKnown)reject.Add("HISTORICAL_FINANCING_UNKNOWN");
        if(!input.HeldPendingAndFillRevalidation)reject.Add("HELD_PENDING_FILL_REVALIDATION_NOT_DEMONSTRATED");
        decimal peak=input.InitialCapitalEur,dd=input.Book.MaximumSampledDrawdown;
        foreach(var p in curve)
        {
            if(p.EquityEur is decimal equity)
            {
                peak=Math.Max(peak,equity);
                dd=Math.Max(dd,1m-equity/peak);
                decimal? margin=p.FundingCapital is {} f?f.HeldMarginEur+f.PendingOpenMarginEur:
                    p.Pending==0?p.UsedMarginEur:null;
                if(margin is null||p.PlannedAggregateRiskEur is null)reject.Add("COMMITTED_CAPITAL_PATH_UNKNOWN");
                // OWNER's common 70% commitment gate is separate from the
                // active policy's experimental stop budgets/reserve formula.
                // Those remain enforced by that SAME engine at admission/fill;
                // do not silently make 1.5%/5%/stop-adjustment permanent here.
                else if(margin<0m||p.PlannedAggregateRiskEur<0m||
                    margin>equity*NativePendingCapitalGate.MaximumMarginFraction)
                    reject.Add("HELD_PENDING_CAPITAL_OR_RISK_LIMIT");
            }
            if(p.FundingCapital is {} funding)dd=Math.Max(dd,funding.MaximumSampledFundingAdjustedDrawdown);
        }
        if(dd>=OwnerRiskAuthority.MaximumSystemDrawdown)reject.Add("DRAWDOWN_NOT_STRICTLY_BELOW_OWNER_LIMIT");
        var trips=input.Trips;
        var universe=new HashSet<string>(expected,StringComparer.Ordinal);
        if(trips.Select(x=>x.PositionId).Distinct(StringComparer.Ordinal).Count()!=trips.Length||
            trips.Any(x=>string.IsNullOrWhiteSpace(x.PositionId)||!universe.Contains(x.Symbol)||
                x.Side is not (1 or -1)||x.Units<=0m||x.CloseAt<x.OpenAt||
                x.OpenAt<request.From||x.CloseAt>=request.To||x.CrossedUnknownHistory))
            reject.Add("INVALID_OR_UNKNOWN_FINANCED_EPISODES");
        // HARD21 counts fully completed common-ledger trips, not merely
        // independently supplied labels. Bind the episode roster to the
        // final ledger and every recorded cumulative closure clock. A
        // partial reduction must not fabricate a completed trip.
        if(input.Book.CompleteRoundTrips!=trips.Length)
            reject.Add("COMPLETED_EPISODE_LEDGER_COUNT_MISMATCH");
        var closureTimes=trips.Select(x=>x.CloseAt).OrderBy(x=>x).ToArray();
        int completed=0;
        foreach(var point in curve)
        {
            while(completed<closureTimes.Length&&closureTimes[completed]<=point.At)completed++;
            if(point.Completed!=completed)
                reject.Add("COMPLETED_EPISODE_CLOCK_COUNT_MISMATCH");
        }
        if(completed!=trips.Length)
            reject.Add("COMPLETED_EPISODE_OUTSIDE_SAMPLED_PATH");
        // Use the authoritative same-engine settlements and fill facts. An
        // equal count or aggregate NET cannot hide substituted episode IDs,
        // swapped amounts, partial reductions or a fabricated closure.
        if(input.ClosedFragments is not {} fragments||input.ClosedFunding is not {} fundingSettlements||
            input.AppliedFillFacts is not {} fills)
            reject.Add("INDIVIDUAL_LEDGER_EVIDENCE_UNAVAILABLE");
        else
        {
            var groups=fragments.GroupBy(f=>f.PositionId,StringComparer.Ordinal)
                .ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.Ordinal);
            var events=fills.Where(f=>f.Kind is "OPEN_FILL" or "CLOSE_FILL")
                .GroupBy(f=>f.PositionId,StringComparer.Ordinal)
                .ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.Ordinal);
            // Reconcile ALL applied openings and fragments, including
            // reductions that have not completed a HARD21 round trip.
            if(fills.Select(x=>x.EventId).Distinct(StringComparer.Ordinal).Count()!=fills.Length||
                fills.Any(x=>x.Kind is not ("OPEN_FILL" or "CLOSE_FILL")||
                    string.IsNullOrWhiteSpace(x.EventId)||string.IsNullOrWhiteSpace(x.PositionId)||
                    x.At<request.From||x.At>=request.To||x.AvailableAt>x.At||x.Units<=0m||
                    x.Side is not (1 or -1)||!universe.Contains(x.Symbol)))
                reject.Add("ALL_FILL_IDENTITY_OR_INTERVAL_MISMATCH");
            int residualPositions=0;
            foreach(var pair in events)
            {
                var legs=pair.Value;var opens=legs.Where(f=>f.Kind=="OPEN_FILL").ToArray();
                var closes=legs.Where(f=>f.Kind=="CLOSE_FILL").ToArray();
                var parts=groups.GetValueOrDefault(pair.Key)??Array.Empty<LedgerClosedFragment>();
                if(opens.Length!=1){reject.Add("ALL_FRAGMENT_OPEN_IDENTITY_MISMATCH");continue;}
                var open=opens[0];decimal remaining=open.Units;
                if(legs[0]!=open||legs.Any(f=>f.Symbol!=open.Symbol||f.Side!=open.Side)||
                    closes.Length!=parts.Length||!closes.Select(f=>(f.At,f.Units,f.Reason))
                        .SequenceEqual(parts.Select(f=>(f.ClosedAt,f.Units,f.Reason))))
                {reject.Add("ALL_FRAGMENT_FILL_IDENTITY_MISMATCH");continue;}
                foreach(var part in parts)
                {
                    if(part.Symbol!=open.Symbol||part.OpenedAt!=open.At||part.ClosedAt<open.At||
                        part.Units<=0m||part.Units>remaining)
                    {reject.Add("ALL_FRAGMENT_VOLUME_OR_CLOCK_MISMATCH");break;}
                    remaining-=part.Units;
                    if(part.CompletesRoundTrip!=(remaining==0m))
                        reject.Add("ALL_FRAGMENT_COMPLETION_MISMATCH");
                }
                if(remaining>0m)residualPositions++;
            }
            if(groups.Keys.Any(x=>!events.ContainsKey(x)))
                reject.Add("ALL_FRAGMENT_FILL_ROSTER_MISMATCH");
            if(residualPositions!=input.Book.OpenPositions)
                reject.Add("TERMINAL_HELD_FILL_ROSTER_MISMATCH");
            var fullyClosed=groups.Where(g=>g.Value.Any(f=>f.CompletesRoundTrip)).Select(g=>g.Key).ToHashSet(StringComparer.Ordinal);
            if(!fullyClosed.SetEquals(trips.Select(x=>x.PositionId)))
                reject.Add("INDIVIDUAL_EPISODE_LEDGER_ROSTER_MISMATCH");
            foreach(var trip in trips)
            {
                if(!groups.TryGetValue(trip.PositionId,out var parts)||parts.Length==0||
                    parts.Count(f=>f.CompletesRoundTrip)!=1||!parts[^1].CompletesRoundTrip||
                    parts.Any(f=>f.Symbol!=trip.Symbol||f.OpenedAt!=trip.OpenAt||f.Units<=0m||
                        f.ClosedAt<trip.OpenAt||f.ClosedAt>=request.To)||
                    parts.Zip(parts.Skip(1)).Any(x=>x.First.ClosedAt>x.Second.ClosedAt)||
                    parts[^1].ClosedAt!=trip.CloseAt||parts[^1].Reason!=trip.ExitReason||
                    parts.Sum(f=>f.Units)!=trip.Units||parts.Sum(f=>f.GrossEur)!=trip.GrossEur||
                    parts.Sum(f=>f.NetEur)!=trip.NetEur)
                {reject.Add("INDIVIDUAL_EPISODE_LEDGER_MONEY_MISMATCH");continue;}
                // Episode NET is the original settlement sum, not rewritten
                // with late financing that became available after closure.
                if(!events.TryGetValue(trip.PositionId,out var legs)||
                    legs.Select(x=>x.EventId).Distinct(StringComparer.Ordinal).Count()!=legs.Length)
                {reject.Add("INDIVIDUAL_EPISODE_FILL_IDENTITY_MISMATCH");continue;}
                var opens=legs.Where(f=>f.Kind=="OPEN_FILL").ToArray();
                var closes=legs.Where(f=>f.Kind=="CLOSE_FILL").ToArray();
                if(opens.Length!=1||opens[0].At!=trip.OpenAt||opens[0].Units!=trip.Units||
                    legs.Any(f=>f.Symbol!=trip.Symbol||f.Side!=trip.Side)||
                    closes.Length!=parts.Length||!closes.Select(f=>(f.At,f.Units,f.Reason))
                        .SequenceEqual(parts.Select(f=>(f.ClosedAt,f.Units,f.Reason))))
                    reject.Add("INDIVIDUAL_EPISODE_FILL_IDENTITY_MISMATCH");
            }
            // Ledger closed NET also includes partial closures of still-held
            // positions and causally posted late funding. Reconcile those
            // separately; do not credit them as completed HARD21 episodes.
            decimal netClosed=fragments.Sum(f=>f.NetEur);
            var fundingIds=new HashSet<string>(StringComparer.Ordinal);
            foreach(var f in fundingSettlements)
            {
                if(!fundingIds.Add(f.EventId)||f.Units<=0m||f.AvailableAt>f.PostedAt||
                    f.ThroughInclusive>f.AvailableAt||f.PostedAt>=request.To||
                    !groups.TryGetValue(f.PositionId,out var parts)||
                    parts.Any(x=>x.Symbol!=f.Symbol))
                {reject.Add("INDIVIDUAL_LEDGER_FUNDING_IDENTITY_MISMATCH");continue;}
                var opening=events.GetValueOrDefault(f.PositionId)?.FirstOrDefault(x=>x.Kind=="OPEN_FILL");
                if(opening is null||opening.Side!=f.Side||opening.Symbol!=f.Symbol||
                    f.FromExclusive<opening.At||f.ThroughInclusive<=f.FromExclusive)
                {reject.Add("INDIVIDUAL_LEDGER_FUNDING_OPEN_BINDING_MISMATCH");continue;}
                decimal units=parts.Where(x=>x.ClosedAt>=f.ThroughInclusive).Sum(x=>x.Units);
                if(units<=0m||units>f.Units)
                {reject.Add("INDIVIDUAL_LEDGER_FUNDING_VOLUME_MISMATCH");continue;}
                netClosed+=units==f.Units?f.SignedDeltaEur:f.SignedDeltaEur*(units/f.Units);
            }
            if(netClosed!=input.Book.ClosedNetEur)
                reject.Add("INDIVIDUAL_LEDGER_CLOSED_NET_MISMATCH");
            if(input.Book.OpenPositions>0||input.Book.PendingIntents>0)
                reject.AddRange(ReconcileTerminal(input,request,netClosed));
            // No held entry charges or floating value can survive a flat
            // terminal book. Use the same decimal tolerance as the ledger.
            if(input.Book.OpenPositions==0&&(Math.Abs(input.Book.CashEur-input.InitialCapitalEur-netClosed)>.000000001m||
                input.Book.LiquidationEquityEur is decimal finalEq&&Math.Abs(finalEq-input.Book.CashEur)>.000000001m))
                reject.Add("FLAT_TERMINAL_CASH_OR_EQUITY_MISMATCH");
        }
        var weeks=new Dictionary<string,int>();
        var first=DateTimeOffset.FromUnixTimeMilliseconds(request.From).UtcDateTime.Date;
        int offset=((int)first.DayOfWeek+6)%7;
        var monday=first.AddDays(-offset);
        if(new DateTimeOffset(monday,TimeSpan.Zero).ToUnixTimeMilliseconds()<request.From)monday=monday.AddDays(7);
        // Count each episode once. The complete-week denominator still
        // includes empty weeks and the same original closure-time convention.
        const long weekMs=604_800_000L;
        long firstWeek=new DateTimeOffset(monday,TimeSpan.Zero).ToUnixTimeMilliseconds();
        int completeWeeks=(int)Math.Max(0,(request.To-firstWeek)/weekMs);
        var counts=new int[completeWeeks];
        foreach(var trip in trips)
        {
            if(trip.CloseAt<firstWeek||trip.CloseAt>=firstWeek+completeWeeks*weekMs)continue;
            counts[(int)((trip.CloseAt-firstWeek)/weekMs)]++;
        }
        for(int i=0;i<completeWeeks;i++)
        {
            var start=DateTimeOffset.FromUnixTimeMilliseconds(firstWeek+i*weekMs);
            weeks[start.ToString("yyyy-MM-dd",System.Globalization.CultureInfo.InvariantCulture)]=counts[i];
        }
        if(weeks.Count==0||weeks.Values.Any(n=>n<21))reject.Add("HARD21_NOT_MET_IN_EVERY_COMPLETE_ISO_WEEK");
        decimal? net=input.Book.LiquidationEquityEur-input.InitialCapitalEur;
        var reasons=reject.Distinct(StringComparer.Ordinal).ToArray();
        return new(reasons.Length==0&&net.HasValue?(double)net.Value:double.MinValue,reasons.Length==0,
            reasons,net,input.ClosedFragments?.Sum(x=>x.GrossEur)??trips.Sum(x=>x.GrossEur),input.Book.ClosedNetEur,dd,unknown,weeks,observed,
            PathCoverage:coverage,ResearchDiagnostics:new(
                weeks.Count,weeks.Values.Count(n=>n<21),weeks.Values.Sum(n=>Math.Max(0,21-n)),
                Math.Max(0m,dd-OwnerRiskAuthority.MaximumSystemDrawdown),
                dd>=OwnerRiskAuthority.MaximumSystemDrawdown,input.SourceUnknownClocks,
                input.HistoricalFinancingKnown,input.HeldPendingAndFillRevalidation));
    }
}

public sealed partial class NativeUnifiedPortfolioEngine
{
    public NativeCommonBookFitnessReceipt CommonBookFitness(NativeCommonBookFitnessRequest request,string[] observedSymbols)
    {
        var path=curve.ToArray();
        // A scenario reserve is not authentic historical financing. No inferred
        // zero financing when the actual financing account is missing.
        bool financing=FundingScenarioId is null&&!cpe1UnreconciledFunding&&
            !plans.Values.Any(p=>p.FinancingUnknown)&&path.Length>0&&path.All(p=>p.FundingCapital is {} f&&
                f.OutstandingHeldWindows==0&&f.OutstandingClosedWindows==0&&f.ReconciledClosedModelNetEur.HasValue);
        return NativeCommonBookFitness.Evaluate(new(OwnerRiskAuthority.InitialCapitalEur,ModelSummary,path,
            trips.ToArray(),observedSymbols,OwnerEur||Cpe1,financing,sourceUnknownClocks)
        {
            ClosedFragments=model.Ledger.ClosedFragments(),
            ClosedFunding=model.Ledger.ClosedFundingSettlements(),
            AppliedFillFacts=facts.Where(x=>x.Kind is "OPEN_FILL" or "CLOSE_FILL").ToArray(),
            TerminalMoney=model.Ledger.CommonBookTerminalEvidence(facts.Where(x=>
                x.Kind is "OPEN_FILL" or "CLOSE_FILL" or "FINANCING" or "CLOSED_FUNDING_SETTLEMENT").ToArray())
        },request);
    }
}
