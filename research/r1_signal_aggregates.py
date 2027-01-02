"""R1 protected custody job: signal-discovery AGGREGATES ONLY (spec quant-r1-custody-aggregates-job-spec.md).

Subcommands: technical | prepare | evaluate | validate | check-tree | diagnostic.
Every failure is an MXM_R1_* code with the spec 7.3 exit code; nothing but codes is ever printed.

W0 uniqueness (AUDITOR m-8) is OPERATIONAL, not technical: the workflow rejects only a re-run of the same run
(github.run_attempt == 1); a second NEW W0 dispatch is not blocked by code. The executor must verify, before and after the
single W0 dispatch, on the list of custody runs, that it is the first and only R1 W0 run (inspection checklist item 1)."""
from __future__ import annotations

import argparse
import gzip
import hashlib
import json
import os
import re
import shutil
import socket
import struct
import subprocess
import sys
import time
from pathlib import Path

from research.r1_signal import acceptance as AC
from research.r1_signal import constants as K
from research.r1_signal import leak_guard as LG
from research.r1_signal import pins as PN
from research.r1_signal import pipeline as PL
from research.r1_signal import prereg as PR
from research.r1_signal.errors import INTERNAL_ERROR, INTERNAL_EXIT, R1Error, fail, internal
from research.r1_signal.loader import Loader, exposure_log

ROOT = Path(__file__).resolve().parent.parent
AGG_REL = "public/r1_signal_aggregates.json"
RECEIPT_REL = "public/r1_receipt.json"
CODE_FILES = ["research/r1_signal_aggregates.py"] + ["research/r1_signal/%s.py" % n for n in (
    "acceptance", "constants", "core_formulas", "engine", "errors", "leak_guard", "loader", "pins", "pipeline", "prereg",
    "rng", "stats", "h9", "wave2_bridge", "a2_disjoint", "a2_walkforward", "catalog", "catalog_signals", "h17", "h22")]
_CODE = re.compile(r"MXM_R1_[A-Z0-9_]+")


def sha256_file(p: Path) -> str:
    return PN.sha256_file(p)


def write_json(p: Path, v) -> None:
    p.parent.mkdir(parents=True, exist_ok=True)
    tmp = p.with_name(p.name + ".tmp")
    tmp.write_bytes(LG.canonical(v))
    os.replace(tmp, p)


def code_version(root: Path = ROOT) -> dict:
    out = {}
    for rel in CODE_FILES:
        p = root / rel
        out[re.sub(r"[^A-Za-z0-9]", "", Path(rel).stem) + "Sha256"] = sha256_file(p) if p.is_file() else ""
    try:
        head = subprocess.run(["git", "-C", str(root), "rev-parse", "HEAD"], stdout=subprocess.PIPE,
                              stderr=subprocess.DEVNULL, text=True).stdout.strip()
    except OSError:
        head = ""
    out["gitHeadCommit"] = head if re.fullmatch(r"[0-9a-f]{40}", head or "") else ""
    return out


def files_digest(cv: dict) -> str:
    return hashlib.sha256("\n".join("%s %s" % kv for kv in sorted(cv.items()) if kv[0] != "gitHeadCommit").encode()).hexdigest()


# ------------------------------------------------------------------------------------------------ technical
def technical() -> int:
    """Secret-free self-check run in the technical job (no data, no prereg needed)."""
    from research.mxm_wave2_custody_eval import ANNUAL_SYMBOLS
    from research.r1_signal.rng import generator
    waves = {}
    for c in K.FINAL_IDS:
        waves[K.WAVE_OF[c]] = waves.get(K.WAVE_OF[c], 0) + 1
    if (len(K.CONFIGS) != 54 or len(set(K.CONFIG_IDS)) != 54 or len(K.CORE_EQUIVALENT_IDS) != 21
            or len(set(K.FINAL_IDS)) != K.BH_M_FINAL or len(K.H9_CONFIGS) != 9 or waves != K.WAVE_COUNTS):
        fail("MXM_R1_CONFIG_INCOHERENT", 10, "constants")
    if sorted(ANNUAL_SYMBOLS) != sorted(K.S1_SYMBOLS) or len(K.SYMBOLS) != 38:
        fail("MXM_R1_PLAN_UNIVERSE_NOT_FIXED", 12, "symbols")
    if set(PN.SUPPLEMENTAL_PINS) != set(K.SUPPLEMENTAL_RUN_IDS) or set(PN.S5_PINS) != set(K.S5_RUN_IDS):
        fail("MXM_R1_PIN_MISMATCH", 11, "pins")
    if (set(PN.SUPPLEMENTAL_PINS) | set(PN.S5_PINS)) & K.EXCLUDED_RUN_IDS:
        fail("MXM_R1_OOS_RUN_FORBIDDEN", 12)
    if generator(K.SEED, 0).next_uint64() != generator(K.SEED, 0).next_uint64():
        fail("MXM_R1_DETERMINISM_FAILED", 18, "rng")
    PN.check_plan(PN.expected_plan())
    print("MXM_R1_TECHNICAL_OK")
    return 0


# ------------------------------------------------------------------------------------------------ prepare
def _wave2_prepare(work: Path, plan: dict) -> None:
    env = dict(os.environ)
    env["MXM_WAVE2_PLAN"] = json.dumps(plan)
    # wave2 decrypt path through the R1 bridge (allows the r1 profile for the S5 warm-up prefix at runtime only)
    p = subprocess.run([sys.executable, "-m", "research.r1_signal.wave2_bridge", "prepare", "--work", str(work)], env=env)
    if p.returncode != 0:
        internal("wave2_prepare")       # download / decrypt / restore failure of our job: never 'data not provided'


def prepare(work: Path, plan: dict, fetch=None, decrypt=None, prereg_kw=None, root: Path = ROOT) -> int:
    """Spec 9 order: fixed plan (12) -> prereg/config (10) -> pins + negative control (11) -> ONLY THEN decrypt."""
    PN.check_plan(plan)
    if plan.get("r1Wave", "W0") not in K.IMPLEMENTED_WAVES:
        internal("wave_not_implemented")    # before any decryption: a job capability limit, never a data verdict
    PR.check(root, **(prereg_kw or {}))
    if fetch is None:
        token = os.environ.get("GH_TOKEN") or ""
        if not token:
            internal("token")
        repo = os.environ.get("GITHUB_REPOSITORY", "mariancradulescu/mxm-quant-cloud")
        heads, arts = PN.fetch_pin_metadata(token, repo)
    else:
        heads, arts = fetch()
    pin_info = PN.verify_pins(heads, arts)
    nc = PN.negative_control(heads, arts)
    (decrypt or _wave2_prepare)(work, plan)
    write_json(Path(work) / "r1-pins.json", {"pins": pin_info, "negativeControl": nc})
    return 0


# ------------------------------------------------------------------------------------------------ evaluate
def assert_no_network() -> None:
    with socket.socket() as s:
        s.settimeout(2)
        if s.connect_ex(("1.1.1.1", 443)) == 0:
            fail("MXM_R1_NETWORK_AVAILABLE_DURING_EVALUATION", 19)


TICK_RECORD = 21                     # research/mxm_wave2_custody_eval.py TICK = struct.Struct("<qiBq"): at_ms first
_TICK_AT = struct.Struct("<q")


def s1_dev_ticks(tick_file: Path, out_file: Path) -> int:
    """AUDITOR m-4 / spec 2.1.1: the S1 custody ticks are filtered by their TIMESTAMP (the first 8 bytes of each 21-byte
    record, read before any value field) BEFORE any tick aggregation: only at < 2025-10-01T00:00Z is copied to the scratch
    file given to both bar builders (parity unchanged: both consume the same Dev-only file). Returns the number of OOS
    TICKS dropped (counted in ticks, not bars). A trailing partial record is copied unchanged so that the aggregator's
    own corruption check still fires (M3)."""
    dropped = 0
    with gzip.open(tick_file, "rb") as g, gzip.open(out_file, "wb", compresslevel=1) as w:
        buf = b""
        while True:
            chunk = g.read(TICK_RECORD * 200_000)
            if not chunk:
                break
            buf += chunk
            n = len(buf) // TICK_RECORD
            block, buf = buf[: n * TICK_RECORD], buf[n * TICK_RECORD:]
            keep = bytearray()
            for off in range(0, len(block), TICK_RECORD):
                if _TICK_AT.unpack_from(block, off)[0] >= K.DEV_UNTIL_MS:
                    dropped += 1
                    continue
                keep += block[off:off + TICK_RECORD]
            w.write(bytes(keep))
        w.write(buf)
    return dropped


def _s1_h1_with_parity(tick_file: Path, scratch: Path, tool: Path) -> tuple[Path, str, int]:
    """S1 H1 bars from custody ticks (same source as #1310) + byte parity against the R0 Core port (D31 gate). The ticks
    are first reduced to the Dev window by timestamp (s1_dev_ticks); returns (h1, parity, oos_ticks_dropped)."""
    from research import r0_feasibility_aggregates as R0
    from research.mxm_wave2_custody_eval import ANNUAL_SYMBOLS, aggregate_ticks
    py_h1, py_m5, cs_h1, cs_m5 = (scratch / n for n in ("s1-h1.csv", "s1-m5.csv", "cs-h1.csv", "cs-m5.csv"))
    dev_ticks = scratch / "s1-dev-ticks.bin.gz"
    oos_ticks = s1_dev_ticks(tick_file, dev_ticks)
    tick_file = dev_ticks
    aggregate_ticks([tick_file], list(ANNUAL_SYMBOLS), py_h1, py_m5)
    R0.run_tool(["parity-csv", "--ticks", str(tick_file), "--symbols", ",".join(ANNUAL_SYMBOLS), "--h1", str(cs_h1),
                 "--m5", str(cs_m5)], scratch, tool)
    same = sha256_file(py_h1) == sha256_file(cs_h1) and sha256_file(py_m5) == sha256_file(cs_m5)
    for p in (py_m5, cs_h1, cs_m5, dev_ticks):
        p.unlink(missing_ok=True)
    if not same:
        internal("barParity")           # our two bar builders disagree: a code failure, not a data verdict
    return py_h1, "IDENTICAL", oos_ticks


def _lines(p: Path):
    with open(p, encoding="utf-8") as f:
        yield from f


def evaluate(work: Path, out_dir: Path, require_isolation: bool = True, tool: Path | None = None) -> int:
    t_start = time.monotonic()
    if require_isolation:
        assert_no_network()
    from research import r0_feasibility_aggregates as R0
    from research.mxm_public_contract_terms import derive_forbidden_values
    from research.mxm_wave2_custody_eval import _load_and_verify_supplemental_manifest, load_warmup_prefix_manifest, safe_rel
    tool = tool or R0.TOOL_DLL
    work, out_dir = Path(work), Path(out_dir)
    plan = json.loads(os.environ.get("MXM_RESEARCH_PLAN") or "{}")
    PN.check_plan(plan)
    meta = PR.check(ROOT)
    pins_p = work / "r1-pins.json"
    pins = json.loads(pins_p.read_text(encoding="utf-8")) if pins_p.is_file() else {}
    if pins.get("negativeControl") != "PASSED":
        fail("MXM_R1_PIN_NEGATIVE_CONTROL_FAILED", 11)
    digests = PN.verify_restored_inputs(work)
    plain = work / "plain"
    sm = _load_and_verify_supplemental_manifest(plain)
    if sm is None:
        internal("supplemental_manifest")
    if sorted(str(r["runId"]) for r in sm["runs"]) != sorted(K.SUPPLEMENTAL_RUN_IDS):
        fail("MXM_R1_PLAN_UNIVERSE_NOT_FIXED", 12, "supplemental")
    wpm = load_warmup_prefix_manifest(plain, list(sm["assembledRoster"]))
    if sorted(str(r.get("runId")) for r in wpm["runs"]) != sorted(K.S5_RUN_IDS):
        fail("MXM_R1_PLAN_UNIVERSE_NOT_FIXED", 12, "s5")
    scratch = work / "r1-scratch"
    scratch.mkdir(parents=True, exist_ok=True)
    try:
        h1, parity, s1_oos_ticks = _s1_h1_with_parity(plain / "annual-ticks.bin.gz", scratch, tool)
        ld = Loader()
        ld.counters["oos_rows_dropped_at_load"] += s1_oos_ticks    # S1: OOS counted in TICKS, dropped before aggregation
        ld.add_lines(_lines(h1), "S1")
        for run in sm["runs"]:
            rdir = plain / safe_rel(run["relDir"])
            for sym in sorted(run["symbols"]):
                ld.add_lines(_lines(rdir / "bars" / (sym + "-H1.csv")), "S2S4", sym)
        for run in wpm["runs"]:
            rdir = plain / safe_rel(run["relDir"])
            for sym in sorted(run["symbols"]):
                ld.add_lines(_lines(rdir / "bars" / (sym + "-H1.csv")), "S5", sym)
        bars = ld.build()
    finally:
        shutil.rmtree(scratch, ignore_errors=True)
    if sorted(bars) != sorted(K.SYMBOLS):
        fail("MXM_R1_PLAN_UNIVERSE_NOT_FIXED", 12, "roster")
    forbidden = []
    for tp in [plain / "shared" / "terms.json", plain / "terms.json"] + [
            plain / safe_rel(r["relDir"]) / "contract_specs.json" for r in sm["runs"]]:
        if tp.is_file():
            forbidden.extend(derive_forbidden_values(json.loads(tp.read_text(encoding="utf-8"))))
    log = exposure_log(meta["preregSha256"], "PRE", ld.counters)
    cv = code_version()
    run_ids = ["49406077996"] + list(K.SUPPLEMENTAL_RUN_IDS) + list(K.S5_RUN_IDS)
    inputs = {
        "S1": {"runIds": ["49406077996"], "branchCommits": [v for _, v in sorted(PN.BRANCH_PINS.items())],
               "filesDigest": digests["S1"]["filesDigest"], "files": digests["S1"]["files"]},
        "S2S4": {"runIds": list(K.SUPPLEMENTAL_RUN_IDS), "artifactIds": [PN.SUPPLEMENTAL_PINS[r][0] for r in K.SUPPLEMENTAL_RUN_IDS],
                 "pinDigests": [PN.SUPPLEMENTAL_PINS[r][1] for r in K.SUPPLEMENTAL_RUN_IDS],
                 "filesDigest": digests["S2S4"]["filesDigest"], "files": digests["S2S4"]["files"]},
        "S5": {"runIds": list(K.S5_RUN_IDS), "artifactIds": [PN.S5_PINS[r][0] for r in K.S5_RUN_IDS],
               "pinDigests": [PN.S5_PINS[r][1] for r in K.S5_RUN_IDS],
               "filesDigest": digests["S5"]["filesDigest"], "files": digests["S5"]["files"]},
    }
    meta_full = dict(meta, gitHeadCommit=cv["gitHeadCommit"], codeFilesDigest=files_digest(cv),
                     inputsDigest=hashlib.sha256(LG.canonical(inputs)).hexdigest(), barParityStatus=parity,
                     pinNegativeControl=pins["negativeControl"], inputsVerified=True, inputRunIds=run_ids)
    code, r1, doc = PL.evaluate_bars(bars, ld.counters, ld.per_symbol, meta_full, forbidden_values=forbidden,
                                     wave=plan.get("r1Wave", "W0"))
    log += exposure_log(meta["preregSha256"], "POST", {k: doc["counters"][k] for k in LG.COUNTER_KEYS},
                        {"exit": code, "runtimeSeconds": int(time.monotonic() - t_start)})
    log_p = work / "r1-exposure.log"
    log_p.write_text("\n".join(log) + "\n", encoding="utf-8")
    if code != 0:
        fail(r1, code)
    try:
        write_json(out_dir / AGG_REL, doc)
        info = LG.guard_document(json.loads((out_dir / AGG_REL).read_text(encoding="utf-8")), forbidden)
        rc = PL.receipt(doc, sha256_file(out_dir / AGG_REL), inputs, cv, sha256_file(log_p), info)
        LG.guard_receipt(rc)
        write_json(out_dir / RECEIPT_REL, rc)
    except BaseException:
        shutil.rmtree(out_dir, ignore_errors=True)
        raise
    return 0


# ------------------------------------------------------------------------------------------------ validate / check-tree
def validate_file(path: Path) -> dict:
    raw = Path(path).read_bytes()
    try:
        doc = json.loads(raw.decode("utf-8"))
    except ValueError:
        fail("MXM_R1_VALIDATION_JSON", 15)
    LG.validate(doc)
    LG.guard_document(doc)
    return doc


def check_tree(tree: Path, prereg_sha: str = K.PREREG_SHA256, config_sha: str = K.CONFIG_SHA256) -> int:
    """Independent repeat of the leak guard + acceptance recomputation; on ANY violation the tree is deleted."""
    tree = Path(tree)
    try:
        if not tree.is_dir():
            fail("MXM_R1_VALIDATION_TREE_MISSING", 15)
        LG.guard_tree(tree)
        rev = (tree / "revision.txt").read_text(encoding="utf-8")
        if not re.fullmatch(r"[0-9a-f]{40}\n?", rev):
            fail("MXM_R1_VALIDATION_REVISION", 15)
        sums = {}
        for ln in (tree / "SHA256SUMS").read_text(encoding="utf-8").splitlines():
            m = re.fullmatch(r"([0-9a-f]{64})  \./(.+)", ln)
            if not m:
                fail("MXM_R1_VALIDATION_SUMS", 15)
            sums[m.group(2)] = m.group(1)
        if set(sums) != LG.TREE_FILES - {"SHA256SUMS"} or any(sha256_file(tree / k) != v for k, v in sums.items()):
            fail("MXM_R1_VALIDATION_SUMS", 15)
        doc = validate_file(tree / AGG_REL)
        rc = json.loads((tree / RECEIPT_REL).read_text(encoding="utf-8"))
        LG.guard_receipt(rc)
        if rev.strip() != doc["provenance"].get("gitHeadCommit") or rev.strip() != (rc.get("codeVersion") or {}).get("gitHeadCommit"):
            fail("MXM_R1_VALIDATION_REVISION", 15)     # AUDITOR m-7: revision.txt bound to the commit that computed the tree
        if (rc["aggregatesSha256"] != sha256_file(tree / AGG_REL) or rc["preregSha256"] != doc["preregSha256"]
                or rc["configSha256"] != doc["configSha256"] or rc["oos_rows_seen"] != doc["counters"]["oos_rows_seen"]
                or rc["s5_targets_evaluated"] != doc["counters"]["s5_targets_evaluated"]
                or rc["configurationsPresent"] != len(K.ALL_CONFIG_IDS) or rc["determinism"] != doc["determinism"]
                or rc["leakGuard"].get("pass") is not True):
            fail("MXM_R1_VALIDATION_RECEIPT_MISMATCH", 15)
        if AC.compute(doc, prereg_sha, config_sha, leak_ok=True) != doc["acceptance"]:
            fail("MXM_R1_VALIDATION_ACCEPTANCE_RECOMPUTE", 15)
        if doc["acceptance"]["pass"] is not True or rc["acceptancePass"] is not True:
            fail("MXM_R1_ACCEPTANCE_FAILED", 5, "tree")
        return 0
    except BaseException:
        shutil.rmtree(tree, ignore_errors=True)
        raise


def diagnostic(codes_dir: Path, status: int, out: Path) -> int:
    """FAILED-DIAGNOSTIC content: MXM_R1_* codes and evaluateStatus only (no data, no shas, no counters)."""
    text = ""
    d = Path(codes_dir)
    if d.is_dir():
        for p in sorted(d.glob("*.txt")):
            text += p.read_text(encoding="utf-8", errors="replace") + "\n"
    codes = []
    for c in _CODE.findall(text):
        if c not in codes:
            codes.append(c)
    out = Path(out)
    out.mkdir(parents=True, exist_ok=True)
    lines = codes[:10] + ["evaluateStatus=%d" % int(status)]
    (out / "codes.txt").write_text("\n".join(lines) + "\n", encoding="utf-8")
    return 0


def _record(codes_dir, code: str) -> None:
    if not codes_dir:
        return
    d = Path(codes_dir)
    d.mkdir(parents=True, exist_ok=True)
    with open(d / "codes.txt", "a", encoding="utf-8") as f:
        f.write(code + "\n")


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(prog="r1_signal_aggregates")
    ap.add_argument("--codes-dir", default=os.environ.get("MXM_R1_CODES_DIR", ""))
    sub = ap.add_subparsers(dest="cmd", required=True)
    sub.add_parser("technical")
    p = sub.add_parser("prepare"); p.add_argument("--work", required=True)
    e = sub.add_parser("evaluate"); e.add_argument("--work", required=True); e.add_argument("--out", required=True)
    v = sub.add_parser("validate"); v.add_argument("--file", required=True)
    c = sub.add_parser("check-tree"); c.add_argument("--dir", required=True)
    d = sub.add_parser("diagnostic"); d.add_argument("--status", type=int, required=True); d.add_argument("--out", required=True)
    a = ap.parse_args(argv)
    try:
        if a.cmd == "technical":
            return technical()
        if a.cmd == "prepare":
            return prepare(Path(a.work), json.loads(os.environ.get("MXM_RESEARCH_PLAN") or "{}"))
        if a.cmd == "evaluate":
            return evaluate(Path(a.work), Path(a.out))
        if a.cmd == "validate":
            validate_file(Path(a.file))
            print("MXM_R1_VALID")
            return 0
        if a.cmd == "check-tree":
            return check_tree(Path(a.dir))
        return diagnostic(Path(a.codes_dir), a.status, Path(a.out))
    except R1Error as ex:
        print(ex.r1_code, file=sys.stderr)
        _record(a.codes_dir, ex.r1_code)
        return ex.exit_code
    except SystemExit as ex:   # upstream custody helpers (MXM_WAVE2_* / MXM_R0_*): OUR job failed -> internal error
        if ex.code in (0, None):
            return 0
        _record(a.codes_dir, INTERNAL_ERROR)
        print(INTERNAL_ERROR + ":upstream", file=sys.stderr)
        return INTERNAL_EXIT
    except BaseException as ex:    # exception / timeout / interrupt: never print data, class name only
        print(INTERNAL_ERROR + ":" + type(ex).__name__, file=sys.stderr)
        _record(a.codes_dir, INTERNAL_ERROR)
        return INTERNAL_EXIT


if __name__ == "__main__":
    sys.exit(main())
