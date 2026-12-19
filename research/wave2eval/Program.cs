// MXM Wave 2 real-data custody evaluation harness (MC-18 R2).
//
// Compiled against the REAL product sources through a ProjectReference to
// src/Mxm.Core (MhTsrEngine, NativeContinuousRiskAllocator, NativeBrokerContractCosts):
// no copied product code, so there is nothing to drift. Pure offline computation:
// no network, no file other than the declared inputs/outputs, no broker access.
//
// Timeline (strictly causal, pessimistic execution):
//   * an H1 bar with open time T is known only at T + 1h (its close time C);
//   * at each H1 close C the engine consumes every symbol's bar opened at C - 1h
//     in ONE atomic OnTimestampClosed batch (global clock contract);
//   * a signal decided at C is filled at the OPEN of the first M5 bar opening at or
//     after C (BUY at ASK open, SELL at BID open): never at the decision quote (M6);
//   * the horizon exit is decided at the close of the H-th later H1 bar and filled
//     at the open of the next M5 bar (same latency rule);
//   * protective stop: when an M5 bar trades through the stop, the fill is the
//     WORSE of (stop - adverse slippage reserve) and the bar's adverse extreme
//     (long: BID low, short: ASK high); a gap through the stop is labelled
//     STOP_GAP. Never the stop price itself (M1);
//   * FloorGuard closes at the adverse extreme of the triggering M5 bar (M7), but ONLY
//     if that symbol has a fresh M5 bar at the trigger; while the symbol's market is
//     closed the liquidation is deferred to the symbol's next bar and filled at the
//     adverse extreme of that reopening bar, so reopening gaps are realized (N4);
//   * gap reserve q99 per symbol is computed ONLY from close/session gaps already
//     observed (known at the close of the bar after the gap), floored per asset class
//     at >= 0.001; CanCrossClose is derived from observed session closes (B3);
//   * commissions (incl. minimum commission and pnl conversion fee) come from the
//     canonical Mxm.Core.NativeBrokerContractCosts; swaps from
//     NativeBrokerContractCosts.ObservedDailySwapEur (B4);
//   * continuous DD uses the adverse M5 envelope (long BID low, short ASK high).
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mxm.Core;
using Mxm.Core.CleanSlate;

namespace Mxm.Wave2Eval;

internal sealed class Wave2Failure : Exception
{
    public Wave2Failure(string code) : base(code) { }
}

internal sealed class H1Bar
{
    public string Symbol = "";
    public long OpenMs;
    public decimal BidO, BidH, BidL, BidC, AskO, AskH, AskL, AskC;
    public decimal MidC => (BidC + AskC) / 2m;
}

internal sealed class M5Bar
{
    public long OpenMs;
    public decimal BidO, BidH, BidL, BidC, AskO, AskH, AskL, AskC;
}

internal sealed class SymbolTerms
{
    public string Symbol = "";
    public string AssetClass = "unknown";
    public string Factor = "unknown";
    public NativeObservedContractTerms Contract = null!;
    public decimal MarginPerUnitEur;
    public int? PriceDigits;
    public bool? AccountSwapFree;
    public int? AccountType;
    public int? MoneyDigits;
    public string Schema = "";
    public string? Exclusion;
}

internal sealed class GapState
{
    public readonly List<decimal> Sorted = new();
    public readonly HashSet<long> Seen = new();
    public long FirstSeenMs = long.MaxValue;
    public int SessionCloses;
}

internal sealed class Position
{
    public string Id = "";
    public string Symbol = "";
    public int Horizon;
    public int Direction;
    public decimal Units;
    public long EntryMs;
    public decimal EntryExec, EntryMid;
    public decimal StopPrice;
    public decimal StopDistance;
    public decimal SlipReserve;
    public decimal GapQ99;
    public bool CanCross;
    public int BarsHeld;
    public long ExitDueMs;
    public decimal MarginEur;
    public decimal EntryCommissionEur;
    public bool FloorGuardPending; // N4: liquidation deferred while the symbol's market is closed
    public decimal EntrySlippageEur;
    public decimal SwapEur;
    public decimal SigmaEurAtEntry;
    public decimal ScoreLb;
}

internal sealed class ClosedCycle
{
    public string Id = "";
    public string Symbol = "";
    public int Horizon;
    public int Direction;
    public decimal Units;
    public long EntryMs, ExitMs;
    public decimal EntryExec, ExitExec, EntryMid, ExitMid;
    public string ExitReason = "";
    public decimal GrossMidEur, SpreadCostEur, CommissionEur, SwapEur, SlippageEur, NetEur;
    public decimal ScoreLb;
}

internal static class Program
{
    private const long Hour = 3_600_000L;
    private const long M5 = 300_000L;
    private const long Day = 86_400_000L;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static decimal D(string s) => decimal.Parse(s, NumberStyles.Float, Inv);
    private static string F(decimal v) => v.ToString("0.##########", Inv);
    private static string Iso(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", Inv);

    // Engineering floors for the q99 close-gap reserve (fraction of notional), all >= 0.001
    // (ContinuousRiskConfig.DefaultMinGapReserveFraction). Research thresholds, tunable on evidence.
    internal static readonly Dictionary<string, decimal> GapFloor = new(StringComparer.Ordinal)
    {
        ["fx"] = 0.020m, ["metal"] = 0.030m, ["energy"] = 0.030m, ["index_eu_us"] = 0.025m,
        ["index_asia"] = 0.025m, ["equity"] = 0.030m, ["crypto"] = 0.050m,
    };
    internal const decimal UnknownGapFloor = 0.030m;
    internal const long CanCrossHistoryMs = 14 * Day;
    internal const long SessionCloseMinMs = 2 * Hour;

    public const int ExitOk = 0, ExitError = 2, ExitInvalidAdmission = 3, ExitNonCanonicalRefused = 4, ExitInputIncomplete = 5;

    // ---- execution fill rules (pure, unit-tested by --selftest) ----
    internal static bool StopTriggered(int dir, decimal stop, M5Bar bar) => dir > 0 ? bar.BidL <= stop : bar.AskH >= stop;
    /// <summary>M1: worse of (stop -/+ reserve) and the bar's adverse extreme; never the stop itself.</summary>
    internal static decimal StopFill(int dir, decimal stop, decimal reserve, M5Bar bar)
    {
        if (dir > 0)
        {
            var f = Math.Min(stop - reserve, bar.BidL);
            return f > 0m ? f : (bar.BidL > 0m ? bar.BidL : stop / 1000m);
        }
        return Math.Max(stop + reserve, bar.AskH);
    }
    internal static bool StopIsGap(int dir, decimal stop, M5Bar bar) => dir > 0 ? bar.BidO <= stop : bar.AskO >= stop;
    /// <summary>M7: FloorGuard fills at the adverse extreme of the triggering bar (long BID low, short ASK high).</summary>
    internal static decimal FloorGuardFill(int dir, M5Bar bar) => dir > 0 ? bar.BidL : bar.AskH;
    /// <summary>M6: entries and horizon exits fill at the OPEN of the first M5 bar after the decision.</summary>
    internal static decimal NextOpenFill(int dir, M5Bar bar, bool entry) => entry ? (dir > 0 ? bar.AskO : bar.BidO) : (dir > 0 ? bar.BidO : bar.AskO);

    /// <summary>
    /// MAI-22: synthetic end-of-window forced closures (END_OF_WINDOW, FLOOR_GUARD_PENDING_AT_END) are terminal
    /// mark-to-market reconciliations of held exposures, NEVER genuine closed trading cycles eligible for HARD21
    /// (matching OWNER_SPEC.md and NativeCommonBookFitness.cs ReconcileTerminal).
    /// </summary>
    internal static readonly HashSet<string> NonHard21TerminalExitReasons = new(StringComparer.Ordinal)
        { "END_OF_WINDOW", "FLOOR_GUARD_PENDING_AT_END" };
    internal static bool IsHard21EligibleExitReason(string? reason) =>
        !string.IsNullOrEmpty(reason) && !NonHard21TerminalExitReasons.Contains(reason);

    internal const int MinCommissionMaxIterations = 16;
    internal const string RejectMinCommissionNotConverged = "REJECT_MIN_COMMISSION_NOT_CONVERGED";
    internal const string RejectMinCommissionFinalEdge = "REJECT_MIN_COMMISSION_FINAL_EDGE_OR_WCL";

    /// <summary>
    /// MAI-20 R1-M1: fixed-point iteration of the volume at which per-unit commission is quoted. Accepts ONLY when the
    /// final admitted volume u equals the volume its costs were quoted at AND a mandatory final re-evaluation with costs
    /// quoted exactly at u still admits exactly u. Otherwise the candidate is rejected (fail-closed).
    /// </summary>
    internal static (bool Ok, CleanSlateCandidate Cand, CleanSlateDecision Decision, string Why) ConvergeMinimumCommission(
        decimal probeUnits, CleanSlateDecision first, Func<decimal, CleanSlateCandidate> build, Func<CleanSlateCandidate, CleanSlateDecision> evaluate)
    {
        var quotedAt = probeUnits;
        var decision = first;
        var cand = build(quotedAt);
        var converged = false;
        for (var k = 0; k < MinCommissionMaxIterations; k++)
        {
            if (!decision.Admitted || decision.VolumeUnits <= 0m)
                return (false, cand, decision, decision.Reason);
            if (decision.VolumeUnits == quotedAt) { converged = true; break; }
            quotedAt = decision.VolumeUnits;
            cand = build(quotedAt);
            decision = evaluate(cand);
        }
        if (!converged || !decision.Admitted || decision.VolumeUnits <= 0m)
            return (false, cand, decision, RejectMinCommissionNotConverged);
        var u = decision.VolumeUnits;
        var finalCand = build(u);
        if (finalCand.ExpectedGrossPerUnitEur - finalCand.ExpectedCostPerUnitEur <= 0m)
            return (false, finalCand, decision, RejectMinCommissionFinalEdge);
        var verify = evaluate(finalCand);
        if (!verify.Admitted || verify.VolumeUnits != u)
            return (false, finalCand, verify, RejectMinCommissionFinalEdge);
        return (true, finalCand, verify, verify.Reason);
    }

    private static int SelfTest()
    {
        var fails = new List<string>();
        void Check(bool ok, string name) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (!ok) fails.Add(name); }
        M5Bar B(decimal bo, decimal bh, decimal bl, decimal bc, decimal sp) => new M5Bar { OpenMs = 0, BidO = bo, BidH = bh, BidL = bl, BidC = bc, AskO = bo + sp, AskH = bh + sp, AskL = bl + sp, AskC = bc + sp };
        // long, stop 100, reserve 0.02
        var gapDown = B(90m, 95m, 85m, 94m, 0.02m);
        Check(StopTriggered(1, 100m, gapDown) && StopFill(1, 100m, 0.02m, gapDown) == 85m && StopIsGap(1, 100m, gapDown), "M1_LONG_GAP_THROUGH_FILLS_AT_BID_LOW_85_NOT_STOP_100_NOT_OPEN_90");
        var intrabarCrash = B(101m, 101.5m, 60m, 100.5m, 0.02m);
        Check(StopFill(1, 100m, 0.02m, intrabarCrash) == 60m && !StopIsGap(1, 100m, intrabarCrash), "M1_LONG_INTRABAR_CRASH_FILLS_AT_EXTREME_60");
        var touch = B(101m, 101.5m, 99.99m, 100.5m, 0.02m);
        Check(StopFill(1, 100m, 0.02m, touch) == 99.98m, "M1_LONG_SHALLOW_TOUCH_PAYS_FULL_RESERVE_99_98");
        var noTouch = B(101m, 102m, 100.01m, 101m, 0.02m);
        Check(!StopTriggered(1, 100m, noTouch), "M1_LONG_NO_TRIGGER_ABOVE_STOP");
        // short, stop 100, reserve 0.02 (ASK side)
        var gapUp = B(109.98m, 114.98m, 104.98m, 110m, 0.02m); // AskO 110, AskH 115
        Check(StopTriggered(-1, 100m, gapUp) && StopFill(-1, 100m, 0.02m, gapUp) == 115m && StopIsGap(-1, 100m, gapUp), "M1_SHORT_GAP_THROUGH_FILLS_AT_ASK_HIGH_115");
        var touchS = B(98m, 99.99m, 97m, 98m, 0.01m); // AskH 100.00
        Check(StopFill(-1, 100m, 0.02m, touchS) == 100.02m, "M1_SHORT_SHALLOW_TOUCH_PAYS_FULL_RESERVE_100_02");
        // FloorGuard (M7)
        var fgBar = B(100m, 100.5m, 92m, 101m, 0.03m);
        Check(FloorGuardFill(1, fgBar) == 92m && FloorGuardFill(1, fgBar) != fgBar.BidC, "M7_FLOORGUARD_LONG_FILLS_AT_BID_LOW_NOT_CLOSE");
        Check(FloorGuardFill(-1, fgBar) == 100.53m && FloorGuardFill(-1, fgBar) != fgBar.AskC, "M7_FLOORGUARD_SHORT_FILLS_AT_ASK_HIGH_NOT_CLOSE");
        // M6 latency
        var nb = B(1.1000m, 1.1010m, 1.0990m, 1.1005m, 0.0002m);
        Check(NextOpenFill(1, nb, true) == 1.1002m && NextOpenFill(-1, nb, true) == 1.1000m && NextOpenFill(1, nb, false) == 1.1000m, "M6_FILLS_AT_NEXT_M5_OPEN_SIDE_CORRECT");
        // B3 causal gap reserve
        var g = new GapState();
        Check(GapQ99(g, "fx") == 0.020m && GapQ99(g, "nonexistent") == 0.030m, "B3_EMPTY_HISTORY_USES_ASSET_CLASS_FLOOR");
        foreach (var x in new[] { 0.0001m, 0.0002m }) AddGap(g, (long)(x * 1e7m), x, 3 * Hour);
        Check(GapQ99(g, "fx") == 0.020m, "B3_SMALL_GAPS_FLOORED_AT_GE_0_001");
        AddGap(g, 99, 0.05m, 60 * Hour);
        Check(GapQ99(g, "fx") == 0.05m, "B3_LARGE_OBSERVED_GAP_RAISES_Q99");
        AddGap(g, 99, 0.9m, 60 * Hour);
        Check(GapQ99(g, "fx") == 0.05m, "B3_DUPLICATE_GAP_EVENT_IGNORED");
        Check(GapFloor.Values.All(v => v >= ContinuousRiskConfig.DefaultMinGapReserveFraction) && UnknownGapFloor >= ContinuousRiskConfig.DefaultMinGapReserveFraction, "B3_ALL_FLOORS_GE_0_001");
        var crypto = new GapState { FirstSeenMs = 0 };
        Check(CanCross(crypto, 13 * Day, "crypto") && CanCross(crypto, 15 * Day, "crypto"), "RISK2_CRYPTO_ALWAYS_FLASH_GAP_PROTECTED");
        Check(CanCross(crypto, 13 * Day, "other") && !CanCross(crypto, 15 * Day, "other"), "B3_CANCROSS_FALSE_ONLY_AFTER_14D_WITHOUT_SESSION_CLOSE");
        Check(CanCross(g, 400 * Day, "fx"), "B3_CANCROSS_TRUE_WITH_OBSERVED_SESSION_CLOSE");
        // MAI-20 R1-M1 / A2-11: minU=1, probe=10, minComm=1.00 EUR/side, gross=1.50, spread=0.01, sigma=4.066.
        {
            static CleanSlateCandidate A211(decimal quotedAt)
            {
                var cpu = 1.00m / quotedAt; // minimum commission dominates: 1.00 EUR per side / quoted volume
                return new CleanSlateCandidate("SYN", "OTHER", "MH-TSR", 1, 100m, 5m, 0.05m, 1m, 0.01m, true,
                    cpu, cpu, 1.50m, 0.01m + 2m * cpu, 4.066m, 0m, 1m, 1m, 1000m, 0.20d, 100m);
            }
            var al = new NativeContinuousRiskAllocator(ReconstructedPeakState.FreshAccount(0, 0, "selftest-fresh"));
            var emptyBook = Array.Empty<CleanSlateExposure>();
            var first = al.Evaluate(300m, 0m, emptyBook, A211(10m));
            var (ok, fc, fd, why) = ConvergeMinimumCommission(10m, first, A211, c => al.Evaluate(300m, 0m, emptyBook, c));
            var realEdgeAt1 = A211(1m).ExpectedGrossPerUnitEur - A211(1m).ExpectedCostPerUnitEur;
            Check(first.Admitted && first.VolumeUnits == 3m && !ok && realEdgeAt1 == -0.51m,
                $"R1_M1_A2_11_MIN_COMMISSION_U1_NEGATIVE_REAL_EDGE_REJECTED first={first.Reason}/{first.VolumeUnits} final={why}/{fd.VolumeUnits} ok={ok} realEdge(u=1)={realEdgeAt1}");
            // Control: when the fixed point exists with positive edge at the final volume, it is admitted at exactly that volume.
            static CleanSlateCandidate Ctl(decimal quotedAt)
            {
                var cpu = 1.00m / quotedAt;
                return new CleanSlateCandidate("SYN", "OTHER", "MH-TSR", 1, 100m, 5m, 0.05m, 1m, 0.01m, true,
                    cpu, cpu, 6.00m, 0.01m + 2m * cpu, 4.066m, 0m, 1m, 1m, 1000m, 0.20d, 100m);
            }
            var firstC = al.Evaluate(300m, 0m, emptyBook, Ctl(10m));
            var (okC, fcC, fdC, whyC) = ConvergeMinimumCommission(10m, firstC, Ctl, c => al.Evaluate(300m, 0m, emptyBook, c));
            Check(!firstC.Admitted || (okC && fdC.VolumeUnits > 0m && fcC.ExpectedGrossPerUnitEur - fcC.ExpectedCostPerUnitEur > 0m),
                $"R1_M1_CONTROL_FIXED_POINT_ADMITTED first={firstC.Reason}/{firstC.VolumeUnits} final={whyC}/{fdC.VolumeUnits} ok={okC}");
        }
        // MAI-22: END_OF_WINDOW and FLOOR_GUARD_PENDING_AT_END are terminal reconciliations, excluded from HARD21.
        Check(IsHard21EligibleExitReason("HORIZON") && IsHard21EligibleExitReason("STOP") &&
              IsHard21EligibleExitReason("STOP_GAP") && IsHard21EligibleExitReason("FLOOR_GUARD") &&
              !IsHard21EligibleExitReason("END_OF_WINDOW") && !IsHard21EligibleExitReason("FLOOR_GUARD_PENDING_AT_END") &&
              !IsHard21EligibleExitReason(""),
            "MAI22_HARD21_EXCLUDES_SYNTHETIC_TERMINAL_EXITS");
        Console.WriteLine(fails.Count == 0 ? "SELFTEST_ALL_PASS" : "SELFTEST_FAILURES=" + fails.Count.ToString(Inv));
        return fails.Count == 0 ? 0 : 1;
    }

    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--selftest") return SelfTest();
        var opt = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i + 1 < args.Length; i += 2) opt[args[i].TrimStart('-')] = args[i + 1];
        try
        {
            return Run(opt["h1"], opt["m5"], opt["terms"], opt["config"], opt["out"], opt.GetValueOrDefault("gaps"));
        }
        catch (Wave2Failure f)
        {
            Console.Error.WriteLine("MXM_WAVE2_EVAL_FAILED_CLOSED: " + f.Message);
            if (opt.TryGetValue("out", out var o))
            {
                Directory.CreateDirectory(o);
                File.WriteAllText(Path.Combine(o, "native_status.json"),
                    JsonSerializer.Serialize(new Dictionary<string, string> { ["status"] = "FAILED_CLOSED", ["code"] = f.Message }));
            }
            return f.Message.StartsWith("NON_CANONICAL", StringComparison.Ordinal) ? ExitNonCanonicalRefused
                : f.Message.StartsWith("INPUT_", StringComparison.Ordinal) ? ExitInputIncomplete : ExitError;
        }
        catch (Exception ex)
        {
            // Exception messages may echo field values: only the type is reported (m12).
            Console.Error.WriteLine("MXM_WAVE2_EVAL_FAILED: " + ex.GetType().Name);
            return ExitError;
        }
    }

    internal static decimal GapQ99(GapState g, string assetClass)
    {
        var floor = GapFloor.TryGetValue(assetClass, out var f) ? f : UnknownGapFloor;
        if (floor < ContinuousRiskConfig.DefaultMinGapReserveFraction) floor = ContinuousRiskConfig.DefaultMinGapReserveFraction;
        if (g.Sorted.Count == 0) return floor;
        var rank = (int)Math.Ceiling(0.99 * g.Sorted.Count) - 1;
        if (rank < 0) rank = 0;
        return Math.Max(floor, g.Sorted[Math.Min(rank, g.Sorted.Count - 1)]);
    }

    internal static bool CanCross(GapState g, long nowMs, string assetClass = "")
    {
        // MAI-19 RISK-2: 24/7 crypto markets remain exposed to flash/halt/liquidity gaps and never drop gap reserves.
        if (string.Equals(assetClass, "crypto", StringComparison.OrdinalIgnoreCase)) return true;
        if (g.SessionCloses > 0) return true;
        if (g.FirstSeenMs == long.MaxValue) return true;
        return nowMs - g.FirstSeenMs < CanCrossHistoryMs; // 24/7 non-crypto market only after 14 days without any session close
    }

    internal static void AddGap(GapState g, long key, decimal fraction, long closedMs)
    {
        if (!g.Seen.Add(key)) return;
        var idx = g.Sorted.BinarySearch(fraction);
        g.Sorted.Insert(idx < 0 ? ~idx : idx, fraction);
        if (closedMs >= SessionCloseMinMs) g.SessionCloses++;
    }

    private static int Run(string h1Path, string m5Path, string termsPath, string configPath, string outDir, string? gapsPath)
    {
        Directory.CreateDirectory(outDir);
        using var cfgDoc = JsonDocument.Parse(File.ReadAllText(configPath));
        var cfg = cfgDoc.RootElement;
        decimal initialCapital = cfg.GetProperty("initialCapitalEur").GetDecimal();
        bool nonCanonical = cfg.TryGetProperty("nonCanonical", out var nc) && nc.GetBoolean();
        decimal slippageBps = cfg.GetProperty("slippageBpsPerSide").GetDecimal();
        bool requireMature = cfg.GetProperty("requireMature").GetBoolean();
        long tradeFromMs = cfg.GetProperty("tradeFromMs").GetInt64();
        long endMs = cfg.GetProperty("endMs").GetInt64();
        string dataLabel = cfg.GetProperty("dataLabel").GetString() ?? "";
        bool projectTariff = cfg.TryGetProperty("projectCurrentTariffBackward", out var pt) && pt.GetBoolean();
        if (initialCapital != NativeContinuousRiskAllocator.InitialCapitalEur && !nonCanonical)
            throw new Wave2Failure("NON_CANONICAL_INITIAL_CAPITAL_REFUSED");
        if (slippageBps < 0m) throw new Wave2Failure("NON_CANONICAL_NEGATIVE_SLIPPAGE_REFUSED");

        var h1 = LoadH1(h1Path);
        var m5 = LoadM5(m5Path);
        if (h1.Count == 0) throw new Wave2Failure("INPUT_NO_H1_BARS");
        var firstMs = h1.Min(b => b.OpenMs);
        var terms = LoadTerms(termsPath, projectTariff, firstMs);
        var symbols = h1.Select(b => b.Symbol).Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal).ToList();
        foreach (var s in symbols)
        {
            if (!terms.ContainsKey(s)) throw new Wave2Failure("INPUT_TERMS_MISSING_FOR_SYMBOL");
            if (!m5.ContainsKey(s)) throw new Wave2Failure("INPUT_M5_MISSING_FOR_SYMBOL");
        }
        // Swap-model precheck: a symbol whose observed contract cannot be priced by the canonical
        // Core swap model is EXCLUDED from admission and declared (never silently traded).
        foreach (var s in symbols)
        {
            var t = terms[s];
            foreach (var side in new[] { 1, -1 })
            {
                long[]? clocks;
                try { clocks = NativeBrokerContractCosts.ObservedDailySwapChargeClocks(t.Contract, firstMs, firstMs + 8 * Day, side, t.Contract.MinimumUnits, t.AccountSwapFree, firstMs); }
                catch (ArgumentException) { clocks = null; }
                if (clocks is null) t.Exclusion = "SWAP_MODEL_UNSUPPORTED_BY_CORE";
                else if (clocks.Length > 0 && (t.AccountType is not (0 or 1) || t.MoneyDigits is not (>= 0 and <= 18) ||
                         (t.Contract.SwapCalculationType == 2 && t.PriceDigits is null)))
                    t.Exclusion = "SWAP_ACCOUNT_FIELDS_MISSING";
            }
        }

        var gapEvents = new List<(string Symbol, long NextOpenMs, long ClosedMs, decimal Fraction)>();
        if (gapsPath is not null && File.Exists(gapsPath))
            foreach (var line in File.ReadLines(gapsPath))
            {
                if (line.Length == 0 || line.StartsWith("symbol", StringComparison.Ordinal)) continue;
                var f = line.Split(',');
                gapEvents.Add((f[0], long.Parse(f[1], Inv), long.Parse(f[2], Inv), D(f[3])));
            }
        var gapByKnown = gapEvents.GroupBy(g => g.NextOpenMs + Hour).ToDictionary(g => g.Key, g => g.ToList());
        var gaps = symbols.ToDictionary(s => s, _ => new GapState(), StringComparer.Ordinal);

        var byClose = new SortedDictionary<long, List<H1Bar>>();
        foreach (var b in h1)
        {
            var close = b.OpenMs + Hour;
            if (!byClose.TryGetValue(close, out var list)) byClose[close] = list = new List<H1Bar>();
            list.Add(b);
        }

        var engine = new MhTsrEngine(new MhTsrConfig());
        var allocator = new NativeContinuousRiskAllocator(
            ReconstructedPeakState.FreshAccount(0, 0, "HISTORICAL_QUALIFICATION_CANONICAL_BASELINE_MC18", initialCapital),
            ContinuousRiskConfig.Canonical);

        decimal cash = initialCapital;
        var positions = new List<Position>();
        var closed = new List<ClosedCycle>();
        var closedIr = new List<(long CloseUnixMs, double NetIr)>();
        var decisions = new Dictionary<string, int>(StringComparer.Ordinal);
        int signalsSeen = 0, signalsPositive = 0, signalsMature = 0, admitted = 0;
        long seq = 0;
        decimal peakEquity = initialCapital, maxDdFraction = 0m, maxDdEquity = initialCapital, maxDdPeak = initialCapital;
        decimal minEquity = initialCapital, maxEquity = initialCapital, maxDdAbs = 0m;
        long maxDdAt = 0;
        int ddBreachEvents = 0; bool inBreach = false;
        var monthlyEquity = new SortedDictionary<string, decimal>(StringComparer.Ordinal);
        var equityDaily = new SortedDictionary<long, (decimal Close, decimal AdverseMin)>();
        var lastH1 = new Dictionary<string, H1Bar>(StringComparer.Ordinal);
        var latest = new Dictionary<string, (long At, decimal Bid, decimal Ask)>(StringComparer.Ordinal);
        var m5Cursor = symbols.ToDictionary(s => s, _ => 0, StringComparer.Ordinal);
        var lastM5 = new Dictionary<string, M5Bar>(StringComparer.Ordinal);
        int floorGuardEvents = 0, floorGuardClosed = 0, floorGuardDeferred = 0, floorGuardDeferredClosed = 0, floorGuardPendingAtEnd = 0, stopExits = 0, gapStopExits = 0, horizonExits = 0;
        decimal stopFillWorseThanStopEur = 0m;

        void Observe(string s, long at, decimal bid, decimal ask)
        {
            if (!latest.TryGetValue(s, out var q) || at >= q.At) latest[s] = (at, bid, ask);
        }

        (decimal C, decimal D)? Leg(string from, string to)
        {
            if (latest.TryGetValue(from + to, out var q) && q.Bid > 0m && q.Ask >= q.Bid) return (q.Bid, q.Ask);
            if (latest.TryGetValue(to + from, out var r) && r.Bid > 0m && r.Ask >= r.Bid) return (1m / r.Ask, 1m / r.Bid);
            return null;
        }

        NativeOriginalFxRate? Fx(string asset)
        {
            if (asset == "EUR") return new NativeOriginalFxRate(1m, 1m, Array.Empty<string>());
            if (Leg(asset, "EUR") is { } d) return new NativeOriginalFxRate(d.C, d.D, new[] { asset + "->EUR" });
            if (asset != "USD" && Leg(asset, "USD") is { } a && Leg("USD", "EUR") is { } b)
                return new NativeOriginalFxRate(a.C * b.C, a.D * b.D, new[] { asset + "->USD", "USD->EUR" });
            return null;
        }

        NativeOriginalFxRate FxOrFail(string asset) => Fx(asset) ?? throw new Wave2Failure("INPUT_FX_ROUTE_UNKNOWN");

        decimal Commission(SymbolTerms t, decimal units, decimal bid, decimal ask, bool isBuy, long at)
        {
            var c = t.Contract;
            var fx = FxOrFail(c.QuoteAsset);
            decimal usd = c.QuoteAsset == "USD" ? fx.DebitToEur : Fx("USD")?.DebitToEur ?? 0m;
            decimal? minAsset = null;
            if (c.PreciseMinimumWire > 0 && c.MinimumCommissionType == 1 && c.MinimumCommissionAsset is string ma &&
                ma != c.QuoteAsset && ma != "USD")
                minAsset = FxOrFail(ma).DebitToEur;
            var lo = Math.Min(bid, ask); var hi = Math.Max(bid, ask);
            var ctx = new NativeMarketCostContext(at, lo, hi, fx.CreditToEur, fx.DebitToEur, usd, minAsset,
                t.MarginPerUnitEur * units, units, 0m);
            var q = c.OriginalBrokerAuthenticated
                ? NativeBrokerContractCosts.Quote(c, ctx, executionIsBuy: isBuy)
                : NativeBrokerContractCosts.QuoteCurrentAlgo(c, ctx, executionIsBuy: isBuy);
            return q.OneSideCommissionEur;
        }

        decimal PnlRate(SymbolTerms t, decimal amountQuote)
        {
            var c = t.Contract;
            if (c.QuoteAsset == "EUR") return 1m;
            var fx = FxOrFail(c.QuoteAsset);
            var fee = c.PnlConversionFeeBps / 10_000m;
            return amountQuote >= 0m ? fx.CreditToEur * (1m - fee) : fx.DebitToEur * (1m + fee);
        }

        decimal Liquidation(Position p, decimal bid, decimal ask, long at)
        {
            var t = terms[p.Symbol];
            var px = p.Direction > 0 ? bid : ask;
            var gq = p.Direction * (px - p.EntryExec) * p.Units;
            var gross = gq * PnlRate(t, gq);
            var comm = Commission(t, p.Units, bid, ask, p.Direction < 0, at);
            var slip = slippageBps / 10_000m * px * p.Units * FxOrFail(t.Contract.QuoteAsset).DebitToEur;
            return gross - comm - slip; // swap already settled into cash at each charge clock
        }

        void MarkEquity(long at, decimal adverse, decimal close)
        {
            if (close > peakEquity) peakEquity = close;
            if (adverse > peakEquity) peakEquity = adverse;
            // MQR-4 P0: keep allocator internal HWM peak synchronized with continuous observed equity peak (even at 0 open positions).
            allocator.ObserveEquity(close > adverse ? close : adverse);
            var dd = peakEquity > 0m ? (peakEquity - adverse) / peakEquity : 1m;
            if (dd > maxDdFraction) { maxDdFraction = dd; maxDdAt = at; maxDdEquity = adverse; maxDdPeak = peakEquity; }
            if (dd >= 0.30m) { if (!inBreach) { ddBreachEvents++; inBreach = true; } } else inBreach = false;
            if (peakEquity - adverse > maxDdAbs) maxDdAbs = peakEquity - adverse;
            if (adverse < minEquity) minEquity = adverse;
            if (close > maxEquity) maxEquity = close;
            var dayKey = at / Day;
            equityDaily[dayKey] = equityDaily.TryGetValue(dayKey, out var prev) ? (close, Math.Min(prev.AdverseMin, adverse)) : (close, adverse);
            monthlyEquity[DateTimeOffset.FromUnixTimeMilliseconds(at).UtcDateTime.ToString("yyyy-MM", Inv)] = close;
        }

        void Close(Position p, decimal exitExec, decimal spread, long at, string reason)
        {
            var t = terms[p.Symbol];
            if (spread < 0m) spread = 0m;
            var exitMid = p.Direction > 0 ? exitExec + spread / 2m : exitExec - spread / 2m;
            var gq = p.Direction * (exitExec - p.EntryExec) * p.Units;
            var rate = PnlRate(t, gq); // ONE rate per cycle => BRUT - spread - commission + swap - slippage == NET exactly
            var execGross = gq * rate;
            var grossMid = p.Direction * (exitMid - p.EntryMid) * p.Units * rate;
            var entrySpread = p.Direction * (p.EntryExec - p.EntryMid) * p.Units * rate;
            var exitSpread = p.Direction * (exitMid - exitExec) * p.Units * rate;
            decimal bid = p.Direction > 0 ? exitExec : Math.Max(exitExec - spread, exitExec / 2m);
            decimal ask = p.Direction > 0 ? exitExec + spread : exitExec;
            var exitComm = Commission(t, p.Units, bid, ask, p.Direction < 0, at);
            var exitSlip = slippageBps / 10_000m * exitExec * p.Units * FxOrFail(t.Contract.QuoteAsset).DebitToEur;
            cash += execGross - exitComm - exitSlip;
            var net = execGross - exitComm - exitSlip + p.SwapEur - p.EntryCommissionEur - p.EntrySlippageEur;
            closed.Add(new ClosedCycle
            {
                Id = p.Id, Symbol = p.Symbol, Horizon = p.Horizon, Direction = p.Direction, Units = p.Units,
                EntryMs = p.EntryMs, ExitMs = at, EntryExec = p.EntryExec, ExitExec = exitExec, EntryMid = p.EntryMid, ExitMid = exitMid,
                ExitReason = reason, GrossMidEur = grossMid, SpreadCostEur = entrySpread + exitSpread,
                CommissionEur = p.EntryCommissionEur + exitComm, SwapEur = p.SwapEur, SlippageEur = p.EntrySlippageEur + exitSlip,
                NetEur = net, ScoreLb = p.ScoreLb,
            });
            closedIr.Add((at, p.SigmaEurAtEntry > 0m ? (double)(net / p.SigmaEurAtEntry) : 0d));
            positions.Remove(p);
            if (reason.StartsWith("STOP", StringComparison.Ordinal)) stopExits++;
            if (reason == "STOP_GAP") gapStopExits++;
            if (reason == "HORIZON") horizonExits++;
        }

        CleanSlateExposure Exposure(Position p, decimal refPx, long at)
        {
            var t = terms[p.Symbol];
            var fx = FxOrFail(t.Contract.QuoteAsset);
            return new CleanSlateExposure(p.Id, p.Symbol, t.Factor, "MH-TSR", CleanSlateExposureKind.Held, p.Units,
                refPx, p.StopPrice, p.SlipReserve, fx.DebitToEur, p.GapQ99, p.CanCross,
                Commission(t, p.Units, refPx, refPx, p.Direction < 0, at), 0m, p.MarginEur, refPx);
        }

        void ProcessM5Window(long fromExclusive, long toInclusive)
        {
            var firstClose = (fromExclusive / M5) * M5 + M5;
            for (var c = firstClose; c <= toInclusive; c += M5)
            {
                var fresh = new Dictionary<string, M5Bar>(StringComparer.Ordinal);
                foreach (var s in symbols)
                {
                    var bars = m5[s];
                    var idx = m5Cursor[s];
                    while (idx < bars.Count && bars[idx].OpenMs + M5 < c) idx++;
                    if (idx < bars.Count && bars[idx].OpenMs + M5 == c) { fresh[s] = bars[idx]; idx++; }
                    m5Cursor[s] = idx;
                }
                if (fresh.Count == 0 && positions.Count == 0) continue;
                // 0) N4: deferred FloorGuard liquidations execute on the symbol's next (reopening) bar
                foreach (var p in positions.Where(x => x.FloorGuardPending).ToList())
                {
                    if (!fresh.TryGetValue(p.Symbol, out var br)) continue;
                    var fill = p.Direction > 0 ? Math.Min(br.BidO, br.BidL) : Math.Max(br.AskO, br.AskH);
                    Close(p, fill, Math.Max(br.AskO - br.BidO, br.AskC - br.BidC), c, "FLOOR_GUARD_DEFERRED_REOPEN");
                    floorGuardClosed++;
                    floorGuardDeferredClosed++;
                }
                // 1) latency-respecting horizon exits at the open of the first M5 bar after the decision
                foreach (var p in positions.ToList())
                    if (p.ExitDueMs > 0 && fresh.TryGetValue(p.Symbol, out var bx) && bx.OpenMs >= p.ExitDueMs)
                        Close(p, NextOpenFill(p.Direction, bx, entry: false), bx.AskO - bx.BidO, bx.OpenMs, "HORIZON");
                // 2) swap charges inside (c - M5, c], canonical Core model
                foreach (var p in positions)
                {
                    var t = terms[p.Symbol];
                    if (c <= p.EntryMs) continue;
                    var swapFrom = Math.Max(c - M5, p.EntryMs);
                    var swap = NativeBrokerContractCosts.ObservedDailySwapEur(t.Contract, swapFrom, c, p.Direction, p.Units,
                        t.AccountSwapFree, t.AccountType, t.MoneyDigits, t.PriceDigits,
                        _ => new NativeObservedRolloverQuote(latest.TryGetValue(p.Symbol, out var q) ? q.Bid : null, Fx(t.Contract.QuoteAsset)),
                        p.EntryMs) ?? throw new Wave2Failure("INPUT_SWAP_UNPRICEABLE_AT_RUNTIME");
                    if (swap != 0m) { p.SwapEur += swap; cash += swap; }
                }
                // 3) pessimistic stops (M1)
                foreach (var p in positions.ToList())
                {
                    if (!fresh.TryGetValue(p.Symbol, out var bar) || bar.OpenMs + M5 <= p.EntryMs) continue;
                    if (StopTriggered(p.Direction, p.StopPrice, bar))
                    {
                        var fill = StopFill(p.Direction, p.StopPrice, p.SlipReserve, bar);
                        var gap = bar.OpenMs > p.EntryMs && StopIsGap(p.Direction, p.StopPrice, bar);
                        stopFillWorseThanStopEur += p.Direction * (p.StopPrice - fill) * p.Units * FxOrFail(terms[p.Symbol].Contract.QuoteAsset).DebitToEur;
                        Close(p, fill, Math.Max(bar.AskO - bar.BidO, bar.AskC - bar.BidC), c, gap ? "STOP_GAP" : "STOP");
                    }
                }
                // 4) the bar is now closed and known: update causal quotes, then mark
                foreach (var kv in fresh) { lastM5[kv.Key] = kv.Value; Observe(kv.Key, c, kv.Value.BidC, kv.Value.AskC); }
                decimal adverseSum = 0m, closeSum = 0m;
                foreach (var p in positions)
                {
                    if (!lastM5.TryGetValue(p.Symbol, out var bar)) { var q = lastH1[p.Symbol]; adverseSum += Liquidation(p, q.BidC, q.AskC, c); closeSum += Liquidation(p, q.BidC, q.AskC, c); continue; }
                    adverseSum += p.Direction > 0 ? Liquidation(p, bar.BidL, Math.Max(bar.BidL, bar.AskL), c) : Liquidation(p, Math.Min(bar.BidH, bar.AskH), bar.AskH, c);
                    closeSum += Liquidation(p, bar.BidC, bar.AskC, c);
                }
                var eqClose = cash + closeSum;
                var eqAdverse = Math.Min(eqClose, cash + adverseSum);
                MarkEquity(c, eqAdverse, eqClose);
                // 5) continuous floor guard on the adverse mark; fills at the adverse extreme (M7)
                if (positions.Count > 0)
                {
                    var book = positions.Select(p =>
                    {
                        var bar = lastM5.GetValueOrDefault(p.Symbol);
                        var refPx = bar is null ? (p.Direction > 0 ? lastH1[p.Symbol].BidC : lastH1[p.Symbol].AskC) : (p.Direction > 0 ? bar.BidC : bar.AskC);
                        return Exposure(p, refPx, c);
                    }).ToList();
                    var toClose = allocator.FloorGuard(eqAdverse, book);
                    if (toClose.Count > 0)
                    {
                        floorGuardEvents++;
                        foreach (var id in toClose)
                        {
                            var p = positions.FirstOrDefault(x => x.Id == id);
                            if (p is null || p.FloorGuardPending) continue;
                            if (!fresh.ContainsKey(p.Symbol))
                            {
                                p.FloorGuardPending = true; // N4: market closed for this symbol; never fill on a stale bar
                                floorGuardDeferred++;
                                continue;
                            }
                            var bar = lastM5.GetValueOrDefault(p.Symbol);
                            if (bar is null) { var q = lastH1[p.Symbol]; Close(p, p.Direction > 0 ? q.BidL : q.AskH, q.AskC - q.BidC, c, "FLOOR_GUARD"); }
                            else Close(p, FloorGuardFill(p.Direction, bar), Math.Max(bar.AskO - bar.BidO, bar.AskC - bar.BidC), c, "FLOOR_GUARD");
                            floorGuardClosed++;
                        }
                    }
                }
            }
        }

        M5Bar? NextExecutableBar(string s, long decisionMs)
        {
            var bars = m5[s];
            int lo = 0, hi = bars.Count;
            while (lo < hi) { var mid = (lo + hi) / 2; if (bars[mid].OpenMs < decisionMs) lo = mid + 1; else hi = mid; }
            if (lo >= bars.Count || bars[lo].OpenMs >= decisionMs + Hour) return null;
            return bars[lo];
        }

        var crossMarket = new CrossMarketIntelligenceEngine();
        long prevClose = long.MinValue;
        foreach (var kv in byClose)
        {
            var closeTime = kv.Key;
            if (closeTime > endMs) break;
            if (prevClose != long.MinValue) ProcessM5Window(prevClose, closeTime);
            prevClose = closeTime;

            var batch = new List<MhTsrSymbolBar>();
            var cmBatch = new List<CrossMarketBar>();
            foreach (var b in kv.Value.OrderBy(b => b.Symbol, StringComparer.Ordinal))
            {
                var g = gaps[b.Symbol];
                if (g.FirstSeenMs == long.MaxValue) g.FirstSeenMs = b.OpenMs;
                if (lastH1.TryGetValue(b.Symbol, out var prev) && b.OpenMs - prev.OpenMs > Hour && prev.BidC > 0m && prev.AskC > 0m)
                {
                    var fr = Math.Max(Math.Abs(b.BidO / prev.BidC - 1m), Math.Abs(b.AskO / prev.AskC - 1m));
                    AddGap(g, b.OpenMs, fr, b.OpenMs - (prev.OpenMs + Hour)); // known now, at the close of the bar after the gap
                }
                lastH1[b.Symbol] = b;
                Observe(b.Symbol, closeTime, b.BidC, b.AskC);
            }
            if (gapByKnown.TryGetValue(closeTime, out var ext))
                foreach (var e in ext)
                    if (gaps.TryGetValue(e.Symbol, out var gs)) AddGap(gs, e.NextOpenMs, Math.Abs(e.Fraction), e.ClosedMs);

            foreach (var b in kv.Value.OrderBy(b => b.Symbol, StringComparer.Ordinal))
            {
                var t = terms[b.Symbol];
                var mid = b.MidC;
                var spreadBps = mid > 0m ? (double)((b.AskC - b.BidC) / mid * 10_000m) : 0d;
                var commBps = 0d;
                if (mid > 0m && Fx(t.Contract.QuoteAsset) is { } fx0 && b.AskC >= b.BidC && b.BidC > 0m)
                {
                    try
                    {
                        var notionalEur = t.Contract.MinimumUnits * mid * fx0.DebitToEur;
                        if (notionalEur > 0m)
                            commBps = (double)(2m * Commission(t, t.Contract.MinimumUnits, b.BidC, b.AskC, true, closeTime) / notionalEur * 10_000m);
                    }
                    catch (Wave2Failure) { commBps = 0d; }
                }
                CausalFinancingProfile? financing = null;
                if (t.Exclusion is null && mid > 0m && Fx(t.Contract.QuoteAsset) is { } fxSwap && b.AskC >= b.BidC && b.BidC > 0m)
                {
                    var notionalSwapEur = t.Contract.MinimumUnits * mid * fxSwap.DebitToEur;
                    if (notionalSwapEur > 0m)
                    {
                        var tripleDow = t.Contract.TripleSwapWeekday is >= 1 and <= 7
                            ? (t.Contract.TripleSwapWeekday.Value == 7 ? DayOfWeek.Sunday : (DayOfWeek)t.Contract.TripleSwapWeekday.Value)
                            : DayOfWeek.Wednesday;
                        var rolloverHour = t.Contract.SwapTimeUtcMinute is >= 0 and < 1440
                            ? t.Contract.SwapTimeUtcMinute.Value / 60
                            : 21;
                        var effDays1d = CausalFinancingCostEstimator.CountEffectiveSwapDays(closeTime, 24, tripleDow, rolloverHour);
                        var probeSpan = effDays1d > 0 ? Day : 3 * Day;
                        var probeDays = effDays1d > 0 ? effDays1d : CausalFinancingCostEstimator.CountEffectiveSwapDays(closeTime, 72, tripleDow, rolloverHour);
                        if (probeDays > 0)
                        {
                            var longSwap = NativeBrokerContractCosts.ObservedDailySwapEur(
                                t.Contract, closeTime, closeTime + probeSpan, 1, t.Contract.MinimumUnits,
                                t.AccountSwapFree, t.AccountType, t.MoneyDigits, t.PriceDigits,
                                _ => new NativeObservedRolloverQuote(b.BidC, fxSwap), closeTime);
                            var shortSwap = NativeBrokerContractCosts.ObservedDailySwapEur(
                                t.Contract, closeTime, closeTime + probeSpan, -1, t.Contract.MinimumUnits,
                                t.AccountSwapFree, t.AccountType, t.MoneyDigits, t.PriceDigits,
                                _ => new NativeObservedRolloverQuote(b.BidC, fxSwap), closeTime);
                            var longDailyBps = longSwap is decimal ls ? CausalFinancingCostEstimator.SignedSwapBpsFromEur(ls, notionalSwapEur) / probeDays : 0d;
                            var shortDailyBps = shortSwap is decimal ss ? CausalFinancingCostEstimator.SignedSwapBpsFromEur(ss, notionalSwapEur) / probeDays : 0d;
                            financing = new CausalFinancingProfile(longDailyBps, shortDailyBps, tripleDow, rolloverHour, UseProrataFloorWhenNoRollover: false, DecisionCloseTimeUtcMs: closeTime);
                        }
                    }
                }
                var cost = Math.Max(0d, spreadBps) + Math.Max(0d, commBps) + (double)(2m * slippageBps);
                batch.Add(new MhTsrSymbolBar(b.Symbol, t.AssetClass, new MhTsrBar(b.OpenMs, mid), cost, financing));
                if (mid > 0m) cmBatch.Add(new CrossMarketBar(b.Symbol, t.AssetClass, closeTime, mid));
            }
            crossMarket.OnTimestampClosed(closeTime, cmBatch);
            var signals = engine.OnTimestampClosed(closeTime - Hour, batch);

            foreach (var b in kv.Value)
                foreach (var p in positions.Where(x => x.Symbol == b.Symbol).ToList())
                {
                    if (closeTime <= p.EntryMs) continue;
                    p.BarsHeld++;
                    if (p.BarsHeld >= p.Horizon && p.ExitDueMs == 0) p.ExitDueMs = closeTime;
                }

            if (closeTime < tradeFromMs) continue;
            var rawCandidates = signals.Where(s => s.ScoreLowerBound > 0d && s.Direction != 0 && (!requireMature || s.Mature)).ToList();
            signalsSeen += signals.Count;
            signalsPositive += signals.Count(s => s.ScoreLowerBound > 0d && s.Direction != 0);
            signalsMature += signals.Count(s => s.Mature);
            // DEFECT-3 fix: Phase A evaluates all candidates strictly causally against the current H1 close state
            // (with newly admitted entries represented as Pending exposures at refExec); Phase B commits next-M5 fills
            // only AFTER every candidate at closeTime has been decided (zero future-price lookahead into equity).
            var equityAtClose = cash + positions.Sum(p => Liquidation(p, lastH1[p.Symbol].BidC, lastH1[p.Symbol].AskC, closeTime));
            allocator.ObserveEquity(equityAtClose);
            var usedMarginAtClose = positions.Sum(p => p.MarginEur);
            var decisionBook = positions.Select(p => Exposure(p, p.Direction > 0 ? lastH1[p.Symbol].BidC : lastH1[p.Symbol].AskC, closeTime)).ToList();
            var openRiskBook = positions.Select(p =>
            {
                var pfx = Fx(terms[p.Symbol].Contract.QuoteAsset);
                var pcv = pfx?.DebitToEur ?? 0m;
                return new PortfolioRiskExposure(
                    p.Symbol,
                    p.Direction,
                    (double)((Math.Max(p.StopDistance, p.EntryExec * p.GapQ99) + p.SlipReserve) * p.Units * pcv));
            }).ToList();
            var activeDirections = PortfolioCandidateRanker.BuildOpenSymbolDirections(openRiskBook);

            // C4: rank candidates by ExpectedNetEur / MarginalPortfolioWclEur with max 1 net direction per symbol.
            var signalByKey = new Dictionary<(string Symbol, int Horizon, int Direction), MhTsrSignal>();
            var rankInputs = new List<PortfolioCandidateInput>(rawCandidates.Count);
            foreach (var sig in rawCandidates)
            {
                signalByKey[(sig.Symbol, sig.Horizon, sig.Direction)] = sig;
                var st = terms[sig.Symbol];
                // M31-m4: reject excluded/invalid candidates directly with exact skip reason before RankCandidates (no artificial placeholder).
                if (st.Exclusion is not null) { decisions["SKIP_SYMBOL_EXCLUDED_" + st.Exclusion] = decisions.GetValueOrDefault("SKIP_SYMBOL_EXCLUDED_" + st.Exclusion) + 1; continue; }
                if (!lastH1.TryGetValue(sig.Symbol, out var sb) || sb.OpenMs + Hour != closeTime) { decisions["SKIP_NO_FRESH_QUOTE"] = decisions.GetValueOrDefault("SKIP_NO_FRESH_QUOTE") + 1; continue; }
                if (sb.AskC < sb.BidC || sb.BidC <= 0m) { decisions["SKIP_CROSSED_DECISION_QUOTE"] = decisions.GetValueOrDefault("SKIP_CROSSED_DECISION_QUOTE") + 1; continue; }
                if (Fx(st.Contract.QuoteAsset) is not { } sfx) { decisions["SKIP_FX_CONVERSION_UNKNOWN"] = decisions.GetValueOrDefault("SKIP_FX_CONVERSION_UNKNOWN") + 1; continue; }
                var scv = sfx.DebitToEur;
                var sMinU = st.Contract.MinimumUnits;
                var sStop = (decimal)sig.StopDistanceFraction * sb.MidC;
                var sSpread = sb.AskC - sb.BidC;
                var sSlip = Math.Max(sSpread, Math.Max(slippageBps / 10_000m * sb.MidC, 0.00001m));
                var sGap = GapQ99(gaps[sig.Symbol], st.AssetClass);
                var sGross = (decimal)Math.Abs(sig.MuHatBps) / 10_000m * sb.MidC * scv;
                var sEntryComm = Commission(st, sMinU, sb.BidC, sb.AskC, sig.Direction > 0, closeTime) / sMinU;
                var sExitComm = Commission(st, sMinU, sb.BidC, sb.AskC, sig.Direction < 0, closeTime) / sMinU;
                var sSwapRaw = NativeBrokerContractCosts.ObservedDailySwapEur(st.Contract, closeTime, closeTime + sig.Horizon * Hour, sig.Direction, sMinU,
                    st.AccountSwapFree, st.AccountType, st.MoneyDigits, st.PriceDigits,
                    _ => new NativeObservedRolloverQuote(sb.BidC, sfx), closeTime);
                if (sSwapRaw is not decimal sv) { decisions["SKIP_SWAP_UNPRICEABLE"] = decisions.GetValueOrDefault("SKIP_SWAP_UNPRICEABLE") + 1; continue; }
                var sSwapCost = sv < 0m ? -sv / sMinU : 0m;
                var sExpCost = sSpread * scv + sEntryComm + sExitComm + sSwapCost + 2m * slippageBps / 10_000m * sb.MidC * scv;
                var expNetEur = (double)((sGross - sExpCost) * sMinU);
                var standaloneWclEur = (double)((Math.Max(sStop, sb.MidC * sGap) + sSlip) * scv * sMinU + (sEntryComm + sExitComm) * sMinU);
                rankInputs.Add(new PortfolioCandidateInput(sig.Symbol, sig.Horizon, sig.Direction, expNetEur, standaloneWclEur, sig.ScoreLowerBound));
            }
            var rankedCandidates = PortfolioCandidateRanker.RankCandidates(rankInputs, openRiskBook, crossMarket.GetCorrelation);
            var candidates = new List<MhTsrSignal>(rankedCandidates.Count);
            foreach (var rc in rankedCandidates)
            {
                if (!rc.Eligible)
                {
                    decisions[rc.Reason] = decisions.GetValueOrDefault(rc.Reason) + 1;
                    continue;
                }
                if (signalByKey.TryGetValue((rc.Candidate.Symbol, rc.Candidate.HorizonHours, rc.Candidate.Direction), out var sig))
                    candidates.Add(sig);
            }

            var pendingSymbolHorizons = new HashSet<(string Symbol, int Horizon)>();
            var pendingFills = new List<(MhTsrSignal Signal, SymbolTerms Terms, decimal Units, decimal Cv, decimal StopDistance, decimal SlipReserve, decimal GapQ, bool CanCross)>();
            var breaker = CleanSlateFamilyCircuitBreaker.Evaluate(closeTime, closedIr);

            foreach (var s in candidates)
            {
                void Count(string reason) { decisions[reason] = decisions.GetValueOrDefault(reason) + 1; }
                var t = terms[s.Symbol];
                if (t.Exclusion is not null) { Count("SKIP_SYMBOL_EXCLUDED_" + t.Exclusion); continue; }
                if (!PortfolioCandidateRanker.TryValidateSymbolDirection(s.Symbol, s.Direction, activeDirections, out var dirReject))
                { Count(dirReject); continue; }
                if (positions.Any(p => p.Symbol == s.Symbol && p.Horizon == s.Horizon) || pendingSymbolHorizons.Contains((s.Symbol, s.Horizon)))
                { Count("SKIP_ALREADY_OPEN_SYMBOL_HORIZON"); continue; }
                var bar = lastH1[s.Symbol];
                if (bar.OpenMs + Hour != closeTime) { Count("SKIP_NO_FRESH_QUOTE"); continue; }
                if (bar.AskC < bar.BidC || bar.BidC <= 0m) { Count("SKIP_CROSSED_DECISION_QUOTE"); continue; }
                var fxd = Fx(t.Contract.QuoteAsset);
                if (fxd is null) { Count("SKIP_FX_CONVERSION_UNKNOWN"); continue; }
                var cv = fxd.DebitToEur;
                var refExec = s.Direction > 0 ? bar.AskC : bar.BidC;
                var spread = bar.AskC - bar.BidC;
                var stopDistance = (decimal)s.StopDistanceFraction * bar.MidC;
                if (stopDistance <= 0m) { Count("SKIP_ZERO_STOP"); continue; }
                var slipReserve = Math.Max(spread, Math.Max(slippageBps / 10_000m * bar.MidC, 0.00001m));
                var g = gaps[s.Symbol];
                var gapQ = GapQ99(g, t.AssetClass);
                var canCross = CanCross(g, closeTime, t.AssetClass);
                var minU = t.Contract.MinimumUnits;
                var grossPerUnit = (decimal)Math.Abs(s.MuHatBps) / 10_000m * bar.MidC * cv;
                // MQR-4 P1: include expected adverse swap cost over the declared horizon [closeTime, closeTime + H] in edge gate.
                // MAI-20 R1-m1: an unpriceable expected swap (null) rejects the candidate fail-closed, never treated as 0.
                var expectedSwapMinU = NativeBrokerContractCosts.ObservedDailySwapEur(t.Contract, closeTime, closeTime + s.Horizon * Hour, s.Direction, minU,
                    t.AccountSwapFree, t.AccountType, t.MoneyDigits, t.PriceDigits,
                    _ => new NativeObservedRolloverQuote(bar.BidC, fxd), closeTime);
                if (expectedSwapMinU is not decimal expectedSwapValue) { Count("SKIP_SWAP_UNPRICEABLE"); continue; }
                var expectedSwapCostPerUnit = expectedSwapValue < 0m ? -expectedSwapValue / minU : 0m;
                var sigmaCycle = (decimal)s.SigmaHorizon * bar.MidC * cv;
                if (sigmaCycle <= 0m) { Count("SKIP_ZERO_SIGMA"); continue; }

                CleanSlateCandidate BuildCandidate(decimal quoteUnits)
                {
                    var uq = quoteUnits >= minU ? quoteUnits : minU;
                    var entryCpu = Commission(t, uq, bar.BidC, bar.AskC, s.Direction > 0, closeTime) / uq;
                    var exitCpu = Commission(t, uq, bar.BidC, bar.AskC, s.Direction < 0, closeTime) / uq;
                    var expCost = spread * cv + entryCpu + exitCpu + expectedSwapCostPerUnit + 2m * slippageBps / 10_000m * bar.MidC * cv;
                    return new CleanSlateCandidate(s.Symbol, t.Factor, "MH-TSR", s.Direction, refExec, stopDistance, slipReserve, cv,
                        gapQ, canCross, entryCpu, exitCpu, grossPerUnit, expCost, sigmaCycle,
                        t.MarginPerUnitEur, minU, t.Contract.VolumeStepUnits, t.Contract.MaximumUnits, s.ScoreLowerBound, bar.MidC);
                }

                // DEFECT-6 + MAI-20 R1-M1: with a non-linear MinimumCommission the per-unit cost depends on the volume the
                // commission is quoted at. Iterate the quote volume to an exact fixed point (u == quotedAt) within a tight
                // bound, then ALWAYS re-verify the final u with costs quoted exactly at u (edge > 0 and admission).
                // Any non-convergence or failed final verification rejects the candidate (fail-closed).
                var hasMinComm = t.Contract.PreciseMinimumWire is > 0L;
                var probeUnits = hasMinComm ? Math.Min(t.Contract.MaximumUnits, Math.Max(minU, minU * 10m)) : minU;
                var cand = BuildCandidate(probeUnits);
                var decision = allocator.Evaluate(equityAtClose, usedMarginAtClose, decisionBook, cand, breaker);
                if (hasMinComm && decision.Admitted && decision.VolumeUnits > 0m)
                {
                    var (ok, finalCand, finalDecision, why) = ConvergeMinimumCommission(probeUnits, decision, BuildCandidate,
                        c => allocator.Evaluate(equityAtClose, usedMarginAtClose, decisionBook, c, breaker));
                    cand = finalCand;
                    decision = finalDecision;
                    if (!ok)
                        decision = decision with { Admitted = false, VolumeUnits = 0m, Reason = why };
                }
                Count(decision.Reason);
                if (!decision.Admitted || decision.VolumeUnits <= 0m) continue;
                pendingSymbolHorizons.Add((s.Symbol, s.Horizon));
                activeDirections[s.Symbol] = s.Direction > 0 ? 1 : -1;
                decisionBook.Add(NativeContinuousRiskAllocator.ToPendingExposure(cand, decision.VolumeUnits,
                    "P-" + s.Symbol + "-" + s.Horizon.ToString(Inv)));
                pendingFills.Add((s, t, decision.VolumeUnits, cv, stopDistance, slipReserve, gapQ, canCross));
            }

            // Phase B: execute admitted entries at the open of each symbol's next executable M5 bar.
            foreach (var pf in pendingFills)
            {
                void Count(string reason) { decisions[reason] = decisions.GetValueOrDefault(reason) + 1; }
                var s = pf.Signal;
                var t = pf.Terms;
                var next = NextExecutableBar(s.Symbol, closeTime);
                if (next is null) { Count("SKIP_NO_NEXT_EXECUTABLE_QUOTE"); continue; }
                if (next.AskO < next.BidO || next.BidO <= 0m) { Count("SKIP_CROSSED_FILL_QUOTE"); continue; }
                admitted++;
                seq++;
                var units = pf.Units;
                var fill = NextOpenFill(s.Direction, next, entry: true);
                var entryComm = Commission(t, units, next.BidO, next.AskO, s.Direction > 0, next.OpenMs);
                var entrySlip = slippageBps / 10_000m * fill * units * pf.Cv;
                cash -= entryComm + entrySlip;
                positions.Add(new Position
                {
                    Id = "C" + seq.ToString(Inv), Symbol = s.Symbol, Horizon = s.Horizon, Direction = s.Direction, Units = units,
                    EntryMs = next.OpenMs, EntryExec = fill, EntryMid = (next.BidO + next.AskO) / 2m,
                    StopDistance = pf.StopDistance, StopPrice = s.Direction > 0 ? fill - pf.StopDistance : fill + pf.StopDistance,
                    SlipReserve = pf.SlipReserve, GapQ99 = pf.GapQ, CanCross = pf.CanCross,
                    MarginEur = t.MarginPerUnitEur * units, EntryCommissionEur = entryComm, EntrySlippageEur = entrySlip,
                    SigmaEurAtEntry = pf.StopDistance / 3m * units * pf.Cv, ScoreLb = (decimal)s.ScoreLowerBound,
                });
            }
        }
        if (prevClose != long.MinValue) ProcessM5Window(prevClose, Math.Min(endMs, prevClose + Hour));
        floorGuardPendingAtEnd = positions.Count(x => x.FloorGuardPending);
        foreach (var p in positions.ToList())
        {
            var bar = lastM5.GetValueOrDefault(p.Symbol);
            if (p.FloorGuardPending)
            {   // DEFECT-4 / N4: never reopened before window end; pessimistic last adverse extreme, declared reason even when lastM5 is missing
                if (bar is not null)
                    Close(p, FloorGuardFill(p.Direction, bar), Math.Max(bar.AskO - bar.BidO, bar.AskC - bar.BidC), bar.OpenMs + M5, "FLOOR_GUARD_PENDING_AT_END");
                else
                {
                    var q = lastH1[p.Symbol];
                    Close(p, p.Direction > 0 ? q.BidL : q.AskH, Math.Max(q.AskO - q.BidO, q.AskC - q.BidC), q.OpenMs + Hour, "FLOOR_GUARD_PENDING_AT_END");
                }
                continue;
            }
            if (bar is not null) Close(p, p.Direction > 0 ? bar.BidC : bar.AskC, bar.AskC - bar.BidC, bar.OpenMs + M5, "END_OF_WINDOW");
            else { var q = lastH1[p.Symbol]; Close(p, p.Direction > 0 ? q.BidC : q.AskC, q.AskC - q.BidC, q.OpenMs + Hour, "END_OF_WINDOW"); }
        }

        var totalDecisions = decisions.Values.Sum();
        var failClosed = decisions.Where(k => k.Key == NativeContinuousRiskAllocator.RejectReserveBelowMinimum ||
                                              k.Key == NativeContinuousRiskAllocator.RejectPeakUnboundedFailClosed ||
                                              k.Key == NativeContinuousRiskAllocator.RejectDegradedBook).Sum(k => k.Value);
        string status = admitted == 0 ? "INVALID_ZERO_ADMISSION"
            : totalDecisions > 0 && failClosed >= 0.99m * totalDecisions ? "INVALID_FAIL_CLOSED_REJECTION_DOMINANT"
            : "EVALUATED";
        var sumNet = closed.Sum(c => c.NetEur);
        var hard21EligibleClosed = closed.Count(c => IsHard21EligibleExitReason(c.ExitReason));
        var terminalEndOfWindow = closed.Count(c => c.ExitReason == "END_OF_WINDOW");
        var terminalReconciled = closed.Count - hard21EligibleClosed;
        var summary = new Dictionary<string, object?>
        {
            ["status"] = status,
            ["dataLabel"] = dataLabel,
            ["canonical"] = !nonCanonical,
            ["initialCapitalEur"] = initialCapital,
            ["finalBalanceEur"] = cash,
            ["fxReconversionDeltaEur"] = cash - initialCapital - sumNet,
            ["closedCycles"] = hard21EligibleClosed,
            ["hard21EligibleClosedCycles"] = hard21EligibleClosed,
            ["terminalReconciledPositions"] = terminalReconciled,
            ["terminalEndOfWindowPositions"] = terminalEndOfWindow,
            ["totalReconciledCycles"] = closed.Count,
            ["admittedEntries"] = admitted,
            ["failClosedRejections"] = failClosed,
            ["totalAdmissionDecisions"] = totalDecisions,
            ["grossMidEur"] = closed.Sum(c => c.GrossMidEur),
            ["spreadCostEur"] = closed.Sum(c => c.SpreadCostEur),
            ["commissionEur"] = closed.Sum(c => c.CommissionEur),
            ["swapEur"] = closed.Sum(c => c.SwapEur),
            ["slippageEur"] = closed.Sum(c => c.SlippageEur),
            ["netEur"] = sumNet,
            ["stopFillBeyondStopEur"] = stopFillWorseThanStopEur,
            ["maxContinuousDrawdownFraction"] = maxDdFraction,
            ["maxContinuousDrawdownAbsEur"] = maxDdAbs,
            ["maxContinuousDrawdownAtUtc"] = maxDdAt > 0 ? Iso(maxDdAt) : null,
            ["maxContinuousDrawdownEquityEur"] = maxDdEquity,
            ["maxContinuousDrawdownPeakEur"] = maxDdPeak,
            ["drawdownBreachEventsAtOrAbove30Pct"] = ddBreachEvents,
            ["minAdverseEquityEur"] = minEquity,
            ["maxCloseEquityEur"] = maxEquity,
            ["monthEndEquityEur"] = monthlyEquity.ToDictionary(k => k.Key, v => v.Value),
            ["decisions"] = decisions.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, v => v.Value),
            ["signalsEmitted"] = signalsSeen,
            ["signalsPositiveScore"] = signalsPositive,
            ["signalsMature"] = signalsMature,
            ["floorGuardEvents"] = floorGuardEvents,
            ["floorGuardClosed"] = floorGuardClosed,
            ["floorGuardDeferredClosedMarket"] = floorGuardDeferred,
            ["floorGuardDeferredClosedAtReopen"] = floorGuardDeferredClosed,
            ["floorGuardPendingUnresolvedAtEnd"] = floorGuardPendingAtEnd,
            ["stopExits"] = stopExits,
            ["gapStopExits"] = gapStopExits,
            ["horizonExits"] = horizonExits,
            ["symbols"] = symbols,
            ["excludedSymbols"] = terms.Values.Where(t => t.Exclusion is not null && symbols.Contains(t.Symbol)).ToDictionary(t => t.Symbol, t => t.Exclusion),
            ["gapReserveFinal"] = symbols.ToDictionary(s => s, s => new Dictionary<string, object> {
                ["q99"] = GapQ99(gaps[s], terms[s].AssetClass), ["observedGaps"] = gaps[s].Sorted.Count,
                ["sessionCloses"] = gaps[s].SessionCloses, ["canCrossCloseAtEnd"] = CanCross(gaps[s], prevClose, terms[s].AssetClass) }),
            ["execution"] = "ENTRY_AND_HORIZON_EXIT_AT_NEXT_M5_OPEN; STOP_FILL=min(stop-reserve, adverse extreme); FLOOR_GUARD_FILL=adverse extreme",
            ["costModel"] = "Mxm.Core.NativeBrokerContractCosts.Quote/QuoteCurrentAlgo + ObservedDailySwapEur",
            ["tariffProjection"] = projectTariff ? "CURRENT_CAPTURE_PROJECTED_BACKWARD_CONDITIONAL_NOT_HISTORICAL" : "NONE",
            ["slippageBpsPerSide"] = slippageBps,
            ["h1Bars"] = h1.Count,
            ["firstBarUtc"] = Iso(firstMs),
            ["lastBarUtc"] = Iso(h1.Max(b => b.OpenMs) + Hour),
            ["tradeFromUtc"] = Iso(tradeFromMs),
            ["endUtc"] = Iso(endMs),
        };
        WriteLedgers(outDir, closed, equityDaily);
        File.WriteAllText(Path.Combine(outDir, "native_summary.json"), JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("MXM_WAVE2_NATIVE_EVAL_DONE status=" + status + " cycles=" + closed.Count.ToString(Inv) + " admitted=" + admitted.ToString(Inv));
        return status == "EVALUATED" ? ExitOk : ExitInvalidAdmission;
    }

    private static readonly JsonSerializerOptions TermsJson = new() { NumberHandling = JsonNumberHandling.AllowReadingFromString };

    internal static Dictionary<string, SymbolTerms> LoadTerms(string path, bool projectTariff, long firstMs)
    {
        var result = new Dictionary<string, SymbolTerms>(StringComparer.Ordinal);
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        if (doc.RootElement.GetProperty("schema").GetString() != "mxm.wave2.terms.normalized.v2")
            throw new Wave2Failure("INPUT_TERMS_SCHEMA_UNKNOWN");
        foreach (var el in doc.RootElement.GetProperty("symbols").EnumerateArray())
        {
            var contract = el.GetProperty("contract").Deserialize<NativeObservedContractTerms>(TermsJson)
                ?? throw new Wave2Failure("INPUT_TERMS_CONTRACT_MISSING");
            if (projectTariff && contract.ObservedAtUtcMs > firstMs) contract = contract with { ObservedAtUtcMs = firstMs };
            try { NativeBrokerContractCosts.Validate(contract, contract.MinimumUnits, contract.OriginalBrokerAuthenticated); }
            catch (ArgumentException) { throw new Wave2Failure("INPUT_TERMS_CONTRACT_INVALID"); }
            int? I(string n) => el.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;
            bool? B(string n) => el.TryGetProperty(n, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
            var margin = el.TryGetProperty("marginPerUnitEur", out var m) ? (m.ValueKind == JsonValueKind.String ? D(m.GetString()!) : m.GetDecimal()) : 0m;
            if (margin <= 0m) throw new Wave2Failure("INPUT_TERMS_MARGIN_MISSING");
            var t = new SymbolTerms
            {
                Symbol = contract.Symbol,
                AssetClass = el.GetProperty("assetClass").GetString() ?? "unknown",
                Factor = el.GetProperty("factor").GetString() ?? "unknown",
                Contract = contract,
                MarginPerUnitEur = margin,
                PriceDigits = I("priceDigits"),
                AccountSwapFree = B("accountSwapFree"),
                AccountType = I("accountType"),
                MoneyDigits = I("moneyDigits"),
                Schema = el.GetProperty("termsSchema").GetString() ?? "",
            };
            if (el.GetProperty("symbol").GetString() != t.Symbol) throw new Wave2Failure("INPUT_TERMS_SYMBOL_MISMATCH");
            result[t.Symbol] = t;
        }
        return result;
    }

    private static List<H1Bar> LoadH1(string path)
    {
        var rows = new List<H1Bar>();
        foreach (var line in File.ReadLines(path))
        {
            if (line.Length == 0 || line.StartsWith("symbol", StringComparison.Ordinal)) continue;
            var f = line.Split(',');
            if (f.Length < 10) throw new Wave2Failure("INPUT_H1_ROW_MALFORMED");
            rows.Add(new H1Bar { Symbol = f[0], OpenMs = long.Parse(f[1], Inv), BidO = D(f[2]), BidH = D(f[3]), BidL = D(f[4]), BidC = D(f[5]),
                AskO = D(f[6]), AskH = D(f[7]), AskL = D(f[8]), AskC = D(f[9]) });
        }
        return rows;
    }

    private static Dictionary<string, List<M5Bar>> LoadM5(string path)
    {
        var rows = new Dictionary<string, List<M5Bar>>(StringComparer.Ordinal);
        foreach (var line in File.ReadLines(path))
        {
            if (line.Length == 0 || line.StartsWith("symbol", StringComparison.Ordinal)) continue;
            var f = line.Split(',');
            if (f.Length < 10) throw new Wave2Failure("INPUT_M5_ROW_MALFORMED");
            if (!rows.TryGetValue(f[0], out var list)) rows[f[0]] = list = new List<M5Bar>();
            list.Add(new M5Bar { OpenMs = long.Parse(f[1], Inv), BidO = D(f[2]), BidH = D(f[3]), BidL = D(f[4]), BidC = D(f[5]),
                AskO = D(f[6]), AskH = D(f[7]), AskL = D(f[8]), AskC = D(f[9]) });
        }
        foreach (var l in rows.Values) l.Sort((a, b) => a.OpenMs.CompareTo(b.OpenMs));
        return rows;
    }

    private static void WriteLedgers(string outDir, List<ClosedCycle> closed, SortedDictionary<long, (decimal Close, decimal AdverseMin)> daily)
    {
        // PRIVATE ledgers: the Python hook moves them into the sealed custody output, never into the public artifact (B5).
        var sb = new StringBuilder();
        sb.Append("id,symbol,horizon,direction,units,entry_utc,exit_utc,entry_exec,exit_exec,entry_mid,exit_mid,exit_reason,gross_mid_eur,spread_cost_eur,commission_eur,swap_eur,slippage_eur,net_eur,score_lb,entry_ms,exit_ms,hard21_eligible\n");
        foreach (var c in closed.OrderBy(c => c.ExitMs).ThenBy(c => c.Id, StringComparer.Ordinal))
            sb.Append(string.Join(",", c.Id, c.Symbol, c.Horizon.ToString(Inv), c.Direction.ToString(Inv), F(c.Units), Iso(c.EntryMs), Iso(c.ExitMs),
                F(c.EntryExec), F(c.ExitExec), F(c.EntryMid), F(c.ExitMid), c.ExitReason, F(c.GrossMidEur), F(c.SpreadCostEur), F(c.CommissionEur),
                F(c.SwapEur), F(c.SlippageEur), F(c.NetEur), F(c.ScoreLb), c.EntryMs.ToString(Inv), c.ExitMs.ToString(Inv), IsHard21EligibleExitReason(c.ExitReason) ? "1" : "0")).Append('\n');
        File.WriteAllText(Path.Combine(outDir, "cycles.csv"), sb.ToString());
        var db = new StringBuilder("day_utc,equity_close_eur,equity_adverse_min_eur\n");
        foreach (var kv in daily)
            db.Append(DateTimeOffset.FromUnixTimeMilliseconds(kv.Key * Day).UtcDateTime.ToString("yyyy-MM-dd", Inv)).Append(',')
              .Append(F(kv.Value.Close)).Append(',').Append(F(kv.Value.AdverseMin)).Append('\n');
        File.WriteAllText(Path.Combine(outDir, "equity_daily.csv"), db.ToString());
    }
}
