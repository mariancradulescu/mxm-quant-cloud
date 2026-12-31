using Mxm.Core.CleanSlate;

// Wave 2 clean-slate MH-TSR + continuous DD allocator checks.
// Deterministic synthetic data only (fixed seeds); NO economic qualification.
internal static class CleanSlateMhTsrChecks
{
    private const long Hour = 3_600_000L;
    private const long Base = 1_735_689_600_000L; // 2025-01-01T00:00:00Z

    private sealed class Rng
    {
        private ulong _s;
        internal Rng(ulong seed) => _s = seed;
        internal ulong Next()
        {
            unchecked
            {
                var z = _s += 0x9E3779B97F4A7C15UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                return z ^ (z >> 31);
            }
        }
        internal double Uniform() => ((Next() >> 11) + 0.5d) / 9007199254740992d;
        internal double Normal() => Math.Sqrt(-2d * Math.Log(Uniform())) * Math.Cos(2d * Math.PI * Uniform());
    }

    private static double[] Path(ulong seed, int n, double start, double sigma, double driftPerSigma)
    {
        var rng = new Rng(seed);
        var closes = new double[n];
        var p = start;
        for (var i = 0; i < n; i++)
        {
            p *= 1d + sigma * (driftPerSigma + rng.Normal());
            closes[i] = p;
        }
        return closes;
    }

    private static List<(string Symbol, string AssetClass, MhTsrBar Bar, double CostBps)> Universe(
        IReadOnlyList<(string Symbol, string AssetClass, double[] Closes, double Cost)> series)
    {
        var rows = new List<(string, string, MhTsrBar, double)>();
        var n = series.Max(s => s.Closes.Length);
        for (var i = 0; i < n; i++)
            foreach (var s in series)
                if (i < s.Closes.Length) rows.Add((s.Symbol, s.AssetClass, new MhTsrBar(Base + i * Hour, (decimal)s.Closes[i]), s.Cost));
        return rows;
    }

    private static NativeContinuousRiskAllocator Fresh() => new(ReconstructedPeakState.FreshAccount(0, 0, "test-fresh-zero-deals"));

    private static bool Same(double a, double b) => BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);

    private static bool SameSignal(MhTsrSignal a, MhTsrSignal b) =>
        a.Symbol == b.Symbol && a.Horizon == b.Horizon && a.DecisionTimeUnixMs == b.DecisionTimeUnixMs && a.Direction == b.Direction &&
        Same(a.PredictedStandardized, b.PredictedStandardized) && Same(a.MuHatBps, b.MuHatBps) && Same(a.SigmaHat, b.SigmaHat) &&
        Same(a.VarianceHat, b.VarianceHat) && Same(a.ScoreLowerBound, b.ScoreLowerBound) && Same(a.StopDistanceFraction, b.StopDistanceFraction) &&
        Same(a.PoolWeight, b.PoolWeight) && a.Features.Count == b.Features.Count && a.Features.Zip(b.Features).All(p => Same(p.First, p.Second));

    internal static void Run(Action<bool, string> check)
    {
        Causality(check);
        Learning(check);
        Allocator(check);
        DrawdownInvariance(check);
        RestartPeak(check);
        GlobalClockAndOrder(check);
        MutationTargets(check);
        ConfigValidation(check);
        Round3AuditFixes(check);
        Round4AuditFixes(check);
        Round5AuditFixes(check);
        Round6AuditFixes(check);
        Round7AuditFixes(check);
        RetrospectiveAuditMai19Fixes(check);
    }

    private static void Causality(Action<bool, string> check)
    {
        var crude = Path(11, 700, 72d, 0.004d, 0.03d);
        var brent = Path(12, 700, 76d, 0.004d, 0.03d);
        var eth = Path(13, 700, 2300d, 0.01d, -0.02d);
        var rows = Universe(new[] { ("SpotCrude", "ENERGY", crude, 4.1d), ("SpotBrent", "ENERGY", brent, 4.0d), ("ETHUSD", "CRYPTO", eth, 7d) });
        var full = MhTsrEngine.Replay(null, rows);
        const int t = 450;
        var cutoff = Base + t * Hour;
        var rng = new Rng(99);
        var mutated = rows.Select(r => r.Bar.OpenTimeUnixMs > cutoff
            ? r with { Bar = r.Bar with { Close = r.Bar.Close * (decimal)(1d + 0.05d * rng.Normal()) } }
            : r).ToList();
        var changed = MhTsrEngine.Replay(null, mutated);
        var prefix = MhTsrEngine.Replay(null, rows.Where(r => r.Bar.OpenTimeUnixMs <= cutoff));
        var beforeFull = full.Where(s => s.DecisionTimeUnixMs <= cutoff).ToArray();
        var beforeChanged = changed.Where(s => s.DecisionTimeUnixMs <= cutoff).ToArray();
        check(beforeFull.Length > 0 && beforeFull.Length == beforeChanged.Length && beforeFull.Length == prefix.Count &&
              beforeFull.Zip(beforeChanged).All(p => SameSignal(p.First, p.Second)) &&
              beforeFull.Zip(prefix).All(p => SameSignal(p.First, p.Second)),
            "MH-TSR causality: mutating bars after t leaves every prediction up to t bit-for-bit identical (0.0 change)");
        var afterFull = full.Where(s => s.DecisionTimeUnixMs > cutoff).ToArray();
        var afterChanged = changed.Where(s => s.DecisionTimeUnixMs > cutoff).ToArray();
        check(afterFull.Length == afterChanged.Length && afterFull.Zip(afterChanged).Any(p => !SameSignal(p.First, p.Second)),
            "MH-TSR causality control: mutation after t does change later predictions (test is not vacuous)");
        check(MhTsrEngine.Replay(null, rows).Zip(full).All(p => SameSignal(p.First, p.Second)),
            "MH-TSR replay is deterministic and reconstructible from closed bars only");

        var engine = new MhTsrEngine();
        var emitted = new Dictionary<int, int> { [4] = 0, [12] = 0, [24] = 0 };
        var maturityOk = true;
        for (var i = 0; i < 400; i++)
        {
            foreach (var s in engine.OnBarClosed("SpotCrude", "ENERGY", new MhTsrBar(Base + i * Hour, (decimal)crude[i]), 4d)) emitted[s.Horizon]++;
            foreach (var h in emitted.Keys)
                maturityOk &= engine.MaturedTargets("SpotCrude", h) + engine.PendingTargets("SpotCrude", h) == emitted[h] &&
                              engine.PendingTargets("SpotCrude", h) == Math.Min(h, emitted[h]);
        }
        check(maturityOk && emitted[24] > 200 && engine.MaturedTargets("SpotCrude", 24) == emitted[24] - 24,
            "MH-TSR maturity queue: a target enters RLS only after bar t+H closed (exactly H targets pending)");
        var first = MhTsrEngine.Replay(null, rows.Where(r => r.Symbol == "SpotCrude")).First();
        check(first.DecisionTimeUnixMs == Base + 120 * Hour && first.Features.Count == 6 && first.Features.All(f => f >= -3d && f <= 3d) &&
              Same(first.StopDistanceFraction, 3d * first.SigmaHorizon) && Same(first.SigmaHorizon, first.SigmaHat * Math.Sqrt(first.Horizon)),
            "MH-TSR warmup at 120-bar lag, six clipped features, protective stop = 3 sigma_hat sqrt(H), no mean take-profit");
        var bad = false;
        try { new MhTsrEngine().OnBarClosed("X", "FX", new MhTsrBar(Base, 1m), 1d); }
        catch (ArgumentException) { bad = true; }
        var outOfOrder = false;
        try { var e = new MhTsrEngine(); e.OnBarClosed("X", "FX", new MhTsrBar(Base, 1m), 1d); e.OnBarClosed("X", "FX", new MhTsrBar(Base, 1m), 1d); }
        catch (ArgumentException) { outOfOrder = true; }
        check(!bad && outOfOrder, "MH-TSR rejects non-increasing closed-bar timestamps (no silent re-ordering)");
    }

    private static void Learning(Action<bool, string> check)
    {
        foreach (var h in new[] { 4, 12, 24 })
        {
            var drift = MhTsrEngine.Replay(null, Universe(new[] { ("DRIFT", "SYN", Path(2026, 4000, 100d, 0.002d, 0.30d), 1d) }))
                .Where(s => s.Horizon == h && s.DecisionTimeUnixMs >= Base + 3000 * Hour).ToArray();
            var positive = drift.Count(s => s.Direction > 0 && s.ScoreLowerBound > 0d) / (double)drift.Length;
            var placebo = MhTsrEngine.Replay(null, Universe(new[] { ("RW", "SYN", Path(1217, 4000, 100d, 0.002d, 0d), 1d) }))
                .Where(s => s.Horizon == h && s.DecisionTimeUnixMs >= Base + 1000 * Hour).ToArray();
            var falsePositive = placebo.Count(s => s.ScoreLowerBound > 0d) / (double)placebo.Length;
            var down = MhTsrEngine.Replay(null, Universe(new[] { ("DOWN", "SYN", Path(2027, 4000, 100d, 0.002d, -0.30d), 1d) }))
                .Where(s => s.Horizon == h && s.DecisionTimeUnixMs >= Base + 3000 * Hour).ToArray();
            var negative = down.Count(s => s.Direction < 0 && s.ScoreLowerBound > 0d) / (double)down.Length;
            check(positive >= 0.90d && negative >= 0.90d, $"MH-TSR learns drift (+0.30 sigma/bar synthetic): S_LB > 0 with the correct side (long; mirrored short) in >= 90% of decisions after warmup (H={h})");
            check(falsePositive <= 0.05d, $"MH-TSR random-walk placebo: S_LB > 0 in <= 5% of decisions (H={h})");
        }
    }

    private static CleanSlateCandidate Crude(decimal edgeFraction = 0.05m, double score = 0.05d, string factor = "ENERGY") =>
        // SpotCrude [S]: 72 USD, 1 unit min, EUR/USD conversion 0.92, sigma_H 178 bps.
        new("SpotCrude", factor, "A", 1, 72m, 3m * 72m * 0.0178m, 0.03m, 0.92m, 0.01m, false, 0.01m, 0.01m,
            edgeFraction * 72m * 0.0178m * 0.92m + 0.02m, 0.02m, 72m * 0.0178m * 0.92m, 7.2m, 1m, 1m, 1000m, score, 72m);

    private static CleanSlateCandidate Eth(decimal edgeFraction = 0.04m) =>
        // ETHUSD [S]: 2300 USD, 0.01 ETH min/step, sigma_H 441 bps.
        new("ETHUSD", "CRYPTO", "A", 1, 2300m, 3m * 2300m * 0.0441m, 1.0m, 0.92m, 0.02m, false, 0.5m, 0.5m,
            edgeFraction * 2300m * 0.0441m * 0.92m + 1.0m, 1.0m, 2300m * 0.0441m * 0.92m, 1150m, 0.01m, 0.01m, 100m, 0.05d, 2300m);

    private static CleanSlateCandidate EurUsd(decimal edgeFraction = 0.02m) =>
        // EURUSD [S]: 1.08, 1000 units min/step, P&L per unit per 1.0 price in EUR = 1/1.08, sigma_H 27 bps.
        new("EURUSD", "USD", "A", 1, 1.08m, 3m * 1.08m * 0.0027m, 0.00003m, 0.925926m, 0.002m, false, 0.00003m, 0.00003m,
            edgeFraction * 1.08m * 0.0027m * 0.925926m + 0.0001m, 0.0001m, 1.08m * 0.0027m * 0.925926m, 0.0333m, 1000m, 1000m, 100000m, 0.05d, 1.08m);

    private static void Allocator(Action<bool, string> check)
    {
        var empty = Array.Empty<CleanSlateExposure>();
        var a = Fresh();
        check(a.FloorEur == 216m && a.PeakEquityEur == 300m, "allocator floor = 0.70*300 + 0.02*300 = 216 EUR (strictly inside 30% DD)");
        a.ObserveEquity(400m); a.ObserveEquity(350m);
        var nonPositive = false;
        try { ReconstructedPeakState.Known(0m, "test"); } catch (ArgumentException) { nonPositive = true; }
        // MAI-11 R6-B1: canonical OWNER_SPEC 300 EUR profile - a reconstructed peak below 300 EUR, or an anchored
        // history whose first mark (initial deposit) is not exactly 300 EUR, is Unknown (fail-closed).
        var k250 = ReconstructedPeakState.Known(250m, "test");
        var h280 = ReconstructedPeakState.FromEquityHistory(new[] { 280m, 290m }, true, true, "test");
        var k300 = ReconstructedPeakState.Known(300m, "test");
        var h300 = ReconstructedPeakState.FromEquityHistory(new[] { 300m, 350m, 290m }, true, true, "test");
        check(a.PeakEquityEur == 400m && a.FloorEur == 288m && nonPositive &&
              !k250.IsKnown && !h280.IsKnown && k300.IsKnown && k300.PeakEquityEur == 300m && h300.IsKnown && h300.PeakEquityEur == 350m,
            "peak is monotone and never reset (non-positive reconstruction refused; MAI-11 R6-B1: Known(250) and FromEquityHistory([280,290]) are Unknown, Known(300) / [300,350,290] Known)");

        var fx = Fresh().Evaluate(300m, 0m, empty, EurUsd());
        check(!fx.Admitted && fx.VolumeUnits == 0m && fx.Reason == "REJECT_GRANULARITY_FRONTIER" && fx.FrontierVolume > 0m && fx.FrontierVolume < 1000m,
            "Granularity Law: small-edge EURUSD at 1,000-unit minimum is REJECTED, frontier volume never rounded up");
        var fxStrong = Fresh().Evaluate(300m, 0m, empty, EurUsd(0.30m));
        check(fxStrong.Admitted && fxStrong.VolumeUnits >= 1000m && fxStrong.VolumeUnits % 1000m == 0m && fxStrong.VolumeUnits <= fxStrong.FrontierVolume,
            "Granularity Law is not an FX ban: an exceptional FX edge is admitted on whole 1,000-unit steps below its frontier");
        var eth = Fresh().Evaluate(300m, 0m, empty, Eth());
        check(eth.Admitted && eth.VolumeUnits >= 0.01m && eth.VolumeUnits % 0.01m == 0m && eth.VolumeUnits <= eth.FrontierVolume,
            "Granularity Law: small-notional ETHUSD passes cleanly on the 0.01 step without exceeding the frontier");
        var crude = Fresh().Evaluate(300m, 0m, empty, Crude());
        check(crude.Admitted && crude.VolumeUnits >= 1m && crude.VolumeUnits <= crude.FrontierVolume && crude.VolumeUnits <= crude.WclVolume,
            "Granularity Law: small-notional SpotCrude passes cleanly at >= 1 unit within frontier and WCL");
        var tiny = Fresh().Evaluate(300m, 0m, empty, Crude(0.02m));
        check(!tiny.Admitted && tiny.Reason == "REJECT_GRANULARITY_FRONTIER" && tiny.FrontierVolume > 0.5m && tiny.FrontierVolume < 1m,
            "Granularity Law: frontier 0.5-1.0 x min volume is rejected, not rounded up to 1 unit");
        var wideStop = Crude(0.30m) with { StopDistancePrice = 30m, SigmaCyclePerUnitEur = 0.2m }; // MAI-11 M-R6-1: stop/ref <= 0.50 and slip 0.03 >= 0.001*30 (was 70)
        var wide = Fresh().Evaluate(220m, 0m, empty, wideStop);
        check(!wide.Admitted && wide.Reason == "REJECT_GRANULARITY_WCL", "Granularity Law: WCL volume below minimum is rejected, never rounded up");
        check(!Fresh().Evaluate(216m, 0m, empty, Crude()).Admitted &&
              Fresh().Evaluate(216m, 0m, empty, Crude()).Reason == "REJECT_EQUITY_AT_OR_BELOW_FLOOR",
            "no admission at or below the continuous floor");
        check(Fresh().Evaluate(300m, 0m, empty, Crude(score: 0d)).Reason == "REJECT_SCORE_LOWER_BOUND" &&
              Fresh().Evaluate(300m, 0m, empty, Crude(-0.01m)).Reason == "REJECT_NO_NET_EDGE",
            "no admission without positive S_LB and positive net edge");

        // Val 1C (R3 v3 §6B): the fixed factor cap 0.40*(E-F) is RETIRED. An existing ENERGY exposure near the old cap no longer
        // blocks a same-factor candidate: the same candidate is sized identically on the same or on another factor, under the single
        // common-scenario constraint E - sum WCL (co-monotone, no diversification credit) - WCL_new >= F + R.
        var energy = new CleanSlateExposure("H1", "SpotBrent", "ENERGY", "A", CleanSlateExposureKind.Held, 8m, 76m, 71.6m, 0.03m, 0.92m, 0m,
            false, 0.08m, 0m, 60m, 76m);
        var wclEnergy = NativeContinuousRiskAllocator.WorstCaseLoss(energy);
        var factorBook = new[] { energy };
        var fac = Fresh().Evaluate(300m, 60m, factorBook, Crude(0.30m));
        var otherFactor = Fresh().Evaluate(300m, 60m, factorBook, Crude(0.30m, factor: "CRUDE_ALT"));
        check(wclEnergy > 0.40m * 84m - 4.3m && wclEnergy <= 0.40m * 84m && fac.Admitted && otherFactor.Admitted &&
              fac.VolumeUnits == otherFactor.VolumeUnits && fac.ReentryReserveEur > 0m && !fac.ReentryException &&
              300m - fac.HeldPendingWorstCaseEur - fac.WorstCaseNewEur >= fac.FloorEur + fac.ReentryReserveEur,
            $"Val 1C factor cap retired: same-factor candidate admitted exactly like another factor (vol {fac.VolumeUnits} == {otherFactor.VolumeUnits}); E - sum WCL - WCL_new >= F + R (R={fac.ReentryReserveEur})");
        var margin = Fresh().Evaluate(300m, 145m, empty, Crude(0.30m));
        var pendingMargin = Fresh().Evaluate(300m, 100m,
            new[] { NativeContinuousRiskAllocator.ToPendingExposure(Crude(), 1m, "P0") with { MarginEur = 45m, StopPrice = 71.99m } }, Crude(0.30m));
        check(!margin.Admitted && margin.Reason == "REJECT_MARGIN_CAP" && !pendingMargin.Admitted && pendingMargin.Reason == "REJECT_MARGIN_CAP",
            "margin cap: used + pending + new margin <= 0.50*E (pending orders count)");
        var ok = Fresh().Evaluate(300m, 0m, empty, Crude(0.30m));
        check(ok.Admitted && ok.VolumeUnits * 7.2m <= 150m && ok.WorstCaseNewEur + ok.HeldPendingWorstCaseEur <= 300m - ok.FloorEur,
            "admission inequality E - sum WCL - WCL_new >= F holds on admitted volume (no diversification credit)");

        // Circuit breaker (causal 8-week window).
        var now = Base + 100L * 24 * Hour;
        var bad = Enumerable.Range(0, 40).Select(i => (now - i * 30L * Hour, -0.12d + 0.01d * (i % 3))).ToList();
        var breaker = CleanSlateFamilyCircuitBreaker.Evaluate(now, bad);
        var stale = CleanSlateFamilyCircuitBreaker.Evaluate(now, bad.Select(c => (c.Item1 - CleanSlateFamilyCircuitBreaker.WindowMs, c.Item2)));
        var future = CleanSlateFamilyCircuitBreaker.Evaluate(now - 41L * 30 * Hour, bad);
        var good = CleanSlateFamilyCircuitBreaker.Evaluate(now, bad.Select(c => (c.Item1, c.Item2 + 0.2d)));
        check(breaker.Tripped && breaker.HacLowerBound < -0.02d && !stale.Tripped && stale.Cycles == 0 && !future.Tripped && future.Cycles == 0 && !good.Tripped,
            "breaker: HAC LB < -0.02 over trailing 8 weeks trips; stale and not-yet-closed cycles are ignored (causal)");
        var weak = Fresh().Evaluate(300m, 0m, empty, Crude(0.30m, 0.01d), breaker);
        var strong = Fresh().Evaluate(300m, 0m, empty, Crude(0.30m, 0.05d), breaker);
        var noFrontier = Fresh().Evaluate(300m, 0m, empty, Crude(0.004m, 0.05d), breaker);
        check(!weak.Admitted && weak.Reason == "REJECT_BREAKER_SCORE" && strong.Admitted && strong.VolumeUnits == 1m && strong.FrontierVolume > 1m &&
              !noFrontier.Admitted && noFrontier.Reason == "REJECT_GRANULARITY_FRONTIER",
            "tripped breaker requires S_LB >= 0.02 and clamps to u_min without bypassing the Granularity Law");
        var first = Fresh().Evaluate(300m, 0m, empty, Crude(0.30m));
        check(first == Fresh().Evaluate(300m, 0m, empty, Crude(0.30m)), "allocator decisions are deterministic");
    }

    private sealed class Position
    {
        internal required string Id;
        internal required int Direction;
        internal required decimal Units;
        internal required decimal Entry;
        internal required decimal Mark;
        internal required decimal Stop;
        internal required bool Pending;
        internal required decimal WorstFill;
    }

    private static void DrawdownInvariance(Action<bool, string> check)
    {
        bool invariant = true; var minRatio = 1m; int admitted = 0, stops = 0, gaps = 0, guard = 0; var fillsOk = true; var newPeaks = 0;
        for (var seed = 0UL; seed < 16UL; seed++)
        {
            var r = Simulate(20261217UL + seed, seed % 2UL == 0UL ? 0m : 0.002m);
            invariant &= r.Invariant; if (r.MinRatio < minRatio) minRatio = r.MinRatio;
            admitted += r.Admitted; stops += r.Stops; gaps += r.Gaps; guard += r.Guard; fillsOk &= r.FillsOk; if (r.Peak > 300m) newPeaks++;
        }
        check(invariant && minRatio > 0.70m && admitted > 500 && stops > 50 && gaps > 50 && guard > 0 && fillsOk && newPeaks > 0,
            "continuous DD hard floor: Held + Pending + adverse slippage + gap shocks never breach 0.72*Peak (DD strictly < 30%) over 16 seeds");
    }

    private static (bool Invariant, decimal MinRatio, int Admitted, int Stops, int Gaps, int Guard, bool FillsOk, decimal Peak) Simulate(ulong seed, decimal favourableDrift)
    {
        const decimal cv = 0.92m, slip = 0.03m, gapFraction = 0.01m, closePerUnit = 0.01m, entryPerUnit = 0.01m, marginPerUnit = 7.2m;
        var rng = new Rng(seed);
        var allocator = Fresh();
        var cash = 300m;
        var book = new List<Position>();
        var minRatio = 1m;
        var invariant = true;
        int admitted = 0, stops = 0, gaps = 0, guardCloses = 0, pendingFills = 0, id = 0;
        decimal Equity() => cash + book.Where(p => !p.Pending).Sum(p => p.Direction * p.Units * (p.Mark - p.Entry) * cv - p.Units * closePerUnit);
        CleanSlateExposure Exposure(Position p) => new(p.Id, "SYN" + p.Id, "ENERGY", "A",
            p.Pending ? CleanSlateExposureKind.Pending : CleanSlateExposureKind.Held, p.Units, p.Pending ? p.WorstFill : p.Mark, p.Stop,
            slip, cv, gapFraction, true, p.Units * closePerUnit, p.Units * entryPerUnit, p.Units * marginPerUnit, p.Pending ? p.WorstFill : p.Mark);
        for (var step = 0; step < 1500; step++)
        {
            var floorBefore = allocator.FloorEur;
            // 1) pending orders fill at their worst admissible price.
            foreach (var p in book.Where(p => p.Pending).ToList())
            {
                p.Pending = false; p.Entry = p.WorstFill; p.Mark = p.WorstFill; cash -= p.Units * entryPerUnit; pendingFills++;
            }
            // 2) market moves; server-side stops with adverse slippage and occasional gaps within the q99 reserve.
            foreach (var p in book.ToList())
            {
                var previous = p.Mark;
                var move = previous * (0.009m * (decimal)rng.Normal() + p.Direction * favourableDrift);
                var gap = rng.Uniform() < 0.02d;
                if (gap) { move = -p.Direction * previous * (0.03m + 0.03m * (decimal)rng.Uniform()); gaps++; }
                var next = previous + move;
                var crossed = p.Direction > 0 ? next <= p.Stop : next >= p.Stop;
                if (crossed)
                {
                    var gapLoss = gap ? previous * gapFraction * (decimal)rng.Uniform() : 0m;
                    var exit = p.Stop - p.Direction * (slip + gapLoss);
                    cash += p.Direction * p.Units * (exit - p.Entry) * cv - p.Units * closePerUnit;
                    book.Remove(p); stops++;
                }
                else p.Mark = next;
            }
            // time exit at H: close random old positions at market (equity unchanged by construction).
            foreach (var p in book.Where(_ => rng.Uniform() < 0.05d).ToList())
            {
                cash += p.Direction * p.Units * (p.Mark - p.Entry) * cv - p.Units * closePerUnit; book.Remove(p);
            }
            var equity = Equity();
            invariant &= equity >= floorBefore;
            allocator.ObserveEquity(equity);
            var ratio = equity / allocator.PeakEquityEur;
            if (ratio < minRatio) minRatio = ratio;
            // 3) continuous floor guard (pending cancelled first).
            foreach (var removeId in allocator.FloorGuard(equity, book.Select(Exposure).ToList()))
            {
                var p = book.Single(x => x.Id == removeId);
                if (!p.Pending) cash += p.Direction * p.Units * (p.Mark - p.Entry) * cv - p.Units * closePerUnit;
                book.Remove(p); guardCloses++;
            }
            invariant &= Equity() - book.Select(Exposure).Sum(NativeContinuousRiskAllocator.WorstCaseLoss) >= allocator.FloorEur;
            // 4) admissions (Held + Pending book, no diversification credit).
            for (var k = 0; k < 2; k++)
            {
                var price = 60m + 30m * (decimal)rng.Uniform();
                var dir = rng.Uniform() < 0.5d ? 1 : -1;
                var sigmaUnit = price * 0.0178m * cv;
                var edge = (0.02m + 0.6m * (decimal)rng.Uniform()) * sigmaUnit;
                var worst = price + dir * price * 0.0005m;
                var candidate = new CleanSlateCandidate("SYN", "ENERGY", "A", dir, worst, 3m * price * 0.0178m, slip, cv, gapFraction, true,
                    entryPerUnit, closePerUnit, edge + 0.02m, 0.02m, sigmaUnit, marginPerUnit, 1m, 1m, 1000m, 0.05d, worst);
                var held = book.Where(p => !p.Pending).Sum(p => p.Units * marginPerUnit);
                var decision = allocator.Evaluate(Equity(), held, book.Select(Exposure).ToList(), candidate);
                if (!decision.Admitted) continue;
                admitted++;
                var name = "P" + (++id);
                var stop = dir > 0 ? worst - candidate.StopDistancePrice : worst + candidate.StopDistancePrice;
                book.Add(new Position { Id = name, Direction = dir, Units = decision.VolumeUnits, Entry = worst, Mark = worst, Stop = stop, Pending = true, WorstFill = worst });
                invariant &= Equity() - book.Select(Exposure).Sum(NativeContinuousRiskAllocator.WorstCaseLoss) >= allocator.FloorEur;
            }
        }
        return (invariant, minRatio, admitted, stops, gaps, guardCloses, pendingFills == admitted - book.Count(p => p.Pending), allocator.PeakEquityEur);
    }

    // ---- MAI-6 round 2 -------------------------------------------------------------

    /// <summary>B1: no silent peak reset on restart (MAI-6 witnesses W8 / W10).</summary>
    private static void RestartPeak(Action<bool, string> check)
    {
        var empty = Array.Empty<CleanSlateExposure>();
        var live = Fresh();
        live.ObserveEquity(350m); live.ObserveEquity(400m); live.ObserveEquity(330m);
        var normal = live.Evaluate(290m, 0m, empty, Crude(0.30m));
        var restarted = new NativeContinuousRiskAllocator(
            ReconstructedPeakState.FromEquityHistory(new[] { 300m, 350m, 400m, 330m, 290m }, true, true, "broker-history:synthetic"));
        var afterRestart = restarted.Evaluate(290m, 0m, empty, Crude(0.30m));
        check(!normal.Admitted && normal.FloorEur == 288m && normal.PeakEquityEur == 400m &&
              !afterRestart.Admitted && afterRestart.FloorEur == 288m && afterRestart.PeakEquityEur == 400m && afterRestart == normal &&
              restarted.PeakKnown && restarted.PeakProvenance == "broker-history:synthetic",
            "B1 restart witness (peak 400, equity 290): live and reconstructed-after-restart allocators both refuse with floor 288 (identical decision)");
        var live350 = live.Evaluate(350m, 0m, empty, Crude(0.30m));
        var restart350 = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(400m, "broker-history:synthetic"))
            .Evaluate(350m, 0m, empty, Crude(0.30m));
        check(live350.Admitted && restart350 == live350 && restart350.FloorEur == 288m,
            "B1 restart at equity 350: floor stays 288 (not 252) and the admitted volume equals the never-restarted allocator");

        var unknown = new NativeContinuousRiskAllocator(ReconstructedPeakState.Unknown("PEAK_PROVENANCE_MISSING"));
        var decisions = new[] { 290m, 300m, 350m, 1000m }.Select(eq => unknown.Evaluate(eq, 0m, empty, Crude(0.30m))).ToArray();
        check(!unknown.PeakKnown && decisions.All(d => !d.Admitted && d.VolumeUnits == 0m && d.Reason == NativeContinuousRiskAllocator.RejectPeakUnboundedFailClosed),
            "B1 fail-closed: an allocator without a reconstructed peak rejects every admission (REJECT_PEAK_UNBOUNDED_FAIL_CLOSED)");
        var held = new CleanSlateExposure("A-HELD", "SpotBrent", "ENERGY", "A", CleanSlateExposureKind.Held, 1m, 76m, 75m, 0.03m, 0.92m, 0.01m,
            false, 0.01m, 0m, 7.6m, 76m);
        var pend = held with { Id = "Z-PEND", Kind = CleanSlateExposureKind.Pending };
        var flatten = unknown.FloorGuard(1000m, new[] { held, pend });
        check(flatten.SequenceEqual(new[] { "Z-PEND", "A-HELD" }) &&
              !ReconstructedPeakState.FromEquityHistory(Array.Empty<decimal>(), true, true, "empty").IsKnown,
            "B1 fail-closed: unknown peak -> FloorGuard returns the whole book (Pending first); empty broker history never yields a known peak");
    }

    /// <summary>B3: global clock across symbols + canonical two-phase processing per timestamp (MAI-6 W3 / W4).</summary>
    private static void GlobalClockAndOrder(Action<bool, string> check)
    {
        var a = Path(31, 3000, 72d, 0.004d, 0.02d);
        var bPath = Path(32, 3000, 76d, 0.004d, 0.02d);
        var engine = new MhTsrEngine();
        for (var i = 0; i < 3000; i++) engine.OnBarClosed("A", "ENERGY", new MhTsrBar(Base + i * Hour, (decimal)a[i]), 4d);
        var rejected = false;
        try { engine.OnBarClosed("B", "ENERGY", new MhTsrBar(Base + 1000 * Hour, (decimal)bPath[1000]), 4d); }
        catch (ArgumentException ex) { rejected = ex.Message.Contains("GLOBAL_CLOCK", StringComparison.Ordinal); }
        var sameTime = false;
        try { engine.OnBarClosed("B", "ENERGY", new MhTsrBar(Base + 2999 * Hour, (decimal)bPath[2999]), 4d); }
        catch (ArgumentException) { sameTime = true; }
        var untouched = new[] { 4, 12, 24 }.All(h => engine.PendingTargets("B", h) == 0 && engine.MaturedTargets("B", h) == 0);
        var clockKept = engine.GlobalClockUnixMs == Base + 2999 * Hour;
        var badBatch = false;
        try
        {
            engine.OnTimestampClosed(Base + 3000 * Hour, new[]
            {
                new MhTsrSymbolBar("A", "ENERGY", new MhTsrBar(Base + 3000 * Hour, 70m), 4d),
                new MhTsrSymbolBar("B", "ENERGY", new MhTsrBar(Base + 2000 * Hour, 70m), 4d),
            });
        }
        catch (ArgumentException) { badBatch = true; }
        var atomic = badBatch && engine.GlobalClockUnixMs == Base + 2999 * Hour && engine.PendingTargets("A", 4) == 4;
        engine.OnBarClosed("A", "ENERGY", new MhTsrBar(Base + 3000 * Hour, 70m), 4d);
        check(rejected && sameTime && untouched && clockKept && atomic && engine.GlobalClockUnixMs == Base + 3000 * Hour,
            "B3 global clock: symbol B older than symbol A's last bar is rejected (B never ingested; batch validated atomically before any state change)");

        var c = Path(33, 1500, 2300d, 0.01d, -0.02d);
        var series = new[] { ("A", "ENERGY", a.Take(1500).ToArray(), 4.1d), ("B", "ENERGY", bPath.Take(1500).ToArray(), 4.0d), ("C", "CRYPTO", c, 7d) };
        var forward = Universe(series);
        var reverse = Universe(series.Reverse().ToArray());
        var sigF = MhTsrEngine.Replay(null, forward);
        var sigR = MhTsrEngine.Replay(null, reverse);
        var batchEngine = new MhTsrEngine();
        var rng = new Rng(4242);
        var sigS = new List<MhTsrSignal>();
        foreach (var g in forward.GroupBy(r => r.Bar.OpenTimeUnixMs))
        {
            var shuffled = g.Select(r => new MhTsrSymbolBar(r.Symbol, r.AssetClass, r.Bar, r.CostBps)).OrderBy(_ => rng.Next()).ToArray();
            sigS.AddRange(batchEngine.OnTimestampClosed(g.Key, shuffled));
        }
        var identical = sigF.Count > 3000 && sigF.Count == sigR.Count && sigF.Count == sigS.Count &&
                        sigF.Zip(sigR).All(p => SameSignal(p.First, p.Second)) && sigF.Zip(sigS).All(p => SameSignal(p.First, p.Second));
        var gates = sigF.Select(s => s.ScoreLowerBound > 0d).SequenceEqual(sigR.Select(s => s.ScoreLowerBound > 0d)) &&
                    sigF.Select(s => s.ScoreLowerBound > 0d).SequenceEqual(sigS.Select(s => s.ScoreLowerBound > 0d));
        // Control: the class pool is really shared (A alone differs from A inside the universe), so the test is not vacuous.
        var aAlone = MhTsrEngine.Replay(null, Universe(new[] { series[0] }));
        var aInUniverse = sigF.Where(s => s.Symbol == "A").ToArray();
        var pooled = aAlone.Count == aInUniverse.Length && aAlone.Zip(aInUniverse).Any(p => !SameSignal(p.First, p.Second)) &&
                     sigF.Any(s => s.PoolWeight < 1d);
        check(identical && gates && pooled,
            "B3 parity: (A,B,C) vs (C,B,A) vs shuffled order inside each timestamp give bit-for-bit identical scores and S_LB>0 gates (shared pool active)");
    }

    /// <summary>B2: targeted checks for the critical surviving mutants of MAI-6 (A06/A07/A08/A09/A10/A11/A17/A18/A19/A23/A24/A30/A32/E04/E09).</summary>
    private static void MutationTargets(Action<bool, string> check)
    {
        var empty = Array.Empty<CleanSlateExposure>();
        // (1) exact WCL: stop 5*2*0.9=9, slippage 0.5*2*0.9=0.9, gap 2*100*0.9*0.01=1.8, close 0.3, entry 0.7 (Pending only).
        var heldX = new CleanSlateExposure("X", "SYN", "F", "A", CleanSlateExposureKind.Held, 2m, 100m, 95m, 0.5m, 0.9m, 0.01m, true, 0.3m, 0.7m, 10m, 100m);
        var pendX = heldX with { Kind = CleanSlateExposureKind.Pending };
        var shortX = heldX with { StopPrice = 105m };
        var noCross = heldX with { CanCrossClose = false };
        var candX = new CleanSlateCandidate("SYN", "F", "A", 1, 100m, 5m, 0.5m, 0.9m, 0.01m, true, 0.7m, 0.3m, 10m, 1m, 2m, 1m, 1m, 1m, 100m, 0.05d, 100m);
        check(NativeContinuousRiskAllocator.WorstCaseLoss(heldX) == 12.0m && NativeContinuousRiskAllocator.WorstCaseLoss(pendX) == 12.7m &&
              NativeContinuousRiskAllocator.WorstCaseLoss(shortX) == 12.0m && NativeContinuousRiskAllocator.WorstCaseLoss(noCross) == 10.2m,
            "B2 exact WCL (Held/Pending): stop 9.0 + slippage 0.9 + gap 1.8 + close 0.3 (+ entry 0.7 if Pending), every term checked");
        check(NativeContinuousRiskAllocator.WorstCaseLossPerUnit(candX) == 6.85m &&
              NativeContinuousRiskAllocator.WorstCaseLossPerUnit(candX with { CanCrossClose = false }) == 5.95m &&
              NativeContinuousRiskAllocator.WorstCaseLossPerUnit(candX with { AdverseSlippagePrice = 1.5m }) == 7.75m,
            "B2 exact candidate WCL per unit: stop 4.5 + slippage 0.45 + gap 0.9 + close 0.3 + entry 0.7 = 6.85 (slippage and gap reserve are mandatory)");
        var zeroSlip = false;
        try { NativeContinuousRiskAllocator.WorstCaseLoss(heldX with { AdverseSlippagePrice = 0m }); } catch (ArgumentException) { zeroSlip = true; }
        // MAI-9 m1: Evaluate refuses (never throws) an invalid candidate.
        var dZeroSlipCand = Fresh().Evaluate(300m, 0m, empty, Crude(0.30m) with { AdverseSlippagePrice = 0m });
        var zeroSlipCand = !dZeroSlipCand.Admitted && dZeroSlipCand.VolumeUnits == 0m && dZeroSlipCand.Reason == NativeContinuousRiskAllocator.RejectInvalidCandidate;
        var dZeroGap = Fresh().Evaluate(300m, 0m, empty, Crude(0.30m) with { CanCrossClose = true, GapFractionQ99 = 0m });
        var zeroGap = !dZeroGap.Admitted && dZeroGap.VolumeUnits == 0m && dZeroGap.Reason == NativeContinuousRiskAllocator.RejectInvalidCandidate;
        check(zeroSlip && zeroSlipCand && zeroGap, "B2/N5: zero adverse slippage, or a zero gap reserve on a close-crossing instrument, is rejected");

        // (2) a Pending-only book consumes WCL room and can force a REJECT.
        // MAI-20 R1-B1: SpotCrude (ENERGY) now carries the 3% energy flash-gap floor even with CanCrossClose=false.
        var crudeEffGap = 0.030m;
        var perUnit = NativeContinuousRiskAllocator.WorstCaseLossPerUnit(Crude(0.30m)) + Crude(0.30m).ReferencePrice * Crude(0.30m).EurPerUnitPerPrice * crudeEffGap;
        var pendingSmall = NativeContinuousRiskAllocator.ToPendingExposure(Crude(), 5m, "P1") with { Factor = "OTHER", MarginEur = 0m };
        var wclSmall = NativeContinuousRiskAllocator.WorstCaseLoss(pendingSmall) + pendingSmall.VolumeUnits * pendingSmall.ReferencePrice * pendingSmall.EurPerUnitPerPrice * crudeEffGap;
        var d0 = Fresh().Evaluate(300m, 0m, empty, Crude(0.30m));
        var d1 = Fresh().Evaluate(300m, 0m, new[] { pendingSmall }, Crude(0.30m));
        var fill = Math.Floor(84m / perUnit);
        var pendingBig = NativeContinuousRiskAllocator.ToPendingExposure(Crude(), fill, "P2") with { Factor = "OTHER", MarginEur = 0m };
        var d2 = Fresh().Evaluate(300m, 0m, new[] { pendingBig }, Crude(0.30m));
        check(d0.Admitted && wclSmall > 0m && d1.HeldPendingWorstCaseEur == wclSmall && d1.WclVolume == (300m - wclSmall - 216m) / perUnit &&
              d1.WclVolume < d0.WclVolume && !d2.Admitted && d2.Reason == "REJECT_GRANULARITY_WCL",
            "B2 Held+Pending: Evaluate charges Pending-only WCL (WclVolume reduced exactly) and a large Pending book forces REJECT_GRANULARITY_WCL");
        // A30: exact frontier formula with FrontierShrink 0.8.
        var edge = Crude(0.30m).ExpectedGrossPerUnitEur - Crude(0.30m).ExpectedCostPerUnitEur;
        var sig = Crude(0.30m).SigmaCyclePerUnitEur;
        var reserveCrude = NativeContinuousRiskAllocator.ReentryReserveEur(ContinuousRiskConfig.Canonical, Crude(0.30m));
        check(reserveCrude > 0m && d0.FrontierVolume == 0.8m * edge / (NativeContinuousRiskAllocator.Ln20 / (2m * (84m - reserveCrude)) * sig * sig),
            "B2 frontier volume = 0.8 * edge / (k sigma^2) with k = ln(20)/(2(E-F-R)) (Val 1C: ruin barrier F + R, the re-entry option) (exact decimal)");

        // (3) the peak is raised by Evaluate alone and by FloorGuard alone.
        var ev = Fresh();
        var dEv = ev.Evaluate(350m, 0m, empty, Crude(0.30m));
        var fg = Fresh();
        fg.FloorGuard(400m, empty);
        check(ev.PeakEquityEur == 350m && dEv.PeakEquityEur == 350m && dEv.FloorEur == 252m && fg.PeakEquityEur == 400m && fg.FloorEur == 288m,
            "B2 peak update: Evaluate alone raises the peak (350 -> floor 252) and FloorGuard alone raises it (400 -> floor 288)");

        // (4) FloorGuard: Pending is cancelled strictly before Held of equal WCL; equality at the floor removes nothing more.
        var h = heldX with { Id = "A-HELD", EntryCostEur = 0m };
        var p = heldX with { Id = "Z-PEND", Kind = CleanSlateExposureKind.Pending, EntryCostEur = 0m };
        var equalWcl = NativeContinuousRiskAllocator.WorstCaseLoss(h) == NativeContinuousRiskAllocator.WorstCaseLoss(p);
        var g230 = Fresh().FloorGuard(230m, new[] { h, p });
        var g228 = Fresh().FloorGuard(228m, new[] { h, p });
        var g240 = Fresh().FloorGuard(240m, new[] { h, p });
        var g210 = Fresh().FloorGuard(210m, new[] { h, p });
        // MAI-20 R1-B1: the unknown-class ("SYN"/"F") 3% fail-closed gap floor raises both WCLs, so at equity 228/230 the
        // pending is cancelled first and the held follows; at 240 only the pending is cancelled (Pending strictly first).
        check(equalWcl && g230.SequenceEqual(new[] { "Z-PEND", "A-HELD" }) && g228.SequenceEqual(new[] { "Z-PEND", "A-HELD" }) && g240.SequenceEqual(new[] { "Z-PEND" }) &&
              g210.SequenceEqual(new[] { "Z-PEND", "A-HELD" }),
            "B2 FloorGuard: Pending cancelled strictly before an equal-WCL Held (despite ordinal id order); E - WCL == F is compliant");

        // (5) Replay order guard.
        var rows = Universe(new[] { ("A", "ENERGY", Path(41, 10, 72d, 0.004d, 0d), 4d), ("B", "ENERGY", Path(42, 10, 76d, 0.004d, 0d), 4d) });
        var swapped = rows.ToList();
        (swapped[6], swapped[2]) = (swapped[2], swapped[6]);
        var replayGuard = false;
        try { MhTsrEngine.Replay(null, swapped); }
        catch (ArgumentException ex) { replayGuard = ex.Message.StartsWith("Replay input must be in non-decreasing time order", StringComparison.Ordinal); }
        check(replayGuard, "B2 Replay rejects rows out of time order with its own guard (not only the engine clock)");

        // (6) S_LB is net of cost: raising cost by c lowers every score by exactly c / (sigma_H 1e4).
        var path = Path(43, 900, 72d, 0.004d, 0.05d);
        var s0 = MhTsrEngine.Replay(null, Universe(new[] { ("SpotCrude", "ENERGY", path, 0d) }));
        var s12 = MhTsrEngine.Replay(null, Universe(new[] { ("SpotCrude", "ENERGY", path, 12d) }));
        var costOk = s0.Count > 1000 && s0.Count == s12.Count && s0.Zip(s12).All(q =>
        {
            var expected = 12d / (q.First.SigmaHorizon * 10_000d);
            var delta = q.First.ScoreLowerBound - q.Second.ScoreLowerBound;
            return Same(q.First.PredictedStandardized, q.Second.PredictedStandardized) && Same(q.First.VarianceHat, q.Second.VarianceHat) &&
                   expected > 0d && Math.Abs(delta - expected) <= 1e-12 * Math.Max(1d, Math.Abs(q.First.ScoreLowerBound));
        });
        check(costOk, "B2 S_LB net of cost: +12 bps cost lowers every score by exactly 12/(sigma_H*1e4) and changes nothing else");

        // (7) breaker: exact HAC (Bartlett, lag 4) lower bound with z = 1.645; z and HAC terms both matter.
        var now = Base + 60L * 24 * Hour;
        var ir = new[] { 0.04d, 0.03d, 0.05d, -0.06d, -0.07d, -0.05d, 0.02d, 0.01d, -0.08d, -0.06d, 0.03d, -0.02d };
        var cycles = ir.Select((v, i) => (now - (ir.Length - i) * 24L * Hour, v)).ToList();
        var br = CleanSlateFamilyCircuitBreaker.Evaluate(now, cycles);
        var n = ir.Length; var mean = ir.Average();
        double Gam(int lag) { var s = 0d; for (var t = lag; t < n; t++) s += (ir[t] - mean) * (ir[t - lag] - mean); return s / n; }
        var lr = Gam(0); for (var l = 1; l <= 4; l++) lr += 2d * (1d - l / 5d) * Gam(l);
        var expectedLb = mean - 1.645d * Math.Sqrt(Math.Max(0d, lr) / n);
        var iidLb = mean - 1.645d * Math.Sqrt(Gam(0) / n);
        check(br.Tripped && br.Cycles == n && mean > CleanSlateFamilyCircuitBreaker.TripLevel && Math.Abs(br.HacLowerBound - expectedLb) <= 1e-12 &&
              Math.Abs(iidLb - expectedLb) > 1e-4,
            "B2 breaker: mean IR above -0.02 still trips through the z*HAC lower bound (exact Bartlett lag-4 value; HAC terms matter)");
    }

    /// <summary>N2: config bounds rejected at construction; no NaN / covariance blow-up at the smallest admissible rho.</summary>
    private static void ConfigValidation(Action<bool, string> check)
    {
        var bad = new MhTsrConfig[]
        {
            new() { Forgetting = 0.95d }, new() { Forgetting = 1e-300 }, new() { Forgetting = 1.0001d }, new() { Forgetting = double.NaN },
            new() { RidgeLambda = 0d }, new() { RidgeLambda = double.NaN }, new() { RidgeLambda = double.PositiveInfinity },
            new() { EwmaBars = 1 }, new() { PoolPrior = double.NaN }, new() { PoolPrior = -1d },
            new() { Horizons = new[] { 0 } }, new() { Horizons = new[] { -4, 12 } }, new() { Horizons = Array.Empty<int>() }, new() { Horizons = new[] { 4, 4 } },
            new() { LowerBoundZ = -5d }, new() { LowerBoundZ = 0d }, new() { FeatureClip = double.PositiveInfinity }, new() { FeatureClip = 0d },
            new() { VarianceRatioScale = 0d }, new() { StopSigmaMultiple = 0d }, new() { MatureEffectiveObservations = double.NaN },
        };
        var rejected = 0;
        foreach (var cfg in bad)
        {
            try { _ = new MhTsrEngine(cfg); } catch (ArgumentException) { rejected++; }
        }
        var accepted = true;
        try { _ = new MhTsrEngine(new MhTsrConfig { Forgetting = 0.99d }); _ = new MhTsrEngine(new MhTsrConfig { Forgetting = 1d }); }
        catch (ArgumentException) { accepted = false; }
        check(rejected == bad.Length && accepted, $"N2 config validation: all {bad.Length} invalid configs rejected at construction; rho in [0.99, 1.0] accepted");

        // MAI-6 W5 stream (AR(1) returns -> saturated variance ratio -> collinear features): previously NaN from bar 4285 at rho = 0.99.
        var rng = new Rng(42);
        const int bars = 8000;
        var closes = new double[bars];
        double price = 100d, r = 0d;
        for (var i = 0; i < bars; i++) { r = 0.9d * r + 0.0005d * rng.Normal(); price *= 1d + r; if (price < 1e-6 || price > 1e12) price = 100d; closes[i] = price; }
        var sigs = MhTsrEngine.Replay(new MhTsrConfig { Forgetting = 0.99d }, Universe(new[] { ("AR", "SYN", closes, 1d) }));
        var expected = 3 * (bars - 120);
        check(sigs.Count >= expected * 99 / 100 && sigs.All(s => double.IsFinite(s.ScoreLowerBound) && double.IsFinite(s.PredictedStandardized) &&
                                                         double.IsFinite(s.VarianceHat) && s.VarianceHat >= 0d && s.VarianceHat < 1e6),
            "N2 rho = 0.99 on the MAI-6 collinear W5 stream: every emitted score finite, v_hat >= 0 and bounded (covariance wind-up guard)");
    }

    // ---- MAI-7 round 3 -------------------------------------------------------------

    private static void Round3AuditFixes(Action<bool, string> check)
    {
        var empty = Array.Empty<CleanSlateExposure>();
        var failClosed = NativeContinuousRiskAllocator.RejectPeakUnboundedFailClosed;

        // B1: unanchored / unreconciled / unproven peak provenance is Unknown and rejects admission.
        var unanchored = ReconstructedPeakState.FromEquityHistory(new[] { 290m }, historyAnchoredAtAccountOpen: false, balanceReconciled: true, "test");
        var dUnanchored = new NativeContinuousRiskAllocator(unanchored).Evaluate(290m, 0m, empty, Crude(0.30m));
        check(!unanchored.IsKnown && !dUnanchored.Admitted && dUnanchored.VolumeUnits == 0m && dUnanchored.Reason == failClosed &&
              dUnanchored.FloorEur == decimal.MaxValue,
            "MAI-7 B1: unanchored FromEquityHistory([290]) is Unknown -> REJECT_PEAK_UNBOUNDED_FAIL_CLOSED (never peak 300 / floor 216 / vol 8)");

        var unreconciled = ReconstructedPeakState.FromEquityHistory(new[] { 350m, 320m, 290m }, historyAnchoredAtAccountOpen: true, balanceReconciled: false, "test");
        var dUnreconciled = new NativeContinuousRiskAllocator(unreconciled).Evaluate(290m, 0m, empty, Crude(0.30m));
        var bothFalse = ReconstructedPeakState.FromEquityHistory(new[] { 300m, 400m }, false, false, "test");
        var blankProv = ReconstructedPeakState.FromEquityHistory(new[] { 300m, 400m }, true, true, "   ");
        var nullProv = ReconstructedPeakState.FromEquityHistory(new[] { 300m, 400m }, true, true, null!);
        var nullMarks = ReconstructedPeakState.FromEquityHistory(null, true, true, "test");
        var anchored = ReconstructedPeakState.FromEquityHistory(new[] { 300m, 350m, 400m, 330m, 290m }, true, true, "broker:anchored+reconciled");
        check(!unreconciled.IsKnown && !dUnreconciled.Admitted && dUnreconciled.Reason == failClosed && !bothFalse.IsKnown &&
              !blankProv.IsKnown && !nullProv.IsKnown && !nullMarks.IsKnown &&
              anchored.IsKnown && anchored.PeakEquityEur == 400m &&
              !new NativeContinuousRiskAllocator(anchored).Evaluate(290m, 0m, empty, Crude(0.30m)).Admitted,
            "MAI-7 B1: unreconciled [350,320,290], both flags false, blank/null provenance and null marks are Unknown -> REJECTED; anchored+reconciled full history is Known(400) and refuses equity 290");

        var freshOne = ReconstructedPeakState.FreshAccount(verifiedClosedDealCount: 1, verifiedTransactionCount: 0, "test");
        var freshTx = ReconstructedPeakState.FreshAccount(0, 1, "test");
        var freshNeg = ReconstructedPeakState.FreshAccount(-1, 0, "test");
        var freshBlank = ReconstructedPeakState.FreshAccount(0, 0, " ");
        var freshOk = ReconstructedPeakState.FreshAccount(0, 0, "broker-verified-0-deals");
        var dFreshOne = new NativeContinuousRiskAllocator(freshOne).Evaluate(290m, 0m, empty, Crude(0.30m));
        var knownBlank = false; var knownNull = false;
        try { ReconstructedPeakState.Known(400m, " "); } catch (ArgumentException) { knownBlank = true; }
        try { ReconstructedPeakState.Known(400m, null!); } catch (ArgumentException) { knownNull = true; }
        check(!freshOne.IsKnown && !dFreshOne.Admitted && dFreshOne.Reason == failClosed && !freshTx.IsKnown && !freshNeg.IsKnown && !freshBlank.IsKnown &&
              freshOk.IsKnown && freshOk.PeakEquityEur == 300m && freshOk.Provenance == "broker-verified-0-deals" && knownBlank && knownNull,
            "MAI-7 B1: FreshAccount(1,0) / (0,1) / (-1,0) / blank provenance is Unknown -> REJECTED; FreshAccount(0,0,broker-verified-0-deals) is Known(300); Known requires provenance");

        // N7: FloorGuard never throws on a legacy open position with zero slippage / zero gap reserve.
        var legacyHeld = new CleanSlateExposure("H-LEGACY", "SpotBrent", "ENERGY", "A", CleanSlateExposureKind.Held, 1m, 76m, 70m, 0m, 0.92m, 0.01m,
            true, 0.01m, 0m, 7.6m, 76m);
        var legacyPend = legacyHeld with { Id = "P-LEGACY", Kind = CleanSlateExposureKind.Pending, AdverseSlippagePrice = 0.03m, GapFractionQ99 = 0m };
        var negSlip = legacyHeld with { Id = "H-NEG", AdverseSlippagePrice = -0.5m, CanCrossClose = false };
        var guard = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(400m, "broker:anchored+reconciled"));
        IReadOnlyList<string>? closeList = null; var threw = false;
        try { closeList = guard.FloorGuard(280m, new[] { legacyHeld, legacyPend }); } catch (Exception) { threw = true; }
        IReadOnlyList<string>? negList = null; var negThrew = false;
        try { negList = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(400m, "x")).FloorGuard(280m, new[] { negSlip, legacyPend }); }
        catch (Exception) { negThrew = true; }
        var strictStill = false;
        try { NativeContinuousRiskAllocator.WorstCaseLoss(legacyHeld); } catch (ArgumentException) { strictStill = true; }
        var dCandZero = Fresh().Evaluate(300m, 0m, empty, Crude(0.30m) with { AdverseSlippagePrice = 0m });
        var candZero = !dCandZero.Admitted && dCandZero.Reason == NativeContinuousRiskAllocator.RejectInvalidCandidate;
        var dBookZero = Fresh().Evaluate(300m, 0m, new[] { legacyHeld }, Crude(0.30m));
        var bookZero = !dBookZero.Admitted && dBookZero.VolumeUnits == 0m && dBookZero.Reason == NativeContinuousRiskAllocator.RejectReserveBelowMinimum;
        // MAI-8 R3-M1 supersedes the N7 clamp: a zero slippage / required gap reserve is mandatory-close even in a compliant book.
        var okList = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(400m, "x")).FloorGuard(400m, new[] { legacyHeld, legacyPend });
        check(!threw && closeList is not null && closeList.SequenceEqual(new[] { "P-LEGACY", "H-LEGACY" }) &&
              !negThrew && negList is not null && negList.SequenceEqual(new[] { "P-LEGACY", "H-NEG" }) &&
              okList.SequenceEqual(new[] { "P-LEGACY", "H-LEGACY" }) &&
              strictStill && candZero && bookZero,
            "MAI-7 N7 + MAI-8 R3-M1: FloorGuard never throws on legacy 0-slippage / 0-gap positions and returns them for mandatory close (Pending first) even at equity 400; admission keeps strict > 0 rejection");

        // G05: duplicate symbol inside one batch -> throw and completely unchanged state (atomic batch).
        var a = Path(51, 600, 72d, 0.004d, 0.02d);
        var b = Path(52, 600, 76d, 0.004d, 0.02d);
        var c = Path(53, 600, 2300d, 0.01d, -0.02d);
        var warm = Universe(new[] { ("A", "ENERGY", a.Take(400).ToArray(), 4.1d), ("B", "ENERGY", b.Take(400).ToArray(), 4.0d) });
        var tail = Universe(new[] { ("A", "ENERGY", a, 4.1d), ("B", "ENERGY", b, 4.0d), ("C", "ENERGY", c, 4.2d) })
            .Where(r => r.Bar.OpenTimeUnixMs >= Base + 400 * Hour).ToList();
        static void Drive(MhTsrEngine e, IEnumerable<(string Symbol, string AssetClass, MhTsrBar Bar, double CostBps)> rows, List<MhTsrSignal> sink)
        {
            foreach (var g in rows.GroupBy(r => r.Bar.OpenTimeUnixMs))
                sink.AddRange(e.OnTimestampClosed(g.Key, g.Select(r => new MhTsrSymbolBar(r.Symbol, r.AssetClass, r.Bar, r.CostBps)).ToArray()));
        }
        var clean = new MhTsrEngine();
        var attacked = new MhTsrEngine();
        Drive(clean, warm, new List<MhTsrSignal>());
        Drive(attacked, warm, new List<MhTsrSignal>());
        var tNext = Base + 400 * Hour;
        var dupThrew = false;
        try
        {
            attacked.OnTimestampClosed(tNext, new[]
            {
                new MhTsrSymbolBar("A", "ENERGY", new MhTsrBar(tNext, (decimal)a[400]), 4.1d),
                new MhTsrSymbolBar("B", "ENERGY", new MhTsrBar(tNext, 999m), 4.0d),
                new MhTsrSymbolBar("B", "ENERGY", new MhTsrBar(tNext, (decimal)b[400]), 4.0d),
            });
        }
        catch (ArgumentException) { dupThrew = true; }
        var dupNewThrew = false;
        try
        {
            attacked.OnTimestampClosed(tNext, new[]
            {
                new MhTsrSymbolBar("C", "ENERGY", new MhTsrBar(tNext, (decimal)c[400]), 4.2d),
                new MhTsrSymbolBar("C", "ENERGY", new MhTsrBar(tNext, (decimal)c[400]), 4.2d),
            });
        }
        catch (ArgumentException) { dupNewThrew = true; }
        var clockSame = attacked.GlobalClockUnixMs == clean.GlobalClockUnixMs && clean.GlobalClockUnixMs == tNext - Hour;
        var countersSame = new[] { "A", "B", "C" }.All(sym => new[] { 4, 12, 24 }.All(h =>
            attacked.PendingTargets(sym, h) == clean.PendingTargets(sym, h) && attacked.MaturedTargets(sym, h) == clean.MaturedTargets(sym, h)));
        var sClean = new List<MhTsrSignal>(); var sAttacked = new List<MhTsrSignal>();
        Drive(clean, tail, sClean);
        Drive(attacked, tail, sAttacked);
        var continuationSame = sClean.Count > 500 && sClean.Count == sAttacked.Count && sClean.Zip(sAttacked).All(p => SameSignal(p.First, p.Second));
        check(dupThrew && dupNewThrew && clockSame && countersSame && continuationSame,
            "MAI-7 G05: a duplicate symbol in one OnTimestampClosed batch throws and leaves the engine state completely unchanged (atomic batch; continuation bit-identical)");

        CalibrationExact(check);
    }

    /// <summary>E11 / E06: exact analytical calibration of vHat and S_LB against an independent recomputation from the RLS state.</summary>
    private static void CalibrationExact(Action<bool, string> check)
    {
        const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        static double[] Field(object o, string name) => (double[])o.GetType().GetField(name, F)!.GetValue(o)!;
        static double Num(object o, string name)
        {
            var t = o.GetType();
            var p = t.GetProperty(name, F | System.Reflection.BindingFlags.Public);
            if (p is not null) return Convert.ToDouble(p.GetValue(o), System.Globalization.CultureInfo.InvariantCulture);
            return Convert.ToDouble(t.GetField(name, F)!.GetValue(o), System.Globalization.CultureInfo.InvariantCulture);
        }
        static double Quad(double[] pm, double[] x)
        {
            var s = 0d;
            for (var i = 0; i < 6; i++) { var row = 0d; for (var j = 0; j < 6; j++) row += pm[i * 6 + j] * x[j]; s += x[i] * row; }
            return s;
        }
        static bool Near(double u, double v) => Math.Abs(u - v) <= 1e-12 * Math.Max(1d, Math.Max(Math.Abs(u), Math.Abs(v)));

        var results = new List<(bool Inflation, int Checked, int Bad, bool ResidNot1, bool Pooled)>();
        foreach (var inflation in new[] { true, false })
        {
            var cfg = new MhTsrConfig { OverlapVarianceInflation = inflation };
            var engine = new MhTsrEngine(cfg);
            var rows = Universe(new[]
            {
                ("A", "ENERGY", Path(61, 900, 72d, 0.004d, 0.02d), 4.1d),
                ("B", "ENERGY", Path(62, 900, 76d, 0.004d, -0.02d), 4.0d),
                ("C", "CRYPTO", Path(63, 900, 2300d, 0.01d, 0.01d), 7d),
            });
            int checkedN = 0, bad = 0; var residNot1 = false; var pooledSeen = false;
            foreach (var g in rows.GroupBy(r => r.Bar.OpenTimeUnixMs))
            {
                var sigs = engine.OnTimestampClosed(g.Key, g.Select(r => new MhTsrSymbolBar(r.Symbol, r.AssetClass, r.Bar, r.CostBps)).ToArray());
                var symbols = (System.Collections.IDictionary)typeof(MhTsrEngine).GetField("_symbols", F)!.GetValue(engine)!;
                var classes = (System.Collections.IDictionary)typeof(MhTsrEngine).GetField("_classModels", F)!.GetValue(engine)!;
                foreach (var sig in sigs)
                {
                    var st = symbols[sig.Symbol]!;
                    var models = (System.Collections.IDictionary)st.GetType().GetField("Models", F)!.GetValue(st)!;
                    var own = models[sig.Horizon]!;
                    object? pooled = null;
                    foreach (System.Collections.DictionaryEntry de in classes)
                    {
                        var key = ((string, int))de.Key;
                        if (key.Item1 == sig.AssetClass && key.Item2 == sig.Horizon) pooled = de.Value;
                    }
                    var x = sig.Features.ToArray();
                    var n = Num(own, "EffectiveObservations");
                    var w = n / (n + cfg.PoolPrior);
                    var ownResid = Num(own, "ResidualVariance");
                    var poolResid = Num(pooled!, "ResidualVariance");
                    if (Math.Abs(ownResid - 1d) > 1e-6 || Math.Abs(poolResid - 1d) > 1e-6) residNot1 = true;
                    if (w > 0.01d && w < 0.99d) pooledSeen = true;
                    var qOwn = Quad(Field(own, "_p"), x);
                    var qPool = Quad(Field(pooled!, "_p"), x);
                    var h = (double)sig.Horizon;
                    var vExpected = (inflation ? h : 1d) * (w * qOwn * ownResid + (1d - w) * qPool * poolResid);
                    var mu = 0d;
                    var bOwn = Field(own, "_beta"); var bPool = Field(pooled!, "_beta");
                    for (var i = 0; i < 6; i++) mu += (w * bOwn[i] + (1d - w) * bPool[i]) * x[i];
                    var muBps = mu * sig.SigmaHat * Math.Sqrt(h) * 1e4;
                    var absMu = Math.Abs(muBps);
                    var sExpected = (absMu - sig.CostBps) / (sig.SigmaHat * Math.Sqrt(h) * 1e4) - cfg.LowerBoundZ * Math.Sqrt(vExpected);
                    checkedN++;
                    if (!Near(sig.VarianceHat, vExpected) || !Near(sig.ScoreLowerBound, sExpected) || !Near(sig.PoolWeight, w) ||
                        !Near(sig.MuHatBps, muBps) || !Near(sig.SigmaHorizon, sig.SigmaHat * Math.Sqrt(h))) bad++;
                }
            }
            results.Add((inflation, checkedN, bad, residNot1, pooledSeen));
        }
        check(results.All(r => r.Checked > 1000 && r.Bad == 0 && r.ResidNot1 && r.Pooled),
            "MAI-7 E11/E06 calibration: vHat == [H*](w x'P_own x + (1-w) x'P_pool x) * residualVariance and S_LB == (|mu_bps| - cost_bps)/(sigma*sqrt(H)*1e4) - z*sqrt(vHat), recomputed independently from RLS state (inflation on/off: " +
            string.Join(", ", results.Select(r => $"H*={r.Inflation}: {r.Checked} signals, {r.Bad} mismatches")) + ")");
    }
    /// <summary>MAI-8 R4: R3-B1 (no exception in FloorGuard), R3-M1 (missing reserve = mandatory close), flexible balance + cash-flow adjusted peak.</summary>
    private static void Round4AuditFixes(Action<bool, string> check)
    {
        static NativeContinuousRiskAllocator K400() => new(ReconstructedPeakState.Known(400m, "broker:anchored+reconciled"));
        static CleanSlateExposure H(string id, decimal slip, decimal gap = 0.01m, bool cross = false, decimal vol = 1m) =>
            new(id, "SpotBrent", "ENERGY", "A", CleanSlateExposureKind.Held, vol, 76m, 70m, slip, 0.92m, gap, cross, 0.01m, 0m, 7.6m, 76m);
        static (bool Threw, string Ex, IReadOnlyList<string> List) Guard(NativeContinuousRiskAllocator a, decimal eq, IReadOnlyList<CleanSlateExposure> book)
        {
            try { return (false, "", a.FloorGuard(eq, book)); }
            catch (Exception ex) { return (true, ex.GetType().Name, Array.Empty<string>()); }
        }
        static string L(IReadOnlyList<string> l) => "[" + string.Join(",", l) + "]";

        var invalid = H("HX", 0.5m) with { ReferencePrice = 0m };
        var ok = H("HOK", 0.5m);
        var okPend = ok with { Id = "POK", Kind = CleanSlateExposureKind.Pending };
        var huge = H("HH", 0.5m) with { VolumeUnits = decimal.MaxValue };
        var witnesses = new (string Name, Func<NativeContinuousRiskAllocator> Make, decimal Eq, CleanSlateExposure[] Book, string[] Must)[]
        {
            ("[invalid, valid] eq1e6", K400, 1_000_000m, new[] { invalid, ok }, new[] { "HX" }),
            ("[invalid, invalid]", K400, 1_000_000m, new[] { invalid, invalid with { Id = "HX2" } }, new[] { "HX", "HX2" }),
            ("[null, valid]", K400, 1_000_000m, new CleanSlateExposure[] { null!, ok }, new[] { NativeContinuousRiskAllocator.InvalidNullExposureId + "#0" }),
            ("[null]", K400, 1_000_000m, new CleanSlateExposure[] { null! }, new[] { NativeContinuousRiskAllocator.InvalidNullExposureId + "#0" }),
            ("[overflowing volume, valid]", K400, 300m, new[] { huge, ok }, new[] { "HH" }),
            ("[overflowing volume, overflowing volume]", K400, 300m, new[] { huge, huge with { Id = "HH2" } }, new[] { "HH", "HH2" }),
            ("unknown peak [invalid, valid]", () => new NativeContinuousRiskAllocator(ReconstructedPeakState.Unknown("u")), 300m, new[] { invalid, ok }, new[] { "HX", "HOK" }),
            ("eq -1 [invalid]", K400, -1m, new[] { invalid }, new[] { "HX" }),
            ("eq -1 [invalid, valid]", K400, -1m, new[] { invalid, ok }, new[] { "HX", "HOK" }),
            ("eq decimal.MinValue [valid, valid pending]", K400, decimal.MinValue, new[] { ok, okPend }, new[] { "POK", "HOK" }),
            ("[invalid held, invalid pending, null, valid pending] eq1e6", K400, 1_000_000m,
                new CleanSlateExposure[] { invalid, invalid with { Id = "PX", Kind = CleanSlateExposureKind.Pending }, null!, okPend }, new[] { "PX", "HX", NativeContinuousRiskAllocator.InvalidNullExposureId + "#2" }),
            ("negative volume + valid", K400, 1_000_000m, new[] { H("HNEG", 0.5m) with { VolumeUnits = -3m }, ok }, new[] { "HNEG" }),
        };
        var failures = new List<string>();
        foreach (var w in witnesses)
        {
            var g = Guard(w.Make(), w.Eq, w.Book);
            var missing = w.Must.Where(m => !g.List.Contains(m)).ToArray();
            if (g.Threw || missing.Length > 0) failures.Add(w.Name + (g.Threw ? " THROWS " + g.Ex : " got " + L(g.List)));
        }
        var nullBook = Guard(K400(), 400m, null!);
        if (nullBook.Threw || nullBook.List.Count != 0) failures.Add("null book");
        // Ordering: mandatory (Pending, Held, null) first, then valid Pending, then valid Held.
        var ord = Guard(K400(), -1m, new CleanSlateExposure[] { ok, okPend, null!, invalid, invalid with { Id = "PX", Kind = CleanSlateExposureKind.Pending } });
        var ordOk = !ord.Threw && ord.List.SequenceEqual(new[] { "PX", "HX", NativeContinuousRiskAllocator.InvalidNullExposureId + "#2", "POK", "HOK" });
        // Two huge-but-valid WCLs whose sum overflows decimal: saturates, both closed, no exception.
        var bigOk1 = H("B1", 0.5m) with { VolumeUnits = decimal.MaxValue / 4m, EurPerUnitPerPrice = 1m };
        var bigOk2 = bigOk1 with { Id = "B2" };
        var sat = Guard(K400(), 1_000_000m, new[] { bigOk1, bigOk2 });
        if (sat.Threw) failures.Add("saturating sum THROWS " + sat.Ex);
        else if (sat.List.Count != 2) failures.Add("saturating sum got " + L(sat.List));
        check(failures.Count == 0 && ordOk,
            "MAI-8 R3-B1: FloorGuard never throws and always returns the mandatory-close exposures on every R3 witness ([invalid,valid], [invalid,invalid], [null,valid], overflowing volume, unknown peak, negative equity, null book); mandatory first Pending->Held->null (order " + L(ord.List) + ")" +
            (failures.Count > 0 ? "; FAILURES: " + string.Join(" | ", failures) : ""));

        // R3-M1 witness: 20 units, cross=true, slip 0, gap 0, Known(400) floor 288, equity 398.42.
        var big = H("HB", 0m, 0m, true, 20m);
        var bigTrue = H("HB", 0.5m, 0.01m, true, 20m);
        var m1 = Guard(K400(), 398.42m, new[] { big });
        var honest = Guard(K400(), 398.42m, new[] { bigTrue });
        var oneUnit = Guard(K400(), 293.6m, new[] { H("H0", 0m) });
        var gapOnly = Guard(K400(), 1_000_000m, new[] { H("HG", 0.5m, 0m, true) });
        var negSlipBig = Guard(K400(), 398.42m, new[] { H("HB", -0.5m, 0m, true, 20m) });
        var crossFalseGap0 = Guard(K400(), 1_000_000m, new[] { H("HC", 0.5m, 0m, false) });
        check(!m1.Threw && m1.List.SequenceEqual(new[] { "HB" }) && honest.List.SequenceEqual(new[] { "HB" }) &&
              !oneUnit.Threw && oneUnit.List.SequenceEqual(new[] { "H0" }) && gapOnly.List.SequenceEqual(new[] { "HG" }) &&
              negSlipBig.List.SequenceEqual(new[] { "HB" }) && crossFalseGap0.List.Count == 0,
            "MAI-8 R3-M1: 20-unit legacy position (slip 0, gap 0, cross) at equity 398.42 is mandatory-closed like the honest one " + L(m1.List) +
            "; 1-unit slip 0 at 293.6 closed; cross with gap 0 closed; negative slip closed; non-crossing gap 0 with valid slip kept");

        // MAI-10 R5-B2: canonical 300 EUR fresh start (flexible live starting capital deferred to Mxm.Cloud).
        var empty = Array.Empty<CleanSlateExposure>();
        var f250 = ReconstructedPeakState.FreshAccount(0, 0, "broker:0-deals", 250m);
        var f1000 = ReconstructedPeakState.FreshAccount(0, 0, "broker:0-deals", 1000m);
        var f50 = ReconstructedPeakState.FreshAccount(0, 0, "broker:0-deals", 50m);
        var fZero = ReconstructedPeakState.FreshAccount(0, 0, "broker:0-deals", 0m);
        var f300 = ReconstructedPeakState.FreshAccount(0, 0, "broker:0-deals", 300m);
        var dF50 = new NativeContinuousRiskAllocator(f50).Evaluate(50m, 0m, empty, Crude(0.30m));
        check(!f250.IsKnown && !f1000.IsKnown && !f50.IsKnown && !fZero.IsKnown && f300.IsKnown && f300.PeakEquityEur == 300m &&
              !dF50.Admitted && dF50.Reason == NativeContinuousRiskAllocator.RejectPeakUnboundedFailClosed && dF50.FloorEur == decimal.MaxValue &&
              Fresh().FloorEur == 216m,
            "MAI-10 R5-B2: FreshAccount with a non-canonical start (50 / 250 / 1000 / 0 EUR) is Unknown -> REJECT_PEAK_UNBOUNDED_FAIL_CLOSED; FreshAccount(300) is Known(300) / floor 216");
    }

    /// <summary>MC-10: fixes for MAI-9 Round 4 (R4-B1 verified cash flow, R4-M1 epsilon reserve, surviving mutants, minors).</summary>
    private static void Round5AuditFixes(Action<bool, string> check)
    {
        static NativeContinuousRiskAllocator K400() => new(ReconstructedPeakState.Known(400m, "broker:anchored+reconciled"));
        static CleanSlateExposure H(string id, decimal slip, decimal gap = 0.01m, bool cross = false, decimal vol = 1m) =>
            new(id, "SpotBrent", "ENERGY", "A", CleanSlateExposureKind.Held, vol, 76m, 70m, slip, 0.92m, gap, cross, 0.01m, 0m, 7.6m, 76m);
        static (bool Threw, string Ex, IReadOnlyList<string> List) Guard(NativeContinuousRiskAllocator a, decimal eq, IReadOnlyList<CleanSlateExposure> book)
        {
            try { return (false, "", a.FloorGuard(eq, book)); }
            catch (Exception ex) { return (true, ex.GetType().Name, Array.Empty<string>()); }
        }
        static (bool Threw, string Ex, CleanSlateDecision? D) Eval(NativeContinuousRiskAllocator a, decimal eq, decimal margin,
            IReadOnlyList<CleanSlateExposure> book, CleanSlateCandidate c, CleanSlateBreakerState? breaker = null)
        {
            try { return (false, "", a.Evaluate(eq, margin, book, c, breaker)); }
            catch (Exception ex) { return (true, ex.GetType().Name, null); }
        }
        static string L(IEnumerable<string> l) => "[" + string.Join(",", l) + "]";
        var empty = Array.Empty<CleanSlateExposure>();
        const decimal Eps = 0.0000000000000000000000000001m;

        // ---------------- R4-M1: epsilon slippage / gap reserve ----------------
        {
            var e1 = Guard(K400(), 398.42m, new[] { H("HB", Eps, Eps, true, 20m) });
            var e2 = Guard(K400(), 398.42m, new[] { H("HB", 0.000001m, 0.000001m, true, 20m) });
            var e3 = Guard(K400(), 398.42m, new[] { H("HB", Eps, 0.01m, true, 20m) });
            var e4 = Guard(K400(), 398.42m, new[] { H("HB", 0.5m, Eps, true, 20m) });
            var e5 = Guard(K400(), 1_000_000m, new[] { H("HB", 0.5m, 0.0000005m, true) });
            var honestKept = Guard(K400(), 1_000_000m, new[] { H("HB", 0.5m, 0.01m, true) });
            var nonCrossSmallGap = Guard(K400(), 1_000_000m, new[] { H("HB", 0.5m, 0m, false) });
            var fxLike = Guard(K400(), 1_000_000m, new[] { H("FX", 0.00003m, 0.002m, true) with { ReferencePrice = 1.08m, StopPrice = 1.07m, ObservedMarketPrice = 1.08m } });
            check(!e1.Threw && e1.List.SequenceEqual(new[] { "HB" }) && e2.List.SequenceEqual(new[] { "HB" }) &&
                  e3.List.SequenceEqual(new[] { "HB" }) && e4.List.SequenceEqual(new[] { "HB" }) && e5.List.SequenceEqual(new[] { "HB" }) &&
                  honestKept.List.Count == 0 && nonCrossSmallGap.List.Count == 0 && fxLike.List.Count == 0,
                "MAI-9 R4-M1: 20-unit position at equity 398.42 with slip=gap=1e-28 " + L(e1.List) + " or 1e-6 " + L(e2.List) +
                " (cross) is mandatory-closed [HB]; epsilon slip or gap alone closed; honest reserve kept; non-crossing gap 0 kept; FX-scale slip 3e-5 kept");

            static CleanSlateCandidate Mk(decimal slip, decimal gap, bool cross) =>
                new("Z", "F", "A", 1, 72m, 3m * 72m * 0.0178m, slip, 0.92m, gap, cross, 0m, 0m, 0.30m * 72m * 0.0178m * 0.92m, 0m, 72m * 0.0178m * 0.92m, 7.2m, 1m, 1m, 1000m, 0.05d, 72m);
            var honestCross = Eval(Fresh(), 300m, 0m, empty, Mk(0.03m, 0.01m, true));
            var honestNoCross = Eval(Fresh(), 300m, 0m, empty, Mk(0.03m, 0.01m, false));
            var epsCross = Eval(Fresh(), 300m, 0m, empty, Mk(Eps, Eps, true));
            var epsNoCross = Eval(Fresh(), 300m, 0m, empty, Mk(Eps, 0m, false));
            var micro = Eval(Fresh(), 300m, 0m, empty, Mk(0.000001m, 0.000001m, true));
            var gapZeroCross = Eval(Fresh(), 300m, 0m, empty, Mk(0.03m, 0m, true));
            var gapEpsCross = Eval(Fresh(), 300m, 0m, empty, Mk(0.03m, Eps, true));
            var gapMicroCross = Eval(Fresh(), 300m, 0m, empty, Mk(0.03m, 0.000001m / 2m, true));
            var slipEps = Eval(Fresh(), 300m, 0m, empty, Mk(Eps, 0.01m, false));
            static bool Refused(CleanSlateDecision? d, string reason) => d is not null && !d.Admitted && d.VolumeUnits == 0m && d.Reason == reason;
            var min = NativeContinuousRiskAllocator.RejectReserveBelowMinimum;
            check(!honestCross.Threw && honestCross.D!.Admitted && honestCross.D.VolumeUnits == 10m && honestNoCross.D!.Admitted && honestNoCross.D.VolumeUnits == 10m && // Val 1C: frontier on F + R binds (10.66), the retired 0.40 factor cap gave 6
                  !epsCross.Threw && Refused(epsCross.D, min) && Refused(epsNoCross.D, min) && Refused(micro.D, min) &&
                  !gapZeroCross.Threw && Refused(gapZeroCross.D, NativeContinuousRiskAllocator.RejectInvalidCandidate) &&
                  Refused(gapEpsCross.D, min) && Refused(gapMicroCross.D, min) && Refused(slipEps.D, min),
                "MAI-9 R4-M1/N6/S04: Evaluate honest cross admits vol 7, honest no-cross vol 9; epsilon 1e-28 / 1e-6 slip or gap refused (" + epsCross.D?.Reason +"); gap 0 on cross refused; S04 gap < minimum on cross refused");

            // Book exposure with epsilon reserve in Evaluate -> refused, no new admission.
            var bookEps = Eval(Fresh(), 300m, 0m, new[] { H("HB", Eps, Eps, true, 1m) }, Crude(0.30m));
            check(!bookEps.Threw && Refused(bookEps.D, min), "MAI-9 R4-M1: Evaluate refuses admission when an open exposure carries an epsilon reserve");

            // Config validation: floors may be stricter, never weaker than the defaults (MAI-10 R5-B2).
            var badCfg = 0;
            foreach (var (sl, gp) in new[] { (0m, 0.001m), (0.00002m, -1m), (1e-28m, 1e-28m), (0.00001m, 0.001m), (0.00002m, 0.000001m), (0.000019m, 0.001m) })
            {
                try { ContinuousRiskConfig.Create(sl, gp); } catch (ArgumentException) { badCfg++; }
            }
            var stricterOk = true;
            try { _ = ContinuousRiskConfig.Create(0.0001m, 0.01m); _ = ContinuousRiskConfig.Create(); } catch (ArgumentException) { stricterOk = false; }
            var strict = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(400m, "x"), ContinuousRiskConfig.Create(0.01m, 0.001m));
            var strictGuard = Guard(strict, 1_000_000m, new[] { H("HB", 0.5m) });
            check(badCfg == 6 && stricterOk && strictGuard.List.SequenceEqual(new[] { "HB" }),
                "MAI-9 R4-M1 / MAI-10 R5-B2: reserve floors below the defaults (0, negative, 1e-28, 1e-5 absolute-equivalent, gap 1e-6) are rejected by config validation; stricter floors accepted (slip fraction 1% closes slip 0.5 at price 76)");
        }

        // S04: the strict WorstCaseLoss (used by Evaluate and by callers) must itself reject gap 0 / negative gap on a close-crossing exposure.
        {
            var strictThrows = 0;
            foreach (var g in new[] { 0m, -0.01m })
            {
                try { NativeContinuousRiskAllocator.WorstCaseLoss(H("SG", 0.5m, g, true)); }
                catch (ArgumentException) { strictThrows++; }
            }
            var strictOk = NativeContinuousRiskAllocator.WorstCaseLoss(H("SG", 0.5m, 0.01m, true)) > 0m;
            check(strictThrows == 2 && strictOk,
                "MAI-9 S04: strict WorstCaseLoss rejects a zero or negative q99 gap reserve on a close-crossing exposure (throws), valid gap accepted");
        }

        // ---------------- N04: negative costs ----------------
        {
            var negClose = H("NC", 0.5m) with { CloseCostEur = -50m };
            var negEntry = H("NE", 0.5m) with { Kind = CleanSlateExposureKind.Pending, EntryCostEur = -50m };
            var negMargin = H("NM", 0.5m) with { MarginEur = -1m };
            var g1 = Guard(K400(), 1_000_000m, new[] { negClose });
            var g2 = Guard(K400(), 1_000_000m, new[] { negEntry });
            var g3 = Guard(K400(), 1_000_000m, new[] { negMargin });
            var ev1 = Eval(Fresh(), 300m, 0m, new[] { negClose }, Crude(0.30m));
            var ev2 = Eval(Fresh(), 300m, 0m, new[] { negEntry }, Crude(0.30m));
            var ev3 = Eval(Fresh(), 300m, 0m, empty, Crude(0.30m) with { EntryCostPerUnitEur = -0.01m });
            var ev4 = Eval(Fresh(), 300m, 0m, empty, Crude(0.30m) with { CloseCostPerUnitEur = -0.01m });
            var neg = NativeContinuousRiskAllocator.RejectNegativeCost;
            var inv = NativeContinuousRiskAllocator.RejectInvalidCandidate;
            check(g1.List.SequenceEqual(new[] { "NC" }) && g2.List.SequenceEqual(new[] { "NE" }) && g3.List.SequenceEqual(new[] { "NM" }) &&
                  !ev1.Threw && ev1.D is not null && !ev1.D.Admitted && ev1.D.Reason == neg &&
                  !ev2.Threw && ev2.D is not null && !ev2.D.Admitted && ev2.D.Reason == neg &&
                  !ev3.Threw && ev3.D is not null && !ev3.D.Admitted && ev3.D.Reason == inv &&
                  !ev4.Threw && ev4.D is not null && !ev4.D.Admitted && ev4.D.Reason == inv,
                "MAI-9 N04: negative close/entry cost or margin is mandatory-close in FloorGuard " + L(g1.List) + L(g2.List) + L(g3.List) + " and refused by Evaluate (" + ev1.D?.Reason + ")");
        }

        // ---------------- N06 / N07: entry and close cost each push the book over the floor ----------------
        {
            // Peak 400 -> floor 288. Equity 300: room 12.
            // Pending: vol 1, ref 76, stop 70, slip 0.5, cv 0.92, no cross: base = (6+0.5)*0.92 = 5.98.
            // entry 3.5 + close 3.5 -> WCL 12.98 > 12 -> close; without entry cost 9.48 or without close cost 9.48 -> kept.
            var pend = new CleanSlateExposure("PC", "SpotBrent", "ENERGY", "A", CleanSlateExposureKind.Pending, 1m, 76m, 70m, 0.5m, 0.92m, 0m, false, 3.5m, 3.5m, 7.6m, 76m);
            var gp = Guard(K400(), 300m, new[] { pend });
            var gpNoEntry = Guard(K400(), 300m, new[] { pend with { EntryCostEur = 0m } });
            var gpNoClose = Guard(K400(), 300m, new[] { pend with { CloseCostEur = 0m } });
            // Held: close cost alone pushes over.
            var heldC = pend with { Id = "HC", Kind = CleanSlateExposureKind.Held, EntryCostEur = 0m, CloseCostEur = 6.5m };
            var gh = Guard(K400(), 300m, new[] { heldC });
            var ghNoClose = Guard(K400(), 300m, new[] { heldC with { CloseCostEur = 0m } });
            check(gp.List.SequenceEqual(new[] { "PC" }) && gpNoEntry.List.Count == 0 && gpNoClose.List.Count == 0 &&
                  gh.List.SequenceEqual(new[] { "HC" }) && ghNoClose.List.Count == 0,
                "MAI-9 N06/N07: pending entry cost alone (" + L(gpNoClose.List) + " without it) and close cost alone (" + L(gpNoEntry.List) +
                " without it) decide the floor breach: both costs are in the guard WCL " + L(gp.List) + " / held " + L(gh.List));

            // Evaluate: book WCL with costs leaves no room; without either cost it would admit.
            var evP = Eval(Fresh(), 300m, 0m, new[] { pend with { Factor = "OTHER", EntryCostEur = 40m, CloseCostEur = 40m } }, Crude(0.30m));
            var evNoEntry = Eval(Fresh(), 300m, 0m, new[] { pend with { Factor = "OTHER", EntryCostEur = 0m, CloseCostEur = 40m } }, Crude(0.30m));
            var evNoClose = Eval(Fresh(), 300m, 0m, new[] { pend with { Factor = "OTHER", EntryCostEur = 40m, CloseCostEur = 0m } }, Crude(0.30m));
            check(!evP.Threw && evP.D is not null && !evP.D.Admitted && evNoEntry.D!.Admitted && evNoClose.D!.Admitted,
                "MAI-9 N06/N07 (Evaluate): pending entry cost and close cost of the book are both counted (dropping either would admit): " + evP.D?.Reason);
        }

        // ---------------- N14 / N22: genuine saturation of the valid WCL sum ----------------
        {
            // Each WCL ~0.593*MaxValue: valid individually, the sum overflows -> saturates at MaxValue.
            var hs1 = new CleanSlateExposure("HS1", "SYN", "F", "A", CleanSlateExposureKind.Held, 1m, 1m, 1m, 0.5m, 1m, 0m, false, 0m, 0m, 0m, 1m)
                with { StopPrice = 0.5m, ReferencePrice = 1m };
            // Build precisely: use volume and conversion to reach ~0.593 MaxValue.
            var target = decimal.MaxValue * 0.593m;
            hs1 = new CleanSlateExposure("HS1", "SYN", "F", "A", CleanSlateExposureKind.Held, 1m, 1m, 0.5m, 0.5m, target, 0m, false, 0m, 0m, 0m, 1m);
            var hs2 = hs1 with { Id = "HS2" };
            var small = H("HOK", 0.5m);
            var w1 = NativeContinuousRiskAllocator.WorstCaseLoss(hs1);
            var sat = Guard(K400(), 1_000_000m, new[] { hs1, hs2, small });
            var satUnknown = Guard(new NativeContinuousRiskAllocator(ReconstructedPeakState.Unknown("u")), 1_000_000m, new[] { hs1, hs2, small });
            // MAI-10 m2: with the exact recomputed remaining sum, once HS1 and HS2 are closed the small HOK (~6.5 EUR WCL)
            // is genuinely compliant at equity 1,000,000 / floor 288 and is kept (the old sticky MaxValue kept closing it).
            check(w1 < decimal.MaxValue && w1 > decimal.MaxValue / 2m && !sat.Threw && sat.List.SequenceEqual(new[] { "HS1", "HS2" }) &&
                  !satUnknown.Threw && satUnknown.List.Count == 3,
                "MAI-9 N14/N22: two individually valid WCLs of " + (w1 / decimal.MaxValue).ToString("0.000") +
                "*MaxValue saturate the sum (no overflow exception) and every valid exposure including the small one is closed " + L(sat.List) + " closed");
        }

        // ---------------- N19: close order prefers the larger WCL within the same class ----------------
        {
            // floor 288, equity 300 -> room 12. Held A WCL ~ 9, held B WCL ~ 6: total 15 > 12; closing the larger (A) leaves 6 <= 12.
            var a = new CleanSlateExposure("HA", "SpotBrent", "ENERGY", "A", CleanSlateExposureKind.Held, 1m, 76m, 67.2m, 0.5m, 1m, 0m, false, 0m, 0m, 0m, 76m);
            var b = new CleanSlateExposure("HB", "SpotBrent", "ENERGY", "A", CleanSlateExposureKind.Held, 1m, 76m, 70.5m, 0.5m, 1m, 0m, false, 0m, 0m, 0m, 76m);
            var wa = NativeContinuousRiskAllocator.WorstCaseLoss(a);
            var wb = NativeContinuousRiskAllocator.WorstCaseLoss(b);
            var g = Guard(K400(), 300m, new[] { b, a });
            var pa = a with { Id = "PA", Kind = CleanSlateExposureKind.Pending };
            var pb = b with { Id = "PB", Kind = CleanSlateExposureKind.Pending };
            var gp = Guard(K400(), 300m, new[] { pb, pa, b });
            check(wa > wb && wa <= 12m && wb <= 12m && wa + wb > 12m && g.List.SequenceEqual(new[] { "HA" }) && gp.List.SequenceEqual(new[] { "PA", "PB" }),
                "MAI-9 N19: FloorGuard closes the larger WCL first within a class (held WCL " + wa + " vs " + wb + " -> " + L(g.List) + "; pending first -> " + L(gp.List) + ")");
        }

        // ---------------- minors: Evaluate exception-safe on degraded books ----------------
        {
            var invalid = H("HX", 0.5m) with { ReferencePrice = 0m };
            var huge = H("HH", 0.5m) with { VolumeUnits = decimal.MaxValue };
            var cases = new (string Name, Func<(bool Threw, string Ex, CleanSlateDecision? D)> Run)[]
            {
                ("null book", () => Eval(Fresh(), 300m, 0m, null!, Crude(0.30m))),
                ("null candidate", () => Eval(Fresh(), 300m, 0m, empty, null!)),
                ("[null]", () => Eval(Fresh(), 300m, 0m, new CleanSlateExposure[] { null! }, Crude(0.30m))),
                ("[invalid]", () => Eval(Fresh(), 300m, 0m, new[] { invalid }, Crude(0.30m))),
                ("[MaxVol]", () => Eval(Fresh(), 300m, 0m, new[] { huge }, Crude(0.30m))),
                ("[MaxVol, MaxVol]", () => Eval(Fresh(), 300m, 0m, new[] { huge, huge with { Id = "HH2" } }, Crude(0.30m))),
                ("negative used margin", () => Eval(Fresh(), 300m, -1m, empty, Crude(0.30m))),
                ("equity MinValue", () => Eval(Fresh(), decimal.MinValue, 0m, empty, Crude(0.30m))),
                ("equity MaxValue", () => Eval(K400(), decimal.MaxValue, decimal.MaxValue, new[] { huge with { MarginEur = decimal.MaxValue } }, Crude(0.30m))),
            };
            var bad = new List<string>();
            foreach (var c in cases)
            {
                var r = c.Run();
                if (r.Threw || r.D is null || r.D.Admitted) bad.Add(c.Name + (r.Threw ? " THROWS " + r.Ex : " admitted"));
            }
            check(bad.Count == 0, "MAI-9 m1: Evaluate never throws and never admits on a degraded book/candidate (null book, null entry, invalid, overflowing volume, extreme equity)" +
                (bad.Count > 0 ? "; FAILURES: " + string.Join(" | ", bad) : ""));
        }

        // ---------------- minors: unambiguous labels for null / blank / sentinel / duplicate ids ----------------
        {
            var ok = H("HOK", 0.5m);
            var nulls = Guard(K400(), -1m, new CleanSlateExposure[] { ok, null!, ok with { Id = null! }, null! });
            var sentinel = Guard(K400(), -1m, new CleanSlateExposure[] { null!, ok with { Id = NativeContinuousRiskAllocator.InvalidNullExposureId } });
            var blank = Guard(K400(), -1m, new[] { ok with { Id = " " }, ok with { Id = "" } });
            var dup = Guard(K400(), -1m, new[] { ok, ok, ok with { Id = "OTHER" } });
            var all = nulls.List.Concat(sentinel.List).Concat(blank.List).Concat(dup.List).ToArray();
            check(!nulls.Threw && nulls.List.Count == 4 && nulls.List.Distinct().Count() == 4 &&
                  nulls.List.Contains("INVALID_NULL_EXPOSURE#1") && nulls.List.Contains("INVALID_NULL_EXPOSURE#3") &&
                  !sentinel.Threw && sentinel.List.Count == 2 && sentinel.List.Distinct().Count() == 2 &&
                  !blank.Threw && blank.List.Count == 2 && blank.List.Distinct().Count() == 2 &&
                  !dup.Threw && dup.List.SequenceEqual(new[] { "HOK#0", "HOK#1", "OTHER" }),
                "MAI-9 m2: FloorGuard labels null entries, null/blank ids, sentinel collisions and duplicate ids unambiguously by book index: " +
                L(nulls.List) + " " + L(sentinel.List) + " " + L(blank.List) + " " + L(dup.List) + " (total " + all.Length + ")");
        }
    }

    /// <summary>MC-11: fixes for MAI-10 Round 5 (R5-B1(a) scope split, R5-B2 canonical profile, R5-M1 relative floors, m1, m2, m4 mutant gaps).</summary>
    private static void Round6AuditFixes(Action<bool, string> check)
    {
        static NativeContinuousRiskAllocator K400() => new(ReconstructedPeakState.Known(400m, "broker:anchored+reconciled"));
        static CleanSlateExposure H(string id, decimal slip, decimal gap = 0.01m, bool cross = false, decimal vol = 1m, decimal price = 76m) =>
            new(id, "SpotBrent", "ENERGY", "A", CleanSlateExposureKind.Held, vol, price, price - 6m, slip, 0.92m, gap, cross, 0.01m, 0m, 7.6m, price);
        static (bool Threw, string Ex, IReadOnlyList<string> List) Guard(NativeContinuousRiskAllocator a, decimal eq, IReadOnlyList<CleanSlateExposure> book)
        {
            try { return (false, "", a.FloorGuard(eq, book)); }
            catch (Exception ex) { return (true, ex.GetType().Name, Array.Empty<string>()); }
        }
        static (bool Threw, string Ex, CleanSlateDecision? D) Eval(NativeContinuousRiskAllocator a, decimal eq, decimal margin,
            IReadOnlyList<CleanSlateExposure> book, CleanSlateCandidate c)
        {
            try { return (false, "", a.Evaluate(eq, margin, book, c)); }
            catch (Exception ex) { return (true, ex.GetType().Name, null); }
        }
        static string L(IEnumerable<string> l) => "[" + string.Join(",", l) + "]";
        static bool Refused(CleanSlateDecision? d, string reason) => d is not null && !d.Admitted && d.VolumeUnits == 0m && d.Reason == reason;
        var empty = Array.Empty<CleanSlateExposure>();
        var min = NativeContinuousRiskAllocator.RejectReserveBelowMinimum;

        // ---------------- R5-B1(a): no external cash-flow API and no live/historical mode toggle in Wave 2 ----------------
        {
            var t = typeof(NativeContinuousRiskAllocator);
            var names = t.GetMembers(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                                     System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly)
                .Select(m => m.Name).Concat(t.GetNestedTypes(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).Select(n => n.Name)).ToArray();
            var cfgNames = typeof(ContinuousRiskConfig).GetMembers().Select(m => m.Name).ToArray();
            var coreAsm = t.Assembly.GetTypes().Select(x => x.Name).ToArray();
            var forbidden = new[] { "ApplyVerifiedBrokerCashFlow", "ApplyExternalCashFlow", "BrokerCashFlowRecord", "BrokerCashFlowResult", "LiveOperation", "HistoricalQualificationMode" };
            var present = forbidden.Where(f => names.Contains(f) || cfgNames.Contains(f) || coreAsm.Contains(f)).ToArray();
            check(present.Length == 0,
                "MAI-10 R5-B1(a): Wave 2 exposes no external cash-flow API and no live/historical mode toggle (deferred to the Mxm.Cloud Algo.Transactions integration)" +
                (present.Length > 0 ? "; PRESENT: " + string.Join(",", present) : ""));
        }

        // ---------------- R5-B2: canonical 300 EUR start; floors never weaker than defaults ----------------
        {
            var bad = new[] { 50m, 150m, 200m, 250m, 299.99m, 300.01m, 400m, 1000m, 0m, -300m, decimal.MaxValue };
            var unknown = bad.Count(b => !ReconstructedPeakState.FreshAccount(0, 0, "broker:0-deals", b).IsKnown);
            var ok = ReconstructedPeakState.FreshAccount(0, 0, "broker:0-deals", 300m);
            var okDefault = ReconstructedPeakState.FreshAccount(0, 0, "broker:0-deals");
            var ctorRejected = 0;
            foreach (var cfg in new[]
                     {
                         new ContinuousRiskConfig { MinAdverseSlippageFractionOfPrice = 1e-28m },
                         new ContinuousRiskConfig { MinGapReserveFraction = 1e-28m },
                         new ContinuousRiskConfig { MinAdverseSlippageFractionOfPrice = 0m },
                         ContinuousRiskConfig.Canonical with { MinGapReserveFraction = 0.000001m },
                     })
            {
                try { _ = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(400m, "x"), cfg); }
                catch (ArgumentException) { ctorRejected++; }
            }
            // T18: an invalid config built through an object initializer / with must be rejected by the constructor.
            check(unknown == bad.Length && ok.IsKnown && ok.PeakEquityEur == 300m && okDefault.IsKnown && okDefault.PeakEquityEur == 300m && ctorRejected == 4,
                "MAI-10 R5-B2 / T18: FreshAccount start != 300 EUR (50..1000) is Unknown (" + unknown + "/" + bad.Length + "); start 300 Known(300); allocator constructor rejects weaker reserve floors from initializer/with (" + ctorRejected + "/4)");
        }

        // ---------------- R5-M1: instrument-relative reserve floors ----------------
        {
            // 20-unit witness at equity 398.42 (price 76): slip 1e-5 / gap 1e-6 -> mandatory close.
            var w1 = Guard(K400(), 398.42m, new[] { H("HB", 0.00001m, 0.000001m, true, 20m) });
            var w2 = Guard(K400(), 398.42m, new[] { H("HB", 0.00002m, 0.000002m, true, 20m) });
            var w3 = Guard(K400(), 398.42m, new[] { H("HB", 0.00001m, 0.01m, true, 20m) });
            var w4 = Guard(K400(), 398.42m, new[] { H("HB", 0.5m, 0.0009m, true, 20m) });
            var honest = Guard(K400(), 398.42m, new[] { H("HB", 0.5m, 0.01m, true, 20m) });
            check(!w1.Threw && w1.List.SequenceEqual(new[] { "HB" }) && w2.List.SequenceEqual(new[] { "HB" }) && w3.List.SequenceEqual(new[] { "HB" }) &&
                  w4.List.SequenceEqual(new[] { "HB" }) && honest.List.SequenceEqual(new[] { "HB" }),
                "MAI-10 R5-M1: 20-unit position at equity 398.42 with slip 1e-5 / gap 1e-6 " + L(w1.List) + " (also 2e-5/2e-6 " + L(w2.List) + ", slip 1e-5 alone " + L(w3.List) +
                ", cross gap 0.0009 " + L(w4.List) + ") is mandatory-closed [HB]");

            // Instrument scale: 1e-5 price slippage is missing on high-priced instruments, legitimate FX reserves pass.
            var fx = H("FX", 0.00003m, 0.002m, true, 1000m, 1.08m) with { Symbol = "EURUSD", EurPerUnitPerPrice = 0.925926m, StopPrice = 1.07m };
            var eth = H("ETH", 1.0m, 0.02m, true, 0.01m, 2300m) with { Symbol = "ETHUSD" };
            var crude = H("OIL", 0.03m, 0.01m, true, 1m, 72m) with { Symbol = "SpotCrude" };
            var ethTiny = eth with { Id = "ETH-TINY", AdverseSlippagePrice = 0.00001m };
            var crudeTiny = crude with { Id = "OIL-TINY", AdverseSlippagePrice = 0.00001m };
            var fxTiny = fx with { Id = "FX-TINY", AdverseSlippagePrice = 0.00001m };
            var btcTiny = H("BTC-TINY", 0.00001m, 0.01m, true, 0.01m, 95000m);
            var gFx = Guard(K400(), 1_000_000m, new[] { fx });
            var gEth = Guard(K400(), 1_000_000m, new[] { eth });
            var gCrude = Guard(K400(), 1_000_000m, new[] { crude });
            var gTiny = Guard(K400(), 1_000_000m, new[] { ethTiny, crudeTiny, fxTiny, btcTiny });
            check(gFx.List.Count == 0 && gEth.List.Count == 0 && gCrude.List.Count == 0 &&
                  gTiny.List.Count == 4 && new[] { "ETH-TINY", "OIL-TINY", "FX-TINY", "BTC-TINY" }.All(gTiny.List.Contains),
                "MAI-10 R5-M1: honest reserves kept (EURUSD slip 3e-5 at 1.08 " + L(gFx.List) + ", ETHUSD slip 1.0 at 2300 " + L(gEth.List) + ", SpotCrude slip 0.03 at 72 " + L(gCrude.List) +
                "); 1e-5 price slippage is mandatory-close on every instrument scale " + L(gTiny.List));

            // Evaluate: oversized admission refused for reserves at the old absolute minima.
            static CleanSlateCandidate Mk(decimal slip, decimal gap, bool cross) =>
                new("Z", "F", "A", 1, 72m, 3m * 72m * 0.0178m, slip, 0.92m, gap, cross, 0m, 0m, 0.30m * 72m * 0.0178m * 0.92m, 0m, 72m * 0.0178m * 0.92m, 7.2m, 1m, 1m, 1000m, 0.05d, 72m);
            var honestCross = Eval(Fresh(), 300m, 0m, empty, Mk(0.03m, 0.01m, true));
            var honestNoCross = Eval(Fresh(), 300m, 0m, empty, Mk(0.03m, 0.01m, false));
            var oldMin = Eval(Fresh(), 300m, 0m, empty, Mk(0.00001m, 0.000001m, true));
            var oldMinNoCross = Eval(Fresh(), 300m, 0m, empty, Mk(0.00001m, 0m, false));
            var gapSmall = Eval(Fresh(), 300m, 0m, empty, Mk(0.03m, 0.0009m, true));
            var gapSmallNoCross = Eval(Fresh(), 300m, 0m, empty, Mk(0.03m, 0.0009m, false));
            var eur = Eval(Fresh(), 300m, 0m, empty, EurUsd(0.30m));
            var ethC = Eval(Fresh(), 300m, 0m, empty, Eth(0.30m));
            var bookTiny = Eval(Fresh(), 300m, 0m, new[] { H("HB", 0.00001m, 0.000001m, true, 1m) }, Crude(0.30m));
            check(!honestCross.Threw && honestCross.D!.Admitted && honestCross.D.VolumeUnits == 10m && honestNoCross.D!.Admitted && honestNoCross.D.VolumeUnits == 10m && // Val 1C: frontier on F + R binds (10.66), the retired 0.40 factor cap gave 6
                  Refused(oldMin.D, min) && Refused(oldMinNoCross.D, min) && Refused(gapSmall.D, min) && gapSmallNoCross.D!.Admitted &&
                  !eur.Threw && eur.D!.Reason != min && !ethC.Threw && ethC.D!.Reason != min && Refused(bookTiny.D, min),
                "MAI-10 R5-M1: Evaluate honest cross admits vol 10, honest no-cross vol 10 (Val 1C; 6 under the retired factor cap); slip 1e-5 / gap 1e-6 refused (" + oldMin.D?.Reason + ", vol " + oldMin.D?.VolumeUnits +
                ") instead of oversized vol 9; cross gap 0.0009 refused; non-cross gap 0.0009 not a gap issue; EURUSD/ETHUSD honest candidates not refused for reserves; book exposure with 1e-5/1e-6 refused");

            // T10 / T11: exact boundary is admissible (strict <), just below is refused.
            // MAI-11 M-R6-1: the floor is max(0.00002*ref, 0.001*stopDistance); H stop distance = 6 -> 0.006.
            var slipBoundary = Math.Max(0.00002m * 76m, 0.001m * 6m);   // 0.006
            var bSlip = Guard(K400(), 1_000_000m, new[] { H("BS", slipBoundary) });
            var bSlipBelow = Guard(K400(), 1_000_000m, new[] { H("BS", slipBoundary - 0.0000001m) });
            var bGap = Guard(K400(), 1_000_000m, new[] { H("BG", 0.5m, 0.001m, true) });
            var bGapBelow = Guard(K400(), 1_000_000m, new[] { H("BG", 0.5m, 0.0009999m, true) });
            var mkBoundary = Math.Max(0.00002m * 72m, 0.001m * 3m * 72m * 0.0178m);
            var eSlipB = Eval(Fresh(), 300m, 0m, empty, Mk(mkBoundary, 0.01m, false));
            var eSlipBelow = Eval(Fresh(), 300m, 0m, empty, Mk(mkBoundary - 0.0000001m, 0.01m, false));
            var eGapB = Eval(Fresh(), 300m, 0m, empty, Mk(0.03m, 0.001m, true));
            var eGapBelow = Eval(Fresh(), 300m, 0m, empty, Mk(0.03m, 0.0009999m, true));
            check(bSlip.List.Count == 0 && bSlipBelow.List.SequenceEqual(new[] { "BS" }) && bGap.List.Count == 0 && bGapBelow.List.SequenceEqual(new[] { "BG" }) &&
                  eSlipB.D is not null && eSlipB.D.Reason != min && Refused(eSlipBelow.D, min) &&
                  eGapB.D is not null && eGapB.D.Reason != min && Refused(eGapBelow.D, min),
                "MAI-10 T10/T11: reserve exactly at the relative floor is accepted (slip " + slipBoundary + " at 76, gap 0.001) " + L(bSlip.List) + L(bGap.List) +
                "; just below is mandatory-close / REJECT_RESERVE_BELOW_MINIMUM " + L(bSlipBelow.List) + L(bGapBelow.List));
        }

        // ---------------- m1: Evaluate never throws on extreme edge inputs ----------------
        {
            var baseC = Crude(0.30m);
            var cases = new (string Name, CleanSlateCandidate C)[]
            {
                ("gross MinValue", baseC with { ExpectedGrossPerUnitEur = decimal.MinValue }),
                ("cost MaxValue, gross MinValue", baseC with { ExpectedGrossPerUnitEur = decimal.MinValue, ExpectedCostPerUnitEur = decimal.MaxValue }),
                ("gross MaxValue", baseC with { ExpectedGrossPerUnitEur = decimal.MaxValue }),
                ("gross MaxValue, sigma tiny", baseC with { ExpectedGrossPerUnitEur = decimal.MaxValue, SigmaCyclePerUnitEur = 0.0000000000000000000000000001m }),
                ("price MaxValue", baseC with { ReferencePrice = decimal.MaxValue }),
                ("stop MaxValue", baseC with { StopDistancePrice = decimal.MaxValue }),
                ("max volume MaxValue", baseC with { MaxVolumeUnits = decimal.MaxValue }),
                ("cv MaxValue", baseC with { EurPerUnitPerPrice = decimal.MaxValue }),
                ("margin MaxValue", baseC with { MarginPerUnitEur = decimal.MaxValue }),
            };
            var bad = new List<string>();
            foreach (var c in cases)
            {
                var r = Eval(Fresh(), 300m, 0m, empty, c.C);
                if (r.Threw) bad.Add(c.Name + " THROWS " + r.Ex);
            }
            var gmin = Eval(Fresh(), 300m, 0m, empty, baseC with { ExpectedGrossPerUnitEur = decimal.MinValue });
            // Deterministic fuzz over extreme decimals.
            var rng = new Rng(10102026);
            var pool = new[] { decimal.MinValue, decimal.MaxValue, -1m, 0m, 0.0000000000000000000000000001m, 1m, 72m, 1e14m, -1e14m };
            var thrown = 0;
            for (var i = 0; i < 20000; i++)
            {
                decimal P() => pool[(int)(rng.Uniform() * pool.Length)];
                var c = baseC with
                {
                    ReferencePrice = P(), StopDistancePrice = P(), AdverseSlippagePrice = P(), EurPerUnitPerPrice = P(), GapFractionQ99 = P(),
                    ExpectedGrossPerUnitEur = P(), ExpectedCostPerUnitEur = P(), SigmaCyclePerUnitEur = P(), MarginPerUnitEur = P(),
                    MaxVolumeUnits = P(), MinVolumeUnits = P(), VolumeStepUnits = P(), EntryCostPerUnitEur = P(), CloseCostPerUnitEur = P(),
                    CanCrossClose = rng.Uniform() < 0.5d,
                };
                if (Eval(K400(), P(), P(), new[] { H("HB", P(), P(), rng.Uniform() < 0.5d, P()) }, c).Threw) thrown++;
            }
            check(bad.Count == 0 && thrown == 0 && !gmin.Threw && gmin.D is not null && !gmin.D.Admitted,
                "MAI-10 m1: Evaluate never throws on extreme edge / price / volume inputs (ExpectedGrossPerUnitEur = decimal.MinValue -> " + gmin.D?.Reason +
                "); fuzz 20000 extreme candidates/books: " + thrown + " exceptions" + (bad.Count > 0 ? "; FAILURES: " + string.Join(" | ", bad) : ""));
        }

        // ---------------- L03: an id containing '#' is labelled with its index ----------------
        {
            var a = H("A#1", 0.5m);
            var g = Guard(K400(), -1m, new[] { a, H("A", 0.5m), H("A", 0.5m) });
            var g2 = Guard(K400(), -1m, new[] { H("B#0", 0.5m) });
            check(!g.Threw && g.List.Count == 3 && g.List.Distinct().Count() == 3 && g.List.Contains("A#1#0") && g.List.Contains("A#1") && g.List.Contains("A#2") &&
                  g2.List.SequenceEqual(new[] { "B#0#0" }),
                "MAI-10 L03: raw id 'A#1' is labelled 'A#1#0' and never collides with the synthetic duplicate label 'A#1': " + L(g.List) + " " + L(g2.List));
        }

        // ---------------- m2: huge WCL must not swallow a small WCL ----------------
        {
            // equity tiny, floor 0.0504 (peak 0.07 known). One huge valid WCL (~1e28) and one small WCL 0.13.
            var small = new CleanSlateExposure("HSMALL", "SYN", "F", "A", CleanSlateExposureKind.Held, 1m, 1m, 0.87m, 0.0001m, 1m, 0m, false, 0m, 0m, 0m, 1m);
            var wSmall = NativeContinuousRiskAllocator.WorstCaseLoss(small);
            var huge = new CleanSlateExposure("HHUGE", "SYN", "F", "A", CleanSlateExposureKind.Held, 1m, 1m, 0.5m, 0.5m, 1e28m, 0m, false, 0m, 0m, 0m, 1m);
            // MAI-11 R6-B1: Known(0.07) is now Unknown, so the same precision scenario runs on the canonical
            // peak 300 (floor 216) at equity 216.05: floor 216 <= 216.05 < 216 + small WCL (~0.1301).
            var a = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(300m, "x"));
            var g = Guard(a, 216.05m, new[] { small, huge });
            check(!g.Threw && g.List.Contains("HHUGE") && g.List.Contains("HSMALL") && a.FloorEur == 216m &&
                  216.05m >= a.FloorEur && 216.05m - wSmall < a.FloorEur,
                "MAI-10 m2: with a huge valid WCL (~1e28) the small WCL " + wSmall + " is still closed at equity 216.05 / floor " + a.FloorEur + ": " + L(g.List));
        }
    }

    /// <summary>MC-13: fixes for MAI-11 Round 6 (R6-B1 canonical peak, M-R6-1 reference/stop consistency, m-R6-2, m-R6-3, R6R14, R6M04, R6A02).</summary>
    private static void Round7AuditFixes(Action<bool, string> check)
    {
        static NativeContinuousRiskAllocator K400() => new(ReconstructedPeakState.Known(400m, "broker:anchored+reconciled"));
        static CleanSlateExposure H(string id, decimal slip, decimal gap = 0.01m, bool cross = false, decimal vol = 1m, decimal price = 76m) =>
            new(id, "SpotBrent", "ENERGY", "A", CleanSlateExposureKind.Held, vol, price, price - 6m, slip, 0.92m, gap, cross, 0.01m, 0m, 7.6m, price);
        static (bool Threw, string Ex, IReadOnlyList<string> List) Guard(NativeContinuousRiskAllocator a, decimal eq, IReadOnlyList<CleanSlateExposure> book)
        {
            try { return (false, "", a.FloorGuard(eq, book)); }
            catch (Exception ex) { return (true, ex.GetType().Name, Array.Empty<string>()); }
        }
        static (bool Threw, string Ex, CleanSlateDecision? D) Eval(NativeContinuousRiskAllocator a, decimal eq, decimal margin,
            IReadOnlyList<CleanSlateExposure> book, CleanSlateCandidate c)
        {
            try { return (false, "", a.Evaluate(eq, margin, book, c)); }
            catch (Exception ex) { return (true, ex.GetType().Name, null); }
        }
        static string L(IEnumerable<string> l) => "[" + string.Join(",", l) + "]";
        static bool Refused(CleanSlateDecision? d, string reason) => d is not null && !d.Admitted && d.VolumeUnits == 0m && d.Reason == reason;
        var empty = Array.Empty<CleanSlateExposure>();
        var inv = NativeContinuousRiskAllocator.RejectInvalidCandidate;
        var min = NativeContinuousRiskAllocator.RejectReserveBelowMinimum;
        var unbounded = NativeContinuousRiskAllocator.RejectPeakUnboundedFailClosed;
        const decimal Eps = 0.0000000000000000000000000001m;

        // ---------------- R6-B1: canonical 300 EUR on every peak constructor ----------------
        {
            var knownBad = new[] { 50m, 250m, 299.99m, 299.9999999999999999999999999m, Eps };
            var knownBadUnknown = knownBad.Count(p => !ReconstructedPeakState.Known(p, "x").IsKnown);
            var k300 = ReconstructedPeakState.Known(300m, "x");
            var k400 = ReconstructedPeakState.Known(400m, "x");
            var histBad = new[]
            {
                new[] { 50m }, new[] { 50m, 60m, 55m }, new[] { 280m, 290m }, new[] { 299.99m, 400m }, new[] { 300.01m, 400m }, new[] { 250m, 300m },
            };
            var histBadUnknown = histBad.Count(h => !ReconstructedPeakState.FromEquityHistory(h, true, true, "x").IsKnown);
            var hOk = ReconstructedPeakState.FromEquityHistory(new[] { 300m, 280m, 350m }, true, true, "x");
            var dKnown50 = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(50m, "x")).Evaluate(50m, 0m, empty, Crude(0.30m));
            var dHist50 = new NativeContinuousRiskAllocator(ReconstructedPeakState.FromEquityHistory(new[] { 50m }, true, true, "x")).Evaluate(50m, 0m, empty, Crude(0.30m));
            var dHist280 = new NativeContinuousRiskAllocator(ReconstructedPeakState.FromEquityHistory(new[] { 280m, 290m }, true, true, "x")).Evaluate(290m, 0m, empty, Crude(0.30m));
            var gHist50 = new NativeContinuousRiskAllocator(ReconstructedPeakState.FromEquityHistory(new[] { 50m }, true, true, "x")).FloorGuard(50m, new[] { H("HB", 0.5m) });
            check(knownBadUnknown == knownBad.Length && k300.IsKnown && k300.PeakEquityEur == 300m && k400.IsKnown && k400.PeakEquityEur == 400m &&
                  histBadUnknown == histBad.Length && hOk.IsKnown && hOk.PeakEquityEur == 350m &&
                  Refused(dKnown50, unbounded) && Refused(dHist50, unbounded) && Refused(dHist280, unbounded) && gHist50.SequenceEqual(new[] { "HB" }),
                "MAI-11 R6-B1: Known(peak < 300) Unknown (" + knownBadUnknown + "/" + knownBad.Length + "), FromEquityHistory with first mark != 300 Unknown (" +
                histBadUnknown + "/" + histBad.Length + "); Known(300)/Known(400)/[300,280,350] Known; Evaluate REJECT_PEAK_UNBOUNDED_FAIL_CLOSED, FloorGuard closes whole book");
        }

        // ---------------- M-R6-1: forged reference price vs stop distance ----------------
        {
            var crude = Crude(0.30m);
            var forgedShort = crude with { Direction = -1, ReferencePrice = Eps, AdverseSlippagePrice = Eps };
            var forgedShort2 = crude with { Direction = -1, ReferencePrice = 0.01m, AdverseSlippagePrice = 0.000001m };
            var forgedLong = crude with { ReferencePrice = Eps, AdverseSlippagePrice = Eps };
            var ethShort = Eth(0.30m) with { Direction = -1, ReferencePrice = 1m };
            var e1 = Eval(Fresh(), 300m, 0m, empty, forgedShort);
            var e2 = Eval(Fresh(), 300m, 0m, empty, forgedShort2);
            var e3 = Eval(Fresh(), 300m, 0m, empty, forgedLong);
            var e4 = Eval(Fresh(), 300m, 0m, empty, ethShort);
            var half = Eval(Fresh(), 300m, 0m, empty, crude with { StopDistancePrice = 36m });
            var overHalf = Eval(Fresh(), 300m, 0m, empty, crude with { StopDistancePrice = 36.0000001m });
            // slippage below 0.1% of the stop distance although above 0.2 bp of price.
            var eWide = Eval(Fresh(), 300m, 0m, empty, crude with { StopDistancePrice = 30m, AdverseSlippagePrice = 0.02m });
            var eWideOk = Eval(Fresh(), 300m, 0m, empty, crude with { StopDistancePrice = 30m, AdverseSlippagePrice = 0.03m });
            check(!e1.Threw && Refused(e1.D, inv) && Refused(e2.D, inv) && Refused(e3.D, inv) && Refused(e4.D, inv) &&
                  half.D is not null && half.D.Reason != inv && Refused(overHalf.D, inv) && Refused(eWide.D, min) && eWideOk.D!.Admitted,
                "MAI-11 M-R6-1: forged reference price (short ref 1e-28 slip 1e-28 -> " + e1.D?.Reason + ", ref 0.01 -> " + e2.D?.Reason + ", long -> " + e3.D?.Reason +
                ", ETH short ref 1 -> " + e4.D?.Reason + ") refused; stop/ref = 0.5 accepted (" + half.D?.Reason + "), > 0.5 refused; slip 0.02 < 0.001*stop 30 refused (" + eWide.D?.Reason + "), 0.03 admitted");

            var heldForged = H("HF", 0.5m) with { ReferencePrice = 72m, StopPrice = 1e-20m };
            var shortForged = H("HS", Eps) with { ReferencePrice = Eps, StopPrice = 3.85m };
            var heldEq = H("HE", 0.5m) with { StopPrice = 76m };
            var g1 = Guard(K400(), 1_000_000m, new[] { heldForged });
            var g2 = Guard(K400(), 1_000_000m, new[] { shortForged });
            var g3 = Guard(K400(), 1_000_000m, new[] { heldEq });
            var b1 = Eval(Fresh(), 300m, 0m, new[] { heldForged }, crude);
            check(g1.List.SequenceEqual(new[] { "HF" }) && g2.List.SequenceEqual(new[] { "HS" }) && g3.List.SequenceEqual(new[] { "HE" }) &&
                  !b1.Threw && b1.D is not null && !b1.D.Admitted,
                "MAI-11 M-R6-1: book exposures with stop distance >= reference price or stop/ref > 0.5 are mandatory-close " + L(g1.List) + L(g2.List) + L(g3.List) +
                " and block admission in Evaluate (" + b1.D?.Reason + ")");

            var fx = H("FX", 0.00003m, 0.002m, true, 1000m, 1.08m) with { Symbol = "EURUSD", EurPerUnitPerPrice = 0.925926m, StopPrice = 1.07m };
            var eth = H("ETH", 1.0m, 0.02m, true, 0.01m, 2300m) with { Symbol = "ETHUSD" };
            var oil = H("OIL", 0.03m, 0.01m, true, 1m, 72m) with { Symbol = "SpotCrude" };
            var gh = Guard(K400(), 1_000_000m, new[] { fx, eth, oil });
            var eh = Eval(Fresh(), 300m, 0m, empty, EurUsd(0.30m) with { StopDistancePrice = 0.01m });
            check(gh.List.Count == 0 && !eh.Threw && eh.D is not null && eh.D.Reason != min && eh.D.Reason != inv,
                "MAI-11 M-R6-1: honest reserves kept under the stop-relative slippage floor (EURUSD 3e-5 @1.08 stop 0.01, ETHUSD 1.0 @2300, SpotCrude 0.03 @72) " + L(gh.List) + "; EURUSD candidate " + eh.D?.Reason);
        }

        // ---------------- m-R6-2: zero slippage at a tiny reference price ----------------
        {
            var tiny = new CleanSlateExposure("HZ", "SYN", "F", "A", CleanSlateExposureKind.Held, 1m, 1e-25m, 0.5e-25m, 0m, 1m, 0m, false, 0m, 0m, 0m, 1e-25m);
            var tinyNeg = tiny with { Id = "HN", AdverseSlippagePrice = -1m };
            var gz = Guard(K400(), 1_000_000m, new[] { tiny });
            var gn = Guard(K400(), 1_000_000m, new[] { tinyNeg });
            check(!gz.Threw && gz.List.SequenceEqual(new[] { "HZ" }) && gn.List.SequenceEqual(new[] { "HN" }),
                "MAI-11 m-R6-2: slippage 0 (or negative) at reference price 1e-25 is a missing reserve -> mandatory-close " + L(gz.List) + L(gn.List));
        }

        // ---------------- m-R6-3: degenerate volume step ----------------
        {
            var crude = Crude(0.30m);
            var steps = new[] { Eps, 1e-28m, 1e-20m, 0.9e-18m };
            var refused = 0; var threw = 0;
            foreach (var st in steps)
            {
                var r = Eval(Fresh(), 300m, 0m, empty, crude with { MinVolumeUnits = st, VolumeStepUnits = st });
                if (r.Threw) threw++;
                else if (Refused(r.D, inv)) refused++;
            }
            var okStep = Eval(Fresh(), 300m, 0m, empty, crude with { MinVolumeUnits = 1e-18m, VolumeStepUnits = 1e-18m });
            var rng = new Rng(6112026);
            var fuzzThrown = 0;
            for (var i = 0; i < 20000; i++)
            {
                var st = rng.Uniform() < 0.5d ? 1e-28m : Eps;
                var eq = 290m + (decimal)rng.Uniform() * 120m;
                var c = crude with { MinVolumeUnits = st, VolumeStepUnits = st, StopDistancePrice = crude.StopDistancePrice * (0.5m + (decimal)rng.Uniform()) };
                if (Eval(K400(), eq, 0m, empty, c).Threw) fuzzThrown++;
            }
            check(refused == steps.Length && threw == 0 && okStep.D is not null && okStep.D.Reason != inv && fuzzThrown == 0,
                "MAI-11 m-R6-3: volume step below 1e-18 refused REJECT_INVALID_CANDIDATE (" + refused + "/" + steps.Length + ", throws " + threw + "); step 1e-18 accepted (" + okStep.D?.Reason +
                "); fuzz 20000 degenerate-step candidates: " + fuzzThrown + " exceptions");
        }

        // ---------------- R6R14: exact gap-floor boundary in ContinuousRiskConfig.Validate ----------------
        {
            var exactOk = true; var belowThrows = false; var belowThrows2 = false;
            try { ContinuousRiskConfig.Create(0.00002m, 0.001m).Validate(); new ContinuousRiskConfig { MinGapReserveFraction = 0.001m }.Validate(); }
            catch (ArgumentException) { exactOk = false; }
            try { ContinuousRiskConfig.Create(0.00002m, 0.0009999999999999999999999999m); } catch (ArgumentException) { belowThrows = true; }
            try { new ContinuousRiskConfig { MinGapReserveFraction = 0.0009999999999999999999999999m }.Validate(); } catch (ArgumentException) { belowThrows2 = true; }
            var slipExact = true; var slipBelow = false;
            try { ContinuousRiskConfig.Create(0.00002m, 0.001m); } catch (ArgumentException) { slipExact = false; }
            try { ContinuousRiskConfig.Create(0.0000199999999999999999999999m, 0.001m); } catch (ArgumentException) { slipBelow = true; }
            check(exactOk && belowThrows && belowThrows2 && slipExact && slipBelow,
                "MAI-11 R6R14: Validate accepts MinGapReserveFraction exactly 0.001 and rejects 0.0009999999999999999999999999 (Create and Validate); slip fraction 0.00002 accepted, just below rejected");
        }

        // ---------------- R6M04: saturation inside the recomputed remaining sum ----------------
        {
            var target = decimal.MaxValue * 0.6m;
            var h1 = new CleanSlateExposure("R1", "SYN", "F", "A", CleanSlateExposureKind.Held, 1m, 1m, 0.5m, 0.5m, target, 0m, false, 0m, 0m, 0m, 1m);
            var h2 = h1 with { Id = "R2" };
            var h3 = h1 with { Id = "R3" };
            var w = NativeContinuousRiskAllocator.WorstCaseLoss(h1);
            // equity 1,000,000 >= floor 288, so a recompute that wrongly turns the saturated sum into 0 would stop
            // after the first closure; the correct saturated sum (~1.2*MaxValue remaining) keeps closing all three.
            var g = Guard(K400(), 1_000_000m, new[] { h1, h2, h3 });
            var gPeak = Guard(K400(), 400m, new[] { h3, h1, h2 });
            check(w > decimal.MaxValue / 2m && w < decimal.MaxValue && w > decimal.MaxValue - w && !g.Threw &&
                  g.List.Count == 3 && new[] { "R1", "R2", "R3" }.All(g.List.Contains) && !gPeak.Threw && gPeak.List.Count == 3,
                "MAI-11 R6M04: three WCLs of " + (w / decimal.MaxValue).ToString("0.000") + "*MaxValue: initial and recomputed remaining sums saturate and all three are closed (equity 1,000,000 -> " +
                L(g.List) + "; equity 400 -> " + L(gPeak.List) + ")");
        }

        // ---------------- MAI-12 B-R7-1: anchored / reconciled flags of FromEquityHistory starting at 300 ----------------
        {
            // [300,350] starts at the canonical 300, so the first-mark rule cannot mask the flags: only the flag itself
            // makes the state Unknown. If a flag were ignored, the truncated window would be Known(350), floor 252.
            var unanchored300 = ReconstructedPeakState.FromEquityHistory(new[] { 300m, 350m }, historyAnchoredAtAccountOpen: false, balanceReconciled: true, "test");
            var dUnanchored300 = new NativeContinuousRiskAllocator(unanchored300).Evaluate(350m, 0m, empty, Crude(0.30m));
            var gUnanchored300 = new NativeContinuousRiskAllocator(unanchored300).FloorGuard(350m, new[] { H("HB", 0.5m) });
            check(!unanchored300.IsKnown && Refused(dUnanchored300, unbounded) && gUnanchored300.SequenceEqual(new[] { "HB" }),
                "MAI-12 B-R7-1 (B01): FromEquityHistory([300,350], anchored:false, reconciled:true) is Unknown -> REJECT_PEAK_UNBOUNDED_FAIL_CLOSED, FloorGuard closes whole book (known=" +
                unanchored300.IsKnown + ", peak=" + unanchored300.PeakEquityEur + ")");

            var unreconciled300 = ReconstructedPeakState.FromEquityHistory(new[] { 300m, 350m }, historyAnchoredAtAccountOpen: true, balanceReconciled: false, "test");
            var dUnreconciled300 = new NativeContinuousRiskAllocator(unreconciled300).Evaluate(350m, 0m, empty, Crude(0.30m));
            var gUnreconciled300 = new NativeContinuousRiskAllocator(unreconciled300).FloorGuard(350m, new[] { H("HB", 0.5m) });
            var ok300 = ReconstructedPeakState.FromEquityHistory(new[] { 300m, 350m }, historyAnchoredAtAccountOpen: true, balanceReconciled: true, "test");
            check(!unreconciled300.IsKnown && Refused(dUnreconciled300, unbounded) && gUnreconciled300.SequenceEqual(new[] { "HB" }) &&
                  ok300.IsKnown && ok300.PeakEquityEur == 350m,
                "MAI-12 B-R7-1 (B02): FromEquityHistory([300,350], anchored:true, reconciled:false) is Unknown -> REJECT_PEAK_UNBOUNDED_FAIL_CLOSED, FloorGuard closes whole book (known=" +
                unreconciled300.IsKnown + ", peak=" + unreconciled300.PeakEquityEur + "); anchored+reconciled [300,350] stays Known(350)");
        }

        // ---------------- MAI-12 B-R7-1: slippage inside the FloorGuard WCL ----------------
        {
            // 20 u SpotBrent @76, stop 70, slip 0.5, gap 1% (cross), close 0.01: WCL with slippage 133.594, without 124.394.
            // eq = peak: floor 0.72*eq. At 444.27 the room is 124.3956 >= 124.394 (no-slip mutant keeps) but < 133.594 -> close.
            var w20 = H("H", 0.5m, 0.01m, true, 20m);
            var wcl20 = NativeContinuousRiskAllocator.WorstCaseLoss(w20);
            var results = new List<(decimal Eq, string Got)>();
            foreach (var eq in new[] { 444.26m, 444.27m, 444.28m })
            {
                var al = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(eq, "broker:anchored+reconciled"));
                var g = Guard(al, eq, new[] { w20 });
                results.Add((eq, g.Threw ? "THREW " + g.Ex : L(g.List)));
            }
            check(wcl20 == 133.594m && results.All(r => r.Got == "[H]"),
                "MAI-12 B-R7-1 (N09): 20 units @76 slip 0.5 gap 1% (WCL " + wcl20 + ", without slippage 124.394) at eq = peak 444.26 / 444.27 / 444.28 -> mandatory close decided by slippage: " +
                string.Join(" ", results.Select(r => r.Eq + "->" + r.Got)) + " (at 444.27/444.28 a FloorGuard WCL without slippage would keep the position open)");
        }

        // ---------------- R6A02: strict allowlist of the public surface ----------------
        {
            const System.Reflection.BindingFlags Pub = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance |
                                                       System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly;
            var allocAllowed = new HashSet<string>(StringComparer.Ordinal)
            {
                "get_Config", "get_PeakKnown", "get_PeakProvenance", "get_PeakEquityEur", "get_FloorEur",
                "ObserveEquity", "WorstCaseLoss", "WorstCaseLossPerUnit", "ToPendingExposure", "Evaluate", "FloorGuard",
                // Wave 1A (E258 / D1 / E461): pure static single-authority functions (no state, no setter) that every
                // other component must call instead of re-deriving floor / WCL / margin budget locally.
                "HardDrawdownFloorEur", "AdmissionFloorEur", "AdmissionRiskHeadroomEur", "OperationalFreeMarginEur",
                // Wave 1A audit remediation (B1 / m2 / m4): single-authority entry points
                "ValidatedEffectiveWorstCaseLossEur", "CandidateWorstCaseLossEur", "ActiveManagementBudgetEur",
                // Val 1C (R3 v3 §6B): re-entry reserve R and the frontier with the F + R ruin barrier (pure static, single authority)
                "ReentryReserveEur", "FrontierVolumeUnits",
                "WorstCaseLossEur", "EffectiveWorstCaseLossEur",
            };
            var peakAllowed = new HashSet<string>(StringComparer.Ordinal)
            {
                "get_IsKnown", "get_PeakEquityEur", "get_Provenance", "Unknown", "FreshAccount", "Known", "FromEquityHistory",
                "ToString", "op_Inequality", "op_Equality", "GetHashCode", "Equals", "<Clone>$",
            };
            static string[] Surface(Type t, System.Reflection.BindingFlags f) =>
                t.GetMethods(f).Select(m => m.Name)
                 // (decimal constants are emitted as public static readonly fields: IsInitOnly; only writable fields count)
                 .Concat(t.GetProperties(f).Where(p => p.SetMethod is { IsPublic: true }).Select(p => "set_" + p.Name))
                 .Concat(t.GetFields(f).Where(x => !x.IsLiteral && !x.IsInitOnly).Select(x => "field_" + x.Name))
                 .Concat(t.GetEvents(f).Select(x => "event_" + x.Name))
                 .ToArray();
            var allocSurface = Surface(typeof(NativeContinuousRiskAllocator), Pub);

            // MAI-12 m-R7-2: the same strict allowlist for INTERNAL members (assembly / protected-internal), which
            // Mxm.Replay / Mxm.PathResearch / Mxm.Checks can reach through InternalsVisibleTo (e.g. an internal Rebase).
            const System.Reflection.BindingFlags All = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                                                       System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static |
                                                       System.Reflection.BindingFlags.DeclaredOnly;
            static bool InternalAccess(System.Reflection.MethodAttributes a)
            {
                var acc = a & System.Reflection.MethodAttributes.MemberAccessMask;
                return acc == System.Reflection.MethodAttributes.Assembly || acc == System.Reflection.MethodAttributes.FamORAssem;
            }
            static bool InternalField(System.Reflection.FieldAttributes a)
            {
                var acc = a & System.Reflection.FieldAttributes.FieldAccessMask;
                return acc == System.Reflection.FieldAttributes.Assembly || acc == System.Reflection.FieldAttributes.FamORAssem;
            }
            static string[] InternalSurface(Type t) =>
                t.GetMethods(All).Where(m => InternalAccess(m.Attributes)).Select(m => NormInternal(m.Name))
                 .Concat(t.GetProperties(All).Where(p => (p.GetMethod is { } g && InternalAccess(g.Attributes)) ||
                                                         (p.SetMethod is { } st && InternalAccess(st.Attributes))).Select(p => "prop_" + p.Name))
                 .Concat(t.GetFields(All).Where(x => InternalField(x.Attributes)).Select(x => "field_" + x.Name))
                 .Concat(t.GetEvents(All).Where(x => x.AddMethod is { } ad && InternalAccess(ad.Attributes)).Select(x => "event_" + x.Name))
                 .Concat(t.GetConstructors(All).Where(c => InternalAccess(c.Attributes)).Select(c => "ctor"))
                 .ToArray();
            // Compiler-generated local functions of FloorGuard (static lambdas are emitted as internal methods). Their
            // "|N_M" suffix is a compiler ordinal that shifts when unrelated members are added, so it is normalised away;
            // a non-compiler-generated internal member can never start with '<' (not a valid C# identifier).
            static string NormInternal(string n)
            {
                var bar = n.StartsWith('<') ? n.LastIndexOf('|') : -1;
                return bar > 0 ? n[..bar] : n;
            }
            var allocInternalAllowed = new HashSet<string>(StringComparer.Ordinal)
            {
                "<FloorGuard>g__KindRank", "<FloorGuard>g__SortId", "<FloorGuard>g__Label", "<FloorGuard>g__Compliant",
            };
            var peakInternalAllowed = new HashSet<string>(StringComparer.Ordinal);
            var allocInternal = InternalSurface(typeof(NativeContinuousRiskAllocator));
            var peakInternal = InternalSurface(typeof(ReconstructedPeakState));
            var allocInternalExtra = allocInternal.Where(n => !allocInternalAllowed.Contains(n)).Distinct().ToArray();
            var peakInternalExtra = peakInternal.Where(n => !peakInternalAllowed.Contains(n)).Distinct().ToArray();
            var allocInternalMissing = allocInternalAllowed.Where(n => !allocInternal.Contains(n)).ToArray();
            var peakSurface = Surface(typeof(ReconstructedPeakState), Pub);
            var allocExtra = allocSurface.Where(n => !allocAllowed.Contains(n)).Distinct().ToArray();
            var peakExtra = peakSurface.Where(n => !peakAllowed.Contains(n)).Distinct().ToArray();
            var allocMissing = allocAllowed.Where(n => !allocSurface.Contains(n)).ToArray();
            var peakMissing = peakAllowed.Where(n => !peakSurface.Contains(n)).ToArray();
            var allocCtors = typeof(NativeContinuousRiskAllocator).GetConstructors(Pub).Length;
            var peakPublicCtors = typeof(ReconstructedPeakState).GetConstructors(Pub).Length;
            check(allocExtra.Length == 0 && peakExtra.Length == 0 && allocMissing.Length == 0 && peakMissing.Length == 0 && allocCtors == 1 && peakPublicCtors == 0 &&
                  allocInternalExtra.Length == 0 && peakInternalExtra.Length == 0 && allocInternalMissing.Length == 0,
                "MAI-11 R6A02: public surface allowlist - NativeContinuousRiskAllocator exactly {" + string.Join(",", allocAllowed.OrderBy(x => x, StringComparer.Ordinal)) +
                "} + 1 ctor; ReconstructedPeakState exactly {" + string.Join(",", peakAllowed.OrderBy(x => x, StringComparer.Ordinal)) + "} + 0 public ctors; no public setter/field/event" +
                (allocExtra.Length + peakExtra.Length > 0 ? "; UNEXPECTED: " + string.Join(",", allocExtra.Concat(peakExtra)) : "") +
                "; MAI-12 m-R7-2: internal (assembly/protected-internal) members allowlisted - allocator {" + string.Join(",", allocInternalAllowed.OrderBy(x => x, StringComparer.Ordinal)) + "}, peak {}" +
                (allocInternalExtra.Length + peakInternalExtra.Length > 0 ? "; UNEXPECTED INTERNAL: " + string.Join(",", allocInternalExtra.Concat(peakInternalExtra)) : "") +
                (allocInternalMissing.Length > 0 ? "; MISSING INTERNAL: " + string.Join(",", allocInternalMissing) : ""));
        }
    }

    /// <summary>MAI-19 &amp; MQR-4 retrospective adversarial audit remediation witnesses (W1, W2-1..5, peak-lag, zero-lookahead).</summary>
    private static void RetrospectiveAuditMai19Fixes(Action<bool, string> check)
    {
        var empty = Array.Empty<CleanSlateExposure>();

        // ---------------- DEFECT-1 BLOCKER (Witness W1): flat target y=0 never collapses vHat to 0 ----------------
        {
            var eng = new MhTsrEngine();
            var eur = Path(701, 450, 1.08d, 0.002d, 0.04d);
            var gbp = Path(702, 130, 1.27d, 0.002d, 0.01d);
            // Make bar j=124 exactly equal to j=120 so the first H=4 target for GBPUSD is flat (y == 0).
            gbp[124] = gbp[120];
            MhTsrSignal? sig123 = null, sig124 = null;
            int maturedAt124 = -1;
            for (var i = 0; i < 300; i++)
                eng.OnBarClosed("EURUSD", "FX", new MhTsrBar(Base + i * Hour, (decimal)eur[i]), 2d);
            for (var j = 0; j <= 125; j++)
            {
                var ts = Base + (300 + j) * Hour;
                var sigs = eng.OnTimestampClosed(ts, new[]
                {
                    new MhTsrSymbolBar("EURUSD", "FX", new MhTsrBar(ts, (decimal)eur[300 + j]), 2d),
                    new MhTsrSymbolBar("GBPUSD", "FX", new MhTsrBar(ts, (decimal)gbp[j]), 2d),
                });
                var g4 = sigs.FirstOrDefault(s => s.Symbol == "GBPUSD" && s.Horizon == 4);
                if (j == 123) sig123 = g4;
                if (j == 124) { sig124 = g4; maturedAt124 = eng.MaturedTargets("GBPUSD", 4); }
            }
            check(sig123 is not null && sig124 is not null &&
                  sig123.VarianceHat > 0.05d && sig124.VarianceHat > 0.5d * sig123.VarianceHat && double.IsFinite(sig124.VarianceHat) &&
                  sig124.ScoreLowerBound < 0d && maturedAt124 == 1,
                $"MAI-19 W1 (DEFECT-1): flat first target y=0 on GBPUSD keeps vHat bounded away from 0 (j=123 vHat={sig123?.VarianceHat:F4}, j=124 vHat={sig124?.VarianceHat:F4}, scoreLB={sig124?.ScoreLowerBound:F4})");
        }

        // ---------------- RISK-2 BLOCKER (Witnesses W2-1..W2-5): realistic gaps & M-R7-1 strictly < 30% DD ----------------
        {
            // W2-1: XAUUSD (300 EUR, stop 0.5%, GapFloor 0.4% declared, 3% gap) -> DD strictly < 30%
            var xauCand = new CleanSlateCandidate("XAUUSD", "METAL", "MH-TSR", 1, 2600m, 13m, 1.3m, 0.92m, 0.004m, true,
                0.05m, 0.05m, 40m, 1m, 10m, 120m, 0.01m, 0.01m, 100m, 0.20d, 2600m);
            var dXau = Fresh().Evaluate(300m, 0m, empty, xauCand);
            var xauGapLoss = dXau.VolumeUnits * 2600m * 0.03m * 0.92m + dXau.VolumeUnits * 0.10m;
            var xauDd = xauGapLoss / 300m;
            check(xauDd < 0.30m,
                $"MAI-19 W2-1 (XAUUSD 3% gap): admitted={dXau.Admitted} vol={dXau.VolumeUnits} loss={xauGapLoss:F2} EUR -> DD={xauDd:P2} < 30%");

            // W2-2: ETHUSD (300 EUR, stop 0.5%, CanCrossClose=false, 3% flash gap) -> DD strictly < 30%
            var ethFlash = new CleanSlateCandidate("ETHUSD", "CRYPTO", "MH-TSR", 1, 3000m, 15m, 1.5m, 0.92m, 0m, false,
                0.05m, 0.05m, 50m, 1m, 12m, 100m, 0.01m, 0.01m, 100m, 0.20d, 3000m);
            var dEthFlash = Fresh().Evaluate(300m, 0m, empty, ethFlash);
            var ethFlashLoss = dEthFlash.VolumeUnits * 3000m * 0.03m * 0.92m + dEthFlash.VolumeUnits * 0.10m;
            var ethFlashDd = ethFlashLoss / 300m;
            check(ethFlashDd < 0.30m,
                $"MAI-19 W2-2 (ETHUSD 3% flash gap with CanCrossClose=false): admitted={dEthFlash.Admitted} vol={dEthFlash.VolumeUnits} loss={ethFlashLoss:F2} EUR -> DD={ethFlashDd:P2} < 30%");

            // W2-3: ETHUSD (300 EUR, stop 1%, GapFractionQ99=0.1%, 5% gap) -> DD strictly < 30%
            var eth5 = new CleanSlateCandidate("ETHUSD", "CRYPTO", "MH-TSR", 1, 3000m, 30m, 1.5m, 0.92m, 0.001m, true,
                0.05m, 0.05m, 80m, 1m, 15m, 100m, 0.01m, 0.01m, 100m, 0.20d, 3000m);
            var dEth5 = Fresh().Evaluate(300m, 0m, empty, eth5);
            var eth5Loss = dEth5.VolumeUnits * 3000m * 0.05m * 0.92m + dEth5.VolumeUnits * 0.10m;
            var eth5Dd = eth5Loss / 300m;
            check(eth5Dd < 0.30m,
                $"MAI-19 W2-3 (ETHUSD 5% gap with 0.1% declared gap): admitted={dEth5.Admitted} vol={dEth5.VolumeUnits} loss={eth5Loss:F2} EUR -> DD={eth5Dd:P2} < 30%");

            // W2-4: 3 simultaneous positions (EURUSD + XAUUSD + US500) hit by correlated 2% macro gap -> combined DD strictly < 30%
            var allocMulti = Fresh();
            var book = new List<CleanSlateExposure>();
            decimal usedM = 0m;
            var eurC = new CleanSlateCandidate("EURUSD", "USD", "MH-TSR", 1, 1.08m, 0.0054m, 0.0005m, 0.925926m, 0.002m, true,
                0.00003m, 0.00003m, 0.02m, 0.0002m, 0.003m, 0.033m, 1000m, 1000m, 100000m, 0.25d, 1.08m);
            var us500C = new CleanSlateCandidate("US500", "INDEX_EU_US", "MH-TSR", 1, 5800m, 29m, 2.9m, 0.92m, 0.005m, true,
                0.05m, 0.05m, 90m, 1m, 20m, 250m, 0.01m, 0.01m, 100m, 0.25d, 5800m);
            decimal corrLoss = 0m;
            foreach (var (c, gapPct) in new[] { (eurC, 0.02m), (xauCand, 0.02m), (us500C, 0.02m) })
            {
                var d = allocMulti.Evaluate(300m, usedM, book, c);
                if (d.Admitted && d.VolumeUnits > 0m)
                {
                    book.Add(NativeContinuousRiskAllocator.ToPendingExposure(c, d.VolumeUnits, "M-" + c.Symbol));
                    corrLoss += d.VolumeUnits * c.ReferencePrice * gapPct * c.EurPerUnitPerPrice + d.VolumeUnits * (c.EntryCostPerUnitEur + c.CloseCostPerUnitEur);
                }
            }
            var corrDd = corrLoss / 300m;
            check(corrDd < 0.30m,
                $"MAI-19 W2-4 (3-position EURUSD+XAUUSD+US500 correlated 2% macro gap): open={book.Count} totalLoss={corrLoss:F2} EUR -> DD={corrDd:P2} < 30%");

            // W2-5: Vector M-R7-1 (spoofed ReferencePrice=500 vs ObservedMarketPrice=3000 on ETHUSD) -> REJECT_REFERENCE_PRICE_DEVIATION + FloorGuard mandatory-close
            var spoof = eth5 with { ReferencePrice = 500m, ObservedMarketPrice = 3000m };
            var dSpoof = Fresh().Evaluate(300m, 0m, empty, spoof);
            var spoofExp = new CleanSlateExposure("H-SPOOF", "ETHUSD", "CRYPTO", "MH-TSR", CleanSlateExposureKind.Held, 0.1m,
                500m, 470m, 1.5m, 0.92m, 0.05m, true, 0.05m, 0m, 10m, 3000m);
            var fgSpoof = Fresh().FloorGuard(1000m, new[] { spoofExp });
            check(!dSpoof.Admitted && dSpoof.Reason == NativeContinuousRiskAllocator.RejectReferencePriceDeviation &&
                  fgSpoof.SequenceEqual(new[] { "H-SPOOF" }),
                $"MAI-19 W2-5 (M-R7-1 spoofed ReferencePrice 500 vs 3000): eval={dSpoof.Reason}, floorGuard=[{string.Join(",", fgSpoof)}]");
        }

        // ---------------- MQR-4 P0: Allocator HWM peak lag (0 open positions / intra-bar high) ----------------
        {
            var al = Fresh();
            al.ObserveEquity(380m); // peak reached while 0 positions open or intra-bar M5 high
            var expectedFloor = 0.72m * 380m; // 273.60 EUR (vs stale 216 EUR if peak lagged at 300)
            var dAt273 = al.Evaluate(273m, 0m, empty, Crude(0.30m));
            check(al.PeakEquityEur == 380m && al.FloorEur == expectedFloor &&
                  !dAt273.Admitted && dAt273.Reason == "REJECT_EQUITY_AT_OR_BELOW_FLOOR",
                $"MQR-4 P0 (peak lag): ObserveEquity(380) raises FloorEur to {al.FloorEur:F2} (not 216), rejecting admission at 273 EUR");
        }

        // ---------------- DEFECT-3: Zero future-price lookahead in multi-candidate Pending book ----------------
        {
            var al = Fresh();
            var c1 = Crude(0.30m, factor: "F1");
            var c2 = Crude(0.30m, factor: "F2");
            var d1 = al.Evaluate(300m, 0m, empty, c1);
            var pendingBook = new[] { NativeContinuousRiskAllocator.ToPendingExposure(c1, d1.VolumeUnits, "P1") };
            var d2 = al.Evaluate(300m, 0m, pendingBook, c2);
            check(d1.Admitted && d2.Admitted && d2.EquityEur == 300m && d2.HeldPendingWorstCaseEur == d1.WorstCaseNewEur,
                $"MAI-19 DEFECT-3 (multi-candidate Pending book): Candidate 2 sees exact current equity 300 EUR and Candidate 1 Pending WCL ({d2.HeldPendingWorstCaseEur:F2} EUR) with zero future fill price leak");
        }

        // ---------------- MAI-20 R1-B1: fail-closed asset-class / unknown gap floors, flash-gap for ALL classes ----------------
        {
            // Loss model of the auditor witnesses: gap loss on notional (+ small round-trip costs), DD vs 300 EUR peak.
            static decimal LossDd(CleanSlateDecision d, CleanSlateCandidate c, decimal gap)
            {
                if (!d.Admitted) return 0m;
                var loss = d.VolumeUnits * c.ReferencePrice * gap * c.EurPerUnitPerPrice + d.VolumeUnits * (c.EntryCostPerUnitEur + c.CloseCostPerUnitEur);
                return loss / 300m;
            }
            var crude6a = new CleanSlateCandidate("SpotCrude", "ENERGY", "MH-TSR", 1, 72m, 0.36m, 0.03m, 0.92m, 0.005m, true,
                0.01m, 0.01m, 400m, 0.02m, 1.2m, 0m, 0.0001m, 0.0001m, 100000m, 0.20d, 72m);
            var us100 = new CleanSlateCandidate("US100", "TECH", "MH-TSR", 1, 21000m, 105m, 10m, 0.92m, 0.005m, true,
                0.5m, 0.5m, 60000m, 1m, 150m, 0m, 0.0001m, 0.0001m, 1000m, 0.20d, 21000m);
            var sol = new CleanSlateCandidate("SOLUSD", "ALT", "MH-TSR", 1, 200m, 1m, 0.1m, 0.92m, 0m, false,
                0.01m, 0.01m, 2000m, 0.02m, 4m, 0m, 0.0001m, 0.0001m, 100000m, 0.20d, 200m);
            var xauNoCross = new CleanSlateCandidate("XAUUSD", "METAL", "MH-TSR", 1, 2600m, 13m, 1.3m, 0.92m, 0m, false,
                0.05m, 0.05m, 4000m, 1m, 10m, 0m, 0.0001m, 0.0001m, 100m, 0.20d, 2600m);
            var unknown = new CleanSlateCandidate("ZZZ", "OTHER", "MH-TSR", 1, 100m, 0.5m, 0.05m, 0.92m, 0.001m, true,
                0.01m, 0.01m, 1000m, 0.02m, 2m, 0m, 0.0001m, 0.0001m, 100000m, 0.20d, 100m);
            var d6a = Fresh().Evaluate(300m, 0m, empty, crude6a);
            var d6b = Fresh().Evaluate(300m, 0m, empty, us100);
            var d7 = Fresh().Evaluate(300m, 0m, empty, sol);
            var d10 = Fresh().Evaluate(300m, 0m, empty, xauNoCross);
            var dU = Fresh().Evaluate(300m, 0m, empty, unknown);
            var dd6a = LossDd(d6a, crude6a, 0.03m);
            var dd6b = LossDd(d6b, us100, 0.025m);
            var dd7 = LossDd(d7, sol, 0.05m);
            var dd10 = LossDd(d10, xauNoCross, 0.03m);
            var ddU = LossDd(dU, unknown, 0.03m);
            var cfg = ContinuousRiskConfig.Canonical;
            check(dd6a < 0.30m && dd6b < 0.30m && dd7 < 0.30m && dd10 < 0.30m && ddU < 0.30m &&
                  cfg.AssetClassGapFloor("ENERGY", "SpotCrude") == 0.030m && cfg.AssetClassGapFloor("TECH", "US100") == 0.025m &&
                  cfg.AssetClassGapFloor("ALT", "SOLUSD") == 0.050m && cfg.AssetClassGapFloor("METAL", "XAUUSD") == 0.030m &&
                  cfg.AssetClassGapFloor("OTHER", "ZZZ") == 0.030m && cfg.AssetClassGapFloor("USD", "EURUSD") == 0.020m &&
                  cfg.EffectiveGapFraction("ALT", "SOLUSD", 0m, false) == 0.050m && cfg.EffectiveGapFraction("METAL", "XAUUSD", 0m, false) == 0.030m,
                $"MAI-20 R1-B1 witnesses: A2-6a SpotCrude 3% gap u={d6a.VolumeUnits} DD={dd6a:P2} (was 34.11%); A2-6b US100 2.5% gap u={d6b.VolumeUnits} DD={dd6b:P2} (was 35.81%); " +
                $"A2-7 SOLUSD CanCross=false 5% flash-gap u={d7.VolumeUnits} DD={dd7:P2} (was 51.20%); A2-10 XAUUSD CanCross=false 3% flash-gap u={d10.VolumeUnits} DD={dd10:P2} (was 94.40%); " +
                $"unknown ZZZ/OTHER 3% gap u={dU.VolumeUnits} DD={ddU:P2}; all strictly < 30%");
        }

        // ---------------- MAI-21 R2-m1: unlisted non-FX symbols with currency factor get fail-closed 3.0% floor ----------------
        {
            var cfg = ContinuousRiskConfig.Canonical;
            check(cfg.AssetClassGapFloor("USD", "XTIUSD") == 0.030m &&
                  cfg.AssetClassGapFloor("USD", "USTEC") == 0.030m &&
                  cfg.AssetClassGapFloor("USD", "AAPL") == 0.030m &&
                  cfg.AssetClassGapFloor("USD", "SUIUSD") == 0.030m &&
                  cfg.AssetClassGapFloor("EUR", "EURUSD") == 0.020m &&
                  cfg.AssetClassGapFloor("UNKNOWN", "EURUSD") == 0.020m,
                "MAI-21 R2-m1: unlisted non-FX symbols with FX factor receive fail-closed 3.0% UnknownGapReserveFloor, while true 6-char ISO FX pairs receive 2.0% FxGapReserveFloor");
        }

        // ---------------- MAI-20 R1-M2: missing ObservedMarketPrice fails closed (W2-5b) ----------------
        {
            var w25b = new CleanSlateCandidate("EURUSD", "FX", "MH-TSR", 1, 0.01m, 0.00005m, 0.000005m, 0.925926m, 0.002m, true,
                0.00003m, 0.00003m, 0.02m, 0.0002m, 0.003m, 0.0003m, 0.01m, 0.01m, 100000000m, 0.25d);
            var dMissing = Fresh().Evaluate(300m, 0m, empty, w25b);
            var dZeroObs = Fresh().Evaluate(300m, 0m, empty, w25b with { ObservedMarketPrice = 0m });
            var dNegObs = Fresh().Evaluate(300m, 0m, empty, w25b with { ObservedMarketPrice = -1.08m });
            var honestW25b = w25b with { ReferencePrice = 1.08m, StopDistancePrice = 0.0054m, AdverseSlippagePrice = 0.0005m, ObservedMarketPrice = 1.08m };
            var dHonest = Fresh().Evaluate(300m, 0m, empty, honestW25b);
            var missExp = new CleanSlateExposure("H-MISS", "EURUSD", "FX", "MH-TSR", CleanSlateExposureKind.Held, 1000m,
                1.08m, 1.07m, 0.0005m, 0.925926m, 0.002m, true, 0.03m, 0m, 33m);
            var okExp = missExp with { Id = "H-OK", ObservedMarketPrice = 1.08m };
            var fgMiss = Fresh().FloorGuard(1_000_000m, new[] { missExp, okExp });
            var bookMiss = Fresh().Evaluate(300m, 0m, new[] { missExp }, honestW25b);
            check(!dMissing.Admitted && dMissing.Reason == NativeContinuousRiskAllocator.RejectMissingObservedMarketPrice &&
                  !dZeroObs.Admitted && dZeroObs.Reason == NativeContinuousRiskAllocator.RejectMissingObservedMarketPrice &&
                  !dNegObs.Admitted && dNegObs.Reason == NativeContinuousRiskAllocator.RejectMissingObservedMarketPrice &&
                  fgMiss.SequenceEqual(new[] { "H-MISS" }) &&
                  !bookMiss.Admitted && bookMiss.Reason == NativeContinuousRiskAllocator.RejectMissingObservedMarketPrice,
                $"MAI-20 R1-M2 W2-5b (ReferencePrice=0.01, ObservedMarketPrice=null): Evaluate -> {dMissing.Reason} (was ADMIT, DD 115.41%); obs=0 -> {dZeroObs.Reason}; obs<0 -> {dNegObs.Reason}; " +
                $"FloorGuard -> [{string.Join(",", fgMiss)}] (missing observed = mandatory close, honest H-OK kept); book exposure missing observed -> {bookMiss.Reason}; honest control (observed supplied) -> {dHonest.Reason} vol {dHonest.VolumeUnits}");
        }
    }
}
