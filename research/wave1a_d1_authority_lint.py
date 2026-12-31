#!/usr/bin/env python3
"""Wave 1A D1 lint: single Core economic authority for WCL and the drawdown floor (audit PR #1300 M1).

Fails (exit 1) when production C# outside the single authority (src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs)
re-derives the worst-case loss or the drawdown floor:
  D1-WCL-BASE    a call of the BASE NativeContinuousRiskAllocator.WorstCaseLoss(...) (no asset-class / flash-gap floor; fill
                 revalidation, feasibility and APM budgets must use ValidatedEffectiveWorstCaseLossEur / EffectiveWorstCaseLossEur);
  D1-WCL-MAX     a max(stop, gap) WCL form: Math.Max(<...stop...>, <...gap...>) (the additive kernel is the only WCL);
  D1-FLOOR-072   the literal 0.72m (F_t / Peak must derive from NativeContinuousRiskAllocator.AdmissionFloorFraction / AdmissionFloorEur);
  D1-FLOOR-070   0.70m multiplied by a peak / equity operand (the OWNER hard limit is NativeContinuousRiskAllocator.HardDrawdownFloorEur);
  D1-FLOOR-SUM   an inline (FloorFraction + SafetyBufferFraction) * x floor (use AdmissionFloorEur).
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
]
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
    for n, line in enumerate(strip_code(text), 1):
        for rule, rx in RULES:
            if rx.search(line):
                violations.append("%s:%d: %s: %s" % (path, n, rule, line.strip()))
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
]
SELFTEST_GOOD = [  # canonical single-authority calls and unrelated 0.70 uses must pass
    "var wcl = NativeContinuousRiskAllocator.ValidatedEffectiveWorstCaseLossEur(cfg, exp);",
    "var w = NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(allocator.Config, Exposure(p, rRef, closeTime));",
    "var r = NativeContinuousRiskAllocator.WorstCaseLossEur(v, stop, slip, px, cv, gap, 0m, 0m);",
    "var p = NativeContinuousRiskAllocator.WorstCaseLossPerUnit(c);",
    "public decimal MinWclCapMultiplier { get; init; } = 0.70m;",
    "barRange<=0m || bar.TickVolume<0.70m*averageVolume ||",
    "var floorEur = NativeContinuousRiskAllocator.AdmissionFloorEur(account.PeakEquityEur);",
    "// F_t = 0.72 x Peak and Math.Max(stop, gap) retired; WorstCaseLoss( in a comment",
    'var s = "0.72m WorstCaseLoss( Math.Max(stop, gap)";',
    "R(CausalUnitEconomicsGovernance.DefaultFloorFraction == NativeContinuousRiskAllocator.FloorFraction + NativeContinuousRiskAllocator.SafetyBufferFraction, x);",
]


def selftest():
    errors = [b for b in SELFTEST_BAD if not lint_text("bad.cs", b)]
    errors += ["false positive: " + g for g in SELFTEST_GOOD if lint_text("good.cs", g)]
    return errors


if __name__ == "__main__":
    if "--selftest" in sys.argv:
        e = selftest()
        print("\n".join(e) if e else "WAVE1A_D1_LINT_SELFTEST_OK (%d bad flagged, %d good passed)" % (len(SELFTEST_BAD), len(SELFTEST_GOOD)))
        sys.exit(1 if e else 0)
    v = lint_tree()
    print("\n".join(v) if v else "WAVE1A_D1_LINT_OK (%d files)" % len(tracked_files()))
    sys.exit(1 if v else 0)
