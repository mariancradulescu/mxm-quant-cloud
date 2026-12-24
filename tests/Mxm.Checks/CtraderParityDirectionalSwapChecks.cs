// MXM resume 2026-12-24 — PR #1279: directional rotation swap parity Replay/Cloud vs Wave2Eval.
// Wave2Eval: sSwapRaw = ObservedDailySwapEur(contract, closeTime, closeTime + horizon, direction, minU, ..., ExactFractional);
//            sSwapCost = sSwapRaw < 0 ? -sSwapRaw / minU : 0. SYNTHETIC contract terms only; no authentic swap is invented.
#nullable enable
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class CtraderParityDirectionalSwapChecks
{
    private const long HourMs = 3_600_000L;
    private const long DayMs = 86_400_000L;

    private static CausalRlsSignalCandidate Sig(string sym, int dir, int h, double mu) => new(
        sym, "COMPACT", "H1", h, dir, mu, 1d, mu - 1d, 1d, 0.004d, 0.01d, 1d, 50d, 50d, Array.Empty<double>());

    internal static void Run(Action<bool, string> check)
    {
        var terms = new NativeObservedContractTerms(Symbol: "EURUSD", QuoteAsset: "USD", ObservedAtUtcMs: 1, MinimumUnits: 100m,
            VolumeStepUnits: 100m, MaximumUnits: 100000m, LotUnits: 100000m, CommissionType: 1, PreciseRateWire: 0,
            MinimumCommissionType: 1, PreciseMinimumWire: 0, MinimumCommissionAsset: null, PnlConversionFeeBps: 0,
            SwapCalculationType: 0, LongSwap: -3.1m, ShortSwap: 0.7m, PipPosition: 4, SwapPeriodHours: 24,
            SwapTimeUtcMinute: 1320, TripleSwapWeekday: 3, ChargeSwapAtWeekends: false, SkipSwapPeriods: 0);
        var fx = new NativeOriginalFxRate(0.9m, 0.9m, Array.Empty<string>());
        const decimal minU = 100m;

        int compared = 0, mismatchDirectional = 0, legacyDiffers = 0, longAdverse = 0, shortCredit = 0, triple = 0, mismatchOneSided = 0;
        for (var d = 0; d < 21; d++)
        {
            var from = (20000 + d) * DayMs + 5 * HourMs;
            // Signed daily swap per unit = ObservedDailySwapEur over a one-day probe that contains exactly one 1x rollover.
            decimal? Daily(int side)
            {
                for (var k = 1; k <= 4; k++)
                {
                    var probeTo = from + k * DayMs;
                    var clocks = NativeBrokerContractCosts.ObservedDailySwapChargeClocks(terms, from, probeTo, side, minU, false, from);
                    if (clocks is null || clocks.Length == 0) continue;
                    var v = NativeBrokerContractCosts.ObservedDailySwapEur(terms, from, probeTo, side, minU, false, 0, 2, 5,
                        _ => new NativeObservedRolloverQuote(1.1m, fx), from, SwapAccrualRounding.ExactFractional);
                    var days = CausalFinancingCostEstimator.CountRolloverSwapDays(from, probeTo, 1320, DayOfWeek.Wednesday, false);
                    return v is decimal x && days > 0 ? x / minU / days : null;
                }
                return null;
            }
            var dailyLong = Daily(1);
            var dailyShort = Daily(-1);
            foreach (var h in new[] { 4, 12, 24, 48, 72, 120 })
            foreach (var dir in new[] { 1, -1 })
            {
                var to = from + h * HourMs;
                var raw = NativeBrokerContractCosts.ObservedDailySwapEur(terms, from, to, dir, minU, false, 0, 2, 5,
                    _ => new NativeObservedRolloverQuote(1.1m, fx), from, SwapAccrualRounding.ExactFractional);
                if (raw is not decimal sv || dailyLong is null || dailyShort is null) continue;
                var w2SwapCost = sv < 0m ? -sv / minU : 0m; // Wave2Eval transcription
                var swapDays = CausalFinancingCostEstimator.CountRolloverSwapDays(from, to, 1320, DayOfWeek.Wednesday, false);
                var worst = Math.Max(Math.Abs(dailyLong.Value), Math.Abs(dailyShort.Value));
                var got = CleanSlateCompetingCandidatePricing.DirectionalRotationSwapCostPerUnitEur(dir, swapDays, worst, dailyLong, dailyShort);
                compared++;
                if (Math.Abs(got - w2SwapCost) > 0.000000000000000001m) mismatchDirectional++;
                var legacy = CleanSlateCompetingCandidatePricing.DirectionalRotationSwapCostPerUnitEur(dir, swapDays, worst, null, null);
                if (legacy != w2SwapCost) legacyDiffers++;
                if (dir > 0 && w2SwapCost > 0m) longAdverse++;
                if (dir < 0 && sv > 0m && w2SwapCost == 0m) shortCredit++;
                if (swapDays >= 3) triple++;
                // Only one side supplied: no directional inference, legacy worst-case retained.
                var oneSided = CleanSlateCompetingCandidatePricing.DirectionalRotationSwapCostPerUnitEur(dir, swapDays, worst, dailyLong, null);
                if (oneSided != legacy) mismatchOneSided++;

                // Full snapshot: directional input gives the Wave2Eval net edge; absent input keeps the legacy worst-case.
                var baseIn = new CleanSlateCompetingCandidateInput("EURUSD", 1.09995m, 1.10005m, 0.9m, minU, 0.0367m, 0.00001m, 0.00001m, 0m,
                    0.000055m, 0.002m, worst, 1320, DayOfWeek.Wednesday, false, from);
                var dirIn = baseIn with { DirectionalSwapLongPerUnitEur = dailyLong, DirectionalSwapShortPerUnitEur = dailyShort };
                var sig = Sig("EURUSD", dir, h, 80d);
                var a = CleanSlateCompetingCandidatePricing.FromBarTerms(dirIn, sig);
                var b = CleanSlateCompetingCandidatePricing.FromBarTerms(baseIn, sig);
                if (a is not null && b is not null)
                {
                    var delta = a.ExpectedNetEdgeEur - b.ExpectedNetEdgeEur; // = (legacy - directional) * minU
                    if (Math.Abs(delta - (legacy - w2SwapCost) * minU) > 0.000000000001m) mismatchDirectional++;
                }
            }
        }
        check(compared > 0 && mismatchDirectional == 0 && longAdverse > 0 && shortCredit > 0 && triple > 0 && mismatchOneSided == 0,
            $"CPR10-1: directional swap carried on Replay/Cloud bars gives the Wave2Eval ObservedDailySwapEur/ExactFractional adverse swap per direction (compared={compared}, mismatches={mismatchDirectional}, longAdverse={longAdverse}, shortCreditIgnored={shortCredit}, tripleOrMultiDay={triple}, oneSidedFallbackMismatches={mismatchOneSided})");
        check(compared > 0 && legacyDiffers > 0,
            $"CPR10-2: without directional input the legacy worst-case swap differs from Wave2Eval directional swap (compared={compared}, legacyDiffers={legacyDiffers})");

        // Bars carry the directional fields; absent by default (no invented values).
        var rb = new CleanSlateReplayBar(0, "EURUSD", "FX", "F", "TREND", 1.1m, 1.1001m, 1.101m, 1.099m, 1m, 100m, 100m, 1000m, 0.03m,
            0.0001m, 0.0001m, 0.0001m, 0.002m, false, 2.0, 1.1m);
        var rbDir = rb with { DirectionalSwapLongPerUnitEur = -0.000279m, DirectionalSwapShortPerUnitEur = 0.000063m };
        check(rb.DirectionalSwapLongPerUnitEur is null && rb.DirectionalSwapShortPerUnitEur is null &&
              rbDir.DirectionalSwapLongPerUnitEur == -0.000279m && rbDir.DirectionalSwapShortPerUnitEur == 0.000063m &&
              typeof(CloudBarQuote).GetProperty("DirectionalSwapLongPerUnitEur") is not null &&
              typeof(CloudBarQuote).GetProperty("DirectionalSwapShortPerUnitEur") is not null,
            "CPR10-3: Replay and Cloud bars carry optional directional signed daily swap (default null = legacy worst-case)");


        // ask-oiqvvc: producer wiring. Replay CLI --input carries synthetic directional values supplied in the JSON.
        var cliOpts = new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };
        var cliSmoke = CleanSlateReplayCli.BuildDeterministicSyntheticSmokeBars(6);
        var cliJsonDir = System.Text.Json.JsonSerializer.Serialize(new CleanSlateReplayCliInput(
            cliSmoke.Select(b => b with { DirectionalSwapLongPerUnitEur = -0.000279m, DirectionalSwapShortPerUnitEur = 0.000063m }).ToArray()), cliOpts);
        var cliJsonNone = System.Text.Json.JsonSerializer.Serialize(new CleanSlateReplayCliInput(cliSmoke), cliOpts);
        var cliDir = CleanSlateReplayCli.CarryDirectionalSwap(System.Text.Json.JsonSerializer.Deserialize<CleanSlateReplayCliInput>(cliJsonDir, cliOpts)!.Bars);
        var cliNone = CleanSlateReplayCli.CarryDirectionalSwap(System.Text.Json.JsonSerializer.Deserialize<CleanSlateReplayCliInput>(cliJsonNone, cliOpts)!.Bars);
        var cliCarried = cliDir.Count == 6 && cliDir.All(b => b.DirectionalSwapLongPerUnitEur == -0.000279m && b.DirectionalSwapShortPerUnitEur == 0.000063m);
        var cliAbsentNull = cliNone.Count == 6 && cliNone.All(b => b.DirectionalSwapLongPerUnitEur is null && b.DirectionalSwapShortPerUnitEur is null) &&
            cliSmoke.All(b => b.DirectionalSwapLongPerUnitEur is null && b.DirectionalSwapShortPerUnitEur is null);
        var cliCost = CleanSlateCompetingCandidatePricing.DirectionalRotationSwapCostPerUnitEur(1, 1, 0.000279m,
            cliDir[0].DirectionalSwapLongPerUnitEur, cliDir[0].DirectionalSwapShortPerUnitEur);
        var cliCredit = CleanSlateCompetingCandidatePricing.DirectionalRotationSwapCostPerUnitEur(-1, 1, 0.000279m,
            cliDir[0].DirectionalSwapLongPerUnitEur, cliDir[0].DirectionalSwapShortPerUnitEur);
        check(cliCarried && cliAbsentNull && cliCost == 0.000279m && cliCredit == 0m,
            $"CPR10-4: Replay CLI --input producer carries synthetic directional swap to the rotation (long adverse cost, short credit ignored) and keeps null when absent (carried={cliCarried}, absentNull={cliAbsentNull}, longCost={cliCost}, shortCost={cliCredit})");

        // cBot producers (MxmCloud.CleanSlate.cs) are not compiled into Mxm.Checks: verify each CloudBarQuote producer passes
        // the resolver's signed directional swap (broker symbol SwapLong/SwapShort converted to EUR per unit).
        var cbotSrc = FindRepoFile(Path.Combine("src", "Mxm.Cloud", "MxmCloud.CleanSlate.cs"));
        var cbotText = cbotSrc is null ? string.Empty : File.ReadAllText(cbotSrc);
        var producers = System.Text.RegularExpressions.Regex.Matches(cbotText, @"new CloudBarQuote\(").Count;
        var wiredLong = System.Text.RegularExpressions.Regex.Matches(cbotText, @"DirectionalSwapLongPerUnitEur: terms\.SwapLongPerDayPerUnitEur").Count;
        var wiredShort = System.Text.RegularExpressions.Regex.Matches(cbotText, @"DirectionalSwapShortPerUnitEur: terms\.SwapShortPerDayPerUnitEur").Count;
        var cliSrc = FindRepoFile(Path.Combine("src", "Mxm.Replay", "CleanSlateReplayCli.cs"));
        var cliWired = cliSrc is not null && File.ReadAllText(cliSrc).Contains("bars = CarryDirectionalSwap(", StringComparison.Ordinal);
        check(cbotSrc is not null && producers == 3 && wiredLong == 3 && wiredShort == 3 && cliWired,
            $"CPR10-5: cBot bar producers wire directional swap from resolved contract terms and Replay CLI input path carries it (cBotProducers={producers}, wiredLong={wiredLong}, wiredShort={wiredShort}, cliWired={cliWired})");
    }

    private static string? FindRepoFile(string relative)
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            var candidate = Path.Combine(d.FullName, relative);
            if (File.Exists(candidate) && File.Exists(Path.Combine(d.FullName, "docs", "OWNER_SPEC.md"))) return candidate;
        }
        var cwd = Path.Combine(Directory.GetCurrentDirectory(), relative);
        return File.Exists(cwd) ? cwd : null;
    }
}
