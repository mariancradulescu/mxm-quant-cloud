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
  * OOS evaluation supports D1 bars only (D2 tick mode is not evaluated in OOS);
  * BTCUSD/ETHUSD 4-hour swap schedule -> declared exclusion, always in excludedSymbols;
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
import csv
import gzip
import hashlib
import io
import json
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
M5 = 300_000
DAY = 86_400_000
PRICE_SCALE = Decimal(100_000)
TICK = struct.Struct("<qiBq")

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

CANONICAL = {"initial_capital": "300", "slippage_bps": "0.5", "warmup_days": 30, "require_mature": True,
             "terms": None, "terms_override": None, "from_utc": None, "until_utc": None, "max_records": None}
# Coverage (engineering thresholds): every roster symbol must start/end within 5 days of the
# window edges and never be silent for more than 5 days (weekend + exchange holiday).
COVERAGE_EDGE_MS = 5 * DAY
COVERAGE_MAX_SILENCE_MS = 5 * DAY

ASSET_CLASS = {
    "AAPL.US": "equity", "BTCUSD": "crypto", "ETHUSD": "crypto", "EURJPY": "fx", "EURUSD": "fx",
    "GBPUSD": "fx", "USDJPY": "fx", "GER40-F": "index_eu_us", "US500": "index_eu_us",
    "HK50": "index_asia", "JPN225-F": "index_asia", "SpotBrent": "energy", "SpotCrude": "energy",
    "XAGUSD": "metal", "XAUUSD": "metal",
}
FACTOR = {
    "AAPL.US": "EQUITY", "BTCUSD": "CRYPTO", "ETHUSD": "CRYPTO", "EURJPY": "JPY", "EURUSD": "USD",
    "GBPUSD": "USD", "USDJPY": "JPY", "GER40-F": "INDEX_EU_US", "US500": "INDEX_EU_US",
    "HK50": "INDEX_ASIA", "JPN225-F": "INDEX_ASIA", "SpotBrent": "ENERGY", "SpotCrude": "ENERGY",
    "XAGUSD": "METAL", "XAUUSD": "METAL",
}
# Cross-check only (the quote asset itself always comes from the broker terms).
QUOTE_ASSET = {
    "AAPL.US": "USD", "BTCUSD": "USD", "ETHUSD": "USD", "EURJPY": "JPY", "EURUSD": "USD",
    "GBPUSD": "USD", "USDJPY": "JPY", "GER40-F": "EUR", "US500": "USD", "HK50": "HKD",
    "JPN225-F": "JPY", "SpotBrent": "USD", "SpotCrude": "USD", "XAGUSD": "USD", "XAUUSD": "USD",
}
CONTRACT_REQUIRED = ("Symbol", "QuoteAsset", "ObservedAtUtcMs", "MinimumUnits", "VolumeStepUnits", "MaximumUnits",
                     "LotUnits", "CommissionType", "PreciseRateWire", "MinimumCommissionType",
                     "PreciseMinimumWire", "PnlConversionFeeBps")
CONTRACT_FIELDS = CONTRACT_REQUIRED + ("MinimumCommissionAsset", "SwapCalculationType", "LongSwap", "ShortSwap",
                                       "PipPosition", "SwapPeriodHours", "SwapTimeUtcMinute", "TripleSwapWeekday",
                                       "ChargeSwapAtWeekends", "SkipSwapPeriods", "OriginalBrokerAuthenticated")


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


def load_plan() -> dict:
    raw = os.environ.get("MXM_WAVE2_PLAN", "").strip()
    if not raw:
        return {"engine": "clean_slate_mhtsr", "window": "annual_2024_2025", "source": {"kind": "EXPLICIT_PLAIN_ROOT"}}
    try:
        plan = json.loads(raw)
    except ValueError:
        raise SystemExit("MXM_WAVE2_PLAN_INVALID_JSON")
    if plan.get("engine") not in ("legacy_paired_symmetric", "no_offer_census", "clean_slate_mhtsr"):
        raise SystemExit("MXM_WAVE2_PLAN_ENGINE_INVALID")
    if plan.get("window") not in ("annual_2024_2025", "oos_2025_2026_present"):
        raise SystemExit("MXM_WAVE2_PLAN_WINDOW_INVALID")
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
    for n in ("h1/source.json", "m15.json", "terms.json", "currency-graph.json"):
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
    if (prefix_out / "terms.json").exists():
        shutil.copyfile(prefix_out / "terms.json", plain / "terms.json")
        prov["files"]["terms.json"] = sha256_file(plain / "terms.json")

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


def prepare_oos(work: Path, plan: dict) -> dict:
    from research.custody import unseal_new  # type: ignore
    key = custody_key()
    token = os.environ.get("GH_TOKEN", "")
    if not token:
        raise SystemExit("MXM_WAVE2_GH_TOKEN_MISSING")
    repo_name = os.environ.get("GITHUB_REPOSITORY", "")
    if not re.fullmatch(r"[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+", repo_name):
        raise SystemExit("MXM_WAVE2_GITHUB_REPOSITORY_INVALID")
    rid = str(plan.get("source", {}).get("collectionRunId", ""))
    if not re.fullmatch(r"[0-9]{6,20}", rid):
        raise SystemExit("MXM_WAVE2_COLLECTION_RUN_ID_INVALID")
    _, _, body = gh_api("/repos/%s/actions/runs/%s" % (repo_name, rid), token)
    run = json.loads(body)
    if run.get("path") != COLLECTION_WORKFLOW or run.get("status") != "completed" \
            or run.get("conclusion") != "success" or (run.get("repository") or {}).get("full_name") != repo_name:
        raise SystemExit("MXM_WAVE2_COLLECTION_RUN_NOT_ACCEPTABLE")
    _, _, body = gh_api("/repos/%s/actions/runs/%s/artifacts?per_page=100" % (repo_name, rid), token)
    arts = [a for a in json.loads(body).get("artifacts", []) if a.get("name") == COLLECTION_ARTIFACT and not a.get("expired")]
    if len(arts) != 1:
        raise SystemExit("MXM_WAVE2_COLLECTION_ARTIFACT_MISSING_OR_AMBIGUOUS")
    dl = urllib.parse.urlsplit(arts[0]["archive_download_url"])
    code, headers, body = gh_api(dl.path + (("?" + dl.query) if dl.query else ""), token)
    oos = private_dir(work / "oos")
    zpath = oos / "artifact.zip"
    if code in (301, 302, 303, 307, 308):
        download_unauthenticated(headers.get("Location") or headers.get("location") or "", zpath)
    else:
        zpath.write_bytes(body)
    art = private_dir(oos / "artifact")
    with zipfile.ZipFile(zpath) as z:
        for info in z.infolist():
            rel = safe_rel(info.filename.rstrip("/") or "x")
            if info.is_dir():
                continue
            dst = art / rel
            dst.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
            with z.open(info) as src, open(dst, "wb") as f:
                shutil.copyfileobj(src, f)
    return stage_collection(art, work, rid, unseal_new, key, run.get("head_sha"), plan)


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


def stage_collection(art: Path, work: Path, rid: str, unseal_new, key: bytes, head_sha=None, plan: dict | None = None) -> dict:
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
        raise SystemExit("MXM_WAVE2_COLLECTION_MANIFEST_NOT_SEALED_FOR_RUN")
    st = manifest.get("status") or {}
    if st.get("complete") is not True or (st.get("plan") or {}).get("mode") != "h1_m5_bid_ask":
        raise SystemExit("MXM_WAVE2_COLLECTION_NOT_COMPLETE_D1")
    if plan is not None:
        check_oos_contract(plan, st.get("plan") or {})  # N2: window bound before unsealing
    plain = work / "plain"
    if plain.exists():
        shutil.rmtree(plain)
    private_dir(plain)
    files = {}
    for rel, meta in sorted(manifest["files"].items()):
        rel = safe_rel(rel)
        sealed = art / safe_rel(meta["sealed"])
        if sums.get(safe_rel(meta["sealed"])) != meta["sealedSha256"] or sha256_file(sealed) != meta["sealedSha256"]:
            raise SystemExit("MXM_WAVE2_COLLECTION_SEALED_HASH")
        data = unseal_new(sealed.read_bytes(), key, rid)
        if hashlib.sha256(data).hexdigest() != meta["plainSha256"]:
            raise SystemExit("MXM_WAVE2_COLLECTION_PLAIN_HASH")
        dst = plain / rel
        dst.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
        dst.write_bytes(data)
        files[rel] = meta["plainSha256"]
    if plan is not None:
        h1s = {q.name[: -len("-H1.csv")] for q in (plain / "bars").glob("*-H1.csv")}
        m5s = {q.name[: -len("-M5.csv")] for q in (plain / "bars").glob("*-M5.csv")}
        covs = {q.name[: -len("-coverage.json")] for q in (plain / "bars").glob("*-coverage.json")}
        check_oos_contract(plan, st.get("plan") or {}, h1s, m5s, covs)
    prov = {"kind": "OOS_COLLECTION", "collectionRunId": rid, "headSha": head_sha, "files": files,
            "symbols": (st.get("plan") or {}).get("symbols"), "window": st.get("windowUtc"),
            "verified": True}
    write_json(work / "prepare-provenance.json", prov)
    return prov


def prepare(args) -> int:
    plan = load_plan()
    work = private_dir(Path(args.work))
    write_json(work / "plan.json", plan)
    if plan.get("engine") != "clean_slate_mhtsr":
        write_json(work / "prepare-status.json", {"status": "ENGINE_NOT_IMPLEMENTED_IN_THIS_HOOK"})
        raise SystemExit("MXM_WAVE2_ENGINE_NOT_IMPLEMENTED_IN_THIS_HOOK")
    if plan.get("source", {}).get("kind") == "NEW_D1_D4_COLLECTION":
        prov = prepare_oos(work, plan)
        write_json(work / "prepare-status.json", {"status": "OOS_COLLECTION_VERIFIED_AND_UNSEALED",
                                                  "collectionRunId": prov["collectionRunId"]})
        return 0
    repo = find_repo(args.repo)
    if repo is None:
        raise SystemExit("MXM_WAVE2_REPO_NOT_FOUND")
    prov = prepare_annual(work, repo)
    write_json(work / "prepare-status.json", {"status": "ANNUAL_CUSTODY_DECRYPTED", "branches": prov["branches"]})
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
        silence = max([b - a for a, b in zip(o, o[1:])] + [0])
        report[s] = {"h1": len(o), "m5": m5n.get(s, 0), "firstUtc": iso(o[0]), "lastUtc": iso(o[-1] + HOUR),
                     "maxSilenceHours": silence / HOUR}
        if o[0] - from_ms > COVERAGE_EDGE_MS:
            problems.append(s + ":LATE_START")
        if end_ms - (o[-1] + HOUR) > COVERAGE_EDGE_MS:
            problems.append(s + ":EARLY_END")
        if silence > COVERAGE_MAX_SILENCE_MS:
            problems.append(s + ":SILENCE_GT_5D")
        if m5n.get(s, 0) < len(o):
            problems.append(s + ":M5_SPARSER_THAN_H1")
    extra = sorted(set(opens) - set(roster))
    if extra:
        problems.append("UNEXPECTED_SYMBOLS:" + ",".join(extra))
    return {"complete": not problems, "problems": problems, "perSymbol": report}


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
        n = sum(1 for side in leaves.values() for l in side if l[2] not in ("VERIFIED_COMPLETE_PAGE", "PROVIDER_NO_QUOTES"))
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
        rows.append(dict(r, symbol=s, assetClass=ASSET_CLASS.get(s, "unknown"), factor=FACTOR.get(s, "UNKNOWN_" + s)))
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


def compute_report(summ: dict, cycles: list, data_label: str, agg: dict, terms_used: dict, provenance: dict,
                   trade_from: int, end: int, coverage: dict, canonical: dict):
    weeks = defaultdict(int)
    week_net = defaultdict(Decimal)
    months = defaultdict(lambda: {"cycles": 0, "gross": Decimal(0), "costs": Decimal(0), "net": Decimal(0)})
    per_symbol = defaultdict(lambda: {"cycles": 0, "gross": Decimal(0), "spread": Decimal(0), "commission": Decimal(0),
                                      "swap": Decimal(0), "slippage": Decimal(0), "net": Decimal(0), "nets": [], "wins": 0})
    per_h = defaultdict(lambda: {"cycles": 0, "net": Decimal(0)})
    reasons = defaultdict(int)
    for c in cycles:
        net = Decimal(c["net_eur"])
        gross = Decimal(c["gross_mid_eur"])
        costs = Decimal(c["spread_cost_eur"]) + Decimal(c["commission_eur"]) - Decimal(c["swap_eur"]) + Decimal(c["slippage_eur"])
        exit_ms = int(c["exit_ms"])
        weeks[iso_week(exit_ms)] += 1
        week_net[iso_week(exit_ms)] += net
        m = c["exit_utc"][:7]
        months[m]["cycles"] += 1
        months[m]["gross"] += gross
        months[m]["costs"] += costs
        months[m]["net"] += net
        s = per_symbol[c["symbol"]]
        s["cycles"] += 1
        s["gross"] += gross
        for k, col in (("spread", "spread_cost_eur"), ("commission", "commission_eur"), ("swap", "swap_eur"), ("slippage", "slippage_eur")):
            s[k] += Decimal(c[col])
        s["net"] += net
        s["nets"].append(float(net))
        s["wins"] += 1 if net > 0 else 0
        per_h[c["horizon"]]["cycles"] += 1
        per_h[c["horizon"]]["net"] += net
        reasons[c["exit_reason"]] += 1

    first_data = min(parse_utc(v["firstUtc"]) for v in coverage["perSymbol"].values() if v.get("firstUtc")) if coverage["perSymbol"] else trade_from
    last_data = max(parse_utc(v["lastUtc"]) for v in coverage["perSymbol"].values() if v.get("lastUtc")) if coverage["perSymbol"] else end
    w_start, w_end = max(trade_from, first_data), min(end, last_data)
    eligible = eligible_weeks(w_start, w_end)
    counts = [weeks.get(w, 0) for w in eligible]
    hard_ok = [w for w in eligible if weeks.get(w, 0) >= 21]

    sym_report = {}
    for sym, s in sorted(per_symbol.items()):
        nets = s["nets"]
        n = len(nets)
        mean = sum(nets) / n if n else 0.0
        sd = (sum((x - mean) ** 2 for x in nets) / (n - 1)) ** 0.5 if n > 1 else 0.0
        sym_report[sym] = {"cycles": n, "grossMidEur": str(s["gross"]), "spreadCostEur": str(s["spread"]),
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
    streak = worst = 0
    for _, v in month_list:
        streak = streak + 1 if v["net"] < 0 else 0
        worst = max(worst, streak)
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
    report = {
        "schema": "mxm.wave2.custody-evaluation.v2",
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
        "window": {"tradeFromUtc": iso(trade_from), "endUtc": iso(end), "dataFirstUtc": iso(first_data), "dataLastUtc": iso(last_data)},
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
                     "breachEventsAtOrAbove30Pct": summ["drawdownBreachEventsAtOrAbove30Pct"],
                     "basis": "M5 adverse BID/ASK envelope, liquidation marks incl. exit costs", "ownerLimit": "< 0.30"},
        "hard21": {"eligibleWeeks": len(eligible), "weeksWithAtLeast21ClosedCycles": len(hard_ok),
                   "all_eligible_weeks_ge_21": bool(eligible) and len(hard_ok) == len(eligible),
                   "eligibleWindowUtc": [iso(w_start), iso(w_end)],
                   "eligibleWindowBasis": "trade window intersected with actual data coverage",
                   "minClosedCyclesPerEligibleWeek": min(counts) if counts else None,
                   "medianClosedCyclesPerEligibleWeek": sorted(counts)[len(counts) // 2] if counts else None,
                   "maxClosedCyclesPerEligibleWeek": max(counts) if counts else None,
                   "perWeek": {w: weeks.get(w, 0) for w in eligible}},
        "consistency": {"months": len(month_list), "positiveMonths": pos_months,
                        "longestNegativeMonthStreak": worst,
                        "weeksPositiveNet": sum(1 for w in eligible if week_net.get(w, 0) > 0),
                        "firstHalfNetEur": str(first_half), "secondHalfNetEur": str(second_half)},
        "cycles": {"closed": summ["closedCycles"], "admittedEntries": summ["admittedEntries"], "exitReasons": dict(reasons),
                   "byHorizon": {h: {"cycles": v["cycles"], "netEur": str(v["net"])} for h, v in sorted(per_h.items())}},
        "monthly": {m: {"cycles": v["cycles"], "grossMidEur": str(v["gross"]), "costsEur": str(v["costs"]),
                        "netEur": str(v["net"]), "monthEndEquityEur": summ["monthEndEquityEur"].get(m)} for m, v in month_list},
        "perSymbol": sym_report,
        "excludedSymbols": summ.get("excludedSymbols"),
        "gapReserveFinal": summ.get("gapReserveFinal"),
        "signals": {"emitted": summ["signalsEmitted"], "positiveScore": summ["signalsPositiveScore"],
                    "mature": summ["signalsMature"], "decisions": summ["decisions"]},
        "floorGuard": {"events": summ["floorGuardEvents"], "closed": summ["floorGuardClosed"]},
        "execution": summ.get("execution"), "costModel": summ.get("costModel"), "tariffProjection": summ.get("tariffProjection"),
    }
    md = ["# MXM Wave 2 custody evaluation - " + data_label, "",
          "- Status: **%s**; economic status: **%s**" % (status, report["economicStatus"]),
          "- Unaudited conditional window checks passed: %s (%s)" % (unaudited_window_checks, UNAUDITED_DISCLOSURE),
          "- Known limits: see %s" % DISCLOSURES_DOC,
          "- Canonical parameters: %s %s" % (canonical["canonical"], canonical["overrides"] or ""),
          "- Window (trading): %s .. %s" % (report["window"]["tradeFromUtc"], report["window"]["endUtc"]),
          "- Coverage complete: %s" % coverage["complete"],
          "- Initial capital: %s EUR; final balance: %s EUR" % (initial, summ["finalBalanceEur"]), "",
          "| Metric | Value |", "|---|---|",
          "| BRUT (mid-to-mid) EUR | %s |" % gross,
          "| Spread cost EUR | %s |" % summ["spreadCostEur"],
          "| Commission EUR | %s |" % summ["commissionEur"],
          "| Swap EUR (signed) | %s |" % summ["swapEur"],
          "| Slippage EUR | %s |" % summ["slippageEur"],
          "| NET EUR | %s |" % net,
          "| Closed cycles | %s |" % summ["closedCycles"],
          "| Max continuous DD | %.2f%% |" % (float(summ["maxContinuousDrawdownFraction"]) * 100),
          "| HARD21 weeks >= 21 | %d / %d (all: %s) |" % (len(hard_ok), len(eligible), report["hard21"]["all_eligible_weeks_ge_21"]),
          "| FX reconversion delta EUR | %s |" % summ["fxReconversionDeltaEur"], "",
          "## Monthly distribution", "", "| Month | Cycles | BRUT | Costs | NET |", "|---|---|---|---|---|"]
    for m, v in report["monthly"].items():
        md.append("| %s | %d | %s | %s | %s |" % (m, v["cycles"], v["grossMidEur"], v["costsEur"], v["netEur"]))
    md += ["", "## Per symbol", "", "| Symbol | Cycles | BRUT | NET | Win rate |", "|---|---|---|---|---|"]
    for sym, v in sym_report.items():
        wr = "" if v["winRate"] is None else "%.3f" % v["winRate"]
        md.append("| %s | %d | %s | %s | %s |" % (sym, v["cycles"], v["grossMidEur"], v["netEur"], wr))
    md += ["", "## Admission decisions", ""] + ["- %s: %s" % (k, v) for k, v in sorted(summ["decisions"].items())]
    return report, "\n".join(md) + "\n"


KNOWN_LIMITS = (
    "OOS evaluation supports D1 bars (H1/M5 BID/ASK aggregated from ticks) only; D2 raw tick mode is not evaluated in OOS.",
    "BTCUSD and ETHUSD use a 4-hour swap schedule outside the canonical Core swap model and are excluded; exclusions are always listed in excludedSymbols.",
    "Current contract terms are projected backward onto historical windows (projectCurrentTariffBackward); historicalTermsCertified=false.",
    "The EUR margin per unit is the currently captured margin, not rescaled with historical prices.",
    "The collection workflow has a 300-minute timeout; long tick windows must be split into <= 400-day chunks, while OOS evaluation accepts a single D1 collection run.",
    "Economic value remains UNDEMONSTRATED until real custody runs and an independent audit are complete.",
)
UNAUDITED_DISCLOSURE = ("CONDITIONAL_UNAUDITED: raw single-window check (REAL label, canonical parameters, complete coverage, "
                        "NET > 0, continuous DD < 0.30, every eligible week >= 21 closed cycles). It is conditional on the "
                        "disclosed tariff projection and exclusions, has not been independently audited, and does NOT "
                        "demonstrate economic profitability.")
DISCLOSURES_DOC = "research/WAVE2_HOOKS_DISCLOSURES.md"


# --------------------------------------------------------------------------- evaluate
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
    for stale in ("cycles.csv", "equity_daily.csv", "terms.normalized.json"):
        if (out / stale).exists():
            (out / stale).unlink()
    if plan.get("engine") != "clean_slate_mhtsr":  # m4: before any aggregation
        fail("ENGINE_NOT_IMPLEMENTED_IN_THIS_HOOK", out, {"engine": plan.get("engine")})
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
    try:
        if tick_files:
            kind = "ticks"
            roster = ANNUAL_SYMBOLS
            inputs = {tick_files[0].name: sha256_file(tick_files[0])}
            from_ms, end_ms = ANNUAL_FROM, ANNUAL_UNTIL
            log("aggregating " + tick_files[0].name + " ...")
            agg = aggregate_ticks(tick_files[:1], roster, h1_csv, m5_csv, args.max_records)
            agg["source"] = "CUSTODY_TICKS_" + tick_files[0].name
            gaps_arg = None
            terms_cands = [plain / "shared" / "terms.json", plain / "terms.json"]
        elif (plain / "bars").exists():
            kind = "d1"
            roster, h1rows = load_d1_bars(plain, "H1")
            m5_syms, m5rows = load_d1_bars(plain, "M5")
            comp = d1_completeness(plain, roster)
            cov_syms = sorted(q.name[: -len("-coverage.json")] for q in (plain / "bars").glob("*-coverage.json"))
            oos_contract = check_oos_contract(plan, comp.get("plan") or {}, roster, m5_syms, cov_syms)  # N2
            roster = sorted(set((comp.get("plan") or {}).get("symbols") or []))
            inputs = {p.relative_to(plain).as_posix(): sha256_file(p) for p in sorted(plain.rglob("*"))
                      if p.is_file() and (p.parent.name in ("bars", "gaps") or p.name == "contract_specs.json")}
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
                   "gapEventsFromD4": gap_events_from_d4(plain, gaps_csv)}
            gaps_arg = gaps_csv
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
    coverage = coverage_check(h1_csv, m5_csv, roster, from_ms, end_ms)
    if not coverage["complete"]:
        fail("INCOMPLETE_COVERAGE", out, {"problems": coverage["problems"]}, 5)

    terms_path = Path(args.terms) if args.terms else next((c for c in terms_cands if c.exists()), None)
    if terms_path is None:
        fail("TERMS_MISSING", out)
    try:
        rows, tnote = normalize_terms(json.loads(terms_path.read_text()), roster)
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
    cfg = scratch / "config.json"
    write_json(cfg, {"initialCapitalEur": float(Decimal(str(args.initial_capital))), "nonCanonical": bool(args.non_canonical),
                     "slippageBpsPerSide": float(Decimal(str(args.slippage_bps))), "requireMature": bool(args.require_mature),
                     "tradeFromMs": trade_from, "endMs": end_ms, "dataLabel": data_label,
                     "projectCurrentTariffBackward": True})
    dotnet, dll, env = build_native(scratch / "native-build")
    if (scratch / "native-out").exists():
        shutil.rmtree(scratch / "native-out")  # N6: never read a stale native_summary.json
    native_out = private_dir(scratch / "native-out")
    cmd = [dotnet, str(dll), "--h1", str(h1_csv), "--m5", str(m5_csv), "--terms", str(norm_terms),
           "--config", str(cfg), "--out", str(native_out)]
    if gaps_arg is not None:
        cmd += ["--gaps", str(gaps_arg)]
    rc = subprocess.run(cmd, env=env).returncode
    if not (native_out / "native_summary.json").exists():
        code = "NATIVE_FAILED"
        if (native_out / "native_status.json").exists():
            code = json.loads((native_out / "native_status.json").read_text()).get("code", code)
        fail(code, out, {"nativeExit": rc}, rc if rc in (2, 4, 5) else 2)
    summ = json.loads((native_out / "native_summary.json").read_text(), parse_float=Decimal)
    for n in ("cycles.csv", "equity_daily.csv"):
        shutil.move(str(native_out / n), str(priv / n))  # B5: private only, sealed by 'seal'
    with open(priv / "cycles.csv", newline="") as f:
        cycles = list(csv.DictReader(f))
    provenance["sources"] = source_provenance(repo)
    provenance["plan"] = plan
    report, md = compute_report(summ, cycles, data_label, agg, terms_used, provenance, trade_from, end_ms, coverage, canonical)
    report["elapsedSeconds"] = round(time.time() - t0, 1)
    report["privateLedgers"] = {n: sha256_file(priv / n) for n in ("cycles.csv", "equity_daily.csv", "terms.normalized.json")}
    write_json(out / "wave2_custody_evaluation.json", report)
    (out / "wave2_custody_evaluation.md").write_text(md)
    shutil.copyfile(native_out / "native_summary.json", out / "native_summary.json")
    write_json(out / "status.json", {"status": summ["status"], "economicStatus": report["economicStatus"],
                                     "dataLabel": data_label, "nativeExit": rc})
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
