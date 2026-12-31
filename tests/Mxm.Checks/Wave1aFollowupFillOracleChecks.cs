// MXM Wave 1A follow-up (re-audit PR #1300 @ 51247c3b: M-N1, m-N2, m-N3, mutants A1/A2/A3/A5): oracles on the value CONSUMED by the
// fill-time decision and by post-sizing, observed through the decision itself (admitted / rejected / reason) or through the margin the
// decision reserves (the same variable that funds usedMargin / the position), never through a separate trace. Independent literal oracles
// (T3): no production helper computes the expected values. Synthetic, deterministic, no economic qualification.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Mxm.Cloud;
using Mxm.Core.CleanSlate;
using Mxm.Replay.CleanSlate;

internal static class Wave1aFollowupFillOracleChecks
{
    internal static int DistinctChecks { get; private set; }
    private const long H = 3_600_000L;
    private static readonly long T0 = new DateTimeOffset(2025, 1, 6, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
    internal const decimal FillGap = 0.030m; // fill-time declared gap of the new GBPUSD order (crosses the close)

    private static CleanSlateCandidate Cand(string sym, string factor, string family, decimal ask, decimal cv, decimal? observed) =>
        new(sym, factor, family, 1, ask, 0.0050m, 0.0001m, cv, 0.005m, false, 0.00003m, 0.00003m, 0.010m, 0.0001m, 0.004m, 0.02m,
            1000m, 1000m, 1000m, 0.10d, observed);

    /// <summary>Replay: EURUSD 1000u admitted at T0 (cannot cross the close, declared gap 0.5%: base WCL ~4.44, effective with the 2% FX
    /// floor ~24.24), GBPUSD 1000u (same factor FX_USD) decided at T0+1h; at fill its gap is 3% (crosses). The fill factor cap
    /// 0.40 x (E - 0.72P) lies strictly between base + new and effective + new, so the fill decision is decided by the CONSUMED existing
    /// factor WCL.</summary>
    internal static CleanSlateReplayResult ReplayFillSession()
    {
        var cfg = CleanSlateReplayConfig.CreateStrictBrokerParity(OperationalCapitalMode.LiveOperational, 500m, "W1AF_FILL") with
        {
            FillTimeQuoteProvider = (b, _, _) => b.Symbol == "GBPUSD" ? b with { GapFractionQ99 = FillGap, CanCrossClose = true } : b
        };
        var sess = new CleanSlateCoreSession(cfg, candidateOverride: (bar, _) =>
            (bar.Symbol == "EURUSD" && bar.TimestampUtcMs == T0) || (bar.Symbol == "GBPUSD" && bar.TimestampUtcMs == T0 + H)
                ? Cand(bar.Symbol, bar.Factor, bar.Family, bar.Ask, bar.EurPerUnitPerPrice, bar.ObservedMarketPrice)
                : null);
        for (var k = 0; k < 2; k++)
        {
            var ts = T0 + k * H;
            sess.StepTimestamp(ts, new[]
            {
                new CleanSlateReplayBar(ts, "EURUSD", "FX_MAJOR", "FX_USD", "MH-TSR", 1.1000m, 1.1002m, 1.1005m, 1.0995m, 0.90m, 1000m, 1000m, 1000m, 0.02m,
                    0.00003m, 0.00003m, 0.0001m, 0.005m, false, 2.0d, 1.1001m),
                new CleanSlateReplayBar(ts, "GBPUSD", "FX_MAJOR", "FX_USD", "MH-TSR", 1.2500m, 1.2502m, 1.2505m, 1.2495m, 0.90m, 1000m, 1000m, 1000m, 0.02m,
                    0.00003m, 0.00003m, 0.0001m, 0.005m, false, 2.0d, 1.2501m),
            });
        }
        return sess.BuildResult();
    }

    private static CloudBarQuote CloudBar(long ts, string s, decimal bid, decimal ask) => new(ts, s, "FX_MAJOR", "FX_USD", "MH-TSR", bid, ask,
        ask + 0.0003m, bid - 0.0005m, 0.90m, MarginPerUnitEur: 0.02m, EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m,
        AdverseSlippagePrice: 0.0001m, GapFractionQ99: 0.005m, CanCrossClose: false, MinVolumeUnits: 1000m, VolumeStepUnits: 1000m,
        MaxVolumeUnits: 1000m, CostBps: 2d, ObservedMarketPrice: (bid + ask) / 2m);

    private static readonly CloudBrokerOpenPositionRaw EurPosition = new("P-EUR", "EURUSD", "FX_USD", "MH-TSR", 1, 1000m, 0L, 1.1002m, 1.0952m,
        0.0001m, 0.90m, 0.005m, false, 0m, 0.03m, 0m, 0m, 20m, -0.24m, 1, null);

    /// <summary>Cloud adapter: the same book (held EURUSD 1000u) and the same GBPUSD order through the adapter's fill revalidation.</summary>
    internal static CloudBarEvaluationResult CloudFillEvaluation()
    {
        var adp = new CleanSlateCloudStatelessAdapter(CleanSlateCloudConfig.CreateLiveOperational("W1AF_FILL", requireMatureSignal: false));
        var ts1 = T0 + H;
        var bars = new[] { CloudBar(ts1, "EURUSD", 1.1000m, 1.1002m), CloudBar(ts1, "GBPUSD", 1.2500m, 1.2502m) };
        var led = new CloudBrokerLedgerSnapshot("acct", "EUR", ts1, 500m, 499.76m, 20m, 479.76m, Array.Empty<CloudBrokerCashFlowRaw>(),
            Array.Empty<CloudBrokerDealRaw>(), new[] { EurPosition with { EntryTimeUtcMs = T0 } });
        adp.ReconstructFromBrokerLedger(led, currentBars: bars.ToDictionary(b => b.Symbol, StringComparer.Ordinal), initialBalanceOverrideEur: 500m);
        return adp.EvaluateClosedBarTimestamp(ts1, bars, led,
            candidateOverride: (bar, _) => bar.Symbol != "GBPUSD" ? null : Cand(bar.Symbol, bar.Factor, bar.Family, bar.Ask, bar.EurPerUnitPerPrice, bar.ObservedMarketPrice),
            fillTimeQuoteProvider: s => s == "GBPUSD" ? bars[1] with { GapFractionQ99 = FillGap, CanCrossClose = true } : null);
    }

    // Literal tiered margin (T3): brackets [0, thr] at min(l1, acct), above at min(l2, acct).
    private static decimal Cum(decimal n, decimal thr, decimal l1, decimal l2) => n <= thr ? n / l1 : thr / l1 + (n - thr) / l2;

    internal static void Run(Action<bool, string> check)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        void C(bool ok, string name) { names.Add(name); check(ok, name); }

        // Independent literal WCL of the held EURUSD 1000u exposure at Bid 1.1000, stop 1.0952, slip 0.0001, cv 0.90, close cost 0.03.
        const decimal effEur = 1000m * (0.0048m + 0.0001m) * 0.90m + 1000m * 1.1000m * 0.90m * 0.020m + 0.03m; // 24.24 (2% FX floor)
        const decimal baseEur = 1000m * (0.0048m + 0.0001m) * 0.90m + 0.03m;                                // 4.44 (no gap: cannot cross)

        // ---- M-N1 (1): Replay fill revalidation decides on the CONSUMED effective factor WCL (kills A1) --------------------------
        {
            var res = ReplayFillSession();
            var eur = res.Decisions.Where(d => d.Symbol == "EURUSD").ToList();
            var gbp = res.Decisions.Where(d => d.Symbol == "GBPUSD").ToList();
            C(eur.Count == 1 && eur[0].Admitted && gbp.Count == 1 && !gbp[0].Admitted && gbp[0].Reason == CleanSlateFillRevalidator.ReasonFactorCapBreach,
                $"WAVE1A-F-01: Replay SESSION fill revalidation refuses GBPUSD (FACTOR_CAP_BREACH) because it CONSUMES the effective EURUSD factor WCL (~{effEur}); the base WCL (~{baseEur}, mutant A1) would admit it (eur={string.Join(",", eur.Select(d => d.Reason))}, gbp={string.Join(",", gbp.Select(d => d.Reason))})");
        }

        // ---- M-N1 (2): Cloud adapter fill revalidation, same book, same order (kills A2) -----------------------------------------
        {
            var ev = CloudFillEvaluation();
            var gbp = ev.Decisions.Where(d => d.Symbol == "GBPUSD").ToList();
            C(gbp.Count == 1 && !gbp[0].Admitted && gbp[0].Reason == CleanSlateFillRevalidator.ReasonFactorCapBreach && ev.AdvisoryOrderIntents.Count == 0,
                $"WAVE1A-F-02: Cloud adapter fill revalidation refuses GBPUSD (FACTOR_CAP_BREACH) on the CONSUMED effective factor WCL of the held EURUSD; the base WCL (mutant A2) would emit an intent (gbp={string.Join(",", gbp.Select(d => d.Reason))}, intents={ev.AdvisoryOrderIntents.Count})");
        }

        // ---- Discrimination control: the same fill request is refused with the effective and admitted with the base existing WCL ----
        var gbpReq = new CleanSlateFillRevalidationRequest(
            Symbol: "GBPUSD", Factor: "FX_USD", Direction: 1, VolumeUnits: 1000m, DecisionEntryPrice: 1.2502m, StopPrice: 1.2452m,
            DecisionSpreadPrice: 0.0002m, CurrentBid: 1.2500m, CurrentAsk: 1.2502m, EurPerUnitPerPrice: 0.90m, AdverseSlippagePrice: 0.0001m,
            GapFractionQ99: FillGap, CanCrossClose: true, EntryCostPerUnitEur: 0.00003m, CloseCostPerUnitEur: 0.00003m, MinimumCommissionEur: 0m,
            EstimatedSwapPerUnitEur: 0m, PnlConversionFeeRate: 0m, IsEurQuoted: false, ExpectedGrossPerUnitEur: 0.010m,
            CurrentEquityEur: 499.76m, EffectivePeakEquityEur: 500m, CurrentUsedMarginEur: 20m, CurrentFreeMarginEur: 479.76m,
            RequiredMarginForOrderEur: 20m, HeldPendingWorstCaseEur: effEur, ExistingFactorWorstCaseEur: effEur);
        {
            var withEff = CleanSlateFillRevalidator.Validate(gbpReq);
            var withBase = CleanSlateFillRevalidator.Validate(gbpReq with { HeldPendingWorstCaseEur = baseEur, ExistingFactorWorstCaseEur = baseEur });
            C(!withEff.Passed && withEff.Reason == CleanSlateFillRevalidator.ReasonFactorCapBreach && withBase.Passed,
                $"WAVE1A-F-03: the F-01/F-02/F-04 fixture DISCRIMINATES: same GBPUSD fill, existing factor WCL {effEur} -> {withEff.Reason}, base {baseEur} -> {withBase.Reason} (new WCL {withBase.UpdatedWorstCaseLossEur})");
        }

        // ---- M-N1 (3): cBot path substitute: the Core fill-book authority consumed by MxmCloud.CleanSlate.cs (kills A3 semantics) ---
        {
            var eurExp = new CleanSlateExposure("P-EUR", "EURUSD", "FX_USD", "MH-TSR", CleanSlateExposureKind.Held, 1000m, 1.1000m, 1.0952m, 0.0001m,
                0.90m, 0.005m, false, 0.03m, 0m, 20m, 1.1001m);
            var metal = new CleanSlateExposure("P-XAU", "XAUUSD", "METALS", "MH-TSR", CleanSlateExposureKind.Held, 1m, 2000m, 1990m, 0.1m,
                0.90m, 0.005m, false, 0.01m, 0m, 20m, 2000m);
            var book = CleanSlateFillBookRisk.FromBook(ContinuousRiskConfig.Canonical, new[] { eurExp, metal });
            // Independent literal for the metal: 1 x (10 + 0.1) x 0.90 + 1 x 2000 x 0.90 x 3% + 0.01 = 63.10
            const decimal metalEff = 1m * (10m + 0.1m) * 0.90m + 1m * 2000m * 0.90m * 0.030m + 0.01m;
            var fx = book.ExistingFactorWorstCaseEur("FX_USD");
            var held = book.HeldPendingWorstCaseEur;
            var decision = CleanSlateFillRevalidator.Validate(gbpReq with { HeldPendingWorstCaseEur = held, ExistingFactorWorstCaseEur = fx });
            C(fx == effEur && held == effEur + metalEff && fx != baseEur && !decision.Passed && decision.Reason == CleanSlateFillRevalidator.ReasonFactorCapBreach &&
              CleanSlateFillBookRisk.ExistingFactorWorstCaseEur(ContinuousRiskConfig.Canonical, new[] { eurExp, metal }, "FX_USD") == effEur,
                $"WAVE1A-F-04: cBot fill-book authority (CleanSlateFillBookRisk, the ONLY WCL source of MxmCloud.CleanSlate.cs fill) = effective literal oracle per factor ({fx} vs {effEur}) and Held+Pending ({held} vs {effEur + metalEff}); its values refuse the F-03 fill ({decision.Reason})");
            book.CommitFill("FX_USD", "EURUSD", 10m, 500m);
            C(book.ExistingFactorWorstCaseEur("FX_USD") == effEur + 10m && book.HeldPendingWorstCaseEur == effEur + metalEff + 10m &&
              book.ExistingSymbolNotionalEur("EURUSD") == 1000m * 1.1000m * 0.90m + 500m && book.ExistingSymbolNotionalEur("GBPUSD") == 0m,
                "WAVE1A-F-05: cBot running book commits each accepted fill (factor WCL, Held+Pending, same-symbol notional 990 + 500) for the next intent of the same close");
            var threw = false;
            try { CleanSlateFillBookRisk.FromBook(ContinuousRiskConfig.Canonical, new[] { eurExp with { StopPrice = 0m } }); } catch (ArgumentException) { threw = true; }
            C(threw, "WAVE1A-F-06: cBot fill-book authority keeps the base invariant validation (invalid exposure throws, fail-closed)");
        }

        // ---- m-N2: the ONE order-margin basis (Core tiered marginal over the existing notional; broker estimate = conservative floor) ---
        {
            var tiers = new[] { new DynamicLeverageTierSpec(1500m, 30m), new DynamicLeverageTierSpec(100_000_000m, 10m) };
            // existing 1400, new 990 (1000u x 1.1 x 0.9): (1500 - 1400)/30 + (2390 - 1500)/10 = 3.333.. + 89 = 92.333..
            var core = CleanSlateSignalCandidateBuilder.UnifiedOrderMarginEur(1000m, 1.1m, 0.90m, tiers, 30m, 1400m, null, false);
            var expected = 100m / 30m + 890m / 10m;
            var brokerLow = CleanSlateSignalCandidateBuilder.UnifiedOrderMarginEur(1000m, 1.1m, 0.90m, tiers, 30m, 1400m, 33m, true);
            var brokerHigh = CleanSlateSignalCandidateBuilder.UnifiedOrderMarginEur(1000m, 1.1m, 0.90m, tiers, 30m, 1400m, 120m, true);
            var brokerMissing = CleanSlateSignalCandidateBuilder.UnifiedOrderMarginEur(1000m, 1.1m, 0.90m, tiers, 30m, 1400m, null, true);
            var noTermsExisting = CleanSlateSignalCandidateBuilder.UnifiedOrderMarginEur(1000m, 1.1m, 0.90m, null, null, 1400m, 33m, true);
            var noTermsFlat = CleanSlateSignalCandidateBuilder.UnifiedOrderMarginEur(1000m, 1.1m, 0.90m, null, null, 0m, 33m, true);
            C(core == expected && brokerLow == expected && brokerHigh == 120m && brokerMissing is null && noTermsExisting is null && noTermsFlat == 33m,
                $"WAVE1A-F-07: m-N2 single margin basis: Core tiered marginal over the existing notional ({core} = {expected}); GetEstimatedMargin only raises it (33 -> {brokerLow}, 120 -> {brokerHigh}); missing estimate, or no Core terms with existing exposure -> fail-closed null ({brokerMissing}, {noTermsExisting}); no terms and no exposure -> broker ({noTermsFlat})");
        }

        // ---- A5 / m-N3 + m-N2 at SESSION level: consumed margin of every admitted Replay decision and Cloud decision -----------------
        {
            const decimal thr = 1500m, l1 = 30m, l2 = 10m;
            var tiers = new[] { new DynamicLeverageTierSpec(thr, l1), new DynamicLeverageTierSpec(100_000_000m, l2) };
            var (replayDecisions, postTrace, bars, cloudDecisions, replayGateTrace, cloudGateTrace) = CtraderParityUnexecutedActiveCloseChecks.Wave1aFollowupTieredSessions(tiers, l1);
            var reached = replayDecisions.Where(d => d.Admitted || d.Reason.StartsWith("REJECT_POST_SIZING", StringComparison.Ordinal) ||
                                                      d.Reason.StartsWith("FILL_REVAL", StringComparison.Ordinal)).ToList();
            var paired = reached.Count == postTrace.Count;
            int nz = 0, disc = 0, bad = 0; var badS = "";
            var discKeys = new HashSet<(long, string, int, int)>();
            for (var i = 0; paired && i < reached.Count; i++)
            {
                var d = reached[i]; var p = postTrace[i];
                if (p.TimestampUtcMs != d.TimestampUtcMs || p.Symbol != d.Symbol) { paired = false; break; }
                if (!d.Admitted || p.NotionalEur <= 0m) continue;
                nz++;
                var b = bars[(d.TimestampUtcMs, d.Symbol)];
                var nn = d.VolumeUnits * (d.Direction > 0 ? b.Ask : b.Bid) * b.EurPerUnitPerPrice;
                var withE = Cum(p.NotionalEur + nn, thr, l1, l2) - Cum(p.NotionalEur, thr, l1, l2);
                var zero = Cum(nn, thr, l1, l2);
                if (Math.Abs(withE - zero) > 0.01m) { disc++; discKeys.Add((d.TimestampUtcMs, d.Symbol, d.Horizon, d.Direction)); }
                if (d.ReservedMarginEur is not decimal rm || Math.Abs(rm - withE) > 0.0000001m) { bad++; if (badS.Length == 0) badS = $"{d.TimestampUtcMs} {d.Symbol} reserved={d.ReservedMarginEur} oracle={withE} zeroBasis={zero}"; }
            }
            C(paired && nz > 0 && disc > 0 && bad == 0,
                $"WAVE1A-F-08: Replay SESSION: the margin every admitted decision RESERVES (= its position MarginEur) equals the literal tiered marginal oracle over the existing same-symbol notional; {disc} of {nz} entries discriminate it from the zero-notional basis (kills A5; replaces the trace-only T2-34) (paired={paired} {badS})");

            int matched = 0, mism = 0, discMatched = 0; var mS = "";
            foreach (var cdec in cloudDecisions.Where(d => d.Admitted))
            {
                var rd = replayDecisions.Where(d => d.Admitted && d.TimestampUtcMs == cdec.TimestampUtcMs && d.Symbol == cdec.Symbol &&
                    d.Horizon == cdec.HorizonBars && d.Direction == cdec.Direction && d.VolumeUnits == cdec.VolumeUnits).ToList();
                if (rd.Count != 1) { if (mS.Length == 0) mS = $"unpaired {cdec.TimestampUtcMs} {cdec.Symbol} h={cdec.HorizonBars} vol={cdec.VolumeUnits} peak={cdec.EffectivePeakEquityEur}"; continue; }
                matched++;
                if (rd[0].ReservedMarginEur != cdec.ReservedMarginEur) { mism++; if (mS.Length == 0) mS = $"{cdec.TimestampUtcMs} {cdec.Symbol} cloud={cdec.ReservedMarginEur} replay={rd[0].ReservedMarginEur}"; }
                else if (discKeys.Contains((cdec.TimestampUtcMs, cdec.Symbol, cdec.HorizonBars, cdec.Direction))) discMatched++;
            }
            var rAdm = replayDecisions.Count(d => d.Admitted);
            var cAdm = cloudDecisions.Count(d => d.Admitted);
            // Strict decision-sequence parity: every decision (admitted or not), in order, identical on key, verdict, volume, effective peak
            // and reserved margin (F-09 root-cause: a Cloud peak that misses the intrabar peak changes the floor, the room and the volume).
            // Free margin unică: the reject REASON is now part of the strict parity (was 1 divergence before the single Core gate pair:
            // US500 h48 @2491200000 Replay UNIVERSE_INELIGIBLE:REJECT_INVALID_ACCOUNT_STATE vs Cloud REJECT_RESERVE_BELOW_MINIMUM).
            var seqEqual = replayDecisions.Count == cloudDecisions.Count; var rejectReasonDiffs = 0; var rrS = "";
            var firstDiv = seqEqual ? "" : $"decision counts replay={replayDecisions.Count} cloud={cloudDecisions.Count};";
            var seqOk = true;
            for (var i = 0; seqOk && i < Math.Min(replayDecisions.Count, cloudDecisions.Count); i++)
            {
                var a = replayDecisions[i]; var c = cloudDecisions[i];
                if (a.Reason != c.Reason && !a.Admitted && !c.Admitted) { rejectReasonDiffs++; if (rrS.Length == 0) rrS = $"{a.TimestampUtcMs} {a.Symbol} h={a.Horizon} replay={a.Reason} cloud={c.Reason}"; }
                if (a.TimestampUtcMs != c.TimestampUtcMs || a.Symbol != c.Symbol || a.Horizon != c.HorizonBars || a.Direction != c.Direction ||
                    a.Admitted != c.Admitted || a.Reason != c.Reason || a.VolumeUnits != c.VolumeUnits ||
                    a.EffectivePeakEquityEur != c.EffectivePeakEquityEur || a.ReservedMarginEur != c.ReservedMarginEur)
                { seqOk = false; seqEqual = false; firstDiv += $"first divergence #{i} {a.TimestampUtcMs} {a.Symbol}: replay(adm={a.Admitted} vol={a.VolumeUnits} peak={a.EffectivePeakEquityEur} margin={a.ReservedMarginEur}) cloud(adm={c.Admitted} vol={c.VolumeUnits} peak={c.EffectivePeakEquityEur} margin={c.ReservedMarginEur})"; }
            }
            C(seqEqual && rejectReasonDiffs == 0 && matched > 0 && matched == cAdm && cAdm == rAdm && mism == 0 && discMatched > 0,
                $"WAVE1A-F-09: Cloud adapter SESSION (Replay-derived broker book, same tiers, real intrabar range as the cBot supplies it): STRICT parity, every one of the {replayDecisions.Count} decisions identical in order (verdict, volume, effective peak, reserved margin) and every admitted Cloud decision paired 1:1 with Replay ({matched}/{cAdm}, Replay {rAdm}), incl. {discMatched} entries where the existing notional changes the margin (E488 in Cloud closed); reject-reason differences {rejectReasonDiffs} {rrS} ({firstDiv} {mS})");
            // ---- Free margin unică at SESSION level (F-11): every gate evaluation of BOTH sessions received EXACTLY the Core pair ----------
            // (CleanSlateGateAccountMargin.Compute of its own broker inputs), decimal-exact, no tolerance. The legacy caller formulas are equal
            // in real arithmetic but NOT in 28-digit decimal: Replay legacy Free = max(0, E − Committed); Cloud legacy Free =
            // max(0, Free_broker − max(0, Committed − Margin)). The check requires evaluations where each legacy formula differs from the
            // Core pair, so reverting either caller to its legacy formula (mutants FM1 / FM2) is detected on this session.
            static (int Bad, string BadS, int LegacyReplayDiffers, int LegacyCloudDiffers) Conformance(IReadOnlyList<CleanSlateGateAccountTrace> t)
            {
                int bad = 0, lr = 0, lc = 0; var bs = "";
                foreach (var g in t)
                {
                    var (cu, cf) = CleanSlateGateAccountMargin.Compute(g.EquityEur, g.BrokerMarginEur, g.BrokerFreeMarginEur, g.CommittedMarginEur);
                    if (g.GateUsedMarginEur != cu || g.GateFreeMarginEur != cf) { bad++; if (bs.Length == 0) bs = $"{g.TimestampUtcMs} {g.Symbol} gate=({g.GateUsedMarginEur}, {g.GateFreeMarginEur}) core=({cu}, {cf})"; }
                    if (Math.Max(0m, g.EquityEur - g.CommittedMarginEur) != cf) lr++;
                    if (Math.Max(0m, g.BrokerFreeMarginEur - Math.Max(0m, g.CommittedMarginEur - g.BrokerMarginEur)) != cf) lc++;
                }
                return (bad, bs, lr, lc);
            }
            var rc = Conformance(replayGateTrace); var cc = Conformance(cloudGateTrace);
            var gateKeysEqual = replayGateTrace.Count == cloudGateTrace.Count &&
                replayGateTrace.Zip(cloudGateTrace).All(p => p.First.TimestampUtcMs == p.Second.TimestampUtcMs && p.First.Symbol == p.Second.Symbol);
            var pairEqual = gateKeysEqual ? replayGateTrace.Zip(cloudGateTrace).Count(p => p.First.GateUsedMarginEur == p.Second.GateUsedMarginEur && p.First.GateFreeMarginEur == p.Second.GateFreeMarginEur) : 0;
            var inputsEqual = gateKeysEqual ? replayGateTrace.Zip(cloudGateTrace).Count(p => p.First.EquityEur == p.Second.EquityEur && p.First.BrokerMarginEur == p.Second.BrokerMarginEur && p.First.BrokerFreeMarginEur == p.Second.BrokerFreeMarginEur && p.First.CommittedMarginEur == p.Second.CommittedMarginEur) : 0;
            C(replayGateTrace.Count > 0 && gateKeysEqual && rc.Bad == 0 && cc.Bad == 0 &&
              cc.LegacyCloudDiffers > 0,
                $"WAVE1A-F-11: SESSION gate pair = Core pair, decimal-exact, in Replay ({replayGateTrace.Count} evaluations, {rc.Bad} off {rc.BadS}) and in the Cloud adapter ({cloudGateTrace.Count} evaluations, same keys in order: {gateKeysEqual}, {cc.Bad} off {cc.BadS}); the legacy Cloud formula differs from the Core pair on {cc.LegacyCloudDiffers} Cloud evaluations (kills FM2; legacy Replay formula on this session: {rc.LegacyReplayDiffers}, see F-11b) (cross: legacyCloud-on-Replay {rc.LegacyCloudDiffers}, legacyReplay-on-Cloud {cc.LegacyReplayDiffers}; Replay/Cloud identical pair {pairEqual}/{replayGateTrace.Count}, identical broker inputs {inputsEqual}/{replayGateTrace.Count})");
        }

        // ---- Free margin unică (F-11b): Replay SESSION with 28-digit margins (non-terminating tiered leverages) --------------------------
        {
            var advTiers = new[] { new DynamicLeverageTierSpec(1500m, 29.7m), new DynamicLeverageTierSpec(100_000_000m, 9.3m) };
            var t = CtraderParityUnexecutedActiveCloseChecks.Wave1aFollowupAdversarialMarginReplayGateTrace(advTiers, 29.7m, 7m / 3m);
            int bad = 0, lr = 0, lr0 = 0; var bs = "";
            foreach (var g in t)
            {
                var (cu, cf) = CleanSlateGateAccountMargin.Compute(g.EquityEur, g.BrokerMarginEur, g.BrokerFreeMarginEur, g.CommittedMarginEur);
                if (g.GateUsedMarginEur != cu || g.GateFreeMarginEur != cf) { bad++; if (bs.Length == 0) bs = $"{g.TimestampUtcMs} {g.Symbol} gate=({g.GateUsedMarginEur}, {g.GateFreeMarginEur}) core=({cu}, {cf})"; }
                if (Math.Max(0m, g.EquityEur - g.CommittedMarginEur) != cf) lr++;
                if (g.CommittedMarginEur != g.BrokerMarginEur) lr0++;
            }
            // FM1 note: Replay's broker inputs are Margin = open positions and FreeMargin = E − Margin (what cTrader reports), so the Core pair
            // reduces to max(0, E − Committed) up to one double rounding of (E − M) − (C − M): the legacy Replay formula is EQUIVALENT on these
            // inputs (counted below, informational); FM1 is reported as an equivalent mutant, the defect itself is the engine identity (FME).
            C(t.Count > 0 && bad == 0 && lr0 > 0,
                $"WAVE1A-F-11b: Replay SESSION with 28-digit margins (tiers 29.7 / 9.3, resting broker pending order reserving 7/3 EUR): every one of the {t.Count} gate evaluations received EXACTLY the Core pair ({bad} off {bs}); {lr0} of them with held / pending reservations beyond the broker Margin; legacy Replay formula max(0, E − Committed) differs on {lr} (equivalent on Replay inputs, FM1)");
        }

        // ---- Free margin unică: the ONE Core gate pair + the EXACT engine identity on the literal F-09 residual values ----------------
        {
            // Literal CPR9 state @2491200000 (US500 h48): E = 958.5991287729880241050340000; open + held + pending margin
            // 3.686081666..68 + 11.04433..01 + 94.516996666..67 = 109.24740833333333333333333334. Legacy: Free = E − Committed, then the
            // engine reconstructed E − Free = 109.2474083333333333333333333 (28-digit rounding) < Used -> REJECT_INVALID_ACCOUNT_STATE.
            var eq = 958.5991287729880241050340000m;
            var open = 3.6860816666666666666666666668m + 11.044330000000000000000000001m;
            var used = open + 94.51699666666666666666666667m;
            var legacyFree = Math.Max(0m, eq - used);
            var legacyRejects = used > eq - legacyFree;
            var (u, f) = CleanSlateGateAccountMargin.Compute(eq, used, eq - used, used);              // Replay form (broker Margin = open + held)
            var (uc, fc) = CleanSlateGateAccountMargin.Compute(eq, open, eq - open, used);            // Cloud ledger form (Margin + reservations beyond)
            var (uo, fo) = CleanSlateGateAccountMargin.Compute(eq, 900m, 58m, 1000m);                  // over-committed
            var (ub, fb) = CleanSlateGateAccountMargin.Compute(eq, 10m, 900m, 20m);                    // broker FreeMargin below E − Margin
            bool Valid(decimal uu, decimal ff) => DynamicUniverseEligibilityEngine.Evaluate(
                new DynamicUniverseAccountState(EquityEur: eq, PeakEquityEur: 1001.1855726533464617298250000m, UsedMarginEur: uu, FreeMarginEur: ff, AsOfUtcMs: 2491200000L),
                Array.Empty<DynamicUniverseSymbolSpec>()).AccountStateValid;
            // Exact boundary (no tolerance): Free = E − Used is valid; one decimal ulp more (1e-25 at this scale) is invalid.
            var ulp = 0.0000000000000000000000001m;
            C(legacyRejects && u == used && f == eq - used && uc == used && fc <= eq - used && Valid(u, f) && Valid(uc, fc) &&
              Valid(used, eq - used) && !Valid(used, eq - used + ulp) && Valid(used, eq - used - ulp) &&
              uo == 1000m && fo == 0m && !Valid(uo, fo) && fb == 890m && ub == 20m && Valid(ub, fb),
                $"WAVE1A-F-10: free margin unică: Used = Committed passed through (never E − (E − Used)); Free = min(broker free net of reservations, E − Used); the engine checks Free <= E − Used exactly (legacy pair rejected: used={used} > E−free={eq - legacyFree}); Replay form ({u}, {f}) and Cloud ledger form ({uc}, {fc}) both VALID; exact boundary E−Used valid, +1 ulp invalid, −1 ulp valid; over-committed ({uo}, {fo}) invalid; broker free below E − Margin honoured ({fb})");
        }

        // ---- Free margin unică (F-12): PROPERTY on adversarial 28-digit decimals — no tolerance is needed on ANY path ----------------
        // Every path (Replay, Cloud adapter, cBot through the adapter) reaches the engine only via CleanSlateGateAccountMargin
        // .GateAccountState. For deterministic adversarial inputs — E with 22..28 decimals, Used summed from 28-digit parts in one order,
        // broker Margin / Free summed in ANOTHER order, broker Free = E − Margin ± k ulp or above E, Used = E ± 1 ulp — the gate account is
        // invalid EXACTLY when Used > E (directly and through Compute). The legacy reconstruction is shown to reject valid accounts on the
        // same generator, so the property is discriminating.
        {
            ulong st = 0x9E3779B97F4A7C15UL;
            ulong Next() { st ^= st << 13; st ^= st >> 7; st ^= st << 17; return st; }
            decimal Dec(int scale, int digitsBeforePoint)
            {
                // a 96-bit mantissa below 10^(scale + digitsBeforePoint) (<= 28 significant digits)
                var lim = 1m; for (var k = 0; k < scale + digitsBeforePoint && k < 28; k++) lim *= 10m;
                var raw = new decimal((int)Next(), (int)Next(), (int)(Next() & 0x7FFFFFFF), false, 0);
                var m = raw % lim;
                return m / Pow10(scale);
            }
            static decimal Pow10(int s) { var p = 1m; for (var k = 0; k < s; k++) p *= 10m; return p; }
            static decimal Ulp(decimal x) => new decimal(1, 0, 0, false, (byte)((decimal.GetBits(x)[3] >> 16) & 0xFF));
            bool Valid(DynamicUniverseAccountState a) => DynamicUniverseEligibilityEngine.Evaluate(a, Array.Empty<DynamicUniverseSymbolSpec>()).AccountStateValid;
            int cases = 0, wrongDirect = 0, wrongCompute = 0, boundary = 0, legacyFalseRejects = 0, invalidCases = 0; var wS = "";
            for (var i = 0; i < 20000; i++)
            {
                var eScale = 22 + (int)(Next() % 7);                      // 22..28 decimals
                var eq = Dec(eScale, 3 + (int)(Next() % 4));            // up to 6 integer digits
                if (eq <= 0m) continue;
                var p1 = Dec(28, 0); var p2 = Dec(25 + (int)(Next() % 4), 2); var p3 = Dec(26, 2);
                var mode = (int)(Next() % 6);
                var used = mode switch
                {
                    0 => p1 + p2 + p3,
                    1 => eq,                                             // exact boundary
                    2 => eq - Ulp(eq),
                    3 => eq + Ulp(eq),                                   // one ulp over-committed
                    4 => eq - (p1 + p2),                                 // Used from another computation, near E
                    _ => (eq - p3) + Ulp(eq) * (int)(Next() % 3),
                };
                var brokerMargin = mode == 0 ? p1 + (p2 + p3) - p3 : Math.Max(0m, used - p3);   // another summation order / reservations
                var brokerFree = (int)(Next() % 4) switch
                {
                    0 => eq - brokerMargin,
                    1 => eq - brokerMargin + Ulp(eq) * (1 + (int)(Next() % 3)),       // broker Free above E − Margin (adversarial)
                    2 => eq - brokerMargin - Ulp(eq),
                    _ => eq,                                                          // broker Free = Equity
                };
                if (used < 0m) continue;
                cases++;
                var asOf = 2_491_200_000L;
                var expectValid = used <= eq;
                if (!expectValid) invalidCases++;
                if (mode is 1 or 2 or 3) boundary++;
                var direct = Valid(CleanSlateGateAccountMargin.GateAccountState(eq, eq, used, brokerFree, asOf));
                var (cu, cf) = CleanSlateGateAccountMargin.Compute(eq, brokerMargin, brokerFree, used);
                var viaCompute = Valid(CleanSlateGateAccountMargin.GateAccountState(eq, eq, cu, cf, asOf));
                if (direct != expectValid) { wrongDirect++; if (wS.Length == 0) wS = $"direct E={eq} U={used} F={brokerFree}"; }
                if (viaCompute != expectValid) { wrongCompute++; if (wS.Length == 0) wS = $"compute E={eq} M={brokerMargin} F={brokerFree} C={used}"; }
                var legacyFree = Math.Max(0m, eq - used);
                if (expectValid && used > eq - legacyFree) legacyFalseRejects++;
            }
            C(cases > 15000 && boundary > 5000 && invalidCases > 1000 && wrongDirect == 0 && wrongCompute == 0 && legacyFalseRejects > 0,
                $"WAVE1A-F-12: PROPERTY (no tolerance): on {cases} deterministic adversarial 28-digit decimal accounts ({boundary} at E−ulp / E / E+ulp, {invalidCases} over-committed; broker Free above, at and below E − Margin; Used and broker Margin from different summation orders) the gate account is invalid EXACTLY when Used > E (direct {wrongDirect} wrong, via Compute {wrongCompute} wrong {wS}); the legacy reconstruction E − (E − Used) falsely rejects {legacyFalseRejects} valid ones");
        }

        DistinctChecks = names.Count;
    }
}
