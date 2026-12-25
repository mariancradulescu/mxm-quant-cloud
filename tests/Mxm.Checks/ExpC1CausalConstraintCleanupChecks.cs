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
    internal static List<List<CleanSlateReplayBar>> BuildFxStream(int weeks)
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
                    ObservedMarketPrice: close, Open: open));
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
    private static List<ExecutiveDecisionSet> RunCore(bool expC1, List<List<CleanSlateReplayBar>> stream)
    {
        var a = new NativeExecutiveAuthority(TrackAPrA2ExecutiveParityChecks.ParitySignalConfig(), expC1CausalConstraintCleanup: expC1);
        var gaps = new Dictionary<string, CleanSlateCausalGapState>(StringComparer.Ordinal);
        var outp = new List<ExecutiveDecisionSet>();
        foreach (var row in stream)
        {
            var ts = row[0].TimestampUtcMs;
            var bars = new List<CausalRlsH1Bar>();
            var econ = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal);
            var inputs = new Dictionary<string, ExpC1InstrumentInputs>(StringComparer.Ordinal);
            foreach (var b in row)
            {
                if (!gaps.TryGetValue(b.Symbol, out var g)) { g = new CleanSlateCausalGapState(); gaps[b.Symbol] = g; }
                CleanSlateCausalGapReserve.ObserveClosedBar(g, ts, b.Open, b.Bid, b.Ask, null, b.AskOpen);
            }
            foreach (var b in row)
            {
                var (bar, e) = CleanSlateCoreSession.BuildExecutiveInputs(b, a.WorstStopFraction, true);
                if (bar.HasValue) bars.Add(bar.Value);
                econ[b.Symbol] = e;
                var prof = ExpC1CausalConstraintCleanup.BuildGapProfile(gaps[b.Symbol], CleanSlateCausalGapReserve.NormalizeAssetClass(b.AssetClass, b.Symbol), ts);
                inputs[b.Symbol] = ExpC1CausalConstraintCleanup.BuildInputs(b.Symbol, b.Bid, b.Ask, b.EurPerUnitPerPrice, b.MinVolumeUnits,
                    b.MarginPerUnitEur, b.EntryCostPerUnitEur, b.CloseCostPerUnitEur, b.AdverseSlippagePrice, prof);
            }
            var snap = new ExecutiveSnapshot(ts, bars, Equity, econ);
            if (expC1) snap = snap with { ExpC1Inputs = inputs, ExpC1PeakEquityEur = Equity, ExpC1UsedMarginEur = 0m };
            outp.Add(a.Decide(snap));
        }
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

    private static (string Replay, string Cloud) RunSurfacesNoTrade(bool? expC1, List<List<CleanSlateReplayBar>> stream, int from = 0)
    {
        var replay = new CleanSlateCoreSession(ReplayCfg(expC1), candidateOverride: (_, _) => null);
        if (from > 0) replay.WarmupMhTsrFromBarHistory(stream.Take(from).SelectMany(r => r).ToList());
        foreach (var row in stream.Skip(from)) replay.StepTimestamp(row[0].TimestampUtcMs, row);
        var cloud = new CleanSlateCloudStatelessAdapter(CloudCfg(expC1));
        cloud.ReconstructFromBrokerLedger(Ledger(from > 0 ? stream[from - 1][0].TimestampUtcMs : 0L), initialBalanceOverrideEur: Equity);
        if (from > 0) cloud.WarmupMhTsrFromBars(stream.Take(from).SelectMany(r => r).Select(ToCloud).ToList());
        foreach (var row in stream.Skip(from))
        {
            var ts = row[0].TimestampUtcMs;
            cloud.EvaluateClosedBarTimestamp(ts, row.Select(ToCloud).ToList(), Ledger(ts), candidateOverride: (_, _) => null);
        }
        return (replay.ExecutiveDecisionDigest, cloud.ExecutiveDecisionDigest);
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
    }

    private static void CheckCalendarAndGapReserve(Action<bool, string> check)
    {
        check(ExpC1CausalConstraintCleanup.HourOfWeek(0L) == 72 && ExpC1CausalConstraintCleanup.HourOfWeek(MondayMs) == 0 &&
              ExpC1CausalConstraintCleanup.HourOfWeek(MondayMs + 167 * HourMs) == 167 && ExpC1CausalConstraintCleanup.HourOfWeek(MondayMs + 168 * HourMs) == 0,
            "EXPC1-G0: hour of week from the timestamp only (epoch Thursday = 72, Monday 00:00 = 0)");

        // Causal state: 3 weeks of FX H1 bars with weekend gaps of 0.10% / 0.15% / 0.05%.
        var g = new CleanSlateCausalGapState();
        long last = long.MinValue;
        decimal px = 1.1000m;
        var gapsSeen = 0;
        for (var h = 1; h <= 3 * 168; h++)
        {
            var ts = MondayMs + h * HourMs;
            if (IsWeekendClose(ts)) continue;
            decimal open = px;
            if (last != long.MinValue && ts - last > HourMs) { open = px * (1m + (gapsSeen switch { 0 => 0.0010m, 1 => -0.0015m, _ => 0.0005m })); gapsSeen++; }
            CleanSlateCausalGapReserve.ObserveClosedBar(g, ts, open, open - 0.00003m, open + 0.00003m, null, null);
            px = open;
            last = ts;
        }
        var monday = MondayMs + 3 * 168 * HourMs + 2 * HourMs; // third week Monday 02:00 (after 14 days of history)
        var p = ExpC1CausalConstraintCleanup.BuildGapProfile(g, "fx", monday);
        var intraday = p.Fraction(monday, 4);
        check(p.HistorySufficient && p.ObservedGaps >= 2 && intraday < 0.020m && intraday >= ContinuousRiskConfig.DefaultMinGapReserveFraction &&
              intraday == Math.Max(p.ObservedQ99, ContinuousRiskConfig.DefaultMinGapReserveFraction),
            $"EXPC1-G1: intraday (no observed close in the holding window) uses the causal observed Q99 {intraday}, not the 2.0% FX floor");
        var friday = MondayMs + 2 * 168 * HourMs + (4 * 24 + 20) * HourMs; // Friday 20:00, crossing the observed Fri 22:00 close
        var pF = ExpC1CausalConstraintCleanup.BuildGapProfile(g, "fx", friday);
        check(pF.CrossesObservedClose(friday, 4) && pF.Fraction(friday, 4) == 0.020m && !pF.CrossesObservedClose(friday - 2 * HourMs, 1),
            $"EXPC1-G2: a holding window crossing an observed weekend close keeps the fixed FX class floor 2.0% ({pF.Fraction(friday, 4)})");
        var early = MondayMs + 5 * DayMs; // < 14 days of history
        var pE = ExpC1CausalConstraintCleanup.BuildGapProfile(g, "fx", early);
        var empty = ExpC1CausalConstraintCleanup.BuildGapProfile(new CleanSlateCausalGapState(), "fx", monday);
        var noState = ExpC1CausalConstraintCleanup.BuildGapProfile(null, "fx", monday);
        var crypto = ExpC1CausalConstraintCleanup.BuildGapProfile(g, "crypto", monday);
        var unknown = ExpC1CausalConstraintCleanup.BuildGapProfile(new CleanSlateCausalGapState(), "", monday);
        check(!pE.HistorySufficient && pE.Fraction(early, 1) == 0.020m && empty.Fraction(monday, 1) == 0.020m && noState.Fraction(monday, 1) == 0.020m &&
              crypto.Fraction(monday, 1) == 0.050m && unknown.Fraction(monday, 1) == CleanSlateCausalGapReserve.UnknownGapFloor,
            "EXPC1-G3: missing/insufficient causal history (<14 d, no gap, no calendar), crypto and unknown classes keep the fixed class floor");
        check(p.Fraction(monday, 0) == 0.020m && p.Fraction(monday, 168) == 0.020m,
            "EXPC1-G4: invalid horizon or a full-week holding window is floored fail-closed");
        // Zero look-ahead: the profile at an instant ignores gaps that are observed later.
        var g2 = new CleanSlateCausalGapState();
        CleanSlateCausalGapReserve.ObserveClosedBar(g2, MondayMs + HourMs, 1.1m, 1.1m, 1.1001m, null, null);
        var before = ExpC1CausalConstraintCleanup.BuildGapProfile(g2, "fx", MondayMs + 20 * DayMs);
        CleanSlateCausalGapReserve.ObserveClosedBar(g2, MondayMs + 3 * DayMs, 1.2m, 1.2m, 1.2001m, null, null);
        check(before.ObservedGaps == 0 && before.Fraction(MondayMs + 20 * DayMs, 1) == 0.020m,
            "EXPC1-G5: zero look-ahead (a profile only sees gaps observed before it is built)");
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
        var cap300 = ExpC1CausalConstraintCleanup.UnifiedPositionWclCapEur(300m, 300m);
        var capDd = ExpC1CausalConstraintCleanup.UnifiedPositionWclCapEur(300m, 400m);
        var capFloor = ExpC1CausalConstraintCleanup.UnifiedPositionWclCapEur(288m, 400m);
        var capThrottle = ExpC1CausalConstraintCleanup.UnifiedPositionWclCapEur(300m, 300m, 0.5m);
        check(cap300 == 33.6m && capDd == 4.8m && capFloor == 0m && capThrottle == 16.8m &&
              ExpC1CausalConstraintCleanup.UnifiedPositionWclCapEur(300m, 300m, 0m) == 0m &&
              ExpC1CausalConstraintCleanup.UnifiedPositionWclCapEur(-1m, 300m) == 0m,
            $"EXPC1-S3: single per-position WCL cap = FactorCapFraction x (E - 0.72 x peak): {cap300} at E=peak=300, {capDd} at DD, 0 at/below the floor, DD throttle kept");
        var tt = ExpC1CausalConstraintCleanup.UnifiedTwoTierCaps(300m, 300m, 1m);
        check(tt.Valid && tt.StopRiskCapEur == cap300 && tt.StressWclCapEur == cap300 && !ExpC1CausalConstraintCleanup.UnifiedTwoTierCaps(288m, 400m, 1m).Valid,
            "EXPC1-S4: Wave2Eval Val 9 tiers collapse onto the single per-position cap (no 4.5% / 15% / 4% stacking); invalid below the floor");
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
            var wide = cand with { StopDistanceFraction = 0.025d };
            var okWide = ExpC1CausalConstraintCleanup.EvaluateCandidate(snapCross, wide, out var wclWide, out var whyWide);
            check(!okWide && whyWide == ExpC1CausalConstraintCleanup.RejectCandidateWclOverUnifiedCap && wclWide > 33.6m,
                $"EXPC1-U2-{u.Symbol}: the single cap is still enforced (2.5% stop + 2.0% floor => {decimal.Round(wclWide, 2)} EUR rejected)");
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
        check(off.Exclusions.Single().Reason == UniversePartition.RejectMarginOverEquityFraction && on.IsExecutable("IDX"),
            "EXPC1-M1: the arbitrary 35% min-lot margin cap no longer blocks a 126.50 EUR margin at 300 EUR (single cap = allocator 50% x E)");
        var used = ExpC1CausalConstraintCleanup.ComputePartition(snap with { ExpC1UsedMarginEur = 30m }, new[] { "IDX" });
        var broker = ExpC1CausalConstraintCleanup.ComputePartition(snap with { ExpC1BrokerFreeMarginEur = 100m }, new[] { "IDX" });
        var big = ExpC1CausalConstraintCleanup.ComputePartition(snap with { Economics = new Dictionary<string, ExecutiveInstrumentEconomics> { ["IDX"] = e with { MinLotMarginEur = 150.01m } } }, new[] { "IDX" });
        check(used.Exclusions.Single().Reason == ExpC1CausalConstraintCleanup.RejectMinLotMarginOverUnifiedCap &&
              broker.Exclusions.Single().Reason == ExpC1CausalConstraintCleanup.RejectMinLotMarginOverUnifiedCap &&
              big.Exclusions.Single().Reason == ExpC1CausalConstraintCleanup.RejectMinLotMarginOverUnifiedCap &&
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
        check(!offFloor.Eligible && (offFloor.RejectionReason ?? "").EndsWith("REJECT_UNFEASIBLE_MIN_LOT_RISK", StringComparison.Ordinal) && onFloor.Eligible,
            $"EXPC1-E1: runtime eligibility at 300 EUR: OFF 6% x E per-position cap rejects EURUSD (stop 0.40% + 2.0% floor) [{offFloor.RejectionReason}]; ON single cap (40% of DD room) admits");
        check(onCfg.MaxMarginFractionPerSymbol == NativeContinuousRiskAllocator.MarginCapFraction && onCfg.MaxTotalMarginFraction == NativeContinuousRiskAllocator.MarginCapFraction &&
              onCfg.ExpC1UnifiedPositionWclCap && !offCfg.ExpC1UnifiedPositionWclCap && offCfg.MaxMarginFractionPerSymbol == 0.40m,
            "EXPC1-E2: eligibility margin caps unified on the allocator 50% cap (40% per-symbol duplicate removed only when ON)");
        var atFloor = Gate(onCfg, 216m, 300m, 0.0015m);
        var nearFloor = Gate(onCfg, 220m, 300m, 0.020m);
        check(!atFloor.Eligible && (atFloor.RejectionReason ?? "").EndsWith("REJECT_EQUITY_AT_OR_BELOW_DD_FLOOR", StringComparison.Ordinal) && !nearFloor.Eligible,
            $"EXPC1-E3: DD floor still binds when ON (E at 0.72 x peak rejected [{atFloor.RejectionReason}]; near the floor the cap shrinks with the room [{nearFloor.RejectionReason}])");
    }

    private static void CheckAllocatorInvariantsUnchanged(Action<bool, string> check)
    {
        check(NativeContinuousRiskAllocator.FloorFraction == 0.70m && NativeContinuousRiskAllocator.SafetyBufferFraction == 0.02m &&
              NativeContinuousRiskAllocator.FactorCapFraction == 0.40m && NativeContinuousRiskAllocator.MarginCapFraction == 0.50m &&
              ContinuousRiskConfig.DefaultFxGapReserveFloor == 0.020m && new CausalCompactAlphaConfig().MaxFrictionToVolatilityRatio == 0.20d,
            "EXPC1-I1: allocator constants (0.70 floor, 0.02 buffer, 0.40 factor cap, 0.50 margin), its FX flash-gap floor and the signal friction filter are unchanged");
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
