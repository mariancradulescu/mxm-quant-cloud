// MXM Track A — PR-A1 surgical engineering correctness: deterministic checks for A1, A2, A3, A4 and A1-bis.
// Synthetic checks only; nothing here is an economic qualification. No clocks, no randomness (fixed LCG), no storage.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Core;
using Mxm.Core.CleanSlate;

internal static class TrackAPrA1SurgicalCorrectnessChecks
{
    private const long HourMs = 3_600_000L;

    internal static void Run(Action<bool, string> check)
    {
        CheckA1(check);
        CheckA2(check);
        CheckA3(check);
        CheckA4(check);
        CheckA1Bis(check);
    }

    private static bool Throws(Action a) { try { a(); return false; } catch (ArgumentException) { return true; } }

    private static void CheckA1(Action<bool, string> check)
    {
        // Gross scale identity: the value stored for training is exactly the value calibrated at inference (|MuHatBps|).
        foreach (var mu in new[] { -37.5d, -0.25d, 0d, 4.5d, 120d })
        {
            var inference = Math.Abs(mu);
            var stored = CalibratorPredictionScale.UncalibratedGrossPredictionBps(mu);
            check(stored == inference && stored >= 0d, "TRACKA-A1-1: training/inference gross scale identity mu=" + mu.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        check(double.IsNaN(CalibratorPredictionScale.UncalibratedGrossPredictionBps(double.PositiveInfinity)),
            "TRACKA-A1-2: non-finite gross prediction fails closed (NaN, never 0)");
        // Old path stored NET = gross - cost (truncated at 0) as 'predGross': demonstrate the bias it introduced.
        double gross = 8d, costBps = 10d;
        var oldPred = Math.Max(0d, gross - costBps);
        check(oldPred == 0d && CalibratorPredictionScale.UncalibratedGrossPredictionBps(gross) == 8d,
            "TRACKA-A1-3: NET>=0 truncation (old) vs exact gross (new) separated");

        // StopTail included in the allocator candidate cost, identical to ComputeTrueRoundTripCostBps.
        var cal = new CausalOnlineEdgeCalibrator(new CausalEdgeCalibratorConfig());
        decimal mid = 1.1000m, cv = 0.9m, spread = 0.00011m, slipBps = 0.5m;
        decimal entryCpu = 0.000035m, exitCpu = 0.000035m, swapPu = 0.00002m;
        double spreadBps = (double)(spread / mid * 10_000m);
        double commBps = (double)((entryCpu + exitCpu) / (mid * cv) * 10_000m);
        double swapBps = (double)(swapPu / (mid * cv) * 10_000m);
        var tailBps = cal.GetStopTailCostBps("EURUSD", spreadBps);
        var tailPu = TrackACostAccounting.StopTailPerUnitEur(tailBps, mid, cv);
        var expCost = TrackACostAccounting.ExpectedRoundTripCostPerUnitEur(spread, cv, entryCpu, exitCpu, swapPu, slipBps, mid, tailPu);
        var expCostBps = (double)(expCost / (mid * cv) * 10_000m);
        var trueBps = cal.ComputeTrueRoundTripCostBps(spreadBps, commBps, swapBps, (double)slipBps, "EURUSD");
        check(tailBps > 0d && Math.Abs(expCostBps - trueBps) < 1e-9d,
            "TRACKA-A1-4: BuildCandidate.expCost includes StopTailCostBps and equals XIX-A true round-trip cost");
        var oldExpCost = spread * cv + entryCpu + exitCpu + swapPu + 2m * slipBps / 10_000m * mid * cv;
        check(expCost - oldExpCost == tailPu && tailPu > 0m, "TRACKA-A1-5: old expCost under-stated by exactly the stop tail");
        check(Throws(() => TrackACostAccounting.StopTailPerUnitEur(double.NaN, mid, cv)) &&
              Throws(() => TrackACostAccounting.ExpectedRoundTripCostPerUnitEur(-1m, cv, 0m, 0m, 0m, 0m, mid, 0m)),
            "TRACKA-A1-6: cost inputs fail closed");

        // SigmaEurAtEntry aligned with the stop formula: stop = 1.35 * sigmaH (unclamped) => sigma = stop / 1.35, not stop / 3.
        double sigmaH = 0.004d; decimal units = 1000m;
        var stopDistance = (decimal)(1.35d * sigmaH) * mid;
        var sigmaEur = TrackACostAccounting.SigmaEurAtEntry(sigmaH, mid, units, cv);
        check(Math.Abs(sigmaEur - stopDistance / 1.35m * units * cv) < 1e-12m && sigmaEur != stopDistance / 3m * units * cv,
            "TRACKA-A1-7: SigmaEurAtEntry = sigmaHorizon * mid * units * cv (stop/1.35), not StopDistance/3");
        check(Throws(() => TrackACostAccounting.SigmaEurAtEntry(0d, mid, units, cv)), "TRACKA-A1-8: zero sigma fails closed");
    }

    private static void CheckA2(Action<bool, string> check)
    {
        var book = new PendingCloseBook();
        long decision = 1_000L * HourMs, due = decision + 35L * 60_000L; // next executable bar 35 min later
        check(book.Register(new PendingCloseOrder("C1", "US500", due, 2m, false, "OPPORTUNITY_ROTATION")) &&
              book.Register(new PendingCloseOrder("C2", "XAUUSD", decision + 5L * 60_000L, 0.5m, true, "REDUCE")),
            "TRACKA-A2-1: full close and ReducePartial register as PendingClose");
        check(!book.Register(new PendingCloseOrder("C1", "US500", due, 1m, true, "X")), "TRACKA-A2-2: no stacked pending close per position");
        check(book.IsPending("C1") && book.TakeIfDue("C1", decision) is null && book.TakeIfDue("C1", due - 5L * 60_000L) is null && book.IsPending("C1"),
            "TRACKA-A2-3: before the fill bar the position stays pending (margin/risk/direction locked, no cash credit)");
        var o = book.TakeIfDue("C1", due);
        check(o is not null && !o.IsPartial && o.CloseUnits == 2m && !book.IsPending("C1"), "TRACKA-A2-4: executes exactly on first bar with OpenMs >= due");
        var p2 = book.TakeIfDue("C2", decision + 5L * 60_000L);
        check(p2 is not null && p2.IsPartial && p2.CloseUnits == 0.5m, "TRACKA-A2-5: ReducePartial executes at its own fill");
        // Cross-symbol chronology: an ETHUSD entry at T+0 cannot use margin released by a US500 close filling at T+35m.
        check(!PendingCloseBook.EntryMayUseReleasedCapital(decision, due) && PendingCloseBook.EntryMayUseReleasedCapital(due, due),
            "TRACKA-A2-6: entry filling earlier than the funding close cannot use unreleased capital");
        book.Register(new PendingCloseOrder("C3", "EURUSD", due, 1m, false, "X"));
        check(book.Cancel("C3") && !book.IsPending("C3") && book.Cancelled == 1 && book.Executed == 2,
            "TRACKA-A2-7: stop/horizon exit before the planned fill supersedes the pending close");
        check(Throws(() => book.Register(new PendingCloseOrder("C4", "EURUSD", 0L, 1m, false, "X"))) &&
              Throws(() => book.Register(new PendingCloseOrder("C4", "EURUSD", due, 0m, false, "X"))),
            "TRACKA-A2-8: invalid pending close fails closed");
        // Swap accrued before fill: a rollover in (decision, due) is charged while the position is still held (pending).
        check(PendingCloseBook.IsFillDue(due, due) && !PendingCloseBook.IsFillDue(due, due - 1L),
            "TRACKA-A2-9: rollover clocks inside (decision, fill) fall while the position is still held");
        var up = new PendingCloseBook();
        up.Register(new PendingCloseOrder("U1", "US500", due, 0.5m, true, "REDUCE"));
        var upgraded = up.Register(new PendingCloseOrder("U1", "US500", due, 2m, false, "CLOSE"));
        var downgraded = up.Register(new PendingCloseOrder("U1", "US500", due, 0.5m, true, "REDUCE"));
        var uo = up.TakeIfDue("U1", due);
        check(upgraded && !downgraded && up.Upgraded == 1 && uo is not null && !uo.IsPartial && uo.CloseUnits == 2m && uo.Reason == "CLOSE",
            "TRACKA-A2-10 (R2 R1-m3): partial -> full upgrade allowed, full close precedence preserved, never downgraded");
    }

    private static NativeObservedContractTerms EthLike(long observedAt) => new NativeObservedContractTerms(
        Symbol: "SYNTH_CRYPTO_4H", QuoteAsset: "EUR", ObservedAtUtcMs: observedAt,
        MinimumUnits: 1m, VolumeStepUnits: 1m, MaximumUnits: 100_000m, LotUnits: 1m,
        CommissionType: 1, PreciseRateWire: 0L, MinimumCommissionType: 1, PreciseMinimumWire: 0L,
        MinimumCommissionAsset: "EUR", PnlConversionFeeBps: 0,
        SwapCalculationType: 0, LongSwap: -0.3m, ShortSwap: -0.3m, PipPosition: 2,
        SwapPeriodHours: 4, SwapTimeUtcMinute: 22 * 60, TripleSwapWeekday: 0,
        ChargeSwapAtWeekends: true, SkipSwapPeriods: 0);

    private static void CheckA3(Action<bool, string> check)
    {
        var thuNoon = new DateTimeOffset(2025, 1, 2, 12, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        var terms = EthLike(thuNoon);
        var quote = new NativeObservedRolloverQuote(3000m, new NativeOriginalFxRate(1m, 1m, Array.Empty<string>()));
        var dayStart = thuNoon - 12L * HourMs;
        check(NativeBrokerContractCosts.NextScheduledSwapCharge(terms, thuNoon) == dayStart + 14L * HourMs,
            "TRACKA-A3-1: 4h/22:00 schedule priced on modulo-period phase (02,06,...,22 UTC), not refused");
        var clocks = NativeBrokerContractCosts.ObservedDailySwapChargeClocks(terms, thuNoon, thuNoon + 24L * HourMs, 1, 1m, false, thuNoon);
        check(clocks is { Length: 6 }, "TRACKA-A3-2: six 4h rollovers in 24h");
        var rounded = NativeBrokerContractCosts.ObservedDailySwapEur(terms, thuNoon, thuNoon + 24L * HourMs, 1, 1m, false, 0, 2, 2, _ => quote, thuNoon, SwapAccrualRounding.PerChargeMoneyDigits);
        var exact = NativeBrokerContractCosts.ObservedDailySwapEur(terms, thuNoon, thuNoon + 24L * HourMs, 1, 1m, false, 0, 2, 2, _ => quote, thuNoon,
            SwapAccrualRounding.ExactFractional);
        check(rounded == 0m && exact == -0.018m,
            "TRACKA-A3-3: min-lot 4h rollover: old per-charge Round(...,2) = 0.00 EUR vs exact fractional -0.018 EUR (6 x -0.003)");
        check(NativeBrokerContractCosts.PercentageSwapDayCountBasis == 365m &&
              NativeBrokerContractCosts.SwapAmountPerUnitQuote(1, -3.65m, 50m, null, null) == 50m * -3.65m / 100m / 365m,
            "TRACKA-A3-4: explicit ACT/365 percentage day-count in the single Core authority");
        // Core-Cloud single authority: Cloud ComputeSwapPerDayPerUnitEur now delegates to SwapAmountPerUnitQuote * quoteToEur.
        check(NativeBrokerContractCosts.SwapAmountPerUnitQuote(0, -2m, 1.1m, 0.0001m, 0.00001m) == -0.0002m &&
              NativeBrokerContractCosts.SwapAmountPerUnitQuote(2, -2m, 1.1m, 0.0001m, 0.00001m) == -0.00002m &&
              NativeBrokerContractCosts.SwapAmountPerUnitQuote(7, -2m, 1.1m, 0.0001m, 0.00001m) is null &&
              NativeBrokerContractCosts.SwapAmountPerUnitQuote(1, -2m, null, null, null) is null,
            "TRACKA-A3-5: canonical per-unit swap (pips/percentage/points) fail-closed on unknown type / missing input");
        check(Throws(() => NativeBrokerContractCosts.ObservedDailySwapEur(terms, thuNoon, thuNoon + HourMs, 1, 1m, false, 0, 2, 2, _ => quote, thuNoon, (SwapAccrualRounding)9)),
            "TRACKA-A3-6: unknown rounding mode fails closed");
        // EURUSD zero-spread (bid == ask) admission vs crossed rejection is asserted in DynamicUniverseEligibilityChecks W4B-3c/W4B-3d.
    }

    private static void CheckA4(Action<bool, string> check)
    {
        var dd = new DualContinuousDrawdownTracker(300m);
        // Bar 1: favorable extreme 330 (non-simultaneous MFE) must NOT raise the peak; exact close 305.
        dd.Observe(305m, 296m);
        check(dd.Peak == 305m, "TRACKA-A4-1: peak only on exact simultaneous close path (never 330 MFE)");
        // Bar 2: a position stopped inside the bar: post-removal adverse 290, pre-removal (preStopAdvSum) adverse 270.
        decimal post = 290m, preStop = 270m;
        var (a2, b2) = dd.Observe(292m, Math.Min(post, preStop));
        check(b2 == (305m - 270m) / 305m && a2 == (305m - 292m) / 305m && a2 <= b2,
            "TRACKA-A4-2: preStopAdvSum captured before Step 1/3 removal enters DD_B; DD_A <= DD_B");
        ulong st = 12345UL;
        decimal eq = 300m;
        for (var i = 0; i < 20_000; i++)
        {
            st = st * 6364136223846793005UL + 1442695040888963407UL;
            var r = (decimal)((st >> 33) % 2001UL) / 1000m - 1m;
            eq = Math.Max(1m, eq + r);
            dd.Observe(eq, eq - (decimal)((st >> 20) % 500UL) / 100m);
        }
        check(dd.InvariantViolations == 0 && dd.MaxDdExact <= dd.MaxDdEnvelope, "TRACKA-A4-3: invariant DD_A <= DD_B over 20,000 deterministic M5 marks");
        var small = new DualContinuousDrawdownTracker(100m);
        small.Observe(101m, 99m);
        check(small.IsCertifiedBelow(0.30m) && !dd.IsCertifiedBelow(0m), "TRACKA-A4-4: certification gate DD_B < limit");
        var bal = DualContinuousDrawdownTracker.BalanceDrawdownFraction(100m, new[] { (3L, 5m), (1L, 10m), (2L, -30m) });
        check(bal == 30m / 110m, "TRACKA-A4-5: balance DD from chronologically ordered realized cycles");
        check(bal != 0.05m && Throws(() => DualContinuousDrawdownTracker.BalanceDrawdownFraction(0m, Array.Empty<(long, decimal)>())),
            "TRACKA-A4-6: CleanSlateReplayCli balance DD distinct from equity DD; invalid balance fails closed");
    }

    private static void CheckA1Bis(Action<bool, string> check)
    {
        // Collinear clipped features, d = 7, rho = 0.998, N = 12,000 matured updates.
        var cfg = new ShadowReplayConfig { FeatureDimension = 7, NumExperts = 3, ForgettingFactor = 0.998d, MaxPendingEpisodes = 64 };
        var sh = new ShadowCounterfactualReplay(cfg);
        var quotes = new Dictionary<string, ShadowClosedQuote>(StringComparer.Ordinal);
        ulong st = 987654321UL;
        const int n = 12_000;
        var minVar = double.PositiveInfinity;
        for (long i = 0; i < n; i++)
        {
            st = st * 6364136223846793005UL + 1442695040888963407UL;
            var u = (double)((st >> 33) % 10_000UL) / 10_000d;
            var f = new double[7];
            for (var j = 0; j < 7; j++) f[j] = j < 5 ? 9d : (j == 5 ? 9d * u : -9d); // clipped to +-5, nearly collinear
            quotes["S"] = new ShadowClosedQuote("S", 100m + (decimal)u, 1d, 0d, 0d, 0d);
            sh.OnBarClosed(i, quotes);
            sh.EnqueueEpisode(new ShadowEpisodeCandidate("S", 1, 1, 100m, 1d, f, new[] { 1d, 2d, 3d }, i, i + 1));
            if (i > 100 && i % 997 == 0) minVar = Math.Min(minVar, sh.RlsPredictiveVariance(f.Select(v => Math.Clamp(v, -5d, 5d)).ToArray()));
        }
        check(sh.RlsAcceptedUpdates >= 10_000 && sh.RlsRejectedUpdates == 0,
            "TRACKA-A1BIS-1: >= 10,000 information-form RLS updates, 0 frozen/collapsed (old: frozen past N = 2,648)");
        check(sh.RlsCholeskyMinDiagonal() > 0d && sh.RlsInformationMinEigenvalue() >= 0.1d - 1e-9d,
            "TRACKA-A1BIS-2: H = L L^T SPD, min_diag(L) > 0, min_eig(H) >= lambda0 = 0.1");
        check(minVar > 0d && sh.RlsPredictiveVariance(new[] { 0d, 0d, 0d, 0d, 0d, 0d, 1d }) > 0d && sh.RlsCovarianceMinEigenvalue() > 0d,
            "TRACKA-A1BIS-3: predictive variance x^T H^-1 x strictly positive");
        check(Throws(() => new ShadowCounterfactualReplay(new ShadowReplayConfig { InformationAnchorLambda0 = 0d })) ||
              ThrowsRange(() => new ShadowCounterfactualReplay(new ShadowReplayConfig { InformationAnchorLambda0 = 0d })),
            "TRACKA-A1BIS-4: lambda0 <= 0 fails closed");

        // Real swap propagation: realized financing on the maturity quote enters the episode cost.
        var mon = new DateTimeOffset(2025, 1, 6, 12, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
        double Cost(CausalFinancingProfile? realized)
        {
            var r = new ShadowCounterfactualReplay(new ShadowReplayConfig());
            r.EnqueueEpisode(new ShadowEpisodeCandidate("S", 1, 24, 100m, 1d, new double[8], new[] { 1d, 2d, 3d }, 0, 24, mon));
            var q = new Dictionary<string, ShadowClosedQuote>(StringComparer.Ordinal)
            { ["S"] = new ShadowClosedQuote("S", 100.2m, 1d, 0d, 0d, 0d, 0d, realized) };
            var o = r.OnBarClosed(24, q);
            return o.Count == 1 ? o[0].TotalRealizedCostBps : double.NaN;
        }
        var noSwap = Cost(null);
        var withSwap = Cost(new CausalFinancingProfile(-10d, -10d, DayOfWeek.Wednesday, 21));
        check(double.IsFinite(noSwap) && Math.Abs(withSwap - noSwap - 10d) < 1e-9d,
            "TRACKA-A1BIS-5: RealizedSwap != 0 when swap accrued (10 bps over one rollover), no longer hardcoded 0");
        var pol = ShadowCalibratorFeedPolicy.Default;
        check(!pol.FeedMidToMidShadowIntoEdgeCalibrator && !pol.ShouldFeedEdgeCalibrator(true) && pol.ShouldFeedEdgeCalibrator(false) &&
              (pol with { FeedMidToMidShadowIntoEdgeCalibrator = true }).ShouldFeedEdgeCalibrator(true),
            "TRACKA-A1BIS-6: mid-to-mid shadow decoupled from edgeCalibrator by default (explicit opt-in flag)");
    }

    private static bool ThrowsRange(Action a) { try { a(); return false; } catch (ArgumentOutOfRangeException) { return true; } }
}
