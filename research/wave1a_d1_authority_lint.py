#!/usr/bin/env python3
"""Wave 1A D1 lint: single Core economic authority for WCL and the drawdown floor (audit PR #1300 M1).

Fails (exit 1) when production C# outside the single authority (src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs)
re-derives the worst-case loss or the drawdown floor:
  D1-WCL-BASE    a call of the BASE NativeContinuousRiskAllocator.WorstCaseLoss(...) (no asset-class / flash-gap floor; fill
                 revalidation, feasibility and APM budgets must use ValidatedEffectiveWorstCaseLossEur / EffectiveWorstCaseLossEur);
  D1-WCL-MAX     a max(stop, gap) WCL form: Math.Max(<...stop...>, <...gap...>) (the additive kernel is the only WCL);
  D1-FLOOR-072   the literal 0.72m (F_t / Peak must derive from NativeContinuousRiskAllocator.AdmissionFloorFraction / AdmissionFloorEur);
  D1-FLOOR-070   0.70m multiplied by a peak / equity operand (the OWNER hard limit is NativeContinuousRiskAllocator.HardDrawdownFloorEur);
  D1-FLOOR-SUM   an inline (FloorFraction + SafetyBufferFraction) * x floor (use AdmissionFloorEur);
  D1-WCL-KERNEL  a direct call of the RAW additive kernel NativeContinuousRiskAllocator.WorstCaseLossEur(...) (the caller picks the gap,
                 so the base gap can be fed silently: re-audit #1300 mutants A1/A2/A3); only the authority itself may call it, every
                 other component goes through EffectiveWorstCaseLossEur / ValidatedEffectiveWorstCaseLossEur / CandidateWorstCaseLossEur;
  D1-FILL-BOOK   (file-level pins, follow-up M-N1) the fill revalidation request of the three fill sites takes its book WCL ONLY from the
                 Core fill-book authority CleanSlateFillBookRisk: Replay / Cloud adapter ExistingFactorWorstCaseEur:
                 CleanSlateFillBookRisk.ExistingFactorWorstCaseEur(_config.RiskConfig, openExposures, bar.Factor); the cBot
                 (MxmCloud.CleanSlate.cs, not compilable outside the cTrader runtime) builds exactly one request whose Held + Pending and
                 factor WCL are fillBook.HeldPendingWorstCaseEur / fillBook.ExistingFactorWorstCaseEur(intentClass.Factor), with one
                 CleanSlateFillBookRisk.FromBook(...) and NO WCL computation of its own (no call of any *WorstCaseLoss*(...)); its fill
                 margin is the single Core basis UnifiedOrderMarginEur(...) over fillBook.ExistingSymbolNotionalEur(intent.Symbol) (m-N2).
  D1-GATE-MARGIN (file-level pins, free margin unică / ask DIRECTOR 23:18 FM1) Replay and the Cloud adapter hand the dynamic-universe
                 gate broker-side inputs ONLY (one CleanSlateDynamicUniverseGate.EvaluateCandidateGate call each: Replay brokerMarginEur:
                 brokerMarginForGate + brokerFreeMarginEur: null; Cloud brokerMarginEur: currentLedger.MarginEur + brokerFreeMarginEur:
                 currentLedger.FreeMarginEur) and contain NO Free/Used computation of their own: no CleanSlateGateAccountMargin.*, no
                 DynamicUniverseEligibilityEngine.Evaluate(, no new DynamicUniverseAccountState(, no usedMarginEur: argument (Replay: no
                 freeMarginEur: either). The pair is computed only inside the Core gate. Pins, not an allowlist (m-3: nothing exempted).
Scope: every tracked *.cs under src/ and research/ (tests/ are excluded on purpose: independent literal oracles are REQUIRED there, T3).
Comments and string literals are stripped before matching. There is NO suppression marker and NO allowlist: a hit is a defect.
Usage: python3 -m research.wave1a_d1_authority_lint [--selftest]
"""
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
AUTHORITY = "src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs"
_OPERAND = r"(?:Math\.Max\()?\(?[\w.]*(?:[Pp]eak|\bpk\b|[Ee]quity|\beq\b)"
RULES = [
    ("D1-WCL-BASE", re.compile(r"(?<![\w])WorstCaseLoss\s*\(")),
    ("D1-WCL-MAX", re.compile(r"Math\.Max\([^;]*?[Ss]top[^;,]*,[^;]*?[Gg]ap")),
    ("D1-FLOOR-072", re.compile(r"(?<![\d.])0\.72m")),
    ("D1-FLOOR-070", re.compile(r"(?<![\d.])0\.70m\s*\*\s*" + _OPERAND + r"|" + _OPERAND + r"[\w.\])]*\s*\*\s*0\.70m")),
    ("D1-FLOOR-SUM", re.compile(r"\(\s*(?:NativeContinuousRiskAllocator\.)?FloorFraction\s*\+\s*(?:NativeContinuousRiskAllocator\.)?SafetyBufferFraction\s*\)\s*\*")),
    ("D1-WCL-KERNEL", re.compile(r"(?<![\w])WorstCaseLossEur\s*\(")),
]
FILL_BOOK_ARG = r"ExistingFactorWorstCaseEur:\s*CleanSlateFillBookRisk\.ExistingFactorWorstCaseEur\(\s*_config\.RiskConfig\s*,\s*openExposures\s*,\s*bar\.Factor\s*\)"
# path -> [(regex over the stripped file, required number of matches)]
FILL_BOOK_PINS = {
    "src/Mxm.Replay/CleanSlateReplayRunner.cs": [(FILL_BOOK_ARG, 1), (r"ExistingFactorWorstCaseEur\s*:", 1)],
    "src/Mxm.Cloud/CleanSlateCloudStatelessAdapter.cs": [(FILL_BOOK_ARG, 1), (r"ExistingFactorWorstCaseEur\s*:", 1)],
    "src/Mxm.Cloud/MxmCloud.CleanSlate.cs": [
        (r"HeldPendingWorstCaseEur:\s*fillBook\.HeldPendingWorstCaseEur\s*,", 1),
        (r"ExistingFactorWorstCaseEur:\s*fillBook\.ExistingFactorWorstCaseEur\(\s*intentClass\.Factor\s*\)", 1),
        (r"HeldPendingWorstCaseEur\s*:", 1),
        (r"ExistingFactorWorstCaseEur\s*:", 1),
        (r"new\s+CleanSlateFillRevalidationRequest\s*\(", 1),
        (r"CleanSlateFillBookRisk\.FromBook\s*\(", 1),
        (r"UnifiedOrderMarginEur\s*\(", 1),
        (r"fillBook\.ExistingSymbolNotionalEur\(\s*intent\.Symbol\s*\)", 1),
        (r"\w*WorstCaseLoss\w*\s*\(", 0),
    ],
}
GATE_COMMON = [
    (r"CleanSlateDynamicUniverseGate\.EvaluateCandidateGate\s*\(", 1),
    (r"CleanSlateGateAccountMargin\s*\.\s*(?:Compute|GateAccountState)\b", 0),
    (r"DynamicUniverseEligibilityEngine\s*\.\s*Evaluate\s*\(", 0),
    (r"new\s+DynamicUniverseAccountState\s*\(", 0),
    (r"\busedMarginEur\s*:", 0),
    (r"\bcommittedMarginEur\s*:", 1),
    (r"\bbrokerFreeMarginEur\s*:", 1),
    (r"\bbrokerMarginEur\s*:", 1),
]
GATE_MARGIN_PINS = {
    "src/Mxm.Replay/CleanSlateReplayRunner.cs": GATE_COMMON + [
        (r"brokerMarginEur:\s*brokerMarginForGate\s*,", 1),
        (r"brokerFreeMarginEur:\s*null\s*,", 1),
        (r"committedMarginEur:\s*committedMarginForGate\s*,", 1),
        (r"CleanSlateGateAccountMargin\.CanonicalMarginSumEur\s*\(\s*gateMargins\s*\)", 2),
        (r"\bfreeMarginEur\s*:", 0),
    ],
    "src/Mxm.Cloud/CleanSlateCloudStatelessAdapter.cs": GATE_COMMON + [
        (r"brokerMarginEur:\s*currentLedger\.MarginEur\s*,", 1),
        (r"brokerFreeMarginEur:\s*currentLedger\.FreeMarginEur\s*,", 1),
        (r"committedMarginEur:\s*CleanSlateGateAccountMargin\.CanonicalMarginSumEur\(\s*gateMargins\s*\)\s*,", 1),
    ],
}
_STRING = re.compile(r'@"(?:[^"]|"")*"|\$?"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])\'')


def strip_code(text):
    """Remove /* */ and // comments and string / char literals, keeping line numbers."""
    text = re.sub(r"/\*.*?\*/", lambda m: "\n" * m.group(0).count("\n"), text, flags=re.S)
    out = []
    for line in text.split("\n"):
        line = _STRING.sub('""', line)
        i = line.find("//")
        out.append(line if i < 0 else line[:i])
    return out


def lint_text(path, text):
    violations = []
    lines = strip_code(text)
    for n, line in enumerate(lines, 1):
        for rule, rx in RULES:
            if rx.search(line):
                violations.append("%s:%d: %s: %s" % (path, n, rule, line.strip()))
    joined = "\n".join(lines)
    for rx, want in FILL_BOOK_PINS.get(path, []):
        hits = list(re.finditer(rx, joined))
        if len(hits) != want:
            n = joined.count("\n", 0, hits[want].start() if len(hits) > want else 0) + 1
            violations.append("%s:%d: D1-FILL-BOOK: %d match(es) of /%s/ (required %d)" % (path, n, len(hits), rx, want))
    violations.extend(lint_gate_pins(path, joined))
    return violations


def lint_gate_pins(path, joined):
    violations = []
    for rx, want in GATE_MARGIN_PINS.get(path, []):
        hits = list(re.finditer(rx, joined))
        if len(hits) != want:
            n = joined.count("\n", 0, hits[want].start() if len(hits) > want else 0) + 1
            violations.append("%s:%d: D1-GATE-MARGIN: %d match(es) of /%s/ (required %d)" % (path, n, len(hits), rx, want))
    return violations


def tracked_files():
    out = subprocess.run(["git", "-C", str(ROOT), "ls-files", "--", "src/*.cs", "research/*.cs"],
                         capture_output=True, text=True, check=True).stdout.split()
    return [p for p in out if p != AUTHORITY]


def lint_tree():
    v = []
    for p in tracked_files():
        f = ROOT / p
        if f.is_file():
            v.extend(lint_text(p, f.read_text(encoding="utf-8", errors="replace")))
    return v


SELFTEST_BAD = [  # each line alone must be flagged (M2a / M3b / M3c / B1 / m1 / M7 reintroductions)
    "var wcl = NativeContinuousRiskAllocator.WorstCaseLoss(exp);",
    "existingFactorWcl += NativeContinuousRiskAllocator.WorstCaseLoss(openExposures[ex]);",
    "var reqRisk = (Math.Max(sStop, sb.MidC * sGap) + sSlip) * scv * sMinU + (sEntryComm + sExitComm) * sMinU;",
    "var w = (Math.Max(cand.StopDistancePrice, cand.ReferencePrice * cand.GapFractionQ99) + cand.AdverseSlippagePrice) * cv;",
    "var priceLoss = (Math.Max(stopDist, fill * effGap) + slip) * u * cv;",
    "public const decimal DefaultFloorFraction = 0.72m;",
    "floorEur = checked(account.PeakEquityEur * 0.72m);",
    "var ddHeadroomEur = Math.Max(0m, equityAtClose - 0.70m * Math.Max(peakEquity, equityAtClose));",
    "try{return Math.Max(0m,e-0.70m*pk);}",
    "var room = equityEur - (NativeContinuousRiskAllocator.FloorFraction + NativeContinuousRiskAllocator.SafetyBufferFraction) * peak;",
    "var floor = peak * 0.70m;",
    # re-audit #1300 A1/A2/A3: raw kernel with the BASE gap (invisible to the rules above)
    "existingFactorWcl += NativeContinuousRiskAllocator.WorstCaseLossEur(e.VolumeUnits, Math.Abs(e.ReferencePrice - e.StopPrice), e.AdverseSlippagePrice, e.ReferencePrice, e.EurPerUnitPerPrice, e.CanCrossClose ? e.GapFractionQ99 : 0m, e.CloseCostEur, 0m);",
    "var r = NativeContinuousRiskAllocator.WorstCaseLossEur(v, stop, slip, px, cv, gap, 0m, 0m);",
]
SELFTEST_GOOD = [  # canonical single-authority calls and unrelated 0.70 uses must pass
    "var wcl = NativeContinuousRiskAllocator.ValidatedEffectiveWorstCaseLossEur(cfg, exp);",
    "var w = NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(allocator.Config, Exposure(p, rRef, closeTime));",
    "var r = NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(cfg, f, s, v, stop, slip, px, cv, gap, cross, 0m, 0m);",
    "var p = NativeContinuousRiskAllocator.WorstCaseLossPerUnit(c);",
    "var u = revalCheck.UpdatedWorstCaseLossEur;",
    "public decimal MinWclCapMultiplier { get; init; } = 0.70m;",
    "barRange<=0m || bar.TickVolume<0.70m*averageVolume ||",
    "var floorEur = NativeContinuousRiskAllocator.AdmissionFloorEur(account.PeakEquityEur);",
    "// F_t = 0.72 x Peak and Math.Max(stop, gap) retired; WorstCaseLoss( in a comment",
    'var s = "0.72m WorstCaseLoss( Math.Max(stop, gap)";',
    "R(CausalUnitEconomicsGovernance.DefaultFloorFraction == NativeContinuousRiskAllocator.FloorFraction + NativeContinuousRiskAllocator.SafetyBufferFraction, x);",
]


MCCS = "src/Mxm.Cloud/MxmCloud.CleanSlate.cs"
SELFTEST_FILL_GOOD = (
    "var fillBook = CleanSlateFillBookRisk.FromBook(cfg, book);\n"
    "var m = CleanSlateSignalCandidateBuilder.UnifiedOrderMarginEur(v, px, cv, tiers, lev, fillBook.ExistingSymbolNotionalEur(intent.Symbol), est, true);\n"
    "var q = new CleanSlateFillRevalidationRequest(\n"
    "    HeldPendingWorstCaseEur: fillBook.HeldPendingWorstCaseEur,\n"
    "    ExistingFactorWorstCaseEur: fillBook.ExistingFactorWorstCaseEur(intentClass.Factor),\n"
    "    RiskConfig: cfg);\n"
    "fillBook.CommitFill(q.Factor, s, revalCheck.UpdatedWorstCaseLossEur, n);\n")
SELFTEST_FILL_BAD = [  # cBot fill reintroductions of a book WCL the lint cannot see line by line (A3 family)
    SELFTEST_FILL_GOOD.replace("fillBook.ExistingFactorWorstCaseEur(intentClass.Factor)", "existingFactorWcl"),
    SELFTEST_FILL_GOOD.replace("fillBook.HeldPendingWorstCaseEur,", "runningHeldPendingWcl,"),
    SELFTEST_FILL_GOOD + "var w = NativeContinuousRiskAllocator.ValidatedEffectiveWorstCaseLossEur(cfg, e);\n",
    SELFTEST_FILL_GOOD.replace("var fillBook = CleanSlateFillBookRisk.FromBook(cfg, book);\n", ""),
    SELFTEST_FILL_GOOD.replace("fillBook.ExistingSymbolNotionalEur(intent.Symbol)", "0m"),
]


RR = "src/Mxm.Replay/CleanSlateReplayRunner.cs"
SELFTEST_GATE_GOOD = (
    "var gateOutcome = CleanSlateDynamicUniverseGate.EvaluateCandidateGate(\n"
    "    currentEquityEur: currentEquity,\n"
    "    brokerMarginEur: brokerMarginForGate,\n"
    "    brokerFreeMarginEur: null,\n"
    "    committedMarginEur: committedMarginForGate,\n"
    "    asOfUtcMs: timestampUtcMs);\n"
    "var b = CleanSlateGateAccountMargin.CanonicalMarginSumEur(gateMargins);\n"
    "var c = CleanSlateGateAccountMargin.CanonicalMarginSumEur(gateMargins);\n")
SELFTEST_GATE_BAD = [  # FM1 family: a Replay-made Free/Used pair or broker input
    SELFTEST_GATE_GOOD.replace("brokerFreeMarginEur: null,", "brokerFreeMarginEur: Math.Max(0m, currentEquity - committedMarginForGate),"),
    SELFTEST_GATE_GOOD.replace("brokerMarginEur: brokerMarginForGate,", "brokerMarginEur: committedMarginForGate,"),
    SELFTEST_GATE_GOOD.replace("committedMarginEur: committedMarginForGate,", "committedMarginEur: usedMargin + pendingMarginForGate,"),
    "var (u, f) = CleanSlateGateAccountMargin.Compute(e, m, e - m, c);\n" + SELFTEST_GATE_GOOD,
    SELFTEST_GATE_GOOD + "var s = DynamicUniverseEligibilityEngine.Evaluate(new DynamicUniverseAccountState(e, p, c, e - c, t), specs);\n",
    SELFTEST_GATE_GOOD.replace("    brokerMarginEur: brokerMarginForGate,\n    brokerFreeMarginEur: null,\n    committedMarginEur: committedMarginForGate,\n",
                               "    usedMarginEur: committedMarginForGate,\n    freeMarginEur: freeMarginForGate,\n"),
]


def selftest():
    errors = [b for b in SELFTEST_BAD if not lint_text("bad.cs", b)]
    errors += ["gate-margin false positive"] if lint_gate_pins(RR, SELFTEST_GATE_GOOD) else []
    errors += ["gate-margin not flagged #%d" % i for i, b in enumerate(SELFTEST_GATE_BAD) if not lint_gate_pins(RR, b)]
    errors += ["false positive: " + g for g in SELFTEST_GOOD if lint_text("good.cs", g)]
    errors += ["fill-book false positive"] if lint_text(MCCS, SELFTEST_FILL_GOOD) else []
    errors += ["fill-book not flagged #%d" % i for i, b in enumerate(SELFTEST_FILL_BAD) if not lint_text(MCCS, b)]
    return errors


if __name__ == "__main__":
    if "--selftest" in sys.argv:
        e = selftest()
        print("\n".join(e) if e else "WAVE1A_D1_LINT_SELFTEST_OK (%d bad flagged, %d good passed, %d fill-book bad flagged, %d gate-margin bad flagged)" % (len(SELFTEST_BAD), len(SELFTEST_GOOD), len(SELFTEST_FILL_BAD), len(SELFTEST_GATE_BAD)))
        sys.exit(1 if e else 0)
    v = lint_tree()
    print("\n".join(v) if v else "WAVE1A_D1_LINT_OK (%d files)" % len(tracked_files()))
    sys.exit(1 if v else 0)
