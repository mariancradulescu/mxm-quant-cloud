// MXM Gate 1 IA3-M1 (2026-12-24): on R1 adoption live must NOT discard the broker equity peak it observed before a
// cash flow with unknown pre-flow equity; the R2 window gate must read max(live-known peak, re-derived peak).
// Fixtures V0-V4 = internal-audit witness (internal-audit-gate1-late-evidence.md). Synthetic, zero orders, zero I/O.
// V4 (b)+(c) (2026-12-24): restart without historical pre-flow peak coverage stays suspended; with coverage the historical
// peak is injected before the R2 gate. (Coverage checks use APIs added after 0b1af23d.)
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;

static class Gate1Ia3M1Checks
{
    private const decimal Tol = 0.000001m;
    private const decimal OwnerLimit = 0.30m;

    public static void Run(Action<bool, string> check)
    {
        foreach (var v in Variants) Scenario(v, check, null);
        SessionStartedAfterFlow(check, null);
        CbotPreFlowEvidence(check, null);
        AuthenticHarnessSelfChecks(check, null);
        RestartNotOperationalAuthority(check, null);
    }

    public static int RunVerbose()
    {
        int failures = 0, passes = 0;
        void C(bool ok, string name) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (ok) passes++; else failures++; }
        foreach (var v in Variants)
        {
            try { Scenario(v, C, Console.WriteLine); } catch (Exception ex) { C(false, v.Tag + "_EXCEPTION:" + ex.GetType().Name + ":" + ex.Message); }
        }
        try { SessionStartedAfterFlow(C, Console.WriteLine); } catch (Exception ex) { C(false, "V5_EXCEPTION:" + ex.GetType().Name + ":" + ex.Message); }
        try { CbotPreFlowEvidence(C, Console.WriteLine); } catch (Exception ex) { C(false, "V6_EXCEPTION:" + ex.GetType().Name + ":" + ex.Message); }
        try { AuthenticHarnessSelfChecks(C, Console.WriteLine); } catch (Exception ex) { C(false, "V7_EXCEPTION:" + ex.GetType().Name + ":" + ex.Message); }
        try { RestartNotOperationalAuthority(C, Console.WriteLine); } catch (Exception ex) { C(false, "V8_EXCEPTION:" + ex.GetType().Name + ":" + ex.Message); }
        Console.WriteLine($"GATE1_IA3_M1 passes={passes} failures={failures}");
        return failures;
    }

    private sealed record Variant(string Tag, bool ObservePeak, bool SwapAtFlow, decimal PeakEq, decimal PeakBid, decimal FinalBal,
        HistoricalTickPoint[] Ticks, CloudBrokerDealRaw CloseDeal, bool LiveMissesSpike = false);

    private static readonly HistoricalTickPoint[] Ticks360 =
    {
        new(1000L, 1.0939m, 1.0941m), new(1700L, 1.1066m, 1.1068m), new(2000L, 1.0940m, 1.0942m), new(2600L, 1.0941m, 1.0943m),
        new(3000L, 1.0942m, 1.0944m), new(5000L, 1.0950m, 1.0952m)
    };
    private static readonly HistoricalTickPoint[] Ticks330 =
    {
        new(1000L, 1.0939m, 1.0941m), new(1700L, 1.1033m, 1.1035m), new(2000L, 1.0940m, 1.0942m), new(2600L, 1.0941m, 1.0943m),
        new(3000L, 1.0942m, 1.0944m), new(4400L, 1.0900m, 1.0902m), new(4500L, 1.0900m, 1.0902m), new(5000L, 1.0905m, 1.0907m)
    };
    private static readonly HistoricalTickPoint[] TicksNoSpike =
    {
        new(1000L, 1.0939m, 1.0941m), new(2000L, 1.0940m, 1.0942m), new(2600L, 1.0941m, 1.0943m),
        new(3000L, 1.0942m, 1.0944m), new(5000L, 1.0950m, 1.0952m)
    };
    private static readonly CloudBrokerDealRaw Close0945 = new(1L, 4500L, "EURUSD", -50.70m, BalanceAfterEur: 349.30m, EntryTimeUtcMs: 1500L,
        EntryPrice: 1.1000m, ClosingPrice: 1.0945m, Direction: 1, VolumeUnits: 10000m, CommissionsEur: -0.70m, SwapEur: 0m);
    private static readonly CloudBrokerDealRaw Close0900 = new(1L, 4500L, "EURUSD", -92.44m, BalanceAfterEur: 307.56m, EntryTimeUtcMs: 1500L,
        EntryPrice: 1.1000m, ClosingPrice: 1.0900m, Direction: 1, VolumeUnits: 10000m, CommissionsEur: -0.70m, SwapEur: 0m);

    private static readonly Variant[] Variants =
    {
        new("V0_noPeak_WC", false, false, 360m, 1.1066m, 349.30m, TicksNoSpike, Close0945),
        // V0b: the market spiked to 1.1066 at t=1700 but live had no sync then (discrete observation). Restart with native
        // coverage sees the spike (MFE) and stays suspended; live lifts. Documented live limitation, not a parity claim.
        new("V0b_spikeNotObservedByLive_WC", false, false, 360m, 1.1066m, 349.30m, Ticks360, Close0945, LiveMissesSpike: true),
        new("V1_peak360_WC", true, false, 360m, 1.1066m, 349.30m, Ticks360, Close0945),
        new("V2_peak360_CompleteAtFlow", true, true, 360m, 1.1066m, 349.30m, Ticks360, Close0945),
        new("V3_peak330_WC_close1.0900", true, false, 330m, 1.1033m, 307.56m, Ticks330, Close0900),
        new("V4_peak330_CompleteAtFlow_close1.0900", true, true, 330m, 1.1033m, 307.56m, Ticks330, Close0900),
    };

    private static PreFlowMarketEvidence MarketAt(Variant v, long cap) => new(
        new Dictionary<string, PreFlowQuoteSeries>(StringComparer.Ordinal) { ["EURUSD"] = new("EURUSD", v.Ticks.Where(x => x.TimestampUtcMs <= cap).ToArray(), false) },
        new Dictionary<string, PreFlowConversion>(StringComparer.Ordinal) { ["EURUSD"] = new(PreFlowConversionKind.InverseEurQuote, "EURUSD") },
        ClockToleranceMs: 100L);

    private static Dictionary<string, CloudBarQuote> Bars(long ts, decimal bid = 1.0945m) => new(StringComparer.Ordinal)
    {
        ["EURUSD"] = new CloudBarQuote(TimestampUtcMs: ts, Symbol: "EURUSD", AssetClass: "FX", Factor: "FX_USD", Family: "TREND",
            Bid: bid, Ask: bid + 0.0002m, High: bid + 0.0012m, Low: bid - 0.0010m, EurPerUnitPerPrice: 1.0m,
            MarginPerUnitEur: 0.003m, EntryCostPerUnitEur: 0.0001m, CloseCostPerUnitEur: 0.0001m, AdverseSlippagePrice: 0.0001m,
            GapFractionQ99: 0.002m, CanCrossClose: false, MinVolumeUnits: 100m, VolumeStepUnits: 100m, MaxVolumeUnits: 100000m,
            CostBps: 2.0, ObservedMarketPrice: bid + 0.0001m, MinimumCommissionEur: 0m, SwapPerDayPerUnitEur: 0m),
    };

    private static CloudBrokerOpenPositionRaw Pos(decimal floating, decimal? swap) => new(
        PositionId: "POS-A", Symbol: "EURUSD", Factor: "FX_USD", Family: "TREND", Direction: 1, VolumeUnits: 10000m,
        EntryTimeUtcMs: 1500L, EntryPrice: 1.1000m, StopPrice: 1.0800m, AdverseSlippagePrice: 0.0001m, EurPerUnitPerPrice: 1.0m,
        GapFractionQ99: 0.002m, CanCrossClose: false, EntryCostEur: 0m, CloseCostEur: 0m, MinimumCommissionEur: 0m,
        SwapPerDayPerUnitEur: 0m, MarginEur: 30m, FloatingNetProfitEur: floating, BrokerSwapEur: swap, BrokerCommissionOneWayEur: 0.35m);

    private static CloudBrokerLedgerSnapshot Flat300(long ts) => new("ia3-m1", "EUR", ts, 300m, 300m, 0m, 300m,
        Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>());
    private static readonly CloudBrokerCashFlowRaw Cf = new(10L, 2500L, "Deposit", 100m, BalanceAfterEur: 400m);

    private static string F(decimal v) => v == decimal.MaxValue ? "MAX" : v.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
    private static string S(CashFlowAdjustedPeakSnapshot s) => $"U={F(s.Units)} DD={F(s.DrawdownFraction)} peak/u={F(s.PeakNavPerUnit)} Floor={F(s.FloorEur)} Hard={F(s.HardLimitFloorEur)} unknown={s.EquityAuthorityUnknown}";

    /// <summary>A side is "protected" w.r.t. the OWNER limit if it either keeps new risk suspended or reports DD >= true worst DD.</summary>
    private static bool AtLeastAsConservative(CashFlowAdjustedPeakSnapshot a, bool aCanOpen, CashFlowAdjustedPeakSnapshot b, bool bCanOpen) =>
        (a.EquityAuthorityUnknown && !aCanOpen) ||
        (!b.EquityAuthorityUnknown && a.DrawdownFraction >= b.DrawdownFraction - Tol && a.FloorEur >= b.FloorEur - 0.01m);

    /// <summary>
    /// V5: a session that STARTS after the flow (restart) must keep (b) in its later R1 re-derivations: without coverage it stays
    /// suspended at every later sync (R1 must not undo (b)); with coverage (V0 fixture) it lifts at startup and stays lifted.
    /// </summary>
    private static void SessionStartedAfterFlow(Action<bool, string> check, Action<string>? log)
    {
        var v = Variants[0];
        var l3 = Flat300(5000L) with
        {
            BalanceEur = v.FinalBal, EquityEur = v.FinalBal, FreeMarginEur = v.FinalBal,
            CashFlows = [Cf], ClosedDeals = [v.CloseDeal],
        };
        var l6 = l3 with { CapturedAtUtcMs = 6000L };
        foreach (var withCoverage in new[] { false, true })
        {
            var tag = "IA3M1_V5_sessionStartedAfterFlow_" + (withCoverage ? "withCoverage" : "noCoverage");
            var a = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
            var st = a.ReconstructFromBrokerLedger(l3, initialBalanceOverrideEur: 300m, currentBars: Bars(5000L),
                historicalCoverage: withCoverage ? Gate1HistoricalCoverageFixture.FromEvidence(MarketAt(v, 5000L)) : null,
                preFlowEvidence: MarketAt(v, 5000L));
            var s6 = a.SynchronizeLiveLedgerDelta(l6, Bars(6000L), MarketAt(v, 6000L));
            log?.Invoke($"{tag} startup: {S(st.PeakSnapshot)} canOpen={st.CanOpenNewRisk} reason={st.HaltReason}");
            log?.Invoke($"{tag} sync t=6000: {S(s6.PeakSnapshot)} canOpen={s6.CanOpenNewRisk} reason={s6.HaltReason} reanchors={a.LateEvidenceReanchorCount}");
            if (!withCoverage)
            {
                check(st.PeakSnapshot.EquityAuthorityUnknown && !st.CanOpenNewRisk, tag + "_startup_suspended");
                check(s6.PeakSnapshot.EquityAuthorityUnknown && !s6.CanOpenNewRisk && a.LateEvidenceReanchorCount == 0, tag + "_R1_does_not_undo_b");
            }
            else
            {
                check(!st.PeakSnapshot.EquityAuthorityUnknown && st.CanOpenNewRisk, tag + "_startup_lifts");
                check(!s6.PeakSnapshot.EquityAuthorityUnknown && s6.CanOpenNewRisk && Math.Abs(s6.PeakSnapshot.Units - st.PeakSnapshot.Units) <= Tol, tag + "_stays_lifted");
            }
        }
        // Extraction FAILED (collected history truncated): never lifts (startup halts fail-closed via the global coverage gate).
        var fAd = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        var fs = fAd.ReconstructFromBrokerLedger(l3, initialBalanceOverrideEur: 300m, currentBars: Bars(5000L),
            historicalCoverage: Gate1HistoricalCoverageFixture.FromEvidence(MarketAt(v, 5000L), barsOnly: true, truncated: true),
            requireHistoricalPeakCoverage: true, preFlowEvidence: MarketAt(v, 5000L));
        log?.Invoke($"IA3M1_V5_extractionFailed startup: state={fs.State} canOpen={fs.CanOpenNewRisk} reason={fs.HaltReason}");
        check(!fs.CanOpenNewRisk, "IA3M1_V5_extractionFailed_never_lifts");
    }

    /// <summary>
    /// V6 (DIRECTOR 17:33 + TEAM_DIRECTION 17:35): the cBot's own pure evidence path (plan -> native tick extraction -> evidence)
    /// with the planner's real FX resolution. Ticks fed here stand for the broker's recorded GetTicks Bid/Ask (no fabrication).
    /// Checks: plan content; factory evidence == hand evidence for decisions; extraction failures / M1-only / 2-hop stay
    /// suspended; live continuous (flow seen live, evidence extracted later) and restart reach the SAME risk decision.
    /// </summary>
    private static void CbotPreFlowEvidence(Action<bool, string> check, Action<string>? log)
    {
        var v = Variants[0];
        const long tol = 100L;
        var l3 = Flat300(5000L) with
        {
            BalanceEur = v.FinalBal, EquityEur = v.FinalBal, FreeMarginEur = v.FinalBal,
            CashFlows = [Cf], ClosedDeals = [v.CloseDeal],
        };
        var traded = CleanSlatePreFlowEvidenceFactory.PlanTradedSymbolWindows(l3, tol);
        log?.Invoke("IA3M1_V6 plan: " + string.Join(",", traded.Select(kv => kv.Key + "@" + kv.Value)));
        check(traded.Count == 1 && traded.TryGetValue("EURUSD", out var req) && req == 2400L, "IA3M1_V6_plan_traded_symbol_at_flow_minus_tol");
        check(CleanSlatePreFlowEvidenceFactory.PlanTradedSymbolWindows(l3 with { CashFlows = [Cf with { PreCashFlowEquityEur = 350m }] }, tol).Count == 0,
            "IA3M1_V6_plan_empty_when_pre_equity_known");
        check(CleanSlatePreFlowEvidenceFactory.PlanTradedSymbolWindows(l3 with { CashFlows = [Cf with { TimestampUtcMs = 900L }] }, tol).Count == 0,
            "IA3M1_V6_plan_empty_when_no_exposure_at_flow");

        var plans = CleanSlateSymbolHistoryPlanner.PlanWindows(
            traded.Select(kv => (kv.Key, kv.Value)).ToList(), s => s == "EURUSD" ? "USD" : null, s => s == "EURUSD", "EUR");
        var conv = CleanSlatePreFlowEvidenceFactory.BuildConversions(plans, traded.Keys);
        log?.Invoke("IA3M1_V6 conversions: " + string.Join(",", conv.Select(kv => kv.Key + "=" + kv.Value.Kind + "/" + kv.Value.FxSymbol)));
        check(conv.TryGetValue("EURUSD", out var c0) && c0.Kind == PreFlowConversionKind.InverseEurQuote && c0.FxSymbol == "EURUSD",
            "IA3M1_V6_conversion_from_planner_InverseEurQuote");
        var loads = CleanSlatePreFlowEvidenceFactory.PlanTickLoads(traded, conv);
        check(loads.Count == 1 && loads["EURUSD"] == 2400L, "IA3M1_V6_tick_loads_include_fx_symbol_once");
        var twoHop = CleanSlatePreFlowEvidenceFactory.BuildConversions(
            new Dictionary<string, PlannedSymbolHistoryWindow>(StringComparer.Ordinal)
            {
                ["XAUJPY"] = new("XAUJPY", 2400L, false, "USDJPY", true, "EURUSD", true),
            }, new[] { "XAUJPY" });
        check(twoHop.Count == 0, "IA3M1_V6_two_hop_fx_not_converted");

        (IReadOnlyList<HistoricalTickPoint>, bool) Extract(long cap, bool truncated = false) =>
            (v.Ticks.Where(x => x.TimestampUtcMs <= cap).Reverse().ToArray(), truncated); // reversed: factory must sort
        PreFlowMarketEvidence Ev(long cap, bool truncated = false, bool m1Only = false) =>
            CleanSlatePreFlowEvidenceFactory.BuildEvidence(
                new Dictionary<string, (IReadOnlyList<HistoricalTickPoint> Ticks, bool IsTruncated)>(StringComparer.Ordinal)
                {
                    ["EURUSD"] = m1Only ? (Array.Empty<HistoricalTickPoint>(), false) : Extract(cap, truncated),
                }, conv, tol);
        var ev5 = Ev(5000L);
        check(ev5.QuoteSeries["EURUSD"].CoverageEndUtcMs is null && !ev5.QuoteSeries["EURUSD"].IsTruncated &&
              ev5.QuoteSeries["EURUSD"].Ticks!.Zip(ev5.QuoteSeries["EURUSD"].Ticks!.Skip(1)).All(p => p.First.TimestampUtcMs < p.Second.TimestampUtcMs),
            "IA3M1_V6_evidence_sorted_no_A5");

        CloudStartupReconstructionResult Restart(PreFlowMarketEvidence? e, out CleanSlateCloudStatelessAdapter ad)
        {
            ad = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
            return ad.ReconstructFromBrokerLedger(l3, initialBalanceOverrideEur: 300m, currentBars: Bars(5000L),
                historicalCoverage: Gate1HistoricalCoverageFixture.FromEvidence(MarketAt(v, 5000L)),
                requireHistoricalPeakCoverage: true, preFlowEvidence: e);
        }
        var rf = Restart(ev5, out var adF);
        var rh = Restart(MarketAt(v, 5000L), out _);
        log?.Invoke($"IA3M1_V6 restart factory: {S(rf.PeakSnapshot)} canOpen={rf.CanOpenNewRisk} reason={rf.HaltReason}");
        log?.Invoke($"IA3M1_V6 restart hand:    {S(rh.PeakSnapshot)} canOpen={rh.CanOpenNewRisk} reason={rh.HaltReason}");
        check(rf.CanOpenNewRisk == rh.CanOpenNewRisk && Math.Abs(rf.PeakSnapshot.Units - rh.PeakSnapshot.Units) <= Tol &&
              Math.Abs(rf.PeakSnapshot.DrawdownFraction - rh.PeakSnapshot.DrawdownFraction) <= Tol, "IA3M1_V6_factory_evidence_same_decision_as_reference");
        check(rf.CanOpenNewRisk && !rf.PeakSnapshot.EquityAuthorityUnknown, "IA3M1_V6_restart_with_extracted_ticks_lifts");
        var sNo = adF.SynchronizeLiveLedgerDelta(l3 with { CapturedAtUtcMs = 6000L }, Bars(6000L));
        check(sNo.CanOpenNewRisk && Math.Abs(sNo.PeakSnapshot.Units - rf.PeakSnapshot.Units) <= Tol, "IA3M1_V6_R1_reuses_startup_evidence_stays_lifted");

        foreach (var (tag, e) in new (string, PreFlowMarketEvidence?)[]
                 {
                     ("extractionTruncated", Ev(5000L, truncated: true)),
                     ("m1BarsOnly_noTicks", Ev(5000L, m1Only: true)),
                     ("noTickAfterFlow", Ev(2450L)),
                     ("extractionThrew_null", null),
                 })
        {
            var rr = Restart(e, out _);
            log?.Invoke($"IA3M1_V6 {tag}: canOpen={rr.CanOpenNewRisk} unknown={rr.PeakSnapshot.EquityAuthorityUnknown} reason={rr.HaltReason}");
            check(!rr.CanOpenNewRisk && rr.PeakSnapshot.EquityAuthorityUnknown, "IA3M1_V6_" + tag + "_stays_suspended");
        }

        // Continuous live session: flow observed live at t=2500 with no evidence (suspended), then the cBot's live refresh
        // extracts ticks (t=5000) and passes them; decision must equal the restart decision with the same extraction.
        var live = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        live.ReconstructFromBrokerLedger(Flat300(1000L), currentBars: Bars(1000L));
        var lOpen = Flat300(2000L) with { EquityEur = 299.5m, FreeMarginEur = 269.5m, OpenPositions = [Pos(-0.5m, 0m)] };
        live.SynchronizeLiveLedgerDelta(lOpen, Bars(2000L));
        var lFlow = lOpen with { CapturedAtUtcMs = 2600L, BalanceEur = 400m, EquityEur = 399.6m, FreeMarginEur = 369.6m, CashFlows = [Cf] };
        var atFlow = live.SynchronizeLiveLedgerDelta(lFlow, Bars(2600L));
        log?.Invoke($"IA3M1_V6 live at flow (no evidence yet): canOpen={atFlow.CanOpenNewRisk} reason={atFlow.HaltReason}");
        check(!atFlow.CanOpenNewRisk, "IA3M1_V6_live_suspended_until_evidence_extracted");
        // 17:43: the cBot re-extracts until the extraction spans the flow (first refresh may have no tick after the flow).
        check(!CleanSlatePreFlowEvidenceFactory.EvidenceSpansUnknownFlows(null, lFlow, loads), "IA3M1_V6_spans_false_without_evidence");
        check(!CleanSlatePreFlowEvidenceFactory.EvidenceSpansUnknownFlows(Ev(2450L), lFlow, loads), "IA3M1_V6_spans_false_when_no_tick_after_flow");
        check(!CleanSlatePreFlowEvidenceFactory.EvidenceSpansUnknownFlows(Ev(5000L, truncated: true), lFlow, loads), "IA3M1_V6_spans_false_when_truncated");
        check(CleanSlatePreFlowEvidenceFactory.EvidenceSpansUnknownFlows(ev5, lFlow, loads), "IA3M1_V6_spans_true_after_tick_after_flow");
        check(CleanSlatePreFlowEvidenceFactory.EvidenceSpansUnknownFlows(null, lFlow with { CashFlows = [Cf with { PreCashFlowEquityEur = 350m }] }, loads),
            "IA3M1_V6_spans_true_when_no_unknown_flow");
        live.UpdateSessionPreFlowEvidence(Ev(2450L));
        var firstRefresh = live.SynchronizeLiveLedgerDelta(lFlow with { CapturedAtUtcMs = 2700L }, Bars(2700L));
        log?.Invoke($"IA3M1_V6 live first refresh (no tick after flow): canOpen={firstRefresh.CanOpenNewRisk} reason={firstRefresh.HaltReason}");
        check(!firstRefresh.CanOpenNewRisk, "IA3M1_V6_live_first_refresh_without_tick_after_flow_stays_suspended");
        live.UpdateSessionPreFlowEvidence(ev5);
        var lAfter = live.SynchronizeLiveLedgerDelta(l3, Bars(5000L));
        log?.Invoke($"IA3M1_V6 live after refresh: {S(lAfter.PeakSnapshot)} canOpen={lAfter.CanOpenNewRisk} reason={lAfter.HaltReason}");
        log?.Invoke($"IA3M1_V6 restart same ev:    {S(rf.PeakSnapshot)} canOpen={rf.CanOpenNewRisk}");
        var sameDecision = lAfter.CanOpenNewRisk == rf.CanOpenNewRisk;
        check(sameDecision, "IA3M1_V6_live_vs_restart_same_canOpen");
        check(!lAfter.CanOpenNewRisk || AtLeastAsConservative(lAfter.PeakSnapshot, lAfter.CanOpenNewRisk, rf.PeakSnapshot, rf.CanOpenNewRisk),
            "IA3M1_V6_live_not_looser_than_restart");
        check(rf.CanOpenNewRisk || !lAfter.CanOpenNewRisk, "IA3M1_V6_restart_never_looser_than_live_suspension");
    }

    /// <summary>
    /// V7 IA5-m1 (2026-12-24 18:58): the authentic-tick harness must FAIL when nothing is evaluated (empty tick stream) or when
    /// scenarios throw, and must pass on a well-formed stream. Temporary synthetic tick files only (deleted), never custody data.
    /// </summary>
    private static void AuthenticHarnessSelfChecks(Action<bool, string> check, Action<string>? log)
    {
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mxm-gate1-harness-selfcheck-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        try
        {
            string Write(string name, bool withTicks)
            {
                var p = System.IO.Path.Combine(dir, name);
                using var fs = System.IO.File.Create(p);
                using var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionLevel.Fastest);
                if (!withTicks) return p;
                var rec = new byte[21];
                var rnd = new Random(7);
                const long first = 1_727_827_200_000L; // 2024-10-02 (Wednesday)
                foreach (var h in new[] { 9L, 15L })
                {
                    var t0 = first + h * 3_600_000L;
                    for (var k = 3; k <= 5; k++) // EURJPY, EURUSD, GBPUSD ordinals
                    {
                        var px = k == 3 ? 162m : k == 4 ? 1.09m : 1.30m;
                        for (var t = t0 - 45 * 60_000L; t < t0 + 3 * 3_600_000L + 5 * 60_000L; t += 5_000L + rnd.Next(0, 10_000))
                        {
                            px *= 1m + (decimal)(rnd.NextDouble() - 0.5) * 0.0004m;
                            for (byte side = 0; side < 2; side++)
                            {
                                var p2 = (long)Math.Round((side == 0 ? px : px * 1.0001m) * 100_000m);
                                System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(rec.AsSpan(0, 8), t);
                                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(rec.AsSpan(8, 4), k);
                                rec[12] = side;
                                System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(rec.AsSpan(13, 8), p2);
                                gz.Write(rec, 0, 21);
                            }
                        }
                    }
                }
                return p;
            }
            var empty = Write("empty.bin.gz", false);
            var good = Write("good.bin.gz", true);
            var outJ = System.IO.Path.Combine(dir, "out.json");
            var eEmpty = Gate1AuthenticPreFlowVerify.Run(empty, outJ);
            var eGood = Gate1AuthenticPreFlowVerify.Run(good, outJ);
            var eFault = Gate1AuthenticPreFlowVerify.Run(good, outJ, (t0, sym) => { if (sym == "EURUSD") throw new InvalidOperationException("SELF_CHECK_FAULT"); });
            var eAllFault = Gate1AuthenticPreFlowVerify.Run(good, outJ, (_, _) => throw new InvalidOperationException("SELF_CHECK_FAULT_ALL"));
            log?.Invoke($"IA3M1_V7 harness exits: empty={eEmpty} good={eGood} someScenariosThrow={eFault} allScenariosThrow={eAllFault}");
            Pf51646FailClosedSelfChecks(check, log, good, outJ, eGood);
            Pr1284DivergenceSelfChecks(check, log, good, outJ);
            check(eEmpty == Gate1AuthenticPreFlowVerify.ExitNothingEvaluated, "IA3M1_V7_harness_fails_when_nothing_evaluated");
            check(eGood == Gate1AuthenticPreFlowVerify.ExitOk, "IA3M1_V7_harness_passes_on_wellformed_stream");
            check(eFault == Gate1AuthenticPreFlowVerify.ExitScenarioExceptions, "IA3M1_V7_harness_fails_when_some_scenarios_throw");
            check(eAllFault != Gate1AuthenticPreFlowVerify.ExitOk, "IA3M1_V7_harness_fails_when_all_scenarios_throw");
        }
        finally
        {
            try { System.IO.Directory.Delete(dir, recursive: true); } catch (System.IO.IOException) { }
        }
    }

    /// <summary>
    /// PF51646-m1 (TEAM_DIRECTION 2026-12-24 21:02): the authentic PreFlow harness fails closed when the truth is outside the
    /// interval, when the plan differs, or when the interval is refused. Aggregate counters of the authentic run 51646895130
    /// (recorded artifact gate1-preflow-authentic.json, no custody decryption) must still exit 0, including its legitimate
    /// restart holds; each injected defect must exit with its dedicated non-zero code.
    /// </summary>
    private static void Pf51646FailClosedSelfChecks(Action<bool, string> check, Action<string>? log, string good, string outJ, int eGood)
    {
        // Aggregate totals recorded by authentic run 51646895130 (main 8657a767), artifact sha256 d409df2f...c158.
        var auth = new Dictionary<string, long>(StringComparer.Ordinal)
        {
            ["ddEqual"] = 1179, ["evaluated"] = 1250, ["intervalDemonstrated"] = 1250, ["liveCanOpen"] = 1179,
            ["liveEqualsRestartDecision"] = 1250, ["liveFirstExtractionSpansFlow"] = 1250, ["liveHolds"] = 71,
            ["onBarLiveEqualsRestart"] = 1250,
            ["onBarLiveHolds:PRE_CASH_FLOW_EQUITY_UNKNOWN_WITH_UNEXCLUDED_EXPOSURE:WINDOW_WORST_CASE_DD_AT_OR_ABOVE_OWNER_LIMIT"] = 14,
            ["onBarLiveHolds:RESTART_PARITY_HOLD:HISTORICAL_PEAK_COVERAGE_GAP:INTERNAL_BAR_GAP"] = 57,
            ["onBarLiveNoAdmission:REJECT_INVALID_CANDIDATE"] = 400,
            ["onBarLiveNoAdmission:UNIVERSE_INELIGIBLE:REJECT_NON_POSITIVE_NET_EDGE"] = 779,
            ["onBarRestartHolds:PRE_CASH_FLOW_EQUITY_UNKNOWN_WITH_UNEXCLUDED_EXPOSURE:WINDOW_WORST_CASE_DD_AT_OR_ABOVE_OWNER_LIMIT"] = 14,
            ["onBarRestartNoAdmission:REJECT_INVALID_CANDIDATE"] = 400,
            ["onBarRestartNoAdmission:UNIVERSE_INELIGIBLE:REJECT_NON_POSITIVE_NET_EDGE"] = 779,
            ["planExact"] = 1250, ["restartCanOpen"] = 1179, ["restartHolds"] = 71, ["scenarios"] = 1352,
            ["skip_NO_MARKET_IN_SLOT"] = 102, ["truthInsideInterval"] = 1250,
        };
        Dictionary<string, long> With(string key, long v, string? drop = null)
        {
            var d = new Dictionary<string, long>(auth, StringComparer.Ordinal) { [key] = v };
            if (drop is not null) d[drop] = d[drop] - v;
            return d;
        }
        int D(Dictionary<string, long> d) => Gate1AuthenticPreFlowVerify.DecideExit(d);
        var eAuth = D(auth);
        var eTruth = D(With("truthOutsideInterval", 1, "truthInsideInterval"));
        var ePlan = D(With("planMismatch", 1, "planExact"));
        var eRef = D(With("intervalRefused:MARKET_EVIDENCE_MISSING", 1, "intervalDemonstrated"));
        // Existing exit codes keep their meaning and precedence over the new ones.
        var eLooser = D(With("liveLooserThanRestart", 1, "liveEqualsRestartDecision"));
        var eNone = new Dictionary<string, long>(StringComparer.Ordinal) { ["scenarios"] = 1352, ["skip_NO_MARKET_IN_SLOT"] = 1352, ["truthOutsideInterval"] = 1 };
        var eExc = With("EXCEPTION:InvalidOperationException", 1);
        var eNoOnBar = new Dictionary<string, long>(auth, StringComparer.Ordinal) { ["onBarLiveEqualsRestart"] = 0, ["onBarSkipped_noQuote"] = 1250, ["planMismatch"] = 1 };
        // End-to-end: the synthetic well-formed stream still exits 0 and reports the fail-closed counters explicitly.
        using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(outJ));
        var root = doc.RootElement;
        var reported = root.TryGetProperty("failClosedCounters", out var fc) && fc.GetProperty("truthOutsideInterval").GetInt64() == 0
            && fc.GetProperty("planMismatch").GetInt64() == 0 && fc.GetProperty("intervalRefused").GetInt64() == 0;
        log?.Invoke($"PF51646 exits: good={eGood} authentic51646895130={eAuth} truthOutside={eTruth} planMismatch={ePlan} intervalRefused={eRef} looser={eLooser} nothing={D(eNone)} exceptions={D(eExc)} noOnBar={D(eNoOnBar)} reportedZeroCounters={reported}");
        check(eGood == Gate1AuthenticPreFlowVerify.ExitOk && reported, "PF51646_synthetic_stream_passes_and_reports_fail_closed_counters");
        check(eAuth == Gate1AuthenticPreFlowVerify.ExitOk, "PF51646_authentic_51646895130_counters_still_exit_0_restart_holds_not_interval_refused");
        check(eTruth == Gate1AuthenticPreFlowVerify.ExitTruthOutsideInterval && eTruth != 0, "PF51646_fails_closed_on_truth_outside_interval");
        check(ePlan == Gate1AuthenticPreFlowVerify.ExitPlanMismatch && ePlan != 0, "PF51646_fails_closed_on_plan_mismatch");
        check(eRef == Gate1AuthenticPreFlowVerify.ExitIntervalRefused && eRef != 0, "PF51646_fails_closed_on_interval_refused");
        check(eLooser == Gate1AuthenticPreFlowVerify.ExitLiveLooser, "PF51646_exit2_live_looser_preserved");
        check(D(eNone) == Gate1AuthenticPreFlowVerify.ExitNothingEvaluated, "PF51646_exit3_nothing_evaluated_preserved");
        check(D(eExc) == Gate1AuthenticPreFlowVerify.ExitScenarioExceptions, "PF51646_exit4_scenario_exceptions_preserved");
        check(D(eNoOnBar) == Gate1AuthenticPreFlowVerify.ExitNoOnBarComparison, "PF51646_exit5_no_onbar_comparison_preserved");
    }

    /// <summary>
    /// PR1284-m1 / PR1284-i1 (TEAM_DIRECTION 2026-12-24 21:52): any live/restart risk divergence fails closed (DD differs, live
    /// stricter), and an incomplete classification fails closed. Authentic aggregate counters of run 51646895130 still exit 0;
    /// the re-extraction counter (PR1284-i2) stays informational.
    /// </summary>
    private static void Pr1284DivergenceSelfChecks(Action<bool, string> check, Action<string>? log, string good, string outJ)
    {
        var auth = new Dictionary<string, long>(StringComparer.Ordinal)
        {
            ["ddEqual"] = 1179, ["evaluated"] = 1250, ["intervalDemonstrated"] = 1250, ["liveCanOpen"] = 1179,
            ["liveEqualsRestartDecision"] = 1250, ["liveFirstExtractionSpansFlow"] = 1250, ["liveHolds"] = 71,
            ["onBarLiveEqualsRestart"] = 1250,
            ["onBarLiveHolds:PRE_CASH_FLOW_EQUITY_UNKNOWN_WITH_UNEXCLUDED_EXPOSURE:WINDOW_WORST_CASE_DD_AT_OR_ABOVE_OWNER_LIMIT"] = 14,
            ["onBarLiveHolds:RESTART_PARITY_HOLD:HISTORICAL_PEAK_COVERAGE_GAP:INTERNAL_BAR_GAP"] = 57,
            ["onBarLiveNoAdmission:REJECT_INVALID_CANDIDATE"] = 400,
            ["onBarLiveNoAdmission:UNIVERSE_INELIGIBLE:REJECT_NON_POSITIVE_NET_EDGE"] = 779,
            ["onBarRestartHolds:PRE_CASH_FLOW_EQUITY_UNKNOWN_WITH_UNEXCLUDED_EXPOSURE:WINDOW_WORST_CASE_DD_AT_OR_ABOVE_OWNER_LIMIT"] = 14,
            ["onBarRestartNoAdmission:REJECT_INVALID_CANDIDATE"] = 400,
            ["onBarRestartNoAdmission:UNIVERSE_INELIGIBLE:REJECT_NON_POSITIVE_NET_EDGE"] = 779,
            ["planExact"] = 1250, ["restartCanOpen"] = 1179, ["restartHolds"] = 71, ["scenarios"] = 1352,
            ["skip_NO_MARKET_IN_SLOT"] = 102, ["truthInsideInterval"] = 1250,
        };
        Dictionary<string, long> Mut(params (string Key, long Delta)[] ds)
        {
            var d = new Dictionary<string, long>(auth, StringComparer.Ordinal);
            foreach (var (k, v) in ds) d[k] = (d.TryGetValue(k, out var c) ? c : 0) + v;
            return d;
        }
        int D(Dictionary<string, long> d) => Gate1AuthenticPreFlowVerify.DecideExit(d);
        var V = Gate1AuthenticPreFlowVerify.ExitOk;
        var eAuth = D(auth);
        var eDdHi = D(Mut(("liveDdHigher", 1), ("ddEqual", -1)));
        var eDdLo = D(Mut(("liveDdLower", 1), ("ddEqual", -1)));
        var eStrict = D(Mut(("liveStricterThanRestart", 1), ("liveEqualsRestartDecision", -1)));
        var eObStrict = D(Mut(("onBarLiveStricterThanRestart", 1), ("onBarLiveEqualsRestart", -1)));
        var eReex = D(Mut(("liveFirstExtractionDoesNotSpanFlow_reextract", 1), ("liveFirstExtractionSpansFlow", -1)));
        // Completeness: one evaluated scenario whose plan / interval / truth key is missing (emitted under another name).
        var eNoPlan = D(Mut(("planExact", -1)));
        var eNoIv = D(Mut(("intervalDemonstrated", -1), ("truthInsideInterval", -1)));
        var eNoTruth = D(Mut(("truthInsideInterval", -1)));
        var eExtraEval = D(Mut(("evaluated", 1)));
        var eRenamedRefusal = D(Mut(("intervalDemonstrated", -1), ("truthInsideInterval", -1), ("intervalRejected:X", 1)));
        // Precedence preserved: existing defects keep their codes even when a new divergence is also present.
        var eLooserOverDd = D(Mut(("liveLooserThanRestart", 1), ("liveDdHigher", 1)));
        var eTruthOverDd = D(Mut(("truthOutsideInterval", 1), ("truthInsideInterval", -1), ("liveDdLower", 1)));
        var eRefOverStrict = D(Mut(("intervalRefused:MARKET_EVIDENCE_MISSING", 1), ("intervalDemonstrated", -1), ("truthInsideInterval", -1), ("liveStricterThanRestart", 1)));
        var eDdOverStrict = D(Mut(("liveDdHigher", 1), ("onBarLiveStricterThanRestart", 1)));
        var eStrictOverIncomplete = D(Mut(("liveStricterThanRestart", 1), ("planExact", -1)));
        // A consistent plan mismatch / refusal is NOT an incompleteness (it fails with its own code 7 / 8).
        var ePlanCons = D(Mut(("planMismatch", 1), ("planExact", -1)));
        // End-to-end synthetic well-formed stream: still exit 0, complete classification, informational counter reported.
        var eGood2 = Gate1AuthenticPreFlowVerify.Run(good, outJ);
        using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(outJ));
        var root = doc.RootElement;
        var reported = root.TryGetProperty("classificationComplete", out var cc) && cc.GetBoolean()
            && root.TryGetProperty("informationalCounters", out var ic) && ic.TryGetProperty("liveFirstExtractionDoesNotSpanFlow_reextract", out _)
            && root.GetProperty("failClosedCounters").TryGetProperty("liveDdHigher", out _);
        log?.Invoke($"PR1284 exits: good={eGood2} authentic={eAuth} ddHigher={eDdHi} ddLower={eDdLo} stricter={eStrict} onBarStricter={eObStrict} reextract={eReex} missingPlan={eNoPlan} missingInterval={eNoIv} missingTruth={eNoTruth} extraEvaluated={eExtraEval} renamedRefusal={eRenamedRefusal} looserOverDd={eLooserOverDd} truthOverDd={eTruthOverDd} refusedOverStrict={eRefOverStrict} ddOverStrict={eDdOverStrict} strictOverIncomplete={eStrictOverIncomplete} consistentPlanMismatch={ePlanCons} reported={reported}");
        check(eGood2 == V && reported, "PR1284_synthetic_stream_passes_complete_and_reports_new_counters");
        check(eAuth == V, "PR1284_authentic_51646895130_still_exit_0_matched_holds_are_not_stricter");
        check(eDdHi == Gate1AuthenticPreFlowVerify.ExitDdDivergence, "PR1284_m1_fails_closed_on_live_dd_higher");
        check(eDdLo == Gate1AuthenticPreFlowVerify.ExitDdDivergence, "PR1284_m1_fails_closed_on_live_dd_lower");
        check(eStrict == Gate1AuthenticPreFlowVerify.ExitLiveStricter, "PR1284_m1_fails_closed_on_live_stricter_than_restart_sync");
        check(eObStrict == Gate1AuthenticPreFlowVerify.ExitLiveStricter, "PR1284_m1_fails_closed_on_live_stricter_than_restart_onbar");
        check(eReex == V, "PR1284_i2_reextract_remains_informational");
        check(eNoPlan == Gate1AuthenticPreFlowVerify.ExitClassificationIncomplete, "PR1284_i1_fails_closed_when_plan_classification_missing");
        check(eNoIv == Gate1AuthenticPreFlowVerify.ExitClassificationIncomplete, "PR1284_i1_fails_closed_when_interval_classification_missing");
        check(eNoTruth == Gate1AuthenticPreFlowVerify.ExitClassificationIncomplete, "PR1284_i1_fails_closed_when_truth_classification_missing");
        check(eExtraEval == Gate1AuthenticPreFlowVerify.ExitClassificationIncomplete, "PR1284_i1_fails_closed_when_evaluated_exceeds_classified");
        check(eRenamedRefusal == Gate1AuthenticPreFlowVerify.ExitClassificationIncomplete, "PR1284_i1_fails_closed_when_refusal_emitted_under_other_name");
        check(eLooserOverDd == Gate1AuthenticPreFlowVerify.ExitLiveLooser, "PR1284_precedence_exit2_before_dd_divergence");
        check(eTruthOverDd == Gate1AuthenticPreFlowVerify.ExitTruthOutsideInterval, "PR1284_precedence_exit6_before_dd_divergence");
        check(eRefOverStrict == Gate1AuthenticPreFlowVerify.ExitIntervalRefused, "PR1284_precedence_exit8_before_stricter");
        check(eDdOverStrict == Gate1AuthenticPreFlowVerify.ExitDdDivergence, "PR1284_precedence_exit9_before_stricter");
        check(eStrictOverIncomplete == Gate1AuthenticPreFlowVerify.ExitLiveStricter, "PR1284_precedence_exit10_before_incomplete");
        check(ePlanCons == Gate1AuthenticPreFlowVerify.ExitPlanMismatch, "PR1284_i1_consistent_plan_mismatch_still_exit7");
    }

    /// <summary>
    /// V8 (TEAM_ASSIGNMENT 2026-12-24 19:17): RESTART_PARITY_HOLD with NO certified restart monetary state to adopt (restart not
    /// Operational: live coverage refresh failure; extracted coverage with a gap) -> the reported live equity authority is UNKNOWN
    /// (DD=1, floors=MAX, risk budget 0) on SYNC and OnBar, new risk refused; the hold is transient: once the restart on the same
    /// inputs is Operational and certifies, live reports the certified state again and admits exactly like restart (V0 control).
    /// </summary>
    private static void RestartNotOperationalAuthority(Action<bool, string> check, Action<string>? log)
    {
        var v = Variants[0];
        const string tag = "IA3M1_V8";
        IReadOnlyDictionary<string, HistoricalSymbolCoverage>? Cov(long t) => Gate1HistoricalCoverageFixture.FromEvidence(MarketAt(v, t), barsOnly: true);
        bool UnknownState(CashFlowAdjustedPeakSnapshot s) => s.EquityAuthorityUnknown && s.DrawdownFraction == 1m &&
            s.FloorEur == decimal.MaxValue && s.HardLimitFloorEur == decimal.MaxValue && s.RemainingRiskBudgetEur == 0m;
        CloudStartupReconstructionResult Restart(CloudBrokerLedgerSnapshot l, IReadOnlyDictionary<string, HistoricalSymbolCoverage>? cov, out CleanSlateCloudStatelessAdapter ad)
        {
            ad = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
            return ad.ReconstructFromBrokerLedger(l, initialBalanceOverrideEur: 300m, currentBars: Bars(l.CapturedAtUtcMs), historicalCoverage: cov,
                requireHistoricalPeakCoverage: true, preFlowEvidence: MarketAt(v, l.CapturedAtUtcMs));
        }

        var l1 = Flat300(2000L) with { EquityEur = 245m, MarginEur = 30m, FreeMarginEur = 215m, OpenPositions = [Pos(-55m, null)] };
        var l2 = l1 with { CapturedAtUtcMs = 3000L, BalanceEur = 400m, EquityEur = 345m, FreeMarginEur = 315m, CashFlows = [Cf] };
        var l3 = l2 with { CapturedAtUtcMs = 5000L, BalanceEur = v.FinalBal, EquityEur = v.FinalBal, MarginEur = 0m, FreeMarginEur = v.FinalBal,
            OpenPositions = Array.Empty<CloudBrokerOpenPositionRaw>(), ClosedDeals = [v.CloseDeal] };
        var cl = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        cl.ReconstructFromBrokerLedger(Flat300(1000L), initialBalanceOverrideEur: 300m, currentBars: Bars(1000L),
            historicalCoverage: Cov(1000L), requireHistoricalPeakCoverage: true, preFlowEvidence: MarketAt(v, 1000L));
        cl.SynchronizeLiveLedgerDelta(l1, Bars(2000L), MarketAt(v, 2000L), Cov(2000L));
        cl.SynchronizeLiveLedgerDelta(l2, Bars(3000L), MarketAt(v, 3000L), Cov(3000L));
        var s5 = cl.SynchronizeLiveLedgerDelta(l3, Bars(5000L), MarketAt(v, 5000L), Cov(5000L));
        log?.Invoke($"{tag} t=5000 live (restart certifies): {S(s5.PeakSnapshot)} canOpen={s5.CanOpenNewRisk}");
        check(s5.CanOpenNewRisk && !s5.PeakSnapshot.EquityAuthorityUnknown, tag + "_baseline_live_admits_with_known_authority");

        // (A) live coverage refresh failure: the restart would extract nothing -> HaltedFailClosed (no certified state).
        var rA = Restart(l3 with { CapturedAtUtcMs = 5100L }, null, out _);
        cl.InvalidateSessionHistoricalCoverage("TEST_REFRESH_FAILED");
        var sA = cl.SynchronizeLiveLedgerDelta(l3 with { CapturedAtUtcMs = 5100L }, Bars(5100L));
        var oA = cl.EvaluateClosedBarTimestamp(5200L, Bars(5200L).Values.ToArray(), l3 with { CapturedAtUtcMs = 5200L }, candidateOverride: ForcedLong);
        log?.Invoke($"{tag}A SYNC live t=5100: {S(sA.PeakSnapshot)} canOpen={sA.CanOpenNewRisk} reason={sA.HaltReason} | restart(no extraction): state={rA.State} canOpen={rA.CanOpenNewRisk} reason={rA.HaltReason}");
        log?.Invoke($"{tag}A ONBAR live t=5200: {S(oA.PeakSnapshot)} canOpen={oA.CanOpenNewRisk} admitted={oA.Decisions.Count(d => d.Admitted)} intents={oA.AdvisoryOrderIntents.Count}");
        check(rA.State != CloudStatelessOperationalState.Operational, tag + "A_reference_restart_not_operational");
        check(!sA.CanOpenNewRisk && UnknownState(sA.PeakSnapshot), tag + "A_sync_reports_unknown_authority_and_refuses");
        check(!oA.CanOpenNewRisk && UnknownState(oA.PeakSnapshot) && !oA.Decisions.Any(d => d.Admitted) && oA.AdvisoryOrderIntents.Count == 0,
            tag + "A_onbar_reports_unknown_authority_and_refuses");
        check(cl.PeakEngine is { EquityAuthorityUnknown: false }, tag + "A_underlying_live_engine_not_sticky_suspended");

        // Recovery: refresh succeeds -> restart Operational and certifies -> live certified again, same state and admission as restart.
        cl.UpdateSessionHistoricalCoverage(Cov(5300L));
        var lR = l3 with { CapturedAtUtcMs = 5300L };
        var sR = cl.SynchronizeLiveLedgerDelta(lR, Bars(5300L), MarketAt(v, 5300L), Cov(5300L));
        var rR = Restart(lR, Cov(5300L), out var rRad);
        log?.Invoke($"{tag}A RECOVER live t=5300: {S(sR.PeakSnapshot)} canOpen={sR.CanOpenNewRisk} | restart: state={rR.State} {S(rR.PeakSnapshot)} canOpen={rR.CanOpenNewRisk}");
        check(sR.CanOpenNewRisk && rR.CanOpenNewRisk && !sR.PeakSnapshot.EquityAuthorityUnknown && cl.RestartParityAuthorityUnknownReason is null &&
              Math.Abs(sR.PeakSnapshot.DrawdownFraction - rR.PeakSnapshot.DrawdownFraction) <= Tol && Math.Abs(sR.PeakSnapshot.FloorEur - rR.PeakSnapshot.FloorEur) <= 0.01m,
            tag + "A_hold_is_transient_live_equals_certifying_restart");
        var lO = l3 with { CapturedAtUtcMs = 5400L };
        cl.UpdateSessionHistoricalCoverage(Cov(5400L));
        rRad.UpdateSessionHistoricalCoverage(Cov(5400L));
        var oL = cl.EvaluateClosedBarTimestamp(5400L, Bars(5400L).Values.ToArray(), lO, candidateOverride: ForcedLong);
        var oR = rRad.EvaluateClosedBarTimestamp(5400L, Bars(5400L).Values.ToArray(), lO, candidateOverride: ForcedLong);
        var aL = oL.Decisions.Count(d => d.Admitted); var aR = oR.Decisions.Count(d => d.Admitted);
        log?.Invoke($"{tag}A RECOVER ONBAR t=5400 live: canOpen={oL.CanOpenNewRisk} admitted={aL} | restart: canOpen={oR.CanOpenNewRisk} admitted={aR}");
        check(oL.CanOpenNewRisk && oR.CanOpenNewRisk && aL == aR && aL > 0, tag + "A_recovered_onbar_admission_parity_with_restart");

        // (B) extracted coverage with a gap (empty extraction for the traded symbol): restart HaltedFailClosed (coverage gap).
        var empty = new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal);
        var lB = l3 with { CapturedAtUtcMs = 5500L };
        var rB = Restart(lB, empty, out _);
        var sB = cl.SynchronizeLiveLedgerDelta(lB, Bars(5500L), MarketAt(v, 5500L), empty);
        var oB = cl.EvaluateClosedBarTimestamp(5600L, Bars(5600L).Values.ToArray(), l3 with { CapturedAtUtcMs = 5600L }, candidateOverride: ForcedLong);
        log?.Invoke($"{tag}B SYNC live t=5500: {S(sB.PeakSnapshot)} canOpen={sB.CanOpenNewRisk} reason={sB.HaltReason} | restart(gap): state={rB.State} canOpen={rB.CanOpenNewRisk} reason={rB.HaltReason}");
        log?.Invoke($"{tag}B ONBAR live t=5600: {S(oB.PeakSnapshot)} canOpen={oB.CanOpenNewRisk} admitted={oB.Decisions.Count(d => d.Admitted)}");
        check(rB.State != CloudStatelessOperationalState.Operational, tag + "B_reference_restart_not_operational");
        check(!sB.CanOpenNewRisk && UnknownState(sB.PeakSnapshot), tag + "B_sync_reports_unknown_authority_and_refuses");
        check(!oB.CanOpenNewRisk && UnknownState(oB.PeakSnapshot) && !oB.Decisions.Any(d => d.Admitted), tag + "B_onbar_reports_unknown_authority_and_refuses");
        var sB2 = cl.SynchronizeLiveLedgerDelta(l3 with { CapturedAtUtcMs = 5700L }, Bars(5700L), MarketAt(v, 5700L), Cov(5700L));
        log?.Invoke($"{tag}B RECOVER live t=5700: {S(sB2.PeakSnapshot)} canOpen={sB2.CanOpenNewRisk} unknownCount={cl.RestartParityAuthorityUnknownCount}");
        check(sB2.CanOpenNewRisk && !sB2.PeakSnapshot.EquityAuthorityUnknown && cl.RestartParityAuthorityUnknownReason is null,
            tag + "B_hold_is_transient_after_coverage_recovers");
    }

    private static readonly Func<CloudBarQuote, MhTsrSignal?, CleanSlateCandidate?> ForcedLong = (b, _) => new CleanSlateCandidate(
        b.Symbol, b.Factor, b.Family, 1, b.Ask, 0.0050m, b.AdverseSlippagePrice, b.EurPerUnitPerPrice, b.GapFractionQ99, b.CanCrossClose,
        b.EntryCostPerUnitEur, b.CloseCostPerUnitEur, 0.0060m, b.EntryCostPerUnitEur + b.CloseCostPerUnitEur, 0.0040m, b.MarginPerUnitEur,
        b.MinVolumeUnits, b.VolumeStepUnits, b.MaxVolumeUnits, 0.25, b.ObservedMarketPrice);

    private static void Scenario(Variant v, Action<bool, string> check, Action<string>? log)
    {
        var tag = "IA3M1_" + v.Tag;
        var live = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        live.ReconstructFromBrokerLedger(Flat300(1000L), initialBalanceOverrideEur: 300m);
        var obsPeakNav = v.ObservePeak ? v.PeakEq / 300m : 1m;
        if (v.ObservePeak)
        {
            var l0 = Flat300(1700L) with { EquityEur = v.PeakEq, MarginEur = 30m, FreeMarginEur = v.PeakEq - 30m, OpenPositions = [Pos(v.PeakEq - 300m, 0m)] };
            var s0 = live.SynchronizeLiveLedgerDelta(l0, Bars(1700L, v.PeakBid), MarketAt(v, 1700L));
            log?.Invoke($"{tag} t=1700 live: {S(s0.PeakSnapshot)}");
            check(Math.Abs(s0.PeakSnapshot.PeakNavPerUnit - obsPeakNav) <= Tol, tag + "_live_observes_pre_flow_peak");
        }
        var l1 = Flat300(2000L) with { EquityEur = 245m, MarginEur = 30m, FreeMarginEur = 215m, OpenPositions = [Pos(-55m, v.SwapAtFlow ? 0m : null)] };
        var s1 = live.SynchronizeLiveLedgerDelta(l1, Bars(2000L), MarketAt(v, 2000L));
        log?.Invoke($"{tag} t=2000 live: {S(s1.PeakSnapshot)}");
        var preFlowDd = 1m - (245m / 300m) / obsPeakNav;

        var l2 = l1 with { CapturedAtUtcMs = 3000L, BalanceEur = 400m, EquityEur = 345m, FreeMarginEur = 315m, CashFlows = [Cf] };
        var s2 = live.SynchronizeLiveLedgerDelta(l2, Bars(3000L), MarketAt(v, 3000L));
        log?.Invoke($"{tag} t=3000 flow live: {S(s2.PeakSnapshot)} canOpen={s2.CanOpenNewRisk} reason={s2.HaltReason}");
        // IA3-M1 core: the live-known pre-flow peak survives the flow sync (incl. R1 adoption of a suspended re-derivation).
        check(s2.PeakSnapshot.PeakNavPerUnit >= obsPeakNav - Tol, tag + "_flow_sync_keeps_live_pre_flow_peak");

        var l3 = l2 with { CapturedAtUtcMs = 5000L, BalanceEur = v.FinalBal, EquityEur = v.FinalBal, MarginEur = 0m, FreeMarginEur = v.FinalBal,
            OpenPositions = Array.Empty<CloudBrokerOpenPositionRaw>(), ClosedDeals = [v.CloseDeal] };
        var s3 = live.SynchronizeLiveLedgerDelta(l3, Bars(5000L), MarketAt(v, 5000L));
        // Restart WITHOUT historical coverage (V4 decision (b)) and WITH native historical coverage (V4 decision (c)).
        var rAd = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        var r3 = rAd.ReconstructFromBrokerLedger(l3, initialBalanceOverrideEur: 300m, currentBars: Bars(5000L), preFlowEvidence: MarketAt(v, 5000L));
        // OWNER 17:23 EET: the normal restart path EXTRACTS the collected history. h3 = extracted coverage (bars + ticks);
        // c3 = cBot-shaped extraction (CleanSlateHistoryLoader output: M1 Bid bars only, requireHistoricalPeakCoverage = true);
        // r3 = extraction NOT performed (fail-closed case).
        var cAd = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        var c3 = cAd.ReconstructFromBrokerLedger(l3, initialBalanceOverrideEur: 300m, currentBars: Bars(5000L),
            historicalCoverage: Gate1HistoricalCoverageFixture.FromEvidence(MarketAt(v, 5000L), barsOnly: true),
            requireHistoricalPeakCoverage: true, preFlowEvidence: MarketAt(v, 5000L));
        var hAd = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        var h3 = hAd.ReconstructFromBrokerLedger(l3, initialBalanceOverrideEur: 300m, currentBars: Bars(5000L),
            historicalCoverage: Gate1HistoricalCoverageFixture.FromEvidence(MarketAt(v, 5000L)), preFlowEvidence: MarketAt(v, 5000L));
        log?.Invoke($"{tag} t=5000 live:    {S(s3.PeakSnapshot)} canOpen={s3.CanOpenNewRisk} reason={s3.HaltReason} reanchors={live.LateEvidenceReanchorCount} resusp={live.LateEvidenceResuspensionCount}");
        log?.Invoke($"{tag} t=5000 restart(extraction not performed): {S(r3.PeakSnapshot)} canOpen={r3.CanOpenNewRisk} reason={r3.HaltReason}");
        log?.Invoke($"{tag} t=5000 restart(cBot-shaped extraction, bars only): state={c3.State} {S(c3.PeakSnapshot)} canOpen={c3.CanOpenNewRisk} reason={c3.HaltReason}");
        log?.Invoke($"{tag} t=5000 restart(hist coverage): state={h3.State} {S(h3.PeakSnapshot)} canOpen={h3.CanOpenNewRisk} reason={h3.HaltReason}");

        // TEAM_DIRECTION 17:35 parity: a cBot-shaped CONTINUOUS live session (started with requireHistoricalPeakCoverage, every sync
        // receives the coverage extracted at that moment, M1 Bid bars only) must take the SAME risk decision as the cBot-shaped
        // restart c3 on the same ledger (closes V0b: a peak between live syncs that only restart saw).
        {
            IReadOnlyDictionary<string, HistoricalSymbolCoverage>? Cov(long t) => Gate1HistoricalCoverageFixture.FromEvidence(MarketAt(v, t), barsOnly: true);
            var cl = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
            var cs0 = cl.ReconstructFromBrokerLedger(Flat300(1000L), initialBalanceOverrideEur: 300m, currentBars: Bars(1000L),
                historicalCoverage: Cov(1000L), requireHistoricalPeakCoverage: true, preFlowEvidence: MarketAt(v, 1000L));
            if (v.ObservePeak)
                cl.SynchronizeLiveLedgerDelta(Flat300(1700L) with { EquityEur = v.PeakEq, MarginEur = 30m, FreeMarginEur = v.PeakEq - 30m, OpenPositions = [Pos(v.PeakEq - 300m, 0m)] },
                    Bars(1700L, v.PeakBid), MarketAt(v, 1700L), Cov(1700L));
            var cs1 = cl.SynchronizeLiveLedgerDelta(l1, Bars(2000L), MarketAt(v, 2000L), Cov(2000L));
            log?.Invoke($"{tag} PARITY cBot-live t=2000: {S(cs1.PeakSnapshot)} canOpen={cs1.CanOpenNewRisk} hold={cl.RestartParityHoldReason}");
            var cs2 = cl.SynchronizeLiveLedgerDelta(l2, Bars(3000L), MarketAt(v, 3000L), Cov(3000L));
            log?.Invoke($"{tag} PARITY cBot-live t=3000: canOpen={cs2.CanOpenNewRisk} reason={cs2.HaltReason} hold={cl.RestartParityHoldReason}");
            var cs3 = cl.SynchronizeLiveLedgerDelta(l3, Bars(5000L), MarketAt(v, 5000L), Cov(5000L));
            log?.Invoke($"{tag} PARITY cBot-live t=5000: {S(cs3.PeakSnapshot)} canOpen={cs3.CanOpenNewRisk} reason={cs3.HaltReason} adoptions={cl.RestartParityAdoptionCount}");
            log?.Invoke($"{tag} PARITY cBot-restart t=5000: {S(c3.PeakSnapshot)} canOpen={c3.CanOpenNewRisk} reason={c3.HaltReason}");
            check(cs0.State == CloudStatelessOperationalState.Operational, tag + "_parity_cbot_live_starts_operational");
            check(cs3.CanOpenNewRisk == c3.CanOpenNewRisk, tag + "_parity_cbot_live_same_new_risk_decision_as_restart");
            check(c3.CanOpenNewRisk || !cs3.CanOpenNewRisk, tag + "_parity_cbot_live_never_looser_than_restart");
            if (cs3.CanOpenNewRisk && c3.CanOpenNewRisk)
                check(cs3.PeakSnapshot.DrawdownFraction >= c3.PeakSnapshot.DrawdownFraction - Tol && cs3.PeakSnapshot.FloorEur >= c3.PeakSnapshot.FloorEur - 0.01m,
                    tag + "_parity_cbot_live_dd_and_floor_at_least_restart");

            // IA4-M1: the cBot OnBar admission path (EvaluateClosedBarTimestamp, forced long candidate) must take the SAME
            // new-risk decision live vs restart (restart at t=5000, then the same OnBar at t=5600).
            var l4 = l3 with { CapturedAtUtcMs = 5600L };
            cl.UpdateSessionHistoricalCoverage(Cov(5600L));
            cl.UpdateSessionPreFlowEvidence(MarketAt(v, 5600L));
            var le = cl.EvaluateClosedBarTimestamp(5600L, Bars(5600L).Values.ToArray(), l4, candidateOverride: ForcedLong);
            var rsAd = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
            rsAd.ReconstructFromBrokerLedger(l3, initialBalanceOverrideEur: 300m, currentBars: Bars(5000L), historicalCoverage: Cov(5000L),
                requireHistoricalPeakCoverage: true, preFlowEvidence: MarketAt(v, 5000L));
            rsAd.UpdateSessionHistoricalCoverage(Cov(5600L));
            rsAd.UpdateSessionPreFlowEvidence(MarketAt(v, 5600L));
            CloudBarEvaluationResult? re = null;
            if (rsAd.State == CloudStatelessOperationalState.Operational)
                re = rsAd.EvaluateClosedBarTimestamp(5600L, Bars(5600L).Values.ToArray(), l4, candidateOverride: ForcedLong);
            var reOpen = re?.CanOpenNewRisk ?? false;
            var reAdmitted = re?.Decisions.Count(d => d.Admitted) ?? 0;
            var leAdmitted = le.Decisions.Count(d => d.Admitted);
            log?.Invoke($"{tag} ONBAR live t=5600: canOpen={le.CanOpenNewRisk} intents={le.AdvisoryOrderIntents.Count} admitted={leAdmitted} halt={le.HaltReason}");
            log?.Invoke($"{tag} ONBAR restart t=5600: canOpen={reOpen} intents={re?.AdvisoryOrderIntents.Count ?? 0} admitted={reAdmitted} halt={re?.HaltReason}");
            check(le.CanOpenNewRisk == reOpen, tag + "_onbar_live_same_new_risk_decision_as_restart");
            check(reOpen || (leAdmitted == 0 && le.AdvisoryOrderIntents.Count == 0), tag + "_onbar_live_never_admits_when_restart_refuses");
            check((leAdmitted > 0) == (reAdmitted > 0), tag + "_onbar_live_admission_equals_restart_admission");

            // TEAM_ASSIGNMENT 18:58 (audit §3.4): when restart refuses new risk, the REPORTED live monetary state (SYNC and OnBar)
            // is at least as conservative as restart's: same authority, U, DD >= restart, floors >= restart, peak/u >= restart.
            bool AtLeastAsConservativeState(CashFlowAdjustedPeakSnapshot l, CashFlowAdjustedPeakSnapshot r) =>
                l.EquityAuthorityUnknown == r.EquityAuthorityUnknown && Math.Abs(l.Units - r.Units) <= Tol &&
                l.DrawdownFraction >= r.DrawdownFraction - Tol && l.FloorEur >= r.FloorEur - 0.01m &&
                l.HardLimitFloorEur >= r.HardLimitFloorEur - 0.01m && l.PeakNavPerUnit >= r.PeakNavPerUnit - Tol;
            log?.Invoke($"{tag} STATE cBot-live t=5000: {S(cs3.PeakSnapshot)} | cBot-restart t=5000: {S(c3.PeakSnapshot)} | stateAdoptionsOnRefusal={cl.RestartParityStateAdoptionOnRefusalCount}");
            if (re is not null)
                log?.Invoke($"{tag} STATE OnBar live t=5600: {S(le.PeakSnapshot)} | OnBar restart t=5600: {S(re.PeakSnapshot)}");
            if (!c3.CanOpenNewRisk && c3.State == CloudStatelessOperationalState.Operational)
            {
                check(AtLeastAsConservativeState(cs3.PeakSnapshot, c3.PeakSnapshot), tag + "_state_sync_live_at_least_as_conservative_as_refusing_restart");
                if (re is not null)
                    check(AtLeastAsConservativeState(le.PeakSnapshot, re.PeakSnapshot), tag + "_state_onbar_live_at_least_as_conservative_as_refusing_restart");
                if (!v.ObservePeak)
                    check(Math.Abs(cs3.PeakSnapshot.PeakNavPerUnit - c3.PeakSnapshot.PeakNavPerUnit) <= Tol &&
                          Math.Abs(cs3.PeakSnapshot.DrawdownFraction - c3.PeakSnapshot.DrawdownFraction) <= Tol,
                        tag + "_state_sync_live_equals_restart_when_live_saw_no_extra_peak");
                else
                    check(cs3.PeakSnapshot.PeakNavPerUnit >= obsPeakNav - Tol, tag + "_state_adoption_keeps_live_observed_pre_flow_peak");
            }
            else
            {
                // V0 control: restart admits at t=5000 -> live admits with the SAME monetary state (refusal adoptions at earlier
                // syncs, while restart refused there, must not leave live stricter once restart certifies).
                check(cs3.CanOpenNewRisk && c3.CanOpenNewRisk && AtLeastAsConservativeState(cs3.PeakSnapshot, c3.PeakSnapshot) &&
                      Math.Abs(cs3.PeakSnapshot.DrawdownFraction - c3.PeakSnapshot.DrawdownFraction) <= Tol &&
                      Math.Abs(cs3.PeakSnapshot.FloorEur - c3.PeakSnapshot.FloorEur) <= 0.01m,
                    tag + "_state_control_live_equals_restart_when_restart_admits");
            }

            // IA4-m2: a failed live coverage refresh never leaves the last coverage permissive.
            var fl = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
            fl.ReconstructFromBrokerLedger(Flat300(1000L), initialBalanceOverrideEur: 300m, currentBars: Bars(1000L),
                historicalCoverage: Cov(1000L), requireHistoricalPeakCoverage: true);
            fl.InvalidateSessionHistoricalCoverage("TEST_REFRESH_FAILED");
            var fs = fl.SynchronizeLiveLedgerDelta(Flat300(1100L), Bars(1100L));
            check(!fs.CanOpenNewRisk && (fs.HaltReason ?? "").Contains("LIVE_COVERAGE_REFRESH_FAILED", StringComparison.Ordinal), tag + "_coverage_refresh_failure_holds_new_risk");
            fl.UpdateSessionHistoricalCoverage(Cov(1200L));
            var fs2 = fl.SynchronizeLiveLedgerDelta(Flat300(1200L), Bars(1200L));
            check(fs2.CanOpenNewRisk, tag + "_coverage_refresh_success_releases_hold");
        }

        // Truth band: pre-flow equity E in native [L, H]; U_true = 300 (E + 100) / E; true peak/unit >= observed.
        var iv = PreCashFlowEquityIntervalBuilder.Build(new BrokerCashFlowTransaction(10L, 2500L, BrokerCashFlowKind.Deposit, 100m, 400m),
            CleanSlateBrokerLedgerBridge.BuildPreFlowPositionEvidence(l3, null), MarketAt(v, 5000L));
        var ddTrueMin = decimal.MaxValue;
        foreach (var e in new[] { iv.LowerEur, iv.UpperEur })
        {
            var u = 300m * (e + 100m) / e;
            var ddTrue = 1m - (v.FinalBal / u) / obsPeakNav;
            ddTrueMin = Math.Min(ddTrueMin, ddTrue);
            log?.Invoke($"{tag} TRUTH E_pre={F(e)} U_true={F(u)} NAV@5000={F(v.FinalBal / u)} DD_vs_observed_peak={F(ddTrue)}");
        }
        var liveLiftedBelowLimit = !s3.PeakSnapshot.EquityAuthorityUnknown && s3.PeakSnapshot.DrawdownFraction < OwnerLimit;
        // OWNER-limit safety: live never reports DD < 30% while the true DD vs its own demonstrated peak is >= 30%.
        if (ddTrueMin >= OwnerLimit)
            check(!liveLiftedBelowLimit, tag + "_live_never_lifts_below_limit_when_true_dd_at_or_above_limit");
        // Live keeps at least its observed pre-flow peak whenever its equity authority is known.
        if (!s3.PeakSnapshot.EquityAuthorityUnknown)
            check(s3.PeakSnapshot.PeakNavPerUnit >= obsPeakNav - Tol, tag + "_live_lifted_state_keeps_pre_flow_peak");
        // V4 (b): restart without historical pre-flow peak coverage never lifts a Gate 1 unknown-pre-flow-equity suspension.
        check(r3.State == CloudStatelessOperationalState.Operational && r3.PeakSnapshot.EquityAuthorityUnknown && !r3.CanOpenNewRisk,
            tag + "_restart_without_extracted_coverage_stays_suspended");
        check((r3.HaltReason ?? "").Contains(CashFlowAdjustedPeakEngine.PreFlowPeakCoverageMissingPrefix, StringComparison.Ordinal),
            tag + "_restart_without_extracted_coverage_reason_is_coverage_missing");
        // Normal restart path (cBot-shaped extraction) takes the same decision as the extracted-coverage restart.
        check(c3.State == CloudStatelessOperationalState.Operational &&
              c3.PeakSnapshot.EquityAuthorityUnknown == h3.PeakSnapshot.EquityAuthorityUnknown && c3.CanOpenNewRisk == h3.CanOpenNewRisk,
            tag + "_cbot_shaped_extraction_same_decision_as_extracted_coverage");
        // V4 (c): restart with native coverage is Operational and never less conservative than the OWNER-limit truth.
        check(h3.State == CloudStatelessOperationalState.Operational, tag + "_restart_with_coverage_operational");
        if (ddTrueMin >= OwnerLimit)
        {
            check(h3.PeakSnapshot.EquityAuthorityUnknown && !h3.CanOpenNewRisk, tag + "_restart_with_coverage_stays_suspended_when_true_dd_at_or_above_limit");
            check((h3.HaltReason ?? "").Contains(CashFlowAdjustedPeakEngine.WindowDdAtLimitPrefix, StringComparison.Ordinal),
                tag + "_restart_with_coverage_refusal_is_window_dd_at_limit");
        }
        // V4 parity: live and restart-with-coverage take the same admission decision with the same refusal family.
        if (v.LiveMissesSpike)
        {
            check(h3.PeakSnapshot.EquityAuthorityUnknown && !h3.CanOpenNewRisk, tag + "_restart_with_coverage_sees_unobserved_spike_and_stays_suspended");
            log?.Invoke($"{tag} NOTE: this plain live session runs WITHOUT extracted coverage (restart-parity shadow disabled; not the cBot path): " +
                $"unknown={s3.PeakSnapshot.EquityAuthorityUnknown}, canOpen={s3.CanOpenNewRisk}. The cBot-shaped session (PARITY/ONBAR/STATE lines) refuses new risk and reports restart's monetary state.");
            return;
        }
        check(s3.PeakSnapshot.EquityAuthorityUnknown == h3.PeakSnapshot.EquityAuthorityUnknown && s3.CanOpenNewRisk == h3.CanOpenNewRisk,
            tag + "_live_restart_with_coverage_same_decision");
        // Live is never less conservative than either restart variant.
        check(AtLeastAsConservative(s3.PeakSnapshot, s3.CanOpenNewRisk, h3.PeakSnapshot, h3.CanOpenNewRisk), tag + "_live_at_least_as_conservative_as_restart_with_coverage");

        if (!v.ObservePeak)
        {
            // V0: no live peak above balance => live and restart WITH coverage identical (R1/R2/R4 + IA2-M2 parity preserved).
            check(s3.PeakSnapshot.EquityAuthorityUnknown == h3.PeakSnapshot.EquityAuthorityUnknown &&
                  Math.Abs(s3.PeakSnapshot.Units - h3.PeakSnapshot.Units) <= Tol &&
                  Math.Abs(s3.PeakSnapshot.DrawdownFraction - h3.PeakSnapshot.DrawdownFraction) <= Tol &&
                  Math.Abs(s3.PeakSnapshot.PeakNavPerUnit - h3.PeakSnapshot.PeakNavPerUnit) <= Tol &&
                  Math.Abs(s3.PeakSnapshot.FloorEur - h3.PeakSnapshot.FloorEur) <= 0.000001m &&
                  s3.CanOpenNewRisk == h3.CanOpenNewRisk, tag + "_no_peak_live_restart_with_coverage_parity");
        }
        if (v.Tag.StartsWith("V3", StringComparison.Ordinal))
        {
            check(s3.PeakSnapshot.EquityAuthorityUnknown && !s3.CanOpenNewRisk, tag + "_live_stays_suspended");
            check((s3.HaltReason ?? "").Contains(CashFlowAdjustedPeakEngine.WindowDdAtLimitPrefix, StringComparison.Ordinal), tag + "_refusal_is_window_dd_at_limit");
            check(live.LateEvidenceReanchorCount == 0, tag + "_no_reanchor_counted");
        }
        if (v.Tag.StartsWith("V2", StringComparison.Ordinal))
        {
            // Pre-flow DD already >= limit (31.94%): a cash flow must never erase a known breach.
            check(preFlowDd >= OwnerLimit && !liveLiftedBelowLimit, tag + "_known_breach_not_erased_by_flow");
        }
        log?.Invoke($"{tag} SUMMARY preFlowDD={F(preFlowDd)} trueDDmin={F(ddTrueMin)} live(unknown={s3.PeakSnapshot.EquityAuthorityUnknown},DD={F(s3.PeakSnapshot.DrawdownFraction)},Floor={F(s3.PeakSnapshot.FloorEur)}) restartNoCov(unknown={r3.PeakSnapshot.EquityAuthorityUnknown}) restartCov(unknown={h3.PeakSnapshot.EquityAuthorityUnknown},DD={F(h3.PeakSnapshot.DrawdownFraction)},peak/u={F(h3.PeakSnapshot.PeakNavPerUnit)},Floor={F(h3.PeakSnapshot.FloorEur)})");
    }
}
