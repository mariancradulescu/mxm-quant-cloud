// MXM EXP-C1 Causal Constraint Cleanup (opt-in, default OFF) — DIRECTOR ask-bvubmb, 2026-12-25.
// Deterministic SYNTHETIC fixtures only (public-style contract terms: 1000-unit FX min lot, 30:1 retail margin); no decryption,
// no OOS data, no network, no wall clock. Timestamps are synthetic epoch hours (1970-01-05 = Monday), not calendar data.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class ExpC1CausalConstraintCleanupChecks
{
    private const long HourMs = 3_600_000L;
    private const long DayMs = 24L * HourMs;
    private const long MondayMs = 4L * DayMs; // 1970-01-05T00:00Z (Monday)
    private const decimal Equity = 300m;      // OWNER_SPEC book of the scenario (test fixture only)
    private const string Binding = "acct-expc1";

    // (symbol, price, EUR per unit per price, margin per unit EUR at 30:1) — synthetic public-style terms, EUR = 1.10 USD = 165 JPY.
    private static readonly (string Symbol, decimal P0, decimal Cv, decimal Drift)[] Fx4 =
    {
        ("EURJPY", 165.00m, 1m / 165m, 0.00020m),
        ("EURUSD", 1.1000m, 1m / 1.10m, 0.00022m),
        ("GBPUSD", 1.2700m, 1m / 1.10m, -0.00018m),
        ("USDJPY", 150.00m, 1m / 165m, -0.00021m),
    };
    private const decimal MinUnits = 1000m;

    private static decimal MarginPerUnit(decimal price, decimal cv) => decimal.Round(price * cv / 30m, 8);

    private static bool IsWeekendClose(long closeMs)
    {
        var how = ExpC1CausalConstraintCleanup.HourOfWeek(closeMs);
        return how >= 4 * 24 + 23 && how <= 6 * 24 + 22; // closes after Fri 22:00 up to Sun 22:00: market closed
    }

    /// <summary>FX4 H1 stream with real weekend gaps (Fri 22:00 -> Sun 22:00) and a gapped Sunday open.</summary>
    internal static List<List<CleanSlateReplayBar>> BuildFxStream(int weeks, bool askOpenAtGaps = false)
    {
        ulong state = 0xD1B54A32D192ED03UL;
        double Next() { state = state * 6364136223846793005UL + 1442695040888963407UL; return ((state >> 11) / (double)(1UL << 53)) - 0.5d; }
        var px = Fx4.Select(u => u.P0).ToArray();
        var steps = new List<List<CleanSlateReplayBar>>();
        var prevClose = long.MinValue;
        for (var h = 1; h <= weeks * 168; h++)
        {
            var ts = MondayMs + h * HourMs;
            if (IsWeekendClose(ts)) continue;
            var gapped = prevClose != long.MinValue && ts - prevClose > HourMs;
            prevClose = ts;
            var regime = ((h / 100) % 2 == 0) ? 1m : -1m;
            var row = new List<CleanSlateReplayBar>(Fx4.Length);
            for (var k = 0; k < Fx4.Length; k++)
            {
                var u = Fx4[k];
                var open = gapped ? decimal.Round(px[k] * (1m + (decimal)(Next() * 0.004d)), 6) : px[k];
                var ret = regime * u.Drift + (decimal)(Next() * 0.0016d);
                var close = decimal.Round(open * (1m + ret), 6);
                px[k] = close;
                var spread = decimal.Round(close * 0.00006m, 6);
                var hi = Math.Max(open, close) * 1.0004m;
                var lo = Math.Min(open, close) * 0.9996m;
                row.Add(new CleanSlateReplayBar(
                    TimestampUtcMs: ts, Symbol: u.Symbol, AssetClass: "FX", Factor: "F_" + u.Symbol, Family: "TREND",
                    Bid: close - spread / 2m, Ask: close + spread / 2m, High: decimal.Round(hi, 6), Low: decimal.Round(lo, 6),
                    EurPerUnitPerPrice: u.Cv, MinVolumeUnits: MinUnits, VolumeStepUnits: MinUnits, MaxVolumeUnits: MinUnits * 1000m,
                    MarginPerUnitEur: MarginPerUnit(close, u.Cv), EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m,
                    AdverseSlippagePrice: decimal.Round(close * 0.00002m, 8), GapFractionQ99: 0.020m, CanCrossClose: true, CostBps: 1.2,
                    ObservedMarketPrice: close, Open: open,
                    // IA-1288-M3 witness: an explicit AskOpen 0.6% away from the Open + spread convention at every reopening gap.
                    AskOpen: askOpenAtGaps && gapped ? decimal.Round(open * 1.006m, 6) : null));
            }
            steps.Add(row);
        }
        return steps;
    }

    private static CloudBarQuote ToCloud(CleanSlateReplayBar b) => new(
        TimestampUtcMs: b.TimestampUtcMs, Symbol: b.Symbol, AssetClass: b.AssetClass, Factor: b.Factor, Family: b.Family,
        Bid: b.Bid, Ask: b.Ask, High: b.High, Low: b.Low, EurPerUnitPerPrice: b.EurPerUnitPerPrice,
        MarginPerUnitEur: b.MarginPerUnitEur, EntryCostPerUnitEur: b.EntryCostPerUnitEur, CloseCostPerUnitEur: b.CloseCostPerUnitEur,
        AdverseSlippagePrice: b.AdverseSlippagePrice, GapFractionQ99: b.GapFractionQ99, CanCrossClose: b.CanCrossClose,
        MinVolumeUnits: b.MinVolumeUnits, VolumeStepUnits: b.VolumeStepUnits, MaxVolumeUnits: b.MaxVolumeUnits,
        CostBps: b.CostBps, ObservedMarketPrice: b.ObservedMarketPrice, MinimumCommissionEur: b.MinimumCommissionEur,
        SwapPerDayPerUnitEur: b.SwapPerDayPerUnitEur, Open: b.Open, IntrabarRangeObserved: true);

    /// <summary>Core / Wave2Eval authority path driven with canonical Core inputs (own causal gap states, as every surface).</summary>
    private static string _coreGapLayerDigest = string.Empty;

    private static List<ExecutiveDecisionSet> RunCore(bool expC1, List<List<CleanSlateReplayBar>> stream)
    {
        var a = new NativeExecutiveAuthority(TrackAPrA2ExecutiveParityChecks.ParitySignalConfig(), expC1CausalConstraintCleanup: expC1);
        var layer = new ExpC1GapLayer();
        var outp = new List<ExecutiveDecisionSet>();
        foreach (var row in stream)
        {
            var ts = row[0].TimestampUtcMs;
            var bars = new List<CausalRlsH1Bar>();
            var econ = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal);
            var inputs = new Dictionary<string, ExpC1InstrumentInputs>(StringComparer.Ordinal);
            foreach (var b in row) layer.Observe(b.Symbol, b.AssetClass, ts, b.Open, b.Bid);
            layer.Record(ts, row.Select(b => (b.Symbol, (string?)b.AssetClass)));
            foreach (var b in row)
            {
                var (bar, e) = CleanSlateCoreSession.BuildExecutiveInputs(b, a.WorstStopFraction, true);
                if (bar.HasValue) bars.Add(bar.Value);
                econ[b.Symbol] = e;
                var prof = layer.Profile(b.Symbol, b.AssetClass, ts);
                inputs[b.Symbol] = ExpC1CausalConstraintCleanup.BuildInputs(b.Symbol, b.Bid, b.Ask, b.EurPerUnitPerPrice, b.MinVolumeUnits,
                    b.MarginPerUnitEur, b.EntryCostPerUnitEur, b.CloseCostPerUnitEur, b.AdverseSlippagePrice, prof);
            }
            var snap = new ExecutiveSnapshot(ts, bars, Equity, econ);
            if (expC1) snap = snap with { ExpC1Inputs = inputs, ExpC1PeakEquityEur = Equity, ExpC1UsedMarginEur = 0m };
            outp.Add(a.Decide(snap));
        }
        _coreGapLayerDigest = layer.Digest;
        return outp;
    }

    private static CleanSlateReplayConfig ReplayCfg(bool? expC1) => expC1 is bool on
        ? new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, Equity, "EXPC1", RequireMatureSignal: false,
            ExecutiveSignalConfig: TrackAPrA2ExecutiveParityChecks.ParitySignalConfig(), ExpC1CausalConstraintCleanup: on)
        : new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, Equity, "EXPC1", RequireMatureSignal: false,
            ExecutiveSignalConfig: TrackAPrA2ExecutiveParityChecks.ParitySignalConfig());

    private static CleanSlateCloudConfig CloudCfg(bool? expC1)
    {
        var c = CleanSlateCloudConfig.CreateLiveOperational("EXPC1", requireMatureSignal: false) with
        { ExecutiveSignalConfig = TrackAPrA2ExecutiveParityChecks.ParitySignalConfig() };
        return expC1 is bool on ? c with { ExpC1CausalConstraintCleanup = on } : c;
    }

    private static CloudBrokerLedgerSnapshot Ledger(long at) => new(Binding, "EUR", at, Equity, Equity, 0m, Equity,
        Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>());

    private static (string Replay, string Cloud) RunSurfacesNoTrade(bool? expC1, List<List<CleanSlateReplayBar>> stream, int from = 0,
        int warmupSteps = int.MaxValue, List<string>? replayLines = null, List<string>? cloudLines = null)
    {
        var skip = from > 0 && warmupSteps < from ? from - warmupSteps : 0; // bounded warmup: only the last warmupSteps closed steps
        var replay = new CleanSlateCoreSession(ReplayCfg(expC1), candidateOverride: (_, _) => null);
        if (from > 0) replay.WarmupMhTsrFromBarHistory(stream.Skip(skip).Take(from - skip).SelectMany(r => r).ToList());
        if (replayLines is not null && replay.ExpC1GapLayer is not null) replay.ExpC1GapLayer.Sink = replayLines.Add;
        foreach (var row in stream.Skip(from)) replay.StepTimestamp(row[0].TimestampUtcMs, row);
        var cloud = new CleanSlateCloudStatelessAdapter(CloudCfg(expC1));
        cloud.ReconstructFromBrokerLedger(Ledger(from > 0 ? stream[from - 1][0].TimestampUtcMs : 0L), initialBalanceOverrideEur: Equity);
        if (from > 0) cloud.WarmupMhTsrFromBars(stream.Skip(skip).Take(from - skip).SelectMany(r => r).Select(ToCloud).ToList());
        if (cloudLines is not null && cloud.ExpC1GapLayer is not null) cloud.ExpC1GapLayer.Sink = cloudLines.Add;
        foreach (var row in stream.Skip(from))
        {
            var ts = row[0].TimestampUtcMs;
            cloud.EvaluateClosedBarTimestamp(ts, row.Select(ToCloud).ToList(), Ledger(ts), candidateOverride: (_, _) => null);
        }
        return (replay.ExecutiveDecisionDigest, cloud.ExecutiveDecisionDigest);
    }

    /// <summary>
    /// IA-1288-M1 witness harness (used by research/test_exp_c1_constraint_cleanup.py): feeds the SAME Wave2Eval H1 CSV
    /// (bar timestamp = open + 1 h = Wave2Eval close, Open = BidO, Bid = BidC, AskOpen = AskO) through Replay ON and Cloud ON and
    /// prints the canonical EXP-C1 gap-layer digests, to be compared with the Wave2Eval executable's own telemetry digest.
    /// Synthetic placeholders are used only for fields that the gap layer never reads.
    /// </summary>
    internal static int Wave2EvalParityHarness(string h1Csv, long endMs, string classes)
    {
        var cls = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kv in classes.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = kv.Split('=', 2);
            cls[p[0]] = p.Length > 1 ? p[1] : string.Empty;
        }
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        decimal D(string s) => decimal.Parse(s, System.Globalization.NumberStyles.Float, inv);
        var byClose = new SortedDictionary<long, List<CleanSlateReplayBar>>();
        foreach (var line in System.IO.File.ReadLines(h1Csv))
        {
            if (line.Length == 0 || line.StartsWith("symbol", StringComparison.Ordinal)) continue;
            var f = line.Split(',');
            var sym = f[0];
            var close = long.Parse(f[1], inv) + HourMs;
            if (close > endMs) continue;
            decimal bo = D(f[2]), bh = D(f[3]), bl = D(f[4]), bc = D(f[5]), ao = D(f[6]), ah = D(f[7]), al = D(f[8]), ac = D(f[9]);
            var ask = Math.Max(ac, bc);
            var mid = (bc + ask) / 2m;
            var hi = Math.Max(Math.Max(bh, ah), ask);
            var lo = Math.Min(Math.Min(bl, al), bc);
            if (!byClose.TryGetValue(close, out var list)) byClose[close] = list = new List<CleanSlateReplayBar>();
            list.Add(new CleanSlateReplayBar(TimestampUtcMs: close, Symbol: sym, AssetClass: cls.GetValueOrDefault(sym, string.Empty),
                Factor: "F_" + sym, Family: "TREND", Bid: bc, Ask: ask, High: hi, Low: lo, EurPerUnitPerPrice: 1m, MinVolumeUnits: MinUnits,
                VolumeStepUnits: MinUnits, MaxVolumeUnits: MinUnits * 1000m, MarginPerUnitEur: decimal.Round(mid / 30m, 8),
                EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m, AdverseSlippagePrice: decimal.Round(mid * 0.00002m, 8),
                GapFractionQ99: 0.020m, CanCrossClose: true, CostBps: 1.2, ObservedMarketPrice: mid, Open: bo, AskOpen: ao));
        }
        var stream = byClose.Values.Select(l => l.OrderBy(b => b.Symbol, StringComparer.Ordinal).ToList()).ToList();
        var rL = new List<string>();
        var cL = new List<string>();
        RunSurfacesNoTrade(true, stream, 0, int.MaxValue, rL, cL);
        Console.WriteLine($"EXPC1_PARITY replay {LinesDigest(rL)} {rL.Count}");
        Console.WriteLine($"EXPC1_PARITY cloud {LinesDigest(cL)} {cL.Count}");
        return rL.Count > 0 && rL.SequenceEqual(cL) ? 0 : 1;
    }

    private static string LinesDigest(IEnumerable<string> lines)
    {
        using var h = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        foreach (var l in lines) h.AppendData(System.Text.Encoding.UTF8.GetBytes(l + "\n"));
        return Convert.ToHexString(h.GetHashAndReset()).ToLowerInvariant();
    }

    private static int Admits(IEnumerable<ExecutiveDecisionSet> sets, string sym) =>
        sets.Sum(s => s.Decisions.Count(d => d.Symbol == sym && d.Action == NativeExecutiveAuthority.ActionAdmit));

    internal static void Run(Action<bool, string> check)
    {
        CheckCalendarAndGapReserve(check);
        CheckRealStopAndUnifiedCaps(check);
        CheckFx4PartitionUnlockAt300(check);
        CheckMarginCapSingleAndEnforced(check);
        CheckEligibilityUnifiedWclCap(check);
        CheckAllocatorInvariantsUnchanged(check);
        CheckSurfacesParityAndOffIdentity(check);
        CheckCloudShadowAligned(check);
    }

    /// <summary>
    /// IA-1288-m2 / M11: the Cloud AUTO-01 shadow (ReconstructInitialExpectedEdgeEur) replays the SAME EXP-C1 path as the live
    /// decision (flag, bounded Bid-only windows, peak and committed-margin definitions): an entry admitted ON is reconstructed ON.
    /// </summary>
    private static string _shDiag = "";

    private static void CheckCloudShadowAligned(Action<bool, string> check)
    {
        var stream = BuildFxStream(8);
        var core = RunCore(true, stream);
        var sIdx = -1;
        ExecutiveDecision? adm = null;
        for (var s = 400; s < stream.Count - 3 && adm is null; s++)
        {
            adm = core[s].Decisions.FirstOrDefault(d => d.Action == NativeExecutiveAuthority.ActionAdmit && d.HorizonHours >= 4);
            if (adm is not null) sIdx = s;
        }
        if (adm is null) { check(false, "EXPC1-SH1: no ON admit found in the synthetic stream (fixture)"); return; }
        var sigTs = stream[sIdx][0].TimestampUtcMs;
        var bar = stream[sIdx].Single(b => b.Symbol == adm.Symbol);
        var label = CleanSlateOrderLabel.Format(adm.HorizonHours, adm.Symbol, adm.Direction, sigTs);
        CloudBrokerLedgerSnapshot L(long at, bool withPos)
        {
            var pos = withPos
                ? new[] { new CloudBrokerOpenPositionRaw(PositionId: "P_EXPC1_SHADOW", Symbol: adm.Symbol, Factor: bar.Factor, Family: bar.Family,
                    Direction: adm.Direction, VolumeUnits: bar.MinVolumeUnits, EntryTimeUtcMs: sigTs, EntryPrice: (bar.Bid + bar.Ask) / 2m,
                    StopPrice: (bar.Bid + bar.Ask) / 2m * (1m - adm.Direction * 0.004m), AdverseSlippagePrice: bar.AdverseSlippagePrice,
                    EurPerUnitPerPrice: bar.EurPerUnitPerPrice, GapFractionQ99: bar.GapFractionQ99, CanCrossClose: bar.CanCrossClose,
                    EntryCostEur: 0m, CloseCostEur: 0m, MinimumCommissionEur: 0m, SwapPerDayPerUnitEur: 0m,
                    MarginEur: bar.MarginPerUnitEur * bar.MinVolumeUnits, FloatingNetProfitEur: 0m, Label: label) }
                : Array.Empty<CloudBrokerOpenPositionRaw>();
            var margin = pos.Sum(p => p.MarginEur);
            return new CloudBrokerLedgerSnapshot(Binding, "EUR", at, Equity, Equity, margin, Equity - margin,
                Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), pos);
        }
        CloudActiveManagementIntent? Run(bool? on)
        {
            var cloud = new CleanSlateCloudStatelessAdapter(CloudCfg(on));
            cloud.ReconstructFromBrokerLedger(L(0L, false), initialBalanceOverrideEur: Equity);
            CloudActiveManagementIntent? found = null;
            for (var s = 0; s <= sIdx + 1; s++)
            {
                var ts = stream[s][0].TimestampUtcMs;
                var res = cloud.EvaluateClosedBarTimestamp(ts, stream[s].Select(ToCloud).ToList(), L(ts, s > sIdx)); // APM runs only without override
                if (s > sIdx) { found = res.ActiveManagementIntents?.FirstOrDefault(i => i.PositionId == "P_EXPC1_SHADOW"); _shDiag = $"{res.State}/{res.HaltReason}/{res.ActiveManagementIntents?.Count}"; }
            }
            return found;
        }
        var on = Run(true);
        var off = Run(false);
        check(on is not null && on.ManagementStateReconstructed && on.ReasonCode != CleanSlateCausalActiveManagement.ReasonStateUnreconstructed &&
              off is not null && !off.ManagementStateReconstructed,
            $"EXPC1-SH1: Cloud shadow ON reconstructs the ON-admitted entry {adm.Symbol} h={adm.HorizonHours} [{on?.ReasonCode ?? "<none>"}] (OFF shadow cannot: [{off?.ReasonCode ?? "<none>"}]) {_shDiag}");
    }

    private static void CheckCalendarAndGapReserve(Action<bool, string> check)
    {
        check(ExpC1CausalConstraintCleanup.HourOfWeek(0L) == 72 && ExpC1CausalConstraintCleanup.HourOfWeek(MondayMs) == 0 &&
              ExpC1CausalConstraintCleanup.HourOfWeek(MondayMs + 167 * HourMs) == 167 && ExpC1CausalConstraintCleanup.HourOfWeek(MondayMs + 168 * HourMs) == 0,
            "EXPC1-G0: hour of week from the timestamp only (epoch Thursday = 72, Monday 00:00 = 0)");

        // Bounded causal window: 3 weeks of FX H1 bars with weekend gaps of 0.10% / 0.15% / 0.05% (Bid open vs previous Bid close).
        ExpC1CausalGapWindow Feed(string cls, int weeks, Func<int, decimal> gapOf, long until = long.MaxValue)
        {
            var w = new ExpC1CausalGapWindow(cls, "EURUSD");
            long last = long.MinValue;
            decimal px = 1.1000m;
            var gapsSeen = 0;
            for (var h = 1; h <= weeks * 168; h++)
            {
                var ts = MondayMs + h * HourMs;
                if (ts > until) break;
                if (IsWeekendClose(ts)) continue;
                decimal open = px;
                if (last != long.MinValue && ts - last > HourMs) { open = px * (1m + gapOf(gapsSeen)); gapsSeen++; }
                w.Observe(ts, open, open);
                px = open;
                last = ts;
            }
            return w;
        }
        static decimal G3(int k) => k switch { 0 => 0.0010m, 1 => -0.0015m, _ => 0.0005m };
        var g = Feed("fx", 3, G3);
        var monday = MondayMs + 3 * 168 * HourMs + 2 * HourMs; // fourth Monday 02:00 (window of 256 h fully covered)
        var p = g.Profile(monday);
        var intraday = p.Fraction(monday, 4);
        check(p.HistorySufficient && p.ObservedGaps >= 1 && intraday < 0.020m && intraday >= ContinuousRiskConfig.DefaultMinGapReserveFraction &&
              intraday == Math.Max(p.ObservedQ99, ContinuousRiskConfig.DefaultMinGapReserveFraction),
            $"EXPC1-G1: intraday (no observed close in the holding window) uses the causal observed Q99 {intraday} of the bounded window, not the 2.0% FX floor");
        var friday = MondayMs + 2 * 168 * HourMs + (4 * 24 + 20) * HourMs; // third Friday 20:00, crossing the observed Fri 22:00 close
        var pF = g.Profile(friday);
        check(pF.CrossesObservedClose(friday, 4) && pF.Fraction(friday, 4) == 0.020m && !pF.CrossesObservedClose(friday - 2 * HourMs, 1),
            $"EXPC1-G2: a holding window crossing an observed weekend close keeps the fixed FX class floor 2.0% ({pF.Fraction(friday, 4)})");
        var early = MondayMs + 5 * DayMs; // window not yet covered
        var pE = Feed("fx", 3, G3, early).Profile(early);
        var empty = new ExpC1CausalGapWindow("fx", "EURUSD").Profile(monday);
        var noState = ExpC1CausalConstraintCleanup.ProfileOf(null, "fx", "EURUSD", monday);
        var crypto = Feed("crypto", 3, G3).Profile(monday);
        var unknown = Feed("", 3, G3).Profile(monday);
        check(!pE.HistorySufficient && pE.Fraction(early, 1) == 0.020m && empty.Fraction(monday, 1) == 0.020m && noState.Fraction(monday, 1) == 0.020m &&
              crypto.Fraction(monday, 1) == 0.050m && unknown.Fraction(monday, 1) == CleanSlateCausalGapReserve.UnknownGapFloor,
            "EXPC1-G3: missing/insufficient causal history (window not covered, no gap, no window), crypto and unknown classes keep the fixed class floor");
        check(p.Fraction(monday, 0) == 0.020m && p.Fraction(monday, 168) == 0.020m,
            "EXPC1-G4: invalid horizon or a full-week holding window is floored fail-closed");
        // Zero look-ahead: a profile at an instant ignores gap events that complete after it.
        var g2 = new ExpC1CausalGapWindow("fx", "EURUSD");
        g2.Observe(MondayMs + HourMs, 1.1m, 1.1m);
        g2.Observe(MondayMs + 3 * DayMs, 1.2m, 1.2m);
        var before = g2.Profile(MondayMs + 2 * DayMs);
        var after = g2.Profile(MondayMs + 3 * DayMs);
        check(before.ObservedGaps == 0 && after.ObservedGaps == 1 && before.Fraction(MondayMs + 2 * DayMs, 1) == 0.020m,
            "EXPC1-G5: zero look-ahead (a profile only sees gap events completed at or before its decision instant)");

        // IA-1288-M2: a 1.2% gap observed only BEFORE the bounded window is forgotten (Q99 and close mask), exactly as after a restart.
        static decimal GBig(int k) => k == 0 ? 0.012m : 0.002m;
        var cont = Feed("fx", 10, GBig);
        var at = MondayMs + 10 * 168 * HourMs - 30 * HourMs;
        var restart = new ExpC1CausalGapWindow("fx", "EURUSD");
        {
            // Restart: only the 257 closed bars the cBot warmup guarantees, then the same live bars.
            var all = new List<(long Ts, decimal Px)>();
            long last = long.MinValue; decimal px = 1.1000m; var k = 0;
            for (var h = 1; h <= 10 * 168; h++)
            {
                var ts = MondayMs + h * HourMs;
                if (IsWeekendClose(ts)) continue;
                var open = px;
                if (last != long.MinValue && ts - last > HourMs) { open = px * (1m + GBig(k)); k++; }
                all.Add((ts, open)); px = open; last = ts;
            }
            var idx = all.FindIndex(x => x.Ts > at - (ExpC1CausalGapWindow.WindowHours + 1) * HourMs);
            for (var i = Math.Max(0, idx - 1); i < all.Count; i++) restart.Observe(all[i].Ts, all[i].Px, all[i].Px);
        }
        var pc = cont.Profile(at);
        var pr = restart.Profile(at);
        check(pc == pr && pc.ObservedQ99 == 0.002m && pc.HistorySufficient,
            $"EXPC1-G6: bounded {ExpC1CausalGapWindow.WindowHours} h window: continuous == restart-from-warmup profile (Q99 {pc.ObservedQ99} vs {pr.ObservedQ99}, mask {pc.CloseMask0:x}/{pr.CloseMask0:x}); the 1.2% gap outside the window is forgotten on both");
        CheckWarmupWindowAlignment(check);
    }

    /// <summary>IA-1288-M2: the window never exceeds the guaranteed cBot warmup (MxmCloud.CleanSlate.cs: lastWarmupIdx - 256).</summary>
    private static void CheckWarmupWindowAlignment(Action<bool, string> check)
    {
        string? path = null;
        for (var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var c = System.IO.Path.Combine(dir.FullName, "src", "Mxm.Cloud", "MxmCloud.CleanSlate.cs");
            if (System.IO.File.Exists(c)) { path = c; break; }
        }
        var text = path is null ? string.Empty : System.IO.File.ReadAllText(path);
        var m = System.Text.RegularExpressions.Regex.Match(text, @"var firstWarmupIdx = Math\.Max\(0, lastWarmupIdx - (\d+)\);");
        var bars = m.Success ? int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : -1;
        check(path is not null && bars >= 0 && text.Contains("var lastWarmupIdx = bars.Count - 3;", StringComparison.Ordinal) &&
              ExpC1CausalGapWindow.WindowHours <= bars && ExpC1CausalGapWindow.WindowMs == ExpC1CausalGapWindow.WindowHours * HourMs,
            $"EXPC1-G7: EXP-C1 window {ExpC1CausalGapWindow.WindowHours} h <= guaranteed cBot warmup ({bars} + 1 closed H1 bars before the first live decision)");
    }

    private static ExpC1InstrumentInputs Inputs(string sym, decimal price, decimal cv, ExpC1GapProfile gap) =>
        ExpC1CausalConstraintCleanup.BuildInputs(sym, price - price * 0.00003m, price + price * 0.00003m, cv, MinUnits, MarginPerUnit(price, cv),
            0.00003m, 0.00003m, price * 0.00002m, gap);

    private static ExpC1GapProfile IntradayProfile(decimal observedQ99) =>
        new(observedQ99, 6, 0.020m, true, false, 0UL, 0UL, 0UL);

    private static void CheckRealStopAndUnifiedCaps(Action<bool, string> check)
    {
        var inp = Inputs("EURUSD", 1.10m, 1m / 1.10m, IntradayProfile(0.0012m));
        var real = ExpC1CausalConstraintCleanup.CandidateMinLotWclEur(inp, 0.004d, MondayMs, 4);
        var fictitious = ExpC1CausalConstraintCleanup.CandidateMinLotWclEur(inp, (double)new CausalCompactAlphaConfig().MaxStopFraction, MondayMs, 4);
        var expected = ExecutiveInstrumentEconomics.FromQuote("EURUSD", inp.Bid, inp.Ask, inp.EurPerUnitPerPrice, MinUnits, inp.MarginPerUnitEur,
            0.00003m, 0.00003m, inp.AdverseSlippagePrice, 0.0012m, 0.004m).MinLotWorstCaseLossEur;
        check(real == expected && real < fictitious && new CausalCompactAlphaConfig().MaxStopFraction == 0.025d,
            $"EXPC1-S1: candidate min-lot WCL uses the REAL candidate stop 0.40% ({real} EUR) instead of the fictitious MaxStopFraction 2.5% ({fictitious} EUR)");
        check(!ExpC1CausalConstraintCleanup.IsValidStop(double.NaN) && !ExpC1CausalConstraintCleanup.IsValidStop(0d) &&
              !ExpC1CausalConstraintCleanup.IsValidStop(-0.01d) && !ExpC1CausalConstraintCleanup.IsValidStop(0.5d) &&
              ExpC1CausalConstraintCleanup.CandidateMinLotWclEur(inp, double.PositiveInfinity, MondayMs, 4) == 0m,
            "EXPC1-S2: invalid candidate stop (NaN, <= 0, >= 50% geometry bound) is rejected fail-closed");
        // IA-1288-m1: extreme finite stops are rejected (never an OverflowException from a decimal cast).
        var extremeOk = true;
        try
        {
            foreach (var x in new[] { 1e300, double.MaxValue, -double.MaxValue, 1e29, 7.9e28, -1e300 })
                extremeOk &= !ExpC1CausalConstraintCleanup.IsValidStop(x) && ExpC1CausalConstraintCleanup.CandidateMinLotWclEur(inp, x, MondayMs, 4) == 0m;
        }
        catch (OverflowException) { extremeOk = false; }
        check(extremeOk && ExpC1CausalConstraintCleanup.IsValidStop(0.4999d) && ExpC1CausalConstraintCleanup.IsValidStop(1e-12),
            "EXPC1-S2b: extreme finite stops (1e300, double.MaxValue, -double.MaxValue, 1e29) are rejected fail-closed without OverflowException");
        var cap300 = ExpC1CausalConstraintCleanup.UnifiedPositionWclCapEur(300m, 300m);
        var capDd = ExpC1CausalConstraintCleanup.UnifiedPositionWclCapEur(300m, 400m);
        var capFloor = ExpC1CausalConstraintCleanup.UnifiedPositionWclCapEur(288m, 400m);
        var capThrottle = ExpC1CausalConstraintCleanup.UnifiedPositionWclCapEur(300m, 300m, 0.5m);
        check(cap300 == 84m && capDd == 12m && capFloor == 0m && capThrottle == 42m &&
              ExpC1CausalConstraintCleanup.UnifiedPositionWclCapEur(300m, 300m, 0m) == 0m &&
              ExpC1CausalConstraintCleanup.UnifiedPositionWclCapEur(-1m, 300m) == 0m,
            $"EXPC1-S3 (Val 1C): single per-position WCL cap = the hard room E - 0.72 x peak (0.40 factor cap retired): {cap300} at E=peak=300, {capDd} at DD, 0 at/below the floor, DD throttle kept");
        var tt = ExpC1CausalConstraintCleanup.UnifiedTwoTierCaps(300m, 300m, 1m);
        check(tt.Valid && tt.StopRiskCapEur == cap300 && tt.StressWclCapEur == cap300 && !ExpC1CausalConstraintCleanup.UnifiedTwoTierCaps(288m, 400m, 1m).Valid,
            "EXPC1-S4: Wave2Eval Val 9 tiers collapse onto the single per-position cap (no 4.5% / 15% / 4% stacking); invalid below the floor");

        // IA-1288-m3 (M01): the per-candidate gate prices the REAL candidate stop. E = peak = 150 -> cap 16.80 EUR:
        // 0.40% stop fits, 2.5% (the engine MaxStopFraction) does not.
        const decimal e150 = 150m;
        var econ = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal)
        {
            ["EURUSD"] = ExecutiveInstrumentEconomics.FromQuote("EURUSD", inp.Bid, inp.Ask, inp.EurPerUnitPerPrice, MinUnits, inp.MarginPerUnitEur,
                0.00003m, 0.00003m, inp.AdverseSlippagePrice, 0.0012m, 0.025m),
        };
        var snap = new ExecutiveSnapshot(MondayMs, Array.Empty<CausalRlsH1Bar>(), e150, econ, null,
            new Dictionary<string, ExpC1InstrumentInputs>(StringComparer.Ordinal) { ["EURUSD"] = inp }, e150, 0m);
        CausalRlsSignalCandidate Cand(double stop) => new("EURUSD", "TREND", "H4", 4, 1, 20d, 2d, 15d, 2d, stop, 0.004d, 1d, 50d, 50d, Array.Empty<double>());
        var okReal = ExpC1CausalConstraintCleanup.EvaluateCandidate(snap, Cand(0.004d), out var wclReal, out var rsReal);
        // Val 1C: the single cap is the hard room E - 0.72 x peak (150 -> 42, no 0.40 factor); 2.5% (WCL 26.34) now fits, so the
        // over-cap witness uses a 6% stop (WCL > 42).
        var ok25 = ExpC1CausalConstraintCleanup.EvaluateCandidate(snap, Cand(0.06d), out var wcl25, out var rs25);
        var cap150 = ExpC1CausalConstraintCleanup.UnifiedPositionWclCapEur(e150, e150);
        check(okReal && rsReal is null && wclReal == ExpC1CausalConstraintCleanup.CandidateMinLotWclEur(inp, 0.004d, MondayMs, 4) && wclReal <= cap150 &&
              !ok25 && rs25 == ExpC1CausalConstraintCleanup.RejectCandidateWclOverUnifiedCap && wcl25 > cap150,
            $"EXPC1-S5: EvaluateCandidate uses the candidate's real stop: 0.40% -> WCL {decimal.Round(wclReal, 2)} <= cap {cap150} ADMIT; 6% -> {decimal.Round(wcl25, 2)} [{rs25 ?? "<none>"}]");
        var okBad = ExpC1CausalConstraintCleanup.EvaluateCandidate(snap, Cand(1e300), out _, out var rsBad);
        var okMissing = ExpC1CausalConstraintCleanup.EvaluateCandidate(snap with { ExpC1Inputs = null }, Cand(0.004d), out _, out var rsMissing);
        check(!okBad && rsBad == ExpC1CausalConstraintCleanup.RejectInvalidCandidateStop && !okMissing && rsMissing == ExpC1CausalConstraintCleanup.RejectMissingInputs,
            $"EXPC1-S6: per-candidate gate fails closed with named reasons (stop 1e300 [{rsBad ?? "<none>"}], missing inputs [{rsMissing ?? "<none>"}])");
    }

    private static void CheckFx4PartitionUnlockAt300(Action<bool, string> check)
    {
        var econ = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal);
        var inputs = new Dictionary<string, ExpC1InstrumentInputs>(StringComparer.Ordinal);
        foreach (var u in Fx4)
        {
            var bid = u.P0 - u.P0 * 0.00003m;
            var ask = u.P0 + u.P0 * 0.00003m;
            econ[u.Symbol] = ExecutiveInstrumentEconomics.FromQuote(u.Symbol, bid, ask, u.Cv, MinUnits, MarginPerUnit(u.P0, u.Cv),
                0.00003m, 0.00003m, u.P0 * 0.00002m, 0.020m, 0.025m);
            inputs[u.Symbol] = Inputs(u.Symbol, u.P0, u.Cv, IntradayProfile(0.0015m));
        }
        var off = UniversePartition.Compute(Equity, Fx4.Select(x => x.Symbol), econ, new UniversePartitionConfig());
        var snap = new ExecutiveSnapshot(MondayMs, Array.Empty<CausalRlsH1Bar>(), Equity, econ, null, inputs, Equity, 0m);
        var on = ExpC1CausalConstraintCleanup.ComputePartition(snap, Fx4.Select(x => x.Symbol));
        foreach (var u in Fx4)
        {
            var offReason = off.Exclusions.FirstOrDefault(x => x.Symbol == u.Symbol)?.Reason;
            var cand = new CausalRlsSignalCandidate(u.Symbol, "F", "H1", 4, 1, 10d, 1d, 5d, 1d, 0.004d, 0.01d, 0.1d, 50d, 50d, Array.Empty<double>());
            var ok = ExpC1CausalConstraintCleanup.EvaluateCandidate(snap, cand, out var wcl, out var why);
            var crossing = new ExpC1GapProfile(0.0015m, 6, 0.020m, true, false, ulong.MaxValue, ulong.MaxValue, ulong.MaxValue);
            var snapCross = snap with { ExpC1Inputs = new Dictionary<string, ExpC1InstrumentInputs>(inputs) { [u.Symbol] = Inputs(u.Symbol, u.P0, u.Cv, crossing) } };
            var okCross = ExpC1CausalConstraintCleanup.EvaluateCandidate(snapCross, cand, out var wclCross, out _);
            check(offReason == UniversePartition.RejectWclOverEquityFraction && on.IsExecutable(u.Symbol) && ok && why is null &&
                  wcl <= 33.6m && econ[u.Symbol].MinLotWorstCaseLossEur > 0.045m * Equity && wclCross > wcl,
                $"EXPC1-U1-{u.Symbol}: 300 EUR unlock: OFF {offReason} (min-lot WCL {decimal.Round(econ[u.Symbol].MinLotWorstCaseLossEur, 2)} EUR > 13.50); " +
                $"ON executable, real stop 0.40% + causal Q99 0.15% => WCL {decimal.Round(wcl, 2)} EUR <= single cap 33.60 (crossing a close: {decimal.Round(wclCross, 2)} EUR, admitted={okCross})");
            var wide = cand with { StopDistanceFraction = 0.08d }; // Val 1C: cap = hard room 84 at 300 EUR; 2.5% (41-52 EUR) now fits
            var okWide = ExpC1CausalConstraintCleanup.EvaluateCandidate(snapCross, wide, out var wclWide, out var whyWide);
            check(!okWide && whyWide == ExpC1CausalConstraintCleanup.RejectCandidateWclOverUnifiedCap && wclWide > 84m,
                $"EXPC1-U2-{u.Symbol}: the single cap (Val 1C: hard room E - 0.72P = 84) is still enforced (8% stop + 2.0% floor => {decimal.Round(wclWide, 2)} EUR rejected)");
        }
        var missing = ExpC1CausalConstraintCleanup.ComputePartition(snap with { ExpC1Inputs = null }, Fx4.Select(x => x.Symbol));
        check(missing.ExecutableUniverse.Count == 0 && missing.Exclusions.All(x => x.Reason == ExpC1CausalConstraintCleanup.RejectMissingInputs),
            "EXPC1-U3: EXP-C1 without inputs rejects every symbol fail-closed (never falls back to an unchecked admit)");
    }

    private static void CheckMarginCapSingleAndEnforced(Action<bool, string> check)
    {
        // Index-like min lot with 126.50 EUR margin (> 35% = 105 of E=300, <= 50% = 150): blocked by the 35% partition cap on main.
        var e = new ExecutiveInstrumentEconomics("IDX", 126.50m, 10m);
        var econ = new Dictionary<string, ExecutiveInstrumentEconomics> { ["IDX"] = e };
        var inp = new Dictionary<string, ExpC1InstrumentInputs> { ["IDX"] = ExpC1CausalConstraintCleanup.BuildInputs("IDX", 100m, 100.01m, 1m, 1m, 126.50m, 0.1m, 0.1m, 0.01m, IntradayProfile(0.001m)) };
        var off = UniversePartition.Compute(Equity, new[] { "IDX" }, econ, new UniversePartitionConfig());
        var snap = new ExecutiveSnapshot(MondayMs, Array.Empty<CausalRlsH1Bar>(), Equity, econ, null, inp, Equity, 0m);
        var on = ExpC1CausalConstraintCleanup.ComputePartition(snap, new[] { "IDX" });
        check(off.Exclusions.FirstOrDefault()?.Reason == UniversePartition.RejectMarginOverEquityFraction && on.IsExecutable("IDX"),
            "EXPC1-M1: the arbitrary 35% min-lot margin cap no longer blocks a 126.50 EUR margin at 300 EUR (single cap = allocator 50% x E)");
        var used = ExpC1CausalConstraintCleanup.ComputePartition(snap with { ExpC1UsedMarginEur = 30m }, new[] { "IDX" });
        var broker = ExpC1CausalConstraintCleanup.ComputePartition(snap with { ExpC1BrokerFreeMarginEur = 100m }, new[] { "IDX" });
        var big = ExpC1CausalConstraintCleanup.ComputePartition(snap with { Economics = new Dictionary<string, ExecutiveInstrumentEconomics> { ["IDX"] = e with { MinLotMarginEur = 150.01m } } }, new[] { "IDX" });
        check(used.Exclusions.FirstOrDefault()?.Reason == ExpC1CausalConstraintCleanup.RejectMinLotMarginOverUnifiedCap &&
              broker.Exclusions.FirstOrDefault()?.Reason == ExpC1CausalConstraintCleanup.RejectMinLotMarginOverUnifiedCap &&
              big.Exclusions.FirstOrDefault()?.Reason == ExpC1CausalConstraintCleanup.RejectMinLotMarginOverUnifiedCap &&
              ExpC1CausalConstraintCleanup.UnifiedMarginHeadroomEur(300m, 0m) == 150m &&
              ExpC1CausalConstraintCleanup.UnifiedMarginHeadroomEur(300m, 100m, 20m) == 20m &&
              ExpC1CausalConstraintCleanup.UnifiedMarginHeadroomEur(300m, 200m) == 0m,
            "EXPC1-M2: the single margin cap is enforced: committed margin + min lot <= 50% x E AND <= real broker free margin (margin call / stop-out headroom)");
        foreach (var u in Fx4)
            check(MinUnits * MarginPerUnit(u.P0, u.Cv) <= ExpC1CausalConstraintCleanup.UnifiedMarginHeadroomEur(Equity, 0m),
                $"EXPC1-M3-{u.Symbol}: min-lot margin {decimal.Round(MinUnits * MarginPerUnit(u.P0, u.Cv), 2)} EUR fits the single margin cap at 300 EUR");
    }

    private static DynamicUniverseCandidateGateOutcome Gate(DynamicUniverseEligibilityConfig cfg, decimal equity, decimal peak, decimal gap)
    {
        const decimal px = 1.10m;
        var cv = 1m / 1.10m;
        var cand = new CleanSlateCandidate("EURUSD", "F_EURUSD", "TREND", 1, px, px * 0.004m, px * 0.00002m, cv, gap, true,
            0.00003m, 0.00003m, px * cv * 0.004m, 0.00008m, px * cv * 0.004m, MarginPerUnit(px, cv), MinUnits, MinUnits, MinUnits * 1000m, 0.2d, px);
        var spec = CleanSlateDynamicUniverseGate.BuildSymbolSpec(symbol: "EURUSD", factor: "F_EURUSD", bid: px - 0.00003m, ask: px + 0.00003m,
            eurPerUnitPerPrice: cv, minVolumeUnits: MinUnits, volumeStepUnits: MinUnits, maxVolumeUnits: MinUnits * 1000m,
            marginPerUnitEur: MarginPerUnit(px, cv), entryCostPerUnitEur: 0.00003m, closeCostPerUnitEur: 0.00003m,
            minimumCommissionPerSideEur: 0m, pnlConversionFeeRate: 0m, accountPreciseLeverage: null, dynamicLeverageTiers: null,
            swapPerDayPerUnitEur: 0m, rolloverUtcMinute: 0, tripleSwapWeekday: DayOfWeek.Wednesday, chargeSwapAtWeekends: true,
            canCrossClose: true, marketIsOpened: true, validHistoryBars: 500, timestampUtcMs: MondayMs, adverseSlippagePrice: px * 0.00002m,
            gapFractionQ99: gap, quoteAsset: "USD", candidate: cand, horizonHours: 4);
        return CleanSlateDynamicUniverseGate.EvaluateCandidateGate(equity, peak, 0m, equity, MondayMs, spec, cfg);
    }

    private static void CheckEligibilityUnifiedWclCap(Action<bool, string> check)
    {
        var offCfg = CleanSlateDynamicUniverseGate.CreateRuntimeDefaultConfig();
        var onCfg = ExpC1CausalConstraintCleanup.ApplyToEligibility(offCfg);
        var offFloor = Gate(offCfg, Equity, Equity, 0.020m);
        var onFloor = Gate(onCfg, Equity, Equity, 0.020m);
        check(offFloor.Eligible && onFloor.Eligible,
            $"EXPC1-E1 (Val 1C): runtime eligibility at 300 EUR admits EURUSD (stop 0.40% + 2.0% floor) with the flag OFF and ON: the 6% x E per-position cap and the 0.40 x room cap are retired, the hard room E - F binds [{offFloor.RejectionReason ?? "<none>"}]");
        check(onCfg.MaxMarginFractionPerSymbol == NativeContinuousRiskAllocator.MarginCapFraction && onCfg.MaxTotalMarginFraction == NativeContinuousRiskAllocator.MarginCapFraction &&
              onCfg.ExpC1UnifiedPositionWclCap && !offCfg.ExpC1UnifiedPositionWclCap && offCfg.MaxMarginFractionPerSymbol == 0.40m,
            "EXPC1-E2: eligibility margin caps unified on the allocator 50% cap (40% per-symbol duplicate removed only when ON)");
        var atFloor = Gate(onCfg, 216m, 300m, 0.0015m);
        var nearFloor = Gate(onCfg, 220m, 300m, 0.020m);
        check(!atFloor.Eligible && (atFloor.RejectionReason ?? "").EndsWith("REJECT_EQUITY_AT_OR_BELOW_DD_FLOOR", StringComparison.Ordinal) && !nearFloor.Eligible,
            $"EXPC1-E3: DD floor still binds when ON (E at 0.72 x peak rejected [{atFloor.RejectionReason}]; near the floor the cap shrinks with the room [{nearFloor.RejectionReason}])");
        // Val 1C (was IA-1288-m3 M19): the eligibility cap is exactly the hard DD room (84 EUR at E = peak = 300). Gap 3.5% -> min-lot
        // WCL ~ 39-40 EUR (rejected by the retired 0.40 x 84 = 33.60 cap, admitted now); gap 9% -> ~94 EUR > 84 (rejected).
        var mid = Gate(onCfg, Equity, Equity, 0.035m);
        var high = Gate(onCfg, Equity, Equity, 0.09m);
        var midOff = Gate(offCfg, Equity, Equity, 0.035m);
        check(mid.Eligible && midOff.Eligible && !high.Eligible && (high.RejectionReason ?? "").EndsWith("REJECT_UNFEASIBLE_MIN_LOT_RISK", StringComparison.Ordinal),
            $"EXPC1-E4 (Val 1C): eligibility WCL cap is exactly the hard DD room, flag ON or OFF (gap 3.5% admitted, gap 9% rejected [{high.RejectionReason ?? "<none>"}])");
    }

    private static void CheckAllocatorInvariantsUnchanged(Action<bool, string> check)
    {
        check(NativeContinuousRiskAllocator.FloorFraction == 0.70m && NativeContinuousRiskAllocator.SafetyBufferFraction == 0.02m &&
              NativeContinuousRiskAllocator.ReentryReserveLots == 1m && NativeContinuousRiskAllocator.MarginCapFraction == 0.50m &&
              ContinuousRiskConfig.DefaultFxGapReserveFloor == 0.020m && new CausalCompactAlphaConfig().MaxFrictionToVolatilityRatio == 0.20d,
            "EXPC1-I1: allocator constants (0.70 floor, 0.02 buffer, Val 1C re-entry reserve = 1 min lot with the 0.40 factor cap retired, 0.50 margin), its FX flash-gap floor and the signal friction filter are unchanged");
        const decimal px = 1.10m;
        var cv = 1m / 1.10m;
        CleanSlateCandidate Cand(decimal gross, string sym) => new(sym, "F_" + sym, "TREND", 1, px, px * 0.004m, px * 0.00002m, cv, 0.0015m, true,
            0.00003m, 0.00003m, gross, 0.00008m, px * cv * 0.004m, MarginPerUnit(px, cv), MinUnits, MinUnits, MinUnits * 1000m, 0.2d, px);
        var al = new NativeContinuousRiskAllocator(ReconstructedPeakState.FreshAccount(0, 0, "expc1-allocator"));
        var empty = Array.Empty<CleanSlateExposure>();
        var admit = al.Evaluate(Equity, 0m, empty, Cand(px * cv * 0.004m, "EURUSD"));
        var negNet = al.Evaluate(Equity, 0m, empty, Cand(0.00001m, "EURUSD"));
        // Held book already consuming the aggregate Held+Pending room above the floor (E - 0.72 x peak = 84 EUR).
        var book = Enumerable.Range(0, 4).Select(i => new CleanSlateExposure("H" + i, "SYM" + i, "F_SYM" + i, "TREND", CleanSlateExposureKind.Held,
            MinUnits, px, px * (1m - 0.0175m), px * 0.00002m, cv, 0.0015m, true, 0m, 0m, 30m, px)).ToList();
        var full = al.Evaluate(Equity, 120m, book, Cand(px * cv * 0.004m, "EURUSD"));
        check(admit.Admitted && !negNet.Admitted && !full.Admitted,
            $"EXPC1-I2: allocator (untouched) still admits a positive-NET EURUSD min lot [{admit.Reason}], rejects NET <= 0 [{negNet.Reason}] and enforces the aggregate Held+Pending WCL vs the 30% DD floor [{full.Reason}]");
    }

    private static void CheckSurfacesParityAndOffIdentity(Action<bool, string> check)
    {
        var stream = BuildFxStream(8);
        var coreOff = RunCore(false, stream);
        var coreOn = RunCore(true, stream);
        var dOff = NativeExecutiveAuthority.ComputeDecisionDigest(coreOff);
        var dOn = NativeExecutiveAuthority.ComputeDecisionDigest(coreOn);
        foreach (var u in Fx4)
        {
            var offA = Admits(coreOff, u.Symbol);
            var onA = Admits(coreOn, u.Symbol);
            var offWcl = coreOff.SelectMany(s => s.Decisions).Count(d => d.Symbol == u.Symbol && d.Reason.EndsWith(UniversePartition.RejectWclOverEquityFraction, StringComparison.Ordinal));
            check(offA == 0 && offWcl > 0 && onA > 0,
                $"EXPC1-P1-{u.Symbol}: synthetic 8-week FX stream at 300 EUR: OFF admits 0 ({offWcl} REJECT_MIN_LOT_WCL_OVER_EQUITY_FRACTION), ON admits {onA}");
        }
        var (rOff, cOff) = RunSurfacesNoTrade(false, stream);
        var (rDef, cDef) = RunSurfacesNoTrade(null, stream);
        check(rOff == dOff && cOff == dOff && rDef == dOff && cDef == dOff,
            $"EXPC1-P2: flag OFF (explicit false and default) Core/Wave2Eval == Replay == Cloud decision digest ({dOff})");
        var (rOn, cOn) = RunSurfacesNoTrade(true, stream);
        check(rOn == dOn && cOn == dOn && dOn != dOff,
            $"EXPC1-P3: flag ON Core/Wave2Eval == Replay == Cloud decision digest ({dOn}), different from OFF");
        const int restartAt = 600;
        var tailOn = NativeExecutiveAuthority.ComputeDecisionDigest(coreOn.Skip(restartAt));
        var (rRs, cRs) = RunSurfacesNoTrade(true, stream, restartAt);
        check(rRs == tailOn && cRs == tailOn,
            $"EXPC1-P4: AUTO-01 ON: stateless restart (warmup replays the causal gap history) == continuous digest on Replay and Cloud ({tailOn})");

        // IA-1288-M1/M3: one canonical EXP-C1 gap layer on every surface (Core helper, Replay, Cloud).
        var coreLayer = _coreGapLayerDigest;
        var rL = new List<string>();
        var cL = new List<string>();
        RunSurfacesNoTrade(true, stream, 0, int.MaxValue, rL, cL);
        check(rL.Count > 0 && rL.SequenceEqual(cL) && LinesDigest(rL) == coreLayer,
            $"EXPC1-P3b: EXP-C1 gap layer (Bid-only bounded window: Q99, close mask, sufficiency, reserve at 1/4/24 h) identical Core == Replay == Cloud (n={rL.Count}, {coreLayer})");

        // IA-1288-M2: REAL bounded restart: warmup = only the last 257 closed steps (the cBot MarketData.GetBars warmup), not bar 0.
        const int boundedWarmup = 257;
        var rB = new List<string>();
        var cB = new List<string>();
        var (rBd, cBd) = RunSurfacesNoTrade(true, stream, restartAt, boundedWarmup, rB, cB);
        var restartMs = stream[restartAt][0].TimestampUtcMs;
        var rTail = rL.Where(l => long.Parse(l.AsSpan(0, l.IndexOf('|')), System.Globalization.CultureInfo.InvariantCulture) >= restartMs).ToList();
        check(rB.Count > 0 && rB.SequenceEqual(rTail) && cB.SequenceEqual(rTail) && restartAt > boundedWarmup,
            $"EXPC1-P4b: AUTO-01 bounded restart ({boundedWarmup}-step warmup after {restartAt} steps): Replay and Cloud EXP-C1 gap layer == continuous (n={rB.Count})");
        // The EXP-C1 executive gate (EvaluateCandidate) on every tail decision, for a grid of real stops x horizons: continuous
        // windows vs windows rebuilt from the bounded warmup only. (The CausalRls signal ENGINE itself is not bounded-warmup
        // invariant on main either: the OFF digests below differ the same way; that is pre-existing and outside EXP-C1.)
        var contLayer = new ExpC1GapLayer();
        var bndLayer = new ExpC1GapLayer();
        var gateMismatch = 0;
        var gateCount = 0;
        var gateAdmits = 0;
        for (var s = 0; s < stream.Count; s++)
        {
            var row = stream[s];
            var ts = row[0].TimestampUtcMs;
            foreach (var b in row)
            {
                contLayer.Observe(b.Symbol, b.AssetClass, ts, b.Open, b.Bid);
                if (s >= restartAt - boundedWarmup) bndLayer.Observe(b.Symbol, b.AssetClass, ts, b.Open, b.Bid);
            }
            if (s < restartAt) continue;
            string Gate1(ExpC1GapLayer l)
            {
                var inputs = new Dictionary<string, ExpC1InstrumentInputs>(StringComparer.Ordinal);
                foreach (var b in row)
                    inputs[b.Symbol] = ExpC1CausalConstraintCleanup.BuildInputs(b.Symbol, b.Bid, b.Ask, b.EurPerUnitPerPrice, b.MinVolumeUnits,
                        b.MarginPerUnitEur, b.EntryCostPerUnitEur, b.CloseCostPerUnitEur, b.AdverseSlippagePrice, l.Profile(b.Symbol, b.AssetClass, ts));
                var snap = new ExecutiveSnapshot(ts, Array.Empty<CausalRlsH1Bar>(), Equity, new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal), null, inputs, Equity, 0m);
                var sb = new System.Text.StringBuilder();
                foreach (var b in row)
                    foreach (var stop in new[] { 0.002d, 0.004d, 0.01d, 0.02d })
                        foreach (var h in new[] { 1, 4, 12, 24, 48 })
                        {
                            var ok = ExpC1CausalConstraintCleanup.EvaluateCandidate(snap,
                                new CausalRlsSignalCandidate(b.Symbol, "TREND", "H" + h, h, 1, 20d, 2d, 15d, 2d, stop, 0.004d, 1d, 50d, 50d, Array.Empty<double>()),
                                out var wcl, out var why);
                            sb.Append(b.Symbol).Append(':').Append(h).Append(':').Append(stop).Append('=').Append(ok).Append('/').Append(wcl).Append('/').Append(why).Append(';');
                        }
                return sb.ToString();
            }
            var gc = Gate1(contLayer);
            var gb2 = Gate1(bndLayer);
            gateCount++;
            if (gc != gb2) gateMismatch++;
            gateAdmits += gc.Split("=True").Length - 1;
        }
        var tailOff = NativeExecutiveAuthority.ComputeDecisionDigest(coreOff.Skip(restartAt));
        var (rOffBd, cOffBd) = RunSurfacesNoTrade(false, stream, restartAt, boundedWarmup);
        check(gateCount > 0 && gateMismatch == 0 && gateAdmits > 0,
            $"EXPC1-P4c: AUTO-01 bounded restart: EXP-C1 executive gate (EvaluateCandidate, 4 stops x 5 horizons x 4 symbols) identical continuous vs {boundedWarmup}-step warmup on {gateCount} decisions ({gateAdmits} admits, {gateMismatch} mismatches); signal-engine digest after bounded warmup: ON Replay {rBd == tailOn}/Cloud {cBd == tailOn}, OFF (main) Replay {rOffBd == tailOff}/Cloud {cOffBd == tailOff} (pre-existing, outside EXP-C1)");

        // IA-1288-M3: explicit AskOpen at the reopening gaps (Replay carries it, Cloud quotes have none): identical gap layer and decisions.
        var askStream = BuildFxStream(8, askOpenAtGaps: true);
        var rA = new List<string>();
        var cA = new List<string>();
        var (rAd, cAd) = RunSurfacesNoTrade(true, askStream, 0, int.MaxValue, rA, cA);
        check(askStream.SelectMany(r => r).Any(b => b.AskOpen is not null) && rA.Count > 0 && rA.SequenceEqual(cA) && rAd == cAd,
            $"EXPC1-P7: AskOpen != null witness: Replay ON == Cloud ON identical EXP-C1 gap layer (Q99 from Bid only, n={rA.Count}) and executive decision digest ({rAd})");

        // ON with the real allocator: unlocked symbols trade, every OWNER_SPEC invariant holds.
        var replayOn = new CleanSlateCoreSession(ReplayCfg(true));
        foreach (var row in stream) replayOn.StepTimestamp(row[0].TimestampUtcMs, row);
        var res = replayOn.BuildResult();
        var admitted = res.Decisions.Where(d => d.Admitted).ToList();
        var bySym = string.Join(",", Fx4.Select(u => u.Symbol + "=" + admitted.Count(d => d.Symbol == u.Symbol)));
        check(admitted.Count > 0 && res.MaxDrawdownFraction < 0.30m && admitted.All(d => d.EquityEur > d.FloorEur && d.DrawdownFraction < 0.30m),
            $"EXPC1-P5: Replay ON with the real allocator: {admitted.Count} admitted entries ({bySym}), {res.TotalClosedCycles} closed cycles, maxDD {decimal.Round(res.MaxDrawdownFraction, 4)} < 0.30, every admit above the floor");
        var replayOff = new CleanSlateCoreSession(ReplayCfg(false));
        foreach (var row in stream) replayOff.StepTimestamp(row[0].TimestampUtcMs, row);
        var replayDef = new CleanSlateCoreSession(ReplayCfg(null));
        foreach (var row in stream) replayDef.StepTimestamp(row[0].TimestampUtcMs, row);
        var resOff = replayOff.BuildResult();
        check(resOff.DeterministicDigestSha256 == replayDef.BuildResult().DeterministicDigestSha256 && resOff.Decisions.Count(d => d.Admitted) == 0,
            $"EXPC1-P6: Replay OFF (explicit false) == default config deterministic digest ({resOff.DeterministicDigestSha256}); 0 admits at 300 EUR on main semantics");
    }
}
