// MXM Val 1C (R3 v3 §6B, DIRECTOR ask-eziedt): minimum-lot lockout and the re-entry reserve.
// Property checks over the SINGLE Core authority (NativeContinuousRiskAllocator.Evaluate) and over the exact allocator objects
// Replay (CleanSlateCoreSession.Allocator) and Cloud (CleanSlateCloudStatelessAdapter.Allocator) own.
// Synthetic, deterministic, no market data, no economic qualification (economic status UNDEMONSTRATED).
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class Wave1cMinLotLockoutChecks
{
    internal static int StatesScanned { get; private set; }

    // Fixtures copied literally from tests/Mxm.Checks/CleanSlateMhTsrChecks.cs (EURUSD/US500 :1622-1625 - the r3-v3-probe fixture;
    // XAUUSD :1593-1594; ETHUSD flash :1599-1600). The probe's EURUSD/US500 are the E557/E558 lockout witnesses.
    internal static readonly CleanSlateCandidate EurUsd = new("EURUSD", "USD", "MH-TSR", 1, 1.08m, 0.0054m, 0.0005m, 0.925926m, 0.002m, true,
        0.00003m, 0.00003m, 0.02m, 0.0002m, 0.003m, 0.033m, 1000m, 1000m, 100000m, 0.25d, 1.08m);
    internal static readonly CleanSlateCandidate Us500 = new("US500", "INDEX_EU_US", "MH-TSR", 1, 5800m, 29m, 2.9m, 0.92m, 0.005m, true,
        0.05m, 0.05m, 90m, 1m, 20m, 250m, 0.01m, 0.01m, 100m, 0.25d, 5800m);
    internal static readonly CleanSlateCandidate XauUsd = new("XAUUSD", "METAL", "MH-TSR", 1, 2600m, 13m, 1.3m, 0.92m, 0.004m, true,
        0.05m, 0.05m, 40m, 1m, 10m, 120m, 0.01m, 0.01m, 100m, 0.20d, 2600m);
    internal static readonly CleanSlateCandidate EthUsd = new("ETHUSD", "CRYPTO", "MH-TSR", 1, 3000m, 15m, 1.5m, 0.92m, 0m, false,
        0.05m, 0.05m, 50m, 1m, 12m, 100m, 0.01m, 0.01m, 100m, 0.20d, 3000m);
    internal static readonly CleanSlateCandidate[] Fixtures = { EurUsd, Us500, XauUsd, EthUsd };
    internal static readonly decimal[] Peaks = { 300m, 325.1836047152m, 400m };

    // INDEPENDENT oracle (no production helper): u (stop + slip) cv + u p cv max(declared gap, OWNER class floor literal) + close + entry.
    private static decimal ClassFloorLiteral(string symbol) => symbol switch
    {
        "EURUSD" => 0.020m, "US500" => 0.025m, "XAUUSD" => 0.030m, "ETHUSD" => 0.050m,
        _ => throw new ArgumentException(symbol),
    };
    internal static decimal OracleWcl(CleanSlateCandidate c, decimal u) =>
        u * (c.StopDistancePrice + c.AdverseSlippagePrice) * c.EurPerUnitPerPrice +
        u * c.ReferencePrice * c.EurPerUnitPerPrice * Math.Max(c.GapFractionQ99, ClassFloorLiteral(c.Symbol)) +
        u * (c.CloseCostPerUnitEur + c.EntryCostPerUnitEur);
    private static decimal OracleFloor(decimal peak) => 0.72m * peak;

    private interface ISurface { string Name { get; } CleanSlateDecision Eval(decimal equity, IReadOnlyList<CleanSlateExposure> book, CleanSlateCandidate c); }

    private sealed class CoreFresh(decimal peak) : ISurface
    {
        public string Name => "Core";
        public CleanSlateDecision Eval(decimal e, IReadOnlyList<CleanSlateExposure> b, CleanSlateCandidate c) =>
            new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(peak, "W1C_CORE")).Evaluate(e, 0m, b, c);
    }

    private sealed class DualSurface(string name, DualModeContinuousRiskAllocator alloc) : ISurface
    {
        public string Name => name;
        public CleanSlateDecision Eval(decimal e, IReadOnlyList<CleanSlateExposure> b, CleanSlateCandidate c) => alloc.Evaluate(e, 0m, b, c);
    }

    private static ISurface Replay(decimal peak)
    {
        var s = new CleanSlateCoreSession(CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.HistoricalQualification, 300m, "W1C_REPLAY"),
            candidateOverride: (_, _) => null);
        s.PeakEngine.ObserveEquity(peak);
        return new DualSurface("Replay", s.Allocator);
    }

    private static ISurface Cloud(decimal peak)
    {
        var a = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational());
        var led = new CloudBrokerLedgerSnapshot("pepperstone:W1C", "EUR", 1_736_157_600_000L, 300m, 300m, 0m, 300m,
            Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), Array.Empty<CloudBrokerOpenPositionRaw>(), Array.Empty<CloudBrokerPendingOrderRaw>());
        a.ReconstructFromBrokerLedger(led);
        a.PeakEngine!.ObserveEquity(peak);
        return new DualSurface("Cloud", a.Allocator!);
    }

    private static string Sig(CleanSlateDecision d) => (d.Admitted ? "A" : "R") + ":" + d.Reason + ":" + d.VolumeUnits.ToString("0.##########", CultureInfo.InvariantCulture);

    internal static void Run(Action<bool, string> check)
    {
        var cfg = ContinuousRiskConfig.Canonical;
        var empty = Array.Empty<CleanSlateExposure>();
        var wclMin = Fixtures.ToDictionary(c => c.Symbol, c => OracleWcl(c, c.MinVolumeUnits));
        var cheapest = Fixtures.OrderBy(c => wclMin[c.Symbol]).First();

        // ---- W1C-0: the single authority's min-lot WCL equals the independent oracle; R = 1 x WCL_min (derived) --------------------
        check(Fixtures.All(c => NativeContinuousRiskAllocator.CandidateWorstCaseLossEur(cfg, c, c.MinVolumeUnits) == wclMin[c.Symbol] &&
                                NativeContinuousRiskAllocator.ReentryReserveEur(cfg, c) == wclMin[c.Symbol]) && NativeContinuousRiskAllocator.ReentryReserveLots == 1m,
            "W1C-0: Core min-lot WCL == independent oracle (stop + slip + class gap floor + costs) and re-entry reserve R == 1 x WCL_min for every fixture (" +
            string.Join(", ", Fixtures.Select(c => c.Symbol + "=" + wclMin[c.Symbol].ToString("0.####", CultureInfo.InvariantCulture))) + ")");

        // ---- W1C-A: empty-book scan, 0.01 EUR step, E in [0.70 P, P] x peaks x fixtures, Core == Replay == Cloud ------------------
        int states = 0, mismatches = 0, wrongSide = 0, blockedUnderEps = 0, universeStates = 0, unsafeAdmits = 0;
        string firstMismatch = "", firstWrong = "", firstUnsafe = "";
        var firstBlock = new Dictionary<(decimal, string), decimal>();
        foreach (var peak in Peaks)
        {
            var surfaces = new[] { (ISurface)new CoreFresh(peak), Replay(peak), Cloud(peak) };
            var floor = OracleFloor(peak);
            var hard = 0.70m * peak;
            // epsilon (derived, R3 v3 §6B.2): eps = SafetyBufferFraction + WCL_min* / P, WCL_min* = cheapest fixture's min-lot WCL.
            // DD < 30% - eps  <=>  E > F + WCL_min*: the largest region a minimum-lot entry can occupy without breaching F after its
            // modeled worst case. Below it a blocked empty book is MANDATORY (any admission could end below F, R3 v3 §6B.3).
            var eps = NativeContinuousRiskAllocator.SafetyBufferFraction + wclMin[cheapest.Symbol] / peak;
            var top = Math.Floor(peak * 100m) / 100m;
            for (var e = top; e >= hard; e -= 0.01m)
            {
                var anyAdmit = false;
                foreach (var c in Fixtures)
                {
                    var ds = surfaces.Select(s => s.Eval(e, empty, c)).ToArray();
                    states++;
                    var sig0 = Sig(ds[0]);
                    if (ds.Any(d => Sig(d) != sig0)) { mismatches++; if (firstMismatch.Length == 0) firstMismatch = $"P={peak} E={e} {c.Symbol}: " + string.Join(" | ", ds.Select(Sig)); }
                    var admit = ds[0].Admitted;
                    anyAdmit |= admit;
                    var mustAdmit = e - wclMin[c.Symbol] >= floor;
                    if (admit != mustAdmit) { wrongSide++; if (firstWrong.Length == 0) firstWrong = $"P={peak} E={e} {c.Symbol} admitted={admit} mustAdmit={mustAdmit} ({ds[0].Reason})"; }
                    if (!admit && !firstBlock.ContainsKey((peak, c.Symbol))) firstBlock[(peak, c.Symbol)] = e;
                    foreach (var d in ds.Where(d => d.Admitted))
                        if (e - OracleWcl(c, d.VolumeUnits) < floor || (!d.ReentryException && e - OracleWcl(c, d.VolumeUnits) < floor + wclMin[c.Symbol]) ||
                            (d.ReentryException && d.VolumeUnits != c.MinVolumeUnits))
                        { unsafeAdmits++; if (firstUnsafe.Length == 0) firstUnsafe = $"P={peak} E={e} {c.Symbol} vol={d.VolumeUnits} re={d.ReentryException}"; }
                }
                if (1m - e / peak < 0.30m - eps) { universeStates++; if (!anyAdmit) blockedUnderEps++; }
            }
        }
        StatesScanned = states;
        check(mismatches == 0,
            $"W1C-A1: empty-book scan, Core == Replay == Cloud on every state (admitted, reason, volume): {states} (state x symbol) evaluations per surface, mismatches={mismatches} {firstMismatch}");
        check(wrongSide == 0,
            $"W1C-A2: tight per-symbol characterization - an empty book admits a minimum-lot entry iff E - WCL_min >= F = 0.72 P (gap included), never more, never less: violations={wrongSide} {firstWrong}");
        check(blockedUnderEps == 0 && universeStates > 0,
            $"W1C-A3 (property, DIRECTOR ask-eziedt): NO empty-book state with DD < 30% - eps is permanently blocked (eps = 0.02 + WCL_min*/P, cheapest {cheapest.Symbol} WCL_min* = {wclMin[cheapest.Symbol]:0.####} EUR): universe states scanned={universeStates}, blocked={blockedUnderEps}");

        // ---- W1C-B: safety - no admission (including the single re-entry exception) can end below F in the modeled worst case --------
        check(unsafeAdmits == 0,
            $"W1C-B1: every admitted empty-book decision on Core/Replay/Cloud keeps E - oracle WCL(vol, gap included) >= F; non-exception admissions keep >= F + R; the exception is exactly one minimum lot: violations={unsafeAdmits} {firstUnsafe}");
        {
            // Greedy multi-position books (Pending), 0.25 EUR grid: every admission keeps E - sum oracle WCL >= F (+ R unless the exception).
            int admits = 0, viol = 0, exceptionsOnNonEmpty = 0; string firstViol = "";
            foreach (var peak in Peaks)
            {
                var floor = OracleFloor(peak);
                for (var e = Math.Floor(peak); e >= 0.70m * peak; e -= 0.25m)
                {
                    var al = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(peak, "W1C_BOOK"));
                    var book = new List<CleanSlateExposure>();
                    var oracleHeld = 0m;
                    for (var round = 0; round < 3; round++)
                        foreach (var c in Fixtures)
                        {
                            var d = al.Evaluate(e, 0m, book, c);
                            if (!d.Admitted) continue;
                            admits++;
                            if (d.ReentryException && book.Count > 0) exceptionsOnNonEmpty++;
                            var w = OracleWcl(c, d.VolumeUnits);
                            var need = floor + (d.ReentryException ? 0m : wclMin[c.Symbol]);
                            if (e - oracleHeld - w < need) { viol++; if (firstViol.Length == 0) firstViol = $"P={peak} E={e} {c.Symbol} vol={d.VolumeUnits} held={oracleHeld:0.####}"; }
                            oracleHeld += w;
                            book.Add(NativeContinuousRiskAllocator.ToPendingExposure(c, d.VolumeUnits, "W1C-" + book.Count));
                        }
                }
            }
            check(viol == 0 && exceptionsOnNonEmpty == 0 && admits > 0,
                $"W1C-B2: multi-position books - {admits} admissions, each keeps E - sum oracle WCL (co-monotone, gap included) >= F + R, the re-entry exception only on an empty book: violations={viol}, exceptionOnNonEmptyBook={exceptionsOnNonEmpty} {firstViol}");
        }
        {
            // Fixed per-ticket minimum commission (DualMode post-check): the exception still never ends below F.
            int viol = 0, adm = 0;
            foreach (var peak in new[] { 300m, 400m })
            {
                var floor = OracleFloor(peak);
                for (var e = Math.Floor(peak); e >= 0.70m * peak; e -= 0.05m)
                    foreach (var c in Fixtures)
                    {
                        var s = new CleanSlateCoreSession(CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.HistoricalQualification, 300m, "W1C_MC"), candidateOverride: (_, _) => null);
                        s.PeakEngine.ObserveEquity(peak);
                        var d = s.Allocator.Evaluate(e, 0m, empty, c, null, minimumCommissionEur: 1.50m, estimatedSwapPerUnitEur: 0m);
                        if (!d.Admitted) continue;
                        adm++;
                        var linear = d.VolumeUnits * (c.EntryCostPerUnitEur + c.CloseCostPerUnitEur);
                        var eff = TrackACostAccounting.EffectiveRoundTripCommissionEur(d.VolumeUnits * c.EntryCostPerUnitEur, d.VolumeUnits * c.CloseCostPerUnitEur, 1.50m);
                        if (e - OracleWcl(c, d.VolumeUnits) - (eff - linear) < floor) viol++;
                    }
            }
            check(viol == 0 && adm > 0, $"W1C-B3: with a fixed 1.50 EUR per-side minimum commission (DualMode post-check) no admission ends below F in the modeled worst case: admissions={adm}, violations={viol}");
        }

        // ---- W1C-C: regression on the r3-v3-probe fixture (team/r3-v3-probe/output.txt: EURUSD blocked from E=279.80, DD 6.73%) ---------
        {
            var eur300 = firstBlock[(300m, "EURUSD")];
            var us300 = firstBlock[(300m, "US500")];
            var eurE558 = firstBlock[(325.1836047152m, "EURUSD")];
            check(eur300 == 241.52m && us300 == 217.62m && eurE558 == 259.65m && eur300 < 279.80m,
                $"W1C-C1: lockout threshold on the probe fixture is no longer 6.73% at EURUSD: first blocked E at P=300 EURUSD={eur300} (DD {(1m - eur300 / 300m):P2}; was 279.80 / 6.73% under the retired 0.40 cap), US500={us300} (DD {(1m - us300 / 300m):P2}; was 220.07), EURUSD at the E558 peak={eurE558} (was 297.93)");
            var e558 = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(325.1836047152m, "W1C_E558")).Evaluate(237.0939m, 0m, empty, Us500);
            check(e558.Admitted && e558.ReentryException && e558.VolumeUnits == Us500.MinVolumeUnits,
                $"W1C-C2: the E558 state (E=237.0939, P=325.1836, DD 27.09%) is no longer blocked for US500: one minimum-lot re-entry ({e558.Reason}, vol {e558.VolumeUnits})");
        }

        // ---- W1C-D: the peak is monotone (no decreasing peak, no reset) on the Core allocator and through Replay/Cloud ---------------
        {
            var al = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(300m, "W1C_PEAK"));
            var ok = true; var seqBlockedFrom = -1m;
            al.Evaluate(400m, 0m, empty, EurUsd);
            for (var e = 400m; e >= 280m; e -= 0.01m)
            {
                var d = al.Evaluate(e, 0m, empty, EurUsd);
                ok &= al.PeakEquityEur == 400m && al.FloorEur == 288m && d.PeakEquityEur == 400m && d.FloorEur == 288m;
                if (!d.Admitted && seqBlockedFrom < 0m) seqBlockedFrom = e;
            }
            var rep = Replay(400m); var clo = Cloud(400m);
            var dr = rep.Eval(300m, empty, EurUsd); var dc = clo.Eval(300m, empty, EurUsd);
            check(ok && seqBlockedFrom == Math.Ceiling((288m + wclMin["EURUSD"]) * 100m) / 100m - 0.01m &&
                  dr.PeakEquityEur == 400m && dc.PeakEquityEur == 400m && dr.FloorEur == 288m && dc.FloorEur == 288m,
                $"W1C-D1: peak never decreases on a single allocator evaluated at falling equity (peak 400, floor 288 kept; sequential first block E={seqBlockedFrom}) and Replay/Cloud keep peak 400 / floor 288 at E=300 (replay peak {dr.PeakEquityEur}, cloud peak {dc.PeakEquityEur})");
        }

        // ---- W1C-E: the retired fixed caps stay retired -----------------------------------------------------------------------------
        {
            var al = new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(300m, "W1C_CAP"));
            var d = al.Evaluate(279.80m, 0m, empty, EurUsd);
            var probe = new[] { 279.80m, 260m, 241.53m }.Select(e => new NativeContinuousRiskAllocator(ReconstructedPeakState.Known(300m, "W1C_CAP")).Evaluate(e, 0m, empty, EurUsd)).ToArray();
            check(d.Admitted && probe.All(x => x.Admitted && x.Reason != "REJECT_FACTOR_CAP") &&
                  typeof(NativeContinuousRiskAllocator).GetField("FactorCapFraction") is null,
                $"W1C-E1: no fixed 0.40 factor cap - EURUSD admitted at E=279.80/260/241.53 (241.52 = first blocked state, C1) (P=300) where the retired cap refused ({string.Join(",", probe.Select(x => x.Reason))}); FactorCapFraction no longer exists");
        }
    }
}
