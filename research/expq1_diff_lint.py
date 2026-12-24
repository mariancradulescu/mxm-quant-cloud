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
# D2 remediation (2026-12-24): opt-in realizable rejected-candidate calibration feed, identity when absent/false.
EXACT_ADDED |= {
    "var d2Flags = RemediationD2Flags.Parse(cfg); // D2 remediation: opt-in realizable rejected-candidate calibration feed, exact identity when absent",
    "d2Flags.OnH1Closed(closeTime, kv.Value, edgeCalibrator); // D2: identity when off; observations only after the outcome bar closed",
    "d2Flags.Register(decision.Reason, closeTime, s.Symbol, s.Direction, s.Horizon, bar, stopDistance, slipReserve, CalibratorFamilyKey(t.AssetClass, s.FamilyId), s.Timeframe, volRegS, rawGrossBps, () => MinimumLotFeasibility.Check(allocator, equityAtClose, usedMarginAtClose, decisionBook, BuildCandidate(minU))); // D2: identity when off; IA-1283-m2 min-lot feasibility",
    'if (d2Flags.Enabled) summary["remediationD2"] = d2Flags.Telemetry(endMs); // IA-1283-i1: fails closed after window end',
}
EXACT_REMOVED = {
    'return Run(opt["h1"], opt["m5"], opt["terms"], opt["config"], opt["out"], opt.GetValueOrDefault("gaps"));',
    "private static int Run(string h1Path, string m5Path, string termsPath, string configPath, string outDir, string? gapsPath)",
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
        i = 0
        while i < len(added):
            raw = added[i]
            a = raw.strip()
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
