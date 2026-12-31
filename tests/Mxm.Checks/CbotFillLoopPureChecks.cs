// MXM Wave 1A follow-up M-N1, cBot path (internal audit PR #1311 @ e716043c, team/internal-audit-pr1311-e716043c.md sha256
// b004770126eccfcb6282d90f840fcd8a70f04d7fa219ecc5d3c98de9adb557c4, §4 / §7: mutants X1-X10 survived because MxmCloud.CleanSlate.cs was
// not compiled by Mxm.Checks). The complete cBot fill loop now lives in the pure CleanSlateCbotFillLoop (compiled here); these checks run
// it on the SAME book and the SAME order as the Replay (F-01) and Cloud adapter (F-02) sessions and observe the gateway receipts.
// Synthetic, deterministic, no economic qualification. NECOMPILAT încă (build suspendat la ordinul DIRECTOR).
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;

internal static class CbotFillLoopPureChecks
{
    internal static int DistinctChecks { get; private set; }
    private const long H = 3_600_000L;
    private static readonly long T0 = new DateTimeOffset(2025, 1, 6, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

    private static CloudBarQuote Bar(long ts, string s, string factor, decimal bid, decimal ask, decimal gap, bool cross,
        IReadOnlyList<DynamicLeverageTierSpec>? tiers = null, decimal? lev = null) =>
        new(ts, s, "FX_MAJOR", factor, "MH-TSR", bid, ask, ask + 0.0003m, bid - 0.0005m, 0.90m, MarginPerUnitEur: 0.02m,
            EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m, AdverseSlippagePrice: 0.0001m, GapFractionQ99: gap,
            CanCrossClose: cross, MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 1_000_000m, CostBps: 2d,
            ObservedMarketPrice: (bid + ask) / 2m, DynamicLeverageTiers: tiers, AccountPreciseLeverage: lev);

    private static CloudBrokerOpenPositionRaw Pos(string id, string sym, string factor, decimal vol, decimal entry, decimal stop, decimal margin) =>
        new(id, sym, factor, "MH-TSR", 1, vol, T0, entry, stop, 0.0001m, 0.90m, 0.005m, false, 0m, 0.03m, 0m, 0m, margin, 0m, 1, null);

    private static CloudExecutionPreFlightContext PreFlight(string _) => new(
        IsTradingEnabled: true, MarketHoursIsOpened: true, MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 1_000_000m,
        MinStopLossDistancePrice: 0.0001m, ExistingOpenPositionLabels: Array.Empty<string>(), ExistingPendingOrderLabels: Array.Empty<string>(),
        ExistingHistoryLabels: Array.Empty<string>(), OpenPositionIds: Array.Empty<string>());

    private static CloudAdvisoryOrderIntent Intent(string sym, decimal entry, decimal stop, decimal vol = 1000m) =>
        new(T0 + H, sym, 1, vol, entry, stop, 1, "CBOT_FILL_PURE", null, 0.010m);

    private sealed record Fixture(
        CloudBrokerLedgerSnapshot Ledger,
        Dictionary<string, CloudBarQuote> Bars,
        CloudAdvisoryOrderIntent[] Intents,
        Func<string, int, decimal, decimal?> Estimate);

    private static CleanSlateCbotFillLoopResult Run(Fixture f, out DryRunExecutionGateway gw)
    {
        gw = new DryRunExecutionGateway();
        var fallback = f.Bars.Values.First();
        return CleanSlateCbotFillLoop.Execute(gw, f.Intents, f.Ledger, f.Bars, fallback, ContinuousRiskConfig.Canonical, 500m, PreFlight,
            s =>
            {
                if (!f.Bars.TryGetValue(s, out var b)) return new CleanSlateCbotFillBrokerSymbol(false, 0d, 0d, static () => null);
                var intent = f.Intents.First(i => i.Symbol == s);
                return new CleanSlateCbotFillBrokerSymbol(true, (double)b.Bid, (double)b.Ask, () => f.Estimate(s, intent.Direction, intent.VolumeUnits));
            });
    }

    private static CloudBrokerLedgerSnapshot Ledger(decimal equity, decimal margin, decimal free, params CloudBrokerOpenPositionRaw[] pos) =>
        new("acct", "EUR", T0 + H, equity, equity, margin, free, Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), pos);

    private static string R(CleanSlateCbotFillLoopResult r) => string.Join(",", r.Receipts.Select(x => $"{x.Symbol}:{(x.PreFlightPassed ? "OK" : x.Reason)}"));

    internal static void Run(Action<bool, string> check)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        void C(bool ok, string name) { names.Add(name); check(ok, name); }
        var ts1 = T0 + H;
        var small = (string s, int d, decimal v) => (decimal?)1m; // broker estimate below core: core basis decides

        // ---- F-13: same book (held EURUSD 1000u) and same GBPUSD order (fill gap 3%, crosses) as F-01 / F-02 -------------------
        var eur = Pos("P-EUR", "EURUSD", "FX_USD", 1000m, 1.1002m, 1.0952m, 20m);
        Fixture Book(params CloudBrokerOpenPositionRaw[] pos) => new(
            Ledger(499.76m, 20m, 479.76m, pos),
            new Dictionary<string, CloudBarQuote>(StringComparer.Ordinal)
            {
                ["EURUSD"] = Bar(ts1, "EURUSD", "FX_USD", 1.1000m, 1.1002m, 0.005m, false),
                ["GBPUSD"] = Bar(ts1, "GBPUSD", "FX_USD", 1.2500m, 1.2502m, Wave1aFollowupFillOracleChecks.FillGap, true),
                ["XAUUSD"] = Bar(ts1, "XAUUSD", "METALS", 2000m, 2000.5m, 0.005m, false),
            },
            new[] { Intent("GBPUSD", 1.2502m, 1.2452m) }, small);
        {
            var held = Run(Book(eur), out _);
            var flat = Run(Book(), out _);
            C(held.BookOk && held.Receipts.Count == 1 && !held.Receipts[0].PreFlightPassed &&
              held.Receipts[0].Reason == CleanSlateFillRevalidator.ReasonFactorCapBreach &&
              flat.Receipts.Count == 1 && flat.Receipts[0].PreFlightPassed,
                $"CBOT-F-13: cBot fill loop (pure CleanSlateCbotFillLoop) refuses GBPUSD (FACTOR_CAP_BREACH) on the CONSUMED effective EURUSD factor WCL, exactly as Replay F-01 and Cloud adapter F-02; with an empty book the same order passes (held={R(held)}, flat={R(flat)})");
        }

        // ---- F-14: running book inside one close: two intents of the same factor; the 2nd sees the committed 1st (X2, X3, X8) ----
        {
            var f = Book() with { Intents = new[] { Intent("GBPUSD", 1.2502m, 1.2452m), Intent("EURUSD", 1.1002m, 1.0952m) } };
            var r = Run(f, out _);
            C(r.Receipts.Count == 2 && r.Receipts[0].PreFlightPassed && !r.Receipts[1].PreFlightPassed &&
              r.Receipts[1].Reason == CleanSlateFillRevalidator.ReasonFactorCapBreach,
                $"CBOT-F-14: second intent of the same close (EURUSD after an accepted GBPUSD, same factor FX_USD, empty initial book) is refused FACTOR_CAP_BREACH because the first fill was COMMITTED to the running book ({R(r)})");
        }

        DistinctChecks = names.Count;
    }
}
