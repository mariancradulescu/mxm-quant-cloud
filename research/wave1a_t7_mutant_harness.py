#!/usr/bin/env python3
"""Wave 1A T7 mutant harness (PR #1300, internal audit e1652630, section 2.5 / remediation 3).

Re-applies the six audit survivors (M3b, M3c, M6a, M6b, M6c, M7) and the E488 basis mutant at their CURRENT sites (the code moved: the parallel formulas
were replaced by calls of the single Core authority, so each mutant re-introduces the retired base-main form at the consumer),
plus an unmutated control M0, each in an ISOLATED copy of the tracked tree (never in the worktree), then runs the detectors:
  d1        research/wave1a_d1_authority_lint.lint_text on the mutated file (CI step "Wave 1A Lint D1")
  checks    build + run tests/Mxm.Checks (Release, warnings as errors); reports the first failing check name
  selftest  build + run research/wave2eval --selftest; reports FAIL lines
  e2e       Wave2Eval synthetic end-to-end (research/test_wave1a_single_authority_e2e: same fixture, EXPECTED_HEAD pinned counts)
A mutant is KILLED when at least one detector fails; the control must pass every detector.
SYNTHETIC only, economically UNDEMONSTRATED; no market data, no network, no dispatch. Slow (several Release builds): it is a local
reproducible proof, NOT a CI step (the detectors themselves - lint D1, Mxm.Checks, --selftest, e2e - all run in CI verify).
    python3 -m research.wave1a_t7_mutant_harness [--only M6a,M7] [--jobs 3]
Exit 0 iff the control passes and every mutant is killed.
"""
import argparse
import concurrent.futures as cf
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from research import wave1a_d1_authority_lint as D1  # noqa: E402

RR = "src/Mxm.Replay/CleanSlateReplayRunner.cs"
CA = "src/Mxm.Cloud/CleanSlateCloudStatelessAdapter.cs"
W2 = "research/wave2eval/Program.cs"
# (id, audit definition, file, exact current text (must occur exactly once), retired form, detectors)
MUTANTS = [
    ("M0", "control (no mutation)", None, None, None, ("d1", "checks", "selftest", "e2e")),
    ("M3b", "Wave2Eval rotation candidate reqRisk -> retired max(stop, gap) WCL (base main P:2866)", W2,
     "var reqRisk = NativeContinuousRiskAllocator.EffectiveWorstCaseLossEur(allocator.Config, st.Factor, sig.Symbol, sMinU, sStop, sSlip, sb.MidC, scv, sGap, true, sExitComm * sMinU, sEntryComm * sMinU);",
     "var reqRisk = (Math.Max(sStop, sb.MidC * sGap) + sSlip) * scv * sMinU + (sEntryComm + sExitComm) * sMinU;",
     ("d1", "selftest", "e2e")),
    ("M3c", "Replay session ranker CandidateMinLotWclEur (private wrapper used by the session) -> retired max(stop, gap) WCL (base main CSRR:1371/1398)", RR,
     "private decimal CandidateMinLotWclEur(CleanSlateCandidate cand) => CandidateMinLotWclEur(_config.RiskConfig, cand);",
     "private decimal CandidateMinLotWclEur(CleanSlateCandidate cand) => (Math.Max(cand.StopDistancePrice, cand.ReferencePrice * cand.GapFractionQ99) + cand.AdverseSlippagePrice) * cand.MinVolumeUnits * cand.EurPerUnitPerPrice;",
     ("d1", "checks")),
    ("M6a", "Replay APM freeMargin -> broker E - usedMargin (base main CSRR:1177)", RR,
     "var freeMargin = apmBudget.FreeMarginEur;",
     "var freeMargin = Math.Max(0m, currentEquity - apmBudget.UsedMarginEur);",
     ("d1", "checks")),
    ("M6b", "Cloud adapter APM freeMargin -> broker ledger free margin (base main CSCSA:1383)", CA,
     "var freeMargin = apmBudget.FreeMarginEur;",
     "var freeMargin = Math.Max(0m, ledger.FreeMarginEur);",
     ("d1", "checks")),
    ("M6c", "Wave2Eval APM freeMarginForApm -> E - usedMargin (base main P:2881)", W2,
     "var freeMarginForApm = apmBudget.FreeMarginEur;",
     "var freeMarginForApm = Math.Max(0m, equityAtClose - apmBudget.UsedMarginEur);",
     ("d1", "selftest", "e2e")),
    ("M7", "Cloud adapter APM risk headroom 0.72 -> 0.70 x peak (base main CSCSA:1385)", CA,
     "var freeRisk = apmBudget.FreeRiskBudgetEur;",
     "var freeRisk = Math.Max(0m, Math.Max(0m, equity - 0.70m * Math.Max(apmBudget.PeakEquityEur ?? equity, equity)) - apmBudget.UsedRiskEur);",
     ("d1", "checks")),
    ("E488", "Replay DynamicUniverse gate existing same-symbol notional -> retired ENTRY price / entry FX basis (base main CSRR:1527) while post-sizing stays on the book basis", RR,
     "var existingSymNotionalEur = CleanSlateSignalCandidateBuilder.ExistingSymbolNotionalEur(openExposures, sym);\n            _existingSymbolNotionalTrace.Add((timestampUtcMs, sym, ExistingNotionalPhaseGate",
     "decimal existingSymNotionalEur = 0m;\n            foreach (var eq in _openPositions) if (string.Equals(eq.Symbol, sym, StringComparison.Ordinal)) existingSymNotionalEur += eq.VolumeUnits * eq.EntryPrice * eq.EurPerUnitPerPrice;\n            if (pendingOrders is not null) foreach (var pq in pendingOrders) if (string.Equals(pq.Symbol, sym, StringComparison.Ordinal)) existingSymNotionalEur += pq.VolumeUnits * pq.TargetPrice * pq.EurPerUnitPerPrice;\n            _existingSymbolNotionalTrace.Add((timestampUtcMs, sym, ExistingNotionalPhaseGate",
     ("d1", "checks")),
]


def dotnet():
    return shutil.which("dotnet") or "/workspace/tools/dotnet/dotnet"


ENV = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
BUILD_FLAGS = ["-c", "Release", "-p:TreatWarningsAsErrors=true", "-nodeReuse:false", "-p:UseSharedCompilation=false", "-nologo"]


def copy_tree(dst):
    files = subprocess.run(["git", "-C", str(ROOT), "ls-files", "-z", "-co", "--exclude-standard"], capture_output=True, check=True).stdout
    tar = subprocess.run(["tar", "-c", "-f", "-", "-C", str(ROOT), "--null", "-T", "-"], input=files, capture_output=True, check=True).stdout
    dst.mkdir(parents=True)
    subprocess.run(["tar", "-x", "-C", str(dst)], input=tar, check=True)


def apply(tree, path, old, new):
    f = tree / path
    text = f.read_text(encoding="utf-8")
    n = text.count(old)
    if n != 1:
        raise RuntimeError("mutation site occurs %d times (expected exactly 1) in %s" % (n, path))
    f.write_text(text.replace(old, new), encoding="utf-8")
    return f.read_text(encoding="utf-8")


def det_d1(tree, path, text):
    if path is None:
        v = []
        for p in subprocess.run(["git", "-C", str(ROOT), "ls-files", "--", "src/*.cs", "research/*.cs"], capture_output=True, text=True, check=True).stdout.split():
            if p != D1.AUTHORITY and (tree / p).is_file():
                v.extend(D1.lint_text(p, (tree / p).read_text(encoding="utf-8", errors="replace")))
    else:
        v = D1.lint_text(path, text)
    return (len(v) > 0, "; ".join(x.split(": ")[1] + "@" + x.split(":")[0] + ":" + x.split(":")[1] for x in v[:3]))


def det_checks(tree):
    b = subprocess.run([dotnet(), "build", str(tree / "tests/Mxm.Checks"), *BUILD_FLAGS], capture_output=True, text=True, env=ENV)
    if b.returncode != 0:
        return (True, "BUILD FAILED " + b.stdout[-400:])
    r = subprocess.run([dotnet(), "run", "--project", str(tree / "tests/Mxm.Checks"), "-c", "Release", "--no-build"], capture_output=True, text=True, env=ENV, cwd=str(tree))
    out = r.stdout + r.stderr
    m = re.search(r"System\.Exception: (.*)", out)
    fails = [l[5:] for l in out.splitlines() if l.startswith("FAIL ")]
    passm = re.search(r"^PASS (\d+) ", out, re.M)
    if r.returncode == 0:
        return (False, "exit 0, " + (passm.group(0).strip() if passm else "no PASS line"))
    name = m.group(1).strip() if m else (fails[0] if fails else out[-300:])
    return (True, "exit %d, first failing check: %s" % (r.returncode, name[:240]))


def det_selftest(tree, out):
    b = subprocess.run([dotnet(), "build", str(tree / "research/wave2eval"), *BUILD_FLAGS, "-o", str(out)], capture_output=True, text=True, env=ENV)
    if b.returncode != 0:
        return (True, "BUILD FAILED " + b.stdout[-400:]), None
    r = subprocess.run([dotnet(), str(out / "Wave2Eval.dll"), "--selftest"], capture_output=True, text=True, env=ENV)
    o = r.stdout + r.stderr
    fails = [l for l in o.splitlines() if l.startswith("FAIL")]
    if r.returncode == 0 and not fails and "SELFTEST_ALL_PASS" in o:
        return (False, "exit 0, %d PASS" % sum(1 for l in o.splitlines() if l.startswith("PASS"))), out / "Wave2Eval.dll"
    return (True, "exit %d, %s" % (r.returncode, "; ".join(fails[:3])[:300])), out / "Wave2Eval.dll"


def det_e2e(dll, fixture_dir, label):
    from research import test_wave1a_single_authority_e2e as E
    got = E.measure(dll, fixture_dir, label)
    diffs = ["%s.%s %s->%s" % (m, k, v, got[m][k]) for m, exp in E.EXPECTED_HEAD.items() for k, v in exp.items() if got[m][k] != v]
    return (len(diffs) > 0, ("pinned head counts differ: " + ", ".join(diffs)) if diffs else "pinned head counts identical")


def run_one(mut, work, fixture_dir):
    mid, desc, path, old, new, dets = mut
    tree = work / ("tree-" + mid)
    copy_tree(tree)
    text = apply(tree, path, old, new) if path else None
    res = {}
    if "d1" in dets:
        res["d1"] = det_d1(tree, path, text)
    if "checks" in dets:
        res["checks"] = det_checks(tree)
    dll = None
    if "selftest" in dets or "e2e" in dets:
        st, dll = det_selftest(tree, work / ("bin-" + mid))
        if "selftest" in dets:
            res["selftest"] = st
    if "e2e" in dets:
        res["e2e"] = det_e2e(dll, fixture_dir, mid) if dll and dll.exists() else (True, "no Wave2Eval build")
    shutil.rmtree(tree, ignore_errors=True)
    killed = any(v[0] for v in res.values())
    return {"id": mid, "definition": desc, "file": path, "killed": killed, "detectors": {k: {"fails": v[0], "detail": v[1]} for k, v in res.items()}}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--only", default="")
    ap.add_argument("--jobs", type=int, default=2)
    ap.add_argument("--json", default="")
    a = ap.parse_args()
    only = set(x for x in a.only.split(",") if x)
    muts = [m for m in MUTANTS if not only or m[0] in only]
    work = Path(tempfile.mkdtemp(prefix="w1a-t7-"))
    try:
        from research import test_wave1a_single_authority_e2e as E
        fx = work / "fixture"
        fx.mkdir()
        E.fixture(fx)
        with cf.ThreadPoolExecutor(max_workers=a.jobs) as ex:
            results = list(ex.map(lambda m: run_one(m, work, fx), muts))
    finally:
        shutil.rmtree(work, ignore_errors=True)
    ok = True
    for r in results:
        if r["id"] == "M0":
            verdict = "CONTROL_PASS" if not r["killed"] else "CONTROL_FAIL"
            ok &= not r["killed"]
        else:
            verdict = "KILLED" if r["killed"] else "SURVIVED"
            ok &= r["killed"]
        print("WAVE1A_T7 %s %s" % (r["id"], verdict))
        for k, v in r["detectors"].items():
            print("    %-8s %s  %s" % (k, "FAIL" if v["fails"] else "pass", v["detail"]))
    if a.json:
        Path(a.json).write_text(json.dumps(results, indent=1, sort_keys=True))
    print("WAVE1A_T7_ALL_KILLED" if ok else "WAVE1A_T7_INCOMPLETE")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.exit(main())
