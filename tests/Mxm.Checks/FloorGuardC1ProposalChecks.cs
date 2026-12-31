using System;
using System.IO;
using System.Collections.Generic;
using Mxm.Core.CleanSlate;
using Mxm.Cloud;

/// <summary>
/// FloorGuard C1 varianta A (DIRECTOR ask-w6svy7): podeaua rezervei de slippage relativa la stop (0.001 x stop, MAI-11 M-R6-1)
/// nu se reevalueaza pe distanta CURENTA pana la stop pentru o expunere deja in carte, pentru ca aceasta distanta creste
/// la o miscare favorabila. Proprietate: o pozitie Held a carei rezerva era valida la intrare ramane in carte dupa orice
/// miscare favorabila, cat timp E - WCL >= F_t si geometria stopului este valida.
/// </summary>
internal static class FloorGuardC1ProposalChecks
{
    private static CleanSlateExposure Long(string id, decimal refPx, decimal stop, decimal slip, decimal units, decimal? initialStopDistance) =>
        new(id, "EURUSD", "FX", "MH-TSR", CleanSlateExposureKind.Held, units, refPx, stop, slip, 1.0m, 0.02m, true, 0.07m, 0m, 40m, refPx, initialStopDistance);

    private static NativeContinuousRiskAllocator Fresh(decimal peak) =>
        new(ReconstructedPeakState.Known(peak, "floorguard-c1-proposal"), ContinuousRiskConfig.Canonical);

    public static void Run(Action<bool, string> check)
    {
        const decimal entry = 1.1000m, stop = 1.0900m, initialDist = 0.0100m;
        const decimal slipQuant = 0.000055m; // 0.5 bp din 1.1000 (harness QUANT)
        const decimal slipW2 = 0.0001m;      // rezerva Wave2Eval cu spread 0.0001

        // Martor de intrare: rezerva valida la intrare.
        check(Fresh(300m).FloorGuard(300m, new[] { Long("L1", entry, stop, slipQuant, 1000m, null) }).Count == 0,
            "FGC1_ENTRY_RESERVE_VALID_NOT_CLOSED");

        // Proprietate pe grila determinista de miscari favorabile (0..20%, pas 0.25%), doua rezerve, doua volume, cu distanta initiala furnizata.
        var violations = 0; var states = 0;
        foreach (var slip in new[] { slipQuant, slipW2 })
        foreach (var units in new[] { 100m, 1000m })
        foreach (var init in new decimal?[] { initialDist }) // varianta A: proprietatea cere distanta initiala furnizata de apelant
        for (var k = 0; k <= 80; k++)
        {
            var refPx = entry * (1m + 0.0025m * k);
            var equity = 300m + (refPx - entry) * units;
            var peak = equity > 300m ? equity : 300m;
            var e = Long("L1", refPx, stop, slip, units, init);
            var wcl = NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(ContinuousRiskConfig.Canonical, e);
            var floorBinds = equity - wcl < NativeContinuousRiskAllocator.AdmissionFloorEur(peak);
            var geometryInvalid = Math.Abs(refPx - stop) / refPx > NativeContinuousRiskAllocator.MaxStopDistanceFractionOfReferencePrice;
            if (floorBinds || geometryInvalid) continue; // inchidere legitima prin floor-ul de portofoliu / geometrie
            states++;
            if (Fresh(peak).FloorGuard(equity, new[] { Long("L1", refPx, stop, slip, units, init) }).Count != 0) violations++;
        }
        check(states > 0 && violations == 0, "FGC1_PROPERTY_FAVORABLE_MOVE_NEVER_MARKS_VALID_ENTRY_RESERVE_MISSING states=" + states + " violations=" + violations);

        // Cazurile numerice din investigatie (rezerva 0.5 bp): +4.5% si +5% favorabil nu se inchid.
        check(Fresh(345.5m).FloorGuard(345.5m, new[] { Long("L1", 1.1455m, stop, slipQuant, 1000m, initialDist) }).Count == 0, "FGC1_PLUS_4_5_PCT_SLIP_0_5BP_KEPT");
        check(Fresh(355m).FloorGuard(355m, new[] { Long("L1", 1.1550m, stop, slipQuant, 1000m, initialDist) }).Count == 0, "FGC1_PLUS_5_PCT_SLIP_0_5BP_KEPT");
        // Short simetric: intrare 1.1000, stop 1.1100, pret 1.0450.
        var sh = new CleanSlateExposure("S1", "EURUSD", "FX", "MH-TSR", CleanSlateExposureKind.Held, 1000m, 1.0450m, 1.1100m, slipQuant, 1.0m, 0.02m, true, 0.07m, 0m, 40m, 1.0450m, 0.0100m);
        check(Fresh(355m).FloorGuard(355m, new[] { sh }).Count == 0, "FGC1_SHORT_MINUS_5_PCT_KEPT");

        // Evaluate: o carte cu pozitia castigatoare nu mai blocheaza un candidat nou prin REJECT_RESERVE_BELOW_MINIMUM.
        var cand = new CleanSlateCandidate("GBPUSD", "FX", "MH-TSR", 1, 1.3000m, 0.0100m, 0.0002m, 1.0m, 0.02m, true, 0.00007m, 0.00007m, 0.0002m, 0.01m, 0.04m, 0.04m, 1000m, 1000m, 100000m, 1.0, 1.3000m);
        var d = Fresh(345.5m).Evaluate(345.5m, 40m, new[] { Long("L1", 1.1455m, stop, slipQuant, 1000m, initialDist) }, cand);
        check(d.Reason != NativeContinuousRiskAllocator.RejectReserveBelowMinimum, "FGC1_EVALUATE_BOOK_WINNER_NOT_RESERVE_REJECTED reason=" + d.Reason);

        // Anti-epsilon pastrat cand distanta initiala este furnizata: rezerva sub 0.1% din stopul INITIAL ramane inchidere obligatorie.
        check(Fresh(300m).FloorGuard(300m, new[] { Long("L1", entry, 1.0000m, 0.00005m, 1000m, 0.1000m) }).Contains("L1"),
            "FGC1_INITIAL_STOP_FLOOR_STILL_ENFORCED_WHEN_SUPPLIED");
        // Anti-epsilon pe pret pastrat: rezerva sub 0.2 bp din pretul curent ramane inchidere obligatorie.
        check(Fresh(300m).FloorGuard(300m, new[] { Long("L1", entry, stop, 0.00001m, 1000m, null) }).Contains("L1"),
            "FGC1_PRICE_RELATIVE_FLOOR_STILL_ENFORCED");
        // Geometria stopului ramane fail-closed: distanta curenta > 50% din pret.
        check(Fresh(500m).FloorGuard(500m, new[] { Long("L1", 1.7000m, 0.8000m, 0.01m, 100m, null) }).Contains("L1"),
            "FGC1_STOP_GEOMETRY_OVER_50_PCT_STILL_MANDATORY_CLOSE");
        // Podeaua de gap ramane: q99 < 0.001 cu CanCrossClose ramane inchidere obligatorie.
        var gapLow = new CleanSlateExposure("G1", "EURUSD", "FX", "MH-TSR", CleanSlateExposureKind.Held, 1000m, entry, stop, 0.0001m, 1.0m, 0.0005m, true, 0.07m, 0m, 40m, entry);
        check(Fresh(300m).FloorGuard(300m, new[] { gapLow }).Contains("G1"), "FGC1_GAP_FLOOR_STILL_ENFORCED");
        // Candidatul pastreaza podeaua 0.001 x stop planificat.
        var weakCand = cand with { AdverseSlippagePrice = 0.000005m };
        var dw = Fresh(300m).Evaluate(300m, 0m, Array.Empty<CleanSlateExposure>(), weakCand);
        check(!dw.Admitted && dw.Reason == NativeContinuousRiskAllocator.RejectReserveBelowMinimum, "FGC1_CANDIDATE_STOP_FLOOR_UNCHANGED reason=" + dw.Reason);

        // Varianta A: fara distanta initiala ramane comportamentul anterior (distanta curenta) -> fail-closed, +4.5% se inchide ca pe main.
        check(Fresh(345.5m).FloorGuard(345.5m, new[] { Long("L1", 1.1455m, stop, slipQuant, 1000m, null) }).Contains("L1"),
            "FGA_MISSING_INITIAL_DISTANCE_KEEPS_PREVIOUS_CURRENT_DISTANCE_BEHAVIOUR");
        check(Fresh(345.5m).FloorGuard(345.5m, new[] { Long("L1", 1.1455m, stop, slipQuant, 1000m, 0m) }).Contains("L1"),
            "FGA_NON_POSITIVE_INITIAL_DISTANCE_KEEPS_PREVIOUS_BEHAVIOUR");

        // Cloud: reconstructie stateless |EntryPrice - StopLoss| prin CleanSlateBrokerLedgerBridge.
        var cloudPos = new CloudBrokerOpenPositionRaw(
            "POS-C1", "EURUSD", "FX", "MH-TSR", 1, 1000m, 1000L,
            EntryPrice: entry, StopPrice: stop, AdverseSlippagePrice: slipQuant,
            EurPerUnitPerPrice: 1.0m, GapFractionQ99: 0.02m, CanCrossClose: true,
            EntryCostEur: 0.07m, CloseCostEur: 0.07m, MinimumCommissionEur: 0m,
            SwapPerDayPerUnitEur: 0m, MarginEur: 40m, FloatingNetProfitEur: 45.5m);
        var quote = new CloudBarQuote(
            TimestampUtcMs: 2000L, Symbol: "EURUSD", AssetClass: "FX", Factor: "FX", Family: "MH-TSR",
            Bid: 1.1455m, Ask: 1.1456m, High: 1.1456m, Low: 1.1455m, EurPerUnitPerPrice: 1.0m, MarginPerUnitEur: 0.04m,
            EntryCostPerUnitEur: 0.00007m, CloseCostPerUnitEur: 0.00007m, AdverseSlippagePrice: slipQuant, GapFractionQ99: 0.02m,
            CanCrossClose: true, MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 100000m, CostBps: 2.0, ObservedMarketPrice: 1.14555m);
        var bars = new Dictionary<string, CloudBarQuote>(StringComparer.Ordinal) { ["EURUSD"] = quote };
        var built = CleanSlateBrokerLedgerBridge.TryBuildOpenExposures([cloudPos], bars, out var cloudExp, out _);
        check(built && cloudExp.Count == 1 && cloudExp[0].InitialStopDistancePrice == 0.0100m,
            "FGA_CLOUD_RECONSTRUCTS_INITIAL_STOP_DISTANCE_FROM_ENTRY_AND_SL got=" + (cloudExp.Count == 1 ? cloudExp[0].InitialStopDistancePrice?.ToString() ?? "null" : "n/a"));
        check(built && Fresh(345.5m).FloorGuard(345.5m, cloudExp).Count == 0, "FGA_CLOUD_WINNER_PLUS_4_5_PCT_KEPT");
        // Ramura lipsa: helper-ul intoarce null, iar expunerea fara distanta initiala ramane pe comportamentul anterior.
        check(CleanSlateBrokerLedgerBridge.InitialStopDistanceFromBroker(0m, stop) is null &&
              CleanSlateBrokerLedgerBridge.InitialStopDistanceFromBroker(entry, 0m) is null &&
              CleanSlateBrokerLedgerBridge.InitialStopDistanceFromBroker(entry, entry) is null &&
              CleanSlateBrokerLedgerBridge.InitialStopDistanceFromBroker(entry, stop) == 0.0100m &&
              CleanSlateBrokerLedgerBridge.InitialStopDistanceFromBroker(1.1000m, 1.1100m) == 0.0100m,
            "FGA_CLOUD_MISSING_ENTRY_OR_SL_YIELDS_NULL");
        if (built && cloudExp.Count == 1)
        {
            var missing = new[] { cloudExp[0] with { InitialStopDistancePrice = CleanSlateBrokerLedgerBridge.InitialStopDistanceFromBroker(0m, stop) } };
            check(Fresh(345.5m).FloorGuard(345.5m, missing).Contains("POS-C1"), "FGA_CLOUD_MISSING_INITIAL_DISTANCE_FAIL_CLOSED_PREVIOUS_BEHAVIOUR");
        }
        // Cloud Pending: |TargetPrice - StopPrice|.
        var pend = new CloudBrokerPendingOrderRaw("PEND-C1", "EURUSD", "FX", "MH-TSR", 1, 1000m, 1.1000m, stop,
            slipQuant, 1.0m, 0.02m, true, 0.07m, 0.07m, 40m);
        check(CleanSlateBrokerLedgerBridge.TryBuildBookExposures(Array.Empty<CloudBrokerOpenPositionRaw>(), new[] { pend }, bars, out var pendExp, out _) &&
              pendExp.Count == 1 && pendExp[0].InitialStopDistancePrice == 0.0100m, "FGA_CLOUD_PENDING_INITIAL_DISTANCE_TARGET_MINUS_STOP");

        // Wave2Eval: apelantul transmite distanta initiala de stop (p.StopDistance, fixata la fill) catre CleanSlateExposure.
        // Un mutant care nu mai transmite distanta lasa FloorGuard pe distanta curenta si este omorat aici.
        var root = FindRepoRoot();
        var w2 = File.ReadAllText(Path.Combine(root, "research", "wave2eval", "Program.cs"));
        check(w2.Contains("p.StopDistance > 0m ? p.StopDistance : null", StringComparison.Ordinal),
            "FGA_WAVE2EVAL_PASSES_INITIAL_STOP_DISTANCE");
        var replay = File.ReadAllText(Path.Combine(root, "src", "Mxm.Replay", "CleanSlateReplayRunner.cs"));
        check(replay.Contains("InitialStopDistance(pos.EntryPrice, pos.StopPrice)", StringComparison.Ordinal) &&
              replay.Contains("InitialStopDistance(hp.EntryPrice, hp.StopPrice)", StringComparison.Ordinal) &&
              replay.Contains("InitialStopDistance(p.TargetPrice, p.StopPrice)", StringComparison.Ordinal),
            "FGA_REPLAY_SUPPLIES_INITIAL_STOP_DISTANCE_FROM_ENTRY");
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
