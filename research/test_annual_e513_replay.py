"""Tests + lint for the annual_e513_replay custody profile (DIRECTOR option A).

Run from repo root:
    python3 -m unittest research.test_annual_e513_replay -v
"""
from __future__ import annotations

import hashlib
import io
import contextlib
import re
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

ROOT = Path(__file__).resolve().parent.parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import annual_e513_replay as e513  # noqa: E402
from research.test_mxm_unified_workflows import (  # noqa: E402
    OWNER_GATE_SUBSTRINGS, _run_embedded_plan, parse_workflow_yaml)

WF_NAME = "mxm-custody-evaluation-and-research.yml"
WF_PATH = ROOT / ".github" / "workflows" / WF_NAME
PLAINTEXT_MARKERS = ("RUNNER_TEMP", "unified-eval-private", "plain", "e513-inputs", "e513-month-coverage",
                     "private-ledgers", "shared-restored", "prefix-restored", "/tmp", "~")


def _sha(b: bytes) -> str:
    return hashlib.sha256(b).hexdigest()


def _fake_inputs(root: Path) -> dict:
    files = {}
    for i, name in enumerate(sorted(e513.EXPECTED_FILES)):
        data = ("fake-%d-%s" % (i, name)).encode()
        p = root / name
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_bytes(data)
        files[name] = _sha(data)
    return files


def _quiet():
    return contextlib.redirect_stderr(io.StringIO())


class PinnedBindingTests(unittest.TestCase):
    def test_binding_copy_is_byte_exact_and_lists_the_8_pinned_files(self):
        b = e513.verify_binding_copy(ROOT)
        self.assertEqual(len(e513.EXPECTED_FILES), 8)
        self.assertEqual(b["AssembledFiles"], e513.EXPECTED_FILES)
        self.assertEqual(e513.BINDING_SHA256, "4f82585d554ee137f1cbd81853470e13fd367bf0da26442254e2c7af6d4a1d89")
        self.assertEqual(e513.EXPECTED_FILES["annual-ticks.bin.gz"],
                         "58be284042a78db9e50692d40fce862b8616b45532b7cb76550b5e6c9d40d306")
        self.assertEqual(e513.PREREG_SHA256[:8], "a699fcbd")
        e513.verify_prereg(ROOT)
        e513.verify_harness(ROOT)
        self.assertEqual(e513.HARNESS_MANIFEST_SHA256[:8], "862c0764")

    def test_binding_copy_tamper_fails_closed(self):
        with tempfile.TemporaryDirectory() as td:
            dst = Path(td) / e513.BINDING_COPY
            dst.parent.mkdir(parents=True)
            dst.write_bytes((ROOT / e513.BINDING_COPY).read_bytes() + b" ")
            with _quiet(), self.assertRaises(SystemExit):
                e513.verify_binding_copy(Path(td))

    def test_arms_are_exactly_the_preregistered_three(self):
        self.assertEqual([a["id"] for a in e513.ARMS], ["MANAGED", "SCENARIO", "PRODUCTION_LIKE"])
        self.assertEqual([a["role"] for a in e513.ARMS], ["REPRODUCTION_CONTROL", "PRIMARY", "SECONDARY_DESCRIPTIVE"])
        self.assertEqual(e513.DECISION["bootstrap"]["seed"], 513)
        self.assertEqual(e513.DECISION["bootstrap"]["resamples"], 10000)
        self.assertEqual(e513.POPULATION["n"], 41)
        self.assertTrue(e513.ARMS[2]["label"].startswith("limită inferioară de fidelitate"))

    def test_window_is_dev_only(self):
        self.assertEqual(e513.ANNUAL_UNTIL_MS, 1_759_276_800_000)  # 2025-10-01T00:00:00Z exclusive => zero OOS


class InputVerificationTests(unittest.TestCase):
    def test_exact_match_passes(self):
        with tempfile.TemporaryDirectory() as td:
            fake = _fake_inputs(Path(td))
            with mock.patch.object(e513, "EXPECTED_FILES", fake):
                self.assertEqual(e513.verify_inputs(Path(td)), fake)

    def test_any_hash_mismatch_fails_closed(self):
        with tempfile.TemporaryDirectory() as td:
            fake = _fake_inputs(Path(td))
            (Path(td) / "terms.json").write_bytes(b"tampered")
            with mock.patch.object(e513, "EXPECTED_FILES", fake), _quiet(), self.assertRaises(SystemExit) as cm:
                e513.verify_inputs(Path(td))
            self.assertIn("INPUT_SHA_MISMATCH:terms.json", str(cm.exception))

    def test_missing_or_extra_file_fails_closed(self):
        with tempfile.TemporaryDirectory() as td:
            fake = _fake_inputs(Path(td))
            (Path(td) / "extra.bin").write_bytes(b"x")
            with mock.patch.object(e513, "EXPECTED_FILES", fake), _quiet(), self.assertRaises(SystemExit):
                e513.verify_inputs(Path(td))
        with tempfile.TemporaryDirectory() as td:
            fake = _fake_inputs(Path(td))
            (Path(td) / "m15.json").unlink()
            with mock.patch.object(e513, "EXPECTED_FILES", fake), _quiet(), self.assertRaises(SystemExit):
                e513.verify_inputs(Path(td))

    def test_real_pins_reject_fake_bytes(self):
        with tempfile.TemporaryDirectory() as td:
            _fake_inputs(Path(td))
            with _quiet(), self.assertRaises(SystemExit):
                e513.verify_inputs(Path(td))


class EvaluateIsolationTests(unittest.TestCase):
    def test_out_dir_may_not_overlap_private_work(self):
        with tempfile.TemporaryDirectory() as td:
            work = Path(td) / "work"
            work.mkdir()
            for out in (work, work / "evidence", Path(td)):
                with _quiet(), self.assertRaises(SystemExit):
                    e513.check_out_dir(work, out)
            e513.check_out_dir(work, Path(td) / "evidence-out")

    def test_evaluate_refuses_when_key_or_token_present(self):
        with tempfile.TemporaryDirectory() as td:
            with mock.patch.dict("os.environ", {"R3_CUSTODY_PRIVATE_KEY_PEM": "x"}), _quiet(), self.assertRaises(SystemExit):
                e513.evaluate(Path(td) / "w", Path(td) / "o", ROOT)

    def test_failed_evaluate_scrubs_plaintext_and_uploads_only_status(self):
        with tempfile.TemporaryDirectory() as td:
            work, out = Path(td) / "w", Path(td) / "o"
            fake = _fake_inputs(work / "e513-inputs")
            (work / "plain").mkdir(parents=True)
            (work / "plain" / "annual-ticks.bin.gz").write_bytes(b"secret-plaintext")
            env = {k: "" for k in ("GH_TOKEN", "GITHUB_TOKEN", "R3_CUSTODY_PRIVATE_KEY_PEM")}
            with mock.patch.object(e513, "EXPECTED_FILES", fake), mock.patch.dict("os.environ", env), \
                    mock.patch.object(e513, "verify_binding_copy", lambda repo: {}), \
                    _quiet(), self.assertRaises(SystemExit) as cm:
                e513.evaluate(work, out, ROOT)
            self.assertIn("HARNESS_NOT_BUILT", str(cm.exception))
            for sub in e513.PLAIN_SUBDIRS:
                self.assertFalse((work / sub).exists(), sub)
            self.assertEqual(sorted(p.name for p in out.rglob("*") if p.is_file()), ["e513-status.json"])
            self.assertNotIn(b"secret-plaintext", (out / "e513-status.json").read_bytes())

    def test_plan_check_fails_closed_while_extractor_gates_open(self):
        from research import e513_extract
        self.assertTrue(e513_extract.EXTRACTOR_GATES_OPEN)
        with _quiet(), self.assertRaises(SystemExit) as cm:
            e513.plan_check(ROOT)
        self.assertIn("EXTRACTOR_GATES_OPEN", str(cm.exception))

    def test_harness_tamper_fails_closed(self):
        with tempfile.TemporaryDirectory() as td:
            import shutil
            shutil.copytree(ROOT / e513.HARNESS_DIR, Path(td) / e513.HARNESS_DIR)
            p = Path(td) / e513.HARNESS_DIR / "Engine.cs"
            p.write_text(p.read_text(encoding="utf-8") + "\n", encoding="utf-8")
            with _quiet(), self.assertRaises(SystemExit) as cm:
                e513.verify_harness(Path(td))
            self.assertIn("HARNESS_FILE_SHA_MISMATCH:Engine.cs", str(cm.exception))


class WorkflowLintTests(unittest.TestCase):
    """Lint: the profile's upload can never include the plaintext dir; no shell tracing anywhere."""

    @classmethod
    def setUpClass(cls):
        cls.raw = WF_PATH.read_text(encoding="utf-8")
        cls.wf = parse_workflow_yaml(cls.raw)

    def test_no_shell_tracing(self):
        for pat in (r"\bset\s+-[a-zA-Z]*x", r"set\s+-o\s+xtrace", r"\bbash\s+-[a-zA-Z]*x\b", r"\bsh\s+-[a-zA-Z]*x\b"):
            self.assertIsNone(re.search(pat, self.raw), pat)
        self.assertNotIn("set -x", (ROOT / "research" / "annual_e513_replay.py").read_text(encoding="utf-8"))

    def test_upload_paths_exclude_plaintext_dir(self):
        steps = self.wf["jobs"]["evaluate"]["steps"]
        uploads = [s for s in steps if "upload-artifact" in str(s.get("uses", ""))]
        self.assertTrue(uploads)
        for s in uploads:
            paths = [x.strip() for x in str(s["with"]["path"]).splitlines() if x.strip()]
            self.assertTrue(paths)
            for path in paths:
                self.assertTrue(path.startswith("evidence/unified-custody-evaluation"), path)
                for marker in PLAINTEXT_MARKERS:
                    self.assertNotIn(marker, path)
                self.assertNotIn("..", path)
                self.assertFalse(path.startswith("/") or path.startswith("$"), path)

    def test_module_out_dir_is_the_upload_dir_and_work_is_private(self):
        ev = self.raw.split('elif profile == "annual_e513_replay":', 2)
        self.assertEqual(len(ev), 3, "profile must appear in prepare and evaluate")
        evaluate_branch = ev[2].split("elif profile ==", 1)[0]
        self.assertIn('"--out", str(out_dir)', evaluate_branch)
        self.assertIn('out_dir = Path("evidence/unified-custody-evaluation")', self.raw)
        self.assertIn('work = os.path.join(os.environ["TMPDIR"], "unified-eval-private")', self.raw)

    def test_plaintext_dir_removed_always_and_last(self):
        steps = self.wf["jobs"]["evaluate"]["steps"]
        last = steps[-1]
        self.assertEqual(str(last.get("if")), "always()")
        self.assertIn('rm -rf "$RUNNER_TEMP/unified-eval-private"', last["run"])

    def test_profile_wired_everywhere_and_gates_unchanged(self):
        self.assertIn("          - annual_e513_replay\n", self.raw)
        self.assertIn('"annual_e513_replay",', self.raw)
        self.assertIn('"research.annual_e513_replay", "plan-check"', self.raw)
        self.assertIn('"research.annual_e513_replay", "prepare"', self.raw)
        self.assertIn('"research.annual_e513_replay", "evaluate"', self.raw)
        self.assertIn('if plan.get("profile") in ("wave2_custody_eval", "annual_e513_replay", ', self.raw)
        self.assertEqual(self.wf["permissions"]["contents"], "read")
        ev = self.wf["jobs"]["evaluate"]
        self.assertEqual(ev["environment"], "mxm-r3-custody-v1")
        for g in OWNER_GATE_SUBSTRINGS:
            self.assertIn(g, str(ev["if"]))
        self.assertEqual(set(self.wf["on"].keys()), {"workflow_dispatch"})
        # evaluation of this profile happens only inside the isolated namespace step
        iso = self.raw.split("Evaluate inside isolated network namespace", 1)[1].split("- name:", 1)[0]
        self.assertIn("sudo unshare --net", iso)
        self.assertIn("env -i", iso)
        self.assertIn('"research.annual_e513_replay", "evaluate"', iso)

    def test_embedded_plan_rejects_non_dev_inputs_and_missing_harness(self):
        base = {"IN_PROFILE": "annual_e513_replay", "IN_ENGINE": "clean_slate_mhtsr", "IN_WINDOW": "annual_2024_2025",
                "IN_RUN_IDS": "", "IN_OOS_END": "", "IN_STUDY_SCRIPT": ""}
        for ov in ({"IN_WINDOW": "oos_2025_2026_present", "IN_RUN_IDS": "12345678"}, {"IN_RUN_IDS": "12345678"},
                   {"IN_OOS_END": "2026-06-01"}, {"IN_ENGINE": "legacy_paired_symmetric"}):
            env = dict(base, **ov)
            with self.subTest(override=ov):
                proc, _ = _run_embedded_plan(WF_NAME, "technical", "plan", env)
                self.assertNotEqual(proc.returncode, 0)
        proc, out = _run_embedded_plan(WF_NAME, "technical", "plan", base)
        from research import e513_extract
        if e513_extract.EXTRACTOR_GATES_OPEN:
            self.assertNotEqual(proc.returncode, 0)
            self.assertIn("EXTRACTOR_GATES_OPEN", proc.stderr)
        else:
            self.assertEqual(proc.returncode, 0, proc.stderr[-400:])
            self.assertIn('"executionMode":"CUSTODY_EVAL"', out)


class ExtractorTests(unittest.TestCase):
    def test_tick_record_is_21_bytes_and_bars_are_closed_per_side(self):
        import gzip
        from research import e513_extract as x
        self.assertEqual(x.TICK.size, 21)
        t0 = 1_728_885_600_000  # 2024-10-14T06:00Z, H1 aligned
        recs = [(t0 + 1000, 1, 0, 110000), (t0 + 2000, 1, 1, 110010), (t0 + 60000, 1, 0, 110050),
                (t0 + 61000, 1, 1, 110060), (t0 + 900_000 + 5, 1, 0, 0), (t0 + 900_100, 1, 0, 109900),
                (t0 + 900_200, 1, 1, 109910), (t0 + 99 * 3_600_000, 0, 0, 1)]
        with tempfile.TemporaryDirectory() as td:
            p = Path(td) / "t.bin.gz"
            with gzip.open(p, "wb") as g:
                for r in recs:
                    g.write(x.TICK.pack(*r))
            bars, st = x.build_bars(p, ["A", "B"], {"B": (t0, t0 + 2 * 3_600_000)})
        m15 = bars["B"][x.M15]
        self.assertEqual(len(m15), 2)
        self.assertEqual(str(m15[0]["BidHigh"]), "1.1005")
        self.assertEqual(m15[0]["CloseAt"], t0 + 900_000)
        self.assertEqual(len(bars["B"][x.H1]), 1)
        self.assertEqual(st["zeroValue"], 1)

    def test_swap_time_uniform_and_non_uniform(self):
        from research import e513_extract as x
        with tempfile.TemporaryDirectory() as td:
            p = Path(td) / "terms.json"
            p.write_text('[{"Symbol":"A","Terms":{"Contract":{"SwapTimeUtcMinute":1320}}},'
                         '{"Symbol":"B","Terms":{"Contract":{"SwapTimeUtcMinute":1320}}}]')
            self.assertEqual(x.swap_time(p, {"A", "B"}), 1320)
            p.write_text('[{"Symbol":"A","Terms":{"Contract":{"SwapTimeUtcMinute":1320}}},'
                         '{"Symbol":"B","Terms":{"Contract":{"SwapTimeUtcMinute":1260}}}]')
            with self.assertRaises(x.Stop) as cm:
                x.swap_time(p, {"A", "B"})
            self.assertEqual(cm.exception.code, 4)

    def test_managed_reconciliation_fails_closed(self):
        from decimal import Decimal
        from research import e513_extract as x
        frag = {"GrossEur": Decimal("17.025785"), "SpreadEur": Decimal("9.758737"), "CommissionsEur": Decimal(0),
                "SlippageEur": Decimal(0), "ConversionEur": Decimal(0), "FinancingEur": Decimal(0), "NetEur": Decimal("7.267048")}
        self.assertEqual(x.reconcile_managed([{"Id": "a", "ManagedFragments": [frag]}])["net"], "7.267048")
        bad = dict(frag, GrossEur=Decimal("17.02580"), NetEur=Decimal("7.267063"))
        with self.assertRaises(x.Stop) as cm:
            x.reconcile_managed([{"Id": "a", "ManagedFragments": [bad]}])
        self.assertEqual(cm.exception.code, 3)

    def test_real_public_evidence_cohort_and_reconciliation_when_available(self):
        import subprocess
        from research import e513_extract as x
        pin = x.load_pin(ROOT)
        with tempfile.TemporaryDirectory() as td:
            for name, rec in pin["files"].items():
                try:
                    b = subprocess.run(["git", "-C", str(ROOT), "cat-file", "-p", rec["blob"]], capture_output=True, check=True).stdout
                except subprocess.CalledProcessError:
                    self.skipTest("pinned evidence blobs not in this (shallow) checkout")
                (Path(td) / name).write_bytes(b)
            ev = x.read_evidence(ROOT, Path(td))
        cycles, groups = x.build_cohort(ev)
        self.assertEqual({g: len(v) for g, v in groups.items()}, x.GROUP_COUNTS)
        self.assertEqual(len(cycles), 41)
        rec = x.reconcile_managed(cycles)
        self.assertTrue(rec["net"].startswith("7.26704"))

    def test_extract_status_has_no_prices_and_blocks_with_5(self):
        from research import e513_extract as x
        self.assertEqual([g["gate"] for g in x.gates()], ["G1_EX_ANTE_OPERANDS", "G2_REAL_FILL_ENTRY", "G3_EUR_QUOTE_OPERANDS"])
        with tempfile.TemporaryDirectory() as td:
            st = Path(td) / "s.json"
            with _quiet():
                rc = x.extract(ROOT, Path(td) / "missing-inputs", Path(td) / "ev", Path(td) / "in.json", st)
            self.assertEqual(rc, 3)
            self.assertFalse((Path(td) / "in.json").exists())
            self.assertIn('"code": 3', st.read_text())


if __name__ == "__main__":
    unittest.main()
