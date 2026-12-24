// MXM resume 2026-12-24 — IA-1285 (TEAM_DIRECTION_2026-12-24_2337, internal audit of PR #1285 e4ffc0f2): regression witnesses
// W2c, W3, W5, W6, W7, W9b (updated for IA-1285-M5, see Gate1Ia1285M5SimultaneousPeakChecks). All SYNTHETIC (deterministic fixtures, no broker account, no sealed data, no OOS). Not an economic evaluation.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class Gate1Ia1285WitnessChecks
{
    private const long H = Gate1IaCpI2IntrabarPeakChecks.HourMs, M = 60_000L;
    private const decimal E = 1000m;
    private const long Wed = 1_736_294_400_000L; // 2025-01-08T00:00:00Z (Wednesday)
    private static List<CleanSlateReplayBar>? _row0;
    private static List<CleanSlateReplayBar> Row0 => _row0 ??= Gate1IaCpI2IntrabarPeakChecks.Fixture()[0];
    private static CleanSlateReplayBar Src(string sym) => Row0.First(b => b.Symbol == sym);
    private static string OtherSymbol => Row0.First(b => b.Symbol != "EURUSD").Symbol;

    private static CloudBarQuote Q(string sym, long ts, decimal bid, decimal high, decimal low, bool range, decimal spread = 0.0002m) =>
        Gate1IaCpI2IntrabarPeakChecks.ToCloud(Src(sym) with { TimestampUtcMs = ts, Bid = bid, Ask = bid + spread, High = high, Low = low, Open = null, EurPerUnitPerPrice = 1m })
            with { IntrabarRangeObserved = range };

    // Quote built WITHOUT declaring IntrabarRangeObserved (the record default applies).
    private static CloudBarQuote DefaultFlagQuote(string sym, long ts, decimal bid, decimal ask)
    {
        var s = Src(sym);
        return new CloudBarQuote(TimestampUtcMs: ts, Symbol: sym, AssetClass: s.AssetClass, Factor: s.Factor, Family: s.Family,
            Bid: bid, Ask: ask, High: ask, Low: bid, EurPerUnitPerPrice: 1m, MarginPerUnitEur: s.MarginPerUnitEur,
            EntryCostPerUnitEur: s.EntryCostPerUnitEur, CloseCostPerUnitEur: s.CloseCostPerUnitEur, AdverseSlippagePrice: s.AdverseSlippagePrice,
            GapFractionQ99: s.GapFractionQ99, CanCrossClose: s.CanCrossClose, MinVolumeUnits: s.MinVolumeUnits, VolumeStepUnits: s.VolumeStepUnits,
            MaxVolumeUnits: s.MaxVolumeUnits, CostBps: s.CostBps, ObservedMarketPrice: (bid + ask) / 2m, MinimumCommissionEur: s.MinimumCommissionEur,
            SwapPerDayPerUnitEur: s.SwapPerDayPerUnitEur);
    }

    private static CloudBrokerOpenPositionRaw Pos(string id, string sym, int dir, decimal vol, long entryAt, decimal entryPx, decimal floating = 0m)
    {
        var s = Src(sym);
        return new CloudBrokerOpenPositionRaw(id, sym, s.Factor, "TREND", dir, vol, entryAt, entryPx, dir > 0 ? entryPx * 0.98m : entryPx * 1.02m,
            s.AdverseSlippagePrice, 1m, s.GapFractionQ99, s.CanCrossClose, 0m, 0m, 0m, 0m, 10m, floating, 1, CleanSlateOrderLabel.Format(24, sym, dir, entryAt));
    }

    private static CloudBrokerLedgerSnapshot Led(long ts, decimal bal, decimal eq, IReadOnlyList<CloudBrokerDealRaw>? deals, IReadOnlyList<CloudBrokerOpenPositionRaw>? pos)
    {
        pos ??= Array.Empty<CloudBrokerOpenPositionRaw>();
        var m = 10m * pos.Count;
        return new CloudBrokerLedgerSnapshot("acct", "EUR", ts, bal, eq, m, eq - m, Array.Empty<CloudBrokerCashFlowRaw>(),
            deals ?? Array.Empty<CloudBrokerDealRaw>(), pos);
    }

    private static CleanSlateCloudStatelessAdapter NonShadow()
    {
        var a = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("IA1285", requireMatureSignal: false));
        a.ReconstructFromBrokerLedger(Led(0, E, E, null, null), initialBalanceOverrideEur: E);
        return a;
    }

    private static CloudBarEvaluationResult Eval(CleanSlateCloudStatelessAdapter a, long ts, IReadOnlyList<CloudBarQuote> bars, CloudBrokerLedgerSnapshot led,
        IReadOnlyList<CloudBarQuote>? range = null) =>
        a.EvaluateClosedBarTimestamp(ts, bars, led, candidateOverride: (_, _) => null, intrabarRangeBars: range);

    internal static void Run(Action<bool, string> check)
    {
        W7(check);
        W2c(check);
        W3(check);
        W5W6(check);
        W9b(check);
        PreFlowSynthetic(check);
    }

    /// <summary>
    /// IA-1285-M3 (b): Gate1AuthenticPreFlowVerify.Run (main exit codes 0..11 incl. PR #1284 exit 9/10/11, cBot-shaped config) on a
    /// SYNTHETIC tick stream (temporary file, deleted; never custody data), with quotes WITHOUT range (default, protected workflow
    /// shape) and WITH the real Bid range (IntrabarRangeObserved = true): exit 0, zero DD divergence (exit 9), zero live stricter
    /// (exit 10), zero live looser (exit 2).
    /// </summary>
    private static void PreFlowSynthetic(Action<bool, string> check)
    {
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "mxm-ia1285-preflow-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        try
        {
            var good = System.IO.Path.Combine(dir, "synthetic.bin.gz");
            using (var fs = System.IO.File.Create(good))
            using (var gz = new System.IO.Compression.GZipStream(fs, System.IO.Compression.CompressionLevel.Fastest))
            {
                var rec = new byte[21];
                var rnd = new Random(1285);
                const long first = 1_727_827_200_000L; // 2024-10-02 (Wednesday)
                foreach (var h in new[] { 9L, 15L })
                {
                    var t0 = first + h * 3_600_000L;
                    for (var k = 3; k <= 5; k++) // EURJPY, EURUSD, GBPUSD ordinals
                    {
                        var px = k == 3 ? 162m : k == 4 ? 1.09m : 1.30m;
                        for (var t = t0 - 45 * 60_000L; t < t0 + 3 * 3_600_000L + 5 * 60_000L; t += 5_000L + rnd.Next(0, 10_000))
                        {
                            px *= 1m + (decimal)(rnd.NextDouble() - 0.5) * 0.0004m;
                            for (byte side = 0; side < 2; side++)
                            {
                                var p2 = (long)Math.Round((side == 0 ? px : px * 1.0001m) * 100_000m);
                                System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(rec.AsSpan(0, 8), t);
                                System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(rec.AsSpan(8, 4), k);
                                rec[12] = side;
                                System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(rec.AsSpan(13, 8), p2);
                                gz.Write(rec, 0, 21);
                            }
                        }
                    }
                }
            }
            foreach (var range in new[] { false, true })
            {
                var outJ = System.IO.Path.Combine(dir, "out-" + (range ? "range" : "norange") + ".json");
                var exit = Gate1AuthenticPreFlowVerify.Run(good, outJ, null, intrabarRangeObserved: range);
                using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(outJ));
                var totals = doc.RootElement.GetProperty("totals");
                long T(string k) => totals.TryGetProperty(k, out var v) ? v.GetInt64() : 0L;
                var evaluated = T("evaluated");
                var bad = T("liveDdHigher") + T("liveDdLower") + T("liveStricterThanRestart") + T("onBarLiveStricterThanRestart") +
                          T("liveLooserThanRestart") + T("onBarLiveLooserThanRestart");
                check(exit == Gate1AuthenticPreFlowVerify.ExitOk && evaluated > 0 && bad == 0 && T("onBarLiveEqualsRestart") > 0,
                    $"IA1285-PREFLOW-SYNTHETIC-{(range ? "RANGE" : "NORANGE")}: Gate1AuthenticPreFlowVerify exit={exit} (0 expected) on SYNTHETIC ticks, IntrabarRangeObserved={range}: " +
                    $"evaluated={evaluated} ddEqual={T("ddEqual")} liveDdHigher={T("liveDdHigher")} liveDdLower={T("liveDdLower")} liveStricter={T("liveStricterThanRestart")} " +
                    $"onBarLiveStricter={T("onBarLiveStricterThanRestart")} liveLooser={T("liveLooserThanRestart")} onBarLiveLooser={T("onBarLiveLooserThanRestart")} onBarEqual={T("onBarLiveEqualsRestart")}");
            }
        }
        finally
        {
            try { System.IO.Directory.Delete(dir, recursive: true); } catch (System.IO.IOException) { }
        }
    }

    /// <summary>IA-1285-M3 (a): DecideExit on an AGGREGATE totals JSON (e.g. authentic run 51646895130 artifact). No ticks read.</summary>
    internal static int DecideFromAggregate(string aggregateJson)
    {
        using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(aggregateJson));
        var totals = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var p in doc.RootElement.GetProperty("totals").EnumerateObject()) totals[p.Name] = p.Value.GetInt64();
        var exit = Gate1AuthenticPreFlowVerify.DecideExit(totals);
        Console.WriteLine($"GATE1_PREFLOW_DECIDE aggregate={System.IO.Path.GetFileName(aggregateJson)} keys={totals.Count} evaluated={(totals.TryGetValue("evaluated", out var ev) ? ev : 0)} " +
            $"recordedExit={(doc.RootElement.TryGetProperty("exitCode", out var rc) ? rc.ToString() : "n/a")} decideExit={exit}");
        return exit;
    }

    // W7 (IA-1285-m4): a quote that does not declare IntrabarRangeObserved (High = Ask, Low = Bid) never invents a spread peak.
    private static void W7(Action<bool, string> check)
    {
        const long ts = 10 * H;
        var q = DefaultFlagQuote("EURUSD", ts, 1.1000m, 1.1002m);
        var aL = NonShadow();
        Eval(aL, ts, new[] { q }, Led(ts, E, E, null, new[] { Pos("L", "EURUSD", 1, 100_000m, 8 * H, 1.1000m) }));
        var aS = NonShadow();
        Eval(aS, ts, new[] { q }, Led(ts, E, E, null, new[] { Pos("S", "EURUSD", -1, 100_000m, 8 * H, 1.1002m) }));
        check(!q.IntrabarRangeObserved && aL.PeakEngine!.EffectivePeakEquityEur == 1000m && aL.PeakEngine.DrawdownFraction == 0m &&
              aS.PeakEngine!.EffectivePeakEquityEur == 1000m && aL.IntrabarPeakObservationCount == 0 && aL.IntrabarPeakRangeNotObservedCount == 1,
            $"IA1285-W7: default IntrabarRangeObserved=false; High=Ask/Low=Bid quote invents no spread peak (long peak={aL.PeakEngine!.EffectivePeakEquityEur} [was 1020 on e4ffc0f2], dd={aL.PeakEngine.DrawdownFraction}, short peak={aS.PeakEngine!.EffectivePeakEquityEur})");
    }

    // W2c (IA-1285-M2): a deal closed at the exact bar OPEN belongs to the previous bar: never in this bar's intrabar excursion.
    private static void W2c(Action<bool, string> check)
    {
        const long ts = 10 * H;
        var bar = Q("EURUSD", ts, 1.1000m, 1.1100m, 1.0990m, true);
        CleanSlateCloudStatelessAdapter At(long dealTs, out CloudBarEvaluationResult r)
        {
            var a = NonShadow();
            var deal = new CloudBrokerDealRaw(1, dealTs, "EURUSD", 0m, EntryTimeUtcMs: 8 * H, EntryPrice: 1.1000m, ClosingPrice: 1.1000m, Direction: 1, VolumeUnits: 10_000m);
            r = Eval(a, ts, new[] { bar }, Led(ts, E, E, new[] { deal }, null));
            return a;
        }
        var atOpen = At(ts, out var rOpen);
        var atClose = At(ts + H, out var rClose);
        var nextBar = At(ts + H + 1, out _);
        check(rOpen.State == CloudStatelessOperationalState.Operational && atOpen.PeakEngine!.EffectivePeakEquityEur == 1000m &&
              atOpen.IntrabarPeakClosedAtBarCloseCount == 0 && atOpen.IntrabarPeakDealOutsideBarCount == 1 &&
              rClose.State == CloudStatelessOperationalState.Operational && atClose.PeakEngine!.EffectivePeakEquityEur == 1100m && atClose.IntrabarPeakClosedAtBarCloseCount == 1 &&
              nextBar.PeakEngine!.EffectivePeakEquityEur == 1000m && nextBar.IntrabarPeakClosedAtBarCloseCount == 0,
            $"IA1285-W2c: deal closed at bar open (ts == bar open) excluded (peak={atOpen.PeakEngine!.EffectivePeakEquityEur} [was 1100], closedAtClose={atOpen.IntrabarPeakClosedAtBarCloseCount}, outside={atOpen.IntrabarPeakDealOutsideBarCount}); " +
            $"closed at the bar close (open + 1 h) at the closing mark included (peak={atClose.PeakEngine!.EffectivePeakEquityEur}); closed after the bar close excluded (peak={nextBar.PeakEngine!.EffectivePeakEquityEur})");
    }

    // W3 (IA-1285-M2): a symbol without a bar at the current step never re-applies its stale bar nor re-includes its closed deal.
    private static void W3(Action<bool, string> check)
    {
        var y = OtherSymbol;
        var ySrc = Src(y);
        const long t10 = 10 * H, t12 = 12 * H;
        var x10 = Q("EURUSD", t10, 1.1000m, 1.1100m, 1.0990m, true);
        var y10 = Q(y, t10, ySrc.Bid, ySrc.Bid, ySrc.Bid, true);
        var y12 = Q(y, t12, ySrc.Bid, ySrc.Bid, ySrc.Bid, true);
        var x12Flat = Q("EURUSD", t12, 1.1000m, 1.1000m, 1.1000m, true);
        var yDeal = new CloudBrokerDealRaw(2, t12 - 30 * M, y, 150m);
        (decimal Peak10, decimal Peak12, int Closed10, int Closed12, CloudStatelessOperationalState S) Case(bool openX, bool xBarAt12)
        {
            var a = NonShadow();
            var xPos = openX ? new[] { Pos("X", "EURUSD", 1, 10_000m, 8 * H, 1.1000m) } : null;
            // IA-1285-M5: the X deal is an end-of-bar exit (closed AT the close of bar t10, i.e. t10 + 1 h): a simultaneous leg of bar t10.
            var xDeal = openX ? Array.Empty<CloudBrokerDealRaw>()
                : new[] { new CloudBrokerDealRaw(1, t10 + H, "EURUSD", 0m, EntryTimeUtcMs: 8 * H, EntryPrice: 1.1000m, ClosingPrice: 1.1000m, Direction: 1, VolumeUnits: 10_000m) };
            Eval(a, t10, new[] { x10, y10 }, Led(t10, E, E, xDeal, xPos));
            var p10 = a.PeakEngine!.EffectivePeakEquityEur; var c10 = a.IntrabarPeakClosedAtBarCloseCount;
            var r = Eval(a, t12, xBarAt12 ? new[] { x12Flat, y12 } : new[] { y12 }, Led(t12, E + 150m, E + 150m, xDeal.Append(yDeal).ToArray(), xPos));
            return (p10, a.PeakEngine!.EffectivePeakEquityEur, c10, a.IntrabarPeakClosedAtBarCloseCount, r.State);
        }
        var openStale = Case(true, false); var openCtl = Case(true, true);
        var dealStale = Case(false, false); var dealCtl = Case(false, true);
        check(openStale.S == CloudStatelessOperationalState.Operational && openStale.Peak10 == 1100m && openStale.Peak12 == 1150m && openStale.Peak12 == openCtl.Peak12 &&
              dealStale.S == CloudStatelessOperationalState.Operational && dealStale.Peak10 == 1100m && dealStale.Closed10 == 1 && dealStale.Closed12 == 1 &&
              dealStale.Peak12 == 1150m && dealStale.Peak12 == dealCtl.Peak12,
            $"IA1285-W3: no stale bar re-applied: open X without bar at t12 peak={openStale.Peak12} (control with flat X bar {openCtl.Peak12}; was 1250 on e4ffc0f2); " +
            $"closed X deal not re-included: closedAtClose t10={dealStale.Closed10} t12={dealStale.Closed12} (was 2), peak={dealStale.Peak12} (control {dealCtl.Peak12})");
    }

    // W5 + W6 on the CPR9 I2 fixture (Replay ObserveIntrabarFloatingPeak=true leads).
    private static void W5W6(Action<bool, string> check)
    {
        var w5 = Gate1IaCpI2IntrabarPeakChecks.Run(true, Gate1IaCpI2IntrabarPeakChecks.ToCloud, null,
            cloudKeep: (s, b) => !(b.Symbol == "EURUSD" && s > 200 && s % 3 == 1));
        check(w5.CloudAboveReplayTs == 0 && w5.Cloud.IntrabarPeakBarMissingCount > 0,
            $"IA1285-W5: Cloud without EURUSD bars (s>200, s%3==1) never invents a peak above Replay (cloudAboveTs={w5.CloudAboveReplayTs} max={w5.CloudAboveReplayMax} [e4ffc0f2: 136 ts, +2.01465]; " +
            $"cloudBelowTs={w5.CloudBelowReplayTs} = missing data, barMissing={w5.Cloud.IntrabarPeakBarMissingCount}, finalPeak R={w5.ReplayPeakFinal} C={w5.CloudPeakFinal}, halts={w5.Halts})");

        // W6a: cBot shape: evaluated quotes declare no range (capture), real closed-bar OHLC arrives only through intrabarRangeBars.
        var w6a = Gate1IaCpI2IntrabarPeakChecks.Run(true, Gate1IaCpI2IntrabarPeakChecks.ToCloudNoRange, null, toRange: Gate1IaCpI2IntrabarPeakChecks.ToCloud);
        check(w6a.Halts == 0 && w6a.PeakDiffTs == 0 && w6a.CloudAboveReplayTs == 0 && w6a.CloudBelowReplayTs == 0 && w6a.ReplayPeakFinal == w6a.CloudPeakFinal &&
              w6a.ReplayMaxDd == w6a.CloudMaxDd && w6a.CloudLooserCount == 0,
            $"IA1285-W6a: cBot-shaped delivery (capture quotes + real closed-bar OHLC range bars for every symbol) == Replay intrabar peak at every ts " +
            $"(peakDiffTs={w6a.PeakDiffTs}, above={w6a.CloudAboveReplayTs}, below={w6a.CloudBelowReplayTs}, final R={w6a.ReplayPeakFinal} C={w6a.CloudPeakFinal}, looser={w6a.CloudLooserCount})");
        // W6b: range bars WITHOUT real OHLC (IntrabarRangeObserved=false): no synthetic spread peak is invented.
        var w6b = Gate1IaCpI2IntrabarPeakChecks.Run(true, Gate1IaCpI2IntrabarPeakChecks.ToCloudNoRange, null, toRange: Gate1IaCpI2IntrabarPeakChecks.ToCloudNoRange);
        check(w6b.CloudAboveReplayTs == 0 && w6b.Cloud.IntrabarPeakObservationCount == 0 && w6b.Cloud.IntrabarPeakRangeNotObservedCount > 0,
            $"IA1285-W6b: symbols lacking real OHLC are not intrabar-marked (observed={w6b.Cloud.IntrabarPeakObservationCount}, noRange={w6b.Cloud.IntrabarPeakRangeNotObservedCount}, above={w6b.CloudAboveReplayTs}, final C={w6b.CloudPeakFinal} <= R={w6b.ReplayPeakFinal})");
    }

    // ---- W9b (IA-1285-M3): live vs restart parity of the intrabar floating peak in the cBot form (restart-parity shadow + coverage). ----
    private static HistoricalSymbolCoverage Cov(string sym, long from, long toInclusive, long spikeAt, decimal spikeHigh) =>
        new(sym, from, Enumerable.Range(0, (int)((toInclusive - from) / M) + 1).Select(i => from + i * M)
            .Select(t => new HistoricalM1Bar(t, t == spikeAt ? spikeHigh : 1.1000m, 1.0998m, 1.1000m)).ToList(), IsQuoteEur: true);

    internal sealed record ParityOutcome(decimal LivePeak, decimal RestartPeak, decimal LiveDd, decimal RestartDd, bool LiveOpen, bool RestartOpen,
        decimal LivePeakAfterSpike, int Witness, int WitnessAbove, string? LiveHalt, string? RestartHalt);

    internal static ParityOutcome ParityCase(bool twoSymbols, bool restartGrade, bool withCoverage, bool hedged = false)
    {
        var cfg = CleanSlateCloudConfig.CreateLiveOperational("IA1285_W9B", requireMatureSignal: false) with { RestartGradeIntrabarPeak = restartGrade };
        var y = OtherSymbol;
        long t9 = Wed + 9 * H, t10 = Wed + 10 * H, t11 = Wed + 11 * H, start = Wed + 8 * H, entry = Wed + 8 * H + 30 * M;
        var pos = new List<CloudBrokerOpenPositionRaw> { Pos("X", "EURUSD", 1, 1000m, entry, 1.1000m) };
        if (twoSymbols) pos.Add(Pos("Y", y, 1, 1000m, entry, 1.1000m));
        if (hedged) pos.Add(Pos("S", "EURUSD", -1, 1000m, entry, 1.1000m)); // IA-1285-M5: opposite leg on the same symbol
        IReadOnlyDictionary<string, HistoricalSymbolCoverage> CovAt(long lastMinute)
        {
            var d = new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal);
            if (!withCoverage) return d;
            d["EURUSD"] = Cov("EURUSD", start, lastMinute, t10 + 20 * M, 1.1100m);
            if (twoSymbols) d[y] = Cov(y, start, lastMinute, t10 + 40 * M, 1.1100m);
            return d;
        }
        List<CloudBarQuote> Bars(long ts)
        {
            var hi = ts == t10 ? 1.1100m : 1.1000m;
            var l = new List<CloudBarQuote> { Q("EURUSD", ts, 1.1000m, hi, 1.0998m, true) };
            if (twoSymbols) l.Add(Q(y, ts, 1.1000m, hi, 1.0998m, true));
            return l;
        }
        CloudBrokerLedgerSnapshot L(long ts) => Led(ts, E, E, null, pos);

        var live = new CleanSlateCloudStatelessAdapter(cfg);
        live.ReconstructFromBrokerLedger(Led(start, E, E, null, null), E, null, new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal), requireHistoricalPeakCoverage: true);
        decimal peakAfterSpike = 0m;
        CloudBarEvaluationResult lr = null!;
        foreach (var ts in new[] { t9, t10, t11 })
        {
            live.UpdateSessionHistoricalCoverage(CovAt(ts + H - M));
            lr = Eval(live, ts, Bars(ts), L(ts));
            if (ts == t10) peakAfterSpike = live.PeakEngine!.EffectivePeakEquityEur;
        }
        var restart = new CleanSlateCloudStatelessAdapter(cfg);
        restart.ReconstructFromBrokerLedger(L(t11), E, Bars(t11).ToDictionary(b => b.Symbol, StringComparer.Ordinal), CovAt(t11 + H - M), requireHistoricalPeakCoverage: true);
        var rr = Eval(restart, t11, Bars(t11), L(t11));
        return new ParityOutcome(live.PeakEngine!.EffectivePeakEquityEur, restart.PeakEngine?.EffectivePeakEquityEur ?? -1m,
            live.PeakEngine.DrawdownFraction, restart.PeakEngine?.DrawdownFraction ?? -1m, lr.CanOpenNewRisk, rr.CanOpenNewRisk, peakAfterSpike,
            live.IntrabarPeakWitnessOnlyCount, live.IntrabarWitnessAboveRestartCount, lr.HaltReason, rr.HaltReason);
    }

    internal static string Describe(ParityOutcome o) =>
        $"live peak={o.LivePeak} dd={o.LiveDd} open={o.LiveOpen} | restart peak={o.RestartPeak} dd={o.RestartDd} open={o.RestartOpen} | live peak after spike bar={o.LivePeakAfterSpike} witness={o.Witness} witnessAbove={o.WitnessAbove} liveHalt={o.LiveHalt ?? "-"} restartHalt={o.RestartHalt ?? "-"}";

    private static void W9b(Action<bool, string> check)
    {
        var one = ParityCase(twoSymbols: false, restartGrade: true, withCoverage: true);
        check(one.LivePeak == 1010m && one.RestartPeak == one.LivePeak && one.RestartDd == one.LiveDd && one.LiveOpen == one.RestartOpen && one.LivePeakAfterSpike == 1010m &&
              one.Witness > 0 && one.WitnessAbove == 0,
            "IA1285-W9b: spike bar t10 then calm bar t11: live peak == restart (Reconstruct + OnBar) peak, live DD == restart DD, same admission (no exit 9 / exit 10 divergence): " + Describe(one));
        var two = ParityCase(twoSymbols: true, restartGrade: true, withCoverage: true);
        // IA-1285-M5: the true simultaneous portfolio peak. At +20m EURUSD prints 1.1100 while the other symbol's M1 range is
        // [1.0998, 1.1000] -> certified 1000 + 10 - 0.2 = 1009.8 (<= 1010, never the phantom sum-of-maxima 1020).
        check(two.LivePeak == 1009.8m && two.LivePeak <= 1010m && two.RestartPeak == two.LivePeak && two.RestartDd == two.LiveDd && two.LiveOpen == two.RestartOpen && two.WitnessAbove == 0,
            "IA1285-W9b-2: two positions peaking in different minutes of the same bar: live == restart == simultaneous portfolio peak 1009.8 (<= 1010; sum-of-maxima 1020 eliminated): " + Describe(two));
        var noBarPass = ParityCase(twoSymbols: true, restartGrade: false, withCoverage: true);
        check(noBarPass.LivePeak == noBarPass.RestartPeak && noBarPass.LiveDd == noBarPass.RestartDd && noBarPass.LivePeak == two.LivePeak,
            "IA1285-W9b-4: control without the restart-grade bar-period pass: live == restart (bar-quote is witness only) and the shared-minute pass already gives the same simultaneous peak (the bar-period pass adds no phantom): " + Describe(noBarPass));
        var noCov = ParityCase(twoSymbols: false, restartGrade: true, withCoverage: false);
        check(!noCov.LiveOpen && !noCov.RestartOpen,
            "IA1285-W9b-3: restart lacks the historical intrabar coverage => live RESTART_PARITY_HOLD and restart fail-closed: both refuse new risk (no divergence, nothing loosened): " + Describe(noCov));
    }
}
