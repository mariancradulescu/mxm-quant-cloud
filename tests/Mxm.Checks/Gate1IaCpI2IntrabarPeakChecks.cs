// MXM resume 2026-12-24 — IA-CP-i2 (TEAM_DIRECTION_2026-12-24_2230): Cloud vs Replay intrabar floating peak observation.
// CPR9-style deterministic SYNTHETIC fixture (TrackAPrA2 stream + periodic synthetic range spikes, as on PR #1279 CPR9).
// Replay (DEFAULT ObserveIntrabarFloatingPeak=true) leads; Cloud is fed the broker ledger mirrored from the Replay book.
#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class Gate1IaCpI2IntrabarPeakChecks
{
    internal const long HourMs = 3_600_000L;
    internal const long FillTs = 2_163_600_000L;
    internal const decimal Equity = 1000m;

    internal static List<List<CleanSlateReplayBar>> Fixture()
    {
        var stream = TrackAPrA2ExecutiveParityChecks.BuildStream().Select(r => r.ToList()).ToList();
        for (var s = 0; s < stream.Count; s++)
            if (s % 60 >= 55)
            {
                // Wave 1A-2 re-baseline: the synthetic range spike extends the bar on the side of the stream regime only
                // (BuildStream: regime +1 for (s / 120) even, -1 otherwise), i.e. a favourable intrabar excursion for the
                // trend positions this fixture opens. The former two-sided ±2% spike stopped out EVERY open position (long and
                // short) on every spike window: a 4-5σ two-sided loss engine that the inert NET/equity breaker never saw (maxDD 17%)
                // and that the NET/σ breaker (Replay == Cloud) now correctly trips, leaving no equity above the initial peak and
                // therefore no intrabar-peak witness. The intrabar peak mechanism under test needs the favourable excursion only.
                var up = (s / 120) % 2 == 0;
                for (var k = 0; k < stream[s].Count; k++)
                {
                    var b = stream[s][k];
                    var mid = (b.Bid + b.Ask) / 2m;
                    stream[s][k] = up ? b with { High = Math.Max(b.High, mid * 1.02m) } : b with { Low = Math.Min(b.Low, mid * 0.98m) };
                }
            }
        return stream;
    }

    internal static CloudBarQuote ToCloud(CleanSlateReplayBar b) => new(
        TimestampUtcMs: b.TimestampUtcMs, Symbol: b.Symbol, AssetClass: b.AssetClass, Factor: b.Factor, Family: b.Family,
        Bid: b.Bid, Ask: b.Ask, High: b.High, Low: b.Low, EurPerUnitPerPrice: b.EurPerUnitPerPrice,
        MarginPerUnitEur: b.MarginPerUnitEur, EntryCostPerUnitEur: b.EntryCostPerUnitEur, CloseCostPerUnitEur: b.CloseCostPerUnitEur,
        AdverseSlippagePrice: b.AdverseSlippagePrice, GapFractionQ99: b.GapFractionQ99, CanCrossClose: b.CanCrossClose,
        MinVolumeUnits: b.MinVolumeUnits, VolumeStepUnits: b.VolumeStepUnits, MaxVolumeUnits: b.MaxVolumeUnits,
        CostBps: b.CostBps, ObservedMarketPrice: b.ObservedMarketPrice, MinimumCommissionEur: b.MinimumCommissionEur,
        SwapPerDayPerUnitEur: b.SwapPerDayPerUnitEur, Open: b.Open,
        IntrabarRangeObserved: true); // IA-1285-m4: Replay bars carry the real observed High/Low of the bar (explicit opt-in)

    private sealed record PosView(string Id, string Symbol, string Factor, int Direction, int HorizonBars, decimal VolumeUnits,
        long EntryTimeUtcMs, decimal EntryPrice, decimal StopPrice, decimal MarginEur, int BarsHeld);

    // Test-only read of the Replay book (no Replay API change; PR #1279 adds OpenPositionViews, not present on main).
    private static List<PosView> ReplayBook(CleanSlateCoreSession r)
    {
        var fld = typeof(CleanSlateCoreSession).GetField("_openPositions", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException("_openPositions");
        var list = (IList)fld.GetValue(r)!;
        var outp = new List<PosView>(list.Count);
        foreach (var o in list)
        {
            var t = o!.GetType();
            T G<T>(string n) => (T)t.GetProperty(n)!.GetValue(o)!;
            outp.Add(new PosView(G<string>("Id"), G<string>("Symbol"), G<string>("Factor"), G<int>("Direction"), G<int>("HorizonBars"),
                G<decimal>("VolumeUnits"), G<long>("EntryTimeUtcMs"), G<decimal>("EntryPrice"), G<decimal>("StopPrice"), G<decimal>("MarginEur"), G<int>("BarsHeld")));
        }
        return outp;
    }

    internal sealed record Measure(
        int Compared, int EquityDiffTs, int PeakDiffTs, long FirstPeakDiffTs, decimal ReplayPeakFinal, decimal CloudPeakFinal,
        decimal ReplayMaxPeakGap, decimal ReplayMaxDd, decimal CloudMaxDd, int Halts,
        decimal ReplayPeakAtF, decimal CloudPeakAtF, decimal ReplayDdAtF, decimal CloudDdAtF,
        string ReplayAdmittedAtF, string CloudAdmittedAtF, string ReplayDecisionsAtF, string CloudDecisionsAtF,
        int DecisionMismatches, string FirstDecisionMismatch, CleanSlateCloudStatelessAdapter Cloud, CleanSlateCoreSession Replay,
        int CloudLooserCount, string FirstCloudLooser, IReadOnlySet<long> MismatchTs,
        int CloudAboveReplayTs = 0, decimal CloudAboveReplayMax = 0m, int CloudBelowReplayTs = 0,
        int PeakDiffEpisodes = 0, int UnattributedPeakDiffEpisodes = 0);

    /// <param name="cloudKeep">IA-1285 W5: (stream index, bar) -> whether Cloud receives that bar (Replay always receives the full row).</param>
    /// <param name="toRange">IA-1285 W6: observation-only real-OHLC bars passed as intrabarRangeBars (cBot MarketData.GetBars shape).</param>
    internal static Measure Run(bool replayIntrabar, Func<CleanSlateReplayBar, CloudBarQuote> toCloud, List<List<CleanSlateReplayBar>>? stream = null,
        Func<int, CleanSlateReplayBar, bool>? cloudKeep = null, Func<CleanSlateReplayBar, CloudBarQuote>? toRange = null)
    {
        int cloudAbove = 0, cloudBelow = 0; decimal cloudAboveMax = 0m; var sIdx = -1;
        stream ??= Fixture();
        var sigCfg = TrackAPrA2ExecutiveParityChecks.ParitySignalConfig();
        var rcfg = new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, Equity, "IA_CP_I2",
            RequireMatureSignal: false, ExecutiveSignalConfig: sigCfg, ObserveIntrabarFloatingPeak: replayIntrabar);
        var replay = new CleanSlateCoreSession(rcfg);
        var cloud = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("IA_CP_I2", requireMatureSignal: false) with { ExecutiveSignalConfig = sigCfg });
        cloud.ReconstructFromBrokerLedger(new CloudBrokerLedgerSnapshot("acct", "EUR", 0, Equity, Equity, 0, Equity,
            Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>()),
            initialBalanceOverrideEur: Equity);
        int compared = 0, eqDiff = 0, peakDiff = 0, halts = 0, decMis = 0; long firstPeakDiff = -1; string firstDecMis = "";
        decimal maxGap = 0m, rMaxDd = 0m, cMaxDd = 0m, rPeakF = 0m, cPeakF = 0m, rDdF = 0m, cDdF = 0m;
        string rAdmF = "", cAdmF = "", rDecF = "", cDecF = "";
        var replayDecCount = 0;
        var looser = 0; var firstLooser = ""; var misTs = new HashSet<long>();
        // Wave 1A-2 (finding W1A2-F1, pre-existing Replay defect): when several realized deals fill at the SAME bar open, Replay marks
        // the equity after each deal with the not-yet-filled same-open units still valued at the bar CLOSE quotes
        // (ComputeTotalFloatingPnlEur(currentBars)), an order-dependent state that never exists at the broker; ledger-only Cloud cannot
        // see it. A peak-difference episode is ATTRIBUTED to it when it starts at a timestamp with >= 2 Replay realized deals.
        var prevPeakDiff = false; int peakEpisodes = 0, unattributedEpisodes = 0;
        foreach (var row in stream)
        {
            sIdx++;
            var ts = row[0].TimestampUtcMs;
            replay.StepTimestamp(ts, row);
            var eq = replay.ExecutiveDecisions[^1].Partition.EquityEur;
            var res0 = replay.BuildResult();
            var sameOpenMultiFill = res0.BrokerRealizedDeals.Count(d => d.TimestampUtcMs == ts) >= 2;
            // Broker History fields a cBot reads (side, volume, entry time, entry/closing price) mirrored from the Replay closed cycle.
            var deals = res0.BrokerRealizedDeals.Where(d => d.TimestampUtcMs <= ts)
                .Select(d =>
                {
                    var c = res0.ClosedCycles.FirstOrDefault(x => x.DealId == d.DealId);
                    // IA-1285-M2: Replay stamps a deal with the OPEN time of the bar whose close executed it; a broker stamps it at the
                    // execution instant, i.e. the bar close (ts + 1 h). The mirrored broker History uses the broker convention.
                    return new CloudBrokerDealRaw(d.DealId + 1, d.TimestampUtcMs + HourMs, d.Symbol, d.NetProfitEur, AfterSameTimestampCashFlows: d.AfterSameTimestampCashFlows,
                        EntryTimeUtcMs: c?.EntryTimeUtcMs, EntryPrice: c?.EntryPrice, ClosingPrice: c?.ExitPrice, Direction: c?.Direction, VolumeUnits: c?.VolumeUnits,
                        // Wave 1A-2: the cBot also reads the position Label from History (MxmCloud.CleanSlate.cs, Label: h.Label); the
                        // stateless Cloud breaker prices each cycle in σ units from it, exactly as the open-position mirror below.
                        Label: c is null ? null : CleanSlateOrderLabel.Format(c.HorizonBars, c.Symbol, c.Direction, c.EntryTimeUtcMs));
                }).ToList();
            var pos = ReplayBook(replay).Where(p => p.EntryTimeUtcMs < ts).Select(p =>
            {
                var b = row.FirstOrDefault(x => x.Symbol == p.Symbol) ?? row[0];
                return new CloudBrokerOpenPositionRaw(p.Id, p.Symbol, p.Factor, "TREND", p.Direction, p.VolumeUnits, p.EntryTimeUtcMs,
                    p.EntryPrice, p.StopPrice, b.AdverseSlippagePrice, b.EurPerUnitPerPrice, b.GapFractionQ99, b.CanCrossClose,
                    0m, 0m, 0m, 0m, p.MarginEur, 0m, p.BarsHeld, CleanSlateOrderLabel.Format(p.HorizonBars, p.Symbol, p.Direction, p.EntryTimeUtcMs));
            }).ToList();
            var bal = Equity + deals.Sum(d => d.NetProfitEur);
            if (pos.Count > 0) pos[0] = pos[0] with { FloatingNetProfitEur = eq - bal };
            var m = pos.Sum(p => p.MarginEur);
            var led = new CloudBrokerLedgerSnapshot("acct", "EUR", ts, bal, eq, m, eq - m, Array.Empty<CloudBrokerCashFlowRaw>(), deals, pos);
            var si = sIdx;
            var cloudRow = row.Where(b => cloudKeep is null || cloudKeep(si, b)).ToList();
            var res = cloud.EvaluateClosedBarTimestamp(ts, cloudRow.Select(toCloud).ToList(), led,
                intrabarRangeBars: toRange is null ? null : cloudRow.Select(toRange).ToList());
            if (res.State != CloudStatelessOperationalState.Operational) halts++;

            var rDecs = res0.Decisions.Skip(replayDecCount).ToList();
            replayDecCount = res0.Decisions.Count;
            compared++;
            var rPeak = rDecs.Count > 0 ? rDecs[0].EffectivePeakEquityEur : replay.PeakEngine.EffectivePeakEquityEur;
            var cPeak = cloud.PeakEngine!.EffectivePeakEquityEur;
            var rEq = rDecs.Count > 0 ? rDecs[0].EquityEur : eq;
            if (rDecs.Count > 0 && res.Decisions.Count > 0)
            {
                if (rDecs[0].EquityEur != res.Decisions[0].EquityEur) eqDiff++;
                var peakDiffHere = rDecs[0].EffectivePeakEquityEur != res.Decisions[0].EffectivePeakEquityEur;
                if (peakDiffHere && !prevPeakDiff)
                {
                    peakEpisodes++;
                    if (!sameOpenMultiFill) unattributedEpisodes++;
                }
                prevPeakDiff = peakDiffHere;
                if (peakDiffHere)
                {
                    peakDiff++;
                    if (firstPeakDiff < 0) firstPeakDiff = ts;
                    maxGap = Math.Max(maxGap, rDecs[0].EffectivePeakEquityEur - res.Decisions[0].EffectivePeakEquityEur);
                }
                rMaxDd = Math.Max(rMaxDd, rDecs.Max(d => d.DrawdownFraction));
                cMaxDd = Math.Max(cMaxDd, res.Decisions.Max(d => d.DrawdownFraction));
                static string Sig(string s, int h, bool a, string reason, decimal v) => s + "/h" + h.ToString(CultureInfo.InvariantCulture) + ":" + (a ? "ADMIT " + v.ToString("0.########", CultureInfo.InvariantCulture) : reason);
                var rs = string.Join(";", rDecs.Select(d => Sig(d.Symbol, d.Horizon, d.Admitted, d.Reason, d.VolumeUnits)).OrderBy(x => x, StringComparer.Ordinal));
                var cs = string.Join(";", res.Decisions.Select(d => Sig(d.Symbol, d.HorizonBars, d.Admitted, d.Reason, d.VolumeUnits)).OrderBy(x => x, StringComparer.Ordinal));
                // Cloud looser than Replay: admits a (symbol, horizon) Replay rejects, or admits a larger volume.
                foreach (var cd in res.Decisions.Where(x => x.Admitted))
                {
                    var rd = rDecs.FirstOrDefault(x => x.Symbol == cd.Symbol && x.Horizon == cd.HorizonBars);
                    if (rd is null || !rd.Admitted || cd.VolumeUnits > rd.VolumeUnits)
                    {
                        looser++;
                        if (firstLooser.Length == 0) firstLooser = ts.ToString(CultureInfo.InvariantCulture) + " " + cd.Symbol + "/h" + cd.HorizonBars.ToString(CultureInfo.InvariantCulture) +
                            " R=" + (rd is null ? "none" : rd.Admitted ? "ADMIT " + rd.VolumeUnits.ToString("0.########", CultureInfo.InvariantCulture) : rd.Reason) +
                            " C=ADMIT " + cd.VolumeUnits.ToString("0.########", CultureInfo.InvariantCulture);
                    }
                }
                if (rs != cs) { misTs.Add(ts); decMis++; if (firstDecMis.Length == 0) firstDecMis = ts.ToString(CultureInfo.InvariantCulture) + " R[" + rs + "] C[" + cs + "]"; }
                if (ts == FillTs)
                {
                    rPeakF = rDecs[0].EffectivePeakEquityEur; cPeakF = res.Decisions[0].EffectivePeakEquityEur;
                    rDdF = rDecs[0].DrawdownFraction; cDdF = res.Decisions[0].DrawdownFraction;
                    rDecF = rs; cDecF = cs;
                    rAdmF = string.Join(";", rDecs.Where(d => d.Admitted).Select(d => Sig(d.Symbol, d.Horizon, true, "", d.VolumeUnits)).OrderBy(x => x, StringComparer.Ordinal));
                    cAdmF = string.Join(";", res.Decisions.Where(d => d.Admitted).Select(d => Sig(d.Symbol, d.HorizonBars, true, "", d.VolumeUnits)).OrderBy(x => x, StringComparer.Ordinal));
                }
            }
            if (res.State == CloudStatelessOperationalState.Operational)
            {
                if (cPeak > rPeak) { cloudAbove++; cloudAboveMax = Math.Max(cloudAboveMax, cPeak - rPeak); }
                else if (cPeak < rPeak) cloudBelow++;
            }
            _ = rEq;
        }
        return new Measure(compared, eqDiff, peakDiff, firstPeakDiff, replay.PeakEngine.EffectivePeakEquityEur, cloud.PeakEngine!.EffectivePeakEquityEur,
            maxGap, rMaxDd, cMaxDd, halts, rPeakF, cPeakF, rDdF, cDdF, rAdmF, cAdmF, rDecF, cDecF, decMis, firstDecMis, cloud, replay, looser, firstLooser, misTs,
            cloudAbove, cloudAboveMax, cloudBelow, peakEpisodes, unattributedEpisodes);
    }

    internal static string Describe(string tag, Measure x) =>
        $"{tag}: compared={x.Compared} eqDiffTs={x.EquityDiffTs} peakDiffTs={x.PeakDiffTs} firstPeakDiff={x.FirstPeakDiffTs} maxReplayMinusCloudPeak={x.ReplayMaxPeakGap} " +
        $"finalPeak R={x.ReplayPeakFinal} C={x.CloudPeakFinal} maxDD R={x.ReplayMaxDd} C={x.CloudMaxDd} halts={x.Halts} | F={FillTs}: peak R={x.ReplayPeakAtF} C={x.CloudPeakAtF} " +
        $"DD R={x.ReplayDdAtF} C={x.CloudDdAtF} admitted R=[{x.ReplayAdmittedAtF}] C=[{x.CloudAdmittedAtF}] decisions R=[{x.ReplayDecisionsAtF}] C=[{x.CloudDecisionsAtF}] decisionMismatchTs={x.DecisionMismatches} first={x.FirstDecisionMismatch} cloudLooser={x.CloudLooserCount} firstLooser={x.FirstCloudLooser} " +
        $"peakEpisodes={x.PeakDiffEpisodes} unattributed={x.UnattributedPeakDiffEpisodes} cloudAboveTs={x.CloudAboveReplayTs}";

    public static int RunVerbose()
    {
        int failures = 0, passes = 0;
        void C(bool ok, string name) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (ok) passes++; else failures++; }
        try { Probe(Console.WriteLine); } catch (Exception ex) { C(false, "PROBE_EXCEPTION:" + ex); }
        try { Run(C); } catch (Exception ex) { C(false, "IACPI2_EXCEPTION:" + ex); }
        Console.WriteLine($"GATE1_IA_CP_I2 passes={passes} failures={failures}");
        return failures;
    }

    // BEFORE = main 8657a767 behaviour: Cloud observes ledger equity only (quotes declare no intrabar range).
    internal static CloudBarQuote ToCloudNoRange(CleanSlateReplayBar b) => ToCloud(b) with { IntrabarRangeObserved = false };

    internal static void Probe(Action<string> log)
    {
        log(Describe("BEFORE_REPLAY_TRUE_CLOUD_LEDGER_ONLY", Run(true, ToCloudNoRange)));
        log(Describe("AFTER_REPLAY_TRUE_CLOUD_INTRABAR", Run(true, ToCloud)));
        log(Describe("CONTROL_REPLAY_FALSE_CLOUD_LEDGER_ONLY", Run(false, ToCloudNoRange)));
        log(Describe("CONTROL_REPLAY_FALSE_CLOUD_INTRABAR", Run(false, ToCloud)));
    }

    internal static void Run(Action<bool, string> check)
    {
        var d = new CleanSlateReplayConfig(OperationalCapitalMode.LiveOperational, Equity, "IA_CP_I2");
        check(d.ObserveIntrabarFloatingPeak && CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.LiveOperational, Equity, "IA_CP_I2").ObserveIntrabarFloatingPeak,
            "IA-CP-I2-0: Replay ObserveIntrabarFloatingPeak default (and strict broker parity) remains true");

        var before = Run(true, ToCloudNoRange);
        check(before.PeakDiffTs > 0 && before.ReplayMaxPeakGap > 0m && before.CloudLooserCount > 0 && before.ReplayMaxDd > before.CloudMaxDd,
            "IA-CP-I2-1: BEFORE (Cloud ledger-only peak) reproduces the divergence: " + Describe("before", before));

        var after = Run(true, ToCloud);
        check(after.Halts == 0 && after.EquityDiffTs == 0 && after.PeakDiffTs == 0 && after.ReplayPeakFinal == after.CloudPeakFinal &&
              after.ReplayMaxDd == after.CloudMaxDd && after.ReplayPeakAtF == after.CloudPeakAtF && after.ReplayDdAtF == after.CloudDdAtF,
            "IA-CP-I2-2: AFTER Cloud effective peak and DD equal Replay intrabar peak at every compared timestamp: " + Describe("after", after));
        var ctlOff = Run(false, ToCloudNoRange);
        // Peak-independent residual (decision paths outside peak observation) is measured by the control Replay(no intrabar) vs Cloud(ledger-only).
        check(after.CloudLooserCount == 0 && after.MismatchTs.IsSubsetOf(ctlOff.MismatchTs) && after.ReplayAdmittedAtF == after.CloudAdmittedAtF && after.ReplayDecisionsAtF == after.CloudDecisionsAtF,
            $"IA-CP-I2-3: AFTER admitted set and volumes identical Replay == Cloud at F and never looser anywhere; no peak-induced decision mismatch (after={after.DecisionMismatches}, controlResidual={ctlOff.DecisionMismatches}, looser={after.CloudLooserCount})");
        check(after.Cloud.IntrabarPeakObservationCount > 0 && after.Cloud.IntrabarPeakClosedAtBarCloseCount > 0 && after.Cloud.IntrabarPeakRangeNotObservedCount == 0 && after.Cloud.IntrabarPeakEntryInsideBarCount == 0,
            $"IA-CP-I2-4: Cloud intrabar observations counted, incl. positions closed at the bar closing mark (observed={after.Cloud.IntrabarPeakObservationCount}, closedAtBarClose={after.Cloud.IntrabarPeakClosedAtBarCloseCount}, noRange={after.Cloud.IntrabarPeakRangeNotObservedCount}, entryInsideBar={after.Cloud.IntrabarPeakEntryInsideBarCount}, barMissing={after.Cloud.IntrabarPeakBarMissingCount})");
        check(before.CloudLooserCount > 0,
            $"IA-CP-I2-1b: BEFORE Cloud admits more than Replay (looser decisions={before.CloudLooserCount}, first: {before.FirstCloudLooser})");

        // Wave 1A-2 re-baseline: with the favourable-excursion fixture the control path reaches new equity highs while several deals
        // fill at the same open; Replay then marks an order-dependent intra-open state (finding W1A2-F1, pre-existing, open). Every
        // control peak-difference episode must be attributed to it, with equity, decisions and admissions identical and Cloud never
        // above Replay; any other peak difference still fails.
        Console.WriteLine($"W1A2_F1_OPEN_DEFECT control peakDiffTs={ctlOff.PeakDiffTs} episodes={ctlOff.PeakDiffEpisodes} unattributed={ctlOff.UnattributedPeakDiffEpisodes} maxReplayMinusCloudPeak={ctlOff.ReplayMaxPeakGap}");
        check((ctlOff.PeakDiffTs == 0 || (ctlOff.UnattributedPeakDiffEpisodes == 0 && ctlOff.CloudAboveReplayTs == 0 && ctlOff.EquityDiffTs == 0 &&
               ctlOff.DecisionMismatches == 0 && ctlOff.CloudLooserCount == 0 && ctlOff.Halts == 0)) &&
              after.ReplayPeakFinal >= ctlOff.ReplayPeakFinal && after.ReplayMaxDd >= ctlOff.ReplayMaxDd,
            $"IA-CP-I2-5: control: Replay without intrabar == Cloud ledger-only except W1A2-F1 same-open multi-fill marks (episodes={ctlOff.PeakDiffEpisodes}, unattributed={ctlOff.UnattributedPeakDiffEpisodes}, eqDiffTs={ctlOff.EquityDiffTs}, decisionMismatchTs={ctlOff.DecisionMismatches}, looser={ctlOff.CloudLooserCount}, cloudAboveTs={ctlOff.CloudAboveReplayTs}); Replay intrabar peak/DD never lower than without (Replay observation not reduced)");

        CashFlowAndNoInventedPeak(check);
        Gate1Ia1285WitnessChecks.Run(check);
        Gate1Ia1285M5SimultaneousPeakChecks.Run(check);
    }

    // Deterministic single-position scenarios: no invented peak, cash-flow adjusted HWM preserved under intrabar observation.
    private static (CleanSlateCloudStatelessAdapter A, CloudBarEvaluationResult R) Step(bool range, bool rangeObserved, long entryAt,
        string? flowType, decimal flowAmount)
    {
        var src = Fixture()[0].Single(b => b.Symbol == "EURUSD");
        const long ts = 10 * HourMs;
        var bar = ToCloud(src with { TimestampUtcMs = ts, Bid = 1.1000m, Ask = 1.1002m, High = range ? 1.1100m : 1.1000m, Low = 1.0990m, Open = null, EurPerUnitPerPrice = 1m })
            with { IntrabarRangeObserved = rangeObserved };
        var cloud = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("IA_CP_I2_CF", requireMatureSignal: false));
        cloud.ReconstructFromBrokerLedger(new CloudBrokerLedgerSnapshot("acct", "EUR", 0, Equity, Equity, 0, Equity,
            Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>()), initialBalanceOverrideEur: Equity);
        var signed = flowType == "Withdrawal" ? -flowAmount : flowAmount;
        var flows = flowType is null ? Array.Empty<CloudBrokerCashFlowRaw>()
            : new[] { new CloudBrokerCashFlowRaw(77L, ts - 1000L, flowType, signed, BalanceAfterEur: Equity + signed, PreCashFlowEquityEur: Equity) };
        var bal = Equity + (flowType is null ? 0m : signed);
        var pos = new CloudBrokerOpenPositionRaw("P1", "EURUSD", src.Factor, "TREND", 1, 10_000m, entryAt, 1.1000m, 1.0800m,
            src.AdverseSlippagePrice, 1m, src.GapFractionQ99, src.CanCrossClose, 0m, 0m, 0m, 0m, 10m, 0m, 1, CleanSlateOrderLabel.Format(24, "EURUSD", 1, entryAt));
        var led = new CloudBrokerLedgerSnapshot("acct", "EUR", ts, bal, bal, 10m, bal - 10m, flows, Array.Empty<CloudBrokerDealRaw>(), new[] { pos });
        var r = cloud.EvaluateClosedBarTimestamp(ts, new[] { bar }, led, candidateOverride: (_, _) => null);
        return (cloud, r);
    }

    private static void CashFlowAndNoInventedPeak(Action<bool, string> check)
    {
        const long held = 5 * HourMs;
        var flat = Step(false, true, held, null, 0m);
        var rng = Step(true, true, held, null, 0m);
        var e0 = flat.A.PeakEngine!; var e1 = rng.A.PeakEngine!;
        // Long 10000 units, Bid 1.1000 -> High 1.1100, fx 1: excursion 100 EUR above E=1000 => peak 1100, DD = 100/1100.
        check(flat.R.State == CloudStatelessOperationalState.Operational && rng.R.State == CloudStatelessOperationalState.Operational &&
              e0.EffectivePeakEquityEur == 1000m && e1.EffectivePeakEquityEur == 1100m && e1.CurrentEquityEur == 1000m &&
              e1.DrawdownFraction == 100m / 1100m,
            $"IA-CP-I2-6: single long, High above Bid: Cloud peak = E + intrabar excursion (flat={e0.EffectivePeakEquityEur}, range={e1.EffectivePeakEquityEur}, equity={e1.CurrentEquityEur}, dd={e1.DrawdownFraction})");

        var noRange = Step(true, false, held, null, 0m);
        var inside = Step(true, true, 10 * HourMs + 1L, null, 0m);
        check(noRange.A.PeakEngine!.EffectivePeakEquityEur == 1000m && noRange.A.IntrabarPeakRangeNotObservedCount == 1 && noRange.A.IntrabarPeakObservationCount == 0 &&
              inside.A.PeakEngine!.EffectivePeakEquityEur == 1000m && inside.A.IntrabarPeakEntryInsideBarCount == 1,
            $"IA-CP-I2-7: no invented peak: quote without observed range (cBot Ask/Bid capture) or position entered after the bar open is not intrabar-marked (noRange={noRange.A.PeakEngine!.EffectivePeakEquityEur}, inside={inside.A.PeakEngine!.EffectivePeakEquityEur})");

        var wFlat = Step(false, true, held, "Withdrawal", 400m);
        var dFlat = Step(false, true, held, "Deposit", 500m);
        check(wFlat.R.State == CloudStatelessOperationalState.Operational && dFlat.R.State == CloudStatelessOperationalState.Operational &&
              wFlat.A.PeakEngine!.DrawdownFraction == 0m && dFlat.A.PeakEngine!.DrawdownFraction == 0m &&
              wFlat.A.PeakEngine!.PeakNavPerUnit == e0.PeakNavPerUnit && dFlat.A.PeakEngine!.PeakNavPerUnit == e0.PeakNavPerUnit,
            $"IA-CP-I2-8: cash-flow HWM preserved without excursion: withdrawal is not drawdown, deposit is not profit (ddW={wFlat.A.PeakEngine!.DrawdownFraction}, ddD={dFlat.A.PeakEngine!.DrawdownFraction}, navPeak W={wFlat.A.PeakEngine!.PeakNavPerUnit} D={dFlat.A.PeakEngine!.PeakNavPerUnit} base={e0.PeakNavPerUnit})");

        var dRng = Step(true, true, held, "Deposit", 500m);
        var wRng = Step(true, true, held, "Withdrawal", 400m);
        var ed = dRng.A.PeakEngine!; var ew = wRng.A.PeakEngine!;
        // Deposit: excursion per unit on the pre-deposit (smaller) base == no-flow peak/unit (deposit adds no peak).
        // Withdrawal: ordering of the intrabar extreme vs the flow is unknown -> smaller (post-withdrawal) base, never looser than Replay's pre-flow base.
        var replayPreFlowNav = ew.NavPerUnit + 100m / e1.Units;
        check(ed.PeakNavPerUnit == e1.PeakNavPerUnit && ed.DrawdownFraction == e1.DrawdownFraction &&
              ew.PeakNavPerUnit == ew.NavPerUnit + 100m / ew.Units && ew.PeakNavPerUnit >= replayPreFlowNav && ew.DrawdownFraction < CashFlowAdjustedPeakEngine.HardDrawdownLimitFraction,
            $"IA-CP-I2-9: cash-flow units under intrabar excursion: deposit peak/unit == no-flow ({ed.PeakNavPerUnit} vs {e1.PeakNavPerUnit}, dd {ed.DrawdownFraction}); withdrawal uses the smaller base, >= Replay pre-flow form ({ew.PeakNavPerUnit} >= {replayPreFlowNav}, dd {ew.DrawdownFraction})");
    }
}
