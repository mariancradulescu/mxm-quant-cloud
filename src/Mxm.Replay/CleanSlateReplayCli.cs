// MXM Val 4 / Stream W4-A (P1.2): Deterministic clean-slate-replay CLI subcommand.
// Drives CleanSlateReplayRunner with any positive initial equity (default 300 EUR for canonical
// benchmark, or arbitrary positive capital in LiveOperational mode) and strict broker parity,
// outputting deterministic JSON summary + CleanSlateFitnessEvaluator receipt.
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Mxm.Core.CleanSlate;

namespace Mxm.Replay.CleanSlate;

public sealed record CleanSlateReplayCliInput(
    IReadOnlyList<CleanSlateReplayBar> Bars,
    IReadOnlyList<BrokerCashFlowTransaction>? CashFlows = null);

public sealed record CleanSlateReplayCliSummary(
    string Mode,
    decimal InitialBalanceEur,
    bool StrictBrokerParity,
    decimal FinalEquityEur,
    decimal RealizedNetPnlEur,
    decimal MaxDrawdownFraction,
    decimal FinalNavPerUnit,
    decimal PeakNavPerUnit,
    decimal FloorEur,
    int TotalClosedCycles,
    int Hard21EligibleClosedCycles,
    int FloorGuardTriggeredCount,
    int OpenPositionsAtEnd,
    int DecisionsCount,
    string DeterministicDigestSha256,
    CleanSlateFitnessReceipt Fitness,
    DynamicUniverseTelemetrySummary? DynamicUniverseTelemetry = null,
    ShadowCounterfactualTelemetrySummary? ShadowCounterfactualTelemetry = null,
    CrossMarketTelemetrySummary? CrossMarketTelemetry = null,
    decimal MaxBalanceDrawdownFraction = 0m);

public static class CleanSlateReplayCli
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    public static int RunCli(string[] args)
    {
        try
        {
            var summary = Execute(args, out var outputPath);
            var json = JsonSerializer.Serialize(summary, JsonOpts);
            if (!string.IsNullOrWhiteSpace(outputPath))
            {
                var dir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrWhiteSpace(dir))
                    Directory.CreateDirectory(dir);
                File.WriteAllText(outputPath, json);
            }
            Console.WriteLine(json);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"clean-slate-replay error: {ex.Message}");
            return 2;
        }
    }

    public static CleanSlateReplayCliSummary Execute(string[] args, out string? outputPath)
    {
        string? inputPath = null;
        outputPath = null;
        bool syntheticSmoke = false;
        decimal initialEquity = 300m;
        var mode = OperationalCapitalMode.LiveOperational;
        bool strictParity = true;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--input":
                    if (i + 1 >= args.Length) throw new ArgumentException("--input requires a path.");
                    inputPath = args[++i];
                    break;
                case "--output":
                    if (i + 1 >= args.Length) throw new ArgumentException("--output requires a path.");
                    outputPath = args[++i];
                    break;
                case "--synthetic-smoke":
                    syntheticSmoke = true;
                    break;
                case "--initial-equity":
                    if (i + 1 >= args.Length || !decimal.TryParse(args[++i], NumberStyles.Number, CultureInfo.InvariantCulture, out initialEquity) || initialEquity <= 0m)
                        throw new ArgumentException("--initial-equity requires a strictly positive decimal.");
                    break;
                case "--mode":
                    if (i + 1 >= args.Length || !Enum.TryParse<OperationalCapitalMode>(args[++i], ignoreCase: true, out mode))
                        throw new ArgumentException("--mode must be LiveOperational or HistoricalQualification.");
                    break;
                case "--strict-parity":
                    if (i + 1 >= args.Length || !bool.TryParse(args[++i], out strictParity))
                        throw new ArgumentException("--strict-parity must be true or false.");
                    break;
                default:
                    throw new ArgumentException($"Unknown clean-slate-replay option: {arg}");
            }
        }

        IReadOnlyList<CleanSlateReplayBar> bars;
        IReadOnlyList<BrokerCashFlowTransaction>? cashFlows = null;

        if (!string.IsNullOrWhiteSpace(inputPath))
        {
            var raw = File.ReadAllText(inputPath);
            var parsed = JsonSerializer.Deserialize<CleanSlateReplayCliInput>(raw, JsonOpts)
                ?? throw new InvalidDataException("Invalid clean-slate-replay JSON input.");
            bars = CarryDirectionalSwap(parsed.Bars ?? Array.Empty<CleanSlateReplayBar>());
            cashFlows = parsed.CashFlows;
        }
        else if (syntheticSmoke)
        {
            bars = BuildDeterministicSyntheticSmokeBars();
        }
        else
        {
            throw new ArgumentException("Specify either --input <path.json> or --synthetic-smoke.");
        }

        var provenance = mode == OperationalCapitalMode.HistoricalQualification
            ? "CLI_CLEAN_SLATE_HISTORICAL_QUALIFICATION"
            : "CLI_CLEAN_SLATE_LIVE_OPERATIONAL";

        var cfg = strictParity
            ? CleanSlateReplayConfig.CreateStrictBrokerParity(mode, initialEquity, provenance)
            : CleanSlateReplayConfig.CreateSyntheticLegacyTestConfig(mode, initialEquity, provenance);

        var result = CleanSlateReplayRunner.Run(cfg, bars, scheduledCashFlows: cashFlows);

        var closedTrades = result.ClosedCycles
            .Select(c =>
            {
                var hard21Eligible = c.IsHard21Eligible &&
                                     CleanSlateFitnessEvaluator.IsHard21EligibleExitReason(c.ExitReason, requireNonEmpty: true);
                return new CleanSlateFitnessTradePoint(
                    CloseTimeUtcMs: c.ExitTimeUtcMs,
                    NetProfitEur: c.NetPnlEur,
                    Symbol: c.Symbol,
                    PositionId: c.PositionId,
                    IsCompleteRoundTrip: hard21Eligible,
                    IsLegitimatelyFunded: c.VolumeUnits > 0m,
                    IsPartialReduction: !hard21Eligible,
                    IsSignalOnly: false,
                    ExitReason: c.ExitReason);
            })
            .ToArray();
        long? evalStartUtcMs = bars.Count > 0 ? bars.Min(b => b.TimestampUtcMs) : null;
        long? evalEndUtcMs = bars.Count > 0 ? bars.Max(b => b.TimestampUtcMs) + 1L : null;
        IReadOnlyList<CleanSlateEligibleWeek>? systemWeeks = bars.Count > 0
            ? CleanSlateFitnessEvaluator.BuildSystemWeeksFromBarTimestamps(bars.Select(b => b.TimestampUtcMs).ToArray())
            : null;
        var wins = result.ClosedCycles.Count(c => c.NetPnlEur > 0m);
        var losses = result.ClosedCycles.Count(c => c.NetPnlEur <= 0m);
        var grossWin = result.ClosedCycles.Where(c => c.NetPnlEur > 0m).Sum(c => c.NetPnlEur);
        var grossLoss = Math.Abs(result.ClosedCycles.Where(c => c.NetPnlEur < 0m).Sum(c => c.NetPnlEur));
        var pf = grossLoss > 0m
            ? (double)(grossWin / grossLoss)
            : (grossWin > 0m ? double.PositiveInfinity : 0.0d);

        // Track A PR-A1 (A4): equity DD (continuous mark) and realized balance DD are distinct quantities.
        var (equityDd, balanceDd) = ComputeFitnessDrawdowns(result, initialEquity);
        var fitness = CleanSlateFitnessEvaluator.Evaluate(new CleanSlateFitnessInput(
            NetProfitEur: result.RealizedNetPnlEur,
            InitialEquityEur: initialEquity,
            MaxEquityDrawdownFraction: equityDd,
            MaxBalanceDrawdownFraction: balanceDd,
            TotalTrades: result.TotalClosedCycles,
            WinningTrades: wins,
            LosingTrades: losses,
            ProfitFactor: pf,
            ClosedTrades: closedTrades,
            SystemWeeks: systemWeeks,
            EvaluationStartUtcMs: evalStartUtcMs,
            EvaluationEndUtcMs: evalEndUtcMs));

        return new CleanSlateReplayCliSummary(
            Mode: result.Mode.ToString(),
            InitialBalanceEur: initialEquity,
            StrictBrokerParity: strictParity,
            FinalEquityEur: result.FinalEquityEur,
            RealizedNetPnlEur: result.RealizedNetPnlEur,
            MaxDrawdownFraction: result.MaxDrawdownFraction,
            FinalNavPerUnit: result.FinalPeakSnapshot.NavPerUnit,
            PeakNavPerUnit: result.FinalPeakSnapshot.PeakNavPerUnit,
            FloorEur: result.FinalPeakSnapshot.FloorEur,
            TotalClosedCycles: result.TotalClosedCycles,
            Hard21EligibleClosedCycles: result.Hard21EligibleClosedCycles,
            FloorGuardTriggeredCount: result.FloorGuardTriggeredCount,
            OpenPositionsAtEnd: result.OpenPositionsAtEnd,
            DecisionsCount: result.Decisions.Count,
            DeterministicDigestSha256: result.DeterministicDigestSha256,
            Fitness: fitness,
            DynamicUniverseTelemetry: result.DynamicUniverseTelemetry,
            ShadowCounterfactualTelemetry: result.ShadowCounterfactualTelemetry,
            CrossMarketTelemetry: result.CrossMarketTelemetry,
            MaxBalanceDrawdownFraction: balanceDd);
    }

    /// <summary>
    /// Track A PR-A1 (A4): equity DD = continuous mark-to-market DD of the runner; balance DD = DD of the realized
    /// balance path from chronologically ordered closed cycles (never the same value printed twice).
    /// </summary>
    public static (decimal EquityDrawdownFraction, decimal BalanceDrawdownFraction) ComputeFitnessDrawdowns(
        CleanSlateReplayResult result, decimal initialEquity)
    {
        ArgumentNullException.ThrowIfNull(result);
        var balanceDd = DualContinuousDrawdownTracker.BalanceDrawdownFraction(initialEquity,
            result.ClosedCycles.Select(c => (c.ExitTimeUtcMs, c.NetPnlEur)));
        return (result.MaxDrawdownFraction, balanceDd);
    }

    /// <summary>Directional swap producer wiring (PR #1279): bars supplied through --input keep the signed directional daily
    /// swap (EUR per unit, Long/Short) exactly as given in the JSON. A side that is absent stays null, so the rotation keeps
    /// the legacy worst-case fallback; nothing is derived or invented. Synthetic smoke bars have no directional swap source.</summary>
    internal static IReadOnlyList<CleanSlateReplayBar> CarryDirectionalSwap(IReadOnlyList<CleanSlateReplayBar> bars) =>
        bars.Select(b => b is null ? b! : b with
        {
            DirectionalSwapLongPerUnitEur = b.DirectionalSwapLongPerUnitEur,
            DirectionalSwapShortPerUnitEur = b.DirectionalSwapShortPerUnitEur,
        }).ToArray();

    public static IReadOnlyList<CleanSlateReplayBar> BuildDeterministicSyntheticSmokeBars(int barCount = 48)
    {
        var bars = new List<CleanSlateReplayBar>(barCount);
        const long startTs = 1_760_000_000_000L; // 2025-10-09 UTC
        const long stepMs = 3_600_000L; // H1
        decimal price = 1.1000m;

        for (var i = 0; i < barCount; i++)
        {
            var delta = (i % 7 == 0 ? -0.0008m : 0.0006m);
            price += delta;
            var bid = price;
            var ask = price + 0.0001m;
            var mid = (bid + ask) / 2m;
            bars.Add(new CleanSlateReplayBar(
                TimestampUtcMs: startTs + (i * stepMs),
                Symbol: "EURUSD",
                AssetClass: "FX",
                Factor: "EURUSD",
                Family: "CLEAN_SLATE",
                Bid: bid,
                Ask: ask,
                High: ask + 0.0004m,
                Low: bid - 0.0004m,
                EurPerUnitPerPrice: 0.90m,
                MinVolumeUnits: 1_000m,
                VolumeStepUnits: 1_000m,
                MaxVolumeUnits: 100_000m,
                MarginPerUnitEur: 0.0333m,
                EntryCostPerUnitEur: 0.00003m,
                CloseCostPerUnitEur: 0.00003m,
                AdverseSlippagePrice: 0.0001m,
                GapFractionQ99: 0.01m,
                CanCrossClose: false,
                CostBps: 2.0d,
                ObservedMarketPrice: mid,
                Open: mid,
                MinimumCommissionEur: 0.01m,
                SwapPerDayPerUnitEur: 0.00001m));
        }

        return bars;
    }
}
