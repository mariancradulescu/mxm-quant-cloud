"""END-TO-END synthetic run of the R1 job through the SAME code path as the workflow (binding team rule: no real-data
dispatch unless acceptance passes end-to-end on synthetic data through the same entrypoint, the same acceptance + output
checks and the same public projection).

Path exercised, unchanged: `python -m research.r1_signal_aggregates evaluate` (CLI.main -> evaluate: plan check,
prereg/config pins on the REAL committed QUANT files, pin negative-control file, Loader over custody-format CSV lines,
OOS rows dropped at load, PL.evaluate_bars = engine + S5 guard + determinism + validation + leak guard + acceptance,
write public/r1_signal_aggregates.json + public/r1_receipt.json) and then the workflow's OWN R1 shell block, extracted
verbatim from .github/workflows/mxm-custody-evaluation-and-research.yml at test time (revision.txt, SHA256SUMS,
`check-tree` = independent leak guard + acceptance recomputation; tree deleted on any failure).

Substituted (declared, they are the custody I/O that needs secrets / .NET, not acceptance or output logic):
  * input download/decrypt and pinned input digests (PN.verify_restored_inputs, the two manifests) -> synthetic files;
  * S1 tick->H1 aggregation + the .NET parity tool -> synthetic S1 H1 lines (parity status IDENTICAL);
  * the no-network assertion (the real job runs evaluate without network; a CI test runner has network);
  * bootstrap B = 40 and 300 placebo permutations instead of the production values (runtime only; same code)."""
from __future__ import annotations

import json
import os
import re
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

from research import r1_signal_aggregates as CLI
from research.fixtures import r1_signal_synthetic as SY
from research.r1_signal import catalog_signals as CS
from research.r1_signal import constants as K
from research.r1_signal import engine as E
from research.r1_signal import leak_guard as LG
from research.r1_signal import pins as PN

REPO = Path(__file__).resolve().parent.parent
WORKFLOW = REPO / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml"
E2E_PARAMS = {"B": 40, "perms": 300}
CLASS_PX = {"CryptoCfd": 100.0, "EnergyCfd": 70.0, "EquityCfd": 150.0, "FxMajor": 1.1, "FxMinorOrCross": 1.3,
            "IndexCfd": 10000.0, "MetalCfd": 30.0}
HDR = "open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c,bid_ticks,ask_ticks"
SENTINEL = "SENTINEL_NOT_A_NUMBER"
_ORIG_PARAMS = E.Params


def _fmt(r):
    return ",".join(repr(round(x, 10)) if isinstance(x, float) else str(x) for x in r) + ",10,10"


def _oos(sym=None):
    return [("" if sym is None else sym + ",") + "%d," % (K.DEV_UNTIL_MS + k * K.HOUR_MS) + ",".join([SENTINEL] * 8) + ",0,0"
            for k in range(3)]


def workflow_r1_block() -> str:
    """The R1 post-evaluate shell block of the workflow, verbatim (from its comment line to the closing 'fi')."""
    lines = WORKFLOW.read_text(encoding="utf-8").split("\n")
    start = next(i for i, ln in enumerate(lines) if ln.strip().startswith("# R1: VALID tree only on status 0"))
    ind = len(lines[start + 2]) - len(lines[start + 2].lstrip())
    end = next(i for i in range(start + 3, len(lines)) if lines[i] == " " * ind + "fi")
    return "\n".join(ln[ind:] for ln in lines[start:end + 1])


def build_work(tmp: Path):
    """Synthetic custody work dir for all 38 symbols: S1 lines (symbol column), S2-S4 per-run bars, S5 lookback bars."""
    px = {s: SY.BASE_PX.get(s, CLASS_PX[K.ASSET_CLASS[s]]) for s in K.SYMBOLS}
    with mock.patch.dict(SY.BASE_PX, px):
        raw = SY.bars(seed=11, syms=K.SYMBOLS)
    plain = tmp / "work" / "plain"
    s1 = ["symbol,open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c,bid_ticks,ask_ticks"]
    supp = sorted(s for s in K.SYMBOLS if s not in K.S1_SYMBOLS)
    rid0, s5id = K.SUPPLEMENTAL_RUN_IDS[0], K.S5_RUN_IDS[0]
    for s in K.SYMBOLS:
        dev = [r for r in raw[s] if r[0] >= K.DEV_FROM_MS]
        if s in K.S1_SYMBOLS:
            s1 += [s + "," + _fmt(r) for r in dev] + _oos(s)
        else:
            p = plain / "supp" / rid0 / "bars" / (s + "-H1.csv")
            p.parent.mkdir(parents=True, exist_ok=True)
            p.write_text("\n".join([HDR] + [_fmt(r) for r in dev] + _oos()) + "\n", encoding="utf-8")
        p = plain / "s5" / s5id / "bars" / (s + "-H1.csv")
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_text("\n".join([HDR] + [_fmt(r) for r in raw[s] if r[0] + K.HOUR_MS <= K.DEV_FROM_MS]) + "\n", encoding="utf-8")
    h1 = tmp / "work" / "s1-h1.csv"
    h1.write_text("\n".join(s1) + "\n", encoding="utf-8")
    sm = {"runs": [{"runId": r, "relDir": "supp/" + r, "symbols": supp if r == rid0 else []} for r in K.SUPPLEMENTAL_RUN_IDS],
          "assembledRoster": list(K.SYMBOLS)}
    wpm = {"runs": [{"runId": r, "relDir": "s5/" + r, "symbols": list(K.SYMBOLS) if r == s5id else []} for r in K.S5_RUN_IDS]}
    (tmp / "work" / "r1-pins.json").write_text(json.dumps({"pins": {}, "negativeControl": "PASSED"}), encoding="utf-8")
    return tmp / "work", h1, sm, wpm


def run_e2e(wave: str, tmp: Path, breakers=()) -> dict:
    """-> {"evaluateExit", "workflowStatus", "tree": set of files, "doc": aggregates or None, "stderr"}."""
    work, h1, sm, wpm = build_work(tmp)
    codes, out = tmp / "codes", tmp / "evidence" / "r1-signal-aggregates"
    plan = dict(PN.expected_plan(), r1Wave=wave)
    dig = {k: {"filesDigest": "a" * 64, "files": 1} for k in ("S1", "S2S4", "S5")}
    from research import mxm_wave2_custody_eval as W2
    s2_calls, s2_orig = [], CS.stage2_for_survivors

    def s2_spy(ctx, survivors, stage1_recs):           # pass-through spy: records that stage 2 was invoked, changes nothing
        s2_calls.append(sorted(survivors))
        return s2_orig(ctx, survivors, stage1_recs)
    with mock.patch.dict(os.environ, {"MXM_RESEARCH_PLAN": json.dumps(plan)}), \
            mock.patch.object(CLI, "assert_no_network", lambda: None), \
            mock.patch.object(CLI, "_s1_h1_with_parity", lambda *a, **k: (h1, "IDENTICAL", 0)), \
            mock.patch.object(PN, "verify_restored_inputs", lambda w: dig), \
            mock.patch.object(W2, "_load_and_verify_supplemental_manifest", lambda plain: sm), \
            mock.patch.object(W2, "load_warmup_prefix_manifest", lambda plain, roster: wpm), \
            mock.patch.object(E, "Params", lambda *a, **k: _ORIG_PARAMS(**E2E_PARAMS)), \
            mock.patch.object(CS, "stage2_for_survivors", s2_spy):
        for x in breakers:
            x.start()
        try:
            rc = CLI.main(["--codes-dir", str(codes), "evaluate", "--work", str(work), "--out", str(out)])
        finally:
            for x in breakers:
                x.stop()
    shim = tmp / "bin"
    shim.mkdir(exist_ok=True)
    (shim / "python").unlink(missing_ok=True)
    (shim / "python").symlink_to(sys.executable)
    (tmp / "rt").mkdir(exist_ok=True)
    if codes.is_dir():
        for p in codes.glob("*"):
            (tmp / "rt" / "r1-codes").mkdir(exist_ok=True)
            (tmp / "rt" / "r1-codes" / p.name).write_bytes(p.read_bytes())
    env = dict(os.environ, MXM_RESEARCH_PLAN=json.dumps(plan), RUNNER_TEMP=str(tmp / "rt"), PYTHONPATH=str(REPO),
               GIT_DIR=subprocess.run(["git", "-C", str(REPO), "rev-parse", "--absolute-git-dir"], capture_output=True,
                                      text=True).stdout.strip(), PATH=str(shim) + os.pathsep + os.environ.get("PATH", ""))
    script = "set -u\nstatus=%d\n%s\necho \"STATUS=$status\"\n" % (rc, workflow_r1_block())
    p = subprocess.run(["bash", "-c", script], cwd=str(tmp), env=env, capture_output=True, text=True)
    m = re.search(r"STATUS=(\d+)", p.stdout)
    tree = {str(f.relative_to(out)) for f in out.rglob("*") if f.is_file()} if out.is_dir() else set()
    doc = json.loads((out / CLI.AGG_REL).read_text(encoding="utf-8")) if (out / CLI.AGG_REL).is_file() else None
    return {"evaluateExit": rc, "workflowStatus": int(m.group(1)) if m else None, "tree": tree, "doc": doc,
            "stderr": p.stderr[-2000:], "stage2Calls": s2_calls}


class ListBoundTests(unittest.TestCase):
    """Found by the FINAL E2E run (exit 16 ARRAY_TOO_LONG at 38 symbols): only the count-governed record lists are exempt."""

    def test_count_governed_lists_exempt_only(self):
        big = [{"n": 1}] * (LG.MAX_LIST + 1)
        for path in ("$.cellRecords", "$.foldRecords"):
            try:
                LG._walk(big, path, path[2:], False)
            except SystemExit as e:      # an R1Error here is an assertion failure, not a test error
                self.fail("count-governed list %s rejected by the generic cap: %s" % (path, e))
        for path in ("$.catalog.records", "$.bh.records", "$.cellRecords[0].x"):
            with self.assertRaises(SystemExit) as cm:
                LG._walk(big, path, "x", False)
            self.assertTrue(str(cm.exception.code).startswith("MXM_R1_LEAK_ARRAY_TOO_LONG"))


class EndToEndSyntheticTests(unittest.TestCase):
    """W0 and FINAL: every acceptance check true, VALID tree produced and accepted by check-tree (workflow block)."""

    def check(self, wave):
        with tempfile.TemporaryDirectory() as td:
            r = run_e2e(wave, Path(td))
        self.last = r
        self.assertEqual((r["evaluateExit"], r["workflowStatus"]), (0, 0), r["stderr"])
        self.assertEqual(r["tree"], set(LG.TREE_FILES))
        doc = r["doc"]
        checks = doc["acceptance"]["checks"]
        print("E2E_ACCEPTANCE %s %s" % (wave, json.dumps(checks, sort_keys=True)), flush=True)
        self.assertEqual(set(checks), set(LG.ACCEPTANCE_CHECKS))
        self.assertEqual({k: v for k, v in checks.items() if v is not True}, {})
        self.assertTrue(doc["acceptance"]["pass"])
        self.assertEqual(len(doc["configRecords"]), 104)
        self.assertEqual(doc["counters"]["oos_rows_seen"], 0)
        self.assertGreater(doc["counters"]["oos_rows_dropped_at_load"], 0)
        cov = doc["targetCoverage"]                            # QUANT res (2): .US coverage < 50% flagged with counts
        us = [s for s in cov if s.endswith(".US")]
        self.assertTrue(us)
        for s in us:
            self.assertTrue(cov[s]["sessionLimitedH"], s)
            for h in cov[s]["sessionLimitedH"]:
                self.assertLess(cov[s][h]["targetsOk"], 0.5 * cov[s][h]["gridTimes"], s)
        return doc

    def test_e2e_w0(self):
        doc = self.check("W0")
        self.assertEqual((doc["bh"]["runKind"], doc["bh"]["wavesEvaluated"]), ("INTERIM", ["W0"]))

    def test_e2e_final(self):
        doc = self.check("FINAL")
        self.assertEqual((doc["bh"]["runKind"], doc["bh"]["final"], doc["bh"]["m"]), ("FINAL", True, 104))
        self.assertEqual(doc["bh"]["wavesEvaluated"], list(K.WAVES))
        cat = doc["catalog"]                                   # QUANT re-review: A4 final in the FINAL run
        self.assertTrue(cat["final"])
        self.assertEqual(cat["wavesEvaluated"], list(K.CATALOG_IMPLEMENTED_WAVES))
        p1 = [r["stage1"]["pOneSided"] for r in cat["records"] if r["status"] == K.OK]
        self.assertTrue(p1 and any(p != 1.0 for p in p1))      # stage-1 p-values are the computed ones, not all 1.0
        self.assertTrue(all(r["outcome"] is not None for r in cat["records"]))
        self.assertEqual(cat["wavesEvaluated"], ["A4-1", "A4-2", "A4-3", "A4-4"])         # M-1: H17 / H22 implemented
        self.assertFalse([r for r in cat["records"] if r["status"] == K.NOT_IMPLEMENTED])
        self.assertEqual(cat["familyP"]["H17"], 1.0)
        for r in cat["records"]:
            h = K.CATALOG_FAMILY_OF[r["configId"]]
            if h == "H17":
                self.assertEqual((r["outcome"], r["stage2"]), ("DESCRIPTIVE_ONLY", None))
                self.assertEqual(sorted(r["descriptive"]), ["CONF", "DISC"])
            if h == "H22":
                self.assertEqual((r["status"], r["stage1Window"]), (K.OK, "DISJ"))
                self.assertEqual(len(r["nested"]["lambdaMultByFold"]), 3)
        print("E2E_M1 FINAL %s" % json.dumps({r["configId"]: [r["status"], r["stage1"].get("pOneSided")]
                                              for r in cat["records"] if K.CATALOG_FAMILY_OF[r["configId"]] in ("H17", "H22")},
                                             sort_keys=True), flush=True)
        self.assertEqual(len(self.last["stage2Calls"]), 1)     # stage 2 (CONF) invoked once, on the uncontaminated survivors
        conf = sorted(r["configId"] for r in cat["records"] if r["stage2"] is not None)
        self.assertEqual(self.last["stage2Calls"][0], conf)
        self.assertTrue(all(K.CATALOG_FAMILY_OF[c] in K.CATALOG_UNCONTAMINATED for c in conf))
        print("E2E_CATALOG FINAL %s" % json.dumps({"familyP": cat["familyP"], "admitted": cat["admitted"],
                                                   "stage2": conf, "outcomes": sorted({r["outcome"] for r in cat["records"]})},
                                                  sort_keys=True), flush=True)

    def test_e2e_rejects_broken_acceptance(self):
        """Negative control of the same path (every declared wave is implemented since M-1): acceptance broken by one
        failing criterion -> exit 5, no VALID tree, diagnostic."""
        from research.r1_signal import acceptance as AC
        with tempfile.TemporaryDirectory() as td:
            r = run_e2e("A4-3", Path(td), breakers=(mock.patch.object(AC, "target_coverage_declared", lambda doc: False),))
        self.assertEqual(r["evaluateExit"], 5)
        self.assertNotEqual(r["workflowStatus"], 0)
        self.assertEqual(r["tree"], set())


if __name__ == "__main__":
    unittest.main()
