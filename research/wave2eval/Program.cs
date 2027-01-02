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
    public IReadOnlyList<DynamicLeverageTierSpec>? DynamicLeverageTiers;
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
    public string FamilyId = "MH-TSR";
    public string Timeframe = "H1";
    public double EntryVolatilityBps;
    public decimal InitialExpectedEdgeEur;
    /// <summary>Track A PR-A1 (A1): uncalibrated GROSS prediction |MuHatBps| given to the calibrator at inference.</summary>
    public double InitialPredictedGrossBps;
    public decimal BestUnrealizedNetEur;
    public decimal RealizedSoFarEur;
    public decimal InitialUnits, PartialGrossMidEur; // R1 remediation bookkeeping (passive; read only by RemediationR1Flags)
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
    public string FamilyId = ""; // ED60: entry family carried by every closed leg (authority for family attribution; FLOOR_GUARD UNKNOWN fix); not written to cycles.csv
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
    // SEM-B2: delegate directly to canonical Core CleanSlateFitnessEvaluator.IsHard21EligibleExitReason
    // (requireNonEmpty: true) so there is ZERO semantic divergence across Core, Replay, Cloud, and Wave2Eval.
    internal static bool IsHard21EligibleExitReason(string? reason) =>
        CleanSlateFitnessEvaluator.IsHard21EligibleExitReason(reason, requireNonEmpty: true);

    // EXP-C3 clean accounting fix: excludes ONLY synthetic terminal exits (END_OF_WINDOW, FLOOR_GUARD_PENDING_AT_END)
    // while INCLUDING real realized PnL from PARTIAL_ACTIVE_REDUCE (which remains strictly excluded from HARD21 counts).
    internal static bool IsEconomicallyEligibleExitReason(string? reason) =>
        CleanSlateFitnessEvaluator.IsEconomicallyEligibleExitReason(reason, requireNonEmpty: true);

    internal static NativeOriginalFxRate? ResolveFxToEur(
        string asset,
        IReadOnlyDictionary<string, (long At, decimal Bid, decimal Ask)> latestQuotes)
    {
        if (asset == "EUR") return new NativeOriginalFxRate(1m, 1m, Array.Empty<string>());
        (decimal C, decimal D)? Leg(string from, string to)
        {
            if (latestQuotes.TryGetValue(from + to, out var q) && q.Bid > 0m && q.Ask >= q.Bid) return (q.Bid, q.Ask);
            if (latestQuotes.TryGetValue(to + from, out var r) && r.Bid > 0m && r.Ask >= r.Bid) return (1m / r.Ask, 1m / r.Bid);
            return null;
        }
        if (Leg(asset, "EUR") is { } d) return new NativeOriginalFxRate(d.C, d.D, new[] { asset + "->EUR" });
        if (asset != "USD" && Leg(asset, "USD") is { } a && Leg("USD", "EUR") is { } b)
            return new NativeOriginalFxRate(a.C * b.C, a.D * b.D, new[] { asset + "->USD", "USD->EUR" });
        return null;
    }

    internal static double FiniteOrZero(double v) => double.IsFinite(v) ? v : 0d;

    // R1-B1 + SEM-B2: wire directly into canonical CleanSlateFitnessEvaluator with explicit evaluation window
    // (EvaluationStartUtcMs / EvaluationEndUtcMs), bar-derived SystemWeeks (BuildSystemWeeksFromBarTimestamps),
    // OpenPositionIds, and full per-cycle ExitReason/PositionId metadata so HARD21 weekly >=21 complete round-trip
    // qualification is strictly identical across Core, Replay, Cloud, and Wave2Eval.
    internal static Dictionary<string, object?> BuildCleanSlateFitnessSummary(
        IReadOnlyList<ClosedCycle> allClosed,
        decimal initialCapital,
        decimal maxEquityDdFraction,
        decimal maxBalanceDdFraction,
        long? evaluationStartUtcMs = null,
        long? evaluationEndUtcMs = null,
        IReadOnlyList<long>? observedBarTimestampsUtcMs = null,
        IReadOnlyCollection<string>? openPositionIds = null)
    {
        HashSet<string>? openIdSet = null;
        if (openPositionIds is not null)
        {
            openIdSet = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rawId in openPositionIds)
            {
                if (!string.IsNullOrWhiteSpace(rawId))
                    openIdSet.Add(rawId.Trim());
            }
        }

        // EXP-C3 clean accounting fix (ZERO tuning, 100% transparent):
        //   1) HARD21 round-trip counter strictly excludes PARTIAL_ACTIVE_REDUCE (ZERO double-counting).
        //   2) Economic PnL eligibility (eligibleNetProfitEur, eligibleGrossProfitEur, eligibleProfitFactor)
        //      excludes ONLY synthetic terminal / open-dropped exits (END_OF_WINDOW, FLOOR_GUARD_PENDING_AT_END),
        //      INCLUDING real realized PnL from PARTIAL_ACTIVE_REDUCE.
        //   3) fullExitOnlyNetEur is reported transparently alongside eligibleNetProfitEur for continuity with EXP-C2.
        var hard21EligibleCycles = allClosed
            .Where(c => IsHard21EligibleExitReason(c.ExitReason) &&
                        (openIdSet is null || string.IsNullOrWhiteSpace(c.Id) || !openIdSet.Contains(c.Id.Trim())))
            .ToList();
        var fullExitOnlyNetEur = hard21EligibleCycles.Sum(c => c.NetEur);

        // R1-M1 (W-CS-10): An already-settled PARTIAL_ACTIVE_REDUCE is real realized cash booked before window end,
        // even when its residual PositionId remains open at END_OF_WINDOW (openIdSet). Apply !openIdSet.Contains(...)
        // ONLY to full/complete cycles (IsHard21EligibleExitReason), keeping exact parity with cycles.csv
        // economic_eligible while keeping P_OPEN strictly excluded from HARD21 and END_OF_WINDOW strictly excluded.
        var economicEligibleCycles = allClosed
            .Where(c => IsEconomicallyEligibleExitReason(c.ExitReason) &&
                        (!IsHard21EligibleExitReason(c.ExitReason) ||
                         openIdSet is null || string.IsNullOrWhiteSpace(c.Id) || !openIdSet.Contains(c.Id.Trim())))
            .ToList();
        var partialReductionCycles = economicEligibleCycles
            .Where(c => !IsHard21EligibleExitReason(c.ExitReason))
            .ToList();
        var partialReductionNetEur = partialReductionCycles.Sum(c => c.NetEur);
        var eligibleNet = economicEligibleCycles.Sum(c => c.NetEur);
        var eligibleGross = economicEligibleCycles.Sum(c => c.GrossMidEur);

        // Consolidate economically eligible legs by PositionId so PARTIAL_ACTIVE_REDUCE + residual exit
        // count as ONE economic trade for winningTrades/losingTrades/ProfitFactor (zero trade-count inflation).
        var econNetByTrade = new Dictionary<string, decimal>(StringComparer.Ordinal);
        int anonIdx = 0;
        foreach (var c in economicEligibleCycles)
        {
            var key = !string.IsNullOrWhiteSpace(c.Id)
                ? "POS:" + c.Id.Trim()
                : "ANON:" + (anonIdx++).ToString(Inv);
            econNetByTrade[key] = econNetByTrade.GetValueOrDefault(key) + c.NetEur;
        }
        var winningTrades = econNetByTrade.Values.Count(v => v > 0m);
        var losingTrades = econNetByTrade.Values.Count(v => v < 0m);
        var grossWins = econNetByTrade.Values.Where(v => v > 0m).Sum();
        var grossLosses = econNetByTrade.Values.Where(v => v < 0m).Sum(v => -v);

        // R2-M1 (fail-closed): synthetic terminal / open-dropped exits (END_OF_WINDOW / FLOOR_GUARD_PENDING_AT_END)
        // are excluded from both HARD21 and economic eligibility, but their LOSSES must never be hidden from NET or PF.
        // Synthetic terminal GAINS are never credited, and conservative NET = MIN(allClosedNet, eligibleNet).
        var economicSet = new HashSet<ClosedCycle>(economicEligibleCycles, ReferenceEqualityComparer.Instance);
        var terminalLossCycles = allClosed.Where(c => !economicSet.Contains(c) && c.NetEur < 0m).ToList();
        foreach (var tc in terminalLossCycles)
        {
            grossLosses += Math.Abs(tc.NetEur);
            losingTrades++;
        }
        var allClosedNet = allClosed.Sum(c => c.NetEur);
        var conservativeNetEur = Math.Min(allClosedNet, eligibleNet);
        var profitFactor = grossLosses > 0m
            ? (double)(grossWins / grossLosses)
            : (winningTrades > 0 ? double.PositiveInfinity : 0d);

        var tradePoints = allClosed.Select(c => new CleanSlateFitnessTradePoint(
            CloseTimeUtcMs: c.ExitMs,
            NetProfitEur: c.NetEur,
            Symbol: c.Symbol,
            PositionId: c.Id,
            IsCompleteRoundTrip: IsHard21EligibleExitReason(c.ExitReason),
            IsLegitimatelyFunded: true,
            IsPartialReduction: !string.IsNullOrWhiteSpace(c.ExitReason) &&
                                c.ExitReason.Contains("PARTIAL", StringComparison.OrdinalIgnoreCase),
            IsSignalOnly: false,
            ExitReason: c.ExitReason ?? string.Empty)).ToList();

        IReadOnlyList<CleanSlateEligibleWeek>? systemWeeks =
            observedBarTimestampsUtcMs is { Count: > 0 }
                ? CleanSlateFitnessEvaluator.BuildSystemWeeksFromBarTimestamps(observedBarTimestampsUtcMs)
                : null;

        var receipt = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: conservativeNetEur,
            InitialEquityEur: initialCapital,
            MaxEquityDrawdownFraction: maxEquityDdFraction,
            MaxBalanceDrawdownFraction: maxBalanceDdFraction,
            TotalTrades: hard21EligibleCycles.Count,
            WinningTrades: winningTrades,
            LosingTrades: losingTrades,
            ProfitFactor: profitFactor,
            ClosedTrades: tradePoints,
            SystemWeeks: systemWeeks,
            OpenPositionIds: openPositionIds,
            EvaluationStartUtcMs: evaluationStartUtcMs,
            EvaluationEndUtcMs: evaluationEndUtcMs));

        return new Dictionary<string, object?>
        {
            ["score"] = FiniteOrZero(receipt.Score),
            ["searchEligible"] = receipt.SearchEligible,
            ["rejections"] = receipt.Rejections,
            ["netProfitEur"] = receipt.NetProfitEur,
            ["eligibleNetProfitEur"] = eligibleNet,
            ["eligibleGrossProfitEur"] = eligibleGross,
            ["fullExitOnlyNetEur"] = fullExitOnlyNetEur,
            ["partialReductionCount"] = partialReductionCycles.Count,
            ["partialReductionNetEur"] = partialReductionNetEur,
            ["allClosedNetProfitEur"] = allClosedNet,
            ["conservativeNetProfitEur"] = conservativeNetEur,
            ["terminalLossTradesIncludedInProfitFactor"] = terminalLossCycles.Count,
            ["netProfitBasis"] = "MIN(ALL_CLOSED_NET, ECONOMIC_ELIGIBLE_NET)",
            ["initialEquityEur"] = receipt.InitialEquityEur,
            ["effectiveMaxDrawdownFraction"] = receipt.EffectiveMaxDrawdownFraction,
            ["maxBalanceDrawdownFraction"] = maxBalanceDdFraction,
            ["totalTrades"] = receipt.TotalTrades,
            ["completeRoundTrips"] = receipt.CompleteRoundTrips,
            ["excludedNonCompleteEntries"] = receipt.ExcludedNonCompleteEntries,
            ["hard21EligibleTrades"] = receipt.CompleteRoundTrips,
            ["excludedTerminalTrades"] = allClosed.Count - economicEligibleCycles.Count,
            ["excludesSyntheticTerminalExits"] = true,
            ["winningTrades"] = winningTrades,
            ["losingTrades"] = losingTrades,
            ["profitFactor"] = double.IsFinite(profitFactor) ? profitFactor : (winningTrades > 0 ? CleanSlateFitnessEvaluator.MaxEffectiveProfitFactorCap : 0d),
            ["eligibleProfitFactor"] = double.IsFinite(profitFactor) ? profitFactor : (winningTrades > 0 ? CleanSlateFitnessEvaluator.MaxEffectiveProfitFactorCap : 0d),
            ["eligibleWeeksCount"] = receipt.EligibleWeeksCount,
            ["ineligibleWeeksCount"] = receipt.IneligibleWeeksCount,
            ["eligibleWeeksMeetingHard21"] = receipt.EligibleWeeksMeetingHard21,
            ["minEligibleWeekRoundTrips"] = receipt.MinEligibleWeekRoundTrips,
            ["hard21AllEligibleWeeksMet"] = receipt.Hard21AllEligibleWeeksMet,
            ["eligibleWeekRoundTrips"] = receipt.EligibleWeekRoundTrips,
            ["positiveWeekRecurrence"] = FiniteOrZero(receipt.PositiveWeekRecurrence),
            ["maxSingleTradeProfitShare"] = FiniteOrZero(receipt.MaxSingleTradeProfitShare),
        };
    }

    /// <summary>Val 12: CausalOnlineEdgeCalibrator family key isolated per AssetClass ("AssetClass:FamilyId").</summary>
    internal static string CalibratorFamilyKey(string assetClass, string familyId) => $"{assetClass}:{familyId}";

    /// <summary>Val 12: generic pre-shadow margin feasibility, MarginPerUnitEur * MinimumUnits &lt;= 50% equity (fail-closed).</summary>
    internal static bool IsShadowMarginFeasible(decimal marginPerUnitEur, decimal minimumUnits, decimal equityEur)
    {
        if (marginPerUnitEur <= 0m || minimumUnits <= 0m || equityEur <= 0m) return false;
        if (minimumUnits > 1m && marginPerUnitEur > decimal.MaxValue / minimumUnits) return false;
        return marginPerUnitEur * minimumUnits <= 0.50m * equityEur;
    }

    internal static PepperstoneAssetClass MapPepperstoneAssetClass(string symbol, string assetClass)
    {
        var ac = (assetClass ?? string.Empty).Trim().ToLowerInvariant();
        var sym = (symbol ?? string.Empty).Trim().ToUpperInvariant();
        if (ac.Contains("crypto", StringComparison.Ordinal) || sym is "BTCUSD" or "ETHUSD" or "LTCUSD" or "XRPUSD" or "SOLUSD")
            return PepperstoneAssetClass.CryptoCfd;
        if (ac.Contains("metal", StringComparison.Ordinal) || sym.StartsWith("XAU", StringComparison.Ordinal) || sym.StartsWith("XAG", StringComparison.Ordinal))
            return PepperstoneAssetClass.MetalCfd;
        if (ac.Contains("energy", StringComparison.Ordinal) || ac.Contains("oil", StringComparison.Ordinal) ||
            sym.Contains("CRUDE", StringComparison.Ordinal) || sym.Contains("BRENT", StringComparison.Ordinal) || sym.StartsWith("XNG", StringComparison.Ordinal))
            return PepperstoneAssetClass.EnergyCfd;
        if (ac.Contains("index", StringComparison.Ordinal) || ac.Contains("indices", StringComparison.Ordinal) ||
            sym.StartsWith("US500", StringComparison.Ordinal) || sym.StartsWith("US30", StringComparison.Ordinal) ||
            sym.StartsWith("NAS100", StringComparison.Ordinal) || sym.StartsWith("GER40", StringComparison.Ordinal) ||
            sym.StartsWith("UK100", StringComparison.Ordinal) || sym.StartsWith("JPN225", StringComparison.Ordinal))
            return PepperstoneAssetClass.IndexCfd;
        if (ac.Contains("equity", StringComparison.Ordinal) || ac.Contains("stock", StringComparison.Ordinal) || ac.Contains("share", StringComparison.Ordinal) ||
            sym.Contains(".US", StringComparison.Ordinal) || sym.Contains(".DE", StringComparison.Ordinal) || sym.Contains(".UK", StringComparison.Ordinal))
            return PepperstoneAssetClass.EquityCfd;
        if (ac.Contains("fx", StringComparison.Ordinal) || ac.Contains("forex", StringComparison.Ordinal) || sym.Length == 6)
        {
            return sym is "EURUSD" or "GBPUSD" or "USDJPY" or "USDCHF" or "USDCAD" or "AUDUSD" or "NZDUSD"
                ? PepperstoneAssetClass.FxMajor
                : PepperstoneAssetClass.FxMinorOrCross;
        }
        return PepperstoneAssetClass.Unknown;
    }

    internal static Dictionary<string, object?> SerializeDynamicUniverseResult(DynamicUniverseSelectionResult res) =>
        new()
        {
            ["accountStateValid"] = res.AccountStateValid,
            ["accountFailureReason"] = res.AccountFailureReason,
            ["asOfUtc"] = res.AsOfUtcMs > 0 ? Iso(res.AsOfUtcMs) : null,
            ["equityEur"] = res.EquityEur,
            ["peakEquityEur"] = res.PeakEquityEur,
            ["continuousFloorEur"] = res.ContinuousFloorEur,
            ["totalAssessed"] = res.AllAssessments.Count,
            ["selectedCount"] = res.SelectedSymbols.Count,
            ["selectedSymbols"] = res.SelectedSymbols.Select(a => a.Symbol).ToList(),
            ["rejectionCounts"] = res.AllAssessments
                .Where(a => !a.Eligible && a.RejectionReason is not null)
                .GroupBy(a => a.RejectionReason!, StringComparer.Ordinal)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal),
            ["assessments"] = res.AllAssessments.Select(a => new Dictionary<string, object?>
            {
                ["symbol"] = a.Symbol,
                ["assetClass"] = a.AssetClass.ToString(),
                ["eligible"] = a.Eligible,
                ["rejectionReason"] = a.RejectionReason,
                ["minLotNotionalEur"] = a.MinLotNotionalEur,
                ["minLotMarginEur"] = a.MinLotMarginEur,
                ["effectiveLeverage"] = a.EffectiveLeverage,
                ["minLotWclEur"] = a.MinLotWclEur,
                ["spreadBps"] = FiniteOrZero(a.SpreadBps),
                ["roundTripCommissionBps"] = FiniteOrZero(a.RoundTripCommissionBps),
                ["causalAdverseSwapBps"] = FiniteOrZero(a.CausalAdverseSwapBps),
                ["adverseSlippageBps"] = FiniteOrZero(a.AdverseSlippageBps),
                ["totalCostBps"] = FiniteOrZero(a.TotalCostBps),
                ["averageAbsoluteCorrelation"] = FiniteOrZero(a.AverageAbsoluteCorrelation),
                ["diversificationMultiplier"] = FiniteOrZero(a.DiversificationMultiplier),
            }).ToList(),
        };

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

    // ---- Val 6 (SEM-M1 + SEM-M6) active-in-loop helpers ----
    internal static CausalOhlcvBar? TryConvertM5Bar(M5Bar b)
    {
        const long m5Ms = 300_000L;
        var o = (b.BidO + b.AskO) / 2m;
        var h = (b.BidH + b.AskH) / 2m;
        var l = (b.BidL + b.AskL) / 2m;
        var c = (b.BidC + b.AskC) / 2m;
        if (o <= 0m || h <= 0m || l <= 0m || c <= 0m || h < l || h < Math.Max(o, c) || l > Math.Min(o, c))
            return null;
        return new CausalOhlcvBar(b.OpenMs, b.OpenMs + m5Ms, o, h, l, c, 1m);
    }

    internal static IReadOnlyList<CausalOhlcvBar> ConvertM5ToCausalOhlcv(IReadOnlyList<M5Bar> m5Bars)
    {
        if (m5Bars is null || m5Bars.Count == 0) return Array.Empty<CausalOhlcvBar>();
        var list = new List<CausalOhlcvBar>(m5Bars.Count);
        for (var i = 0; i < m5Bars.Count; i++)
        {
            var converted = TryConvertM5Bar(m5Bars[i]);
            if (converted.HasValue) list.Add(converted.Value);
        }
        return list;
    }

    private sealed record UnifiedEvalCandidate(
        string Symbol,
        string FamilyId,
        string Timeframe,
        int Horizon,
        int Direction,
        double MuHatBps,
        double StopDistanceFraction,
        double SigmaHorizon,
        double ScoreLowerBound);

    // Val 8 Core parity: delegate execution unit-economics gate to Mxm.Core.CleanSlate.CausalUnitEconomicsGovernance.
    private static readonly ExecutionUnitEconomicsConfig Wave2ExecutionUnitEconomicsConfig = new();
    private static readonly ProgressiveDdThrottleConfig Wave2DdThrottleConfig = new();

    /// <summary>Val 13: calibrator without double LCB penalty (CompactAlpha already applies LcbZ): faster decay 0.96, z_unc 0.25.</summary>
    /// <summary>Track A PR-A1 (A1-bis): mid-to-mid shadow -> edge calibrator feed is OFF until Track B validates H3.</summary>
    internal static readonly ShadowCalibratorFeedPolicy Wave2ShadowCalibratorFeedPolicy = new() { FeedMidToMidShadowIntoEdgeCalibrator = false };
    internal static readonly CausalEdgeCalibratorConfig Wave2EdgeCalibratorConfig = new()
    {
        DecayLambda = 0.96d,
        UncertaintyZ = 0.25d,
    };

    private static readonly ActivePositionManagementConfig Wave2AntiChurnApmConfig = new()
    {
        SignalReversalMinConfidence = 0.55d,
        StrongReversalOverrideConfidence = 0.80d,
        MinHoldingBarsBeforeEdgeClose = 2,
        MinHoldingBarsBeforeRotation = 3,
        RequireNegativeResidualForEdgeClose = true,
        DegradationCloseThresholdEur = 0m,
        DegradationCloseFrictionMultiple = 1.50m,
        MinOpportunityAdvantageEur = 0.15m,
        MinOpportunityAdvantageBps = 8.0d,
        MinOpportunityFrictionMultiple = 2.00m,
    };

    /// <summary>
    /// Val 8 Component C helper: prevents weak opposite signals (Confidence &lt; SignalReversalMinConfidence)
    /// from inverting residual edge sign and triggering spurious ACTIVE_EDGE_DEGRADATION closes.
    /// </summary>
    private static (double ResidualEdgeBps, decimal ResidualEdgeEur) ComputeCausalResidualEdge(
        int positionDirection,
        int signalDirection,
        double signalConfidence,
        double signalEdgeBps,
        double baseResidualEdgeBps,
        decimal baseResidualEdgeEur,
        decimal notionalEur,
        double reversalMinConfidence)
    {
        if (signalDirection == positionDirection)
        {
            var alignedBps = Math.Abs(signalEdgeBps);
            return (alignedBps, notionalEur * (decimal)(alignedBps / 10_000d));
        }
        if (signalConfidence >= reversalMinConfidence)
        {
            var reversedBps = -Math.Abs(signalEdgeBps);
            return (reversedBps, notionalEur * (decimal)(reversedBps / 10_000d));
        }
        // Weak opposite signal -> uncertainty attenuation only, never sign inversion.
        var atten = Math.Clamp(1d - signalConfidence, 0d, 1d);
        return (baseResidualEdgeBps * atten, baseResidualEdgeEur * (decimal)atten);
    }

    /// <summary>R2-m2: Proportionally rescale remaining expected edge and peak unrealized PnL after a partial reduction.</summary>
    private static void RescalePositionAfterPartialReduction(Position p, decimal keepRatio)
    {
        var clamped = keepRatio < 0m ? 0m : (keepRatio > 1m ? 1m : keepRatio);
        p.InitialExpectedEdgeEur *= clamped;
        p.BestUnrealizedNetEur *= clamped;
        p.SigmaEurAtEntry *= clamped; // Track A PR-A1 R2 (R1-m2): sigma risk scales with the remaining units
    }

    /// <summary>R2-m1: Fail-closed abort of Phase B2 pending fills if any Phase A planned active close failed to execute in Phase B1.</summary>
    private static bool ShouldAbortPendingFillsOnUnexecutedCloses(int unexecutedActiveCloses, int pendingFillCount) =>
        unexecutedActiveCloses > 0 && pendingFillCount > 0;

    /// <summary>
    /// R1-M2 (fail-closed): CompactAlpha is the default ONLY when the "signalEngineMode" key is absent.
    /// A present key with a non-string, null, empty/whitespace or unrecognized value throws INVALID_SIGNAL_ENGINE_MODE.
    /// </summary>
    internal static SignalEngineMode ParseSignalEngineMode(JsonElement cfg)
    {
        if (cfg.ValueKind != JsonValueKind.Object || !cfg.TryGetProperty("signalEngineMode", out var semProp))
            return SignalEngineMode.CompactAlpha;
        if (semProp.ValueKind != JsonValueKind.String)
            throw new Wave2Failure("INVALID_SIGNAL_ENGINE_MODE");
        var modeStr = semProp.GetString();
        if (string.IsNullOrWhiteSpace(modeStr))
            throw new Wave2Failure("INVALID_SIGNAL_ENGINE_MODE");
        if (string.Equals(modeStr, "LegacyMultiFamily", StringComparison.OrdinalIgnoreCase))
            return SignalEngineMode.LegacyMultiFamily;
        if (string.Equals(modeStr, "CausalOnlineRls", StringComparison.OrdinalIgnoreCase))
            return SignalEngineMode.CausalOnlineRls;
        if (string.Equals(modeStr, "CompactAlpha", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "Arm0", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "Arm0ControlCompactAlpha", StringComparison.OrdinalIgnoreCase))
            return SignalEngineMode.CompactAlpha;
        if (string.Equals(modeStr, "MacroMicroArm1MacroDir", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "Arm1", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "Arm1MacroDir", StringComparison.OrdinalIgnoreCase))
            return SignalEngineMode.MacroMicroArm1MacroDir;
        if (string.Equals(modeStr, "MacroMicroArm2RvRatio", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "Arm2", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "Arm2RvM5H1Ratio", StringComparison.OrdinalIgnoreCase))
            return SignalEngineMode.MacroMicroArm2RvRatio;
        if (string.Equals(modeStr, "MacroMicroArm3Combined", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "Arm3", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "Arm3Combined", StringComparison.OrdinalIgnoreCase))
            return SignalEngineMode.MacroMicroArm3Combined;
        if (string.Equals(modeStr, "IntradayArm1Breakout", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "IntradayArm1", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "IntradayBreakout", StringComparison.OrdinalIgnoreCase))
            return SignalEngineMode.IntradayArm1Breakout;
        if (string.Equals(modeStr, "IntradayArm2RegimeSwitch", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "IntradayArm2", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "IntradayRegimeSwitch", StringComparison.OrdinalIgnoreCase))
            return SignalEngineMode.IntradayArm2RegimeSwitch;
        if (string.Equals(modeStr, "IntradayArm3FullM5Cadence", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "IntradayArm3", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "IntradayFullM5Cadence", StringComparison.OrdinalIgnoreCase))
            return SignalEngineMode.IntradayArm3FullM5Cadence;
        if (string.Equals(modeStr, "IntradayC3TrendM30", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "C3Arm1", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "C3TrendM30", StringComparison.OrdinalIgnoreCase))
            return SignalEngineMode.IntradayC3TrendM30;
        if (string.Equals(modeStr, "IntradayC3TrendM15", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "C3Arm2", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "C3TrendM15", StringComparison.OrdinalIgnoreCase))
            return SignalEngineMode.IntradayC3TrendM15;
        if (string.Equals(modeStr, "IntradayC3TrendM15Cooldown", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "C3Arm3", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(modeStr, "C3TrendM15Cooldown", StringComparison.OrdinalIgnoreCase))
            return SignalEngineMode.IntradayC3TrendM15Cooldown;
        throw new Wave2Failure("INVALID_SIGNAL_ENGINE_MODE");
    }

    private static int SelfTest()
    {
        var fails = new List<string>();
        void Check(bool ok, string name) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (!ok) fails.Add(name); }
        Wave2APassiveObserverFlags.SelfTest(Check); // Wave 2A: decision-neutral observer witnesses (default-OFF identity, known-signal IC, no lookahead, n_eff overlap)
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
        // MAI-22 + SEM-B2: delegate directly to CleanSlateFitnessEvaluator.IsHard21EligibleExitReason.
        Check(IsHard21EligibleExitReason("HORIZON") && IsHard21EligibleExitReason("STOP") &&
              IsHard21EligibleExitReason("STOP_GAP") && IsHard21EligibleExitReason("FLOOR_GUARD") &&
              !IsHard21EligibleExitReason("END_OF_WINDOW") && !IsHard21EligibleExitReason("FLOOR_GUARD_PENDING_AT_END") &&
              !IsHard21EligibleExitReason("PARTIAL_CLOSE") && !IsHard21EligibleExitReason(""),
            "MAI22_HARD21_EXCLUDES_SYNTHETIC_TERMINAL_EXITS");
        // R1-B1 + SEM-B2 selftest: BuildCleanSlateFitnessSummary excludes END_OF_WINDOW / FLOOR_GUARD_PENDING_AT_END,
        // enforces explicit window dead-week detection, bar-derived SystemWeeks, and OpenPositionIds.
        {
            const long mon1 = 1_736_121_600_000L; // 2025-01-06T00:00:00Z (Monday)
            const long mon3 = mon1 + 14 * Day;    // 2025-01-20T00:00:00Z (2 full ISO weeks)
            var mix = new List<ClosedCycle>();
            for (var i = 0; i < 21; i++)
                mix.Add(new ClosedCycle { Id = $"W1_{i}", Symbol = "EURUSD", ExitMs = mon1 + (i + 1) * Hour, ExitReason = "HORIZON", NetEur = 1m });
            mix.Add(new ClosedCycle { Id = "T_EOW", Symbol = "EURUSD", ExitMs = mon1 + 2 * Day, ExitReason = "END_OF_WINDOW", NetEur = 99m });
            mix.Add(new ClosedCycle { Id = "T_FGP", Symbol = "EURUSD", ExitMs = mon1 + 3 * Day, ExitReason = "FLOOR_GUARD_PENDING_AT_END", NetEur = 88m });

            // Explicit 2-week window: week 1 has 21 eligible trades, week 2 has 0 trades -> dead week MUST disqualify!
            var deadWeekSum = BuildCleanSlateFitnessSummary(mix, 300m, 0.05m, 0.05m,
                evaluationStartUtcMs: mon1, evaluationEndUtcMs: mon3);
            Check((int)deadWeekSum["hard21EligibleTrades"]! == 21 &&
                  (int)deadWeekSum["completeRoundTrips"]! == 21 &&
                  (int)deadWeekSum["excludedTerminalTrades"]! == 2 &&
                  (int)deadWeekSum["excludedNonCompleteEntries"]! == 2 &&
                  (decimal)deadWeekSum["netProfitEur"]! == 21m &&
                  (int)deadWeekSum["eligibleWeeksCount"]! == 2 &&
                  (int)deadWeekSum["eligibleWeeksMeetingHard21"]! == 1 &&
                  (int)deadWeekSum["minEligibleWeekRoundTrips"]! == 0 &&
                  !(bool)deadWeekSum["hard21AllEligibleWeeksMet"]! &&
                  !(bool)deadWeekSum["searchEligible"]! &&
                  (bool)deadWeekSum["excludesSyntheticTerminalExits"]!,
                "SEM_B2_FITNESS_SUMMARY_WINDOW_DEAD_WEEK_AND_TERMINAL_EXCLUSION");

            // Bar-derived SystemWeeks (1 full Mon-Fri week) + 21 eligible trades -> PASS; with 1 ID in OpenPositionIds -> FAIL!
            var w1Bars = new List<long>();
            for (var d = 0; d < 5; d++) w1Bars.Add(mon1 + d * Day + 12 * Hour);
            var passSum = BuildCleanSlateFitnessSummary(mix, 300m, 0.05m, 0.05m,
                evaluationStartUtcMs: mon1, evaluationEndUtcMs: mon1 + 7 * Day,
                observedBarTimestampsUtcMs: w1Bars);
            Check((int)passSum["eligibleWeeksCount"]! == 1 &&
                  (int)passSum["eligibleWeeksMeetingHard21"]! == 1 &&
                  (bool)passSum["hard21AllEligibleWeeksMet"]! &&
                  (bool)passSum["searchEligible"]!,
                "SEM_B2_FITNESS_SUMMARY_BAR_SYSTEM_WEEKS_PASSES_21_ROUND_TRIPS");

            var openDropSum = BuildCleanSlateFitnessSummary(mix, 300m, 0.05m, 0.05m,
                evaluationStartUtcMs: mon1, evaluationEndUtcMs: mon1 + 7 * Day,
                observedBarTimestampsUtcMs: w1Bars,
                openPositionIds: new[] { " W1_0 " });
            Check((int)openDropSum["completeRoundTrips"]! == 20 &&
                  (int)openDropSum["excludedNonCompleteEntries"]! == 3 &&
                  !(bool)openDropSum["hard21AllEligibleWeeksMet"]! &&
                  !(bool)openDropSum["searchEligible"]!,
                "SEM_B2_FITNESS_SUMMARY_OPEN_POSITION_IDS_EXCLUDES_INCOMPLETE_POSITION");
        }
        // R2-M1 selftest (W-B1-NET): terminal END_OF_WINDOW losses cannot be hidden from NET / ProfitFactor,
        // and terminal gains cannot rescue a non-positive eligible NET.
        {
            const long mon1 = 1_736_121_600_000L;
            var w1Bars = new List<long>();
            for (var d = 0; d < 5; d++) w1Bars.Add(mon1 + d * Day + 12 * Hour);
            var lossMix = new List<ClosedCycle>();
            for (var i = 0; i < 21; i++)
                lossMix.Add(new ClosedCycle { Id = $"N_{i}", Symbol = "EURUSD", ExitMs = mon1 + (i + 1) * Hour, ExitReason = "HORIZON", NetEur = 1m });
            lossMix.Add(new ClosedCycle { Id = "N_EOW", Symbol = "EURUSD", ExitMs = mon1 + 4 * Day, ExitReason = "END_OF_WINDOW", NetEur = -50m });
            var netSum = BuildCleanSlateFitnessSummary(lossMix, 300m, 0.05m, 0.05m,
                evaluationStartUtcMs: mon1, evaluationEndUtcMs: mon1 + 7 * Day, observedBarTimestampsUtcMs: w1Bars);
            var rej = (IEnumerable<string>)netSum["rejections"]!;
            Check(!(bool)netSum["searchEligible"]! &&
                  (decimal)netSum["netProfitEur"]! == -29m &&
                  (decimal)netSum["eligibleNetProfitEur"]! == 21m &&
                  (decimal)netSum["allClosedNetProfitEur"]! == -29m &&
                  rej.Contains("NON_POSITIVE_NET_PROFIT") &&
                  (int)netSum["losingTrades"]! == 1 &&
                  (int)netSum["winningTrades"]! == 21 &&
                  Math.Abs((double)netSum["profitFactor"]! - 21d / 50d) < 1e-12 &&
                  (int)netSum["hard21EligibleTrades"]! == 21,
                "R2_M1_W_B1_NET_TERMINAL_LOSS_NOT_HIDDEN");

            var rescueMix = new List<ClosedCycle>();
            for (var i = 0; i < 21; i++)
                rescueMix.Add(new ClosedCycle { Id = $"R_{i}", Symbol = "EURUSD", ExitMs = mon1 + (i + 1) * Hour, ExitReason = "HORIZON", NetEur = i < 11 ? -1m : 1m });
            rescueMix.Add(new ClosedCycle { Id = "R_EOW", Symbol = "EURUSD", ExitMs = mon1 + 4 * Day, ExitReason = "END_OF_WINDOW", NetEur = 500m });
            var rescueSum = BuildCleanSlateFitnessSummary(rescueMix, 300m, 0.05m, 0.05m,
                evaluationStartUtcMs: mon1, evaluationEndUtcMs: mon1 + 7 * Day, observedBarTimestampsUtcMs: w1Bars);
            var rej2 = (IEnumerable<string>)rescueSum["rejections"]!;
            Check(!(bool)rescueSum["searchEligible"]! &&
                  (decimal)rescueSum["netProfitEur"]! == -1m &&
                  rej2.Contains("NON_POSITIVE_NET_PROFIT") &&
                  (int)rescueSum["winningTrades"]! == 10 &&
                  Math.Abs((double)rescueSum["profitFactor"]! - 10d / 11d) < 1e-12,
                "R2_M1_W_B1_NET_TERMINAL_GAIN_CANNOT_RESCUE_NON_POSITIVE_ELIGIBLE_NET");
        }
        // R1-M3 selftest: MapPepperstoneAssetClass maps multi-class symbols deterministically.
        Check(MapPepperstoneAssetClass("EURUSD", "fx") == PepperstoneAssetClass.FxMajor &&
              MapPepperstoneAssetClass("BTCUSD", "crypto") == PepperstoneAssetClass.CryptoCfd &&
              MapPepperstoneAssetClass("XAUUSD", "metal") == PepperstoneAssetClass.MetalCfd &&
              MapPepperstoneAssetClass("US500", "index") == PepperstoneAssetClass.IndexCfd,
            "R1_M3_MAP_PEPPERSTONE_ASSET_CLASS_DETERMINISTIC");
        // Val 6 SEM-M1 selftest: Active Position Manager (HOLD / REDUCE / CLOSE + opportunity cost + HARD21 partial exclusion).
        {
            var basePos = new OpenPositionSnapshot(
                PositionId: "POS-W6-1",
                Symbol: "EURUSD",
                Side: 1,
                CurrentVolume: 2000m,
                MinVolume: 1000m,
                VolumeStep: 1000m,
                EntryPrice: 1.1000m,
                CurrentPrice: 1.1020m,
                UnrealizedNetEur: 0.40m,
                RealizedSoFarEur: 0m,
                CurrentExpectedResidualEdgeBps: 15d,
                ExpectedResidualEdgeEur: 1.20m,
                CurrentSignalDirection: 1,
                SignalConfidence: 0.70d,
                CloseCostBps: 2d,
                CloseCostEur: 0.10m,
                CurrentVolatilityBps: 40d,
                EntryVolatilityBps: 40d,
                MarginUsedEur: 60m,
                RiskBudgetUsedEur: 15m,
                HoldingBars: 3,
                BestUnrealizedNetEur: 0.45m,
                InitialExpectedEdgeEur: 1.60m);

            var revDec = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos with { CurrentSignalDirection = -1, SignalConfidence = 0.60d }));
            Check(revDec.InputValid && revDec.Action == ActivePositionAction.Close &&
                  !revDec.IsPartialReduction && revDec.ExitReason == CleanSlateActivePositionManager.ExitReasonSignalReversal &&
                  revDec.CloseVolume == 2000m && revDec.RemainingVolume == 0m,
                "W6_SEM_M1_CLOSE_ON_SIGNAL_REVERSAL");

            var degDec = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos with { ExpectedResidualEdgeEur = 0.05m, CloseCostEur = 0.10m }));
            Check(degDec.InputValid && degDec.Action == ActivePositionAction.Close &&
                  !degDec.IsPartialReduction && degDec.ExitReason == CleanSlateActivePositionManager.ExitReasonEdgeDegradation,
                "W6_SEM_M1_CLOSE_ON_EDGE_DEGRADATION");

            var redDec = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos with { CurrentVolatilityBps = 70d, EntryVolatilityBps = 40d }));
            Check(redDec.InputValid && redDec.Action == ActivePositionAction.Reduce &&
                  redDec.IsPartialReduction && redDec.ExitReason == CleanSlateActivePositionManager.ExitReasonPartialActiveReduce &&
                  redDec.CloseVolume == 1000m && redDec.RemainingVolume == 1000m &&
                  !CleanSlateFitnessEvaluator.IsHard21EligibleExitReason(redDec.ExitReason),
                "W6_SEM_M1_REDUCE_PARTIAL_EXCLUDED_FROM_HARD21");

            var dustBlocked = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos with { CurrentVolume = 1000m, CurrentVolatilityBps = 70d, EntryVolatilityBps = 40d }));
            Check(dustBlocked.InputValid && dustBlocked.Action == ActivePositionAction.Hold &&
                  dustBlocked.CloseVolume == 0m && dustBlocked.RemainingVolume == 1000m,
                "W6_SEM_M1_MIN_VOLUME_NO_DUST_REDUCE");

            var superior = new CompetingCandidateSnapshot("XAUUSD", MultiFamilyCausalSignalEngine.FamilyBreakoutVolCompression, "H1", 1,
                ExpectedNetEdgeBps: 45d, ExpectedNetEdgeEur: 2.50m, RequiredMarginEur: 50m, RequiredRiskBudgetEur: 12m,
                RotationRoundTripCostEur: 0.25m, EntryCostBps: 3d);
            var rotClose = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos, new[] { superior }, FreeMarginEur: 10m, FreeRiskBudgetEur: 5m));
            var rotHoldNotCovered = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos, new[] { superior with { ExpectedNetEdgeEur = 1.40m, ExpectedNetEdgeBps = 18d } }, FreeMarginEur: 10m, FreeRiskBudgetEur: 5m));
            var rotHoldFreeMargin = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                basePos, new[] { superior }, FreeMarginEur: 100m, FreeRiskBudgetEur: 50m));
            Check(rotClose.Action == ActivePositionAction.Close && rotClose.ExitReason == CleanSlateActivePositionManager.ExitReasonOpportunityRotation &&
                  rotClose.RotatedToSymbol == "XAUUSD" &&
                  rotHoldNotCovered.Action == ActivePositionAction.Hold &&
                  rotHoldFreeMargin.Action == ActivePositionAction.Hold,
                "W6_SEM_M1_OPPORTUNITY_ROTATION_VS_HOLD");
        }
        // Val 6 SEM-M6 selftest: Causal multi-timeframe aggregator anti-lookahead + 3 orthogonal families + ranker compatibility.
        {
            const long t0 = 1_736_121_600_000L; // 2025-01-06T00:00:00Z
            const long m5Ms = 300_000L;
            var trendM5 = new List<CausalOhlcvBar>();
            var px = 100m;
            for (var i = 0; i < 600; i++)
            {
                var open = px;
                px = px + 0.12m + (((i % 7) - 2) * 0.08m);
                var high = Math.Max(open, px) + 0.03m;
                var low = Math.Min(open, px) - 0.03m;
                trendM5.Add(new CausalOhlcvBar(t0 + i * m5Ms, t0 + (i + 1) * m5Ms, open, high, low, px, 10m));
            }
            var decisionMs = t0 + 480 * m5Ms; // 40 H1 bars closed; last 120 M5 bars are strictly in the future
            var aggA = CausalMultiTimeframeAggregator.Aggregate(trendM5, CausalTimeframe.M5, CausalTimeframe.H1, decisionMs);
            var mutatedFuture = trendM5.Select(b => b.CloseTimeUtcMs > decisionMs
                ? new CausalOhlcvBar(b.OpenTimeUtcMs, b.CloseTimeUtcMs, b.Open * 1000m, b.High * 1000m, b.Low * 1000m, b.Close * 1000m, b.Volume * 1000m)
                : b).ToList();
            var aggB = CausalMultiTimeframeAggregator.Aggregate(mutatedFuture, CausalTimeframe.M5, CausalTimeframe.H1, decisionMs);
            Check(aggA.Count == 40 && aggB.Count == 40 &&
                  aggA.SequenceEqual(aggB) &&
                  aggA.All(b => b.CloseTimeUtcMs <= decisionMs),
                "W6_SEM_M6_AGGREGATOR_STRICT_ANTI_LOOKAHEAD");

            var evalA = MultiFamilyCausalSignalEngine.EvaluateUniverseCandidates(
                new[] { new MultiFamilySymbolSeries("TREND", "fx", CausalTimeframe.M5, trendM5, 1.5d) }, decisionMs);
            var evalB = MultiFamilyCausalSignalEngine.EvaluateUniverseCandidates(
                new[] { new MultiFamilySymbolSeries("TREND", "fx", CausalTimeframe.M5, mutatedFuture, 1.5d) }, decisionMs);
            var ranked = MultiFamilyCausalSignalEngine.RankWithPortfolioRanker(evalA.Candidates, Array.Empty<PortfolioRiskExposure>());
            Check(evalA.Candidates.Count > 0 &&
                  evalA.Candidates.Any(c => c.FamilyId == MultiFamilyCausalSignalEngine.FamilyMhTsr) &&
                  evalA.Candidates.Count == evalB.Candidates.Count &&
                  evalA.Candidates.SequenceEqual(evalB.Candidates) &&
                  ranked.Any(r => r.Eligible),
                "W6_SEM_M6_MULTIFAMILY_ANTI_LOOKAHEAD_AND_RANKER_COMPAT");

            // Val 6 R2 regression witnesses in Wave2Eval --selftest (W4, W5, W8, W14, W15, W16, W17)
            var badOhlc = CausalMultiTimeframeAggregator.Aggregate(
                new[] { new CausalOhlcvBar(t0, t0 + 300_000L, 100m, 99m, 98m, 100m, 1m) },
                CausalTimeframe.M5, CausalTimeframe.M5, t0 + 300_000L, 1.0d);
            Check(badOhlc.Count == 0, "W6_R2_W4_OHLC_INCONSISTENT_REJECTED");

            var dupA = new CausalOhlcvBar(t0, t0 + 300_000L, 100m, 101m, 99m, 100.5m, 1m);
            var dupB = new CausalOhlcvBar(t0, t0 + 300_000L, 100m, 106m, 99m, 105.5m, 1m);
            var dupAB = CausalMultiTimeframeAggregator.Aggregate(new[] { dupA, dupB }, CausalTimeframe.M5, CausalTimeframe.M5, t0 + 300_000L, 1.0d);
            var dupBA = CausalMultiTimeframeAggregator.Aggregate(new[] { dupB, dupA }, CausalTimeframe.M5, CausalTimeframe.M5, t0 + 300_000L, 1.0d);
            Check(dupAB.Count == 0 && dupBA.Count == 0, "W6_R2_W5_CONFLICTING_DUPLICATES_FAIL_CLOSED");

            var badCfgRes = MultiFamilyCausalSignalEngine.EvaluateUniverseCandidates(
                new[] { new MultiFamilySymbolSeries("TREND", "fx", CausalTimeframe.M5, trendM5, 1.5d) },
                decisionMs, new MultiFamilySignalConfig { MhTsrFastLookback = -5 });
            Check(badCfgRes.Candidates.Count == 0 && badCfgRes.TotalRawSignals == 0, "W6_R2_W8_INVALID_CONFIG_FAIL_CLOSED");

            var subMinCheck = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                new OpenPositionSnapshot("P-SUB", "EURUSD", 1, 500m, 1000m, 100m, 1.1m, 1.1m, 0m, 0m, 10d, 1m, 1, 0.5d, 2d, 0.1m, 40d, 40d, 50m, 10m, 1, 0m, 1m)));
            Check(!subMinCheck.InputValid, "W6_R2_W17_SUB_MIN_VOLUME_FAIL_CLOSED");
        }
        // Val 7 & Val 8 selftest: Core scale-invariant XIX-A gate, SinglePositionWclCap, DD-Throttle, Calibrator, Adapter, R1-m1, APM anti-churn.
        {
            // 1. Core scale-invariant execution-volume XIX-A gate (300 EUR vs 3,000 EUR parity)
            var subEcon = new ExecutionUnitEconomicsInput(4.0d, 6.0d, 0.0177m, 0.0403m, 2.0m, 1m, 1m, false);
            Check(!CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(subEcon, Wave2ExecutionUnitEconomicsConfig, out var r1) &&
                  r1 == CausalUnitEconomicsGovernance.RejectNormalHurdle,
                "W8_EXEC_XIXA_REJECTS_SUB_ECONOMIC_NORMAL");
            var goodSmall = new ExecutionUnitEconomicsInput(15.0d, 5.0d, 0.15m, 0.05m, 5.0m, 1m, 1m, false);
            var goodLarge = new ExecutionUnitEconomicsInput(15.0d, 5.0d, 1.50m, 0.50m, 50.0m, 10m, 10m, false);
            Check(CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(goodSmall, Wave2ExecutionUnitEconomicsConfig, out _) &&
                  CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(goodLarge, Wave2ExecutionUnitEconomicsConfig, out _),
                "W8_EXEC_XIXA_SCALE_INVARIANT_300_VS_3000");
            var poorWcl = new ExecutionUnitEconomicsInput(15.0d, 5.0d, 0.15m, 0.05m, 25.0m, 1m, 1m, true); // 0.10 / 25 = 0.004 < 0.015
            Check(!CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(poorWcl, Wave2ExecutionUnitEconomicsConfig, out var rWcl) &&
                  rWcl == CausalUnitEconomicsGovernance.RejectNetToWclRatio,
                "W8_EXEC_XIXA_REJECTS_POOR_NET_TO_WCL_RATIO");

            // 1b. Component C & D: SinglePositionWclCap + Progressive DD-Throttle + ACTIVE_EDGE_DEGRADATION fix
            var cap300 = CausalUnitEconomicsGovernance.ComputeSinglePositionWclCapEur(300m, 300m);
            Check(cap300 == 12.0m, "W8_SINGLE_POS_WCL_CAP_DYNAMIC_300");
            // Val 13 moved the DD-throttle defaults to 14% -> 24% (MinWcl 0.70); this legacy Val 8 selftest pins 10% -> 20% (0.50).
            var legacyVal8Dd = new ProgressiveDdThrottleConfig { ThrottleStartDdFraction = 0.10d, ThrottleFullDdFraction = 0.20d, MinWclCapMultiplier = 0.50m };
            var thrLow = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(280m, 300m, legacyVal8Dd);
            var thrMid = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(258m, 300m, legacyVal8Dd); // 14% DD
            var thrHi = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(240m, 300m, legacyVal8Dd);  // 20% DD
            var v13Dd19 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(243m, 300m, Wave2DdThrottleConfig); // 19% DD (Val 13)
            var v13Dd24 = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(228m, 300m, Wave2DdThrottleConfig); // 24% DD (Val 13)
            Check(Wave2DdThrottleConfig.ThrottleStartDdFraction == 0.14d && Wave2DdThrottleConfig.ThrottleFullDdFraction == 0.24d &&
                  Wave2DdThrottleConfig.MinWclCapMultiplier == 0.70m &&
                  Math.Abs((double)v13Dd19.WclCapMultiplier - 0.85d) < 1e-9d && v13Dd24.WclCapMultiplier == 0.70m &&
                  Wave2EdgeCalibratorConfig.DecayLambda == 0.96d && Wave2EdgeCalibratorConfig.UncertaintyZ == 0.25d &&
                  CausalOnlineEdgeCalibrator.IsValidConfig(Wave2EdgeCalibratorConfig),
                "W13_DD_THROTTLE_AND_CALIBRATOR_CONFIG_SELFTEST");
            Check(thrLow.InputValid && !thrLow.IsThrottled && thrLow.WclCapMultiplier == 1.0m &&
                  thrMid.IsThrottled && thrMid.WclCapMultiplier < 1.0m && thrMid.WclCapMultiplier > 0.50m &&
                  thrHi.IsRecoveryMode && thrHi.WclCapMultiplier == 0.50m && thrHi.MinAdapterTrustMultiplier == 0.0d,
                "W8_PROGRESSIVE_DD_THROTTLE_MONOTONE");

            var (resBpsWeak, resEurWeak) = ComputeCausalResidualEdge(1, -1, 0.30d, 20d, 10d, 0.50m, 500m, 0.55d);
            Check(resBpsWeak > 0d && resEurWeak > 0m, "W8_WEAK_OPPOSITE_SIGNAL_DOES_NOT_INVERT_RESIDUAL_EDGE");

            // 1c. Component A & B: Calibrator anti-lookahead + Adapter soft-demote/re-admit + R1-m1
            var w8Cal = new CausalOnlineEdgeCalibrator();
            Check(w8Cal.CalibrateGrossEdgeBps("MH-TSR", "H1", CausalVolatilityRegime.Mid, 25d).CalibratedGrossEdgeBps == 0d,
                "W8_CALIBRATOR_ZERO_PRIOR_AT_N0");
            Check(!w8Cal.ObserveIfMatured(new EdgeCalibrationObservation("MH-TSR", "H1", CausalVolatilityRegime.Mid, 20d, 25d, 2000L), 1000L) &&
                  w8Cal.TotalObserved == 0,
                "W8_CALIBRATOR_ANTI_LOOKAHEAD");
            var w8Adp = new CausalUnitEconomicsAdapter();
            for (var k = 0; k < 15; k++)
                w8Adp.ObserveEpisode(new UnitEconomicsObservation("SYNTH", "MH-TSR", "M15", -8d, 2d, 10d, 1000L + k, true), 2000L);
            Check(w8Adp.EvaluateTuple("SYNTH", "MH-TSR", "M15").IsDemoted, "W8_ADAPTER_SOFT_DEMOTES_NEGATIVE_TUPLE");
            var badR1m1 = new MultiFamilySignalCandidate("SYNTH", MultiFamilyCausalSignalEngine.FamilyMhTsr, CausalTimeframe.H1,
                1, 1.0d, ExpectedGrossEdgeBps: 10d, EstimatedCostBps: 5d, ExpectedNetEdgeBps: 20d,
                EstimatedVolatilityBps: 20d, SuggestedStopDistanceFraction: 0.01d, SuggestedHorizonBars: 6, SuggestedHorizonHours: 6,
                Confidence: 0.6d, DecisionTimeUtcMs: 1_736_121_600_000L);
            Check(!MultiFamilyCausalSignalEngine.PassesUnitEconomicsHurdle(badR1m1), "W8_R1M1_INCONSISTENT_NET_REJECTED");

            // 1d. R2 witnesses in Wave2Eval --selftest: R1-M1 multi-lot cap & R1-m1 overflow/poisoned DdThrottle
            var wclPerUnit = CausalUnitEconomicsGovernance.ComputeExactAllocatorWclPerUnitEur(
                ContinuousRiskConfig.Canonical, "fx", "EURUSD", 1.10m, 0.0050m, 0.0005m, 0.90m, 0.020m, true, 0.0001m, 0.0001m);
            var capUnitsNormal = CausalUnitEconomicsGovernance.ComputeMaxVolumeForWclCap(12.0m, wclPerUnit, 100m, 100m, 100_000m);
            var capUnitsThrottle = CausalUnitEconomicsGovernance.ComputeMaxVolumeForWclCap(12.0m * 0.35m, wclPerUnit, 100m, 100m, 100_000m);
            Check(capUnitsNormal >= 100m && capUnitsNormal * wclPerUnit <= 12.0m &&
                  (capUnitsNormal + 100m) * wclPerUnit > 12.0m &&
                  capUnitsThrottle <= capUnitsNormal && capUnitsThrottle * wclPerUnit <= 12.0m * 0.35m,
                "W8_R2_R1M1_MULTILOT_WCL_CAP_AND_DD_THROTTLE");
            var poisonDd = new ProgressiveDdThrottleResult(0.15d, 0.50m, -100d, -5d, 0d, true, false, InputValid: true);
            Check(!CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(goodSmall with { DdThrottle = poisonDd }, Wave2ExecutionUnitEconomicsConfig, out var rPoison) &&
                  rPoison == CausalUnitEconomicsGovernance.RejectInvalidInput &&
                  !CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(goodSmall, new ExecutionUnitEconomicsConfig { NormalGrossToFrictionMultiple = 1e30d }, out var rOvf) &&
                  rOvf == CausalUnitEconomicsGovernance.RejectInvalidInput,
                "W8_R2_R1m1_OVERFLOW_AND_POISON_DD_THROTTLE_FAIL_CLOSED");

            // 2. MultiFamily XIX-A hurdle
            var weakCand = new MultiFamilySignalCandidate("ETHUSD", MultiFamilyCausalSignalEngine.FamilyMhTsr, CausalTimeframe.M15,
                1, 0.8d, ExpectedGrossEdgeBps: 18d, EstimatedCostBps: 12d, ExpectedNetEdgeBps: 6d,
                EstimatedVolatilityBps: 20d, SuggestedStopDistanceFraction: 0.01d, SuggestedHorizonBars: 6, SuggestedHorizonHours: 2,
                Confidence: 0.35d, DecisionTimeUtcMs: 1_736_121_600_000L);
            var strongCand = weakCand with { ExpectedGrossEdgeBps = 35d, ExpectedNetEdgeBps = 23d };
            Check(!MultiFamilyCausalSignalEngine.PassesUnitEconomicsHurdle(weakCand) &&
                  MultiFamilyCausalSignalEngine.PassesUnitEconomicsHurdle(strongCand),
                "W7_MULTIFAMILY_XIXA_HURDLE_ENFORCED");

            // 3. APM anti-churn: weak reversal & zero residual edge held; rotation < 2x friction held
            var apmPos = new OpenPositionSnapshot("P-W7", "EURUSD", 1, 1000m, 1000m, 100m, 1.1m, 1.1m, 0m, 0m,
                0d, 0m, -1, 0.20d, 2d, 0.10m, 40d, 40d, 50m, 10m, 1, 0m, 0.50m);
            var holdWeakRev = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                apmPos, Config: Wave2AntiChurnApmConfig));
            Check(holdWeakRev.InputValid && holdWeakRev.Action == ActivePositionAction.Hold,
                "W7_APM_ANTI_CHURN_HOLDS_WEAK_REVERSAL_AND_ZERO_RESIDUAL");

            var sub2xCand = new CompetingCandidateSnapshot("XAUUSD", MultiFamilyCausalSignalEngine.FamilyBreakoutVolCompression, "H1", 1,
                ExpectedNetEdgeBps: 30d, ExpectedNetEdgeEur: 1.35m, RequiredMarginEur: 40m, RequiredRiskBudgetEur: 8m,
                RotationRoundTripCostEur: 0.30m, EntryCostBps: 2d);
            // Wave 1A (E329): advEur = 1.35 - 0.50 - 0.10 (close; candidate NET deducted once) = 0.75 < 2.0 * (0.10 + 0.30) = 0.80 -> Hold!
            var holdSub2xRot = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                apmPos with { CurrentSignalDirection = 1, HoldingBars = 4, ExpectedResidualEdgeEur = 0.50m, CurrentExpectedResidualEdgeBps = 5d },
                new[] { sub2xCand }, FreeMarginEur: 0m, FreeRiskBudgetEur: 0m, Config: Wave2AntiChurnApmConfig));
            Check(holdSub2xRot.InputValid && holdSub2xRot.Action == ActivePositionAction.Hold,
                "W7_APM_ANTI_CHURN_BLOCKS_ROTATION_BELOW_2X_FRICTION");
            var rotAbove2x = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(apmPos with { CurrentSignalDirection = 1, HoldingBars = 4, ExpectedResidualEdgeEur = 0.50m, CurrentExpectedResidualEdgeBps = 5d }, new[] { sub2xCand with { ExpectedNetEdgeEur = 1.50m } }, FreeMarginEur: 0m, FreeRiskBudgetEur: 0m, Config: Wave2AntiChurnApmConfig)); // Wave 1A m7: 1.50 - 0.50 - 0.10 = 0.90 >= 0.80 rotates; the double deduction (0.60) would Hold
            Check(rotAbove2x.InputValid && rotAbove2x.Action == ActivePositionAction.Close && rotAbove2x.RotatedToSymbol == "XAUUSD", "W7_APM_ROTATION_SINGLE_DEDUCTION_DISCRIMINATES_M4");
            var t2Held = new CleanSlateExposure("T2E", "EURUSD", "FX_USD", "MH-TSR", CleanSlateExposureKind.Held, 1000m, 1.1000m, 1.0900m, 0.0002m, 0.9m, 0.005m, true, 0.07m, 0m, 40m, 1.1000m); // Wave 1A T2-SHARED scenario (same literals as Mxm.Checks WAVE1A-T2-E2E)
            var t2Budget = NativeContinuousRiskAllocator.ActiveManagementBudgetEur(ContinuousRiskConfig.Canonical, 400m, 450m, new[] { t2Held }, true); // Wave 1A T2-SHARED: Wave2Eval APM budget authority
            Check(t2Budget.UsedRiskEur == 29.05m && t2Budget.FreeMarginEur == 160m && t2Budget.FreeRiskBudgetEur == 46.95m && !t2Budget.FailClosed, "WAVE1A_T2_SHARED_APM_BUDGET_LITERAL_ORACLE");

            // 4. R2-m1: unexecuted active closes abort pending fills fail-closed
            Check(ShouldAbortPendingFillsOnUnexecutedCloses(1, 3) &&
                  !ShouldAbortPendingFillsOnUnexecutedCloses(0, 3) &&
                  !ShouldAbortPendingFillsOnUnexecutedCloses(1, 0),
                "W7_R2_M1_UNEXECUTED_CLOSE_ABORTS_PENDING_FILLS");

            // 5. R2-m2: ReducePartial rescales InitialExpectedEdgeEur and BestUnrealizedNetEur by (1 - ratio)
            var testPos = new Position { InitialExpectedEdgeEur = 2.00m, BestUnrealizedNetEur = 1.20m };
            RescalePositionAfterPartialReduction(testPos, 0.50m);
            Check(testPos.InitialExpectedEdgeEur == 1.00m && testPos.BestUnrealizedNetEur == 0.60m,
                "W7_R2_M2_PARTIAL_REDUCE_RESCALES_EDGE_AND_BEST_UNREALIZED");

            // 6. Val 9: Two-Tier Pre-Allocator Risk Cap + CausalOnlineRlsSignalEngine anti-look-ahead witness.
            var w9Caps300 = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(300m, 300m);
            var w9Caps3000 = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(3000m, 3000m);
            Check(w9Caps300.Valid && w9Caps300.StopRiskCapEur == 13.50m && w9Caps300.StressWclCapEur == 45.00m &&
                  w9Caps3000.Valid && w9Caps3000.StopRiskCapEur == 135.00m && w9Caps3000.StressWclCapEur == 450.00m,
                "W9_TWO_TIER_CAPS_DYNAMIC_SCALE_INVARIANT");

            var fxStopPerUnit = CausalUnitEconomicsGovernance.ComputeExactStopOnlyWclPerUnitEur(
                0.006m, 0.0002m, 1.0m, 0.00003m, 0.00003m, 0.0001m);
            var fxStressPerUnit = CausalUnitEconomicsGovernance.ComputeExactAllocatorWclPerUnitEur(
                ContinuousRiskConfig.Canonical, "fx_eur_usd", "SYNTH_FX", 1.0m, 0.006m, 0.0002m, 1.0m, 0.020m, true, 0.00003m, 0.00003m);
            var (fxMaxU, fxRej) = CausalUnitEconomicsGovernance.ComputeMaxVolumeForTwoTierCaps(
                w9Caps300, fxStopPerUnit, fxStressPerUnit, 1000m, 1000m, 100_000m);
            var postOkFx = CausalUnitEconomicsGovernance.PassesPostAllocatorTwoTierGuard(
                w9Caps300, fxMaxU, fxStopPerUnit, fxMaxU * fxStressPerUnit, out _);
            var postRejectMultiLot = !CausalUnitEconomicsGovernance.PassesPostAllocatorTwoTierGuard(
                w9Caps300, 2000m, fxStopPerUnit, 2000m * fxStressPerUnit, out var postRejReason) &&
                (postRejReason == CausalUnitEconomicsGovernance.RejectTwoTierStopCap ||
                 postRejReason == CausalUnitEconomicsGovernance.RejectTwoTierStressWclCap);
            Check(fxMaxU == 1000m && string.IsNullOrEmpty(fxRej) && postOkFx && postRejectMultiLot,
                "W9_TWO_TIER_FX_MINLOT_ADMITTED_AND_MULTILOT_CAPPED");

            var w9Rls = new CausalOnlineRlsSignalEngine(new CausalOnlineRlsConfig());
            var futureBar = new CausalRlsH1Bar("SYNTH_A", 0L, 2L * Hour, 100m, 101m, 99m, 100.5m, 1.0d, 3.0d);
            var futureOut = w9Rls.OnTimestampClosed(1L * Hour, new[] { futureBar });
            var w9Tele = w9Rls.GetTelemetrySnapshot();
            Check(w9Rls.IsConfigValid && futureOut.Count == 0 && w9Tele.IgnoredFutureUpdates == 1,
                "W9_RLS_IGNORES_FUTURE_BAR_FAIL_CLOSED");

            // 7. Val 10A: CausalFactorDiscoveryEngine read-only observer + B5 privacy + compact JSON (<250 KB) + R1-m1/m2/m3 witnesses.
            var w10Cfd = new CausalFactorDiscoveryEngine();
            w10Cfd.OnTimestampClosed(1L * Hour, new[]
            {
                new CausalFactorDiscoveryBar("SYNTH_FX", PepperstoneSymbolTaxonomy.Classify("EURUSD").AssetClassName, 0L, 2L * Hour, 1.10m, 1.11m, 1.09m, 1.105m, 0.8d, 0.6d, 0.5d)
            }, isEvaluationWindow: true);
            for (var step = 0; step < 300; step++)
            {
                var closeT = (step + 2L) * Hour;
                var pxA = 100m + 0.08m * step + (step % 3 == 0 ? 0.05m : -0.02m);
                var pxB = 50m + 0.02m * step + (step % 2 == 0 ? 0.03m : -0.03m);
                w10Cfd.OnTimestampClosed(closeT, new[]
                {
                    new CausalFactorDiscoveryBar("SYNTH_A", PepperstoneSymbolTaxonomy.Classify("EURUSD").AssetClassName, closeT - Hour, closeT, pxA - 0.02m, pxA + 0.08m, pxA - 0.06m, pxA, 0.8d, 0.5d, 0.5d, new CausalFinancingProfile(0.5d, -1.2d)),
                    new CausalFactorDiscoveryBar("SYNTH_B", PepperstoneSymbolTaxonomy.Classify("XAUUSD").AssetClassName, closeT - Hour, closeT, pxB - 0.01m, pxB + 0.05m, pxB - 0.05m, pxB, 1.5d, 0.5d, 0.5d, new CausalFinancingProfile(-1.0d, 0.4d)),
                }, isEvaluationWindow: step >= 60);
            }
            var w10Rpt = w10Cfd.BuildReport();
            var w10Json = JsonSerializer.Serialize(w10Rpt);
            Check(w10Rpt.ReadOnlyObserver && w10Rpt.B5AggregateOnly && w10Rpt.PairCount == 120 &&
                  w10Rpt.IgnoredFutureBars == 1 && w10Rpt.AssetClassesObserved >= 2 &&
                  w10Rpt.PerAssetClassTopPairs.Count > 0 && w10Json.Length < 250_000 &&
                  !w10Json.Contains("SYNTH_A", StringComparison.Ordinal) &&
                  !w10Json.Contains("SYNTH_B", StringComparison.Ordinal),
                "W10A_CAUSAL_FACTOR_DISCOVERY_B5_COMPACT_OBSERVER");
        }
        // 8. Val 10 Phase B: CausalCompactAlphaSignalEngine (horizons {16,24,48}, fail-closed config, anti-lookahead, weekend swap propagation).
        {
            var w10b = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig());
            var badCfgThrew = false;
            try { _ = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig { LcbZ = -1d }); }
            catch (ArgumentOutOfRangeException) { badCfgThrew = true; }
            var futOut = w10b.OnTimestampClosed(1_736_121_600_000L, new[]
            {
                new CausalRlsH1Bar("SYNTH_X", 1_736_121_600_000L, 1_736_125_200_000L, 100m, 101m, 99m, 100.5m, 1.5d, 2.5d)
            });
            var wkndDays = CausalFinancingCostEstimator.CountEffectiveSwapDays(
                1_736_550_000_000L, 24, DayOfWeek.Wednesday, 21, chargeWeekends: true);
            Check(badCfgThrew &&
                  w10b.HorizonsHours.SequenceEqual(new[] { 12, 24, 48 }) &&
                  futOut.Count == 0 && w10b.GetTelemetrySnapshot().IgnoredFutureUpdates == 1 &&
                  wkndDays == 1,
                "W10B_COMPACT_CAUSAL_ALPHA_SELFTEST");
        }
        // 9. Val 11: Per-AssetClass bidirectional causal alpha, R1-m1 zero-decay on empty/invalid calls,
        //    24h stop anchor, 168h cooldown under negative noise, and adverse-only swap in CausalFactorDiscoveryEngine.
        {
            // Val 12/13 changed defaults; this legacy W11 selftest pins Val 11 estimator/stop parameters (unpooled heads).
            // Val 13: +300 steps for the 241-bar tsmom_10d warmup and a 72h contrarian wave (48h is invisible to tsmom_2d).
            var w11 = new CausalCompactAlphaSignalEngine(new CausalCompactAlphaConfig
            {
                HorizonsHours = new[] { 16, 24, 48 },
                EffectiveTauCycles = 180.0d,
                PriorLambda0 = 20.0d,
                MinAbsCompositeScore = 0.50d,
                MinStopFraction = 0.0020d,
                PoolHorizonsPerAssetClass = false,
                LcbZ = 0.35d,
                MinEffectiveObsForLive = 0.0d,
                StopVolatilityMultiple = 1.25d,
                MaxStopHorizonRefHours = 24,
                MaxStopFraction = 0.0250d,
            });
            double pTrend = 100d, pContr = 100d;
            long trendEmit = 0, contrEmit = 0;
            double stop24 = 0d, stop48 = 0d;
            for (var step = 1; step <= 720; step++)
            {
                var tClose = 1_735_689_600_000L + step * Hour;
                // Persistent wave for EnergyCfd (+beta) vs fast oscillating wave for FxMinorOrCross (-beta)
                var rTrend = 0.0035d * Math.Sin(step * 2.0d * Math.PI / 220.0d) + 0.0004d * Math.Cos(step * 0.7d);
                var rContr = 0.0040d * Math.Sin(step * 2.0d * Math.PI / 72.0d) + 0.0003d * Math.Cos(step * 1.1d);
                pTrend *= (1.0d + rTrend);
                pContr *= (1.0d + rContr);
                var cands = w11.OnTimestampClosed(tClose, new[]
                {
                    new CausalRlsH1Bar("SpotCrude", tClose - Hour, tClose, (decimal)pTrend, (decimal)(pTrend * 1.001d), (decimal)(pTrend * 0.999d), (decimal)pTrend, 1.0d, 2.0d),
                    new CausalRlsH1Bar("EURJPY", tClose - Hour, tClose, (decimal)pContr, (decimal)(pContr * 1.001d), (decimal)(pContr * 0.999d), (decimal)pContr, 0.8d, 1.5d),
                });
                foreach (var c in cands)
                {
                    if (c.Symbol == "SpotCrude") trendEmit++;
                    if (c.Symbol == "EURJPY") contrEmit++;
                    if (c.Symbol == "SpotCrude" && c.HorizonHours == 24) stop24 = c.StopDistanceFraction;
                    if (c.Symbol == "SpotCrude" && c.HorizonHours == 48) stop48 = c.StopDistanceFraction;
                }
            }
            w11.TryGetClassHorizonSlope(PepperstoneAssetClass.EnergyCfd, 24, out var betaEnergy, out _, out var nEnergyBefore);
            w11.TryGetClassHorizonSlope(PepperstoneAssetClass.FxMinorOrCross, 24, out var betaCross, out _, out _);
            // R1-m1: calling with only invalid/future bar must cause ZERO decay on nEnergyBefore.
            w11.OnTimestampClosed(1_735_689_600_000L + 800 * Hour, new[]
            {
                new CausalRlsH1Bar("SpotCrude", 1_735_689_600_000L + 800 * Hour, 1_735_689_600_000L + 801 * Hour, 100m, 101m, 99m, 100m, 1.0d, 2.0d)
            });
            w11.TryGetClassHorizonSlope(PepperstoneAssetClass.EnergyCfd, 24, out _, out _, out var nEnergyAfter);

            // Cooldown 168h fix: continuous negative shadow noise must NOT reset DemotedAtUtcMs.
            var cdAdapter = new CausalUnitEconomicsAdapter(new CausalUnitEconomicsAdapterConfig
            {
                MinObservationsForDemote = 5d,
                DemoteZ = 0.5d,
                DemotedCooldownBarsH1 = 168,
            });
            long demotedAt = 0L;
            for (var i = 1; i <= 10; i++)
            {
                cdAdapter.ObserveEpisode(new UnitEconomicsObservation("SYM", "FAM", "H1", -10d, -8d, 2d, i * Hour, true), i * Hour);
                if (demotedAt == 0L && !cdAdapter.EvaluateTuple("SYM", "FAM", "H1", 0d, i * Hour).Admitted)
                    demotedAt = i * Hour;
            }
            var assessBefore = cdAdapter.EvaluateTuple("SYM", "FAM", "H1", 0d, demotedAt + 100L * Hour);
            // Inject more negative shadow episodes during cooldown
            cdAdapter.ObserveEpisode(new UnitEconomicsObservation("SYM", "FAM", "H1", -10d, -8d, 2d, demotedAt + 150L * Hour, true), demotedAt + 150L * Hour);
            var assessAfter = cdAdapter.EvaluateTuple("SYM", "FAM", "H1", 0d, demotedAt + 168L * Hour);

            var w11Snap = w11.GetTelemetrySnapshot();
            Check(betaEnergy > 0.02d && betaCross < -0.02d &&
                  w11Snap.EmittedTrendCandidates > 0 && w11Snap.EmittedContrarianCandidates > 0 &&
                  trendEmit > 0 && contrEmit > 0 &&
                  Math.Abs(nEnergyAfter - nEnergyBefore) <= 1e-12d &&
                  stop24 > 0d && Math.Abs(stop48 - stop24) <= 1e-12d && stop48 <= 0.0250d + 1e-12d &&
                  !assessBefore.Admitted && assessAfter.Admitted && assessAfter.ReasonCode == "ADMIT_ADAPTER_COOLDOWN_PROBE",
                "W11_PER_ASSET_CLASS_BIDIRECTIONAL_SELFTEST");
        }

        // Val 12: generic pre-shadow margin feasibility + AssetClass:FamilyId calibrator key isolation.
        {
            var feas300 = IsShadowMarginFeasible(16.134m, 10m, 300m);   // 161.34 EUR > 150 EUR -> infeasible
            var feas3000 = IsShadowMarginFeasible(16.134m, 10m, 3000m); // 161.34 EUR <= 1500 EUR -> feasible
            var feasEdge = IsShadowMarginFeasible(15m, 10m, 300m);      // exactly 50% -> feasible
            var feasLow = IsShadowMarginFeasible(3.0m, 10m, 300m);
            Check(!feas300 && feas3000 && feasEdge && feasLow &&
                  !IsShadowMarginFeasible(1m, 1m, 0m) && !IsShadowMarginFeasible(1m, 1m, -5m) &&
                  !IsShadowMarginFeasible(-1m, 1m, 300m) && !IsShadowMarginFeasible(0m, 1m, 300m) && !IsShadowMarginFeasible(1m, 0m, 300m) &&
                  !IsShadowMarginFeasible(decimal.MaxValue, 2m, 300m),
                "W12_PRE_SHADOW_MARGIN_FILTER_DYNAMIC_EQUITY");

            var keyFx = CalibratorFamilyKey("fx", CausalCompactAlphaSignalEngine.FamilyCompactAlpha);
            var keyMetal = CalibratorFamilyKey("metal", CausalCompactAlphaSignalEngine.FamilyCompactAlpha);
            var calIso = new CausalOnlineEdgeCalibrator();
            var calFresh = new CausalOnlineEdgeCalibrator();
            for (var k = 0; k < 60; k++)
                calIso.ObserveIfMatured(new EdgeCalibrationObservation(keyMetal, "H24", CausalVolatilityRegime.Mid, 20d, -30d, 1000L + k), 5000L);
            var estFxIso = calIso.CalibrateGrossEdgeBps(keyFx, "H24", CausalVolatilityRegime.Mid, 20d);
            var estFxFresh = calFresh.CalibrateGrossEdgeBps(keyFx, "H24", CausalVolatilityRegime.Mid, 20d);
            var estMetal = calIso.CalibrateGrossEdgeBps(keyMetal, "H24", CausalVolatilityRegime.Mid, 20d);
            var estMetalH48 = calIso.CalibrateGrossEdgeBps(keyMetal, "H48", CausalVolatilityRegime.Mid, 20d);
            Check(keyFx == "fx:" + CausalCompactAlphaSignalEngine.FamilyCompactAlpha && keyFx != keyMetal &&
                  estFxIso.Equals(estFxFresh) &&
                  estMetalH48.Equals(estFxFresh) &&
                  !estMetal.Equals(estFxFresh),
                "W12_CALIBRATOR_ASSETCLASS_FAMILY_KEY_ISOLATION");

            var ueAd = new CausalUnitEconomicsAdapter();
            Check(!ueAd.ObserveEpisode(new UnitEconomicsObservation("S", "F", "H24", 1d, 1d, 0d, 0L, true, OverlapHorizonBars: 0), 1L) &&
                  ueAd.ObserveEpisode(new UnitEconomicsObservation("S", "F", "H24", 1d, 1d, 0d, 0L, true, OverlapHorizonBars: 24), 1L) &&
                  Math.Abs(ueAd.EvaluateTuple("S", "F", "H24", 0d, 1L).EffectiveObservations - 1d / 24d) < 1e-15d &&
                  CausalCompactAlphaSignalEngine.TimeframeForHorizon(12) == "H12",
                "W12_OVERLAP_HORIZON_PROPAGATION_SELFTEST");

            // Track A PR-A2 (A5) selftest witnesses: single native executive authority + universe partition + AUTO-01 restart
            // (full Core == Replay == Cloud cross-surface suite in tests/Mxm.Checks/TrackAPrA2ExecutiveParityChecks.cs).
            {
                var paCfg = new UniversePartitionConfig();
                var paEcon = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal)
                {
                    ["CHEAP"] = new("CHEAP", 10m, 1m),
                    ["MID"] = new("MID", 50m, 10m),
                    ["RICH"] = new("RICH", 500m, 100m),
                };
                string PaExec(decimal e) => string.Join(",", UniversePartition.Compute(e, paEcon.Keys, paEcon, paCfg).ExecutableUniverse);
                Check(PaExec(150m) == "CHEAP" && PaExec(300m) == "CHEAP,MID" && PaExec(10000m) == "CHEAP,MID,RICH" &&
                      PaExec(0m) == "" && UniversePartition.Compute(150m, paEcon.Keys, paEcon, paCfg).InformationalUniverse.Count == 3,
                    "TRACKA_A5_UNIVERSE_PARTITION_DYNAMIC_EQUITY_FAIL_CLOSED");
                var paSig = new CausalCompactAlphaConfig { MinAbsCompositeScore = 0.05d, LcbZ = 0d, MinEffectiveObsForLive = 5d };
                var paHistory = new List<(long, IReadOnlyList<CausalRlsH1Bar>)>();
                ulong paState = 0x2545F4914F6CDD1DUL;
                decimal paPx = 1.1000m;
                for (var s = 0; s < 480; s++)
                {
                    paState = paState * 6364136223846793005UL + 1442695040888963407UL;
                    var noise = (decimal)(((paState >> 11) / (double)(1UL << 53)) - 0.5d) * 0.004m;
                    var open = paPx;
                    paPx = decimal.Round(open * (1m + ((s / 120) % 2 == 0 ? 0.00025m : -0.00025m) + noise), 6);
                    var bar = ExecutiveBarAdapter.FromQuote("EURUSD", (s + 1) * Hour, paPx - 0.00005m, paPx + 0.00005m,
                        Math.Max(open, paPx) * 1.0008m, Math.Min(open, paPx) * 0.9992m, open, 2.0d)!.Value;
                    paHistory.Add(((s + 1) * Hour, new[] { bar }));
                }
                var paEq = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal) { ["EURUSD"] = new("EURUSD", 3m, 1m) };
                List<ExecutiveDecisionSet> PaRun(IExecutiveAuthority a, int from)
                {
                    var o = new List<ExecutiveDecisionSet>();
                    for (var s = from; s < paHistory.Count; s++)
                        o.Add(a.Decide(new ExecutiveSnapshot(paHistory[s].Item1, paHistory[s].Item2, 300m, paEq)));
                    return o;
                }
                var paFull = PaRun(new NativeExecutiveAuthority(paSig), 0);
                var paRebuilt = NativeExecutiveAuthority.ReconstructFromHistory(paHistory.Take(300), paSig);
                Check(paFull.Sum(x => x.Decisions.Count) > 0 &&
                      NativeExecutiveAuthority.ComputeDecisionDigest(paFull.Skip(300)) == NativeExecutiveAuthority.ComputeDecisionDigest(PaRun(paRebuilt, 300)) &&
                      NativeExecutiveAuthority.ComputeDecisionDigest(paFull) == NativeExecutiveAuthority.ComputeDecisionDigest(PaRun(new NativeExecutiveAuthority(paSig), 0)),
                    "TRACKA_A5_EXECUTIVE_AUTHORITY_DIGEST_DETERMINISTIC_AND_AUTO01_RESTART_PARITY");
                Check(typeof(NativeBrokerContractCosts).GetMethods().Count(m => m.Name == nameof(NativeBrokerContractCosts.ObservedDailySwapEur)) == 1,
                    "TRACKA_R1M4_NO_IMPLICIT_PER_CHARGE_SWAP_ROUNDING_OVERLOAD");
            }

            // Track A PR-A1 selftest witnesses (wave2eval wiring; full suite in tests/Mxm.Checks/TrackAPrA1SurgicalCorrectnessChecks.cs).
            Check(!Wave2ShadowCalibratorFeedPolicy.FeedMidToMidShadowIntoEdgeCalibrator &&
                  !Wave2ShadowCalibratorFeedPolicy.ShouldFeedEdgeCalibrator(isMidToMidShadowEpisode: true) &&
                  Wave2ShadowCalibratorFeedPolicy.ShouldFeedEdgeCalibrator(isMidToMidShadowEpisode: false),
                "TRACKA_A1BIS_SHADOW_CALIBRATOR_FEED_DECOUPLED_BY_DEFAULT");
            Check(CalibratorPredictionScale.UncalibratedGrossPredictionBps(-12.5d) == 12.5d &&
                  double.IsNaN(CalibratorPredictionScale.UncalibratedGrossPredictionBps(double.NaN)) &&
                  TrackACostAccounting.ExpectedRoundTripCostPerUnitEur(0.0001m, 1m, 0m, 0m, 0m, 0m, 1m, 0.0002m) == 0.0003m,
                "TRACKA_A1_GROSS_SCALE_AND_STOP_TAIL_IN_EXPECTED_COST");
            var ddSelf = new DualContinuousDrawdownTracker(100m);
            ddSelf.Observe(100m, 90m); ddSelf.Observe(95m, 80m);
            Check(ddSelf.Peak == 100m && ddSelf.MaxDdExact == 0.05m && ddSelf.MaxDdEnvelope == 0.20m && ddSelf.InvariantViolations == 0,
                "TRACKA_A4_DUAL_DD_PEAK_ON_EXACT_PATH");
            var prSelf = new Position { Units = 4m, SigmaEurAtEntry = 10m, InitialExpectedEdgeEur = 2m, BestUnrealizedNetEur = 1m };
            RescalePositionAfterPartialReduction(prSelf, 0.25m);
            Check(prSelf.SigmaEurAtEntry == 2.5m && prSelf.InitialExpectedEdgeEur == 0.5m && prSelf.BestUnrealizedNetEur == 0.25m,
                "TRACKA_R2_R1M2_SIGMA_EUR_SCALES_ON_PARTIAL_REDUCTION");

            // Track C EXP-C1 selftest witnesses (Arm 0 bit-exact parity + O(1) rv_M5_H1_ratio fail-closed).
            {
                var m5Self = new List<CausalOhlcvBar>();
                decimal pxM5 = 100m;
                for (var k = 0; k < 15; k++)
                {
                    var nxt = pxM5 * (k % 2 == 0 ? 1.001m : 0.9992m);
                    m5Self.Add(new CausalOhlcvBar(k * M5, (k + 1) * M5, pxM5, Math.Max(pxM5, nxt), Math.Min(pxM5, nxt), nxt, 1m));
                    pxM5 = nxt;
                }
                var rvOk = CausalMacroMicroSignalEngine.ComputeCausalM5ToH1RealizedVolRatio(m5Self, 15 * M5, 0.003d);
                var rvNan = CausalMacroMicroSignalEngine.ComputeCausalM5ToH1RealizedVolRatio(m5Self, 15 * M5, double.NaN);
                var rvShort = CausalMacroMicroSignalEngine.ComputeCausalM5ToH1RealizedVolRatio(m5Self.Take(10).ToList(), 15 * M5, 0.003d);
                Check(double.IsFinite(rvOk) && rvOk > 0d && double.IsNaN(rvNan) && double.IsNaN(rvShort),
                    "TRACKC_EXPC1_RV_M5_H1_RATIO_CAUSAL_O1_AND_FAIL_CLOSED");
            }
        }
        {
            // R1-M2 witness: unknown / empty / whitespace / non-string / null signalEngineMode is rejected fail-closed;
            // only a completely absent key defaults to CompactAlpha.
            static string ModeOutcome(string json)
            {
                using var d = JsonDocument.Parse(json);
                try { return ParseSignalEngineMode(d.RootElement).ToString(); }
                catch (Wave2Failure f) { return f.Message; }
            }
            var badCases = new[]
            {
                "{\"signalEngineMode\":\"BOGUS_UNKNOWN_MODE_999\"}",
                "{\"signalEngineMode\":\"\"}",
                "{\"signalEngineMode\":\"   \"}",
                "{\"signalEngineMode\":123}",
                "{\"signalEngineMode\":null}",
                "{\"signalEngineMode\":true}",
                "{\"signalEngineMode\":[\"Arm1\"]}",
            };
            Check(badCases.All(c => ModeOutcome(c) == "INVALID_SIGNAL_ENGINE_MODE"),
                "TRACKC_EXPC1_R1M2_INVALID_SIGNAL_ENGINE_MODE_FAIL_CLOSED");
            Check(ModeOutcome("{\"initialCapitalEur\":300}") == nameof(SignalEngineMode.CompactAlpha) &&
                  ModeOutcome("{\"signalEngineMode\":\"Arm3\"}") == nameof(SignalEngineMode.MacroMicroArm3Combined) &&
                  ModeOutcome("{\"signalEngineMode\":\"CompactAlpha\"}") == nameof(SignalEngineMode.CompactAlpha),
                "TRACKC_EXPC1_R1M2_ABSENT_KEY_DEFAULTS_COMPACT_ALPHA_VALID_MODES_PARSE");
            // Track C EXP-C2 selftest witnesses: mode parsing + causal M5 snapshot anti-lookahead/fail-closed + Arm 0 parity
            Check(ModeOutcome("{\"signalEngineMode\":\"IntradayArm1Breakout\"}") == nameof(SignalEngineMode.IntradayArm1Breakout) &&
                  ModeOutcome("{\"signalEngineMode\":\"IntradayArm2RegimeSwitch\"}") == nameof(SignalEngineMode.IntradayArm2RegimeSwitch) &&
                  ModeOutcome("{\"signalEngineMode\":\"IntradayArm3FullM5Cadence\"}") == nameof(SignalEngineMode.IntradayArm3FullM5Cadence) &&
                  ModeOutcome("{\"signalEngineMode\":\"IntradayBreakout\"}") == nameof(SignalEngineMode.IntradayArm1Breakout) &&
                  ModeOutcome("{\"signalEngineMode\":\"IntradayRegimeSwitch\"}") == nameof(SignalEngineMode.IntradayArm2RegimeSwitch) &&
                  ModeOutcome("{\"signalEngineMode\":\"IntradayFullM5Cadence\"}") == nameof(SignalEngineMode.IntradayArm3FullM5Cadence) &&
                  ModeOutcome("{\"signalEngineMode\":\"IntradayArm99Unknown\"}") == "INVALID_SIGNAL_ENGINE_MODE",
                "TRACKC_EXPC2_SIGNAL_ENGINE_MODE_PARSE_AND_FAIL_CLOSED");
            {
                var m5Exp = new List<CausalOhlcvBar>();
                decimal p = 100m;
                for (int k = 0; k < 60; k++)
                {
                    var nxt = p * (1m + 0.0008m + (k % 3 == 0 ? 0.0003m : -0.0001m));
                    var hi = Math.Max(p, nxt) * 1.0005m;
                    var lo = Math.Min(p, nxt) * 0.9995m;
                    m5Exp.Add(new CausalOhlcvBar(k * M5, (k + 1) * M5, p, hi, lo, nxt, 1m));
                    p = nxt;
                }
                long tCut = 55L * M5;
                var snap1 = CausalIntradayStructureSignalEngine.ComputeCausalM5Snapshot(m5Exp, tCut);
                var m5MutatedFuture = new List<CausalOhlcvBar>(m5Exp);
                m5MutatedFuture[57] = new CausalOhlcvBar(57 * M5, 58 * M5, 999m, 1200m, 500m, 1100m, 1m);
                var snap2 = CausalIntradayStructureSignalEngine.ComputeCausalM5Snapshot(m5MutatedFuture, tCut);
                var snapShort = CausalIntradayStructureSignalEngine.ComputeCausalM5Snapshot(m5Exp.Take(40).ToList(), tCut);
                Check(snap1.HasValue && snap1.Value.IsValid && snap2.HasValue && snap1.Value == snap2.Value && !snapShort.HasValue,
                    "TRACKC_EXPC2_M5_SNAPSHOT_ANTI_LOOKAHEAD_AND_FAIL_CLOSED");
            }
            // Track C EXP-C3 selftest witnesses:
            // (a) ParseSignalEngineMode for all 3 C3 arms + fail-closed invalid modes
            Check(ModeOutcome("{\"signalEngineMode\":\"IntradayC3TrendM30\"}") == nameof(SignalEngineMode.IntradayC3TrendM30) &&
                  ModeOutcome("{\"signalEngineMode\":\"IntradayC3TrendM15\"}") == nameof(SignalEngineMode.IntradayC3TrendM15) &&
                  ModeOutcome("{\"signalEngineMode\":\"IntradayC3TrendM15Cooldown\"}") == nameof(SignalEngineMode.IntradayC3TrendM15Cooldown) &&
                  ModeOutcome("{\"signalEngineMode\":\"C3Arm1\"}") == nameof(SignalEngineMode.IntradayC3TrendM30) &&
                  ModeOutcome("{\"signalEngineMode\":\"C3Arm2\"}") == nameof(SignalEngineMode.IntradayC3TrendM15) &&
                  ModeOutcome("{\"signalEngineMode\":\"C3Arm3\"}") == nameof(SignalEngineMode.IntradayC3TrendM15Cooldown) &&
                  ModeOutcome("{\"signalEngineMode\":\"IntradayC3Unknown\"}") == "INVALID_SIGNAL_ENGINE_MODE",
                "TRACKC_EXPC3_SIGNAL_ENGINE_MODE_PARSE_AND_FAIL_CLOSED");
            // (b) Clean accounting fix: PARTIAL_ACTIVE_REDUCE excluded from HARD21 count (0 double counting),
            //     included in eligibleNetProfitEur / eligibleGrossProfitEur / eligibleProfitFactor,
            //     while fullExitOnlyNetEur reports full-exit-only Net EUR and END_OF_WINDOW remains excluded.
            {
                const long mon1 = 1_736_121_600_000L; // 2025-01-06T00:00:00Z
                var c3Mix = new List<ClosedCycle>();
                // Position P0 has a profitable PARTIAL_ACTIVE_REDUCE (+20.39m) followed by residual STOP (-12.64m)
                c3Mix.Add(new ClosedCycle { Id = "P0", Symbol = "SpotCrude", ExitMs = mon1 + 2 * Hour, ExitReason = CleanSlateActivePositionManager.ExitReasonPartialActiveReduce, GrossMidEur = 21.00m, NetEur = 20.39m });
                c3Mix.Add(new ClosedCycle { Id = "P0", Symbol = "SpotCrude", ExitMs = mon1 + 5 * Hour, ExitReason = "STOP", GrossMidEur = -12.00m, NetEur = -12.64m });
                // Plus 20 more regular HORIZON wins (+1.00m each) so week 1 has exactly 21 complete round trips (NOT 22!)
                for (var i = 1; i <= 20; i++)
                    c3Mix.Add(new ClosedCycle { Id = $"P{i}", Symbol = "EURUSD", ExitMs = mon1 + (i + 5) * Hour, ExitReason = "HORIZON", GrossMidEur = 1.20m, NetEur = 1.00m });
                // Plus 1 synthetic END_OF_WINDOW gain (+50m) that MUST remain excluded from both HARD21 and economic PnL
                c3Mix.Add(new ClosedCycle { Id = "P_EOW", Symbol = "EURUSD", ExitMs = mon1 + 3 * Day, ExitReason = "END_OF_WINDOW", GrossMidEur = 51m, NetEur = 50m });
                var w1Bars = new List<long>();
                for (var d = 0; d < 5; d++) w1Bars.Add(mon1 + d * Day + 12 * Hour);
                var c3Sum = BuildCleanSlateFitnessSummary(c3Mix, 300m, 0.05m, 0.05m,
                    evaluationStartUtcMs: mon1, evaluationEndUtcMs: mon1 + 7 * Day,
                    observedBarTimestampsUtcMs: w1Bars);
                Check((int)c3Sum["completeRoundTrips"]! == 21 &&
                      (int)c3Sum["hard21EligibleTrades"]! == 21 &&
                      (int)c3Sum["partialReductionCount"]! == 1 &&
                      (decimal)c3Sum["partialReductionNetEur"]! == 20.39m &&
                      (decimal)c3Sum["fullExitOnlyNetEur"]! == 7.36m &&
                      (decimal)c3Sum["eligibleNetProfitEur"]! == 27.75m &&
                      (decimal)c3Sum["eligibleGrossProfitEur"]! == 33.00m &&
                      (int)c3Sum["excludedTerminalTrades"]! == 1 &&
                      (int)c3Sum["winningTrades"]! == 21 &&
                      (int)c3Sum["losingTrades"]! == 0 &&
                      (bool)c3Sum["hard21AllEligibleWeeksMet"]! &&
                      (bool)c3Sum["searchEligible"]!,
                    "TRACKC_EXPC3_PARTIAL_ACTIVE_REDUCE_ACCOUNTING_FIX_ZERO_DOUBLE_COUNT");
            }
            // (c) Fx(asset) generic triangulation for HK50 (HKD -> EUR) via USDHKD+EURUSD or direct EURHKD, ZERO hardcoding
            {
                var qTriang = new Dictionary<string, (long At, decimal Bid, decimal Ask)>(StringComparer.Ordinal)
                {
                    ["USDHKD"] = (1000L, 7.7700m, 7.7800m),
                    ["EURUSD"] = (1000L, 1.0800m, 1.0810m),
                };
                var fxTri = ResolveFxToEur("HKD", qTriang);
                var qDirect = new Dictionary<string, (long At, decimal Bid, decimal Ask)>(StringComparer.Ordinal)
                {
                    ["EURHKD"] = (1000L, 8.3900m, 8.4100m),
                };
                var fxDir = ResolveFxToEur("HKD", qDirect);
                var fxMissing = ResolveFxToEur("HKD", new Dictionary<string, (long, decimal, decimal)>(StringComparer.Ordinal));
                Check(fxTri is not null && fxTri.CreditToEur > 0m && fxTri.DebitToEur >= fxTri.CreditToEur &&
                      fxTri.RouteSymbols.SequenceEqual(new[] { "HKD->USD", "USD->EUR" }) &&
                      fxDir is not null && fxDir.CreditToEur > 0m && fxDir.DebitToEur >= fxDir.CreditToEur &&
                      fxDir.RouteSymbols.SequenceEqual(new[] { "HKD->EUR" }) &&
                      fxMissing is null,
                    "TRACKC_EXPC3_FX_HK50_HKD_TO_EUR_AUTOMATIC_NO_HARDCODING");
            }
            // (d) R1-M1 (W-CS-10) regression: P_OPEN with already-settled PARTIAL_ACTIVE_REDUCE (+15) + residual
            //     END_OF_WINDOW (+1), plus P_DONE (+5), with openPositionIds = ["P_OPEN"].
            //     Verifies exact parity between BuildCleanSlateFitnessSummary and cycles.csv economic_eligible.
            {
                const long mon1 = 1_736_121_600_000L; // 2025-01-06T00:00:00Z
                var r1m1Mix = new List<ClosedCycle>
                {
                    new() { Id = "P_OPEN", Symbol = "SpotCrude", Horizon = 4, Direction = 1, Units = 1m, EntryMs = mon1 + Hour, ExitMs = mon1 + 2 * Hour, ExitReason = CleanSlateActivePositionManager.ExitReasonPartialActiveReduce, GrossMidEur = 15.5m, NetEur = 15m },
                    new() { Id = "P_OPEN", Symbol = "SpotCrude", Horizon = 4, Direction = 1, Units = 1m, EntryMs = mon1 + Hour, ExitMs = mon1 + 6 * Hour, ExitReason = "END_OF_WINDOW", GrossMidEur = 1.2m, NetEur = 1m },
                    new() { Id = "P_DONE", Symbol = "EURUSD", Horizon = 4, Direction = 1, Units = 1m, EntryMs = mon1 + Hour, ExitMs = mon1 + 5 * Hour, ExitReason = "HORIZON", GrossMidEur = 5.4m, NetEur = 5m },
                };
                var w1Bars = new List<long>();
                for (var d = 0; d < 5; d++) w1Bars.Add(mon1 + d * Day + 12 * Hour);
                var r1m1Sum = BuildCleanSlateFitnessSummary(
                    r1m1Mix, 300m, 0.05m, 0.05m,
                    evaluationStartUtcMs: mon1, evaluationEndUtcMs: mon1 + 7 * Day,
                    observedBarTimestampsUtcMs: w1Bars,
                    openPositionIds: new[] { "P_OPEN" });

                var tmpDir = Path.Combine(Path.GetTempPath(), "mxm_w2_r1m1_" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(tmpDir);
                decimal csvEconNet = 0m;
                bool csvPartialFlag = false, csvDoneFlag = false, csvEowFlag = true;
                try
                {
                    WriteLedgers(tmpDir, r1m1Mix, new SortedDictionary<long, (decimal Close, decimal AdverseMin)>());
                    var csvLines = File.ReadAllLines(Path.Combine(tmpDir, "cycles.csv"));
                    var hdr = csvLines[0].Split(',');
                    int idxId = Array.IndexOf(hdr, "id");
                    int idxReason = Array.IndexOf(hdr, "exit_reason");
                    int idxNet = Array.IndexOf(hdr, "net_eur");
                    int idxEcon = Array.IndexOf(hdr, "economic_eligible");
                    for (int li = 1; li < csvLines.Length; li++)
                    {
                        var cols = csvLines[li].Split(',');
                        var id = cols[idxId];
                        var reason = cols[idxReason];
                        var netVal = decimal.Parse(cols[idxNet], Inv);
                        bool econElig = cols[idxEcon] == "1";
                        if (econElig) csvEconNet += netVal;
                        if (id == "P_OPEN" && reason == CleanSlateActivePositionManager.ExitReasonPartialActiveReduce) csvPartialFlag = econElig;
                        if (id == "P_OPEN" && reason == "END_OF_WINDOW") csvEowFlag = econElig;
                        if (id == "P_DONE" && reason == "HORIZON") csvDoneFlag = econElig;
                    }
                }
                finally
                {
                    try { Directory.Delete(tmpDir, recursive: true); } catch { }
                }

                Check((decimal)r1m1Sum["eligibleNetProfitEur"]! == 20m &&
                      (int)r1m1Sum["partialReductionCount"]! == 1 &&
                      (decimal)r1m1Sum["partialReductionNetEur"]! == 15m &&
                      (decimal)r1m1Sum["fullExitOnlyNetEur"]! == 5m &&
                      (int)r1m1Sum["completeRoundTrips"]! == 1 &&
                      (int)r1m1Sum["hard21EligibleTrades"]! == 1 &&
                      csvEconNet == 20m &&
                      csvEconNet == (decimal)r1m1Sum["eligibleNetProfitEur"]! &&
                      csvPartialFlag && csvDoneFlag && !csvEowFlag,
                    "TRACKC_EXPC3_R1M1_WCS10_OPEN_RESIDUAL_PARTIAL_REDUCE_CYCLES_CSV_PARITY");
            }
        }
        ExpAbFlags.SelfTest(Check); // EXP-AB behavioural selftest (IA-1287-m6)
        Wave1BCalibratorFlags.SelfTest(Check); // Wave 1B (RC-1) T5 wiring witnesses under the real Wave2 configuration (lambda 0.96)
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
            return Run(opt["h1"], opt["m5"], opt["terms"], opt["config"], opt["out"], opt.GetValueOrDefault("gaps"),
                opt.GetValueOrDefault("exp-q1-attribution"));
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

    private static int Run(string h1Path, string m5Path, string termsPath, string configPath, string outDir, string? gapsPath,
        string? expQ1AttributionDir = null)
    {
        Directory.CreateDirectory(outDir);
        // EXP-Q1: passive observer only (null unless --exp-q1-attribution is given). Never read back by the engine.
        var q1 = ExpQ1PassiveRecorder.TryCreate(expQ1AttributionDir);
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
        var signalEngineMode = ParseSignalEngineMode(cfg);
        bool isMacroMicroSignalMode = signalEngineMode is SignalEngineMode.MacroMicroArm1MacroDir
            or SignalEngineMode.MacroMicroArm2RvRatio
            or SignalEngineMode.MacroMicroArm3Combined;
        bool isIntradaySignalMode = signalEngineMode is SignalEngineMode.IntradayArm1Breakout
            or SignalEngineMode.IntradayArm2RegimeSwitch
            or SignalEngineMode.IntradayArm3FullM5Cadence
            or SignalEngineMode.IntradayC3TrendM30
            or SignalEngineMode.IntradayC3TrendM15
            or SignalEngineMode.IntradayC3TrendM15Cooldown;
        bool isExecutiveSignalMode = signalEngineMode == SignalEngineMode.CompactAlpha
            || isMacroMicroSignalMode
            || isIntradaySignalMode;
        if (initialCapital != NativeContinuousRiskAllocator.InitialCapitalEur && !nonCanonical)
            throw new Wave2Failure("NON_CANONICAL_INITIAL_CAPITAL_REFUSED");
        if (slippageBps < 0m) throw new Wave2Failure("NON_CANONICAL_NEGATIVE_SLIPPAGE_REFUSED");

        var h1 = LoadH1(h1Path);
        var m5 = LoadM5(m5Path);
        if (h1.Count == 0) throw new Wave2Failure("INPUT_NO_H1_BARS");
        var firstMs = h1.Min(b => b.OpenMs);
        var terms = LoadTerms(termsPath, projectTariff, firstMs);
        var expQ1Arms = ExpQ1ArmFlags.Parse(cfg, terms.Keys); // EXP-Q1 arms C'/D: opt-in, exact identity when absent
        var r1Flags = RemediationR1Flags.Parse(cfg); // R1 remediation: opt-in complete-cycle calibration feed, exact identity when absent
        var w1bFlags = Wave1BCalibratorFlags.Parse(cfg); // Wave 1B (RC-1): opt-in causal calibrator convergence, exact identity when absent
        var d2Flags = RemediationD2Flags.Parse(cfg); // D2 remediation: opt-in realizable rejected-candidate calibration feed, exact identity when absent
        var s1Flags = ExpS1Flags.Parse(cfg); // EXP-S1: opt-in passive realizable attribution, exact identity when absent
        var c1Flags = ExpC1Flags.Parse(cfg); // EXP-C1 constraint cleanup: opt-in, exact identity when absent
        var abFlags = ExpAbFlags.Parse(cfg); // EXP-AB 2x2: opt-in Track A exit / Track B engine / passive telemetry, exact identity when absent
        abFlags.ApplyV5ClassMap(terms); // EXP-AB+C1 V5 Factor U: ex-ante class / factor for the unknown-class Dev supplement symbols (identity unless V5 is on)
        var ed60 = ExpEd60Forensic.Parse(cfg); // ED60 forensic causal telemetry: opt-in, exact identity when absent (decision-neutral observer)
        var w2aObs = Wave2APassiveObserverFlags.Parse(cfg, tradeFromMs); // Wave 2A (RC-2 A): opt-in passive multi-engine / multi-horizon observer, exact identity when absent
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
        decimal minEquity = initialCapital, maxEquity = initialCapital, maxFavorableEquity = initialCapital, maxDdAbs = 0m;
        decimal balancePeak = initialCapital, maxBalanceDdFraction = 0m;
        long maxDdAt = 0;
        int ddBreachEvents = 0; bool inBreach = false;
        var dualDd = new DualContinuousDrawdownTracker(initialCapital); // Track A PR-A1 (A4)
        var pendingCloseBook = new PendingCloseBook(); // Track A PR-A1 (A2)
        int apmExecutedCloses = 0, apmExecutedReduces = 0, apmExecutedRotations = 0;
        var shadowCalibratorFeedPolicy = Wave2ShadowCalibratorFeedPolicy; // Track A PR-A1 (A1-bis)
        long shadowCalibratorFeedSkipped = 0, shadowCalibratorFeedAccepted = 0;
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

        NativeOriginalFxRate? Fx(string asset) => ResolveFxToEur(asset, latest);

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

        void MarkEquity(long at, decimal adverse, decimal close, decimal favorable)
        {
            // Track A PR-A1 (A4): dual continuous DD. Peak ONLY on the exact simultaneous M5 close path (DD_A); never
            // inflated by non-simultaneous favorable extremes. Reported/gated DD is the conservative envelope DD_B.
            var (_, ddEnvelope) = dualDd.Observe(close, adverse);
            peakEquity = dualDd.Peak;
            allocator.ObserveEquity(close);
            var dd = ddEnvelope;
            if (dd > maxDdFraction) { maxDdFraction = dd; maxDdAt = at; maxDdEquity = adverse; maxDdPeak = peakEquity; }
            if (dd >= 0.30m) { if (!inBreach) { ddBreachEvents++; inBreach = true; } } else inBreach = false;
            if (peakEquity - adverse > maxDdAbs) maxDdAbs = peakEquity - adverse;
            if (adverse < minEquity) minEquity = adverse;
            if (close > maxEquity) maxEquity = close;
            if (favorable > maxFavorableEquity) maxFavorableEquity = favorable;
            var dayKey = at / Day;
            equityDaily[dayKey] = equityDaily.TryGetValue(dayKey, out var prev) ? (close, Math.Min(prev.AdverseMin, adverse)) : (close, adverse);
            monthlyEquity[DateTimeOffset.FromUnixTimeMilliseconds(at).UtcDateTime.ToString("yyyy-MM", Inv)] = close;
        }

        var edgeCalibrator = new CausalOnlineEdgeCalibrator(Wave2EdgeCalibratorConfig);
        edgeCalibrator = w1bFlags.Calibrator(edgeCalibrator, Wave2EdgeCalibratorConfig); // Wave 1B: single shrink + causal idle decay when on; identity when off
        var unitEconAdapter = new CausalUnitEconomicsAdapter();
        abFlags.AttachSymbolAdapter(unitEconAdapter); // EXP-AB+C1 V4 Factor P: persistent-evidence cooldown probe on the per-symbol adapter (no-op unless V4 P / V4 telemetry is on)
        var ewmaLongRangeFracBySymbol = new Dictionary<string, double>(StringComparer.Ordinal);
        var ewmaRangeFracBySymbol = new Dictionary<string, double>(StringComparer.Ordinal);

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
            if (cash > balancePeak) balancePeak = cash;
            var balDd = balancePeak > 0m ? (balancePeak - cash) / balancePeak : 1m;
            if (balDd > maxBalanceDdFraction) maxBalanceDdFraction = balDd;
            var net = execGross - exitComm - exitSlip + p.SwapEur - p.EntryCommissionEur - p.EntrySlippageEur;
            closed.Add(new ClosedCycle
            {
                Id = p.Id, Symbol = p.Symbol, Horizon = p.Horizon, Direction = p.Direction, Units = p.Units,
                EntryMs = p.EntryMs, ExitMs = at, EntryExec = p.EntryExec, ExitExec = exitExec, EntryMid = p.EntryMid, ExitMid = exitMid,
                ExitReason = reason, GrossMidEur = grossMid, SpreadCostEur = entrySpread + exitSpread,
                CommissionEur = p.EntryCommissionEur + exitComm, SwapEur = p.SwapEur, SlippageEur = p.EntrySlippageEur + exitSlip,
                NetEur = net, ScoreLb = p.ScoreLb,
                FamilyId = p.FamilyId, // ED60: entry family on the closed leg (passive; FLOOR_GUARD UNKNOWN fix)
            });
            closedIr.Add((at, CleanSlateFamilyCircuitBreaker.RealizedNetIr(net, p.SigmaEurAtEntry))); // Wave 1A: single Core breaker unit (NET / σ)
            if (CleanSlateFitnessEvaluator.IsHard21EligibleExitReason(reason))
            {
                var notionalCloseEur = p.Units * p.EntryMid * FxOrFail(t.Contract.QuoteAsset).DebitToEur;
                if (notionalCloseEur > 0m)
                {
                    var realGrossBps = (double)(grossMid / notionalCloseEur * 10_000m);
                    var realNetBps = (double)(net / notionalCloseEur * 10_000m);
                    var realCostBps = Math.Max(0d, realGrossBps - realNetBps);
                    (realGrossBps, realNetBps, realCostBps) = r1Flags.Apply(p, grossMid, net, FxOrFail(t.Contract.QuoteAsset).DebitToEur, realGrossBps, realNetBps, realCostBps);
                    var shortVol = ewmaRangeFracBySymbol.GetValueOrDefault(p.Symbol, 0d);
                    var longVol = ewmaLongRangeFracBySymbol.GetValueOrDefault(p.Symbol, shortVol);
                    var volRatio = longVol > 1e-9d ? shortVol / longVol : 1.0d;
                    var volReg = edgeCalibrator.ClassifyVolatilityRegime(volRatio);
                    volReg = w1bFlags.AlignRegime(p, volReg); // Wave 1B: credit the entry-decision regime, not the close-time regime; identity when off
                    // Track A PR-A1 (A1): train on the SAME uncalibrated gross scale (|MuHatBps|) seen at inference, never NET.
                    var predGrossBps = p.InitialPredictedGrossBps;
                    if (!w1bFlags.ObservationVetoed(r1Flags)) // Wave 1B (F4): fail-closed, no calibrator observation without entry regime or valid complete cycle; identity when off
                    edgeCalibrator.ObserveIfMatured(new EdgeCalibrationObservation(
                        CalibratorFamilyKey(t.AssetClass, p.FamilyId), p.Timeframe, volReg, predGrossBps, realGrossBps, at), at);
                    unitEconAdapter.ObserveEpisode(new UnitEconomicsObservation(
                        p.Symbol, p.FamilyId, p.Timeframe, realNetBps, realGrossBps, realCostBps, at, IsShadowEpisode: false,
                        OverlapHorizonBars: 1), at);
                    abFlags.ObserveClassEpisode(t.AssetClass, new UnitEconomicsObservation(p.Symbol, p.FamilyId, p.Timeframe, realNetBps, realGrossBps, realCostBps, at, IsShadowEpisode: false, OverlapHorizonBars: 1), at); // EXP-AB+C1 V3 Factor A: same observation into the class x family x horizon pool (no-op unless V3 A / V3 telemetry is on)
                }
            }
            positions.Remove(p);
            pendingCloseBook.Cancel(p.Id); // A2: a stop/horizon/FloorGuard exit before the planned fill supersedes it
            if (reason.StartsWith("STOP", StringComparison.Ordinal)) stopExits++;
            if (reason == "STOP_GAP") gapStopExits++;
            if (reason == "HORIZON") horizonExits++;
        }

        void ReducePartial(Position p, decimal closeUnits, decimal exitExec, decimal spread, long at, string reason)
        {
            if (closeUnits <= 0m || closeUnits >= p.Units) return;
            var t = terms[p.Symbol];
            if (spread < 0m) spread = 0m;
            var ratio = closeUnits / p.Units;
            var entryCommPart = p.EntryCommissionEur * ratio;
            var entrySlipPart = p.EntrySlippageEur * ratio;
            var swapPart = p.SwapEur * ratio;
            var exitMid = p.Direction > 0 ? exitExec + spread / 2m : exitExec - spread / 2m;
            var gq = p.Direction * (exitExec - p.EntryExec) * closeUnits;
            var rate = PnlRate(t, gq);
            var execGross = gq * rate;
            var grossMid = p.Direction * (exitMid - p.EntryMid) * closeUnits * rate;
            var entrySpread = p.Direction * (p.EntryExec - p.EntryMid) * closeUnits * rate;
            var exitSpread = p.Direction * (exitMid - exitExec) * closeUnits * rate;
            decimal bid = p.Direction > 0 ? exitExec : Math.Max(exitExec - spread, exitExec / 2m);
            decimal ask = p.Direction > 0 ? exitExec + spread : exitExec;
            var exitComm = Commission(t, closeUnits, bid, ask, p.Direction < 0, at);
            var exitSlip = slippageBps / 10_000m * exitExec * closeUnits * FxOrFail(t.Contract.QuoteAsset).DebitToEur;
            cash += execGross - exitComm - exitSlip;
            if (cash > balancePeak) balancePeak = cash;
            var balDd = balancePeak > 0m ? (balancePeak - cash) / balancePeak : 1m;
            if (balDd > maxBalanceDdFraction) maxBalanceDdFraction = balDd;
            var net = execGross - exitComm - exitSlip + swapPart - entryCommPart - entrySlipPart;
            closed.Add(new ClosedCycle
            {
                Id = p.Id, Symbol = p.Symbol, Horizon = p.Horizon, Direction = p.Direction, Units = closeUnits,
                EntryMs = p.EntryMs, ExitMs = at, EntryExec = p.EntryExec, ExitExec = exitExec, EntryMid = p.EntryMid, ExitMid = exitMid,
                ExitReason = reason, GrossMidEur = grossMid, SpreadCostEur = entrySpread + exitSpread,
                CommissionEur = entryCommPart + exitComm, SwapEur = swapPart, SlippageEur = entrySlipPart + exitSlip,
                NetEur = net, ScoreLb = p.ScoreLb,
                FamilyId = p.FamilyId, // ED60: entry family on the closed leg (passive; FLOOR_GUARD UNKNOWN fix)
            });
            RemediationR1Flags.RecordPartial(p, grossMid); // R1: passive bookkeeping, no output effect
            p.Units -= closeUnits;
            p.MarginEur = t.MarginPerUnitEur * p.Units;
            p.EntryCommissionEur -= entryCommPart;
            p.EntrySlippageEur -= entrySlipPart;
            p.SwapEur -= swapPart;
            p.RealizedSoFarEur += net;
            RescalePositionAfterPartialReduction(p, 1m - ratio);
        }

        CleanSlateExposure Exposure(Position p, decimal refPx, long at)
        {
            var t = terms[p.Symbol];
            var fx = FxOrFail(t.Contract.QuoteAsset);
            return new CleanSlateExposure(p.Id, p.Symbol, t.Factor, "MH-TSR", CleanSlateExposureKind.Held, p.Units,
                refPx, p.StopPrice, p.SlipReserve, fx.DebitToEur, p.GapQ99, p.CanCross,
                Commission(t, p.Units, refPx, refPx, p.Direction < 0, at), 0m, p.MarginEur, refPx, p.StopDistance > 0m ? p.StopDistance : null); // FloorGuard varianta A (DIRECTOR ask-w6svy7): distanta initiala de stop
        }

        void ProcessM5Window(long fromExclusive, long toInclusive, Action<long, Dictionary<string, M5Bar>, decimal>? onSubHourCadenceClosed = null)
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
                // Track A PR-A1 (A4): preStopAdvSum — simultaneous adverse mark of the FULL book captured BEFORE any
                // Step 0/1/3 removal, so positions stopped/closed inside this bar still enter the DD_B envelope.
                decimal preStopAdvSum = 0m, preStopPendingCosts = 0m;
                foreach (var p in positions)
                {
                    if (c <= p.EntryMs) { preStopPendingCosts += p.EntryCommissionEur + p.EntrySlippageEur; continue; }
                    if (fresh.TryGetValue(p.Symbol, out var abar) && abar.OpenMs >= p.EntryMs)
                        preStopAdvSum += p.Direction > 0 ? Liquidation(p, abar.BidL, Math.Max(abar.BidL, abar.AskL), c) : Liquidation(p, Math.Min(abar.BidH, abar.AskH), abar.AskH, c);
                    else if (lastM5.TryGetValue(p.Symbol, out var albar)) preStopAdvSum += Liquidation(p, albar.BidC, albar.AskC, c);
                    else { var aq = lastH1[p.Symbol]; preStopAdvSum += Liquidation(p, aq.BidC, aq.AskC, c); }
                }
                var preStopAdverseEquity = cash + preStopPendingCosts + preStopAdvSum;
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
                // 1b) Track A PR-A1 (A2): PendingClose / ReducePartial fill on the first executable bar with OpenMs >= due.
                //     Until this point the position kept margin, risk, direction, marking, stop, FloorGuard and swap.
                foreach (var p in positions.ToList())
                {
                    if (!fresh.TryGetValue(p.Symbol, out var pbx) || pbx.AskO < pbx.BidO || pbx.BidO <= 0m) continue;
                    var po = pendingCloseBook.TakeIfDue(p.Id, pbx.OpenMs);
                    if (po is null) continue;
                    var pfill = NextOpenFill(p.Direction, pbx, entry: false);
                    var pspread = pbx.AskO - pbx.BidO;
                    if (!po.IsPartial)
                    {
                        Close(p, pfill, pspread, pbx.OpenMs, po.Reason);
                        apmExecutedCloses++;
                        if (po.Reason == CleanSlateActivePositionManager.ExitReasonOpportunityRotation) apmExecutedRotations++;
                    }
                    else if (po.CloseUnits < p.Units)
                    {
                        ReducePartial(p, po.CloseUnits, pfill, pspread, pbx.OpenMs, po.Reason);
                        apmExecutedReduces++;
                    }
                }
                // 2) swap charges inside (c - M5, c], canonical Core model
                foreach (var p in positions)
                {
                    var t = terms[p.Symbol];
                    if (c <= p.EntryMs) continue;
                    var swapFrom = Math.Max(c - M5, p.EntryMs);
                    var swap = NativeBrokerContractCosts.ObservedDailySwapEur(t.Contract, swapFrom, c, p.Direction, p.Units,
                        t.AccountSwapFree, t.AccountType, t.MoneyDigits, t.PriceDigits,
                        _ => new NativeObservedRolloverQuote(latest.TryGetValue(p.Symbol, out var q) ? q.Bid : null, Fx(t.Contract.QuoteAsset)),
                        p.EntryMs, SwapAccrualRounding.ExactFractional) ?? throw new Wave2Failure("INPUT_SWAP_UNPRICEABLE_AT_RUNTIME");
                    if (swap != 0m) { p.SwapEur += swap; cash += swap; }
                }
                // 2.5) Track A PR-A1 (A4): the former preStopFavSum peak inflation (non-simultaneous MFE) is removed; the
                //      peak is maintained exclusively on the exact simultaneous path (DD_A) inside MarkEquity.
                // 3) pessimistic stops (M1)
                foreach (var p in positions.ToList())
                {
                    if (!fresh.TryGetValue(p.Symbol, out var bar) || bar.OpenMs + M5 <= p.EntryMs) continue;
                    if (StopTriggered(p.Direction, p.StopPrice, bar))
                    {
                        var fill = StopFill(p.Direction, p.StopPrice, p.SlipReserve, bar);
                        var gap = bar.OpenMs > p.EntryMs && StopIsGap(p.Direction, p.StopPrice, bar);
                        var stopBeyondEur = p.Direction * (p.StopPrice - fill) * p.Units * FxOrFail(terms[p.Symbol].Contract.QuoteAsset).DebitToEur;
                        stopFillWorseThanStopEur += stopBeyondEur;
                        var stopNotionalEur = p.Units * p.EntryMid * FxOrFail(terms[p.Symbol].Contract.QuoteAsset).DebitToEur;
                        if (stopBeyondEur > 0m && stopNotionalEur > 0m)
                        {
                            var stopTailBps = (double)(stopBeyondEur / stopNotionalEur * 10_000m);
                            edgeCalibrator.ObserveStopTailIfMatured(p.Symbol, stopTailBps, c, c);
                        }
                        Close(p, fill, Math.Max(bar.AskO - bar.BidO, bar.AskC - bar.BidC), c, gap ? "STOP_GAP" : "STOP");
                    }
                }
                // 4) the bar is now closed and known: update causal quotes, then mark
                foreach (var kv in fresh) { lastM5[kv.Key] = kv.Value; Observe(kv.Key, c, kv.Value.BidC, kv.Value.AskC); }
                decimal adverseSum = 0m, closeSum = 0m, favorableSum = 0m, pendingEntryCosts = 0m;
                foreach (var p in positions)
                {
                    // R1-M1 (W-M1): NEVER mark a position before its EntryMs (c <= p.EntryMs).
                    // Add back its Phase-B deducted entry commission/slippage so cash is not dipped pre-entry.
                    if (c <= p.EntryMs)
                    {
                        pendingEntryCosts += p.EntryCommissionEur + p.EntrySlippageEur;
                        continue;
                    }
                    // R1-M1: use intrabar extremes (BidH/BidL/AskH/AskL) ONLY on a FRESH bar with bar.OpenMs >= p.EntryMs.
                    // For closed/non-fresh symbols, mark all three (adverse, close, favorable) at last known BidC/AskC.
                    if (fresh.TryGetValue(p.Symbol, out var fbar) && fbar.OpenMs >= p.EntryMs)
                    {
                        adverseSum += p.Direction > 0 ? Liquidation(p, fbar.BidL, Math.Max(fbar.BidL, fbar.AskL), c) : Liquidation(p, Math.Min(fbar.BidH, fbar.AskH), fbar.AskH, c);
                        closeSum += Liquidation(p, fbar.BidC, fbar.AskC, c);
                        // MC-30 ObserveIntrabarFloatingPeak=true: Long MFE at BidH, Short MFE at AskL (liquidation mark incl. exit costs).
                        favorableSum += p.Direction > 0 ? Liquidation(p, fbar.BidH, Math.Max(fbar.BidH, fbar.AskH), c) : Liquidation(p, Math.Min(fbar.BidL, fbar.AskL), fbar.AskL, c);
                    }
                    else if (lastM5.TryGetValue(p.Symbol, out var lbar))
                    {
                        var liq = Liquidation(p, lbar.BidC, lbar.AskC, c);
                        adverseSum += liq; closeSum += liq; favorableSum += liq;
                    }
                    else
                    {
                        var q = lastH1[p.Symbol];
                        var liq = Liquidation(p, q.BidC, q.AskC, c);
                        adverseSum += liq; closeSum += liq; favorableSum += liq;
                    }
                }
                var effectiveCash = cash + pendingEntryCosts;
                var eqClose = effectiveCash + closeSum;
                var eqAdverse = Math.Min(Math.Min(eqClose, effectiveCash + adverseSum), preStopAdverseEquity);
                var eqFavorable = Math.Max(eqClose, effectiveCash + favorableSum);
                MarkEquity(c, eqAdverse, eqClose, eqFavorable);
                // 5) continuous floor guard on the adverse mark; only positions already open at c (c > p.EntryMs)
                var activePositions = positions.Where(p => c > p.EntryMs).ToList();
                if (activePositions.Count > 0)
                {
                    var book = activePositions.Select(p =>
                    {
                        var bar = lastM5.GetValueOrDefault(p.Symbol);
                        var refPx = bar is null ? (p.Direction > 0 ? lastH1[p.Symbol].BidC : lastH1[p.Symbol].AskC) : (p.Direction > 0 ? bar.BidC : bar.AskC);
                        return Exposure(p, refPx, c);
                    }).ToList();
                    var toClose = allocator.FloorGuard(eqAdverse, book);
                    if (toClose.Count > 0)
                    {
                        floorGuardEvents++;
                        abFlags.ObserveFloorGuard(c, eqAdverse, allocator, book, toClose, id => { var q = positions.FirstOrDefault(x => x.Id == id); return (q?.Symbol ?? "PENDING_OR_UNKNOWN", q is not null && !fresh.ContainsKey(q.Symbol)); }); // EXP-AB+C1 V1/V2: passive FloorGuard context (no-op unless V1/V2 telemetry is on)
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
                if (onSubHourCadenceClosed is not null && c < toInclusive && fresh.Count > 0)
                    onSubHourCadenceClosed(c, fresh, eqClose);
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
        var shadowReplay = new ShadowCounterfactualReplay(new ShadowReplayConfig { MaxPendingEpisodes = 2048 });
        var compactAlphaConfig = new CausalCompactAlphaConfig();
        CausalMacroMicroConfig? macroMicroConfig = isMacroMicroSignalMode
            ? CausalMacroMicroConfig.ForSignalEngineMode(signalEngineMode, compactAlphaConfig)
            : null;
        CausalIntradayStructureConfig? intradayConfig = isIntradaySignalMode
            ? CausalIntradayStructureConfig.ForSignalEngineMode(signalEngineMode, compactAlphaConfig)
            : null;
        // Track A PR-A2 (A5) + Track C EXP-C1/EXP-C2: Wave2Eval consumes the single native executive authority (same contract as Replay/Cloud).
        var nativeExecutiveAuthority = new NativeExecutiveAuthority(compactAlphaConfig, new UniversePartitionConfig(), macroMicroConfig, intradayConfig, c1Flags.Enabled);
        IExecutiveAuthority executiveAuthority = nativeExecutiveAuthority;
        using var executiveDigest = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        long executiveDecisionSets = 0, executiveAdmits = 0, executiveNotExecutableRejects = 0, subHourCadenceSteps = 0;
        int executiveLastInformational = 0, executiveLastExecutable = 0;
        var rlsEngine = new CausalOnlineRlsSignalEngine(new CausalOnlineRlsConfig());
        var factorDiscovery = new CausalFactorDiscoveryEngine();
        int val8SinglePosWclCapRejects = 0, val8LiquiditySpreadRejects = 0, val8FrictionToVolRejects = 0, val8AdapterSoftDemoteRejects = 0;
        int val9TwoTierStopCapRejects = 0, val9TwoTierStressCapRejects = 0;
        int val8DdThrottleSteps = 0, val8DdRecoverySteps = 0;
        decimal val8MinWclCapMultiplierObserved = 1.0m;
        long h1StepIndex = 0;
        int shadowEnqueuedCount = 0;
        int shadowMarginInfeasibleSkipped = 0;
        int shadowMaturedCount = 0;
        int shadowPositiveNetCount = 0;
        double shadowNetBpsSum = 0d;
        var h1BarCountBySymbol = symbols.ToDictionary(s => s, _ => 0, StringComparer.Ordinal);
        var lastFinancingBySymbol = new Dictionary<string, CausalFinancingProfile>(StringComparer.Ordinal);
        var lastStopDistBySymbol = new Dictionary<string, double>(StringComparer.Ordinal);
        DynamicUniverseSelectionResult? dynamicUniverseAtTradeStart = null;
        // R1-M4: Active in-loop SEM-M6 (MultiFamilyCausalSignalEngine) & SEM-M1 (CleanSlateActivePositionManager) state.
        const int MfMaxWindowM5Bars = 1440; // ~5 days of M5 bars -> full causal coverage for M15/M30/H1/H4
        var m5CausalIdxBySymbol = symbols.ToDictionary(s => s, _ => 0, StringComparer.Ordinal);
        var m5CausalBufBySymbol = symbols.ToDictionary(s => s, _ => new List<CausalOhlcvBar>(MfMaxWindowM5Bars + 32), StringComparer.Ordinal);
        const int H1VolWindowBars = 24;
        var h1PrevMidBySymbol = new Dictionary<string, double>(StringComparer.Ordinal);
        var h1RetBufBySymbol = symbols.ToDictionary(s => s, _ => new Queue<double>(H1VolWindowBars + 2), StringComparer.Ordinal);
        int mfStepsEvaluated = 0, mfTotalRawSignals = 0, mfAdmittedSignals = 0, mfRejectedCostSignals = 0;
        var mfCountsByFamily = new Dictionary<string, int>(StringComparer.Ordinal);
        var mfCountsByTimeframe = new Dictionary<string, int>(StringComparer.Ordinal);
        var entriesByFamily = new Dictionary<string, int>(StringComparer.Ordinal);
        var entriesByTimeframe = new Dictionary<string, int>(StringComparer.Ordinal);
        int apmEvaluations = 0, apmHoldDecisions = 0, apmCloseDecisions = 0, apmReduceDecisions = 0, apmRotationDecisions = 0;

        decimal ResolveMinCommissionPerSideEur(SymbolTerms st, NativeOriginalFxRate fxq)
        {
            var c = st.Contract;
            if (c.PreciseMinimumWire <= 0L) return 0m;
            var rawMin = c.PreciseMinimumWire / 100_000_000m;
            if (c.MinimumCommissionType == 1)
            {
                var asset = string.IsNullOrWhiteSpace(c.MinimumCommissionAsset) ? "USD" : c.MinimumCommissionAsset;
                var fxm = asset == "EUR" ? 1m : (Fx(asset)?.DebitToEur ?? fxq.DebitToEur);
                return rawMin * fxm;
            }
            if (c.MinimumCommissionType == 2) return rawMin * fxq.DebitToEur;
            return 0m;
        }

        DynamicUniverseSelectionResult EvaluateDynamicUniverseAt(long asOfMs, decimal eqEur, decimal pkEur, decimal usedMarginEur)
        {
            var freeMarginEur = Math.Max(0m, Math.Min(eqEur, eqEur - usedMarginEur));
            var accountState = new DynamicUniverseAccountState(eqEur, Math.Max(pkEur, eqEur), Math.Max(0m, usedMarginEur), freeMarginEur, asOfMs);
            var specs = new List<DynamicUniverseSymbolSpec>(symbols.Count);
            foreach (var sym in symbols)
            {
                if (!lastH1.TryGetValue(sym, out var hb)) continue;
                var st = terms[sym];
                var fxq = Fx(st.Contract.QuoteAsset);
                if (fxq is null || hb.MidC <= 0m || hb.AskC < hb.BidC || hb.BidC <= 0m) continue;
                var eurPerUnitPerPrice = fxq.DebitToEur;
                var minU = st.Contract.MinimumUnits;
                var notionalMinU = minU * hb.MidC * eurPerUnitPerPrice;
                var marginMinU = st.MarginPerUnitEur * minU;
                var effLev = marginMinU > 0m ? Math.Max(1m, notionalMinU / marginMinU) : 1m;
                // R1-M3: derive real MinimumCommissionPerSideEur from contract terms and proportional CommissionPerSidePerUnitEur.
                var minCommPerSide = ResolveMinCommissionPerSideEur(st, fxq);
                var propUnits = minCommPerSide > 0m ? Math.Min(st.Contract.MaximumUnits, Math.Max(minU, minU * 100m)) : minU;
                var commPerUnit = propUnits > 0m ? Commission(st, propUnits, hb.BidC, hb.AskC, true, asOfMs) / propUnits : 0m;
                var fin = lastFinancingBySymbol.TryGetValue(sym, out var lf)
                    ? lf
                    : new CausalFinancingProfile(0d, 0d, DayOfWeek.Wednesday, 21, false, asOfMs);
                // R1-M3 (W-M3a): real market-open check (quote within 1h of asOfMs) prevents false REJECT_STALE_QUOTE on closed FX while Crypto trades 24/7.
                var quoteCloseMs = hb.OpenMs + Hour;
                var quoteAgeMs = asOfMs - quoteCloseMs;
                var isMarketOpen = quoteAgeMs >= 0L && quoteAgeMs <= Hour;
                // R1-M3 (W-M3b): causal realized stop distance from MhTsr signal or EWMA H1 bar range (never hardcoded 0.01d).
                var causalStopFrac = lastStopDistBySymbol.TryGetValue(sym, out var sigStop) && double.IsFinite(sigStop) && sigStop > 0d
                    ? Math.Clamp(sigStop, 0.0005d, 0.05d)
                    : (ewmaRangeFracBySymbol.TryGetValue(sym, out var er) && double.IsFinite(er) && er > 0d
                        ? Math.Clamp(3.0d * er, 0.0005d, 0.02d)
                        : 0.002d);
                var canCross = CanCross(gaps[sym], asOfMs, st.AssetClass);
                var effectiveGapQ99 = canCross ? GapQ99(gaps[sym], st.AssetClass) : 0m;
                specs.Add(new DynamicUniverseSymbolSpec(
                    Symbol: sym,
                    AssetClass: MapPepperstoneAssetClass(sym, st.AssetClass),
                    Factor: st.Factor,
                    Bid: hb.BidC,
                    Ask: hb.AskC,
                    EurPerUnitPerPrice: eurPerUnitPerPrice,
                    MinVolumeUnits: minU,
                    VolumeStepUnits: st.Contract.VolumeStepUnits,
                    MaxVolumeUnits: st.Contract.MaximumUnits,
                    CommissionPerSidePerUnitEur: commPerUnit,
                    MinimumCommissionPerSideEur: minCommPerSide,
                    PnlConversionFeeRate: Math.Max(0m, Math.Min(0.99m, st.Contract.PnlConversionFeeBps / 10_000m)),
                    AccountPreciseLeverage: effLev,
                    DynamicLeverageTiers: st.DynamicLeverageTiers,
                    FinancingProfile: fin,
                    UsesCanonicalDailySwapSchedule: st.Exclusion is null,
                    CanCrossClose: canCross,
                    MarketIsOpened: isMarketOpen,
                    ValidHistoryBars: h1BarCountBySymbol.GetValueOrDefault(sym),
                    LastQuoteTimestampUtcMs: quoteCloseMs,
                    StopDistanceFraction: causalStopFrac,
                    AdverseSlippageBps: (double)slippageBps,
                    GapFractionQ99: effectiveGapQ99,
                    ExpectedGrossEdgeBps: 0d,
                    CandidateDirection: 0,
                    HorizonHours: 24));
            }
            // R1-M3 (W-M3b): align MaxRiskPerPositionFraction (0.14m = 50% of 28% DD headroom) with NativeContinuousRiskAllocator.
            var dynCfg = new DynamicUniverseEligibilityConfig
            {
                MaxRiskPerPositionFraction = 0.14m,
                RequirePositiveExpectedNetEdge = false,
                RequireCanCrossClose = false,
                RequireCanonicalDailySwapSchedule = true,
                MinValidHistoryBars = 120,
            };
            return DynamicUniverseEligibilityEngine.Evaluate(accountState, specs, dynCfg, crossMarket);
        }

        Action<long, Dictionary<string, M5Bar>, decimal>? subHourCadenceHandler = null;
        if (intradayConfig is not null && intradayConfig.UsesSubHourCadence)
        {
            long cadenceMs = intradayConfig.SubHourCadenceMinutes * 60_000L;
            subHourCadenceHandler = (long subCloseMs, Dictionary<string, M5Bar> freshM5, decimal subEqClose) =>
            {
                if (subCloseMs % cadenceMs != 0L) return;
                var subBatch = new List<CausalRlsH1Bar>(freshM5.Count);
                var subEconomics = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal);
                foreach (var sym in freshM5.Keys.OrderBy(s => s, StringComparer.Ordinal))
                {
                    if (!terms.TryGetValue(sym, out var stSub) || stSub.Exclusion is not null) continue;
                    var mb = freshM5[sym];
                    if (mb.BidC <= 0m || mb.AskC < mb.BidC) continue;
                    var fxSub = Fx(stSub.Contract.QuoteAsset);
                    if (fxSub is null) continue;
                    if (!m5.TryGetValue(sym, out var rawM5Sym)) continue;
                    var m5Buf = m5CausalBufBySymbol[sym];
                    var m5Idx = m5CausalIdxBySymbol[sym];
                    while (m5Idx < rawM5Sym.Count && rawM5Sym[m5Idx].OpenMs + M5 <= subCloseMs)
                    {
                        var conv = TryConvertM5Bar(rawM5Sym[m5Idx]);
                        if (conv.HasValue) m5Buf.Add(conv.Value);
                        m5Idx++;
                    }
                    m5CausalIdxBySymbol[sym] = m5Idx;
                    if (m5Buf.Count > MfMaxWindowM5Bars)
                        m5Buf.RemoveRange(0, m5Buf.Count - MfMaxWindowM5Bars);
                    var subSnap = CausalIntradayStructureSignalEngine.ComputeCausalM5Snapshot(m5Buf, subCloseMs);
                    if (!subSnap.HasValue) continue;
                    var midSub = (mb.BidC + mb.AskC) / 2m;
                    var openMidSub = (mb.BidO + mb.AskO) / 2m;
                    var highMidSub = (mb.BidH + mb.AskH) / 2m;
                    var lowMidSub = (mb.BidL + mb.AskL) / 2m;
                    if (midSub <= 0m || openMidSub <= 0m || lowMidSub <= 0m || highMidSub < lowMidSub) continue;
                    var spreadBpsSub = (double)((mb.AskC - mb.BidC) / midSub * 10_000m);
                    var minUSub = stSub.Contract.MinimumUnits;
                    var commPerUnitSub = minUSub > 0m ? Commission(stSub, minUSub, mb.BidC, mb.AskC, true, subCloseMs) / minUSub : 0m;
                    var commBpsSub = midSub * fxSub.DebitToEur > 0m ? (double)(2m * commPerUnitSub / (midSub * fxSub.DebitToEur) * 10_000m) : 0d;
                    var costSub = Math.Max(0d, FiniteOrZero(spreadBpsSub)) + Math.Max(0d, FiniteOrZero(commBpsSub)) + (double)(2m * slippageBps);
                    CausalFinancingProfile? finSub = lastFinancingBySymbol.TryGetValue(sym, out var lfs) ? lfs : null;
                    subBatch.Add(new CausalRlsH1Bar(
                        sym, mb.OpenMs, subCloseMs, openMidSub, highMidSub, lowMidSub, midSub,
                        Math.Max(0d, FiniteOrZero(spreadBpsSub)), Math.Max(0d, FiniteOrZero(costSub)), finSub, double.NaN, subSnap));
                    subEconomics[sym] = ExecutiveInstrumentEconomics.FromQuote(
                        sym, mb.BidC, mb.AskC, fxSub.DebitToEur, minUSub, stSub.MarginPerUnitEur,
                        commPerUnitSub, commPerUnitSub, 0m, GapQ99(gaps[sym], stSub.AssetClass), executiveAuthority.WorstStopFraction);
                    c1Flags.AddInputs(sym, mb.BidC, mb.AskC, fxSub.DebitToEur, minUSub, stSub.MarginPerUnitEur, commPerUnitSub, stSub.AssetClass, subCloseMs, slippageBps / 10_000m * midSub); // EXP-C1: identity when off
                }
                if (subBatch.Count == 0) return;
                subHourCadenceSteps++;
                var subOpen = positions.Select(p => (p.Symbol, p.Horizon)).Distinct().OrderBy(x => x.Symbol, StringComparer.Ordinal).ThenBy(x => x.Horizon).ToList();
                var subSet = executiveAuthority.Decide(c1Flags.Snapshot(new ExecutiveSnapshot(subCloseMs, subBatch, subEqClose, subEconomics, subOpen), Math.Max(peakEquity, subEqClose), positions.Sum(p => p.MarginEur)));
                executiveDigest.AppendData(System.Text.Encoding.UTF8.GetBytes(NativeExecutiveAuthority.CanonicalLine(subSet) + "\n"));
                executiveDecisionSets++;
                executiveLastInformational = subSet.Partition.InformationalUniverse.Count;
                executiveLastExecutable = subSet.Partition.ExecutableUniverse.Count;
                foreach (var ed in subSet.Decisions)
                {
                    q1?.Executive("SUB", ed);
                    if (ed.Action == NativeExecutiveAuthority.ActionAdmit) executiveAdmits++;
                    else if (ed.Reason.StartsWith(NativeExecutiveAuthority.ReasonNotExecutable, StringComparison.Ordinal)) executiveNotExecutableRejects++;
                }
                if (subCloseMs < tradeFromMs || subSet.ExecutableSignals.Count == 0) return;

                signalsSeen += subSet.ExecutableSignals.Count;
                signalsPositive += subSet.ExecutableSignals.Count(s => s.ScoreLowerBound > 0d && s.Direction != 0);
                signalsMature += subSet.ExecutableSignals.Count;
                mfStepsEvaluated++;
                mfTotalRawSignals += subSet.ExecutableSignals.Count;
                foreach (var rs in subSet.ExecutableSignals)
                {
                    mfCountsByFamily[rs.FamilyId] = mfCountsByFamily.GetValueOrDefault(rs.FamilyId) + 1;
                    mfCountsByTimeframe[rs.Timeframe] = mfCountsByTimeframe.GetValueOrDefault(rs.Timeframe) + 1;
                }

                var subEffectivePeak = Math.Max(peakEquity, subEqClose);
                var subDdThrottle = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(subEqClose, subEffectivePeak, Wave2DdThrottleConfig);
                var subTwoTierCaps = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(subEqClose, subEffectivePeak, wclCapMultiplier: subDdThrottle.WclCapMultiplier);
                subTwoTierCaps = c1Flags.UnifiedCaps(subTwoTierCaps, subEqClose, subEffectivePeak, subDdThrottle.WclCapMultiplier); // EXP-C1: identity when off
                var subBreaker = CleanSlateFamilyCircuitBreaker.Evaluate(subCloseMs, closedIr);
                var subUsedMargin = positions.Sum(p => p.MarginEur);
                var subDecisionBook = positions.Select(p =>
                {
                    var qm = freshM5.TryGetValue(p.Symbol, out var fm) ? fm : lastM5.GetValueOrDefault(p.Symbol);
                    var refPx = qm is not null ? (p.Direction > 0 ? qm.BidC : qm.AskC) : (p.Direction > 0 ? lastH1[p.Symbol].BidC : lastH1[p.Symbol].AskC);
                    return Exposure(p, refPx, subCloseMs);
                }).ToList();
                var subActiveDirs = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var p in positions) subActiveDirs[p.Symbol] = p.Direction > 0 ? 1 : -1;
                var subPendingSH = new HashSet<(string Symbol, int Horizon)>();

                foreach (var rs in subSet.ExecutableSignals.OrderByDescending(x => x.ScoreLowerBound).ThenBy(x => x.Symbol, StringComparer.Ordinal))
                {
                    void CountSub(string reason) { decisions[reason] = decisions.GetValueOrDefault(reason) + 1; q1?.Decision("SUB", subCloseMs, rs.Symbol, rs.HorizonHours, rs.Direction, reason); }
                    q1?.Opportunity("SUB", subCloseMs, rs.Symbol, rs.HorizonHours, rs.Direction, rs.FamilyId, rs.Timeframe, rs.PredictedGrossEdgeBps, rs.ScoreLowerBound);
                    if (rs.Direction == 0 || rs.EdgeLcbBps <= 0d || rs.StopDistanceFraction <= 0d) continue;
                    if (expQ1Arms.IsInformationalOnly(rs.Symbol)) { expQ1Arms.InformationalOnlyRejects++; CountSub(ExpQ1ArmFlags.RejectInformationalOnly); continue; }
                    if (!freshM5.TryGetValue(rs.Symbol, out var mb)) { CountSub("SKIP_NO_FRESH_QUOTE"); continue; }
                    var tSub = terms[rs.Symbol];
                    if (tSub.Exclusion is not null) { CountSub("SKIP_SYMBOL_EXCLUDED_" + tSub.Exclusion); continue; }
                    if (!PortfolioCandidateRanker.TryValidateSymbolDirection(rs.Symbol, rs.Direction, subActiveDirs, out var dirRej)) { CountSub(dirRej); continue; }
                    if (positions.Any(p => p.Symbol == rs.Symbol && p.Horizon == rs.HorizonHours) || subPendingSH.Contains((rs.Symbol, rs.HorizonHours)))
                    { CountSub("SKIP_ALREADY_OPEN_SYMBOL_HORIZON"); continue; }
                    var fxdSub = Fx(tSub.Contract.QuoteAsset);
                    if (fxdSub is null) { CountSub("SKIP_FX_CONVERSION_UNKNOWN"); continue; }
                    var cvSub = fxdSub.DebitToEur;
                    var midSub = (mb.BidC + mb.AskC) / 2m;
                    var spreadSub = mb.AskC - mb.BidC;
                    var refExecSub = rs.Direction > 0 ? mb.AskC : mb.BidC;
                    var stopDistSub = (decimal)rs.StopDistanceFraction * midSub;
                    if (stopDistSub <= 0m) { CountSub("SKIP_ZERO_STOP"); continue; }
                    var slipResSub = Math.Max(spreadSub, Math.Max(slippageBps / 10_000m * midSub, Math.Max(0.001m * stopDistSub, 0.00001m)));
                    var gSub = gaps[rs.Symbol];
                    var gapQSub = GapQ99(gSub, tSub.AssetClass);
                    var canCrossSub = CanCross(gSub, subCloseMs, tSub.AssetClass);
                    var minUSub = tSub.Contract.MinimumUnits;
                    var expSwapSub = NativeBrokerContractCosts.ObservedDailySwapEur(tSub.Contract, subCloseMs, subCloseMs + rs.HorizonHours * Hour, rs.Direction, minUSub,
                        tSub.AccountSwapFree, tSub.AccountType, tSub.MoneyDigits, tSub.PriceDigits,
                        _ => new NativeObservedRolloverQuote(mb.BidC, fxdSub), subCloseMs, SwapAccrualRounding.ExactFractional);
                    if (expSwapSub is not decimal expSwapValSub) { CountSub("SKIP_SWAP_UNPRICEABLE"); continue; }
                    var expSwapCpuSub = expSwapValSub < 0m ? -expSwapValSub / minUSub : 0m;
                    var sigmaCycSub = (decimal)rs.SigmaHorizon * midSub * cvSub;
                    if (sigmaCycSub <= 0m) { CountSub("SKIP_ZERO_SIGMA"); continue; }
                    var curSpreadBpsSub = midSub > 0m ? (double)(spreadSub / midSub * 10_000m) : 0d;
                    if (!unitEconAdapter.PassesLiquiditySpreadFilter(rs.Symbol, curSpreadBpsSub))
                    { val8LiquiditySpreadRejects++; CountSub("REJECT_CAUSAL_LIQUIDITY_SPREAD_SPIKE"); continue; }
                    var entryCommMinSub = Commission(tSub, minUSub, mb.BidC, mb.AskC, rs.Direction > 0, subCloseMs);
                    var exitCommMinSub = Commission(tSub, minUSub, mb.BidC, mb.AskC, rs.Direction < 0, subCloseMs);
                    var minLotStopOnlySub = CausalUnitEconomicsGovernance.ComputeExactStopOnlyWclPerUnitEur(
                        stopDistSub, slipResSub, cvSub, entryCommMinSub / minUSub, exitCommMinSub / minUSub, spreadSub);
                    var minLotWclCpuSub = CausalUnitEconomicsGovernance.ComputeExactAllocatorWclPerUnitEur(
                        allocator.Config, tSub.Factor, rs.Symbol, refExecSub, stopDistSub, slipResSub, cvSub, gapQSub, canCrossSub,
                        entryCommMinSub / minUSub, exitCommMinSub / minUSub);
                    var minLotWclEurSub = minLotWclCpuSub > 0m ? minLotWclCpuSub * minUSub : decimal.MaxValue;
                    var (preCapSub, preRejSub) = CausalUnitEconomicsGovernance.ComputeMaxVolumeForTwoTierCaps(
                        subTwoTierCaps, minLotStopOnlySub, minLotWclCpuSub, minUSub, tSub.Contract.VolumeStepUnits, tSub.Contract.MaximumUnits);
                    if (preCapSub < minUSub)
                    {
                        val8SinglePosWclCapRejects++;
                        CountSub(string.IsNullOrEmpty(preRejSub) ? CausalUnitEconomicsGovernance.RejectSinglePositionWclCap : preRejSub);
                        continue;
                    }
                    var stopTailBpsSub = edgeCalibrator.GetStopTailCostBps(rs.Symbol, curSpreadBpsSub);
                    if (!double.IsFinite(stopTailBpsSub) || stopTailBpsSub < 0d) { CountSub("REJECT_STOP_TAIL_UNPRICEABLE"); continue; }
                    var stopTailPerUnitSub = TrackACostAccounting.StopTailPerUnitEur(stopTailBpsSub, midSub, cvSub);
                    var grossPerUnitSub = (decimal)rs.PredictedGrossEdgeBps / 10_000m * midSub * cvSub;
                    CleanSlateCandidate BuildSubCand(decimal quoteUnits)
                    {
                        var uq = quoteUnits >= minUSub ? quoteUnits : minUSub;
                        var eCpu = Commission(tSub, uq, mb.BidC, mb.AskC, rs.Direction > 0, subCloseMs) / uq;
                        var xCpu = Commission(tSub, uq, mb.BidC, mb.AskC, rs.Direction < 0, subCloseMs) / uq;
                        var expCost = TrackACostAccounting.ExpectedRoundTripCostPerUnitEur(spreadSub, cvSub, eCpu, xCpu,
                            expSwapCpuSub, slippageBps, midSub, stopTailPerUnitSub);
                        var pStopWcl = CausalUnitEconomicsGovernance.ComputeExactStopOnlyWclPerUnitEur(stopDistSub, slipResSub, cvSub, eCpu, xCpu, spreadSub);
                        var pWcl = CausalUnitEconomicsGovernance.ComputeExactAllocatorWclPerUnitEur(allocator.Config, tSub.Factor, rs.Symbol, refExecSub, stopDistSub, slipResSub, cvSub, gapQSub, canCrossSub, eCpu, xCpu);
                        var (cMaxU, _) = CausalUnitEconomicsGovernance.ComputeMaxVolumeForTwoTierCaps(subTwoTierCaps, pStopWcl, pWcl, minUSub, tSub.Contract.VolumeStepUnits, tSub.Contract.MaximumUnits);
                        var effMaxU = cMaxU >= minUSub ? Math.Min(tSub.Contract.MaximumUnits, cMaxU) : minUSub;
                        return new CleanSlateCandidate(rs.Symbol, tSub.Factor, rs.FamilyId, rs.Direction, refExecSub, stopDistSub, slipResSub, cvSub,
                            gapQSub, canCrossSub, eCpu, xCpu, grossPerUnitSub, expCost, sigmaCycSub,
                            tSub.MarginPerUnitEur, minUSub, tSub.Contract.VolumeStepUnits, effMaxU, rs.ScoreLowerBound, midSub);
                    }
                    var candSub = BuildSubCand(minUSub);
                    var decSub = allocator.Evaluate(subEqClose, subUsedMargin, subDecisionBook, candSub, subBreaker);
                    if (decSub.Admitted && decSub.VolumeUnits > 0m)
                    {
                        var execNotionalSub = decSub.VolumeUnits * midSub * cvSub;
                        var trueFricSub = candSub.ExpectedCostPerUnitEur * decSub.VolumeUnits;
                        var trueCostExecBpsSub = execNotionalSub > 0m ? (double)(trueFricSub / execNotionalSub * 10_000m) : rs.EstimatedTrueCostBps;
                        var gateInSub = new ExecutionUnitEconomicsInput(
                            ExpectedGrossEdgeBps: rs.PredictedGrossEdgeBps,
                            TrueRoundTripCostBps: trueCostExecBpsSub,
                            GrossTotalEur: candSub.ExpectedGrossPerUnitEur * decSub.VolumeUnits,
                            TrueFrictionTotalEur: trueFricSub,
                            MinLotWclEur: minLotWclEurSub,
                            ExecutionVolumeUnits: decSub.VolumeUnits,
                            MinVolumeUnits: minUSub,
                            IsBreakerMinVolume: decSub.BreakerTripped || string.Equals(decSub.Reason, "ADMIT_BREAKER_MIN_VOLUME", StringComparison.Ordinal),
                            DdThrottle: subDdThrottle);
                        if (!CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(gateInSub, Wave2ExecutionUnitEconomicsConfig, out var xixaRejSub))
                        { CountSub(xixaRejSub); continue; }
                    }
                    CountSub(decSub.Reason);
                    if (!decSub.Admitted || decSub.VolumeUnits <= 0m) continue;
                    var nextSub = NextExecutableBar(rs.Symbol, subCloseMs);
                    if (nextSub is null) { CountSub("SKIP_NO_NEXT_EXECUTABLE_QUOTE"); continue; }
                    if (nextSub.AskO < nextSub.BidO || nextSub.BidO <= 0m) { CountSub("SKIP_CROSSED_FILL_QUOTE"); continue; }
                    subPendingSH.Add((rs.Symbol, rs.HorizonHours));
                    subActiveDirs[rs.Symbol] = rs.Direction > 0 ? 1 : -1;
                    subDecisionBook.Add(NativeContinuousRiskAllocator.ToPendingExposure(candSub, decSub.VolumeUnits, "PS-" + rs.Symbol + "-" + rs.HorizonHours.ToString(Inv)));
                    subUsedMargin += tSub.MarginPerUnitEur * decSub.VolumeUnits;
                    admitted++;
                    seq++;
                    entriesByFamily[rs.FamilyId] = entriesByFamily.GetValueOrDefault(rs.FamilyId) + 1;
                    entriesByTimeframe[rs.Timeframe] = entriesByTimeframe.GetValueOrDefault(rs.Timeframe) + 1;
                    var fillSub = NextOpenFill(rs.Direction, nextSub, entry: true);
                    var entryCommSub = Commission(tSub, decSub.VolumeUnits, nextSub.BidO, nextSub.AskO, rs.Direction > 0, nextSub.OpenMs);
                    var entrySlipSub = slippageBps / 10_000m * fillSub * decSub.VolumeUnits * cvSub;
                    cash -= entryCommSub + entrySlipSub;
                    var entryVolBpsSub = ewmaRangeFracBySymbol.TryGetValue(rs.Symbol, out var evSub) && evSub > 0d ? evSub * 10_000d : 25d;
                    positions.Add(new Position
                    {
                        Id = "C" + seq.ToString(Inv), Symbol = rs.Symbol, Horizon = rs.HorizonHours, Direction = rs.Direction, Units = decSub.VolumeUnits,
                        EntryMs = nextSub.OpenMs, EntryExec = fillSub, EntryMid = (nextSub.BidO + nextSub.AskO) / 2m,
                        StopDistance = stopDistSub, StopPrice = rs.Direction > 0 ? fillSub - stopDistSub : fillSub + stopDistSub,
                        SlipReserve = slipResSub, GapQ99 = gapQSub, CanCross = canCrossSub,
                        MarginEur = tSub.MarginPerUnitEur * decSub.VolumeUnits, EntryCommissionEur = entryCommSub, EntrySlippageEur = entrySlipSub,
                        SigmaEurAtEntry = TrackACostAccounting.SigmaEurAtEntry(rs.SigmaHorizon, midSub, decSub.VolumeUnits, cvSub),
                        ScoreLb = (decimal)rs.ScoreLowerBound,
                        FamilyId = rs.FamilyId, Timeframe = rs.Timeframe, EntryVolatilityBps = entryVolBpsSub,
                        InitialExpectedEdgeEur = Math.Max(0m, (candSub.ExpectedGrossPerUnitEur - candSub.ExpectedCostPerUnitEur) * decSub.VolumeUnits),
                        InitialPredictedGrossBps = rs.PredictedGrossEdgeBps, BestUnrealizedNetEur = 0m,
                    });
                    q1?.Admit("SUB", subCloseMs, rs.Symbol, rs.HorizonHours, rs.Direction, positions[^1].Id, positions[^1].Units, positions[^1].EntryMid, cvSub);
                    w1bFlags.BindEntryRegime(positions[^1], long.MinValue, edgeCalibrator, ewmaRangeFracBySymbol, ewmaLongRangeFracBySymbol); // Wave 1B: sub-hour entry, fill-time regime; identity when off
                }
            };
        }

        long prevClose = long.MinValue;
        var evalBarTimestamps = new List<long>();
        foreach (var kv in byClose)
        {
            var closeTime = kv.Key;
            if (closeTime > endMs) break;
            if (prevClose != long.MinValue) ProcessM5Window(prevClose, closeTime, subHourCadenceHandler);
            prevClose = closeTime;

            h1StepIndex++;
            var batch = new List<MhTsrSymbolBar>();
            var cmBatch = new List<CrossMarketBar>();
            var rlsBatch = new List<CausalRlsH1Bar>();
            var discoveryBatch = new List<CausalFactorDiscoveryBar>();
            var shadowQuotes = new Dictionary<string, ShadowClosedQuote>(StringComparer.Ordinal);
            var barCostBpsBySymbol = new Dictionary<string, double>(StringComparer.Ordinal);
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
            d2Flags.OnH1Closed(closeTime, kv.Value, edgeCalibrator); // D2: identity when off; observations only after the outcome bar closed
            s1Flags.OnH1Closed(closeTime, kv.Value); // EXP-S1: passive; identity when off; never forwarded to the calibrator
            c1Flags.OnH1Closed(closeTime, kv.Value, terms); // EXP-C1: Bid-only bounded gap window + gap-layer digest; identity when off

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
                        var refCommUnits = t.Contract.PreciseMinimumWire is > 0L
                            ? Math.Min(t.Contract.MaximumUnits, Math.Max(t.Contract.MinimumUnits, t.Contract.MinimumUnits * 10m))
                            : t.Contract.MinimumUnits;
                        var notionalEur = refCommUnits * mid * fx0.DebitToEur;
                        if (notionalEur > 0m)
                            commBps = (double)(2m * Commission(t, refCommUnits, b.BidC, b.AskC, true, closeTime) / notionalEur * 10_000m);
                    }
                    catch (Wave2Failure) { commBps = 0d; }
                }
                CausalFinancingProfile? financing = null;
                if (t.Exclusion is null && mid > 0m && Fx(t.Contract.QuoteAsset) is { } fxSwap && b.AskC >= b.BidC && b.BidC > 0m)
                {
                    // Val 10B fix: propagate ChargeSwapAtWeekends + probe at 100x MinimumUnits (overflow-guarded)
                    // to eliminate 0.01 EUR money-digit quantization bias (+/-1.5..4.1 bps/day).
                    var probeUnits = t.Contract.MinimumUnits > 0m && t.Contract.MinimumUnits <= decimal.MaxValue / 100m
                        ? 100m * t.Contract.MinimumUnits
                        : t.Contract.MinimumUnits;
                    decimal probeNotionalSwapEur = 0m;
                    try
                    {
                        probeNotionalSwapEur = probeUnits * mid * fxSwap.DebitToEur;
                    }
                    catch (OverflowException)
                    {
                        probeUnits = t.Contract.MinimumUnits;
                        try { probeNotionalSwapEur = probeUnits * mid * fxSwap.DebitToEur; }
                        catch (OverflowException) { probeNotionalSwapEur = 0m; }
                    }
                    if (probeNotionalSwapEur > 0m)
                    {
                        var chargeWeekends = t.Contract.ChargeSwapAtWeekends ?? false;
                        var tripleDow = t.Contract.TripleSwapWeekday is >= 1 and <= 7
                            ? (t.Contract.TripleSwapWeekday.Value == 7 ? DayOfWeek.Sunday : (DayOfWeek)t.Contract.TripleSwapWeekday.Value)
                            : DayOfWeek.Wednesday;
                        var rolloverHour = t.Contract.SwapTimeUtcMinute is >= 0 and < 1440
                            ? t.Contract.SwapTimeUtcMinute.Value / 60
                            : 21;
                        var effDays1d = CausalFinancingCostEstimator.CountEffectiveSwapDays(closeTime, 24, tripleDow, rolloverHour, chargeWeekends);
                        var probeSpan = effDays1d > 0 ? Day : 3 * Day;
                        var probeDays = effDays1d > 0 ? effDays1d : CausalFinancingCostEstimator.CountEffectiveSwapDays(closeTime, 72, tripleDow, rolloverHour, chargeWeekends);
                        if (probeDays > 0)
                        {
                            var longSwap = NativeBrokerContractCosts.ObservedDailySwapEur(
                                t.Contract, closeTime, closeTime + probeSpan, 1, probeUnits,
                                t.AccountSwapFree, t.AccountType, t.MoneyDigits, t.PriceDigits,
                                _ => new NativeObservedRolloverQuote(b.BidC, fxSwap), closeTime, SwapAccrualRounding.ExactFractional);
                            var shortSwap = NativeBrokerContractCosts.ObservedDailySwapEur(
                                t.Contract, closeTime, closeTime + probeSpan, -1, probeUnits,
                                t.AccountSwapFree, t.AccountType, t.MoneyDigits, t.PriceDigits,
                                _ => new NativeObservedRolloverQuote(b.BidC, fxSwap), closeTime, SwapAccrualRounding.ExactFractional);
                            var longDailyBps = longSwap is decimal ls ? CausalFinancingCostEstimator.SignedSwapBpsFromEur(ls, probeNotionalSwapEur) / probeDays : 0d;
                            var shortDailyBps = shortSwap is decimal ss ? CausalFinancingCostEstimator.SignedSwapBpsFromEur(ss, probeNotionalSwapEur) / probeDays : 0d;
                            financing = new CausalFinancingProfile(
                                longDailyBps, shortDailyBps, tripleDow, rolloverHour,
                                UseProrataFloorWhenNoRollover: false,
                                DecisionCloseTimeUtcMs: closeTime,
                                ChargeSwapAtWeekends: chargeWeekends);
                        }
                    }
                }
                h1BarCountBySymbol[b.Symbol] = h1BarCountBySymbol.GetValueOrDefault(b.Symbol) + 1;
                if (mid > 0m && b.BidH >= b.BidL)
                {
                    var rngFrac = (double)((b.BidH - b.BidL) / mid);
                    ewmaRangeFracBySymbol[b.Symbol] = ewmaRangeFracBySymbol.TryGetValue(b.Symbol, out var prevRng)
                        ? 0.1d * rngFrac + 0.9d * prevRng
                        : rngFrac;
                    ewmaLongRangeFracBySymbol[b.Symbol] = ewmaLongRangeFracBySymbol.TryGetValue(b.Symbol, out var prevLongRng)
                        ? (167.0d / 168.0d) * prevLongRng + (1.0d / 168.0d) * rngFrac
                        : rngFrac;
                }
                if (mid > 0m && b.AskC >= b.BidC)
                    unitEconAdapter.ObserveSpread(b.Symbol, Math.Max(0d, FiniteOrZero(spreadBps)));
                if (financing.HasValue) lastFinancingBySymbol[b.Symbol] = financing.Value;
                var cost = Math.Max(0d, spreadBps) + Math.Max(0d, commBps) + (double)(2m * slippageBps);
                barCostBpsBySymbol[b.Symbol] = cost;
                batch.Add(new MhTsrSymbolBar(b.Symbol, t.AssetClass, new MhTsrBar(b.OpenMs, mid), cost, financing));
                if (mid > 0m)
                {
                    cmBatch.Add(new CrossMarketBar(b.Symbol, t.AssetClass, closeTime, mid));
                    var openMid = (b.BidO + b.AskO) / 2m;
                    var highMid = (b.BidH + b.AskH) / 2m;
                    var lowMid = (b.BidL + b.AskL) / 2m;
                    if (t.Exclusion is null && openMid > 0m && highMid >= lowMid && lowMid > 0m)
                    {
                        var midD = (double)mid;
                        var h1Q = h1RetBufBySymbol[b.Symbol];
                        if (h1PrevMidBySymbol.TryGetValue(b.Symbol, out var prevMidD) && prevMidD > 0d && midD > 0d)
                        {
                            var rH1 = Math.Log(midD / prevMidD);
                            if (double.IsFinite(rH1))
                            {
                                h1Q.Enqueue(rH1);
                                while (h1Q.Count > H1VolWindowBars) h1Q.Dequeue();
                            }
                        }
                        if (midD > 0d) h1PrevMidBySymbol[b.Symbol] = midD;
                        var causalH1Sigma1h = double.NaN;
                        if (h1Q.Count >= H1VolWindowBars)
                        {
                            double s1 = 0d, s2 = 0d;
                            foreach (var r in h1Q) { s1 += r; s2 += r * r; }
                            var m1 = s1 / h1Q.Count;
                            var v1 = Math.Max(0d, (s2 / h1Q.Count) - m1 * m1);
                            var std1 = Math.Sqrt(v1);
                            if (double.IsFinite(std1) && std1 > 1e-8d) causalH1Sigma1h = std1;
                        }
                        var m5ToH1RvRatio = double.NaN;
                        CausalIntradayM5Snapshot? intradayM5Snap = null;
                        if (m5.TryGetValue(b.Symbol, out var rawM5Sym))
                        {
                            var m5Buf = m5CausalBufBySymbol[b.Symbol];
                            var m5Idx = m5CausalIdxBySymbol[b.Symbol];
                            while (m5Idx < rawM5Sym.Count && rawM5Sym[m5Idx].OpenMs + M5 <= closeTime)
                            {
                                var conv = TryConvertM5Bar(rawM5Sym[m5Idx]);
                                if (conv.HasValue) m5Buf.Add(conv.Value);
                                m5Idx++;
                            }
                            m5CausalIdxBySymbol[b.Symbol] = m5Idx;
                            if (m5Buf.Count > MfMaxWindowM5Bars)
                                m5Buf.RemoveRange(0, m5Buf.Count - MfMaxWindowM5Bars);
                            m5ToH1RvRatio = CausalMacroMicroSignalEngine.ComputeCausalM5ToH1RealizedVolRatio(m5Buf, closeTime, causalH1Sigma1h);
                            if (isIntradaySignalMode)
                                intradayM5Snap = CausalIntradayStructureSignalEngine.ComputeCausalM5Snapshot(m5Buf, closeTime);
                        }
                        rlsBatch.Add(new CausalRlsH1Bar(
                            b.Symbol, b.OpenMs, closeTime, openMid, highMid, lowMid, mid,
                            Math.Max(0d, FiniteOrZero(spreadBps)), Math.Max(0d, FiniteOrZero(cost)), financing, m5ToH1RvRatio, intradayM5Snap));
                        var taxClass = PepperstoneSymbolTaxonomy.Classify(b.Symbol, t.Contract.QuoteAsset).AssetClassName;
                        discoveryBatch.Add(new CausalFactorDiscoveryBar(
                            b.Symbol, taxClass, b.OpenMs, closeTime, openMid, highMid, lowMid, mid,
                            Math.Max(0d, FiniteOrZero(spreadBps)), Math.Max(0d, FiniteOrZero(commBps)),
                            Math.Max(0d, (double)slippageBps), financing));
                    }
                    shadowQuotes[b.Symbol] = new ShadowClosedQuote(
                        b.Symbol, mid, Math.Max(0d, FiniteOrZero(spreadBps)), Math.Max(0d, FiniteOrZero(commBps)),
                        RealizedSwapBps: 0d, // episode-specific: derived per episode from RealizedFinancing (A1-bis)
                        RealizedSlippageBps: Math.Max(0d, (double)slippageBps),
                        RealizedSwapBpsPerDay: financing.HasValue
                            ? Math.Max(0d, -Math.Min(FiniteOrZero(financing.Value.SwapLongBpsPerDay), FiniteOrZero(financing.Value.SwapShortBpsPerDay)))
                            : 0d,
                        RealizedFinancing: financing);
                }
            }
            crossMarket.OnTimestampClosed(closeTime, cmBatch);
            var maturedShadow = shadowReplay.OnBarClosed(h1StepIndex, shadowQuotes);
            for (var mi = 0; mi < maturedShadow.Count; mi++)
            {
                var mo = maturedShadow[mi];
                q1?.ShadowMatured(mo);
                shadowMaturedCount++;
                shadowNetBpsSum += mo.NetShadowBps;
                if (mo.NetShadowBps > 0d) shadowPositiveNetCount++;
                var shVolReg = edgeCalibrator.ClassifyVolatilityRegime(mo.VolatilityRatio);
                // Track A PR-A1 (A1-bis): mid-to-mid shadow episodes feed the edge calibrator only when explicitly enabled.
                if (shadowCalibratorFeedPolicy.ShouldFeedEdgeCalibrator(isMidToMidShadowEpisode: true))
                {
                    edgeCalibrator.ObserveIfMatured(new EdgeCalibrationObservation(
                        CalibratorFamilyKey(terms[mo.Symbol].AssetClass, mo.FamilyId), mo.Timeframe, shVolReg, mo.PredictedGrossEdgeBps, mo.GrossBps, closeTime), closeTime);
                    shadowCalibratorFeedAccepted++;
                }
                else shadowCalibratorFeedSkipped++;
                unitEconAdapter.ObserveEpisode(new UnitEconomicsObservation(
                    mo.Symbol, mo.FamilyId, mo.Timeframe, mo.NetShadowBps, mo.GrossBps, mo.TotalRealizedCostBps, closeTime, IsShadowEpisode: true,
                    OverlapHorizonBars: Math.Max(1, mo.HorizonBars)), closeTime);
                abFlags.ObserveClassEpisode(terms[mo.Symbol].AssetClass, new UnitEconomicsObservation(mo.Symbol, mo.FamilyId, mo.Timeframe, mo.NetShadowBps, mo.GrossBps, mo.TotalRealizedCostBps, closeTime, IsShadowEpisode: true, OverlapHorizonBars: Math.Max(1, mo.HorizonBars)), closeTime); // EXP-AB+C1 V3 Factor A: same shadow observation into the class x family x horizon pool (no-op unless V3 A / V3 telemetry is on)
                abFlags.ObserveV4ShadowMatured(mo); // EXP-AB+C1 V4 Factor G: passive shadow of the stop-geometry-rejected candidates (no-op unless V4 is on)
            }
            var signals = engine.OnTimestampClosed(closeTime - Hour, batch);
            IReadOnlyList<CausalRlsSignalCandidate> compactAlphaSignals = Array.Empty<CausalRlsSignalCandidate>();
            IReadOnlyList<CausalRlsSignalCandidate> compactManagementSignals = Array.Empty<CausalRlsSignalCandidate>();
            if (isExecutiveSignalMode)
            {
                var execEquity = cash + positions.Sum(p => Liquidation(p, lastH1[p.Symbol].BidC, lastH1[p.Symbol].AskC, closeTime));
                var execEconomics = new Dictionary<string, ExecutiveInstrumentEconomics>(StringComparer.Ordinal);
                foreach (var eb in rlsBatch)
                {
                    if (!lastH1.TryGetValue(eb.Symbol, out var ehb)) continue;
                    var et = terms[eb.Symbol];
                    var efx = Fx(et.Contract.QuoteAsset);
                    if (efx is null) continue;
                    var eMinU = et.Contract.MinimumUnits;
                    var eCommPerUnit = eMinU > 0m ? Commission(et, eMinU, ehb.BidC, ehb.AskC, true, closeTime) / eMinU : 0m;
                    execEconomics[eb.Symbol] = ExecutiveInstrumentEconomics.FromQuote(
                        eb.Symbol, ehb.BidC, ehb.AskC, efx.DebitToEur, eMinU, et.MarginPerUnitEur,
                        eCommPerUnit, eCommPerUnit, 0m, GapQ99(gaps[eb.Symbol], et.AssetClass), executiveAuthority.WorstStopFraction);
                    c1Flags.AddInputs(eb.Symbol, ehb.BidC, ehb.AskC, efx.DebitToEur, eMinU, et.MarginPerUnitEur, eCommPerUnit, et.AssetClass, closeTime, slippageBps / 10_000m * ehb.MidC); // EXP-C1: identity when off
                }
                var executiveOpen = positions.Select(p => (p.Symbol, p.Horizon)).Distinct().OrderBy(x => x.Symbol, StringComparer.Ordinal).ThenBy(x => x.Horizon).ToList();
                var executiveSet = executiveAuthority.Decide(c1Flags.Snapshot(new ExecutiveSnapshot(closeTime, rlsBatch, execEquity, execEconomics, executiveOpen), Math.Max(peakEquity, execEquity), positions.Sum(p => p.MarginEur)));
                executiveDigest.AppendData(System.Text.Encoding.UTF8.GetBytes(NativeExecutiveAuthority.CanonicalLine(executiveSet) + "\n"));
                executiveDecisionSets++;
                executiveLastInformational = executiveSet.Partition.InformationalUniverse.Count;
                executiveLastExecutable = executiveSet.Partition.ExecutableUniverse.Count;
                foreach (var ed in executiveSet.Decisions)
                {
                    q1?.Executive("H1", ed);
                    if (ed.Action == NativeExecutiveAuthority.ActionAdmit) executiveAdmits++;
                    else if (ed.Reason.StartsWith(NativeExecutiveAuthority.ReasonNotExecutable, StringComparison.Ordinal)) executiveNotExecutableRejects++;
                }
                compactAlphaSignals = executiveSet.ExecutableSignals;
                // E14/E180: management of EXISTING positions sees all causal candidates (pre-admission); entries unchanged.
                compactManagementSignals = executiveSet.ManagementSignals;
                (compactAlphaSignals, compactManagementSignals) = abFlags.PistaBSignals(closeTime, kv.Value, terms, executiveSet.Partition, compactAlphaSignals, compactManagementSignals); // EXP-AB Track B: identity when off
                ed60.ObserveTradable(closeTime, compactAlphaSignals.Count); // ED60: passive count of tradable entry signals after the canonical partition (no-op unless on)
            }
            var rlsSignals = signalEngineMode == SignalEngineMode.CausalOnlineRls
                ? rlsEngine.OnTimestampClosed(closeTime, rlsBatch)
                : Array.Empty<CausalRlsSignalCandidate>();
            factorDiscovery.OnTimestampClosed(closeTime, discoveryBatch, isEvaluationWindow: closeTime >= tradeFromMs);
            w2aObs.OnH1Closed(closeTime, rlsBatch, signals, m5CausalBufBySymbol, terms); // Wave 2A: passive private-engine IC observer; identity when off; never read by any decision
            if (isExecutiveSignalMode)
            {
                foreach (var caVol in compactAlphaSignals)
                    if (caVol.StopDistanceFraction > 0d && double.IsFinite(caVol.StopDistanceFraction))
                        lastStopDistBySymbol[caVol.Symbol] = caVol.StopDistanceFraction;
            }
            else if (signalEngineMode == SignalEngineMode.CausalOnlineRls)
            {
                foreach (var rsVol in rlsSignals)
                    if (rsVol.StopDistanceFraction > 0d && double.IsFinite(rsVol.StopDistanceFraction))
                        lastStopDistBySymbol[rsVol.Symbol] = rsVol.StopDistanceFraction;
            }
            foreach (var sigVol in signals)
                if (sigVol.StopDistanceFraction > 0d && double.IsFinite(sigVol.StopDistanceFraction) &&
                    !lastStopDistBySymbol.ContainsKey(sigVol.Symbol))
                    lastStopDistBySymbol[sigVol.Symbol] = sigVol.StopDistanceFraction;

            foreach (var b in kv.Value)
                foreach (var p in positions.Where(x => x.Symbol == b.Symbol).ToList())
                {
                    if (closeTime <= p.EntryMs) continue;
                    p.BarsHeld++;
                    if (p.BarsHeld >= p.Horizon && p.ExitDueMs == 0) p.ExitDueMs = closeTime;
                }

            if (closeTime < tradeFromMs) continue;
            evalBarTimestamps.Add(closeTime);
            if (dynamicUniverseAtTradeStart is null)
            {
                var eqStart = cash + positions.Sum(p => Liquidation(p, lastH1[p.Symbol].BidC, lastH1[p.Symbol].AskC, closeTime));
                dynamicUniverseAtTradeStart = EvaluateDynamicUniverseAt(closeTime, eqStart, peakEquity, positions.Sum(p => p.MarginEur));
            }
            var unifiedByKey = new Dictionary<(string Symbol, int Horizon, int Direction), UnifiedEvalCandidate>();
            MultiFamilyUniverseEvaluationResult? mfRes = null;
            if (isExecutiveSignalMode || signalEngineMode == SignalEngineMode.CausalOnlineRls)
            {
                // Val 10B (default CompactAlpha) / Track C EXP-C1 (Arms 1-3) / Val 9 (A/B CausalOnlineRls): clean separation from legacy heuristics.
                var activeCausalSignals = isExecutiveSignalMode ? compactAlphaSignals : rlsSignals;
                var activeHorizonCount = isExecutiveSignalMode
                    ? executiveAuthority.HorizonsHours.Count
                    : rlsEngine.HorizonsHours.Count;
                signalsSeen += rlsBatch.Count * activeHorizonCount;
                signalsPositive += activeCausalSignals.Count;
                signalsMature += activeCausalSignals.Count;
                foreach (var rs in activeCausalSignals)
                {
                    if (rs.Direction == 0 || rs.EdgeLcbBps <= 0d || rs.StopDistanceFraction <= 0d) continue;
                    var u = new UnifiedEvalCandidate(
                        rs.Symbol, rs.FamilyId, rs.Timeframe, rs.HorizonHours, rs.Direction,
                        rs.PredictedGrossEdgeBps, rs.StopDistanceFraction, rs.SigmaHorizon, rs.ScoreLowerBound);
                    var key = (u.Symbol, u.Horizon, u.Direction);
                    if (!unifiedByKey.TryGetValue(key, out var existing) || u.ScoreLowerBound > existing.ScoreLowerBound)
                        unifiedByKey[key] = u;
                    mfCountsByFamily[rs.FamilyId] = mfCountsByFamily.GetValueOrDefault(rs.FamilyId) + 1;
                    mfCountsByTimeframe[rs.Timeframe] = mfCountsByTimeframe.GetValueOrDefault(rs.Timeframe) + 1;
                }
                mfStepsEvaluated++;
                mfTotalRawSignals += activeCausalSignals.Count;
                mfAdmittedSignals += unifiedByKey.Count;
            }
            else
            {
                // LegacyMultiFamily ablation mode (Val 8 baseline preserved intact for A/B control).
                var mfUniverse = new List<MultiFamilySymbolSeries>(kv.Value.Count);
                foreach (var hbFresh in kv.Value)
                {
                    var sym = hbFresh.Symbol;
                    if (!terms.TryGetValue(sym, out var stMf) || stMf.Exclusion is not null) continue;
                    if (!m5.TryGetValue(sym, out var rawM5)) continue;
                    var buf = m5CausalBufBySymbol[sym];
                    var idx = m5CausalIdxBySymbol[sym];
                    while (idx < rawM5.Count && rawM5[idx].OpenMs + M5 <= closeTime)
                    {
                        var converted = TryConvertM5Bar(rawM5[idx]);
                        if (converted.HasValue) buf.Add(converted.Value);
                        idx++;
                    }
                    m5CausalIdxBySymbol[sym] = idx;
                    if (buf.Count > MfMaxWindowM5Bars)
                        buf.RemoveRange(0, buf.Count - MfMaxWindowM5Bars);
                    if (buf.Count == 0) continue;
                    var costBps = barCostBpsBySymbol.GetValueOrDefault(sym);
                    CausalFinancingProfile? mfFin = lastFinancingBySymbol.TryGetValue(sym, out var lmf) ? lmf : null;
                    mfUniverse.Add(new MultiFamilySymbolSeries(sym, stMf.AssetClass, CausalTimeframe.M5, buf, costBps, mfFin));
                }
                mfRes = MultiFamilyCausalSignalEngine.EvaluateUniverseCandidates(mfUniverse, closeTime);
                mfStepsEvaluated++;
                mfTotalRawSignals += mfRes.TotalRawSignals;
                mfAdmittedSignals += mfRes.AdmittedNetPositiveSignals;
                mfRejectedCostSignals += mfRes.RejectedCostFilteredSignals;
                foreach (var fc in mfRes.CountsByFamily)
                    mfCountsByFamily[fc.Key] = mfCountsByFamily.GetValueOrDefault(fc.Key) + fc.Value;
                foreach (var tc in mfRes.CountsByTimeframe)
                    mfCountsByTimeframe[tc.Key] = mfCountsByTimeframe.GetValueOrDefault(tc.Key) + tc.Value;

                var rawMhTsr = signals.Where(s => s.ScoreLowerBound > 0d && s.Direction != 0 && (!requireMature || s.Mature)).ToList();
                signalsSeen += signals.Count + mfRes.TotalRawSignals;
                signalsPositive += signals.Count(s => s.ScoreLowerBound > 0d && s.Direction != 0) + mfRes.AdmittedNetPositiveSignals;
                signalsMature += signals.Count(s => s.Mature) + mfRes.AdmittedNetPositiveSignals;

                foreach (var sig in rawMhTsr)
                {
                    var u = new UnifiedEvalCandidate(sig.Symbol, "MH-TSR", "H1", sig.Horizon, sig.Direction,
                        sig.MuHatBps, sig.StopDistanceFraction, sig.SigmaHorizon, sig.ScoreLowerBound);
                    unifiedByKey[(sig.Symbol, sig.Horizon, sig.Direction)] = u;
                }
                foreach (var mc in mfRes.Candidates)
                {
                    if (mc.Direction == 0 || mc.ExpectedNetEdgeBps <= 0d || mc.SuggestedStopDistanceFraction <= 0d) continue;
                    var tfLabel = mc.Timeframe.ToString();
                    if (mc.FamilyId == MultiFamilyCausalSignalEngine.FamilyMhTsr && mc.Timeframe == CausalTimeframe.H1) continue;
                    var horizonHrs = Math.Max(1, mc.SuggestedHorizonHours);
                    var sigmaHoriz = Math.Max(1e-5d, (mc.EstimatedVolatilityBps / 10_000d) * Math.Sqrt(Math.Max(1, mc.SuggestedHorizonBars)));
                    var scoreLb = mc.EstimatedVolatilityBps > 1e-6d ? mc.ExpectedNetEdgeBps / mc.EstimatedVolatilityBps : 0d;
                    if (scoreLb <= 0d || !double.IsFinite(scoreLb)) continue;
                    var u = new UnifiedEvalCandidate(mc.Symbol, mc.FamilyId, tfLabel, horizonHrs, mc.Direction,
                        mc.ExpectedGrossEdgeBps, mc.SuggestedStopDistanceFraction, sigmaHoriz, scoreLb);
                    var key = (u.Symbol, u.Horizon, u.Direction);
                    if (!unifiedByKey.TryGetValue(key, out var existing) || u.ScoreLowerBound > existing.ScoreLowerBound)
                        unifiedByKey[key] = u;
                }
            }
            var rawCandidates = unifiedByKey.Values
                .OrderBy(c => c.Symbol, StringComparer.Ordinal)
                .ThenBy(c => c.Horizon)
                .ThenBy(c => c.Direction)
                .ToList();

            // Val 8 Component E: Enqueue multi-family + MTF rawCandidates into ShadowCounterfactualReplay
            // (including candidates later soft-demoted by CausalUnitEconomicsAdapter so re-admission is 100% causal).
            if (q1 is not null)
                foreach (var q1c in rawCandidates)
                    q1.Opportunity("H1", closeTime, q1c.Symbol, q1c.Horizon, q1c.Direction, q1c.FamilyId, q1c.Timeframe, q1c.MuHatBps, q1c.ScoreLowerBound);
            ed60.ObserveRawCandidates(closeTime, rawCandidates.Count); // ED60: passive count of unified raw candidates (no-op unless on)
            var equityAtClose = cash + positions.Sum(p => Liquidation(p, lastH1[p.Symbol].BidC, lastH1[p.Symbol].AskC, closeTime));
            foreach (var sigShadow in rawCandidates)
            {
                if (sigShadow.Direction == 0 || !lastH1.TryGetValue(sigShadow.Symbol, out var shBar) || shBar.MidC <= 0m) continue;
                // Val 12: generic pre-shadow structural margin feasibility at current equity (0 hardcoded symbols).
                if (!terms.TryGetValue(sigShadow.Symbol, out var shTerms) ||
                    !IsShadowMarginFeasible(shTerms.MarginPerUnitEur, shTerms.Contract.MinimumUnits, equityAtClose))
                {
                    shadowMarginInfeasibleSkipped++;
                    continue;
                }
                var cmCtx = crossMarket.GetSymbolContext(sigShadow.Symbol);
                var feat = new[]
                {
                    FiniteOrZero(sigShadow.MuHatBps),
                    FiniteOrZero(sigShadow.ScoreLowerBound),
                    FiniteOrZero(sigShadow.SigmaHorizon * 10_000d),
                    FiniteOrZero(cmCtx.FactorUsd),
                    FiniteOrZero(cmCtx.FactorRisk),
                    FiniteOrZero(cmCtx.FactorEnergy),
                    FiniteOrZero(cmCtx.GlobalVolatility * 10_000d),
                    FiniteOrZero(cmCtx.AverageAbsoluteCorrelation),
                };
                var experts = new[]
                {
                    FiniteOrZero(sigShadow.MuHatBps),
                    FiniteOrZero(sigShadow.ScoreLowerBound),
                    FiniteOrZero(sigShadow.MuHatBps * (1d - 0.5d * FiniteOrZero(cmCtx.AverageAbsoluteCorrelation))),
                };
                var expCostBps = barCostBpsBySymbol.GetValueOrDefault(sigShadow.Symbol);
                CausalFinancingProfile? shFin = lastFinancingBySymbol.TryGetValue(sigShadow.Symbol, out var lsf) ? lsf : null;
                var sVol = ewmaRangeFracBySymbol.GetValueOrDefault(sigShadow.Symbol, 0d);
                var lVol = ewmaLongRangeFracBySymbol.GetValueOrDefault(sigShadow.Symbol, sVol);
                var shVolRatio = lVol > 1e-9d ? sVol / lVol : 1.0d;
                if (shadowReplay.EnqueueEpisode(new ShadowEpisodeCandidate(
                    sigShadow.Symbol, sigShadow.Direction, sigShadow.Horizon, shBar.MidC, expCostBps,
                    feat, experts, h1StepIndex, h1StepIndex + sigShadow.Horizon, closeTime, shFin,
                    sigShadow.FamilyId, sigShadow.Timeframe, Math.Abs(sigShadow.MuHatBps), shVolRatio)))
                {
                    shadowEnqueuedCount++;
                    q1?.ShadowEnqueued(h1StepIndex, closeTime, sigShadow.Symbol, sigShadow.Horizon, sigShadow.Direction);
                }
            }

            // DEFECT-3 fix: Phase A evaluates all active position management decisions AND all new candidates strictly
            // causally against the current H1 close state (zero future-price lookahead); Phase B commits next-M5 fills
            // only AFTER every decision at closeTime has been finalized.
            allocator.ObserveEquity(equityAtClose);
            var usedMarginAtClose = positions.Sum(p => p.MarginEur);

            // Build competing candidate snapshots for SEM-M1 opportunity-cost evaluation.
            var competingSnapshots = new List<CompetingCandidateSnapshot>(rawCandidates.Count);
            foreach (var sig in rawCandidates)
            {
                if (expQ1Arms.IsInformationalOnly(sig.Symbol)) continue; // EXP-Q1 C': no monetary role
                var st = terms[sig.Symbol];
                if (st.Exclusion is not null) continue;
                if (!lastH1.TryGetValue(sig.Symbol, out var sb) || sb.OpenMs + Hour != closeTime) continue;
                if (sb.AskC < sb.BidC || sb.BidC <= 0m) continue;
                if (Fx(st.Contract.QuoteAsset) is not { } sfx) continue;
                var scv = sfx.DebitToEur;
                var sMinU = st.Contract.MinimumUnits;
                var sStop = (decimal)sig.StopDistanceFraction * sb.MidC;
                var sSpread = sb.AskC - sb.BidC;
                var sSlip = Math.Max(sSpread, Math.Max(slippageBps / 10_000m * sb.MidC, Math.Max(0.001m * sStop, 0.00001m)));
                var sGap = GapQ99(gaps[sig.Symbol], st.AssetClass);
                var sGross = (decimal)Math.Abs(sig.MuHatBps) / 10_000m * sb.MidC * scv;
                var sEntryComm = Commission(st, sMinU, sb.BidC, sb.AskC, sig.Direction > 0, closeTime) / sMinU;
                var sExitComm = Commission(st, sMinU, sb.BidC, sb.AskC, sig.Direction < 0, closeTime) / sMinU;
                var sSwapRaw = NativeBrokerContractCosts.ObservedDailySwapEur(st.Contract, closeTime, closeTime + sig.Horizon * Hour, sig.Direction, sMinU,
                    st.AccountSwapFree, st.AccountType, st.MoneyDigits, st.PriceDigits,
                    _ => new NativeObservedRolloverQuote(sb.BidC, sfx), closeTime, SwapAccrualRounding.ExactFractional);
                if (sSwapRaw is not decimal sv) continue;
                var sSwapCost = sv < 0m ? -sv / sMinU : 0m;
                var sExpCost = sSpread * scv + sEntryComm + sExitComm + sSwapCost + 2m * slippageBps / 10_000m * sb.MidC * scv;
                var expNetEur = (sGross - sExpCost) * sMinU;
                if (expNetEur <= 0m) continue;
                var notionalEur = sMinU * sb.MidC * scv;
                var expNetBps = notionalEur > 0m ? (double)(expNetEur / notionalEur * 10_000m) : 0d;
                var entryCostBps = notionalEur > 0m ? (double)((sSpread * scv / 2m + sEntryComm + slippageBps / 10_000m * sb.MidC * scv) * sMinU / notionalEur * 10_000m) : 0d;
                var reqMargin = st.MarginPerUnitEur * sMinU;
                var reqRisk = NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(allocator.Config, st.Factor, sig.Symbol, sMinU, sStop, sSlip, sb.MidC, scv, sGap, true, sExitComm * sMinU, sEntryComm * sMinU); // Wave 1A (E258): allocator effective Core WCL at the minimum lot
                var rotCostEur = sExpCost * sMinU;
                competingSnapshots.Add(new CompetingCandidateSnapshot(
                    sig.Symbol, sig.FamilyId, sig.Timeframe, sig.Direction,
                    expNetBps, expNetEur, reqMargin, reqRisk, rotCostEur, Math.Max(0d, entryCostBps)));
            }

            // R1-M4 (SEM-M1 active in-loop): evaluate every open position with CleanSlateActivePositionManager.
            var pendingActiveActions = new List<(Position Pos, ActivePositionDecision Decision)>();
            var (apmBook, apmBookComplete) = (new List<CleanSlateExposure>(positions.Count), true); // Wave 1A (E258 / D1 / E461, audit m4): APM budget = ONE Core function, same inputs as Replay / Cloud
            foreach (var p in positions) if (lastH1.TryGetValue(p.Symbol, out var rb) && Fx(terms[p.Symbol].Contract.QuoteAsset) is not null && (p.Direction > 0 ? rb.BidC : rb.AskC) > 0m) apmBook.Add(Exposure(p, p.Direction > 0 ? rb.BidC : rb.AskC, closeTime)); else apmBookComplete = false; // Wave 1A m4: a held position without a live quote makes the budget fail-closed
            var apmBudget = NativeContinuousRiskAllocator.ActiveManagementBudgetEur(allocator.Config, equityAtClose, allocator.PeakKnown ? peakEquity : null, apmBook, apmBookComplete); // Wave 1A: single Core APM budget (0.50 E - usedMargin, E - F_t - Σ effective WCL)
            var usedRiskAtClose = positions.Sum(p =>
            {
                var pfx = Fx(terms[p.Symbol].Contract.QuoteAsset);
                var pcv = pfx?.DebitToEur ?? 0m;
                return pcv > 0m ? apmBudget.RiskOf(p.Id) : 0m; // Wave 1A: effective Core WCL of the same book the allocator sums
            });
            var freeMarginForApm = apmBudget.FreeMarginEur; // Wave 1A (E461): 50% margin cap budget, never the broker E - usedMargin
            var freeRiskForApm = usedRiskAtClose == apmBudget.UsedRiskEur ? apmBudget.FreeRiskBudgetEur : 0m; // Wave 1A: fail-closed unless the evaluated book IS the Core budget book

            foreach (var p in positions.OrderBy(x => x.Id, StringComparer.Ordinal).ToList())
            {
                if (closeTime <= p.EntryMs || p.FloorGuardPending || p.ExitDueMs > 0) continue;
                var st = terms[p.Symbol];
                if (st.Exclusion is not null) continue;
                if (!lastH1.TryGetValue(p.Symbol, out var hb) || hb.OpenMs + Hour != closeTime) continue;
                if (hb.AskC < hb.BidC || hb.BidC <= 0m) continue;
                if (Fx(st.Contract.QuoteAsset) is not { } pfx) continue;
                var pcv = pfx.DebitToEur;
                var curPx = p.Direction > 0 ? hb.BidC : hb.AskC;
                var unrealNet = Liquidation(p, hb.BidC, hb.AskC, closeTime) + p.SwapEur - p.EntryCommissionEur - p.EntrySlippageEur;
                if (unrealNet > p.BestUnrealizedNetEur) p.BestUnrealizedNetEur = unrealNet;

                var exitCommEst = Commission(st, p.Units, hb.BidC, hb.AskC, p.Direction < 0, closeTime);
                var exitSlipEst = slippageBps / 10_000m * curPx * p.Units * pcv;
                if (abFlags.ApplyPistaA(p, st, hb, exitCommEst, exitSlipEst, pcv, pendingActiveActions)) continue; // EXP-AB Track A: identity when off; new stop checked from t+1
                var exitHalfSpreadEst = Math.Max(0m, (hb.AskC - hb.BidC) * 0.5m) * p.Units * pcv;
                var closeCostEur = Math.Max(0m, exitHalfSpreadEst + exitCommEst + exitSlipEst);
                var notionalEur = p.Units * curPx * pcv;
                var closeCostBps = notionalEur > 0m ? (double)(closeCostEur / notionalEur * 10_000m) : 0d;
                var riskUsedEur = apmBudget.RiskOf(p.Id);
                var curVolBps = ewmaRangeFracBySymbol.TryGetValue(p.Symbol, out var rngF) && rngF > 0d ? rngF * 10_000d : Math.Max(1d, p.EntryVolatilityBps);
                var entryVolBps = p.EntryVolatilityBps > 0d ? p.EntryVolatilityBps : curVolBps;

                // Determine latest strictly causal signal for p.Symbol (MhTsr or MultiFamily).
                var curSigDir = p.Direction;
                var curSigConf = 0d;
                var remFrac = (decimal)Math.Max(0, p.Horizon - p.BarsHeld) / Math.Max(1, p.Horizon);
                var residualEdgeEur = p.InitialExpectedEdgeEur * remFrac;
                var residualEdgeBps = notionalEur > 0m ? (double)(residualEdgeEur / notionalEur * 10_000m) : 0d;

                if (isExecutiveSignalMode || signalEngineMode == SignalEngineMode.CausalOnlineRls)
                {
                    var activeApmSignals = isExecutiveSignalMode ? compactManagementSignals : rlsSignals;
                    var bestRlsSig = activeApmSignals
                        .Where(s => s.Symbol == p.Symbol && s.Direction != 0 && s.EdgeLcbBps > 0d)
                        .OrderByDescending(s => s.ScoreLowerBound)
                        .FirstOrDefault();
                    if (bestRlsSig is not null)
                    {
                        curSigDir = bestRlsSig.Direction;
                        curSigConf = Math.Clamp(bestRlsSig.ScoreLowerBound / (1d + bestRlsSig.ScoreLowerBound), 0d, 1d);
                        (residualEdgeBps, residualEdgeEur) = ComputeCausalResidualEdge(
                            p.Direction, curSigDir, curSigConf, bestRlsSig.EdgeLcbBps,
                            residualEdgeBps, residualEdgeEur, notionalEur, Wave2AntiChurnApmConfig.SignalReversalMinConfidence);
                        (residualEdgeBps, residualEdgeEur) = expQ1Arms.ApplyResidualHorizon(p.Direction, curSigDir, p.Horizon - p.BarsHeld, bestRlsSig.HorizonHours, residualEdgeBps, residualEdgeEur);
                    }
                }
                else
                {
                    var bestSymSig = signals
                        .Where(s => s.Symbol == p.Symbol && s.Direction != 0 && (!requireMature || s.Mature))
                        .OrderByDescending(s => s.ScoreLowerBound)
                        .FirstOrDefault();
                    var bestMfSig = mfRes?.Candidates
                        .Where(c => c.Symbol == p.Symbol && c.Direction != 0)
                        .OrderByDescending(c => c.ExpectedNetEdgeBps)
                        .FirstOrDefault();
                    if (bestSymSig is not null && bestSymSig.ScoreLowerBound > 0d)
                    {
                        curSigDir = bestSymSig.Direction;
                        curSigConf = Math.Clamp(bestSymSig.ScoreLowerBound / (1d + bestSymSig.ScoreLowerBound), 0d, 1d);
                        (residualEdgeBps, residualEdgeEur) = ComputeCausalResidualEdge(
                            p.Direction, curSigDir, curSigConf, bestSymSig.MuHatBps,
                            residualEdgeBps, residualEdgeEur, notionalEur, Wave2AntiChurnApmConfig.SignalReversalMinConfidence);
                        (residualEdgeBps, residualEdgeEur) = expQ1Arms.ApplyResidualHorizon(p.Direction, curSigDir, p.Horizon - p.BarsHeld, bestSymSig.Horizon, residualEdgeBps, residualEdgeEur);
                    }
                    else if (bestMfSig is not null)
                    {
                        curSigDir = bestMfSig.Direction;
                        curSigConf = Math.Clamp(bestMfSig.Confidence, 0d, 1d);
                        (residualEdgeBps, residualEdgeEur) = ComputeCausalResidualEdge(
                            p.Direction, curSigDir, curSigConf, bestMfSig.ExpectedNetEdgeBps,
                            residualEdgeBps, residualEdgeEur, notionalEur, Wave2AntiChurnApmConfig.SignalReversalMinConfidence);
                        (residualEdgeBps, residualEdgeEur) = expQ1Arms.ApplyResidualHorizon(p.Direction, curSigDir, p.Horizon - p.BarsHeld, bestMfSig.SuggestedHorizonHours, residualEdgeBps, residualEdgeEur);
                    }
                }

                var posSnap = new OpenPositionSnapshot(
                    PositionId: p.Id,
                    Symbol: p.Symbol,
                    Side: p.Direction,
                    CurrentVolume: p.Units,
                    MinVolume: st.Contract.MinimumUnits,
                    VolumeStep: st.Contract.VolumeStepUnits,
                    EntryPrice: p.EntryExec,
                    CurrentPrice: curPx,
                    UnrealizedNetEur: unrealNet,
                    RealizedSoFarEur: p.RealizedSoFarEur,
                    CurrentExpectedResidualEdgeBps: residualEdgeBps,
                    ExpectedResidualEdgeEur: residualEdgeEur,
                    CurrentSignalDirection: curSigDir,
                    SignalConfidence: curSigConf,
                    CloseCostEur: closeCostEur,
                    CloseCostBps: closeCostBps,
                    MarginUsedEur: p.MarginEur,
                    RiskBudgetUsedEur: riskUsedEur,
                    CurrentVolatilityBps: curVolBps,
                    EntryVolatilityBps: entryVolBps,
                    HoldingBars: p.BarsHeld,
                    BestUnrealizedNetEur: p.BestUnrealizedNetEur,
                    InitialExpectedEdgeEur: p.InitialExpectedEdgeEur);

                var apmDec = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(
                    posSnap, competingSnapshots, freeMarginForApm, freeRiskForApm, Wave2AntiChurnApmConfig));
                apmEvaluations++;
                if (!apmDec.InputValid) continue;

                if (apmDec.Action == ActivePositionAction.Hold)
                {
                    apmHoldDecisions++;
                    continue;
                }
                if (apmDec.Action == ActivePositionAction.Close)
                {
                    apmCloseDecisions++;
                    if (apmDec.ExitReason == CleanSlateActivePositionManager.ExitReasonOpportunityRotation)
                        apmRotationDecisions++;
                    pendingActiveActions.Add((p, apmDec));
                    // Track A PR-A1 R2 (R1-m3): no premature release of margin/risk before the PendingClose fill, so a
                    // second APM rotation on the same H1 tick cannot consume unreleased capital.
                }
                else if (apmDec.Action == ActivePositionAction.Reduce)
                {
                    apmReduceDecisions++;
                    pendingActiveActions.Add((p, apmDec));
                }
            }

            // Track A PR-A1 (A2): a decided close is only PendingClose until its fill; its margin, stop/stress WCL and
            // direction remain locked in the decision book (no premature release funding new entries).
            var remainingPositions = positions.ToList();
            usedMarginAtClose = remainingPositions.Sum(p => p.MarginEur);
            var decisionBook = remainingPositions.Select(p => Exposure(p, p.Direction > 0 ? lastH1[p.Symbol].BidC : lastH1[p.Symbol].AskC, closeTime)).ToList();

            if (s1Flags.Enabled)
            {
                var s1Book = decisionBook.ToList(); // EXP-S1: decision-time book snapshot (read-only feasibility label)
                foreach (var s1c in rawCandidates)
                {
                    if (!lastH1.TryGetValue(s1c.Symbol, out var s1b) || s1b.OpenMs + Hour != closeTime || s1b.AskC < s1b.BidC || s1b.BidC <= 0m) continue;
                    var s1t = terms[s1c.Symbol];
                    var s1fx = Fx(s1t.Contract.QuoteAsset);
                    var s1cv = s1fx?.DebitToEur ?? 0m;
                    var s1minU = s1t.Contract.MinimumUnits;
                    var s1notional = s1minU * s1b.MidC * s1cv;
                    var s1comm = s1minU > 0m ? Commission(s1t, s1minU, s1b.BidC, s1b.AskC, s1c.Direction > 0, closeTime) + Commission(s1t, s1minU, s1b.BidC, s1b.AskC, s1c.Direction < 0, closeTime) : 0m;
                    var s1commBps = s1notional > 0m ? (double)(s1comm / s1notional * 10_000m) : 0d;
                    var s1swap = s1fx is null ? null : NativeBrokerContractCosts.ObservedDailySwapEur(s1t.Contract, closeTime, closeTime + s1c.Horizon * Hour, s1c.Direction, s1minU,
                        s1t.AccountSwapFree, s1t.AccountType, s1t.MoneyDigits, s1t.PriceDigits,
                        _ => new NativeObservedRolloverQuote(s1b.BidC, s1fx), closeTime, SwapAccrualRounding.ExactFractional);
                    var s1swapBps = s1swap is decimal s1sv && s1sv < 0m && s1notional > 0m ? (double)(-s1sv / s1notional * 10_000m) : 0d;
                    var s1stop = (decimal)s1c.StopDistanceFraction * s1b.MidC;
                    var s1spread = s1b.AskC - s1b.BidC;
                    var s1slip = Math.Max(s1spread, Math.Max(slippageBps / 10_000m * s1b.MidC, Math.Max(0.001m * s1stop, 0.00001m)));
                    Func<string>? s1feas = null;
                    if (s1fx is not null)
                        s1feas = () => MinimumLotFeasibility.Check(allocator, equityAtClose, usedMarginAtClose, s1Book, new CleanSlateCandidate(s1c.Symbol, s1t.Factor, s1c.FamilyId, s1c.Direction, s1c.Direction > 0 ? s1b.AskC : s1b.BidC, s1stop, s1slip, s1cv,
                            GapQ99(gaps[s1c.Symbol], s1t.AssetClass), CanCross(gaps[s1c.Symbol], closeTime, s1t.AssetClass), Commission(s1t, s1minU, s1b.BidC, s1b.AskC, s1c.Direction > 0, closeTime) / s1minU, Commission(s1t, s1minU, s1b.BidC, s1b.AskC, s1c.Direction < 0, closeTime) / s1minU, 0m, 0m, 0m,
                            s1t.MarginPerUnitEur, s1minU, s1t.Contract.VolumeStepUnits, s1t.Contract.MaximumUnits, s1c.ScoreLowerBound, s1b.MidC));
                    s1Flags.Stage(s1c.Symbol, s1c.Direction, s1c.Horizon, closeTime, s1b.BidC, s1b.AskC, s1stop, s1slip, s1commBps, 2d * (double)slippageBps, s1swapBps, s1feas);
                }
            }
            var openRiskBook = remainingPositions.Select(p =>
            {
                var pfx = Fx(terms[p.Symbol].Contract.QuoteAsset);
                var pcv = pfx?.DebitToEur ?? 0m;
                return new PortfolioRiskExposure(
                    p.Symbol,
                    p.Direction,
                    (double)(pcv > 0m ? NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(allocator.Config, Exposure(p, lastH1.TryGetValue(p.Symbol, out var rb) && (p.Direction > 0 ? rb.BidC : rb.AskC) > 0m ? (p.Direction > 0 ? rb.BidC : rb.AskC) : p.EntryExec, closeTime)) : 0m)); // Wave 1A (E258): ranker risk = allocator effective Core WCL (same Exposure(...) as the FloorGuard)
            }).ToList();
            var activeDirections = PortfolioCandidateRanker.BuildOpenSymbolDirections(openRiskBook);

            // C4: rank unified candidates (MH-TSR + MultiFamily/MTF) by ExpectedNetEur / MarginalPortfolioWclEur with max 1 net direction per symbol.
            var signalByKey = new Dictionary<(string Symbol, int Horizon, int Direction), UnifiedEvalCandidate>();
            var rankInputs = new List<PortfolioCandidateInput>(rawCandidates.Count);
            foreach (var sig in rawCandidates)
            {
                signalByKey[(sig.Symbol, sig.Horizon, sig.Direction)] = sig;
                // EXP-Q1 C': informational only, never ranked or admitted (no-op when the arm is off)
                if (s1Flags.Enabled && expQ1Arms.IsInformationalOnly(sig.Symbol)) s1Flags.Resolve(closeTime, sig.Symbol, sig.Horizon, sig.Direction, ExpQ1ArmFlags.RejectInformationalOnly); // EXP-S1 passive final reason
                if (expQ1Arms.IsInformationalOnly(sig.Symbol)) { expQ1Arms.InformationalOnlyRejects++; decisions[ExpQ1ArmFlags.RejectInformationalOnly] = decisions.GetValueOrDefault(ExpQ1ArmFlags.RejectInformationalOnly) + 1; q1?.Decision("H1", closeTime, sig.Symbol, sig.Horizon, sig.Direction, ExpQ1ArmFlags.RejectInformationalOnly); continue; }
                var st = terms[sig.Symbol];
                // M31-m4: reject excluded/invalid candidates directly with exact skip reason before RankCandidates (no artificial placeholder).
                if (s1Flags.Enabled && st.Exclusion is not null) s1Flags.Resolve(closeTime, sig.Symbol, sig.Horizon, sig.Direction, "SKIP_SYMBOL_EXCLUDED_" + st.Exclusion); // EXP-S1 passive final reason
                if (st.Exclusion is not null) { decisions["SKIP_SYMBOL_EXCLUDED_" + st.Exclusion] = decisions.GetValueOrDefault("SKIP_SYMBOL_EXCLUDED_" + st.Exclusion) + 1; q1?.Decision("H1", closeTime, sig.Symbol, sig.Horizon, sig.Direction, "SKIP_SYMBOL_EXCLUDED_" + st.Exclusion); continue; }
                if (s1Flags.Enabled && (!lastH1.TryGetValue(sig.Symbol, out var s1sb) || s1sb.OpenMs + Hour != closeTime)) s1Flags.Resolve(closeTime, sig.Symbol, sig.Horizon, sig.Direction, "SKIP_NO_FRESH_QUOTE"); // EXP-S1 passive final reason
                if (!lastH1.TryGetValue(sig.Symbol, out var sb) || sb.OpenMs + Hour != closeTime) { decisions["SKIP_NO_FRESH_QUOTE"] = decisions.GetValueOrDefault("SKIP_NO_FRESH_QUOTE") + 1; q1?.Decision("H1", closeTime, sig.Symbol, sig.Horizon, sig.Direction, "SKIP_NO_FRESH_QUOTE"); continue; }
                if (s1Flags.Enabled && (sb.AskC < sb.BidC || sb.BidC <= 0m)) s1Flags.Resolve(closeTime, sig.Symbol, sig.Horizon, sig.Direction, "SKIP_CROSSED_DECISION_QUOTE"); // EXP-S1 passive final reason
                if (sb.AskC < sb.BidC || sb.BidC <= 0m) { decisions["SKIP_CROSSED_DECISION_QUOTE"] = decisions.GetValueOrDefault("SKIP_CROSSED_DECISION_QUOTE") + 1; q1?.Decision("H1", closeTime, sig.Symbol, sig.Horizon, sig.Direction, "SKIP_CROSSED_DECISION_QUOTE"); continue; }
                if (s1Flags.Enabled && Fx(st.Contract.QuoteAsset) is null) s1Flags.Resolve(closeTime, sig.Symbol, sig.Horizon, sig.Direction, "SKIP_FX_CONVERSION_UNKNOWN"); // EXP-S1 passive final reason
                if (Fx(st.Contract.QuoteAsset) is not { } sfx) { decisions["SKIP_FX_CONVERSION_UNKNOWN"] = decisions.GetValueOrDefault("SKIP_FX_CONVERSION_UNKNOWN") + 1; q1?.Decision("H1", closeTime, sig.Symbol, sig.Horizon, sig.Direction, "SKIP_FX_CONVERSION_UNKNOWN"); continue; }
                var scv = sfx.DebitToEur;
                var sMinU = st.Contract.MinimumUnits;
                var sStop = (decimal)sig.StopDistanceFraction * sb.MidC;
                var sSpread = sb.AskC - sb.BidC;
                var sSlip = Math.Max(sSpread, Math.Max(slippageBps / 10_000m * sb.MidC, Math.Max(0.001m * sStop, 0.00001m)));
                var sGap = GapQ99(gaps[sig.Symbol], st.AssetClass);
                var sGross = (decimal)Math.Abs(sig.MuHatBps) / 10_000m * sb.MidC * scv;
                var sRefCommU = st.Contract.PreciseMinimumWire is > 0L
                    ? Math.Min(st.Contract.MaximumUnits, Math.Max(sMinU, sMinU * 10m))
                    : sMinU;
                var sEntryComm = Commission(st, sRefCommU, sb.BidC, sb.AskC, sig.Direction > 0, closeTime) / sRefCommU;
                var sExitComm = Commission(st, sRefCommU, sb.BidC, sb.AskC, sig.Direction < 0, closeTime) / sRefCommU;
                var sSwapRaw = NativeBrokerContractCosts.ObservedDailySwapEur(st.Contract, closeTime, closeTime + sig.Horizon * Hour, sig.Direction, sMinU,
                    st.AccountSwapFree, st.AccountType, st.MoneyDigits, st.PriceDigits,
                    _ => new NativeObservedRolloverQuote(sb.BidC, sfx), closeTime, SwapAccrualRounding.ExactFractional);
                if (s1Flags.Enabled && sSwapRaw is not decimal) s1Flags.Resolve(closeTime, sig.Symbol, sig.Horizon, sig.Direction, "SKIP_SWAP_UNPRICEABLE"); // EXP-S1 passive final reason
                if (sSwapRaw is not decimal sv) { decisions["SKIP_SWAP_UNPRICEABLE"] = decisions.GetValueOrDefault("SKIP_SWAP_UNPRICEABLE") + 1; q1?.Decision("H1", closeTime, sig.Symbol, sig.Horizon, sig.Direction, "SKIP_SWAP_UNPRICEABLE"); continue; }
                var sSwapCost = sv < 0m ? -sv / sMinU : 0m;
                var sExpCost = sSpread * scv + sEntryComm + sExitComm + sSwapCost + 2m * slippageBps / 10_000m * sb.MidC * scv;
                var expNetEur = (double)((sGross - sExpCost) * sMinU);
                var standaloneWclEur = (double)NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(allocator.Config, st.Factor, sig.Symbol, sMinU, sStop, sSlip, sb.MidC, scv, sGap, true, sExitComm * sMinU, sEntryComm * sMinU); // Wave 1A (E258): single Core WCL
                rankInputs.Add(new PortfolioCandidateInput(sig.Symbol, sig.Horizon, sig.Direction, expNetEur, standaloneWclEur, sig.ScoreLowerBound));
            }
            var rankedCandidates = PortfolioCandidateRanker.RankCandidates(rankInputs, openRiskBook, crossMarket.GetCorrelation);
            var candidates = new List<UnifiedEvalCandidate>(rankedCandidates.Count);
            foreach (var rc in rankedCandidates)
            {
                if (!rc.Eligible)
                {
                    decisions[rc.Reason] = decisions.GetValueOrDefault(rc.Reason) + 1;
                    q1?.Decision("H1", closeTime, rc.Candidate.Symbol, rc.Candidate.HorizonHours, rc.Candidate.Direction, rc.Reason);
                    s1Flags.Resolve(closeTime, rc.Candidate.Symbol, rc.Candidate.HorizonHours, rc.Candidate.Direction, rc.Reason); // EXP-S1 passive final reason
                    continue;
                }
                if (signalByKey.TryGetValue((rc.Candidate.Symbol, rc.Candidate.HorizonHours, rc.Candidate.Direction), out var sig))
                    candidates.Add(sig);
            }

            var pendingSymbolHorizons = new HashSet<(string Symbol, int Horizon)>();
            var pendingFills = new List<(UnifiedEvalCandidate Signal, SymbolTerms Terms, decimal Units, decimal Cv, decimal StopDistance, decimal SlipReserve, decimal GapQ, bool CanCross, decimal ExpectedNetEur, double PredictedGrossBps, decimal SigmaEurPerUnit)>();
            var breaker = CleanSlateFamilyCircuitBreaker.Evaluate(closeTime, closedIr);
            var effectivePeakAtClose = Math.Max(peakEquity, equityAtClose);
            var ddThrottle = CausalUnitEconomicsGovernance.ComputeProgressiveDdThrottle(equityAtClose, effectivePeakAtClose, Wave2DdThrottleConfig);
            if (ddThrottle.IsThrottled) val8DdThrottleSteps++;
            if (ddThrottle.IsRecoveryMode) val8DdRecoverySteps++;
            if (ddThrottle.WclCapMultiplier < val8MinWclCapMultiplierObserved) val8MinWclCapMultiplierObserved = ddThrottle.WclCapMultiplier;
            var twoTierCaps = CausalUnitEconomicsGovernance.ComputeTwoTierRiskCaps(
                equityAtClose, effectivePeakAtClose, wclCapMultiplier: ddThrottle.WclCapMultiplier);
            twoTierCaps = c1Flags.UnifiedCaps(twoTierCaps, equityAtClose, effectivePeakAtClose, ddThrottle.WclCapMultiplier); // EXP-C1: identity when off

            foreach (var s in candidates)
            {
                void Count(string reason) { decisions[reason] = decisions.GetValueOrDefault(reason) + 1; q1?.Decision("H1", closeTime, s.Symbol, s.Horizon, s.Direction, reason); }
                void S1Resolve(string reason) { if (s1Flags.Enabled && !reason.StartsWith("ADMIT", StringComparison.Ordinal)) s1Flags.Resolve(closeTime, s.Symbol, s.Horizon, s.Direction, reason); } // EXP-S1 passive; admitted candidates resolved at fill
                var t = terms[s.Symbol];
                if (s1Flags.Enabled && (t.Exclusion is not null)) S1Resolve("SKIP_SYMBOL_EXCLUDED_" + t.Exclusion); // EXP-S1 passive final reason
                if (t.Exclusion is not null) { Count("SKIP_SYMBOL_EXCLUDED_" + t.Exclusion); continue; }
                if (s1Flags.Enabled && !PortfolioCandidateRanker.TryValidateSymbolDirection(s.Symbol, s.Direction, activeDirections, out var s1DirReject)) S1Resolve(s1DirReject); // EXP-S1 passive final reason
                if (!PortfolioCandidateRanker.TryValidateSymbolDirection(s.Symbol, s.Direction, activeDirections, out var dirReject))
                { Count(dirReject); continue; }
                if (s1Flags.Enabled && (remainingPositions.Any(p => p.Symbol == s.Symbol && p.Horizon == s.Horizon) || pendingSymbolHorizons.Contains((s.Symbol, s.Horizon)))) S1Resolve("SKIP_ALREADY_OPEN_SYMBOL_HORIZON"); // EXP-S1 passive final reason
                if (remainingPositions.Any(p => p.Symbol == s.Symbol && p.Horizon == s.Horizon) || pendingSymbolHorizons.Contains((s.Symbol, s.Horizon)))
                { Count("SKIP_ALREADY_OPEN_SYMBOL_HORIZON"); continue; }
                var bar = lastH1[s.Symbol];
                if (s1Flags.Enabled && (bar.OpenMs + Hour != closeTime)) S1Resolve("SKIP_NO_FRESH_QUOTE"); // EXP-S1 passive final reason
                if (bar.OpenMs + Hour != closeTime) { Count("SKIP_NO_FRESH_QUOTE"); continue; }
                if (s1Flags.Enabled && (bar.AskC < bar.BidC || bar.BidC <= 0m)) S1Resolve("SKIP_CROSSED_DECISION_QUOTE"); // EXP-S1 passive final reason
                if (bar.AskC < bar.BidC || bar.BidC <= 0m) { Count("SKIP_CROSSED_DECISION_QUOTE"); continue; }
                var fxd = Fx(t.Contract.QuoteAsset);
                if (s1Flags.Enabled && (fxd is null)) S1Resolve("SKIP_FX_CONVERSION_UNKNOWN"); // EXP-S1 passive final reason
                if (fxd is null) { Count("SKIP_FX_CONVERSION_UNKNOWN"); continue; }
                var cv = fxd.DebitToEur;
                var refExec = s.Direction > 0 ? bar.AskC : bar.BidC;
                var spread = bar.AskC - bar.BidC;
                var stopDistance = (decimal)s.StopDistanceFraction * bar.MidC;
                if (s1Flags.Enabled && (stopDistance <= 0m)) S1Resolve("SKIP_ZERO_STOP"); // EXP-S1 passive final reason
                if (stopDistance <= 0m) { Count("SKIP_ZERO_STOP"); continue; }
                var slipReserve = Math.Max(spread, Math.Max(slippageBps / 10_000m * bar.MidC, Math.Max(0.001m * stopDistance, 0.00001m)));
                var g = gaps[s.Symbol];
                var gapQ = GapQ99(g, t.AssetClass);
                var canCross = CanCross(g, closeTime, t.AssetClass);
                var minU = t.Contract.MinimumUnits;
                // MQR-4 P1: include expected adverse swap cost over the declared horizon [closeTime, closeTime + H] in edge gate.
                // MAI-20 R1-m1: an unpriceable expected swap (null) rejects the candidate fail-closed, never treated as 0.
                var expectedSwapMinU = NativeBrokerContractCosts.ObservedDailySwapEur(t.Contract, closeTime, closeTime + s.Horizon * Hour, s.Direction, minU,
                    t.AccountSwapFree, t.AccountType, t.MoneyDigits, t.PriceDigits,
                    _ => new NativeObservedRolloverQuote(bar.BidC, fxd), closeTime, SwapAccrualRounding.ExactFractional);
                if (s1Flags.Enabled && (expectedSwapMinU is not decimal)) S1Resolve("SKIP_SWAP_UNPRICEABLE"); // EXP-S1 passive final reason
                if (expectedSwapMinU is not decimal expectedSwapValue) { Count("SKIP_SWAP_UNPRICEABLE"); continue; }
                var expectedSwapCostPerUnit = expectedSwapValue < 0m ? -expectedSwapValue / minU : 0m;
                var sigmaCycle = (decimal)s.SigmaHorizon * bar.MidC * cv;
                if (s1Flags.Enabled && (sigmaCycle <= 0m)) S1Resolve("SKIP_ZERO_SIGMA"); // EXP-S1 passive final reason
                if (sigmaCycle <= 0m) { Count("SKIP_ZERO_SIGMA"); continue; }

                // Val 8 Component B: Causal liquidity spread spike filter & soft-demote adapter
                var curSpreadBps = bar.MidC > 0m ? (double)(spread / bar.MidC * 10_000m) : 0d;
                if (s1Flags.Enabled && (!unitEconAdapter.PassesLiquiditySpreadFilter(s.Symbol, curSpreadBps))) S1Resolve("REJECT_CAUSAL_LIQUIDITY_SPREAD_SPIKE"); // EXP-S1 passive final reason
                if (!unitEconAdapter.PassesLiquiditySpreadFilter(s.Symbol, curSpreadBps))
                { val8LiquiditySpreadRejects++; Count("REJECT_CAUSAL_LIQUIDITY_SPREAD_SPIKE"); continue; }

                var minNotionalEur = minU * bar.MidC * cv;
                var entryCommMinU = Commission(t, minU, bar.BidC, bar.AskC, s.Direction > 0, closeTime);
                var exitCommMinU = Commission(t, minU, bar.BidC, bar.AskC, s.Direction < 0, closeTime);
                var commBpsMinU = minNotionalEur > 0m ? (double)((entryCommMinU + exitCommMinU) / minNotionalEur * 10_000m) : 0d;
                var swapBpsMinU = minNotionalEur > 0m ? (double)(expectedSwapCostPerUnit * minU / minNotionalEur * 10_000m) : 0d;
                var trueCostBps = edgeCalibrator.ComputeTrueRoundTripCostBps(curSpreadBps, commBpsMinU, swapBpsMinU, (double)slippageBps, s.Symbol);

                var adapterEval = unitEconAdapter.EvaluateTuple(s.Symbol, s.FamilyId, s.Timeframe, ddThrottle.MinAdapterTrustMultiplier, closeTime);
                adapterEval = abFlags.ApplyClassPooling(adapterEval, t.AssetClass, s.Symbol, s.FamilyId, s.Timeframe, closeTime); // EXP-AB+C1 V3 Factor A: OR rule (symbol || class x family x horizon soft-demoted), strictly more restrictive; identity unless V3 A is on
                if (s1Flags.Enabled && (!adapterEval.Admitted)) S1Resolve(adapterEval.ReasonCode); // EXP-S1 passive final reason
                if (!adapterEval.Admitted)
                { val8AdapterSoftDemoteRejects++; Count(adapterEval.ReasonCode); continue; }
                if (abFlags.RejectStopGeometry(s.Symbol, s.FamilyId, s.Horizon, s.Direction, t.AssetClass, closeTime, h1StepIndex)) { S1Resolve(ExpAbFlags.ReasonStopGeometryClamped); Count(ExpAbFlags.ReasonStopGeometryClamped); continue; } // EXP-AB+C1 V4 Factor G: reject a Track B candidate whose requested stop exceeds the 2.5% cap (identity unless V4 G is on)

                // Val 9 Two-Tier Pre-Allocator Risk Cap (Tier 1 Stop-Only + Tier 2 Total Stress-WCL, incl. DD-Throttle).
                var minLotStopOnlyPerUnitEur = CausalUnitEconomicsGovernance.ComputeExactStopOnlyWclPerUnitEur(
                    stopDistance, slipReserve, cv, entryCommMinU / minU, exitCommMinU / minU, spread);
                var minLotWclPerUnitEur = CausalUnitEconomicsGovernance.ComputeExactAllocatorWclPerUnitEur(
                    allocator.Config, t.Factor, s.Symbol, refExec, stopDistance, slipReserve, cv, gapQ, canCross,
                    entryCommMinU / minU, exitCommMinU / minU);
                var minLotWclEur = minLotWclPerUnitEur > 0m ? minLotWclPerUnitEur * minU : decimal.MaxValue;
                var (preCapUnits, preCapReject) = CausalUnitEconomicsGovernance.ComputeMaxVolumeForTwoTierCaps(
                    twoTierCaps, minLotStopOnlyPerUnitEur, minLotWclPerUnitEur, minU, t.Contract.VolumeStepUnits, t.Contract.MaximumUnits);
                if (preCapUnits < minU)
                {
                    val8SinglePosWclCapRejects++;
                    if (preCapReject == CausalUnitEconomicsGovernance.RejectTwoTierStopCap) val9TwoTierStopCapRejects++;
                    else if (preCapReject == CausalUnitEconomicsGovernance.RejectTwoTierStressWclCap) val9TwoTierStressCapRejects++;
                    Count(string.IsNullOrEmpty(preCapReject) ? CausalUnitEconomicsGovernance.RejectSinglePositionWclCap : preCapReject);
                    S1Resolve(string.IsNullOrEmpty(preCapReject) ? CausalUnitEconomicsGovernance.RejectSinglePositionWclCap : preCapReject); // EXP-S1 passive final reason
                    continue;
                }

                // Val 8 Component A: Empirical Bayes EWMA calibrated gross edge (strictly causal)
                var shortVolS = ewmaRangeFracBySymbol.GetValueOrDefault(s.Symbol, 0d);
                var longVolS = ewmaLongRangeFracBySymbol.GetValueOrDefault(s.Symbol, shortVolS);
                var volRatioS = longVolS > 1e-9d ? shortVolS / longVolS : 1.0d;
                var volRegS = edgeCalibrator.ClassifyVolatilityRegime(volRatioS);
                w1bFlags.AdvanceClock(edgeCalibrator, closeTime); // Wave 1B: causal decision clock for idle decay; identity when off
                var rawGrossBps = CalibratorPredictionScale.UncalibratedGrossPredictionBps(s.MuHatBps);
                if (s1Flags.Enabled && (!double.IsFinite(rawGrossBps))) S1Resolve("REJECT_NON_FINITE_GROSS_PREDICTION"); // EXP-S1 passive final reason
                if (!double.IsFinite(rawGrossBps)) { Count("REJECT_NON_FINITE_GROSS_PREDICTION"); continue; }
                // Track A PR-A1 (A1): stop-tail EWMA is part of the candidate cost seen by the allocator (same as XIX-A).
                var stopTailBpsCand = edgeCalibrator.GetStopTailCostBps(s.Symbol, curSpreadBps);
                if (s1Flags.Enabled && (!double.IsFinite(stopTailBpsCand) || stopTailBpsCand < 0d)) S1Resolve("REJECT_STOP_TAIL_UNPRICEABLE"); // EXP-S1 passive final reason
                if (!double.IsFinite(stopTailBpsCand) || stopTailBpsCand < 0d) { Count("REJECT_STOP_TAIL_UNPRICEABLE"); continue; }
                var stopTailPerUnitEurCand = TrackACostAccounting.StopTailPerUnitEur(stopTailBpsCand, bar.MidC, cv);
                var calEst = edgeCalibrator.CalibrateGrossEdgeBps(CalibratorFamilyKey(terms[s.Symbol].AssetClass, s.FamilyId), s.Timeframe, volRegS, rawGrossBps);
                var warmupBlendW = Math.Min(10.0d, calEst.EffectiveObservations) / 10.0d;
                warmupBlendW = w1bFlags.WarmupBlendWeight(calEst, warmupBlendW, edgeCalibrator, closeTime); // Wave 1B (F1): an idle-decayed cell never re-admits the raw signal, fail-closed to the prior; identity when off
                var calibratedGrossBps = (warmupBlendW * calEst.CalibratedGrossEdgeBps + (1.0d - warmupBlendW) * rawGrossBps) * adapterEval.TrustMultiplier;
                var grossPerUnit = (decimal)calibratedGrossBps / 10_000m * bar.MidC * cv;

                CleanSlateCandidate BuildCandidate(decimal quoteUnits)
                {
                    var uq = quoteUnits >= minU ? quoteUnits : minU;
                    var entryCpu = Commission(t, uq, bar.BidC, bar.AskC, s.Direction > 0, closeTime) / uq;
                    var exitCpu = Commission(t, uq, bar.BidC, bar.AskC, s.Direction < 0, closeTime) / uq;
                    var expCost = TrackACostAccounting.ExpectedRoundTripCostPerUnitEur(spread, cv, entryCpu, exitCpu,
                        expectedSwapCostPerUnit, slippageBps, bar.MidC, stopTailPerUnitEurCand);
                    // Val 9: Cap MaxVolumeUnits deterministically to BOTH tiers (StopRiskCap + StressWclCap, incl. DD-Throttle)
                    // so multi-lot allocations can NEVER bypass either risk tier.
                    var perUnitStopWcl = CausalUnitEconomicsGovernance.ComputeExactStopOnlyWclPerUnitEur(
                        stopDistance, slipReserve, cv, entryCpu, exitCpu, spread);
                    var perUnitWcl = CausalUnitEconomicsGovernance.ComputeExactAllocatorWclPerUnitEur(
                        allocator.Config, t.Factor, s.Symbol, refExec, stopDistance, slipReserve, cv, gapQ, canCross, entryCpu, exitCpu);
                    var (capMaxUnits, _) = CausalUnitEconomicsGovernance.ComputeMaxVolumeForTwoTierCaps(
                        twoTierCaps, perUnitStopWcl, perUnitWcl, minU, t.Contract.VolumeStepUnits, t.Contract.MaximumUnits);
                    var effectiveMaxUnits = capMaxUnits >= minU ? Math.Min(t.Contract.MaximumUnits, capMaxUnits) : minU;
                    return new CleanSlateCandidate(s.Symbol, t.Factor, s.FamilyId, s.Direction, refExec, stopDistance, slipReserve, cv,
                        gapQ, canCross, entryCpu, exitCpu, grossPerUnit, expCost, sigmaCycle,
                        t.MarginPerUnitEur, minU, t.Contract.VolumeStepUnits, effectiveMaxUnits, s.ScoreLowerBound, bar.MidC);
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
                ed60.ObserveAllocator(closeTime, s.Symbol, s.Horizon, s.Direction, s.FamilyId, t.AssetClass, rawGrossBps, calEst.CalibratedGrossEdgeBps, calEst.EffectiveObservations, warmupBlendW, adapterEval.TrustMultiplier, calibratedGrossBps, stopTailBpsCand, bar.MidC, cv, cand.ExpectedGrossPerUnitEur, cand.ExpectedCostPerUnitEur, stopTailPerUnitEurCand, decision.Reason, decision.VolumeUnits, decision.BreakerTripped, minU, preCapUnits, decision.FrontierVolume, equityAtClose); // ED60: passive allocator input decomposition (adaptive memory channels; no-op unless on)
                if (decision.Admitted && decision.VolumeUnits > 0m)
                {
                    // Val 9 post-allocator fail-closed guard on BOTH tiers: guarantee StopRisk <= StopRiskCapEur AND
                    // WorstCaseNewEur <= StressWclCapEur across ALL paths (multi-lot, breaker min-vol, non-linear comm, DD-Throttle).
                    var execEntryCpu = Commission(t, decision.VolumeUnits, bar.BidC, bar.AskC, s.Direction > 0, closeTime) / decision.VolumeUnits;
                    var execExitCpu = Commission(t, decision.VolumeUnits, bar.BidC, bar.AskC, s.Direction < 0, closeTime) / decision.VolumeUnits;
                    var execStopOnlyPerUnitEur = CausalUnitEconomicsGovernance.ComputeExactStopOnlyWclPerUnitEur(
                        stopDistance, slipReserve, cv, execEntryCpu, execExitCpu, spread);
                    if (!CausalUnitEconomicsGovernance.PassesPostAllocatorTwoTierGuard(
                            twoTierCaps, decision.VolumeUnits, execStopOnlyPerUnitEur, decision.WorstCaseNewEur, out var postTwoTierReject))
                    {
                        val8SinglePosWclCapRejects++;
                        if (postTwoTierReject == CausalUnitEconomicsGovernance.RejectTwoTierStopCap) val9TwoTierStopCapRejects++;
                        else if (postTwoTierReject == CausalUnitEconomicsGovernance.RejectTwoTierStressWclCap) val9TwoTierStressCapRejects++;
                        Count(postTwoTierReject);
                        S1Resolve(postTwoTierReject); // EXP-S1 passive final reason
                        continue;
                    }
                    var isBreakerMinVol = decision.BreakerTripped || string.Equals(decision.Reason, "ADMIT_BREAKER_MIN_VOLUME", StringComparison.Ordinal);
                    var grossAtExecEur = cand.ExpectedGrossPerUnitEur * decision.VolumeUnits;
                    // Track A PR-A1 (A1): ExpectedCostPerUnitEur already includes the stop tail (no double count).
                    var trueFrictionAtExecEur = cand.ExpectedCostPerUnitEur * decision.VolumeUnits;
                    var execNotionalEur = decision.VolumeUnits * bar.MidC * cv;
                    var trueCostAtExecBps = execNotionalEur > 0m ? (double)(trueFrictionAtExecEur / execNotionalEur * 10_000m) : trueCostBps;
                    if (!c1Flags.SkipDuplicateFrictionFilter(macroMicroConfig?.MaxFrictionToVolatilityRatio ?? (isExecutiveSignalMode && intradayConfig is null ? compactAlphaConfig.MaxFrictionToVolatilityRatio : double.PositiveInfinity)) && !CausalUnitEconomicsAdapter.PassesFrictionToVolatilityFilter(trueCostAtExecBps, s.SigmaHorizon))
                    {
                        val8FrictionToVolRejects++;
                        Count("REJECT_CAUSAL_FRICTION_TO_VOLATILITY");
                        S1Resolve("REJECT_CAUSAL_FRICTION_TO_VOLATILITY"); // EXP-S1 passive final reason
                        continue;
                    }
                    var execGateInput = new ExecutionUnitEconomicsInput(
                        ExpectedGrossEdgeBps: calibratedGrossBps,
                        TrueRoundTripCostBps: trueCostAtExecBps,
                        GrossTotalEur: grossAtExecEur,
                        TrueFrictionTotalEur: trueFrictionAtExecEur,
                        MinLotWclEur: minLotWclEur,
                        ExecutionVolumeUnits: decision.VolumeUnits,
                        MinVolumeUnits: minU,
                        IsBreakerMinVolume: isBreakerMinVol,
                        DdThrottle: ddThrottle);
                    if (!CausalUnitEconomicsGovernance.PassesExecutionUnitEconomicsGate(execGateInput, Wave2ExecutionUnitEconomicsConfig, out var xixaReject))
                    {
                        Count(xixaReject);
                        S1Resolve(xixaReject); // EXP-S1 passive final reason
                        continue;
                    }
                }
                Count(decision.Reason);
                S1Resolve(decision.Reason); // EXP-S1 passive final reason
                if (s1Flags.Enabled && decision.Reason.StartsWith("ADMIT", StringComparison.Ordinal) && (!decision.Admitted || decision.VolumeUnits <= 0m)) s1Flags.Resolve(closeTime, s.Symbol, s.Horizon, s.Direction, decision.Reason); // EXP-S1 passive: admitted reason without volume
                d2Flags.Register(decision.Reason, closeTime, s.Symbol, s.Direction, s.Horizon, bar, stopDistance, slipReserve, CalibratorFamilyKey(t.AssetClass, s.FamilyId), s.Timeframe, volRegS, rawGrossBps, () => MinimumLotFeasibility.Check(allocator, equityAtClose, usedMarginAtClose, decisionBook, BuildCandidate(minU))); // D2: identity when off; IA-1283-m2 min-lot feasibility
                if (!decision.Admitted || decision.VolumeUnits <= 0m) continue;
                pendingSymbolHorizons.Add((s.Symbol, s.Horizon));
                activeDirections[s.Symbol] = s.Direction > 0 ? 1 : -1;
                decisionBook.Add(NativeContinuousRiskAllocator.ToPendingExposure(cand, decision.VolumeUnits,
                    "P-" + s.Symbol + "-" + s.Horizon.ToString(Inv)));
                var expNetTotalEur = Math.Max(0m, (cand.ExpectedGrossPerUnitEur - cand.ExpectedCostPerUnitEur) * decision.VolumeUnits);
                w1bFlags.NoteDecisionRegime(closeTime, s.Symbol, s.Horizon, volRegS); // Wave 1B: regime used by the calibrator for this admitted decision; identity when off
                pendingFills.Add((s, t, decision.VolumeUnits, cv, stopDistance, slipReserve, gapQ, canCross, expNetTotalEur,
                    rawGrossBps, TrackACostAccounting.SigmaEurAtEntry(s.SigmaHorizon, bar.MidC, 1m, cv)));
            }

            // Phase B1: execute active position management exits/partial reductions at next executable M5 open.
            // R2-m1: track any planned active closes that fail to execute so Phase B2 rejects pendingFills fail-closed.
            var unexecutedActiveCloses = 0;
            foreach (var (ap, apDec) in pendingActiveActions)
            {
                if (!positions.Contains(ap))
                {
                    if (apDec.Action == ActivePositionAction.Close) unexecutedActiveCloses++;
                    continue;
                }
                var next = NextExecutableBar(ap.Symbol, closeTime);
                if (next is null || next.AskO < next.BidO || next.BidO <= 0m)
                {
                    if (apDec.Action == ActivePositionAction.Close) unexecutedActiveCloses++;
                    continue;
                }
                // Track A PR-A1 (A2): register PendingClose; cash/PnL, learning and capital release happen only at the fill
                // inside ProcessM5Window (no future next.OpenMs price used at closeTime).
                if (apDec.Action == ActivePositionAction.Close)
                    pendingCloseBook.Register(new PendingCloseOrder(ap.Id, ap.Symbol, next.OpenMs, ap.Units, false, apDec.ExitReason));
                else if (apDec.Action == ActivePositionAction.Reduce && apDec.CloseVolume > 0m && apDec.CloseVolume < ap.Units)
                    pendingCloseBook.Register(new PendingCloseOrder(ap.Id, ap.Symbol, next.OpenMs, apDec.CloseVolume, true, apDec.ExitReason));
            }
            if (ShouldAbortPendingFillsOnUnexecutedCloses(unexecutedActiveCloses, pendingFills.Count))
            {
                decisions["SKIP_UNEXECUTED_ACTIVE_CLOSE"] = decisions.GetValueOrDefault("SKIP_UNEXECUTED_ACTIVE_CLOSE") + pendingFills.Count;
                if (q1 is not null)
                    foreach (var q1pf in pendingFills)
                        q1.Decision("H1", closeTime, q1pf.Signal.Symbol, q1pf.Signal.Horizon, q1pf.Signal.Direction, "SKIP_UNEXECUTED_ACTIVE_CLOSE");
                if (s1Flags.Enabled)
                    foreach (var s1pf in pendingFills)
                        s1Flags.Resolve(closeTime, s1pf.Signal.Symbol, s1pf.Signal.Horizon, s1pf.Signal.Direction, "SKIP_UNEXECUTED_ACTIVE_CLOSE"); // EXP-S1 passive final reason
                pendingFills.Clear();
            }

            // Phase B2: execute admitted entries at the open of each symbol's next executable M5 bar.
            foreach (var pf in pendingFills)
            {
                void Count(string reason) { decisions[reason] = decisions.GetValueOrDefault(reason) + 1; q1?.Decision("H1", closeTime, pf.Signal.Symbol, pf.Signal.Horizon, pf.Signal.Direction, reason); }
                void S1ResolveFill(string reason) { s1Flags.Resolve(closeTime, pf.Signal.Symbol, pf.Signal.Horizon, pf.Signal.Direction, reason); } // EXP-S1 passive final reason
                var s = pf.Signal;
                var t = pf.Terms;
                var next = NextExecutableBar(s.Symbol, closeTime);
                if (s1Flags.Enabled && (next is null)) S1ResolveFill("SKIP_NO_NEXT_EXECUTABLE_QUOTE"); // EXP-S1 passive final reason
                if (next is null) { Count("SKIP_NO_NEXT_EXECUTABLE_QUOTE"); continue; }
                if (s1Flags.Enabled && (next.AskO < next.BidO || next.BidO <= 0m)) S1ResolveFill("SKIP_CROSSED_FILL_QUOTE"); // EXP-S1 passive final reason
                if (next.AskO < next.BidO || next.BidO <= 0m) { Count("SKIP_CROSSED_FILL_QUOTE"); continue; }
                admitted++;
                seq++;
                entriesByFamily[s.FamilyId] = entriesByFamily.GetValueOrDefault(s.FamilyId) + 1;
                entriesByTimeframe[s.Timeframe] = entriesByTimeframe.GetValueOrDefault(s.Timeframe) + 1;
                var units = pf.Units;
                var fill = NextOpenFill(s.Direction, next, entry: true);
                var entryComm = Commission(t, units, next.BidO, next.AskO, s.Direction > 0, next.OpenMs);
                var entrySlip = slippageBps / 10_000m * fill * units * pf.Cv;
                cash -= entryComm + entrySlip;
                var entryVolBps = ewmaRangeFracBySymbol.TryGetValue(s.Symbol, out var ev) && ev > 0d ? ev * 10_000d : 25d;
                positions.Add(new Position
                {
                    Id = "C" + seq.ToString(Inv), Symbol = s.Symbol, Horizon = s.Horizon, Direction = s.Direction, Units = units,
                    EntryMs = next.OpenMs, EntryExec = fill, EntryMid = (next.BidO + next.AskO) / 2m,
                    StopDistance = pf.StopDistance, StopPrice = s.Direction > 0 ? fill - pf.StopDistance : fill + pf.StopDistance,
                    SlipReserve = pf.SlipReserve, GapQ99 = pf.GapQ, CanCross = pf.CanCross,
                    MarginEur = t.MarginPerUnitEur * units, EntryCommissionEur = entryComm, EntrySlippageEur = entrySlip,
                    SigmaEurAtEntry = pf.SigmaEurPerUnit * units, ScoreLb = (decimal)s.ScoreLowerBound, // A1: true sigma, not StopDistance/3
                    FamilyId = s.FamilyId, Timeframe = s.Timeframe, EntryVolatilityBps = entryVolBps,
                    InitialExpectedEdgeEur = pf.ExpectedNetEur, InitialPredictedGrossBps = pf.PredictedGrossBps, BestUnrealizedNetEur = 0m,
                });
                q1?.Admit("H1", closeTime, s.Symbol, s.Horizon, s.Direction, positions[^1].Id, positions[^1].Units, positions[^1].EntryMid, pf.Cv);
                w1bFlags.BindEntryRegime(positions[^1], closeTime, edgeCalibrator, ewmaRangeFracBySymbol, ewmaLongRangeFracBySymbol); // Wave 1B: entry regime = decision regime; identity when off
                ed60.ObserveOpen(closeTime, positions[^1], t.AssetClass, t.Contract.MinimumUnits); // ED60: passive open record (ID chain decision -> position; no-op unless on)
                S1ResolveFill(PassiveRealizableAttributionObserver.ReasonFilled); // EXP-S1 passive: filled
            }
            s1Flags.Commit(); // EXP-S1 passive: register staged candidates with their final reason; identity when off
            ed60.ObserveStep(closeTime, decisions); // ED60: passive per-step delta of the native decision counters (no-op unless on)
        }
        if (prevClose != long.MinValue) ProcessM5Window(prevClose, Math.Min(endMs, prevClose + Hour));
        floorGuardPendingAtEnd = positions.Count(x => x.FloorGuardPending);
        var terminalOpenPositionIds = positions
            .Select(x => x.Id)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .ToList();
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

        // R1-B1 + SEM-B2: W4-A CleanSlateFitnessEvaluator receives explicit window [tradeFromMs, endMs],
        // bar-derived SystemWeeks (BuildSystemWeeksFromBarTimestamps), terminal OpenPositionIds, and full ExitReason metadata.
        var cleanSlateFitnessSummary = BuildCleanSlateFitnessSummary(
            closed,
            initialCapital,
            maxDdFraction,
            maxBalanceDdFraction,
            evaluationStartUtcMs: tradeFromMs,
            evaluationEndUtcMs: endMs,
            observedBarTimestampsUtcMs: evalBarTimestamps,
            openPositionIds: terminalOpenPositionIds);

        // W4-B DynamicUniverseEligibilityEngine end-of-window causal assessment
        var dynamicUniverseAtEnd = prevClose != long.MinValue
            ? EvaluateDynamicUniverseAt(prevClose, cash, peakEquity, 0m)
            : null;
        var cmLatest = crossMarket.LatestState;
        var multiFamilyActiveSummary = new Dictionary<string, object?>
        {
            ["mode"] = "ACTIVE_IN_LOOP",
            ["stepsEvaluated"] = mfStepsEvaluated,
            ["totalRawSignals"] = mfTotalRawSignals,
            ["admittedNetPositiveSignals"] = mfAdmittedSignals,
            ["rejectedCostFilteredSignals"] = mfRejectedCostSignals,
            ["countsByFamily"] = mfCountsByFamily.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, v => v.Value),
            ["countsByTimeframe"] = mfCountsByTimeframe.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, v => v.Value),
            ["executedEntriesByFamily"] = entriesByFamily.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, v => v.Value),
            ["executedEntriesByTimeframe"] = entriesByTimeframe.OrderBy(k => k.Key, StringComparer.Ordinal).ToDictionary(k => k.Key, v => v.Value),
            ["activeFamilyCount"] = mfCountsByFamily.Count(kvp => kvp.Value > 0),
        };
        var activePosMgmtSummary = new Dictionary<string, object?>
        {
            ["mode"] = "ACTIVE_IN_LOOP",
            ["evaluations"] = apmEvaluations,
            ["holdDecisions"] = apmHoldDecisions,
            ["closeDecisions"] = apmCloseDecisions,
            ["reduceDecisions"] = apmReduceDecisions,
            ["rotationDecisions"] = apmRotationDecisions,
            ["executedActiveCloses"] = apmExecutedCloses,
            ["executedPartialReductions"] = apmExecutedReduces,
            ["executedOpportunityRotations"] = apmExecutedRotations,
            ["partialReductionsExcludedFromHard21"] = !CleanSlateFitnessEvaluator.IsHard21EligibleExitReason(CleanSlateActivePositionManager.ExitReasonPartialActiveReduce),
        };

        var compactAlphaSnap = executiveAuthority.GetTelemetrySnapshot();
        var intradayTelemetrySnap = nativeExecutiveAuthority.GetIntradayTelemetrySnapshot();
        var executiveAuthorityTelemetry = new Dictionary<string, object?>
        {
            ["authority"] = nameof(NativeExecutiveAuthority),
            ["signalEngineMode"] = signalEngineMode.ToString(),
            ["macroMicroArm"] = nativeExecutiveAuthority.ActiveArm.ToString(),
            ["intradayArm"] = nativeExecutiveAuthority.ActiveIntradayArm.ToString(),
            ["subHourCadenceSteps"] = subHourCadenceSteps,
            ["subHourCadenceMinutes"] = intradayConfig?.UsesSubHourCadence == true ? intradayConfig.SubHourCadenceMinutes : 60,
            ["symbolCooldownMinutes"] = intradayConfig?.SymbolCooldownMinutes ?? 0,
            ["cooldownSuppressedCount"] = intradayTelemetrySnap?.CooldownSuppressedCount ?? 0L,
            ["intradayStructureTelemetry"] = intradayTelemetrySnap,
            ["decisionSets"] = executiveDecisionSets,
            ["admittedSignals"] = executiveAdmits,
            ["notExecutableUniverseRejects"] = executiveNotExecutableRejects,
            ["lastInformationalUniverseCount"] = executiveLastInformational,
            ["lastExecutableUniverseCount"] = executiveLastExecutable,
            ["maxMinLotMarginFractionOfEquity"] = executiveAuthority.PartitionConfig.MaxMinLotMarginFractionOfEquity,
            ["maxMinLotWorstCaseLossFractionOfEquity"] = executiveAuthority.PartitionConfig.MaxMinLotWorstCaseLossFractionOfEquity,
            ["decisionDigestSha256"] = Convert.ToHexString(executiveDigest.GetHashAndReset()).ToLowerInvariant(),
        };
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
            ["maxFavorableEquityEur"] = maxFavorableEquity,
            ["maxBalanceDrawdownFraction"] = maxBalanceDdFraction,
            ["intrabarMfePeakObserved"] = false,
            ["trackAPrA1"] = new Dictionary<string, object?>
            {
                ["ddExactSimultaneousMax"] = dualDd.MaxDdExact,
                ["ddConservativeEnvelopeMax"] = dualDd.MaxDdEnvelope,
                ["ddPeakOnExactPathEur"] = dualDd.Peak,
                ["ddInvariantViolations"] = dualDd.InvariantViolations,
                ["ddCertifiedBelow30Pct"] = dualDd.IsCertifiedBelow(0.30m),
                ["pendingCloseRegistered"] = pendingCloseBook.Registered,
                ["pendingCloseExecuted"] = pendingCloseBook.Executed,
                ["pendingCloseSupersededBeforeFill"] = pendingCloseBook.Cancelled,
                ["shadowCalibratorFeedEnabled"] = shadowCalibratorFeedPolicy.FeedMidToMidShadowIntoEdgeCalibrator,
                ["shadowCalibratorFeedAccepted"] = shadowCalibratorFeedAccepted,
                ["shadowCalibratorFeedSkipped"] = shadowCalibratorFeedSkipped,
                ["shadowRlsAcceptedUpdates"] = shadowReplay.RlsAcceptedUpdates,
                ["shadowRlsRejectedUpdates"] = shadowReplay.RlsRejectedUpdates,
                ["swapAccrual"] = "ExactFractional",
            },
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
            ["cleanSlateFitness"] = cleanSlateFitnessSummary,
            ["dynamicUniverse"] = new Dictionary<string, object?>
            {
                ["atTradeStart"] = dynamicUniverseAtTradeStart is not null ? SerializeDynamicUniverseResult(dynamicUniverseAtTradeStart) : null,
                ["atEndOfWindow"] = dynamicUniverseAtEnd is not null ? SerializeDynamicUniverseResult(dynamicUniverseAtEnd) : null,
            },
            ["shadowReplay"] = new Dictionary<string, object?>
            {
                ["enqueuedEpisodes"] = shadowEnqueuedCount,
                ["preShadowMarginInfeasibleSkipped"] = shadowMarginInfeasibleSkipped,
                ["pendingEpisodes"] = shadowReplay.PendingCount,
                ["maxPendingEpisodes"] = shadowReplay.MaxPendingEpisodes,
                ["maturedEpisodes"] = shadowReplay.MaturedCount,
                ["evictedEpisodes"] = shadowReplay.EvictedCount,
                ["effectiveObservations"] = FiniteOrZero(shadowReplay.EffectiveObservations),
                ["residualVarianceBps2"] = FiniteOrZero(shadowReplay.ResidualVarianceBps2),
                ["meanNetShadowBps"] = shadowMaturedCount > 0 ? FiniteOrZero(shadowNetBpsSum / shadowMaturedCount) : 0d,
                ["positiveNetShadowRate"] = shadowMaturedCount > 0 ? FiniteOrZero((double)shadowPositiveNetCount / shadowMaturedCount) : 0d,
                ["weightsFinite"] = shadowReplay.AreWeightsFinite(),
            },
            ["multiFamilySignals"] = multiFamilyActiveSummary,
            ["activePositionManagement"] = activePosMgmtSummary,
            ["crossMarket"] = new Dictionary<string, object?>
            {
                ["isActive"] = true,
                ["timestampUtc"] = cmLatest.TimestampUtcMs > 0 ? Iso(cmLatest.TimestampUtcMs) : null,
                ["factorUsd"] = FiniteOrZero(cmLatest.FactorUsd),
                ["factorRisk"] = FiniteOrZero(cmLatest.FactorRisk),
                ["factorEnergy"] = FiniteOrZero(cmLatest.FactorEnergy),
                ["globalVolatility"] = FiniteOrZero(cmLatest.GlobalVolatility),
                ["globalDispersion"] = FiniteOrZero(cmLatest.GlobalDispersion),
                ["activeSymbols"] = cmLatest.ActiveSymbols,
            },
            // R1-M2: honest separation between active decision/execution/DD gates vs passive diagnostic telemetry observers.
            ["trackAPrA2ExecutiveAuthority"] = executiveAuthorityTelemetry,
            ["val10bCompactAlphaGovernance"] = new Dictionary<string, object?>
            {
                ["signalEngineMode"] = signalEngineMode.ToString(),
                ["horizonsTracked"] = compactAlphaSnap.HorizonsTracked,
                ["symbolsTracked"] = compactAlphaSnap.SymbolsTracked,
                ["totalMaturedUpdates"] = compactAlphaSnap.TotalMaturedUpdates,
                ["ignoredFutureUpdates"] = compactAlphaSnap.IgnoredFutureUpdates,
                ["totalEvaluations"] = compactAlphaSnap.TotalEvaluations,
                ["warmupRejects"] = compactAlphaSnap.WarmupRejects,
                ["frictionToVolRejects"] = compactAlphaSnap.FrictionToVolRejects,
                ["lcbRejects"] = compactAlphaSnap.LcbRejects,
                ["emittedCandidates"] = compactAlphaSnap.EmittedCandidates,
                ["invalidInputRejects"] = compactAlphaSnap.InvalidInputRejects,
                ["slopeBetaByHorizon"] = compactAlphaSnap.SlopeBetaByHorizon,
                ["standardErrorByHorizon"] = compactAlphaSnap.StandardErrorByHorizon,
                ["effectiveObsByHorizon"] = compactAlphaSnap.EffectiveObsByHorizon,
                ["slopeBetaByClassHorizon"] = compactAlphaSnap.SlopeBetaByClassHorizon,
                ["standardErrorByClassHorizon"] = compactAlphaSnap.StandardErrorByClassHorizon,
                ["effectiveObsByClassHorizon"] = compactAlphaSnap.EffectiveObsByClassHorizon,
                ["emittedTrendVsContrarian"] = new Dictionary<string, long>
                {
                    ["trend"] = compactAlphaSnap.EmittedTrendCandidates,
                    ["contrarian"] = compactAlphaSnap.EmittedContrarianCandidates,
                },
                ["emittedByClass"] = compactAlphaSnap.EmittedByClass,
            },
            ["val11PerAssetClassGovernance"] = new Dictionary<string, object?>
            {
                ["signalEngineMode"] = signalEngineMode.ToString(),
                ["usePerAssetClassHeads"] = compactAlphaConfig.UsePerAssetClassHeads,
                ["allowBidirectionalSign"] = compactAlphaConfig.AllowBidirectionalSign,
                ["priorBeta0"] = compactAlphaConfig.PriorBeta0,
                ["priorLambda0"] = compactAlphaConfig.PriorLambda0,
                ["effectiveTauCycles"] = compactAlphaConfig.EffectiveTauCycles,
                ["minAbsCompositeScore"] = compactAlphaConfig.MinAbsCompositeScore,
                ["lcbZ"] = compactAlphaConfig.LcbZ,
                ["minEffectiveObsForLive"] = compactAlphaConfig.MinEffectiveObsForLive,
                ["stopVolatilityMultiple"] = compactAlphaConfig.StopVolatilityMultiple,
                ["maxStopHorizonRefHours"] = compactAlphaConfig.MaxStopHorizonRefHours,
                ["minStopFraction"] = compactAlphaConfig.MinStopFraction,
                ["maxStopFraction"] = compactAlphaConfig.MaxStopFraction,
                ["emittedCandidates"] = compactAlphaSnap.EmittedCandidates,
                ["emittedTrendVsContrarian"] = new Dictionary<string, long>
                {
                    ["trend"] = compactAlphaSnap.EmittedTrendCandidates,
                    ["contrarian"] = compactAlphaSnap.EmittedContrarianCandidates,
                },
                ["emittedByClass"] = compactAlphaSnap.EmittedByClass,
                ["slopeBetaByClassHorizon"] = compactAlphaSnap.SlopeBetaByClassHorizon,
                ["standardErrorByClassHorizon"] = compactAlphaSnap.StandardErrorByClassHorizon,
                ["effectiveObsByClassHorizon"] = compactAlphaSnap.EffectiveObsByClassHorizon,
            },
            ["val13PureTsPooledGovernance"] = new Dictionary<string, object?>
            {
                ["horizonsHours"] = compactAlphaConfig.HorizonsHours.OrderBy(h => h).ToArray(),
                ["selectBestHorizonPerSymbol"] = compactAlphaConfig.SelectBestHorizonPerSymbol,
                ["poolHorizonsPerAssetClass"] = compactAlphaConfig.PoolHorizonsPerAssetClass,
                ["factorWeights"] = new Dictionary<string, double>
                {
                    ["tsmom_2d"] = compactAlphaConfig.WeightTsmom2d,
                    ["tsmom_10d"] = compactAlphaConfig.WeightTsmom10d,
                    ["donchian_72h"] = compactAlphaConfig.WeightDonchian72h,
                },
                ["minHistoryBarsForFeatures"] = compactAlphaConfig.MinHistoryBarsForFeatures,
                ["effectiveTauCycles"] = compactAlphaConfig.EffectiveTauCycles,
                ["priorBeta0"] = compactAlphaConfig.PriorBeta0,
                ["priorLambda0"] = compactAlphaConfig.PriorLambda0,
                ["lcbZ"] = compactAlphaConfig.LcbZ,
                ["minEffectiveObsForLive"] = compactAlphaConfig.MinEffectiveObsForLive,
                ["minAbsCompositeScore"] = compactAlphaConfig.MinAbsCompositeScore,
                ["stopVolatilityMultiple"] = compactAlphaConfig.StopVolatilityMultiple,
                ["maxStopHorizonRefHours"] = compactAlphaConfig.MaxStopHorizonRefHours,
                ["minStopFraction"] = compactAlphaConfig.MinStopFraction,
                ["maxStopFraction"] = compactAlphaConfig.MaxStopFraction,
                ["ddThrottle"] = new Dictionary<string, object?>
                {
                    ["throttleStartDdFraction"] = Wave2DdThrottleConfig.ThrottleStartDdFraction,
                    ["throttleFullDdFraction"] = Wave2DdThrottleConfig.ThrottleFullDdFraction,
                    ["minWclCapMultiplier"] = Wave2DdThrottleConfig.MinWclCapMultiplier,
                },
                ["twoTierRiskCaps"] = new Dictionary<string, object?>
                {
                    ["stopRiskRoomCapFraction"] = CausalUnitEconomicsGovernance.DefaultStopRiskRoomCapFraction,
                    ["stopRiskEquityCapFraction"] = CausalUnitEconomicsGovernance.DefaultStopRiskEquityCapFraction,
                    ["stressWclRoomCapFraction"] = CausalUnitEconomicsGovernance.DefaultStressWclRoomCapFraction,
                    ["stressWclEquityCapFraction"] = CausalUnitEconomicsGovernance.DefaultStressWclEquityCapFraction,
                },
                ["edgeCalibrator"] = new Dictionary<string, object?>
                {
                    ["decayLambda"] = Wave2EdgeCalibratorConfig.DecayLambda,
                    ["uncertaintyZ"] = Wave2EdgeCalibratorConfig.UncertaintyZ,
                },
            },
            ["val9RlsGovernance"] = new Dictionary<string, object?>
            {
                ["signalEngineMode"] = signalEngineMode.ToString(),
                ["horizonsTracked"] = rlsEngine.GetTelemetrySnapshot().HorizonsTracked,
                ["symbolsTracked"] = rlsEngine.GetTelemetrySnapshot().SymbolsTracked,
                ["totalPooledUpdates"] = rlsEngine.GetTelemetrySnapshot().TotalPooledUpdates,
                ["totalResidualUpdates"] = rlsEngine.GetTelemetrySnapshot().TotalResidualUpdates,
                ["ignoredFutureUpdates"] = rlsEngine.GetTelemetrySnapshot().IgnoredFutureUpdates,
                ["totalEvaluations"] = rlsEngine.GetTelemetrySnapshot().TotalEvaluations,
                ["warmupRejects"] = rlsEngine.GetTelemetrySnapshot().WarmupRejects,
                ["lcbRejects"] = rlsEngine.GetTelemetrySnapshot().LcbRejects,
                ["emittedCandidates"] = rlsEngine.GetTelemetrySnapshot().EmittedCandidates,
                ["invalidInputRejects"] = rlsEngine.GetTelemetrySnapshot().InvalidInputRejects,
                ["twoTierStopCapRejects"] = val9TwoTierStopCapRejects,
                ["twoTierStressCapRejects"] = val9TwoTierStressCapRejects,
            },
            ["val8Governance"] = new Dictionary<string, object?>
            {
                ["calibratorTotalObserved"] = edgeCalibrator.TotalObserved,
                ["calibratorIgnoredFuture"] = edgeCalibrator.IgnoredFutureObservations,
                ["adapterTrackedTuples"] = unitEconAdapter.TrackedTupleCount,
                ["adapterDemotedTuplesAtEnd"] = unitEconAdapter.DemotedTupleCount,
                ["adapterIgnoredFuture"] = unitEconAdapter.IgnoredFutureObservations,
                ["singlePositionWclCapRejects"] = val8SinglePosWclCapRejects,
                ["liquiditySpreadSpikeRejects"] = val8LiquiditySpreadRejects,
                ["frictionToVolatilityRejects"] = val8FrictionToVolRejects,
                ["adapterSoftDemoteRejects"] = val8AdapterSoftDemoteRejects,
                ["ddThrottleActiveSteps"] = val8DdThrottleSteps,
                ["ddRecoveryActiveSteps"] = val8DdRecoverySteps,
                ["minWclCapMultiplierObserved"] = val8MinWclCapMultiplierObserved,
            },
            ["activeDecisionGates"] = new Dictionary<string, bool>
            {
                ["observeIntrabarFloatingPeak"] = true,
                ["minimumCommissionPerSide"] = true,
                ["useCalendarRolloverSwap"] = true,
                ["includeCausalSwapInSignalCostBps"] = true,
                ["usePortfolioCandidateRanking"] = true,
                ["crossMarketCorrelationInRanking"] = true,
                ["cleanSlateActivePositionManager"] = true,
                ["causalCompactAlphaSignalEngine"] = signalEngineMode == SignalEngineMode.CompactAlpha,
                ["causalMacroMicroSignalEngine"] = isMacroMicroSignalMode,
                ["causalIntradayStructureSignalEngine"] = isIntradaySignalMode,
                ["causalOnlineRlsSignalEngine"] = signalEngineMode == SignalEngineMode.CausalOnlineRls,
                ["twoTierPreAllocatorRiskCap"] = true,
                ["multiFamilyCausalSignalEngine"] = signalEngineMode == SignalEngineMode.LegacyMultiFamily,
                ["causalOnlineEdgeCalibrator"] = true,
                ["causalUnitEconomicsAdapter"] = true,
                ["singlePositionWclCap"] = true,
                ["progressiveDdThrottle"] = true,
                ["multiFamilyShadowReplayFeedback"] = true,
            },
            ["passiveTelemetryObservers"] = new Dictionary<string, string>
            {
                ["dynamicUniverseEligibilityEngine"] = "DIAGNOSTIC_SNAPSHOT_ONLY",
                ["shadowCounterfactualReplay"] = "PASSIVE_COUNTERFACTUAL_TELEMETRY",
                ["cleanSlateFitnessEvaluator"] = "POST_RUN_FITNESS_DIAGNOSTIC",
                ["crossMarketGlobalFactorTelemetry"] = "PASSIVE_STATE_REPORTING",
                ["causalFactorDiscoveryEngine"] = "READ_ONLY_B5_AGGREGATE_OBSERVER",
            },
            ["causalFactorDiscovery"] = factorDiscovery.BuildReport(),
            ["execution"] = "ENTRY_AND_HORIZON_EXIT_AT_NEXT_M5_OPEN; STOP_FILL=min(stop-reserve, adverse extreme); FLOOR_GUARD_FILL=adverse extreme; MFE_INTRABAR_PEAK=true",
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
        if (expQ1Arms.AnyEnabled) summary["expQ1Arms"] = expQ1Arms.Telemetry();
        if (r1Flags.Enabled) summary["remediationR1"] = r1Flags.Telemetry();
        if (w1bFlags.Enabled) summary["remediationWave1bCalibrator"] = w1bFlags.Telemetry();
        if (d2Flags.Enabled) summary["remediationD2"] = d2Flags.Telemetry(endMs); // IA-1283-i1: fails closed after window end
        if (s1Flags.Enabled) summary["expS1"] = s1Flags.Telemetry(endMs); // EXP-S1: fails closed after window end
        if (c1Flags.Enabled) summary["expC1ConstraintCleanup"] = c1Flags.Telemetry();
        if (abFlags.Enabled) summary["expAb"] = abFlags.Telemetry(endMs, closed, ExpAbProtectionObserver.Observe(initialCapital, nonCanonical, allocator.Config, nativeExecutiveAuthority.PartitionConfig, unitEconAdapter.Config, Wave2ExecutionUnitEconomicsConfig, Wave2DdThrottleConfig)); // EXP-AB: fails closed after window end; protections read from runtime config
        if (ed60.Enabled) summary["expEd60Forensic"] = ed60.Telemetry(tradeFromMs, endMs, closed, decisions, abFlags, outDir); // ED60: passive forensic telemetry + private per-ID ledgers (opt-in)
        if (w2aObs.Enabled) summary["expWave2aPassiveObserver"] = w2aObs.Telemetry(endMs); // Wave 2A: passive multi-engine IC ledger; fails closed after window end
        File.WriteAllText(Path.Combine(outDir, "native_summary.json"), JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
        q1?.Write(closed, m5, executiveAuthorityTelemetry["decisionDigestSha256"] as string ?? "");
        Console.WriteLine("MXM_WAVE2_NATIVE_EVAL_DONE status=" + status + " cycles=" + closed.Count.ToString(Inv) + " admitted=" + admitted.ToString(Inv));
        return status == "EVALUATED" ? ExitOk : ExitInvalidAdmission;
    }

    private static readonly JsonSerializerOptions TermsJson = new() { NumberHandling = JsonNumberHandling.AllowReadingFromString };

    private static IReadOnlyList<DynamicLeverageTierSpec>? ParseDynamicLeverageTiers(JsonElement el)
    {
        if (!el.TryGetProperty("dynamicLeverageTiers", out var arr) && !el.TryGetProperty("dynamicLeverage", out arr))
            return null;
        if (arr.ValueKind != JsonValueKind.Array) return null;
        var list = new List<DynamicLeverageTierSpec>();
        foreach (var item in arr.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            decimal vol = 0m, lev = 0m;
            if (item.TryGetProperty("notionalThresholdEur", out var nv) || item.TryGetProperty("volume", out nv))
                vol = nv.ValueKind == JsonValueKind.String ? D(nv.GetString()!) : nv.GetDecimal();
            if (item.TryGetProperty("leverage", out var lv))
                lev = lv.ValueKind == JsonValueKind.String ? D(lv.GetString()!) : lv.GetDecimal();
            if (vol > 0m && lev > 0m) list.Add(new DynamicLeverageTierSpec(vol, lev));
        }
        return list.Count > 0 ? list : null;
    }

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
                DynamicLeverageTiers = ParseDynamicLeverageTiers(el),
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
        sb.Append("id,symbol,horizon,direction,units,entry_utc,exit_utc,entry_exec,exit_exec,entry_mid,exit_mid,exit_reason,gross_mid_eur,spread_cost_eur,commission_eur,swap_eur,slippage_eur,net_eur,score_lb,entry_ms,exit_ms,hard21_eligible,economic_eligible\n");
        foreach (var c in closed.OrderBy(c => c.ExitMs).ThenBy(c => c.Id, StringComparer.Ordinal))
            sb.Append(string.Join(",", c.Id, c.Symbol, c.Horizon.ToString(Inv), c.Direction.ToString(Inv), F(c.Units), Iso(c.EntryMs), Iso(c.ExitMs),
                F(c.EntryExec), F(c.ExitExec), F(c.EntryMid), F(c.ExitMid), c.ExitReason, F(c.GrossMidEur), F(c.SpreadCostEur), F(c.CommissionEur),
                F(c.SwapEur), F(c.SlippageEur), F(c.NetEur), F(c.ScoreLb), c.EntryMs.ToString(Inv), c.ExitMs.ToString(Inv),
                IsHard21EligibleExitReason(c.ExitReason) ? "1" : "0",
                IsEconomicallyEligibleExitReason(c.ExitReason) ? "1" : "0")).Append('\n');
        File.WriteAllText(Path.Combine(outDir, "cycles.csv"), sb.ToString());
        var db = new StringBuilder("day_utc,equity_close_eur,equity_adverse_min_eur\n");
        foreach (var kv in daily)
            db.Append(DateTimeOffset.FromUnixTimeMilliseconds(kv.Key * Day).UtcDateTime.ToString("yyyy-MM-dd", Inv)).Append(',')
              .Append(F(kv.Value.Close)).Append(',').Append(F(kv.Value.AdverseMin)).Append('\n');
        File.WriteAllText(Path.Combine(outDir, "equity_daily.csv"), db.ToString());
    }
}
