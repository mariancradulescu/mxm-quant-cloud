// MXM Wave 1A follow-up M-N1, cBot path (internal audit PR #1311 @ e716043c, team/internal-audit-pr1311-e716043c.md sha256
// b004770126eccfcb6282d90f840fcd8a70f04d7fa219ecc5d3c98de9adb557c4, §4 / §7: mutants X1-X10 survived because MxmCloud.CleanSlate.cs was
// not compiled by Mxm.Checks). The complete cBot fill loop now lives in the pure CleanSlateCbotFillLoop (compiled here); these checks run
// it on the SAME book and the SAME order as the Replay (F-01) and Cloud adapter (F-02) sessions and observe the gateway receipts.
// Synthetic, deterministic, no economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class CbotFillLoopPureChecks
{
    internal static int DistinctChecks { get; private set; }
    private const long H = 3_600_000L;
    private static readonly long T0 = new DateTimeOffset(2025, 1, 6, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
    private static readonly DynamicLeverageTierSpec[] Tiers = { new(1500m, 30m), new(100_000_000m, 10m) };

    private static CloudBarQuote Bar(long ts, string s, string factor, decimal bid, decimal ask, decimal gap, bool cross, bool tiered = false) =>
        new(ts, s, "FX_MAJOR", factor, "MH-TSR", bid, ask, ask + 0.0003m, bid - 0.0005m, 0.90m, MarginPerUnitEur: 0.02m,
            EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m, AdverseSlippagePrice: 0.0001m, GapFractionQ99: gap,
            CanCrossClose: cross, MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 1_000_000m, CostBps: 2d,
            ObservedMarketPrice: (bid + ask) / 2m, DynamicLeverageTiers: tiered ? Tiers : null, AccountPreciseLeverage: tiered ? 30m : null);

    private static CloudBrokerOpenPositionRaw Pos(string id, string sym, string factor, decimal vol, decimal entry, decimal stop, decimal margin) =>
        new(id, sym, factor, "MH-TSR", 1, vol, T0, entry, stop, 0.0001m, 0.90m, 0.005m, false, 0m, 0.03m, 0m, 0m, margin, 0m, 1, null);

    private static CloudExecutionPreFlightContext PreFlight(string _) => new(
        IsTradingEnabled: true, MarketHoursIsOpened: true, MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 1_000_000m,
        MinStopLossDistancePrice: 0.0001m, ExistingOpenPositionLabels: Array.Empty<string>(), ExistingPendingOrderLabels: Array.Empty<string>(),
        ExistingHistoryLabels: Array.Empty<string>(), OpenPositionIds: Array.Empty<string>());

    private static CloudAdvisoryOrderIntent Intent(string sym, decimal entry, decimal stop, decimal vol = 1000m) =>
        new(T0 + H, sym, 1, vol, entry, stop, 1, "CBOT_FILL_PURE", CleanSlateOrderLabel.Format(1, sym, 1, T0 + H + sym.Length), 0.010m);

    private sealed record Fixture(
        CloudBrokerLedgerSnapshot Ledger,
        Dictionary<string, CloudBarQuote> Bars,
        CloudAdvisoryOrderIntent[] Intents,
        Func<string, decimal?> Estimate);

    private static CleanSlateCbotFillLoopResult Run(Fixture f)
    {
        var gw = new DryRunExecutionGateway();
        var fallback = f.Bars.Values.First();
        return CleanSlateCbotFillLoop.Execute(gw, f.Intents, f.Ledger, f.Bars, fallback, ContinuousRiskConfig.Canonical, 500m, PreFlight,
            (s, _, _) =>
            {
                if (!f.Bars.TryGetValue(s, out var b)) return new CleanSlateCbotFillBrokerSymbol(false, 0d, 0d, static () => null);
                return new CleanSlateCbotFillBrokerSymbol(true, (double)b.Bid, (double)b.Ask, () => f.Estimate(s));
            });
    }

    private static CloudBrokerLedgerSnapshot Ledger(decimal equity, decimal margin, decimal free, params CloudBrokerOpenPositionRaw[] pos) =>
        new("acct", "EUR", T0 + H, equity, equity, margin, free, Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), pos);

    private static string R(CleanSlateCbotFillLoopResult r) => string.Join(",", r.Receipts.Select(x => $"{x.Symbol}:{(x.PreFlightPassed ? "OK" : x.Reason)}"));
    private static bool Ok(CleanSlateCbotFillLoopResult r, int i) => r.Receipts.Count > i && r.Receipts[i].PreFlightPassed;
    private static bool No(CleanSlateCbotFillLoopResult r, int i, string reason) => r.Receipts.Count > i && !r.Receipts[i].PreFlightPassed && r.Receipts[i].Reason == reason;

    /// <summary>Replay: XAUUSD 1u (METALS) and US500 (EQUITY_INDEX), two different factors, both != FX_USD, admitted at T0; GBPUSD decided
    /// at T0+1h, fill gap 3% (crosses). Their combined Held WCL exceeds room - newWCL(fill) but not room - newWCL(decision), and the
    /// FX_USD factor WCL stays 0, so only the CONSUMED Held + Pending decides the GBPUSD fill.</summary>
    internal static CleanSlateReplayResult ReplayHeldPendingSession()
    {
        var cfg = CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.LiveOperational, 500m, "W1AF_H1") with
        {
            FillTimeQuoteProvider = (b, _, _) => b.Symbol == "GBPUSD" ? b with { GapFractionQ99 = Wave1aFollowupFillOracleChecks.FillGap, CanCrossClose = true } : b
        };
        CleanSlateCandidate? Cand(CleanSlateReplayBar bar) => bar.Symbol switch
        {
            "XAUUSD" => new CleanSlateCandidate("XAUUSD", "METALS", "MH-TSR", 1, bar.Ask, 2.0m, 0.1m, 0.90m, 0.005m, false, 0.00003m, 0.00003m, 20m, 0.1m, 4m, 20m,
                1m, 1m, 2m, 0.10d, bar.ObservedMarketPrice),
            "US500" => new CleanSlateCandidate("US500", "EQUITY_INDEX", "MH-TSR", 1, bar.Ask, 2.0m, 0.1m, 0.90m, 0.005m, false, 0.00003m, 0.00003m, 20m, 0.1m, 4m, 20m,
                1m, 1m, 1m, 0.10d, bar.ObservedMarketPrice),
            _ => new CleanSlateCandidate("GBPUSD", "FX_USD", "MH-TSR", 1, bar.Ask, 0.0050m, 0.0001m, 0.90m, 0.005m, false, 0.00003m, 0.00003m, 0.010m, 0.0001m, 0.004m, 0.02m,
                1000m, 1000m, 1000m, 0.10d, bar.ObservedMarketPrice),
        };
        var sess = new CleanSlateCoreSession(cfg, candidateOverride: (bar, _) =>
            ((bar.Symbol == "XAUUSD" || bar.Symbol == "US500") && bar.TimestampUtcMs == T0) || (bar.Symbol == "GBPUSD" && bar.TimestampUtcMs == T0 + H) ? Cand(bar) : null);
        for (var k = 0; k < 2; k++)
        {
            var ts = T0 + k * H;
            sess.StepTimestamp(ts, new[]
            {
                new CleanSlateReplayBar(ts, "XAUUSD", "METALS", "METALS", "MH-TSR", 2000.0m, 2000.5m, 2001.0m, 1999.0m, 0.90m, 1m, 1m, 2m, 20m,
                    0.00003m, 0.00003m, 0.1m, 0.005m, false, 2.0d, 2000.25m),
                new CleanSlateReplayBar(ts, "US500", "INDEX_CFD", "EQUITY_INDEX", "MH-TSR", 2200.0m, 2200.5m, 2201.0m, 2199.0m, 0.90m, 1m, 1m, 1m, 20m,
                    0.00003m, 0.00003m, 0.1m, 0.005m, false, 2.0d, 2200.25m),
                new CleanSlateReplayBar(ts, "GBPUSD", "FX_MAJOR", "FX_USD", "MH-TSR", 1.2500m, 1.2502m, 1.2505m, 1.2495m, 0.90m, 1000m, 1000m, 1000m, 0.02m,
                    0.00003m, 0.00003m, 0.0001m, 0.005m, false, 2.0d, 1.2501m),
            });
        }
        return sess.BuildResult();
    }

    internal static void Run(Action<bool, string> check)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        void C(bool ok, string name) { names.Add(name); check(ok, name); }
        var ts1 = T0 + H;
        var small = (string s) => (decimal?)1m; // broker estimate below core: core basis decides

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
            var held = Run(Book(eur));
            var flat = Run(Book());
            C(held.BookOk && held.Receipts.Count == 1 && No(held, 0, CleanSlateFillRevalidator.ReasonFactorCapBreach) &&
              flat.Receipts.Count == 1 && Ok(flat, 0),
                $"CBOT-F-13: cBot fill loop (pure CleanSlateCbotFillLoop) refuses GBPUSD (FACTOR_CAP_BREACH) on the CONSUMED effective EURUSD factor WCL, exactly as Replay F-01 and Cloud adapter F-02; with an empty book the same order passes (held={R(held)}, flat={R(flat)}) [X1 X4 X9]");
        }

        // ---- F-14: running book inside one close: two intents of the same factor; the 2nd sees the committed 1st (X2, X3) ----
        {
            var f = Book() with { Intents = new[] { Intent("GBPUSD", 1.2502m, 1.2452m), Intent("EURUSD", 1.1002m, 1.0952m) } };
            var r = Run(f);
            C(r.Receipts.Count == 2 && Ok(r, 0) && No(r, 1, CleanSlateFillRevalidator.ReasonFactorCapBreach),
                $"CBOT-F-14: second intent of the same close (EURUSD after an accepted GBPUSD, same factor FX_USD, empty initial book) is refused FACTOR_CAP_BREACH because the first fill was COMMITTED to the running book ({R(r)}) [X2 X3]");
        }

        // ---- F-15: same-symbol notional committed by the first fill raises the tiered margin of the second (X5, X8) ------------
        {
            var bars = new Dictionary<string, CloudBarQuote>(StringComparer.Ordinal)
            {
                ["GBPUSD"] = Bar(ts1, "GBPUSD", "FX_USD", 1.2500m, 1.2502m, 0.005m, false, tiered: true),
            };
            var i1 = Intent("GBPUSD", 1.2502m, 1.2492m, 1000m);
            var i2 = Intent("GBPUSD", 1.2502m, 1.2492m, 1000m) with { Direction = 1, IdempotentLabel = CleanSlateOrderLabel.Format(2, "GBPUSD", 1, ts1), HorizonBars = 2 };
            var f = new Fixture(Ledger(500m, 170m, 330m), bars, new[] { i1, i2 }, small);
            var r = Run(f);
            C(r.Receipts.Count == 2 && Ok(r, 0) && No(r, 1, CleanSlateFillRevalidator.ReasonMarginExceeded),
                $"CBOT-F-15: equity 500 (margin cap 250), used 170: first GBPUSD 1000u passes; the second GBPUSD 1000u of the same close is refused MARGIN_EXCEEDED because the committed first fill notional (~1125) plus the new notional crosses the 1500 tier ({R(r)}, used={r.RunningUsedMarginEur}) [X5 X8]");
        }

        // ---- F-16: Held + Pending of ANOTHER factor reaches the portfolio floor (X6) ------------------------------------------
        {
            var xau = Pos("P-XAU", "XAUUSD", "METALS", 2m, 2000.5m, 1990m, 20m);
            var held = Run(Book(xau));
            var flat = Run(Book());
            C(held.BookOk && No(held, 0, CleanSlateFillRevalidator.ReasonRiskOrDdBreach) && Ok(flat, 0),
                $"CBOT-F-16: held XAUUSD 2u (METALS, other factor) makes the GBPUSD fill breach the portfolio floor (RISK_OR_DD_BREACH) through the CONSUMED Held + Pending WCL; empty book passes ({R(held)} / {R(flat)}, held={held.FillBook.HeldPendingWorstCaseEur}) [X6]");
        }

        // ---- F-17: broker floor and fail-closed on a missing broker estimate (X7) ---------------------------------------------
        {
            var missing = Run(Book() with { Estimate = _ => null });
            var high = Run(Book() with { Estimate = _ => 600m });
            var low = Run(Book());
            C(No(missing, 0, "PREFLIGHT_MISSING_FILL_REVALIDATION") && No(high, 0, CleanSlateFillRevalidator.ReasonMarginExceeded) && Ok(low, 0),
                $"CBOT-F-17: empty book GBPUSD: broker estimate missing -> fail-closed PREFLIGHT_MISSING_FILL_REVALIDATION; broker estimate 600 > free margin -> MARGIN_EXCEEDED (broker floor consumed); estimate 1 -> pass (missing={R(missing)}, high={R(high)}, low={R(low)}) [X7]");
        }

        // ---- F-18: running used margin grows between intents of the same close (X10) ------------------------------------------
        {
            var bars = new Dictionary<string, CloudBarQuote>(StringComparer.Ordinal)
            {
                ["GBPUSD"] = Bar(ts1, "GBPUSD", "FX_USD", 1.2500m, 1.2502m, 0.005m, false, tiered: true),
                ["EURUSD"] = Bar(ts1, "EURUSD", "FX_USD", 1.1000m, 1.1002m, 0.005m, false, tiered: true),
            };
            // used 200, cap 250: GBPUSD margin ~37.5 -> used ~207.5; EURUSD margin ~33.0 -> ~240.5 if the running used margin did NOT
            // grow (X10: admitted), ~240.5 + 37.5 > 250 if it did (MARGIN_EXCEEDED).
            var f = new Fixture(Ledger(500m, 200m, 300m), bars,
                new[] { Intent("GBPUSD", 1.2502m, 1.2492m, 1000m), Intent("EURUSD", 1.1002m, 1.0992m, 1000m) }, small);
            var r = Run(f);
            C(r.Receipts.Count == 2 && Ok(r, 0) && No(r, 1, CleanSlateFillRevalidator.ReasonMarginExceeded),
                $"CBOT-F-18: used 200 of cap 250: GBPUSD passes, the EURUSD of the same close is refused MARGIN_EXCEEDED because the running used margin grew by the first fill margin ({R(r)}, used={r.RunningUsedMarginEur}) [X10]");
        }

        // ---- m-2 (audit intern PR #1322 @ e4a4d55a, team/internal-audit-pr1322-e4a4d55a.md sha256 bbbbd561...5e47) -------------
        // P1: fillRefPrice must be the fill side of the spread (long on Ask, short on Bid). Wide spread 50 pips (40 bps < 50 bps cap),
        // tiered margin, used 212.5 of cap 250: the long pays the Ask and is refused MARGIN_EXCEEDED, the short pays the Bid and passes.
        // P1 (long on Bid / short on Ask) flips both verdicts.
        {
            var bars = new Dictionary<string, CloudBarQuote>(StringComparer.Ordinal)
            {
                ["GBPUSD"] = Bar(ts1, "GBPUSD", "FX_USD", 1.2480m, 1.2530m, 0.005m, false, tiered: true),
            };
            var lng = Run(new Fixture(Ledger(500m, 212.5m, 287.5m), bars, new[] { Intent("GBPUSD", 1.2530m, 1.2400m, 1000m) }, small));
            var sht = Run(new Fixture(Ledger(500m, 212.5m, 287.5m), bars,
                new[] { Intent("GBPUSD", 1.2480m, 1.2610m, 1000m) with { Direction = -1, IdempotentLabel = CleanSlateOrderLabel.Format(1, "GBPUSD", -1, ts1) } }, small));
            C(lng.Receipts.Count == 1 && No(lng, 0, CleanSlateFillRevalidator.ReasonMarginExceeded) && sht.Receipts.Count == 1 && Ok(sht, 0),
                $"CBOT-F-20: wide spread (Bid 1.2480 / Ask 1.2530), used 212.5 of cap 250: the LONG fill is priced on the Ask and refused MARGIN_EXCEEDED, the SHORT fill is priced on the Bid and passes; the swapped side (P1) flips both verdicts (long={R(lng)}, short={R(sht)}) [P1]");
        }

        // V1: CommitFill must book the NORMALIZED volume. First GBPUSD asks 1500u, normalized down to 1000u (step 1000); the second
        // GBPUSD 1000u of the same close sees the committed notional. used 190: with the normalized 1000u committed both pass; booking
        // the requested 1500u (V1) pushes the second across the 1500 EUR tier -> MARGIN_EXCEEDED.
        {
            var bars = new Dictionary<string, CloudBarQuote>(StringComparer.Ordinal)
            {
                ["GBPUSD"] = Bar(ts1, "GBPUSD", "FX_USD", 0.7500m, 0.7502m, 0.005m, false, tiered: true),
            };
            var i1 = Intent("GBPUSD", 0.7502m, 0.7402m, 1500m);
            var i2 = Intent("GBPUSD", 0.7502m, 0.7402m, 1000m) with { IdempotentLabel = CleanSlateOrderLabel.Format(2, "GBPUSD", 1, ts1), HorizonBars = 2 };
            var r = Run(new Fixture(Ledger(500m, 190m, 310m), bars, new[] { i1, i2 }, small));
            C(r.Receipts.Count == 2 && Ok(r, 0) && r.Receipts[0].NormalizedVolumeUnits == 1000m && Ok(r, 1),
                $"CBOT-F-21: first GBPUSD requested 1500u is normalized to 1000u and committed at the NORMALIZED volume; the second GBPUSD 1000u of the same close passes (used 190); booking the requested volume (V1) refuses it MARGIN_EXCEEDED ({R(r)}, norm0={(r.Receipts.Count > 0 ? r.Receipts[0].NormalizedVolumeUnits : -1m)}) [V1]");
        }

        // ---- H1 (m-1): Replay fill revalidation consumes decision.HeldPendingWorstCaseEur ------------------------------------
        {
            var res = ReplayHeldPendingSession();
            var xau = res.Decisions.Where(d => d.Symbol == "XAUUSD" || d.Symbol == "US500").ToList();
            var gbp = res.Decisions.Where(d => d.Symbol == "GBPUSD").ToList();
            C(xau.Count == 2 && xau.All(d => d.Admitted) && gbp.Count == 1 && !gbp[0].Admitted && gbp[0].Reason == CleanSlateFillRevalidator.ReasonRiskOrDdBreach,
                $"H1-F-19: Replay SESSION: held XAUUSD (other factor) admitted at T0; GBPUSD decided at T0+1h and revalidated at fill with gap 3%: refused RISK_OR_DD_BREACH because the fill CONSUMES decision.HeldPendingWorstCaseEur (H1 forces it to 0m and would admit) (xau={string.Join(",", xau.Select(d => d.Reason))}, gbp={string.Join(",", gbp.Select(d => $"{d.Admitted}:{d.Reason}:v{d.VolumeUnits}"))} openEnd={res.OpenPositionsAtEnd} cycles={res.TotalClosedCycles} xauVol={(xau.Count>0?xau[0].VolumeUnits:0)})");
        }

        DistinctChecks = names.Count;
    }
}
