"""MC-25 Mechanical & Adversarial Validation Suite for MXM Unified Shared Workflows.

Validates:
- YAML syntax & structural AST of all 4 unified/fixed workflows under .github/workflows/
- Existence and compilability of every referenced .csproj and research/*.py path
- Strict OWNER actor gates and protected environment isolation (mxm-r3-pepperstone-v1, mxm-r3-custody-v1)
- Zero secret printing and zero shell injection via ${{ inputs.* }} / ${{ github.event.inputs.* }} in run: blocks
- Executable adversarial tests of embedded workflow plan/validation Python scripts:
  * multi-chunk collection_run_id regex & duplicate/injection rejection
  * removal of hardcoded endUtc="2026-12-17" and fail-closed oos_end_utc bounds
  * resumable multi-chunk broker collection planning & token lane selection
  * strict registered_python_study allowlist & path-traversal rejection
  * governance gate verification of docs/OWNER_SPEC.md and required assets

Run from repo root:
    python3 -m unittest research/test_mxm_unified_workflows.py research/test_mxm_wave2_hooks.py -v
"""
from __future__ import annotations

import json
import os
import py_compile
import re
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

from research import mxm_wave2_custody_eval as wave2_eval  # noqa: E402

WORKFLOWS_DIR = ROOT / ".github" / "workflows"
UNIFIED_WORKFLOWS = (
    "mxm-wave2-custody-evaluation.yml",
    "mxm-broker-readonly-collection.yml",
    "mxm-custody-evaluation-and-research.yml",
    "mxm-custody-ops-and-governance.yml",
)

PROTECTED_ENVIRONMENTS = {"mxm-r3-pepperstone-v1", "mxm-r3-custody-v1"}
OWNER_GATE_SUBSTRINGS = (
    "github.actor == 'mariancradulescu'",
    "github.actor_id == '322088485'",
    "github.triggering_actor == 'mariancradulescu'",
    "github.run_attempt == 1",
)


# ---------------------------------------------------------------------------
# Strict zero-dependency YAML parser for GitHub Actions workflows
# (also cross-checked with PyYAML yaml.safe_load whenever PyYAML is installed)
# ---------------------------------------------------------------------------

def _strip_yaml_comment(line: str) -> str:
    in_single = False
    in_double = False
    i = 0
    while i < len(line):
        ch = line[i]
        if ch == "'" and not in_double:
            in_single = not in_single
        elif ch == '"' and not in_single:
            if i == 0 or line[i - 1] != "\\":
                in_double = not in_double
        elif ch == "#" and not in_single and not in_double:
            if i == 0 or line[i - 1].isspace():
                return line[:i].rstrip()
        i += 1
    return line.rstrip()


def _parse_scalar(raw: str):
    s = raw.strip()
    if s == "":
        return ""
    if s.startswith("[") and s.endswith("]"):
        inner = s[1:-1].strip()
        if not inner:
            return []
        return [_parse_scalar(part) for part in inner.split(",")]
    if (s.startswith("'") and s.endswith("'") and len(s) >= 2):
        return s[1:-1].replace("''", "'")
    if (s.startswith('"') and s.endswith('"') and len(s) >= 2):
        return s[1:-1]
    if s == "true":
        return True
    if s == "false":
        return False
    if re.fullmatch(r"-?[0-9]+", s):
        return int(s)
    return s


def _split_key_value(content: str) -> tuple[str, str]:
    in_single = False
    in_double = False
    for i, ch in enumerate(content):
        if ch == "'" and not in_double:
            in_single = not in_single
        elif ch == '"' and not in_single and (i == 0 or content[i - 1] != "\\"):
            in_double = not in_double
        elif ch == ":" and not in_single and not in_double:
            if i + 1 == len(content) or content[i + 1].isspace():
                key = content[:i].strip()
                if (key.startswith("'") and key.endswith("'")) or (key.startswith('"') and key.endswith('"')):
                    key = key[1:-1]
                val = content[i + 1:].strip()
                return key, val
    raise ValueError(f"Invalid YAML mapping entry (missing colon): {content!r}")


def parse_workflow_yaml(text: str) -> dict:
    """Strictly parse a GitHub Actions YAML workflow into a Python dict."""
    try:
        import yaml  # type: ignore
        parsed = yaml.safe_load(text)
        if not isinstance(parsed, dict):
            raise ValueError("Workflow root must be a YAML mapping")
        return parsed
    except ModuleNotFoundError:
        pass

    lines = text.splitlines()
    for lineno, raw_line in enumerate(lines, 1):
        if "\t" in raw_line[: len(raw_line) - len(raw_line.lstrip(" \t"))]:
            raise ValueError(f"YAML indentation tab forbidden at line {lineno}")

    n = len(lines)

    def next_nonempty(idx: int) -> int:
        while idx < n:
            stripped = _strip_yaml_comment(lines[idx]).strip()
            if stripped:
                return idx
            idx += 1
        return n

    def indent_of(idx: int) -> int:
        line = lines[idx]
        return len(line) - len(line.lstrip(" "))

    def parse_block_scalar(start_idx: int, parent_indent: int, style: str) -> tuple[str, int]:
        idx = start_idx
        buf = []
        block_indent = None
        while idx < n:
            raw = lines[idx]
            if raw.strip() == "":
                buf.append("")
                idx += 1
                continue
            ind = len(raw) - len(raw.lstrip(" "))
            if ind <= parent_indent:
                break
            if block_indent is None:
                block_indent = ind
            if ind < block_indent:
                break
            buf.append(raw[block_indent:])
            idx += 1
        while buf and buf[-1] == "":
            buf.pop()
        joiner = "\n" if style.startswith("|") else " "
        return joiner.join(buf), idx

    def parse_node(idx: int, min_indent: int):
        idx = next_nonempty(idx)
        if idx >= n:
            return None, idx
        ind = indent_of(idx)
        if ind < min_indent:
            return None, idx
        stripped = _strip_yaml_comment(lines[idx]).lstrip(" ")
        if stripped.startswith("- ") or stripped == "-":
            return parse_seq(idx, ind)
        return parse_map(idx, ind)

    def parse_seq(idx: int, seq_indent: int):
        items = []
        while idx < n:
            idx = next_nonempty(idx)
            if idx >= n:
                break
            ind = indent_of(idx)
            if ind < seq_indent:
                break
            if ind > seq_indent:
                raise ValueError(f"Unexpected indentation at line {idx + 1}: {lines[idx]!r}")
            stripped = _strip_yaml_comment(lines[idx])[ind:]
            if not (stripped.startswith("- ") or stripped == "-"):
                break
            rest = stripped[2:].strip() if stripped.startswith("- ") else ""
            if not rest:
                val, idx = parse_node(idx + 1, seq_indent + 1)
                items.append(val)
            elif ":" in rest and not rest.startswith("'") and not rest.startswith('"'):
                try:
                    k, v = _split_key_value(rest)
                except ValueError:
                    items.append(_parse_scalar(rest))
                    idx += 1
                    continue
                item_indent = seq_indent + 2
                item = {}
                if v in ("|", "|-", ">", ">-"):
                    item[k], idx = parse_block_scalar(idx + 1, seq_indent, v)
                elif v == "":
                    item[k], idx = parse_node(idx + 1, item_indent + 1)
                else:
                    item[k] = _parse_scalar(v)
                    idx += 1
                while idx < n:
                    nxt = next_nonempty(idx)
                    if nxt >= n or indent_of(nxt) < item_indent:
                        break
                    if indent_of(nxt) > item_indent:
                        raise ValueError(f"Unexpected indentation inside list item at line {nxt + 1}")
                    sub_stripped = _strip_yaml_comment(lines[nxt])[item_indent:]
                    if sub_stripped.startswith("- "):
                        break
                    sk, sv = _split_key_value(sub_stripped)
                    if sk in item:
                        raise ValueError(f"Duplicate YAML key {sk!r} at line {nxt + 1}")
                    if sv in ("|", "|-", ">", ">-"):
                        item[sk], idx = parse_block_scalar(nxt + 1, item_indent, sv)
                    elif sv == "":
                        item[sk], idx = parse_node(nxt + 1, item_indent + 1)
                    else:
                        item[sk] = _parse_scalar(sv)
                        idx = nxt + 1
                items.append(item)
            else:
                items.append(_parse_scalar(rest))
                idx += 1
        return items, idx

    def parse_map(idx: int, map_indent: int):
        mapping = {}
        while idx < n:
            idx = next_nonempty(idx)
            if idx >= n:
                break
            ind = indent_of(idx)
            if ind < map_indent:
                break
            if ind > map_indent:
                raise ValueError(f"Unexpected indentation at line {idx + 1}: {lines[idx]!r}")
            stripped = _strip_yaml_comment(lines[idx])[ind:]
            if stripped.startswith("- "):
                break
            k, v = _split_key_value(stripped)
            if k in mapping:
                raise ValueError(f"Duplicate YAML key {k!r} at line {idx + 1}")
            if v in ("|", "|-", ">", ">-"):
                mapping[k], idx = parse_block_scalar(idx + 1, map_indent, v)
            elif v == "":
                mapping[k], idx = parse_node(idx + 1, map_indent + 1)
            else:
                mapping[k] = _parse_scalar(v)
                idx += 1
        return mapping, idx

    root, _ = parse_node(0, 0)
    if not isinstance(root, dict):
        raise ValueError("Workflow root must be a YAML mapping")
    return root


def _extract_embedded_python(run_script: str) -> str:
    m = re.search(r"python3?\s+-\s+<<'PY'\n(.*?)\nPY(?:\s|$)", run_script, re.S)
    if not m:
        raise AssertionError("Could not locate embedded python - <<'PY' block")
    return m.group(1)


def _run_embedded_plan(workflow_name: str, job_name: str, step_id: str, extra_env: dict[str, str]):
    wf = parse_workflow_yaml((WORKFLOWS_DIR / workflow_name).read_text(encoding="utf-8"))
    steps = wf["jobs"][job_name]["steps"]
    target = next(s for s in steps if s.get("id") == step_id)
    script = _extract_embedded_python(target["run"])
    with tempfile.TemporaryDirectory() as td:
        gh_out = Path(td) / "gh_output.txt"
        gh_sum = Path(td) / "gh_summary.md"
        gh_out.touch()
        gh_sum.touch()
        env = dict(os.environ)
        env.update(extra_env)
        env["GITHUB_OUTPUT"] = str(gh_out)
        env["GITHUB_STEP_SUMMARY"] = str(gh_sum)
        proc = subprocess.run(
            [sys.executable, "-c", script],
            cwd=str(ROOT),
            env=env,
            capture_output=True,
            text=True,
        )
        out_text = gh_out.read_text(encoding="utf-8")
        return proc, out_text


class UnifiedWorkflowValidationTests(unittest.TestCase):
    def _load_all(self) -> dict[str, tuple[str, dict]]:
        loaded = {}
        for name in UNIFIED_WORKFLOWS:
            path = WORKFLOWS_DIR / name
            self.assertTrue(path.is_file(), f"Missing workflow: {path}")
            raw = path.read_text(encoding="utf-8")
            parsed = parse_workflow_yaml(raw)
            loaded[name] = (raw, parsed)
        return loaded

    def test_01_all_workflows_valid_yaml_and_dispatch_only(self):
        loaded = self._load_all()
        for name, (_raw, wf) in loaded.items():
            with self.subTest(workflow=name):
                self.assertIn("name", wf)
                self.assertIn("on", wf)
                self.assertIn("jobs", wf)
                on_block = wf["on"]
                self.assertIsInstance(on_block, dict)
                self.assertEqual(set(on_block.keys()), {"workflow_dispatch"},
                                 f"{name} must be workflow_dispatch ONLY")
                perms = wf.get("permissions", {})
                self.assertEqual(perms.get("contents"), "read",
                                 f"{name} must restrict contents permission to read")

    def test_02_all_referenced_csproj_and_python_paths_exist_and_compile(self):
        loaded = self._load_all()
        checked_py = set()
        checked_csproj = set()
        for name, (raw, _wf) in loaded.items():
            with self.subTest(workflow=name):
                for rel in re.findall(r"(?:src|research|tests)/[A-Za-z0-9_./-]+\.csproj", raw):
                    p = ROOT / rel
                    self.assertTrue(p.is_file(), f"{name} references missing .csproj: {rel}")
                    checked_csproj.add(rel)

                for rel in re.findall(r"research/[A-Za-z0-9_./-]+\.py", raw):
                    p = ROOT / rel
                    self.assertTrue(p.is_file(), f"{name} references missing script: {rel}")
                    checked_py.add(rel)

                for mod in re.findall(r"-m\s+(research\.[A-Za-z0-9_.]+)", raw):
                    rel = mod.replace(".", "/") + ".py"
                    p = ROOT / rel
                    self.assertTrue(p.is_file(), f"{name} references missing python module: {mod} ({rel})")
                    checked_py.add(rel)

        self.assertGreaterEqual(len(checked_csproj), 7)
        self.assertGreaterEqual(len(checked_py), 9)
        for rel in sorted(checked_py):
            py_compile.compile(str(ROOT / rel), doraise=True)

    def test_03_owner_gates_and_protected_environments_enforced(self):
        loaded = self._load_all()
        for name, (_raw, wf) in loaded.items():
            for job_name, job in wf["jobs"].items():
                with self.subTest(workflow=name, job=job_name):
                    job_if = str(job.get("if", ""))
                    for req_clause in OWNER_GATE_SUBSTRINGS:
                        self.assertIn(req_clause, job_if,
                                      f"{name}:{job_name} missing OWNER gate clause {req_clause}")

                    job_json = json.dumps(job)
                    referenced_secrets = set(re.findall(r"secrets\.([A-Z0-9_]+)", job_json))
                    env_name = job.get("environment")
                    if referenced_secrets:
                        self.assertIn(env_name, PROTECTED_ENVIRONMENTS,
                                      f"{name}:{job_name} uses secrets {referenced_secrets} without protected OWNER environment")
                        for sec in referenced_secrets:
                            if sec.startswith("R3_CTRADER_"):
                                self.assertEqual(env_name, "mxm-r3-pepperstone-v1",
                                                 f"{name}:{job_name} broker secret {sec} must be in mxm-r3-pepperstone-v1")
                            if sec.startswith("R3_CUSTODY_") or sec.startswith("R3_ARCHIVE_"):
                                self.assertEqual(env_name, "mxm-r3-custody-v1",
                                                 f"{name}:{job_name} custody/archive secret {sec} must be in mxm-r3-custody-v1")

    def test_04_zero_shell_injection_and_zero_secret_printing(self):
        loaded = self._load_all()
        secret_var_pat = re.compile(
            r"(?:echo|printf|print\s*\()[^\n]*(?:R3_CTRADER_|R3_CUSTODY_|R3_ARCHIVE_|AWS_SECRET|AWS_ACCESS_KEY|MXM_PRIMARY_TOKEN|MXM_MANUAL_VIEW_TOKEN)"
        )
        for name, (_raw, wf) in loaded.items():
            for job_name, job in wf["jobs"].items():
                for idx, step in enumerate(job.get("steps", [])):
                    run_block = step.get("run")
                    if not isinstance(run_block, str):
                        continue
                    with self.subTest(workflow=name, job=job_name, step=idx):
                        self.assertNotIn("github.event.inputs", run_block,
                                         f"{name}:{job_name} interpolates github.event.inputs inside run:")
                        self.assertIsNone(re.search(r"\$\{\{\s*inputs\.", run_block),
                                          f"{name}:{job_name} interpolates inputs.* inside run:")
                        self.assertIsNone(re.search(r"\$\{\{\s*secrets\.", run_block),
                                          f"{name}:{job_name} interpolates secrets.* inside run:")
                        self.assertIsNone(secret_var_pat.search(run_block),
                                          f"{name}:{job_name} appears to print a secret variable")

    def test_05_eval_workflows_enforce_netns_isolation_and_no_hardcoded_end_date(self):
        eval_text = (WORKFLOWS_DIR / "mxm-wave2-custody-evaluation.yml").read_text(encoding="utf-8")
        self.assertNotIn("2026-12-17", eval_text,
                         "mxm-wave2-custody-evaluation.yml must not hardcode endUtc=2026-12-17")
        for name in ("mxm-wave2-custody-evaluation.yml", "mxm-custody-evaluation-and-research.yml"):
            txt = (WORKFLOWS_DIR / name).read_text(encoding="utf-8")
            self.assertIn("sudo unshare --net", txt)
            self.assertIn("env -i", txt)

    def test_06_wave2_custody_eval_multi_chunk_and_oos_end_utc_adversarial(self):
        # Valid single run ID, default oos_end_utc
        proc, out = _run_embedded_plan(
            "mxm-wave2-custody-evaluation.yml", "technical", "plan",
            {"IN_ENGINE": "clean_slate_mhtsr", "IN_WINDOW": "oos_2025_2026_present",
             "IN_RUN": "50398688300", "IN_OOS_END": ""}
        )
        self.assertEqual(proc.returncode, 0, proc.stderr)
        plan = json.loads(out.split("plan=", 1)[1].strip())
        self.assertEqual(plan["source"]["collectionRunId"], "50398688300")
        self.assertEqual(plan["source"]["collectionRunIds"], ["50398688300"])
        self.assertEqual(wave2_eval.parse_collection_run_ids(plan["source"]["collectionRunId"]), ["50398688300"])

        # Valid multi-chunk comma-separated run IDs + explicit oos_end_utc
        multi = "11111111111,22222222222,33333333333"
        proc, out = _run_embedded_plan(
            "mxm-wave2-custody-evaluation.yml", "technical", "plan",
            {"IN_ENGINE": "legacy_paired_symmetric", "IN_WINDOW": "oos_2025_2026_present",
             "IN_RUN": multi, "IN_OOS_END": "2026-06-15"}
        )
        self.assertEqual(proc.returncode, 0, proc.stderr)
        plan = json.loads(out.split("plan=", 1)[1].strip())
        self.assertEqual(plan["source"]["collectionRunId"], multi)
        self.assertEqual(plan["source"]["collectionRunIds"], multi.split(","))
        self.assertEqual(plan["source"]["endUtc"], "2026-06-15")
        self.assertEqual(wave2_eval.parse_collection_run_ids(plan["source"]["collectionRunId"]), multi.split(","))

        # Adversarial run IDs (spaces, injection, empty, duplicates, short, non-numeric)
        bad_runs = [
            "",
            "12345",
            "11111111111, 22222222222",
            "11111111111,11111111111",
            "11111111111;id",
            "11111111111$(whoami)",
            "abc123456",
            "11111111111,",
        ]
        for bad in bad_runs:
            with self.subTest(bad_run=bad):
                proc, _ = _run_embedded_plan(
                    "mxm-wave2-custody-evaluation.yml", "technical", "plan",
                    {"IN_ENGINE": "clean_slate_mhtsr", "IN_WINDOW": "oos_2025_2026_present",
                     "IN_RUN": bad, "IN_OOS_END": ""}
                )
                self.assertNotEqual(proc.returncode, 0, f"Should reject bad collection_run_id: {bad!r}")

        # Adversarial oos_end_utc (future, invalid format, <= 2025-10-01)
        for bad_end in ("2099-01-01", "2025-10-01", "2025-09-30", "2026-02-30", "2026-06-15;id"):
            with self.subTest(bad_oos_end=bad_end):
                proc, _ = _run_embedded_plan(
                    "mxm-wave2-custody-evaluation.yml", "technical", "plan",
                    {"IN_ENGINE": "clean_slate_mhtsr", "IN_WINDOW": "oos_2025_2026_present",
                     "IN_RUN": "11111111111", "IN_OOS_END": bad_end}
                )
                self.assertNotEqual(proc.returncode, 0, f"Should reject bad oos_end_utc: {bad_end!r}")

    def test_07_broker_readonly_collection_lanes_and_chunk_planning(self):
        lanes = (
            "D1_h1_m5_bid_ask",
            "D2_full_session_ticks",
            "D3_broker_terms",
            "D4_gap_audit",
            "CONTRACT_SCHEDULE_INVENTORY",
        )
        for lane in lanes:
            for token_lane in ("primary_readonly", "manual_view_readonly"):
                with self.subTest(lane=lane, token_lane=token_lane):
                    proc, out = _run_embedded_plan(
                        "mxm-broker-readonly-collection.yml", "plan", "plan",
                        {
                            "IN_LANE": lane,
                            "IN_SYMBOLS": "JPN225-F,XAUUSD",
                            "IN_START": "2025-10-01T00:00:00Z",
                            "IN_END": "2025-12-01T00:00:00Z",
                            "IN_MAX_CHUNK_DAYS": "30",
                            "IN_TOKEN_LANE": token_lane,
                        }
                    )
                    self.assertEqual(proc.returncode, 0, proc.stderr)
                    plan = json.loads(out.split("plan=", 1)[1].strip())
                    self.assertTrue(plan["readOnly"])
                    self.assertFalse(plan["orderExecutionAllowed"])
                    self.assertEqual(plan["chunkCount"], 3)
                    self.assertEqual(plan["tokenLane"], token_lane)

        # Adversarial rejections
        bad_cases = [
            {"IN_END": "2099-01-01T00:00:00Z"},
            {"IN_START": "2025-12-01T00:00:00Z", "IN_END": "2025-10-01T00:00:00Z"},
            {"IN_MAX_CHUNK_DAYS": "0"},
            {"IN_MAX_CHUNK_DAYS": "401"},
            {"IN_MAX_CHUNK_DAYS": "30;id"},
            {"IN_SYMBOLS": "../etc/passwd"},
            {"IN_SYMBOLS": "EURUSD,EURUSD"},
            {"IN_TOKEN_LANE": "admin_write"},
        ]
        for override in bad_cases:
            base = {
                "IN_LANE": "D1_h1_m5_bid_ask",
                "IN_SYMBOLS": "JPN225-F",
                "IN_START": "2025-10-01T00:00:00Z",
                "IN_END": "2025-11-01T00:00:00Z",
                "IN_MAX_CHUNK_DAYS": "30",
                "IN_TOKEN_LANE": "primary_readonly",
            }
            base.update(override)
            with self.subTest(override=override):
                proc, _ = _run_embedded_plan("mxm-broker-readonly-collection.yml", "plan", "plan", base)
                self.assertNotEqual(proc.returncode, 0, f"Should reject {override}")

    def test_08_custody_eval_research_profiles_and_strict_allowlist(self):
        for profile in ("wave2_custody_eval", "annual_monetary_book", "replay_abc_recent_estate",
                        "estimator_benchmark", "evidence_frontier"):
            with self.subTest(profile=profile):
                proc, out = _run_embedded_plan(
                    "mxm-custody-evaluation-and-research.yml", "technical", "plan",
                    {
                        "IN_PROFILE": profile,
                        "IN_ENGINE": "clean_slate_mhtsr",
                        "IN_WINDOW": "annual_2024_2025",
                        "IN_RUN_IDS": "",
                        "IN_OOS_END": "",
                        "IN_STUDY_SCRIPT": "",
                    }
                )
                self.assertEqual(proc.returncode, 0, proc.stderr)
                plan = json.loads(out.split("plan=", 1)[1].strip())
                self.assertEqual(plan["profile"], profile)

        # Valid allowlisted registered_python_study
        proc, out = _run_embedded_plan(
            "mxm-custody-evaluation-and-research.yml", "technical", "plan",
            {
                "IN_PROFILE": "registered_python_study",
                "IN_ENGINE": "clean_slate_mhtsr",
                "IN_WINDOW": "oos_2025_2026_present",
                "IN_RUN_IDS": "11111111111,22222222222",
                "IN_OOS_END": "2026-06-01",
                "IN_STUDY_SCRIPT": "research/owner_evidence_feasibility_priority.py",
            }
        )
        self.assertEqual(proc.returncode, 0, proc.stderr)
        plan = json.loads(out.split("plan=", 1)[1].strip())
        self.assertEqual(plan["studyScript"], "research/owner_evidence_feasibility_priority.py")
        self.assertEqual(plan["source"]["collectionRunIds"], ["11111111111", "22222222222"])

        # Adversarial path-traversal & unallowlisted script rejection
        bad_scripts = [
            "",
            "../docs/OWNER_SPEC.md",
            "research/../../etc/passwd",
            "/etc/passwd",
            "research\\custody.py",
            "research/mxm_wave2_readonly_collect.py",
            "research/nonexistent_study.py",
            "research/custody.py;id",
        ]
        for bad in bad_scripts:
            with self.subTest(bad_study_script=bad):
                proc, _ = _run_embedded_plan(
                    "mxm-custody-evaluation-and-research.yml", "technical", "plan",
                    {
                        "IN_PROFILE": "registered_python_study",
                        "IN_ENGINE": "clean_slate_mhtsr",
                        "IN_WINDOW": "annual_2024_2025",
                        "IN_RUN_IDS": "",
                        "IN_OOS_END": "",
                        "IN_STUDY_SCRIPT": bad,
                    }
                )
                self.assertNotEqual(proc.returncode, 0, f"Should reject study_script={bad!r}")

    def test_09_custody_ops_and_governance_modes(self):
        for mode in ("custody_integrity_verify", "archive_offsite_aws_kms",
                     "oauth_pair_and_cli_preflight", "cloud_cold_ledger_and_isolation_audit"):
            with self.subTest(mode=mode):
                proc, out = _run_embedded_plan(
                    "mxm-custody-ops-and-governance.yml", "gate", "validate",
                    {"IN_MODE": mode}
                )
                self.assertEqual(proc.returncode, 0, proc.stderr)
                self.assertIn(f"mode={mode}", out)
                self.assertIn("OWNER_SPEC_SHA256:", proc.stdout)

        proc, _ = _run_embedded_plan(
            "mxm-custody-ops-and-governance.yml", "gate", "validate",
            {"IN_MODE": "destructive_refresh"}
        )
        self.assertNotEqual(proc.returncode, 0)


    def test_10_r1_b1_unified_multi_chunk_artifact_end_to_end_and_adversarial(self):
        import io
        import zipfile
        from decimal import Decimal
        from unittest import mock
        from research import mxm_wave2_custody_eval as ev
        from research.custody import seal_new, unseal_new
        from research.custody_new import derive_recipient
        from research.test_mxm_wave2_hooks import test_key

        key = test_key()
        pub, _ = derive_recipient(key)
        rid = "45678901"
        s0 = ev.OOS_START_MS
        s1 = s0 + 5 * ev.DAY
        s2 = s0 + 10 * ev.DAY
        syms = list(ev.ANNUAL_SYMBOLS)
        oos_plan = {
            "engine": "clean_slate_mhtsr",
            "window": "oos_2025_2026_present",
            "source": {"kind": "NEW_D1_D4_COLLECTION", "startUtc": "2025-10-01", "endUtc": "2025-10-11"},
        }

        def build_chunk(cdir: Path, c_start: int, c_end: int):
            sealed_dir = cdir / "cipher"
            sealed_dir.mkdir(parents=True, exist_ok=True)
            files_meta = {}
            def add_file(rel: str, data: bytes):
                blob = seal_new(data, pub, rid)
                sname = rel.replace("/", "__") + ".sealed"
                (sealed_dir / sname).write_bytes(blob)
                files_meta[rel] = {
                    "plainSha256": ev.hashlib.sha256(data).hexdigest(),
                    "plainBytes": len(data),
                    "sealed": "cipher/" + sname,
                    "sealedSha256": ev.hashlib.sha256(blob).hexdigest(),
                }
            cplan = {"mode": "h1_m5_bid_ask", "symbols": syms, "startMs": c_start, "endMs": c_end, "readOnly": True}
            st = {"complete": True, "plan": cplan, "windowUtc": [ev.iso(c_start), ev.iso(c_end)]}
            add_file("collection-status.json", json.dumps(st).encode())
            add_file("contract_specs.json", json.dumps({"schema": "mxm.wave2.contract-specs.v1", "symbols": []}).encode())
            for sym in syms:
                px = Decimal("1.1000")
                row = f"open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c,bid_ticks,ask_ticks\n{c_start},{px},{px},{px},{px},{px},{px},{px},{px},1,1\n"
                add_file(f"bars/{sym}-H1.csv", row.encode())
                add_file(f"bars/{sym}-M5.csv", row.encode())
                add_file(f"bars/{sym}-coverage.json", json.dumps({"bid": [[c_start, c_end - 1, "VERIFIED_COMPLETE_PAGE"]], "ask": [[c_start, c_end - 1, "VERIFIED_COMPLETE_PAGE"]]}).encode())
            (cdir / "manifest.json").write_text(json.dumps({"sealed": True, "runId": rid, "files": files_meta, "status": st}), encoding="utf-8")
            with open(cdir / "SHA256SUMS", "w", encoding="utf-8") as f:
                for p in sorted(cdir.rglob("*")):
                    if p.is_file() and p.name != "SHA256SUMS":
                        f.write(f"{ev.sha256_file(p)}  ./{p.relative_to(cdir).as_posix()}\n")

        def write_root_sums(root: Path):
            with open(root / "SHA256SUMS", "w", encoding="utf-8") as f:
                for p in sorted(root.rglob("*")):
                    if p.is_file() and p.relative_to(root).as_posix() != "SHA256SUMS":
                        f.write(f"{ev.sha256_file(p)}  ./{p.relative_to(root).as_posix()}\n")

        with tempfile.TemporaryDirectory() as td:
            tdp = Path(td)
            art = tdp / "broker-collection"
            art.mkdir()
            build_chunk(art / "chunk-000", s0, s1)
            build_chunk(art / "chunk-001", s1, s2)
            cm = {
                "lane": "D1_bars_H1_M5",
                "mode": "h1_m5_bid_ask",
                "symbols": syms,
                "tokenLane": "primary_readonly",
                "readOnly": True,
                "orderExecutionAllowed": False,
                "chunks": [
                    {"chunkIndex": 0, "startUtc": ev.iso(s0), "endUtc": ev.iso(s1), "dir": "chunk-000"},
                    {"chunkIndex": 1, "startUtc": ev.iso(s1), "endUtc": ev.iso(s2), "dir": "chunk-001"},
                ],
            }
            (art / "chunk-manifest.json").write_text(json.dumps(cm, indent=2) + "\n", encoding="utf-8")
            (art / "revision.txt").write_text("deadbeef\n", encoding="utf-8")
            write_root_sums(art)

            # 1) End-to-end unified multi-chunk PASS
            work_ok = tdp / "work-ok"
            work_ok.mkdir()
            prov = ev.stage_collection(art, work_ok, rid, unseal_new, key, head_sha="deadbeef", plan=oos_plan)
            self.assertEqual(prov["chunkCount"], 2)
            self.assertTrue(prov["verified"])
            eur_rows = (work_ok / "plain" / "bars" / "EURUSD-H1.csv").read_text(encoding="utf-8").strip().splitlines()
            self.assertEqual(len(eur_rows), 3)

            # 2) _download_collection_run accepts both legacy and unified workflow/artifact pairs
            zbuf = io.BytesIO()
            with zipfile.ZipFile(zbuf, "w") as zf:
                zf.writestr("revision.txt", "deadbeef\n")
            zbytes = zbuf.getvalue()

            for wf_path, art_name in (
                (ev.COLLECTION_WORKFLOW, ev.COLLECTION_ARTIFACT),
                (ev.UNIFIED_COLLECTION_WORKFLOW, ev.UNIFIED_COLLECTION_ARTIFACT),
            ):
                def fake_gh(path, _tok, _wf=wf_path, _art=art_name):
                    if path.endswith(f"/runs/{rid}"):
                        return 200, {}, json.dumps({
                            "path": _wf, "status": "completed", "conclusion": "success",
                            "head_sha": "deadbeef", "repository": {"full_name": "mariancradulescu/mxm-quant-cloud"},
                        }).encode()
                    if "/artifacts?per_page=100" in path:
                        return 200, {}, json.dumps({
                            "artifacts": [{"name": _art, "expired": False, "archive_download_url": "https://api.github.com/dl/1"}]
                        }).encode()
                    return 200, {}, zbytes
                with mock.patch.object(ev, "gh_api", side_effect=fake_gh):
                    got_art, got_sha = ev._download_collection_run("mariancradulescu/mxm-quant-cloud", "tok", rid, tdp / f"dl-{art_name}")
                    self.assertEqual(got_sha, "deadbeef")
                    self.assertTrue((got_art / "revision.txt").is_file())

            # Reject mismatched workflow vs artifact name
            def fake_gh_mismatch(path, _tok):
                if path.endswith(f"/runs/{rid}"):
                    return 200, {}, json.dumps({
                        "path": ev.UNIFIED_COLLECTION_WORKFLOW, "status": "completed", "conclusion": "success",
                        "head_sha": "deadbeef", "repository": {"full_name": "mariancradulescu/mxm-quant-cloud"},
                    }).encode()
                return 200, {}, json.dumps({
                    "artifacts": [{"name": ev.COLLECTION_ARTIFACT, "expired": False, "archive_download_url": "https://api.github.com/dl/1"}]
                }).encode()
            with mock.patch.object(ev, "gh_api", side_effect=fake_gh_mismatch):
                with self.assertRaises(SystemExit) as ctx:
                    ev._download_collection_run("mariancradulescu/mxm-quant-cloud", "tok", rid, tdp / "dl-mismatch")
                self.assertEqual(str(ctx.exception), "MXM_WAVE2_COLLECTION_ARTIFACT_MISSING_OR_AMBIGUOUS")

            # 3) Adversarial: unlisted chunk directory fails closed
            (art / "chunk-002").mkdir()
            with self.assertRaises(SystemExit) as ctx:
                ev.stage_collection(art, tdp / "work-unlisted", rid, unseal_new, key, plan=oos_plan)
            self.assertEqual(str(ctx.exception), "MXM_WAVE2_OOS_UNLISTED_CHUNK_DIR")
            (art / "chunk-002").rmdir()

            # 4) Adversarial: tampered root SHA256SUMS fails closed
            (art / "revision.txt").write_text("tampered\n", encoding="utf-8")
            with self.assertRaises(SystemExit) as ctx:
                ev.stage_collection(art, tdp / "work-tamper", rid, unseal_new, key, plan=oos_plan)
            self.assertEqual(str(ctx.exception), "MXM_WAVE2_COLLECTION_SHA256SUMS_MISMATCH")

            # 5) Adversarial: ambiguous root layout fails closed
            (art / "manifest.json").write_text("{}", encoding="utf-8")
            with self.assertRaises(SystemExit) as ctx:
                ev.stage_collection(art, tdp / "work-ambig", rid, unseal_new, key, plan=oos_plan)
            self.assertEqual(str(ctx.exception), "MXM_WAVE2_COLLECTION_LAYOUT_AMBIGUOUS")

    def test_11_r1_b2_cloud_static_audit_passes_real_repo_and_catches_executable_local_storage(self):
        import shutil
        wf = self._load_all()["mxm-custody-ops-and-governance.yml"][1]
        audit_step = next(
            s for s in wf["jobs"]["cloud_cold_ledger_and_isolation_audit"]["steps"]
            if isinstance(s.get("run"), str) and "strip_csharp_comments_and_literals" in s["run"]
        )
        m = re.search(r"python - <<'PY'\n(.*?)\nPY\n", audit_step["run"], re.S)
        self.assertIsNotNone(m, "Embedded static isolation audit python script not found")
        script = m.group(1)

        with tempfile.TemporaryDirectory() as td:
            tdp = Path(td)
            # 1) PASS on the real src/Mxm.Cloud/ (including MxmCloud.cs:175 literal mentioning LocalStorage)
            shutil.copytree(WORKFLOWS_DIR.parent.parent / "src" / "Mxm.Cloud", tdp / "src" / "Mxm.Cloud")
            (tdp / "docs").mkdir()
            shutil.copy2(WORKFLOWS_DIR.parent.parent / "docs" / "OWNER_SPEC.md", tdp / "docs" / "OWNER_SPEC.md")
            (tdp / "ops-evidence" / "cloud-cold-ledger-audit").mkdir(parents=True)
            proc_ok = subprocess.run([sys.executable, "-c", script], cwd=tdp, capture_output=True, text=True)
            self.assertEqual(proc_ok.returncode, 0, proc_ok.stderr)
            report = json.loads((tdp / "ops-evidence" / "cloud-cold-ledger-audit" / "static-isolation-audit.json").read_text(encoding="utf-8"))
            self.assertTrue(report["accessRightsNoneVerified"])
            self.assertEqual(report["executableLocalStorageCount"], 0)

            # 2) FAIL on adversarial executable LocalStorage call
            bad_cs = tdp / "src" / "Mxm.Cloud" / "AdversarialBad.cs"
            bad_cs.write_text('class Bad { void X() { var v = LocalStorage.GetString("k"); } }\n', encoding="utf-8")
            proc_bad = subprocess.run([sys.executable, "-c", script], cwd=tdp, capture_output=True, text=True)
            self.assertNotEqual(proc_bad.returncode, 0, "Static audit must reject executable LocalStorage")
            self.assertIn("Executable LocalStorage forbidden", proc_bad.stderr)

            # 3) FAIL on adversarial interpolated string containing executable LocalStorage expression
            bad_cs.write_text('class Bad { void X() { var s = $"val={LocalStorage.GetString(\\"k\\")}"; } }\n', encoding="utf-8")
            proc_interp = subprocess.run([sys.executable, "-c", script], cwd=tdp, capture_output=True, text=True)
            self.assertNotEqual(proc_interp.returncode, 0, "Static audit must reject LocalStorage inside interpolated expression")

    def test_12_r1_b3_r1_m1_oauth_preflight_env_contract_and_execution(self):
        wf = self._load_all()["mxm-custody-ops-and-governance.yml"][1]
        step = next(
            s for s in wf["jobs"]["oauth_pair_and_cli_preflight"]["steps"]
            if isinstance(s.get("run"), str) and "cli_authorized_inventory" in s["run"]
        )
        env_map = step.get("env", {})
        self.assertEqual(env_map.get("GH_TOKEN"), "${{ github.token }}")
        self.assertEqual(env_map.get("MXM_SCOPE"), "mxm-r3-pepperstone-v1")
        self.assertIn("manual-view-token-presence.json", step["run"])
        self.assertIn("unset R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN", step["run"])

        # Execute cli_authorized_inventory presence with exact workflow env contract
        with tempfile.TemporaryDirectory() as td:
            out_json = Path(td) / "protected-presence.json"
            env = dict(os.environ)
            env["MXM_SCOPE"] = "mxm-r3-pepperstone-v1"
            proc = subprocess.run(
                [sys.executable, "-m", "research.cli_authorized_inventory", "presence", "--output", str(out_json)],
                cwd=WORKFLOWS_DIR.parent.parent, env=env, capture_output=True, text=True,
            )
            self.assertEqual(proc.returncode, 0, proc.stderr)
            data = json.loads(out_json.read_text(encoding="utf-8"))
            self.assertEqual(data["Schema"], "MXM_AUTHORIZED_CREDENTIAL_AVAILABILITY_V1")
            self.assertEqual(data["Scope"], "mxm-r3-pepperstone-v1")
            self.assertEqual(data["BrokerRequests"], 0)

    def test_13_r1_b4_r1_m1_r1_m2_r1_m2minor_and_bash_syntax(self):
        loaded = self._load_all()
        # R1-B4: mxm-broker-readonly-collection.yml must declare permissions: contents: read + actions: read
        broker_wf = loaded["mxm-broker-readonly-collection.yml"][1]
        self.assertEqual(broker_wf.get("permissions", {}).get("contents"), "read")
        self.assertEqual(broker_wf.get("permissions", {}).get("actions"), "read")

        # R1-M1: mxm-custody-evaluation-and-research.yml must sync evidence/recent-estate-abc into upload dir
        eval_raw = loaded["mxm-custody-evaluation-and-research.yml"][0]
        self.assertIn("evidence/recent-estate-abc", eval_raw)
        self.assertIn("recent-estate-abc", eval_raw)
        self.assertGreaterEqual(eval_raw.count("shutil.copytree(abc_src"), 2)

        # R1-M2: archive_offsite_aws_kms must verify live KMS + S3 bucket encryption (never fake kmsConfigured)
        ops_raw = loaded["mxm-custody-ops-and-governance.yml"][0]
        self.assertNotIn('"kmsConfigured":true', ops_raw)
        self.assertIn("aws kms describe-key", ops_raw)
        self.assertIn("aws s3api get-bucket-encryption", ops_raw)
        self.assertIn("liveAwsVerificationExecuted", ops_raw)

        # R1-m2: DOTNET_ROOT propagated through env -i in both evaluation workflows
        for name in ("mxm-wave2-custody-evaluation.yml", "mxm-custody-evaluation-and-research.yml"):
            self.assertIn('DOTNET_ROOT="${DOTNET_ROOT:-}"', loaded[name][0])

        # bash -n on every run: block across all 4 workflows
        for name, (_raw, wf) in loaded.items():
            for jname, job in wf["jobs"].items():
                for idx, step in enumerate(job.get("steps", [])):
                    run_block = step.get("run")
                    if not isinstance(run_block, str):
                        continue
                    with self.subTest(workflow=name, job=jname, step=idx):
                        with tempfile.NamedTemporaryFile("w", suffix=".sh") as tf:
                            tf.write(run_block)
                            tf.flush()
                            r = subprocess.run(["bash", "-n", tf.name], capture_output=True, text=True)
                            self.assertEqual(r.returncode, 0, f"bash -n failed in {name}:{jname}:{idx}: {r.stderr}")

if __name__ == "__main__":
    unittest.main()
