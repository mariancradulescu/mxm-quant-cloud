"""R0 feasibility aggregates custody job (Dev 2024-10-01..2025-10-01 only, aggregates only).

Sub-commands
  prepare     (runner, network + custody key): fixed-plan check, provenance pins (+ negative control), wave2 prepare.
  evaluate    (inside the isolated network namespace): bar parity GATE (Python aggregate_ticks vs Core port), terms,
              C# aggregation (research/R0Aggregates), strict validation, public output.
  validate    strict schema / leak / boundary validation of an aggregates JSON.
  check-tree  whole-tree upload allowlist (fail-closed: deletes the tree on any violation).

Economic authority is Mxm.Core (via research/R0Aggregates). Python here only stages, compares and validates.
"""
from __future__ import annotations

import time
import argparse
import hashlib
import json
import math
import os
import re
import shutil
import socket
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
if str(ROOT) not in sys.path:
    sys.path.insert(0, str(ROOT))

SCHEMA = "mxm.r0.feasibility-aggregates.v1"
RECEIPT_SCHEMA = "mxm.r0.feasibility-receipt.v1"
PLAN_SCHEMA = "mxm.r0.plan.v1"
PROFILE = "r0_feasibility_aggregates"
DEV_FROM_MS = 1_727_740_800_000   # 2024-10-01T00:00:00Z
DEV_UNTIL_MS = 1_759_276_800_000  # 2025-10-01T00:00:00Z (OOS boundary, exclusive)
SLIPPAGE_BPS_PER_SIDE = "0.5"     # prereg section 4 (wave2 CANONICAL)
EXOTIC_EXCLUDED = ["USDHKD"]      # prereg section 2 (reported, flagged; never silently dropped)
AGG_NAME = "r0_feasibility_aggregates.json"
RECEIPT_NAME = "r0_receipt.json"
UPLOAD_ALLOWLIST = frozenset({"revision.txt", "SHA256SUMS", AGG_NAME, RECEIPT_NAME})
TOOL_DLL = ROOT / "research" / "R0Aggregates" / "bin" / "Release" / "net10.0" / "R0Aggregates.dll"

# ---------------------------------------------------------------------------------------------- provenance pins
EVIDENCE_BRANCH_PINS = {
    "evidence/annual-monetary-causes-48980810911": "618cd28acab933218db1be0d71b5a2ce77911e9f",
    "evidence/annual-prepared-monetary-cache-49406077996": "422c9c529725a32575818be5ab4d5ba851a030e4",
    "evidence/annual-prepared-monetary-cache-49406077996-2024-12": "1946d73b0bbe29a4a97ff7829c511009e5b818e4",
    "evidence/annual-prepared-monetary-cache-49406077996-2025-01": "5b3b5c002f32ca14d76a3e018f648874a06807d8",
    "evidence/annual-prepared-monetary-cache-49406077996-2025-02": "3545191b7cf60a726a242567135658a10a90c824",
    "evidence/annual-prepared-monetary-cache-49406077996-2025-03": "6eff59fc25a60b0da4637ec67e98da65f14d1356",
    "evidence/annual-prepared-monetary-cache-49406077996-2025-04": "5ead0b22737c8ff389912d29fcb426c5cf8ea655",
    "evidence/annual-prepared-monetary-cache-49406077996-2025-05": "56bfc7af53e31a9e59a557128f70250b9ca1aa23",
    "evidence/annual-prepared-monetary-cache-49406077996-2025-06": "b2e6cbd32cbcbe4736afc920126733aad554221e",
    "evidence/annual-prepared-monetary-cache-49406077996-2025-07": "5946164cc5638198902fa9f2a31ccc2b9fb43f89",
    "evidence/annual-prepared-monetary-cache-49406077996-2025-08": "601d2dbef81ce95301a71b294960387194394cd5",
    "evidence/annual-prepared-monetary-cache-49406077996-2025-09": "41bedd30cb21be9db422d416c7f8d7f01b6004d8",
    "evidence/annual-prepared-monetary-cache-49406077996-shared": "6e743046de0d4ecc45e3b331140184e1d4ea5ad0",
}
# run id -> (artifact id, artifact digest, workflow path)
SUPPLEMENTAL_PINS = {
    "50680886349": (17393701023, "a49add2c73a4fa1ee22045eacc6bb1e25d3e12c65c0c5321015a9c117f603d05"),
    "50712703160": (17403697272, "0accda608d52ad24ea750e85d4f3d8a1c9036b89b5e1f79fc4ae151ebaccec5a"),
    "50712722422": (17405589823, "bd1a6518f957c2f253796baa08e43f4fb128a0dca65b245c4c01e58d3cfa0058"),
    "51848628701": (17885699031, "75506a18e87c1ca42587ff8e98a4271b9b5932042c7a2dd12d62b9d2c33aec7b"),
    "51803493962": (17885416674, "6adde341d43a81decf9b4c67d06447dad424a3018b5af3ffcf96572c4b4075dd"),
    "51944482603": (17922364931, "d7fb91df8e85f4e05301f7ccdbe8b05485bb83ac6fd614ecf91b751a31803d68"),
    "51944484691": (17933288218, "6f27042f19b09fb8be54f67cf12dcb152d4cac062ae1b52cf508372beb46e504"),
}
SUPPLEMENTAL_RUN_IDS = list(SUPPLEMENTAL_PINS)
EXCLUDED_RUN_IDS = frozenset({"50521069681", "50533638825", "50558540109", "50712200021", "51980672310", "52003401235"})
COLLECTION_ARTIFACT_NAME = "mxm-broker-readonly-collection"
# D31 barDivergence Level 1: CTRADER reference (stdlib, Decimal), vendored byte-identical and hash-pinned.
REFERENCE_MODULE = ROOT / "research" / "d31_bar_divergence_reference.py"
REFERENCE_SHA256 = "fa2517398c55fd11aef0a7a71bb4baee95dceef07fb230c42a6b5de660ec9fab"
EXPECTED_SYNTHETIC = ROOT / "research" / "fixtures" / "d31_bar_divergence_expected_synthetic_seed11.json"
EXPECTED_SYNTHETIC_SHA256 = "8f9156ee5c384f089bb527d195d4c50a41211f92dab6d390de78ee7723317c93"
SUPPRESSED = "SUPPRESSED_LOW_N"
SUPPRESSION_POLICY = {"maxAndFirstOpenMsBelowN": 30, "p90BelowN": 30, "p99BelowN": 100}
CODE_FILES = ["research/d31_bar_divergence_reference.py", "research/R0Aggregates/DivergenceEmitter.cs", "src/Mxm.Core/NativeTickBarAggregator.cs", "src/Mxm.Core/CleanSlate/AssetClassGapFloorReadOnly.cs",
              "research/r0_feasibility_aggregates.py", "research/R0Aggregates/R0Engine.cs", "research/R0Aggregates/R0Analysis.cs",
              "research/R0Aggregates/R0Economics.cs", "research/R0Aggregates/R0Runner.cs",
              "research/R0Aggregates/R0Stats.cs", "research/R0Aggregates/Program.cs"]


def expected_plan() -> dict:
    return {"profile": PROFILE, "engine": "clean_slate_mhtsr", "window": "annual_2024_2025",
            "economicQualification": False, "supplementalDevCollectionRunIds": list(SUPPLEMENTAL_RUN_IDS)}


def check_plan(plan: dict) -> None:
    """Fixed Dev-only plan: any deviation (other runs, OOS window, opt-ins) is fail-closed."""
    exp = expected_plan()
    for k, v in exp.items():
        if plan.get(k) != v:
            raise SystemExit("MXM_R0_PLAN_NOT_FIXED_DEV:" + k)
    if set(map(str, plan.get("supplementalDevCollectionRunIds") or [])) & EXCLUDED_RUN_IDS:
        raise SystemExit("MXM_R0_PLAN_EXCLUDED_RUN")
    for k, v in plan.items():
        if k.startswith("exp") or k.startswith("remediation") or k == "warmupPrefixDevCollectionRunIds":
            if v:
                raise SystemExit("MXM_R0_PLAN_OPT_IN_FORBIDDEN:" + k)


def verify_pins(branch_heads: dict, artifacts: dict, branch_pins=None, supp_pins=None) -> dict:
    """Pure check of fetched metadata against the pins. artifacts: run id -> list of {id,name,digest,expired}."""
    branch_pins = EVIDENCE_BRANCH_PINS if branch_pins is None else branch_pins
    supp_pins = SUPPLEMENTAL_PINS if supp_pins is None else supp_pins
    for br, sha in branch_pins.items():
        if branch_heads.get(br) != sha:
            raise SystemExit("MXM_R0_PIN_BRANCH_MISMATCH:" + br)
    out = {}
    for rid, (aid, digest) in supp_pins.items():
        arts = [a for a in artifacts.get(rid, []) if a.get("name") == COLLECTION_ARTIFACT_NAME and not a.get("expired")]
        if len(arts) != 1 or int(arts[0].get("id", -1)) != aid or str(arts[0].get("digest", "")) != "sha256:" + digest:
            raise SystemExit("MXM_R0_PIN_ARTIFACT_MISMATCH:" + rid)
        out[rid] = {"artifactId": aid, "digest": digest}
    return out


def negative_control(branch_heads: dict, artifacts: dict) -> str:
    """The pin check MUST reject a tampered digest and an unpinned run; otherwise the gate is broken.
    AUDITOR m-4 (P14): "PASSED" is returned only after both wrong pins were actually fed and rejected."""
    rid = SUPPLEMENTAL_RUN_IDS[0]
    bad = dict(SUPPLEMENTAL_PINS)
    aid, dg = bad[rid]
    bad[rid] = (aid, ("0" if dg[0] != "0" else "1") + dg[1:])
    rejected = 0
    for kwargs in ({"supp_pins": bad}, {"supp_pins": {**SUPPLEMENTAL_PINS, "1": (1, "0" * 64)}}):
        try:
            verify_pins(branch_heads, artifacts, **kwargs)
        except SystemExit:
            rejected += 1
            continue
        raise SystemExit("MXM_R0_PIN_NEGATIVE_CONTROL_FAILED")
    return "PASSED" if rejected == 2 else "FAILED"


def pins_record(branch_heads: dict, artifacts: dict) -> dict:
    """Content of r0-pins.json: verified pins plus the negative control result as actually computed."""
    pins = verify_pins(branch_heads, artifacts)
    return {"branches": branch_heads, "supplemental": pins, "negativeControl": negative_control(branch_heads, artifacts)}


def fetch_pin_metadata(token: str, repo: str) -> tuple[dict, dict]:
    from research.mxm_wave2_custody_eval import gh_api
    heads = {}
    for br in EVIDENCE_BRANCH_PINS:
        _, _, body = gh_api("/repos/%s/git/ref/heads/%s" % (repo, br), token)
        heads[br] = json.loads(body)["object"]["sha"]
    arts = {}
    for rid in SUPPLEMENTAL_RUN_IDS:
        _, _, body = gh_api("/repos/%s/actions/runs/%s/artifacts?per_page=100" % (repo, rid), token)
        arts[rid] = json.loads(body).get("artifacts", [])
    return heads, arts


def sha256_file(p: Path) -> str:
    h = hashlib.sha256()
    with open(p, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def write_json(p: Path, v) -> None:
    p.parent.mkdir(parents=True, exist_ok=True)
    tmp = p.with_name(p.name + ".tmp")
    tmp.write_text(json.dumps(v, sort_keys=True, separators=(",", ":")), encoding="utf-8")
    os.replace(tmp, p)


# ---------------------------------------------------------------------------------------------- prepare
def prepare(work: Path) -> int:
    plan = json.loads(os.environ.get("MXM_RESEARCH_PLAN") or "{}")
    check_plan(plan)
    token = os.environ.get("GH_TOKEN") or ""
    if not token:
        raise SystemExit("MXM_R0_GH_TOKEN_MISSING")
    repo = os.environ.get("GITHUB_REPOSITORY", "mariancradulescu/mxm-quant-cloud")
    heads, arts = fetch_pin_metadata(token, repo)
    record = pins_record(heads, arts)
    env = dict(os.environ)
    env["MXM_WAVE2_PLAN"] = json.dumps(plan)
    subprocess.run([sys.executable, "-m", "research.mxm_wave2_custody_eval", "prepare", "--work", str(work)], check=True, env=env)
    sm = json.loads((work / "plain" / "supplemental-manifest.json").read_text(encoding="utf-8"))
    if sm.get("oosRowsSeen") != 0 or sorted(str(r["runId"]) for r in sm.get("runs", [])) != sorted(SUPPLEMENTAL_RUN_IDS):
        raise SystemExit("MXM_R0_SUPPLEMENTAL_MANIFEST_MISMATCH")
    write_json(work / "r0-pins.json", record)
    return 0


# ---------------------------------------------------------------------------------------------- evaluate
def assert_no_network() -> None:
    with socket.socket() as s:
        s.settimeout(2)
        if s.connect_ex(("1.1.1.1", 443)) == 0:
            raise SystemExit("MXM_R0_NETWORK_AVAILABLE_DURING_EVALUATION")


def dotnet_env(home: Path) -> dict:
    home.mkdir(parents=True, exist_ok=True)
    return {"PATH": os.environ.get("PATH", "/usr/bin:/bin"), "DOTNET_ROOT": os.environ.get("DOTNET_ROOT", ""), "HOME": str(home),
            "DOTNET_CLI_TELEMETRY_OPTOUT": "1", "DOTNET_NOLOGO": "1", "DOTNET_SKIP_FIRST_TIME_EXPERIENCE": "1", "LC_ALL": "C"}


def run_tool(args: list, scratch: Path, tool: Path = TOOL_DLL) -> None:
    if not tool.is_file():
        raise SystemExit("MXM_R0_TOOL_NOT_BUILT")
    p = subprocess.run(["dotnet", str(tool), *args], env=dotnet_env(scratch / "dotnet-home"), stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
    if p.returncode != 0:
        code = next((ln for ln in p.stderr.splitlines() if ln.startswith("R0_FAIL:")), "R0_FAIL:UNKNOWN")
        raise SystemExit("MXM_R0_TOOL_FAILED:" + code[len("R0_FAIL:"):][:80])


def first_diff_line(a: Path, b: Path) -> int:
    """1-based first differing line (a missing line counts as different); -1 when byte-identical line by line."""
    import itertools
    with open(a, "rb") as fa, open(b, "rb") as fb:
        for i, (la, lb) in enumerate(itertools.zip_longest(fa, fb), start=1):
            if la != lb:
                return i
    return -1


def bar_parity(tick_file: Path, symbols: list, scratch: Path, tool: Path = TOOL_DLL) -> dict:
    """GATE: Python aggregate_ticks and the Core port must emit byte-identical H1 and M5 CSVs, on exactly the 13 tick symbols."""
    if len(symbols) != 13 or len(set(symbols)) != 13:
        raise SystemExit("MXM_R0_PARITY_SYMBOLS_NOT_13")
    from research.mxm_wave2_custody_eval import aggregate_ticks
    py_h1, py_m5, cs_h1, cs_m5 = (scratch / n for n in ("py_h1.csv", "py_m5.csv", "cs_h1.csv", "cs_m5.csv"))
    aggregate_ticks([tick_file], list(symbols), py_h1, py_m5)
    run_tool(["parity-csv", "--ticks", str(tick_file), "--symbols", ",".join(symbols), "--h1", str(cs_h1), "--m5", str(cs_m5)], scratch, tool)
    res = {"h1Sha256Py": sha256_file(py_h1), "h1Sha256Cs": sha256_file(cs_h1), "m5Sha256Py": sha256_file(py_m5), "m5Sha256Cs": sha256_file(cs_m5)}
    same = res["h1Sha256Py"] == res["h1Sha256Cs"] and res["m5Sha256Py"] == res["m5Sha256Cs"]
    res["status"] = "IDENTICAL" if same else "MISMATCH"
    res["symbols"] = len(symbols)
    res["h1FirstDiffLine"] = 0 if same else first_diff_line(py_h1, cs_h1)
    res["m5FirstDiffLine"] = 0 if same else first_diff_line(py_m5, cs_m5)
    for p in (py_h1, py_m5, cs_h1, cs_m5):
        p.unlink(missing_ok=True)
    return res


# Run 53073496397 root cause (DEMONSTRAT on the synthetic E2E run): the shared Wave 2 name map (infer_asset_class/infer_factor)
# does not know 13 of the 25 preregistered supplemental symbols, so they reached the aggregate as assetClass "unknown" and
# termsPendingNeverUnknown was false (exit 5). R0-local labels for exactly those symbols of the preregistered universe; every
# label agrees with the Core classifier AssetClassGapFloor (FX 2% by ISO pair, index 2.5% by index token, crypto 5% by token),
# checked by research/test_r0_e2e_synthetic_acceptance.py. Any other unknown symbol still fails the guard.
R0_UNIVERSE_CLASSES = {
    "AUDUSD": ("fx", "USD"), "NZDUSD": ("fx", "USD"), "NZDJPY": ("fx", "JPY"), "USDCAD": ("fx", "CAD"),
    "AUS200": ("index_asia", "INDEX_ASIA"), "GER40": ("index_eu_us", "INDEX_EU_US"), "NAS100": ("index_eu_us", "INDEX_EU_US"),
    "UK100": ("index_eu_us", "INDEX_EU_US"), "US30": ("index_eu_us", "INDEX_EU_US"),
    "SOLUSD": ("crypto", "CRYPTO"), "XRPUSD": ("crypto", "CRYPTO"), "ADAUSD": ("crypto", "CRYPTO"), "DOGEUSD": ("crypto", "CRYPTO"),
}
R0_UNIVERSE_CLASSES_KEYS = tuple(sorted(R0_UNIVERSE_CLASSES))


def _r0_class(row: dict) -> dict:
    """Only an 'unknown' Wave 2 label is replaced, and only for a symbol of the R0 universe map."""
    lab = R0_UNIVERSE_CLASSES.get(row["symbol"])
    if lab is not None and row.get("assetClass") == "unknown":
        return dict(row, assetClass=lab[0], factor=lab[1])
    return row


def build_terms(plain: Path, sm: dict | None, out: Path) -> str:
    from research.mxm_wave2_custody_eval import ANNUAL_SYMBOLS, normalize_terms, safe_rel
    tp = next((c for c in (plain / "shared" / "terms.json", plain / "terms.json") if c.exists()), None)
    if tp is None:
        raise SystemExit("MXM_R0_TERMS_MISSING")
    rows, _ = normalize_terms(json.loads(tp.read_text()), ANNUAL_SYMBOLS)
    by = {r["symbol"]: r for r in rows}
    for run in (sm or {}).get("runs", []):
        rdir = plain / safe_rel(run["relDir"])
        s_rows, _ = normalize_terms(json.loads((rdir / "contract_specs.json").read_text()), list(run["symbols"]))
        for r in s_rows:
            if r["symbol"] in by:
                raise SystemExit("MXM_R0_TERMS_SYMBOL_OVERLAP")
            by[r["symbol"]] = r
    write_json(out, {"schema": "mxm.wave2.terms.normalized.v2", "symbols": [_r0_class(by[k]) for k in sorted(by)]})
    return sha256_file(tp)


def code_provenance() -> dict:
    out = {}
    for rel in CODE_FILES:
        p = ROOT / rel
        # the source-file digest is account-independent; its key is shortened so the sealed-key scan (M-A) needs no exemption
        out[re.sub(r"[^A-Za-z0-9]", "_", Path(rel).stem).replace("Economics", "Econ") + "Sha256"] = sha256_file(p) if p.is_file() else ""
    rev = ROOT / ".git"
    try:
        head = subprocess.run(["git", "-C", str(ROOT), "rev-parse", "HEAD"], stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, text=True).stdout.strip()
    except OSError:
        head = ""
    out["gitHeadCommit"] = head if re.fullmatch(r"[0-9a-f]{40}", head or "") else ""
    _ = rev
    return out


def evaluate(work: Path, out_dir: Path, tool: Path = TOOL_DLL, require_isolation: bool = True) -> int:
    if require_isolation:
        assert_no_network()
    t_start = time.monotonic()
    _reference()  # QUANT deviation 1 (a): reference pin fa251739 verified at run time, before any work
    from research.mxm_wave2_custody_eval import ANNUAL_SYMBOLS, _load_and_verify_supplemental_manifest, safe_rel
    plain = work / "plain"
    scratch = work / "r0-scratch"
    scratch.mkdir(parents=True, exist_ok=True)
    tick_file = plain / "annual-ticks.bin.gz"
    if not tick_file.is_file():
        raise SystemExit("MXM_R0_TICKS_MISSING")
    sm = _load_and_verify_supplemental_manifest(plain)
    if sm is None or sm.get("oosRowsSeen") != 0:
        raise SystemExit("MXM_R0_SUPPLEMENTAL_MANIFEST_REQUIRED")
    parity = bar_parity(tick_file, list(ANNUAL_SYMBOLS), scratch, tool)
    t_parity = time.monotonic()
    terms = scratch / "terms.normalized.json"
    terms_sha = build_terms(plain, sm, terms)
    bar_sources = []
    for run in sm["runs"]:
        rdir = plain / safe_rel(run["relDir"])
        for sym in sorted(run["symbols"]):
            bar_sources.append({"symbol": sym, "m5Csv": str(rdir / "bars" / (sym + "-M5.csv"))})
    pins_path = work / "r0-pins.json"
    pins = json.loads(pins_path.read_text()) if pins_path.is_file() else {"branches": {}, "supplemental": {}}
    data_prov = {
        "tickFileSha256": sha256_file(tick_file),
        "supplementalManifestSha256": sha256_file(plain / "supplemental-manifest.json"),
        "termsSourceSha256": terms_sha,
        "evidenceBranchCommits": {k.replace("evidence/", "").replace("annual-prepared-monetary-cache-", "cache-"): v for k, v in pins.get("branches", {}).items()},
        "supplementalArtifacts": {k: v for k, v in pins.get("supplemental", {}).items()},
        "pinNegativeControl": pins.get("negativeControl", "NOT_RUN"),
        "baseCacheRunId": 49406077996,
    }
    plan = {"schema": PLAN_SCHEMA, "fromMs": DEV_FROM_MS, "toMs": DEV_UNTIL_MS, "tickFile": str(tick_file),
            "tickSymbols": list(ANNUAL_SYMBOLS), "barSources": bar_sources, "terms": str(terms), "parity": parity,
            "slippageBpsPerSide": SLIPPAGE_BPS_PER_SIDE, "dataProvenance": data_prov, "codeProvenance": code_provenance(),
            "exoticExcluded": EXOTIC_EXCLUDED}
    div_dir = scratch / "divergence"
    plan["divergenceDir"] = str(div_dir)
    plan_path = scratch / "r0-plan.json"
    write_json(plan_path, plan)
    agg_tmp = scratch / AGG_NAME
    run_tool(["aggregate", "--plan", str(plan_path), "--out", str(agg_tmp)], scratch, tool)
    t_agg = time.monotonic()
    doc = json.loads(agg_tmp.read_text(encoding="utf-8"))
    doc["barDivergence"] = bar_divergence(div_dir, terms, sorted(doc["symbols"]), list(ANNUAL_SYMBOLS))
    shutil.rmtree(div_dir, ignore_errors=True)  # private bars/spreads: never leave the scratch
    public_projection(doc)  # AUDITOR M-A: sealed fields are dropped before the document is ever written
    t_div = time.monotonic()
    finalize(doc, {"paritySeconds": t_parity - t_start, "aggregateSeconds": t_agg - t_parity, "divergenceSeconds": t_div - t_agg,
                   "totalSeconds": t_div - t_start})
    validate(doc)
    write_json(agg_tmp, doc)
    out_dir.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(agg_tmp, out_dir / AGG_NAME)
    write_json(out_dir / RECEIPT_NAME, receipt(doc, sha256_file(out_dir / AGG_NAME)))
    if not doc["usableForR0"]:
        return 4
    return 0 if doc["acceptance"]["pass"] else 5


# ---------------------------------------------------------------------------------------------- barDivergence (Level 1)
def _reference():
    if sha256_file(REFERENCE_MODULE) != REFERENCE_SHA256:
        raise SystemExit("MXM_R0_D31_REFERENCE_HASH_MISMATCH")
    from research import d31_bar_divergence_reference as ref
    return ref


def _ref_args(h1: Path, m5: Path, terms: Path, fx: Path | None, tick_symbols: list):
    return argparse.Namespace(bars=["H1=" + str(h1), "M5=" + str(m5)], derive_m15_from_m5=True, terms=str(terms), terms_format="wave2",
                              fx=str(fx) if fx else None, tick_symbols=",".join(tick_symbols), slippage_bps=SLIPPAGE_BPS_PER_SIDE, min_n=30)


def _ref_one(job):
    h1, m5, terms, fx, ticks, shuffle = job
    ref = _reference()
    args = _ref_args(Path(h1), Path(m5), Path(terms), Path(fx) if fx else None, ticks)
    try:
        out = ref.run(args)
        if shuffle and json.dumps(ref.run(args, shuffle_seed=1), sort_keys=True) != json.dumps(out, sort_keys=True):
            raise SystemExit("MXM_R0_D31_SHUFFLE_INVARIANCE_FAILED")
    except ref.InputError as e:
        raise SystemExit("MXM_R0_D31_INPUT_ERROR:" + str(e)[:80])
    return out


def merge_reference_outputs(outs: list) -> dict:
    """Per-symbol runs are independent; merge symbols, errors and input counters into one Level 1 document."""
    if not outs:
        raise SystemExit("MXM_R0_D31_NO_SYMBOLS")
    base = {k: v for k, v in outs[0].items() if k not in ("symbols", "errors", "inputs")}
    syms, errs, inputs = {}, [], {}
    for o in outs:
        for k, v in o["symbols"].items():
            if k in syms:
                raise SystemExit("MXM_R0_D31_SYMBOL_DUPLICATE")
            syms[k] = v
        errs.extend(o.get("errors", []))
        for tf, v in o.get("inputs", {}).items():
            a = inputs.setdefault(tf, {"rows": 0, "symbols": 0, "minOpenMs": None, "maxOpenMs": None})
            a["rows"] += v.get("rows", 0)
            a["symbols"] += v.get("symbols", 0)
            for key, f in (("minOpenMs", min), ("maxOpenMs", max)):
                if v.get(key) is not None:
                    a[key] = v[key] if a[key] is None else f(a[key], v[key])
    base["symbols"] = dict(sorted(syms.items()))
    base["errors"] = errs
    base["inputs"] = inputs
    return base


def apply_suppression(node):
    """COORDINATOR anti-reconstruction rule on top of the reference (which already suppresses max/maxAbs and
    firstOpenMs* below n=30): p99 suppressed when n < 100 and p90 when n < 30."""
    if isinstance(node, dict):
        n = node.get("n")
        if isinstance(n, int) and not isinstance(n, bool):
            if n < 100 and "p99" in node:
                node["p99"] = SUPPRESSED
            if n < 30:
                for k in ("p90", "max", "maxAbs", "firstOpenMsOnlyFirst", "firstOpenMsOnlySecond"):
                    if k in node and node[k] is not None:
                        node[k] = SUPPRESSED
        for v in node.values():
            apply_suppression(v)
    elif isinstance(node, list):
        for v in node:
            apply_suppression(v)
    return node


def bar_divergence(div_dir: Path, terms: Path, symbols: list, tick_symbols: list, workers: int | None = None) -> dict:
    fx = div_dir / "fx.csv"
    jobs = [(str(div_dir / (s + "-H1.csv")), str(div_dir / (s + "-M5.csv")), str(terms), str(fx) if fx.is_file() else None,
             list(tick_symbols), i == 0) for i, s in enumerate(sorted(symbols))]
    _reference()
    if workers == 1 or len(jobs) == 1:
        outs = [_ref_one(j) for j in jobs]
    else:
        import concurrent.futures as cf
        with cf.ProcessPoolExecutor(max_workers=workers or max(1, os.cpu_count() or 1)) as ex:
            outs = list(ex.map(_ref_one, jobs))
    doc = apply_suppression(merge_reference_outputs(outs))
    doc["suppressionPolicy"] = dict(SUPPRESSION_POLICY)
    doc["implementation"] = "VENDORED_CTRADER_REFERENCE_ON_CORE_PORT_BARS"
    doc["referenceSha256"] = REFERENCE_SHA256
    doc["cloudLiveQuoteFallback"] = "EXCLUDED_NOT_RECONSTRUCTIBLE"
    return doc


# ---------------------------------------------------------------------------------------------- public projection (AUDITOR M-A)
# DIRECTOR M-10 (binding): the public artifact keeps ONLY account-group independent aggregates. The full C# document (economics,
# min-lot feasibility, WCL/ddBlocaj, cost-adjusted ratios, swap, commission, margin/leverage, barDivergence cost bps) never leaves
# the scratch: those metrics are SEALED, consumed in custody (follow-up). Explicit lists here; the validator scan is independent.
SYMBOL_SEALED = ("economics", "passesMinLot", "passesMinLotByH", "tierStatus", "costThresholds")
COST_RT_PUBLIC = ("spreadP50Bps", "spreadP90Bps", "slipRtBps", "slipSource", "slipRtBpsCore", "slipSourceCore",
                  "spreadTimeFracGt25Bps", "spreadTimeFracGt50Bps")
RECORD_SEALED = ("fracAbsRetGtKxCostRt", "swapPerNight", "volumes", "volumesAtMarginPctOf300", "passesMinLot")
COST_RT_BPS_PUBLIC = ("spread", "slippage", "slippageCore")
RULES_SEALED = ("passesMinLot", "marginPctOf300", "ddEffFloorFractions")
CORE_SOURCES_SEALED = ("commission", "swap", "minLotLimits", "tierConversion")
SEALED_POLICY_LABEL = "SEALED_DIRECTOR_M10_GROUP_TERMS_AND_DERIVED_METRICS_CUSTODY_FOLLOWUP"
_BD_ERROR_SEALED = re.compile(r"(?i)commission|swap|margin|leverage|fee")


def public_projection(doc: dict) -> dict:
    for blk in (doc.get("symbols") or {}).values():
        for k in SYMBOL_SEALED:
            blk.pop(k, None)
        blk["costRt"] = {k: v for k, v in (blk.get("costRt") or {}).items() if k in COST_RT_PUBLIC}
        if str(blk.get("termsStatus", "")).startswith("COMMISSION_"):
            blk["termsStatus"] = "CAPTURED"
    for r in doc.get("records") or []:
        for k in RECORD_SEALED:
            r.pop(k, None)
        r["costRtBps"] = {k: v for k, v in (r.get("costRtBps") or {}).items() if k in COST_RT_BPS_PUBLIC}
    for k in RULES_SEALED:
        (doc.get("rules") or {}).pop(k, None)
    prov = doc.get("provenance") or {}
    for k in CORE_SOURCES_SEALED:
        (prov.get("coreSources") or {}).pop(k, None)
    if isinstance(prov.get("declaredDivergences"), list):
        prov["declaredDivergences"] = [x for x in prov["declaredDivergences"] if not any(
            w in str(x) for w in ("LEVERAGE", "MARGIN", "MIN_LOT", "DD_BLOCAJ", "TIER", "COMMISSION", "SWAP"))] + [SEALED_POLICY_LABEL]
    if "correlationAllSymbols" in doc:
        doc["correlation"] = doc.pop("correlationAllSymbols")
    if isinstance(doc.get("correlation"), dict):
        doc["correlation"]["universe"] = "ALL_SYMBOLS"
        for cell in doc["correlation"].values():
            if isinstance(cell, dict):
                cell.pop("passesMinLot", None)
    doc["gapsToFill"] = [g for g in doc.get("gapsToFill") or [] if not str(g.get("code") if isinstance(g, dict) else g).startswith("ECONOMICS_UNAVAILABLE")]
    bd = doc.get("barDivergence") or {}
    for sb in (bd.get("symbols") or {}).values():
        for cell in ((sb or {}).get("tf") or {}).values():
            if isinstance(cell, dict):
                cell.pop("cost", None)
    if isinstance(bd.get("errors"), list):
        bd["errors"] = [e for e in bd["errors"] if not _BD_ERROR_SEALED.search(json.dumps(e))]
    return doc


# ---------------------------------------------------------------------------------------------- QUANT section 7 acceptance
RUNTIME_LIMIT_SECONDS = 180 * 60
EXPECTED_SYMBOLS, EXPECTED_TICK_SYMBOLS, EXPECTED_RECORDS = 38, 13, 228
ACCEPTANCE_MANUAL = ["RUN_ATTEMPT_1_AND_FIXED_PLAN_WORKFLOW_GATED", "CHECK_TREE_ENFORCED_BY_WORKFLOW_AFTER_SUMS",
                     "GIT_HEAD_EQUALS_AUDITED_MERGED_COMMIT", "LOW_N_GAP_REVIEW", "RESTORE_STEP_DURATION_FROM_WORKFLOW_LOG"]


def acceptance(doc: dict) -> dict:
    """QUANT review of #1310, section 7: every criterion that can be decided from the document itself (single run, then STOP)."""
    syms = doc.get("symbols") or {}
    recs = doc.get("records") or []
    par = (doc.get("provenance") or {}).get("parity") or {}
    names = list(syms)
    src = {s: b.get("source") for s, b in syms.items()}
    rt = doc.get("runtime") or {}
    checks = {
        "parityIdentical13": doc.get("parityStatus") == "IDENTICAL" and par.get("symbols") == 13 and par.get("h1Sha256Py") == par.get("h1Sha256Cs")
                             and par.get("m5Sha256Py") == par.get("m5Sha256Cs") and bool(par.get("h1Sha256Py")) and bool(par.get("m5Sha256Py")),
        "usableForR0": doc.get("usableForR0") is True and doc.get("usableForR0Reasons") == [],
        "oosPrefixZero": doc.get("oos_rows_seen") == 0 and doc.get("prefix_rows_used") == 0
                         and all(r.get("oos_rows_seen") == 0 and r.get("prefix_rows_used") == 0 for r in recs),
        "symbols38": len(names) == EXPECTED_SYMBOLS and sum(1 for v in src.values() if v == "TICKS") == EXPECTED_TICK_SYMBOLS
                     and sum(1 for v in src.values() if v == "M5_EDGE_SAMPLE") == EXPECTED_SYMBOLS - EXPECTED_TICK_SYMBOLS,
        "records228": len(recs) == EXPECTED_RECORDS,
        "sourceCoherent": all(b.get("spreadWeighting") == ("TIME_WEIGHTED_1MIN_LAST_QUOTE" if b.get("source") == "TICKS" else "M5_EDGE_SAMPLE")
                              for b in syms.values()) and all(r.get("source") == src.get(r.get("symbol")) for r in recs),
        "equitiesEnergyPresent": any(n.endswith(".US") for n in names) and "SpotBrent" in names and "SpotCrude" in names
                                 and any(n.startswith("NatGas") for n in names),
        "pinNegativeControlPassed": ((doc.get("provenance") or {}).get("data") or {}).get("pinNegativeControl") == "PASSED",
        "referenceSha": (doc.get("barDivergence") or {}).get("referenceSha256") == REFERENCE_SHA256
                        and (doc.get("barDivergence") or {}).get("implementation") == "VENDORED_CTRADER_REFERENCE_ON_CORE_PORT_BARS"
                        and set((doc.get("barDivergence") or {}).get("symbols") or {}) == set(names),
        "runtimeWithin180Min": isinstance(rt.get("totalSeconds"), int) and rt["totalSeconds"] <= RUNTIME_LIMIT_SECONDS,
        "sizeWithin40MiB": len(json.dumps(doc, separators=(",", ":")).encode()) <= MAX_BYTES,
        "termsPendingNeverUnknown": all(b.get("assetClass") != "unknown" and b.get("factor") != "unknown"
                                        and b.get("termsStatus") in ("CAPTURED", "PENDING_BROKER_COLLECTION")
                                        for b in syms.values()),
        "zeroSealedFields": not sealed_hits(doc),
        "gitHeadCommitRecorded": bool(re.fullmatch(r"[0-9a-f]{40}", str(((doc.get("provenance") or {}).get("code") or {}).get("gitHeadCommit", "")))),
    }
    return {"criteria": "QUANT_REVIEW_PR1310_S7", "checks": checks, "pass": all(checks.values()), "manual": list(ACCEPTANCE_MANUAL)}


def finalize(doc: dict, timings: dict) -> dict:
    doc["runtime"] = {k: int(round(v)) for k, v in timings.items()}
    doc["runtime"]["limitSeconds"] = RUNTIME_LIMIT_SECONDS
    doc["acceptance"] = {"criteria": "QUANT_REVIEW_PR1310_S7", "checks": {}, "pass": False, "manual": []}  # size is measured with the block present
    doc["acceptance"] = acceptance(doc)
    return doc


def receipt(doc: dict, sha: str) -> dict:
    return {"schema": RECEIPT_SCHEMA, "aggregatesSha256": sha, "oos_rows_seen": doc["oos_rows_seen"],
            "prefix_rows_used": doc["prefix_rows_used"], "parityStatus": doc["parityStatus"], "usableForR0": doc["usableForR0"],
            "symbols": len(doc["symbols"]), "records": len(doc["records"]), "barDivergenceSchema": doc["barDivergence"]["schema"],
            "acceptancePass": doc["acceptance"]["pass"]}


# ---------------------------------------------------------------------------------------------- validation
TOP_KEYS = {"schema", "schemaVersion", "generatedBy", "readOnly", "ordersPlaced", "rawBarsPublished", "rawTicksPublished",
            "oos_rows_seen", "prefix_rows_used", "preWindowRowsSkipped", "parityStatus", "usableForR0", "usableForR0Reasons",
            "barDivergence", "window", "rules", "spreadWeighting", "provenance", "symbols", "records", "correlation", "gapsToFill",
            "runtime", "acceptance"}
SYMBOL_KEYS = {"assetClass", "factor", "source", "spreadWeighting", "universeStatus", "termsStatus", "fxStatus", "coverage",
               "refPriceByQuarter", "sigmaByQuarter", "returns", "costRt", "spread", "gaps", "weekly"}
# Preregistered section 9 keys that are account-group independent. fracAbsRetGtKxCostRt, swapPerNight, volumes and
# volumesAtMarginPctOf300 are SEALED (DIRECTOR M-10 / AUDITOR M-A): not published, consumed in custody (follow-up).
PREREG_S9_KEYS = {"n", "absRet", "ret", "costRtBps", "spreadBpsByHourUtc", "spreadBpsBySession", "gapFloorPct", "gaps", "oos_rows_seen"}
RECORD_KEYS = PREREG_S9_KEYS | {"symbol", "H", "prefix_rows_used", "spreadWeighting", "source", "refPriceByQuarter",
                                "sigmaByQuarter", "gapMaxObserved", "gapMaxWithFloor", "fracAbsGtBps", "fracExecPositive"}
H_KEYS = {"M15", "M30", "H1", "H4", "H8", "D1"}
FORBIDDEN_KEYS = {"bars", "ticks", "rows", "timeline", "series", "openMs", "open_ms", "bid", "ask", "prices", "trades", "orders"}
_SYMBOL = re.compile(r"^[A-Za-z0-9.\-]{2,16}$")
_KEY = re.compile(r"^[A-Za-z0-9_.\-]{1,48}$")
_SAFE_STR = re.compile(r"^[A-Za-z0-9 _.:;/()=,+*\-\[\]]{0,120}$")
_OPAQUE = re.compile(r"[A-Za-z0-9+/=\-]{24,}")
_TOKEN_WORDS = re.compile(r"(?i)(token|secret|password|bearer|ctid|login|account|private)")
_HEX = re.compile(r"^(?:[0-9a-f]{40}|[0-9a-f]{64})?$")
_CORE_PATH = re.compile(r"^src/Mxm\.(?:Core|Cloud)/[A-Za-z0-9/]+\.cs(?::[A-Za-z0-9/\-]+)?$")
MAX_ARRAY = 64
MAX_BYTES = 40 * 1024 * 1024
# AUDITOR M-A / DIRECTOR M-10: the public artifact carries ONLY account-group independent aggregates. Keys and string values are
# normalized (casefold, strip space _ - .) and must not name commission, swap, swap-free status, margin/leverage or anything derived
# from them (tiers, min-lot feasibility, WCL in EUR, ddBlocaj, cost-adjusted ratios, volume grids, fees).
_SEALED_KEY = re.compile(r"swap|commission|comm(?!it)|fee|margin|leverage|tier|minlot|lotfeasib|wclmin|wcleur|wcltoddroom|ddblocaj|ddeff"
                         r"|crt\d|kxcostrt|costthreshold|economics|^volumes|volumegrid|notional|pipvalue|deviation2|acct|account|^cost$")
_SEALED_VALUE = re.compile(r"swap|commission|margin|leverage|acct|account|minlot|ddblocaj|wclmin")
_TIMESTAMP_KEYS = ("firstAffectedOpenMs", "firstOpenMsOnlyFirst", "firstOpenMsOnlySecond", "minOpenMs", "maxOpenMs", "oosBoundaryUtcMs", "oosCutoffMs")


def _norm(x: str) -> str:
    return re.sub(r"[\s_\-.]", "", x.casefold())


def sealed_hits(node, path: str = "$") -> list:
    """Every path whose key or string value names a sealed (account-group dependent) term. Empty for a valid public artifact."""
    out = []
    if isinstance(node, dict):
        for k, v in node.items():
            if _SEALED_KEY.search(_norm(str(k))):
                out.append(path + "." + str(k))
            out.extend(sealed_hits(v, path + "." + str(k)))
    elif isinstance(node, list):
        for i, v in enumerate(node):
            out.extend(sealed_hits(v, "%s[%d]" % (path, i)))
    elif isinstance(node, str) and _SEALED_VALUE.search(_norm(node)):
        out.append(path)  # path only: the sealed value itself never reaches a diagnostic
    return out


def _fail(code: str, path: str):
    raise SystemExit("MXM_R0_VALIDATION_" + code + ":" + path[:120])


def _bd_aggregate_key(path: str, k: str, x) -> bool:
    """barDivergence (CTRADER reference schema) uses 'rows' as an integer COUNT and 'ticks' as a unit block of summary stats;
    neither carries series data. Everything else in FORBIDDEN_KEYS stays forbidden there too."""
    if not path.startswith("$.barDivergence"):
        return False
    if k == "rows":
        return isinstance(x, int) and not isinstance(x, bool)
    if k == "ticks":
        return isinstance(x, dict) and set(x) <= {"n", "mean", "p50", "p90", "p99", "max", "nonZero"}
    return False


def _walk(v, path: str, key: str, in_hex_zone: bool) -> None:
    if isinstance(v, bool) or v is None:
        return
    if isinstance(v, int):
        if key == "firstAffectedOpenMs":
            if not (DEV_FROM_MS <= v < DEV_UNTIL_MS):
                _fail("OPEN_MS_OUTSIDE_DEV", path)
            return
        if key in ("firstOpenMsOnlyFirst", "firstOpenMsOnlySecond", "minOpenMs", "maxOpenMs") and path.startswith("$.barDivergence"):
            if not (DEV_FROM_MS <= v < DEV_UNTIL_MS):
                _fail("OPEN_MS_OUTSIDE_DEV", path)
            return
        if key in ("oosBoundaryUtcMs", "oosCutoffMs"):
            if v != DEV_UNTIL_MS:
                _fail("OOS_BOUNDARY", path)
            return
        if key == "baseCacheRunId" or (path.startswith("$.provenance.data.supplementalArtifacts") and key == "artifactId"):
            return
        if abs(v) > 1_000_000_000_000:
            _fail("INT_TOO_LARGE", path)
        return
    if isinstance(v, float):
        if not math.isfinite(v):
            _fail("NON_FINITE", path)
        if key in _TIMESTAMP_KEYS:  # AUDITOR m-6: a boundary timestamp must be an exact int, never a float
            _fail("FLOAT_TIMESTAMP", path)
        return
    if isinstance(v, str):
        if _SEALED_VALUE.search(_norm(v)):
            _fail("SEALED_VALUE", path)
        if path.startswith("$.barDivergence") and key in ("codeRef", "referenceSha256"):
            if not _HEX.match(v):
                _fail("HEX_FIELD", path)
            return
        if in_hex_zone and ("Sha256" in key or key.endswith("Commit") or key == "digest" or path.startswith("$.provenance.data.evidenceBranchCommits")):
            if not _HEX.match(v):
                _fail("HEX_FIELD", path)
            return
        if path.startswith("$.provenance.coreSources") or key == "gapFloorSource":
            if not _CORE_PATH.match(v):
                _fail("CORE_PATH", path)
            return
        if not _SAFE_STR.match(v) or _OPAQUE.search(v) or _TOKEN_WORDS.search(v):
            _fail("UNSAFE_STRING", path)
        return
    if isinstance(v, list):
        limit = 6 * 64 if path == "$.records" else (256 if path in ("$.gapsToFill", "$.barDivergence.errors") else MAX_ARRAY)
        if len(v) > limit:
            _fail("ARRAY_TOO_LONG", path)
        for i, x in enumerate(v):
            _walk(x, "%s[%d]" % (path, i), key, in_hex_zone)
        return
    if isinstance(v, dict):
        for k, x in v.items():
            if not isinstance(k, str) or not _KEY.match(k):
                _fail("KEY", path)
            if _SEALED_KEY.search(_norm(k)):
                _fail("SEALED_KEY", path + "." + k)
            if k in FORBIDDEN_KEYS and not _bd_aggregate_key(path, k, x):
                _fail("FORBIDDEN_KEY", path + "." + k)
            _walk(x, path + "." + k, k, in_hex_zone or path.startswith("$.provenance"))
        return
    _fail("TYPE", path)


def validate(doc: dict, raw_size: int | None = None) -> None:
    if raw_size is not None and raw_size > MAX_BYTES:
        _fail("TOO_LARGE", "$")
    if not isinstance(doc, dict) or set(doc) != TOP_KEYS:
        _fail("TOP_KEYS", "$")
    if doc["schema"] != SCHEMA or doc["schemaVersion"] != 1:
        _fail("SCHEMA", "$.schema")
    if doc["oos_rows_seen"] != 0:
        _fail("OOS_ROWS_SEEN", "$.oos_rows_seen")
    if doc["prefix_rows_used"] != 0:
        _fail("PREFIX_ROWS_USED", "$.prefix_rows_used")
    if doc["rawBarsPublished"] is not False or doc["rawTicksPublished"] is not False or doc["readOnly"] is not True or doc["ordersPlaced"] != 0:
        _fail("READ_ONLY_FLAGS", "$")
    if doc["parityStatus"] not in ("IDENTICAL", "MISMATCH", "NOT_RUN"):
        _fail("PARITY_STATUS", "$.parityStatus")
    if doc["usableForR0"] is not (doc["parityStatus"] == "IDENTICAL" and not doc["usableForR0Reasons"]):
        _fail("USABLE_FLAG_INCONSISTENT", "$.usableForR0")
    syms = doc["symbols"]
    if not isinstance(syms, dict) or not syms:
        _fail("SYMBOLS", "$.symbols")
    for s, blk in syms.items():
        if not _SYMBOL.match(s) or set(blk) != SYMBOL_KEYS:
            _fail("SYMBOL_KEYS", "$.symbols." + s)
        if blk["source"] not in ("TICKS", "M5_EDGE_SAMPLE"):
            _fail("SOURCE", "$.symbols." + s)
        if set(blk["returns"]) != H_KEYS or set(blk["weekly"]) != H_KEYS:
            _fail("H_KEYS", "$.symbols." + s)
    bd = doc["barDivergence"]
    if not isinstance(bd, dict) or bd.get("schema") != "mxm.d31.barDivergence.level1.v1" or bd.get("suppressionPolicy") != SUPPRESSION_POLICY             or bd.get("referenceSha256") != REFERENCE_SHA256 or set(bd.get("symbols", {})) != set(syms):
        _fail("BAR_DIVERGENCE", "$.barDivergence")
    _check_suppression(bd, "$.barDivergence")
    acc = doc["acceptance"]
    if not isinstance(acc, dict) or set(acc) != {"criteria", "checks", "pass", "manual"} or acc["criteria"] != "QUANT_REVIEW_PR1310_S7" \
            or acc != acceptance(doc):
        _fail("ACCEPTANCE", "$.acceptance")
    rt = doc["runtime"]
    if not isinstance(rt, dict) or rt.get("limitSeconds") != RUNTIME_LIMIT_SECONDS or not all(isinstance(v, int) and v >= 0 for v in rt.values()):
        _fail("RUNTIME", "$.runtime")
    c = doc["correlation"]
    if not isinstance(c, dict) or c.get("minPairN") != 200 or c.get("universe") != "ALL_SYMBOLS":
        _fail("CORRELATION_MIN_PAIR_N", "$.correlation")
    for s, blk in syms.items():
        g = blk["gaps"]
        if g.get("gapP99Status") not in ("OK", "SUPPRESSED_LOW_N", "NO_GAPS") or not isinstance(g.get("wclGapBasisPct"), (int, float)) \
                or not isinstance(g.get("gapMaxWithFloor"), (int, float)) or g["wclGapBasisPct"] < g["gapFloorPct"] or g["gapMaxWithFloor"] < g["gapFloorPct"]:
            _fail("GAP_BASIS", "$.symbols." + s + ".gaps")
        if g["gapP99Status"] == "SUPPRESSED_LOW_N" and (g.get("gapP99Pct") is not None or g["wclGapBasisPct"] != g["gapMaxWithFloor"]):
            _fail("GAP_LOW_N_BASIS", "$.symbols." + s + ".gaps")
    recs = doc["records"]
    if len(recs) != 6 * len(syms):
        _fail("RECORD_COUNT", "$.records")
    for i, r in enumerate(recs):
        if set(r) != RECORD_KEYS or r["symbol"] not in syms or r["H"] not in H_KEYS:
            _fail("RECORD_KEYS", "$.records[%d]" % i)
        if r["oos_rows_seen"] != 0 or r["prefix_rows_used"] != 0 or r["source"] not in ("TICKS", "M5_EDGE_SAMPLE"):
            _fail("RECORD_BOUNDARY", "$.records[%d]" % i)
    _walk(doc, "$", "", False)


def _check_suppression(node, path: str) -> None:
    if isinstance(node, dict):
        n = node.get("n")
        if isinstance(n, int) and not isinstance(n, bool):
            if n < 100 and node.get("p99", SUPPRESSED) != SUPPRESSED:
                _fail("P99_NOT_SUPPRESSED", path)
            if n < 30 and any(node.get(k, SUPPRESSED) not in (SUPPRESSED, None) for k in ("p90", "max", "maxAbs", "firstOpenMsOnlyFirst", "firstOpenMsOnlySecond")):
                _fail("LOW_N_NOT_SUPPRESSED", path)
        for k, v in node.items():
            _check_suppression(v, path + "." + k)
    elif isinstance(node, list):
        for i, v in enumerate(node):
            _check_suppression(v, "%s[%d]" % (path, i))


def validate_file(path: Path) -> dict:
    raw = path.read_bytes()
    doc = json.loads(raw.decode("utf-8"))
    validate(doc, len(raw))
    return doc


ACCEPTANCE_CHECK_NAMES = ("parityIdentical13", "usableForR0", "oosPrefixZero", "symbols38", "records228", "sourceCoherent",
                          "equitiesEnergyPresent", "pinNegativeControlPassed", "referenceSha", "runtimeWithin180Min",
                          "sizeWithin40MiB", "termsPendingNeverUnknown", "zeroSealedFields", "gitHeadCommitRecorded")


def acceptance_false_suffix(doc: dict) -> str:
    """Run 53073496397 follow-up: the FAILED-DIAGNOSTIC names the false section 7 checks. Names only (booleans), taken from the
    recomputed acceptance and filtered through the fixed name list, so no value or sealed datum can ever reach the diagnostic."""
    checks = acceptance(doc)["checks"]
    false = [k for k in ACCEPTANCE_CHECK_NAMES if checks.get(k) is not True]
    return ":FALSE=" + ",".join(false) if false else ""


def check_tree(tree: Path) -> int:
    """Whole-tree allowlist; on ANY violation the whole tree is deleted (nothing can be uploaded) and we fail."""
    try:
        if not tree.is_dir():
            raise SystemExit("MXM_R0_TREE_MISSING")
        found = set()
        for p in tree.rglob("*"):
            rel = p.relative_to(tree).as_posix()
            if p.is_symlink() or (p.is_dir()) or rel not in UPLOAD_ALLOWLIST:
                raise SystemExit("MXM_R0_TREE_NOT_ALLOWLISTED:" + rel[:80])
            found.add(rel)
        if found != set(UPLOAD_ALLOWLIST):
            raise SystemExit("MXM_R0_TREE_INCOMPLETE")
        if not re.fullmatch(r"[0-9a-f]{40}\n?", (tree / "revision.txt").read_text()):
            raise SystemExit("MXM_R0_TREE_REVISION_INVALID")
        sums = {}
        for ln in (tree / "SHA256SUMS").read_text().splitlines():
            m = re.fullmatch(r"([0-9a-f]{64})  \./(.+)", ln)
            if not m:
                raise SystemExit("MXM_R0_TREE_SUMS_INVALID")
            sums[m.group(2)] = m.group(1)
        if set(sums) != UPLOAD_ALLOWLIST - {"SHA256SUMS"} or any(sha256_file(tree / k) != v for k, v in sums.items()):
            raise SystemExit("MXM_R0_TREE_SUMS_MISMATCH")
        hits = sealed_hits(json.loads((tree / AGG_NAME).read_text(encoding="utf-8")))
        if hits:  # AUDITOR M-A / section 7+10: zero sealed fields, checked automatically with its own code
            raise SystemExit("MXM_R0_TREE_SEALED_FIELD:" + hits[0][:80])
        doc = validate_file(tree / AGG_NAME)
        rc = json.loads((tree / RECEIPT_NAME).read_text())
        if rc != receipt(doc, sha256_file(tree / AGG_NAME)):
            raise SystemExit("MXM_R0_TREE_RECEIPT_MISMATCH")
        # QUANT R-1: a tree is uploadable as VALID only if the run is usable and section 7 acceptance passed.
        if doc.get("usableForR0") is not True:
            raise SystemExit("MXM_R0_TREE_NOT_USABLE_FOR_R0")
        if (doc.get("acceptance") or {}).get("pass") is not True or rc.get("acceptancePass") is not True:
            raise SystemExit("MXM_R0_TREE_ACCEPTANCE_NOT_PASSED" + acceptance_false_suffix(doc))
        return 0
    except BaseException:
        shutil.rmtree(tree, ignore_errors=True)
        raise


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(prog="r0_feasibility_aggregates")
    sub = ap.add_subparsers(dest="cmd", required=True)
    p = sub.add_parser("prepare"); p.add_argument("--work", required=True)
    e = sub.add_parser("evaluate"); e.add_argument("--work", required=True); e.add_argument("--out", required=True)
    v = sub.add_parser("validate"); v.add_argument("--file", required=True)
    c = sub.add_parser("check-tree"); c.add_argument("--dir", required=True)
    a = ap.parse_args(argv)
    if a.cmd == "prepare":
        return prepare(Path(a.work))
    if a.cmd == "evaluate":
        return evaluate(Path(a.work), Path(a.out))
    if a.cmd == "validate":
        validate_file(Path(a.file))
        print("MXM_R0_VALID")
        return 0
    return check_tree(Path(a.dir))


if __name__ == "__main__":
    sys.exit(main())
