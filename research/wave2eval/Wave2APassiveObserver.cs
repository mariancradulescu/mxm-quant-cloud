using System.Text.Json;
using Mxm.Core.CleanSlate;

namespace Mxm.Wave2Eval;

/// <summary>
/// Wave 2A (RC-2 proposal A): PASSIVE multi-engine / multi-horizon "Signal Magnitude &amp; IC Ledger" (OPT-IN, default OFF).
/// Config: "expWave2aPassiveMultiEngineObserver": true. Scope DEV_WAVE2EVAL_ONLY. Economic status UNDEMONSTRATED.
/// When absent or false every method returns immediately (no engine instance, no state, no telemetry key), so
/// native_summary.json, decisionDigestSha256, cycles.csv and equity_daily.csv stay byte-identical to main.
/// When enabled it runs PRIVATE instances of the existing Mxm.Core engines on the same closed H1 batch the executive path
/// receives (plus read-only views of MhTsr signals and the causal M5 buffers), records each emitted prediction at its NATIVE
/// horizon in {H1,H4,H8,H24} and, only after the horizon bar has closed, its realized forward mid return. It never touches
/// cash, equity, positions, the allocator, the calibrator, the adapter, the executive engines or any decision
/// (decisionChanging = false). Only class-level aggregates are published (no per-trade rows).
/// </summary>
internal sealed class Wave2APassiveObserverFlags
{
    internal const string ConfigKey = "expWave2aPassiveMultiEngineObserver";
    private readonly Wave2APassiveMultiEngineObserver? _obs;
    internal bool Enabled => _obs is not null;

    private Wave2APassiveObserverFlags(Wave2APassiveMultiEngineObserver? obs) => _obs = obs;

    internal static Wave2APassiveObserverFlags Parse(JsonElement cfg, long tradeFromMs)
    {
        var on = false;
        if (cfg.ValueKind == JsonValueKind.Object && cfg.TryGetProperty(ConfigKey, out var v))
        {
            if (v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new Wave2Failure("INPUT_WAVE2A_OBSERVER_FLAG_INVALID");
            on = v.GetBoolean();
        }
        return new Wave2APassiveObserverFlags(on ? new Wave2APassiveMultiEngineObserver(tradeFromMs) : null);
    }

    internal void OnH1Closed(long closeTime, IReadOnlyList<CausalRlsH1Bar> rlsBatch, IReadOnlyList<MhTsrSignal> mhTsrSignals,
        Dictionary<string, List<CausalOhlcvBar>> m5BufBySymbol, Dictionary<string, SymbolTerms> terms)
    {
        if (_obs is null) return;
        _obs.OnH1Closed(closeTime, rlsBatch, mhTsrSignals, m5BufBySymbol, terms);
    }

    /// <summary>Fails closed if any matured outcome bar closes after the evaluation window end.</summary>
    internal Dictionary<string, object?> Telemetry(long windowEndMs) => _obs!.Telemetry(windowEndMs);

    internal static void SelfTest(Action<bool, string> check) => Wave2APassiveMultiEngineObserver.SelfTest(check);
}

internal sealed class Wave2APassiveMultiEngineObserver
{
    internal const long Hour = 3_600_000L;
    internal static readonly int[] ObservedHorizons = { 1, 4, 8, 24 };
    /// <summary>Same causal sigma window as the executive path (Program.H1VolWindowBars = 24 closed H1 log returns).</summary>
    internal const int SigmaWindowBars = 24;
    /// <summary>Outcome bar = first closed H1 bar of the symbol at or after decision + H; dropped (counted) if it closes later than 72 h after the target.</summary>
    internal const long MaxResolutionLagMs = 72L * Hour;
    internal const long Seg2024Q4StartMs = 1_727_740_800_000L; // 2024-10-01T00:00:00Z
    internal const long Seg2025StartMs = 1_735_689_600_000L;   // 2025-01-01T00:00:00Z
    internal static readonly string[] Segments = { "ALL", "2024Q4", "2025", "OTHER" };
    /// <summary>Broker terms PENDING_BROKER_COLLECTION (OWNER rule 2026-12-29): these symbols are aggregated in their OWN class, never
    /// in a gated class (CryptoCfd / FxMinorOrCross / Unknown), so no gated cell can pass on their observations.</summary>
    internal const string PendingBrokerCollectionClass = "PendingBrokerCollection";
    internal static readonly string[] PendingBrokerCollectionSymbols = { "SOLUSD", "XRPUSD", "ADAUSD", "DOGEUSD" };
    internal static bool IsPendingBrokerCollection(string symbol) => Array.IndexOf(PendingBrokerCollectionSymbols, symbol) >= 0;

    internal const string ECompactAlpha = "COMPACT_ALPHA";
    internal const string EMacroMicroArm1 = "MACROMICRO_ARM1";
    internal const string EMacroMicroArm3 = "MACROMICRO_ARM3";
    internal const string EIntradayArm1 = "INTRADAY_ARM1";
    internal const string EIntradayArm2 = "INTRADAY_ARM2";
    internal const string EOnlineRls = "ONLINE_RLS";
    internal const string EMhTsr = "MHTSR";
    internal const string EPistaBB1 = "PISTAB_B1";
    internal const string EPistaBB2 = "PISTAB_B2";
    internal const string EMultiFamily = "MULTIFAMILY";
    internal static readonly string[] Engines = { ECompactAlpha, EMacroMicroArm1, EMacroMicroArm3, EIntradayArm1, EIntradayArm2, EOnlineRls, EMhTsr, EPistaBB1, EPistaBB2, EMultiFamily };

    /// <summary>Native horizons of each connected engine (from the Mxm.Core configs at c2fdf9ff) and the subset observed in {1,4,8,24}.</summary>
    internal static readonly Dictionary<string, (int[] Native, int[] Observed, string Source)> EngineHorizons = new(StringComparer.Ordinal)
    {
        [ECompactAlpha] = (new[] { 12, 24, 48 }, new[] { 24 }, "private CausalCompactAlphaSignalEngine(default config)"),
        [EMacroMicroArm1] = (new[] { 24, 48 }, new[] { 24 }, "private CausalMacroMicroSignalEngine(Arm1MacroDir)"),
        [EMacroMicroArm3] = (new[] { 24 }, new[] { 24 }, "private CausalMacroMicroSignalEngine(Arm3Combined)"),
        [EIntradayArm1] = (new[] { 2, 4, 8 }, new[] { 4, 8 }, "private CausalIntradayStructureSignalEngine(Arm1IntradayBreakout), H1 cadence, causal M5 snapshot"),
        [EIntradayArm2] = (new[] { 2, 4, 8 }, new[] { 4, 8 }, "private CausalIntradayStructureSignalEngine(Arm2IntradayRegimeSwitch), H1 cadence, causal M5 snapshot"),
        [EOnlineRls] = (new[] { 4, 8, 16, 24, 32 }, new[] { 4, 8, 24 }, "private CausalOnlineRlsSignalEngine(default config)"),
        [EMhTsr] = (new[] { 4, 12, 24 }, new[] { 4, 24 }, "read-only view of the executive MhTsrEngine signals (Mature, Direction != 0, ScoreLowerBound > 0)"),
        [EPistaBB1] = (new[] { 8 }, new[] { 8 }, "private CausalPistaBSignalEngine(Preregistered) family B1"),
        [EPistaBB2] = (new[] { 24 }, new[] { 24 }, "private CausalPistaBSignalEngine(Preregistered) family B2"),
        [EMultiFamily] = (new[] { -1 }, new[] { 1, 4, 8, 24 }, "MultiFamilyCausalSignalEngine.EvaluateUniverseCandidates on the causal M5 buffers (SuggestedHorizonHours; MhTsr-H1 family excluded as Program.cs)"),
    };

    internal static readonly (string Engine, string Reason)[] NotConnected =
    {
        ("MACROMICRO_ARM2", "NATIVE_HORIZON_H12_ONLY_NOT_IN_H1_H4_H8_H24"),
        ("INTRADAY_ARM3_FULL_M5_CADENCE", "SUB_HOUR_CADENCE_REQUIRES_HOOK_IN_SUB_HOUR_LOOP_NOT_WIRED"),
        ("INTRADAY_C3_TREND_M30_M15_M15COOLDOWN", "SUB_HOUR_CADENCE_REQUIRES_HOOK_IN_SUB_HOUR_LOOP_NOT_WIRED"),
        ("CAUSAL_FACTOR_DISCOVERY", "OBSERVER_ONLY_EMITS_NO_PREDICTION"),
        ("COMPACT_ALPHA_H12_H48_MACROMICRO_ARM1_H48_MHTSR_H12_RLS_H16_H32", "NATIVE_HORIZONS_OUTSIDE_H1_H4_H8_H24_NOT_RECORDED"),
    };

    private readonly long _tradeFromMs;
    private long _lastClose = long.MinValue;
    private readonly CausalCompactAlphaSignalEngine _ca = new(new CausalCompactAlphaConfig());
    private readonly CausalMacroMicroSignalEngine _mm1 = new(CausalMacroMicroConfig.ForSignalEngineMode(SignalEngineMode.MacroMicroArm1MacroDir, new CausalCompactAlphaConfig()));
    private readonly CausalMacroMicroSignalEngine _mm3 = new(CausalMacroMicroConfig.ForSignalEngineMode(SignalEngineMode.MacroMicroArm3Combined, new CausalCompactAlphaConfig()));
    private readonly CausalIntradayStructureSignalEngine _ia1 = new(CausalIntradayStructureConfig.ForSignalEngineMode(SignalEngineMode.IntradayArm1Breakout, new CausalCompactAlphaConfig()));
    private readonly CausalIntradayStructureSignalEngine _ia2 = new(CausalIntradayStructureConfig.ForSignalEngineMode(SignalEngineMode.IntradayArm2RegimeSwitch, new CausalCompactAlphaConfig()));
    private readonly CausalOnlineRlsSignalEngine _rls = new(new CausalOnlineRlsConfig());
    private readonly CausalPistaBSignalEngine _pb = new(CausalPistaBConfig.Preregistered);

    private sealed class EngineState
    {
        public long Steps, Emitted, Recorded, SkippedHorizon, SkippedNoSigma, SkippedNoBar, SkippedNonFinite, SkippedBeforeTradeFrom, DedupDropped, Errors;
        public bool Disabled;
        public string? FirstError;
    }

    private readonly Dictionary<string, EngineState> _engine = Engines.ToDictionary(e => e, _ => new EngineState(), StringComparer.Ordinal);

    private sealed class SymbolState
    {
        public readonly Queue<double> Returns = new();
        public double LastMid = double.NaN;
        public readonly PriorityQueue<Pending, (long Target, long Seq)> Pending = new();
        public string AssetClass = "Unknown";
    }

    private readonly Dictionary<string, SymbolState> _sym = new(StringComparer.Ordinal);

    internal readonly record struct Pending(string Engine, string AssetClass, int H, string Symbol, long DecisionMs, double EntryMid,
        double X, double SigmaHBps, double CostBps, bool NonOverlap, string Segment);

    internal sealed class Acc
    {
        public long N, Hits;
        public double Sx, Sy, Sxx, Syy, Sxy, SumGross, SumCost, SumNet;

        public void Add(double x, double y, double signedGrossBps, double costBps)
        {
            N++; Sx += x; Sy += y; Sxx += x * x; Syy += y * y; Sxy += x * y;
            SumGross += signedGrossBps; SumCost += costBps; SumNet += signedGrossBps - costBps;
            if (signedGrossBps > 0d) Hits++;
        }

        public double? Ic()
        {
            if (N < 3) return null;
            var mx = Sx / N; var my = Sy / N;
            var cov = Sxy / N - mx * my; var vx = Sxx / N - mx * mx; var vy = Syy / N - my * my;
            if (!(vx > 1e-18d) || !(vy > 1e-18d)) return null;
            var r = cov / Math.Sqrt(vx * vy);
            return double.IsFinite(r) ? Math.Clamp(r, -1d, 1d) : null;
        }

        public double? Slope()
        {
            if (N < 3) return null;
            var mx = Sx / N; var my = Sy / N;
            var vx = Sxx / N - mx * mx;
            if (!(vx > 1e-18d)) return null;
            var b = (Sxy / N - mx * my) / vx;
            return double.IsFinite(b) ? b : null;
        }
    }

    private sealed class SegStats
    {
        public readonly Acc Full = new(), NonOverlap = new();
        public readonly HashSet<long> Blocks = new();
        public readonly List<(double X, double R, double C, long Seq)> Obs = new();
    }

    private sealed class Cell
    {
        public readonly Dictionary<string, SegStats> Seg = Segments.ToDictionary(s => s, _ => new SegStats(), StringComparer.Ordinal);
    }

    private readonly SortedDictionary<(string Engine, string AssetClass, int H), Cell> _cells = new();
    private readonly Dictionary<(string Engine, string Symbol, int H), long> _lastNonOverlapDecision = new();
    private long _seq;
    internal long Steps, Registered, Matured, StaleDropped;
    internal long MaxOutcomeCloseMs = long.MinValue;
    private readonly SortedDictionary<string, string> _symbolsObserved = new(StringComparer.Ordinal);

    internal Wave2APassiveMultiEngineObserver(long tradeFromMs) => _tradeFromMs = tradeFromMs;

    internal static string SegmentOf(long decisionMs) =>
        decisionMs >= Seg2025StartMs ? "2025" : decisionMs >= Seg2024Q4StartMs ? "2024Q4" : "OTHER";

    internal void OnH1Closed(long closeTime, IReadOnlyList<CausalRlsH1Bar> bars, IReadOnlyList<MhTsrSignal> mhTsr,
        Dictionary<string, List<CausalOhlcvBar>> m5Buf, Dictionary<string, SymbolTerms> terms)
    {
        if (closeTime <= _lastClose) throw new Wave2Failure("WAVE2A_OBSERVER_NON_MONOTONIC_CLOCK");
        _lastClose = closeTime;
        Steps++;
        var cur = new Dictionary<string, CausalRlsH1Bar>(StringComparer.Ordinal);
        foreach (var b in bars)
            if (b.CloseTimeUtcMs == closeTime && b.CloseMid > 0m && !cur.ContainsKey(b.Symbol)) cur[b.Symbol] = b;
        // 1. outcomes of EARLIER decisions whose horizon bar closes now (aggregated only; never forwarded anywhere)
        foreach (var kv in cur) ResolveAt(kv.Key, closeTime, (double)kv.Value.CloseMid);
        // 2. causal sigma (closed bars <= closeTime only)
        foreach (var kv in cur)
        {
            var st = State(kv.Key);
            var mid = (double)kv.Value.CloseMid;
            if (double.IsFinite(st.LastMid) && st.LastMid > 0d && mid > 0d)
            {
                var r = Math.Log(mid / st.LastMid);
                if (double.IsFinite(r)) { st.Returns.Enqueue(r); while (st.Returns.Count > SigmaWindowBars) st.Returns.Dequeue(); }
            }
            st.LastMid = mid;
            if (IsPendingBrokerCollection(kv.Key)) st.AssetClass = PendingBrokerCollectionClass;
            else if (terms.TryGetValue(kv.Key, out var t)) st.AssetClass = Program.MapPepperstoneAssetClass(kv.Key, t.AssetClass).ToString();
            _symbolsObserved[kv.Key] = st.AssetClass;
        }
        // 3. private engines on the same closed batch (decision-neutral: own state only)
        Run(ECompactAlpha, closeTime, cur, () => Of(_ca.OnTimestampClosed(closeTime, bars)));
        Run(EMacroMicroArm1, closeTime, cur, () => Of(_mm1.OnTimestampClosed(closeTime, bars)));
        Run(EMacroMicroArm3, closeTime, cur, () => Of(_mm3.OnTimestampClosed(closeTime, bars)));
        if (!(_engine[EIntradayArm1].Disabled && _engine[EIntradayArm2].Disabled))
        {
            var ib = new List<CausalRlsH1Bar>(bars.Count);
            foreach (var b in bars)
                ib.Add(b.IntradayM5Snapshot is null && m5Buf.TryGetValue(b.Symbol, out var mb)
                    ? b with { IntradayM5Snapshot = CausalIntradayStructureSignalEngine.ComputeCausalM5Snapshot(mb, closeTime) }
                    : b);
            Run(EIntradayArm1, closeTime, cur, () => Of(_ia1.OnTimestampClosed(closeTime, ib)));
            Run(EIntradayArm2, closeTime, cur, () => Of(_ia2.OnTimestampClosed(closeTime, ib)));
        }
        Run(EOnlineRls, closeTime, cur, () => Of(_rls.OnTimestampClosed(closeTime, bars)));
        Run(EMhTsr, closeTime, cur, () => mhTsr
            .Where(s => s.Mature && s.Direction != 0 && s.ScoreLowerBound > 0d)
            .Select(s => (s.Symbol, s.Horizon, s.Direction, Math.Abs(s.MuHatBps))).ToList());
        if (!(_engine[EPistaBB1].Disabled && _engine[EPistaBB2].Disabled))
        {
            IReadOnlyList<CausalRlsSignalCandidate> pbSignals = Array.Empty<CausalRlsSignalCandidate>();
            try
            {
                pbSignals = _pb.OnTimestampClosed(closeTime, bars, s => terms.TryGetValue(s, out var t) ? t.AssetClass : string.Empty).Signals;
            }
            catch (Exception ex) { Fail(EPistaBB1, ex); Fail(EPistaBB2, ex); }
            Run(EPistaBB1, closeTime, cur, () => Of(pbSignals.Where(s => s.FamilyId == CausalPistaBSignalEngine.FamilyB1)));
            Run(EPistaBB2, closeTime, cur, () => Of(pbSignals.Where(s => s.FamilyId == CausalPistaBSignalEngine.FamilyB2)));
        }
        Run(EMultiFamily, closeTime, cur, () =>
        {
            var uni = new List<MultiFamilySymbolSeries>(cur.Count);
            foreach (var kv in cur)
            {
                if (!terms.TryGetValue(kv.Key, out var t) || t.Exclusion is not null) continue;
                if (!m5Buf.TryGetValue(kv.Key, out var mb) || mb.Count == 0) continue;
                uni.Add(new MultiFamilySymbolSeries(kv.Key, t.AssetClass, CausalTimeframe.M5, mb, Math.Max(0d, kv.Value.RoundTripCostBps), kv.Value.Financing));
            }
            if (uni.Count == 0) return new List<(string, int, int, double)>();
            var res = MultiFamilyCausalSignalEngine.EvaluateUniverseCandidates(uni, closeTime);
            return res.Candidates
                .Where(mc => mc.Direction != 0 && mc.ExpectedNetEdgeBps > 0d && mc.SuggestedStopDistanceFraction > 0d &&
                             !(mc.FamilyId == MultiFamilyCausalSignalEngine.FamilyMhTsr && mc.Timeframe == CausalTimeframe.H1))
                .Select(mc => (mc.Symbol, Math.Max(1, mc.SuggestedHorizonHours), mc.Direction, Math.Abs(mc.ExpectedGrossEdgeBps))).ToList();
        });
    }

    private static List<(string Symbol, int H, int Direction, double PredBps)> Of(IEnumerable<CausalRlsSignalCandidate> s) =>
        s.Select(c => (c.Symbol, c.HorizonHours, c.Direction, Math.Abs(c.PredictedGrossEdgeBps))).ToList();

    private SymbolState State(string symbol)
    {
        if (!_sym.TryGetValue(symbol, out var st)) _sym[symbol] = st = new SymbolState();
        return st;
    }

    private void Fail(string engine, Exception ex)
    {
        var e = _engine[engine];
        e.Errors++;
        e.Disabled = true;
        e.FirstError ??= ex.GetType().Name;
    }

    private void Run(string engine, long closeTime, Dictionary<string, CausalRlsH1Bar> cur, Func<List<(string Symbol, int H, int Direction, double PredBps)>> produce)
    {
        var e = _engine[engine];
        if (e.Disabled) return;
        List<(string Symbol, int H, int Direction, double PredBps)> cands;
        try { cands = produce(); }
        catch (Exception ex) { Fail(engine, ex); return; }
        e.Steps++;
        e.Emitted += cands.Count;
        var best = new SortedDictionary<(string Symbol, int H), (int Direction, double PredBps)>();
        foreach (var c in cands)
        {
            if (c.Direction == 0) continue;
            if (Array.IndexOf(EngineHorizons[engine].Observed, c.H) < 0) { e.SkippedHorizon++; continue; }
            if (!double.IsFinite(c.PredBps)) { e.SkippedNonFinite++; continue; }
            var k = (c.Symbol, c.H);
            if (best.TryGetValue(k, out var ex2))
            {
                e.DedupDropped++;
                if (c.PredBps <= ex2.PredBps) continue; // one prediction per (engine, symbol, H, decision): largest |pred|, first wins ties
            }
            best[k] = (c.Direction, c.PredBps);
        }
        if (closeTime < _tradeFromMs) { e.SkippedBeforeTradeFrom += best.Count; return; }
        foreach (var kv in best)
        {
            if (!cur.TryGetValue(kv.Key.Symbol, out var bar)) { e.SkippedNoBar++; continue; }
            var st = State(kv.Key.Symbol);
            var sigma1h = Sigma(st.Returns);
            if (!(sigma1h > 0d)) { e.SkippedNoSigma++; continue; }
            var h = kv.Key.H;
            var sigmaHBps = sigma1h * Math.Sqrt(h) * 10_000d;
            var dir = Math.Sign(kv.Value.Direction);
            var swapRate = bar.Financing is { } f ? (dir > 0 ? f.SwapLongBpsPerDay : f.SwapShortBpsPerDay) : 0d;
            var swapDebit = double.IsFinite(swapRate) ? Math.Max(0d, -swapRate) * Math.Min(h, 24) / 24d : 0d;
            var cost = Math.Max(0d, double.IsFinite(bar.RoundTripCostBps) ? bar.RoundTripCostBps : 0d) + swapDebit;
            var x = dir * kv.Value.PredBps / sigmaHBps;
            if (!double.IsFinite(x)) { e.SkippedNonFinite++; continue; }
            Record(engine, kv.Key.Symbol, st.AssetClass, h, closeTime, (double)bar.CloseMid, x, sigmaHBps, cost);
            e.Recorded++;
        }
    }

    internal static double Sigma(IReadOnlyCollection<double> returns)
    {
        if (returns.Count < SigmaWindowBars) return double.NaN;
        double s1 = 0d, s2 = 0d;
        foreach (var r in returns) { s1 += r; s2 += r * r; }
        var m = s1 / returns.Count;
        var sd = Math.Sqrt(Math.Max(0d, s2 / returns.Count - m * m));
        return double.IsFinite(sd) && sd > 1e-8d ? sd : double.NaN;
    }

    /// <summary>Registers one prediction at decision time. Non-overlap membership is decided HERE (decision time), never from the outcome.</summary>
    internal void Record(string engine, string symbol, string assetClass, int h, long decisionMs, double entryMid, double x, double sigmaHBps, double costBps)
    {
        var k = (engine, symbol, h);
        var nonOverlap = !_lastNonOverlapDecision.TryGetValue(k, out var last) || decisionMs >= last + h * Hour;
        if (nonOverlap) _lastNonOverlapDecision[k] = decisionMs;
        var p = new Pending(engine, assetClass, h, symbol, decisionMs, entryMid, x, sigmaHBps, costBps, nonOverlap, SegmentOf(decisionMs));
        State(symbol).Pending.Enqueue(p, (decisionMs + h * Hour, _seq++));
        Registered++;
    }

    /// <summary>Matures every pending prediction of the symbol whose target (decision + H) is at or before this CLOSED bar.</summary>
    internal void ResolveAt(string symbol, long closeTime, double mid)
    {
        if (!_sym.TryGetValue(symbol, out var st)) return;
        while (st.Pending.TryPeek(out var p, out var pri) && pri.Target <= closeTime)
        {
            st.Pending.Dequeue();
            if (closeTime <= p.DecisionMs) continue; // cannot happen (target > decision); defensive
            if (closeTime - pri.Target > MaxResolutionLagMs || !(mid > 0d) || !(p.EntryMid > 0d)) { StaleDropped++; continue; }
            var rBps = Math.Log(mid / p.EntryMid) * 10_000d;
            if (!double.IsFinite(rBps)) { StaleDropped++; continue; }
            var y = rBps / p.SigmaHBps;
            var signedGross = Math.Sign(p.X) * rBps;
            var key = (p.Engine, p.AssetClass, p.H);
            if (!_cells.TryGetValue(key, out var cell)) _cells[key] = cell = new Cell();
            foreach (var segName in new[] { "ALL", p.Segment })
            {
                var seg = cell.Seg[segName];
                seg.Full.Add(p.X, y, signedGross, p.CostBps);
                if (p.NonOverlap)
                {
                    seg.NonOverlap.Add(p.X, y, signedGross, p.CostBps);
                    seg.Blocks.Add(p.DecisionMs / (p.H * Hour));
                    seg.Obs.Add((p.X, rBps, p.CostBps, pri.Seq));
                }
            }
            Matured++;
            if (closeTime > MaxOutcomeCloseMs) MaxOutcomeCloseMs = closeTime;
        }
    }

    internal static Dictionary<string, object?>? Quintiles(List<(double X, double R, double C, long Seq)> obs)
    {
        var n = obs.Count;
        var q = n / 5;
        if (q < 2) return null;
        var s = obs.OrderBy(o => o.X).ThenBy(o => o.Seq).ToList();
        double topNet = 0d, botNet = 0d, topR = 0d, botR = 0d;
        for (var i = 0; i < q; i++)
        {
            var b = s[i]; var t = s[n - 1 - i];
            botNet += -b.R - b.C; botR += b.R;
            topNet += t.R - t.C; topR += t.R;
        }
        return new Dictionary<string, object?>
        {
            ["nPerTail"] = q,
            ["topLongNetBps"] = Fin(topNet / q),
            ["bottomShortNetBps"] = Fin(botNet / q),
            ["topBottomNetBpsPerTrade"] = Fin((topNet + botNet) / (2d * q)),
            ["topBottomGrossSpreadBps"] = Fin((topR - botR) / q),
        };
    }

    private static double? Fin(double v) => double.IsFinite(v) ? v : null;

    private static Dictionary<string, object?> SegTelemetry(SegStats s)
    {
        var a = s.NonOverlap;
        return new Dictionary<string, object?>
        {
            ["nOverlapping"] = s.Full.N,
            ["nEffNonOverlap"] = a.N,
            ["nTimeBlocksNonOverlap"] = s.Blocks.Count,
            ["icOverlapping"] = s.Full.Ic(),
            ["icNonOverlap"] = a.Ic(),
            ["calibrationSlopeNonOverlap"] = a.Slope(),
            ["meanStdPrediction"] = a.N > 0 ? Fin(a.Sx / a.N) : null,
            ["meanStdReturn"] = a.N > 0 ? Fin(a.Sy / a.N) : null,
            ["hitRate"] = a.N > 0 ? (double)a.Hits / a.N : null,
            ["meanSignTradeGrossBps"] = a.N > 0 ? Fin(a.SumGross / a.N) : null,
            ["meanCostBps"] = a.N > 0 ? Fin(a.SumCost / a.N) : null,
            ["meanSignTradeNetBps"] = a.N > 0 ? Fin(a.SumNet / a.N) : null,
            ["quintiles"] = Quintiles(s.Obs),
            ["sumsNonOverlap"] = new Dictionary<string, object?>
            {
                ["n"] = a.N, ["sx"] = Fin(a.Sx), ["sy"] = Fin(a.Sy), ["sxx"] = Fin(a.Sxx), ["syy"] = Fin(a.Syy), ["sxy"] = Fin(a.Sxy),
            },
        };
    }

    /// <summary>Preregistered kill-switches P7.2 (computed, never silent): registered == 0, or ANY exception in ANY connected engine
    /// (the engine stops observing after its first exception, and the whole run is INVALID; the Python reading recomputes and fails closed).</summary>
    internal List<string> InvalidReasons()
    {
        var r = new List<string>();
        if (Registered <= 0) r.Add("REGISTERED_ZERO");
        foreach (var e in Engines)
        {
            var s = _engine[e];
            if (s.Errors > 0 || s.Disabled) r.Add("ENGINE_RUNTIME_ERROR:" + e + ":" + (s.FirstError ?? "?"));
            else if (Registered > 0 && s.Recorded <= 0) r.Add("ENGINE_ZERO_PREDICTIONS:" + e); // m-N6: a connected engine silent for the whole run is never read as IC = 0
        }
        return r;
    }

    internal Dictionary<string, object?> Telemetry(long windowEndMs)
    {
        if (MaxOutcomeCloseMs != long.MinValue && MaxOutcomeCloseMs > windowEndMs) throw new Wave2Failure("WAVE2A_OBSERVER_OUTCOME_AFTER_WINDOW_END");
        long pending = _sym.Values.Sum(s => (long)s.Pending.Count);
        var invalid = InvalidReasons();
        var cells = new List<Dictionary<string, object?>>();
        foreach (var kv in _cells)
        {
            var segs = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var sn in Segments)
                if (kv.Value.Seg[sn].Full.N > 0) segs[sn] = SegTelemetry(kv.Value.Seg[sn]);
            cells.Add(new Dictionary<string, object?>
            {
                ["engine"] = kv.Key.Engine, ["assetClass"] = kv.Key.AssetClass, ["horizonHours"] = kv.Key.H, ["segments"] = segs,
            });
        }
        var engines = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var e in Engines)
        {
            var s = _engine[e];
            var hz = EngineHorizons[e];
            engines[e] = new Dictionary<string, object?>
            {
                ["connected"] = true, ["source"] = hz.Source,
                ["nativeHorizonsHours"] = hz.Native[0] < 0 ? "SUGGESTED_HORIZON_HOURS_PER_CANDIDATE" : hz.Native,
                ["observedHorizonsHours"] = hz.Observed,
                ["steps"] = s.Steps, ["emitted"] = s.Emitted, ["recorded"] = s.Recorded, ["skippedHorizonNotObserved"] = s.SkippedHorizon,
                ["skippedNoCausalSigma"] = s.SkippedNoSigma, ["skippedNoClosedBar"] = s.SkippedNoBar, ["skippedNonFinite"] = s.SkippedNonFinite,
                ["skippedBeforeTradeFrom"] = s.SkippedBeforeTradeFrom, ["dedupDropped"] = s.DedupDropped,
                ["runtimeErrors"] = s.Errors, ["disabledAfterError"] = s.Disabled, ["firstErrorType"] = s.FirstError,
            };
        }
        return new Dictionary<string, object?>
        {
            ["schema"] = "mxm.wave2a.passive-multi-engine-observer.v1",
            ["scope"] = "DEV_WAVE2EVAL_ONLY",
            ["decisionChanging"] = false,
            ["calibratorFeed"] = false,
            ["riskLimitsChanged"] = false,
            ["ledgerImpact"] = "NONE_PASSIVE_OBSERVER_ONLY",
            ["economicVerdict"] = "UNDEMONSTRATED",
            ["population"] = "PREDICTIONS_EMITTED_BY_EACH_ENGINE_AFTER_ITS_OWN_INTERNAL_GATES_PRE_PORTFOLIO_ONE_PER_ENGINE_SYMBOL_HORIZON_DECISION",
            ["predictionStandardization"] = "X = direction * |predictedGrossEdgeBps| / sigmaH_bps; sigmaH = causal sigma_1h(24 closed H1 log returns) * sqrt(H)",
            ["outcome"] = "Y = ln(mid at first closed H1 bar >= decision + H / mid at decision) * 1e4 / sigmaH_bps; matured only after that bar closed",
            ["costConvention"] = "XIX-A round trip at decision: CausalRlsH1Bar.RoundTripCostBps (spread + commission + 2*slippage) + max(0, -directional swap bps/day) * min(H,24)/24 (RC-2 section 5); carry never credited",
            ["nEffConvention"] = "NON_OVERLAP: per (engine, symbol, H) a prediction joins the non-overlap sample iff decision >= last member decision + H (decided at decision time); nTimeBlocks = distinct floor(decision/H) blocks (conservative cross-sectional bound)",
            ["segments"] = new Dictionary<string, object?> { ["2024Q4"] = "decision in [2024-10-01, 2025-01-01) UTC", ["2025"] = "decision >= 2025-01-01 UTC", ["OTHER"] = "decision < 2024-10-01 (synthetic only)" },
            ["observedHorizonsHours"] = ObservedHorizons,
            ["sigmaWindowBars"] = SigmaWindowBars,
            ["maxResolutionLagHours"] = MaxResolutionLagMs / Hour,
            ["tradeFromUtcMs"] = _tradeFromMs,
            ["windowEndUtcMs"] = windowEndMs,
            ["maxOutcomeCloseUtcMs"] = MaxOutcomeCloseMs == long.MinValue ? null : MaxOutcomeCloseMs,
            ["runValid"] = invalid.Count == 0,
            ["invalidReasons"] = invalid,
            ["invalidPolicy"] = "P7.2: registered == 0 OR any exception in any connected engine OR any connected engine with zero recorded predictions => run INVALID (no reading); an engine is never silently dropped",
            ["pendingBrokerCollectionClass"] = PendingBrokerCollectionClass,
            ["pendingBrokerCollectionSymbols"] = PendingBrokerCollectionSymbols,
            ["steps"] = Steps,
            ["registered"] = Registered,
            ["matured"] = Matured,
            ["staleDropped"] = StaleDropped,
            ["pendingAtEnd"] = pending,
            ["engines"] = engines,
            ["notConnected"] = NotConnected.Select(n => new Dictionary<string, object?> { ["engine"] = n.Engine, ["reason"] = n.Reason }).ToList(),
            ["symbolsObserved"] = _symbolsObserved.Select(kv => new Dictionary<string, object?> { ["symbol"] = kv.Key, ["assetClass"] = kv.Value }).ToList(),
            ["cells"] = cells,
        };
    }

    // ---------------------------------------------------------------- selftest (synthetic only)

    private static double Gauss(ref ulong s)
    {
        static double U(ref ulong s) { s = s * 6364136223846793005UL + 1442695040888963407UL; return ((s >> 11) + 0.5d) / 9007199254740992d; }
        return Math.Sqrt(-2d * Math.Log(U(ref s))) * Math.Cos(2d * Math.PI * U(ref s));
    }

    internal static void SelfTest(Action<bool, string> check)
    {
        static bool Throws(Action a, string code) { try { a(); return false; } catch (Wave2Failure f) { return f.Message == code; } }
        using (var d0 = JsonDocument.Parse("{}")) check(!Wave2APassiveObserverFlags.Parse(d0.RootElement, 0L).Enabled, "WAVE2A_DEFAULT_ABSENT_OFF");
        using (var d1 = JsonDocument.Parse("{\"" + Wave2APassiveObserverFlags.ConfigKey + "\":false}")) check(!Wave2APassiveObserverFlags.Parse(d1.RootElement, 0L).Enabled, "WAVE2A_EXPLICIT_FALSE_OFF");
        using (var d2 = JsonDocument.Parse("{\"" + Wave2APassiveObserverFlags.ConfigKey + "\":1}"))
            check(Throws(() => Wave2APassiveObserverFlags.Parse(d2.RootElement, 0L), "INPUT_WAVE2A_OBSERVER_FLAG_INVALID"), "WAVE2A_INVALID_FLAG_FAILS_CLOSED");
        using (var d3 = JsonDocument.Parse("{\"" + Wave2APassiveObserverFlags.ConfigKey + "\":true}")) check(Wave2APassiveObserverFlags.Parse(d3.RootElement, 0L).Enabled, "WAVE2A_EXPLICIT_TRUE_ON");
        using (var d4 = JsonDocument.Parse("{}"))
        {
            var off = Wave2APassiveObserverFlags.Parse(d4.RootElement, 0L);
            off.OnH1Closed(1L, Array.Empty<CausalRlsH1Bar>(), Array.Empty<MhTsrSignal>(), new(), new());
            check(!off.Enabled, "WAVE2A_OFF_HOOK_IS_NOOP");
        }

        // IC / slope on a synthetic signal of KNOWN correlation (rho = 0.30) and on an independent one
        ulong seed = 20261228UL;
        var known = new Acc();
        var indep = new Acc();
        for (var i = 0; i < 40_000; i++)
        {
            var x = Gauss(ref seed); var e = Gauss(ref seed); var z = Gauss(ref seed);
            known.Add(x, 0.30d * x + Math.Sqrt(1d - 0.09d) * e, 0d, 0d);
            indep.Add(x, z, 0d, 0d);
        }
        check(known.Ic() is { } ick && Math.Abs(ick - 0.30d) < 0.015d, "WAVE2A_IC_KNOWN_SIGNAL_RHO_030");
        check(known.Slope() is { } slk && Math.Abs(slk - 0.30d) < 0.015d, "WAVE2A_CALIBRATION_SLOPE_KNOWN_SIGNAL");
        check(indep.Ic() is { } ici && Math.Abs(ici) < 0.015d, "WAVE2A_IC_INDEPENDENT_SIGNAL_NEAR_ZERO");
        var tiny = new Acc(); tiny.Add(1d, 1d, 0d, 0d); tiny.Add(2d, 2d, 0d, 0d);
        check(tiny.Ic() is null, "WAVE2A_IC_NULL_BELOW_3_OBS");

        // No lookahead: an outcome matures only at the first CLOSED bar >= decision + H, with that bar's mid; later bars cannot change it
        var o = new Wave2APassiveMultiEngineObserver(0L);
        const long t0 = Seg2025StartMs + 10L * Hour;
        o.Record(EMhTsr, "SYN", "FxMajor", 4, t0, 100d, 0.5d, 50d, 2d);
        o.ResolveAt("SYN", t0 + 3L * Hour, 999d);
        check(o.Matured == 0 && o.Registered == 1, "WAVE2A_NO_MATURITY_BEFORE_HORIZON");
        o.ResolveAt("SYN", t0 + 4L * Hour, 101d);
        var cell = o._cells[(EMhTsr, "FxMajor", 4)].Seg["2025"];
        var expR = Math.Log(101d / 100d) * 10_000d;
        check(o.Matured == 1 && Math.Abs(cell.Full.Sy - expR / 50d) < 1e-12d && Math.Abs(cell.Full.SumNet - (expR - 2d)) < 1e-12d, "WAVE2A_OUTCOME_AT_HORIZON_BAR_EXACT");
        o.ResolveAt("SYN", t0 + 5L * Hour, 50d);
        check(o.Matured == 1 && Math.Abs(cell.Full.Sy - expR / 50d) < 1e-12d, "WAVE2A_LATER_BARS_DO_NOT_CHANGE_MATURED_OUTCOME");
        check(o._cells[(EMhTsr, "FxMajor", 4)].Seg["2024Q4"].Full.N == 0 && o._cells[(EMhTsr, "FxMajor", 4)].Seg["ALL"].Full.N == 1, "WAVE2A_SEGMENT_ASSIGNMENT_BY_DECISION_TIME");
        var lag = new Wave2APassiveMultiEngineObserver(0L);
        lag.Record(EMhTsr, "SYN", "FxMajor", 24, t0, 100d, 0.5d, 50d, 2d);
        lag.ResolveAt("SYN", t0 + 24L * Hour + MaxResolutionLagMs + Hour, 101d);
        check(lag.Matured == 0 && lag.StaleDropped == 1, "WAVE2A_STALE_OUTCOME_DROPPED_NOT_GUESSED");

        // n_eff with overlapping horizons: hourly H4 predictions on one symbol for 40 h -> 40 overlapping, 10 non-overlapping
        var ov = new Wave2APassiveMultiEngineObserver(0L);
        for (var i = 0; i < 40; i++) ov.Record(EOnlineRls, "SYN", "IndexCfd", 4, t0 + i * Hour, 100d + i, (i % 2 == 0) ? 0.3d : -0.2d, 40d, 1d);
        for (var i = 1; i <= 48; i++) ov.ResolveAt("SYN", t0 + i * Hour, 100d + 0.5d * i);
        var ovs = ov._cells[(EOnlineRls, "IndexCfd", 4)].Seg["ALL"];
        check(ovs.Full.N == 40 && ovs.NonOverlap.N == 10 && ovs.Blocks.Count == 10, "WAVE2A_NEFF_NON_OVERLAP_H4_40_TO_10");
        // M-1 / N9: time blocks are CROSS-SYMBOL. Two symbols of one class with simultaneous H4 decisions over 40 h:
        // pooled non-overlap n = 20 (10 per symbol) but only 10 distinct floor(decision/H) blocks (the gate's n_eff)
        var xs = new Wave2APassiveMultiEngineObserver(0L);
        for (var i = 0; i < 40; i++)
        {
            xs.Record(EOnlineRls, "SYA", "IndexCfd", 4, t0 + i * Hour, 100d + i, (i % 2 == 0) ? 0.3d : -0.2d, 40d, 1d);
            xs.Record(EOnlineRls, "BYB", "IndexCfd", 4, t0 + i * Hour, 200d + i, (i % 3 == 0) ? 0.1d : -0.4d, 40d, 1d);
        }
        for (var i = 1; i <= 48; i++) { xs.ResolveAt("SYA", t0 + i * Hour, 100d + 0.5d * i); xs.ResolveAt("BYB", t0 + i * Hour, 200d - 0.25d * i); }
        var xss = xs._cells[(EOnlineRls, "IndexCfd", 4)].Seg["ALL"];
        check(xss.NonOverlap.N == 20 && xss.Blocks.Count == 10 && xss.Blocks.Count < xss.NonOverlap.N, "WAVE2A_TIME_BLOCKS_CROSS_SYMBOL_2SYM_20_TO_10");
        var ov1 = new Wave2APassiveMultiEngineObserver(0L);
        for (var i = 0; i < 12; i++) ov1.Record(EMultiFamily, "SYN", "IndexCfd", 1, t0 + i * Hour, 100d, 0.3d, 40d, 1d);
        for (var i = 1; i <= 13; i++) ov1.ResolveAt("SYN", t0 + i * Hour, 100d + i);
        check(ov1._cells[(EMultiFamily, "IndexCfd", 1)].Seg["ALL"].NonOverlap.N == 12, "WAVE2A_NEFF_H1_ALL_NON_OVERLAPPING");

        // Quintiles: top-long / bottom-short NET after cost on a monotone synthetic sample
        var qs = new List<(double X, double R, double C, long Seq)>();
        for (var i = 0; i < 50; i++) qs.Add((i - 25d, (i - 25d) * 2d, 1d, i));
        var qq = Quintiles(qs)!;
        check((int)qq["nPerTail"]! == 10 && Math.Abs((double)qq["topBottomGrossSpreadBps"]! - 80d) < 1e-9d &&
              Math.Abs((double)qq["topBottomNetBpsPerTrade"]! - 39d) < 1e-9d, "WAVE2A_QUINTILE_NET_AFTER_COST");

        // Window-end guard (fails closed) and full-hook causality: predictions recorded up to T are identical whatever happens after T
        var w = new Wave2APassiveMultiEngineObserver(0L);
        w.Record(EMhTsr, "SYN", "FxMajor", 1, t0, 100d, 0.5d, 50d, 2d);
        w.ResolveAt("SYN", t0 + Hour, 100.5d);
        check(Throws(() => w.Telemetry(t0), "WAVE2A_OBSERVER_OUTCOME_AFTER_WINDOW_END") && !Throws(() => w.Telemetry(t0 + Hour), "WAVE2A_OBSERVER_OUTCOME_AFTER_WINDOW_END"), "WAVE2A_WINDOW_END_FAILS_CLOSED");

        // Segment boundaries pinned to absolute UTC literals at +/- 1 h (not relative to the constants themselves)
        check(SegmentOf(1_735_689_600_000L - Hour) == "2024Q4" && SegmentOf(1_735_689_600_000L) == "2025" &&
              SegmentOf(1_727_740_800_000L - Hour) == "OTHER" && SegmentOf(1_727_740_800_000L) == "2024Q4" &&
              SegmentOf(1_735_689_600_000L - 24L * Hour) == "2024Q4", "WAVE2A_SEGMENT_BOUNDARIES_PINNED_UTC_1H");

        // PENDING_BROKER_COLLECTION symbols are isolated in their own (never gated) class whatever their broker asset class says
        var pend = new Wave2APassiveMultiEngineObserver(0L);
        var pterms = new Dictionary<string, SymbolTerms>(StringComparer.Ordinal)
        {
            ["SOLUSD"] = new SymbolTerms { Symbol = "SOLUSD", AssetClass = "crypto" }, ["ADAUSD"] = new SymbolTerms { Symbol = "ADAUSD", AssetClass = "fx" },
            ["BTCUSD"] = new SymbolTerms { Symbol = "BTCUSD", AssetClass = "crypto" },
        };
        var pbars = new List<CausalRlsH1Bar>();
        foreach (var ps in new[] { "SOLUSD", "ADAUSD", "DOGEUSD", "BTCUSD" })
            pbars.Add(new CausalRlsH1Bar(ps, t0 - Hour, t0, 1m, 1.01m, 0.99m, 1m, 1.0d, 2.0d));
        pend.OnH1Closed(t0, pbars, Array.Empty<MhTsrSignal>(), new Dictionary<string, List<CausalOhlcvBar>>(), pterms);
        check(pend._symbolsObserved["SOLUSD"] == PendingBrokerCollectionClass && pend._symbolsObserved["ADAUSD"] == PendingBrokerCollectionClass &&
              pend._symbolsObserved["DOGEUSD"] == PendingBrokerCollectionClass && pend._symbolsObserved["BTCUSD"] != PendingBrokerCollectionClass,
              "WAVE2A_PENDING_BROKER_COLLECTION_SYMBOLS_ISOLATED_CLASS");

        // Kill-switches P7.2 computed in code: registered == 0 => INVALID; an engine exception => INVALID (no silent disable)
        var empty = new Wave2APassiveMultiEngineObserver(0L);
        var te = empty.Telemetry(t0);
        check(te["runValid"] is false && te["invalidReasons"] is List<string> le && le.Count == 1 && le[0] == "REGISTERED_ZERO", "WAVE2A_REGISTERED_ZERO_INVALIDATES_RUN");
        var boom = new Wave2APassiveMultiEngineObserver(0L);
        boom.Record(EMhTsr, "SYN", "FxMajor", 1, t0, 100d, 0.5d, 50d, 2d);
        foreach (var en in Engines) boom._engine[en].Recorded = 1;
        check(boom.Telemetry(t0)["runValid"] is true, "WAVE2A_VALID_RUN_HAS_NO_INVALID_REASON");
        boom.Run(EMultiFamily, t0, new Dictionary<string, CausalRlsH1Bar>(StringComparer.Ordinal), () => throw new InvalidOperationException("synthetic"));
        var tb = boom.Telemetry(t0);
        check(tb["runValid"] is false && tb["invalidReasons"] is List<string> lb && lb.Count == 1 && lb[0] == "ENGINE_RUNTIME_ERROR:MULTIFAMILY:InvalidOperationException",
              "WAVE2A_ENGINE_EXCEPTION_INVALIDATES_RUN");
        // I-1 / N8: an exception in ANY connected engine (not only MULTIFAMILY) invalidates the run
        var allEngines = true;
        foreach (var en in Engines)
        {
            var bx = new Wave2APassiveMultiEngineObserver(0L);
            bx.Record(EMhTsr, "SYN", "FxMajor", 1, t0, 100d, 0.5d, 50d, 2d);
            foreach (var e2 in Engines) bx._engine[e2].Recorded = 1;
            bx.Run(en, t0, new Dictionary<string, CausalRlsH1Bar>(StringComparer.Ordinal), () => throw new InvalidOperationException("synthetic"));
            var tx = bx.Telemetry(t0);
            allEngines &= tx["runValid"] is false && tx["invalidReasons"] is List<string> lx && lx.Count == 1 && lx[0] == "ENGINE_RUNTIME_ERROR:" + en + ":InvalidOperationException";
        }
        check(allEngines, "WAVE2A_ANY_ENGINE_EXCEPTION_INVALIDATES_RUN");
        // m-N6: a connected engine with zero recorded predictions (others recorded) => INVALID, never a silent IC = 0
        var silent = new Wave2APassiveMultiEngineObserver(0L);
        silent.Record(EMhTsr, "SYN", "FxMajor", 1, t0, 100d, 0.5d, 50d, 2d);
        // m-N6 + audit 46f1a99f m-4 (AZ2): EACH connected engine silent for the whole run (every engine in turn, not only EPistaBB1) => INVALID
        var silentAll = true;
        foreach (var es in Engines)
        {
            var silentObs = new Wave2APassiveMultiEngineObserver(0L);
            silentObs.Record(EMhTsr, "SYN", "FxMajor", 1, t0, 100d, 0.5d, 50d, 2d);
            foreach (var e2 in Engines) silentObs._engine[e2].Recorded = e2 == es ? 0 : 1;
            var ts = silentObs.Telemetry(t0);
            silentAll &= ts["runValid"] is false && ts["invalidReasons"] is List<string> lsz && lsz.Count == 1 && lsz[0] == "ENGINE_ZERO_PREDICTIONS:" + es;
        }
        check(silentAll, "WAVE2A_ENGINE_ZERO_PREDICTIONS_INVALIDATES_RUN");
        check(Engines.Length == 10 && Engines.Contains(EMhTsr), "WAVE2A_SILENT_ENGINE_CHECK_COVERS_ALL_10_ENGINES");

        var (digA, nA) = HookDigest(perturbAfterStep: 400, perturb: false);
        var (digB, nB) = HookDigest(perturbAfterStep: 400, perturb: true);
        check(nA > 0, "WAVE2A_HOOK_RECORDS_PREDICTIONS_ON_SYNTHETIC_PATH");
        check(nA == nB && digA == digB, "WAVE2A_NO_LOOKAHEAD_PREDICTIONS_INVARIANT_TO_FUTURE_BARS");
    }

    /// <summary>Runs the full hook on a deterministic synthetic 6-symbol path; returns a digest of every prediction registered at decision &lt;= step T.</summary>
    private static (string Digest, long Count) HookDigest(int perturbAfterStep, bool perturb)
    {
        var syms = new[] { ("EURUSD", "fx"), ("GBPUSD", "fx"), ("US500", "index"), ("XAUUSD", "metal"), ("BTCUSD", "crypto"), ("ETHUSD", "crypto") };
        var terms = syms.ToDictionary(s => s.Item1, s => new SymbolTerms { Symbol = s.Item1, AssetClass = s.Item2 }, StringComparer.Ordinal);
        var obs = new Wave2APassiveMultiEngineObserver(0L);
        var recorded = new List<string>();
        var px = syms.ToDictionary(s => s.Item1, _ => 100d, StringComparer.Ordinal);
        ulong seed = 77UL;
        var t = Seg2025StartMs;
        for (var step = 0; step < 520; step++)
        {
            t += Hour;
            var bars = new List<CausalRlsH1Bar>();
            foreach (var (s, _) in syms)
            {
                var drift = 0.0004d * Math.Sin(step / 37d + s.Length);
                var shock = 0.003d * Gauss(ref seed);
                if (perturb && step > perturbAfterStep) shock = 0.02d * Math.Cos(step);
                var o = px[s];
                var c = Math.Max(1e-3d, o * Math.Exp(drift + shock));
                px[s] = c;
                bars.Add(new CausalRlsH1Bar(s, t - Hour, t, (decimal)o, (decimal)Math.Max(o, c) * 1.001m, (decimal)Math.Min(o, c) * 0.999m, (decimal)c, 1.0d, 2.0d));
            }
            var before = obs.Registered;
            obs.OnH1Closed(t, bars, Array.Empty<MhTsrSignal>(), new Dictionary<string, List<CausalOhlcvBar>>(), terms);
            if (step <= perturbAfterStep)
                foreach (var st in obs._sym.OrderBy(k => k.Key, StringComparer.Ordinal))
                    foreach (var (p, _) in st.Value.Pending.UnorderedItems.OrderBy(i => i.Priority.Seq))
                        if (p.DecisionMs == t) recorded.Add(p.Engine + "|" + p.Symbol + "|" + p.H.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + p.X.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            _ = before;
        }
        recorded.Sort(StringComparer.Ordinal);
        var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join("\n", recorded))));
        return (digest, recorded.Count);
    }
}
