#!/usr/bin/env python3
"""MXM Wave 2 - offline custody evaluation hook (MC-18 R2).

Contract (from .github/workflows/mxm-wave2-custody-evaluation.yml, unchanged):

    python -m research.mxm_wave2_custody_eval prepare  --work "$RUNNER_TEMP/wave2-private"
        env: MXM_WAVE2_PLAN, GH_TOKEN, R3_CUSTODY_PRIVATE_KEY_PEM (custody environment only)
        * annual_2024_2025: authenticated shallow fetch of the custody evidence/* refs and
          month/shared commits (GH_TOKEN passed to git through GIT_CONFIG_* environment
          as an http extraheader: never in argv, remote URL, git config file, log or
          exception), then bounded restore (AEAD + cipher/plain SHA-256 checks);
        * oos_2025_2026_present: downloads the 'wave2-readonly-collection' artifact of
          collection_run_id through the GitHub API (token never forwarded to the
          storage redirect), verifies SHA256SUMS + manifest and unseals every file with
          the run-bound custody envelope.
    python -m research.mxm_wave2_custody_eval evaluate --work <work> --out evidence/wave2-custody-evaluation
        runs inside an isolated network namespace with env -i: NO network, NO credentials.
        Builds research/wave2eval (ProjectReference to src/Mxm.Core) offline with a
        private HOME / DOTNET_CLI_HOME / NUGET_PACKAGES, runs it, and writes ONLY
        aggregate metrics to --out. Per-cycle and daily ledgers + normalized terms go to
        <work>/private-ledgers (never to the public artifact).
    python -m research.mxm_wave2_custody_eval seal     --work <work>
        env: R3_CUSTODY_PRIVATE_KEY_PEM, GITHUB_RUN_ID; seals the private ledgers into
        <out>/sealed/ (run-bound custody v2 envelopes) and deletes the plaintext.
        Fails closed (exit 1) when ledgers exist but the key or run id is missing.

Fail-closed rules: corrupt/partial tick records, incomplete symbol coverage, missing
contract terms or margin, incomplete collector leaves, non-canonical parameters
without --non-canonical, zero admission, or a dominant fail-closed rejection rate
all end with a non-zero exit and an explicit status.json.

Labels: REAL_* only when the input bytes match a prepare provenance that was verified
cryptographically (custody AEAD + manifest hashes); fixtures are SYNTHETIC_*;
anything else is UNVERIFIED_*.

Nothing in this file places orders, contacts a broker or writes to GitHub.

Known limits (MC-18 R3, N5; full text in research/WAVE2_HOOKS_DISCLOSURES.md):
  * OOS evaluation supports both D1 (h1_m5_bid_ask) and D2 (full_session_ticks), single or multi-chunk;
  * intraday (e.g. BTCUSD/ETHUSD 4-hour) swap schedules are priced by the canonical Core swap model
    (modulo-period phase, exact fractional accrual); excludedSymbols lists only actual fail-closed exclusions;
  * current tariff projected backward (historicalTermsCertified: false);
  * 300-minute collection timeout; tick windows split into <= 400-day chunks;
  * economicStatus is always UNDEMONSTRATED; unauditedConditionalWindowChecksPassed is a
    conditional, unaudited boolean that does not demonstrate profitability;
  * OOS collections must start >= 2025-10-01Z, end at the plan end, and have
    plan symbols == H1 bars == M5 bars == coverage symbols (N2).
"""
from __future__ import annotations

import argparse
import base64
import calendar
import csv
import gzip
import hashlib
import io
import json
import math
import os
import re
import shutil
import struct
import subprocess
import sys
import tarfile
import tempfile
import time
import urllib.error
import urllib.parse
import urllib.request
import zipfile
from collections import defaultdict
from datetime import datetime, timezone
from decimal import Decimal
from pathlib import Path

HERE = Path(__file__).resolve().parent
HOUR = 3_600_000
ALLOWED_SIGNAL_ENGINE_MODES = (
    "CompactAlpha",
    "MacroMicroArm1MacroDir",
    "MacroMicroArm2RvRatio",
    "MacroMicroArm3Combined",
    "IntradayArm1Breakout",
    "IntradayArm2RegimeSwitch",
    "IntradayArm3FullM5Cadence",
    "IntradayC3TrendM30",
    "IntradayC3TrendM15",
    "IntradayC3TrendM15Cooldown",
    "CausalOnlineRls",
    "LegacyMultiFamily",
)
M5 = 300_000
DAY = 86_400_000
PRICE_SCALE = Decimal(100_000)
TICK = struct.Struct("<qiBq")
D2_TICK = struct.Struct("<qq")  # (unix_ms, price * 1e5) per-side D2 full_session_ticks
ACCEPTED_D2_LEAVES = frozenset({"VERIFIED_COMPLETE_PAGE", "PROVIDER_NO_QUOTES"})
NON_HARD21_TERMINAL_EXIT_REASONS = frozenset({"END_OF_WINDOW", "FLOOR_GUARD_PENDING_AT_END"})

EXP_Q1_ROSTER_17 = frozenset({"AAPL.US", "AMD.US", "BTCUSD", "ETHUSD", "EURJPY", "EURUSD", "GBPUSD", "GER40-F", "HK50",
                              "JPN225-F", "NatGas", "SpotBrent", "SpotCrude", "US500", "USDJPY", "XAGUSD", "XAUUSD"})
ANNUAL_SYMBOLS = ["AAPL.US", "BTCUSD", "ETHUSD", "EURJPY", "EURUSD", "GBPUSD", "GER40-F",
                  "SpotBrent", "SpotCrude", "US500", "USDJPY", "XAGUSD", "XAUUSD"]
CACHE_BRANCH = "evidence/annual-prepared-monetary-cache-49406077996"
CACHE_RUN = "49406077996"
CACHE_STUDY = "OWNER_ANNUAL_PREPARED_MONETARY_CACHE_1"
CACHE_MONTHS = ["2024-12", "2025-01", "2025-02", "2025-03", "2025-04", "2025-05",
                "2025-06", "2025-07", "2025-08", "2025-09"]
PREFIX_BRANCH = "evidence/annual-monetary-causes-48980810911"
PREFIX_RUN = "48980810911"
PREFIX_STUDY = "OWNER_ANNUAL_MONETARY_CAUSES_1"
ANNUAL_FROM = 1_727_740_800_000   # 2024-10-01T00:00:00Z
ANNUAL_UNTIL = 1_759_276_800_000  # 2025-10-01T00:00:00Z
PREFIX_TICKS_SHA = "94c7f02255a6d179b5d2edd58883b72960871d869a77da47b040e67c1bee2a68"
COLLECTION_WORKFLOW = ".github/workflows/mxm-wave2-readonly-data-collection.yml"
COLLECTION_ARTIFACT = "wave2-readonly-collection"
UNIFIED_COLLECTION_WORKFLOW = ".github/workflows/mxm-broker-readonly-collection.yml"
UNIFIED_COLLECTION_ARTIFACT = "mxm-broker-readonly-collection"
ACCEPTED_COLLECTION_WORKFLOWS = (COLLECTION_WORKFLOW, UNIFIED_COLLECTION_WORKFLOW)
ACCEPTED_COLLECTION_ARTIFACTS = (COLLECTION_ARTIFACT, UNIFIED_COLLECTION_ARTIFACT)
WORKFLOW_TO_COLLECTION_ARTIFACT = {
    COLLECTION_WORKFLOW: COLLECTION_ARTIFACT,
    UNIFIED_COLLECTION_WORKFLOW: UNIFIED_COLLECTION_ARTIFACT,
}

CANONICAL = {"initial_capital": "300", "slippage_bps": "0.5", "warmup_days": 30, "require_mature": True,
             "terms": None, "terms_override": None, "from_utc": None, "until_utc": None, "max_records": None}
# Coverage (engineering thresholds): every roster symbol must start/end within 5 days of the
# window edges and never be silent for more than 5 days (weekend + exchange holiday).
COVERAGE_EDGE_MS = 5 * DAY
COVERAGE_MAX_SILENCE_MS = 5 * DAY


def _utc_ms(iso_utc: str) -> int:
    return int(datetime.strptime(iso_utc, "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc).timestamp() * 1000)


# Official multi-day exchange holiday closures exceeding COVERAGE_MAX_SILENCE_MS (5d),
# declared explicitly per symbol with strict UTC window bounds and max silence cap.
# Any gap > 5d outside a declared window (or on any other symbol) stays FAIL-CLOSED.
DECLARED_EXCHANGE_HOLIDAY_GAPS = {
    "HK50": (
        {
            "name": "HKEX_LUNAR_NEW_YEAR_2025",
            "startUtc": "2025-01-27T18:00:00Z",
            "endUtc": "2025-02-03T06:00:00Z",
            "startMs": _utc_ms("2025-01-27T18:00:00Z"),
            "endMs": _utc_ms("2025-02-03T06:00:00Z"),
            "maxAllowedSilenceMs": 156 * HOUR,
        },
    ),
}

ASSET_CLASS = {
    "AAPL.US": "equity", "BTCUSD": "crypto", "ETHUSD": "crypto", "EURJPY": "fx", "EURUSD": "fx",
    "GBPUSD": "fx", "USDJPY": "fx", "USDHKD": "fx", "EURHKD": "fx", "GER40-F": "index_eu_us",
    "US500": "index_eu_us", "AMD.US": "equity", "NVDA.US": "equity", "AMZN.US": "equity",
    "GOOGL.US": "equity", "XOM.US": "equity", "JPM.US": "equity", "PLTR.US": "equity",
    "INTC.US": "equity", "TSLA.US": "equity", "MSFT.US": "equity", "META.US": "equity",
    "HK50": "index_asia", "JPN225-F": "index_asia", "NatGas": "energy",
    "SpotBrent": "energy", "SpotCrude": "energy", "XAGUSD": "metal", "XAUUSD": "metal",
}
FACTOR = {
    "AAPL.US": "EQUITY", "BTCUSD": "CRYPTO", "ETHUSD": "CRYPTO", "EURJPY": "JPY", "EURUSD": "USD",
    "GBPUSD": "USD", "USDJPY": "JPY", "USDHKD": "USD", "EURHKD": "EUR", "GER40-F": "INDEX_EU_US",
    "US500": "INDEX_EU_US", "AMD.US": "EQUITY", "NVDA.US": "EQUITY", "AMZN.US": "EQUITY",
    "GOOGL.US": "EQUITY", "XOM.US": "EQUITY", "JPM.US": "EQUITY", "PLTR.US": "EQUITY",
    "INTC.US": "EQUITY", "TSLA.US": "EQUITY", "MSFT.US": "EQUITY", "META.US": "EQUITY",
    "HK50": "INDEX_ASIA", "JPN225-F": "INDEX_ASIA", "NatGas": "ENERGY",
    "SpotBrent": "ENERGY", "SpotCrude": "ENERGY", "XAGUSD": "METAL", "XAUUSD": "METAL",
}
# Cross-check only (the quote asset itself always comes from the broker terms).
QUOTE_ASSET = {
    "AAPL.US": "USD", "BTCUSD": "USD", "ETHUSD": "USD", "EURJPY": "JPY", "EURUSD": "USD",
    "GBPUSD": "USD", "USDJPY": "JPY", "USDHKD": "HKD", "EURHKD": "HKD", "GER40-F": "EUR",
    "US500": "USD", "HK50": "HKD", "AMD.US": "USD", "NVDA.US": "USD", "AMZN.US": "USD",
    "GOOGL.US": "USD", "XOM.US": "USD", "JPM.US": "USD", "PLTR.US": "USD", "INTC.US": "USD",
    "TSLA.US": "USD", "MSFT.US": "USD", "META.US": "USD", "JPN225-F": "JPY", "NatGas": "USD",
    "SpotBrent": "USD", "SpotCrude": "USD", "XAGUSD": "USD", "XAUUSD": "USD",
}


def infer_asset_class(symbol: str) -> str:
    if symbol in ASSET_CLASS:
        return ASSET_CLASS[symbol]
    if symbol.endswith(".US"):
        return "equity"
    return "unknown"


def infer_factor(symbol: str) -> str:
    if symbol in FACTOR:
        return FACTOR[symbol]
    if symbol.endswith(".US"):
        return "EQUITY"
    return "UNKNOWN_" + symbol
CONTRACT_REQUIRED = ("Symbol", "QuoteAsset", "ObservedAtUtcMs", "MinimumUnits", "VolumeStepUnits", "MaximumUnits",
                     "LotUnits", "CommissionType", "PreciseRateWire", "MinimumCommissionType",
                     "PreciseMinimumWire", "PnlConversionFeeBps")
CONTRACT_FIELDS = CONTRACT_REQUIRED + ("MinimumCommissionAsset", "SwapCalculationType", "LongSwap", "ShortSwap",
                                       "PipPosition", "SwapPeriodHours", "SwapTimeUtcMinute", "TripleSwapWeekday",
                                       "ChargeSwapAtWeekends", "SkipSwapPeriods", "OriginalBrokerAuthenticated")


# EXP-Q1 passive per-ID registry (per-trade => private, sealed exactly like cycles.csv; never public).
EXP_Q1_SCHEMA = "mxm.expq1.passive_attribution.v1"
EXP_Q1_PRIVATE_FILES = ("exp_q1_opportunities.csv", "exp_q1_executed.csv", "exp_q1_manifest.json")
# ED60 forensic per-ID ledgers (per-trade => private, sealed exactly like cycles.csv; never public; opt-in only).
EXP_ED60_PRIVATE_FILES = ("exp_ed60_allocator.csv", "exp_ed60_positions.csv")


def fail(code: str, out: Path | None = None, extra: dict | None = None, exit_code: int = 1):
    if out is not None:
        write_json(out / "status.json", dict({"status": "FAILED_CLOSED", "code": code}, **(extra or {})))
    print("MXM_WAVE2_FAILED_CLOSED " + code, file=sys.stderr, flush=True)
    raise SystemExit(exit_code)


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def write_json(path: Path, value) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, indent=2, sort_keys=True, default=str) + "\n")


def iso(ms: int) -> str:
    return datetime.fromtimestamp(ms / 1000, timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def log(msg: str) -> None:
    print(msg, file=sys.stderr, flush=True)


def private_dir(path: Path) -> Path:
    path.mkdir(mode=0o700, parents=True, exist_ok=True)
    os.chmod(path, 0o700)
    return path


def safe_rel(rel: str) -> str:
    p = Path(rel)
    if not rel or p.is_absolute() or ".." in p.parts or "\\" in rel or rel.startswith("~"):
        raise SystemExit("MXM_WAVE2_UNSAFE_PATH")
    return p.as_posix()


GATE1_PREFLOW_ENGINE = "gate1_preflow_evidence_verify"


def evaluate_gate1_preflow(plan: dict, plain: Path, out: Path, repo) -> int:
    """Gate 1 (2026-12-24 17:43): run the cBot PreFlowMarketEvidence path on the AUTHENTIC decrypted Dev annual ticks.

    Dev window only (never OOS). The native harness (Mxm.Checks --gate1-preflow-authentic) streams the decrypted tick file
    in the private work dir and writes AGGREGATE counts only into out/ (no ticks, no prices, no ledgers)."""
    if plan.get("window") != "annual_2024_2025":
        fail("GATE1_PREFLOW_VERIFY_DEV_ONLY", out)
    ticks = plain / "annual-ticks.bin.gz"
    if not ticks.exists():
        fail("GATE1_PREFLOW_VERIFY_TICKS_NOT_FOUND", out)
    root = Path(repo) if repo else Path.cwd()
    dll = root / "tests" / "Mxm.Checks" / "bin" / "Release" / "net10.0" / "Mxm.Checks.dll"
    if not dll.exists():
        fail("GATE1_PREFLOW_VERIFY_HARNESS_NOT_BUILT", out)
    env = dict(os.environ)
    tmp = env.get("TMPDIR") or "/tmp"
    env.update(HOME=tmp, DOTNET_CLI_HOME=tmp, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1",
               DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1")
    dotnet = shutil.which("dotnet", path=env.get("PATH")) or (os.path.join(env.get("DOTNET_ROOT", ""), "dotnet"))
    res_json = out / "gate1-preflow-authentic.json"
    t0 = time.time()
    proc = subprocess.run([dotnet, "exec", str(dll), "--gate1-preflow-authentic", str(ticks), str(res_json)],
                          env=env, capture_output=True, text=True)
    tail = [ln for ln in (proc.stdout or "").splitlines() if ln.startswith("GATE1_PREFLOW_AUTHENTIC")]
    status = {"schema": "mxm.gate1.preflow-authentic-status.v1", "engine": GATE1_PREFLOW_ENGINE,
              "window": plan.get("window"), "exitCode": proc.returncode, "seconds": round(time.time() - t0, 1),
              "summaryLine": tail[-1] if tail else None, "ticksSha256": sha256_file(ticks),
              "stderrTail": (proc.stderr or "")[-2000:], "economicStatus": "UNDEMONSTRATED"}
    write_json(out / "gate1-preflow-authentic-status.json", status)
    print(json.dumps(status))
    return 0 if proc.returncode == 0 else 1


def load_plan() -> dict:
    raw = os.environ.get("MXM_WAVE2_PLAN", "").strip()
    if not raw:
        return {"engine": "clean_slate_mhtsr", "window": "annual_2024_2025", "source": {"kind": "EXPLICIT_PLAIN_ROOT"}}
    try:
        plan = json.loads(raw)
    except ValueError:
        raise SystemExit("MXM_WAVE2_PLAN_INVALID_JSON")
    if plan.get("engine") not in ("legacy_paired_symmetric", "no_offer_census", "clean_slate_mhtsr", GATE1_PREFLOW_ENGINE):
        raise SystemExit("MXM_WAVE2_PLAN_ENGINE_INVALID")
    if plan.get("window") not in ("annual_2024_2025", "oos_2025_2026_present"):
        raise SystemExit("MXM_WAVE2_PLAN_WINDOW_INVALID")
    if plan.get("engine") == GATE1_PREFLOW_ENGINE and plan.get("window") != "annual_2024_2025":
        raise SystemExit("MXM_GATE1_PREFLOW_VERIFY_DEV_ONLY")
    return plan


# --------------------------------------------------------------------------- git (B1, m13)
def minimal_env(extra: dict | None = None) -> dict:
    """Environment for git: no custody key, no token, no inherited secrets."""
    home = os.environ.get("MXM_WAVE2_GIT_HOME") or tempfile.mkdtemp(prefix="mxm-git-home-")
    env = {"PATH": os.environ.get("PATH", "/usr/local/bin:/usr/bin:/bin"), "HOME": home, "LC_ALL": "C",
           "GIT_TERMINAL_PROMPT": "0", "GIT_CONFIG_NOSYSTEM": "1", "GIT_ASKPASS": "/bin/false"}
    if extra:
        env.update(extra)
    return env


def git(repo: Path, *args: str, binary: bool = False, env: dict | None = None):
    p = subprocess.run(["git", "-C", str(repo), *args], stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                       env=env or minimal_env())
    if p.returncode != 0:
        raise subprocess.CalledProcessError(p.returncode, "git " + args[0])  # never echo args/stderr
    return p.stdout if binary else p.stdout.decode()


def token_header_env(token: str, url_prefix: str) -> dict:
    basic = base64.b64encode(("x-access-token:" + token).encode()).decode("ascii")
    return minimal_env({"GIT_CONFIG_COUNT": "1",
                        "GIT_CONFIG_KEY_0": "http." + url_prefix + ".extraheader",
                        "GIT_CONFIG_VALUE_0": "AUTHORIZATION: basic " + basic})


def redact(text: str, secrets) -> str:
    for s in secrets:
        if s:
            text = text.replace(s, "***")
    return text


def git_fetch(repo: Path, spec: str, label: str) -> None:
    if not re.fullmatch(r"[A-Za-z0-9._/+:\-]{1,200}", spec):
        raise SystemExit("MXM_WAVE2_FETCH_SPEC_INVALID")
    url = git(repo, "remote", "get-url", "origin").strip()
    u = urllib.parse.urlsplit(url)
    if u.scheme not in ("https", "http") or "@" in u.netloc or not u.netloc:
        raise SystemExit("MXM_WAVE2_ORIGIN_URL_UNSUPPORTED")
    token = os.environ.get("GH_TOKEN", "")
    env = token_header_env(token, u.scheme + "://" + u.netloc + "/") if token else minimal_env()
    p = subprocess.run(["git", "-C", str(repo), "fetch", "--no-tags", "--depth=1", "origin", spec],
                       stdout=subprocess.PIPE, stderr=subprocess.PIPE, env=env)
    if p.returncode != 0:
        basic = base64.b64encode(("x-access-token:" + token).encode()).decode("ascii") if token else ""
        tail = redact(p.stderr.decode(errors="replace"), [token, basic]).strip().splitlines()[-1:] or [""]
        log("MXM_WAVE2_CUSTODY_FETCH_FAILED " + label + " :: " + tail[0][:200])
        raise SystemExit("MXM_WAVE2_CUSTODY_FETCH_FAILED:" + label)


def resolve_ref(repo: Path, branch: str, fetch: bool = True) -> str:
    for ref in ("refs/remotes/origin/" + branch, "refs/heads/" + branch):
        try:
            return git(repo, "rev-parse", "--verify", "--quiet", ref + "^{commit}").strip()
        except subprocess.CalledProcessError:
            continue
    if fetch:
        git_fetch(repo, "+refs/heads/" + branch + ":refs/remotes/origin/" + branch, branch)
        return resolve_ref(repo, branch, fetch=False)
    raise SystemExit("MXM_WAVE2_CUSTODY_REF_MISSING:" + branch)


def ensure_commit(repo: Path, sha: str) -> str:
    if not re.fullmatch(r"[0-9a-f]{40}", sha or ""):
        raise SystemExit("MXM_WAVE2_COMMIT_ID_INVALID")
    try:
        git(repo, "cat-file", "-e", sha + "^{commit}")
    except subprocess.CalledProcessError:
        git_fetch(repo, sha, sha[:12])
        git(repo, "cat-file", "-e", sha + "^{commit}")
    return sha


def export_tree(repo: Path, commit: str, prefix: str, dest: Path) -> None:
    """Materialize <commit>:<prefix> into dest using git archive (read-only on the repo)."""
    data = git(repo, "archive", "--format=tar", commit + ":" + prefix, binary=True)
    private_dir(dest)
    with tarfile.open(fileobj=io.BytesIO(data)) as tar:
        for m in tar.getmembers():
            safe_rel(m.name.rstrip("/") or "x")
            if m.issym() or m.islnk() or m.isdev():
                raise SystemExit("MXM_WAVE2_ARCHIVE_LINK_OR_DEVICE")
        tar.extractall(dest, filter="data")


def find_repo(explicit):
    for cand in (explicit, os.environ.get("MXM_WAVE2_REPO"), os.environ.get("GITHUB_WORKSPACE"), os.getcwd(),
                 str(HERE.parent)):
        if cand and (Path(cand) / ".git").exists():
            return Path(cand)
    return None


def bounded_restore(folder: Path, target: Path, key: bytes, run: str, study: str,
                    source_sha: str, protocol_sha: str) -> dict:
    """Mirror of research/bounded_result_restore.restore (MXM_BOUNDED_FILE_CHECKPOINT_V1)."""
    from research.custody import unseal_new  # type: ignore
    receipt = json.loads((folder / "checkpoint-receipt.json").read_text())
    if receipt["Schema"] != "MXM_BOUNDED_FILE_CHECKPOINT_V1" or receipt["RunId"] != str(run) \
            or receipt["Study"] != study or receipt["Complete"] is not True \
            or receipt["SourceSha256"] != source_sha or receipt["ProtocolSha256"] != protocol_sha:
        raise SystemExit("MXM_WAVE2_BOUNDED_RESTORE_EXACT_AUTHORITY")
    cipher = folder / "manifest.sealed"
    if sha256_file(cipher) != receipt["ManifestCipherSha256"]:
        raise SystemExit("MXM_WAVE2_BOUNDED_RESTORE_MANIFEST_CIPHER")
    manifest = json.loads(gzip.decompress(unseal_new(cipher.read_bytes(), key, str(run))))
    if manifest != {k: v for k, v in receipt.items() if k != "ManifestCipherSha256"}:
        raise SystemExit("MXM_WAVE2_BOUNDED_RESTORE_AUTHENTIC_MANIFEST")
    if target.exists():
        shutil.rmtree(target)
    private_dir(target)
    result = {}
    for f in manifest["Files"]:
        rel = safe_rel(f["Path"])
        path = target / rel
        path.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
        with path.open("xb") as w:
            for p in f["Parts"]:
                part = folder / safe_rel(p["File"])
                if sha256_file(part) != p["CipherSha256"]:
                    raise SystemExit("MXM_WAVE2_BOUNDED_RESTORE_PART_CIPHER")
                plain = gzip.decompress(unseal_new(part.read_bytes(), key, str(run)))
                if len(plain) != p["Bytes"] or hashlib.sha256(plain).hexdigest() != p["PlainSha256"]:
                    raise SystemExit("MXM_WAVE2_BOUNDED_RESTORE_PART_PLAIN")
                w.write(plain)
        if sha256_file(path) != f["Sha256"]:
            raise SystemExit("MXM_WAVE2_BOUNDED_RESTORE_COMPLETE_FILE")
        result[f["Path"]] = f["Sha256"]
    return result


def custody_key() -> bytes:
    key = os.environ.get("R3_CUSTODY_PRIVATE_KEY_PEM", "").encode()
    if not key.strip():
        raise SystemExit("MXM_WAVE2_CUSTODY_KEY_MISSING")
    return key


def prepare_annual(work: Path, repo: Path) -> dict:
    """Fetch (authenticated, shallow) and decrypt the custodied annual cache into work/plain."""
    key = custody_key()
    plain = private_dir(work / "plain")
    prov = {"kind": "EXISTING_CUSTODY", "branches": {}, "files": {}, "verified": False}
    protocol_sha = sha256_file(repo / "ops" / "annual-prepared-monetary-cache-20261215.json")

    ic = resolve_ref(repo, CACHE_BRANCH)
    prov["branches"][CACHE_BRANCH] = ic
    idx_dir = work / "index-evidence"
    export_tree(repo, ic, "evidence/annual-prepared-monetary-cache", idx_dir)
    index = json.loads((idx_dir / "index.json").read_text())
    if not index.get("Complete") or [m["Month"] for m in index["Months"]] != CACHE_MONTHS:
        raise SystemExit("MXM_WAVE2_CACHE_INDEX_INCOMPLETE")

    sc = ensure_commit(repo, index["SharedCommit"])
    sdir = work / "shared-evidence"
    export_tree(repo, sc, "evidence/annual-prepared-monetary-cache/shared", sdir)
    shared_binding = json.loads((sdir / "shared-binding.json").read_text())
    if list(shared_binding.get("Symbols") or []) != ANNUAL_SYMBOLS:  # m9: roster bound to custody
        raise SystemExit("MXM_WAVE2_ROSTER_MISMATCH_SHARED_BINDING")
    shared_out = work / "shared-restored"
    bounded_restore(sdir / "cipher", shared_out, key, CACHE_RUN, CACHE_STUDY,
                    sha256_file(sdir / "shared-binding.json"), protocol_sha)
    for n in ("h1/source.json", "m15.json", "terms.json", "currency-graph.json", "frozen.json", "coverage.json", "cycle-bank.json"):
        if (shared_out / n).exists():
            dst = plain / "shared" / n
            dst.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
            shutil.copyfile(shared_out / n, dst)
            prov["files"]["shared/" + n] = sha256_file(dst)
    prov["branches"][CACHE_BRANCH + "-shared"] = sc
    prov["sharedBinding"] = {k: shared_binding.get(k) for k in ("Symbols", "H1Bars", "M15Bars", "PrefixTicksSha256")}

    pc = resolve_ref(repo, PREFIX_BRANCH)
    prov["branches"][PREFIX_BRANCH] = pc
    src = work / "prefix-evidence"
    export_tree(repo, pc, "evidence/annual-monetary-causes", src)
    receipt = json.loads((src / "prepared-input-cache" / "checkpoint-receipt.json").read_text())
    prefix_out = work / "prefix-restored"
    # m10: the receipt fields are self-referential; authenticity rests on AEAD + PREFIX_TICKS_SHA below.
    bounded_restore(src / "prepared-input-cache", prefix_out, key, PREFIX_RUN, PREFIX_STUDY,
                    receipt["SourceSha256"], receipt["ProtocolSha256"])
    if sha256_file(prefix_out / "ticks.bin.gz") != PREFIX_TICKS_SHA:
        raise SystemExit("MXM_WAVE2_PREFIX_TICKS_SHA_MISMATCH")
    for pn in ("terms.json", "frozen.json", "coverage.json", "cycle-bank.json"):
        if (prefix_out / pn).exists():
            shutil.copyfile(prefix_out / pn, plain / pn)
            prov["files"][pn] = sha256_file(plain / pn)

    annual = plain / "annual-ticks.bin.gz"
    with annual.open("wb") as out:
        with (prefix_out / "ticks.bin.gz").open("rb") as f:
            shutil.copyfileobj(f, out)
        for rec in index["Months"]:
            month = rec["Month"]
            commit = ensure_commit(repo, rec["Commit"])
            mdir = work / ("month-" + month)
            export_tree(repo, commit, "evidence/annual-prepared-monetary-cache/" + month, mdir)
            binding = json.loads((mdir / "month-binding.json").read_text())
            part = work / ("month-" + month + "-restored")
            got = bounded_restore(mdir / "cipher", part, key, CACHE_RUN, CACHE_STUDY,
                                  sha256_file(mdir / "month-binding.json"), protocol_sha)
            if got != binding["Files"]:
                raise SystemExit("MXM_WAVE2_MONTH_BYTES:" + month)
            with (part / "ticks.bin.gz").open("rb") as f:
                shutil.copyfileobj(f, out)
            prov["branches"][CACHE_BRANCH + "-" + month] = commit
            shutil.rmtree(mdir)
            shutil.rmtree(part)
    shutil.rmtree(prefix_out)
    prov["files"]["annual-ticks.bin.gz"] = sha256_file(annual)
    prov["window"] = [iso(ANNUAL_FROM), iso(ANNUAL_UNTIL)]
    prov["roster"] = ANNUAL_SYMBOLS
    prov["verified"] = True  # every byte passed AEAD + cipher/plain SHA-256 + manifest equality
    write_json(work / "prepare-provenance.json", prov)
    return prov


# --------------------------------------------------------------------------- OOS collection (M5)
class _NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def gh_api(path: str, token: str):
    base = os.environ.get("MXM_WAVE2_GH_API", "https://api.github.com").rstrip("/")
    b = urllib.parse.urlsplit(base)
    if not (b.scheme == "https" or (b.scheme == "http" and b.hostname in ("127.0.0.1", "localhost"))):
        raise SystemExit("MXM_WAVE2_GH_API_BASE_INVALID")
    req = urllib.request.Request(base + path, headers={
        "Authorization": "Bearer " + token, "Accept": "application/vnd.github+json",
        "X-GitHub-Api-Version": "2022-11-28", "User-Agent": "mxm-wave2-custody-eval"})
    opener = urllib.request.build_opener(_NoRedirect)
    try:
        with opener.open(req, timeout=120) as resp:
            return resp.status, dict(resp.headers), resp.read()
    except urllib.error.HTTPError as e:
        if e.code in (301, 302, 303, 307, 308):
            return e.code, dict(e.headers), b""
        raise SystemExit("MXM_WAVE2_GH_API_HTTP_%d" % e.code)
    except urllib.error.URLError:
        raise SystemExit("MXM_WAVE2_GH_API_UNREACHABLE")


def download_unauthenticated(url: str, dest: Path) -> None:
    u = urllib.parse.urlsplit(url)
    if not (u.scheme == "https" or (u.scheme == "http" and u.hostname in ("127.0.0.1", "localhost"))):
        raise SystemExit("MXM_WAVE2_ARTIFACT_REDIRECT_INVALID")
    req = urllib.request.Request(url, headers={"User-Agent": "mxm-wave2-custody-eval"})  # no token to storage
    try:
        with urllib.request.urlopen(req, timeout=600) as resp, open(dest, "wb") as f:
            shutil.copyfileobj(resp, f, 1 << 20)
    except urllib.error.URLError:
        raise SystemExit("MXM_WAVE2_ARTIFACT_DOWNLOAD_FAILED")


def parse_collection_run_ids(raw: str) -> list[str]:
    """MAI-22: accept either a single run id or comma-separated multi-chunk run ids."""
    parts = [p.strip() for p in str(raw or "").split(",") if p.strip()]
    if not parts or any(not re.fullmatch(r"[0-9]{6,20}", p) for p in parts) or len(set(parts)) != len(parts):
        raise SystemExit("MXM_WAVE2_COLLECTION_RUN_ID_INVALID")
    return parts


def _download_collection_run(repo_name: str, token: str, rid: str, dest_dir: Path) -> tuple[Path, str | None]:
    _, _, body = gh_api("/repos/%s/actions/runs/%s" % (repo_name, rid), token)
    run = json.loads(body)
    expected_artifact = WORKFLOW_TO_COLLECTION_ARTIFACT.get(run.get("path"))
    if not expected_artifact or run.get("status") != "completed" \
            or run.get("conclusion") != "success" or (run.get("repository") or {}).get("full_name") != repo_name:
        raise SystemExit("MXM_WAVE2_COLLECTION_RUN_NOT_ACCEPTABLE")
    _, _, body = gh_api("/repos/%s/actions/runs/%s/artifacts?per_page=100" % (repo_name, rid), token)
    arts = [a for a in json.loads(body).get("artifacts", []) if a.get("name") == expected_artifact and not a.get("expired")]
    if len(arts) != 1:
        raise SystemExit("MXM_WAVE2_COLLECTION_ARTIFACT_MISSING_OR_AMBIGUOUS")
    dl = urllib.parse.urlsplit(arts[0]["archive_download_url"])
    code, headers, body = gh_api(dl.path + (("?" + dl.query) if dl.query else ""), token)
    private_dir(dest_dir)
    zpath = dest_dir / "artifact.zip"
    if code in (301, 302, 303, 307, 308):
        download_unauthenticated(headers.get("Location") or headers.get("location") or "", zpath)
    else:
        zpath.write_bytes(body)
    art = private_dir(dest_dir / "artifact")
    with zipfile.ZipFile(zpath) as z:
        for info in z.infolist():
            rel = safe_rel(info.filename.rstrip("/") or "x")
            if info.is_dir():
                continue
            dst = art / rel
            dst.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
            with z.open(info) as src, open(dst, "wb") as f:
                shutil.copyfileobj(src, f)
    return art, run.get("head_sha")


def prepare_oos(work: Path, plan: dict) -> dict:
    from research.custody import unseal_new  # type: ignore
    key = custody_key()
    token = os.environ.get("GH_TOKEN", "")
    if not token:
        raise SystemExit("MXM_WAVE2_GH_TOKEN_MISSING")
    repo_name = os.environ.get("GITHUB_REPOSITORY", "")
    if not re.fullmatch(r"[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+", repo_name):
        raise SystemExit("MXM_WAVE2_GITHUB_REPOSITORY_INVALID")
    rids = parse_collection_run_ids(str(plan.get("source", {}).get("collectionRunId", "")))
    oos = private_dir(work / "oos")
    chunks = []
    for rid in rids:
        art, head_sha = _download_collection_run(repo_name, token, rid, oos / ("chunk-" + rid))
        chunks.append((art, rid, head_sha))
    return stage_collections(chunks, work, unseal_new, key, plan)


OOS_START_MS = ANNUAL_UNTIL  # 2025-10-01T00:00:00Z
OOS_PLAN_END_DEFAULT = "2026-12-17"  # workflow plan source.endUtc for oos_2025_2026_present


def oos_plan_bounds(plan: dict) -> tuple[int, int]:
    src = plan.get("source") or {}
    start = parse_utc(str(src.get("startUtc") or "2025-10-01") + ("T00:00:00Z" if len(str(src.get("startUtc") or "2025-10-01")) == 10 else ""))
    end_s = str(src.get("endUtc") or OOS_PLAN_END_DEFAULT)
    end = parse_utc(end_s + ("T00:00:00Z" if len(end_s) == 10 else ""))
    return start, end


def check_oos_contract(plan: dict, coll_plan: dict, h1_symbols=None, m5_symbols=None, coverage_symbols=None) -> dict:
    """N2: an OOS collection must match the OOS plan window and the planned symbol roster exactly."""
    if plan.get("window") != "oos_2025_2026_present" or (plan.get("source") or {}).get("kind") != "NEW_D1_D4_COLLECTION":
        raise SystemExit("MXM_WAVE2_OOS_PLAN_MISMATCH")
    p_start, p_end = oos_plan_bounds(plan)
    try:
        c_start, c_end = int(coll_plan.get("startMs")), int(coll_plan.get("endMs"))
    except (TypeError, ValueError):
        raise SystemExit("MXM_WAVE2_OOS_COLLECTION_WINDOW_MISSING")
    if c_start < OOS_START_MS or c_start < p_start:
        raise SystemExit("MXM_WAVE2_OOS_COLLECTION_STARTS_BEFORE_OOS_WINDOW")
    if c_start != p_start:
        raise SystemExit("MXM_WAVE2_OOS_COLLECTION_START_DOES_NOT_MATCH_PLAN")
    if c_start >= c_end:
        raise SystemExit("MXM_WAVE2_OOS_COLLECTION_WINDOW_INVALID")
    if c_end != p_end:
        raise SystemExit("MXM_WAVE2_OOS_COLLECTION_END_DOES_NOT_MATCH_PLAN")
    planned = set(coll_plan.get("symbols") or [])
    if not planned:
        raise SystemExit("MXM_WAVE2_OOS_COLLECTION_SYMBOLS_MISSING")
    for name, got in (("H1_BARS", h1_symbols), ("M5_BARS", m5_symbols), ("COVERAGE", coverage_symbols)):
        if got is not None and set(got) != planned:
            raise SystemExit("MXM_WAVE2_OOS_SYMBOL_SET_MISMATCH_" + name)
    if not set(ANNUAL_SYMBOLS) <= planned:
        raise SystemExit("MXM_WAVE2_OOS_PLANNED_ROSTER_INCOMPLETE")
    return {"plannedSymbols": sorted(planned), "collectionWindowMs": [c_start, c_end], "planWindowMs": [p_start, p_end]}


_RUN_ID_RE = re.compile(r"[0-9]{6,20}")
_SHA256_RE = re.compile(r"[0-9a-f]{64}")


def _read_root_sha256sums(root: Path) -> dict:
    """Parse and fully verify the dispatched artifact root SHA256SUMS (every listed file, digest match)."""
    sums_path = root / "SHA256SUMS"
    if not sums_path.is_file():
        raise SystemExit("MXM_WAVE2_COLLECTION_SHA256SUMS_MISMATCH")
    sums: dict = {}
    for line in sums_path.read_text().splitlines():
        if not line.strip():
            continue
        parts = line.split(None, 1)
        if len(parts) != 2 or not _SHA256_RE.fullmatch(parts[0]):
            raise SystemExit("MXM_WAVE2_COLLECTION_SHA256SUMS_MISMATCH")
        rel = safe_rel(parts[1].strip())
        if rel in sums and sums[rel] != parts[0]:
            raise SystemExit("MXM_WAVE2_COLLECTION_SHA256SUMS_MISMATCH")
        sums[rel] = parts[0]
    for rel, digest in sums.items():
        if not (root / rel).is_file() or sha256_file(root / rel) != digest:
            raise SystemExit("MXM_WAVE2_COLLECTION_SHA256SUMS_MISMATCH")
    return sums


def _authorize_resumed_chunk(cdir: Path, rid: str, manifest: dict, chunk_sums: dict) -> bool:
    """Fail-closed authorization of a unified chunk sealed by a PRIOR run (resumed collection).

    Real schema (mxm_unified_workflow_helpers.run_resumable_collection, artifact of run 51848628701):
      * top-level chunk-manifest.json: "resumedFromPriorArtifact": bool; each chunks[] entry has "resumed": bool.
        The top-level manifest carries NO runId and NO priorRunId; the dispatched run id is the run whose
        artifact was downloaded (checked by the caller against the GitHub API).
      * chunk manifest.json keeps the "runId" of the run that sealed it; resumed chunks are byte copies.
    Returns True only if every condition holds; raises a specific error for a declared-resume violation;
    returns False when the artifact does not declare a resume at all (caller keeps the legacy rejection).
    """
    root = cdir.parent
    dname = cdir.name
    cm_path = root / "chunk-manifest.json"
    if not re.fullmatch(r"chunk-[0-9]{3,}", dname) or (root / "manifest.json").is_file() or not cm_path.is_file():
        return False  # flat legacy layout or not a unified chunk: unchanged behaviour
    try:
        cm = json.loads(cm_path.read_text(encoding="utf-8"))
    except ValueError:
        return False
    if not isinstance(cm, dict):
        return False
    top_flag = cm.get("resumedFromPriorArtifact", False)
    entries = cm.get("chunks")
    entry = None
    if isinstance(entries, list):
        matches = [e for e in entries if isinstance(e, dict) and e.get("dir") == dname]
        if len(matches) > 1:
            raise SystemExit("MXM_WAVE2_RESUMED_CHUNK_ENTRY_AMBIGUOUS")
        entry = matches[0] if matches else None
    entry_flag = entry.get("resumed", False) if entry is not None else False
    if top_flag is False and entry_flag is False:
        return False  # no resume declared: legacy MXM_WAVE2_COLLECTION_MANIFEST_NOT_SEALED_FOR_RUN
    if top_flag is not True:
        raise SystemExit("MXM_WAVE2_RESUMED_CHUNK_TOP_FLAG_INVALID")
    if entry is None:
        raise SystemExit("MXM_WAVE2_RESUMED_CHUNK_NOT_LISTED")
    if entry_flag is not True:
        raise SystemExit("MXM_WAVE2_RESUMED_CHUNK_NOT_MARKED_RESUMED")
    if cm.get("readOnly") is not True or cm.get("orderExecutionAllowed") is not False:
        raise SystemExit("MXM_WAVE2_UNIFIED_CHUNK_MANIFEST_INVALID")
    if "runId" in cm and (type(cm.get("runId")) is not str or cm.get("runId") != rid):
        raise SystemExit("MXM_WAVE2_COLLECTION_TOP_MANIFEST_NOT_SEALED_FOR_RUN")
    idx = entry.get("chunkIndex")
    if type(idx) is not int or idx < 0 or idx >= len(entries) or dname != "chunk-%03d" % idx or entries[idx] is not entry:
        raise SystemExit("MXM_WAVE2_UNIFIED_CHUNK_INDEX_INVALID")
    if entry.get("complete") is not True:
        raise SystemExit("MXM_WAVE2_RESUMED_CHUNK_INCOMPLETE")

    chunk_rid = manifest.get("runId")
    if type(chunk_rid) is not str or not _RUN_ID_RE.fullmatch(chunk_rid) or chunk_rid == rid:
        raise SystemExit("MXM_WAVE2_RESUMED_CHUNK_RUN_ID_INVALID")
    # Optional explicit prior-run declaration (absent in the real schema): if present it must pin the chunk runId.
    declared = [cm[k] for k in ("priorRunId", "resumeFromRunId") if k in cm]
    for prior in declared:
        if type(prior) is not str or not _RUN_ID_RE.fullmatch(prior) or prior == rid:
            raise SystemExit("MXM_WAVE2_RESUMED_PRIOR_RUN_ID_INVALID")
        if prior != chunk_rid:
            raise SystemExit("MXM_WAVE2_RESUMED_CHUNK_RUN_ID_NOT_DECLARED_PRIOR")

    # Cryptographic coverage by the DISPATCHED run's root SHA256SUMS.
    root_sums = _read_root_sha256sums(root)
    if "chunk-manifest.json" not in root_sums:
        raise SystemExit("MXM_WAVE2_RESUMED_CHUNK_NOT_COVERED_BY_ROOT_SHA256SUMS")
    present = sorted(p.relative_to(root).as_posix() for p in cdir.rglob("*") if p.is_file())
    for rel in present:
        if rel not in root_sums:
            raise SystemExit("MXM_WAVE2_RESUMED_CHUNK_NOT_COVERED_BY_ROOT_SHA256SUMS")
    for required in (dname + "/manifest.json", dname + "/SHA256SUMS"):
        if required not in root_sums:
            raise SystemExit("MXM_WAVE2_RESUMED_CHUNK_NOT_COVERED_BY_ROOT_SHA256SUMS")
    files = manifest.get("files")
    if not isinstance(files, dict) or not files:
        raise SystemExit("MXM_WAVE2_RESUMED_CHUNK_FILES_INVALID")
    for rel, meta in files.items():
        if not isinstance(meta, dict) or not isinstance(meta.get("sealed"), str):
            raise SystemExit("MXM_WAVE2_RESUMED_CHUNK_FILES_INVALID")
        sealed_rel = safe_rel(meta["sealed"])
        if chunk_sums.get(sealed_rel) != meta.get("sealedSha256"):
            raise SystemExit("MXM_WAVE2_COLLECTION_SEALED_HASH")
        sp = cdir / sealed_rel
        if not sp.is_file() or (dname + "/" + sealed_rel) not in root_sums:
            raise SystemExit("MXM_WAVE2_RESUMED_CHUNK_NOT_COVERED_BY_ROOT_SHA256SUMS")
        # Envelope header (plaintext JSON, no decryption): binds ciphertext to the sealing run id.
        try:
            env = json.loads(sp.read_bytes())
        except ValueError:
            raise SystemExit("MXM_WAVE2_RESUMED_CHUNK_ENVELOPE_INVALID")
        if not isinstance(env, dict) or env.get("version") != 2 \
                or env.get("namespace") != "MXM_NEW_PEPPERSTONE_READ_ONLY_SOURCE" \
                or env.get("workflowRunId") != chunk_rid:
            raise SystemExit("MXM_WAVE2_RESUMED_CHUNK_ENVELOPE_RUN_MISMATCH")
    if "manifest.json" not in chunk_sums:
        raise SystemExit("MXM_WAVE2_RESUMED_CHUNK_NOT_COVERED_BY_ROOT_SHA256SUMS")

    st = manifest.get("status") or {}
    if isinstance(st, dict) and "oos_rows_seen" in st:
        v = st.get("oos_rows_seen")
        if type(v) is not int or v != 0:
            raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_OOS_BOUNDARY_VIOLATION")
    return True



def _chunk_seal_run_id(ch: dict) -> str:
    """AEAD/AAD run id of a verified chunk: the run that sealed it (differs from the dispatched run only for an authorized resumed chunk)."""
    mrid = (ch.get("manifest") or {}).get("runId")
    if type(mrid) is str and mrid != str(ch["rid"]):
        return mrid
    return ch["rid"]




def _verify_chunk_manifest(art: Path, rid: str) -> tuple[dict, dict, dict]:
    sums = {}
    for line in (art / "SHA256SUMS").read_text().splitlines():
        if line.strip():
            digest, rel = line.split(None, 1)
            sums[safe_rel(rel.strip())] = digest
    for rel, digest in sums.items():
        if sha256_file(art / rel) != digest:
            raise SystemExit("MXM_WAVE2_COLLECTION_SHA256SUMS_MISMATCH")
    manifest = json.loads((art / "manifest.json").read_text())
    if manifest.get("sealed") is not True or str(manifest.get("runId")) != rid:
        # Resumed collection chunks keep the runId of the run that sealed them. They are accepted only
        # when the dispatched run's own top-level manifest declares them resumed and the dispatched
        # run's root SHA256SUMS covers them (see _authorize_resumed_chunk). Otherwise unchanged rejection.
        if not (manifest.get("sealed") is True and _authorize_resumed_chunk(art, rid, manifest, sums)):
            raise SystemExit("MXM_WAVE2_COLLECTION_MANIFEST_NOT_SEALED_FOR_RUN")
    st = manifest.get("status") or {}
    mode = (st.get("plan") or {}).get("mode")
    if st.get("complete") is not True or mode not in ("h1_m5_bid_ask", "full_session_ticks"):
        raise SystemExit("MXM_WAVE2_COLLECTION_NOT_COMPLETE_D1_OR_D2")
    return sums, manifest, st


def _merge_csv_bar_files(src_with_bounds: list[tuple[Path, int, int]], dst_path: Path) -> None:
    """MAI-23 M1: merge CSV bar chunks with strict per-chunk [startMs, endMs) bounds & zero duplicate open_ms."""
    header = None
    seen_ms = set()
    rows = []
    for p, c_start, c_end in src_with_bounds:
        with open(p, newline="") as f:
            r = csv.reader(f)
            h = next(r, None)
            if h is None:
                continue
            if header is None:
                header = h
            for row in r:
                if not row:
                    continue
                oms = int(row[0])
                if not (c_start <= oms < c_end):
                    raise SystemExit("MXM_WAVE2_OOS_CHUNK_BAR_OUT_OF_BOUNDS")
                if oms in seen_ms:
                    raise SystemExit("MXM_WAVE2_OOS_CHUNK_DUPLICATE_BAR")
                seen_ms.add(oms)
                rows.append((oms, row))
    rows.sort(key=lambda x: x[0])
    dst_path.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
    with open(dst_path, "w", newline="") as f:
        w = csv.writer(f)
        if header is not None:
            w.writerow(header)
        for _, row in rows:
            w.writerow(row)


def _cov_counter(v) -> int:
    """MAI-25 R3-m3: coverage counters must be genuine non-bool integers (or integral finite floats)."""
    if isinstance(v, bool):
        raise SystemExit("MXM_WAVE2_OOS_CHUNK_COVERAGE_SCHEMA_MISMATCH")
    if isinstance(v, int):
        return v
    if isinstance(v, float) and math.isfinite(v) and v == int(v):
        return int(v)
    raise SystemExit("MXM_WAVE2_OOS_CHUNK_COVERAGE_SCHEMA_MISMATCH")


def _merge_coverage_json_files(src_paths: list[Path], dst_path: Path) -> None:
    """MAI-23/24 B3 + R2-M2: merge D1/D2 coverage files with strict schema homogeneity across ALL chunks 1..N (never silently drop chunks)."""
    objs = [json.loads(p.read_text()) for p in src_paths]
    if not objs:
        raise SystemExit("MXM_WAVE2_OOS_CHUNK_EMPTY_COVERAGE")
    if all(isinstance(o, list) for o in objs):
        merged = []
        for o in objs:
            if len(o) == 0:
                raise SystemExit("MXM_WAVE2_OOS_CHUNK_EMPTY_COVERAGE")
            merged.extend(o)
    elif all(isinstance(o, dict) for o in objs):
        base_keys = set(objs[0].keys())
        for o in objs[1:]:
            if set(o.keys()) != base_keys:
                raise SystemExit("MXM_WAVE2_OOS_CHUNK_COVERAGE_SCHEMA_MISMATCH")
            for k in base_keys:
                if type(o[k]) is not type(objs[0][k]):
                    raise SystemExit("MXM_WAVE2_OOS_CHUNK_COVERAGE_SCHEMA_MISMATCH")
        merged = dict(objs[0])
        top_counters = ("incompleteLeaves", "providerNoQuotesLeaves", "h1Bars", "m5Bars", "ticks")
        side_counters = ("ticks", "incompleteLeaves", "providerNoQuotesLeaves")
        for k in sorted(base_keys, key=str):
            v0 = objs[0][k]
            kl = k.lower() if isinstance(k, str) else k
            if kl in ("bid", "ask") or k == "leaves":
                # MAI-25 R3-B1: case-insensitive side merge (collector writes UPPERCASE "BID"/"ASK"); original casing preserved
                if isinstance(v0, list):
                    merged_side = []
                    for o in objs:
                        if len(o[k]) == 0:
                            raise SystemExit("MXM_WAVE2_OOS_CHUNK_EMPTY_COVERAGE")
                        merged_side.extend(o[k])
                    merged[k] = merged_side
                elif isinstance(v0, dict) and k != "leaves":
                    sub_keys = set(v0.keys())
                    for o in objs[1:]:
                        if set(o[k].keys()) != sub_keys:
                            raise SystemExit("MXM_WAVE2_OOS_CHUNK_COVERAGE_SCHEMA_MISMATCH")
                        for sk in sub_keys:
                            if type(o[k][sk]) is not type(v0[sk]):
                                raise SystemExit("MXM_WAVE2_OOS_CHUNK_COVERAGE_SCHEMA_MISMATCH")
                    m_side = dict(v0)
                    for sk in sub_keys:
                        if sk in side_counters:
                            # MAI-25 R3-m3: strict numeric counters
                            m_side[sk] = sum(_cov_counter(o[k][sk]) for o in objs)
                        elif isinstance(v0[sk], list):
                            # MAI-25 R3-m3: concatenate nested lists across ALL chunks
                            m_side[sk] = [x for o in objs for x in o[k][sk]]
                        elif isinstance(v0[sk], dict):
                            if any(o[k][sk] != v0[sk] for o in objs[1:]):
                                raise SystemExit("MXM_WAVE2_OOS_CHUNK_COVERAGE_SCHEMA_MISMATCH")
                    merged[k] = m_side
                else:
                    raise SystemExit("MXM_WAVE2_OOS_CHUNK_COVERAGE_SCHEMA_MISMATCH")
            elif k in top_counters:
                merged[k] = sum(_cov_counter(o[k]) for o in objs)
            elif isinstance(v0, (list, dict)):
                # MAI-25 R3-B1: never silently keep only objs[0] for unknown list/dict keys
                if any(o[k] != v0 for o in objs[1:]):
                    raise SystemExit("MXM_WAVE2_OOS_CHUNK_COVERAGE_SCHEMA_MISMATCH")
    else:
        raise SystemExit("MXM_WAVE2_OOS_CHUNK_COVERAGE_SCHEMA_MISMATCH")
    dst_path.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
    write_json(dst_path, merged)


def _merge_gap_json_files(src_paths: list[Path], dst_path: Path) -> None:
    objs = [json.loads(p.read_text()) for p in src_paths]
    if all(isinstance(o, dict) and isinstance(o.get("gaps"), list) for o in objs):
        merged = dict(objs[0])
        gaps_all = [g for o in objs for g in o["gaps"]]
        gaps_all.sort(key=lambda e: int(e.get("nextBarOpenMs", 0)))
        merged["gaps"] = gaps_all
        dst_path.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
        write_json(dst_path, merged)
        return
    events = []
    for obj in objs:
        if isinstance(obj, list):
            events.extend(obj)
        elif isinstance(obj, dict) and isinstance(obj.get("events"), list):
            events.extend(obj["events"])
    events.sort(key=lambda e: int(e.get("nextOpenMs", 0)))
    dst_path.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
    write_json(dst_path, events)


def _d2_symbols_present(plain: Path, planned_symbols: list[str]) -> tuple[set[str], set[str]]:
    ticks_dir = plain / "ticks"
    if not ticks_dir.exists():
        return set(), set()
    tick_syms, cov_syms = set(), set()
    for sym in planned_symbols:
        dig = hashlib.sha256(sym.encode()).hexdigest()
        bid_t = ticks_dir / (dig + "-bid-full-session.ticks")
        ask_t = ticks_dir / (dig + "-ask-full-session.ticks")
        bid_c = ticks_dir / (dig + "-bid-full-session.coverage")
        ask_c = ticks_dir / (dig + "-ask-full-session.coverage")
        if bid_t.is_file() and ask_t.is_file():
            tick_syms.add(sym)
        if bid_c.is_file() and ask_c.is_file():
            cov_syms.add(sym)
    return tick_syms, cov_syms


def _validate_csv_bar_bounds(path: Path, c_start: int, c_end: int) -> None:
    """MAI-24 R2-m2: enforce [c_start, c_end) open_ms bounds and unique timestamps on every D1 bar CSV (single-chunk and multi-chunk)."""
    seen_ms = set()
    with open(path, newline="") as f:
        r = csv.reader(f)
        _ = next(r, None)
        n_rows = 0
        for row in r:
            if not row:
                continue
            try:
                oms = int(row[0])
            except (ValueError, TypeError, IndexError):
                raise SystemExit("MXM_WAVE2_OOS_CHUNK_BAR_TIMESTAMP_INVALID:" + path.name)
            n_rows += 1
            if not (c_start <= oms < c_end):
                raise SystemExit("MXM_WAVE2_OOS_CHUNK_BAR_OUT_OF_BOUNDS")
            if oms in seen_ms:
                raise SystemExit("MXM_WAVE2_OOS_CHUNK_DUPLICATE_BAR")
            seen_ms.add(oms)
    if n_rows == 0:
        raise SystemExit("MXM_WAVE2_OOS_CHUNK_BAR_CSV_EMPTY:" + path.name)


def _validate_d2_chunk_ticks(tpath: Path, c_start: int, c_end: int) -> None:
    """MAI-23 M1: every D2 chunk tick file must have valid 16-byte records, monotonic timestamps, and strict [c_start, c_end) bounds."""
    raw = tpath.read_bytes()
    if len(raw) % 16 != 0:
        raise SystemExit("MXM_WAVE2_D2_TICKS_CORRUPT_TRAILING_PARTIAL_RECORD")
    prev_at = None
    for at, _price in D2_TICK.iter_unpack(raw):
        if not (c_start <= at < c_end):
            raise SystemExit("MXM_WAVE2_OOS_CHUNK_TICK_OUT_OF_BOUNDS")
        if prev_at is not None and at < prev_at:
            raise SystemExit("MXM_WAVE2_D2_TICKS_UNSORTED")
        prev_at = at


def _expand_collection_chunks(art: Path, rid: str, head_sha: str | None) -> list[tuple[Path, str, str | None, dict | None]]:
    """Expand either a flat legacy collection artifact or a unified multi-chunk artifact (chunk-manifest.json + chunk-NNN/)."""
    has_flat = (art / "manifest.json").is_file()
    has_unified = (art / "chunk-manifest.json").is_file()
    if has_flat and has_unified:
        raise SystemExit("MXM_WAVE2_COLLECTION_LAYOUT_AMBIGUOUS")
    if has_flat:
        return [(art, rid, head_sha, None)]
    if not has_unified:
        raise SystemExit("MXM_WAVE2_COLLECTION_MANIFEST_MISSING")

    root_sums_path = art / "SHA256SUMS"
    if not root_sums_path.is_file():
        raise SystemExit("MXM_WAVE2_COLLECTION_SHA256SUMS_MISMATCH")
    root_sums = {}
    for line in root_sums_path.read_text().splitlines():
        if line.strip():
            digest, rel = line.split(None, 1)
            root_sums[safe_rel(rel.strip())] = digest
    if "chunk-manifest.json" not in root_sums:
        raise SystemExit("MXM_WAVE2_COLLECTION_SHA256SUMS_MISMATCH")
    for rel, digest in root_sums.items():
        if not (art / rel).is_file() or sha256_file(art / rel) != digest:
            raise SystemExit("MXM_WAVE2_COLLECTION_SHA256SUMS_MISMATCH")

    cm = json.loads((art / "chunk-manifest.json").read_text())
    if not isinstance(cm, dict) or cm.get("readOnly") is not True or cm.get("orderExecutionAllowed") is not False:
        raise SystemExit("MXM_WAVE2_UNIFIED_CHUNK_MANIFEST_INVALID")
    raw_chunks = cm.get("chunks")
    if not isinstance(raw_chunks, list) or not raw_chunks:
        raise SystemExit("MXM_WAVE2_UNIFIED_CHUNK_MANIFEST_INVALID")

    expected_dirs = []
    expanded: list[tuple[Path, str, str | None, dict | None]] = []
    for expected_idx, entry in enumerate(raw_chunks):
        if not isinstance(entry, dict) or entry.get("chunkIndex") != expected_idx:
            raise SystemExit("MXM_WAVE2_UNIFIED_CHUNK_INDEX_INVALID")
        dname = str(entry.get("dir") or "")
        if not re.fullmatch(r"chunk-[0-9]{3,}", dname):
            raise SystemExit("MXM_WAVE2_UNIFIED_CHUNK_DIR_INVALID")
        cdir = art / safe_rel(dname)
        if not cdir.is_dir() or not (cdir / "manifest.json").is_file() or not (cdir / "SHA256SUMS").is_file():
            raise SystemExit("MXM_WAVE2_UNIFIED_CHUNK_DIR_MISSING")
        if f"{dname}/manifest.json" not in root_sums or f"{dname}/SHA256SUMS" not in root_sums:
            raise SystemExit("MXM_WAVE2_COLLECTION_SHA256SUMS_MISMATCH")
        expected_dirs.append(dname)
        meta_expect = {
            "mode": cm.get("mode"),
            "symbols": sorted(set(cm.get("symbols") or [])),
            "startMs": parse_utc(str(entry.get("startUtc") or "")),
            "endMs": parse_utc(str(entry.get("endUtc") or "")),
        }
        expanded.append((cdir, rid, head_sha, meta_expect))

    actual_chunk_dirs = sorted(p.name for p in art.iterdir() if p.is_dir() and p.name.startswith("chunk-"))
    if actual_chunk_dirs != sorted(expected_dirs):
        raise SystemExit("MXM_WAVE2_OOS_UNLISTED_CHUNK_DIR")
    return expanded


def stage_collections(chunks: list[tuple[Path, str, str | None]], work: Path, unseal_new, key: bytes,
                      plan: dict | None = None) -> dict:
    """MAI-22/23 + MC-25: verify SHA-256 + AEAD + per-chunk symbol completeness + strict contiguity across 1 or N sealed chunks (flat or unified multi-chunk)."""
    if not chunks:
        raise SystemExit("MXM_WAVE2_COLLECTION_CHUNKS_EMPTY")
    expanded_chunks: list[tuple[Path, str, str | None, dict | None]] = []
    for art, rid, head_sha in chunks:
        expanded_chunks.extend(_expand_collection_chunks(art, rid, head_sha))
    verified = []
    for art, rid, head_sha, meta_expect in expanded_chunks:
        sums, manifest, st = _verify_chunk_manifest(art, rid)
        cp = st.get("plan") or {}
        try:
            c_start, c_end = int(cp.get("startMs")), int(cp.get("endMs"))
        except (TypeError, ValueError):
            raise SystemExit("MXM_WAVE2_OOS_COLLECTION_WINDOW_MISSING")
        if c_start >= c_end:
            raise SystemExit("MXM_WAVE2_OOS_COLLECTION_WINDOW_INVALID")
        c_syms = sorted(set(cp.get("symbols") or []))
        if meta_expect is not None:
            if cp.get("mode") != meta_expect["mode"]:
                raise SystemExit("MXM_WAVE2_OOS_CHUNK_MODE_MISMATCH")
            if c_syms != meta_expect["symbols"]:
                raise SystemExit("MXM_WAVE2_OOS_CHUNK_SYMBOL_MISMATCH")
            if c_start != meta_expect["startMs"] or c_end != meta_expect["endMs"]:
                raise SystemExit("MXM_WAVE2_UNIFIED_CHUNK_WINDOW_MISMATCH")
        verified.append({
            "art": art, "rid": rid, "headSha": head_sha, "sums": sums, "manifest": manifest,
            "status": st, "plan": cp, "mode": cp.get("mode"),
            "symbols": c_syms, "startMs": c_start, "endMs": c_end,
        })
    modes = {c["mode"] for c in verified}
    if len(modes) != 1:
        raise SystemExit("MXM_WAVE2_OOS_CHUNK_MODE_MISMATCH")
    mode = next(iter(modes))
    sym_sets = {tuple(c["symbols"]) for c in verified}
    if len(sym_sets) != 1 or not verified[0]["symbols"]:
        raise SystemExit("MXM_WAVE2_OOS_CHUNK_SYMBOL_MISMATCH")
    verified.sort(key=lambda c: (c["startMs"], c["endMs"]))
    for prev, curr in zip(verified, verified[1:]):
        if prev["endMs"] < curr["startMs"]:
            raise SystemExit("MXM_WAVE2_OOS_CHUNK_GAP")
        if prev["endMs"] > curr["startMs"]:
            raise SystemExit("MXM_WAVE2_OOS_CHUNK_OVERLAP")
    merged_start = verified[0]["startMs"]
    merged_end = verified[-1]["endMs"]
    merged_coll_plan = dict(verified[0]["plan"])
    merged_coll_plan["startMs"] = merged_start
    merged_coll_plan["endMs"] = merged_end
    if plan is not None:
        check_oos_contract(plan, merged_coll_plan)  # N2: window bound before unsealing

    plain = work / "plain"
    if plain.exists():
        shutil.rmtree(plain)
    private_dir(plain)

    planned_set = set(verified[0]["symbols"])
    chunk_dirs = []
    files_prov = {}
    for idx, ch in enumerate(verified):
        cdir = plain if len(verified) == 1 else private_dir(work / ("chunk-plain-" + str(idx) + "-" + ch["rid"]))
        for rel, meta in sorted(ch["manifest"]["files"].items()):
            rel = safe_rel(rel)
            sealed = ch["art"] / safe_rel(meta["sealed"])
            if ch["sums"].get(safe_rel(meta["sealed"])) != meta["sealedSha256"] or sha256_file(sealed) != meta["sealedSha256"]:
                raise SystemExit("MXM_WAVE2_COLLECTION_SEALED_HASH")
            data = unseal_new(sealed.read_bytes(), key, _chunk_seal_run_id(ch))
            if hashlib.sha256(data).hexdigest() != meta["plainSha256"]:
                raise SystemExit("MXM_WAVE2_COLLECTION_PLAIN_HASH")
            dst = cdir / rel
            dst.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
            dst.write_bytes(data)
            if len(verified) == 1:
                files_prov[rel] = meta["plainSha256"]
        # MAI-23 M1: validate EVERY chunk has ALL planned symbol files and valid per-chunk timestamp bounds
        if mode == "h1_m5_bid_ask":
            ch_h1 = {q.name[: -len("-H1.csv")] for q in (cdir / "bars").glob("*-H1.csv")} if (cdir / "bars").is_dir() else set()
            ch_m5 = {q.name[: -len("-M5.csv")] for q in (cdir / "bars").glob("*-M5.csv")} if (cdir / "bars").is_dir() else set()
            ch_cov = {q.name[: -len("-coverage.json")] for q in (cdir / "bars").glob("*-coverage.json")} if (cdir / "bars").is_dir() else set()
            if ch_h1 != planned_set:
                raise SystemExit("MXM_WAVE2_OOS_SYMBOL_SET_MISMATCH_H1_BARS")
            if ch_m5 != planned_set:
                raise SystemExit("MXM_WAVE2_OOS_SYMBOL_SET_MISMATCH_M5_BARS")
            if ch_cov != planned_set:
                raise SystemExit("MXM_WAVE2_OOS_SYMBOL_SET_MISMATCH_COVERAGE")
            for bp in sorted((cdir / "bars").glob("*-H1.csv")) + sorted((cdir / "bars").glob("*-M5.csv")):
                _validate_csv_bar_bounds(bp, ch["startMs"], ch["endMs"])
        else:
            ch_ts, ch_cs = _d2_symbols_present(cdir, verified[0]["symbols"])
            if ch_ts != planned_set or ch_cs != planned_set:
                raise SystemExit("MXM_WAVE2_OOS_CHUNK_SYMBOL_FILES_MISSING")
            for tp in sorted((cdir / "ticks").glob("*-full-session.ticks")):
                _validate_d2_chunk_ticks(tp, ch["startMs"], ch["endMs"])
        chunk_dirs.append(cdir)

    if len(verified) > 1:
        all_rels = sorted({p.relative_to(cd).as_posix() for cd in chunk_dirs for p in cd.rglob("*") if p.is_file()})
        for rel in all_rels:
            if rel in ("collection-status.json", "status.json"):
                continue
            srcs_with_ch = [(cd / rel, ch["startMs"], ch["endMs"]) for cd, ch in zip(chunk_dirs, verified) if (cd / rel).is_file()]
            srcs = [x[0] for x in srcs_with_ch]
            dst = plain / rel
            dst.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
            if rel.startswith("bars/") and (rel.endswith("-H1.csv") or rel.endswith("-M5.csv")):
                if len(srcs_with_ch) != len(chunk_dirs):
                    raise SystemExit("MXM_WAVE2_OOS_CHUNK_SYMBOL_FILES_MISSING")
                _merge_csv_bar_files(srcs_with_ch, dst)
            elif rel.startswith("bars/") and rel.endswith("-coverage.json"):
                if len(srcs) != len(chunk_dirs):
                    raise SystemExit("MXM_WAVE2_OOS_CHUNK_SYMBOL_FILES_MISSING")
                _merge_coverage_json_files(srcs, dst)
            elif rel.startswith("gaps/") and (rel.endswith("-gaps.json") or rel.endswith("-D4.json")):
                _merge_gap_json_files(srcs, dst)
            elif rel.startswith("ticks/") and rel.endswith("-full-session.ticks"):
                if len(srcs) != len(chunk_dirs):
                    raise SystemExit("MXM_WAVE2_OOS_CHUNK_SYMBOL_FILES_MISSING")
                with open(dst, "wb") as out_f:
                    for sp in srcs:
                        with open(sp, "rb") as in_f:
                            shutil.copyfileobj(in_f, out_f, 1 << 20)
            elif rel.startswith("ticks/") and rel.endswith("-full-session.coverage"):
                if len(srcs) != len(chunk_dirs):
                    raise SystemExit("MXM_WAVE2_OOS_CHUNK_SYMBOL_FILES_MISSING")
                _merge_coverage_json_files(srcs, dst)
            else:
                shutil.copyfile(srcs[0], dst)
            files_prov[rel] = sha256_file(dst)
        # MAI-23 B2: unify on collection-status.json (matching mxm_wave2_readonly_collect.py)
        merged_status = {
            "complete": True,
            "plan": merged_coll_plan,
            "windowUtc": [iso(merged_start), iso(merged_end)],
            "chunkRunIds": [c["rid"] for c in verified],
            "chunkCount": len(verified),
            "symbolsNotInBrokerRoster": verified[0]["status"].get("symbolsNotInBrokerRoster"),
        }
        write_json(plain / "collection-status.json", merged_status)
        files_prov["collection-status.json"] = sha256_file(plain / "collection-status.json")
        for cd in chunk_dirs:
            if cd != plain and cd.exists():
                shutil.rmtree(cd)

    if plan is not None:
        if mode == "h1_m5_bid_ask":
            h1s = {q.name[: -len("-H1.csv")] for q in (plain / "bars").glob("*-H1.csv")}
            m5s = {q.name[: -len("-M5.csv")] for q in (plain / "bars").glob("*-M5.csv")}
            covs = {q.name[: -len("-coverage.json")] for q in (plain / "bars").glob("*-coverage.json")}
            check_oos_contract(plan, merged_coll_plan, h1s, m5s, covs)
        else:
            tick_syms, cov_syms = _d2_symbols_present(plain, verified[0]["symbols"])
            check_oos_contract(plan, merged_coll_plan, tick_syms, tick_syms, cov_syms)

    rids_list = [c["rid"] for c in verified]
    prov = {
        "kind": "OOS_COLLECTION",
        "mode": mode,
        "collectionRunId": ",".join(rids_list),
        "collectionRunIds": rids_list,
        "chunkCount": len(verified),
        "headSha": verified[0]["headSha"] if len(verified) == 1 else [c["headSha"] for c in verified],
        "files": files_prov,
        "symbols": verified[0]["symbols"],
        "window": [iso(merged_start), iso(merged_end)],
        "verified": True,
    }
    write_json(work / "prepare-provenance.json", prov)
    return prov


def stage_collection(art: Path, work: Path, rid: str, unseal_new, key: bytes, head_sha=None, plan: dict | None = None) -> dict:
    return stage_collections([(art, rid, head_sha)], work, unseal_new, key, plan)



# --------------------------------------------------------------------------- supplemental Dev collection (13 -> 17+)
def _verify_supplemental_root_completeness(art: Path) -> None:
    """Fail-closed completeness verification for unified multi-chunk supplemental Dev artifacts."""
    cm_path = art / "chunk-manifest.json"
    if not cm_path.is_file():
        return
    cm = json.loads(cm_path.read_text(encoding="utf-8"))
    if not isinstance(cm, dict):
        raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_MANIFEST_INVALID")
    if cm.get("complete") is not True:
        raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_INCOMPLETE")
    if cm.get("readOnly") is False or cm.get("orderExecutionAllowed") is True:
        raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_READONLY_VIOLATION")
    inc = cm.get("incompleteChunks")
    if not isinstance(inc, list) or len(inc) != 0:
        raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_INCOMPLETE_CHUNKS")
    chunks = cm.get("chunks")
    if not isinstance(chunks, list) or not chunks:
        raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_CHUNKS_EMPTY")
    for ch in chunks:
        if not isinstance(ch, dict) or ch.get("complete", True) is not True:
            raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_CHUNK_INCOMPLETE")
    if cm.get("startUtc"):
        s_ms = parse_utc(str(cm["startUtc"]))
        if s_ms < ANNUAL_FROM or s_ms >= ANNUAL_UNTIL:
            raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_OOS_BOUNDARY_VIOLATION")
    if cm.get("endUtc"):
        e_ms = parse_utc(str(cm["endUtc"]))
        if e_ms <= ANNUAL_FROM or e_ms > ANNUAL_UNTIL:
            raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_OOS_BOUNDARY_VIOLATION")


def _validate_dev_bar_csv_strict(csv_path: Path, period_ms: int) -> int:
    """Assert every bar in a supplemental Dev CSV lies strictly inside [ANNUAL_FROM, ANNUAL_UNTIL] (oos_rows_seen == 0)."""
    count = 0
    with open(csv_path, newline="", encoding="utf-8") as f:
        r = csv.reader(f)
        header = next(r, None)
        if header is None:
            raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_CSV_EMPTY:" + csv_path.name)
        for row in r:
            if len(row) < 9:
                raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_ROW_MALFORMED:" + csv_path.name)
            try:
                open_ms = int(row[0])
            except (TypeError, ValueError):
                raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_OPEN_MS_INVALID:" + csv_path.name)
            if open_ms < ANNUAL_FROM or open_ms >= ANNUAL_UNTIL or (open_ms + period_ms) > ANNUAL_UNTIL:
                raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_OOS_BOUNDARY_VIOLATION")
            count += 1
    if count == 0:
        raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_CSV_NO_ROWS:" + csv_path.name)
    return count


def stage_supplemental_dev_collections(
    supp_entries: list[tuple[Path, str, str | None]],
    work: Path,
    unseal_new,
    key: bytes,
    base_roster: list[str] | None = None,
) -> dict:
    """Verify, unseal, and stage supplemental Dev h1_m5_bid_ask collections into work/plain/supplemental/ (fail-closed)."""
    if not supp_entries:
        raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_EMPTY")
    base_syms = list(base_roster) if base_roster is not None else list(ANNUAL_SYMBOLS)
    seen_symbols = set(base_syms)
    plain = private_dir(work / "plain")
    supp_root = private_dir(plain / "supplemental")

    supp_runs = []
    supp_files_prov = {}
    all_supp_symbols = []
    seen_rids = set()

    for art, rid, head_sha in supp_entries:
        rid_str = str(rid).strip()
        if not rid_str or rid_str in seen_rids:
            raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_RUN_ID_DUPLICATE")
        if rid_str == CACHE_RUN:
            raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_BASE_CONFLICT")
        seen_rids.add(rid_str)
        _verify_supplemental_root_completeness(art)
        expanded = _expand_collection_chunks(art, rid_str, head_sha)
        verified = []
        for cdir, c_rid, c_head, meta_expect in expanded:
            sums, manifest, st = _verify_chunk_manifest(cdir, c_rid)
            if st.get("readOnly") is False or st.get("orderExecutionAllowed") is True:
                raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_READONLY_VIOLATION")
            cp = st.get("plan") or {}
            try:
                c_start, c_end = int(cp.get("startMs")), int(cp.get("endMs"))
            except (TypeError, ValueError):
                raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_WINDOW_MISSING")
            if c_start >= c_end or c_start < ANNUAL_FROM or c_end > ANNUAL_UNTIL:
                raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_OOS_BOUNDARY_VIOLATION")
            c_syms = sorted(set(cp.get("symbols") or []))
            if meta_expect is not None:
                if cp.get("mode") != meta_expect["mode"]:
                    raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_MODE_MISMATCH")
                if c_syms != meta_expect["symbols"]:
                    raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_SYMBOL_MISMATCH")
                if c_start != meta_expect["startMs"] or c_end != meta_expect["endMs"]:
                    raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_WINDOW_MISMATCH")
            verified.append({
                "art": cdir, "rid": c_rid, "headSha": c_head, "sums": sums, "manifest": manifest,
                "status": st, "plan": cp, "mode": cp.get("mode"),
                "symbols": c_syms, "startMs": c_start, "endMs": c_end,
            })

        modes = {c["mode"] for c in verified}
        if modes != {"h1_m5_bid_ask"}:
            raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_UNSUPPORTED_MODE")
        sym_sets = {tuple(c["symbols"]) for c in verified}
        if len(sym_sets) != 1 or not verified[0]["symbols"]:
            raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_SYMBOL_MISMATCH")
        verified.sort(key=lambda c: (c["startMs"], c["endMs"]))
        for prev, curr in zip(verified, verified[1:]):
            if prev["endMs"] < curr["startMs"]:
                raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_CHUNK_GAP")
            if prev["endMs"] > curr["startMs"]:
                raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_CHUNK_OVERLAP")
        merged_start = verified[0]["startMs"]
        merged_end = verified[-1]["endMs"]
        if merged_start < ANNUAL_FROM or merged_end > ANNUAL_UNTIL:
            raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_OOS_BOUNDARY_VIOLATION")

        run_syms = list(verified[0]["symbols"])
        overlap = sorted(set(run_syms) & seen_symbols)
        if overlap:
            raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_SYMBOL_OVERLAP:" + ",".join(overlap))

        run_plain = supp_root / ("run-" + rid_str)
        if run_plain.exists():
            shutil.rmtree(run_plain)
        private_dir(run_plain)

        planned_set = set(run_syms)
        chunk_dirs = []
        for idx, ch in enumerate(verified):
            c_out = run_plain if len(verified) == 1 else private_dir(work / ("supp-chunk-" + rid_str + "-" + str(idx)))
            for rel, meta in sorted(ch["manifest"]["files"].items()):
                rel = safe_rel(rel)
                sealed = ch["art"] / safe_rel(meta["sealed"])
                if ch["sums"].get(safe_rel(meta["sealed"])) != meta["sealedSha256"] or sha256_file(sealed) != meta["sealedSha256"]:
                    raise SystemExit("MXM_WAVE2_COLLECTION_SEALED_HASH")
                data = unseal_new(sealed.read_bytes(), key, _chunk_seal_run_id(ch))
                if hashlib.sha256(data).hexdigest() != meta["plainSha256"]:
                    raise SystemExit("MXM_WAVE2_COLLECTION_PLAIN_HASH")
                dst = c_out / rel
                dst.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
                dst.write_bytes(data)
            ch_h1 = {q.name[: -len("-H1.csv")] for q in (c_out / "bars").glob("*-H1.csv")} if (c_out / "bars").is_dir() else set()
            ch_m5 = {q.name[: -len("-M5.csv")] for q in (c_out / "bars").glob("*-M5.csv")} if (c_out / "bars").is_dir() else set()
            ch_cov = {q.name[: -len("-coverage.json")] for q in (c_out / "bars").glob("*-coverage.json")} if (c_out / "bars").is_dir() else set()
            if ch_h1 != planned_set or ch_m5 != planned_set or ch_cov != planned_set:
                raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_CHUNK_FILES_MISSING")
            for bp in sorted((c_out / "bars").glob("*-H1.csv")) + sorted((c_out / "bars").glob("*-M5.csv")):
                _validate_csv_bar_bounds(bp, ch["startMs"], ch["endMs"])
            chunk_dirs.append(c_out)

        if len(verified) > 1:
            all_rels = sorted({p.relative_to(cd).as_posix() for cd in chunk_dirs for p in cd.rglob("*") if p.is_file()})
            for rel in all_rels:
                if rel in ("collection-status.json", "status.json"):
                    continue
                srcs_with_ch = [(cd / rel, ch["startMs"], ch["endMs"]) for cd, ch in zip(chunk_dirs, verified) if (cd / rel).is_file()]
                srcs = [x[0] for x in srcs_with_ch]
                dst = run_plain / rel
                dst.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
                if rel.startswith("bars/") and (rel.endswith("-H1.csv") or rel.endswith("-M5.csv")):
                    if len(srcs_with_ch) != len(chunk_dirs):
                        raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_CHUNK_FILES_MISSING")
                    _merge_csv_bar_files(srcs_with_ch, dst)
                elif rel.startswith("bars/") and rel.endswith("-coverage.json"):
                    if len(srcs) != len(chunk_dirs):
                        raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_CHUNK_FILES_MISSING")
                    _merge_coverage_json_files(srcs, dst)
                elif rel.startswith("gaps/") and (rel.endswith("-gaps.json") or rel.endswith("-D4.json")):
                    _merge_gap_json_files(srcs, dst)
                else:
                    shutil.copyfile(srcs[0], dst)
            merged_plan = dict(verified[0]["plan"])
            merged_plan["startMs"] = merged_start
            merged_plan["endMs"] = merged_end
            write_json(run_plain / "collection-status.json", {
                "complete": True,
                "plan": merged_plan,
                "windowUtc": [iso(merged_start), iso(merged_end)],
                "chunkRunIds": [c["rid"] for c in verified],
                "chunkCount": len(verified),
                "symbolsNotInBrokerRoster": verified[0]["status"].get("symbolsNotInBrokerRoster"),
            })
            for cd in chunk_dirs:
                if cd != run_plain and cd.exists():
                    shutil.rmtree(cd)

        # Strict per-bar Dev boundary check (oos_rows_seen == 0) + completeness + terms validation
        for sym in run_syms:
            _validate_dev_bar_csv_strict(run_plain / "bars" / (sym + "-H1.csv"), HOUR)
            _validate_dev_bar_csv_strict(run_plain / "bars" / (sym + "-M5.csv"), M5)
        d1_completeness(run_plain, run_syms)
        specs_path = run_plain / "contract_specs.json"
        if not specs_path.is_file():
            raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_TERMS_MISSING")
        normalize_terms(json.loads(specs_path.read_text(encoding="utf-8")), run_syms)

        for p in sorted(run_plain.rglob("*")):
            if p.is_file():
                supp_files_prov[p.relative_to(plain).as_posix()] = sha256_file(p)
        seen_symbols.update(run_syms)
        all_supp_symbols.extend(run_syms)
        supp_runs.append({
            "runId": rid_str,
            "headSha": head_sha,
            "relDir": run_plain.relative_to(plain).as_posix(),
            "symbols": run_syms,
            "chunkCount": len(verified),
            "windowUtc": [iso(merged_start), iso(merged_end)],
        })

    assembled_roster = sorted(base_syms + all_supp_symbols)
    supp_manifest = {
        "schema": "mxm.wave2.supplemental-dev-manifest.v1",
        "window": [iso(ANNUAL_FROM), iso(ANNUAL_UNTIL)],
        "baseSymbols": list(base_syms),
        "supplementalSymbols": sorted(all_supp_symbols),
        "assembledRoster": assembled_roster,
        "oosRowsSeen": 0,
        "runs": supp_runs,
    }
    manifest_path = plain / "supplemental-manifest.json"
    write_json(manifest_path, supp_manifest)
    supp_files_prov["supplemental-manifest.json"] = sha256_file(manifest_path)

    prov_path = work / "prepare-provenance.json"
    if prov_path.is_file():
        prov = json.loads(prov_path.read_text(encoding="utf-8"))
        files = prov.get("files") or {}
        files.update(supp_files_prov)
        prov["files"] = files
        prov["roster"] = assembled_roster
        prov["supplemental"] = supp_manifest
        write_json(prov_path, prov)
    return supp_manifest


def prepare_supplemental_dev(work: Path, run_ids: list[str], local_dirs: list[Path] | None = None) -> dict:
    """Download (if needed), verify, and stage supplemental Dev collection artifacts into work/plain/supplemental."""
    from research.custody_new import unseal_new
    key = custody_key()
    entries: list[tuple[Path, str, str | None]] = []
    if local_dirs:
        for d in local_dirs:
            art = Path(d).resolve()
            if not art.is_dir():
                raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_DIR_MISSING:" + str(art))
            rid = None
            if (art / "chunk-manifest.json").is_file():
                cm = json.loads((art / "chunk-manifest.json").read_text(encoding="utf-8"))
                rid = str(cm.get("runId") or "")
            elif (art / "manifest.json").is_file():
                m = json.loads((art / "manifest.json").read_text(encoding="utf-8"))
                rid = str(m.get("runId") or "")
            if not rid:
                rid = art.name
            entries.append((art, rid, None))
    else:
        token = os.environ.get("GH_TOKEN") or os.environ.get("GITHUB_TOKEN") or ""
        if not token:
            raise SystemExit("MXM_WAVE2_GH_TOKEN_MISSING")
        repo_name = os.environ.get("GITHUB_REPOSITORY", "mariancradulescu/mxm-quant-cloud")
        for rid in run_ids:
            art, head_sha = _download_collection_run(repo_name, token, rid, work / "supplemental" / rid)
            entries.append((art, rid, head_sha))
    return stage_supplemental_dev_collections(entries, work, unseal_new, key)


def _load_and_verify_supplemental_manifest(plain: Path) -> dict | None:
    """Load and defense-in-depth verify work/plain/supplemental-manifest.json during evaluate()."""
    mp = plain / "supplemental-manifest.json"
    if not mp.is_file():
        return None
    sm = json.loads(mp.read_text(encoding="utf-8"))
    if not isinstance(sm, dict) or sm.get("schema") != "mxm.wave2.supplemental-dev-manifest.v1":
        raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_MANIFEST_INVALID")
    if sm.get("oosRowsSeen") != 0:
        raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_OOS_BOUNDARY_VIOLATION")
    seen = set(ANNUAL_SYMBOLS)
    supp_syms: list[str] = []
    runs = sm.get("runs")
    if not isinstance(runs, list) or not runs:
        raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_MANIFEST_INVALID")
    for run in runs:
        rel_dir = safe_rel(str(run.get("relDir") or ""))
        rdir = plain / rel_dir
        if not rdir.is_dir():
            raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_DIR_MISSING")
        rsyms = list(run.get("symbols") or [])
        if not rsyms:
            raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_SYMBOL_MISMATCH")
        overlap = sorted(set(rsyms) & seen)
        if overlap:
            raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_SYMBOL_OVERLAP:" + ",".join(overlap))
        seen.update(rsyms)
        supp_syms.extend(rsyms)
    expected_roster = sorted(list(ANNUAL_SYMBOLS) + supp_syms)
    if sorted(sm.get("assembledRoster") or []) != expected_roster:
        raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_ROSTER_MISMATCH")
    return sm


def _merge_base_and_supplemental_bars(base_csv: Path, supp_rows: list[list], period_ms: int, out_csv: Path) -> int:
    """Merge base 12-col bar CSV with supplemental 10-col D1 bar rows, sorted deterministically by (open_ms, symbol)."""
    combined: list[list] = []
    with open(base_csv, newline="", encoding="utf-8") as f:
        r = csv.reader(f)
        header = next(r, None)
        if header is None:
            raise SystemExit("MXM_WAVE2_BASE_BARS_CSV_EMPTY")
        for row in r:
            open_ms = int(row[1])
            if open_ms < ANNUAL_FROM or open_ms >= ANNUAL_UNTIL or (open_ms + period_ms) > ANNUAL_UNTIL:
                raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_OOS_BOUNDARY_VIOLATION")
            combined.append(row)
    for row in supp_rows:
        open_ms = int(row[1])
        if open_ms < ANNUAL_FROM or open_ms >= ANNUAL_UNTIL or (open_ms + period_ms) > ANNUAL_UNTIL:
            raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_OOS_BOUNDARY_VIOLATION")
        padded = list(row[:10]) + ["0", "0"]
        combined.append(padded)
    combined.sort(key=lambda r: (int(r[1]), r[0]))
    with open(out_csv, "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(["symbol", "open_ms", "bid_o", "bid_h", "bid_l", "bid_c",
                    "ask_o", "ask_h", "ask_l", "ask_c", "bid_ticks", "ask_ticks"])
        for row in combined:
            w.writerow(row)
    return len(combined)


# --------------------------------------------------------------------------- EXP-DEV warm-up prefix (opt-in, default OFF, DEV_WAVE2EVAL_ONLY)
# Authentic pre-2024-10-01 warm-up prefix so tradeFromMs = 2024-10-01T00:00:00Z and the active window is the 365
# calendar days [2024-10-01, 2025-10-01) (12 full calendar months). Only active when the plan carries
# expDevWarmupPrefixEnabled is True; otherwise every path below is inert and the outputs stay byte-identical to main.
WARMUP_PREFIX_MANIFEST = "warmup-prefix-manifest.json"
WARMUP_PREFIX_SCHEMA = "mxm.wave2.warmup-prefix-manifest.v1"
WARMUP_PREFIX_PROFILES = ("wave2_custody_eval", "track_c_dev_exp_q1_attribution")


def _wp_fail(code: str):
    raise SystemExit("MXM_WAVE2_WARMUP_PREFIX_" + code)


def _wp_strict_zero(v) -> bool:
    return type(v) is int and v == 0


def _wp_check_oos_counter(obj, where: str) -> None:
    """Any declared oos_rows_seen / oosRowsSeen must be a genuine (non-bool) int equal to 0."""
    if not isinstance(obj, dict):
        return
    for holder in (obj, obj.get("status"), obj.get("plan")):
        if not isinstance(holder, dict):
            continue
        for k in ("oos_rows_seen", "oosRowsSeen"):
            if k in holder and not _wp_strict_zero(holder[k]):
                _wp_fail("OOS_ROWS_SEEN:" + where)


def warmup_prefix_request(plan: dict) -> list[str] | None:
    """Return the prefix run ids when the opt-in is ON; None when OFF. Fail-closed on inconsistent requests."""
    plan = plan or {}
    enabled = plan.get("expDevWarmupPrefixEnabled", False)
    ids = plan.get("warmupPrefixDevCollectionRunIds", [])
    if enabled is False or enabled is None:
        if ids not in (None, [], ""):
            _wp_fail("RUN_IDS_WITHOUT_OPT_IN")
        return None
    if enabled is not True:
        _wp_fail("FLAG_INVALID")
    if plan.get("profile") not in WARMUP_PREFIX_PROFILES:
        _wp_fail("PROFILE_NOT_ALLOWED")
    if plan.get("window") != "annual_2024_2025":
        _wp_fail("DEV_ONLY_VIOLATION")
    if plan.get("engine") not in (None, "clean_slate_mhtsr"):
        _wp_fail("DEV_ONLY_VIOLATION")
    if plan.get("economicQualification") is not False:
        _wp_fail("DEV_ONLY_VIOLATION")
    if isinstance(ids, str):
        ids = [x for x in ids.split(",") if x] if ids else []
    if not isinstance(ids, list) or not ids:
        _wp_fail("RUN_IDS_REQUIRED")
    ids = [str(x).strip() for x in ids]
    if any(not re.fullmatch(r"[0-9]+", x) for x in ids):
        _wp_fail("RUN_IDS_INVALID")
    if len(set(ids)) != len(ids):
        _wp_fail("RUN_IDS_DUPLICATE")
    supp = list(plan.get("supplementalDevCollectionRunIds") or (plan.get("source") or {}).get("supplementalDevCollectionRunIds") or [])
    if CACHE_RUN in ids or PREFIX_RUN in ids or set(ids) & {str(s) for s in supp}:
        _wp_fail("RUN_IDS_CONFLICT")
    # ED60 forensic (PR #1294) and the warm-up prefix are mutually exclusive: not composable, fail-closed.
    if plan.get("expEd60Forensic", False) is not False:
        _wp_fail("EXCLUDES_EXP_ED60_FORENSIC")
    return ids


def _wp_verify_root(art: Path) -> None:
    cm_path = art / "chunk-manifest.json"
    if not cm_path.is_file():
        return
    try:
        cm = json.loads(cm_path.read_text(encoding="utf-8"))
    except ValueError:
        _wp_fail("MANIFEST_INVALID")
    if not isinstance(cm, dict):
        _wp_fail("MANIFEST_INVALID")
    if cm.get("complete") is not True:
        _wp_fail("INCOMPLETE")
    if cm.get("readOnly") is not True or cm.get("orderExecutionAllowed") is not False:
        _wp_fail("READONLY_VIOLATION")
    inc = cm.get("incompleteChunks")
    if not isinstance(inc, list) or len(inc) != 0:
        _wp_fail("INCOMPLETE_CHUNKS")
    chunks = cm.get("chunks")
    if not isinstance(chunks, list) or not chunks:
        _wp_fail("CHUNKS_EMPTY")
    for ch in chunks:
        if not isinstance(ch, dict) or ch.get("complete") is not True:
            _wp_fail("CHUNK_INCOMPLETE")
    if cm.get("mode") != "h1_m5_bid_ask":
        _wp_fail("UNSUPPORTED_MODE")
    _wp_check_oos_counter(cm, "chunk-manifest")
    try:
        if cm.get("startUtc") and parse_utc(str(cm["startUtc"])) >= ANNUAL_UNTIL:
            _wp_fail("OOS_BOUNDARY_VIOLATION")
        if cm.get("startUtc") and parse_utc(str(cm["startUtc"])) >= ANNUAL_FROM:
            _wp_fail("WINDOW_NOT_BEFORE_ANNUAL_FROM")
        if cm.get("endUtc"):
            e_ms = parse_utc(str(cm["endUtc"]))
            if e_ms > ANNUAL_FROM:
                _wp_fail("WINDOW_NOT_BEFORE_ANNUAL_FROM" if e_ms <= ANNUAL_UNTIL else "OOS_BOUNDARY_VIOLATION")
    except (ValueError, TypeError):
        _wp_fail("WINDOW_INVALID")


def _wp_validate_prefix_bars(csv_path: Path, period_ms: int, c_start: int, c_end: int) -> list[int]:
    opens = []
    seen = set()
    with open(csv_path, newline="", encoding="utf-8") as f:
        r = csv.reader(f)
        if next(r, None) is None:
            _wp_fail("CSV_EMPTY:" + csv_path.name)
        for row in r:
            if not row:
                continue
            if len(row) < 9:
                _wp_fail("ROW_MALFORMED:" + csv_path.name)
            try:
                o = int(row[0])
            except (TypeError, ValueError):
                _wp_fail("OPEN_MS_INVALID:" + csv_path.name)
            if o >= ANNUAL_UNTIL or o + period_ms > ANNUAL_UNTIL:
                _wp_fail("OOS_BOUNDARY_VIOLATION:" + csv_path.name)
            if o >= ANNUAL_FROM or o + period_ms > ANNUAL_FROM:
                _wp_fail("BAR_NOT_BEFORE_ANNUAL_FROM:" + csv_path.name)
            if not (c_start <= o < c_end):
                _wp_fail("BAR_OUT_OF_CHUNK_BOUNDS:" + csv_path.name)
            if o in seen:
                _wp_fail("DUPLICATE_BAR:" + csv_path.name)
            seen.add(o)
            opens.append(o)
    if not opens:
        _wp_fail("CSV_NO_ROWS:" + csv_path.name)
    return sorted(opens)


WARMUP_PREFIX_MAX_INTERNAL_GAP_MS = COVERAGE_MAX_SILENCE_MS  # 5 calendar days: weekend + exchange holiday closures


def _wp_check_internal_continuity(opens: list[int], sym: str, series: str) -> int:
    """Fail-closed internal continuity of the warm-up prefix: consecutive authentic bars of one symbol/series must not
    be separated by more than WARMUP_PREFIX_MAX_INTERNAL_GAP_MS (open-to-open), unless the gap is an explicitly declared
    exchange holiday closure (_match_declared_holiday_gap, same rule as coverage_check SILENCE_GT_5D).
    Returns the maximum internal open-to-open gap in ms."""
    o = sorted(opens)
    worst = 0
    for a, b in zip(o, o[1:]):
        gap = b - a
        if gap > WARMUP_PREFIX_MAX_INTERNAL_GAP_MS and _match_declared_holiday_gap(sym, a, b) is None:
            _wp_fail("INTERNAL_GAP:" + sym + "-" + series + ":" + iso(a) + "->" + iso(b))
        worst = max(worst, gap)
    return worst


def stage_warmup_prefix_collections(entries: list[tuple[Path, str, str | None]], work: Path, unseal_new, key: bytes,
                                    expected_roster: list[str], warmup_days: int = 30) -> dict:
    """Verify, unseal and stage authentic pre-ANNUAL_FROM warm-up prefix collections into plain/warmup-prefix/."""
    if not entries:
        _wp_fail("RUN_IDS_REQUIRED")
    plain = private_dir(work / "plain")
    root = plain / "warmup-prefix"
    if root.exists():
        shutil.rmtree(root)
    private_dir(root)
    need_start = ANNUAL_FROM - int(warmup_days) * DAY
    runs = []
    seen_rids: set[str] = set()
    seen_syms: set[str] = set()
    prov_files = {}
    for art, rid, head_sha in entries:
        rid_str = str(rid).strip()
        if not rid_str or rid_str in seen_rids:
            _wp_fail("RUN_ID_DUPLICATE")
        seen_rids.add(rid_str)
        _wp_verify_root(art)
        expanded = _expand_collection_chunks(art, rid_str, head_sha)
        verified = []
        for cdir, c_rid, c_head, meta_expect in expanded:
            sums, manifest, st = _verify_chunk_manifest(cdir, c_rid)
            if st.get("complete") is not True:
                _wp_fail("CHUNK_INCOMPLETE:" + rid_str)
            # same rule as supplemental Dev staging: real chunk statuses omit orderExecutionAllowed (None)
            if st.get("readOnly") is False or st.get("orderExecutionAllowed") is True:
                _wp_fail("READONLY_VIOLATION:" + rid_str)
            _wp_check_oos_counter(manifest, rid_str)
            _wp_check_oos_counter(st, rid_str)
            cp = st.get("plan") or {}
            _wp_check_oos_counter(cp, rid_str)
            if cp.get("mode") != "h1_m5_bid_ask":
                _wp_fail("UNSUPPORTED_MODE:" + rid_str)
            try:
                c_start, c_end = int(cp.get("startMs")), int(cp.get("endMs"))
            except (TypeError, ValueError):
                _wp_fail("WINDOW_MISSING:" + rid_str)
            if c_start >= ANNUAL_UNTIL or c_end > ANNUAL_UNTIL:
                _wp_fail("OOS_BOUNDARY_VIOLATION:" + rid_str)
            if c_start >= c_end or c_end > ANNUAL_FROM or c_start >= ANNUAL_FROM:
                _wp_fail("WINDOW_NOT_BEFORE_ANNUAL_FROM:" + rid_str)
            c_syms = sorted(set(cp.get("symbols") or []))
            if meta_expect is not None:
                if cp.get("mode") != meta_expect["mode"]:
                    _wp_fail("MODE_MISMATCH:" + rid_str)
                if c_syms != meta_expect["symbols"]:
                    _wp_fail("SYMBOL_MISMATCH:" + rid_str)
                if c_start != meta_expect["startMs"] or c_end != meta_expect["endMs"]:
                    _wp_fail("WINDOW_MISMATCH:" + rid_str)
            verified.append({"art": cdir, "rid": c_rid, "sums": sums, "manifest": manifest, "status": st,
                             "symbols": c_syms, "startMs": c_start, "endMs": c_end})
        if len({tuple(c["symbols"]) for c in verified}) != 1 or not verified[0]["symbols"]:
            _wp_fail("SYMBOL_MISMATCH:" + rid_str)
        verified.sort(key=lambda c: (c["startMs"], c["endMs"]))
        for prev, curr in zip(verified, verified[1:]):
            if prev["endMs"] < curr["startMs"]:
                _wp_fail("CHUNK_GAP:" + rid_str)
            if prev["endMs"] > curr["startMs"]:
                _wp_fail("CHUNK_OVERLAP:" + rid_str)
        merged_start, merged_end = verified[0]["startMs"], verified[-1]["endMs"]
        if merged_end != ANNUAL_FROM:
            _wp_fail("SEAM_NOT_CONTIGUOUS_AT_ANNUAL_FROM:" + rid_str)
        if merged_start > need_start:
            _wp_fail("INSUFFICIENT_WARMUP_COVERAGE:" + rid_str)
        run_syms = list(verified[0]["symbols"])
        overlap = sorted(set(run_syms) & seen_syms)
        if overlap:
            _wp_fail("SYMBOL_OVERLAP:" + ",".join(overlap))
        extra = sorted(set(run_syms) - set(expected_roster))
        if extra:
            _wp_fail("SYMBOL_NOT_IN_EVALUATED_UNIVERSE:" + ",".join(extra))

        run_plain = private_dir(root / ("run-" + rid_str))
        planned_set = set(run_syms)
        chunk_dirs = []
        for idx, ch in enumerate(verified):
            c_out = run_plain if len(verified) == 1 else private_dir(work / ("wp-chunk-" + rid_str + "-" + str(idx)))
            for rel, meta in sorted(ch["manifest"]["files"].items()):
                rel = safe_rel(rel)
                sealed = ch["art"] / safe_rel(meta["sealed"])
                if ch["sums"].get(safe_rel(meta["sealed"])) != meta["sealedSha256"] or sha256_file(sealed) != meta["sealedSha256"]:
                    raise SystemExit("MXM_WAVE2_COLLECTION_SEALED_HASH")
                # PR #1295: a resumed chunk (authorized by _verify_chunk_manifest) is sealed under the prior run id.
                data = unseal_new(sealed.read_bytes(), key, _chunk_seal_run_id(ch))
                if hashlib.sha256(data).hexdigest() != meta["plainSha256"]:
                    raise SystemExit("MXM_WAVE2_COLLECTION_PLAIN_HASH")
                dst = c_out / rel
                dst.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
                dst.write_bytes(data)
            bars = c_out / "bars"
            ch_h1 = {q.name[: -len("-H1.csv")] for q in bars.glob("*-H1.csv")} if bars.is_dir() else set()
            ch_m5 = {q.name[: -len("-M5.csv")] for q in bars.glob("*-M5.csv")} if bars.is_dir() else set()
            ch_cov = {q.name[: -len("-coverage.json")] for q in bars.glob("*-coverage.json")} if bars.is_dir() else set()
            if ch_h1 != planned_set or ch_m5 != planned_set or ch_cov != planned_set:
                _wp_fail("CHUNK_FILES_MISSING:" + rid_str)
            for bp in sorted(bars.glob("*-H1.csv")):
                _wp_validate_prefix_bars(bp, HOUR, ch["startMs"], ch["endMs"])
            for bp in sorted(bars.glob("*-M5.csv")):
                _wp_validate_prefix_bars(bp, M5, ch["startMs"], ch["endMs"])
            chunk_dirs.append(c_out)
        if len(verified) > 1:
            all_rels = sorted({p.relative_to(cd).as_posix() for cd in chunk_dirs for p in cd.rglob("*") if p.is_file()})
            for rel in all_rels:
                if rel in ("collection-status.json", "status.json"):
                    continue
                srcs_with_ch = [(cd / rel, ch["startMs"], ch["endMs"]) for cd, ch in zip(chunk_dirs, verified) if (cd / rel).is_file()]
                srcs = [x[0] for x in srcs_with_ch]
                dst = run_plain / rel
                dst.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
                if rel.startswith("bars/") and (rel.endswith("-H1.csv") or rel.endswith("-M5.csv")):
                    if len(srcs_with_ch) != len(chunk_dirs):
                        _wp_fail("CHUNK_FILES_MISSING:" + rid_str)
                    _merge_csv_bar_files(srcs_with_ch, dst)
                elif rel.startswith("bars/") and rel.endswith("-coverage.json"):
                    if len(srcs) != len(chunk_dirs):
                        _wp_fail("CHUNK_FILES_MISSING:" + rid_str)
                    _merge_coverage_json_files(srcs, dst)
                elif rel.startswith("gaps/") and (rel.endswith("-gaps.json") or rel.endswith("-D4.json")):
                    _merge_gap_json_files(srcs, dst)
                else:
                    shutil.copyfile(srcs[0], dst)
            for cd in chunk_dirs:
                if cd != run_plain and cd.exists():
                    shutil.rmtree(cd)
        write_json(run_plain / "collection-status.json", {
            "complete": True, "mode": "h1_m5_bid_ask", "windowUtc": [iso(merged_start), iso(merged_end)],
            "chunkCount": len(verified), "symbols": run_syms})
        per_symbol = {}
        for sym in run_syms:
            h1o = _wp_validate_prefix_bars(run_plain / "bars" / (sym + "-H1.csv"), HOUR, merged_start, merged_end)
            m5o = _wp_validate_prefix_bars(run_plain / "bars" / (sym + "-M5.csv"), M5, merged_start, merged_end)
            # MINOR-1: internal continuity of the merged prefix (multi-week silences are rejected fail-closed).
            max_gap_h1 = _wp_check_internal_continuity(h1o, sym, "H1")
            max_gap_m5 = _wp_check_internal_continuity(m5o, sym, "M5")
            if h1o[0] - merged_start > COVERAGE_EDGE_MS or h1o[0] > ANNUAL_FROM - int(warmup_days) * DAY + COVERAGE_EDGE_MS:
                _wp_fail("INSUFFICIENT_WARMUP_COVERAGE:" + sym)
            if ANNUAL_FROM - (h1o[-1] + HOUR) > COVERAGE_EDGE_MS:
                _wp_fail("SEAM_GAP:" + sym)
            per_symbol[sym] = {"firstH1Utc": iso(h1o[0]), "lastH1CloseUtc": iso(h1o[-1] + HOUR), "h1Bars": len(h1o),
                               "maxInternalGapH1Hours": max_gap_h1 / HOUR, "maxInternalGapM5Hours": max_gap_m5 / HOUR}
        d1_completeness(run_plain, run_syms)
        specs_path = run_plain / "contract_specs.json"
        if not specs_path.is_file():
            _wp_fail("TERMS_MISSING:" + rid_str)
        specs = json.loads(specs_path.read_text(encoding="utf-8"))
        if not isinstance(specs, dict) or specs.get("termsStatus") != "TERMS_CAPTURED" or specs.get("termsComplete") is False:
            _wp_fail("TERMS_NOT_CAPTURED:" + rid_str)
        _wp_check_oos_counter(specs, rid_str)
        normalize_terms(specs, run_syms)
        for p in sorted(run_plain.rglob("*")):
            if p.is_file():
                prov_files[p.relative_to(plain).as_posix()] = sha256_file(p)
        seen_syms.update(run_syms)
        runs.append({"runId": rid_str, "headSha": head_sha, "relDir": run_plain.relative_to(plain).as_posix(),
                     "symbols": run_syms, "chunkCount": len(verified),
                     "windowUtc": [iso(merged_start), iso(merged_end)], "complete": True,
                     "termsStatus": "TERMS_CAPTURED", "perSymbol": per_symbol})
    missing = sorted(set(expected_roster) - seen_syms)
    if missing:
        _wp_fail("SYMBOL_MISSING:" + ",".join(missing))
    manifest = {
        "schema": WARMUP_PREFIX_SCHEMA,
        "scope": "DEV_WAVE2EVAL_ONLY",
        "replayCloudParityClaimed": False,
        "warmupPrefixEnabled": True,
        "warmupPrefixRunIds": [r["runId"] for r in runs],
        "annualWindowUtc": [iso(ANNUAL_FROM), iso(ANNUAL_UNTIL)],
        "prefixWindowUtc": [iso(min(parse_utc(r["windowUtc"][0]) for r in runs)), iso(ANNUAL_FROM)],
        "warmupDaysRequired": int(warmup_days),
        "tradeFromUtc": iso(ANNUAL_FROM),
        "activeTradingDays": (ANNUAL_UNTIL - ANNUAL_FROM) // DAY,
        "roster": sorted(expected_roster),
        "oosRowsSeen": 0,
        "runs": runs,
    }
    write_json(plain / WARMUP_PREFIX_MANIFEST, manifest)
    prov_files[WARMUP_PREFIX_MANIFEST] = sha256_file(plain / WARMUP_PREFIX_MANIFEST)
    prov_path = work / "prepare-provenance.json"
    if prov_path.is_file():
        prov = json.loads(prov_path.read_text(encoding="utf-8"))
        files = prov.get("files") or {}
        files.update(prov_files)
        prov["files"] = files
        prov["warmupPrefix"] = manifest
        write_json(prov_path, prov)
    return manifest


def prepare_warmup_prefix(work: Path, run_ids: list[str], expected_roster: list[str],
                          local_dirs: list[Path] | None = None) -> dict:
    from research.custody_new import unseal_new
    key = custody_key()
    entries: list[tuple[Path, str, str | None]] = []
    if local_dirs:
        for d in local_dirs:
            art = Path(d).resolve()
            if not art.is_dir():
                _wp_fail("DIR_MISSING:" + str(art))
            rid = ""
            for name in ("chunk-manifest.json", "manifest.json"):
                if (art / name).is_file():
                    rid = str(json.loads((art / name).read_text(encoding="utf-8")).get("runId") or "")
                    break
            entries.append((art, rid or art.name, None))
    else:
        token = os.environ.get("GH_TOKEN") or os.environ.get("GITHUB_TOKEN") or ""
        if not token:
            raise SystemExit("MXM_WAVE2_GH_TOKEN_MISSING")
        repo_name = os.environ.get("GITHUB_REPOSITORY", "mariancradulescu/mxm-quant-cloud")
        for rid in run_ids:
            art, head_sha = _download_collection_run(repo_name, token, rid, work / "warmup-prefix" / rid)
            entries.append((art, rid, head_sha))
    return stage_warmup_prefix_collections(entries, work, unseal_new, key, expected_roster)


def load_warmup_prefix_manifest(plain: Path, roster: list[str]) -> dict:
    mp = plain / WARMUP_PREFIX_MANIFEST
    if not mp.is_file():
        _wp_fail("MANIFEST_MISSING")
    try:
        m = json.loads(mp.read_text(encoding="utf-8"))
    except ValueError:
        _wp_fail("MANIFEST_INVALID")
    if not isinstance(m, dict) or m.get("schema") != WARMUP_PREFIX_SCHEMA or m.get("warmupPrefixEnabled") is not True:
        _wp_fail("MANIFEST_INVALID")
    if not _wp_strict_zero(m.get("oosRowsSeen")):
        _wp_fail("OOS_ROWS_SEEN")
    if m.get("annualWindowUtc") != [iso(ANNUAL_FROM), iso(ANNUAL_UNTIL)] or m.get("tradeFromUtc") != iso(ANNUAL_FROM):
        _wp_fail("MANIFEST_INVALID")
    if sorted(m.get("roster") or []) != sorted(roster):
        _wp_fail("ROSTER_MISMATCH")
    runs = m.get("runs")
    if not isinstance(runs, list) or not runs:
        _wp_fail("MANIFEST_INVALID")
    seen: set[str] = set()
    for r in runs:
        rel = safe_rel(str(r.get("relDir") or ""))
        if not (plain / rel).is_dir():
            _wp_fail("DIR_MISSING")
        if r.get("complete") is not True or r.get("termsStatus") != "TERMS_CAPTURED":
            _wp_fail("INCOMPLETE")
        w = r.get("windowUtc")
        if not (isinstance(w, list) and len(w) == 2 and parse_utc(w[1]) == ANNUAL_FROM
                and parse_utc(w[0]) <= ANNUAL_FROM - int(m.get("warmupDaysRequired") or 30) * DAY):
            _wp_fail("WINDOW_NOT_BEFORE_ANNUAL_FROM")
        syms = list(r.get("symbols") or [])
        if seen & set(syms):
            _wp_fail("SYMBOL_OVERLAP")
        seen.update(syms)
    if sorted(seen) != sorted(roster):
        _wp_fail("SYMBOL_MISSING:" + ",".join(sorted(set(roster) - seen)))
    return m


def prepend_warmup_prefix_bars(annual_csv: Path, prefix_rows: list[list], period_ms: int, out_csv: Path,
                               roster: list[str]) -> dict:
    """Prepend authentic prefix bars (open < ANNUAL_FROM) to the annual bars; deduplicated, monotonically ordered,
    no overlap and no seam gap violation at 2024-10-01."""
    with open(annual_csv, newline="", encoding="utf-8") as f:
        r = csv.reader(f)
        header = next(r, None)
        if header is None:
            raise SystemExit("MXM_WAVE2_BASE_BARS_CSV_EMPTY")
        annual = [row for row in r if row]
    width = len(header)
    keys = set()
    first_annual: dict[str, int] = {}
    for row in annual:
        o = int(row[1])
        if o < ANNUAL_FROM:
            _wp_fail("ANNUAL_BAR_BEFORE_ANNUAL_FROM:" + row[0])
        if o >= ANNUAL_UNTIL or o + period_ms > ANNUAL_UNTIL:
            _wp_fail("OOS_BOUNDARY_VIOLATION:" + row[0])
        keys.add((row[0], o))
        first_annual[row[0]] = min(first_annual.get(row[0], o), o)
    last_prefix: dict[str, int] = {}
    first_prefix: dict[str, int] = {}
    prefix_opens: dict[str, list[int]] = {}
    pre = []
    for row in prefix_rows:
        o = int(row[1])
        if o >= ANNUAL_UNTIL:
            _wp_fail("OOS_BOUNDARY_VIOLATION:" + row[0])
        if o >= ANNUAL_FROM or o + period_ms > ANNUAL_FROM:
            _wp_fail("BAR_NOT_BEFORE_ANNUAL_FROM:" + row[0])
        if (row[0], o) in keys:
            _wp_fail("DUPLICATE_BAR:" + row[0])
        keys.add((row[0], o))
        last_prefix[row[0]] = max(last_prefix.get(row[0], o), o)
        first_prefix[row[0]] = min(first_prefix.get(row[0], o), o)
        prefix_opens.setdefault(row[0], []).append(o)
        padded = list(row[:width]) + ["0"] * max(0, width - len(row))
        pre.append(padded)
    for s in roster:
        if s not in last_prefix:
            _wp_fail("SYMBOL_MISSING:" + s)
        if first_prefix[s] > ANNUAL_FROM - 30 * DAY + COVERAGE_EDGE_MS:
            _wp_fail("INSUFFICIENT_WARMUP_COVERAGE:" + s)
        if s in first_annual and first_annual[s] - (last_prefix[s] + period_ms) > COVERAGE_EDGE_MS:
            _wp_fail("SEAM_GAP:" + s)
        _wp_check_internal_continuity(prefix_opens.get(s, []), s, "H1" if period_ms == HOUR else "M5")
    combined = pre + annual
    combined.sort(key=lambda x: (int(x[1]), x[0]))
    with open(out_csv, "w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(header)
        for row in combined:
            w.writerow(row)
    return {"prefixRows": len(pre), "annualRows": len(annual),
            "prefixFirstUtc": iso(min(first_prefix.values())) if first_prefix else None}



def prepare(args) -> int:
    plan = load_plan()
    work = private_dir(Path(args.work))
    write_json(work / "plan.json", plan)
    if plan.get("engine") not in ("clean_slate_mhtsr", "legacy_paired_symmetric", "no_offer_census", GATE1_PREFLOW_ENGINE):
        write_json(work / "prepare-status.json", {"status": "ENGINE_UNKNOWN"})
        raise SystemExit("MXM_WAVE2_PLAN_ENGINE_INVALID")
    if plan.get("source", {}).get("kind") == "NEW_D1_D4_COLLECTION":
        prov = prepare_oos(work, plan)
        write_json(work / "prepare-status.json", {"status": "OOS_COLLECTION_VERIFIED_AND_UNSEALED",
                                                  "collectionRunId": prov["collectionRunId"]})
        return 0
    repo = find_repo(args.repo)
    if repo is None:
        raise SystemExit("MXM_WAVE2_REPO_NOT_FOUND")
    prov = prepare_annual(work, repo)
    supp_dirs = [Path(d) for d in (getattr(args, "supplemental_collection_dirs", None) or [])]
    supp_ids = list(plan.get("supplementalDevCollectionRunIds") or (plan.get("source") or {}).get("supplementalDevCollectionRunIds") or [])
    status_payload = {"status": "ANNUAL_CUSTODY_DECRYPTED", "branches": prov["branches"]}
    if supp_dirs or supp_ids:
        if (
            plan.get("window") != "annual_2024_2025"
            or plan.get("economicQualification") is not False
            or plan.get("engine") not in (None, "clean_slate_mhtsr")
        ):
            raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_ONLY_VIOLATION")
        if any(str(x).strip() == CACHE_RUN for x in supp_ids):
            raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_BASE_CONFLICT")
        supp = prepare_supplemental_dev(work, supp_ids, supp_dirs if supp_dirs else None)
        status_payload["supplementalSymbols"] = supp["supplementalSymbols"]
        status_payload["assembledRosterCount"] = len(supp["assembledRoster"])
    wp_ids = warmup_prefix_request(plan)
    wp_dirs = [Path(d) for d in (getattr(args, "warmup_prefix_collection_dirs", None) or [])]
    if wp_ids is None and wp_dirs:
        raise SystemExit("MXM_WAVE2_WARMUP_PREFIX_RUN_IDS_WITHOUT_OPT_IN")
    if wp_ids is None and ((plain_wp := work / "plain" / WARMUP_PREFIX_MANIFEST).exists() or (work / "plain" / "warmup-prefix").exists()):
        raise SystemExit("MXM_WAVE2_WARMUP_PREFIX_STAGED_WITHOUT_OPT_IN")
    if wp_ids is not None:
        smp = work / "plain" / "supplemental-manifest.json"
        expected = list(json.loads(smp.read_text(encoding="utf-8"))["assembledRoster"]) if smp.is_file() else list(ANNUAL_SYMBOLS)
        wpm = prepare_warmup_prefix(work, wp_ids, expected, wp_dirs if wp_dirs else None)
        status_payload["warmupPrefixRunIds"] = wpm["warmupPrefixRunIds"]
    write_json(work / "prepare-status.json", status_payload)
    return 0


# --------------------------------------------------------------------------- aggregation (M3, m16)
def aggregate_ticks(tick_files, symbols, h1_path: Path, m5_path: Path, max_records=None) -> dict:
    """Strict causal aggregation of custodied BID/ASK ticks into H1 and M5 bars.

    A bar with open time T contains ticks with T <= t < T + period and is only known at
    T + period. Prices stay integers (price * 1e5) until written. Records with price 0
    (conflicting same-millisecond group in the custody encoder) are skipped and counted.
    Any record with an invalid ordinal/side or any trailing partial record aborts (M3).
    """
    h1, m5 = {}, {}
    stats = defaultdict(int)
    per_symbol = {s: defaultdict(int) for s in symbols}
    first_ms = last_ms = None
    n_sym = len(symbols)
    total = 0
    stop = False

    def upd(store, key, side, px):
        slot = store.get(key)
        if slot is None:
            slot = store[key] = [None, None]
        a = slot[side]
        if a is None:
            slot[side] = [px, px, px, px, 1]
        else:
            if px > a[1]:
                a[1] = px
            if px < a[2]:
                a[2] = px
            a[3] = px
            a[4] += 1

    for tf in tick_files:
        with gzip.open(tf, "rb") as g:
            buf = b""
            while not stop:
                chunk = g.read(21 * 200_000)
                if not chunk:
                    break
                buf += chunk
                n = len(buf) // 21
                block, buf = buf[: n * 21], buf[n * 21:]
                for at, ordinal, side, price in TICK.iter_unpack(block):
                    total += 1
                    if ordinal < 0 or ordinal >= n_sym or side not in (0, 1):
                        raise SystemExit("MXM_WAVE2_TICKS_CORRUPT_INVALID_RECORD")
                    if price <= 0:
                        stats["conflict_or_zero_price_records"] += 1
                        continue
                    if first_ms is None or at < first_ms:
                        first_ms = at
                    if last_ms is None or at > last_ms:
                        last_ms = at
                    upd(h1, (at // HOUR, ordinal), side, price)
                    upd(m5, (at // M5, ordinal), side, price)
                    per_symbol[symbols[ordinal]]["ticks"] += 1
                    if max_records and total >= max_records:
                        stop = True
                        break
            if buf and not stop:
                raise SystemExit("MXM_WAVE2_TICKS_CORRUPT_TRAILING_PARTIAL_RECORD")
        if stop:
            break

    def px(v):
        return Decimal(v) / PRICE_SCALE

    def dump(store, path, period):
        one_sided = rows = 0
        with open(path, "w", newline="") as f:
            w = csv.writer(f)
            w.writerow(["symbol", "open_ms", "bid_o", "bid_h", "bid_l", "bid_c",
                        "ask_o", "ask_h", "ask_l", "ask_c", "bid_ticks", "ask_ticks"])
            for (bucket, ordinal) in sorted(store, key=lambda k: (k[0], symbols[k[1]])):
                bid, ask = store[(bucket, ordinal)]
                if bid is None or ask is None:
                    one_sided += 1
                    continue
                if ask[3] < bid[3]:
                    stats["crossed_close_bars"] += 1
                w.writerow([symbols[ordinal], bucket * period, px(bid[0]), px(bid[1]), px(bid[2]), px(bid[3]),
                            px(ask[0]), px(ask[1]), px(ask[2]), px(ask[3]), bid[4], ask[4]])
                rows += 1
                per_symbol[symbols[ordinal]]["h1" if period == HOUR else "m5"] += 1
        return rows, one_sided

    h1_rows, h1_one = dump(h1, h1_path, HOUR)
    m5_rows, m5_one = dump(m5, m5_path, M5)
    return {"tickRecordsRead": total, "firstTickUtc": iso(first_ms) if first_ms else None,
            "lastTickUtc": iso(last_ms) if last_ms else None, "h1BarsBothSides": h1_rows,
            "h1BucketsOneSided": h1_one, "m5BarsBothSides": m5_rows, "m5BucketsOneSided": m5_one,
            "stats": dict(stats), "perSymbol": {k: dict(v) for k, v in per_symbol.items()}}


def _match_declared_holiday_gap(symbol: str, gap_start_ms: int, gap_end_ms: int) -> dict | None:
    gap_ms = gap_end_ms - gap_start_ms
    for win in DECLARED_EXCHANGE_HOLIDAY_GAPS.get(symbol, ()):
        if (
            gap_start_ms >= win["startMs"]
            and gap_end_ms <= win["endMs"]
            and gap_ms <= win["maxAllowedSilenceMs"]
        ):
            return {
                "name": win["name"],
                "startUtc": iso(gap_start_ms),
                "endUtc": iso(gap_end_ms),
                "durationHours": gap_ms / HOUR,
            }
    return None


def coverage_check(h1_csv: Path, m5_csv: Path, roster, from_ms: int, end_ms: int) -> dict:
    opens = defaultdict(list)
    m5n = defaultdict(int)
    with open(h1_csv) as f:
        r = csv.reader(f)
        next(r)
        for row in r:
            opens[row[0]].append(int(row[1]))
    with open(m5_csv) as f:
        r = csv.reader(f)
        next(r)
        for row in r:
            m5n[row[0]] += 1
    report, problems = {}, []
    for s in roster:
        o = sorted(t for t in opens.get(s, []) if from_ms <= t < end_ms)
        if not o:
            problems.append(s + ":NO_H1")
            report[s] = {"h1": 0}
            continue
        max_silence_ms = 0
        max_unexcused_silence_ms = 0
        declared_holiday_gaps = []
        for a, b in zip(o, o[1:]):
            gap = b - a
            if gap > max_silence_ms:
                max_silence_ms = gap
            if gap > COVERAGE_MAX_SILENCE_MS:
                matched = _match_declared_holiday_gap(s, a, b)
                if matched is not None:
                    declared_holiday_gaps.append(matched)
                    continue
            if gap > max_unexcused_silence_ms:
                max_unexcused_silence_ms = gap
        report[s] = {
            "h1": len(o),
            "m5": m5n.get(s, 0),
            "firstUtc": iso(o[0]),
            "lastUtc": iso(o[-1] + HOUR),
            "maxSilenceHours": max_silence_ms / HOUR,
            "maxUnexcusedSilenceHours": max_unexcused_silence_ms / HOUR,
            "declaredHolidayGaps": declared_holiday_gaps,
        }
        if o[0] - from_ms > COVERAGE_EDGE_MS:
            problems.append(s + ":LATE_START")
        if end_ms - (o[-1] + HOUR) > COVERAGE_EDGE_MS:
            problems.append(s + ":EARLY_END")
        if max_unexcused_silence_ms > COVERAGE_MAX_SILENCE_MS:
            problems.append(s + ":SILENCE_GT_5D")
        if m5n.get(s, 0) < len(o):
            problems.append(s + ":M5_SPARSER_THAN_H1")
    extra = sorted(set(opens) - set(roster))
    if extra:
        problems.append("UNEXPECTED_SYMBOLS:" + ",".join(extra))
    return {"complete": not problems, "problems": problems, "perSymbol": report}


def aggregate_d2_ticks(ticks_dir: Path, symbols: list[str], h1_path: Path, m5_path: Path) -> dict:
    """MAI-22: strict causal aggregation of D2 full_session_ticks (<qq per symbol & side) into H1/M5 BID/ASK bars."""
    h1, m5 = {}, {}
    stats = defaultdict(int)
    per_symbol = {s: defaultdict(int) for s in symbols}
    first_ms = last_ms = None
    total = 0

    def upd(store, key, side, px):
        slot = store.get(key)
        if slot is None:
            slot = store[key] = [None, None]
        a = slot[side]
        if a is None:
            slot[side] = [px, px, px, px, 1]
        else:
            if px > a[1]:
                a[1] = px
            if px < a[2]:
                a[2] = px
            a[3] = px
            a[4] += 1

    for ordinal, sym in enumerate(symbols):
        dig = hashlib.sha256(sym.encode()).hexdigest()
        for side_idx, side_label in ((0, "bid"), (1, "ask")):
            tpath = ticks_dir / (dig + "-" + side_label + "-full-session.ticks")
            cpath = ticks_dir / (dig + "-" + side_label + "-full-session.coverage")
            if not tpath.is_file() or not cpath.is_file():
                raise SystemExit("MXM_WAVE2_D2_SYMBOL_FILES_MISSING:" + sym)
            leaves = json.loads(cpath.read_text())
            if not isinstance(leaves, list) or len(leaves) == 0:
                raise SystemExit("MXM_WAVE2_D2_EMPTY_COVERAGE_LEAVES:" + sym)
            if any(lv[2] not in ACCEPTED_D2_LEAVES for lv in leaves):
                raise SystemExit("MXM_WAVE2_D2_INCOMPLETE_COVERAGE_LEAVES:" + sym)
            raw = tpath.read_bytes()
            if len(raw) % 16 != 0:
                raise SystemExit("MXM_WAVE2_D2_TICKS_CORRUPT_TRAILING_PARTIAL_RECORD")
            prev_at = None
            for at, price in D2_TICK.iter_unpack(raw):
                if prev_at is not None and at < prev_at:
                    raise SystemExit("MXM_WAVE2_D2_TICKS_UNSORTED:" + sym)
                prev_at = at
                total += 1
                if price <= 0:
                    stats["conflict_or_zero_price_records"] += 1
                    continue
                if first_ms is None or at < first_ms:
                    first_ms = at
                if last_ms is None or at > last_ms:
                    last_ms = at
                upd(h1, (at // HOUR, ordinal), side_idx, price)
                upd(m5, (at // M5, ordinal), side_idx, price)
                per_symbol[sym]["ticks"] += 1

    def px(v):
        return Decimal(v) / PRICE_SCALE

    def dump(store, path, period):
        one_sided = rows = 0
        with open(path, "w", newline="") as f:
            w = csv.writer(f)
            w.writerow(["symbol", "open_ms", "bid_o", "bid_h", "bid_l", "bid_c",
                        "ask_o", "ask_h", "ask_l", "ask_c", "bid_ticks", "ask_ticks"])
            for (bucket, ordinal) in sorted(store, key=lambda k: (k[0], symbols[k[1]])):
                bid, ask = store[(bucket, ordinal)]
                if bid is None or ask is None:
                    one_sided += 1
                    continue
                if ask[3] < bid[3]:
                    stats["crossed_close_bars"] += 1
                w.writerow([symbols[ordinal], bucket * period, px(bid[0]), px(bid[1]), px(bid[2]), px(bid[3]),
                            px(ask[0]), px(ask[1]), px(ask[2]), px(ask[3]), bid[4], ask[4]])
                rows += 1
                per_symbol[symbols[ordinal]]["h1" if period == HOUR else "m5"] += 1
        return rows, one_sided

    h1_rows, h1_one = dump(h1, h1_path, HOUR)
    m5_rows, m5_one = dump(m5, m5_path, M5)
    if total == 0 or h1_rows == 0 or m5_rows == 0:
        raise SystemExit("MXM_WAVE2_D2_NO_TICKS_OR_BARS")
    return {"source": "WAVE2_D2_FULL_SESSION_TICKS", "symbols": list(symbols),
            "tickRecordsRead": total, "firstTickUtc": iso(first_ms) if first_ms else None,
            "lastTickUtc": iso(last_ms) if last_ms else None, "h1BarsBothSides": h1_rows,
            "h1BucketsOneSided": h1_one, "m5BarsBothSides": m5_rows, "m5BucketsOneSided": m5_one,
            "stats": dict(stats), "perSymbol": {k: dict(v) for k, v in per_symbol.items()}}


def load_d1_bars(plain: Path, period: str):
    rows = []
    symbols = set()
    for p in sorted((plain / "bars").glob("*-" + period + ".csv")):
        sym = p.name[: -len("-" + period + ".csv")]
        symbols.add(sym)
        with open(p, newline="") as f:
            r = csv.reader(f)
            next(r)
            for row in r:
                if len(row) < 9:
                    raise SystemExit("MXM_WAVE2_D1_ROW_MALFORMED")
                rows.append([sym] + row[:9])
    return sorted(symbols), rows


def d1_completeness(plain: Path, symbols) -> dict:
    status_path = plain / "collection-status.json"
    if not status_path.exists():
        raise SystemExit("MXM_WAVE2_D1_COLLECTION_STATUS_MISSING")
    st = json.loads(status_path.read_text())
    if st.get("complete") is not True:
        raise SystemExit("MXM_WAVE2_D1_COLLECTION_INCOMPLETE")
    bad = {}
    for s in symbols:
        cov = plain / "bars" / (s + "-coverage.json")
        if not cov.exists():
            raise SystemExit("MXM_WAVE2_D1_COVERAGE_MISSING")
        leaves = json.loads(cov.read_text())
        # MAI-25 R3-B1: accept BID/ASK in any casing, but require both sides as non-empty leaf lists
        if not isinstance(leaves, dict):
            raise SystemExit("MXM_WAVE2_D1_COVERAGE_SCHEMA_INVALID:" + s)
        sides = {k.lower(): v for k, v in leaves.items() if isinstance(k, str) and k.lower() in ("bid", "ask")}
        if set(sides) != {"bid", "ask"} or any(not isinstance(v, list) or not v for v in sides.values()):
            raise SystemExit("MXM_WAVE2_D1_COVERAGE_SCHEMA_INVALID:" + s)
        if any(not isinstance(l, list) or len(l) < 3 for v in sides.values() for l in v):
            raise SystemExit("MXM_WAVE2_D1_COVERAGE_SCHEMA_INVALID:" + s)
        n = sum(1 for side in sides.values() for l in side if l[2] not in ("VERIFIED_COMPLETE_PAGE", "PROVIDER_NO_QUOTES"))
        if n:
            bad[s] = n
    if bad:
        raise SystemExit("MXM_WAVE2_D1_UNVERIFIED_LEAVES")
    return {"complete": True, "plan": st.get("plan"), "symbolsNotInBrokerRoster": st.get("symbolsNotInBrokerRoster")}


def gap_events_from_d4(plain: Path, out_csv: Path) -> int:
    n = 0
    with open(out_csv, "w", newline="") as f:
        w = csv.writer(f)
        w.writerow(["symbol", "next_open_ms", "closed_ms", "fraction"])
        for p in sorted((plain / "gaps").glob("*-D4.json")):
            sym = p.name[: -len("-D4.json")]
            for g in json.loads(p.read_text()).get("gaps", []):
                frac = max(abs(Decimal(g["bidGapFraction"])), abs(Decimal(g["askGapFraction"])))
                w.writerow([sym, int(g["nextBarOpenMs"]), int(g["closedMs"]), frac])
                n += 1
    return n


# --------------------------------------------------------------------------- terms (B4)
def _num(v, name, sym):
    if v is None:
        raise SystemExit("MXM_WAVE2_TERMS_FIELD_MISSING:%s:%s" % (sym, name))
    return v


def normalize_custody_captured(rows) -> dict:
    """AnnualMonetaryBook Captured[] = {Symbol, Terms{Contract, Margin[], PriceDigits, AccountSwapFree, AccountType, MoneyDigits}}."""
    out = {}
    for row in rows:
        sym = row.get("Symbol")
        terms = row.get("Terms") or {}
        c = terms.get("Contract")
        if not sym or not isinstance(c, dict):
            raise SystemExit("MXM_WAVE2_TERMS_CUSTODY_ROW_INVALID")
        for k in CONTRACT_REQUIRED:
            _num(c.get(k), k, sym)
        margins = terms.get("Margin")
        if not isinstance(margins, list) or not margins:
            raise SystemExit("MXM_WAVE2_TERMS_MARGIN_LIST_MISSING:" + sym)
        unit = max((max(Decimal(str(m["BuyMargin"])), Decimal(str(m["SellMargin"]))) / Decimal(str(m["Units"]))
                    for m in margins if Decimal(str(m.get("Units", 0))) > 0), default=Decimal(0))
        if unit <= 0:
            raise SystemExit("MXM_WAVE2_TERMS_MARGIN_NONPOSITIVE:" + sym)
        out[sym] = {"contract": {k: c.get(k) for k in CONTRACT_FIELDS if k in c},
                    "marginPerUnitEur": str(unit), "priceDigits": terms.get("PriceDigits"),
                    "accountSwapFree": terms.get("AccountSwapFree"), "accountType": terms.get("AccountType"),
                    "moneyDigits": terms.get("MoneyDigits"), "termsSchema": "CUSTODY_ANNUAL_CAPTURED"}
        if c.get("Symbol") != sym:
            raise SystemExit("MXM_WAVE2_TERMS_SYMBOL_MISMATCH:" + sym)
    return out


def normalize_collector_specs(specs: dict) -> dict:
    """mxm.wave2.contract-specs.v2 written by mxm_wave2_readonly_collect.py (ProtoOASymbol wire names)."""
    terms_status = specs.get("termsStatus")
    # R1-m2: strict allowlist -- any non-None status other than TERMS_CAPTURED fails closed.
    if (terms_status is not None and terms_status != "TERMS_CAPTURED") or specs.get("termsComplete") is False:
        raise SystemExit("MXM_WAVE2_TERMS_NOT_VERIFIED:" + str(terms_status or "TERMS_INCOMPLETE"))
    if specs.get("captureErrors"):
        raise SystemExit("MXM_WAVE2_TERMS_CAPTURE_ERRORS_PRESENT")
    acct = specs.get("account") or {}
    if acct.get("depositAsset") != "EUR":
        raise SystemExit("MXM_WAVE2_TERMS_ACCOUNT_DEPOSIT_NOT_EUR")
    observed = _num(specs.get("observedAtMs"), "observedAtMs", "*")
    out = {}
    for row in specs.get("symbols", []):
        sym = row.get("symbol")
        if row.get("status") != "CAPTURED":
            raise SystemExit("MXM_WAVE2_TERMS_SYMBOL_NOT_CAPTURED:%s" % sym)
        for k in ("quoteAsset", "minVolume", "stepVolume", "maxVolume", "lotSize", "commissionType",
                  "preciseTradingCommissionRate", "pnlConversionFeeRate", "digits", "pipPosition"):
            _num(row.get(k), k, sym)
        m = row.get("expectedMarginAtMinVolume") or {}
        units = Decimal(row["minVolume"]) / 100
        unit = max(Decimal(_num(m.get("buyMargin"), "buyMargin", sym)), Decimal(_num(m.get("sellMargin"), "sellMargin", sym))) / units
        if unit <= 0:
            raise SystemExit("MXM_WAVE2_TERMS_MARGIN_NONPOSITIVE:" + sym)
        min_wire = row.get("preciseMinCommission")
        min_type = row.get("minCommissionType")
        legacy_ignored = False
        if min_wire is None and min_type is None:
            legacy = row.get("minCommission")
            if legacy not in (None, 0, "0"):
                # N7: the legacy field is not converted silently; declare it explicitly
                legacy_ignored = True
            min_wire, min_type = 0, 1  # absent on the wire = no minimum commission (declared below)
        contract = {
            "Symbol": sym, "QuoteAsset": row["quoteAsset"], "ObservedAtUtcMs": int(observed),
            "MinimumUnits": str(units), "VolumeStepUnits": str(Decimal(row["stepVolume"]) / 100),
            "MaximumUnits": str(Decimal(row["maxVolume"]) / 100), "LotUnits": str(Decimal(row["lotSize"]) / 100),
            "CommissionType": int(row["commissionType"]), "PreciseRateWire": int(row["preciseTradingCommissionRate"]),
            "MinimumCommissionType": int(_num(min_type, "minCommissionType", sym)),
            "PreciseMinimumWire": int(_num(min_wire, "preciseMinCommission", sym)),
            "MinimumCommissionAsset": row.get("minCommissionAsset"),
            "PnlConversionFeeBps": int(row["pnlConversionFeeRate"]),
            "SwapCalculationType": row.get("swapCalculationType"), "LongSwap": row.get("swapLong"),
            "ShortSwap": row.get("swapShort"), "PipPosition": row.get("pipPosition"),
            "SwapPeriodHours": row.get("swapPeriod"), "SwapTimeUtcMinute": row.get("swapTime"),
            "TripleSwapWeekday": row.get("swapRollover3Days"),  # ProtoOADayOfWeek: 0 = NONE (m3), 1..7 = Mon..Sun
            "ChargeSwapAtWeekends": row.get("chargeSwapAtWeekends"), "SkipSwapPeriods": row.get("skipSWAPPeriods"),
            "OriginalBrokerAuthenticated": True,
        }
        out[sym] = {"contract": contract, "marginPerUnitEur": str(unit), "priceDigits": int(row["digits"]),
                    "accountSwapFree": acct.get("swapFree"), "accountType": acct.get("accountType"),
                    "moneyDigits": acct.get("moneyDigits"), "termsSchema": "COLLECTOR_CONTRACT_SPECS_V2",
                    "minCommissionAbsentOnWire": row.get("preciseMinCommission") is None,
                    "legacyMinCommissionIgnored": legacy_ignored,
                    "minCommissionWarning": ("LEGACY_MIN_COMMISSION_PRESENT_BUT_PRECISE_FIELDS_ABSENT_TREATED_AS_ZERO"
                                             if legacy_ignored else None)}
    return out


def normalize_terms(raw, roster) -> tuple[list, dict]:
    if isinstance(raw, list) and all(isinstance(r, dict) and "Terms" in r for r in raw):
        by, schema = normalize_custody_captured(raw), "CUSTODY_ANNUAL_CAPTURED"
    elif isinstance(raw, dict) and str(raw.get("schema", "")) == "mxm.wave2.contract-specs.v2":
        by, schema = normalize_collector_specs(raw), "COLLECTOR_CONTRACT_SPECS_V2"
    else:
        raise SystemExit("MXM_WAVE2_TERMS_SCHEMA_UNKNOWN")
    missing = [s for s in roster if s not in by]
    if missing:
        raise SystemExit("MXM_WAVE2_TERMS_MISSING_FOR:" + ",".join(missing))
    rows = []
    for s in roster:
        r = by[s]
        q = r["contract"]["QuoteAsset"]
        if s in QUOTE_ASSET and QUOTE_ASSET[s] != q:
            raise SystemExit("MXM_WAVE2_TERMS_QUOTE_ASSET_CROSSCHECK_FAILED:" + s)
        if s not in QUOTE_ASSET and s.endswith(".US") and q != "USD":
            raise SystemExit("MXM_WAVE2_TERMS_QUOTE_ASSET_CROSSCHECK_FAILED:" + s)
        rows.append(dict(r, symbol=s, assetClass=infer_asset_class(s), factor=infer_factor(s)))
    return rows, {"schema": schema, "symbols": len(rows)}


# --------------------------------------------------------------------------- native harness (B2, B4)
def native_project() -> Path:
    for p in (HERE / "wave2eval" / "Wave2Eval.csproj", HERE / "native" / "Wave2Eval" / "Wave2Eval.csproj"):
        if p.exists():
            return p
    raise SystemExit("MXM_WAVE2_NATIVE_HARNESS_MISSING")


def dotnet_env(build_dir: Path) -> dict:
    home = private_dir(build_dir / "home")
    env = {"PATH": os.environ.get("PATH", "/usr/local/bin:/usr/bin:/bin"), "HOME": str(home),
           "DOTNET_CLI_HOME": str(home), "NUGET_PACKAGES": str(private_dir(build_dir / "nuget")),
           "DOTNET_SKIP_FIRST_TIME_EXPERIENCE": "1", "DOTNET_CLI_TELEMETRY_OPTOUT": "1", "DOTNET_NOLOGO": "1",
           "DOTNET_GENERATE_ASPNET_CERTIFICATE": "false", "DOTNET_ADD_GLOBAL_TOOLS_TO_PATH": "false",
           "DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE": "1", "TMPDIR": str(private_dir(build_dir / "tmp")),
           "LC_ALL": "C"}
    if os.environ.get("DOTNET_ROOT"):
        env["DOTNET_ROOT"] = os.environ["DOTNET_ROOT"]
    return env


def find_dotnet(env: dict) -> str:
    d = shutil.which("dotnet", path=env["PATH"])
    if d:
        return d
    for cand in ("/usr/share/dotnet/dotnet", "/usr/lib/dotnet/dotnet", "/workspace/tools/dotnet/dotnet"):
        if os.path.exists(cand):
            return cand
    raise SystemExit("MXM_WAVE2_DOTNET_NOT_FOUND")


def source_provenance(repo) -> dict:
    root = native_project().parent.parent.parent
    names = ["src/Mxm.Core/CleanSlate/MhTsrEngine.cs", "src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs",
             "src/Mxm.Core/NativeBrokerContractCosts.cs", "research/wave2eval/Program.cs"]
    out = {n: sha256_file(root / n) for n in names if (root / n).exists()}
    if repo is not None:
        try:
            out["headCommit"] = git(repo, "rev-parse", "HEAD").strip()
            out["workingTreeCleanForSources"] = git(repo, "status", "--porcelain", "--", "src/Mxm.Core", "research/wave2eval").strip() == ""
        except subprocess.CalledProcessError:
            out["headCommit"] = None
    return out


def build_native(build_dir: Path):
    proj = native_project()
    core = proj.parent.parent.parent / "src" / "Mxm.Core" / "Mxm.Core.csproj"
    if not core.exists():
        raise SystemExit("MXM_WAVE2_CORE_PROJECT_MISSING")
    env = dotnet_env(build_dir)
    dotnet = find_dotnet(env)
    p = subprocess.run([dotnet, "build", str(proj), "-c", "Release", "--nologo", "-warnaserror",
                        "--artifacts-path", str(build_dir / "artifacts")],
                       stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=env)
    if p.returncode != 0:
        tail = [l for l in p.stdout.decode(errors="replace").splitlines() if "error" in l.lower()][-5:]
        for l in tail:
            log("dotnet: " + l[:300])
        raise SystemExit("MXM_WAVE2_NATIVE_BUILD_FAILED")
    dlls = sorted((build_dir / "artifacts" / "bin" / "Wave2Eval").rglob("Wave2Eval.dll"))
    if not dlls:
        raise SystemExit("MXM_WAVE2_NATIVE_DLL_MISSING")
    return dotnet, dlls[0], env


def captured_terms_policy(args, out=None):
    """Gate for using captured (OOS-dated) broker terms in the native run. Fail-closed by default.

    --allow-captured-terms-for-sensitivity (opt-in) -> purpose SENSITIVITY (or --terms-purpose REPORTING); never a Dev result.
    --terms-purpose DEV_DECISION|QUALIFICATION additionally requires --quant-prereg-id (the capture is the stress block).
    """
    allow = bool(getattr(args, "allow_captured_terms_for_sensitivity", False))
    prereg = (getattr(args, "quant_prereg_id", None) or "").strip() or None
    purpose = getattr(args, "terms_purpose", None) or ("DEV_DECISION" if prereg else "SENSITIVITY")
    if not allow:
        fail("OOS_DATED_TERMS_CAPTURED_REQUIRES_OPT_IN", out, {"hint": "--allow-captured-terms-for-sensitivity"})
    if purpose in ("DEV_DECISION", "QUALIFICATION") and prereg is None:
        fail("OOS_DATED_TERMS_CAPTURED_FORBIDDEN_FOR_DEV_RESULT", out, {"purpose": purpose})
    if purpose not in ("DEV_DECISION", "QUALIFICATION", "SENSITIVITY", "REPORTING"):
        fail("OOS_DATED_TERMS_PURPOSE_INVALID", out, {"purpose": purpose})
    pol = {"termsPurpose": purpose, "allowCapturedTermsForSensitivity": True}
    if prereg:
        pol["quantPreregId"] = prereg
    return pol


def terms_dating_public(native_terms_dating, window_from_ms, window_end_ms):
    """Public OOS_DATED_TERMS block: the native run is STRESS_CURRENT_TARIFF; central commission status from the table."""
    if not native_terms_dating:
        return {"label": "CAUSAL", "nativeScenario": None, "nativeCentralEvaluated": True, "native": None}
    from research.terms.historical_tariffs import terms_dating_report
    syms = [p["symbol"] for p in native_terms_dating.get("projected", [])]
    return terms_dating_report(native_terms_dating, syms, int(window_from_ms), int(window_end_ms))


KNOWN_LIMITS = (
    "OOS evaluation supports both D1 bars (H1/M5 BID/ASK) and D2 full-session ticks (single or multi-chunk).",
    "Intraday swap schedules (e.g. BTCUSD/ETHUSD 4-hour) are priced by the canonical Core swap model (modulo-period phase, exact fractional accrual); excludedSymbols reports only the symbols actually excluded fail-closed by the native run.",
    "Captured contract terms dated after the window (OOS_DATED_TERMS) are projected backward ONLY as the labelled STRESS_CURRENT_TARIFF scenario (report.termsDating); the historical central case comes from research/terms/historical_tariffs.v1.json and is not evaluated by the native run; historicalTermsCertified=false.",
    "The EUR margin per unit is the currently captured margin, not rescaled with historical prices.",
    "The collection workflow has a 300-minute timeout; long OOS windows can be split into contiguous chunks and aggregated via comma-separated collection_run_id.",
    "Economic value remains UNDEMONSTRATED until real custody runs and an independent audit are complete.",
)

UNAUDITED_DISCLOSURE = ("CONDITIONAL_UNAUDITED: raw single-window check (REAL label, canonical parameters, complete coverage, "
                        "NET > 0, continuous DD < 0.30, every eligible week >= 21 closed cycles). It is conditional on the "
                        "disclosed tariff projection and exclusions, has not been independently audited, and does NOT "
                        "demonstrate economic profitability.")
DISCLOSURES_DOC = "research/WAVE2_HOOKS_DISCLOSURES.md"


# --------------------------------------------------------------------------- evaluate


def build_amb(build_dir: Path):
    """Locate prebuilt AnnualMonetaryBook Mxm.Replay.dll or build it offline into build_dir."""
    env = dotnet_env(build_dir)
    dotnet = find_dotnet(env)
    prebuilt = HERE.parent / "research" / "AnnualMonetaryBook" / "bin" / "Release" / "net10.0" / "Mxm.Replay.dll"
    if prebuilt.is_file():
        return dotnet, prebuilt, env
    proj = HERE.parent / "research" / "AnnualMonetaryBook" / "AnnualMonetaryBook.csproj"
    if not proj.is_file():
        raise SystemExit("MXM_WAVE2_AMB_PROJECT_MISSING")
    p = subprocess.run([dotnet, "build", str(proj), "-c", "Release", "-p:MxmTargetFramework=net10.0", "--nologo",
                        "--artifacts-path", str(build_dir / "amb-artifacts")],
                       stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=env)
    if p.returncode != 0:
        raise SystemExit("MXM_WAVE2_AMB_BUILD_FAILED")
    dlls = sorted((build_dir / "amb-artifacts").rglob("Mxm.Replay.dll"))
    if not dlls:
        raise SystemExit("MXM_WAVE2_AMB_DLL_MISSING")
    return dotnet, dlls[0], env


def _convert_d2_to_amb_ticks_gz(ticks_dir: Path, symbols: list[str], dst_gz: Path) -> int:
    """Convert D2 per-symbol <qq tick files into AnnualMonetaryBook 21-byte <qiBq ticks.bin.gz."""
    recs = []
    for ordinal, sym in enumerate(symbols):
        dig = hashlib.sha256(sym.encode()).hexdigest()
        for side_idx, side_label in ((0, "bid"), (1, "ask")):
            tpath = ticks_dir / (dig + "-" + side_label + "-full-session.ticks")
            raw = tpath.read_bytes()
            if len(raw) % 16 != 0:
                raise SystemExit("MXM_WAVE2_D2_TICKS_CORRUPT_TRAILING_PARTIAL_RECORD")
            for at, price in D2_TICK.iter_unpack(raw):
                recs.append((at, ordinal, side_idx, price))
    recs.sort(key=lambda r: (r[0], r[1], r[2]))
    with gzip.open(dst_gz, "wb", compresslevel=1) as gz:
        for at, ordinal, side_idx, price in recs:
            gz.write(TICK.pack(at, ordinal, side_idx, price))
    return len(recs)


def _ensure_amb_terms(plain: Path, dst_terms: Path, symbols: list[str], from_ms: int) -> str:
    """Ensure terms.json is in AnnualMonetaryBook Captured[] schema."""
    for cand in (plain / "shared" / "terms.json", plain / "terms.json"):
        if cand.is_file():
            raw = json.loads(cand.read_text())
            if isinstance(raw, list) and raw and isinstance(raw[0], dict) and "Terms" in raw[0]:
                shutil.copyfile(cand, dst_terms)
                return cand.name
    # Fallback: synthesize Captured[] from normalized collector contract_specs.json
    spec_path = plain / "contract_specs.json"
    if not spec_path.is_file():
        raise SystemExit("MXM_WAVE2_AMB_TERMS_MISSING")
    rows, _ = normalize_terms(json.loads(spec_path.read_text()), symbols)
    captured = []
    for r in rows:
        c = r["contract"]
        captured.append({
            "Symbol": r["symbol"],
            "SourceProjectedAt": from_ms,
            "SourceAcquiredAt": int(c.get("ObservedAtUtcMs") or from_ms),
            "Terms": {
                "Contract": c,
                "Margin": [{"Units": 1, "BuyMargin": float(r["marginPerUnitEur"]), "SellMargin": float(r["marginPerUnitEur"])}],
                "ShortAllowed": True,
                "TradingMode": 0,
                "AccountSwapFree": r.get("accountSwapFree", False),
                "AccountType": r.get("accountType", 0),
                "MoneyDigits": r.get("moneyDigits", 2),
                "PriceDigits": r.get("priceDigits", 5),
                "Digest": hashlib.sha256(r["symbol"].encode()).hexdigest(),
                "SourceRun": "WAVE2_NORMALIZED",
            },
        })
    write_json(dst_terms, captured)
    return spec_path.name


def prepare_amb_work_dir(plain: Path, work_dir: Path, from_ms: int, until_ms: int, symbols: list[str],
                         symmetric: bool = False, obs_start_ms: int | None = None,
                         engine_name: str = "legacy_paired_symmetric") -> dict:
    """MAI-23 B4: materialize an AnnualMonetaryBook model-input directory strictly from REAL decrypted inputs (fail-closed if any required input is missing; NEVER fabricate empty ticks/H1/forecasts/coverage)."""
    private_dir(work_dir)
    # 1. Ticks (mandatory)
    ticks_dst = work_dir / "ticks.bin.gz"
    tick_src_label = None
    for cand in (plain / "annual-ticks.bin.gz", plain / "ticks.bin.gz"):
        if cand.is_file() and cand.stat().st_size > 0:
            shutil.copyfile(cand, ticks_dst)
            tick_src_label = cand.name
            break
    if tick_src_label is None and (plain / "ticks").is_dir():
        n_recs = _convert_d2_to_amb_ticks_gz(plain / "ticks", symbols, ticks_dst)
        if n_recs <= 0:
            raise SystemExit("MXM_WAVE2_AMB_INPUT_MISSING_TICKS")
        tick_src_label = "d2-converted-ticks.bin.gz"
    if tick_src_label is None:
        raise SystemExit("MXM_WAVE2_AMB_INPUT_MISSING_TICKS")

    # 2. Terms (mandatory)
    terms_origin = _ensure_amb_terms(plain, work_dir / "terms.json", symbols, from_ms)

    # 3. H1 source (mandatory — never fabricate {"Series": []})
    h1_dir = private_dir(work_dir / "h1")
    h1_dst = h1_dir / "source.json"
    h1_copied = False
    for cand in (plain / "shared" / "h1" / "source.json", plain / "h1" / "source.json", plain / "h1.json"):
        if cand.is_file():
            shutil.copyfile(cand, h1_dst)
            h1_copied = True
            break
    if not h1_copied:
        raise SystemExit("MXM_WAVE2_AMB_INPUT_MISSING_H1_SOURCE")

    # 4. Frozen forecasts (mandatory — or observation-forecasts.json + observation-origins.json for no_offer_census)
    has_obs_pair = False
    for opt_name in ("observation-forecasts.json", "observation-origins.json"):
        for cand in (plain / opt_name, plain / "shared" / opt_name):
            if cand.is_file():
                shutil.copyfile(cand, work_dir / opt_name)
                break
    if (work_dir / "observation-forecasts.json").is_file() and (work_dir / "observation-origins.json").is_file():
        has_obs_pair = True

    frozen_copied = False
    for cand in (plain / "frozen.json", plain / "shared" / "frozen.json"):
        if cand.is_file():
            shutil.copyfile(cand, work_dir / "frozen.json")
            frozen_copied = True
            break
    if not frozen_copied:
        if engine_name == "no_offer_census" and has_obs_pair:
            write_json(work_dir / "frozen.json", [])
        else:
            raise SystemExit("MXM_WAVE2_AMB_INPUT_MISSING_FORECASTS")

    # Optional cycle-bank.json (copied if present; AnnualMonetaryBook only reads it when NativeCompleteCycleLearning=true)
    for cand in (plain / "cycle-bank.json", plain / "shared" / "cycle-bank.json"):
        if cand.is_file():
            shutil.copyfile(cand, work_dir / "cycle-bank.json")
            break

    # 5. Coverage (mandatory — from custody coverage.json or truthful verified D2 .coverage leaves; NEVER fabricate)
    cov_dst = work_dir / "coverage.json"
    cov_copied = False
    for cand in (plain / "coverage.json", plain / "shared" / "coverage.json"):
        if cand.is_file():
            shutil.copyfile(cand, cov_dst)
            cov_copied = True
            break
    if not cov_copied and (plain / "ticks").is_dir():
        cov_rows = []
        for s in symbols:
            dig = hashlib.sha256(s.encode()).hexdigest()
            for side_l, side_u in (("bid", "BID"), ("ask", "ASK")):
                cp = plain / "ticks" / (dig + "-" + side_l + "-full-session.coverage")
                if not cp.is_file():
                    raise SystemExit("MXM_WAVE2_AMB_INPUT_MISSING_COVERAGE")
                leaves = json.loads(cp.read_text())
                if not isinstance(leaves, list) or len(leaves) == 0:
                    raise SystemExit("MXM_WAVE2_D2_EMPTY_COVERAGE_LEAVES:" + s)
                if any((not isinstance(lv, list) or len(lv) < 3 or lv[2] not in ACCEPTED_D2_LEAVES) for lv in leaves):
                    raise SystemExit("MXM_WAVE2_D2_INCOMPLETE_COVERAGE_LEAVES:" + s)
                try:
                    if any(isinstance(lv[0], bool) or isinstance(lv[1], bool) for lv in leaves):
                        raise TypeError("bool")
                    intervals = [[int(lv[0]), int(lv[1])] for lv in leaves]
                except (ValueError, TypeError, OverflowError):
                    raise SystemExit("MXM_WAVE2_D2_COVERAGE_TIMESTAMP_INVALID:" + s)
                cov_rows.append({"Symbol": s, "Side": side_u, "Day": from_ms, "Intervals": intervals})
        write_json(cov_dst, cov_rows)
        cov_copied = True
    if not cov_copied:
        raise SystemExit("MXM_WAVE2_AMB_INPUT_MISSING_COVERAGE")

    manifest = {
        "Study": "OWNER_ANNUAL_CONDITIONAL_MONETARY_PREFIX_1",
        "From": from_ms,
        "Until": until_ms,
        "DeclaredAt": until_ms,
        "SourceSha256": sha256_file(work_dir / "terms.json"),
        "RegistrationSha256": sha256_file(work_dir / "ticks.bin.gz"),
        "H1": "h1/source.json",
        "H1Sha256": sha256_file(h1_dst),
        "Symbols": list(symbols),
        "Ticks": "ticks.bin.gz",
        "DecisionSymmetricContinuation": bool(symmetric),
    }
    if obs_start_ms is not None:
        manifest["ObservationStart"] = int(obs_start_ms)
    write_json(work_dir / "manifest.json", manifest)
    return {"ticksOrigin": tick_src_label, "termsOrigin": terms_origin, "manifestSha256": sha256_file(work_dir / "manifest.json")}


def _extract_amb_book_metrics(summary_obj: dict) -> dict:
    books = summary_obj.get("Books")
    if not isinstance(books, list) or len(books) == 0:
        raise SystemExit("MXM_WAVE2_AMB_SUMMARY_BOOKS_MISSING")
    by_name = {}
    for b in books:
        name = b.get("Name")
        if not name or not isinstance(name, str):
            raise SystemExit("MXM_WAVE2_AMB_SUMMARY_BOOK_NAME_MISSING")
        by_name[name] = b
    return by_name


def compare_amb_paired_summaries(asym_summary: dict, sym_summary: dict) -> dict:
    """MAI-23 B1: parse exact AnnualMonetaryBook Book.Finish JSON schema (fail-closed if required keys are missing; never default to 0)."""
    asym_books = _extract_amb_book_metrics(asym_summary)
    sym_books = _extract_amb_book_metrics(sym_summary)
    if set(asym_books) != set(sym_books):
        raise SystemExit("MXM_WAVE2_AMB_PAIRED_BOOK_SET_MISMATCH")

    def _req_dec(obj: dict, key: str, bn: str) -> Decimal:
        if key not in obj or obj[key] is None:
            raise SystemExit("MXM_WAVE2_AMB_SUMMARY_SCHEMA_FIELD_MISSING:%s:%s" % (bn, key))
        v = obj[key]
        if isinstance(v, bool):
            raise SystemExit("MXM_WAVE2_AMB_SUMMARY_SCHEMA_FIELD_INVALID:%s:%s" % (bn, key))
        try:
            d = Decimal(str(v))
        except Exception:
            raise SystemExit("MXM_WAVE2_AMB_SUMMARY_SCHEMA_FIELD_INVALID:%s:%s" % (bn, key))
        if not d.is_finite():
            raise SystemExit("MXM_WAVE2_AMB_SUMMARY_SCHEMA_FIELD_INVALID:%s:%s" % (bn, key))
        return d

    def _req_int(obj: dict, key: str, bn: str) -> int:
        if key not in obj or obj[key] is None:
            raise SystemExit("MXM_WAVE2_AMB_SUMMARY_SCHEMA_FIELD_MISSING:%s:%s" % (bn, key))
        v = obj[key]
        if isinstance(v, bool):
            raise SystemExit("MXM_WAVE2_AMB_SUMMARY_SCHEMA_FIELD_INVALID:%s:%s" % (bn, key))
        if isinstance(v, (float, Decimal)):
            if (isinstance(v, float) and not math.isfinite(v)) or (isinstance(v, Decimal) and not v.is_finite()):
                raise SystemExit("MXM_WAVE2_AMB_SUMMARY_SCHEMA_FIELD_INVALID:%s:%s" % (bn, key))
            if v != int(v):
                raise SystemExit("MXM_WAVE2_AMB_SUMMARY_SCHEMA_FIELD_INVALID:%s:%s" % (bn, key))
            return int(v)
        if not isinstance(v, int):
            try:
                if isinstance(v, str) and not re.fullmatch(r"[+-]?[0-9]+", v.strip()):
                    raise ValueError("non-int")
                return int(v)
            except (ValueError, TypeError):
                raise SystemExit("MXM_WAVE2_AMB_SUMMARY_SCHEMA_FIELD_INVALID:%s:%s" % (bn, key))
        return v

    def _opt_dec_str(obj: dict, key: str, bn: str = "") -> str | None:
        v = obj.get(key)
        if v is None:
            return None
        if isinstance(v, bool):
            raise SystemExit("MXM_WAVE2_AMB_SUMMARY_SCHEMA_FIELD_INVALID:%s:%s" % (bn, key))
        try:
            d = Decimal(str(v))
        except Exception:
            raise SystemExit("MXM_WAVE2_AMB_SUMMARY_SCHEMA_FIELD_INVALID:%s:%s" % (bn, key))
        if not d.is_finite():
            raise SystemExit("MXM_WAVE2_AMB_SUMMARY_SCHEMA_FIELD_INVALID:%s:%s" % (bn, key))
        return str(d)

    paired_diff = {}
    for bn in sorted(asym_books):
        ab = asym_books[bn]
        sb = sym_books[bn]
        a_ep = _req_int(ab, "CompleteEpisodes", bn)
        s_ep = _req_int(sb, "CompleteEpisodes", bn)
        a_net = _req_dec(ab, "ModelClosedNetEur", bn)
        s_net = _req_dec(sb, "ModelClosedNetEur", bn)
        a_dd = _req_dec(ab, "MaximumSampledDrawdown", bn)
        s_dd = _req_dec(sb, "MaximumSampledDrawdown", bn)
        a_cash = _req_dec(ab, "ModelCashEur", bn)
        s_cash = _req_dec(sb, "ModelCashEur", bn)
        a_pf = _req_int(ab, "PartialCloseFills", bn)
        s_pf = _req_int(sb, "PartialCloseFills", bn)
        a_open = _req_int(ab, "OpenPositions", bn)
        s_open = _req_int(sb, "OpenPositions", bn)
        a_pend = _req_int(ab, "PendingIntents", bn)
        s_pend = _req_int(sb, "PendingIntents", bn)

        a_by_inst = {r["Symbol"]: r for r in (ab.get("ByInstrument") or []) if isinstance(r, dict) and r.get("Symbol")}
        s_by_inst = {r["Symbol"]: r for r in (sb.get("ByInstrument") or []) if isinstance(r, dict) and r.get("Symbol")}
        inst_diff = {}
        for sym in sorted(set(a_by_inst) | set(s_by_inst)):
            ai, si = a_by_inst.get(sym), s_by_inst.get(sym)
            an = Decimal(str(ai["NetEur"])) if ai and ai.get("NetEur") is not None else Decimal(0)
            sn = Decimal(str(si["NetEur"])) if si and si.get("NetEur") is not None else Decimal(0)
            ae = int(ai["Episodes"]) if ai and ai.get("Episodes") is not None else 0
            se = int(si["Episodes"]) if si and si.get("Episodes") is not None else 0
            inst_diff[sym] = {
                "asymmetric": {"episodes": ae, "netEur": str(an)},
                "symmetric": {"episodes": se, "netEur": str(sn)},
                "deltaSymmetricMinusAsymmetric": {"episodes": se - ae, "netEur": str(sn - an)},
            }

        paired_diff[bn] = {
            "asymmetric": {
                "completeEpisodes": a_ep,
                "modelClosedNetEur": str(a_net),
                "maximumSampledDrawdown": str(a_dd),
                "modelCashEur": str(a_cash),
                "modelLiquidationEquityEur": _opt_dec_str(ab, "ModelLiquidationEquityEur", bn),
                "grossMidEur": None,  # Not exported by AnnualMonetaryBook Book.Finish (explicitly null, never 0)
                "partialCloseFills": a_pf,
                "openPositions": a_open,
                "pendingIntents": a_pend,
            },
            "symmetric": {
                "completeEpisodes": s_ep,
                "modelClosedNetEur": str(s_net),
                "maximumSampledDrawdown": str(s_dd),
                "modelCashEur": str(s_cash),
                "modelLiquidationEquityEur": _opt_dec_str(sb, "ModelLiquidationEquityEur", bn),
                "grossMidEur": None,
                "partialCloseFills": s_pf,
                "openPositions": s_open,
                "pendingIntents": s_pend,
            },
            "deltaSymmetricMinusAsymmetric": {
                "completeEpisodes": s_ep - a_ep,
                "modelClosedNetEur": str(s_net - a_net),
                "maximumSampledDrawdown": str(s_dd - a_dd),
                "modelCashEur": str(s_cash - a_cash),
                "partialCloseFills": s_pf - a_pf,
                "openPositions": s_open - a_open,
                "pendingIntents": s_pend - a_pend,
            },
            "byInstrument": inst_diff,
        }
    return paired_diff


def evaluate_legacy_paired_symmetric(args, plan: dict, work: Path, plain: Path, out: Path, priv: Path,
                                     scratch: Path, data_label: str, provenance: dict, canonical: dict,
                                     symbols: list[str], from_ms: int, end_ms: int, t0: float) -> int:
    """MAI-22/23: run AnnualMonetaryBook with DecisionSymmetricContinuation false vs true on identical custody."""
    dotnet, dll, env = build_amb(scratch / "amb-build")
    results = {}
    for tag, sym_flag in (("asymmetric", False), ("symmetric", True)):
        wdir = scratch / ("amb-" + tag + "-work")
        odir = scratch / ("amb-" + tag + "-out")
        if wdir.exists():
            shutil.rmtree(wdir)
        if odir.exists():
            shutil.rmtree(odir)
        private_dir(odir)
        prep_meta = prepare_amb_work_dir(plain, wdir, from_ms, end_ms, symbols, symmetric=sym_flag,
                                         engine_name="legacy_paired_symmetric")
        p = subprocess.run([dotnet, str(dll), str(wdir), str(odir)], env=env,
                           stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        if p.returncode != 0 or not (odir / "summary.json").is_file():
            fail("AMB_PAIRED_SYMMETRIC_FAILED_" + tag.upper(), out,
                 {"exitCode": p.returncode, "tail": p.stdout.decode(errors="replace")[-400:]})
        summ = json.loads((odir / "summary.json").read_text(), parse_float=Decimal)
        prot = wdir / "protected"
        if prot.is_dir():
            for pf in sorted(prot.iterdir()):
                if pf.is_file():
                    shutil.copyfile(pf, priv / (tag + "__" + pf.name))
        results[tag] = {"prep": prep_meta, "summary": summ}

    paired_diff = compare_amb_paired_summaries(results["asymmetric"]["summary"], results["symmetric"]["summary"])
    all_book_names = sorted(paired_diff)

    report = {
        "schema": "mxm.wave2.custody-evaluation.v2",
        "engine": "legacy_paired_symmetric",
        "status": "EVALUATED",
        "dataLabel": data_label,
        "economicStatus": "UNDEMONSTRATED",
        "unauditedConditionalWindowChecksPassed": False,
        "unauditedConditionalWindowChecksDisclosure": UNAUDITED_DISCLOSURE,
        "knownLimits": list(KNOWN_LIMITS),
        "disclosuresDocument": DISCLOSURES_DOC,
        "canonical": canonical,
        "provenance": provenance,
        "window": {"fromUtc": iso(from_ms), "endUtc": iso(end_ms)},
        "symbols": symbols,
        "pairedComparison": {
            "asymmetricDecisionSymmetricContinuation": False,
            "symmetricDecisionSymmetricContinuation": True,
            "byBook": paired_diff,
            "rawTimestampGroupsAsymmetric": results["asymmetric"]["summary"].get("RawTimestampGroups"),
            "rawTimestampGroupsSymmetric": results["symmetric"]["summary"].get("RawTimestampGroups"),
            "identicalInputProvenance": results["asymmetric"]["prep"]["ticksOrigin"] == results["symmetric"]["prep"]["ticksOrigin"],
        },
        "elapsedSeconds": round(time.time() - t0, 1),
    }
    md = "\n".join([
        "# MXM Wave 2 Custody Evaluation - legacy_paired_symmetric (%s)" % data_label,
        "",
        "| Field | Value |",
        "| --- | --- |",
        "| Engine | legacy_paired_symmetric (AnnualMonetaryBook) |",
        "| Status | EVALUATED |",
        "| Economic status | **UNDEMONSTRATED** |",
        "| Window | %s -> %s |" % (iso(from_ms), iso(end_ms)),
        "| Books compared | %d |" % len(all_book_names),
    ]) + "\n"
    write_json(out / "wave2_custody_evaluation.json", report)
    (out / "wave2_custody_evaluation.md").write_text(md)
    write_json(out / "status.json", {"status": "EVALUATED", "engine": "legacy_paired_symmetric",
                                     "economicStatus": "UNDEMONSTRATED", "dataLabel": data_label})
    with open(out / "SHA256SUMS", "w") as f:
        for p in sorted(out.iterdir()):
            if p.is_file() and p.name != "SHA256SUMS":
                f.write("%s  ./%s\n" % (sha256_file(p), p.name))
    print(json.dumps({"status": "EVALUATED", "engine": "legacy_paired_symmetric", "out": str(out),
                      "books": len(all_book_names), "dataLabel": data_label}, indent=1))
    return 0


def evaluate_no_offer_census(args, plan: dict, work: Path, plain: Path, out: Path, priv: Path,
                             scratch: Path, data_label: str, provenance: dict, canonical: dict,
                             symbols: list[str], from_ms: int, end_ms: int, t0: float) -> int:
    """MAI-22: run AnnualMonetaryBook --no-offer-census over the full window aggregated per ISO week."""
    dotnet, dll, env = build_amb(scratch / "amb-build")
    croot = scratch / "amb-census-root"
    cwork = croot / "model-input"
    cout = scratch / "amb-census-out"
    if croot.exists():
        shutil.rmtree(croot)
    if cout.exists():
        shutil.rmtree(cout)
    private_dir(cout)
    obs_start = from_ms + args.warmup_days * DAY if (from_ms + args.warmup_days * DAY) < end_ms else from_ms
    prep_meta = prepare_amb_work_dir(plain, cwork, from_ms, end_ms, symbols, symmetric=False, obs_start_ms=obs_start, engine_name="no_offer_census")
    p = subprocess.run([dotnet, str(dll), "--no-offer-census", str(croot), str(cout)], env=env,
                       stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    if p.returncode != 0 or not (cout / "discovery-funnel.json").is_file():
        fail("AMB_NO_OFFER_CENSUS_FAILED", out,
             {"exitCode": p.returncode, "tail": p.stdout.decode(errors="replace")[-400:]})
    funnel = json.loads((cout / "discovery-funnel.json").read_text())
    csumm = json.loads((cout / "census-summary.json").read_text())
    report = {
        "schema": "mxm.wave2.custody-evaluation.v2",
        "engine": "no_offer_census",
        "status": "EVALUATED",
        "dataLabel": data_label,
        "economicStatus": "UNDEMONSTRATED",
        "unauditedConditionalWindowChecksPassed": False,
        "unauditedConditionalWindowChecksDisclosure": UNAUDITED_DISCLOSURE,
        "knownLimits": list(KNOWN_LIMITS),
        "disclosuresDocument": DISCLOSURES_DOC,
        "canonical": canonical,
        "provenance": provenance,
        "window": {"fromUtc": iso(from_ms), "observationStartUtc": iso(obs_start), "endUtc": iso(end_ms)},
        "symbols": symbols,
        "census": {
            "scheduledClocks": csumm.get("ScheduledClocks", 0),
            "availableClocks": csumm.get("AvailableClocks", 0),
            "noOfferClocks": csumm.get("NoOfferClocks", 0),
            "totalOffers": csumm.get("TotalOffers", 0),
            "isoWeeksCovered": csumm.get("IsoWeeksCovered", 0),
            "overallReasons": funnel.get("OverallReasons", {}),
            "perIsoWeek": funnel.get("PerIsoWeek", {}),
            "prep": prep_meta,
        },
        "elapsedSeconds": round(time.time() - t0, 1),
    }
    md = "\n".join([
        "# MXM Wave 2 Custody Evaluation - no_offer_census (%s)" % data_label,
        "",
        "| Field | Value |",
        "| --- | --- |",
        "| Engine | no_offer_census (AnnualMonetaryBook IndependentObservation funnel) |",
        "| Status | EVALUATED |",
        "| Economic status | **UNDEMONSTRATED** |",
        "| Window | %s -> %s |" % (iso(obs_start), iso(end_ms)),
        "| Scheduled hourly clocks | %s |" % csumm.get("ScheduledClocks", 0),
        "| Available / No-offer clocks | %s / %s |" % (csumm.get("AvailableClocks", 0), csumm.get("NoOfferClocks", 0)),
        "| ISO weeks covered | %s |" % csumm.get("IsoWeeksCovered", 0),
    ]) + "\n"
    write_json(out / "wave2_custody_evaluation.json", report)
    (out / "wave2_custody_evaluation.md").write_text(md)
    shutil.copyfile(cout / "discovery-funnel.json", out / "discovery-funnel.json")
    write_json(out / "status.json", {"status": "EVALUATED", "engine": "no_offer_census",
                                     "economicStatus": "UNDEMONSTRATED", "dataLabel": data_label})
    with open(out / "SHA256SUMS", "w") as f:
        for p in sorted(out.iterdir()):
            if p.is_file() and p.name != "SHA256SUMS":
                f.write("%s  ./%s\n" % (sha256_file(p), p.name))
    print(json.dumps({"status": "EVALUATED", "engine": "no_offer_census", "out": str(out),
                      "isoWeeks": csumm.get("IsoWeeksCovered", 0), "dataLabel": data_label}, indent=1))
    return 0


# --------------------------------------------------------------------------- metrics
def iso_week(ms: int) -> str:
    d = datetime.fromtimestamp(ms / 1000, timezone.utc).isocalendar()
    return "%d-W%02d" % (d[0], d[1])


def parse_utc(s: str) -> int:
    return int(datetime.strptime(s, "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc).timestamp() * 1000)


def eligible_weeks(start: int, end: int):
    out = []
    t = (start // DAY) * DAY
    if t < start:
        t += DAY
    while datetime.fromtimestamp(t / 1000, timezone.utc).weekday() != 0:
        t += DAY
    while t + 7 * DAY <= end:
        out.append(iso_week(t))
        t += 7 * DAY
    return out


def _intersecting_iso_weeks(start_ms: int, end_ms: int, active_days: set[str] | None = None) -> list[dict]:
    """MAI-23 m1: exact millisecond window clipping per ISO week (consistent with eligible_weeks)."""
    if end_ms <= start_ms:
        return []
    first_day = (start_ms // DAY) * DAY
    last_day = ((end_ms - 1) // DAY) * DAY
    by_week: dict[str, dict] = {}
    t = first_day
    while t <= last_day:
        dt = datetime.fromtimestamp(t / 1000, timezone.utc)
        w = iso_week(t)
        slot = by_week.get(w)
        if slot is None:
            slot = by_week[w] = {"week": w, "overlapMs": 0, "inWindowCalendarDays": 0, "weekdaysInWindow": 0,
                                 "observedActiveTradingDays": 0 if active_days is not None else None}
        day_lo = max(t, start_ms)
        day_hi = min(t + DAY, end_ms)
        if day_hi > day_lo:
            slot["overlapMs"] += (day_hi - day_lo)
            if day_hi - day_lo == DAY:
                slot["inWindowCalendarDays"] += 1
            if dt.weekday() < 5:
                slot["weekdaysInWindow"] += 1
                if active_days is not None and dt.strftime("%Y-%m-%d") in active_days:
                    slot["observedActiveTradingDays"] += 1
        t += DAY
    out = []
    for w in sorted(by_week):
        slot = by_week[w]
        is_partial = slot["overlapMs"] < 7 * DAY
        obs = slot["observedActiveTradingDays"]
        is_holiday = (not is_partial) and (obs is not None) and (obs < 5)
        slot["isPartialWeek"] = is_partial
        slot["isHolidayOrShortenedWeek"] = is_holiday
        out.append(slot)
    return out


def _month_calendar_attestation(month_key: str, start_ms: int, end_ms: int, active_days: set[str] | None = None) -> dict:
    """MAI-23 m1: exact millisecond window clipping per calendar month."""
    yy, mm = int(month_key[:4]), int(month_key[5:7])
    cal_days = calendar.monthrange(yy, mm)[1]
    m_start = int(datetime(yy, mm, 1, tzinfo=timezone.utc).timestamp() * 1000)
    m_end = m_start + cal_days * DAY
    lo, hi = max(m_start, start_ms), min(m_end, end_ms)
    overlap_ms = max(0, hi - lo)
    days_in_win = 0
    weekdays_in_win = 0
    obs_days = 0 if active_days is not None else None
    if hi > lo:
        t = (lo // DAY) * DAY
        last_d = ((hi - 1) // DAY) * DAY
        while t <= last_d:
            dt = datetime.fromtimestamp(t / 1000, timezone.utc)
            d_lo, d_hi = max(t, lo), min(t + DAY, hi)
            if d_hi - d_lo == DAY:
                days_in_win += 1
            if dt.weekday() < 5:
                weekdays_in_win += 1
                if active_days is not None and dt.strftime("%Y-%m-%d") in active_days:
                    obs_days += 1
            t += DAY
    return {
        "calendarDaysInMonth": cal_days,
        "daysInWindow": days_in_win,
        "weekdaysInWindow": weekdays_in_win,
        "observedActiveTradingDays": obs_days,
        "isPartialMonth": overlap_ms < (m_end - m_start),
    }


def compute_report(summ: dict, cycles: list, data_label: str, agg: dict, terms_used: dict, provenance: dict,
                   trade_from: int, end: int, coverage: dict, canonical: dict, active_days: set[str] | None = None):
    weeks = defaultdict(int)          # HARD21-eligible closed cycles only
    terminal_weeks = defaultdict(int) # END_OF_WINDOW / FLOOR_GUARD_PENDING_AT_END reconciled positions
    week_gross = defaultdict(Decimal)
    week_costs = defaultdict(Decimal)
    week_net = defaultdict(Decimal)
    months = defaultdict(lambda: {"cycles": 0, "hard21_cycles": 0, "terminal_positions": 0,
                                  "gross": Decimal(0), "costs": Decimal(0), "net": Decimal(0)})
    per_symbol = defaultdict(lambda: {"cycles": 0, "hard21_cycles": 0, "terminal_positions": 0,
                                      "gross": Decimal(0), "spread": Decimal(0), "commission": Decimal(0),
                                      "swap": Decimal(0), "slippage": Decimal(0), "net": Decimal(0), "nets": [], "wins": 0})
    per_h = defaultdict(lambda: {"cycles": 0, "hard21_cycles": 0, "net": Decimal(0)})
    reasons = defaultdict(int)
    hard21_total = 0
    terminal_total = 0
    for c in cycles:
        net = Decimal(c["net_eur"])
        gross = Decimal(c["gross_mid_eur"])
        costs = Decimal(c["spread_cost_eur"]) + Decimal(c["commission_eur"]) - Decimal(c["swap_eur"]) + Decimal(c["slippage_eur"])
        exit_ms = int(c["exit_ms"])
        reason = (c.get("exit_reason") or "").strip()
        is_hard21 = bool(reason) and (reason not in NON_HARD21_TERMINAL_EXIT_REASONS) and ("PARTIAL" not in reason.upper())
        if "hard21_eligible" in c and str(c["hard21_eligible"]).strip() != "":
            col_ok = str(c["hard21_eligible"]).strip() == "1"
            if col_ok != is_hard21:
                raise SystemExit("MXM_WAVE2_HARD21_COLUMN_MISMATCH")
        wk = iso_week(exit_ms)
        if is_hard21:
            weeks[wk] += 1
            hard21_total += 1
        else:
            terminal_weeks[wk] += 1
            terminal_total += 1
        week_gross[wk] += gross
        week_costs[wk] += costs
        week_net[wk] += net
        m = c["exit_utc"][:7]
        months[m]["cycles"] += 1
        if is_hard21:
            months[m]["hard21_cycles"] += 1
        else:
            months[m]["terminal_positions"] += 1
        months[m]["gross"] += gross
        months[m]["costs"] += costs
        months[m]["net"] += net
        s = per_symbol[c["symbol"]]
        s["cycles"] += 1
        if is_hard21:
            s["hard21_cycles"] += 1
        else:
            s["terminal_positions"] += 1
        s["gross"] += gross
        for k, col in (("spread", "spread_cost_eur"), ("commission", "commission_eur"), ("swap", "swap_eur"), ("slippage", "slippage_eur")):
            s[k] += Decimal(c[col])
        s["net"] += net
        s["nets"].append(float(net))
        s["wins"] += 1 if net > 0 else 0
        per_h[c["horizon"]]["cycles"] += 1
        if is_hard21:
            per_h[c["horizon"]]["hard21_cycles"] += 1
        per_h[c["horizon"]]["net"] += net
        reasons[reason] += 1

    first_data = min(parse_utc(v["firstUtc"]) for v in coverage["perSymbol"].values() if v.get("firstUtc")) if coverage["perSymbol"] else trade_from
    last_data = max(parse_utc(v["lastUtc"]) for v in coverage["perSymbol"].values() if v.get("lastUtc")) if coverage["perSymbol"] else end
    w_start, w_end = max(trade_from, first_data), min(end, last_data)
    eligible = eligible_weeks(w_start, w_end)
    eligible_set = set(eligible)
    all_weeks_meta = _intersecting_iso_weeks(w_start, w_end, active_days)
    counts = [weeks.get(w, 0) for w in eligible]
    hard_ok = [w for w in eligible if weeks.get(w, 0) >= 21]

    weekly_report = {}
    for wm in all_weeks_meta:
        w = wm["week"]
        weekly_report[w] = {
            "hard21EligibleCycles": weeks.get(w, 0),
            "terminalReconciledPositions": terminal_weeks.get(w, 0),
            "totalCycles": weeks.get(w, 0) + terminal_weeks.get(w, 0),
            "grossMidEur": str(week_gross.get(w, Decimal(0))),
            "costsEur": str(week_costs.get(w, Decimal(0))),
            "netEur": str(week_net.get(w, Decimal(0))),
            "eligibleForHard21": w in eligible_set,
            "isPartialWeek": wm["isPartialWeek"],
            "inWindowCalendarDays": wm["inWindowCalendarDays"],
            "weekdaysInWindow": wm["weekdaysInWindow"],
            "observedActiveTradingDays": wm["observedActiveTradingDays"],
            "isHolidayOrShortenedWeek": wm["isHolidayOrShortenedWeek"],
        }

    cal_attest = {
        "full5TradingDayWeeks": sum(1 for wm in all_weeks_meta if wm["week"] in eligible_set and not wm["isHolidayOrShortenedWeek"]),
        "holidayOrShortenedFullWeeks": sum(1 for wm in all_weeks_meta if wm["week"] in eligible_set and wm["isHolidayOrShortenedWeek"]),
        "partialBoundaryWeeks": sum(1 for wm in all_weeks_meta if wm["isPartialWeek"]),
        "attestationBasis": "OBSERVED_H1_TRADING_DAYS" if active_days is not None else "CALENDAR_WEEKDAYS_ONLY_NO_HOLIDAY_FEED",
    }

    sym_report = {}
    for sym, s in sorted(per_symbol.items()):
        nets = s["nets"]
        n = len(nets)
        mean = sum(nets) / n if n else 0.0
        sd = (sum((x - mean) ** 2 for x in nets) / (n - 1)) ** 0.5 if n > 1 else 0.0
        sym_report[sym] = {"cycles": n, "hard21EligibleCycles": s["hard21_cycles"],
                           "terminalReconciledPositions": s["terminal_positions"],
                           "grossMidEur": str(s["gross"]), "spreadCostEur": str(s["spread"]),
                           "commissionEur": str(s["commission"]), "swapEur": str(s["swap"]), "slippageEur": str(s["slippage"]),
                           "netEur": str(s["net"]), "winRate": (s["wins"] / n) if n else None,
                           "irPerCycle": (mean / sd) if sd > 0 else None, "meanNetEurPerCycle": mean}
    gross = Decimal(str(summ["grossMidEur"]))
    net = Decimal(str(summ["netEur"]))
    costs_total = (Decimal(str(summ["spreadCostEur"])) + Decimal(str(summ["commissionEur"]))
                   - Decimal(str(summ["swapEur"])) + Decimal(str(summ["slippageEur"])))
    # DEFECT-6 / W4b: include ALL calendar months in the evaluated window (including 0-cycle months); never hide inactive periods.
    if w_end > w_start:
        dt_s = datetime.fromtimestamp(w_start / 1000, timezone.utc)
        dt_e = datetime.fromtimestamp((w_end - 1) / 1000, timezone.utc)
        yy, mm = dt_s.year, dt_s.month
        while (yy, mm) <= (dt_e.year, dt_e.month):
            _ = months[f"{yy:04d}-{mm:02d}"]
            mm += 1
            if mm > 12:
                mm = 1
                yy += 1
    month_list = sorted(months.items())
    pos_months = sum(1 for _, v in month_list if v["net"] > 0)
    neg_months = sum(1 for _, v in month_list if v["net"] < 0)
    nonpos_months = sum(1 for _, v in month_list if v["net"] <= 0)
    inactive_months = sum(1 for _, v in month_list if v["cycles"] == 0)
    neg_streak = worst_neg = 0
    nonpos_streak = worst_nonpos = 0
    for _, v in month_list:
        neg_streak = neg_streak + 1 if v["net"] < 0 else 0
        worst_neg = max(worst_neg, neg_streak)
        nonpos_streak = nonpos_streak + 1 if v["net"] <= 0 else 0
        worst_nonpos = max(worst_nonpos, nonpos_streak)
    half = len(month_list) // 2
    first_half = sum((v["net"] for _, v in month_list[:half]), Decimal(0))
    second_half = sum((v["net"] for _, v in month_list[half:]), Decimal(0))
    initial = Decimal(str(summ["initialCapitalEur"]))
    status = summ["status"]
    # N1: economicStatus is NEVER auto-stamped. The raw window-level check is reported separately
    # as a conditional, unaudited boolean that demonstrates nothing by itself.
    unaudited_window_checks = bool(status == "EVALUATED" and data_label.startswith("REAL_") and canonical["canonical"]
                    and coverage["complete"] and net > 0 and Decimal(str(summ["maxContinuousDrawdownFraction"])) < Decimal("0.30")
                    and bool(eligible) and len(hard_ok) == len(eligible))
    monthly_report = {}
    for m, v in month_list:
        mattest = _month_calendar_attestation(m, w_start, w_end, active_days)
        monthly_report[m] = {
            "cycles": v["cycles"],
            "hard21EligibleCycles": v["hard21_cycles"],
            "terminalReconciledPositions": v["terminal_positions"],
            "grossMidEur": str(v["gross"]),
            "costsEur": str(v["costs"]),
            "netEur": str(v["net"]),
            "monthEndEquityEur": summ["monthEndEquityEur"].get(m),
            **mattest,
        }
    report = {
        "schema": "mxm.wave2.custody-evaluation.v2",
        "engine": "clean_slate_mhtsr",
        "status": status,
        "dataLabel": data_label,
        "economicStatus": "UNDEMONSTRATED",
        "unauditedConditionalWindowChecksPassed": unaudited_window_checks,
        "unauditedConditionalWindowChecksDisclosure": UNAUDITED_DISCLOSURE,
        "knownLimits": list(KNOWN_LIMITS),
        "disclosuresDocument": DISCLOSURES_DOC,
        "canonical": canonical,
        "provenance": provenance,
        "aggregation": agg,
        "coverage": coverage,
        "termsUsed": terms_used,
        "window": {"tradeFromUtc": iso(trade_from), "endUtc": iso(end), "dataFirstUtc": iso(first_data), "dataLastUtc": iso(last_data),
                   "effectiveWindowStartUtc": iso(w_start), "effectiveWindowEndUtc": iso(w_end),
                   "effectiveCalendarDays": round(max(0, w_end - w_start) / DAY, 2),
                   "effectiveTradingDays": len([d for d in (active_days or set()) if iso(w_start)[:10] <= d <= iso(w_end)[:10]]) if active_days else round(max(0, w_end - w_start) / DAY, 2),
                   "meets12MonthEffectiveHorizon": bool((w_end - w_start) >= 365 * DAY and len(eligible) >= 52)},
        "capital": {"initialEur": str(initial), "finalBalanceEur": str(summ["finalBalanceEur"]),
                    "netPct": str((net / initial * 100).quantize(Decimal("0.0001"))) if initial else None,
                    "minAdverseEquityEur": str(summ["minAdverseEquityEur"]), "maxCloseEquityEur": str(summ["maxCloseEquityEur"]),
                    "fxReconversionDeltaEur": str(summ["fxReconversionDeltaEur"]),
                    "note": "finalBalance - initial - sum(NET); 0 by construction (one conversion rate per cycle, entry costs as charged)"},
        "pnl": {"grossMidEur": str(gross), "spreadCostEur": str(summ["spreadCostEur"]),
                "commissionEur": str(summ["commissionEur"]), "swapEur": str(summ["swapEur"]),
                "slippageEur": str(summ["slippageEur"]), "totalCostsEur": str(costs_total), "netEur": str(net),
                "stopFillBeyondStopEur": str(summ["stopFillBeyondStopEur"]),
                "reconciliationGrossMinusCostsMinusNet": str(gross - costs_total - net),
                "note": "BRUT is mid-to-mid; NET = BRUT - spread - commission + swap - slippage (swap signed)."},
        "drawdown": {"maxContinuousDrawdownFraction": summ["maxContinuousDrawdownFraction"],
                     "maxContinuousDrawdownAbsEur": summ["maxContinuousDrawdownAbsEur"],
                     "maxContinuousDrawdownAtUtc": summ["maxContinuousDrawdownAtUtc"],
                     "peakEur": summ["maxContinuousDrawdownPeakEur"], "minAdverseEquityEur": summ["minAdverseEquityEur"],
                     "maxFavorableEquityEur": summ.get("maxFavorableEquityEur"),
                     "maxBalanceDrawdownFraction": summ.get("maxBalanceDrawdownFraction"),
                     "intrabarMfePeakObserved": bool(summ.get("intrabarMfePeakObserved", False)),
                     "breachEventsAtOrAbove30Pct": summ["drawdownBreachEventsAtOrAbove30Pct"],
                     "basis": ("M5 continuous BID/ASK envelope with intrabar MFE peak observation (ObserveIntrabarFloatingPeak=true), liquidation marks incl. exit costs"
                               if summ.get("intrabarMfePeakObserved")
                               else "M5 dual continuous DD (Track A PR-A1): DD_A exact simultaneous close path carries the peak; DD_B conservative adverse BID/ASK envelope incl. pre-removal marks (reported); liquidation marks incl. exit costs"),
                     "dualCertification": summ.get("trackAPrA1"),
                     "ownerLimit": "< 0.30"},
        "hard21": {"eligibleWeeks": len(eligible), "weeksWithAtLeast21ClosedCycles": len(hard_ok),
                   "all_eligible_weeks_ge_21": bool(eligible) and len(hard_ok) == len(eligible),
                   "eligibleWindowUtc": [iso(w_start), iso(w_end)],
                   "eligibleWindowBasis": "trade window intersected with actual data coverage",
                   "excludedTerminalExitReasons": sorted(NON_HARD21_TERMINAL_EXIT_REASONS),
                   "excludedTerminalPositionsCount": terminal_total,
                   "calendarAttestation": cal_attest,
                   "minClosedCyclesPerEligibleWeek": min(counts) if counts else None,
                   "medianClosedCyclesPerEligibleWeek": sorted(counts)[len(counts) // 2] if counts else None,
                   "maxClosedCyclesPerEligibleWeek": max(counts) if counts else None,
                   "perWeek": {w: weeks.get(w, 0) for w in eligible}},
        "consistency": {"months": len(month_list), "positiveMonths": pos_months,
                        "negativeMonths": neg_months, "nonPositiveMonths": nonpos_months,
                        "inactiveMonths": inactive_months,
                        "longestNegativeMonthStreak": worst_neg,
                        "longestNonPositiveMonthStreak": worst_nonpos,
                        "weeksPositiveNet": sum(1 for w in eligible if week_net.get(w, 0) > 0),
                        "firstHalfNetEur": str(first_half), "secondHalfNetEur": str(second_half)},
        "cycles": {"closed": hard21_total, "hard21EligibleClosed": hard21_total,
                   "terminalReconciledPositions": terminal_total, "totalReconciled": len(cycles),
                   "admittedEntries": summ["admittedEntries"], "exitReasons": dict(reasons),
                   "byHorizon": {h: {"cycles": v["cycles"], "hard21EligibleCycles": v["hard21_cycles"], "netEur": str(v["net"])}
                                 for h, v in sorted(per_h.items())}},
        "weekly": weekly_report,
        "monthly": monthly_report,
        "perSymbol": sym_report,
        "excludedSymbols": summ.get("excludedSymbols"),
        "gapReserveFinal": summ.get("gapReserveFinal"),
        "decisions": summ.get("decisions"),
        "signals": {"emitted": summ["signalsEmitted"], "positiveScore": summ["signalsPositiveScore"], "mature": summ["signalsMature"]},
        "floorGuard": {"events": summ["floorGuardEvents"], "closed": summ["floorGuardClosed"],
                       "deferredClosedMarket": summ.get("floorGuardDeferredClosedMarket", 0),
                       "deferredClosedAtReopen": summ.get("floorGuardDeferredClosedAtReopen", 0),
                       "pendingUnresolvedAtEnd": summ.get("floorGuardPendingUnresolvedAtEnd", 0)},
        "cleanSlateFitness": ({**(summ.get("cleanSlateFitness") or {}),
                               "ownerHard21WeeklyGatePassed": bool(eligible) and len(hard_ok) == len(eligible),
                               "effectiveSearchEligible": bool((summ.get("cleanSlateFitness") or {}).get("searchEligible")) and bool(eligible) and len(hard_ok) == len(eligible)}
                              if isinstance(summ.get("cleanSlateFitness"), dict) else None),
        "dynamicUniverse": summ.get("dynamicUniverse"),
        "shadowReplay": summ.get("shadowReplay"),
        "crossMarket": summ.get("crossMarket"),
        "activeDecisionGates": summ.get("activeDecisionGates"),
        "passiveTelemetryObservers": summ.get("passiveTelemetryObservers"),
        "execution": summ.get("execution"),
        "costModel": summ.get("costModel"),
        "orders": 0, "liveOrDemoActivated": False, "cloudActivated": False,
    }
    md = "\n".join([
        "# MXM Wave 2 Custody Evaluation (%s)" % data_label,
        "",
        "| Metric | Value |",
        "| --- | --- |",
        "| Status | %s (canonical=%s) |" % (status, canonical["canonical"]),
        "| Economic status | **UNDEMONSTRATED** |",
        "| Unaudited conditional window checks | %s (NOT an economic demonstration) |" % unaudited_window_checks,
        "| Capital | %s EUR -> %s EUR (%s%%) |" % (initial, summ["finalBalanceEur"], report["capital"]["netPct"]),
        "| BRUT (mid-to-mid) | %s EUR |" % gross,
        "| Costs (spread / comm / swap / slip) | %s / %s / %s / %s EUR (total %s EUR) |" % (
            summ["spreadCostEur"], summ["commissionEur"], summ["swapEur"], summ["slippageEur"], costs_total),
        "| NET | %s EUR |" % net,
        "| %s | %.4f%% (%s EUR at %s) |" % (
            ("Max continuous DD (M5 intrabar MFE+MAE)" if summ.get("intrabarMfePeakObserved") else "Max continuous DD (M5 dual: DD_B envelope, peak on DD_A exact path)"),
            float(summ["maxContinuousDrawdownFraction"]) * 100, summ["maxContinuousDrawdownAbsEur"], summ["maxContinuousDrawdownAtUtc"]),
        "| Effective horizon (trading days / meets >=12m OWNER) | %s days / %s |" % (
            report["window"]["effectiveTradingDays"], report["window"]["meets12MonthEffectiveHorizon"]),
        "| HARD21 | %d/%d eligible weeks >= 21 (min=%s, med=%s, max=%s; excluded terminal=%d) |" % (
            len(hard_ok), len(eligible), report["hard21"]["minClosedCyclesPerEligibleWeek"],
            report["hard21"]["medianClosedCyclesPerEligibleWeek"], report["hard21"]["maxClosedCyclesPerEligibleWeek"],
            terminal_total),
        "| Closed cycles (HARD21-eligible / terminal) | %s / %s |" % (hard21_total, terminal_total),
        "| Positive months / longest neg / non-pos streak | %d/%d / %d / %d |" % (
            pos_months, len(month_list), worst_neg, worst_nonpos),
        "| First half / second half NET | %s / %s EUR |" % (first_half, second_half),
        "| CleanSlateFitness (score / eligible / hard21Weeks / minWeekTrips / posWeekRec) | %s / %s / %s/%s / %s / %s |" % (
            (summ.get("cleanSlateFitness") or {}).get("score"),
            (summ.get("cleanSlateFitness") or {}).get("searchEligible"),
            (summ.get("cleanSlateFitness") or {}).get("eligibleWeeksMeetingHard21"),
            (summ.get("cleanSlateFitness") or {}).get("eligibleWeeksCount"),
            (summ.get("cleanSlateFitness") or {}).get("minEligibleWeekRoundTrips"),
            (summ.get("cleanSlateFitness") or {}).get("positiveWeekRecurrence")),
        "| DynamicUniverse eligible (start / end) | %s/%s / %s/%s |" % (
            ((summ.get("dynamicUniverse") or {}).get("atTradeStart") or {}).get("selectedCount"),
            ((summ.get("dynamicUniverse") or {}).get("atTradeStart") or {}).get("totalAssessed"),
            ((summ.get("dynamicUniverse") or {}).get("atEndOfWindow") or {}).get("selectedCount"),
            ((summ.get("dynamicUniverse") or {}).get("atEndOfWindow") or {}).get("totalAssessed")),
        "| ShadowReplay (matured / pending / evicted / meanNetBps) | %s / %s / %s / %s |" % (
            (summ.get("shadowReplay") or {}).get("maturedEpisodes"),
            (summ.get("shadowReplay") or {}).get("pendingEpisodes"),
            (summ.get("shadowReplay") or {}).get("evictedEpisodes"),
            (summ.get("shadowReplay") or {}).get("meanNetShadowBps")),
        "| Tariff projection | %s (historicalTermsCertified=false) |" % terms_used.get("tariffProjection", "NONE"),
    ]) + "\n"
    return report, md


def canonical_check(args) -> dict:
    overrides = {}
    for k, v in CANONICAL.items():
        got = getattr(args, k)
        if k in ("initial_capital", "slippage_bps"):
            if Decimal(str(got)) != Decimal(v):
                overrides[k] = str(got)
        elif got != v:
            overrides[k] = got
    return {"canonical": not overrides, "overrides": overrides, "nonCanonicalFlag": bool(args.non_canonical)}


def determine_label(kind: str, plain: Path, work, inputs: dict, cli_label) -> str:
    if (plain / "FIXTURE.json").exists():
        label = "SYNTHETIC_FIXTURE_NOT_BROKER_DATA"
    else:
        label = "UNVERIFIED_INPUT_NOT_BROKER_EVIDENCE"
        prov_path = (work / "prepare-provenance.json") if work is not None else None
        if prov_path is not None and prov_path.exists():
            prov = json.loads(prov_path.read_text())
            files = prov.get("files") or {}
            if prov.get("verified") is True and inputs and all(files.get(k) == v for k, v in inputs.items()):
                label = ("REAL_CUSTODIED_BID_ASK_TICKS_VERIFIED" if kind == "ticks"
                         else "REAL_BROKER_D2_TICKS_COLLECTION_%s_VERIFIED" % prov.get("collectionRunId") if kind == "d2"
                         else "REAL_BROKER_D1_BARS_COLLECTION_%s_VERIFIED" % prov.get("collectionRunId"))
    if cli_label:
        if not (cli_label.startswith("SYNTHETIC_") or cli_label.startswith("UNVERIFIED_")):
            raise SystemExit("MXM_WAVE2_REAL_LABEL_CANNOT_BE_ASSERTED_FROM_CLI")
        label = cli_label
    return label




def evaluate(args) -> int:
    t0 = time.time()
    plan = load_plan()
    out = Path(args.out).resolve()
    out.mkdir(parents=True, exist_ok=True)
    for stale in ("cycles.csv", "equity_daily.csv", "terms.normalized.json") + EXP_Q1_PRIVATE_FILES + EXP_ED60_PRIVATE_FILES:
        if (out / stale).exists():
            (out / stale).unlink()
    engine_name = (plan or {}).get("engine") or "clean_slate_mhtsr"
    if engine_name == GATE1_PREFLOW_ENGINE:
        g_work = Path(args.work).resolve() if args.work else None
        g_plain = Path(args.plain_root).resolve() if args.plain_root else ((g_work / "plain") if g_work else None)
        if g_plain is None or not g_plain.exists():
            fail("PLAIN_ROOT_NOT_FOUND", out)
        return evaluate_gate1_preflow(plan, g_plain, out, find_repo(args.repo))
    if engine_name not in ("clean_slate_mhtsr", "legacy_paired_symmetric", "no_offer_census"):
        fail("ENGINE_UNKNOWN", out, {"engine": engine_name})
    canonical = canonical_check(args)
    if not canonical["canonical"] and not args.non_canonical:
        fail("NON_CANONICAL_PARAMETERS_REFUSED", out, {"overrides": canonical["overrides"]}, 4)
    work = Path(args.work).resolve() if args.work else None
    if args.plain_root:
        plain = Path(args.plain_root).resolve()
    elif work is not None and (work / "plain").exists():
        plain = work / "plain"
    else:
        fail("PLAIN_ROOT_NOT_FOUND", out)
    scratch = private_dir(Path(args.scratch).resolve() if args.scratch else ((work / "eval-scratch") if work else out.parent / (out.name + "-private-scratch")))
    priv = private_dir((work / "private-ledgers") if work else scratch / "private-ledgers")
    if work is not None:
        write_json(work / "eval-out.json", {"out": str(out)})
    repo = find_repo(args.repo)
    provenance = {"plainRoot": str(plain), "inputs": {}}
    if work is not None and (work / "prepare-provenance.json").exists():
        provenance["prepare"] = json.loads((work / "prepare-provenance.json").read_text())

    h1_csv, m5_csv, gaps_csv = scratch / "h1_bid_ask.csv", scratch / "m5_bid_ask.csv", scratch / "gap_events.csv"
    tick_files = [plain / n for n in ("annual-ticks.bin.gz", "ticks.bin.gz") if (plain / n).exists()]
    needs_bar_aggregation = (engine_name == "clean_slate_mhtsr")
    try:
        supp_manifest = None
        wp_ids = warmup_prefix_request(plan)
        if wp_ids is None and ((plain / WARMUP_PREFIX_MANIFEST).exists() or (plain / "warmup-prefix").exists()):
            raise SystemExit("MXM_WAVE2_WARMUP_PREFIX_STAGED_WITHOUT_OPT_IN")
        wp_manifest = None
        if tick_files:
            kind = "ticks"
            supp_manifest = _load_and_verify_supplemental_manifest(plain)
            roster = list(supp_manifest["assembledRoster"]) if supp_manifest is not None else ANNUAL_SYMBOLS
            inputs = {tick_files[0].name: sha256_file(tick_files[0])}
            if wp_ids is not None and (plain / WARMUP_PREFIX_MANIFEST).is_file():
                inputs[WARMUP_PREFIX_MANIFEST] = sha256_file(plain / WARMUP_PREFIX_MANIFEST)
            if supp_manifest is not None:
                inputs["supplemental-manifest.json"] = sha256_file(plain / "supplemental-manifest.json")
                for srun in supp_manifest["runs"]:
                    rdir = plain / safe_rel(srun["relDir"])
                    for sp in sorted(rdir.rglob("*")):
                        if sp.is_file() and (sp.parent.name == "bars" or sp.name == "contract_specs.json"):
                            inputs[sp.relative_to(plain).as_posix()] = sha256_file(sp)
            from_ms, end_ms = ANNUAL_FROM, ANNUAL_UNTIL
            if needs_bar_aggregation:
                bars_cache = scratch / "bars_agg_cache.json"
                reused = False
                if getattr(args, "reuse_bars", False) and h1_csv.is_file() and m5_csv.is_file() and bars_cache.is_file():
                    try:
                        cached = json.loads(bars_cache.read_text(encoding="utf-8"))
                        if (
                            cached.get("inputs") == inputs
                            and cached.get("max_records") == args.max_records
                            and cached.get("h1_sha256") == sha256_file(h1_csv)
                            and cached.get("m5_sha256") == sha256_file(m5_csv)
                            and isinstance(cached.get("agg"), dict)
                        ):
                            log("reusing verified cached H1/M5 bars from scratch ...")
                            agg = cached["agg"]
                            reused = True
                    except Exception:
                        reused = False
                if not reused:
                    log("aggregating " + tick_files[0].name + " ...")
                    if supp_manifest is None:
                        agg = aggregate_ticks(tick_files[:1], roster, h1_csv, m5_csv, args.max_records)
                        agg["source"] = "CUSTODY_TICKS_" + tick_files[0].name
                    else:
                        base_h1, base_m5 = scratch / "_base_h1_bid_ask.csv", scratch / "_base_m5_bid_ask.csv"
                        agg = aggregate_ticks(tick_files[:1], ANNUAL_SYMBOLS, base_h1, base_m5, args.max_records)
                        supp_h1_rows, supp_m5_rows = [], []
                        for srun in supp_manifest["runs"]:
                            rdir = plain / safe_rel(srun["relDir"])
                            rsyms = sorted(srun["symbols"])
                            h1_s, h1_r = load_d1_bars(rdir, "H1")
                            m5_s, m5_r = load_d1_bars(rdir, "M5")
                            if h1_s != rsyms or m5_s != rsyms:
                                raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_SYMBOL_MISMATCH")
                            supp_h1_rows.extend(h1_r)
                            supp_m5_rows.extend(m5_r)
                        total_h1 = _merge_base_and_supplemental_bars(base_h1, supp_h1_rows, HOUR, h1_csv)
                        total_m5 = _merge_base_and_supplemental_bars(base_m5, supp_m5_rows, M5, m5_csv)
                        base_h1.unlink(missing_ok=True)
                        base_m5.unlink(missing_ok=True)
                        agg["source"] = "CUSTODY_TICKS_PLUS_SUPPLEMENTAL_DEV_BARS"
                        agg["symbols"] = list(roster)
                        agg["supplementalSymbols"] = list(supp_manifest["supplementalSymbols"])
                        agg["h1BarsBothSides"] = total_h1
                        agg["m5BarsBothSides"] = total_m5
                    write_json(bars_cache, {
                        "inputs": inputs,
                        "max_records": args.max_records,
                        "h1_sha256": sha256_file(h1_csv),
                        "m5_sha256": sha256_file(m5_csv),
                        "agg": agg,
                    })
            else:
                agg = {"source": "CUSTODY_TICKS_DIRECT_" + tick_files[0].name}
            if wp_ids is not None:
                if not needs_bar_aggregation:
                    raise SystemExit("MXM_WAVE2_WARMUP_PREFIX_REQUIRES_BAR_AGGREGATION")
                wp_manifest = load_warmup_prefix_manifest(plain, list(roster))
                wp_h1, wp_m5 = [], []
                for wrun in wp_manifest["runs"]:
                    rdir = plain / safe_rel(wrun["relDir"])
                    rsyms = sorted(wrun["symbols"])
                    h1_s, h1_r = load_d1_bars(rdir, "H1")
                    m5_s, m5_r = load_d1_bars(rdir, "M5")
                    if h1_s != rsyms or m5_s != rsyms:
                        raise SystemExit("MXM_WAVE2_WARMUP_PREFIX_SYMBOL_MISMATCH")
                    wp_h1.extend(h1_r)
                    wp_m5.extend(m5_r)
                wp_stats = {"h1": prepend_warmup_prefix_bars(h1_csv, wp_h1, HOUR, h1_csv, list(roster)),
                            "m5": prepend_warmup_prefix_bars(m5_csv, wp_m5, M5, m5_csv, list(roster))}
                if isinstance(agg, dict):
                    agg = dict(agg)
                    agg["warmupPrefix"] = wp_stats
            gaps_arg = None
            terms_cands = [plain / "shared" / "terms.json", plain / "terms.json"]
        elif (plain / "bars").exists():
            if wp_ids is not None:
                raise SystemExit("MXM_WAVE2_WARMUP_PREFIX_REQUIRES_ANNUAL_CUSTODY")
            kind = "d1"
            roster, h1rows = load_d1_bars(plain, "H1")
            m5_syms, m5rows = load_d1_bars(plain, "M5")
            comp = d1_completeness(plain, roster)
            cov_syms = sorted(q.name[: -len("-coverage.json")] for q in (plain / "bars").glob("*-coverage.json"))
            oos_contract = check_oos_contract(plan, comp.get("plan") or {}, roster, m5_syms, cov_syms)  # N2
            roster = sorted(set((comp.get("plan") or {}).get("symbols") or []))
            inputs = {p.relative_to(plain).as_posix(): sha256_file(p) for p in sorted(plain.rglob("*"))
                      if p.is_file() and (p.parent.name in ("bars", "gaps") or p.name == "contract_specs.json")}
            if needs_bar_aggregation:
                for path, rows in ((h1_csv, h1rows), (m5_csv, m5rows)):
                    with open(path, "w", newline="") as f:
                        w = csv.writer(f)
                        w.writerow(["symbol", "open_ms", "bid_o", "bid_h", "bid_l", "bid_c", "ask_o", "ask_h", "ask_l", "ask_c"])
                        for r in sorted(rows, key=lambda r: (int(r[1]), r[0])):
                            w.writerow(r)
            pl = comp.get("plan") or {}
            from_ms = int(pl.get("startMs") or min(int(r[1]) for r in h1rows))
            end_ms = int(pl.get("endMs") or max(int(r[1]) for r in h1rows) + HOUR)
            agg = {"source": "WAVE2_D1_COLLECTION_BARS", "symbols": roster, "oosContract": oos_contract, "h1BarsBothSides": len(h1rows),
                   "m5BarsBothSides": len(m5rows), "completeness": comp,
                   "gapEventsFromD4": gap_events_from_d4(plain, gaps_csv) if needs_bar_aggregation else 0}
            gaps_arg = gaps_csv
            terms_cands = [plain / "contract_specs.json"]
        elif (plain / "ticks").exists():
            if wp_ids is not None:
                raise SystemExit("MXM_WAVE2_WARMUP_PREFIX_REQUIRES_ANNUAL_CUSTODY")
            kind = "d2"
            st_path = plain / "collection-status.json"
            if not st_path.is_file():
                fail("D2_STATUS_MISSING", out)
            comp = json.loads(st_path.read_text())
            pl = comp.get("plan") or {}
            if comp.get("complete") is not True or pl.get("mode") != "full_session_ticks":
                fail("D2_COLLECTION_INCOMPLETE", out)
            roster = sorted(set(pl.get("symbols") or []))
            tick_syms, cov_syms = _d2_symbols_present(plain, roster)
            oos_contract = check_oos_contract(plan, pl, tick_syms, tick_syms, cov_syms)
            inputs = {p.relative_to(plain).as_posix(): sha256_file(p) for p in sorted(plain.rglob("*"))
                      if p.is_file() and (p.parent.name == "ticks" or p.name in ("contract_specs.json", "collection-status.json"))}
            if needs_bar_aggregation:
                agg = aggregate_d2_ticks(plain / "ticks", roster, h1_csv, m5_csv)
            else:
                for _sym in roster:
                    _dig = hashlib.sha256(_sym.encode()).hexdigest()
                    for _sl in ("bid", "ask"):
                        _cp = plain / "ticks" / (_dig + "-" + _sl + "-full-session.coverage")
                        _lvs = json.loads(_cp.read_text())
                        if not isinstance(_lvs, list) or len(_lvs) == 0:
                            raise SystemExit("MXM_WAVE2_D2_EMPTY_COVERAGE_LEAVES:" + _sym)
                        if any((not isinstance(lv, list) or len(lv) < 3 or lv[2] not in ACCEPTED_D2_LEAVES) for lv in _lvs):
                            raise SystemExit("MXM_WAVE2_D2_INCOMPLETE_COVERAGE_LEAVES:" + _sym)
                agg = {"source": "WAVE2_D2_FULL_SESSION_TICKS_DIRECT", "symbols": roster}
            agg["oosContract"] = oos_contract
            agg["completeness"] = comp
            from_ms = int(pl.get("startMs"))
            end_ms = int(pl.get("endMs"))
            gaps_arg = None
            terms_cands = [plain / "contract_specs.json"]
        else:
            fail("NO_PLAIN_MARKET_DATA", out)
    except SystemExit as e:
        if isinstance(e.code, str):
            fail(e.code.replace("MXM_WAVE2_", ""), out)
        raise
    provenance["inputs"] = inputs
    if args.from_utc:
        from_ms = parse_utc(args.from_utc)
    if args.until_utc:
        end_ms = parse_utc(args.until_utc)
    data_label = determine_label(kind, plain, work, inputs, args.data_label)
    if args.max_records and data_label.startswith("REAL_"):
        data_label = "UNVERIFIED_TRUNCATED_" + data_label
    if engine_name in ("legacy_paired_symmetric", "no_offer_census"):
        provenance["sources"] = source_provenance(repo)
        provenance["plan"] = plan
        try:
            if engine_name == "legacy_paired_symmetric":
                return evaluate_legacy_paired_symmetric(args, plan, work, plain, out, priv, scratch,
                                                        data_label, provenance, canonical, roster, from_ms, end_ms, t0)
            return evaluate_no_offer_census(args, plan, work, plain, out, priv, scratch,
                                            data_label, provenance, canonical, roster, from_ms, end_ms, t0)
        except SystemExit as e:
            if isinstance(e.code, str):
                fail(e.code.replace("MXM_WAVE2_", ""), out)
            raise

    roster17_arm = bool(getattr(args, "exp_q1_roster_17", False))
    if roster17_arm:
        # EXP-Q1 next Dev arm "real 17-symbol roster" (opt-in): the native engine sees ONLY the 17 roster symbols,
        # i.e. the 8 supplemental NEW_8 symbols are absent from bars (not merely informational as in B').
        # Filtered COPIES are used so the shared --reuse-bars cache (25 symbols) is never modified.
        if engine_name != "clean_slate_mhtsr" or (plan or {}).get("window") not in (None, "annual_2024_2025"):
            fail("EXP_Q1_ROSTER17_DEV_ONLY", out)
        if not set(EXP_Q1_ROSTER_17) <= set(roster):
            fail("EXP_Q1_ROSTER17_SYMBOLS_MISSING", out, {"missing": sorted(set(EXP_Q1_ROSTER_17) - set(roster))})
        r17 = private_dir(scratch / "exp-q1-roster17")
        for src_csv, name in ((h1_csv, "h1_bid_ask.csv"), (m5_csv, "m5_bid_ask.csv")):
            with open(src_csv, newline="", encoding="utf-8") as fi, open(r17 / name, "w", newline="", encoding="utf-8") as fo:
                rd = csv.reader(fi)
                wr = csv.writer(fo)
                wr.writerow(next(rd))
                for row in rd:
                    if row and row[0] in EXP_Q1_ROSTER_17:
                        wr.writerow(row)
        h1_csv, m5_csv = r17 / "h1_bid_ask.csv", r17 / "m5_bid_ask.csv"
        if gaps_arg is not None and Path(gaps_arg).is_file():
            with open(gaps_arg, newline="", encoding="utf-8") as fi, open(r17 / "gap_events.csv", "w", newline="", encoding="utf-8") as fo:
                for line in fi:
                    sym = line.split(",", 1)[0]
                    if sym == "symbol" or sym in EXP_Q1_ROSTER_17 or not line.strip():
                        fo.write(line)
            gaps_arg = r17 / "gap_events.csv"
        roster = sorted(EXP_Q1_ROSTER_17)
        if isinstance(agg, dict):
            agg = dict(agg)
            agg["symbols"] = list(roster)
            agg["expQ1Roster17Arm"] = True
    elif bool(getattr(args, "exp_ux_restrict_roster_25", False)):
        # EXP-UX (opt-in, Dev only): the preregistered EXP-Q1 base arms (not roster17, not the extended-universe arm) keep
        # seeing ONLY the preregistered ROSTER_25 even when additional Dev supplements are staged. Filtered COPIES are used
        # so the shared --reuse-bars cache (assembled roster) is never modified. Never passed when the flag is OFF.
        roster25 = set(EXP_Q1_ROSTER_17) | {"AMZN.US", "GOOGL.US", "INTC.US", "JPM.US", "NVDA.US", "PLTR.US", "USDHKD", "XOM.US"}
        if engine_name != "clean_slate_mhtsr" or (plan or {}).get("window") not in (None, "annual_2024_2025"):
            fail("EXP_UX_ROSTER25_DEV_ONLY", out)
        if not roster25 <= set(roster):
            fail("EXP_UX_ROSTER25_SYMBOLS_MISSING", out, {"missing": sorted(roster25 - set(roster))})
        r25 = private_dir(scratch / "exp-ux-roster25")
        for src_csv, name in ((h1_csv, "h1_bid_ask.csv"), (m5_csv, "m5_bid_ask.csv")):
            with open(src_csv, newline="", encoding="utf-8") as fi, open(r25 / name, "w", newline="", encoding="utf-8") as fo:
                rd = csv.reader(fi)
                wr = csv.writer(fo)
                wr.writerow(next(rd))
                for row in rd:
                    if row and row[0] in roster25:
                        wr.writerow(row)
        h1_csv, m5_csv = r25 / "h1_bid_ask.csv", r25 / "m5_bid_ask.csv"
        if gaps_arg is not None and Path(gaps_arg).is_file():
            with open(gaps_arg, newline="", encoding="utf-8") as fi, open(r25 / "gap_events.csv", "w", newline="", encoding="utf-8") as fo:
                for line in fi:
                    sym = line.split(",", 1)[0]
                    if sym == "symbol" or sym in roster25 or not line.strip():
                        fo.write(line)
            gaps_arg = r25 / "gap_events.csv"
        roster = sorted(roster25)
        if isinstance(agg, dict):
            agg = dict(agg)
            agg["symbols"] = list(roster)
            agg["expUxRoster25Arm"] = True
    coverage = coverage_check(h1_csv, m5_csv, roster, from_ms, end_ms)
    if not coverage["complete"]:
        fail("INCOMPLETE_COVERAGE", out, {"problems": coverage["problems"]}, 5)

    terms_path = Path(args.terms) if args.terms else next((c for c in terms_cands if c.exists()), None)
    if terms_path is None:
        fail("TERMS_MISSING", out)
    try:
        if supp_manifest is None or args.terms:
            rows, tnote = normalize_terms(json.loads(terms_path.read_text()), roster)
        else:
            base_rows, base_note = normalize_terms(json.loads(terms_path.read_text()), ANNUAL_SYMBOLS)
            by_sym = {r["symbol"]: r for r in base_rows}
            for srun in supp_manifest["runs"]:
                rdir = plain / safe_rel(srun["relDir"])
                s_rows, _ = normalize_terms(json.loads((rdir / "contract_specs.json").read_text()), list(srun["symbols"]))
                for r in s_rows:
                    if r["symbol"] in by_sym:
                        raise SystemExit("MXM_WAVE2_SUPPLEMENTAL_DEV_SYMBOL_OVERLAP:" + r["symbol"])
                    by_sym[r["symbol"]] = r
            rows = [by_sym[s] for s in roster]
            tnote = {"schema": base_note["schema"] + "+COLLECTOR_CONTRACT_SPECS_V2", "symbols": len(rows)}
    except SystemExit as e:
        fail(str(e.code).replace("MXM_WAVE2_", ""), out)
    if args.terms_override:
        ov = json.loads(Path(args.terms_override).read_text())
        for r in rows:
            r.update(ov.get(r["symbol"], {}))
    norm_terms = priv / "terms.normalized.json"
    write_json(norm_terms, {"schema": "mxm.wave2.terms.normalized.v2", "symbols": rows})
    terms_used = {"origin": terms_path.name, "sha256": sha256_file(terms_path), "normalization": tnote,
                  "historicalTermsCertified": False,
                  "tariffProjection": "CURRENT_CAPTURE_PROJECTED_BACKWARD_CONDITIONAL_NOT_HISTORICAL",
                  "legacyMinCommissionIgnoredSymbols": sorted(r["symbol"] for r in rows if r.get("legacyMinCommissionIgnored")),
                  "minCommissionWarnings": sorted({r["minCommissionWarning"] for r in rows if r.get("minCommissionWarning")})}

    trade_from = from_ms + args.warmup_days * DAY
    if wp_ids is not None:
        # warm-up is fed strictly from authentic bars < 2024-10-01; active trading starts exactly at 2024-10-01.
        if (kind != "ticks" or from_ms != ANNUAL_FROM or end_ms != ANNUAL_UNTIL or args.warmup_days != CANONICAL["warmup_days"]
                or args.from_utc or args.until_utc or wp_manifest is None):
            fail("WARMUP_PREFIX_WINDOW_VIOLATION", out)
        trade_from = ANNUAL_FROM
        # ED60 forensic telemetry and the warm-up prefix are mutually exclusive (not composable), fail-closed.
        if getattr(args, "exp_ed60_forensic_telemetry", False):
            fail("WARMUP_PREFIX_EXCLUDES_EXP_ED60_FORENSIC", out)
    cfg = scratch / "config.json"
    cfg_payload = {"initialCapitalEur": float(Decimal(str(args.initial_capital))), "nonCanonical": bool(args.non_canonical),
                   "slippageBpsPerSide": float(Decimal(str(args.slippage_bps))), "requireMature": bool(args.require_mature),
                   "tradeFromMs": trade_from, "endMs": end_ms, "dataLabel": data_label,
                   # OOS_DATED_TERMS: captured terms post-date the window, so the native run is the labelled STRESS scenario
                   "projectCurrentTariffBackward": True, "termsScenario": "STRESS_CURRENT_TARIFF"}
    cfg_payload.update(captured_terms_policy(args, out))  # opt-in only; never a Dev result without a QUANT prereg
    signal_engine_mode = getattr(args, "signal_engine_mode", None)
    if signal_engine_mode is not None:
        if signal_engine_mode not in ALLOWED_SIGNAL_ENGINE_MODES:
            fail("INVALID_SIGNAL_ENGINE_MODE", out, {"signalEngineMode": signal_engine_mode})
        cfg_payload["signalEngineMode"] = signal_engine_mode
    expq1_info = sorted({x for x in (getattr(args, "exp_q1_informational_symbols", None) or []) if x})
    if expq1_info:
        unknown = sorted(set(expq1_info) - set(roster))
        if unknown:
            fail("EXP_Q1_INFORMATIONAL_SYMBOL_NOT_IN_ROSTER", out, {"symbols": unknown})
        cfg_payload["expQ1InformationalOnlySymbols"] = expq1_info  # EXP-Q1 arm C' (decision-changing, opt-in)
    if getattr(args, "exp_q1_residual_horizon_ablation", False):
        cfg_payload["expQ1ResidualHorizonAblation"] = True  # EXP-Q1 arm D / E180 ablation (decision-changing, opt-in)
    if getattr(args, "remediation_r1_cycle_feed", False):
        cfg_payload["remediationCompleteCycleCalibrationFeed"] = True  # R1 remediation (decision-changing, opt-in, Dev)
    if getattr(args, "remediation_d2_rejected_feed", False):
        cfg_payload["remediationRealizableRejectedCandidateFeed"] = True  # D2 remediation (decision-changing, opt-in, Dev)
    if getattr(args, "exp_s1_passive_attribution", False):
        cfg_payload["expS1PassiveRealizableAttribution"] = True  # EXP-S1 passive realizable attribution (decision-neutral, opt-in, Dev)
    if getattr(args, "exp_ab_passive_telemetry", False):
        cfg_payload["expAbPassiveTelemetry"] = True  # EXP-AB 2x2 passive telemetry (decision-neutral, opt-in, Dev)
    if getattr(args, "exp_ab_pista_a", False):
        cfg_payload["expAbPistaAAsymmetricExit"] = True  # EXP-AB Track A asymmetric exit (decision-changing, opt-in, Dev)
    if getattr(args, "exp_ab_pista_b", False):
        cfg_payload["expAbPistaBSignalEngine"] = True  # EXP-AB Track B B1+B2 entry engine (decision-changing, opt-in, Dev)
    if getattr(args, "exp_ab_c1_combined_passive_telemetry", False):
        cfg_payload["expAbC1CombinedPassiveTelemetry"] = True  # EXP-AB+C1 combined: passive symbol x exit-month x exit-reason aggregates (decision-neutral, opt-in, Dev)
    if getattr(args, "exp_ab_c1_v1v2_passive_telemetry", False):
        cfg_payload["expAbC1V1V2PassiveTelemetry"] = True  # EXP-AB+C1 V1/V2: passive family/horizon, rule-4 state and FloorGuard context (decision-neutral, opt-in, Dev)
    if getattr(args, "exp_ab_c1_v3_passive_telemetry", False):
        cfg_payload["expAbC1V3PassiveTelemetry"] = True  # EXP-AB+C1 V3: passive mid time-stop / session / D0 / B2 confirmation / class adapter telemetry (decision-neutral, opt-in, Dev)
    if getattr(args, "exp_ab_v3_class_family_horizon_pooling", False):
        cfg_payload["expAbV3ClassFamilyHorizonPooling"] = True  # EXP-AB+C1 V3 Factor A: XIX-A OR class x family x horizon pooling (decision-changing, strictly more restrictive, opt-in, Dev)
    if getattr(args, "exp_ab_c1_v4_passive_telemetry", False):
        cfg_payload["expAbC1V4PassiveTelemetry"] = True  # EXP-AB+C1 V4: passive per-symbol adapter state + stop-geometry rejected candidates and their shadow (decision-neutral, opt-in, Dev)
    if getattr(args, "exp_ab_v4_adapter_persist_post_cooldown", False):
        cfg_payload["expAbV4AdapterPersistPostCooldown"] = True  # EXP-AB+C1 V4 Factor P: persistent-evidence cooldown probe (decision-changing, strictly more restrictive, opt-in, Dev)
    if getattr(args, "exp_ab_v4_reject_vol_cap_clipped_entries", False):
        cfg_payload["expAbV4RejectVolCapClippedEntries"] = True  # EXP-AB+C1 V4 Factor G: reject Track B entries whose requested stop > 2.5% (decision-changing, opt-in, Dev)
    if getattr(args, "exp_ed60_forensic_telemetry", False):
        cfg_payload["expEd60ForensicTelemetry"] = True  # ED60 forensic causal telemetry + private per-ID ledgers (decision-neutral, opt-in, Dev)
    if getattr(args, "exp_ab_c1_v5_passive_telemetry", False):
        cfg_payload["expAbC1V5PassiveTelemetry"] = True  # EXP-AB+C1 V5: passive class-map audit + Factor R counterfactual counters (decision-neutral, opt-in, Dev)
    if getattr(args, "exp_ab_v5_class_map_completion", False):
        cfg_payload["expAbV5ClassMapCompletion"] = True  # EXP-AB+C1 V5 Factor U: ex-ante class / factor for unknown-class Dev supplement symbols (decision-changing, opt-in, Dev)
    if getattr(args, "exp_ab_v5_remainder_break_even", False):
        cfg_payload["expAbV5RemainderBreakEven"] = True  # EXP-AB+C1 V5 Factor R: break-even on the remainder after a non-Track-A partial (decision-changing, risk-reducing, opt-in, Dev)
    if getattr(args, "exp_ab_v3_b2_multi_horizon", False):
        cfg_payload["expAbV3B2MultiHorizon"] = True  # EXP-AB+C1 V3 Factor B: B2 emits at H {8, 12, 24} (decision-changing, opt-in, Dev)
    if getattr(args, "exp_ab_pista_a_time_stop_mode", "Standard") != "Standard":
        cfg_payload["expAbPistaATimeStopMode"] = args.exp_ab_pista_a_time_stop_mode  # EXP-AB+C1 V1/V2 rule-4 mode (decision-changing, opt-in, Dev)
    if getattr(args, "exp_c1_causal_constraint_cleanup", False):
        cfg_payload["expC1CausalConstraintCleanup"] = True  # EXP-C1 causal constraint cleanup (decision-changing, opt-in, Dev)
    write_json(cfg, cfg_payload)
    dotnet, dll, env = build_native(scratch / "native-build")
    if (scratch / "native-out").exists():
        shutil.rmtree(scratch / "native-out")  # N6: never read a stale native_summary.json
    native_out = private_dir(scratch / "native-out")
    cmd = [dotnet, str(dll), "--h1", str(h1_csv), "--m5", str(m5_csv), "--terms", str(norm_terms),
           "--config", str(cfg), "--out", str(native_out)]
    if gaps_arg is not None:
        cmd += ["--gaps", str(gaps_arg)]
    expq1_on = bool(getattr(args, "exp_q1_attribution", False))
    expq1_dir = scratch / "native-exp-q1"
    if expq1_dir.exists():
        shutil.rmtree(expq1_dir)  # never seal a stale registry
    if expq1_on:
        expq1_dir = private_dir(expq1_dir)
        cmd += ["--exp-q1-attribution", str(expq1_dir)]
    rc = subprocess.run(cmd, env=env).returncode
    if not (native_out / "native_summary.json").exists():
        code = "NATIVE_FAILED"
        if (native_out / "native_status.json").exists():
            code = json.loads((native_out / "native_status.json").read_text()).get("code", code)
        fail(code, out, {"nativeExit": rc}, rc if rc in (2, 4, 5) else 2)
    summ = json.loads((native_out / "native_summary.json").read_text(), parse_float=Decimal)
    expq1_public = {"enabled": expq1_on, "schema": EXP_Q1_SCHEMA if expq1_on else None,
                    "arms": {"informationalOnlySymbols": expq1_info or None,
                             "residualHorizonAblation": bool(getattr(args, "exp_q1_residual_horizon_ablation", False)),
                             "decisionChanging": bool(expq1_info) or bool(getattr(args, "exp_q1_residual_horizon_ablation", False))},
                    "economicVerdict": "UNDEMONSTRATED"}
    if expq1_on:
        from research import expq1_reconcile  # type: ignore
        missing = [n for n in EXP_Q1_PRIVATE_FILES if not (expq1_dir / n).is_file()]
        if missing:
            fail("EXP_Q1_REGISTRY_MISSING", out, {"missing": missing})
        q1_errs, q1_info = expq1_reconcile.reconcile(native_out, expq1_dir)
        if q1_errs:
            fail("EXP_Q1_RECONCILE_FAILED", out, {"errors": q1_errs[:5]})
        for n in EXP_Q1_PRIVATE_FILES:
            shutil.move(str(expq1_dir / n), str(priv / n))  # per-trade: private only, sealed by 'seal'
        expq1_public.update(reconciled=True, positions=q1_info["positions"], opportunities=q1_info["opportunities"],
                            privateFiles={n: sha256_file(priv / n) for n in EXP_Q1_PRIVATE_FILES})
    for n in ("cycles.csv", "equity_daily.csv"):
        shutil.move(str(native_out / n), str(priv / n))  # B5: private only, sealed by 'seal'
    ed60_on = bool(getattr(args, "exp_ed60_forensic_telemetry", False))
    if ed60_on:
        missing = [n for n in EXP_ED60_PRIVATE_FILES if not (native_out / n).is_file()]
        if missing:
            fail("EXP_ED60_PRIVATE_LEDGER_MISSING", out, {"missing": missing})
        for n in EXP_ED60_PRIVATE_FILES:
            shutil.move(str(native_out / n), str(priv / n))  # ED60 per-ID: private only, sealed by 'seal'
    elif any((native_out / n).exists() for n in EXP_ED60_PRIVATE_FILES):
        fail("EXP_ED60_PRIVATE_LEDGER_WHEN_OFF", out)
    with open(priv / "cycles.csv", newline="") as f:
        cycles = list(csv.DictReader(f))
    provenance["sources"] = source_provenance(repo)
    provenance["plan"] = plan
    active_days = set()
    with open(h1_csv, newline="") as f_h1:
        r_h1 = csv.DictReader(f_h1)
        for row_h1 in r_h1:
            active_days.add(datetime.fromtimestamp(int(row_h1["open_ms"]) / 1000, timezone.utc).strftime("%Y-%m-%d"))
    report, md = compute_report(summ, cycles, data_label, agg, terms_used, provenance, trade_from, end_ms, coverage, canonical, active_days=active_days)
    if wp_ids is not None:
        # opt-in only: absent when OFF so default public outputs stay byte-identical
        report["warmupPrefix"] = {
            "warmupPrefixEnabled": True,
            "warmupPrefixRunIds": list(wp_manifest["warmupPrefixRunIds"]),
            "prefixWindowUtc": wp_manifest["prefixWindowUtc"],
            "tradeFromUtc": iso(trade_from),
            "endUtc": iso(end_ms),
            "activeTradingDays": (end_ms - trade_from) // DAY,
            "activeCalendarMonths": 12,
            "warmupSource": "AUTHENTIC_PREFIX_BARS_STRICTLY_BEFORE_2024_10_01",
            "scope": "DEV_WAVE2EVAL_ONLY",
            "replayCloudParityClaimed": False,
            "oosRowsSeen": 0,
            "economicVerdict": "UNDEMONSTRATED",
        }
    report["elapsedSeconds"] = round(time.time() - t0, 1)
    report["privateLedgers"] = {n: sha256_file(priv / n) for n in ("cycles.csv", "equity_daily.csv", "terms.normalized.json")}
    if expq1_on:
        report["privateLedgers"].update({n: sha256_file(priv / n) for n in EXP_Q1_PRIVATE_FILES})
    if ed60_on:
        report["privateLedgers"].update({n: sha256_file(priv / n) for n in EXP_ED60_PRIVATE_FILES})
    report["expQ1"] = expq1_public
    report["termsDating"] = terms_dating_public(summ.get("termsDating"), trade_from, end_ms)  # OOS_DATED_TERMS, never silent
    if getattr(args, "remediation_r1_cycle_feed", False) or getattr(args, "remediation_d2_rejected_feed", False):
        # opt-in only: the key is absent on default runs so default public outputs stay byte-identical
        report["remediation"] = {"r1CompleteCycleCalibrationFeed": bool(getattr(args, "remediation_r1_cycle_feed", False)),
                                 "d2RealizableRejectedCandidateFeed": bool(getattr(args, "remediation_d2_rejected_feed", False)),
                                 "r1Telemetry": summ.get("remediationR1"), "d2Telemetry": summ.get("remediationD2"),
                                 "decisionChanging": True, "economicVerdict": "UNDEMONSTRATED"}
    write_json(out / "wave2_custody_evaluation.json", report)
    (out / "wave2_custody_evaluation.md").write_text(md)
    shutil.copyfile(native_out / "native_summary.json", out / "native_summary.json")
    write_json(out / "status.json", {"status": summ["status"], "economicStatus": report["economicStatus"],
                                     "dataLabel": data_label, "nativeExit": rc})
    leaked = sorted(p.relative_to(out).as_posix() for p in out.rglob("*") if p.is_file() and p.name in EXP_Q1_PRIVATE_FILES + EXP_ED60_PRIVATE_FILES)
    if leaked:
        fail("EXP_Q1_PLAINTEXT_IN_PUBLIC_ARTIFACT", out, {"files": leaked})
    with open(out / "SHA256SUMS", "w") as f:
        for p in sorted(out.iterdir()):
            if p.is_file() and p.name != "SHA256SUMS":
                f.write("%s  ./%s\n" % (sha256_file(p), p.name))
    print(json.dumps({"status": summ["status"], "out": str(out), "closedCycles": report["cycles"]["closed"],
                      "netEur": report["pnl"]["netEur"], "dataLabel": data_label}, indent=1))
    if summ["status"] != "EVALUATED" or rc != 0:
        return 3  # B3: zero admission / dominant fail-closed rejections are invalid evaluations
    return 0


def seal(args) -> int:
    work = Path(args.work)
    led = work / "private-ledgers"
    status = {"schema": "mxm.wave2.seal-status.v2"}
    if not led.exists() or not any(p.is_file() for p in led.iterdir()):
        status["status"] = "NOTHING_TO_SEAL"
        write_json(work / "seal-status.json", status) if work.exists() else None
        print(json.dumps(status))
        return 0
    key = os.environ.get("R3_CUSTODY_PRIVATE_KEY_PEM", "").encode()
    run = os.environ.get("GITHUB_RUN_ID", "")
    if not key.strip() or not run.isdigit():
        status["status"] = "SEAL_FAILED_CLOSED_NO_CUSTODY_KEY_OR_RUN_ID"
        write_json(work / "seal-status.json", status)
        print(json.dumps(status))
        return 1  # m6: never exit 0 while plaintext ledgers remain unsealed
    from research.custody import seal_new  # type: ignore
    from research.custody_new import derive_recipient  # type: ignore
    public, fingerprint = derive_recipient(key)
    out_rec = work / "eval-out.json"
    out = Path(json.loads(out_rec.read_text())["out"]) if out_rec.exists() else work / "sealed-ledgers-orphan"
    sealed = out / "sealed"
    sealed.mkdir(parents=True, exist_ok=True)
    files = {}
    for p in sorted(led.iterdir()):
        if p.is_file():
            blob = seal_new(p.read_bytes(), public, run)
            (sealed / (p.name + ".sealed")).write_bytes(blob)
            files[p.name] = {"plainSha256": sha256_file(p), "sealed": "sealed/" + p.name + ".sealed",
                             "sealedSha256": hashlib.sha256(blob).hexdigest()}
    manifest = {"schema": "mxm.wave2.sealed-ledgers.v1", "runId": run, "recipientSpkiSha256": fingerprint, "files": files}
    write_json(sealed / "SEALED_MANIFEST.json", manifest)
    shutil.rmtree(led)
    if out.is_dir():  # N8: SHA256SUMS written by the workflow predates seal; include sealed/ now
        with open(out / "SHA256SUMS", "w") as f:
            for q in sorted(x for x in out.rglob("*") if x.is_file() and x.name != "SHA256SUMS"):
                f.write("%s  ./%s\n" % (sha256_file(q), q.relative_to(out).as_posix()))
    status.update(status="SEALED", files=files, out=str(sealed))
    write_json(work / "seal-status.json", status)
    print(json.dumps(status))
    return 0


def inspect(args) -> int:
    repo = find_repo(args.repo)
    if repo is None:
        raise SystemExit("MXM_WAVE2_REPO_NOT_FOUND")
    info = {"branches": {}}
    for b in [CACHE_BRANCH, CACHE_BRANCH + "-shared", PREFIX_BRANCH] + [CACHE_BRANCH + "-" + m for m in CACHE_MONTHS]:
        try:
            info["branches"][b] = {"commit": resolve_ref(repo, b, fetch=False)}
        except SystemExit as e:
            info["branches"][b] = {"error": str(e)}
    print(json.dumps(info, indent=1))
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="stage", required=True)
    p = sub.add_parser("prepare")
    p.add_argument("--work", required=True)
    p.add_argument("--repo")
    p.add_argument("--supplemental-collection-dirs", nargs="*", default=None,
                   help="Optional local supplemental Dev collection artifact directories (Dev-only, fail-closed)")
    p.add_argument("--warmup-prefix-collection-dirs", nargs="*", default=None,
                   help="Optional local pre-2024-10-01 warm-up prefix collection artifact directories (opt-in, Dev-only, fail-closed)")
    e = sub.add_parser("evaluate")
    e.add_argument("--work")
    e.add_argument("--out", required=True)
    e.add_argument("--plain-root")
    e.add_argument("--repo")
    e.add_argument("--scratch")
    e.add_argument("--terms")
    e.add_argument("--terms-override")
    e.add_argument("--data-label", help="only SYNTHETIC_* or UNVERIFIED_* (downgrade); REAL_* is refused")
    e.add_argument("--initial-capital", default=CANONICAL["initial_capital"])
    e.add_argument("--slippage-bps", default=CANONICAL["slippage_bps"])
    e.add_argument("--warmup-days", type=int, default=CANONICAL["warmup_days"])
    e.add_argument("--require-mature", action=argparse.BooleanOptionalAction, default=CANONICAL["require_mature"])
    e.add_argument("--max-records", type=int)
    e.add_argument("--from-utc")
    e.add_argument("--until-utc")
    e.add_argument("--non-canonical", action="store_true",
                   help="explicitly accept non-canonical overrides (reported as NON-CANONICAL)")
    e.add_argument("--signal-engine-mode", default=None, choices=ALLOWED_SIGNAL_ENGINE_MODES,
                   help="optional native Wave2Eval signalEngineMode (default: omit -> CompactAlpha)")
    e.add_argument("--reuse-bars", action="store_true", default=False,
                   help="reuse verified scratch H1/M5 bars when tick inputs SHA-256 match")
    e.add_argument("--exp-q1-attribution", action="store_true", default=False,
                   help="EXP-Q1: emit the passive per-ID registry; sealed with the private ledgers, never public")
    e.add_argument("--exp-q1-informational-symbols", nargs="*", default=None,
                   help="EXP-Q1 arm C': symbols kept informational only (no monetary admission); decision-changing")
    e.add_argument("--exp-ux-restrict-roster-25", action="store_true", default=False,
                   help="EXP-UX opt-in (Dev only): restrict this preregistered EXP-Q1 base arm to the preregistered ROSTER_25 when additional Dev supplements are staged")
    e.add_argument("--exp-q1-roster-17", action="store_true", default=False,
                   help="EXP-Q1 next Dev arm: restrict the native evaluation to the real 17-symbol roster (opt-in, Dev-only)")
    e.add_argument("--exp-q1-residual-horizon-ablation", action="store_true", default=False,
                   help="EXP-Q1 arm D: E180 residual edge * min(1, barsRemaining/H_signal); decision-changing")
    e.add_argument("--allow-captured-terms-for-sensitivity", action="store_true", default=False,
                   help="OOS_DATED_TERMS opt-in (default OFF = fail closed): captured broker terms post-date the Dev window; allowed only for SENSITIVITY/REPORTING, labelled PROXY + OOS_DATED_TERMS, never a Dev result")
    e.add_argument("--terms-purpose", default=None, choices=("SENSITIVITY", "REPORTING", "DEV_DECISION", "QUALIFICATION"),
                   help="purpose of the captured-terms run (default SENSITIVITY; DEV_DECISION/QUALIFICATION require --quant-prereg-id)")
    e.add_argument("--quant-prereg-id", default=None,
                   help="QUANT preregistration id: the only way captured terms (as the stress block) may feed a Dev result")
    e.add_argument("--remediation-r1-cycle-feed", action="store_true", default=False,
                   help="R1 remediation (opt-in, Dev): complete-cycle calibration feed incl. partial legs; decision-changing")
    e.add_argument("--remediation-d2-rejected-feed", action="store_true", default=False,
                   help="D2 remediation (opt-in, Dev): realizable REJECT_NO_NET_EDGE candidate calibration feed; decision-changing")
    e.add_argument("--exp-s1-passive-attribution", action="store_true", default=False,
                   help="EXP-S1 (opt-in, Dev): passive realizable attribution + MFE/MAE on all candidates; decision-neutral")
    e.add_argument("--exp-ab-passive-telemetry", action="store_true", default=False,
                   help="EXP-AB 2x2 (opt-in, Dev): passive dynamic monetary role + executed MFE/giveback telemetry; decision-neutral")
    e.add_argument("--exp-ab-pista-a", action="store_true", default=False,
                   help="EXP-AB 2x2 Track A (opt-in, Dev): causal asymmetric exit (Mxm.Core CausalAsymmetricExitPolicy); decision-changing")
    e.add_argument("--exp-ab-pista-b", action="store_true", default=False,
                   help="EXP-AB 2x2 Track B (opt-in, Dev): B1 lead-lag + B2 vol-regime entry engine, dynamic monetary roles; decision-changing")
    e.add_argument("--exp-ab-c1-combined-passive-telemetry", action="store_true", default=False,
                   help="EXP-AB+C1 combined (opt-in, Dev): passive symbol x exit-month x exit-reason aggregates; decision-neutral")
    e.add_argument("--exp-ab-c1-v1v2-passive-telemetry", action="store_true", default=False,
                   help="EXP-AB+C1 V1/V2 (opt-in, Dev): passive family/horizon, rule-4 state and FloorGuard context telemetry; decision-neutral")
    e.add_argument("--exp-ab-pista-a-time-stop-mode", choices=("Standard", "Disabled", "AdverseOnly"), default="Standard",
                   help="EXP-AB+C1 V1/V2 (opt-in, Dev, requires --exp-ab-pista-a): rule-4 time-stop mode; Standard = frozen behaviour")
    e.add_argument("--exp-ab-c1-v3-passive-telemetry", action="store_true", default=False,
                   help="EXP-AB+C1 V3 (opt-in, Dev): passive mid time-stop / entry session / D0 / B2 confirmation / class adapter telemetry; decision-neutral")
    e.add_argument("--exp-ab-v3-class-family-horizon-pooling", action="store_true", default=False,
                   help="EXP-AB+C1 V3 Factor A (opt-in, Dev, requires --exp-ab-pista-b): XIX-A OR rule with class x family x horizon pooling; strictly more restrictive")
    e.add_argument("--exp-ab-v3-b2-multi-horizon", action="store_true", default=False,
                   help="EXP-AB+C1 V3 Factor B (opt-in, Dev, requires --exp-ab-pista-b): B2 emits at horizons {8, 12, 24} instead of {24}")
    e.add_argument("--exp-ab-c1-v4-passive-telemetry", action="store_true", default=False,
                   help="EXP-AB+C1 V4 (opt-in, Dev): passive per-symbol adapter state and stop-geometry rejected candidates with their shadow; decision-neutral")
    e.add_argument("--exp-ab-v4-adapter-persist-post-cooldown", action="store_true", default=False,
                   help="EXP-AB+C1 V4 Factor P (opt-in, Dev, requires --exp-ab-pista-b and --exp-ab-v3-class-family-horizon-pooling): persistent-evidence cooldown probe")
    e.add_argument("--exp-ab-v4-reject-vol-cap-clipped-entries", action="store_true", default=False,
                   help="EXP-AB+C1 V4 Factor G (opt-in, Dev, requires --exp-ab-pista-b): reject Track B entries whose requested stop exceeds the 2.5% cap")
    e.add_argument("--exp-ed60-forensic-telemetry", action="store_true", default=False,
                   help="ED60 forensic causal telemetry (opt-in, Dev): ID-correlated passive telemetry + private per-ID ledgers; decision-neutral")
    e.add_argument("--exp-ab-c1-v5-passive-telemetry", action="store_true", default=False,
                   help="EXP-AB+C1 V5 (opt-in, Dev): passive class-map audit and Factor R counterfactual counters; decision-neutral")
    e.add_argument("--exp-ab-v5-class-map-completion", action="store_true", default=False,
                   help="EXP-AB+C1 V5 Factor U (opt-in, Dev, requires --exp-ab-pista-b): ex-ante asset class / factor for the unknown-class Dev supplement symbols")
    e.add_argument("--exp-ab-v5-remainder-break-even", action="store_true", default=False,
                   help="EXP-AB+C1 V5 Factor R (opt-in, Dev, requires --exp-ab-pista-a): break-even (Track A rule-1 cost cover) on the remainder after a non-Track-A partial; stop only tightened")
    e.add_argument("--exp-c1-causal-constraint-cleanup", action="store_true", default=False,
                   help="EXP-C1 (opt-in, Dev): causal constraint cleanup (expC1CausalConstraintCleanup); decision-changing")
    s = sub.add_parser("seal")
    s.add_argument("--work", required=True)
    i = sub.add_parser("inspect")
    i.add_argument("--repo")
    a = sub.add_parser("aggregate")
    a.add_argument("--ticks", required=True, nargs="+")
    a.add_argument("--out", required=True)
    a.add_argument("--max-records", type=int)
    args = ap.parse_args(argv)
    if args.stage == "prepare":
        return prepare(args)
    if args.stage == "evaluate":
        return evaluate(args)
    if args.stage == "seal":
        return seal(args)
    if args.stage == "inspect":
        return inspect(args)
    if args.stage == "aggregate":
        out = private_dir(Path(args.out))
        res = aggregate_ticks([Path(x) for x in args.ticks], ANNUAL_SYMBOLS, out / "h1_bid_ask.csv",
                              out / "m5_bid_ask.csv", args.max_records)
        write_json(out / "aggregation.json", res)
        print(json.dumps(res, indent=1))
        return 0
    return 1


if __name__ == "__main__":
    sys.exit(main())
