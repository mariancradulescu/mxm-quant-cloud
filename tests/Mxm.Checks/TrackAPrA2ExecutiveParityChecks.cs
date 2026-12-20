// MXM Track A PR-A2 — A5 single native executive authority (Core == Replay == Cloud) + R1-m4 explicit swap rounding.
// Deterministic synthetic checks only (fixed LCG, no clocks, no storage, no OOS data). Not an economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class TrackAPrA2ExecutiveParityChecks
{
    private const long HourMs = 3_600_000L;
    private const string Binding = "track-a-pr-a2-parity-account";
    private const int Steps = 720;
    private const int RestartAt = 420;

    internal static void Run(Action<bool, string> check)
    {
        CheckUniversePartition(check);
        CheckCrossSurfaceAndRestartParity(check);
        CheckR1m4ExplicitRounding(check);
    }

    /// <summary>Shared test config: canonical engine with relaxed live gates so the synthetic stream emits decisions.</summary>
    internal static CausalCompactAlphaConfig ParitySignalConfig() => new()
    {
        MinAbsCompositeScore = 0.05d,
        LcbZ = 0d,
        MinEffectiveObsForLive = 5d,
    };

    private static readonly (string Symbol, decimal P0, decimal MinU, decimal MarginPerUnit, decimal Drift)[] Universe =
    {
        ("EURUSD", 1.1000m, 100m, 0.0367m, 0.00025m),
        ("US500", 5000m, 0.1m, 25m, -0.00020m),
        ("XAUUSD", 2000m, 1m, 100m, 0.00030m),
    };

    /// <summary>Deterministic H1 stream (LCG noise + regime-switching drift). Returns bars grouped per timestamp.</summary>
    internal static List<List<CleanSlateReplayBar>> BuildStream()
    {
        ulong state = 0x9E3779B97F4A7C15UL;
        double Next() { state = state * 6364136223846793005UL + 1442695040888963407UL; return ((state >> 11) / (double)(1UL << 53)) - 0.5d; }
        var px = Universe.Select(u => u.P0).ToArray();
        var steps = new List<List<CleanSlateReplayBar>>(Steps);
        for (var s = 0; s < Steps; s++)
        {
            var ts = (long)(s + 1) * HourMs;
            var regime = (s / 120) % 2 == 0 ? 1m : -1m;
            var row = new List<CleanSlateReplayBar>(Universe.Length);
            for (var k = 0; k < Universe.Length; k++)
            {
                var u = Universe[k];
                var open = px[k];
                var ret = regime * u.Drift + (decimal)(Next() * 0.004d);
                var close = decimal.Round(open * (1m + ret), 6);
                px[k] = close;
                var spread = decimal.Round(close * 0.0001m, 6);
                var hi = Math.Max(open, close) * 1.0008m;
                var lo = Math.Min(open, close) * 0.9992m;
                row.Add(new CleanSlateReplayBar(
                    TimestampUtcMs: ts, Symbol: u.Symbol, AssetClass: "FX", Factor: "F_" + u.Symbol, Family: "TREND",
                    Bid: close - spread / 2m, Ask: close + spread / 2m, High: decimal.Round(hi, 6), Low: decimal.Round(lo, 6),
                    EurPerUnitPerPrice: 1.0m, MinVolumeUnits: u.MinU, VolumeStepUnits: u.MinU, MaxVolumeUnits: u.MinU * 1000m,
                    MarginPerUnitEur: u.MarginPerUnit, EntryCostPerUnitEur: 0.0001m, CloseCostPerUnitEur: 0.0001m,
                    AdverseSlippagePrice: 0.0001m, GapFractionQ99: 0.002m, CanCrossClose: false, CostBps: 2.0,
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
        SwapPerDayPerUnitEur: b.SwapPerDayPerUnitEur, Open: b.Open);

    /// <summary>"Wave2Eval / Core" path: the IExecutiveAuthority driven directly with canonical Core inputs.</summary>
    internal static List<ExecutiveDecisionSet> RunCore(IExecutiveAuthority a, List<List<CleanSlateReplayBar>> stream, int from, decimal equity)
    {
        var outp = new List<ExecutiveDecisionSet>();
        for (var s = from; s < stream.Count; s++)
        {
            var bars = new List<CausalRlsH1Bar>();
            var econ = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal);
            foreach (var b in stream[s])
            {
                var (bar, e) = CleanSlateCoreSession.BuildExecutiveInputs(b, a.WorstStopFraction);
                if (bar.HasValue) bars.Add(bar.Value);
                econ[b.Symbol] = e;
            }
            outp.Add(a.Decide(new ExecutiveSnapshot(stream[s][0].TimestampUtcMs, bars, equity, econ)));
        }
        return outp;
    }

    private static void CheckCrossSurfaceAndRestartParity(Action<bool, string> check)
    {
        const decimal equity = 300m;
        var stream = BuildStream();
        var sigCfg = ParitySignalConfig();

        // 1) Core / Wave2Eval authority path.
        var core = RunCore(new NativeExecutiveAuthority(sigCfg), stream, 0, equity);
        var coreDigest = NativeExecutiveAuthority.ComputeDecisionDigest(core);
        var totalDecisions = core.Sum(x => x.Decisions.Count);
        var admits = core.Sum(x => x.Decisions.Count(d => d.Action == NativeExecutiveAuthority.ActionAdmit));
        var notExec = core.Sum(x => x.Decisions.Count(d => d.Reason.StartsWith(NativeExecutiveAuthority.ReasonNotExecutable, StringComparison.Ordinal)));
        check(totalDecisions > 0 && admits > 0 && notExec > 0,
            $"TRACKA-A5-0: synthetic stream exercises admits and not-executable rejects (decisions={totalDecisions}, admits={admits}, notExec={notExec})");
        check(core.All(x => x.ExecutableSignals.All(sg => x.Partition.IsExecutable(sg.Symbol))),
            "TRACKA-A5-1: no executable signal outside ExecutableUniverse");

        // 2) Mxm.Replay CleanSlateCoreSession (legacy MhTsr candidate path disabled via null override -> zero trades).
        var replayCfg = new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, equity, "TRACKA_PR_A2_PARITY",
            RequireMatureSignal: false, ExecutiveSignalConfig: sigCfg);
        var replay = new CleanSlateCoreSession(replayCfg, candidateOverride: (_, _) => null);
        foreach (var row in stream) replay.StepTimestamp(row[0].TimestampUtcMs, row);
        check(replay.ExecutiveDecisions.Count == stream.Count, "TRACKA-A5-2: Replay records one executive decision set per timestamp");

        // 3) Mxm.Cloud stateless adapter (dry-run, zero orders).
        var cloudCfg = CleanSlateCloudConfig.CreateLiveOperational("TRACKA_PR_A2_PARITY", requireMatureSignal: false) with { ExecutiveSignalConfig = sigCfg };
        CloudBrokerLedgerSnapshot Ledger(long at) => new(Binding, "EUR", at, equity, equity, 0m, equity,
            Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>());
        var cloud = new CleanSlateCloudStatelessAdapter(cloudCfg);
        var start = cloud.ReconstructFromBrokerLedger(Ledger(0L), initialBalanceOverrideEur: equity);
        check(start.State == CloudStatelessOperationalState.Operational, "TRACKA-A5-3: Cloud adapter operational");
        foreach (var row in stream)
        {
            var ts = row[0].TimestampUtcMs;
            cloud.EvaluateClosedBarTimestamp(ts, row.Select(ToCloud).ToList(), Ledger(ts), candidateOverride: (_, _) => null);
        }
        check(replay.ExecutiveDecisionDigest == coreDigest && cloud.ExecutiveDecisionDigest == coreDigest,
            $"TRACKA-A5-4: SHA-256 decision digest identical Core/Wave2Eval == Replay == Cloud ({coreDigest})");
        check(replay.ExecutiveDecisions.Select(NativeExecutiveAuthority.CanonicalLine)
                .SequenceEqual(cloud.ExecutiveDecisions.Select(NativeExecutiveAuthority.CanonicalLine)),
            "TRACKA-A5-5: canonical decision streams bit-exact line-by-line Replay == Cloud");

        // 4) AUTO-01 stateless restart at mid-stream (zero LocalStorage): reconstruct purely from closed-bar history.
        var tailDigest = NativeExecutiveAuthority.ComputeDecisionDigest(core.Skip(RestartAt));
        var history = new List<(long, IReadOnlyList<CausalRlsH1Bar>)>();
        for (var s = 0; s < RestartAt; s++)
            history.Add((stream[s][0].TimestampUtcMs, stream[s].Select(b => CleanSlateCoreSession.BuildExecutiveInputs(b, 0.025m).Bar!.Value).ToList()));
        var rebuilt = NativeExecutiveAuthority.ReconstructFromHistory(history, sigCfg);
        var coreRestart = NativeExecutiveAuthority.ComputeDecisionDigest(RunCore(rebuilt, stream, RestartAt, equity));

        var replayRestarted = new CleanSlateCoreSession(replayCfg, candidateOverride: (_, _) => null);
        replayRestarted.WarmupMhTsrFromBarHistory(stream.Take(RestartAt).SelectMany(r => r).ToList());
        foreach (var row in stream.Skip(RestartAt)) replayRestarted.StepTimestamp(row[0].TimestampUtcMs, row);

        var cloudRestarted = new CleanSlateCloudStatelessAdapter(cloudCfg);
        cloudRestarted.ReconstructFromBrokerLedger(Ledger(stream[RestartAt - 1][0].TimestampUtcMs), initialBalanceOverrideEur: equity);
        cloudRestarted.WarmupMhTsrFromBars(stream.Take(RestartAt).SelectMany(r => r).Select(ToCloud).ToList());
        foreach (var row in stream.Skip(RestartAt))
        {
            var ts = row[0].TimestampUtcMs;
            cloudRestarted.EvaluateClosedBarTimestamp(ts, row.Select(ToCloud).ToList(), Ledger(ts), candidateOverride: (_, _) => null);
        }
        check(coreRestart == tailDigest && replayRestarted.ExecutiveDecisionDigest == tailDigest && cloudRestarted.ExecutiveDecisionDigest == tailDigest,
            $"TRACKA-A5-6: AUTO-01 mid-stream stateless restart digest == continuous digest on Core, Replay and Cloud ({tailDigest})");

        // 5) Determinism: a second independent Core run reproduces the digest; time order is enforced fail-closed.
        check(NativeExecutiveAuthority.ComputeDecisionDigest(RunCore(new NativeExecutiveAuthority(sigCfg), stream, 0, equity)) == coreDigest,
            "TRACKA-A5-7: digest reproducible across fresh instances");
        var dup = new NativeExecutiveAuthority(sigCfg);
        dup.WarmupTimestamp(HourMs, Array.Empty<CausalRlsH1Bar>());
        check(Throws(() => dup.WarmupTimestamp(HourMs, Array.Empty<CausalRlsH1Bar>())), "TRACKA-A5-8: non-increasing timestamps rejected");
    }

    private static void CheckUniversePartition(Action<bool, string> check)
    {
        var cfg = new UniversePartitionConfig();
        var econ = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal);
        foreach (var u in Universe)
        {
            var bid = u.P0 - u.P0 * 0.00005m;
            var ask = u.P0 + u.P0 * 0.00005m;
            econ[u.Symbol] = ExecutiveInstrumentEconomics.FromQuote(u.Symbol, bid, ask, 1m, u.MinU, u.MarginPerUnit,
                0.0001m, 0.0001m, 0.0001m, 0.002m, 0.025m);
        }
        var syms = Universe.Select(u => u.Symbol).ToArray();
        string Exec(decimal e) => string.Join(",", UniversePartition.Compute(e, syms, econ, cfg).ExecutableUniverse);
        foreach (var e in new[] { 150m, 300m, 1000m, 10000m })
        {
            var p = UniversePartition.Compute(e, syms, econ, cfg);
            var expected = syms.Where(s => econ[s].MinLotMarginEur <= 0.35m * e && econ[s].MinLotWorstCaseLossEur <= 0.045m * e).ToArray();
            check(p.InformationalUniverse.SequenceEqual(syms.OrderBy(s => s, StringComparer.Ordinal)) &&
                  p.ExecutableUniverse.SequenceEqual(expected.OrderBy(s => s, StringComparer.Ordinal)) &&
                  p.ExecutableUniverse.Count + p.Exclusions.Count == p.InformationalUniverse.Count,
                $"TRACKA-A5-U1: E={e}: Executable = {{Margin<=0.35E, WCL<=0.045E}} subset of Informational ({string.Join(",", p.ExecutableUniverse)})");
        }
        check(Exec(150m) == "EURUSD" && Exec(300m) == "EURUSD" && Exec(1000m) == "EURUSD,US500" && Exec(10000m) == "EURUSD,US500,XAUUSD",
            "TRACKA-A5-U2: executable set grows monotonically with real equity (no hardcoded capital)");
        check(Exec(0m) == "" && Exec(-5m) == "" &&
              UniversePartition.Compute(0m, syms, econ, cfg).Exclusions.All(x => x.Reason == UniversePartition.RejectInvalidEquity),
            "TRACKA-A5-U3: E<=0 fail-closed (empty ExecutableUniverse)");
        var bad = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal)
        {
            ["A"] = new("A", 0m, 1m), ["B"] = new("B", 1m, 0m), ["C"] = new("C", -1m, 1m),
        };
        var pb = UniversePartition.Compute(1_000_000m, new[] { "A", "B", "C", "D" }, bad, cfg);
        check(pb.ExecutableUniverse.Count == 0 && pb.InformationalUniverse.Count == 4 &&
              pb.Exclusions.Single(x => x.Symbol == "A").Reason == UniversePartition.RejectNonPositiveMargin &&
              pb.Exclusions.Single(x => x.Symbol == "B").Reason == UniversePartition.RejectNonPositiveWcl &&
              pb.Exclusions.Single(x => x.Symbol == "D").Reason == UniversePartition.RejectMissingEconomics,
            "TRACKA-A5-U4: Margin<=0 / WCL<=0 / missing economics fail-closed but remain Informational");
        check(ExecutiveInstrumentEconomics.FromQuote("X", 0m, 1m, 1m, 1m, 1m, 0m, 0m, 0m, 0m, 0.025m).MinLotMarginEur == 0m &&
              Throws(() => UniversePartition.Compute(300m, syms, econ, new UniversePartitionConfig { MaxMinLotMarginFractionOfEquity = 0m })) &&
              Throws(() => new NativeExecutiveAuthority(null, new UniversePartitionConfig { MaxMinLotWorstCaseLossFractionOfEquity = 1.5m })),
            "TRACKA-A5-U5: invalid quotes and invalid partition fractions fail-closed");

        // Excluded symbols keep informing the causal state but never leak into executable candidates.
        var stream = BuildStream();
        var a = new NativeExecutiveAuthority(ParitySignalConfig());
        var sets = RunCore(a, stream, 0, 300m);
        var leaked = sets.Any(x => x.ExecutableSignals.Any(sg => !x.Partition.IsExecutable(sg.Symbol)) ||
                                   x.Decisions.Any(d => !x.Partition.IsExecutable(d.Symbol) && d.Action == NativeExecutiveAuthority.ActionAdmit));
        var informedExcluded = sets.Any(x => x.Decisions.Any(d => !x.Partition.IsExecutable(d.Symbol) &&
            x.Partition.InformationalUniverse.Contains(d.Symbol) && d.Action == NativeExecutiveAuthority.ActionReject));
        var xauAlwaysExcluded = sets.All(x => !x.Partition.IsExecutable("XAUUSD") && x.Partition.InformationalUniverse.Contains("XAUUSD"));
        check(!leaked && informedExcluded && xauAlwaysExcluded && a.GetTelemetrySnapshot().SymbolsTracked == 3,
            "TRACKA-A5-U6: excluded symbols stay in InformationalUniverse (tracked + decided) with zero executable leakage");
    }

    private static void CheckR1m4ExplicitRounding(Action<bool, string> check)
    {
        long thuNoon = new DateTimeOffset(2024, 1, 4, 12, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds(); // synthetic Thursday clock
        var terms = new NativeObservedContractTerms(
            Symbol: "SYNTH_CRYPTO_4H", QuoteAsset: "EUR", ObservedAtUtcMs: thuNoon,
            MinimumUnits: 1m, VolumeStepUnits: 1m, MaximumUnits: 100_000m, LotUnits: 1m,
            CommissionType: 1, PreciseRateWire: 0L, MinimumCommissionType: 1, PreciseMinimumWire: 0L,
            MinimumCommissionAsset: "EUR", PnlConversionFeeBps: 0,
            SwapCalculationType: 0, LongSwap: -0.3m, ShortSwap: -0.3m, PipPosition: 2,
            SwapPeriodHours: 4, SwapTimeUtcMinute: 22 * 60, TripleSwapWeekday: 0,
            ChargeSwapAtWeekends: true, SkipSwapPeriods: 0);
        var quote = new NativeObservedRolloverQuote(3000m, new NativeOriginalFxRate(1m, 1m, Array.Empty<string>()));
        var exact = NativeBrokerContractCosts.ObservedDailySwapEur(terms, thuNoon, thuNoon + 24L * HourMs, 1, 1m, false, 0, 2, 2,
            _ => quote, thuNoon, SwapAccrualRounding.ExactFractional);
        var settled = NativeBrokerContractCosts.ObservedDailySwapEur(terms, thuNoon, thuNoon + 24L * HourMs, 1, 1m, false, 0, 2, 2,
            _ => quote, thuNoon, SwapAccrualRounding.PerChargeMoneyDigits);
        check(exact == -0.018m && settled == 0m,
            $"TRACKA-R1m4-1: ExactFractional keeps sub-cent accrual ({exact}) while explicit PerChargeMoneyDigits settles to money digits ({settled})");
        var implicitOverload = typeof(NativeBrokerContractCosts).GetMethods()
            .Where(m => m.Name == nameof(NativeBrokerContractCosts.ObservedDailySwapEur))
            .ToList();
        check(implicitOverload.Count == 1 && !implicitOverload[0].GetParameters().Last().HasDefaultValue &&
              implicitOverload[0].GetParameters().Last().ParameterType == typeof(SwapAccrualRounding),
            "TRACKA-R1m4-2: no implicit PerChargeMoneyDigits overload; SwapAccrualRounding is mandatory for every caller");
    }

    private static bool Throws(Action a)
    {
        try { a(); return false; }
        catch (ArgumentException) { return true; }
        catch (InvalidOperationException) { return true; }
    }
}
