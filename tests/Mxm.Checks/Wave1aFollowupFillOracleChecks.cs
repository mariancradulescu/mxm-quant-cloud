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
            // Threshold guard: on main 032b95c0 (before #1309) this fixture had 19 discriminating entries of 20. The neutral-breaker
            // fixture must keep at least that many, otherwise the oracle silently loses its power against mutant A5 again.
            const int minDiscriminating = 19;
            var neutral = CtraderParityUnexecutedActiveCloseChecks.NeutralFixtureReplayBreaker;
            var breakerMinVol = reached.Count(d => d.Reason == "ADMIT_BREAKER_MIN_VOLUME");
            C(paired && nz > 0 && disc >= minDiscriminating && bad == 0 && breakerMinVol == 0 && neutral is { Tripped: false },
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
            C(seqEqual && rejectReasonDiffs == 0 && matched > 0 && matched == cAdm && cAdm == rAdm && mism == 0 && discMatched >= minDiscriminating,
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
            // Replay has no broker FreeMargin: the Core gate derives E − Margin; the F-09 Cloud ledger reports exactly E − Margin.
            var rDerived = replayGateTrace.Count(g => g.BrokerFreeMarginEur != g.EquityEur - g.BrokerMarginEur);
            var cDerived = cloudGateTrace.Count(g => g.BrokerFreeMarginEur != g.EquityEur - g.BrokerMarginEur);
            C(replayGateTrace.Count > 0 && gateKeysEqual && rc.Bad == 0 && cc.Bad == 0 && rDerived == 0 && cDerived == 0,
                $"WAVE1A-F-11: SESSION gate pair = Core pair, decimal-exact, in Replay ({replayGateTrace.Count} evaluations, {rc.Bad} off {rc.BadS}) and in the Cloud adapter ({cloudGateTrace.Count} evaluations, same keys in order: {gateKeysEqual}, {cc.Bad} off {cc.BadS}); the legacy Cloud formula differs from the Core pair on {cc.LegacyCloudDiffers} Cloud evaluations (legacy Replay formula on this session: {rc.LegacyReplayDiffers}; broker FreeMargin ≠ E − Margin: Replay {rDerived}, Cloud {cDerived}) (cross: legacyCloud-on-Replay {rc.LegacyCloudDiffers}, legacyReplay-on-Cloud {cc.LegacyReplayDiffers}; Replay/Cloud identical pair {pairEqual}/{replayGateTrace.Count}, identical broker inputs {inputsEqual}/{replayGateTrace.Count})");
            // ---- F-13 (ask DIRECTOR 23:18): the 1-ulp Replay/Cloud pair differences change ZERO verdicts -------------------------------
            var ulpKeys = new HashSet<(long, string)>();
            if (gateKeysEqual)
                foreach (var (rg, cg) in replayGateTrace.Zip(cloudGateTrace))
                    if (rg.GateUsedMarginEur != cg.GateUsedMarginEur || rg.GateFreeMarginEur != cg.GateFreeMarginEur) ulpKeys.Add((rg.TimestampUtcMs, rg.Symbol));
            int changedAll = 0, atUlp = 0, changedAtUlp = 0; var chS = "";
            var sameCount = replayDecisions.Count == cloudDecisions.Count;
            for (var i = 0; sameCount && i < replayDecisions.Count; i++)
            {
                var a = replayDecisions[i]; var c = cloudDecisions[i];
                var changed = a.TimestampUtcMs != c.TimestampUtcMs || a.Symbol != c.Symbol || a.Horizon != c.HorizonBars || a.Direction != c.Direction ||
                              a.Admitted != c.Admitted || a.Reason != c.Reason || a.VolumeUnits != c.VolumeUnits || a.ReservedMarginEur != c.ReservedMarginEur;
                if (changed) { changedAll++; if (chS.Length == 0) chS = $"#{i} {a.TimestampUtcMs} {a.Symbol} replay={a.Reason} cloud={c.Reason}"; }
                if (ulpKeys.Contains((a.TimestampUtcMs, a.Symbol))) { atUlp++; if (changed) changedAtUlp++; }
            }
            C(sameCount && replayDecisions.Count > 0 && gateKeysEqual && changedAll == 0 && changedAtUlp == 0 && ulpKeys.Count == 0 && pairEqual == replayGateTrace.Count,
                $"WAVE1A-F-13: ZERO verdicts changed and ZERO ulp differences (canonical Core sum + single-rounded free margin): {ulpKeys.Count} evaluations differ by ulp ({replayGateTrace.Count - pairEqual} pairs), {atUlp} decisions on those keys, {changedAtUlp} changed; all {replayDecisions.Count} decisions identical in order on verdict, code / reason, volume and reserved margin ({changedAll} changed {chS})");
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
            // FM1 (ask DIRECTOR 23:18): Replay no longer holds a Free/Used computation (removed; the Core gate computes the pair). What could
            // still be injected in Replay is a wrong broker INPUT: a Replay-made FreeMargin (FM1) or the committed margin passed as the broker
            // Margin (FM1b). Both are detected here: every evaluation must carry the pending reservation BEYOND the broker Margin, and the
            // broker FreeMargin must be the Core-derived E − Margin.
            var pend = 7m / 3m;
            var notReserved = t.Count(g => g.CommittedMarginEur - g.BrokerMarginEur < pend);
            var notDerived = t.Count(g => g.BrokerFreeMarginEur != g.EquityEur - g.BrokerMarginEur);
            C(t.Count > 0 && bad == 0 && lr0 == t.Count && notReserved == 0 && notDerived == 0,
                $"WAVE1A-F-11b: Replay SESSION with 28-digit margins (tiers 29.7 / 9.3, resting broker pending order reserving 7/3 EUR): every one of the {t.Count} gate evaluations received EXACTLY the Core pair ({bad} off {bs}); {lr0} carry reservations beyond the broker Margin ({notReserved} without the 7/3 pending reservation); broker FreeMargin = Core-derived E − Margin ({notDerived} off; kills FM1 / FM1b); legacy max(0, E − Committed) differs on {lr} (informational)");
        }

        // ---- F-11c: Cloud adapter SESSION with a broker FreeMargin BELOW E − Margin and committed margin beyond the broker Margin (FM2) --
        {
            var tiers11c = new[] { new DynamicLeverageTierSpec(1500m, 30m), new DynamicLeverageTierSpec(100_000_000m, 10m) };
            const decimal shortfall = 5m; var marginFraction = 2m / 3m;
            var (t, halts) = CtraderParityUnexecutedActiveCloseChecks.Wave1aFollowupCloudBrokerFreeGateTrace(tiers11c, 30m, shortfall, marginFraction);
            int bad = 0, notBroker = 0, reserved = 0, notHonoured = 0; var bs = "";
            foreach (var g in t)
            {
                var (cu, cf) = CleanSlateGateAccountMargin.Compute(g.EquityEur, g.BrokerMarginEur, g.BrokerFreeMarginEur, g.CommittedMarginEur);
                if (g.GateUsedMarginEur != cu || g.GateFreeMarginEur != cf) { bad++; if (bs.Length == 0) bs = $"{g.TimestampUtcMs} {g.Symbol}"; }
                if (g.BrokerFreeMarginEur != g.EquityEur - g.BrokerMarginEur - shortfall) notBroker++;
                if (g.CommittedMarginEur > g.BrokerMarginEur) reserved++;
                if (g.GateFreeMarginEur > Math.Max(0m, g.EquityEur - g.BrokerMarginEur - shortfall - (g.CommittedMarginEur - g.BrokerMarginEur))) notHonoured++;
            }
            C(t.Count > 0 && bad == 0 && notBroker == 0 && reserved > 0 && notHonoured == 0,
                $"WAVE1A-F-11c: Cloud adapter SESSION, broker Margin = 2/3 of the committed book margin and broker FreeMargin = E − Margin − {shortfall}: every one of the {t.Count} gate evaluations takes the broker FreeMargin AS REPORTED ({notBroker} off), {reserved} carry committed margin beyond the broker Margin, receives exactly the Core pair ({bad} off {bs}) and never more free margin than the broker reports net of the reservation ({notHonoured} off) (kills FM2 / FM2n; non-operational bars {halts})");
        }

        // ---- F-11d (audit @94f19393 M-2): Cloud adapter SESSION with a broker PENDING order — its margin is committed in the gate --------
        {
            var tiers11d = new[] { new DynamicLeverageTierSpec(1500m, 30m), new DynamicLeverageTierSpec(100_000_000m, 10m) };
            var pendingMargin = 7m / 3m;
            var (psym, t, halts) = CtraderParityUnexecutedActiveCloseChecks.Wave1aFollowupCloudPendingGateTrace(tiers11d, 30m, pendingMargin);
            int bad = 0, firstOfBar = 0, missing = 0; var bs = ""; var ms = "";
            long lastTs = long.MinValue;
            foreach (var g in t)
            {
                var (cu, cf) = CleanSlateGateAccountMargin.Compute(g.EquityEur, g.BrokerMarginEur, g.BrokerFreeMarginEur, g.CommittedMarginEur);
                if (g.GateUsedMarginEur != cu || g.GateFreeMarginEur != cf) { bad++; if (bs.Length == 0) bs = $"{g.TimestampUtcMs} {g.Symbol}"; }
                if (g.TimestampUtcMs == lastTs) continue;
                lastTs = g.TimestampUtcMs;
                firstOfBar++;   // first evaluation of the bar: committed = open (= broker Margin) + pending exactly, nothing admitted yet
                if (g.CommittedMarginEur != CleanSlateGateAccountMargin.CanonicalMarginSumEur(new List<decimal> { g.BrokerMarginEur, pendingMargin }) &&
                    g.CommittedMarginEur - g.BrokerMarginEur < pendingMargin - 0.0000000000000000001m)
                { missing++; if (ms.Length == 0) ms = $"{g.TimestampUtcMs} {g.Symbol} M={g.BrokerMarginEur} C={g.CommittedMarginEur}"; }
            }
            C(t.Count > 0 && firstOfBar > 0 && bad == 0 && missing == 0,
                $"WAVE1A-F-11d: Cloud adapter SESSION with a broker pending entry order on {psym} reserving 7/3 EUR: {t.Count} gate evaluations receive exactly the Core pair ({bad} off {bs}); on the first evaluation of each of the {firstOfBar} bars the committed margin = broker Margin + pending margin ({missing} without the pending reservation {ms}) (kills FMP: Cloud drops the pending margin; non-operational bars {halts})");
        }

        // ---- F-16 (audit @94f19393 M-1): broker Margin ABOVE the committed margin is used, never free — literal W6a + property ----------
        {
            var (u1, f1) = CleanSlateGateAccountMargin.Compute(1000m, 900m, 100m, 100m);                     // W6a
            var (u2, f2) = CleanSlateGateAccountMargin.Compute(1000m, 900m, 100m - 0.0000001m, 100m);        // FreeMargin − 1e-7
            var (u3, f3) = CleanSlateGateAccountMargin.Compute(1000m, 900m, 100m + 0.0000001m, 100m);        // FreeMargin + 1e-7
            C(u1 == 900m && f1 == 100m && f2 == 99.9999999m && f3 == 100m && u2 == 900m && u3 == 900m,
                $"WAVE1A-F-16: audit M-1 literal W6a E=1000 Margin=900 FreeMargin=100 committed=100: Used={u1} Free={f1} (never 900); FreeMargin ∓ 1e-7 gives Free {f2} / {f3} (no 800 € jump)");

            ulong st = 0xD1B54A32D192ED03UL;
            ulong Next() { st ^= st << 13; st ^= st >> 7; st ^= st << 17; return st; }
            decimal Dec(int scale, int intDigits)
            {
                var lim = 1m; for (var k = 0; k < scale + intDigits && k < 28; k++) lim *= 10m;
                var p = 1m; for (var k = 0; k < scale; k++) p *= 10m;
                return new decimal((int)Next(), (int)Next(), (int)(Next() & 0x7FFFFFFF), false, 0) % lim / p;
            }
            static decimal Ulp(decimal x) => new decimal(1, 0, 0, false, (byte)((decimal.GetBits(x)[3] >> 16) & 0xFF));
            const decimal rounding = 0.00000000000000000001m;  // 1e-20: decimal rounding of the 28-digit operands (single vs double rounding)
            int cases = 0, marginAbove = 0, frontier = 0, overBroker = 0, overBrokerStrict = 0, jumps = 0, overEq = 0; var os = ""; var js = "";
            for (var i = 0; i < 20000; i++)
            {
                var eq = Dec(20 + (int)(Next() % 9), 3 + (int)(Next() % 3));
                if (eq <= 1m) continue;
                var m = eq * (decimal)(Next() % 1000) / 1000m;                         // broker Margin in [0, E)
                var c = (Next() % 2) == 0 ? m * (decimal)(Next() % 1000) / 1000m       // committed BELOW the broker Margin (M-1 case)
                                          : m + (eq - m) * (decimal)(Next() % 1000) / 1000m;
                var d = (int)(Next() % 7) switch { 0 => 0m, 1 => Ulp(eq - m), 2 => -Ulp(eq - m), 3 => 0.0000001m, 4 => -0.0000001m, 5 => Dec(26, 1), _ => -Dec(26, 1) };
                var f = eq - m + d;
                if (f < 0m) continue;
                cases++;
                if (m > c) marginAbove++;
                if (d == 0m || Math.Abs(d) <= 0.0000001m) frontier++;
                var r = Math.Max(0m, c - m);
                var (u, fr) = CleanSlateGateAccountMargin.Compute(eq, m, f, c);
                if (fr > Math.Max(0m, f - r)) { overBrokerStrict++; if (fr > Math.Max(0m, f - r) + rounding) { overBroker++; if (os.Length == 0) os = $"E={eq} M={m} F={f} C={c} free={fr}"; } }
                if (fr > eq - u) overEq++;
                // continuity in the broker FreeMargin: ±1e-7 and ±1 ulp around this point move Free by at most that much (+ rounding)
                foreach (var dd in new[] { 0.0000001m, -0.0000001m, Ulp(f), -Ulp(f) })
                {
                    if (f + dd < 0m) continue;
                    var (_, fd) = CleanSlateGateAccountMargin.Compute(eq, m, f + dd, c);
                    if (Math.Abs(fd - fr) > Math.Abs(dd) + rounding) { jumps++; if (js.Length == 0) js = $"E={eq} M={m} F={f} C={c} dF={dd}: {fr} -> {fd}"; }
                }
            }
            C(cases > 15000 && marginAbove > 5000 && frontier > 5000 && overBroker == 0 && jumps == 0 && overEq == 0,
                $"WAVE1A-F-16b: PROPERTY on {cases} deterministic 28-digit accounts ({marginAbove} with broker Margin > committed, {frontier} on the branch frontier FreeMargin = E − Margin, ±ulp, ±1e-7): Free never exceeds max(0, broker FreeMargin net of the reservations) ({overBroker} over by more than 1e-20 {os}; {overBrokerStrict} by a rounding ulp, the single-rounded E − Used), never exceeds E − Used ({overEq}); ±1e-7 / ±ulp on FreeMargin moves Free by at most that much ({jumps} jumps {js}) (kills M1R)");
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
                if (viaCompute != (Math.Max(used, brokerMargin) <= eq)) { wrongCompute++; if (wS.Length == 0) wS = $"compute E={eq} M={brokerMargin} F={brokerFree} C={used}"; }
                var legacyFree = Math.Max(0m, eq - used);
                if (expectValid && used > eq - legacyFree) legacyFalseRejects++;
            }
            C(cases > 15000 && boundary > 5000 && invalidCases > 1000 && wrongDirect == 0 && wrongCompute == 0 && legacyFalseRejects > 0,
                $"WAVE1A-F-12: PROPERTY (no tolerance): on {cases} deterministic adversarial 28-digit decimal accounts ({boundary} at E−ulp / E / E+ulp, {invalidCases} over-committed; broker Free above, at and below E − Margin; Used and broker Margin from different summation orders) the gate account is invalid EXACTLY when Used > E (direct {wrongDirect} wrong, via Compute {wrongCompute} wrong {wS}); the legacy reconstruction E − (E − Used) falsely rejects {legacyFalseRejects} valid ones");
        }

        // ---- F-14 (ask DIRECTOR 23:18 / audit m-1, structural): Replay and the Cloud adapter have NO other path to a gate Free/Used pair ----
        // The Replay / Cloud sources are linked into this assembly, so the scan walks the IL of the production TYPES (CleanSlateCoreSession,
        // CleanSlateCloudStatelessAdapter and all their nested / compiler-generated closure types), resolving every call / callvirt / newobj
        // / ldftn token: no CleanSlateGateAccountMargin.Compute / GateAccountState, no DynamicUniverseEligibilityEngine.Evaluate, no
        // DynamicUniverseAccountState constructor; the engine is reached only through EvaluateCandidateGate, whose single signature takes broker
        // inputs only; the committed gate margin is the Core canonical sum (Replay: broker Margin + committed = 2 call sites, Cloud: 1).
        {
            static (int Forbidden, string ForbiddenS, int GateRefs, int CanonRefs, int Methods, int Tokens, int ComputeRefs, int StateRefs) ScanType(Type root)
            {
                const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static |
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
                var types = new List<Type> { root };
                for (var q = 0; q < types.Count; q++) types.AddRange(types[q].GetNestedTypes(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic));
                int forb = 0, gate = 0, canon = 0, methods = 0, tokens = 0, comp = 0, state = 0; var fs = "";
                foreach (var t in types)
                {
                    var bodies = t.GetMethods(all).Cast<System.Reflection.MethodBase>().Concat(t.GetConstructors(all));
                    foreach (var mb in bodies)
                    {
                        var il = mb.GetMethodBody()?.GetILAsByteArray();
                        if (il is null) continue;
                        methods++;
                        for (var i = 0; i + 4 < il.Length; i++)
                        {
                            int at;
                            if (il[i] == 0x28 || il[i] == 0x6F || il[i] == 0x73) at = i + 1;
                            else if (il[i] == 0xFE && i + 5 < il.Length && il[i + 1] == 0x06) at = i + 2;
                            else continue;
                            var token = BitConverter.ToInt32(il, at);
                            var table = (token >> 24) & 0xFF;
                            if (table != 0x06 && table != 0x0A && table != 0x2B) continue;
                            System.Reflection.MemberInfo? mi;
                            try
                            {
                                mi = mb.Module.ResolveMember(token, t.IsGenericType ? t.GetGenericArguments() : null,
                                    mb.IsGenericMethod ? mb.GetGenericArguments() : null);
                            }
                            catch (Exception) { continue; }                 // a byte pattern inside an operand, not an instruction
                            if (mi is null) continue;
                            tokens++;
                            var tn = mi.DeclaringType?.FullName ?? "";
                            var hit = (tn == typeof(CleanSlateGateAccountMargin).FullName && (mi.Name == "Compute" || mi.Name == "GateAccountState")) ||
                                      (tn == typeof(DynamicUniverseEligibilityEngine).FullName && mi.Name == "Evaluate") ||
                                      (tn == typeof(DynamicUniverseAccountState).FullName && mi.Name == ".ctor");
                            if (hit) { forb++; if (fs.Length == 0) fs = t.Name + "." + mb.Name + " -> " + tn + "." + mi.Name; }
                            if (tn == typeof(CleanSlateGateAccountMargin).FullName && mi.Name == "Compute") comp++;
                            if (tn == typeof(CleanSlateGateAccountMargin).FullName && mi.Name == "GateAccountState") state++;
                            if (tn == typeof(CleanSlateDynamicUniverseGate).FullName && mi.Name == "EvaluateCandidateGate") gate++;
                            if (tn == typeof(CleanSlateGateAccountMargin).FullName && mi.Name == "CanonicalMarginSumEur") canon++;
                        }
                    }
                }
                return (forb, fs, gate, canon, methods, tokens, comp, state);
            }
            var rs = ScanType(typeof(CleanSlateCoreSession));
            var cs = ScanType(typeof(CleanSlateCloudStatelessAdapter));
            var sigs = typeof(CleanSlateDynamicUniverseGate).GetMethods().Where(m => m.Name == "EvaluateCandidateGate").ToList();
            var pnames = sigs.Count == 1 ? sigs[0].GetParameters().Select(p => p.Name ?? "").ToHashSet(StringComparer.Ordinal) : new HashSet<string>();
            var sigOk = sigs.Count == 1 && !pnames.Contains("usedMarginEur") && !pnames.Contains("freeMarginEur") &&
                        pnames.Contains("brokerMarginEur") && pnames.Contains("brokerFreeMarginEur") && pnames.Contains("committedMarginEur");
            // #1314 m-1 / #1322 I-3: the Cloud adapter now calls the SAME Core authority CleanSlateGateAccountMargin.Compute exactly twice
            // outside the gate (post-sizing after the gate, fill revalidation) — never GateAccountState / engine / account ctor; Replay unchanged (0).
            // The Cloud canonical sum has 3 call sites (gate, post-sizing, fill revalidation).
            // m-3: relaxed structural pin F-14 ComputeRefs==2 in the Cloud adapter, audited (APPROVE WITH RESERVATIONS): audit: team/internal-audit-pr1325-d64e7c25.md sha256:63ed7140ff218ade775127fc875062e8076561f23c65bd19a909756072fdf233
            C(rs.Forbidden == 0 && cs.ComputeRefs == 2 && cs.StateRefs == 0 && cs.Forbidden == 2 && rs.GateRefs == 1 && cs.GateRefs == 1 && rs.CanonRefs == 2 && cs.CanonRefs == 3 &&
              rs.Methods > 20 && cs.Methods > 20 && sigOk,
                $"WAVE1A-F-14: STRUCTURAL single path (per-type IL scan): Replay CleanSlateCoreSession ({rs.Methods} methods, {rs.Tokens} resolved call tokens) and CleanSlateCloudStatelessAdapter ({cs.Methods}, {cs.Tokens}) call no Free/Used computation except the Cloud adapter's exactly 2 calls of the canonical CleanSlateGateAccountMargin.Compute for post-sizing and fill revalidation (#1314 m-1) (Compute / GateAccountState / engine Evaluate / account ctor: {rs.Forbidden} {rs.ForbiddenS} / {cs.Forbidden} {cs.ForbiddenS}; Cloud Compute {cs.ComputeRefs}, GateAccountState {cs.StateRefs}), reach the engine only through EvaluateCandidateGate ({rs.GateRefs} / {cs.GateRefs} call sites) whose single signature takes broker inputs only ({sigOk}), and sum the gate margins only through the Core canonical sum ({rs.CanonRefs} / {cs.CanonRefs} call sites) (kills FM1S / FMS)");
        }

        // ---- F-15 (audit PR #1314 m-1, literal counter-example): the double-rounded (E − Margin) − R is NOT the gate free margin ----------
        {
            var e = 89.826567358839068876580m;
            var mm = 4.792846831188790936549817016m;
            var rr = 6.9880376450209798007555437m;
            var cm = mm + rr;                                                   // committed = broker Margin + reservation beyond it
            var single = e - cm;                                                // ONE rounding: the correctly rounded E − Used
            var dblAudit = (e - mm) - rr;                                       // the audit's double-rounded head value
            var dblCore = (e - mm) - Math.Max(0m, cm - mm);                     // the pre-canonical Core consistent-broker value
            var (u1, f1) = CleanSlateGateAccountMargin.Compute(e, mm, e - mm, cm);   // Cloud ledger form: Margin + reservation
            var (u2, f2) = CleanSlateGateAccountMargin.Compute(e, cm, e - cm, cm);   // Replay form, everything open
            var (u3, f3) = CleanSlateGateAccountMargin.Compute(e, 0m, e, cm);        // Cloud form, everything reserved (M = 0)
            bool Valid(decimal uu, decimal ff) => DynamicUniverseEligibilityEngine.Evaluate(
                new DynamicUniverseAccountState(EquityEur: e, PeakEquityEur: e, UsedMarginEur: uu, FreeMarginEur: ff, AsOfUtcMs: 2491200000L),
                Array.Empty<DynamicUniverseSymbolSpec>()).AccountStateValid;
            C(dblAudit != single && dblCore != single && f1 == single && f2 == single && f3 == single && u1 == cm && u2 == cm && u3 == cm &&
              Valid(u1, f1) && !Valid(cm, single + 0.0000000000000000000000001m),
                $"WAVE1A-F-15: audit m-1 literal counter-example E={e} M={mm} R={rr}: the gate free margin is the single-rounded E − (M + R) = {single} for EVERY split of the committed margin (Margin + reservation {f1}, all open {f2}, all reserved {f3}), never the double-rounded (E − M) − R = {dblAudit} / Core legacy {dblCore}; valid at E − Used, invalid one ulp above (kills FMD)");
        }

        // ---- F-13b (audit m-2, constructed Used == E): the Core canonical sum makes Used bit-identical whatever the book order -----------
        {
            ulong s = 0x9E3779B97F4A7C15UL;
            uint NextU() { s ^= s << 13; s ^= s >> 7; s ^= s << 17; return (uint)s; }
            decimal NextM() => new decimal((int)NextU(), (int)NextU(), (int)(NextU() % 0x80000000u), false, (byte)(24 + NextU() % 5u));
            decimal a = 0m, b = 0m, c = 0m, canon = 0m, rBook = 0m, cBook = 0m; var tries = 0;
            for (; tries < 100000; tries++)
            {
                a = NextM(); b = NextM(); c = NextM();
                canon = CleanSlateGateAccountMargin.CanonicalMarginSumEur(new List<decimal> { a, b, c });
                rBook = (a + b) + c;                                             // Replay book order: open, held, pending
                cBook = (c + b) + a;                                             // Cloud book order: ledger, then admitted on this close
                if (rBook != cBook && Math.Max(rBook, cBook) > canon) break;
            }
            var canonR = CleanSlateGateAccountMargin.CanonicalMarginSumEur(new List<decimal> { a, b, c });
            var canonC = CleanSlateGateAccountMargin.CanonicalMarginSumEur(new List<decimal> { c, b, a });
            var canonX = CleanSlateGateAccountMargin.CanonicalMarginSumEur(new List<decimal> { b, c, a });
            var eq = canon;                                                     // Used == E exactly
            DynamicUniverseSelectionResult Eval(decimal used)
            {
                var (u, f) = CleanSlateGateAccountMargin.Compute(eq, 0m, eq, used);
                return DynamicUniverseEligibilityEngine.Evaluate(
                    CleanSlateGateAccountMargin.GateAccountState(eq, eq, u, f, 2491200000L), Array.Empty<DynamicUniverseSymbolSpec>());
            }
            var vr = Eval(canonR); var vc = Eval(canonC);
            var br = Eval(rBook); var bc = Eval(cBook);
            var bookDiverges = br.AccountStateValid != bc.AccountStateValid || br.AccountFailureReason != bc.AccountFailureReason;
            C(tries < 100000 && rBook != cBook && decimal.GetBits(canonR).SequenceEqual(decimal.GetBits(canonC)) &&
              decimal.GetBits(canonR).SequenceEqual(decimal.GetBits(canonX)) && canonR == eq &&
              vr.AccountStateValid && vc.AccountStateValid && vr.AccountFailureReason == vc.AccountFailureReason && bookDiverges,
                $"WAVE1A-F-13b: constructed Used == E (margins {a} / {b} / {c}, found after {tries + 1} draws): book-order sums differ (Replay {rBook}, Cloud {cBook}) and would give DIFFERENT verdicts (Replay valid={br.AccountStateValid} {br.AccountFailureReason ?? "OK"}, Cloud valid={bc.AccountStateValid} {bc.AccountFailureReason ?? "OK"}); the Core canonical sum is bit-identical for every order ({canonR}) and Replay / Cloud get the SAME verdict and reason (valid={vr.AccountStateValid}/{vc.AccountStateValid}, {vr.AccountFailureReason ?? "OK"}/{vc.AccountFailureReason ?? "OK"})");
        }

        DistinctChecks = names.Count;
    }
}
