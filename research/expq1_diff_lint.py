#!/usr/bin/env python3
"""EXP-Q1 structural diff lint for research/wave2eval/Program.cs (IA3-m1).

Accepts ONLY the exact forms of the passive recorder hooks and of the declared opt-in arm (C'/D) lines. Anything else
(e.g. "if (q1 is not null) positions.Clear();", a statement followed by "// q1", a hook whose arguments call methods or
assign) is a violation. It is a static guard; passivity evidence remains the byte-identity tests on synthetic data.
Default BASE_REF = 5ff3af1f (main containing #1276); the former 0e85f67d default flagged the 5 #1276 lines as violations.
Usage: python3 -m research.expq1_diff_lint [BASE_REF]   (exit 1 on violations)
"""
import re
import subprocess
import sys
from pathlib import Path

DEFAULT_BASE_REF = "5ff3af1fcf9e8582c42beef60fc236439bca7740"  # main after #1276 (E14/E180 ManagementSignals); EXP-Q1 parent of PR #1280 merge
HOOKS = r"(?:Executive|Opportunity|Decision|Admit|ShadowEnqueued|ShadowMatured|Write)"
# hook arguments: comma-separated terms joined by '+'/'-' (identifier paths with optional [^1] / ["literal"] index, or
# string literals), optionally ending in 'as string ?? ""'. No '(' ')' '=' ';' '{' '}' => no method call, lambda,
# assignment or extra statement can hide inside a hook call.
_TERM = r'(?:[A-Za-z_][A-Za-z0-9_]*(?:\[\^1\]|\["[A-Za-z0-9_]+"\])?(?:\.[A-Za-z_][A-Za-z0-9_]*)*|"[A-Za-z0-9_\-]*")'
_ITEM = r'%s(?: [+-] %s)*(?: as string \?\? "")?' % (_TERM, _TERM)
ARGS = r'%s(?:, %s)*' % (_ITEM, _ITEM)
RE_STANDALONE = re.compile(r"^q1\?\.%s\(%s\);$" % (HOOKS, ARGS))
RE_INLINE = re.compile(r" q1\?\.%s\(%s\);" % (HOOKS, ARGS))
RE_GUARD = re.compile(r"^if \(q1 is not null\)$")
RE_GUARD_FOREACH = re.compile(r"^foreach \(var (q1c|q1pf) in (rawCandidates|pendingFills)\)$")
RE_GUARD_CALL = re.compile(r"^q1\.%s\(%s\);$" % (HOOKS, ARGS))
RE_ARM_D = re.compile(r"^\(residualEdgeBps, residualEdgeEur\) = expQ1Arms\.ApplyResidualHorizon\(p\.Direction, curSigDir, "
                      r"p\.Horizon - p\.BarsHeld, (bestRlsSig\.HorizonHours|bestSymSig\.Horizon|bestMfSig\.SuggestedHorizonHours), "
                      r"residualEdgeBps, residualEdgeEur\);$")

EXACT_ADDED = {
    # Main/Run plumbing (recorder path, default null)
    'return Run(opt["h1"], opt["m5"], opt["terms"], opt["config"], opt["out"], opt.GetValueOrDefault("gaps"),',
    'opt.GetValueOrDefault("exp-q1-attribution"));',
    "private static int Run(string h1Path, string m5Path, string termsPath, string configPath, string outDir, string? gapsPath,",
    "string? expQ1AttributionDir = null)",
    "// EXP-Q1: passive observer only (null unless --exp-q1-attribution is given). Never read back by the engine.",
    "var q1 = ExpQ1PassiveRecorder.TryCreate(expQ1AttributionDir);",
    # opt-in arms C'/D (decision-changing only when enabled in config)
    "var expQ1Arms = ExpQ1ArmFlags.Parse(cfg, terms.Keys); // EXP-Q1 arms C'/D: opt-in, exact identity when absent",
    "if (expQ1Arms.IsInformationalOnly(rs.Symbol)) { expQ1Arms.InformationalOnlyRejects++; CountSub(ExpQ1ArmFlags.RejectInformationalOnly); continue; }",
    "if (expQ1Arms.IsInformationalOnly(sig.Symbol)) continue; // EXP-Q1 C': no monetary role",
    "// EXP-Q1 C': informational only, never ranked or admitted (no-op when the arm is off)",
    'if (expQ1Arms.IsInformationalOnly(sig.Symbol)) { expQ1Arms.InformationalOnlyRejects++; decisions[ExpQ1ArmFlags.RejectInformationalOnly] = '
    'decisions.GetValueOrDefault(ExpQ1ArmFlags.RejectInformationalOnly) + 1; q1?.Decision("H1", closeTime, sig.Symbol, sig.Horizon, sig.Direction, '
    'ExpQ1ArmFlags.RejectInformationalOnly); continue; }',
    'if (expQ1Arms.AnyEnabled) summary["expQ1Arms"] = expQ1Arms.Telemetry();',
}
# R1 Dev remediation (opt-in, decision-changing only when "remediationCompleteCycleCalibrationFeed": true). Declared
# explicitly so the structural guard stays exact; default-OFF byte identity is proven by research/test_remediation_r1_cycle_feed.py.
EXACT_ADDED |= {
    "public decimal InitialUnits, PartialGrossMidEur; // R1 remediation bookkeeping (passive; read only by RemediationR1Flags)",
    "var r1Flags = RemediationR1Flags.Parse(cfg); // R1 remediation: opt-in complete-cycle calibration feed, exact identity when absent",
    "(realGrossBps, realNetBps, realCostBps) = r1Flags.Apply(p, grossMid, net, FxOrFail(t.Contract.QuoteAsset).DebitToEur, realGrossBps, realNetBps, realCostBps);",
    "RemediationR1Flags.RecordPartial(p, grossMid); // R1: passive bookkeeping, no output effect",
    'if (r1Flags.Enabled) summary["remediationR1"] = r1Flags.Telemetry();',
}
# Wave 2A (RC-2 proposal A, 2026-12-28): opt-in passive multi-engine / multi-horizon IC observer
# ("expWave2aPassiveMultiEngineObserver": true). Private Mxm.Core engine instances, never read by any decision. Exact identity
# when absent/false and decision-neutral when on (proven by research/test_wave2a_passive_observer.py on synthetic data).
EXACT_ADDED |= {
    "Wave2APassiveObserverFlags.SelfTest(Check); // Wave 2A: decision-neutral observer witnesses (default-OFF identity, known-signal IC, no lookahead, n_eff overlap)",
    "var w2aObs = Wave2APassiveObserverFlags.Parse(cfg, tradeFromMs); // Wave 2A (RC-2 A): opt-in passive multi-engine / multi-horizon observer, exact identity when absent",
    "w2aObs.OnH1Closed(closeTime, rlsBatch, signals, m5CausalBufBySymbol, terms); // Wave 2A: passive private-engine IC observer; identity when off; never read by any decision",
    'if (w2aObs.Enabled) summary["expWave2aPassiveObserver"] = w2aObs.Telemetry(endMs); // Wave 2A: passive multi-engine IC ledger; fails closed after window end',
}
# D2 remediation (2026-12-24): opt-in realizable rejected-candidate calibration feed, identity when absent/false.
EXACT_ADDED |= {
    "var d2Flags = RemediationD2Flags.Parse(cfg); // D2 remediation: opt-in realizable rejected-candidate calibration feed, exact identity when absent",
    "d2Flags.OnH1Closed(closeTime, kv.Value, edgeCalibrator); // D2: identity when off; observations only after the outcome bar closed",
    "d2Flags.Register(decision.Reason, closeTime, s.Symbol, s.Direction, s.Horizon, bar, stopDistance, slipReserve, CalibratorFamilyKey(t.AssetClass, s.FamilyId), s.Timeframe, volRegS, rawGrossBps, () => MinimumLotFeasibility.Check(allocator, equityAtClose, usedMarginAtClose, decisionBook, BuildCandidate(minU))); // D2: identity when off; IA-1283-m2 min-lot feasibility",
    'if (d2Flags.Enabled) summary["remediationD2"] = d2Flags.Telemetry(endMs); // IA-1283-i1: fails closed after window end',
}
# EXP-S1 (2026-12-24): opt-in passive realizable attribution + MFE/MAE, identity when absent/false; decision-neutral when on.
EXACT_ADDED |= {
    'var s1Flags = ExpS1Flags.Parse(cfg); // EXP-S1: opt-in passive realizable attribution, exact identity when absent',
    's1Flags.OnH1Closed(closeTime, kv.Value); // EXP-S1: passive; identity when off; never forwarded to the calibrator',
    'if (s1Flags.Enabled)',
    'var s1Book = decisionBook.ToList(); // EXP-S1: decision-time book snapshot (read-only feasibility label)',
    'foreach (var s1c in rawCandidates)',
    'if (!lastH1.TryGetValue(s1c.Symbol, out var s1b) || s1b.OpenMs + Hour != closeTime || s1b.AskC < s1b.BidC || s1b.BidC <= 0m) continue;',
    'var s1t = terms[s1c.Symbol];',
    'var s1fx = Fx(s1t.Contract.QuoteAsset);',
    'var s1cv = s1fx?.DebitToEur ?? 0m;',
    'var s1minU = s1t.Contract.MinimumUnits;',
    'var s1notional = s1minU * s1b.MidC * s1cv;',
    'var s1comm = s1minU > 0m ? Commission(s1t, s1minU, s1b.BidC, s1b.AskC, s1c.Direction > 0, closeTime) + Commission(s1t, s1minU, s1b.BidC, s1b.AskC, s1c.Direction < 0, closeTime) : 0m;',
    'var s1commBps = s1notional > 0m ? (double)(s1comm / s1notional * 10_000m) : 0d;',
    'var s1swap = s1fx is null ? null : NativeBrokerContractCosts.ObservedDailySwapEur(s1t.Contract, closeTime, closeTime + s1c.Horizon * Hour, s1c.Direction, s1minU,',
    's1t.AccountSwapFree, s1t.AccountType, s1t.MoneyDigits, s1t.PriceDigits,',
    '_ => new NativeObservedRolloverQuote(s1b.BidC, s1fx), closeTime, SwapAccrualRounding.ExactFractional);',
    'var s1swapBps = s1swap is decimal s1sv && s1sv < 0m && s1notional > 0m ? (double)(-s1sv / s1notional * 10_000m) : 0d;',
    'var s1stop = (decimal)s1c.StopDistanceFraction * s1b.MidC;',
    'var s1spread = s1b.AskC - s1b.BidC;',
    'var s1slip = Math.Max(s1spread, Math.Max(slippageBps / 10_000m * s1b.MidC, Math.Max(0.001m * s1stop, 0.00001m)));',
    'Func<string>? s1feas = null;',
    'if (s1fx is not null)',
    's1feas = () => MinimumLotFeasibility.Check(allocator, equityAtClose, usedMarginAtClose, s1Book, new CleanSlateCandidate(s1c.Symbol, s1t.Factor, s1c.FamilyId, s1c.Direction, s1c.Direction > 0 ? s1b.AskC : s1b.BidC, s1stop, s1slip, s1cv,',
    'GapQ99(gaps[s1c.Symbol], s1t.AssetClass), CanCross(gaps[s1c.Symbol], closeTime, s1t.AssetClass), Commission(s1t, s1minU, s1b.BidC, s1b.AskC, s1c.Direction > 0, closeTime) / s1minU, Commission(s1t, s1minU, s1b.BidC, s1b.AskC, s1c.Direction < 0, closeTime) / s1minU, 0m, 0m, 0m,',
    's1t.MarginPerUnitEur, s1minU, s1t.Contract.VolumeStepUnits, s1t.Contract.MaximumUnits, s1c.ScoreLowerBound, s1b.MidC));',
    's1Flags.Stage(s1c.Symbol, s1c.Direction, s1c.Horizon, closeTime, s1b.BidC, s1b.AskC, s1stop, s1slip, s1commBps, 2d * (double)slippageBps, s1swapBps, s1feas);',
    'if (s1Flags.Enabled && expQ1Arms.IsInformationalOnly(sig.Symbol)) s1Flags.Resolve(closeTime, sig.Symbol, sig.Horizon, sig.Direction, ExpQ1ArmFlags.RejectInformationalOnly); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && st.Exclusion is not null) s1Flags.Resolve(closeTime, sig.Symbol, sig.Horizon, sig.Direction, "SKIP_SYMBOL_EXCLUDED_" + st.Exclusion); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && (!lastH1.TryGetValue(sig.Symbol, out var s1sb) || s1sb.OpenMs + Hour != closeTime)) s1Flags.Resolve(closeTime, sig.Symbol, sig.Horizon, sig.Direction, "SKIP_NO_FRESH_QUOTE"); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && (sb.AskC < sb.BidC || sb.BidC <= 0m)) s1Flags.Resolve(closeTime, sig.Symbol, sig.Horizon, sig.Direction, "SKIP_CROSSED_DECISION_QUOTE"); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && Fx(st.Contract.QuoteAsset) is null) s1Flags.Resolve(closeTime, sig.Symbol, sig.Horizon, sig.Direction, "SKIP_FX_CONVERSION_UNKNOWN"); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && sSwapRaw is not decimal) s1Flags.Resolve(closeTime, sig.Symbol, sig.Horizon, sig.Direction, "SKIP_SWAP_UNPRICEABLE"); // EXP-S1 passive final reason',
    's1Flags.Resolve(closeTime, rc.Candidate.Symbol, rc.Candidate.HorizonHours, rc.Candidate.Direction, rc.Reason); // EXP-S1 passive final reason',
    'void S1Resolve(string reason) { if (s1Flags.Enabled && !reason.StartsWith("ADMIT", StringComparison.Ordinal)) s1Flags.Resolve(closeTime, s.Symbol, s.Horizon, s.Direction, reason); } // EXP-S1 passive; admitted candidates resolved at fill',
    'if (s1Flags.Enabled && (t.Exclusion is not null)) S1Resolve("SKIP_SYMBOL_EXCLUDED_" + t.Exclusion); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && !PortfolioCandidateRanker.TryValidateSymbolDirection(s.Symbol, s.Direction, activeDirections, out var s1DirReject)) S1Resolve(s1DirReject); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && (remainingPositions.Any(p => p.Symbol == s.Symbol && p.Horizon == s.Horizon) || pendingSymbolHorizons.Contains((s.Symbol, s.Horizon)))) S1Resolve("SKIP_ALREADY_OPEN_SYMBOL_HORIZON"); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && (bar.OpenMs + Hour != closeTime)) S1Resolve("SKIP_NO_FRESH_QUOTE"); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && (bar.AskC < bar.BidC || bar.BidC <= 0m)) S1Resolve("SKIP_CROSSED_DECISION_QUOTE"); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && (fxd is null)) S1Resolve("SKIP_FX_CONVERSION_UNKNOWN"); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && (stopDistance <= 0m)) S1Resolve("SKIP_ZERO_STOP"); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && (expectedSwapMinU is not decimal)) S1Resolve("SKIP_SWAP_UNPRICEABLE"); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && (sigmaCycle <= 0m)) S1Resolve("SKIP_ZERO_SIGMA"); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && (!unitEconAdapter.PassesLiquiditySpreadFilter(s.Symbol, curSpreadBps))) S1Resolve("REJECT_CAUSAL_LIQUIDITY_SPREAD_SPIKE"); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && (!adapterEval.Admitted)) S1Resolve(adapterEval.ReasonCode); // EXP-S1 passive final reason',
    'S1Resolve(string.IsNullOrEmpty(preCapReject) ? CausalUnitEconomicsGovernance.RejectSinglePositionWclCap : preCapReject); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && (!double.IsFinite(rawGrossBps))) S1Resolve("REJECT_NON_FINITE_GROSS_PREDICTION"); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && (!double.IsFinite(stopTailBpsCand) || stopTailBpsCand < 0d)) S1Resolve("REJECT_STOP_TAIL_UNPRICEABLE"); // EXP-S1 passive final reason',
    'S1Resolve(postTwoTierReject); // EXP-S1 passive final reason',
    'S1Resolve("REJECT_CAUSAL_FRICTION_TO_VOLATILITY"); // EXP-S1 passive final reason',
    'S1Resolve(xixaReject); // EXP-S1 passive final reason',
    'S1Resolve(decision.Reason); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && decision.Reason.StartsWith("ADMIT", StringComparison.Ordinal) && (!decision.Admitted || decision.VolumeUnits <= 0m)) s1Flags.Resolve(closeTime, s.Symbol, s.Horizon, s.Direction, decision.Reason); // EXP-S1 passive: admitted reason without volume',
    'foreach (var s1pf in pendingFills)',
    's1Flags.Resolve(closeTime, s1pf.Signal.Symbol, s1pf.Signal.Horizon, s1pf.Signal.Direction, "SKIP_UNEXECUTED_ACTIVE_CLOSE"); // EXP-S1 passive final reason',
    'void S1ResolveFill(string reason) { s1Flags.Resolve(closeTime, pf.Signal.Symbol, pf.Signal.Horizon, pf.Signal.Direction, reason); } // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && (next is null)) S1ResolveFill("SKIP_NO_NEXT_EXECUTABLE_QUOTE"); // EXP-S1 passive final reason',
    'if (s1Flags.Enabled && (next.AskO < next.BidO || next.BidO <= 0m)) S1ResolveFill("SKIP_CROSSED_FILL_QUOTE"); // EXP-S1 passive final reason',
    'S1ResolveFill(PassiveRealizableAttributionObserver.ReasonFilled); // EXP-S1 passive: filled',
    's1Flags.Commit(); // EXP-S1 passive: register staged candidates with their final reason; identity when off',
    'if (s1Flags.Enabled) summary["expS1"] = s1Flags.Telemetry(endMs); // EXP-S1: fails closed after window end',
}
# EXP-AB 2x2 (2026-12-25, scope DEV_WAVE2EVAL_ONLY): opt-in Track A asymmetric exit + Track B B1/B2 engines + passive telemetry; exact identity when
# absent/false (proven by research/test_exp_ab_2x2.py byte-identity on synthetic data). Decision-changing only when enabled.
EXACT_ADDED |= {
    "var abFlags = ExpAbFlags.Parse(cfg); // EXP-AB 2x2: opt-in Track A exit / Track B engine / passive telemetry, exact identity when absent",
    "(compactAlphaSignals, compactManagementSignals) = abFlags.PistaBSignals(closeTime, kv.Value, terms, executiveSet.Partition, compactAlphaSignals, compactManagementSignals); // EXP-AB Track B: identity when off",
    "if (abFlags.ApplyPistaA(p, st, hb, exitCommEst, exitSlipEst, pcv, pendingActiveActions)) continue; // EXP-AB Track A: identity when off; new stop checked from t+1",
    'if (abFlags.Enabled) summary["expAb"] = abFlags.Telemetry(endMs, closed, ExpAbProtectionObserver.Observe(initialCapital, nonCanonical, allocator.Config, nativeExecutiveAuthority.PartitionConfig, unitEconAdapter.Config, Wave2ExecutionUnitEconomicsConfig, Wave2DdThrottleConfig)); // EXP-AB: fails closed after window end; protections read from runtime config',
    "ExpAbFlags.SelfTest(Check); // EXP-AB behavioural selftest (IA-1287-m6)",
}
# EXP-AB+C1 V1/V2 (2026-12-25, scope DEV_WAVE2EVAL_ONLY): one passive FloorGuard context observer line; a no-op unless the
# opt-in V1/V2 telemetry is on (reads only, returns void). Decision-neutrality is proven by research/test_exp_ab_c1_v1v2.py.
EXACT_ADDED |= {
    'abFlags.ObserveFloorGuard(c, eqAdverse, allocator, book, toClose, id => { var q = positions.FirstOrDefault(x => x.Id == id); return (q?.Symbol ?? "PENDING_OR_UNKNOWN", q is not null && !fresh.ContainsKey(q.Symbol)); }); // EXP-AB+C1 V1/V2: passive FloorGuard context (no-op unless V1/V2 telemetry is on)',
}
# EXP-AB+C1 V3 (2026-12-25, scope DEV_WAVE2EVAL_ONLY, DIRECTOR ask-5w77ua): three Factor A lines. The two observers feed the SAME
# adapter observation into the class x family x horizon pool (no-op unless V3 Factor A or the V3 telemetry is on); the OR-rule
# line returns its input unchanged unless "expAbV3ClassFamilyHorizonPooling" is true (strictly more restrictive when on).
# Default-OFF byte identity and V3 telemetry decision-neutrality are proven by research/test_exp_ab_c1_v3.py.
EXACT_ADDED |= {
    "abFlags.ObserveClassEpisode(t.AssetClass, new UnitEconomicsObservation(p.Symbol, p.FamilyId, p.Timeframe, realNetBps, realGrossBps, realCostBps, at, IsShadowEpisode: false, OverlapHorizonBars: 1), at); // EXP-AB+C1 V3 Factor A: same observation into the class x family x horizon pool (no-op unless V3 A / V3 telemetry is on)",
    "abFlags.ObserveClassEpisode(terms[mo.Symbol].AssetClass, new UnitEconomicsObservation(mo.Symbol, mo.FamilyId, mo.Timeframe, mo.NetShadowBps, mo.GrossBps, mo.TotalRealizedCostBps, closeTime, IsShadowEpisode: true, OverlapHorizonBars: Math.Max(1, mo.HorizonBars)), closeTime); // EXP-AB+C1 V3 Factor A: same shadow observation into the class x family x horizon pool (no-op unless V3 A / V3 telemetry is on)",
    "adapterEval = abFlags.ApplyClassPooling(adapterEval, t.AssetClass, s.Symbol, s.FamilyId, s.Timeframe, closeTime); // EXP-AB+C1 V3 Factor A: OR rule (symbol || class x family x horizon soft-demoted), strictly more restrictive; identity unless V3 A is on",
}
# EXP-AB+C1 V4 (2026-12-25, scope DEV_WAVE2EVAL_ONLY, DIRECTOR ask-ymo44q): three lines. AttachSymbolAdapter is a no-op unless a
# V4 key is on (Factor P enables the Core persistent-evidence probe on the fresh per-symbol adapter); ObserveV4ShadowMatured is a
# passive observer of the existing shadow replay; RejectStopGeometry returns false unless "expAbV4RejectVolCapClippedEntries" is
# true. Default-OFF byte identity and V4 telemetry decision-neutrality are proven by research/test_exp_ab_c1_v4.py.
EXACT_ADDED |= {
    "abFlags.AttachSymbolAdapter(unitEconAdapter); // EXP-AB+C1 V4 Factor P: persistent-evidence cooldown probe on the per-symbol adapter (no-op unless V4 P / V4 telemetry is on)",
    "abFlags.ObserveV4ShadowMatured(mo); // EXP-AB+C1 V4 Factor G: passive shadow of the stop-geometry-rejected candidates (no-op unless V4 is on)",
    "if (abFlags.RejectStopGeometry(s.Symbol, s.FamilyId, s.Horizon, s.Direction, t.AssetClass, closeTime, h1StepIndex)) { S1Resolve(ExpAbFlags.ReasonStopGeometryClamped); Count(ExpAbFlags.ReasonStopGeometryClamped); continue; } // EXP-AB+C1 V4 Factor G: reject a Track B candidate whose requested stop exceeds the 2.5% cap (identity unless V4 G is on)",
}

# ED60 forensic causal telemetry (2026-12-26, scope DEV_WAVE2EVAL_ONLY, DIRECTOR ask-ikywfh): passive hooks that are no-ops unless
# "expEd60ForensicTelemetry" is true, plus the FLOOR_GUARD UNKNOWN family fix (ClosedCycle.FamilyId set from Position.FamilyId; not
# written to cycles.csv). Default-OFF byte identity and A x B decision neutrality are proven by research/test_exp_ed60_forensic.py.
EXACT_ADDED |= {
    'FamilyId = p.FamilyId, // ED60: entry family on the closed leg (passive; FLOOR_GUARD UNKNOWN fix)',
    'ed60.ObserveAllocator(closeTime, s.Symbol, s.Horizon, s.Direction, s.FamilyId, t.AssetClass, rawGrossBps, calEst.CalibratedGrossEdgeBps, calEst.EffectiveObservations, warmupBlendW, adapterEval.TrustMultiplier, calibratedGrossBps, stopTailBpsCand, bar.MidC, cv, cand.ExpectedGrossPerUnitEur, cand.ExpectedCostPerUnitEur, stopTailPerUnitEurCand, decision.Reason, decision.VolumeUnits, decision.BreakerTripped, minU, preCapUnits, decision.FrontierVolume, equityAtClose); // ED60: passive allocator input decomposition (adaptive memory channels; no-op unless on)',
    'ed60.ObserveOpen(closeTime, positions[^1], t.AssetClass, t.Contract.MinimumUnits); // ED60: passive open record (ID chain decision -> position; no-op unless on)',
    'ed60.ObserveRawCandidates(closeTime, rawCandidates.Count); // ED60: passive count of unified raw candidates (no-op unless on)',
    'ed60.ObserveStep(closeTime, decisions); // ED60: passive per-step delta of the native decision counters (no-op unless on)',
    'ed60.ObserveTradable(closeTime, compactAlphaSignals.Count); // ED60: passive count of tradable entry signals after the canonical partition (no-op unless on)',
    'if (ed60.Enabled) summary["expEd60Forensic"] = ed60.Telemetry(tradeFromMs, endMs, closed, decisions, abFlags, outDir); // ED60: passive forensic telemetry + private per-ID ledgers (opt-in)',
    'public string FamilyId = ""; // ED60: entry family carried by every closed leg (authority for family attribution; FLOOR_GUARD UNKNOWN fix); not written to cycles.csv',
    'var ed60 = ExpEd60Forensic.Parse(cfg); // ED60 forensic causal telemetry: opt-in, exact identity when absent (decision-neutral observer)',
}

# EXP-AB+C1 V5 (2026-12-26, scope DEV_WAVE2EVAL_ONLY, Ed. 60 causal synthesis): one load-time hook, an exact identity unless a V5
# key is true ("expAbV5ClassMapCompletion" / "expAbV5RemainderBreakEven" / "expAbC1V5PassiveTelemetry"). Default-OFF byte identity
# and the Factor U / R mechanics are proven by research/test_exp_ab_c1_v5.py and the Wave2Eval --selftest EXPABC1V5_* witnesses.
EXACT_ADDED |= {
    "abFlags.ApplyV5ClassMap(terms); // EXP-AB+C1 V5 Factor U: ex-ante class / factor for the unknown-class Dev supplement symbols (identity unless V5 is on)",
}
EXACT_REMOVED = {
    'return Run(opt["h1"], opt["m5"], opt["terms"], opt["config"], opt["out"], opt.GetValueOrDefault("gaps"));',
    "private static int Run(string h1Path, string m5Path, string termsPath, string configPath, string outDir, string? gapsPath)",
}

# EXP-C1 Causal Constraint Cleanup (2026-12-25, DIRECTOR ask-bvubmb): opt-in "expC1CausalConstraintCleanup", identity when
# absent/false (every ExpC1Flags method returns its input / does nothing). Default-OFF byte identity is proven by
# research/test_exp_c1_constraint_cleanup.py against a full baseline tree (Core included).
# IA-1288 remediation: the EXP-C1 gap layer is a Bid-only bounded window fed from the H1 bars (no gapsPath, no GapState), real
# slippage in the inputs, and the 0.20 execution friction check is skipped only when the engine gate is <= 0.20 (CompactAlpha).
EXACT_ADDED |= {
    "var c1Flags = ExpC1Flags.Parse(cfg); // EXP-C1 constraint cleanup: opt-in, exact identity when absent",
    "var nativeExecutiveAuthority = new NativeExecutiveAuthority(compactAlphaConfig, new UniversePartitionConfig(), macroMicroConfig, intradayConfig, c1Flags.Enabled);",
    "c1Flags.AddInputs(sym, mb.BidC, mb.AskC, fxSub.DebitToEur, minUSub, stSub.MarginPerUnitEur, commPerUnitSub, stSub.AssetClass, subCloseMs, slippageBps / 10_000m * midSub); // EXP-C1: identity when off",
    "var subSet = executiveAuthority.Decide(c1Flags.Snapshot(new ExecutiveSnapshot(subCloseMs, subBatch, subEqClose, subEconomics, subOpen), Math.Max(peakEquity, subEqClose), positions.Sum(p => p.MarginEur)));",
    "subTwoTierCaps = c1Flags.UnifiedCaps(subTwoTierCaps, subEqClose, subEffectivePeak, subDdThrottle.WclCapMultiplier); // EXP-C1: identity when off",
    "c1Flags.OnH1Closed(closeTime, kv.Value, terms); // EXP-C1: Bid-only bounded gap window + gap-layer digest; identity when off",
    "c1Flags.AddInputs(eb.Symbol, ehb.BidC, ehb.AskC, efx.DebitToEur, eMinU, et.MarginPerUnitEur, eCommPerUnit, et.AssetClass, closeTime, slippageBps / 10_000m * ehb.MidC); // EXP-C1: identity when off",
    "var executiveSet = executiveAuthority.Decide(c1Flags.Snapshot(new ExecutiveSnapshot(closeTime, rlsBatch, execEquity, execEconomics, executiveOpen), Math.Max(peakEquity, execEquity), positions.Sum(p => p.MarginEur)));",
    "twoTierCaps = c1Flags.UnifiedCaps(twoTierCaps, equityAtClose, effectivePeakAtClose, ddThrottle.WclCapMultiplier); // EXP-C1: identity when off",
    "if (!c1Flags.SkipDuplicateFrictionFilter(macroMicroConfig?.MaxFrictionToVolatilityRatio ?? (isExecutiveSignalMode && intradayConfig is null ? compactAlphaConfig.MaxFrictionToVolatilityRatio : double.PositiveInfinity)) && !CausalUnitEconomicsAdapter.PassesFrictionToVolatilityFilter(trueCostAtExecBps, s.SigmaHorizon))",
    "if (c1Flags.Enabled) summary[\"expC1ConstraintCleanup\"] = c1Flags.Telemetry();",
}
EXACT_REMOVED |= {
    "var nativeExecutiveAuthority = new NativeExecutiveAuthority(compactAlphaConfig, new UniversePartitionConfig(), macroMicroConfig, intradayConfig);",
    "var subSet = executiveAuthority.Decide(new ExecutiveSnapshot(subCloseMs, subBatch, subEqClose, subEconomics, subOpen));",
    "var executiveSet = executiveAuthority.Decide(new ExecutiveSnapshot(closeTime, rlsBatch, execEquity, execEconomics, executiveOpen));",
    "if (!CausalUnitEconomicsAdapter.PassesFrictionToVolatilityFilter(trueCostAtExecBps, s.SigmaHorizon))",
}

# Wave 1B (RC-1, 2026-12-28): opt-in causal calibrator convergence ("remediationWave1bCalibratorConvergence": true): single
# empirical-Bayes shrink + Kish SE, decision/update regime alignment, causal idle decay, complete-cycle feed (implies R1).
# Exact identity when absent/false (proven by research/test_wave1b_calibrator_convergence.py byte-identity on synthetic data).
EXACT_ADDED |= {
    "if (w1bFlags.Enabled) summary[\"remediationWave1bCalibrator\"] = w1bFlags.Telemetry();",
    "w1bFlags.BindEntryRegime(positions[^1], closeTime, edgeCalibrator, ewmaRangeFracBySymbol, ewmaLongRangeFracBySymbol); // Wave 1B: entry regime = decision regime; identity when off",
    "w1bFlags.NoteDecisionRegime(closeTime, s.Symbol, s.Horizon, volRegS); // Wave 1B: regime used by the calibrator for this admitted decision; identity when off",
    "w1bFlags.AdvanceClock(edgeCalibrator, closeTime); // Wave 1B: causal decision clock for idle decay; identity when off",
    "w1bFlags.BindEntryRegime(positions[^1], long.MinValue, edgeCalibrator, ewmaRangeFracBySymbol, ewmaLongRangeFracBySymbol); // Wave 1B: sub-hour entry, fill-time regime; identity when off",
    "volReg = w1bFlags.AlignRegime(p, volReg); // Wave 1B: credit the entry-decision regime, not the close-time regime; identity when off",
    "edgeCalibrator = w1bFlags.Calibrator(edgeCalibrator, Wave2EdgeCalibratorConfig); // Wave 1B: single shrink + causal idle decay when on; identity when off",
    "var w1bFlags = Wave1BCalibratorFlags.Parse(cfg); // Wave 1B (RC-1): opt-in causal calibrator convergence, exact identity when absent",
    "Wave1BCalibratorFlags.SelfTest(Check); // Wave 1B (RC-1) T5 wiring witnesses under the real Wave2 configuration (lambda 0.96)",
    # audit PR #1299 F1 / F4: fail-closed warm-up policy of idle-decayed cells and calibrator-observation veto (identity when off)
    "warmupBlendW = w1bFlags.WarmupBlendWeight(calEst, warmupBlendW, edgeCalibrator, closeTime); // Wave 1B (F1): an idle-decayed cell never re-admits the raw signal, fail-closed to the prior; identity when off",
    "if (!w1bFlags.ObservationVetoed(r1Flags)) // Wave 1B (F4): fail-closed, no calibrator observation without entry regime or valid complete cycle; identity when off",
}

# Wave 1A (PR #1300, DIRECTOR ask-rhhwlx / ask-ih6div, audit M4): SINGLE Core economic authority in Wave2Eval. Declared line by line (no
# pattern, no suppression): every added line is either a call of the single Core authority (NativeContinuousRiskAllocator.
# EffectiveWorstCaseLossEur / ActiveManagementBudgetEur, CleanSlateFamilyCircuitBreaker.RealizedNetIr) replacing a parallel local formula
# (max(stop, gap) WCL, 0.70 x peak floor, broker E - usedMargin APM budget, inline NET / sigma), or a --selftest witness (E329 fixture
# that encoded the double deduction, m7 rotation discriminator, T2-SHARED literal oracle). DECISION-CHANGING by design (declared in the
# PR body, synthetic delta measured by research/test_wave1a_single_authority_e2e.py); the D1 lint forbids the removed forms anywhere.
EXACT_ADDED |= {
    "ExpectedNetEdgeBps: 30d, ExpectedNetEdgeEur: 1.35m, RequiredMarginEur: 40m, RequiredRiskBudgetEur: 8m,",
    "// Wave 1A (E329): advEur = 1.35 - 0.50 - 0.10 (close; candidate NET deducted once) = 0.75 < 2.0 * (0.10 + 0.30) = 0.80 -> Hold!",
    "var rotAbove2x = CleanSlateActivePositionManager.Evaluate(new ActivePositionManagementRequest(apmPos with { CurrentSignalDirection = 1, HoldingBars = 4, ExpectedResidualEdgeEur = 0.50m, CurrentExpectedResidualEdgeBps = 5d }, new[] { sub2xCand with { ExpectedNetEdgeEur = 1.50m } }, FreeMarginEur: 0m, FreeRiskBudgetEur: 0m, Config: Wave2AntiChurnApmConfig)); // Wave 1A m7: 1.50 - 0.50 - 0.10 = 0.90 >= 0.80 rotates; the double deduction (0.60) would Hold",
    "Check(rotAbove2x.InputValid && rotAbove2x.Action == ActivePositionAction.Close && rotAbove2x.RotatedToSymbol == \"XAUUSD\", \"W7_APM_ROTATION_SINGLE_DEDUCTION_DISCRIMINATES_M4\");",
    "var t2Held = new CleanSlateExposure(\"T2E\", \"EURUSD\", \"FX_USD\", \"MH-TSR\", CleanSlateExposureKind.Held, 1000m, 1.1000m, 1.0900m, 0.0002m, 0.9m, 0.005m, true, 0.07m, 0m, 40m, 1.1000m); // Wave 1A T2-SHARED scenario (same literals as Mxm.Checks WAVE1A-T2-E2E)",
    "var t2Budget = NativeContinuousRiskAllocator.ActiveManagementBudgetEur(ContinuousRiskConfig.Canonical, 400m, 450m, new[] { t2Held }, true); // Wave 1A T2-SHARED: Wave2Eval APM budget authority",
    "Check(t2Budget.UsedRiskEur == 29.05m && t2Budget.FreeMarginEur == 160m && t2Budget.FreeRiskBudgetEur == 46.95m && !t2Budget.FailClosed, \"WAVE1A_T2_SHARED_APM_BUDGET_LITERAL_ORACLE\");",
    "closedIr.Add((at, CleanSlateFamilyCircuitBreaker.RealizedNetIr(net, p.SigmaEurAtEntry))); // Wave 1A: single Core breaker unit (NET / σ)",
    "var reqRisk = NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(allocator.Config, st.Factor, sig.Symbol, sMinU, sStop, sSlip, sb.MidC, scv, sGap, true, sExitComm * sMinU, sEntryComm * sMinU); // Wave 1A (E258): allocator effective Core WCL at the minimum lot",
    "var (apmBook, apmBookComplete) = (new List<CleanSlateExposure>(positions.Count), true); // Wave 1A (E258 / D1 / E461, audit m4): APM budget = ONE Core function, same inputs as Replay / Cloud",
    "foreach (var p in positions) if (lastH1.TryGetValue(p.Symbol, out var rb) && Fx(terms[p.Symbol].Contract.QuoteAsset) is not null && (p.Direction > 0 ? rb.BidC : rb.AskC) > 0m) apmBook.Add(Exposure(p, p.Direction > 0 ? rb.BidC : rb.AskC, closeTime)); else apmBookComplete = false; // Wave 1A m4: a held position without a live quote makes the budget fail-closed",
    "var apmBudget = NativeContinuousRiskAllocator.ActiveManagementBudgetEur(allocator.Config, equityAtClose, allocator.PeakKnown ? peakEquity : null, apmBook, apmBookComplete); // Wave 1A: single Core APM budget (0.50 E - usedMargin, E - F_t - Σ effective WCL)",
    "return pcv > 0m ? apmBudget.RiskOf(p.Id) : 0m; // Wave 1A: effective Core WCL of the same book the allocator sums",
    "var freeMarginForApm = apmBudget.FreeMarginEur; // Wave 1A (E461): 50% margin cap budget, never the broker E - usedMargin",
    "var freeRiskForApm = usedRiskAtClose == apmBudget.UsedRiskEur ? apmBudget.FreeRiskBudgetEur : 0m; // Wave 1A: fail-closed unless the evaluated book IS the Core budget book",
    "var riskUsedEur = apmBudget.RiskOf(p.Id);",
    "(double)(pcv > 0m ? NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(allocator.Config, Exposure(p, lastH1.TryGetValue(p.Symbol, out var rb) && (p.Direction > 0 ? rb.BidC : rb.AskC) > 0m ? (p.Direction > 0 ? rb.BidC : rb.AskC) : p.EntryExec, closeTime)) : 0m)); // Wave 1A (E258): ranker risk = allocator effective Core WCL (same Exposure(...) as the FloorGuard)",
    "var standaloneWclEur = (double)NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(allocator.Config, st.Factor, sig.Symbol, sMinU, sStop, sSlip, sb.MidC, scv, sGap, true, sExitComm * sMinU, sEntryComm * sMinU); // Wave 1A (E258): single Core WCL",
}
EXACT_REMOVED |= {
    "ExpectedNetEdgeBps: 30d, ExpectedNetEdgeEur: 1.50m, RequiredMarginEur: 40m, RequiredRiskBudgetEur: 8m,",
    "// totalRotationCost = 0.10 + 0.30 = 0.40; advEur = 1.50 - 0.50 - 0.40 = 0.60 < 2.0 * 0.40 (0.80) -> Hold!",
    "closedIr.Add((at, p.SigmaEurAtEntry > 0m ? (double)(net / p.SigmaEurAtEntry) : 0d));",
    "var reqRisk = (Math.Max(sStop, sb.MidC * sGap) + sSlip) * scv * sMinU + (sEntryComm + sExitComm) * sMinU;",
    "return (Math.Max(p.StopDistance, p.EntryExec * p.GapQ99) + p.SlipReserve) * p.Units * pcv;",
    "var freeMarginForApm = Math.Max(0m, equityAtClose - usedMarginAtClose);",
    "var ddHeadroomEur = Math.Max(0m, equityAtClose - 0.70m * Math.Max(peakEquity, equityAtClose));",
    "var freeRiskForApm = Math.Max(0m, ddHeadroomEur - usedRiskAtClose);",
    "var riskUsedEur = (Math.Max(p.StopDistance, p.EntryExec * p.GapQ99) + p.SlipReserve) * p.Units * pcv;",
    "(double)((Math.Max(p.StopDistance, p.EntryExec * p.GapQ99) + p.SlipReserve) * p.Units * pcv));",
    "var standaloneWclEur = (double)((Math.Max(sStop, sb.MidC * sGap) + sSlip) * scv * sMinU + (sEntryComm + sExitComm) * sMinU);",
}

# FloorGuard varianta A (DIRECTOR ask-w6svy7; audit: team/internal-audit-pr1323-2c0731c3.md sha256:fbdae67d5dd05d63d089d39f5fb461f7f189b84daa544fd5e016ff51bd4bf52f): exact linia care transmite distanta initiala de stop in Exposure().
EXACT_ADDED |= {
    "Commission(t, p.Units, refPx, refPx, p.Direction < 0, at), 0m, p.MarginEur, refPx, p.StopDistance > 0m ? p.StopDistance : null); // FloorGuard varianta A (DIRECTOR ask-w6svy7): distanta initiala de stop",
}
EXACT_REMOVED |= {
    "Commission(t, p.Units, refPx, refPx, p.Direction < 0, at), 0m, p.MarginEur, refPx);",
}

def _hunks(diff_text):
    hunks, hunk = [], None
    for line in diff_text.splitlines():
        if line.startswith(("+++", "---", "diff ", "index ")):
            continue
        if line.startswith("@@"):
            hunk = {"-": [], "+": []}
            hunks.append(hunk)
            continue
        if hunk is not None and line[:1] in "+-":
            hunk[line[0]].append(line[1:])
    return hunks


def lint(diff_text):
    """Return the list of violations ([] == only permitted forms)."""
    violations = []
    for h in _hunks(diff_text):
        removed = list(h["-"])
        added = h["+"]
        # EXP-S1: structural lines ('{', '}', blank) are permitted only inside a hunk that also adds an EXP-S1 line.
        s1_context = any("s1" in x.lower() for x in added)
        i = 0
        while i < len(added):
            raw = added[i]
            a = raw.strip()
            if s1_context and a in ("{", "}", ""):
                i += 1
                continue
            if a in EXACT_ADDED or RE_STANDALONE.match(a) or RE_ARM_D.match(a):
                i += 1
                continue
            if RE_GUARD.match(a):
                if i + 2 < len(added) and RE_GUARD_FOREACH.match(added[i + 1].strip()) and RE_GUARD_CALL.match(added[i + 2].strip()):
                    var = RE_GUARD_FOREACH.match(added[i + 1].strip()).group(1)
                    call = added[i + 2].strip()
                    # the guarded call may only read the loop variable (q1c / q1pf), closeTime and string literals
                    if re.fullmatch(r'q1\.%s\((?:"[A-Z0-9_]+"|closeTime|%s(?:\.[A-Za-z]+)+)(?:, (?:"[A-Z0-9_]+"|closeTime|%s(?:\.[A-Za-z]+)+))*\);'
                                    % (HOOKS, var, var), call):
                        i += 3
                        continue
                violations.append("guard not followed by an exact guarded hook: " + a)
                i += 1
                continue
            hooks = RE_INLINE.findall(raw)
            if len(hooks) == 1:
                base = RE_INLINE.sub("", raw, count=1)
                if base in removed:
                    removed.remove(base)
                    i += 1
                    continue
            violations.append("non-permitted added line: " + a)
            i += 1
        for r in removed:
            if r.strip() not in EXACT_REMOVED:
                violations.append("baseline line altered/removed: " + r.strip())
    return violations


def diff_against(root, base_ref):
    return subprocess.run(["git", "-C", str(root), "diff", "-U0", base_ref, "--", "research/wave2eval/Program.cs"],
                          capture_output=True, text=True, check=True).stdout


if __name__ == "__main__":
    ref = sys.argv[1] if len(sys.argv) > 1 else DEFAULT_BASE_REF
    v = lint(diff_against(Path(__file__).resolve().parent.parent, ref))
    print("\n".join(v) if v else "EXPQ1_DIFF_LINT_OK")
    sys.exit(1 if v else 0)
