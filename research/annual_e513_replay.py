"""annual_e513_replay: QUANT pre-registered E513 native replay on the custodied annual inputs.

Profile `annual_e513_replay` of .github/workflows/mxm-custody-evaluation-and-research.yml (DIRECTOR option A).

Stages
- prepare  (protected step, has the custody key, NO evaluation): reuse
  research.mxm_wave2_custody_eval.prepare_annual to decrypt the annual cache into the private
  $RUNNER_TEMP work dir, then assemble the exact consumer inputs bound by
  030ae7d0:evidence/annual-donor-consolidation/input-binding.json and verify all 8 AssembledFiles
  sha256 against the pinned values below. Any mismatch fails closed BEFORE any evaluation.
- evaluate (isolated step: unshare --net, env -i, no key, no token): re-verify the 8 hashes, run QUANT's
  harness (research/E513Replay, built against research/AnnualMonetaryBook + src/Mxm.Core) with the pre-registered arms, write ONLY the results
  table + summary into the upload dir, private per-ID ledgers into work/private-ledgers (sealed by the
  existing mxm_wave2_custody_eval seal stage). The plaintext inputs are removed in a finally block; the
  workflow additionally rm -rf's the whole private work dir with if: always().

Declared deviations (TRUTH MODE):
- prepare_annual alone does not materialize two of the 8 bound files: the ANNUAL coverage.json (it keeps the
  61-day prefix coverage, sha bdda54da...) and cycle-bank.json (the reference bank, not part of the cache).
  This module therefore (a) taps the month coverage rows that prepare_annual already decrypts and verifies
  (same bounded_restore call, no second decryption) and concatenates them exactly like
  owner_annual_prepared_monetary_cache.assemble (prefix rows + months in order, bounded_exact_json.write), and
  (b) reads reference-complete-cycles.json from the plaintext git evidence at ReferenceCommit
  db2cdaa1 (same source as owner_annual_native_joint_allocation.prepare). Both are then held to the pinned
  binding hashes; nothing is trusted without the hash match.
- The extractor (research/e513_extract.py) builds e513-replay-input.json inside the isolated step from the public evidence,
  the sealed fills (G2) and the READ-ONLY capture of a deterministic rerun of AnnualMonetaryBook@970d6477 (G1, G3;
  research/e513_rerun.py + research/E513Capture). Exit codes: 3 STOP, 4 INVALID, 5 BLOCKED, 6 RERUN_NOT_REPRODUCED,
  7 HOOK_NOT_NEUTRAL, 8 QUOTE_PARITY_FAILED, 9 CAPTURE_INCOMPLETE.
- QUANT pre-registration section 8.2 says the replay runs locally without GitHub Actions. Running it in this
  custody job is a deviation that QUANT must log; it is not rewritten here.

Zero orders, zero broker calls, zero LIVE/DEMO/cTrader Cloud. EconomicQualification is always False.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import os
import shutil
import subprocess
import sys
from pathlib import Path

PROFILE = "annual_e513_replay"

# ---------------------------------------------------------------- pinned binding (fail-closed)
BINDING_COMMIT = "030ae7d002fbcce72d7acf1923bf9ec065624903"
BINDING_PATH = "evidence/annual-donor-consolidation/input-binding.json"
BINDING_SHA256 = "4f82585d554ee137f1cbd81853470e13fd367bf0da26442254e2c7af6d4a1d89"
BINDING_COPY = Path("ops/annual-e513-replay/input-binding.030ae7d0.json")  # committed byte-exact copy
EXPECTED_FILES = {
    "annual-ticks.bin.gz": "58be284042a78db9e50692d40fce862b8616b45532b7cb76550b5e6c9d40d306",
    "m15.json": "10729a56343547b663a6cc5a1564a66e593002f4794bb53fa1431146bf765cdc",
    "terms.json": "737eaea2f5c4b2d4a8a3e0ca0368d9ae796001f1c1d0ef6c9b8684592d490661",
    "currency-graph.json": "2e91dff05dd97ee5be03ac03b31cf17489f81343546a4962b712df925e103652",
    "cycle-bank.json": "8e4e6efd10214f0f421de6bdd03dc3889e59e3e9a639dc3579b57459a693acef",
    "frozen.json": "b69d72d5e54745a58e7e6fd44c0a9007174f53972038b6384d8ab331b85e1178",
    "h1/source.json": "9fdf6f26e25810630f3d078ec4c92453cb6b4f31d1543056158ba4e4c8f4f6b9",
    "coverage.json": "9a0afd891405c28035f3bb0fc6c13a952daa76d6dd75cc3c822e269f9054e567",
}
ANNUAL_CACHE_COMMIT = "422c9c529725a32575818be5ab4d5ba851a030e4"
ANNUAL_CACHE_RUN = "49406077996"
PREFIX_COVERAGE_SHA256 = "bdda54daa46f97911b0f157ac5fa718fe03055f4681675662e2c876733e02a2a"
REFERENCE_COMMIT = "db2cdaa123a913c2fe0c3eb892513fb44c245ab1"
REFERENCE_PREFIX = "evidence/complete-cycle-joint-capital"
REFERENCE_FILE = "reference-complete-cycles.json"
ANNUAL_FROM_MS = 1_727_740_800_000   # 2024-10-01T00:00:00Z
ANNUAL_UNTIL_MS = 1_759_276_800_000  # 2025-10-01T00:00:00Z (exclusive) -> zero OOS by registration

# ---------------------------------------------------------------- QUANT pre-registration v2 (copied, not reinterpreted)
# v7 (A6) is the version in force (v1 b59848f2 -> v2 f8281a2d -> v3 684c8af5 -> v4 a699fcbd -> v5 21e92af7 (A4: rerun-hook
# operand source, 21-byte ticks) -> v6 8686c355 (A5: global-protection mark, manifest 4e6d4193, DIRECTOR semantic M1 rule) -> v7 bc60b908 (A6: SellFeePerUnit
# on sell executions, manifest 2e045acc);
# every earlier version is an unchanged prefix).
PREREG_PATH = Path("ops/annual-e513-replay/quant-e513-replay-prereg.md")
PREREG_SHA256 = "bc60b908010635e67ef58bf9b2b1d6ad6b8522a5836024b71b72a60947313e12"
PREREG_HISTORY = {"v1": "b59848f2bb30700ad21b29001968a7ab283bae4a99d55c7fb8bd7700333d3f4e",
                  "v2": "f8281a2d038e599c809368085b84ac254afc6f06f744eac090468ddbf8581ff4",
                  "v3": "684c8af51965daa7bf3aba00bfdcfb9b107a9240f412385b3114229eddc0b42a",
                  "v4": "a699fcbd3c470cbbcb6527f3e77baec062a6497f58d64fbe0df8aa3d3e38b8b1",
                  "v5": "21e92af756d6432a77289580385575a7f06577ccac48b37ece24379efcdab05b",
                  "v6": "8686c3556fccb090197aa51f030ab6975863859fcc7b7c0c6cd5793cbae98365",
                  "v7": PREREG_SHA256}
POPULATION = {
    "arm": "ANNUAL_PATH_CALIBRATED",
    "sourceRun": "49748176630",
    "feedbackBlob": "12d6725dead5caa9aee1235d9c1afd39e7be5eb3",
    "closuresBlob": "ac4479dc20cbe76891afcdf9b7863d3f9555863a",
    "cohort": "OpenedAt < 2024-10-16T00:00:00Z",
    "n": 41,
    "groups": {"G_UNK": 18, "G_ECO": 6, "G_TGT": 16, "G_PROT": 1},
    "gUnkFx": ["P19951", "P20296", "P20365", "P22188"],
    "gProt": ["P20507"],
}
ARMS = (
    {"id": "MANAGED", "role": "REPRODUCTION_CONTROL", "prereg": "s6 control de reproducere + s7",
     "definition": "traiectoria gestionata recalculata; trebuie sa reproduca feedback-ul: BRUT 17.025785, costuri 9.758737, swap 0, NET 7.267048 (toleranta 1e-6 EUR)"},
    {"id": "SCENARIO", "role": "PRIMARY", "prereg": "s2-s5",
     "definition": "de la fill-ul real (acelasi pret, aceleasi Units, aceiasi termeni): iesire la STOP initial (precedenta nefavorabila in aceeasi bara), TARGET initial (doar daca e permisa economic, JointPathOpportunity.PathDistribution L107-109) sau TERMINAL la AuthorityEnd (1 h); semantica NativeJointPathOpportunity.Resolve@970d6477 L35-64 pe date reale; gestiunea realizata dezactivata; protectiile globale DD active"},
    {"id": "PRODUCTION_LIKE", "role": "SECONDARY_DESCRIPTIVE", "prereg": "s10 (A1), s12 (A3)",
     "label": "limită inferioară de fidelitate, nu replică CleanSlate",
     "definition": "HOLD pe sursa necunoscuta/stale/FX lipsa (ultima cotatie valida), inchiderea economica la ceas dezactivata, STOP_LOSS CleanSlate, fara iesire pe tinta, HORIZON_EXIT la 1 bara H1, gestiune activa Wave2AntiChurnConfig cu aproximarile declarate in s10.3, FLOOR_GUARD activ; nu intra in criteriul H0"},
)
DECISION = {
    "primaryMetric": "sum(Delta) on G_UNK U G_ECO (n=24), Delta_i = NET_i(SCENARIO) - NET_i(MANAGED)",
    "R_denominator_eur": "59.371967",
    "R_threshold_sum_eur": "29.685984",
    "bootstrap": {"resamples": 10000, "seed": 513, "interval": "percentile 95%", "clusterSensitivity": "RequestedAt (31 clusters)"},
    "placebo": ["P20661", "P20876", "P21010", "P21277", "P21672", "P21998"],
    "placeboTolerance": {"perCycleEur": "0.01", "sumEur": "0.05"},
    "reconciliationToleranceEur": "1e-6",
    "noKillVerdict": True,
    "intrabarAmbiguity": "stop-first primary + target-first sensitivity: count, IDs, sum(Delta), R (harness block intrabarAmbiguity)",
    "rollover": "SwapTimeUtcMinute from terms.json (extractor); SWAP_UNRESOLVED IDs; sum(Delta)/R with and without (harness block rollover)",
}

# ---------------------------------------------------------------- vendored QUANT harness (unchanged files)
# Source: /workspace/mxm-work/mqr75-e513/replay/ (MANIFEST.sha256 below; 7 files; --selftest 69/69).
# Outside research/AnnualMonetaryBook on purpose: AnnualMonetaryBook.csproj uses default **/*.cs globbing.
HARNESS_DIR = Path("research/E513Replay")
HARNESS_CSPROJ = HARNESS_DIR / "E513Replay.csproj"
HARNESS_MANIFEST = HARNESS_DIR / "MANIFEST.sha256"
HARNESS_MANIFEST_SHA256 = "2e045accb8a9488b3d580862e059efc87ba8e95f999a5511f7dd44a9603dd87b"
HARNESS_FILES = ("E513Replay.csproj", "build.sh", "Program.cs", "Engine.cs", "Analysis.cs", "SelfTest.cs", "README.md")
HARNESS_PUBLISH = HARNESS_DIR / "publish"
HARNESS_DLL = HARNESS_PUBLISH / "Mxm.Replay.dll"
RESULT_DIR = "e513-results"
RESULT_FILES = ("e513-replay-result.json",)
# Result content guard: required harness blocks (A3 + A5) and input-structure keys that must never appear in an upload.
RESULT_REQUIRED_BLOCKS = ("intrabarAmbiguity", "rollover", "provenance", "globalProtection", "sellFeeInput", "perId")
RESULT_PER_ID_REQUIRED = ("globalProtectionWouldClose",)
RESULT_FORBIDDEN_KEYS = frozenset({"Quotes", "EntryQuote", "M15", "H1", "Cycles", "ManagedFragments", "Ticks",
                                   "GlobalProtectionEvents", "Bid", "Ask", "EurCredit", "EurDebit"})


def check_result_body(body) -> str | None:
    """None if the harness result may be uploaded; otherwise the rejection reason."""
    if not isinstance(body, dict):
        return "RESULT_NOT_OBJECT"
    for block in RESULT_REQUIRED_BLOCKS:
        if block not in body:
            return "RESULT_BLOCK_MISSING:" + block
    if not isinstance(body["perId"], list) or any(not isinstance(r, dict) or any(k not in r for k in RESULT_PER_ID_REQUIRED)
                                                  for r in body["perId"]):
        return "RESULT_PER_ID_FIELD_MISSING"
    stack = [body]
    while stack:
        v = stack.pop()
        if isinstance(v, dict):
            bad = RESULT_FORBIDDEN_KEYS.intersection(v)
            if bad:
                return "RESULT_FORBIDDEN_KEY:" + sorted(bad)[0]
            stack.extend(v.values())
        elif isinstance(v, list):
            stack.extend(v)
    return None
RESULT_MAX_BYTES = 8 * 1024 * 1024
EXTRACTOR_STATUS = "e513-extractor-status.json"
RERUN_STATUS = "e513-rerun-status.json"
UPLOAD_ALLOWLIST = ("e513-status.json", "e513-receipt.json", EXTRACTOR_STATUS, RERUN_STATUS, RESULT_DIR + "/e513-replay-result.json")
REPLAY_INPUT = "e513-replay-input.json"

PLAIN_SUBDIRS = ("plain", "e513-inputs", "e513-month-coverage", "shared-restored", "prefix-restored", "e513-evidence",
                 "e513-reference")
PLAIN_FILES = (REPLAY_INPUT,)


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def write_json(path: Path, value) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, indent=2, sort_keys=True) + "\n", encoding="utf-8")


def fail(code: str, out: Path | None = None) -> None:
    if out is not None:
        write_json(out / "e513-status.json", {"profile": PROFILE, "status": "FAILED_CLOSED", "code": code,
                                               "EconomicQualification": False})
    print("MXM_E513_FAILED_CLOSED " + code, file=sys.stderr, flush=True)
    raise SystemExit("MXM_E513_" + code)


def private_dir(path: Path) -> Path:
    path.mkdir(mode=0o700, parents=True, exist_ok=True)
    os.chmod(path, 0o700)
    return path


def verify_binding_copy(repo: Path) -> dict:
    """The committed byte-exact binding copy must hash to BINDING_SHA256 and list exactly EXPECTED_FILES."""
    p = repo / BINDING_COPY
    if not p.is_file() or sha256_file(p) != BINDING_SHA256:
        fail("BINDING_COPY_SHA_MISMATCH")
    binding = json.loads(p.read_bytes())
    if binding.get("AssembledFiles") != EXPECTED_FILES:
        fail("BINDING_ASSEMBLED_FILES_MISMATCH")
    if str(binding.get("AnnualCacheCommit")) != ANNUAL_CACHE_COMMIT or str(binding.get("AnnualCacheRun")) != ANNUAL_CACHE_RUN:
        fail("BINDING_ANNUAL_CACHE_MISMATCH")
    if binding.get("ReferenceBankSha256") != EXPECTED_FILES["cycle-bank.json"]:
        fail("BINDING_REFERENCE_BANK_MISMATCH")
    return binding


def verify_inputs(inputs: Path) -> dict:
    """Exact set + sha256 of the 8 bound files. Returns {name: sha}. Fails closed on any difference."""
    present = sorted(p.relative_to(inputs).as_posix() for p in inputs.rglob("*") if p.is_file())
    if present != sorted(EXPECTED_FILES):
        fail("INPUT_SET_MISMATCH")
    got = {}
    for name, want in EXPECTED_FILES.items():
        h = sha256_file(inputs / name)
        if h != want:
            fail("INPUT_SHA_MISMATCH:" + name)
        got[name] = h
    return got


def _place(src: Path, inputs: Path, name: str) -> None:
    dst = inputs / name
    dst.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
    shutil.copyfile(src, dst)


def assemble_inputs(work: Path, repo: Path) -> dict:
    """Protected step: prepare_annual (decrypt) + exact assembly of the 8 bound files into work/e513-inputs."""
    from research import mxm_wave2_custody_eval as w2
    from research.bounded_exact_json import write as exact_write
    from research.merge_eur_scenarios import read as exact_read

    if str(w2.CACHE_RUN) != ANNUAL_CACHE_RUN:
        fail("CACHE_RUN_DRIFT")
    if (w2.ANNUAL_FROM, w2.ANNUAL_UNTIL) != (ANNUAL_FROM_MS, ANNUAL_UNTIL_MS):
        fail("ANNUAL_WINDOW_DRIFT")
    tap_dir = private_dir(work / "e513-month-coverage")
    original_restore = w2.bounded_restore

    def tapped_restore(folder, target, key, run, study, source_sha, protocol_sha):
        got = original_restore(folder, target, key, run, study, source_sha, protocol_sha)
        name = Path(target).name
        if str(run) == ANNUAL_CACHE_RUN and name.startswith("month-") and name.endswith("-restored"):
            month = name[len("month-"):-len("-restored")]
            cov = Path(target) / "coverage.json"
            if month not in w2.CACHE_MONTHS or not cov.is_file() or got.get("coverage.json") != sha256_file(cov):
                fail("MONTH_COVERAGE_TAP:" + month)
            shutil.copyfile(cov, tap_dir / (month + ".json"))
        return got

    w2.bounded_restore = tapped_restore
    try:
        prov = w2.prepare_annual(work, repo)
    finally:
        w2.bounded_restore = original_restore
    plain = work / "plain"
    inputs = private_dir(work / "e513-inputs")
    _place(plain / "annual-ticks.bin.gz", inputs, "annual-ticks.bin.gz")
    for n in ("m15.json", "terms.json", "currency-graph.json", "frozen.json", "h1/source.json"):
        _place(plain / "shared" / n, inputs, n)
    # coverage.json: prefix rows + month rows in CACHE_MONTHS order (owner_annual_prepared_monetary_cache.assemble).
    prefix_cov = plain / "coverage.json"
    if not prefix_cov.is_file() or sha256_file(prefix_cov) != PREFIX_COVERAGE_SHA256:
        fail("PREFIX_COVERAGE_SHA_MISMATCH")
    coverage = exact_read(prefix_cov)
    for month in w2.CACHE_MONTHS:
        mp = tap_dir / (month + ".json")
        if not mp.is_file():
            fail("MONTH_COVERAGE_MISSING:" + month)
        coverage.extend(exact_read(mp))
    exact_write(inputs / "coverage.json", coverage)
    del coverage
    shutil.rmtree(tap_dir)
    # cycle-bank.json: plaintext reference bank from git evidence (not part of the cache).
    ref = w2.ensure_commit(repo, REFERENCE_COMMIT)
    refdir = work / "e513-reference"
    w2.export_tree(repo, ref, REFERENCE_PREFIX, refdir)
    _place(refdir / REFERENCE_FILE, inputs, "cycle-bank.json")
    shutil.rmtree(refdir)
    got = verify_inputs(inputs)
    receipt = {"profile": PROFILE, "status": "INPUTS_VERIFIED", "bindingCommit": BINDING_COMMIT,
               "bindingSha256": BINDING_SHA256, "files": got, "match": "MATCH",
               "cacheBranches": prov.get("branches", {}), "referenceCommit": REFERENCE_COMMIT,
               "window": ["2024-10-01T00:00:00Z", "2025-10-01T00:00:00Z"]}
    write_json(work / "e513-prepare-receipt.json", receipt)
    return receipt


def scrub_rerun() -> None:
    from research import e513_rerun
    shutil.rmtree(e513_rerun.rerun_dir(), ignore_errors=True)


def evidence_cycles(repo: Path, work: Path) -> list:
    from research import e513_extract
    try:
        ev = e513_extract.read_evidence(repo, work / "e513-evidence")
        cycles, _ = e513_extract.build_cohort(ev)
    except e513_extract.Stop as exc:
        print("MXM_E513_FAILED_CLOSED " + exc.reason, file=sys.stderr, flush=True)
        raise SystemExit(exc.code)
    return cycles


def scrub_plaintext(work: Path) -> None:
    for sub in PLAIN_SUBDIRS:
        p = work / sub
        if p.exists():
            shutil.rmtree(p, ignore_errors=True)
    for name in PLAIN_FILES:
        p = work / name
        if p.exists():
            p.unlink()


def verify_harness(repo: Path) -> None:
    m = repo / HARNESS_MANIFEST
    if not m.is_file() or sha256_file(m) != HARNESS_MANIFEST_SHA256:
        fail("HARNESS_MANIFEST_SHA_MISMATCH")
    listed = {}
    for line in m.read_text(encoding="utf-8").splitlines():
        if line.strip():
            h, name = line.split(None, 1)
            listed[name.strip().lstrip("*")] = h
    if sorted(listed) != sorted(HARNESS_FILES):
        fail("HARNESS_MANIFEST_FILE_SET")
    for name, h in listed.items():
        p = repo / HARNESS_DIR / name
        if not p.is_file() or sha256_file(p) != h:
            fail("HARNESS_FILE_SHA_MISMATCH:" + name)


def verify_prereg(repo: Path) -> None:
    p = repo / PREREG_PATH
    if not p.is_file() or sha256_file(p) != PREREG_SHA256:
        fail("PREREG_SHA_MISMATCH")


def check_out_dir(work: Path, out: Path) -> None:
    w, o = work.resolve(), out.resolve()
    if o == w or w in o.parents or o in w.parents:
        fail("OUT_DIR_OVERLAPS_PRIVATE_WORK")


def evaluate(work: Path, out: Path, repo: Path) -> int:
    out.mkdir(parents=True, exist_ok=True)
    check_out_dir(work, out)
    for k in ("GH_TOKEN", "GITHUB_TOKEN", "R3_CUSTODY_PRIVATE_KEY_PEM"):
        if os.environ.get(k):
            fail("EVALUATE_NOT_OFFLINE", out)
    try:
        verify_binding_copy(repo)
        verify_harness(repo)
        verify_prereg(repo)
        got = verify_inputs(work / "e513-inputs")
        dll = repo / HARNESS_DLL
        if not dll.is_file():
            fail("HARNESS_NOT_BUILT", out)
        # 1. in-custody extractor -> work/e513-replay-input.json (private). 3 STOP / 4 INVALID / 5 BLOCKED.
        from research import e513_extract, e513_rerun
        # 0. in-custody rerun (OFF pristine / ON capture hook): reproduction 6, neutrality 7, parity 8, capture 9.
        cycles = evidence_cycles(repo, work)
        try:
            rerun = e513_rerun.evaluate(e513_rerun.rerun_dir(), cycles, out / RERUN_STATUS)
        except e513_extract.Stop as exc:
            write_json(out / "e513-status.json", {"profile": PROFILE, "status": "FAILED_CLOSED", "stage": "RERUN",
                                                  "exitCode": exc.code, "reason": exc.reason, "EconomicQualification": False})
            raise SystemExit(exc.code)
        rc = e513_extract.extract(repo, work / "e513-inputs", work / "e513-evidence", work / REPLAY_INPUT,
                                  out / EXTRACTOR_STATUS, rerun=rerun)
        del rerun
        if rc != 0:
            write_json(out / "e513-status.json", {"profile": PROFILE, "status": "FAILED_CLOSED", "stage": "EXTRACT",
                                                  "exitCode": rc, "EconomicQualification": False})
            raise SystemExit(rc)
        # 2. QUANT harness (unchanged) on the verified inputs + replay input.
        results = out / RESULT_DIR
        results.mkdir(parents=True, exist_ok=True)
        env = {"PATH": os.environ.get("PATH", ""), "DOTNET_ROOT": os.environ.get("DOTNET_ROOT", ""),
               "HOME": os.environ.get("TMPDIR", "/tmp"), "DOTNET_CLI_HOME": os.environ.get("TMPDIR", "/tmp"),
               "TMPDIR": os.environ.get("TMPDIR", "/tmp"), "DOTNET_CLI_TELEMETRY_OPTOUT": "1", "DOTNET_NOLOGO": "1"}
        cmd = ["dotnet", str(dll), "--run", "--inputs", str(work / "e513-inputs"), "--binding", str(repo / BINDING_COPY),
               "--replay-input", str(work / REPLAY_INPUT), "--out", str(results),
               "--prereg", str(repo / PREREG_PATH), "--manifest", str(repo / HARNESS_MANIFEST)]
        # Harness stdout/stderr are not echoed to the job log; only the exit code is reported.
        proc = subprocess.run(cmd, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, env=env, cwd=str(repo))
        if proc.returncode != 0:
            write_json(out / "e513-status.json", {"profile": PROFILE, "status": "FAILED_CLOSED", "stage": "HARNESS",
                                                  "exitCode": proc.returncode, "EconomicQualification": False})
            raise SystemExit(proc.returncode)
        names = sorted(p.name for p in results.iterdir())
        if names != sorted(RESULT_FILES):
            fail("RESULT_SET_NOT_ALLOWLISTED", out)
        input_hashes = set(EXPECTED_FILES.values())
        for n in RESULT_FILES:
            p = results / n
            if p.stat().st_size > RESULT_MAX_BYTES or sha256_file(p) in input_hashes:
                fail("RESULT_FILE_REJECTED:" + n, out)
            why = check_result_body(json.loads(p.read_bytes()))
            if why:
                fail(why, out)
        write_json(out / "e513-receipt.json", {
            "profile": PROFILE, "ExecutionMode": "CUSTODY_EVAL", "CustodyDecrypted": True,
            "EconomicQualification": False, "Orders": 0, "BrokerRequests": 0, "network": "NONE",
            "preregSha256": PREREG_SHA256, "harnessManifestSha256": HARNESS_MANIFEST_SHA256,
            "arms": [a["id"] for a in ARMS], "productionLikeLabel": ARMS[2]["label"], "population": POPULATION,
            "decision": DECISION, "bindingCommit": BINDING_COMMIT, "bindingSha256": BINDING_SHA256,
            "inputs": got, "inputsMatch": "MATCH", "results": {n: sha256_file(results / n) for n in RESULT_FILES}})
        return 0
    finally:
        scrub_plaintext(work)
        scrub_rerun()


def build(repo: Path) -> None:
    """Build the vendored harness before network isolation (no data, no key needed)."""
    plan_check(repo)
    verify_harness(repo)
    subprocess.run(["bash", str(repo / HARNESS_DIR / "build.sh"), str(repo), str(repo / HARNESS_PUBLISH)], check=True)
    subprocess.run(["dotnet", str(repo / HARNESS_DLL), "--selftest"], check=True, stdout=subprocess.DEVNULL)
    if not (repo / HARNESS_DLL).is_file():
        fail("HARNESS_BUILD_OUTPUT_MISSING")
    # Rerun trees (970d6477 OFF pristine + ON capture hook); the checkout exists only in the custody job.
    from research import e513_extract, e513_rerun
    ws = Path(os.environ.get("GITHUB_WORKSPACE", str(repo))) / e513_rerun.WORKSPACE_TREE
    if ws.is_dir() or os.environ.get("GITHUB_ACTIONS") == "true":
        try:
            info = e513_rerun.build(repo)
        except e513_extract.Stop as exc:
            print("MXM_E513_FAILED_CLOSED " + exc.reason, file=sys.stderr, flush=True)
            raise SystemExit(exc.code)
        print("MXM_E513_RERUN_BUILT self-checks neutral: %d" % len(info["selfChecks"]))


def plan_check(repo: Path) -> None:
    """Technical-job preflight (before any decryption): pinned binding copy + vendored harness must exist."""
    verify_binding_copy(repo)
    verify_harness(repo)
    verify_prereg(repo)
    from research import e513_extract
    try:
        e513_extract.load_pin(repo)
    except e513_extract.Stop as exc:
        fail(exc.reason)
    if e513_extract.EXTRACTOR_GATES_OPEN:
        fail("EXTRACTOR_GATES_OPEN:G1_EX_ANTE_OPERANDS,G2_REAL_FILL_ENTRY,G3_EUR_QUOTE_OPERANDS")
    sys.path.insert(0, str(repo / "research" / "E513Capture"))
    import apply_capture
    if apply_capture._sha((repo / "research" / "E513Capture" / "E513Capture.cs.in").read_bytes()) != apply_capture.TEMPLATE_SHA256:
        fail("CAPTURE_TEMPLATE_SHA_MISMATCH")


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(prog="research.annual_e513_replay")
    ap.add_argument("stage", choices=["plan-check", "build", "prepare", "evaluate", "describe"])
    ap.add_argument("--work", type=Path)
    ap.add_argument("--out", type=Path)
    ap.add_argument("--repo", type=Path, default=Path.cwd())
    a = ap.parse_args(argv)
    repo = a.repo.resolve()
    if a.stage == "describe":
        print(json.dumps({"profile": PROFILE, "bindingSha256": BINDING_SHA256, "expectedFiles": EXPECTED_FILES,
                          "preregSha256": PREREG_SHA256, "arms": [a2["id"] for a2 in ARMS]}, indent=1))
        return 0
    if a.stage == "plan-check":
        plan_check(repo)
        print("MXM_E513_PLAN_CHECK_PASS")
        return 0
    if a.stage == "build":
        build(repo)
        return 0
    if a.work is None:
        fail("WORK_REQUIRED")
    work = private_dir(a.work)
    if a.stage == "prepare":
        verify_binding_copy(repo)
        try:
            assemble_inputs(work, repo)
            from research import e513_extract
            from research import mxm_wave2_custody_eval as w2
            token = os.environ.get("GH_TOKEN", "")
            if not token:
                fail("PREPARE_GH_TOKEN_MISSING")
            try:
                e513_extract.fetch_evidence(repo, work / "e513-evidence", lambda path: w2.gh_api(path, token))
            except e513_extract.Stop as exc:
                print("MXM_E513_FAILED_CLOSED " + exc.reason, file=sys.stderr, flush=True)
                raise SystemExit(3)
            # G2 (sealed events, selected file) + donor-consolidation inputs for the in-custody rerun.
            from research import e513_rerun
            try:
                info = e513_rerun.prepare(repo, evidence_cycles(repo, work))
            except e513_extract.Stop as exc:
                print("MXM_E513_FAILED_CLOSED " + exc.reason, file=sys.stderr, flush=True)
                raise SystemExit(exc.code)
            write_json(work / "e513-rerun-prepare-receipt.json", info)
        except BaseException:
            scrub_plaintext(work)
            scrub_rerun()
            raise
        print("MXM_E513_INPUTS_VERIFIED")  # hashes only in the receipt; no plaintext, no paths of data
        return 0
    if a.out is None:
        fail("OUT_REQUIRED")
    return evaluate(work, a.out, repo)


if __name__ == "__main__":
    sys.exit(main())
