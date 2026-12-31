"""e513_rerun: in-custody deterministic re-execution of the run-49748176630 book with a READ-ONLY capture hook.

Purpose (DIRECTOR extension of profile annual_e513_replay):
- G2: decrypt the SEALED ANNUAL_PATH_CALIBRATED-events.json of run 49748176630 (protected-cipher conserved at 030ae7d0) in the
  protected prepare step (same custody key, same private RUNNER_TEMP area as prepare_annual) and keep ONLY a compact private
  extract: OPEN_FILL / CLOSE_FILL events of the 41 cohort IDs and the event quotes of the cohort symbols in the cohort window.
- G1+G3: re-execute research/AnnualMonetaryBook @970d6477 ("--annual-donor-consolidation", the exact command of run
  49748176630) twice inside the isolated evaluate step (unshare --net, env -i, no key, no token):
    OFF = pristine 970d6477 build;  ON = same tree + research/E513Capture hook (apply_capture.py, pinned).
  The ON run writes a capture file (ex-ante Stop / MonetaryRiskStop / Target / TargetAllowed at the real fill, env.Quote at
  every clock of each cohort position until max(AuthorityEnd, managed close)+6h with a valid quote, FxValid causes).

Hard fail-closed conditions (distinct exit codes, raised as e513_extract.Stop):
  6 RERUN_NOT_REPRODUCED  OFF rerun != conserved evidence, SEMANTICALLY (DIRECTOR decision ask-rrlh36, prereg v6 A5 §14.3,
                          replacing the byte-identity wording of A4 §13.2 pt. 2): the set of 41 IDs; per-ID cycle identity;
                          every OPEN_FILL / CLOSE_FILL of each ID (time, side, symbol, volume, execution price: identical);
                          BRUT / costs / swap / NET per ID and in total within 1e-6 EUR (and the managed reference
                          17.025785 / 9.758737 / 0 / 7.267048). Byte / serialization differences of the evidence files are
                          REPORTED (count + paths + JSON key paths) and never fail the run.
  7 HOOK_NOT_NEUTRAL      any output file (public output dir + protected ledgers + every new file under the work root) of the
                          ON run differs from OFF (sha256), modulo ONLY the declared wall-clock keys WALLCLOCK_KEYS; or the
                          run mutated a pre-existing input file; or the run exit codes differ.
  8 QUOTE_PARITY_FAILED   a captured quote differs from the env.Quote persisted by the book itself in LedgerEvent.Quotes at the
                          same clock (OFF rerun events and sealed events), or no parity point exists for a cohort ID.
  9 CAPTURE_INCOMPLETE    capture missing / Errors non-empty / a cohort ID has no captured fill or TargetAllowed.
Nothing produced here is uploaded: only aggregate counts, booleans and sha256 digests go to e513-rerun-status.json.
"""

from __future__ import annotations

import hashlib
import json
import os
import shutil
import subprocess
import sys
from decimal import Decimal
from pathlib import Path

from research.e513_extract import Stop, need, short, OOS_CUT_MS

SOURCE_COMMIT = "970d6477cee09a6c3076ec4e825cb99e7531f753"   # commit of run 49748176630
SOURCE_TREE = "34e61bae7a1587283e0d846b23da2c77e72e7691"
SOURCE_RUN = "49748176630"
STUDY = "OWNER_ANNUAL_DONOR_CONSOLIDATION_1"
SOURCE_SHA256 = "4f82585d554ee137f1cbd81853470e13fd367bf0da26442254e2c7af6d4a1d89"     # binding = SourceSha256
PROTOCOL_SHA256 = "2489e938b5d5cf2e392132d10589b6b60e5b7b13e7505d2c36b739481c72acfa"
CONSERVED_COMMIT = "030ae7d002fbcce72d7acf1923bf9ec065624903"
CONSERVED_PREFIX = "evidence/annual-donor-consolidation"
RECEIPT_SHA256 = "d65acfbb63dc00d647d3af264c6e051b73c19e1b71afd2e974564a855f9de083"      # protected-cipher/checkpoint-receipt.json
DURABLE_SUMS_SHA256 = "986051b873ff818f3a6dc23bcca5be8dce5662684d7073e98a5b2c48d830717a"
EVENTS = "ANNUAL_PATH_CALIBRATED-events.json"
EVENTS_SHA256 = "786e3fe05417c2546bf5b4ba8917272294f421609c129b724d74513d1d7e9352"
CAPTURE_SCHEMA = "mxm.e513.capture.v2"
AMB_DLL = "research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll"
SDK_VERSION = "10.0.404"
WALLCLOCK_KEYS = frozenset({"ElapsedMilliseconds", "ReplayElapsedMilliseconds"})
SELF_CHECKS = ("--check", "--annual-donor-consolidation-check", "--joint-path-economic-check",
               "--native-complementary-economic-check", "--annual-causal-continuity-check", "--annual-prepared-money-check")
QUOTE_FIELDS = ("Symbol", "At", "Bid", "Ask", "EurCredit", "EurDebit", "ExitFeePerUnit", "ExitFeeFloor", "MarginPerUnit",
                "LiquidationSlippagePerSide", "SellFeePerUnit")
CAP_MS = 14 * 86_400_000
RERUN_DIRNAME = "e513-rerun-private"
WORKSPACE_TREE = "e513-rerun-tree"      # actions/checkout path (moved into RERUN_DIRNAME by build)
STATUS = "e513-rerun-status.json"


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def rerun_dir(base: Path | None = None) -> Path:
    b = base or Path(os.environ.get("RUNNER_TEMP") or os.environ.get("TMPDIR") or "/tmp")
    return b / RERUN_DIRNAME


def private(p: Path) -> Path:
    p.mkdir(mode=0o700, parents=True, exist_ok=True)
    os.chmod(p, 0o700)
    return p


def run_quiet(cmd, cwd=None, env=None, code=4, reason="SUBPROCESS"):
    """Run without echoing the child's stdout/stderr into the job log; only the exit code is reported."""
    p = subprocess.run(cmd, cwd=cwd, env=env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    need(p.returncode == 0, "%s_RC_%d" % (reason, p.returncode), code)


def git(cwd: Path, *args) -> str:
    return subprocess.check_output(["git", *args], cwd=str(cwd), text=True).strip()


# ---------------------------------------------------------------- build (before isolation, no key)
def verify_tree(tree: Path) -> None:
    need(git(tree, "rev-parse", "HEAD") == SOURCE_COMMIT, "RERUN_TREE_COMMIT")
    need(git(tree, "rev-parse", "HEAD^{tree}") == SOURCE_TREE, "RERUN_TREE_ID")
    need(git(tree, "status", "--porcelain", "--untracked-files=no") == "", "RERUN_TREE_DIRTY")


def sdk_env(r: Path) -> tuple[dict, Path]:
    sdkroot = private(r / "sdk")
    (sdkroot / "global.json").write_text(json.dumps({"sdk": {"version": SDK_VERSION, "rollForward": "disable"}}))
    env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_NOLOGO="1")
    return env, sdkroot


def build(repo: Path, r: Path | None = None) -> dict:
    """Move the 970d6477 checkout into the private dir, build OFF (pristine) and ON (pristine + capture hook)."""
    sys.path.insert(0, str(repo / "research" / "E513Capture"))
    import apply_capture  # noqa: E402
    r = private(r or rerun_dir())
    ws = Path(os.environ.get("GITHUB_WORKSPACE", str(repo))) / WORKSPACE_TREE
    tree = r / "tree"
    if ws.is_dir() and not tree.exists():
        shutil.move(str(ws), str(tree))
    need(tree.is_dir(), "RERUN_TREE_MISSING")
    verify_tree(tree)
    on = r / "on"
    need(not on.exists(), "RERUN_ON_TREE_EXISTS")
    private(on / "research")
    shutil.copytree(tree / "src", on / "src", symlinks=True)
    shutil.copytree(tree / "research" / "AnnualMonetaryBook", on / "research" / "AnnualMonetaryBook", symlinks=True)
    for n in ("Directory.Build.props", "global.json"):
        shutil.copyfile(tree / n, on / n)
    try:
        patched = apply_capture.apply(on / "research" / "AnnualMonetaryBook")
    except SystemExit as exc:
        raise Stop(3, str(exc))
    env, sdkroot = sdk_env(r)
    for t, tag in ((tree, "OFF"), (on, "ON")):
        run_quiet(["dotnet", "build", str(t / "research" / "AnnualMonetaryBook"), "-c", "Release",
                   "-p:MxmTargetFramework=net10.0", "--nologo"], cwd=str(sdkroot), env=env, code=4,
                  reason="RERUN_BUILD_" + tag)
        need((t / AMB_DLL).is_file(), "RERUN_DLL_MISSING_" + tag, 4)
    checks = self_check_parity(tree, on, r)
    return {"patched": patched, "selfChecks": checks}


def self_check_parity(off: Path, on: Path, r: Path) -> dict:
    """Hook-neutrality smoke on the AMB self-check modes: identical stdout+stderr+rc with the hook ON vs pristine OFF."""
    out = {}
    cap = r / "selfcheck-capture.json"
    for m in SELF_CHECKS:
        res = []
        for t, extra in ((off, {}), (on, {"MXM_E513_CAPTURE_OUT": str(cap)})):
            env = {"PATH": os.environ.get("PATH", ""), "DOTNET_ROOT": os.environ.get("DOTNET_ROOT", ""),
                   "HOME": str(r), "DOTNET_CLI_TELEMETRY_OPTOUT": "1", **extra}
            p = subprocess.run(["dotnet", str(t / AMB_DLL), m], cwd=str(t), env=env, capture_output=True, timeout=1800)
            res.append(hashlib.sha256(p.stdout + b"\0" + p.stderr + b"\0" + str(p.returncode).encode()).hexdigest())
        need(res[0] == res[1], "SELF_CHECK_NOT_NEUTRAL:" + m, 7)
        out[m] = res[0]
    if cap.exists():
        cap.unlink()
    return out


# ---------------------------------------------------------------- prepare (protected step: key + token, network)
def stream_array(path: Path):
    from research.owner_annual_complete_monetary_readback import array
    yield from array(path)


def jq(q):
    if q is None:
        return None
    return {k: (str(q[k]) if isinstance(q.get(k), Decimal) else q.get(k)) for k in QUOTE_FIELDS if q.get(k) is not None}


def compact_events(path: Path, ids: set, symbols: set, until_ms: int) -> dict:
    """Private compact extract of a LedgerEvent array (chronological): cohort fills/closes + cohort-symbol event quotes."""
    want = {short(i) for i in ids}
    fills, closes, quotes, conflicts, n = {}, {}, {}, 0, 0
    last = None
    for e in stream_array(path):
        n += 1
        at = int(e["At"])
        need(last is None or at >= last, "EVENTS_NOT_CHRONOLOGICAL")
        last = at
        if at > until_ms:
            break
        for q in e.get("Quotes") or ():
            if q.get("Symbol") in symbols:
                key = "%s|%d" % (q["Symbol"], int(q["At"]))
                v = jq(q)
                if key in quotes and quotes[key] != v:
                    conflicts += 1
                quotes.setdefault(key, v)
        pid = e.get("PositionId") or ""
        if e.get("Kind") in ("OPEN_FILL", "CLOSE_FILL") and short(pid) in want and pid.startswith("ANNUAL_PATH_CALIBRATED"):
            sym = e["Symbol"]
            q = next((x for x in e.get("Quotes") or () if x.get("Symbol") == sym), None)
            row = {"At": at, "Kind": e["Kind"], "PositionId": pid, "Symbol": sym, "Side": int(e["Side"]),
                   "Units": str(e["Units"]), "ExecutionPrice": str(e["ExecutionPrice"]), "FeeEur": str(e["FeeEur"]),
                   "Reason": e.get("Reason", ""), "Quote": jq(q)}
            if e["Kind"] == "OPEN_FILL":
                need(short(pid) not in fills, "EVENTS_DUPLICATE_OPEN_FILL:" + short(pid))
                fills[short(pid)] = row
            else:
                closes.setdefault(short(pid), []).append(row)
    need(conflicts == 0, "EVENT_QUOTE_CONFLICT:%d" % conflicts, 8)
    return {"fills": fills, "closes": closes, "quotes": quotes, "eventsRead": n}


def cohort_scope(cycles: list) -> tuple:
    ids = {c["Id"] for c in cycles}
    symbols = {c["Symbol"] for c in cycles}
    until = max(max(c["ClosedAt"], c["AuthorityEnd"]) for c in cycles) + CAP_MS
    need(until < OOS_CUT_MS, "RERUN_SCOPE_OOS")
    return ids, symbols, until


def parse_sums(text: str) -> dict:
    out = {}
    for line in text.splitlines():
        if line.strip():
            h, n = line.split("  ", 1)
            out[n.strip().removeprefix("./")] = h
    return out


def prepare(repo: Path, cycles: list, r: Path | None = None) -> dict:
    """Donor-consolidation prepare (exact 970d6477 code) + G2 restore of the sealed events (selected file only)."""
    from research import mxm_wave2_custody_eval as w2
    from research import bounded_result_restore as bounded
    from research.annual_e513_replay import EXPECTED_FILES
    r = private(r or rerun_dir())
    tree = r / "tree"
    verify_tree(tree)
    key = w2.custody_key()
    # (a) donor-consolidation inputs exactly as run 49748176630 (same module, same commit, same custody key).
    run_quiet([sys.executable, "-m", "research.owner_annual_donor_consolidation", "prepare", "--work", str(r / "root")],
              cwd=str(tree), env=dict(os.environ), code=3, reason="RERUN_DONOR_PREPARE")
    m = json.loads((r / "root" / "model-input" / "manifest.json").read_bytes())
    need(m.get("Files") == EXPECTED_FILES, "RERUN_MODEL_INPUT_NOT_BINDING")
    for n, h in EXPECTED_FILES.items():
        need(sha256_file(r / "root" / "model-input" / n) == h, "RERUN_MODEL_INPUT_SHA:" + n)
    # (b) public conserved digests (no plaintext): durable sums + receipt + the two wall-clock files.
    w2.ensure_commit(repo, CONSERVED_COMMIT)
    pub = private(r / "conserved-public")

    def show(name):
        return subprocess.check_output(["git", "show", "%s:%s/%s" % (CONSERVED_COMMIT, CONSERVED_PREFIX, name)], cwd=str(repo))
    for name, want in (("DURABLE_SHA256SUMS", DURABLE_SUMS_SHA256), ("protected-cipher/checkpoint-receipt.json", RECEIPT_SHA256)):
        data = show(name)
        need(hashlib.sha256(data).hexdigest() == want, "CONSERVED_PUBLIC_SHA:" + name)
        (pub / name.replace("/", "__")).write_bytes(data)
    sums = parse_sums((pub / "DURABLE_SHA256SUMS").read_text())
    for name in ("summary.json", "annual-donor-preparation.json"):
        data = show(name)
        need(hashlib.sha256(data).hexdigest() == sums[name], "CONSERVED_PUBLIC_SHA:" + name)
        (pub / name).write_bytes(data)
    # (c) G2: sealed events of ANNUAL_PATH_CALIBRATED only (bounded_result_restore, complete authenticated inventory).
    cipher = r / "cipher"
    w2.export_tree(repo, CONSERVED_COMMIT, CONSERVED_PREFIX + "/protected-cipher", cipher)
    need(sha256_file(cipher / "checkpoint-receipt.json") == RECEIPT_SHA256, "SEALED_RECEIPT_SHA")
    sealed = r / "sealed"
    try:
        got = bounded.restore(cipher, sealed, key, SOURCE_RUN, STUDY, SOURCE_SHA256, PROTOCOL_SHA256,
                              required_paths=[EVENTS], expected_complete=True)
    except SystemExit as exc:
        raise Stop(3, "SEALED_RESTORE:" + str(exc))
    need(got == {EVENTS: EVENTS_SHA256}, "SEALED_EVENTS_SHA")
    ids, symbols, until = cohort_scope(cycles)
    comp = compact_events(sealed / EVENTS, ids, symbols, until)
    shutil.rmtree(sealed)
    shutil.rmtree(cipher)
    need(len(comp["fills"]) == len(ids), "SEALED_FILLS_NOT_41:%d" % len(comp["fills"]))
    (r / "sealed-compact.json").write_text(json.dumps(comp, sort_keys=True))
    return {"sealedEventsSha256": EVENTS_SHA256, "sealedFills": len(comp["fills"]), "sealedQuotePoints": len(comp["quotes"]),
            "eventsRead": comp["eventsRead"]}


# ---------------------------------------------------------------- evaluate (isolated, offline)
def snapshot(root: Path) -> dict:
    return {p.relative_to(root).as_posix(): (p.stat().st_size, p.stat().st_mtime_ns)
            for p in root.rglob("*") if p.is_file()}


def normalized_sha(path: Path) -> str:
    """sha256 of the file; for JSON files containing a declared wall-clock key, sha256 of the canonical JSON without it."""
    raw = path.read_bytes()
    if path.suffix != ".json" or not any(k.encode() in raw for k in WALLCLOCK_KEYS) or len(raw) > 64 * 1024 * 1024:
        return hashlib.sha256(raw).hexdigest()

    def strip(v):
        if isinstance(v, dict):
            return {k: strip(x) for k, x in v.items() if k not in WALLCLOCK_KEYS}
        if isinstance(v, list):
            return [strip(x) for x in v]
        return v
    doc = strip(json.loads(raw, parse_float=Decimal))
    return "wc:" + hashlib.sha256(json.dumps(doc, sort_keys=True, default=str).encode()).hexdigest()


def hash_tree(root: Path) -> dict:
    return {p.relative_to(root).as_posix(): normalized_sha(p) for p in sorted(root.rglob("*")) if p.is_file()}


def full_sha(h: dict) -> str:
    return hashlib.sha256("".join("%s %s\n" % (k, h[k]) for k in sorted(h)).encode()).hexdigest()


def run_book(r: Path, dll: Path, out: Path, capture: Path | None, prepared: Path | None = None,
             cmd_prefix: list | None = None) -> tuple:
    """One deterministic rerun. Returns (rc, hashes of the public output dir, hashes of every new file under the root)."""
    root = r / "root"
    before = snapshot(root)
    shutil.copytree(prepared or (r / "tree" / CONSERVED_PREFIX), out)
    env = {"PATH": os.environ.get("PATH", ""), "DOTNET_ROOT": os.environ.get("DOTNET_ROOT", ""), "HOME": str(r),
           "TMPDIR": str(r), "DOTNET_CLI_TELEMETRY_OPTOUT": "1"}
    if capture is not None:
        env["MXM_E513_CAPTURE_OUT"] = str(capture)
    cmd = (cmd_prefix or ["dotnet", str(dll)]) + ["--annual-donor-consolidation", str(root), str(out)]
    cwd = r / "tree" if (r / "tree").is_dir() else r
    p = subprocess.run(cmd, cwd=str(cwd), env=env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    after = snapshot(root)
    mutated = [k for k, v in before.items() if after.get(k) != v]
    need(not mutated, "RERUN_MUTATED_INPUTS:%d" % len(mutated), 7)
    new = {k for k in after if k not in before}
    return p.returncode, hash_tree(out), {k: normalized_sha(root / k) for k in sorted(new)}


def remove_new(root: Path, new: dict) -> None:
    for k in new:
        (root / k).unlink()
    for d in sorted((p for p in root.rglob("*") if p.is_dir()), key=lambda p: -len(p.parts)):
        if not any(d.iterdir()):
            d.rmdir()


def find_events(new: dict) -> str:
    c = [k for k in new if k.endswith("/" + EVENTS) or k == EVENTS]
    need(len(c) == 1, "RERUN_EVENTS_NOT_FOUND:%d" % len(c), 6)
    return c[0]


def neutrality(off: tuple, on: tuple) -> dict:
    (rc0, pub0, prot0), (rc1, pub1, prot1) = off, on
    a = {"out/" + k: v for k, v in pub0.items()} | {"root/" + k: v for k, v in prot0.items()}
    b = {"out/" + k: v for k, v in pub1.items()} | {"root/" + k: v for k, v in prot1.items()}
    diff = sorted(k for k in set(a) | set(b) if a.get(k) != b.get(k))
    res = {"offExit": rc0, "onExit": rc1, "files": len(a), "filesOn": len(b), "differing": diff[:50],
           "differingCount": len(diff), "wallClockNormalized": sorted(k for k, v in a.items() if v.startswith("wc:")),
           "fullOutputSha256Off": full_sha(a), "fullOutputSha256On": full_sha(b)}
    res["identical"] = rc0 == rc1 == 0 and not diff and res["fullOutputSha256Off"] == res["fullOutputSha256On"]
    return res


MONEY_KEYS = ("gross", "costs", "swap", "net")
FILL_IDENTITY = ("At", "Kind", "Side", "Symbol")       # must be identical
FILL_DECIMALS = ("Units", "ExecutionPrice")             # must be identical as decimal numbers (formatting ignored)
FILL_REPORTED = ("FeeEur", "Reason", "Quote")           # differences reported only (money is checked per ID below)


def id_money(c: dict) -> dict:
    m = {k: Decimal(0) for k in MONEY_KEYS}
    for f in c["ManagedFragments"]:
        m["gross"] += Decimal(f["GrossEur"])
        m["costs"] += Decimal(f["SpreadEur"]) + Decimal(f["CommissionsEur"]) + Decimal(f["SlippageEur"]) + Decimal(f["ConversionEur"])
        m["swap"] += Decimal(f["FinancingEur"])
        m["net"] += Decimal(f["NetEur"])
    return m


def _fill_core(row: dict) -> tuple:
    import decimal
    try:
        return tuple(int(row[k]) if k in ("At", "Side") else row[k] for k in FILL_IDENTITY) + \
            tuple(Decimal(str(row[k])) for k in FILL_DECIMALS)
    except (KeyError, ValueError, TypeError, decimal.InvalidOperation):
        raise Stop(6, "RERUN_FILL_UNREADABLE")


def semantic_reproduction(rcycles: list, cycles: list, rerun_events: dict, sealed: dict) -> dict:
    """DIRECTOR M1 rule: exit 6 on any difference in IDs, fills (time/volume/price) or per-ID / total money beyond 1e-6."""
    from research.e513_extract import TOL
    rid, cid = sorted(c["Id"] for c in rcycles), sorted(c["Id"] for c in cycles)
    need(rid == cid and len(cid) == 41, "RERUN_IDS_DIFFER:%d/%d" % (len(set(rid) ^ set(cid)), len(cid)), 6)
    want = {c["Id"]: c for c in cycles}
    tot_r = {k: Decimal(0) for k in MONEY_KEYS}
    tot_c = {k: Decimal(0) for k in MONEY_KEYS}
    worst = Decimal(0)
    for c in rcycles:
        w = want[c["Id"]]
        need((c["Symbol"], int(c["Side"]), Decimal(c["Units"]), int(c["OpenedAt"]), int(c["ClosedAt"])) ==
             (w["Symbol"], int(w["Side"]), Decimal(w["Units"]), int(w["OpenedAt"]), int(w["ClosedAt"])),
             "RERUN_CYCLE_DIFFERS:" + short(c["Id"]), 6)
        mr, mc = id_money(c), id_money(w)
        for k in MONEY_KEYS:
            d = abs(mr[k] - mc[k])
            worst = max(worst, d)
            need(d <= TOL, "RERUN_MONEY_DIFFERS:%s:%s" % (short(c["Id"]), k), 6)
            tot_r[k] += mr[k]
            tot_c[k] += mc[k]
    for k in MONEY_KEYS:
        need(abs(tot_r[k] - tot_c[k]) <= TOL, "RERUN_TOTAL_DIFFERS:" + k, 6)
    reported = {k: 0 for k in FILL_REPORTED}
    fills = closes = 0
    for sid in sorted(short(i) for i in cid):
        f, g = sealed["fills"].get(sid), rerun_events["fills"].get(sid)
        need(f is not None and g is not None, "RERUN_FILL_MISSING:" + sid, 6)
        need(_fill_core(f) == _fill_core(g), "RERUN_FILL_DIFFERS:" + sid, 6)
        fills += 1
        a, b = sealed["closes"].get(sid) or [], rerun_events["closes"].get(sid) or []
        need(len(a) == len(b) and len(a) > 0, "RERUN_CLOSE_FILLS_DIFFER:" + sid, 6)
        for x, y in zip(a, b):
            need(_fill_core(x) == _fill_core(y), "RERUN_CLOSE_FILL_DIFFERS:" + sid, 6)
            closes += 1
        for x, y in [(f, g)] + list(zip(a, b)):
            for k in FILL_REPORTED:
                if x.get(k) != y.get(k) and not (k == "FeeEur" and Decimal(str(x[k])) == Decimal(str(y[k]))):
                    reported[k] += 1
    return {"rule": "SEMANTIC_DIRECTOR_ask-rrlh36_prereg_v6_A5_14.3", "ids": len(cid), "openFillsEqual": fills,
            "closeFillsEqual": closes, "perIdMoneyMaxAbsDiff": str(worst), "tolerance": str(TOL),
            "totalsRerun": {k: str(v) for k, v in tot_r.items()}, "totalsConserved": {k: str(v) for k, v in tot_c.items()},
            "reportedNonDecisiveFillFieldDiffs": reported}


def json_key_diff(a, b, path: str = "", out: list | None = None, limit: int = 50) -> list:
    """Key paths where two parsed JSON documents differ (declared wall-clock keys skipped)."""
    out = [] if out is None else out
    if len(out) >= limit:
        return out
    if isinstance(a, dict) and isinstance(b, dict):
        for k in sorted(set(a) | set(b)):
            if k in WALLCLOCK_KEYS:
                continue
            if k not in a or k not in b:
                out.append(path + "/" + k)
            else:
                json_key_diff(a[k], b[k], path + "/" + k, out, limit)
    elif isinstance(a, list) and isinstance(b, list):
        if len(a) != len(b):
            out.append(path + "[len]")
        for i, (x, y) in enumerate(zip(a, b)):
            json_key_diff(x, y, "%s[%d]" % (path, i), out, limit)
    elif a != b:
        out.append(path or "/")
    return out[:limit]


def byte_report(pub_off: dict, prot_off: dict, r: Path, out: Path) -> dict:
    """Descriptive only (DIRECTOR M1): byte/serialization differences vs the conserved digests. Never raises."""
    sums = parse_sums((r / "conserved-public" / "DURABLE_SHA256SUMS").read_text())
    receipt = json.loads((r / "conserved-public" / "protected-cipher__checkpoint-receipt.json").read_bytes())
    sealed_sha = {f["Path"]: f["Sha256"] for f in receipt["Files"]}
    pubcmp = {"equal": 0, "equalModuloWallClock": 0, "differ": [], "notConserved": 0, "keyPaths": {}}
    for k, v in sorted(pub_off.items()):
        cons = r / "conserved-public" / k
        if k not in sums:
            pubcmp["notConserved"] += 1
        elif v == sums[k]:
            pubcmp["equal"] += 1
        elif v.startswith("wc:") and cons.is_file() and v == normalized_sha(cons):
            pubcmp["equalModuloWallClock"] += 1
        else:
            pubcmp["differ"].append(k)
            if cons.is_file() and (out / k).is_file() and k.endswith(".json"):
                try:
                    pubcmp["keyPaths"][k] = json_key_diff(json.loads(cons.read_bytes(), parse_float=Decimal),
                                                          json.loads((out / k).read_bytes(), parse_float=Decimal))
                except ValueError:
                    pubcmp["keyPaths"][k] = ["UNPARSEABLE"]
    protcmp = {"equal": 0, "differ": [], "notSealed": 0}
    for k, v in sorted(prot_off.items()):
        n = k.rsplit("/", 1)[-1]
        if n not in sealed_sha:
            protcmp["notSealed"] += 1
        elif v == sealed_sha[n]:
            protcmp["equal"] += 1
        else:
            protcmp["differ"].append(n)
    return {"failsRun": False, "count": len(pubcmp["differ"]) + len(protcmp["differ"]),
            "paths": (pubcmp["differ"] + ["protected/" + n for n in protcmp["differ"]])[:100],
            "public": pubcmp, "protected": protcmp, "eventsByteEqual": EVENTS not in protcmp["differ"] and protcmp["equal"] > 0}


def reproduction(pub_off: dict, prot_off: dict, off_comp: dict, sealed: dict, cycles: list, r: Path,
                 out: Path | None = None) -> dict:
    """Hard (exit 6, semantic): cohort rebuilt from the rerun's own files + semantic_reproduction. Bytes: reported only."""
    from research import e513_extract as ex
    out = out or (r / "out-off")
    ev = {ex.FEEDBACK: json.loads((out / ex.FEEDBACK).read_bytes(), parse_float=Decimal),
          ex.CLOSED: json.loads((out / ex.CLOSED).read_bytes(), parse_float=Decimal)}
    for name in (p.name for p in out.glob("ANNUAL_PATH_CALIBRATED-admissions-0*.json")):
        ev[name] = json.loads((out / name).read_bytes(), parse_float=Decimal)
    try:
        rcycles, _ = ex.build_cohort(ev)
        managed = ex.reconcile_managed(rcycles)
    except Stop as s:
        raise Stop(6, "RERUN_COHORT:" + s.reason)
    res = semantic_reproduction(rcycles, cycles, off_comp, sealed)
    res["managed"] = managed
    res["byteDifferences"] = byte_report(pub_off, prot_off, r, out)
    return res


def parity(capture: dict, off_comp: dict, sealed: dict, n_ids: int = 41) -> dict:
    """Captured env.Quote vs the quotes the book itself persisted in LedgerEvent.Quotes at the same clock."""
    checked = mism = fills = 0
    per = {}
    for row in capture["Quotes"]:
        if not row.get("Known"):
            continue
        key = "%s|%d" % (row["Symbol"], int(row["At"]))
        for src in (off_comp["quotes"], sealed["quotes"]):
            if key in src:
                checked += 1
                if jq(row["Quote"]) != src[key]:
                    mism += 1
                else:
                    per[short(row["Id"])] = per.get(short(row["Id"]), 0) + 1
    for o in capture["Opens"]:
        f = sealed["fills"].get(short(o["Id"]))
        if f is not None:
            checked += 1
            if jq(o["Quote"]) != f["Quote"]:
                mism += 1
            else:
                fills += 1
                per[short(o["Id"])] = per.get(short(o["Id"]), 0) + 1
    res = {"checked": checked, "mismatches": mism, "fillQuotesEqual": fills, "idsWithParityPoint": len(per)}
    need(mism == 0, "QUOTE_PARITY_MISMATCH:%d" % mism, 8)
    need(len(per) == n_ids and fills == n_ids, "QUOTE_PARITY_COVERAGE:%d/%d" % (len(per), fills), 8)
    return res


def load_capture(path: Path) -> dict:
    need(path.is_file() and not Path(str(path) + ".error").exists(), "CAPTURE_MISSING", 9)
    cap = json.loads(path.read_bytes(), parse_float=Decimal)
    need(cap.get("Schema") == CAPTURE_SCHEMA and cap.get("Book") == "ANNUAL_PATH_CALIBRATED", "CAPTURE_SCHEMA", 9)
    need(not cap.get("Errors"), "CAPTURE_ERRORS:" + ",".join(sorted(cap.get("Errors") or {})), 9)
    return cap


def evaluate(r: Path, cycles: list, status_path: Path) -> dict:
    """OFF rerun -> hash -> compact -> clean; ON rerun -> hash -> clean; then (1) reproduction, (2) neutrality, (3) parity."""
    status = {"schema": "mxm.e513.rerun-status.v1", "sourceCommit": SOURCE_COMMIT, "sourceRun": SOURCE_RUN,
              "wallClockKeys": sorted(WALLCLOCK_KEYS), "Orders": 0, "network": "NONE"}
    try:
        verify_tree(r / "tree")
        ids, symbols, until = cohort_scope(cycles)
        sealed = json.loads((r / "sealed-compact.json").read_bytes())
        off = run_book(r, r / "tree" / AMB_DLL, r / "out-off", None)
        need(off[0] == 0, "RERUN_OFF_EXIT_%d" % off[0], 6)
        off_comp = compact_events(r / "root" / find_events(off[2]), ids, symbols, until)
        status["reproduction"] = reproduction(off[1], off[2], off_comp, sealed, cycles, r)
        remove_new(r / "root", off[2])
        shutil.rmtree(r / "out-off")
        cap_path = r / "capture.json"
        on = run_book(r, r / "on" / AMB_DLL, r / "out-on", cap_path)
        remove_new(r / "root", on[2])
        shutil.rmtree(r / "out-on")
        status["neutrality"] = neutrality(off, on)
        need(status["neutrality"]["identical"], "HOOK_NOT_NEUTRAL:%d" % status["neutrality"]["differingCount"], 7)
        cap = load_capture(cap_path)
        status["parity"] = parity(cap, off_comp, sealed)
        status["capture"] = {"opens": len(cap["Opens"]), "closes": len(cap["Closes"]), "quotes": len(cap["Quotes"]),
                             "unfinished": cap["Unfinished"], "targetAllowedKeys": cap["TargetAllowedKeys"]}
        status["status"] = "OK"
        return {"capture": cap, "sealed": sealed}
    except Stop as s:
        status.update(status="FAILED_CLOSED", code=s.code, reason=s.reason)
        raise
    finally:
        status_path.parent.mkdir(parents=True, exist_ok=True)
        status_path.write_text(json.dumps(status, indent=1, sort_keys=True, default=str) + "\n", encoding="utf-8")
