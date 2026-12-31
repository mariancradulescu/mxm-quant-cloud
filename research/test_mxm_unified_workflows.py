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
            "D3b_public_contract_terms",
            "D4_gap_audit",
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
                            "IN_RESUME_RUN_ID": "",
                        }
                    )
                    self.assertEqual(proc.returncode, 0, proc.stderr)
                    plan = json.loads(out.split("plan=", 1)[1].splitlines()[0].strip())
                    self.assertTrue(plan["readOnly"])
                    self.assertFalse(plan["orderExecutionAllowed"])
                    self.assertEqual(plan["chunkCount"], 3)
                    self.assertEqual(plan["tokenLane"], token_lane)
                    self.assertEqual(plan["gapAuditDerivedFromH1M5"], lane == "D4_gap_audit")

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

        # Valid allowlisted registered_python_study (defaults only; non-consumed inputs must be default)
        proc, out = _run_embedded_plan(
            "mxm-custody-evaluation-and-research.yml", "technical", "plan",
            {
                "IN_PROFILE": "registered_python_study",
                "IN_ENGINE": "clean_slate_mhtsr",
                "IN_WINDOW": "annual_2024_2025",
                "IN_RUN_IDS": "",
                "IN_OOS_END": "",
                "IN_STUDY_SCRIPT": "research/owner_evidence_feasibility_priority.py",
            }
        )
        self.assertEqual(proc.returncode, 0, proc.stderr)
        plan = json.loads(out.split("plan=", 1)[1].strip())
        self.assertEqual(plan["studyScript"], "research/owner_evidence_feasibility_priority.py")
        self.assertEqual(plan["executionMode"], "SELF_TEST_AND_CHECK")
        self.assertFalse(plan["economicQualification"])

        # Valid multi-chunk OOS on wave2_custody_eval
        proc, out = _run_embedded_plan(
            "mxm-custody-evaluation-and-research.yml", "technical", "plan",
            {
                "IN_PROFILE": "wave2_custody_eval",
                "IN_ENGINE": "clean_slate_mhtsr",
                "IN_WINDOW": "oos_2025_2026_present",
                "IN_RUN_IDS": "11111111111,22222222222",
                "IN_OOS_END": "2026-06-01",
                "IN_STUDY_SCRIPT": "",
            }
        )
        self.assertEqual(proc.returncode, 0, proc.stderr)
        plan = json.loads(out.split("plan=", 1)[1].strip())
        self.assertEqual(plan["executionMode"], "CUSTODY_EVAL")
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

    def test_14_mc29_contract_schedule_inventory_decoupled_and_d4_explicit(self):
        # CONTRACT_SCHEDULE_INVENTORY must succeed with empty/unused broker inputs
        proc, out = _run_embedded_plan(
            "mxm-broker-readonly-collection.yml", "plan", "plan",
            {
                "IN_LANE": "CONTRACT_SCHEDULE_INVENTORY",
                "IN_SYMBOLS": "",
                "IN_START": "",
                "IN_END": "",
                "IN_MAX_CHUNK_DAYS": "",
                "IN_TOKEN_LANE": "",
                "IN_RESUME_RUN_ID": "",
            }
        )
        self.assertEqual(proc.returncode, 0, proc.stderr)
        plan = json.loads(out.split("plan=", 1)[1].splitlines()[0].strip())
        self.assertEqual(plan["chunkCount"], 0)
        self.assertEqual(plan["symbols"], [])
        self.assertIsNone(plan["tokenLane"])
        self.assertTrue(plan["unusedInputsDecoupled"])

        # CONTRACT_SCHEDULE_INVENTORY rejects resume_from_run_id
        proc, _ = _run_embedded_plan(
            "mxm-broker-readonly-collection.yml", "plan", "plan",
            {
                "IN_LANE": "CONTRACT_SCHEDULE_INVENTORY",
                "IN_SYMBOLS": "",
                "IN_START": "",
                "IN_END": "",
                "IN_MAX_CHUNK_DAYS": "",
                "IN_TOKEN_LANE": "",
                "IN_RESUME_RUN_ID": "12345678",
            }
        )
        self.assertNotEqual(proc.returncode, 0)

        # Invalid resume_from_run_id rejected on D1..D4
        proc, _ = _run_embedded_plan(
            "mxm-broker-readonly-collection.yml", "plan", "plan",
            {
                "IN_LANE": "D4_gap_audit",
                "IN_SYMBOLS": "JPN225-F",
                "IN_START": "2025-10-01T00:00:00Z",
                "IN_END": "2025-11-01T00:00:00Z",
                "IN_MAX_CHUNK_DAYS": "30",
                "IN_TOKEN_LANE": "primary_readonly",
                "IN_RESUME_RUN_ID": "not-a-run-id",
            }
        )
        self.assertNotEqual(proc.returncode, 0)

    def test_15_mc29_resumable_collection_partial_failure_and_resume_skip(self):
        from research import mxm_unified_workflow_helpers as h

        plan = {
            "lane": "D4_gap_audit",
            "mode": "h1_m5_bid_ask",
            "symbols": ["JPN225-F"],
            "tokenLane": "primary_readonly",
            "chunks": [
                {"chunkIndex": 0, "startUtc": "2025-10-01T00:00:00Z", "endUtc": "2025-10-11T00:00:00Z", "startMs": 1, "endMs": 2},
                {"chunkIndex": 1, "startUtc": "2025-10-11T00:00:00Z", "endUtc": "2025-10-21T00:00:00Z", "startMs": 2, "endMs": 3},
                {"chunkIndex": 2, "startUtc": "2025-10-21T00:00:00Z", "endUtc": "2025-10-31T00:00:00Z", "startMs": 3, "endMs": 4},
            ],
        }
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            rec = root / "rec"
            rec.mkdir()
            run1_out = root / "run1"
            called_1 = []

            def fail_on_chunk_1(chunk_plan, _rec, cdir):
                called_1.append(chunk_plan["startMs"])
                if chunk_plan["startMs"] == 2:
                    raise RuntimeError("SIMULATED_TRANSIENT_BROKER_TIMEOUT")
                cdir.mkdir(parents=True, exist_ok=True)
                (cdir / "manifest.json").write_text(json.dumps({"ok": True, "status": {"complete": True}}) + "\n", encoding="utf-8")
                (cdir / "payload.sealed").write_text(f"chunk-{chunk_plan['startMs']}", encoding="utf-8")
                h.write_directory_sha256sums(cdir)

            with self.assertRaises(RuntimeError):
                h.run_resumable_collection(plan, rec, run1_out, chunk_runner=fail_on_chunk_1)

            # try/finally must have written partial chunk-manifest.json, d4-gap-audit-summary.json, and valid SHA256SUMS
            m1 = json.loads((run1_out / "chunk-manifest.json").read_text(encoding="utf-8"))
            self.assertFalse(m1["complete"])
            self.assertEqual(m1["completedChunks"], 1)
            self.assertEqual(m1["failedChunkIndex"], 1)
            self.assertTrue(m1["gapAuditDerivedFromH1M5"])
            d4 = json.loads((run1_out / "d4-gap-audit-summary.json").read_text(encoding="utf-8"))
            self.assertTrue(d4["gapAuditDerivedFromH1M5"])
            self.assertEqual(d4["completedChunks"], 1)
            h.verify_directory_sha256sums(run1_out)

            # Resume into run2: chunk 0 must be skipped, chunks 1 and 2 must execute
            run2_out = root / "run2"
            called_2 = []

            def succeed_all(chunk_plan, _rec, cdir):
                called_2.append(chunk_plan["startMs"])
                cdir.mkdir(parents=True, exist_ok=True)
                (cdir / "manifest.json").write_text(json.dumps({"ok": True, "status": {"complete": True}}) + "\n", encoding="utf-8")
                (cdir / "payload.sealed").write_text(f"chunk-{chunk_plan['startMs']}", encoding="utf-8")
                h.write_directory_sha256sums(cdir)

            m2 = h.run_resumable_collection(plan, rec, run2_out, resume_dir=run1_out, chunk_runner=succeed_all)
            self.assertTrue(m2["complete"])
            self.assertEqual(m2["completedChunks"], 3)
            self.assertEqual(called_2, [2, 3])
            self.assertTrue(m2["chunks"][0]["resumed"])
            self.assertFalse(m2["chunks"][1]["resumed"])
            h.verify_custody_archive(run2_out)

            # Adversarial: tampering with a byte in prior chunk 0 must fail closed on resume
            (run1_out / "chunk-000" / "payload.sealed").write_text("TAMPERED", encoding="utf-8")
            with self.assertRaises(SystemExit) as cm:
                h.run_resumable_collection(plan, rec, root / "run3", resume_dir=run1_out, chunk_runner=succeed_all)
            self.assertIn("MXM_CUSTODY_SHA256_MISMATCH", str(cm.exception))

    def test_16_mc29_custody_eval_per_profile_strict_inputs_and_execution_mode(self):
        non_wave2 = (
            "annual_monetary_book",
            "replay_abc_recent_estate",
            "estimator_benchmark",
            "evidence_frontier",
            "registered_python_study",
        )
        bad_overrides = [
            {"IN_ENGINE": "legacy_paired_symmetric"},
            {"IN_WINDOW": "oos_2025_2026_present", "IN_RUN_IDS": "12345678"},
            {"IN_RUN_IDS": "12345678"},
            {"IN_OOS_END": "2026-06-01"},
        ]
        for profile in non_wave2:
            for ov in bad_overrides:
                env = {
                    "IN_PROFILE": profile,
                    "IN_ENGINE": "clean_slate_mhtsr",
                    "IN_WINDOW": "annual_2024_2025",
                    "IN_RUN_IDS": "",
                    "IN_OOS_END": "",
                    "IN_STUDY_SCRIPT": "research/owner_global_adaptive_evidence_frontier.py" if profile == "registered_python_study" else "",
                }
                env.update(ov)
                with self.subTest(profile=profile, override=ov):
                    proc, _ = _run_embedded_plan("mxm-custody-evaluation-and-research.yml", "technical", "plan", env)
                    self.assertNotEqual(proc.returncode, 0, f"{profile} should reject unsupported input {ov}")

        # Verify evaluate step has zero py_compile no-ops in REGISTERED_PYTHON_STUDY_ALLOWLIST
        wf_text = (WORKFLOWS_DIR / "mxm-custody-evaluation-and-research.yml").read_text(encoding="utf-8")
        eval_section = wf_text.split("Evaluate inside isolated network namespace", 1)[1]
        self.assertNotIn('"py_compile"', eval_section)
        self.assertIn("research.owner_global_adaptive_evidence_frontier", eval_section)
        self.assertIn("research.test_pr1236_1237_ports", eval_section)
        self.assertIn('"ExecutionMode": "SELF_TEST_AND_CHECK"', eval_section)
        self.assertIn('"EconomicQualification": False', eval_section)

    def test_17_mc29_custody_archive_integrity_verify_positive_and_adversarial(self):
        from research import mxm_unified_workflow_helpers as h

        with tempfile.TemporaryDirectory() as td:
            arch = Path(td) / "arch"
            c0 = arch / "chunk-000"
            c0.mkdir(parents=True)
            (c0 / "data.bin").write_bytes(b"sealed-bytes")
            h.write_directory_sha256sums(c0)
            (arch / "chunk-manifest.json").write_text(
                json.dumps({"chunks": [{"dir": "chunk-000"}]}) + "\n", encoding="utf-8"
            )
            h.write_directory_sha256sums(arch)

            receipt = h.verify_custody_archive(arch)
            self.assertEqual(receipt["status"], "VERIFIED")
            self.assertTrue(receipt["manifestVerified"])
            self.assertEqual(receipt["verifiedChunksCount"], 1)

            # Tamper byte -> fail closed
            (c0 / "data.bin").write_bytes(b"tampered")
            with self.assertRaises(SystemExit) as cm:
                h.verify_custody_archive(arch)
            self.assertIn("MXM_CUSTODY_SHA256_MISMATCH", str(cm.exception))

        # Ops workflow gate rejects custody_archive_dir for non-integrity mode and rejects traversal
        proc, _ = _run_embedded_plan(
            "mxm-custody-ops-and-governance.yml", "gate", "validate",
            {"IN_MODE": "archive_offsite_aws_kms", "IN_CUSTODY_ARCHIVE_DIR": "evidence/foo", "IN_CUSTODY_MANIFEST_PATH": ""}
        )
        self.assertNotEqual(proc.returncode, 0)
        proc, _ = _run_embedded_plan(
            "mxm-custody-ops-and-governance.yml", "gate", "validate",
            {"IN_MODE": "custody_integrity_verify", "IN_CUSTODY_ARCHIVE_DIR": "../etc", "IN_CUSTODY_MANIFEST_PATH": ""}
        )
        self.assertNotEqual(proc.returncode, 0)

    def test_18_mc29_runtime_isolation_probe_audit_wired_and_verified(self):
        import shutil
        import zipfile
        from research import mxm_unified_workflow_helpers as h

        wf_text = (WORKFLOWS_DIR / "mxm-custody-ops-and-governance.yml").read_text(encoding="utf-8")
        self.assertIn("research.mxm_unified_workflow_helpers audit-runtime-isolation-probe", wf_text)

        # Clean-checkout deterministic verification (R1-B1): never depend on pre-built bin/ in ROOT
        with tempfile.TemporaryDirectory() as td:
            fake_root = Path(td)
            pdir = fake_root / "research" / "RuntimeIsolationProbe"
            pdir.mkdir(parents=True)
            for fname in ("MxmRuntimeIsolationProbe.cs", "fixture_positive_controls.py"):
                shutil.copy2(ROOT / "research" / "RuntimeIsolationProbe" / fname, pdir / fname)

            # Missing DLL must fail closed
            with self.assertRaises(SystemExit) as cm:
                h.audit_runtime_isolation_probe(fake_root)
            self.assertIn("MXM_RUNTIME_PROBE_DLL_MISSING_OR_EMPTY", str(cm.exception))

            out_bin = pdir / "bin" / "Release" / "net10.0"
            out_bin.mkdir(parents=True)
            # 1-byte dummy DLL / non-ZIP algo must fail closed (R1-B3)
            (out_bin / "RuntimeIsolationProbe.dll").write_bytes(b"X")
            (out_bin / "research.algo").write_bytes(b"Y")
            with self.assertRaises(SystemExit) as cm:
                h.audit_runtime_isolation_probe(fake_root)
            self.assertIn("MXM_RUNTIME_PROBE_DLL_INVALID_PE", str(cm.exception))

            # Valid PE/MZ DLL (>512 bytes) + invalid algo ZIP must fail closed
            (out_bin / "RuntimeIsolationProbe.dll").write_bytes(b"MZ" + b"\x00" * 600)
            with self.assertRaises(SystemExit) as cm:
                h.audit_runtime_isolation_probe(fake_root)
            self.assertIn("MXM_RUNTIME_PROBE_ALGO_INVALID_FORMAT", str(cm.exception))

            # Valid PE/MZ DLL + valid non-empty ZIP .algo must pass
            with zipfile.ZipFile(out_bin / "research.algo", "w") as zf:
                zf.writestr("RuntimeIsolationProbe.dll", b"MZ" + b"\x00" * 600)
            receipt = h.audit_runtime_isolation_probe(fake_root)
            self.assertEqual(receipt["status"], "VERIFIED_COMPILED_LIBRARY")
            self.assertTrue(receipt["probeCompiled"])
            self.assertTrue(receipt["accessRightsNoneVerified"])
            self.assertTrue(receipt["dllPeHeaderVerified"])
            self.assertTrue(receipt["algoFormatVerified"])
            self.assertEqual(receipt["executableLocalStorageCount"], 0)
            self.assertEqual(receipt["tradingApiCallsCount"], 0)
            self.assertEqual(receipt["csFilesScanned"], 1)
            self.assertTrue(receipt["fixturePositiveControlsCompileVerified"])
            self.assertFalse(receipt["executedInCTraderHost"])

    def test_19_mc29_r2_adversarial_witnesses_w1_to_w10(self):
        import shutil
        import zipfile
        from research import mxm_unified_workflow_helpers as h

        plan = {
            "lane": "D1_h1_m5_bid_ask",
            "mode": "h1_m5_bid_ask",
            "symbols": ["JPN225-F"],
            "tokenLane": "primary_readonly",
            "chunks": [
                {"chunkIndex": 0, "startUtc": "2025-10-01T00:00:00Z", "endUtc": "2025-10-11T00:00:00Z", "startMs": 1, "endMs": 2},
            ],
        }

        with tempfile.TemporaryDirectory() as td:
            root = Path(td)

            # W1 & W2: Symlink escape on chunk-000 in verify_custody_archive and _load_resumable_chunks
            outside = root / "outside_chunk"
            outside.mkdir()
            (outside / "data.bin").write_bytes(b"external-secret")
            h.write_directory_sha256sums(outside)

            arch = root / "arch_symlink"
            arch.mkdir()
            os.symlink(outside, arch / "chunk-000")
            (arch / "chunk-manifest.json").write_text(
                json.dumps({"mode": "h1_m5_bid_ask", "symbols": ["JPN225-F"],
                            "chunks": [{"chunkIndex": 0, "startUtc": "2025-10-01T00:00:00Z",
                                        "endUtc": "2025-10-11T00:00:00Z", "dir": "chunk-000"}]}) + "\n",
                encoding="utf-8",
            )
            (arch / "SHA256SUMS").write_text(
                f"{h.sha256_file(arch / 'chunk-manifest.json')}  ./chunk-manifest.json\n",
                encoding="utf-8",
            )
            with self.assertRaises(SystemExit) as cm:
                h.verify_custody_archive(arch)
            self.assertIn("MXM_CUSTODY_SYMLINK_FORBIDDEN", str(cm.exception))

            with self.assertRaises(SystemExit) as cm:
                h._load_resumable_chunks(arch, plan)
            self.assertIn("MXM_CUSTODY_SYMLINK_FORBIDDEN", str(cm.exception))

            # W3: Rogue unhashed file in resumed chunk & missing root SHA256SUMS
            res_dir = root / "resume_rogue"
            c0 = res_dir / "chunk-000"
            c0.mkdir(parents=True)
            (c0 / "data.bin").write_bytes(b"legit")
            h.write_directory_sha256sums(c0)
            (res_dir / "chunk-manifest.json").write_text(
                json.dumps({"mode": "h1_m5_bid_ask", "symbols": ["JPN225-F"],
                            "chunks": [{"chunkIndex": 0, "startUtc": "2025-10-01T00:00:00Z",
                                        "endUtc": "2025-10-11T00:00:00Z", "dir": "chunk-000"}]}) + "\n",
                encoding="utf-8",
            )
            # Missing root SHA256SUMS must fail closed
            with self.assertRaises(SystemExit) as cm:
                h._load_resumable_chunks(res_dir, plan)
            self.assertIn("MXM_CUSTODY_SHA256SUMS_MISSING", str(cm.exception))

            # Write root SHA256SUMS, then inject rogue file into chunk-000 -> must fail closed
            h.write_directory_sha256sums(res_dir)
            (c0 / "rogue_injected.bin").write_bytes(b"rogue")
            with self.assertRaises(SystemExit) as cm:
                h._load_resumable_chunks(res_dir, plan)
            self.assertIn("MXM_CUSTODY_UNHASHED_FILES_PRESENT", str(cm.exception))

            # W5: Corrupted non-list "chunks" in chunk-manifest.json must fail closed
            bad_m = root / "arch_bad_manifest"
            bad_m.mkdir()
            (bad_m / "chunk-manifest.json").write_text(json.dumps({"chunks": "CORRUPTED_NOT_LIST"}) + "\n", encoding="utf-8")
            h.write_directory_sha256sums(bad_m)
            with self.assertRaises(SystemExit) as cm:
                h.verify_custody_archive(bad_m)
            self.assertIn("MXM_CUSTODY_MANIFEST_CHUNKS_INVALID", str(cm.exception))

            # W6 & W7: C# string-comment trick, *Async trading APIs, and secondary *.cs file
            fake_root = root / "probe_repo"
            pdir = fake_root / "research" / "RuntimeIsolationProbe"
            out_bin = pdir / "bin" / "Release" / "net10.0"
            out_bin.mkdir(parents=True)
            shutil.copy2(ROOT / "research" / "RuntimeIsolationProbe" / "fixture_positive_controls.py", pdir / "fixture_positive_controls.py")
            (out_bin / "RuntimeIsolationProbe.dll").write_bytes(b"MZ" + b"\x00" * 600)
            with zipfile.ZipFile(out_bin / "research.algo", "w") as zf:
                zf.writestr("RuntimeIsolationProbe.dll", b"MZ" + b"\x00" * 600)

            # W6: "/*" ... "*/" string trick hiding LocalStorage
            (pdir / "MxmRuntimeIsolationProbe.cs").write_text(
                '[Robot(AccessRights = AccessRights.None)] public class MxmRuntimeIsolationProbe : Robot { '
                'void X() { var a = "/*"; LocalStorage.SetString("k", "v"); var b = "*/"; } }\n',
                encoding="utf-8",
            )
            with self.assertRaises(SystemExit) as cm:
                h.audit_runtime_isolation_probe(fake_root)
            self.assertIn("MXM_RUNTIME_PROBE_LOCAL_STORAGE_FORBIDDEN", str(cm.exception))

            # W7: ExecuteMarketOrderAsync in secondary .cs file
            shutil.copy2(ROOT / "research" / "RuntimeIsolationProbe" / "MxmRuntimeIsolationProbe.cs", pdir / "MxmRuntimeIsolationProbe.cs")
            (pdir / "HiddenHelper.cs").write_text(
                'public class HiddenHelper { void Y() { ExecuteMarketOrderAsync(); } }\n',
                encoding="utf-8",
            )
            with self.assertRaises(SystemExit) as cm:
                h.audit_runtime_isolation_probe(fake_root)
            self.assertIn("MXM_RUNTIME_PROBE_TRADING_API_FORBIDDEN", str(cm.exception))

        # W8: Non-empty study_script rejected on non-registered_python_study profiles
        for profile in ("wave2_custody_eval", "evidence_frontier", "annual_monetary_book"):
            proc, _ = _run_embedded_plan(
                "mxm-custody-evaluation-and-research.yml", "technical", "plan",
                {
                    "IN_PROFILE": profile,
                    "IN_ENGINE": "clean_slate_mhtsr",
                    "IN_WINDOW": "annual_2024_2025",
                    "IN_RUN_IDS": "",
                    "IN_OOS_END": "",
                    "IN_STUDY_SCRIPT": "../../etc/passwd",
                }
            )
            self.assertNotEqual(proc.returncode, 0, f"W8: {profile} must reject study_script")

        # W9: custody_manifest_path without custody_archive_dir rejected in w3 gate
        proc, _ = _run_embedded_plan(
            "mxm-custody-ops-and-governance.yml", "gate", "validate",
            {"IN_MODE": "custody_integrity_verify", "IN_CUSTODY_ARCHIVE_DIR": "", "IN_CUSTODY_MANIFEST_PATH": "evidence/m.json"}
        )
        self.assertNotEqual(proc.returncode, 0, "W9: manifest without archive_dir must fail closed")

        # W10: Whitespace-only resume_from_run_id (w1) and custody_archive_dir (w3) rejected
        proc, _ = _run_embedded_plan(
            "mxm-broker-readonly-collection.yml", "plan", "plan",
            {
                "IN_LANE": "D1_h1_m5_bid_ask",
                "IN_SYMBOLS": "JPN225-F",
                "IN_START": "2025-10-01T00:00:00Z",
                "IN_END": "2025-11-01T00:00:00Z",
                "IN_MAX_CHUNK_DAYS": "30",
                "IN_TOKEN_LANE": "primary_readonly",
                "IN_RESUME_RUN_ID": "   ",
            }
        )
        self.assertNotEqual(proc.returncode, 0, "W10: whitespace-only resume_from_run_id must fail closed")

        proc, _ = _run_embedded_plan(
            "mxm-custody-ops-and-governance.yml", "gate", "validate",
            {"IN_MODE": "custody_integrity_verify", "IN_CUSTODY_ARCHIVE_DIR": "   ", "IN_CUSTODY_MANIFEST_PATH": ""}
        )
        self.assertNotEqual(proc.returncode, 0, "W10: whitespace-only custody_archive_dir must fail closed")


    def test_20_forensic_per_chunk_checkpoint_sigterm_set_resume_and_once_per_session_specs(self):
        import signal
        from research import mxm_unified_workflow_helpers as h

        plan = {
            "lane": "D1_h1_m5_bid_ask",
            "mode": "h1_m5_bid_ask",
            "symbols": ["US500", "SpotCrude", "SpotBrent"],
            "tokenLane": "manual_view_readonly",
            "chunks": [
                {"chunkIndex": 0, "startUtc": "2025-10-01T00:00:00Z", "endUtc": "2025-10-11T00:00:00Z", "startMs": 100, "endMs": 200},
                {"chunkIndex": 1, "startUtc": "2025-10-11T00:00:00Z", "endUtc": "2025-10-21T00:00:00Z", "startMs": 200, "endMs": 300},
                {"chunkIndex": 2, "startUtc": "2025-10-21T00:00:00Z", "endUtc": "2025-10-31T00:00:00Z", "startMs": 300, "endMs": 400},
            ],
        }
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            rec = root / "rec"
            rec.mkdir()

            # 1) Per-chunk checkpoint + once-per-session skipContractSpecs + SIGTERM flush
            run_sig = root / "run_sigterm"
            seen_skip_flags = []
            checkpoint_verified_mid_run = []

            def runner_with_sigterm(chunk_plan, _rec, cdir):
                seen_skip_flags.append((chunk_plan["startMs"], chunk_plan.get("skipContractSpecs")))
                if chunk_plan["startMs"] == 200:
                    # Verify chunk-000 checkpoint (chunk-manifest.json + SHA256SUMS) ALREADY flushed!
                    h.verify_directory_sha256sums(run_sig)
                    mid = json.loads((run_sig / "chunk-manifest.json").read_text(encoding="utf-8"))
                    checkpoint_verified_mid_run.append(mid["completedChunks"])
                    os.kill(os.getpid(), signal.SIGTERM)
                cdir.mkdir(parents=True, exist_ok=True)
                (cdir / "manifest.json").write_text(
                    json.dumps({"sealed": True, "status": {"complete": True, "plan": chunk_plan}}) + "\n",
                    encoding="utf-8",
                )
                (cdir / "payload.sealed").write_text(f"chunk-{chunk_plan['startMs']}", encoding="utf-8")
                h.write_directory_sha256sums(cdir)

            with self.assertRaises(SystemExit) as cm_sig:
                h.run_resumable_collection(plan, rec, run_sig, chunk_runner=runner_with_sigterm)
            self.assertEqual(cm_sig.exception.code, 143)
            self.assertEqual(checkpoint_verified_mid_run, [1])
            # VI.B-1: chunk-000 status does not prove contractSpecs.termsComplete, so chunk-001 must NOT skip specs
            # (previously asserted True, which encoded the defect of marking specs captured unconditionally).
            self.assertEqual(seen_skip_flags, [(100, False), (200, False)])
            h.verify_directory_sha256sums(run_sig)
            m_sig = json.loads((run_sig / "chunk-manifest.json").read_text(encoding="utf-8"))
            self.assertEqual(m_sig["terminatedBySignal"], "SIGTERM")
            self.assertEqual(m_sig["completedChunks"], 1)
            self.assertEqual(m_sig["failedChunkIndex"], 1)

            # 2) Resume with REORDERED symbol list (set comparison!) succeeds and skips chunk 0
            plan_reordered = dict(plan, symbols=["SpotCrude", "SpotBrent", "US500"])
            run_reordered = root / "run_reordered"
            ran_chunks = []

            def succeed_runner(chunk_plan, _rec, cdir):
                ran_chunks.append((chunk_plan["startMs"], chunk_plan.get("skipContractSpecs")))
                cdir.mkdir(parents=True, exist_ok=True)
                # VI.B-1: a successful chunk that collected specs proves termsComplete (faithful fixture).
                specs = {"contractSpecs": {"termsComplete": True}} if not chunk_plan.get("skipContractSpecs") else {}
                (cdir / "manifest.json").write_text(
                    json.dumps({"sealed": True, "status": dict({"complete": True, "plan": chunk_plan}, **specs)}) + "\n",
                    encoding="utf-8",
                )
                (cdir / "payload.sealed").write_text(f"chunk-{chunk_plan['startMs']}", encoding="utf-8")
                h.write_directory_sha256sums(cdir)

            m_re = h.run_resumable_collection(
                plan_reordered, rec, run_reordered, resume_dir=run_sig, chunk_runner=succeed_runner
            )
            self.assertTrue(m_re["complete"])
            self.assertEqual(m_re["completedChunks"], 3)
            # R1-m1: resumed chunk-000 carries no contractSpecs.termsComplete proof -> D3 re-attempted on chunk 200
            self.assertEqual(ran_chunks, [(200, False), (300, True)])

            # 3) Legacy timeout-killed prior artifact WITHOUT root SHA256SUMS or chunk-manifest.json:
            #    validated per-chunk resume recovers verified chunk-000, while tampered chunk fails closed
            legacy_dir = root / "legacy_timeout_artifact"
            legacy_c0 = legacy_dir / "chunk-000"
            legacy_c0.mkdir(parents=True)
            c0_plan = {"mode": "h1_m5_bid_ask", "symbols": ["US500", "SpotCrude", "SpotBrent"],
                       "startMs": 100, "endMs": 200, "readOnly": True}
            (legacy_c0 / "manifest.json").write_text(
                json.dumps({"sealed": True, "status": {"complete": True, "plan": c0_plan}}) + "\n",
                encoding="utf-8",
            )
            (legacy_c0 / "payload.sealed").write_text("verified-chunk-0", encoding="utf-8")
            h.write_directory_sha256sums(legacy_c0)

            resumed_legacy = h._load_resumable_chunks(legacy_dir, plan_reordered)
            self.assertEqual(list(resumed_legacy.keys()), [0])

            # Tampering chunk-000 in legacy recovery MUST still fail closed
            (legacy_c0 / "payload.sealed").write_text("TAMPERED", encoding="utf-8")
            with self.assertRaises(SystemExit) as cm_tamp:
                h._load_resumable_chunks(legacy_dir, plan_reordered)
            self.assertIn("MXM_CUSTODY_SHA256_MISMATCH", str(cm_tamp.exception))


    def _r2_plan(self, n=2):
        return {
            "lane": "D1_h1_m5_bid_ask",
            "mode": "h1_m5_bid_ask",
            "symbols": ["EURUSD", "XAUUSD"],
            "tokenLane": "manual_view_readonly",
            "chunks": [
                {"chunkIndex": i, "startUtc": f"2025-10-{1 + 10 * i:02d}T00:00:00Z",
                 "endUtc": f"2025-10-{11 + 10 * i:02d}T00:00:00Z", "startMs": 100 * (i + 1), "endMs": 100 * (i + 2)}
                for i in range(n)
            ],
        }

    @staticmethod
    def _r2_write_chunk(h, cdir, chunk_plan, status):
        cdir.mkdir(parents=True, exist_ok=True)
        st = dict(status, plan=chunk_plan)
        (cdir / "manifest.json").write_text(json.dumps({"sealed": True, "status": st}) + "\n", encoding="utf-8")
        (cdir / "payload.sealed").write_text(f"chunk-{chunk_plan['startMs']}", encoding="utf-8")
        h.write_directory_sha256sums(cdir)

    def test_21_r2_w2f_partial_symbol_failure_not_complete_and_not_skipped_on_resume(self):
        from research import mxm_unified_workflow_helpers as h
        plan = self._r2_plan(2)
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            rec = root / "rec"
            rec.mkdir()

            def partial_on_chunk0(chunk_plan, _rec, cdir):
                if chunk_plan["startMs"] == 100:
                    status = {"complete": False, "partialSymbolFailure": True,
                              "failedSymbols": ["XAUUSD"], "completedSymbols": ["EURUSD"]}
                else:
                    status = {"complete": True}
                self._r2_write_chunk(h, cdir, chunk_plan, status)

            run1 = root / "run1"
            m1 = h.run_resumable_collection(plan, rec, run1, chunk_runner=partial_on_chunk0)
            self.assertFalse(m1["complete"])
            self.assertEqual(m1["incompleteChunks"], [0])
            self.assertEqual(m1["failedSymbols"], ["XAUUSD"])
            self.assertEqual(m1["completedChunks"], 1)
            self.assertFalse(m1["chunks"][0]["complete"])
            self.assertTrue(m1["chunks"][0]["partialSymbolFailure"])
            disk = json.loads((run1 / "chunk-manifest.json").read_text(encoding="utf-8"))
            self.assertIs(disk["complete"], False)
            self.assertEqual(disk["incompleteChunks"], [0])
            self.assertEqual(disk["failedSymbols"], ["XAUUSD"])
            # chunk stays sealed and the whole artifact verifies
            h.verify_directory_sha256sums(run1 / "chunk-000")
            h.verify_directory_sha256sums(run1)

            # resume: partial chunk-000 is NOT accepted, only complete chunk-001 is
            self.assertEqual(list(h._load_resumable_chunks(run1, plan).keys()), [1])
            ran = []

            def succeed(chunk_plan, _rec, cdir):
                ran.append(chunk_plan["startMs"])
                self._r2_write_chunk(h, cdir, chunk_plan, {"complete": True})

            m2 = h.run_resumable_collection(plan, rec, root / "run2", resume_dir=run1, chunk_runner=succeed)
            self.assertEqual(ran, [100])
            self.assertTrue(m2["complete"])
            self.assertEqual(m2["incompleteChunks"], [])

            # CLI exit code is non-zero on partial failure (real main() path)
            import contextlib, io
            from unittest import mock
            with mock.patch.dict(os.environ, {"MXM_UNIFIED_PLAN": json.dumps(plan)}),                  mock.patch.object(h, "run_resumable_collection", return_value=m1),                  contextlib.redirect_stdout(io.StringIO()), contextlib.redirect_stderr(io.StringIO()) as err:
                rc = h.main(["run-resumable-collection", "--recipient", str(rec), "--out", str(root / "run3")])
            self.assertNotEqual(rc, 0)
            self.assertIn("MXM_COLLECTION_INCOMPLETE:incompleteChunks=0;failedSymbols=XAUUSD", err.getvalue())

    def test_22_r2_w1d_resume_terms_complete_gates_d3_skip(self):
        from research import mxm_unified_workflow_helpers as h
        plan = self._r2_plan(2)
        for terms_cs, expect_skip in (
            (None, False),
            ({"termsComplete": False, "termsStatus": "TERMS_INCOMPLETE"}, False),
            ({"skipped": True, "reason": "CAPTURED_ONCE_PER_SESSION"}, False),
            ({"termsComplete": "true"}, False),
            ({"termsComplete": True, "termsStatus": "TERMS_CAPTURED"}, True),
        ):
            with self.subTest(terms_cs=terms_cs), tempfile.TemporaryDirectory() as td:
                root = Path(td)
                rec = root / "rec"
                rec.mkdir()

                def first(chunk_plan, _rec, cdir):
                    if chunk_plan["startMs"] == 200:
                        raise RuntimeError("SIMULATED_TIMEOUT")
                    st = {"complete": True}
                    if terms_cs is not None:
                        st["contractSpecs"] = terms_cs
                    self._r2_write_chunk(h, cdir, chunk_plan, st)

                run1 = root / "run1"
                with self.assertRaises(RuntimeError):
                    h.run_resumable_collection(plan, rec, run1, chunk_runner=first)
                flags = []

                def second(chunk_plan, _rec, cdir):
                    flags.append(chunk_plan["skipContractSpecs"])
                    self._r2_write_chunk(h, cdir, chunk_plan, {"complete": True})

                m = h.run_resumable_collection(plan, rec, root / "run2", resume_dir=run1, chunk_runner=second)
                self.assertTrue(m["complete"])
                self.assertEqual(flags, [expect_skip])

    def test_23_r2_m2_allowlist_terms_status_and_atomic_checkpoint(self):
        from research import mxm_wave2_custody_eval as ev
        from research import mxm_unified_workflow_helpers as h
        for bad in ("TERMS_INCOMPLETE", "TERMS_UNAVAILABLE_AT_CAPTURE", "TERMS_CORRUPTED", "", "terms_captured", 0, False):
            with self.subTest(bad=bad):
                with self.assertRaises(SystemExit) as cm:
                    ev.normalize_collector_specs({"termsStatus": bad, "termsComplete": True,
                                                  "account": {"depositAsset": "EUR"}})
                self.assertIn("MXM_WAVE2_TERMS_NOT_VERIFIED", str(cm.exception))
        # TERMS_CAPTURED passes the status gate (fails later only on other missing fields, not on status)
        try:
            ev.normalize_collector_specs({"termsStatus": "TERMS_CAPTURED", "termsComplete": True,
                                          "account": {"depositAsset": "EUR"}})
        except SystemExit as e:
            self.assertNotIn("MXM_WAVE2_TERMS_NOT_VERIFIED", str(e))

        from unittest import mock
        with tempfile.TemporaryDirectory() as td:
            out = Path(td)
            plan = self._r2_plan(1)
            manifest = {"plannedChunks": 1, "completedChunks": 0, "complete": False, "chunks": []}
            h._write_collection_checkpoint(out, manifest, plan)
            before = (out / "chunk-manifest.json").read_bytes()
            sums_before = (out / "SHA256SUMS").read_bytes()
            calls = []
            real_replace = os.replace

            def boom(src, dst):
                calls.append((Path(src).parent == Path(dst).parent, Path(dst).name))
                raise OSError("SIMULATED_CRASH_BEFORE_RENAME")

            manifest2 = dict(manifest, completedChunks=1, complete=True)
            with mock.patch.object(h.os, "replace", side_effect=boom):
                with self.assertRaises(OSError):
                    h._write_collection_checkpoint(out, manifest2, plan)
            self.assertEqual(calls, [(True, "chunk-manifest.json")])
            # crash before rename: prior checkpoint intact, no temp debris, still verifies
            self.assertEqual((out / "chunk-manifest.json").read_bytes(), before)
            self.assertEqual((out / "SHA256SUMS").read_bytes(), sums_before)
            self.assertEqual(sorted(p.name for p in out.iterdir()), ["SHA256SUMS", "chunk-manifest.json"])
            h.verify_directory_sha256sums(out)
            self.assertIs(os.replace, real_replace)
            seen = []
            with mock.patch.object(h.os, "replace", side_effect=lambda a, b: (seen.append(Path(b).name), real_replace(a, b))):
                h._write_collection_checkpoint(out, manifest2, plan)
            self.assertEqual(seen, ["chunk-manifest.json", "SHA256SUMS"])
            h.verify_directory_sha256sums(out)

    def test_vib1_contract_specs_not_marked_captured_when_terms_incomplete(self):
        from research import mxm_unified_workflow_helpers as h
        plan = self._r2_plan(3)
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            rec = root / "rec"
            rec.mkdir()
            skips = []

            def runner(chunk_plan, _rec, cdir):
                skips.append(chunk_plan["skipContractSpecs"])
                terms = chunk_plan["startMs"] == 200  # chunk 0 incomplete specs, chunk 1 complete
                self._r2_write_chunk(h, cdir, chunk_plan,
                                     {"complete": True, "contractSpecs": {"termsComplete": terms}})

            h.run_resumable_collection(plan, rec, root / "run", chunk_runner=runner)
            # chunk 1 must NOT skip specs after chunk 0 captured incomplete terms; chunk 2 may skip.
            self.assertEqual(skips, [False, False, True])

    def test_vib2_completed_chunks_excludes_incomplete_fresh_chunk_on_resume(self):
        from research import mxm_unified_workflow_helpers as h
        plan = self._r2_plan(2)
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            rec = root / "rec"
            rec.mkdir()

            def run1_runner(chunk_plan, _rec, cdir):
                status = {"complete": chunk_plan["startMs"] == 200}
                self._r2_write_chunk(h, cdir, chunk_plan, status)

            run1 = root / "run1"
            h.run_resumable_collection(plan, rec, run1, chunk_runner=run1_runner)

            def still_partial(chunk_plan, _rec, cdir):
                self._r2_write_chunk(h, cdir, chunk_plan, {"complete": False, "failedSymbols": ["XAUUSD"]})

            m2 = h.run_resumable_collection(plan, rec, root / "run2", resume_dir=run1, chunk_runner=still_partial)
            self.assertEqual(m2["incompleteChunks"], [0])
            self.assertEqual(m2["completedChunks"], 1)
            self.assertFalse(m2["complete"])
            disk = json.loads((root / "run2" / "chunk-manifest.json").read_text(encoding="utf-8"))
            self.assertEqual(disk["completedChunks"], 1)


if __name__ == "__main__":
    unittest.main()
