// MXM #1314 m-1 / #1322 I-3 (blocant Dev/DEMO): the Cloud adapter's post-sizing (after the gate) and fill revalidation consume the free
// margin ONLY from the canonical Core authority CleanSlateGateAccountMargin.Compute over the canonical committed sum. These checks observe
// the CONSUMED (Used, Free) pair (CloudFreeMarginConsumptionTrace) and compare it with the pair the gate received (LastBarGateAccountTrace)
// and with the Replay gate pair on the same book. Synthetic, deterministic, no economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class CloudFreeMarginCanonicalChecks
{
    internal static int DistinctChecks { get; private set; }
    private const long H = 3_600_000L;
    private static readonly long T0 = new DateTimeOffset(2025, 1, 6, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
    private static readonly DynamicLeverageTierSpec[] Tiers = { new(1500m, 30m), new(100_000_000m, 10m) };

    private static CloudBarQuote Bar(long ts, string s, decimal bid, decimal ask, decimal marginPerUnit, bool tiered) =>
        new(ts, s, "FX_MAJOR", "FX_USD", "MH-TSR", bid, ask, ask + 0.0003m, bid - 0.0005m, 0.90m, MarginPerUnitEur: marginPerUnit,
            EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m, AdverseSlippagePrice: 0.0001m, GapFractionQ99: 0.005m,
            CanCrossClose: false, MinVolumeUnits: 1000m, VolumeStepUnits: 1000m, MaxVolumeUnits: 1_000_000m, CostBps: 2d,
            ObservedMarketPrice: (bid + ask) / 2m, DynamicLeverageTiers: tiered ? Tiers : null, AccountPreciseLeverage: tiered ? 30m : null);

    private static CleanSlateReplayBar RBar(CloudBarQuote b) => new(b.TimestampUtcMs, b.Symbol, b.AssetClass, b.Factor, b.Family, b.Bid, b.Ask,
        b.High, b.Low, b.EurPerUnitPerPrice, b.MinVolumeUnits, b.VolumeStepUnits, b.MaxVolumeUnits, b.MarginPerUnitEur, b.EntryCostPerUnitEur,
        b.CloseCostPerUnitEur, b.AdverseSlippagePrice, b.GapFractionQ99, b.CanCrossClose, b.CostBps, b.ObservedMarketPrice ?? ((b.Bid + b.Ask) / 2m),
        DynamicLeverageTiers: b.DynamicLeverageTiers, AccountPreciseLeverage: b.AccountPreciseLeverage);

    private static CleanSlateCandidate Cand(CloudBarQuote bar, decimal marginPerUnit) =>
        new(bar.Symbol, bar.Factor, bar.Family, 1, bar.Ask, 0.0050m, 0.0001m, bar.EurPerUnitPerPrice, 0.005m, false, 0.00003m, 0.00003m, 0.010m,
            0.0001m, 0.004m, marginPerUnit, 1000m, 1000m, 1000m, 0.10d, bar.ObservedMarketPrice);

    private static CloudBrokerOpenPositionRaw Pos(string id, string sym, decimal margin) =>
        new(id, sym, "FX_USD", "MH-TSR", 1, 1000m, T0, 1.1002m, 1.0952m, 0.0001m, 0.90m, 0.005m, false, 0m, 0.03m, 0m, 0m, margin, 0m, 1, null);

    private static CloudBrokerPendingOrderRaw Pend(string sym, decimal margin) =>
        new("PO-" + sym, sym, "METALS", "MH-TSR", 1, 1m, 2000.5m, 1990.0m, 1.0m, 0.90m, 0.005m, false, 0m, 0m, margin);

    internal sealed record Case(string Name, decimal Equity, decimal BrokerMargin, decimal BrokerFree,
        CloudBrokerOpenPositionRaw[] Open, CloudBrokerPendingOrderRaw[] Pending, decimal GbpMarginPerUnit, bool Tiered);

    internal sealed record CloudObs(CloudBarEvaluationResult Eval, IReadOnlyList<CleanSlateGateAccountTrace> Gate,
        IReadOnlyList<CloudFreeMarginConsumptionTrace> Consumed);

    private static CloudBarQuote[] Bars(Case c, long ts) => new[]
    {
        Bar(ts, "EURUSD", 1.1000m, 1.1002m, 0.02m, c.Tiered),
        Bar(ts, "GBPUSD", 1.2500m, 1.2502m, c.GbpMarginPerUnit, c.Tiered),
        Bar(ts, "XAUUSD", 2000.0m, 2000.5m, 20m, c.Tiered) with { AssetClass = "METALS", Factor = "METALS" },
    };

    internal static CloudObs RunCloud(Case c, decimal? brokerEstimate = 1m, bool supplyEstimate = true, bool fill = true)
    {
        var ts1 = T0 + H;
        var bars = Bars(c, ts1);
        var adp = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("CFMC", requireMatureSignal: false));
        var led = new CloudBrokerLedgerSnapshot("acct", "EUR", ts1, c.Equity, c.Equity, c.BrokerMargin, c.BrokerFree,
            Array.Empty<CloudBrokerCashFlowRaw>(), Array.Empty<CloudBrokerDealRaw>(), c.Open, c.Pending.Length == 0 ? null : c.Pending);
        adp.ReconstructFromBrokerLedger(led, currentBars: bars.ToDictionary(b => b.Symbol, StringComparer.Ordinal), initialBalanceOverrideEur: c.Equity);
        var eval = adp.EvaluateClosedBarTimestamp(ts1, bars, led,
            candidateOverride: (bar, _) => bar.Symbol != "GBPUSD" ? null : Cand(bar, c.GbpMarginPerUnit),
            postSizingMarginEstimator: supplyEstimate ? (_, _, _) => brokerEstimate : null,
            fillTimeQuoteProvider: fill ? s => bars.FirstOrDefault(b => b.Symbol == s) : null);
        return new CloudObs(eval, adp.LastBarGateAccountTrace.ToList(), adp.LastBarFreeMarginConsumptionTrace.ToList());
    }

    /// <summary>Replay gate pair on the same book: broker Margin = Σ open positions (Replay semantics), held EURUSD mirrored as an open position.</summary>
    internal sealed record ReplayObs(IReadOnlyList<CleanSlateGateAccountTrace> Gate, decimal Equity, IReadOnlyList<string> Open, IReadOnlyList<CleanSlateReplayDecisionRecord> Decisions);

    /// <summary>Replay on the same book: EURUSD decided at T0 (held entry, filled at the next open) so it is open at T0+1h with the
    /// GBPUSD candidate; the pending XAUUSD order is handed to StepTimestamp exactly as the broker pending book.</summary>
    internal static ReplayObs RunReplayGate(Case c)
    {
        var ts1 = T0 + H;
        var cfg = CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.LiveOperational, c.Equity, "CFMC");
        var sess = new CleanSlateCoreSession(cfg, candidateOverride: (bar, _) =>
            bar.Symbol == "EURUSD" && bar.TimestampUtcMs == T0 ? Cand(Bars(c, T0)[0], 0.02m) :
            bar.Symbol == "GBPUSD" && bar.TimestampUtcMs == ts1 ? Cand(Bars(c, ts1)[1], c.GbpMarginPerUnit) : null);
        sess.StepTimestamp(T0, Bars(c, T0).Select(RBar).ToArray());
        var pend = c.Pending.Select(p => new CleanSlateReplayPendingOrder(p.OrderId, p.Symbol, p.Factor, p.Family, p.Direction, p.VolumeUnits,
            p.TargetPrice, p.StopPrice, p.AdverseSlippagePrice, p.EurPerUnitPerPrice, p.GapFractionQ99, p.CanCrossClose, p.EntryCostEur,
            p.CloseCostEur, p.MarginEur, 2000.25m)).ToList();
        sess.StepTimestamp(ts1, Bars(c, ts1).Select(RBar).ToArray(), pendingOrders: pend.Count == 0 ? null : pend);
        return new ReplayObs(sess.GateAccountTrace.Where(g => g.TimestampUtcMs == ts1).ToList(), sess.ExecutiveDecisions[^1].Partition.EquityEur,
            sess.OpenPositionViews.Select(v => $"{v.Symbol}:{v.MarginEur}").ToList(), sess.BuildResult().Decisions.ToList());
    }

    private static string F(decimal d) => d.ToString(System.Globalization.CultureInfo.InvariantCulture);
    private static string Show(CloudObs o) => string.Join(",", o.Consumed.Select(t => $"{t.Phase}:{F(t.UsedMarginEur)}/{F(t.FreeMarginEur)}")) +
        " gate=" + string.Join(",", o.Gate.Select(g => $"{F(g.GateUsedMarginEur)}/{F(g.GateFreeMarginEur)}")) +
        " dec=" + string.Join(",", o.Eval.Decisions.Select(d => $"{d.Symbol}:{(d.Admitted ? "ADM" : d.Reason)}:{d.VolumeUnits}")) +
        $" state={o.Eval.State}/{o.Eval.HaltReason} fg={string.Join("|", o.Eval.FloorGuardCloseIds)}";

    /// <summary>Old local Cloud formula (pre-fix): max(0, F − max(0, C − M)), C = usedMargin + pendingMargin in book order.</summary>
    private static decimal LegacyFree(decimal brokerFree, decimal committed, decimal brokerMargin) =>
        Math.Max(0m, brokerFree - Math.Max(0m, committed - brokerMargin));

    internal static void Run(Action<bool, string> check)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        void C(bool ok, string name) { names.Add(name); check(ok, name); }

        var eur = Pos("P-EUR", "EURUSD", 20m);
        var cases = new List<Case>
        {
            // brokerMargin > committed (Σ open 20 < Account.Margin 60): canonical Used = 60
            new("M_GT_C", 500m, 60m, 440m, new[] { eur }, Array.Empty<CloudBrokerPendingOrderRaw>(), 0.02m, true),
            // brokerMargin < committed (pending XAUUSD 30 reserved beyond the broker Margin 20)
            new("M_LT_C", 500m, 20m, 480m, new[] { eur }, new[] { Pend("XAUUSD", 30m) }, 0.02m, true),
            // broker free-margin estimate missing (cBot writes 0 for a non-finite Account.FreeMargin): fail-closed Free = 0
            new("FREE_MISSING", 500m, 20m, 0m, new[] { eur }, Array.Empty<CloudBrokerPendingOrderRaw>(), 0.02m, true),
            // pending orders, consistent broker
            new("PENDING", 500m, 20m, 480m, new[] { eur }, new[] { Pend("XAUUSD", 15.123456789012345678901234m) }, 0.02m, true),
            // broker FreeMargin ABOVE E − Margin (inconsistent broker): canonical caps at E − Used, the old formula did not
            new("FREE_ABOVE", 500m, 20m, 500m, new[] { eur }, Array.Empty<CloudBrokerPendingOrderRaw>(), 0.02m, true),
        };

        foreach (var c in cases)
        {
            var o = RunCloud(c);
            var post = o.Consumed.Where(t => t.Phase == "POST_SIZING").ToList();
            var fill = o.Consumed.Where(t => t.Phase == "FILL_REVALIDATION").ToList();
            var gate = o.Gate.Where(g => g.Symbol == "GBPUSD").ToList();
            var gd = o.Eval.Decisions.Where(d => d.Symbol == "GBPUSD").ToList();
            var ok = gate.Count == 1 && post.Count == 1 && fill.Count == 1;
            if (c.Name == "FREE_MISSING")
            {
                // Free = 0 is fail-closed AT THE GATE (min lot margin unfeasible): post-sizing and fill revalidation are never reached.
                var (mu, mf) = CleanSlateGateAccountMargin.Compute(c.Equity, c.BrokerMargin, c.BrokerFree, gate.Count == 1 ? gate[0].CommittedMarginEur : -1m);
                ok = gate.Count == 1 && gate[0].GateFreeMarginEur == 0m && mf == 0m && o.Consumed.Count == 0 &&
                     gd.Count == 1 && !gd[0].Admitted && gd[0].Reason.Contains("MIN_LOT_MARGIN", StringComparison.Ordinal) && o.Eval.AdvisoryOrderIntents.Count == 0;
                C(ok, $"CFMC-P1[{c.Name}]: broker FreeMargin missing (0): the gate receives the canonical Free 0 and refuses GBPUSD before post-sizing / fill revalidation ({Show(o)})");
                continue;
            }
            if (ok)
            {
                var (cu, cf) = CleanSlateGateAccountMargin.Compute(c.Equity, c.BrokerMargin, c.BrokerFree, gate[0].CommittedMarginEur);
                ok = post[0].FreeMarginEur == gate[0].GateFreeMarginEur && fill[0].FreeMarginEur == gate[0].GateFreeMarginEur &&
                     post[0].UsedMarginEur == gate[0].GateUsedMarginEur && fill[0].UsedMarginEur == gate[0].GateUsedMarginEur &&
                     post[0].FreeMarginEur == cf && fill[0].FreeMarginEur == cf && post[0].UsedMarginEur == cu &&
                     post[0].CommittedMarginEur == gate[0].CommittedMarginEur && fill[0].CommittedMarginEur == gate[0].CommittedMarginEur;
                if (c.Name == "FREE_MISSING") ok = ok && post[0].FreeMarginEur == 0m && fill[0].FreeMarginEur == 0m;
                if (c.Name == "M_GT_C") ok = ok && post[0].UsedMarginEur == c.BrokerMargin;
                if (c.Name == "M_LT_C" || c.Name == "PENDING") ok = ok && post[0].CommittedMarginEur > c.BrokerMargin;
            }
            C(ok, $"CFMC-P1[{c.Name}]: Cloud post-sizing and fill revalidation consume EXACTLY the (Used, Free) pair the gate received for the same candidate ({Show(o)})");
        }

        // Replay (gate) vs Cloud (gate, post-sizing, fill) on the same book, broker consistent (M = Σ open, F = E − M)
        foreach (var c in cases.Where(c => c.Name is "M_LT_C" or "PENDING"))
        {
            var ro = RunReplayGate(c);
            var rg = ro.Gate.Where(g => g.Symbol == "GBPUSD").ToList();
            // Cloud ledger = the Replay book at T0+1h: same equity, broker Margin = Σ open (= Replay broker Margin), F = E − M, same pending.
            var eurM = rg.Count == 1 ? rg[0].BrokerMarginEur : -1m;
            var cc = c with { Equity = ro.Equity, BrokerMargin = eurM, BrokerFree = ro.Equity - eurM, Open = new[] { Pos("P-EUR", "EURUSD", eurM) } };
            var o = RunCloud(cc);
            var cg = o.Gate.Where(g => g.Symbol == "GBPUSD").ToList();
            var ok = rg.Count == 1 && cg.Count == 1 && o.Consumed.Count == 2 && rg[0].CommittedMarginEur > rg[0].BrokerMarginEur &&
                     cg[0].CommittedMarginEur == rg[0].CommittedMarginEur &&
                     o.Consumed.All(t => t.FreeMarginEur == rg[0].GateFreeMarginEur && t.UsedMarginEur == rg[0].GateUsedMarginEur) &&
                     cg[0].GateFreeMarginEur == rg[0].GateFreeMarginEur;
            C(ok, $"CFMC-P2[{c.Name}]: Replay gate Free {string.Join(",", rg.Select(g => F(g.GateFreeMarginEur)))} == Cloud gate / post-sizing / fill revalidation Free on the same book ({Show(o)}; replay equity {F(ro.Equity)} gate {string.Join(",", ro.Gate.Select(g => $"{g.Symbol}:M{F(g.BrokerMarginEur)}/C{F(g.CommittedMarginEur)}/F{F(g.GateFreeMarginEur)}"))})");
        }

        // Legacy vs canonical pair on broker Margin ABOVE the committed margin (M 300 > C 20), F = E − M: the canonical pair is
        // Used = max(C, M) = 300, Free = E − 300 = 200; the old local pair was Used = C = 20, Free = F − max(0, C − M) = 200.
        // The decision itself is taken by the gate, which already uses the canonical pair (and refuses the min lot here), so the
        // decision-level effect is measured separately by the legacy mutants (see report).
        {
            var c = new Case("VERDICT", 500m, 300m, 200m, new[] { eur }, Array.Empty<CloudBrokerPendingOrderRaw>(), 0.1m, true);
            var o = RunCloud(c, brokerEstimate: 1m);
            var g = o.Gate.Where(x => x.Symbol == "GBPUSD").ToList();
            var legacyUsed = 20m;
            var legacyFree = LegacyFree(c.BrokerFree, legacyUsed, c.BrokerMargin);
            var cap = c.Equity * NativeContinuousRiskAllocator.MarginCapFraction;
            C(g.Count == 1 && g[0].GateUsedMarginEur == 300m && g[0].GateFreeMarginEur == 200m && legacyUsed != g[0].GateUsedMarginEur &&
              legacyUsed + 20m <= cap && g[0].GateUsedMarginEur + 20m > cap,
                $"CFMC-V1: broker Margin 300 > committed 20: the canonical pair (Used {string.Join(",", g.Select(x => F(x.GateUsedMarginEur)))}, Free {string.Join(",", g.Select(x => F(x.GateFreeMarginEur)))}) differs from the old local pair (Used {F(legacyUsed)}, Free {F(legacyFree)}); a min-lot margin of 20 EUR is within the old cap (20 + 20 <= {F(cap)}) but above the canonical cap (300 + 20 > {F(cap)}) ({Show(o)})");
        }

        // Missing broker order-margin estimate with a supplied estimator: post-sizing stays fail-closed (unchanged by the free-margin unification).
        {
            var c = cases[0];
            var o = RunCloud(c, brokerEstimate: null);
            var gbp = o.Eval.Decisions.Where(d => d.Symbol == "GBPUSD").ToList();
            C(gbp.Count == 1 && !gbp[0].Admitted && gbp[0].Reason == "REJECT_POST_SIZING_MARGIN_UNAVAILABLE",
                $"CFMC-E1: broker order-margin estimate missing => post-sizing fail-closed REJECT_POST_SIZING_MARGIN_UNAVAILABLE ({Show(o)})");
        }

        DistinctChecks = names.Count;
    }
}
