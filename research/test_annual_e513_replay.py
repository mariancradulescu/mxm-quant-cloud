"""Tests + lint for the annual_e513_replay custody profile (DIRECTOR option A).

Run from repo root:
    python3 -m unittest research.test_annual_e513_replay -v
"""
from __future__ import annotations

import hashlib
from decimal import Decimal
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


def _missing_git_objects(case: unittest.TestCase, reason: str) -> None:
    """Skip locally (export without .git), but FAIL under CI: verify.yml must fetch the objects first with
    research/e513_ci_objects.py, otherwise the M1 exit-6 guard tests would silently not run (QUANT reservation m1)."""
    import os
    if os.environ.get("CI", "").lower() == "true":
        case.fail("MXM_E513_CI_GIT_OBJECTS_MISSING: %s (verify.yml must run python -m research.e513_ci_objects first)" % reason)
    case.skipTest(reason)


class PinnedBindingTests(unittest.TestCase):
    def test_binding_copy_is_byte_exact_and_lists_the_8_pinned_files(self):
        b = e513.verify_binding_copy(ROOT)
        self.assertEqual(len(e513.EXPECTED_FILES), 8)
        self.assertEqual(b["AssembledFiles"], e513.EXPECTED_FILES)
        self.assertEqual(e513.BINDING_SHA256, "4f82585d554ee137f1cbd81853470e13fd367bf0da26442254e2c7af6d4a1d89")
        self.assertEqual(e513.EXPECTED_FILES["annual-ticks.bin.gz"],
                         "58be284042a78db9e50692d40fce862b8616b45532b7cb76550b5e6c9d40d306")
        self.assertEqual(e513.PREREG_SHA256, "bc60b908010635e67ef58bf9b2b1d6ad6b8522a5836024b71b72a60947313e12")  # v7 (A6)
        self.assertEqual(e513.PREREG_HISTORY["v5"][:8], "21e92af7")
        self.assertEqual(e513.PREREG_HISTORY["v6"][:8], "8686c355")
        e513.verify_prereg(ROOT)
        e513.verify_harness(ROOT)
        self.assertEqual(e513.HARNESS_MANIFEST_SHA256, "2e045accb8a9488b3d580862e059efc87ba8e95f999a5511f7dd44a9603dd87b")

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

    def test_plan_check_passes_with_gates_bound_and_fails_if_reopened_or_hook_tampered(self):
        from research import e513_extract
        self.assertFalse(e513_extract.EXTRACTOR_GATES_OPEN)
        e513.plan_check(ROOT)
        with mock.patch.object(e513_extract, "EXTRACTOR_GATES_OPEN", True), _quiet(), self.assertRaises(SystemExit) as cm:
            e513.plan_check(ROOT)
        self.assertIn("EXTRACTOR_GATES_OPEN", str(cm.exception))
        sys.path.insert(0, str(ROOT / "research" / "E513Capture"))
        import apply_capture
        with mock.patch.object(apply_capture, "TEMPLATE_SHA256", "0" * 64), _quiet(), self.assertRaises(SystemExit) as cm:
            e513.plan_check(ROOT)
        self.assertIn("CAPTURE_TEMPLATE_SHA_MISMATCH", str(cm.exception))

    def test_rerun_failure_uploads_only_status_files_and_scrubs_rerun_dir(self):
        from research import e513_extract, e513_rerun
        with tempfile.TemporaryDirectory() as td:
            work, out, rr = Path(td) / "w", Path(td) / "o", Path(td) / "rt"
            fake = _fake_inputs(work / "e513-inputs")
            (work / "plain").mkdir(parents=True)
            (work / "plain" / "annual-ticks.bin.gz").write_bytes(b"secret-plaintext")
            (rr / e513_rerun.RERUN_DIRNAME / "root").mkdir(parents=True)
            (rr / e513_rerun.RERUN_DIRNAME / "root" / "x.json").write_bytes(b"secret-rerun")
            dll = Path(td) / "Mxm.Replay.dll"
            dll.write_bytes(b"x")
            env = {k: "" for k in ("GH_TOKEN", "GITHUB_TOKEN", "R3_CUSTODY_PRIVATE_KEY_PEM")}
            env.update(RUNNER_TEMP=str(rr))

            def boom(r, cycles, status_path):
                status_path.write_text('{"status": "FAILED_CLOSED", "code": 7}')
                raise e513_extract.Stop(7, "HOOK_NOT_NEUTRAL:1")
            with mock.patch.object(e513, "EXPECTED_FILES", fake), mock.patch.dict("os.environ", env), \
                    mock.patch.object(e513, "verify_binding_copy", lambda repo: {}), \
                    mock.patch.object(e513, "evidence_cycles", lambda repo, work: []), \
                    mock.patch.object(e513_rerun, "evaluate", boom), \
                    mock.patch.object(e513, "HARNESS_DLL", dll), \
                    _quiet(), self.assertRaises(SystemExit) as cm:
                e513.evaluate(work, out, ROOT)
            self.assertEqual(cm.exception.code, 7)
            self.assertFalse((rr / e513_rerun.RERUN_DIRNAME).exists())
            for sub in e513.PLAIN_SUBDIRS:
                self.assertFalse((work / sub).exists(), sub)
            names = sorted(p.relative_to(out).as_posix() for p in out.rglob("*") if p.is_file())
            self.assertEqual(names, ["e513-rerun-status.json", "e513-status.json"])
            self.assertTrue(all(n in e513.UPLOAD_ALLOWLIST for n in names))
            for n in names:
                self.assertNotIn(b"secret", (out / n).read_bytes())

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
        self.assertIn('"$RUNNER_TEMP/e513-rerun-private"', last["run"])
        self.assertIn('"$GITHUB_WORKSPACE/e513-rerun-tree"', last["run"])

    def test_rerun_checkout_is_pinned_credentialless_and_never_uploaded(self):
        steps = self.wf["jobs"]["evaluate"]["steps"]
        co = [s for s in steps if "checkout" in str(s.get("uses", "")) and s.get("with", {}).get("path") == "e513-rerun-tree"]
        self.assertEqual(len(co), 1)
        w = co[0]["with"]
        self.assertEqual(str(w["ref"]), "970d6477cee09a6c3076ec4e825cb99e7531f753")
        self.assertEqual(str(w["persist-credentials"]).lower(), "false")
        self.assertIn("annual_e513_replay", str(co[0]["if"]))
        idx = steps.index(co[0])
        names = [str(s.get("name", "")) for s in steps]
        self.assertLess(idx, next(i for i, n in enumerate(names) if n.startswith("Prepare decrypted custody inputs")))
        for s in steps:
            if "upload-artifact" in str(s.get("uses", "")):
                self.assertNotIn("e513-rerun", str(s["with"]["path"]))

    def test_upload_allowlist_has_no_private_names(self):
        from research import e513_rerun
        for n in e513.UPLOAD_ALLOWLIST:
            for marker in PLAINTEXT_MARKERS + (e513_rerun.RERUN_DIRNAME, "capture", "sealed", "events", "root/", "tree"):
                self.assertNotIn(marker, n)
        self.assertIn("e513-rerun-status.json", e513.UPLOAD_ALLOWLIST)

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
                    _missing_git_objects(self, "pinned evidence blobs not in this (shallow) checkout")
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


def _q(sym="EURUSD", at=1, bid="1.1", ask="1.1001", cr="0.9", db="0.91", **kw):
    q = {"Symbol": sym, "At": at, "Bid": bid, "Ask": ask, "EurCredit": cr, "EurDebit": db, "ExitFeePerUnit": "0.00003",
         "ExitFeeFloor": "0", "MarginPerUnit": "0.03"}
    q.update(kw)
    return q


class CaptureHookPatchTests(unittest.TestCase):
    """research/E513Capture: pinned, research-side, guarded single-line insertions; src/ untouched."""

    @classmethod
    def setUpClass(cls):
        sys.path.insert(0, str(ROOT / "research" / "E513Capture"))
        import apply_capture
        cls.ac = apply_capture

    def test_template_pinned_and_every_call_site_guarded(self):
        t = (ROOT / "research" / "E513Capture" / "E513Capture.cs.in").read_bytes()
        self.assertEqual(_sha(t), self.ac.TEMPLATE_SHA256)
        for _, anchor, line, where in self.ac.INSERTIONS:
            if where == "replace":
                # global protection: braces around [guarded call + the ORIGINAL unbraced if-body], nothing else
                guarded = "if(E513Capture.On)E513Capture.Global("
                self.assertTrue(line.strip().startswith("{" + guarded), line)
                self.assertTrue(line.strip().endswith(anchor.strip() + "}"), line)
                head = line.strip()[1:-1 - len(anchor.strip())]
                self.assertEqual(head.count(";"), 1)
                self.assertEqual(line.strip()[1:-1], head + anchor.strip())
                continue
            self.assertEqual(where in ("before", "after"), True)
            self.assertTrue(line.strip().startswith("if(E513Capture.On)E513Capture."), line)
            self.assertEqual(line.count(";"), 1)
        self.assertEqual(sum(1 for i in self.ac.INSERTIONS if i[3] == "replace"), 1)
        text = t.decode()
        self.assertIn('Environment.GetEnvironmentVariable("MXM_E513_CAPTURE_OUT")', text)
        self.assertEqual(text.count("File.WriteAllText("), 2)  # capture file + its .error marker only
        for forbidden in ("ledger.", "held[", "pending.", "admissions.", "Event(", "Apply(", "Directory.Delete", "File.Delete"):
            self.assertNotIn(forbidden, text)
        self.assertEqual(text.count("catch(Exception e)"), 6)  # TargetAllowed, OpenFill, Close, OnClock, Global, Flush
        self.assertIn('Schema="mxm.e513.capture.v2"', text)
        self.assertIn("GlobalProtection=new{Recorded=true", text)

    def test_not_compiled_by_any_repository_project(self):
        self.assertFalse(list((ROOT / "research" / "E513Capture").glob("*.cs")))
        self.assertFalse(list((ROOT / "research" / "E513Capture").glob("*.csproj")))

    def test_anchor_must_be_unique_and_drift_fails_closed(self):
        name, anchor, line, _ = self.ac.INSERTIONS[0]
        with self.assertRaises(SystemExit):
            self.ac.patched_text(name, "x\n")
        with self.assertRaises(SystemExit):
            self.ac.patched_text(name, anchor + anchor)
        with tempfile.TemporaryDirectory() as td:
            for n in self.ac.PRISTINE:
                (Path(td) / n).write_text("drifted\n")
            with self.assertRaises(SystemExit) as cm:
                self.ac.apply(Path(td))
            self.assertIn("PRISTINE_SHA", str(cm.exception))

    def test_patch_of_the_real_970d6477_sources_matches_pins_when_available(self):
        import subprocess
        with tempfile.TemporaryDirectory() as td:
            for n in self.ac.PRISTINE:
                try:
                    b = subprocess.run(["git", "-C", str(ROOT), "show", self.ac.SOURCE_COMMIT + ":research/AnnualMonetaryBook/" + n],
                                       capture_output=True, check=True).stdout
                except subprocess.CalledProcessError:
                    _missing_git_objects(self, "970d6477 not in this (shallow) checkout")
                (Path(td) / n).write_bytes(b)
            got = self.ac.apply(Path(td))
            self.assertEqual({k: v for k, v in got.items() if k != "E513Capture.cs"}, self.ac.PATCHED)
            self.assertTrue((Path(td) / "E513Capture.cs").is_file())


class RerunNeutralityTests(unittest.TestCase):
    """(2) ON vs OFF byte identity, proven on a deterministic fake book through the same run_book/neutrality code."""

    def _r(self, td):
        from research import e513_rerun as rr
        r = Path(td) / "r"
        (r / "root" / "model-input").mkdir(parents=True)
        (r / "root" / "model-input" / "ticks.bin").write_bytes(b"input")
        prepared = r / "prepared"
        prepared.mkdir()
        (prepared / "registration.json").write_text('{"Study":"X"}')
        return rr, r, prepared

    def _book(self, td, body):
        script = Path(td) / "book.py"
        script.write_text("import json,os,sys,pathlib\nroot,out=pathlib.Path(sys.argv[2]),pathlib.Path(sys.argv[3])\n" + body)
        return [sys.executable, str(script)]

    BODY = ("p=root/'model-input'/'protected';p.mkdir(exist_ok=True)\n"
            "(p/'ANNUAL_PATH_CALIBRATED-events.json').write_text('[]')\n"
            "(out/'summary.json').write_text(json.dumps({'Books':[1],'ReplayElapsedMilliseconds':int.from_bytes(os.urandom(2),'big')}))\n"
            "c=os.environ.get('MXM_E513_CAPTURE_OUT')\n"
            "if c: pathlib.Path(c).write_text('{}')\n")

    def test_on_off_identical_full_output_sha_pair(self):
        with tempfile.TemporaryDirectory() as td:
            rr, r, prepared = self._r(td)
            cmd = self._book(td, self.BODY)
            off = rr.run_book(r, Path("unused"), r / "out-off", None, prepared, cmd)
            rr.remove_new(r / "root", off[2])
            on = rr.run_book(r, Path("unused"), r / "out-on", r / "cap.json", prepared, cmd)
            res = rr.neutrality(off, on)
            self.assertTrue(res["identical"], res)
            self.assertEqual(res["fullOutputSha256Off"], res["fullOutputSha256On"])
            self.assertEqual(res["wallClockNormalized"], ["out/summary.json"])
            self.assertTrue((r / "cap.json").is_file())
            self.assertNotIn("cap.json", " ".join(list(on[1]) + list(on[2])))

    def test_any_decision_difference_is_hook_not_neutral(self):
        with tempfile.TemporaryDirectory() as td:
            rr, r, prepared = self._r(td)
            off = rr.run_book(r, Path("unused"), r / "out-off", None, prepared, self._book(td, self.BODY))
            rr.remove_new(r / "root", off[2])
            on = rr.run_book(r, Path("unused"), r / "out-on", r / "cap.json", prepared,
                             self._book(td, self.BODY + "(out/'summary.json').write_text('{\"Books\":[2]}')\n"))
            res = rr.neutrality(off, on)
            self.assertFalse(res["identical"])
            self.assertEqual(res["differing"], ["out/summary.json"])

    def test_mutating_an_input_fails_closed_7(self):
        from research.e513_extract import Stop
        with tempfile.TemporaryDirectory() as td:
            rr, r, prepared = self._r(td)
            cmd = self._book(td, "(root/'model-input'/'ticks.bin').write_bytes(b'changed!')\n")
            with self.assertRaises(Stop) as cm:
                rr.run_book(r, Path("unused"), r / "out", None, prepared, cmd)
            self.assertEqual(cm.exception.code, 7)

    def test_wallclock_normalization_is_limited_to_declared_keys(self):
        from research import e513_rerun as rr
        with tempfile.TemporaryDirectory() as td:
            a, b, c = (Path(td) / n for n in ("a.json", "b.json", "c.json"))
            a.write_text('{"X":1,"ElapsedMilliseconds":5}')
            b.write_text('{"X":1,"ElapsedMilliseconds":9}')
            c.write_text('{"X":2,"ElapsedMilliseconds":5}')
            self.assertEqual(rr.normalized_sha(a), rr.normalized_sha(b))
            self.assertNotEqual(rr.normalized_sha(a), rr.normalized_sha(c))
            self.assertEqual(rr.WALLCLOCK_KEYS, frozenset({"ElapsedMilliseconds", "ReplayElapsedMilliseconds"}))


class RerunParityTests(unittest.TestCase):
    """(3) captured env.Quote == LedgerEvent.Quotes persisted by the book at the same clock."""

    def _data(self, n=2):
        from research import e513_rerun as rr
        ids = ["ANNUAL_PATH_CALIBRATED-P%05d" % (100 + i) for i in range(n)]
        cap = {"Opens": [{"Id": i, "Quote": _q(at=10)} for i in ids],
               "Quotes": [{"Id": i, "At": 20, "Symbol": "EURUSD", "Known": True, "Quote": _q(at=20)} for i in ids] +
                         [{"Id": ids[0], "At": 30, "Symbol": "EURUSD", "Known": False, "Quote": None}]}
        sealed = {"fills": {"P%05d" % (100 + i): {"Quote": rr.jq(_q(at=10))} for i in range(n)},
                  "quotes": {"EURUSD|20": rr.jq(_q(at=20))}}
        return rr, cap, {"quotes": {"EURUSD|20": rr.jq(_q(at=20))}}, sealed

    def test_parity_ok(self):
        rr, cap, off, sealed = self._data()
        res = rr.parity(cap, off, sealed, n_ids=2)
        self.assertEqual(res["mismatches"], 0)
        self.assertEqual(res["fillQuotesEqual"], 2)
        self.assertEqual(res["checked"], 6)

    def test_one_field_mismatch_fails_8(self):
        from research.e513_extract import Stop
        rr, cap, off, sealed = self._data()
        cap["Quotes"][0]["Quote"] = _q(at=20, EurDebit="0.92")
        with self.assertRaises(Stop) as cm:
            rr.parity(cap, off, sealed, n_ids=2)
        self.assertEqual(cm.exception.code, 8)

    def test_missing_parity_point_fails_8(self):
        from research.e513_extract import Stop
        rr, cap, off, sealed = self._data()
        with self.assertRaises(Stop) as cm:
            rr.parity(cap, off, sealed, n_ids=3)
        self.assertEqual(cm.exception.code, 8)

    def test_capture_with_errors_fails_9(self):
        from research import e513_rerun as rr
        from research.e513_extract import Stop
        with tempfile.TemporaryDirectory() as td:
            p = Path(td) / "c.json"
            p.write_text('{"Schema":"mxm.e513.capture.v1","Book":"ANNUAL_PATH_CALIBRATED","Errors":{"OnClock:X":1}}')
            with self.assertRaises(Stop) as cm:
                rr.load_capture(p)
            self.assertEqual(cm.exception.code, 9)
            with self.assertRaises(Stop):
                rr.load_capture(Path(td) / "missing.json")


class RerunReproductionTests(unittest.TestCase):
    """(1) DIRECTOR semantic M1 rule (ask-rrlh36; prereg v6 A5 §14.3): exit 6 on IDs / fills / per-ID or total money > 1e-6;
    byte or serialization differences are reported, never fatal."""

    def _setup(self, td):
        import subprocess
        from research import e513_extract as x
        pin = x.load_pin(ROOT)
        r = Path(td) / "r"
        out = r / "out-off"
        out.mkdir(parents=True)
        for name, rec in pin["files"].items():
            try:
                b = subprocess.run(["git", "-C", str(ROOT), "cat-file", "-p", rec["blob"]], capture_output=True, check=True).stdout
            except subprocess.CalledProcessError:
                _missing_git_objects(self, "pinned evidence blobs not in this (shallow) checkout")
            (out / name).write_bytes(b)
        ev = x.read_evidence(ROOT, out)
        cycles, _ = x.build_cohort(ev)
        pub = r / "conserved-public"
        pub.mkdir()
        (pub / "DURABLE_SHA256SUMS").write_text("")
        (pub / "protected-cipher__checkpoint-receipt.json").write_text('{"Files": []}')
        return r, out, cycles, _synthetic_events(cycles)

    def test_reproduced(self):
        from research import e513_rerun as rr
        with tempfile.TemporaryDirectory() as td:
            r, out, cycles, evs = self._setup(td)
            res = rr.reproduction({}, {}, _copy(evs), evs, cycles, r, out)
            self.assertEqual(res["ids"], 41)
            self.assertEqual(res["openFillsEqual"], 41)
            self.assertGreaterEqual(res["closeFillsEqual"], 41)
            self.assertTrue(res["managed"]["net"].startswith("7.26704"))
            self.assertFalse(res["byteDifferences"]["failsRun"])

    def test_one_fill_price_change_fails_6(self):
        from research import e513_rerun as rr
        from research.e513_extract import Stop
        with tempfile.TemporaryDirectory() as td:
            r, out, cycles, evs = self._setup(td)
            other = _copy(evs)
            k = sorted(other["fills"])[0]
            other["fills"][k]["ExecutionPrice"] = "1.10001"
            with self.assertRaises(Stop) as cm:
                rr.reproduction({}, {}, other, evs, cycles, r, out)
            self.assertEqual(cm.exception.code, 6)
            self.assertIn("RERUN_FILL_DIFFERS", cm.exception.reason)

    def test_close_fill_time_or_volume_change_fails_6(self):
        from research import e513_rerun as rr
        from research.e513_extract import Stop
        with tempfile.TemporaryDirectory() as td:
            r, out, cycles, evs = self._setup(td)
            for field, val in (("At", 1), ("Units", "1")):
                other = _copy(evs)
                k = sorted(other["closes"])[0]
                row = other["closes"][k][0]
                row[field] = int(row[field]) + val if field == "At" else str(Decimal(row[field]) + Decimal(val))
                with self.assertRaises(Stop) as cm:
                    rr.reproduction({}, {}, other, evs, cycles, r, out)
                self.assertEqual(cm.exception.code, 6)

    def test_one_id_net_off_by_2e_6_fails_6(self):
        import copy
        from research import e513_rerun as rr
        from research.e513_extract import Stop
        with tempfile.TemporaryDirectory() as td:
            r, out, cycles, evs = self._setup(td)
            rc = copy.deepcopy(cycles)
            rc[0]["ManagedFragments"][-1]["NetEur"] += Decimal("0.000002")
            with self.assertRaises(Stop) as cm:
                rr.semantic_reproduction(rc, cycles, _copy(evs), evs)
            self.assertEqual(cm.exception.code, 6)
            self.assertIn(":net", cm.exception.reason)
            rc = copy.deepcopy(cycles)
            rc[0]["ManagedFragments"][-1]["NetEur"] += Decimal("0.0000005")   # within 1e-6: passes
            self.assertEqual(rr.semantic_reproduction(rc, cycles, _copy(evs), evs)["ids"], 41)

    def test_closed_file_money_change_fails_6(self):
        import json
        from research import e513_rerun as rr
        from research import e513_extract as x
        from research.e513_extract import Stop
        with tempfile.TemporaryDirectory() as td:
            r, out, cycles, evs = self._setup(td)
            rows = json.loads((out / x.CLOSED).read_bytes(), parse_float=Decimal)
            ids = {c["Id"] for c in cycles}
            row = next(c for c in rows if c["PositionId"] in ids)
            row["GrossEur"] = row["GrossEur"] + Decimal("0.001")
            row["NetEur"] = row["NetEur"] + Decimal("0.001")
            (out / x.CLOSED).write_text(json.dumps(rows, default=str))
            with self.assertRaises(Stop) as cm:
                rr.reproduction({}, {}, _copy(evs), evs, cycles, r, out)
            self.assertEqual(cm.exception.code, 6)

    def test_serialization_only_difference_passes_and_is_reported(self):
        import json
        from research import e513_rerun as rr
        with tempfile.TemporaryDirectory() as td:
            r, out, cycles, evs = self._setup(td)
            other = _copy(evs)
            for row in list(other["fills"].values()) + [c for v in other["closes"].values() for c in v]:
                for k in ("ExecutionPrice", "Units", "FeeEur"):         # 1.1 -> 1.10, 1000 -> 1000.0 (same numbers)
                    v = str(row[k])
                    row[k] = v + ("0" if "." in v else ".0")
            # a public output file whose bytes differ from the conserved digest only by formatting
            doc = {"A": 1, "B": [1, 2], "ReplayElapsedMilliseconds": 5}
            cons = json.dumps(doc, indent=1).encode()
            (r / "conserved-public" / "summary.json").write_bytes(cons)
            (r / "conserved-public" / "plain.json").write_bytes(b'{"A": 1}')
            (r / "conserved-public" / "DURABLE_SHA256SUMS").write_text(
                "%s  summary.json\n%s  plain.json\n" % (_sha(cons), _sha(b'{"A": 1}')))
            (out / "summary.json").write_text(json.dumps(dict(doc, ReplayElapsedMilliseconds=999)))
            (out / "plain.json").write_bytes(b'{ "A" : 1 }')
            pub = {k: v for k, v in rr.hash_tree(out).items() if k in ("summary.json", "plain.json")}
            res = rr.reproduction(pub, {}, other, evs, cycles, r, out)
            self.assertEqual(res["ids"], 41)
            bd = res["byteDifferences"]
            self.assertFalse(bd["failsRun"])
            self.assertEqual(bd["public"]["equalModuloWallClock"], 1)        # declared wall-clock key only
            self.assertEqual(bd["count"], 1)
            self.assertEqual(bd["paths"], ["plain.json"])
            self.assertEqual(bd["public"]["keyPaths"]["plain.json"], [])     # same content, different bytes
            self.assertEqual(res["reportedNonDecisiveFillFieldDiffs"]["FeeEur"], 0)

    def test_wall_clock_exclusion_list_is_pinned(self):
        from research import e513_rerun as rr
        self.assertEqual(rr.WALLCLOCK_KEYS, frozenset({"ElapsedMilliseconds", "ReplayElapsedMilliseconds"}))
        self.assertEqual(rr.json_key_diff({"a": 1, "ElapsedMilliseconds": 1}, {"a": 2, "ElapsedMilliseconds": 9}), ["/a"])


def _synthetic_events(cycles):
    """Compact OPEN_FILL / CLOSE_FILL rows (as e513_rerun.compact_events) consistent with the conserved cycles."""
    fills, closes = {}, {}
    from research.e513_extract import short
    for c in cycles:
        sid = short(c["Id"])
        fills[sid] = {"At": c["OpenedAt"], "Kind": "OPEN_FILL", "PositionId": c["Id"], "Symbol": c["Symbol"], "Side": c["Side"],
                      "Units": str(c["Units"]), "ExecutionPrice": "1.1", "FeeEur": "0.5", "Reason": "", "Quote": {"Bid": "1"}}
        closes[sid] = [{"At": f["ClosedAt"], "Kind": "CLOSE_FILL", "PositionId": c["Id"], "Symbol": c["Symbol"],
                        "Side": -c["Side"], "Units": str(f["Units"]), "ExecutionPrice": "1.2", "FeeEur": "0.5",
                        "Reason": f["Reason"], "Quote": {"Bid": "1"}} for f in c["ManagedFragments"]]
    return {"fills": fills, "closes": closes, "quotes": {}}


def _copy(evs):
    import copy
    return copy.deepcopy(evs)


class GlobalProtectionEventsTests(unittest.TestCase):
    """A5 §14.1: GlobalProtectionEvents passed through / omitted when not established / [] only when established empty."""

    def _cycles(self):
        return [{"Id": "ANNUAL_PATH_CALIBRATED-P00100", "OpenedAt": 100, "Quotes": [{"At": 100}, {"At": 900}],
                 "ManagedFragments": [{"Reason": "FORECAST_MONETARY_TARGET_REACHED", "ClosedAt": 500}]}]

    def _cap(self, events, first=100, last=900, recorded=True):
        return {"GlobalProtection": {"Recorded": recorded, "ClockFirst": first, "ClockLast": last, "Events": events}}

    def _written(self, ev):
        import json
        from research import e513_extract as x
        with tempfile.TemporaryDirectory() as td:
            pth = Path(td) / "in.json"
            x.write_replay_input(pth, [], {}, 1320, ev)
            return json.loads(pth.read_text(), parse_float=Decimal)

    def test_events_present_are_passed_through(self):
        from research import e513_extract as x
        evs = [{"At": 50, "Reason": "PROJECTED_GLOBAL_HELD_PENDING_PROTECTION", "ThresholdPct": 30, "DrawdownPct": Decimal("31.5"), "Trigger": "SAMPLED_DRAWDOWN_GE_30"},
               {"At": 300, "Reason": "PROJECTED_GLOBAL_HELD_PENDING_PROTECTION", "ThresholdPct": 30, "DrawdownPct": Decimal("30.25"), "Trigger": "SAMPLED_DRAWDOWN_GE_30"},
               {"At": 700, "Reason": "PROJECTED_GLOBAL_HELD_PENDING_PROTECTION", "ThresholdPct": 30, "DrawdownPct": None, "Trigger": "GUARDED_PEAK_UNKNOWN"}]
        got, info = x.global_protection_events(self._cap(evs), self._cycles())
        self.assertEqual(info["status"], "ESTABLISHED")
        self.assertEqual([e["At"] for e in got], [300, 700])            # window [first OpenedAt, last possible exit]
        self.assertEqual(set(got[0]), {"At", "Reason", "ThresholdPct", "DrawdownPct"})
        doc = self._written(got)
        self.assertEqual(doc["GlobalProtectionEvents"][0], {"At": 300, "Reason": "PROJECTED_GLOBAL_HELD_PENDING_PROTECTION",
                                                            "ThresholdPct": 30, "DrawdownPct": Decimal("30.25")})
        self.assertIsNone(doc["GlobalProtectionEvents"][1]["DrawdownPct"])

    def test_absent_or_uncovered_source_omits_the_field(self):
        from research import e513_extract as x
        for cap in ({}, self._cap([], recorded=False), self._cap([], first=200), self._cap([], last=800), self._cap([], first=-1)):
            got, info = x.global_protection_events(cap, self._cycles())
            self.assertIsNone(got)
            self.assertTrue(info["status"].startswith("UNAVAILABLE"))
            self.assertNotIn("GlobalProtectionEvents", self._written(got))

    def test_zero_events_established_writes_empty_list(self):
        from research import e513_extract as x
        got, info = x.global_protection_events(self._cap([]), self._cycles())
        self.assertEqual(got, [])
        self.assertEqual(info["events"], 0)
        self.assertEqual(self._written(got)["GlobalProtectionEvents"], [])

    def test_global_protection_close_without_event_fails_9(self):
        from research import e513_extract as x
        cyc = self._cycles()
        cyc[0]["ManagedFragments"][0].update(Reason="PROJECTED_GLOBAL_HELD_PENDING_PROTECTION", ClosedAt=500)
        with self.assertRaises(x.Stop) as cm:
            x.global_protection_events(self._cap([]), cyc)
        self.assertEqual(cm.exception.code, 9)
        ok, _ = x.global_protection_events(self._cap([{"At": 500, "Reason": "PROJECTED_GLOBAL_HELD_PENDING_PROTECTION",
                                                        "ThresholdPct": 30, "DrawdownPct": 30}]), cyc)
        self.assertEqual(len(ok), 1)


class StopTickAndSellFeeTests(unittest.TestCase):
    """m3: first tick stop crossing for PRODUCTION_LIKE; m5: SellFeePerUnit vs the vendored harness input."""

    def _ticks(self, td, rows):
        import gzip
        from research import e513_extract as x
        pth = Path(td) / "t.bin.gz"
        with gzip.open(pth, "wb") as g:
            for at, sym, side, val in rows:
                g.write(x.TICK.pack(at, sym, side, val))
        return pth

    def test_first_crossing_tick_with_both_sides_known(self):
        from research import e513_extract as x
        with tempfile.TemporaryDirectory() as td:
            # symbol 0; long stop 1.09000 => first bid <= 109000 with a known ask >= bid
            rows = [(5, 0, 0, 110000), (6, 0, 1, 110010), (20, 0, 0, 109500), (30, 0, 0, 108990), (31, 0, 1, 109000),
                    (40, 0, 0, 108000)]
            watch = [{"sid": "P1", "symbol": "EURUSD", "side": 1, "stop": Decimal("1.09"), "lo": 10, "hi": 100},
                     {"sid": "P2", "symbol": "EURUSD", "side": -1, "stop": Decimal("1.1"), "lo": 10, "hi": 100}]
            _, st = x.build_bars(self._ticks(td, rows), ["EURUSD"], {"EURUSD": (0, 50)}, watch=watch)
            self.assertEqual(st["stopTicks"]["P1"], {"At": 30, "Bid": Decimal("1.0899"), "Ask": Decimal("1.1001")})
            self.assertNotIn("P2", st["stopTicks"])   # short: ask never >= 1.1 inside [10, 100]

    def test_one_sided_or_crossed_book_is_skipped_until_valid(self):
        from research import e513_extract as x
        with tempfile.TemporaryDirectory() as td:
            rows = [(20, 0, 0, 108000), (25, 0, 1, 107000), (26, 0, 1, 109000), (30, 0, 0, 108500)]
            watch = [{"sid": "P1", "symbol": "EURUSD", "side": 1, "stop": Decimal("1.09"), "lo": 10, "hi": 100}]
            _, st = x.build_bars(self._ticks(td, rows), ["EURUSD"], {"EURUSD": (0, 50)}, watch=watch)
            self.assertEqual(st["stopTicks"]["P1"]["At"], 30)
            self.assertEqual(st["stopTickCrossingsSkippedOneSidedOrCrossed"], 1)

    def test_stop_tick_row_is_direct_unvalued_and_sorted(self):
        from research import e513_extract as x
        c = {"Id": "ANNUAL_PATH_CALIBRATED-P1", "Quotes": [{"At": 10}, {"At": 40}]}
        info = x.add_stop_tick_rows([c], {"P1": {"At": 30, "Bid": Decimal("1.0899"), "Ask": Decimal("1.1001")}})
        self.assertEqual([q["At"] for q in c["Quotes"]], [10, 30, 40])
        row = c["Quotes"][1]
        self.assertFalse(row["FxValid"])
        self.assertEqual((row["EurCredit"], row["EurDebit"]), (0, 0))
        self.assertTrue(row["Bid"] > 0 and row["Ask"] >= row["Bid"])
        self.assertEqual(info["rowsAdded"], 1)

    def test_vendored_harness_accepts_sell_fee_and_it_is_passed_unchanged(self):
        from research import e513_extract as x
        self.assertTrue(x.harness_accepts_sell_fee(ROOT))                  # manifest 2e045acc (A6)
        q = _q(at=10)
        q["SellFeePerUnit"] = "0.00009"
        self.assertEqual(x.to_q(q, sell_fee=True)["SellFeePerUnit"], Decimal("0.00009"))
        self.assertNotIn("SellFeePerUnit", x.to_q(_q(at=10), sell_fee=True))   # absent source => null in the harness
        q["SellFeePerUnit"] = None
        self.assertNotIn("SellFeePerUnit", x.to_q(q, sell_fee=True))           # never invented
        with tempfile.TemporaryDirectory() as td:
            d = Path(td) / "research" / "E513Replay"
            d.mkdir(parents=True)
            src = (ROOT / "research" / "E513Replay" / "Program.cs").read_text()
            d.joinpath("Program.cs").write_text(re.sub(r"\n[^\n]*public decimal\? SellFeePerUnit \{ get; set; \}", "", src, count=1))
            self.assertFalse(x.harness_accepts_sell_fee(Path(td)))

    def test_sell_side_exit_uses_sell_fee_when_present_and_exit_fee_when_absent(self):
        """Long cycle: exits are sell executions. Rows whose captured quote carries SellFeePerUnit pass it to Q (Core:
        SellFeePerUnit ?? ExitFeePerUnit); rows without it carry no field, so the harness uses ExitFeePerUnit."""
        import json
        from research import e513_extract as x
        t = ReplayInputAssemblyTests()
        rr = t._rerun()
        known = [row for row in rr["capture"]["Quotes"] if row["Known"]]
        known[1]["Quote"] = dict(known[1]["Quote"], SellFeePerUnit="0.00009")     # At=30 has a sell fee; 10 and 50 do not
        c, st = t._cycle(), {}
        x.attach_rerun([c], rr, st, sell_fee=True)
        by_at = {q["At"]: q for q in c["Quotes"]}
        self.assertEqual(by_at[30]["SellFeePerUnit"], Decimal("0.00009"))
        self.assertEqual(by_at[30]["FeePerUnit"], Decimal("0.00003"))           # FeePerUnit stays ExitFeePerUnit (harness fallback / buy side)
        self.assertNotIn("SellFeePerUnit", by_at[50])
        # absent because the fixture's sealed entry quote has no SellFeePerUnit (not a side filter: the extractor copies the
        # field onto ANY quote that carries it; Core decides the side at execution)
        self.assertNotIn("SellFeePerUnit", c["EntryQuote"])
        with tempfile.TemporaryDirectory() as td:
            pth = Path(td) / "in.json"
            x.write_replay_input(pth, [dict(c, M15=[], H1=[])], {}, 1320)
            doc = json.loads(pth.read_text(), parse_float=Decimal)
        q = {r["At"]: r for r in doc["Cycles"][0]["Quotes"]}
        self.assertEqual(q[30]["SellFeePerUnit"], Decimal("0.00009"))
        self.assertNotIn("SellFeePerUnit", q[50])
        self.assertEqual(st["_sellFeeIds"], {"P00100"})

    def test_sell_side_fee_differences_are_counted_per_side(self):
        from research import e513_extract as x
        t = ReplayInputAssemblyTests()
        rr = t._rerun()
        for row in rr["capture"]["Quotes"]:
            if row["Known"]:
                row["Quote"] = dict(row["Quote"], SellFeePerUnit="0.00009")
        c, st = t._cycle(), {}
        x.attach_rerun([c], rr, st)
        self.assertEqual(st["_sellFeeIds"], {"P00100"})          # long: exit = sell execution
        self.assertEqual(st["captureMapping"]["sellFeeDiffersFromExitFee"], 3)


class CiGitObjectGuardTests(unittest.TestCase):
    """QUANT m1: in CI the M1 exit-6 guard tests must run, never skip for missing git objects."""

    def test_missing_objects_skip_locally_and_fail_under_ci(self):
        case = unittest.TestCase()
        with mock.patch.dict("os.environ", {"CI": "true"}):
            with self.assertRaises(AssertionError) as cm:
                _missing_git_objects(case, "x")
            self.assertIn("MXM_E513_CI_GIT_OBJECTS_MISSING", str(cm.exception))
        with mock.patch.dict("os.environ", {"CI": ""}):
            with self.assertRaises(unittest.SkipTest):
                _missing_git_objects(case, "x")

    def test_verify_fetches_exact_objects_before_the_suite_without_full_history(self):
        wf = (ROOT / ".github" / "workflows" / "verify.yml").read_text()
        fetch = wf.index("run: python -m research.e513_ci_objects")
        suite = wf.index("run: python -m unittest research.test_annual_e513_replay -v")
        self.assertLess(fetch, suite)
        self.assertNotIn("fetch-depth: 0", wf)
        from research import e513_ci_objects as co
        commit, evidence, sources = co.required()
        self.assertEqual(commit, "030ae7d002fbcce72d7acf1923bf9ec065624903")
        self.assertEqual(len(evidence), 33)
        self.assertEqual(set(sources), {"JointPathOpportunity.cs", "Program.cs", "NativeComplementaryEconomic.cs"})


class ResultUploadGuardTests(unittest.TestCase):
    def _body(self):
        return {"intrabarAmbiguity": {}, "rollover": {}, "provenance": {}, "globalProtection": {"status": "OK", "count": 0},
                "sellFeeInput": {"status": "OK", "quotesWithSellFeePresent": 1, "perId": [{"sellFeePerUnit": 0.00009}]},
                "perId": [{"id": "P1", "globalProtectionWouldClose": {"status": "OK", "wouldClose": False}}]}

    def test_a5_blocks_pass_and_input_structures_are_blocked(self):
        self.assertIsNone(e513.check_result_body(self._body()))
        b = self._body(); del b["globalProtection"]
        self.assertEqual(e513.check_result_body(b), "RESULT_BLOCK_MISSING:globalProtection")
        b = self._body(); del b["sellFeeInput"]
        self.assertEqual(e513.check_result_body(b), "RESULT_BLOCK_MISSING:sellFeeInput")
        b = self._body(); del b["perId"][0]["globalProtectionWouldClose"]
        self.assertEqual(e513.check_result_body(b), "RESULT_PER_ID_FIELD_MISSING")
        for k in ("Quotes", "M15", "EntryQuote", "GlobalProtectionEvents", "Bid"):
            b = self._body(); b["perId"][0]["x"] = [{k: 1}]
            self.assertEqual(e513.check_result_body(b), "RESULT_FORBIDDEN_KEY:" + k)


class ReplayInputAssemblyTests(unittest.TestCase):
    """G1/G2/G3 attachment rules and exact JSON."""

    def _cycle(self):
        from decimal import Decimal
        return {"Id": "ANNUAL_PATH_CALIBRATED-P00100", "Symbol": "EURUSD", "Side": 1, "Units": Decimal("1000"),
                "OpenedAt": 10, "ClosedAt": 50, "AuthorityEnd": 40}

    def _rerun(self, **over):
        o = {"Id": "ANNUAL_PATH_CALIBRATED-P00100", "At": 10, "Symbol": "EURUSD", "Side": 1, "Units": "1000",
             "EntryPrice": "1.1001", "AuthorityEnd": 40, "Stop": "1.09", "MonetaryRiskStop": "1.088", "Target": "1.11",
             "TargetAllowed": True, "Quote": _q(at=10)}
        o.update(over)
        from research import e513_rerun as rr
        quotes = [{"Id": o["Id"], "At": t, "Symbol": "EURUSD", "Known": True, "Quote": _q(at=t)} for t in (10, 30, 50)]
        quotes.append({"Id": o["Id"], "At": 60, "Symbol": "EURUSD", "Known": False, "Quote": None, "DirectBid": "1.2",
                       "DirectAsk": "1.2002"})
        return {"capture": {"Opens": [o], "Quotes": quotes},
                "sealed": {"fills": {"P00100": {"At": 10, "Units": "1000", "Side": 1, "Symbol": "EURUSD",
                                                "ExecutionPrice": "1.1001", "Quote": rr.jq(_q(at=10))}}}}

    def test_attach_sets_operands_entry_and_quotes(self):
        from decimal import Decimal
        from research import e513_extract as x
        c, st = self._cycle(), {}
        x.attach_rerun([c], self._rerun(), st)
        self.assertEqual((c["Stop"], c["MonetaryRiskStop"], c["Target"], c["TargetAllowed"]),
                         (Decimal("1.09"), Decimal("1.088"), Decimal("1.11"), True))
        self.assertIsNone(c["EntryPrice"])  # fill == Ask of the entry quote
        self.assertEqual(len(c["Quotes"]), 4)
        self.assertFalse(c["Quotes"][-1]["FxValid"])
        self.assertEqual(c["Quotes"][-1]["EurCredit"], 0)
        self.assertEqual(st["captureMapping"]["fxInvalidRows"], 1)

    def test_missing_target_allowed_fails_9_and_price_mismatch_fails_6(self):
        from research import e513_extract as x
        with self.assertRaises(x.Stop) as cm:
            x.attach_rerun([self._cycle()], self._rerun(TargetAllowed=None), {})
        self.assertEqual(cm.exception.code, 9)
        with self.assertRaises(x.Stop) as cm:
            x.attach_rerun([self._cycle()], self._rerun(EntryPrice="1.1002"), {})
        self.assertEqual(cm.exception.code, 6)

    def test_quotes_must_cover_managed_close_and_authority_end(self):
        from research import e513_extract as x
        rr = self._rerun()
        rr["capture"]["Quotes"] = rr["capture"]["Quotes"][:2]
        with self.assertRaises(x.Stop) as cm:
            x.attach_rerun([self._cycle()], rr, {})
        self.assertEqual(cm.exception.code, 9)

    def test_exact_decimal_json(self):
        import json
        from decimal import Decimal
        from research import e513_extract as x
        s = x.exact_dumps({"a": Decimal("0.2745467692490484990023200000"), "b": [Decimal("-1.5")], "c": "t"})
        self.assertEqual(json.loads(s, parse_float=Decimal)["a"], Decimal("0.2745467692490484990023200000"))
        self.assertIn('"b": [-1.5]', s)


if __name__ == "__main__":
    unittest.main()
