// MXM resume 2026-12-25 — IA-1285-M5 (TEAM_DIRECTION_2026-12-25_0031, internal audit of PR #1285 dd54859c): simultaneous portfolio
// peak witnesses for Core (HistoricalFloatingPeakReconstructor, M1 + bar-period pass), Replay (CleanSlateReplayRunner
// ComputeIntrabarPeakEquityEur) and Cloud (CleanSlateCloudStatelessAdapter.ObserveIntrabarFloatingPeak), plus the mutation-gap
// closures MUT-M2a, MUT-M3b, MUT-M1, MUT-M1b. All SYNTHETIC (deterministic fixtures, no broker account, no sealed data, no OOS).
// Not an economic evaluation.
#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class Gate1Ia1285M5SimultaneousPeakChecks
{
    private const long H = Gate1IaCpI2IntrabarPeakChecks.HourMs, M = 60_000L;
    private const decimal E = 1000m, Px = 1.1000m;
    private const long Wed = 1_736_294_400_000L; // 2025-01-08T00:00:00Z (Wednesday)
    private const long T10 = Wed + 10 * H, T11 = Wed + 11 * H, Entry = Wed + 9 * H + 30 * M;
    private static List<CleanSlateReplayBar>? _row0;
    private static List<CleanSlateReplayBar> Row0 => _row0 ??= Gate1IaCpI2IntrabarPeakChecks.Fixture()[0];
    private static CleanSlateReplayBar Src(string sym) => Row0.First(b => b.Symbol == sym);
    internal static string Y => Row0.First(b => b.Symbol != "EURUSD").Symbol;

    /// <summary>One leg: open (CloseTs null), closed at the bar close (CloseTs == T11) or closed inside the bar.</summary>
    internal sealed record Leg(string Id, string Sym, int Dir, decimal Vol, long? CloseTs = null);

    /// <summary>M1 spike of a symbol inside the evaluated bar T10: minute offset, High and Low of that minute (flat Px elsewhere).</summary>
    internal sealed record Spike(string Sym, int Minute, decimal High, decimal Low);

    internal sealed record Outcome(decimal Core, decimal Replay, decimal Cloud, decimal PhantomSumOfMaxima, string? CoreFailure)
    {
        public bool Parity => CoreFailure is null && Core == Replay && Replay == Cloud;
        public override string ToString() => $"Core={Core} Replay={Replay} Cloud={Cloud} (phantom sum-of-maxima={PhantomSumOfMaxima}){(CoreFailure is null ? "" : " coreFailure=" + CoreFailure)}";
    }

    private static (decimal High, decimal Low) BarRange(string sym, IReadOnlyList<Spike> spikes)
    {
        var s = spikes.Where(x => x.Sym == sym).ToList();
        return (s.Count == 0 ? Px : Math.Max(Px, s.Max(x => x.High)), s.Count == 0 ? Px : Math.Min(Px, s.Min(x => x.Low)));
    }

    internal static Outcome Evaluate(IReadOnlyList<Leg> legs, IReadOnlyList<Spike> spikes, decimal cloudLedgerEquity = E)
    {
        var symbols = legs.Select(l => l.Sym).Distinct(StringComparer.Ordinal).OrderBy(s => s, StringComparer.Ordinal).ToList();

        // ---- Core: authentic-shaped M1 coverage + bar-period pass (restart-grade), as the cBot restart reconstructs it. ----
        var cov = new Dictionary<string, HistoricalSymbolCoverage>(StringComparer.Ordinal);
        foreach (var sym in symbols)
        {
            var bars = new List<HistoricalM1Bar>();
            for (var t = Entry; t <= T11; t += M)
            {
                var sp = spikes.FirstOrDefault(x => x.Sym == sym && T10 + x.Minute * M == t);
                bars.Add(sp is null ? new HistoricalM1Bar(t, Px, Px, Px) : new HistoricalM1Bar(t, sp.High, sp.Low, Px));
            }
            cov[sym] = new HistoricalSymbolCoverage(sym, Entry - M, bars, IsQuoteEur: true);
        }
        var positions = legs.Select(l => new HistoricalPositionInterval(l.Id, l.Sym, l.Dir, l.Vol, Entry, l.CloseTs, Px, l.CloseTs is null ? null : Px)).ToList();
        var deals = legs.Where(l => l.CloseTs is not null).Select((l, i) => new BrokerRealizedDeal(i + 1, l.CloseTs!.Value, l.Sym, 0m, E)).ToList();
        var core = HistoricalFloatingPeakReconstructor.Reconstruct(new HistoricalFloatingPeakInput(
            OperationalCapitalMode.LiveOperational, E, Array.Empty<BrokerCashFlowTransaction>(), deals, positions, cov, T11, E,
            IntrabarBarPeriodMs: H));

        // ---- Replay: the positions still open at step 3 of bar T10 (open legs + legs exiting at the bar close). ----
        var replay = new CleanSlateCoreSession(new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, E, "IA1285_M5"));
        var stateType = typeof(CleanSlateCoreSession).GetNestedType("OpenPositionState", BindingFlags.NonPublic) ?? throw new InvalidOperationException("OpenPositionState");
        var book = (IList)(typeof(CleanSlateCoreSession).GetField("_openPositions", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(replay)!);
        foreach (var l in legs.Where(l => l.CloseTs is null || l.CloseTs == T11))
        {
            var s = Src(l.Sym);
            var o = Activator.CreateInstance(stateType, nonPublic: true)!;
            void Set(string n, object v) => stateType.GetProperty(n)!.SetValue(o, v);
            Set("Id", l.Id); Set("Symbol", l.Sym); Set("Factor", s.Factor); Set("Family", s.Family); Set("Direction", l.Dir); Set("HorizonBars", 24);
            Set("VolumeUnits", l.Vol); Set("EntryTimeUtcMs", Entry); Set("EntryPrice", Px); Set("StopPrice", l.Dir > 0 ? Px * 0.9m : Px * 1.1m);
            Set("AdverseSlippagePrice", 0m); Set("EurPerUnitPerPrice", 1m); Set("GapFractionQ99", s.GapFractionQ99); Set("CanCrossClose", s.CanCrossClose);
            Set("EntryCostEur", 0m); Set("CloseCostEur", 0m); Set("MinimumCommissionEur", 0m); Set("SwapPerDayPerUnitEur", 0m); Set("MarginEur", 10m);
            book.Add(o);
        }
        var rBars = symbols.ToDictionary(sym => sym, sym =>
        {
            var (hi, lo) = BarRange(sym, spikes);
            return Src(sym) with { TimestampUtcMs = T10, Bid = Px, Ask = Px, High = hi, Low = lo, Open = null, EurPerUnitPerPrice = 1m, AskHigh = null, AskLow = null };
        }, StringComparer.Ordinal);
        var replayPeak = (decimal)typeof(CleanSlateCoreSession).GetMethod("ComputeIntrabarPeakEquityEur", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(replay, new object[] { (IReadOnlyDictionary<string, CleanSlateReplayBar>)rBars, T10 })!;

        // ---- Cloud: broker ledger (open positions + History deals) and the real closed-bar OHLC quote of every symbol. ----
        var cloud = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("IA1285_M5", requireMatureSignal: false));
        cloud.ReconstructFromBrokerLedger(Led(0, E, E, null, null), initialBalanceOverrideEur: E);
        var cBars = rBars.Values.Select(b => Gate1IaCpI2IntrabarPeakChecks.ToCloud(b)).ToList();
        var openPos = legs.Where(l => l.CloseTs is null).Select(l => Pos(l.Id, l.Sym, l.Dir, l.Vol, Entry, Px)).ToList();
        var cDeals = legs.Where(l => l.CloseTs is not null).Select((l, i) => new CloudBrokerDealRaw(i + 1, l.CloseTs!.Value, l.Sym, 0m,
            EntryTimeUtcMs: Entry, EntryPrice: Px, ClosingPrice: Px, Direction: l.Dir, VolumeUnits: l.Vol)).ToList();
        cloud.EvaluateClosedBarTimestamp(T10, cBars, Led(T10, E, cloudLedgerEquity, cDeals, openPos), candidateOverride: (_, _) => null);

        // ---- BEFORE (dd54859c semantics): independent per-leg maxima summed (Long at High, Short at Low), every leg in the bar. ----
        var phantom = E + legs.Sum(l =>
        {
            var (hi, lo) = BarRange(l.Sym, spikes);
            return l.Dir > 0 ? (hi - Px) * l.Vol : (Px - lo) * l.Vol;
        });
        return new Outcome(core.IsValid ? core.MaxObservedFloatingUpperBoundEquityEur : -1m, replayPeak, cloud.PeakEngine!.EffectivePeakEquityEur, phantom,
            core.IsValid ? null : core.FailureReason);
    }

    private static CloudBrokerOpenPositionRaw Pos(string id, string sym, int dir, decimal vol, long entryAt, decimal entryPx)
    {
        var s = Src(sym);
        return new CloudBrokerOpenPositionRaw(id, sym, s.Factor, "TREND", dir, vol, entryAt, entryPx, dir > 0 ? entryPx * 0.9m : entryPx * 1.1m,
            s.AdverseSlippagePrice, 1m, s.GapFractionQ99, s.CanCrossClose, 0m, 0m, 0m, 0m, 10m, 0m, 1, CleanSlateOrderLabel.Format(24, sym, dir, entryAt));
    }

    private static CloudBrokerLedgerSnapshot Led(long ts, decimal bal, decimal eq, IReadOnlyList<CloudBrokerDealRaw>? deals, IReadOnlyList<CloudBrokerOpenPositionRaw>? pos)
    {
        pos ??= Array.Empty<CloudBrokerOpenPositionRaw>();
        var m = 10m * pos.Count;
        return new CloudBrokerLedgerSnapshot("acct", "EUR", ts, bal, eq, m, eq - m, Array.Empty<CloudBrokerCashFlowRaw>(),
            deals ?? Array.Empty<CloudBrokerDealRaw>(), pos);
    }

    private static CloudBarQuote CQ(string sym, long ts, decimal bid, decimal ask, decimal high, decimal low, bool range) =>
        Gate1IaCpI2IntrabarPeakChecks.ToCloud(Src(sym) with { TimestampUtcMs = ts, Bid = bid, Ask = ask, High = high, Low = low, Open = null, EurPerUnitPerPrice = 1m })
            with { IntrabarRangeObserved = range };

    internal static void Run(Action<bool, string> check)
    {
        Witnesses(check);
        Combine(check);
        MutM2a(check);
        MutM3b(check);
        MutM1(check);
        MutM1b(check);
    }

    private static void Witnesses(Action<bool, string> check)
    {
        var y = Y;
        // Single open position: the bar extreme is physically realizable and observed by all three layers.
        var longOne = Evaluate(new[] { new Leg("L", "EURUSD", 1, 1000m) }, new[] { new Spike("EURUSD", 20, 1.1100m, Px) });
        check(longOne.Parity && longOne.Core == 1010m,
            "IA1285-M5-W1L: single LONG, High 1.1100 at +20m: bar extreme observed, Core == Replay == Cloud == 1010: " + longOne);
        var shortOne = Evaluate(new[] { new Leg("S", "EURUSD", -1, 1000m) }, new[] { new Spike("EURUSD", 40, Px, 1.0900m) });
        check(shortOne.Parity && shortOne.Core == 1010m,
            "IA1285-M5-W1S: single SHORT, Low 1.0900 at +40m: bar extreme observed, Core == Replay == Cloud == 1010: " + shortOne);

        // Multi-instrument: peaks in different minutes (+20m EURUSD +10, +40m Y +9) and in the same minute (+20m both).
        var multiDiff = Evaluate(new[] { new Leg("X", "EURUSD", 1, 1000m), new Leg("Y", y, 1, 1000m) },
            new[] { new Spike("EURUSD", 20, 1.1100m, Px), new Spike(y, 40, 1.1090m, Px) });
        check(multiDiff.Parity && multiDiff.Core == 1010m && multiDiff.PhantomSumOfMaxima == 1019m,
            "IA1285-M5-W2a: EURUSD long + " + y + " long, peaks at +20m / +40m: simultaneous peak 1010 (never the phantom 1019), Core == Replay == Cloud: " + multiDiff);
        var multiSame = Evaluate(new[] { new Leg("X", "EURUSD", 1, 1000m), new Leg("Y", y, 1, 1000m) },
            new[] { new Spike("EURUSD", 20, 1.1100m, Px), new Spike(y, 20, 1.1090m, Px) });
        check(multiSame.Parity && multiSame.Core == 1010m && multiSame.Core < multiSame.PhantomSumOfMaxima,
            "IA1285-M5-W2b: both peaks inside the same M1 / H1 bar: simultaneity is not observable from OHLC, certified bound 1010 (no 1019), Core == Replay == Cloud: " + multiSame);
        var multiCloud = Evaluate(new[] { new Leg("X", "EURUSD", 1, 10_000m), new Leg("Y", y, 1, 10_000m) },
            new[] { new Spike("EURUSD", 20, 1.1100m, Px), new Spike(y, 40, 1.1090m, Px) });
        check(multiCloud.Parity && multiCloud.Cloud == 1100m && multiCloud.PhantomSumOfMaxima == 1190m,
            "IA1285-M5-W2c: audit PH3 shape (10000 units): Cloud 1100 instead of the phantom 1190, Core == Replay == Cloud: " + multiCloud);

        // Hedged / opposite positions on the same symbol: every leg at the same price, never Long@High + Short@Low.
        var hedged = Evaluate(new[] { new Leg("L", "EURUSD", 1, 1000m), new Leg("S", "EURUSD", -1, 1000m) },
            new[] { new Spike("EURUSD", 20, 1.1100m, Px), new Spike("EURUSD", 40, Px, 1.0900m) });
        check(hedged.Parity && hedged.Core == 1000m && hedged.PhantomSumOfMaxima == 1020m,
            "IA1285-M5-W3a: hedged LONG 1000 + SHORT 1000 EURUSD, High +20m / Low +40m: simultaneous equity 1000 (never 1020), Core == Replay == Cloud: " + hedged);
        var hedgedSameMinute = Evaluate(new[] { new Leg("L", "EURUSD", 1, 1000m), new Leg("S", "EURUSD", -1, 1000m) },
            new[] { new Spike("EURUSD", 20, 1.1100m, 1.0900m) });
        check(hedgedSameMinute.Parity && hedgedSameMinute.Core == 1000m,
            "IA1285-M5-W3b: hedged with High and Low in the same minute: 1000, Core == Replay == Cloud: " + hedgedSameMinute);
        {
            // Audit PH2 Cloud shape: Long 10000 @1.1000 + Short 10000 @1.1002, ledger equity 998, High 1.1100, Low 1.0900 (was 1198).
            var a = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("IA1285_M5_PH2", requireMatureSignal: false));
            a.ReconstructFromBrokerLedger(Led(0, E, E, null, null), initialBalanceOverrideEur: E);
            a.EvaluateClosedBarTimestamp(T10, new[] { CQ("EURUSD", T10, 1.1000m, 1.1002m, 1.1100m, 1.0900m, true) },
                Led(T10, E, 998m, null, new[] { Pos("L", "EURUSD", 1, 10_000m, Entry, 1.1000m), Pos("S", "EURUSD", -1, 10_000m, Entry, 1.1002m) }),
                candidateOverride: (_, _) => null);
            check(a.PeakEngine!.EffectivePeakEquityEur == 1000m && a.PeakEngine.DrawdownFraction == 0.002m,
                $"IA1285-M5-W3c: audit PH2 hedged Cloud shape (equity 998): peak={a.PeakEngine.EffectivePeakEquityEur} (initial 1000; the intrabar excursion is 0, never 1198), dd={a.PeakEngine.DrawdownFraction}");
        }

        // Closed deal in the bar + open position.
        // Y closed INSIDE the bar (+10m) at a price equal to the closing mark; its bar High (+150 at +30m) printed after its exit.
        var intrabarDeal = Evaluate(new[] { new Leg("X", "EURUSD", 1, 10_000m), new Leg("Y", y, 1, 10_000m, T10 + 10 * M) },
            new[] { new Spike("EURUSD", 20, 1.1100m, Px), new Spike(y, 30, 1.1150m, Px) });
        check(intrabarDeal.Parity && intrabarDeal.Core == 1100m && intrabarDeal.PhantomSumOfMaxima == 1250m,
            "IA1285-M5-W4a: deal " + y + " closed INSIDE the bar (+10m) at the closing mark + EURUSD open: realized deal, never a leg; simultaneous 1100 (never 1150/1250), Core == Replay == Cloud: " + intrabarDeal);
        // Declared residual (conservative direction): the intrabar exit happened AFTER its own extreme (+150 at +5m). Core M1 sees the
        // realizable instant (Y open at +5m) -> 1150; the H1 bar layers cannot order the exit and the extreme -> realized only, 1100.
        var intrabarDealEarlyPeak = Evaluate(new[] { new Leg("X", "EURUSD", 1, 10_000m), new Leg("Y", y, 1, 10_000m, T10 + 10 * M) },
            new[] { new Spike("EURUSD", 20, 1.1100m, Px), new Spike(y, 5, 1.1150m, Px) });
        check(intrabarDealEarlyPeak.CoreFailure is null && intrabarDealEarlyPeak.Core == 1150m && intrabarDealEarlyPeak.Replay == 1100m &&
              intrabarDealEarlyPeak.Cloud == intrabarDealEarlyPeak.Replay && intrabarDealEarlyPeak.Core >= intrabarDealEarlyPeak.Cloud,
            "IA1285-M5-W4d: intrabar exit after its own extreme: Core (restart, M1) 1150 realizable >= Replay == Cloud (H1) 1100; restart never looser than the bar layers: " + intrabarDealEarlyPeak);
        var endDeal = Evaluate(new[] { new Leg("X", "EURUSD", 1, 10_000m), new Leg("Y", y, 1, 10_000m, T11) },
            new[] { new Spike("EURUSD", 20, 1.1100m, Px), new Spike(y, 40, 1.1100m, Px) });
        check(endDeal.Parity && endDeal.Core == 1100m && endDeal.PhantomSumOfMaxima == 1200m,
            "IA1285-M5-W4b: deal " + y + " closed AT the bar close (end-of-bar exit) + EURUSD open: simultaneous legs, 1100 (never 1200), Core == Replay == Cloud: " + endDeal);
        var hedgedDeal = Evaluate(new[] { new Leg("L", "EURUSD", 1, 10_000m, T11), new Leg("S", "EURUSD", -1, 10_000m) },
            new[] { new Spike("EURUSD", 20, 1.1100m, Px), new Spike("EURUSD", 40, Px, 1.0900m) });
        check(hedgedDeal.Parity && hedgedDeal.Core == 1000m && hedgedDeal.PhantomSumOfMaxima == 1200m,
            "IA1285-M5-W4c: hedged closed LONG at the bar close + SHORT still open: same-symbol simultaneous legs, 1000 (never 1199/1200), Core == Replay == Cloud: " + hedgedDeal);

        // Live == restart (cBot form: restart-parity shadow + authentic M1 coverage) for the hedged book.
        var hedgedParity = Gate1Ia1285WitnessChecks.ParityCase(twoSymbols: false, restartGrade: true, withCoverage: true, hedged: true);
        check(hedgedParity.LivePeak == 1000m && hedgedParity.RestartPeak == hedgedParity.LivePeak && hedgedParity.RestartDd == hedgedParity.LiveDd &&
              hedgedParity.LiveOpen == hedgedParity.RestartOpen && hedgedParity.WitnessAbove == 0,
            "IA1285-W9b-5: hedged LONG + SHORT EURUSD in the cBot form: live peak == restart peak == 1000 (no 1020.20), live DD == restart DD: " + Gate1Ia1285WitnessChecks.Describe(hedgedParity));
    }

    private static void Combine(Action<bool, string> check)
    {
        var single = SimultaneousPortfolioPeak.Combine(new[] { (10m, -2m) });
        var two = SimultaneousPortfolioPeak.Combine(new[] { (10m, 0m), (9m, 0m) });
        var mixed = SimultaneousPortfolioPeak.Combine(new[] { (25m, -2.5m), (25m, -1.25m) });
        check(single == 10m && two == 10m && mixed == 23.75m && SimultaneousPortfolioPeak.Combine(Array.Empty<(decimal, decimal)>()) is null,
            $"IA1285-M5-C: SimultaneousPortfolioPeak.Combine = SUM Worst + max(Best - Worst): single={single} (Best), two={two} (not 19), mixed={mixed} (not 50), empty=null");
    }

    // MUT-M2a: an open position whose bar is stale (TimestampUtcMs != step) must never contribute its old range.
    private static void MutM2a(Action<bool, string> check)
    {
        var led = Led(T10, E, E, null, new[] { Pos("X", "EURUSD", 1, 10_000m, Entry, Px) });
        var stale = new Dictionary<string, CloudBarQuote>(StringComparer.Ordinal) { ["EURUSD"] = CQ("EURUSD", T10 - H, Px, Px, 1.1100m, Px, true) };
        var fresh = new Dictionary<string, CloudBarQuote>(StringComparer.Ordinal) { ["EURUSD"] = CQ("EURUSD", T10, Px, Px, 1.1100m, Px, true) };
        var rs = CleanSlateCloudStatelessAdapter.ComputeSimultaneousIntrabarExcursion(led, stale, T10, H);
        var rf = CleanSlateCloudStatelessAdapter.ComputeSimultaneousIntrabarExcursion(led, fresh, T10, H);
        check(rs.Excursion is null && rs.BarMissing == 1 && rs.Blocked && rf.Excursion == 100m && rf.Legs == 1,
            $"IA1285-MUT-M2a: open position with a STALE bar (ts = step - 1 h, High +100) contributes nothing (excursion={rs.Excursion?.ToString() ?? "null"}, missing={rs.BarMissing}, blocked={rs.Blocked}); control same bar at the step: {rf.Excursion}");
    }

    // MUT-M3b: the cBot config carries RestartGradeIntrabarPeak = true and every cBot adapter is built with it.
    private static void MutM3b(Action<bool, string> check)
    {
        var cfg = CleanSlateCloudConfig.CreateCBotLive("IA1285_M3B", H);
        var src = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Mxm.Cloud", "MxmCloud.CleanSlate.cs"));
        var ctorIdx = AllIndexes(src, "new CleanSlateCloudStatelessAdapter(").ToList();
        var allWired = ctorIdx.Count > 0 && ctorIdx.All(i => src.Substring(i, Math.Min(240, src.Length - i)).Contains("CreateCleanSlateLiveConfig(\"", StringComparison.Ordinal));
        check(cfg.RestartGradeIntrabarPeak && cfg.BarPeriodMs == H && cfg.Mode == OperationalCapitalMode.LiveOperational &&
              src.Contains("CleanSlateCloudConfig.CreateCBotLive(provenance, CleanSlateOrderLabel.ResolveCanonicalTimeFramePeriodMs(TimeFrame?.ToString()))", StringComparison.Ordinal) &&
              !src.Contains("RestartGradeIntrabarPeak", StringComparison.Ordinal) && allWired,
            $"IA1285-MUT-M3b: CreateCBotLive RestartGradeIntrabarPeak={cfg.RestartGradeIntrabarPeak} BarPeriodMs={cfg.BarPeriodMs}; MxmCloud.CreateCleanSlateLiveConfig delegates to it, never overrides the flag, and all {ctorIdx.Count} cBot adapters use it ({allWired})");
    }

    // MUT-M1: the cBot range-bar builder marks the real closed-bar OHLC quote IntrabarRangeObserved = true (and only that one).
    private static void MutM1(Action<bool, string> check)
    {
        var baseQuote = CQ("EURUSD", T11, Px, Px + 0.0002m, Px + 0.0002m, Px, false);
        long[] opens = { T10 - H, T10, T11 }; // index 2 = forming bar
        double[] highs = { 1.105, 1.1100, 1.2 }, lows = { 1.099, 1.0950, 1.0 };
        var q = CleanSlateBrokerLedgerBridge.TryBuildClosedBarRangeQuote(baseQuote, T10, 3, i => opens[i], i => highs[i], i => lows[i]);
        var forming = CleanSlateBrokerLedgerBridge.TryBuildClosedBarRangeQuote(baseQuote, T11, 3, i => opens[i], i => highs[i], i => lows[i]);
        var absent = CleanSlateBrokerLedgerBridge.TryBuildClosedBarRangeQuote(baseQuote, T10 + 30 * M, 3, i => opens[i], i => highs[i], i => lows[i]);
        var src = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Mxm.Cloud", "MxmCloud.CleanSlate.cs"));
        var b0 = src.IndexOf("private List<CloudBarQuote> BuildCleanSlateIntrabarRangeBars(", StringComparison.Ordinal);
        var b1 = b0 < 0 ? -1 : src.IndexOf("private void StartCleanSlateStateless()", b0, StringComparison.Ordinal);
        var body = b0 >= 0 && b1 > b0 ? src.Substring(b0, b1 - b0) : "";
        check(!baseQuote.IntrabarRangeObserved && q is not null && q.IntrabarRangeObserved && q.High == 1.1100m && q.Low == 1.0950m && q.TimestampUtcMs == T10 && q.Open is null &&
              forming is null && absent is null &&
              body.Contains("CleanSlateBrokerLedgerBridge.TryBuildClosedBarRangeQuote(", StringComparison.Ordinal) && !body.Contains("IntrabarRangeObserved", StringComparison.Ordinal),
            $"IA1285-MUT-M1: closed bar T10 -> range quote observed={q?.IntrabarRangeObserved} H={q?.High} L={q?.Low}; forming bar ignored ({forming is null}); absent bar -> none ({absent is null}); cBot builder delegates to the helper and never overrides the flag");
    }

    // MUT-M1b: the cBot OnBar evaluation passes the real range bars to EvaluateClosedBarTimestamp.
    private static void MutM1b(Action<bool, string> check)
    {
        var src = File.ReadAllText(Path.Combine(FindRepoRoot(), "src", "Mxm.Cloud", "MxmCloud.CleanSlate.cs"));
        var calls = AllIndexes(src, "EvaluateClosedBarTimestamp(").ToList();
        var allPass = calls.Count > 0 && calls.All(i =>
        {
            var end = src.IndexOf(");", i, StringComparison.Ordinal);
            var seg = src.Substring(i, (end < 0 ? src.Length : end) - i);
            return seg.Contains("intrabarRangeBars: intrabarRangeBars,", StringComparison.Ordinal);
        });
        var built = src.Contains("var intrabarRangeBars = BuildCleanSlateIntrabarRangeBars(closedBarOpenMs, barPeriodMs, bars, symQuote, currentBars, ledger);", StringComparison.Ordinal);
        check(allPass && built,
            $"IA1285-MUT-M1b: cBot OnBar builds intrabarRangeBars from BuildCleanSlateIntrabarRangeBars ({built}) and every EvaluateClosedBarTimestamp call ({calls.Count}) passes intrabarRangeBars ({allPass})");
    }

    private static IEnumerable<int> AllIndexes(string s, string needle)
    {
        for (var i = s.IndexOf(needle, StringComparison.Ordinal); i >= 0; i = s.IndexOf(needle, i + needle.Length, StringComparison.Ordinal))
            yield return i;
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "src", "Mxm.Cloud", "MxmCloud.CleanSlate.cs")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate repository root.");
    }
}
