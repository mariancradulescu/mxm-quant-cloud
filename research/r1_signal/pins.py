"""Spec 1.2 / 2.3: fixed plan, pinned inputs (verified BEFORE decryption) and the pin negative control."""
from __future__ import annotations

import hashlib
import json
from pathlib import Path

from research import r0_feasibility_aggregates as R0
from research.r1_signal import constants as K
from research.r1_signal.errors import fail, internal

BRANCH_PINS = dict(R0.EVIDENCE_BRANCH_PINS)              # S1 (13 tick symbols), same custody source as #1310
SUPPLEMENTAL_PINS = {rid: R0.SUPPLEMENTAL_PINS[rid] for rid in K.SUPPLEMENTAL_RUN_IDS}   # S2-S4
S5_PINS = dict(K.S5_PINS)                                # S5: warm-up lookback only
ALLOWED_OPT_INS = frozenset({"expDevWarmupPrefixEnabled"})


def expected_plan() -> dict:
    return {"profile": K.PROFILE, "engine": "clean_slate_mhtsr", "window": "annual_2024_2025",
            "economicQualification": False, "supplementalDevCollectionRunIds": list(K.SUPPLEMENTAL_RUN_IDS),
            "expDevWarmupPrefixEnabled": True, "warmupPrefixDevCollectionRunIds": list(K.S5_RUN_IDS)}


def _all_strings(v):
    if isinstance(v, dict):
        for k, x in v.items():
            yield str(k)
            yield from _all_strings(x)
    elif isinstance(v, (list, tuple)):
        for x in v:
            yield from _all_strings(x)
    else:
        yield str(v)


def check_plan(plan: dict) -> None:
    """Exit 12: the OOS run anywhere in the plan, an excluded run, or any deviation from the fixed universe."""
    if not isinstance(plan, dict):
        fail("MXM_R1_PLAN_INVALID", 12)
    for s in _all_strings(plan):
        if K.OOS_RUN_ID in s:
            fail("MXM_R1_OOS_RUN_FORBIDDEN", 12)
    for s in _all_strings(plan):
        if any(x in s for x in K.EXCLUDED_RUN_IDS):
            fail("MXM_R1_PLAN_EXCLUDED_RUN", 12)
    if plan.get("r1Wave", "W0") not in K.WAVE_INPUTS:
        fail("MXM_R1_PLAN_WAVE_INVALID", 12)
    for k, v in expected_plan().items():
        if plan.get(k) != v:
            fail("MXM_R1_PLAN_UNIVERSE_NOT_FIXED", 12, k)
    for k, v in plan.items():
        if (k.startswith("exp") or k.startswith("remediation")) and k not in ALLOWED_OPT_INS and v:
            fail("MXM_R1_PLAN_OPT_IN_FORBIDDEN", 12, k)


def verify_pins(branch_heads: dict, artifacts: dict, branch_pins=None, supp_pins=None, s5_pins=None) -> dict:
    """Pure check of fetched GitHub metadata against the pins (exit 11). artifacts: run id -> [{id,name,digest,expired}]."""
    branch_pins = BRANCH_PINS if branch_pins is None else branch_pins
    supp_pins = SUPPLEMENTAL_PINS if supp_pins is None else supp_pins
    s5_pins = S5_PINS if s5_pins is None else s5_pins
    for br, sha in branch_pins.items():
        if branch_heads.get(br) != sha:
            fail("MXM_R1_PIN_MISMATCH", 11, "branch")
    out = {"S1": {"branches": dict(branch_pins)}, "S2S4": {}, "S5": {}}
    for layer, pins in (("S2S4", supp_pins), ("S5", s5_pins)):
        for rid, (aid, digest) in pins.items():
            if rid == K.OOS_RUN_ID:
                fail("MXM_R1_OOS_RUN_FORBIDDEN", 12)
            arts = [a for a in artifacts.get(rid, []) if a.get("name") == K.COLLECTION_ARTIFACT_NAME and not a.get("expired")]
            if len(arts) != 1 or int(arts[0].get("id", -1)) != aid or str(arts[0].get("digest", "")) != "sha256:" + digest:
                fail("MXM_R1_PIN_MISMATCH", 11, layer + ":" + rid)
            out[layer][rid] = {"artifactId": aid, "digest": digest}
    return out


def negative_control(branch_heads: dict, artifacts: dict) -> str:
    """The pin check MUST reject a tampered S2-S4 digest, a tampered S5 digest, an unpinned run and a moved branch."""
    def tamper(p):
        rid = next(iter(p))
        aid, dg = p[rid]
        return {**p, rid: (aid, ("0" if dg[0] != "0" else "1") + dg[1:])}
    br0 = next(iter(BRANCH_PINS))
    cases = ({"supp_pins": tamper(SUPPLEMENTAL_PINS)}, {"s5_pins": tamper(S5_PINS)},
             {"supp_pins": {**SUPPLEMENTAL_PINS, "1": (1, "0" * 64)}},
             {"branch_pins": {**BRANCH_PINS, br0: "0" * 40}})
    for kwargs in cases:
        try:
            verify_pins(branch_heads, artifacts, **kwargs)
        except SystemExit:
            continue
        fail("MXM_R1_PIN_NEGATIVE_CONTROL_FAILED", 11)
    return "PASSED"


def fetch_pin_metadata(token: str, repo: str) -> tuple[dict, dict]:
    from research.mxm_wave2_custody_eval import gh_api
    heads = {}
    for br in BRANCH_PINS:
        _, _, body = gh_api("/repos/%s/git/ref/heads/%s" % (repo, br), token)
        heads[br] = json.loads(body)["object"]["sha"]
    arts = {}
    for rid in list(SUPPLEMENTAL_PINS) + list(S5_PINS):
        _, _, body = gh_api("/repos/%s/actions/runs/%s/artifacts?per_page=100" % (repo, rid), token)
        arts[rid] = json.loads(body).get("artifacts", [])
    return heads, arts


def sha256_file(p: Path) -> str:
    h = hashlib.sha256()
    with open(p, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def layer_of(rel: str) -> str:
    if rel.startswith("warmup-prefix/") or rel == "warmup-prefix-manifest.json":
        return "S5"
    if rel.startswith("supplemental/") or rel == "supplemental-manifest.json":
        return "S2S4"
    return "S1"


def verify_restored_inputs(work: Path) -> dict:
    """Every restored file listed in prepare-provenance must still hash to its recorded sha (exit 11).
    Returns per-layer digests (sha256 over sorted 'path sha' lines); no per-file shas are published."""
    work = Path(work)
    prov_p = work / "prepare-provenance.json"
    if not prov_p.is_file():
        internal("restore:provenance")       # our prepare output absent: internal, not 'data missing'
    files = json.loads(prov_p.read_text(encoding="utf-8")).get("files") or {}
    if not files:
        internal("restore:empty")
    plain = work / "plain"
    lines = {"S1": [], "S2S4": [], "S5": []}
    for rel in sorted(files):
        p = plain / rel
        if not p.is_file():
            internal("restore:file")             # our restore did not produce the file: internal error
        if sha256_file(p) != files[rel]:
            fail("MXM_R1_INPUT_SHA_MISMATCH", 11)   # evidence from the bytes themselves
        lines[layer_of(rel)].append(rel + " " + files[rel])
    wp = plain / "warmup-prefix"
    if wp.is_dir():
        for p in sorted(wp.rglob("*")):
            rel = p.relative_to(plain).as_posix()
            if p.is_file() and rel not in files:
                lines["S5"].append(rel + " " + sha256_file(p))
    return {k: {"files": len(v), "filesDigest": hashlib.sha256("\n".join(v).encode()).hexdigest()} for k, v in lines.items()}
