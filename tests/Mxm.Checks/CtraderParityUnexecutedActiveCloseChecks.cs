// MXM resume 2026-12-24 — PR #1279: IA-CP-m2, Wave2Eval SKIP_UNEXECUTED_ACTIVE_CLOSE parity in Replay, Cloud and the
// emitted-candidate digest. The planned active CLOSE is produced by CleanSlateActivePositionManager through the normal
// decision path (CLOSE_EMERGENCY_VOLATILITY_NO_PARTIAL_HEADROOM); nothing is injected. Deterministic SYNTHETIC fixture.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class CtraderParityUnexecutedActiveCloseChecks
{
    private const long HourMs = 3_600_000L;
    private const long DecisionTs = 2_160_000_000L; // manager CLOSE on CS-6, EURUSD/h12 entry decided on the same close
    private const string CloseId = "CS-6";
    // Wave 1A-2: the same-close entry is identified by its decision (DecisionTs, EURUSD, h12, long), never by a hardcoded position counter.
    // "CS-16" was the counter value under the former NET / equity breaker (9 entries in [ReduceTs, DecisionTs], sized 1500..3600 units);
    // with the NET / σ breaker (Replay == Cloud) the breaker trips and admits at the minimum volume (ADMIT_BREAKER_MIN_VOLUME, 100 units),
    // so 13 smaller entries fit and the SAME decision gets counter CS-20 (evidence: Mxm.Checks --w1a2-cpr9-ids).
    internal static string? EntryIdOverride { get; set; }
    private static string? _resolvedEntryId;
    private static string EntryId => EntryIdOverride ?? (_resolvedEntryId ??= ResolveSameCloseEntryId());

    // Wave 1A-2 (W1A2-F2): every entry decided on the planned-CLOSE close (DecisionTs). Under the NET / σ breaker the executive admits
    // EURUSD h12 AND h24 there (Replay == Cloud == Wave2Eval pendingFills); IA-CP-m2 holds and, on an unexecuted CLOSE, aborts them all.
    private static IReadOnlyList<string>? _sameCloseEntryIds;
    private static IReadOnlyList<string> SameCloseEntryIds => _sameCloseEntryIds ??= ResolveSameCloseEntryIds();
    private static int SameCloseEntries => SameCloseEntryIds.Count;

    private static IReadOnlyList<string> ResolveSameCloseEntryIds()
    {
        var r = RunReplay(Fixture());
        return r.BuildResult().ClosedCycles.Where(c => c.EntryTimeUtcMs == DecisionTs).Select(c => c.PositionId)
            .Concat(r.OpenPositionViews.Where(p => p.EntryTimeUtcMs == DecisionTs).Select(p => p.Id))
            .Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToList();
    }

    private static string ResolveSameCloseEntryId()
    {
        var r = RunReplay(Fixture());
        var ids = r.BuildResult().ClosedCycles.Where(c => c.EntryTimeUtcMs == DecisionTs && c.Symbol == "EURUSD" && c.Direction > 0 && c.HorizonBars == 12).Select(c => c.PositionId)
            .Concat(r.OpenPositionViews.Where(p => p.EntryTimeUtcMs == DecisionTs && p.Symbol == "EURUSD" && p.Direction > 0 && p.HorizonBars == 12).Select(p => p.Id))
            .Distinct(StringComparer.Ordinal).ToList();
        if (ids.Count != 1)
            throw new InvalidOperationException($"CPR9 fixture: expected exactly one EURUSD/h12 long entry decided at {DecisionTs}, found [{string.Join(",", ids)}]");
        return ids[0];
    }
    private const long ReduceTs = 2_026_800_000L;   // manager REDUCE on CS-7, entry CS-8 decided on the same close
    private const string ReduceId = "CS-7";
    private const string ReduceEntryId = "CS-8";
    private const decimal Equity = 1000m;

    private static List<List<CleanSlateReplayBar>> Fixture()
    {
        var stream = TrackAPrA2ExecutiveParityChecks.BuildStream().Select(r => r.ToList()).ToList();
        // Periodic synthetic range spikes (volatility expansion) so the manager escalates a blocked partial reduce to CLOSE.
        for (var s = 0; s < stream.Count; s++)
            if (s % 60 >= 55)
                for (var k = 0; k < stream[s].Count; k++)
                {
                    var b = stream[s][k];
                    var mid = (b.Bid + b.Ask) / 2m;
                    stream[s][k] = b with { High = Math.Max(b.High, mid * 1.02m), Low = Math.Min(b.Low, mid * 0.98m) };
                }
        return stream;
    }

    private static List<List<CleanSlateReplayBar>> WithoutOpen(List<List<CleanSlateReplayBar>> stream, long ts, string symbol)
    {
        var s2 = stream.Select(r => r.ToList()).ToList();
        var i = s2.FindIndex(r => r[0].TimestampUtcMs == ts);
        var j = s2[i].FindIndex(b => b.Symbol == symbol);
        s2[i][j] = s2[i][j] with { Open = null }; // no observed next open: Wave2Eval fail-closed unexecuted
        return s2;
    }

    /// <summary>F-08/F-09 fixture only (#1309 x #1311 interaction): the CPR9 stream trips the NET/sigma family breaker, which clamps
    /// every later admission to the broker minimum volume; at 100u the existing + new EURUSD notional stays far below the 1500 EUR tier,
    /// so the tiered marginal margin equals the zero-notional basis and the oracle loses its discriminating power (0 of 14). The margin
    /// oracle is about the tier basis, not about the breaker, so THIS fixture runs with an explicitly NEUTRAL breaker: Replay's breaker
    /// cycle series is emptied before every step (fewer than MinimumCycles = 8 cycles => not tripped), and the Cloud adapter receives the
    /// explicit neutral breaker state (an explicit breaker wins over the stateless reconstruction; tests-only parameter). Production code
    /// is untouched; every other CPR9 / breaker check keeps the real breaker.</summary>
    private static bool NeutralBreakerFixture;

    private static readonly CleanSlateBreakerState NeutralBreaker = new(false, double.NaN, 0);

    /// <summary>Replay breaker state at the end of the last neutral-breaker tiered session (must stay not tripped).</summary>
    internal static CleanSlateBreakerState? NeutralFixtureReplayBreaker { get; private set; }

    /// <summary>Empties the Replay breaker cycle series before a step; false if the exposed series is not the mutable backing list.</summary>
    private static bool ClearReplayBreakerCycles(CleanSlateCoreSession r)
    {
        if (r.FamilyBreakerCycles is not List<(long CloseUnixMs, double NetIr)> cycles) return false;
        cycles.Clear();
        return true;
    }

    private static CleanSlateCoreSession RunReplay(List<List<CleanSlateReplayBar>> stream, bool neutralBreaker = false)
    {
        var r = new CleanSlateCoreSession(new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, Equity, "CPR9",
            RequireMatureSignal: false, ExecutiveSignalConfig: TrackAPrA2ExecutiveParityChecks.ParitySignalConfig()));
        foreach (var row in stream)
        {
            if (neutralBreaker && !ClearReplayBreakerCycles(r))
                throw new InvalidOperationException("F-08 neutral-breaker fixture: Replay FamilyBreakerCycles is not the mutable backing list.");
            r.StepTimestamp(row[0].TimestampUtcMs, row);
        }
        return r;
    }

    private static CloudBarQuote ToCloud(CleanSlateReplayBar b) => new(
        TimestampUtcMs: b.TimestampUtcMs, Symbol: b.Symbol, AssetClass: b.AssetClass, Factor: b.Factor, Family: b.Family,
        Bid: b.Bid, Ask: b.Ask, High: b.High, Low: b.Low, EurPerUnitPerPrice: b.EurPerUnitPerPrice,
        MarginPerUnitEur: b.MarginPerUnitEur, EntryCostPerUnitEur: b.EntryCostPerUnitEur, CloseCostPerUnitEur: b.CloseCostPerUnitEur,
        AdverseSlippagePrice: b.AdverseSlippagePrice, GapFractionQ99: b.GapFractionQ99, CanCrossClose: b.CanCrossClose,
        MinVolumeUnits: b.MinVolumeUnits, VolumeStepUnits: b.VolumeStepUnits, MaxVolumeUnits: b.MaxVolumeUnits,
        CostBps: b.CostBps, ObservedMarketPrice: b.ObservedMarketPrice, MinimumCommissionEur: b.MinimumCommissionEur,
        SwapPerDayPerUnitEur: b.SwapPerDayPerUnitEur, Open: b.Open,
        DynamicLeverageTiers: b.DynamicLeverageTiers, AccountPreciseLeverage: b.AccountPreciseLeverage);

    // Ledger observation instant. PostFillClose: ledger built from Replay state AFTER StepTimestamp(ts) (positions closed at the
    // open of bar ts are already gone). PreFillOpen: ledger built from Replay state BEFORE StepTimestamp(ts), i.e. the broker book
    // at the open of bar ts before any fill of that open (cBot OnBar runs when the new bar opens).
    private enum LedgerAt { PostFillClose, PreFillOpen }

    private sealed record CloudRun(CleanSlateCloudStatelessAdapter Cloud, List<(long Ts, CloudActiveManagementIntent Intent)> Management,
        int Halts, Dictionary<long, List<string>> LedgerIdsAt,
        Dictionary<long, List<CloudAdvisoryOrderIntent>> IntentsAt, Dictionary<long, List<CloudEvaluatedDecision>> DecisionsAt,
        List<CleanSlateGateAccountTrace> GateAccountTrace);

    /// <summary>Cloud fed with the broker ledger a stateless adapter would observe: positions decided before this close
    /// (entries decided at this close are still pending entries, filled at the next open).</summary>
    // historyClosing: broker-history semantics of CloudBrokerDealRaw.TimestampUtcMs (ClosingTime). Replay realized deals carry the
    // decision-bar open of a next-open fill; broker History records the fill instant, one H1 later. With historyClosing the deal
    // timestamps are shifted by one H1 and each deal carries EntryTimeUtcMs of its closed cycle (as cBot History does).
    // observeCloseOfFillBar: evaluate the fill bar with the ledger observed at the CLOSE of the fill bar (real cBot moment).
    // supplyNextOpen: pass the opens of the bar opening at each decision close (cBot supplies the forming bar open).
    private static CloudRun RunCloud(List<List<CleanSlateReplayBar>> stream, LedgerAt ledgerAt = LedgerAt.PostFillClose,
        string? dropBeforeFillId = null, long dropAtTs = 0, bool historyClosing = false, bool observeCloseOfFillBar = false,
        long? dropClosingTimeMs = null, bool supplyNextOpen = true, bool omitClosingEvidence = false,
        string? omitNextOpenSymbolAtDecision = null, string? dropAtDecisionId = null, bool realisticLedgerAtFill = false,
        bool brokerCommissionsOnLedger = false, bool intrabarRangeObserved = false, bool brokerHistoryFields = false,
        decimal brokerFreeShortfallEur = 0m, decimal brokerMarginFraction = 1m, string? cloudPendingSymbol = null, decimal cloudPendingMarginEur = 0m)
    {
        var sigCfg = TrackAPrA2ExecutiveParityChecks.ParitySignalConfig();
        var replay = new CleanSlateCoreSession(new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, Equity, "CPR9",
            RequireMatureSignal: false, ExecutiveSignalConfig: sigCfg));
        var cloud = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("CPR9", requireMatureSignal: false) with { ExecutiveSignalConfig = sigCfg });
        cloud.ReconstructFromBrokerLedger(new CloudBrokerLedgerSnapshot("acct", "EUR", 0, Equity, Equity, 0, Equity,
            Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>()),
            initialBalanceOverrideEur: Equity);
        var mgmt = new List<(long, CloudActiveManagementIntent)>();
        var intentsAt = new Dictionary<long, List<CloudAdvisoryOrderIntent>>();
        var decisionsAt = new Dictionary<long, List<CloudEvaluatedDecision>>();
        var ledgerIds = new Dictionary<long, List<string>>();
        var halts = 0;
        var gateTrace = new List<CleanSlateGateAccountTrace>();
        foreach (var row in stream)
        {
            var ts = row[0].TimestampUtcMs;
            var pre = replay.OpenPositionViews.ToList();
            if (NeutralBreakerFixture && !ClearReplayBreakerCycles(replay))
                throw new InvalidOperationException("F-08 neutral-breaker fixture: Replay FamilyBreakerCycles is not the mutable backing list.");
            replay.StepTimestamp(ts, row);
            var eq = replay.ExecutiveDecisions[^1].Partition.EquityEur;
            var cycles = replay.BuildResult().ClosedCycles;
            var deals = replay.BuildResult().BrokerRealizedDeals.Where(d => d.TimestampUtcMs <= ts)
                .Select(d =>
                {
                    var cyc = cycles.FirstOrDefault(c => c.DealId == d.DealId);
                    var closeT = d.TimestampUtcMs; // Replay exit timestamp of a next-open fill is the fill-bar open = broker ClosingTime
                    if (historyClosing && dropBeforeFillId is not null && cyc is not null && cyc.PositionId == dropBeforeFillId && cyc.ExitTimeUtcMs == dropAtTs && dropClosingTimeMs is long dct)
                        closeT = dct;
                    // Wave 1A-2: the cBot reads Label and VolumeUnits of every History deal (MxmCloud.CleanSlate.cs); the stateless Cloud
                    // breaker prices each MXM cycle in σ units from them. Without them Cloud saw zero family cycles while Replay's NET / σ
                    // breaker tripped (fixture-only Replay != Cloud breaker divergence).
                    // brokerHistoryFields (#501 root-cause, class b): the broker History a cBot reads, mirrored exactly as the IA-CP-i2
                    // parity harness does (Gate1IaCpI2IntrabarPeakChecks): execution instant = bar close (Replay stamps the bar open) and
                    // side / volume / entry time / entry and closing price of the closed cycle. Without them a deal closed AT the bar close
                    // (e.g. HORIZON_EXIT at the close mark) cannot enter the Cloud simultaneous intrabar peak that Replay observes.
                    if (brokerHistoryFields)
                        return new CloudBrokerDealRaw(d.DealId + 1, d.TimestampUtcMs + HourMs, d.Symbol, d.NetProfitEur, AfterSameTimestampCashFlows: d.AfterSameTimestampCashFlows,
                            EntryTimeUtcMs: cyc?.EntryTimeUtcMs, EntryPrice: cyc?.EntryPrice, ClosingPrice: cyc?.ExitPrice, Direction: cyc?.Direction, VolumeUnits: cyc?.VolumeUnits,
                            Label: cyc is null ? null : CleanSlateOrderLabel.Format(cyc.HorizonBars, cyc.Symbol, cyc.Direction, cyc.EntryTimeUtcMs));
                    return new CloudBrokerDealRaw(d.DealId + 1, closeT, d.Symbol, d.NetProfitEur, AfterSameTimestampCashFlows: d.AfterSameTimestampCashFlows,
                        EntryTimeUtcMs: historyClosing && !omitClosingEvidence && cyc is not null ? cyc.EntryTimeUtcMs : null,
                        VolumeUnits: cyc?.VolumeUnits,
                        Label: cyc is null ? null : CleanSlateOrderLabel.Format(cyc.HorizonBars, cyc.Symbol, cyc.Direction, cyc.EntryTimeUtcMs));
                }).ToList();
            Dictionary<string, decimal?>? nextOpen = null;
            if (supplyNextOpen)
            {
                nextOpen = new Dictionary<string, decimal?>(StringComparer.Ordinal);
                var ni = stream.FindIndex(r => r[0].TimestampUtcMs == ts) + 1;
                if (ni < stream.Count && stream[ni][0].TimestampUtcMs == ts + HourMs)
                    foreach (var nb in stream[ni])
                        if (!(omitNextOpenSymbolAtDecision is not null && ts == DecisionTs && nb.Symbol == omitNextOpenSymbolAtDecision))
                            nextOpen[nb.Symbol] = nb.Open;
            }
            var fillObservation = ts == DecisionTs + HourMs || ts == ReduceTs + HourMs;
            var source = fillObservation && !observeCloseOfFillBar && ledgerAt == LedgerAt.PreFillOpen ? pre : replay.OpenPositionViews;
            // Disappeared before the fill: absent from the book already at the decision close (= open of F) and at the close of F.
            var dropHere = dropBeforeFillId is not null && (ts == dropAtTs) && (observeCloseOfFillBar || ledgerAt == LedgerAt.PreFillOpen);
            var pos = source.Where(p => p.EntryTimeUtcMs < ts).Where(p => !(dropAtDecisionId is not null && ts == DecisionTs && p.Id == dropAtDecisionId)).Where(p => !(realisticLedgerAtFill && ts >= DecisionTs + HourMs && SameCloseEntryIds.Contains(p.Id))).Where(p => !(dropHere && p.Id == dropBeforeFillId)).Select(p =>
            {
                var b = row.FirstOrDefault(x => x.Symbol == p.Symbol) ?? row[0];
                return new CloudBrokerOpenPositionRaw(p.Id, p.Symbol, p.Factor, "TREND", p.Direction, p.VolumeUnits, p.EntryTimeUtcMs,
                    p.EntryPrice, p.StopPrice, b.AdverseSlippagePrice, b.EurPerUnitPerPrice, b.GapFractionQ99, b.CanCrossClose,
                    0m, brokerCommissionsOnLedger ? p.VolumeUnits * b.CloseCostPerUnitEur : 0m, brokerCommissionsOnLedger ? b.MinimumCommissionEur : 0m, 0m,
                    p.MarginEur, 0m, p.BarsHeld, CleanSlateOrderLabel.Format(p.HorizonBars, p.Symbol, p.Direction, p.EntryTimeUtcMs));
            }).ToList();
            var bal = Equity + deals.Sum(d => d.NetProfitEur);
            if (pos.Count > 0) pos[0] = pos[0] with { FloatingNetProfitEur = eq - bal };
            var m = pos.Sum(p => p.MarginEur);
            // F-11c: a broker Account.Margin BELOW the margin the adapter commits for the book (brokerMarginFraction < 1, e.g. hedged-account
            // netting: the difference is committed beyond the broker Margin) and a broker FreeMargin BELOW E − Margin (brokerFreeShortfallEur);
            // defaults (1, 0) = the F-09 ledger. (A resting pending order was tried first: the executive emits no candidate then.)
            var bm = m * brokerMarginFraction;
            // F-11d (audit @94f19393 M-2): a broker pending entry order resting on the book, its margin reserved beyond the broker Margin.
            List<CloudBrokerPendingOrderRaw>? pendingRaw = null;
            if (cloudPendingSymbol is not null && row.FirstOrDefault(x => x.Symbol == cloudPendingSymbol) is { } pb)
                pendingRaw = new List<CloudBrokerPendingOrderRaw> { new("PO-F11D", pb.Symbol, pb.Factor, pb.Family, 1, pb.MinVolumeUnits, pb.Ask, pb.Ask * 0.99m,
                    pb.AdverseSlippagePrice, pb.EurPerUnitPerPrice, pb.GapFractionQ99, pb.CanCrossClose, 0m, 0m, cloudPendingMarginEur) };
            var led = new CloudBrokerLedgerSnapshot("acct", "EUR", ts, bal, eq, bm, eq - bm - brokerFreeShortfallEur, Array.Empty<CloudBrokerCashFlowRaw>(), deals, pos, pendingRaw);
            ledgerIds[ts] = pos.Select(p => p.PositionId).ToList();
            var res = cloud.EvaluateClosedBarTimestamp(ts, row.Select(b => ToCloud(b) with { IntrabarRangeObserved = intrabarRangeObserved }).ToList(), led, nextBarOpenBySymbol: nextOpen,
                breaker: NeutralBreakerFixture ? NeutralBreaker : null);
            if (observeCloseOfFillBar && ts + HourMs == DecisionTs + HourMs && nextOpen is not null)
            {
                // Real cBot order: the decision close D is evaluated at the open of F; the fill bar F is evaluated at the close of F.
            }
            if (res.State != CloudStatelessOperationalState.Operational) halts++;
            foreach (var mi in res.ActiveManagementIntents ?? Array.Empty<CloudActiveManagementIntent>()) mgmt.Add((ts, mi));
            intentsAt[ts] = res.AdvisoryOrderIntents.ToList();
            decisionsAt[ts] = res.Decisions.ToList();
            gateTrace.AddRange(cloud.LastBarGateAccountTrace);

        }
        return new CloudRun(cloud, mgmt, halts, ledgerIds, intentsAt, decisionsAt, gateTrace);
    }

    /// <summary>Free margin unică (F-11c): the Cloud adapter on the F-09 ledger with a broker FreeMargin below E − Margin and a broker
    /// Margin below the committed book margin; returns its gate evaluations and the number of non-operational bars.</summary>
    internal static (IReadOnlyList<CleanSlateGateAccountTrace> Trace, int Halts) Wave1aFollowupCloudBrokerFreeGateTrace(
        IReadOnlyList<DynamicLeverageTierSpec> tiers, decimal accountLeverage, decimal brokerFreeShortfallEur, decimal brokerMarginFraction)
    {
        var fx = Fixture().Select(row => row.Select(b => b with { DynamicLeverageTiers = tiers, AccountPreciseLeverage = accountLeverage }).ToList()).ToList();
        var c = RunCloud(fx, intrabarRangeObserved: true, brokerHistoryFields: true, brokerFreeShortfallEur: brokerFreeShortfallEur, brokerMarginFraction: brokerMarginFraction);
        return (c.GateAccountTrace, c.Halts);
    }

    /// <summary>F-11d (audit @94f19393 M-2): the Cloud adapter on the F-09 ledger with a broker pending entry order (reserved margin
    /// pendingMarginEur) resting on one symbol; the first symbol of the fixture whose session still evaluates candidates is used.</summary>
    internal static (string Symbol, IReadOnlyList<CleanSlateGateAccountTrace> Trace, int Halts) Wave1aFollowupCloudPendingGateTrace(
        IReadOnlyList<DynamicLeverageTierSpec> tiers, decimal accountLeverage, decimal pendingMarginEur)
    {
        var fx = Fixture().Select(row => row.Select(b => b with { DynamicLeverageTiers = tiers, AccountPreciseLeverage = accountLeverage }).ToList()).ToList();
        foreach (var sym in fx.SelectMany(r => r.Select(b => b.Symbol)).Distinct().OrderBy(s => s, StringComparer.Ordinal))
        {
            var c = RunCloud(fx, intrabarRangeObserved: true, brokerHistoryFields: true, cloudPendingSymbol: sym, cloudPendingMarginEur: pendingMarginEur);
            if (c.GateAccountTrace.Count > 0) return (sym, c.GateAccountTrace, c.Halts);
        }
        return ("", Array.Empty<CleanSlateGateAccountTrace>(), 0);
    }

    /// <summary>Free margin unică (F-11b): Replay-only session on the same fixture with non-terminating tiered leverages (28-digit
    /// position margins) and a broker pending entry order resting on the book with a 28-digit reserved margin (a reservation beyond
    /// the broker Margin, as cTrader reports pending orders); returns its gate evaluations (Core inputs + received pair).</summary>
    internal static IReadOnlyList<CleanSlateGateAccountTrace> Wave1aFollowupAdversarialMarginReplayGateTrace(IReadOnlyList<DynamicLeverageTierSpec> tiers, decimal accountLeverage, decimal pendingMarginEur)
    {
        var fx = Fixture().Select(row => row.Select(b => b with { DynamicLeverageTiers = tiers, AccountPreciseLeverage = accountLeverage }).ToList()).ToList();
        var r = new CleanSlateCoreSession(new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, Equity, "CPR9",
            RequireMatureSignal: false, ExecutiveSignalConfig: TrackAPrA2ExecutiveParityChecks.ParitySignalConfig()));
        foreach (var row in fx)
        {
            var b = row[^1];
            var pending = new[] { new CleanSlateReplayPendingOrder("PO-F11B", b.Symbol, b.Factor, b.Family, 1, b.MinVolumeUnits, b.Ask,
                b.Ask * 0.99m, b.AdverseSlippagePrice, b.EurPerUnitPerPrice, b.GapFractionQ99, b.CanCrossClose, 0m, 0m, pendingMarginEur, b.Ask) };
            r.StepTimestamp(row[0].TimestampUtcMs, row, null, pending);
        }
        return r.GateAccountTrace;
    }

    /// <summary>Wave 1A (audit M2 / T2): the Core APM budgets actually fed to the manager by the Replay session and by the Cloud
    /// adapter on this same deterministic CPR9 scenario (normal decision path, nothing injected).</summary>
    internal static (IReadOnlyList<(long TimestampUtcMs, ActiveManagementBudget Budget)> Replay, IReadOnlyList<(long TimestampUtcMs, ActiveManagementBudget Budget)> Cloud) Wave1aApmBudgetSessions()
    {
        var fx = Fixture();
        // The broker ledger carries the real close commission and the per-side minimum (as cTrader reports them), so the Cloud book is the
        // SAME Held + Pending book as Replay's and the two budgets are comparable exactly (T2-32).
        return (RunReplay(fx).ActiveManagementBudgets, RunCloud(fx, brokerCommissionsOnLedger: true).Cloud.ActiveManagementBudgets);
    }

    /// <summary>Wave 1A (E488): the shared Replay session (same fixture as T2-28 / T2-32) for the existing-notional basis evidence.</summary>
    internal static CleanSlateCoreSession Wave1aReplaySession(bool portfolioRanking = false)
    {
        // Same stream, with broker tiered DynamicLeverage terms so every admitted candidate reaches the post-sizing margin check;
        // optionally through the portfolio candidate ranker (audit M3c session evidence).
        var tiers = new[] { new DynamicLeverageTierSpec(1_000_000m, 30m) };
        var r = new CleanSlateCoreSession(new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, Equity, "CPR9",
            RequireMatureSignal: false, ExecutiveSignalConfig: TrackAPrA2ExecutiveParityChecks.ParitySignalConfig()) with { UsePortfolioCandidateRanking = portfolioRanking, SignalMode = portfolioRanking ? ExecutiveSignalMode.LegacyMhTsr : ExecutiveSignalMode.NativeExecutiveAuthority });
        foreach (var row in Fixture())
            r.StepTimestamp(row[0].TimestampUtcMs, row.Select(b => b with { DynamicLeverageTiers = tiers, AccountPreciseLeverage = 30m }).ToList());
        return r;
    }

    /// <summary>Wave 1A follow-up (m-N2 / A5): the CPR9 stream with broker tiered DynamicLeverage terms on every bar, run through the
    /// Replay session and through the Cloud adapter fed with the Replay-derived broker ledger (same book). Returns the Replay decisions
    /// (ReservedMarginEur = the margin each admitted decision consumed = its position MarginEur), the Replay post-sizing existing-notional
    /// records (to pair in evaluation order), the bars by (timestamp, symbol), and every Cloud decision (ReservedMarginEur = consumed).</summary>
    internal static (IReadOnlyList<CleanSlateReplayDecisionRecord> ReplayDecisions,
        List<(long TimestampUtcMs, string Symbol, string Phase, decimal NotionalEur)> PostSizing,
        Dictionary<(long, string), CleanSlateReplayBar> Bars, List<CloudEvaluatedDecision> CloudDecisions,
        IReadOnlyList<CleanSlateGateAccountTrace> ReplayGateTrace, IReadOnlyList<CleanSlateGateAccountTrace> CloudGateTrace)
        Wave1aFollowupTieredSessions(IReadOnlyList<DynamicLeverageTierSpec> tiers, decimal accountLeverage)
    {
        var fx = Fixture().Select(row => row.Select(b => b with { DynamicLeverageTiers = tiers, AccountPreciseLeverage = accountLeverage }).ToList()).ToList();
        // Neutral breaker ONLY in this F-08/F-09 fixture (see NeutralBreakerFixture); restored in finally.
        NeutralBreakerFixture = true;
        try
        {
            var r = RunReplay(fx, neutralBreaker: true);
            NeutralFixtureReplayBreaker = r.LastFamilyBreaker;
            var post = r.ExistingSymbolNotionalTrace.Where(t => t.Phase == CleanSlateCoreSession.ExistingNotionalPhasePostSizing).ToList();
            var bars = new Dictionary<(long, string), CleanSlateReplayBar>();
            foreach (var row in fx) foreach (var b in row) bars[(b.TimestampUtcMs, b.Symbol)] = b;
            // F-09 root-cause (class b, test harness): the cBot passes the real closed-bar High/Low of every exposure symbol as
            // intrabarRangeBars with IntrabarRangeObserved = true (MxmCloud.CleanSlate.cs BuildCleanSlateIntrabarRangeBars), exactly what
            // Replay observes with ObserveIntrabarFloatingPeak (default true). Without it the adapter cannot certify the intrabar peak.
            var cloud = RunCloud(fx, intrabarRangeObserved: true, brokerHistoryFields: true);
            return (r.BuildResult().Decisions, post, bars, cloud.DecisionsAt.OrderBy(k => k.Key).SelectMany(k => k.Value).ToList(),
                r.GateAccountTrace, cloud.GateAccountTrace);
        }
        finally
        {
            NeutralBreakerFixture = false;
        }
    }

    private static bool ReplayHasEntry(CleanSlateCoreSession r, long ts, string id) =>
        r.BuildResult().ClosedCycles.Any(c => c.PositionId == id && c.EntryTimeUtcMs == ts) ||
        r.OpenPositionViews.Any(p => p.Id == id && p.EntryTimeUtcMs == ts);

    /// <summary>Wave 1A-2 diagnostic (--w1a2-cpr9-ids): every Replay position whose entry was decided in [ReduceTs, DecisionTs] with its
    /// sequence id, and every admitted decision in that window; reproduces the CS-16 -> CS-20 id shift of the same-close entry.</summary>
    internal static int DescribeEntryIds()
    {
        var r = RunReplay(Fixture());
        var res = r.BuildResult();
        var rows = res.ClosedCycles.GroupBy(c => c.PositionId).Select(g => (Id: g.Key, g.First().Symbol, g.First().Direction, Units: g.Sum(c => c.VolumeUnits), g.First().EntryTimeUtcMs, Exit: g.Max(c => c.ExitTimeUtcMs), Reason: string.Join("+", g.Select(c => c.ExitReason))))
            .Concat(r.OpenPositionViews.Select(p => (Id: p.Id, p.Symbol, p.Direction, Units: p.VolumeUnits, p.EntryTimeUtcMs, Exit: -1L, Reason: "OPEN")))
            .Where(x => x.EntryTimeUtcMs >= ReduceTs && x.EntryTimeUtcMs <= DecisionTs).OrderBy(x => x.EntryTimeUtcMs).ThenBy(x => int.Parse(x.Id[3..], System.Globalization.CultureInfo.InvariantCulture));
        foreach (var x in rows)
            Console.WriteLine(System.FormattableString.Invariant($"CPR9_ID {x.Id} entryTs={x.EntryTimeUtcMs} {x.Symbol} dir={x.Direction} units={x.Units} exitTs={x.Exit} exit={x.Reason}"));
        foreach (var d in res.Decisions.Where(d => d.Admitted && d.TimestampUtcMs >= ReduceTs && d.TimestampUtcMs <= DecisionTs))
            Console.WriteLine(System.FormattableString.Invariant($"CPR9_ADMIT ts={d.TimestampUtcMs} {d.Symbol}/h{d.Horizon} dir={d.Direction} units={d.VolumeUnits} reason={d.Reason}"));
        Console.WriteLine(System.FormattableString.Invariant($"CPR9_ENTRY_ID_RESOLVED {EntryId} presentAtDecision={ReplayHasEntry(r, DecisionTs, EntryId)}"));
        {
            var fxu = WithoutOpen(Fixture(), DecisionTs + HourMs, "EURUSD");
            var ru = RunReplay(fxu); var cu = RunCloud(fxu);
            static string S(string s, int h, bool a, string reason, decimal v) => s + "/h" + h.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + (a ? "ADMIT " + v.ToString("0.########", System.Globalization.CultureInfo.InvariantCulture) : reason);
            var rByTs = ru.BuildResult().Decisions.GroupBy(d => d.TimestampUtcMs).ToDictionary(g => g.Key, g => string.Join(";", g.Select(d => S(d.Symbol, d.Horizon, d.Admitted, d.Reason, d.VolumeUnits)).OrderBy(x => x, StringComparer.Ordinal)));
            var shown = 0; var mism = 0;
            foreach (var kv in cu.DecisionsAt.OrderBy(k => k.Key))
            {
                var c = string.Join(";", kv.Value.Select(d => S(d.Symbol, d.HorizonBars, d.Admitted, d.Reason, d.VolumeUnits)).OrderBy(x => x, StringComparer.Ordinal));
                var rs = rByTs.TryGetValue(kv.Key, out var rr) ? rr : "";
                if (rs != c) { mism++; if (shown++ < 12) Console.WriteLine(System.FormattableString.Invariant($"CPR9_UNX_DEC_MISMATCH ts={kv.Key} R[{rs}] C[{c}]")); }
            }
            foreach (var (tag, sets) in new[] { ("R", ru.ExecutiveDecisions), ("C", cu.Cloud.ExecutiveDecisions) })
                foreach (var es in sets.Where(e => e.DecisionTimeUtcMs == DecisionTs))
                    Console.WriteLine($"CPR9_UNX_EXEC {tag} ts={es.DecisionTimeUtcMs} open=[{string.Join(",", es.OpenSymbolHorizons.Select(o => o.Symbol + "/h" + o.HorizonHours))}] executable=[{string.Join(",", es.ExecutableSignals.Select(s => s.Symbol + "/h" + s.HorizonHours + "/d" + s.Direction))}] decisions=[{string.Join(";", es.Decisions.Select(d => d.ToString()))}]");
            var openAtD = ru.BuildResult().ClosedCycles.Where(c => c.EntryTimeUtcMs < DecisionTs && c.ExitTimeUtcMs >= DecisionTs).Select(c => c.PositionId + "/h" + c.HorizonBars + "@" + c.EntryTimeUtcMs + "->" + c.ExitTimeUtcMs + ":" + c.ExitReason);
            Console.WriteLine($"CPR9_UNX_REPLAY_POS_SPANNING_D [{string.Join(";", openAtD)}]");
            Console.WriteLine(System.FormattableString.Invariant($"CPR9_UNX_DEC_MISMATCHES {mism} replayBreaker={ru.LastFamilyBreaker} cloudBreaker={cu.Cloud.LastReconstructedBreaker} cloudUnpriceable={cu.Cloud.BreakerUnpriceableCycleCount}"));
        }
        var fails = 0;
        foreach (var ov in new string?[] { "CS-16", null })
        {
            EntryIdOverride = ov;
            var f = new List<string>();
            Run((ok, name) => { if (!ok) f.Add(name.Length > 160 ? name[..160] : name); });
            Console.WriteLine($"CPR9_RUN entryId={EntryId} failures={f.Count}");
            foreach (var n in f) Console.WriteLine("  FAIL " + n);
            if (ov is null) fails = f.Count;
        }
        EntryIdOverride = null;
        return fails == 0 ? 0 : 1;
    }

    internal static void Run(Action<bool, string> check)
    {
        var fx = Fixture();

        // Reference run: the manager itself plans a full active CLOSE, executed at the next open.
        var exec = RunReplay(fx);
        var closeDec = exec.ActiveManagementDecisions.Where(d => d.TimestampUtcMs == DecisionTs && d.Decision.PositionId == CloseId).ToList();
        var closeCycle = exec.BuildResult().ClosedCycles.Where(c => c.PositionId == CloseId && c.ExitTimeUtcMs == DecisionTs + HourMs).ToList();
        check(closeDec.Count == 1 && closeDec[0].Decision.Action == ActivePositionAction.Close &&
              closeDec[0].Decision.Decision.ReasonCode == "CLOSE_EMERGENCY_VOLATILITY_NO_PARTIAL_HEADROOM" &&
              closeCycle.Count == 1 && closeCycle[0].ExitReason == CleanSlateActivePositionManager.ExitReasonEmergencyVolatilityClose,
            $"CPR9-0: fixture produces a planned active CLOSE from CleanSlateActivePositionManager itself (decision={(closeDec.Count == 1 ? closeDec[0].Decision.Action + ":" + closeDec[0].Decision.Decision.ReasonCode : "none")}, fill={(closeCycle.Count == 1 ? closeCycle[0].ExitReason : "none")})");

        // Wave 1A-2 (W1A2-F2): the decision at DecisionTs admits EURUSD h12 and h24 (NET / σ breaker tripped: minimum volume).
        var sameClose = string.Join(",", SameCloseEntryIds.Select(id => id + "/h" + (exec.OpenPositionViews.FirstOrDefault(p => p.Id == id)?.HorizonBars ?? exec.BuildResult().ClosedCycles.First(c => c.PositionId == id).HorizonBars)));
        check(SameCloseEntries == 2 && SameCloseEntryIds.Contains(EntryId) &&
              exec.BuildResult().Decisions.Count(d => d.TimestampUtcMs == DecisionTs && d.Admitted && d.Symbol == "EURUSD") == SameCloseEntries,
            $"CPR9-0b: the planned-CLOSE close admits {SameCloseEntries} EURUSD entries (h12 = {EntryId}), every one held by IA-CP-m2 (entries=[{sameClose}])");

        // Control A: executed active CLOSE -> the entries decided on the same close are kept.
        var execEntry = SameCloseEntryIds.All(id => ReplayHasEntry(exec, DecisionTs, id));
        check(execEntry && exec.HeldEntryFillsReleased == SameCloseEntries && exec.HeldEntryFillsAbortedOnUnexecutedActiveClose == 0 &&
              exec.AbortedEmittedCandidates.Count == 0,
            $"CPR9-1: control, executed active CLOSE does not abandon the same-close entry (entryPresent={execEntry}, released={exec.HeldEntryFillsReleased}, aborted={exec.HeldEntryFillsAbortedOnUnexecutedActiveClose})");

        // Unexecuted planned CLOSE: no observed open on the fill bar.
        var unx = RunReplay(WithoutOpen(fx, DecisionTs + HourMs, "EURUSD"));
        var unxDec = unx.ActiveManagementDecisions.Where(d => d.TimestampUtcMs == DecisionTs && d.Decision.PositionId == CloseId).ToList();
        var unxEntry = SameCloseEntryIds.Any(id => ReplayHasEntry(unx, DecisionTs, id));
        var unxCloseFilled = unx.BuildResult().ClosedCycles.Any(c => c.PositionId == CloseId && c.ExitTimeUtcMs == DecisionTs + HourMs &&
            c.ExitReason == CleanSlateActivePositionManager.ExitReasonEmergencyVolatilityClose);
        check(unxDec.Count == 1 && unxDec[0].Decision.Action == ActivePositionAction.Close && !unxCloseFilled &&
              unx.ActiveManagementUnexecuted >= 1 && !unxEntry && unx.HeldEntryFillsAbortedOnUnexecutedActiveClose == SameCloseEntries,
            $"CPR9-2: IA-CP-m2 Replay abandons the pending entry of the same decision when the planned active CLOSE is unexecuted (closeUnexecuted={!unxCloseFilled}, entryPresent={unxEntry}, aborted={unx.HeldEntryFillsAbortedOnUnexecutedActiveClose}, unexecuted={unx.ActiveManagementUnexecuted})");
        var abortedOk = unx.AbortedEmittedCandidates.Count == SameCloseEntries &&
            unx.AbortedEmittedCandidates.All(a => a.DecisionTimeUtcMs == DecisionTs && a.Candidate.Symbol == "EURUSD" &&
                !unx.ExecutiveEmittedCandidates.Any(e => e.DecisionTimeUtcMs == DecisionTs && e.Candidate.Symbol == "EURUSD" && e.HorizonHours == a.HorizonHours));
        check(abortedOk && exec.ExecutiveEmittedCandidates.Any(e => e.DecisionTimeUtcMs == DecisionTs && e.Candidate.Symbol == "EURUSD"),
            $"CPR9-3: IA-CP-m2 Replay emitted-candidate digest drops exactly the abandoned entry (abortedEmitted={unx.AbortedEmittedCandidates.Count}, emittedAtDecisionInExecutedRun={exec.ExecutiveEmittedCandidates.Count(e => e.DecisionTimeUtcMs == DecisionTs)})");

        // Control B: unexecuted REDUCE does not trigger the abort.
        var red = RunReplay(WithoutOpen(fx, ReduceTs + HourMs, "EURUSD"));
        var redDec = red.ActiveManagementDecisions.Where(d => d.TimestampUtcMs == ReduceTs && d.Decision.PositionId == ReduceId).ToList();
        var redEntry = ReplayHasEntry(red, ReduceTs, ReduceEntryId);
        check(redDec.Count == 1 && redDec[0].Decision.Action == ActivePositionAction.Reduce && red.ActiveManagementUnexecuted >= 1 &&
              redEntry && red.HeldEntryFillsAbortedOnUnexecutedActiveClose == 0,
            $"CPR9-4: control, unexecuted REDUCE does not abandon the same-close entry (decision={(redDec.Count == 1 ? redDec[0].Decision.Action.ToString() : "none")}, unexecuted={red.ActiveManagementUnexecuted}, entryPresent={redEntry}, aborted={red.HeldEntryFillsAbortedOnUnexecutedActiveClose})");

        // Cloud: same fixture, manager CLOSE through the normal Cloud decision path.
        // Executed-CLOSE control observes the ledger at the open of the fill bar (before the fill removes CS-6).
        var cExec = RunCloud(fx, historyClosing: true, observeCloseOfFillBar: true);
        var cUnx = RunCloud(WithoutOpen(fx, DecisionTs + HourMs, "EURUSD"));
        var cRed = RunCloud(WithoutOpen(fx, ReduceTs + HourMs, "EURUSD"), historyClosing: true, observeCloseOfFillBar: true);
        var cClose = cUnx.Management.Where(x => x.Ts == DecisionTs && x.Intent.PositionId == CloseId).ToList();
        check(cExec.Halts == 0 && cUnx.Halts == 0 && cRed.Halts == 0 && cClose.Count == 1 &&
              cClose[0].Intent.Action == ActivePositionAction.Close && cClose[0].Intent.ReasonCode == "CLOSE_EMERGENCY_VOLATILITY_NO_PARTIAL_HEADROOM",
            $"CPR9-5: Cloud manager emits the same planned active CLOSE (halts={cExec.Halts}/{cUnx.Halts}/{cRed.Halts}, intent={(cClose.Count == 1 ? cClose[0].Intent.Action + ":" + cClose[0].Intent.ReasonCode : "none")})");
        bool CloudStillEmitted(CloudRun c) => c.Cloud.AbortedEmittedCandidates.Any(a => c.Cloud.ExecutiveEmittedCandidates.Any(e =>
            e.DecisionTimeUtcMs == DecisionTs && e.Candidate.Symbol == "EURUSD" && e.HorizonHours == a.HorizonHours));
        var cUnxEmittedAtDecision = CloudStillEmitted(cUnx);
        var cExecEmittedAtDecision = cExec.Cloud.ExecutiveEmittedCandidates.Any(e => e.DecisionTimeUtcMs == DecisionTs && e.Candidate.Symbol == "EURUSD");
        check(cUnx.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == SameCloseEntries && cUnx.Cloud.AbortedEmittedCandidates.Count == SameCloseEntries &&
              cUnx.Cloud.AbortedEmittedCandidates.All(a => a.DecisionTimeUtcMs == DecisionTs) && !cUnxEmittedAtDecision,
            $"CPR9-6: IA-CP-m2 Cloud abandons the pending entry and drops it from the emitted-candidate digest when the planned active CLOSE is unexecuted (aborted={cUnx.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose}, abortedEmitted={cUnx.Cloud.AbortedEmittedCandidates.Count}, stillEmitted={cUnxEmittedAtDecision})");
        check(cExec.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == 0 && cExecEmittedAtDecision &&
              cRed.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == 0,
            $"CPR9-7: Cloud controls, executed active CLOSE and unexecuted REDUCE do not abandon entries (executedCloseAborted={cExec.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose}, unexecutedReduceAborted={cRed.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose}, entryEmitted={cExecEmittedAtDecision})");

        // Replay/Cloud digest parity of the abandonment: same aborted candidate identity on both surfaces.
        static string AbortedKey(ExecutiveEmittedCandidate a) => a.DecisionTimeUtcMs.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/" + a.Candidate.Symbol + "/h" + a.HorizonHours.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var sameAborted = unx.AbortedEmittedCandidates.Count == SameCloseEntries && cUnx.Cloud.AbortedEmittedCandidates.Count == SameCloseEntries &&
            unx.AbortedEmittedCandidates.Select(AbortedKey).OrderBy(x => x, StringComparer.Ordinal)
                .SequenceEqual(cUnx.Cloud.AbortedEmittedCandidates.Select(AbortedKey).OrderBy(x => x, StringComparer.Ordinal), StringComparer.Ordinal);
        check(sameAborted,
            $"CPR9-8: the abandoned emitted candidates are the same (decision, symbol, horizon) set in Replay and Cloud (same={sameAborted}, R=[{string.Join(",", unx.AbortedEmittedCandidates.Select(AbortedKey))}], C=[{string.Join(",", cUnx.Cloud.AbortedEmittedCandidates.Select(AbortedKey))}])");

        // IA-CP-m3: the real cBot observes the ledger of the fill bar F at the CLOSE of F (OnBar at the open of F+1 evaluates the
        // just-closed F). Ledger = Replay state after StepTimestamp(F) (post-close), broker-history ClosingTime semantics.
        const long FillTs = DecisionTs + HourMs;
        static bool H12(CloudAdvisoryOrderIntent i, long ts) => i.Symbol == "EURUSD" && i.HorizonBars == 12 && i.TimestampUtcMs == ts;
        var oExec = RunCloud(fx, historyClosing: true, observeCloseOfFillBar: true);
        var oGone = RunCloud(fx, dropBeforeFillId: CloseId, dropAtTs: FillTs, historyClosing: true, observeCloseOfFillBar: true, dropClosingTimeMs: DecisionTs);
        var oGoneNoOpen = RunCloud(WithoutOpen(fx, FillTs, "EURUSD"), dropBeforeFillId: CloseId, dropAtTs: FillTs, historyClosing: true, observeCloseOfFillBar: true, dropClosingTimeMs: DecisionTs);
        var oUnx = RunCloud(WithoutOpen(fx, FillTs, "EURUSD"), historyClosing: true, observeCloseOfFillBar: true);
        var oRed = RunCloud(WithoutOpen(fx, ReduceTs + HourMs, "EURUSD"), historyClosing: true, observeCloseOfFillBar: true);
        var oNoEvidence = RunCloud(fx, historyClosing: true, observeCloseOfFillBar: true, omitClosingEvidence: true);
        // Same observations without supplied next opens: resolved at the evaluation of F (close of F), where IA-CP-m3 applies.
        var lExec = RunCloud(fx, historyClosing: true, observeCloseOfFillBar: true, supplyNextOpen: false);
        var lGone = RunCloud(fx, dropBeforeFillId: CloseId, dropAtTs: FillTs, historyClosing: true, observeCloseOfFillBar: true, dropClosingTimeMs: DecisionTs, supplyNextOpen: false);
        var lNoEvidence = RunCloud(fx, historyClosing: true, observeCloseOfFillBar: true, omitClosingEvidence: true, supplyNextOpen: false);
        var execMissingAtClose = !oExec.LedgerIdsAt[FillTs].Contains(CloseId);
        check(oExec.Halts == 0 && execMissingAtClose && oExec.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == 0 &&
              lExec.Cloud.MissingPositionClosedAtOrAfterFillOpen >= 1 && oRed.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == 0,
            $"CPR9-9: IA-CP-m3 executed active CLOSE, ledger observed at the close of F (CS-6 already gone), ClosingTime >= open of F => executed (cs6MissingAtCloseOfF={execMissingAtClose}, aborted={oExec.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose}, closedAtOrAfterFillOpen={lExec.Cloud.MissingPositionClosedAtOrAfterFillOpen}, reduceAborted={oRed.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose}, lExecAborted={lExec.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose}, before={lExec.Cloud.MissingPositionClosedBeforeFillOpen}, unavail={lExec.Cloud.MissingPositionClosingTimeUnavailable}, ledgerF=[{string.Join(",", lExec.LedgerIdsAt[FillTs])}], cycles=[{string.Join(";", exec.BuildResult().ClosedCycles.Where(c => c.PositionId == CloseId).Select(c => c.DealId + "@" + c.ExitTimeUtcMs))}], deals=[{string.Join(";", exec.BuildResult().BrokerRealizedDeals.Where(d => d.TimestampUtcMs >= 2020000000L && d.TimestampUtcMs <= 2163600000L).Select(d => d.DealId + "@" + d.TimestampUtcMs))}])");
        check(lGone.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == SameCloseEntries &&
              lGone.Cloud.MissingPositionClosedBeforeFillOpen == 1 &&
              !lGone.Cloud.ExecutiveEmittedCandidates.Any(e => e.DecisionTimeUtcMs == DecisionTs && e.Candidate.Symbol == "EURUSD" && e.HorizonHours == 12),
            $"CPR9-10: IA-CP-m3 position closed before the open of F (ClosingTime < open of F), ledger observed at the close of F => unexecuted (lGoneAborted={lGone.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose}, closedBeforeFillOpen={lGone.Cloud.MissingPositionClosedBeforeFillOpen})");
        check(lNoEvidence.Cloud.MissingPositionClosingTimeUnavailable >= 1 && lNoEvidence.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == SameCloseEntries,
            $"CPR9-11: IA-CP-m3 ClosingTime evidence unavailable for the missing position => conservative unexecuted, counted explicitly (unavailable={lNoEvidence.Cloud.MissingPositionClosingTimeUnavailable}, aborted={lNoEvidence.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose})");

        // IA-CP-M4: cBot supplies the open of the bar that opens at the decision close; the held intent is released or abandoned
        // at that decision evaluation, i.e. at the fill-bar open, the same instant as the Replay entry.
        var releasedAtDecision = oExec.IntentsAt[DecisionTs].Count(i => H12(i, DecisionTs)) == 1 &&
            oExec.IntentsAt.Where(kv => kv.Key != DecisionTs).All(kv => !kv.Value.Any(i => H12(i, DecisionTs)));
        var abortedNever = !oUnx.IntentsAt.Any(kv => kv.Value.Any(i => H12(i, DecisionTs))) && !lGone.IntentsAt.Any(kv => kv.Value.Any(i => H12(i, DecisionTs)));
        check(releasedAtDecision && abortedNever && oUnx.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == SameCloseEntries,
            $"CPR9-12: IA-CP-M4 released held intent is emitted at the decision evaluation (fill-bar open), exactly once; abandoned intent never emitted (releasedAtDecision={releasedAtDecision}, abortedNeverEmitted={abortedNever}, unxIntentD={oUnx.IntentsAt.Count(kv => kv.Value.Any(i => H12(i, DecisionTs)))}, goneIntentD={oGone.IntentsAt.Count(kv => kv.Value.Any(i => H12(i, DecisionTs)))}, unxAborted={oUnx.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose}, unxAll=[{string.Join(";", oUnx.IntentsAt.SelectMany(kv => kv.Value.Select(i => kv.Key + ":" + i.Symbol + "/h" + i.HorizonBars + "@" + i.TimestampUtcMs)))}])");

        // IA-CP-M3: decisions taken at the close of F are new decisions (entry at F+1) and follow Replay.
        static string DecSig(IEnumerable<CloudEvaluatedDecision> ds) => string.Join(";", ds.Select(d => d.Symbol + "/h" + d.HorizonBars + ":" + d.Admitted + ":" + d.Reason).OrderBy(x => x, StringComparer.Ordinal));
        var replayUnxAtFill = unx.ExecutiveDecisions.Count;
        var unxNewH12 = oUnx.DecisionsAt[FillTs].Where(d => d.Symbol == "EURUSD" && d.HorizonBars == 12).ToList();
        var replayUnxEntriesAtFill = unx.BuildResult().ClosedCycles.Where(c => c.EntryTimeUtcMs == FillTs && c.Symbol == "EURUSD").Select(c => c.PositionId)
            .Concat(unx.OpenPositionViews.Where(p => p.EntryTimeUtcMs == FillTs && p.Symbol == "EURUSD").Select(p => p.Id)).Distinct().ToList();
        var cloudUnxAdmittedH12AtFill = unxNewH12.Any(d => d.Admitted);
        var unxIntentAtFill = oUnx.IntentsAt[FillTs].Any(i => H12(i, FillTs));
        check(replayUnxEntriesAtFill.Count >= 1 ? (cloudUnxAdmittedH12AtFill && unxIntentAtFill && unxNewH12.All(d => d.Reason != "SKIP_UNEXECUTED_ACTIVE_CLOSE")) : !cloudUnxAdmittedH12AtFill,
            $"CPR9-13: IA-CP-M3 the new EURUSD/h12 decision at the close of F is not blocked after an abandoned entry (replayEntriesEURUSDDecidedAtF={replayUnxEntriesAtFill.Count}, cloudAdmitted={cloudUnxAdmittedH12AtFill}, cloudIntent={unxIntentAtFill}, decisions=[{DecSig(oUnx.DecisionsAt[FillTs])}], replayDecisions={replayUnxAtFill})");
        var execNewAdmitted = oExec.DecisionsAt[FillTs].Where(d => d.Admitted && d.VolumeUnits > 0m).ToList();
        var execNewEmitted = execNewAdmitted.All(d => oExec.IntentsAt[FillTs].Any(i => i.Symbol == d.Symbol && i.HorizonBars == d.HorizonBars && i.TimestampUtcMs == FillTs));
        check(execNewEmitted,
            $"CPR9-14: IA-CP-M4 every decision admitted at the close of F emits its own advisory intent (none suppressed while admitted) (admittedAtF={execNewAdmitted.Count}, allEmitted={execNewEmitted}, intents=[{string.Join(";", oExec.IntentsAt[FillTs].Select(i => i.Symbol + "/h" + i.HorizonBars + "@" + i.TimestampUtcMs))}])");
        var redImmediate = oRed.IntentsAt[ReduceTs].Any(i => H12(i, ReduceTs));
        check(redImmediate,
            $"CPR9-15: control, unexecuted REDUCE does not withhold the same-close advisory intent (emittedAtDecision={redImmediate})");

        // IA-CP-m6: forming-bar open missing for the CLOSE symbol at D (race) => defer, do not abort; resolve at the evaluation of F.
        // IA-CP-M5 / IA-CP-m7: a held D intent resolved only at the close of F is expired fail-closed, never emitted late.
        var mRace = RunCloud(fx, historyClosing: true, observeCloseOfFillBar: true, omitNextOpenSymbolAtDecision: "EURUSD");
        var mRaceNoOpen = RunCloud(WithoutOpen(fx, FillTs, "EURUSD"), historyClosing: true, observeCloseOfFillBar: true, omitNextOpenSymbolAtDecision: "EURUSD");
        var mExplicitNull = RunCloud(WithoutOpen(fx, FillTs, "EURUSD"), historyClosing: true, observeCloseOfFillBar: true);
        var raceStaleNeverEmitted = !mRace.IntentsAt.Any(kv => kv.Value.Any(i => H12(i, DecisionTs))) &&
            mRace.Cloud.ExpiredStaleEntryIntents.Count(i => H12(i, DecisionTs)) == 1 && mRace.Cloud.HeldEntryIntentsPending == 0;
        check(mRace.Halts == 0 && mRace.Cloud.NextOpenFormingBarMissingDeferred == 1 && mRace.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == 0 &&
              mRace.Cloud.DeferredHeldEntryIntentsExpiredStale == SameCloseEntries && raceStaleNeverEmitted,
            $"CPR9-16: IA-CP-m6 missing forming-bar open at D defers the planned CLOSE and does not abort it; IA-CP-M5/m7 the held D entry resolved at the close of F expires fail-closed and is never emitted late (deferred={mRace.Cloud.NextOpenFormingBarMissingDeferred}, aborted={mRace.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose}, expiredStale={mRace.Cloud.DeferredHeldEntryIntentsExpiredStale}, staleNeverEmitted={raceStaleNeverEmitted})");
        var explicitAbortedAtDecision = !mExplicitNull.IntentsAt.Any(kv => kv.Value.Any(i => H12(i, DecisionTs)));
        check(mExplicitNull.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == SameCloseEntries && mExplicitNull.Cloud.NextOpenFormingBarMissingDeferred == 0 && explicitAbortedAtDecision &&
              mRaceNoOpen.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == SameCloseEntries && mRaceNoOpen.Cloud.DeferredHeldEntryIntentsExpiredStale == 0 &&
              !mRaceNoOpen.IntentsAt.Any(kv => kv.Value.Any(i => H12(i, DecisionTs))),
            $"CPR9-17: IA-CP-m6 an explicit unavailable fill open (Open=null) remains unexecuted; a deferred race with Open=null on F is unexecuted (aborted) at F (explicitAborted={mExplicitNull.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose}, explicitDeferred={mExplicitNull.Cloud.NextOpenFormingBarMissingDeferred}, raceNoOpenAborted={mRaceNoOpen.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose}, raceNoOpenExpired={mRaceNoOpen.Cloud.DeferredHeldEntryIntentsExpiredStale})");

        // IA-CP-i3: witness E — CS-6 absent from the ledger at D, nextBarOpenBySymbol supplied.
        var eRun = RunCloud(fx, historyClosing: true, observeCloseOfFillBar: true, dropAtDecisionId: CloseId);
        var eNoPlannedClose = !eRun.Management.Any(m => m.Ts == DecisionTs && m.Intent.PositionId == CloseId && m.Intent.Action == ActivePositionAction.Close);
        var eEmitOnce = eRun.IntentsAt[DecisionTs].Count(i => H12(i, DecisionTs)) == 1 &&
            eRun.IntentsAt.Where(kv => kv.Key != DecisionTs).All(kv => !kv.Value.Any(i => H12(i, DecisionTs)));
        var eCountersZero = eRun.Cloud.MissingPositionClosedAtOrAfterFillOpen == 0 && eRun.Cloud.MissingPositionClosedBeforeFillOpen == 0 &&
            eRun.Cloud.MissingPositionClosingTimeUnavailable == 0 && eRun.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == 0;
        check(eRun.Halts == 0 && !eRun.LedgerIdsAt[DecisionTs].Contains(CloseId) && eNoPlannedClose && eRun.Cloud.HeldEntryIntentsPending == 0 && eEmitOnce && eCountersZero,
            $"CPR9-18: IA-CP-i3 CS-6 absent from the ledger at D, next opens supplied: no planned CLOSE, h12 emitted immediately at D exactly once, miss counters 0, Operational (noPlannedClose={eNoPlannedClose}, held={eRun.Cloud.HeldEntryIntentsPending}, emittedOnceAtD={eEmitOnce}, countersZero={eCountersZero}, halts={eRun.Halts})");

        // IA-CP-M5: realistic broker ledger at F — CS-6 closed by the broker at the open of F, and the held h12@D intent was
        // never sent, so the D entry (CS-16) is ABSENT from the broker ledger at F (unlike the Replay-derived ledger).
        foreach (var (caseName, race, legacy) in new[] { ("CPR9-19", true, false), ("CPR9-20", false, true) })
        {
            var g = RunCloud(fx, historyClosing: true, observeCloseOfFillBar: true, supplyNextOpen: !legacy,
                omitNextOpenSymbolAtDecision: race ? "EURUSD" : null, realisticLedgerAtFill: true);
            var fIntents = g.IntentsAt[FillTs];
            var h12AtF = fIntents.Where(i => i.Symbol == "EURUSD" && i.HorizonBars == 12).ToList();
            var staleAtF = fIntents.Any(i => i.TimestampUtcMs == DecisionTs);
            var h12DecF = g.DecisionsAt[FillTs].Where(d => d.Symbol == "EURUSD" && d.HorizonBars == 12 && d.Admitted).ToList();
            var freshOnly = h12AtF.All(i => i.TimestampUtcMs == FillTs) && h12AtF.Sum(i => i.VolumeUnits) == h12DecF.Sum(d => d.VolumeUnits);
            var allFromLoop = fIntents.All(i => g.DecisionsAt[FillTs].Any(d => d.Admitted && d.Symbol == i.Symbol && d.HorizonBars == i.HorizonBars && i.TimestampUtcMs == FillTs));
            var expectedDeferred = race ? 1 : 0;
            check(g.Halts == 0 && !SameCloseEntryIds.Any(id => g.LedgerIdsAt[FillTs].Contains(id)) && !g.LedgerIdsAt[FillTs].Contains(CloseId) &&
                  h12AtF.Count <= 1 && !staleAtF && freshOnly && allFromLoop &&
                  g.Cloud.NextOpenFormingBarMissingDeferred == expectedDeferred && g.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose == 0 &&
                  g.Cloud.DeferredHeldEntryIntentsExpiredStale == SameCloseEntries && !g.IntentsAt[DecisionTs].Any(i => H12(i, DecisionTs)),
                $"{caseName}: IA-CP-M5 realistic ledger at F ({(race ? "cBot deferred-race G5" : "legacy L4, no next opens")}): no doubled EURUSD h12, no stale D intent, F intents only from F's decision loop (ledgerF=[{string.Join(",", g.LedgerIdsAt[FillTs])}], h12IntentsAtF={h12AtF.Count}, h12VolAtF={h12AtF.Sum(i => i.VolumeUnits)}, h12AdmittedVolF={h12DecF.Sum(d => d.VolumeUnits)}, staleAtF={staleAtF}, allFromLoop={allFromLoop}, deferred={g.Cloud.NextOpenFormingBarMissingDeferred}, aborted={g.Cloud.PendingEntryIntentsAbortedOnUnexecutedActiveClose}, expiredStale={g.Cloud.DeferredHeldEntryIntentsExpiredStale}, intentsF=[{string.Join(";", fIntents.Select(i => i.Symbol + "/h" + i.HorizonBars + "@" + i.TimestampUtcMs + ":" + i.VolumeUnits))}])");
        }
    }
}
