#!/usr/bin/env python3
"""MXM roster comparison (DIRECTOR ask-easj6u): compare the 5339-symbol reference inventory (artifact 13375915680,
sealed-source: receipt.public.json + source.envelope.json) with the D0 roster of run 53024855816 (artifact
18353278704, mxm-broker-readonly-collection-incomplete: sealed/symbol_universe.json.sealed, rosterCount 5345).

Runs ONLY inside the protected custody environment (mxm-r3-custody-v1) on main, with the already installed
R3_CUSTODY_PRIVATE_KEY_PEM (same custody path as D3b_decrypt_existing). Plaintext lives in memory only.

Publishes in clear, allowlist-only:
  * public/universe_reference_roster.json  - schema mxm.broker.universe-reference-roster.v1 (symbolIds consumed by
    research.mxm_universe_collect.load_reference_roster) + symbols[{symbolId, symbolName, category}]
  * public/universe_roster_delta.json      - per-symbol ADDED_SINCE_REFERENCE / REMOVED_SINCE_REFERENCE with id, name,
    category, plus counts
No account field, no price, no contract terms. Fail closed: any error removes every clear file.
"""
from __future__ import annotations

import argparse
import hashlib
import io
import json
import os
import re
import sys
import zipfile
from pathlib import Path

from research import mxm_universe_collect as u
from research.mxm_public_contract_terms import EXPECTED_RECIPIENT, refuse_sealed_keys, PublicTermsLeak

REFERENCE_ARTIFACT_ID = "13375915680"
REFERENCE_RUN_ID = "41939175379"
REFERENCE_ZIP_SHA256 = "f06e03bb5c4c41c824742c0c778e7530a5ec298df030158ac055cc03b2de8b45"
REFERENCE_CIPHERTEXT_SHA256 = "3609973af1f6af996d9724742df64f27cbf1ea27821ad2bafcd27ccd93c94992"
D0_ARTIFACT_ID = "18353278704"
D0_RUN_ID = "53024855816"
D0_ZIP_SHA256 = "4a1426080b4bbfcfad97972b5a861c6a0ee0d21bf40632738dd8745eeef3a135"
D0_PLAIN_SHA256 = "fe9716749c66d6e71ebcab098e9930b43276cb95c4d33656804fe0dc3c8227c1"
NAMESPACE = "MXM_NEW_PEPPERSTONE_READ_ONLY_SOURCE"
REFERENCE_SCHEMA_SRC = "mxm-full-account-inventory-raw-v1"
DELTA_SCHEMA = "mxm.broker.universe-roster-delta.v1"
PUBLIC_REFERENCE_FILE = "public/universe_reference_roster.json"
PUBLIC_DELTA_FILE = "public/universe_roster_delta.json"
ADDED, REMOVED = u.RECON_ADDED, u.RECON_REMOVED


class RosterCompareFailure(Exception):
    pass


def fail(code: str):
    raise RosterCompareFailure(code)


def _sha(b: bytes) -> str:
    return hashlib.sha256(b).hexdigest()


def _open_zip(path: Path, pinned: str, code: str) -> zipfile.ZipFile:
    data = Path(path).read_bytes()
    if pinned and _sha(data) != pinned:
        fail(code)
    try:
        return zipfile.ZipFile(io.BytesIO(data))
    except zipfile.BadZipFile:
        fail("ZIP_INVALID")


def _envelope_ok(blob: bytes, run_id: str) -> dict:
    try:
        env = json.loads(blob)
    except Exception:
        fail("ENVELOPE_INVALID")
    if not isinstance(env, dict) or env.get("version") != 2 or env.get("namespace") != NAMESPACE:
        fail("ENVELOPE_DOMAIN_INVALID")
    if env.get("recipient") != EXPECTED_RECIPIENT:
        fail("ENVELOPE_RECIPIENT_MISMATCH")
    if str(env.get("workflowRunId")) != run_id:
        fail("ENVELOPE_RUN_BINDING_INVALID")
    return env


def _unseal(blob: bytes, run_id: str, key: bytes) -> bytes:
    from research.custody import unseal_new
    from research.custody_new import derive_recipient
    if not key:
        fail("CUSTODY_KEY_MISSING")
    if derive_recipient(key)[1] != EXPECTED_RECIPIENT:
        fail("INSTALLED_KEY_RECIPIENT_MISMATCH")
    try:
        return unseal_new(blob, key, run_id)
    except Exception:
        fail("DECRYPT_FAILED")


def read_reference(zip_path: Path, key: bytes, *, pin_zip: str = REFERENCE_ZIP_SHA256,
                   pin_cipher: str = REFERENCE_CIPHERTEXT_SHA256) -> list:
    """Reference inventory 13375915680: rows[{symbolId, symbolName, symbolCategoryId, ...}] -> extracted fields."""
    with _open_zip(zip_path, pin_zip, "REFERENCE_ZIP_DIGEST_MISMATCH") as z:
        names = set(z.namelist())
        if not {"receipt.public.json", "source.envelope.json"} <= names:
            fail("REFERENCE_LAYOUT_INVALID")
        receipt = json.loads(z.read("receipt.public.json"))
        blob = z.read("source.envelope.json")
    if not isinstance(receipt, dict) or receipt.get("schema") != REFERENCE_SCHEMA_SRC \
            or str(receipt.get("runId")) != REFERENCE_RUN_ID or receipt.get("complete") is not True \
            or receipt.get("fullAccountInstrumentCount") != u.INVENTORY_REFERENCE_COUNT:
        fail("REFERENCE_RECEIPT_INVALID")
    if receipt.get("sha256") != _sha(blob) or (pin_cipher and _sha(blob) != pin_cipher):
        fail("REFERENCE_CIPHERTEXT_DIGEST_MISMATCH")
    _envelope_ok(blob, REFERENCE_RUN_ID)
    bundle = json.loads(_unseal(blob, REFERENCE_RUN_ID, key))
    if not isinstance(bundle, dict) or bundle.get("schema") != REFERENCE_SCHEMA_SRC \
            or str(bundle.get("runId")) != REFERENCE_RUN_ID or not isinstance(bundle.get("rows"), list):
        fail("REFERENCE_BUNDLE_INVALID")
    out = []
    for r in bundle["rows"]:
        if not isinstance(r, dict):
            fail("REFERENCE_ROW_INVALID")
        cat = r.get("symbolCategoryId")
        out.append({"symbolId": r.get("symbolId"), "symbolName": r.get("symbolName"),
                    "category": ("CATEGORY_%d" % cat) if type(cat) is int else None})
    if len(out) != u.INVENTORY_REFERENCE_COUNT:
        fail("REFERENCE_COUNT_MISMATCH")
    return _check_roster(out, "REFERENCE")


def read_d0(zip_path: Path, key: bytes, *, pin_zip: str = D0_ZIP_SHA256, pin_plain: str = D0_PLAIN_SHA256) -> list:
    """D0 roster of run 53024855816 (artifact 18353278704)."""
    with _open_zip(zip_path, pin_zip, "D0_ZIP_DIGEST_MISMATCH") as z:
        names = set(z.namelist())
        if not {"manifest.json", "sealed/symbol_universe.json.sealed"} <= names:
            fail("D0_LAYOUT_INVALID")
        manifest = json.loads(z.read("manifest.json"))
        blob = z.read("sealed/symbol_universe.json.sealed")
    meta = ((manifest or {}).get("files") or {}).get("symbol_universe.json") or {}
    if manifest.get("lane") != u.LANE_DISCOVERY or str(manifest.get("runId")) != D0_RUN_ID \
            or meta.get("sealed") != "sealed/symbol_universe.json.sealed":
        fail("D0_MANIFEST_INVALID")
    if meta.get("sealedSha256") != _sha(blob):
        fail("D0_SEALED_SHA256_MISMATCH")
    _envelope_ok(blob, D0_RUN_ID)
    plain = _unseal(blob, D0_RUN_ID, key)
    if pin_plain and _sha(plain) != pin_plain or meta.get("plainSha256") != _sha(plain):
        fail("D0_PLAIN_SHA256_MISMATCH")
    doc = json.loads(plain)
    if not isinstance(doc, dict) or doc.get("lane") != u.LANE_DISCOVERY or not isinstance(doc.get("symbols"), list):
        fail("D0_BUNDLE_INVALID")
    out = []
    for r in doc["symbols"]:
        if not isinstance(r, dict):
            fail("D0_ROW_INVALID")
        cat = r.get("categoryName")
        if not isinstance(cat, str):
            c = r.get("symbolCategoryId")
            cat = ("CATEGORY_%d" % c) if type(c) is int else None
        out.append({"symbolId": r.get("symbolId"), "symbolName": r.get("symbolName"), "category": cat})
    return _check_roster(out, "D0")


def _check_roster(rows: list, tag: str) -> list:
    ids = [r["symbolId"] for r in rows]
    if not rows or any(type(i) is not int or i <= 0 for i in ids):
        fail(tag + "_SYMBOL_ID_INVALID")
    if len(set(ids)) != len(ids):
        fail(tag + "_DUPLICATE_SYMBOL_ID")
    clean = []
    for r in rows:
        name = u.safe_name(r["symbolName"]) if isinstance(r["symbolName"], str) else None
        cat = u.safe_name(r["category"]) if isinstance(r["category"], str) else None
        clean.append({"symbolId": r["symbolId"], "symbolName": name, "category": cat})
    return sorted(clean, key=lambda r: r["symbolId"])


def build_outputs(reference: list, observed: list) -> tuple:
    ref_ids = {r["symbolId"] for r in reference}
    obs = {r["symbolId"]: r for r in observed}
    ref = {r["symbolId"]: r for r in reference}
    added = [dict(obs[i], code=ADDED) for i in sorted(set(obs) - ref_ids)]
    removed = [dict(ref[i], code=REMOVED) for i in sorted(ref_ids - set(obs))]
    reference_doc = {"schema": u.REFERENCE_ROSTER_SCHEMA, "sourceArtifactId": int(REFERENCE_ARTIFACT_ID),
                     "symbolIds": sorted(ref_ids),
                     "symbols": [dict(r) for r in reference]}
    delta_doc = {"schema": DELTA_SCHEMA, "referenceArtifactId": int(REFERENCE_ARTIFACT_ID),
                 "observedArtifactId": int(D0_ARTIFACT_ID), "observedRunId": int(D0_RUN_ID),
                 "referenceCount": len(reference), "observedCount": len(observed),
                 "addedCount": len(added), "removedCount": len(removed),
                 "observedDeltaVsReference": len(observed) - len(reference),
                 "withinRosterDeltaBound": len(added) <= u.MAX_ROSTER_DELTA_ABS
                 and len(removed) <= u.MAX_ROSTER_DELTA_ABS,
                 "rosterDeltaBound": u.MAX_ROSTER_DELTA_ABS,
                 "added": added, "removed": removed, "readOnly": True, "orders": 0}
    return reference_doc, delta_doc


_ITEM_KEYS = {"symbolId", "symbolName", "category"}


def _check_item(x, code=None) -> None:
    keys = _ITEM_KEYS | ({"code"} if code else set())
    if not isinstance(x, dict) or set(x) != keys or type(x["symbolId"]) is not int or x["symbolId"] <= 0:
        fail("PUBLIC_ITEM_INVALID")
    for k in ("symbolName", "category"):
        if x[k] is not None and (not isinstance(x[k], str) or u.safe_name(x[k]) != x[k]):
            fail("PUBLIC_ITEM_INVALID")
    if code and x["code"] != code:
        fail("PUBLIC_ITEM_INVALID")


def validate_outputs(reference_doc: dict, delta_doc: dict) -> None:
    """Leak guard for the two clear files: closed keys, extracted fields only, sealed keys refused."""
    try:
        refuse_sealed_keys(reference_doc)
        refuse_sealed_keys(delta_doc)
    except PublicTermsLeak:
        fail("ACCOUNT_FIELD_IN_PUBLIC")
    if set(reference_doc) != {"schema", "sourceArtifactId", "symbolIds", "symbols"} \
            or reference_doc["schema"] != u.REFERENCE_ROSTER_SCHEMA:
        fail("PUBLIC_REFERENCE_SCHEMA")
    ids = reference_doc["symbolIds"]
    if len(ids) != u.INVENTORY_REFERENCE_COUNT or len(set(ids)) != len(ids) or ids != sorted(ids):
        fail("PUBLIC_REFERENCE_IDS_INVALID")
    for x in reference_doc["symbols"]:
        _check_item(x)
    if [x["symbolId"] for x in reference_doc["symbols"]] != ids:
        fail("PUBLIC_REFERENCE_IDS_INVALID")
    want = {"schema", "referenceArtifactId", "observedArtifactId", "observedRunId", "referenceCount",
            "observedCount", "addedCount", "removedCount", "observedDeltaVsReference", "withinRosterDeltaBound",
            "rosterDeltaBound", "added", "removed", "readOnly", "orders"}
    if set(delta_doc) != want or delta_doc["schema"] != DELTA_SCHEMA:
        fail("PUBLIC_DELTA_SCHEMA")
    for k, code in (("added", ADDED), ("removed", REMOVED)):
        for x in delta_doc[k]:
            _check_item(x, code)
        if delta_doc[k + "Count"] != len(delta_doc[k]):
            fail("PUBLIC_DELTA_COUNT_MISMATCH")
    a = {x["symbolId"] for x in delta_doc["added"]}
    r = {x["symbolId"] for x in delta_doc["removed"]}
    if a & r or r - set(ids) or a & set(ids):
        fail("PUBLIC_DELTA_INCONSISTENT")
    if delta_doc["observedCount"] - delta_doc["referenceCount"] != len(a) - len(r) \
            or delta_doc["referenceCount"] != len(ids):
        fail("PUBLIC_DELTA_INCONSISTENT")


def check_tree(root: Path) -> int:
    root = Path(root)
    allowed = {PUBLIC_REFERENCE_FILE, PUBLIC_DELTA_FILE, "revision.txt", "SHA256SUMS"}
    try:
        files = {p.relative_to(root).as_posix() for p in root.rglob("*") if p.is_file() or p.is_symlink()}
        if not files <= allowed or not {PUBLIC_REFERENCE_FILE, PUBLIC_DELTA_FILE} <= files:
            fail("UNEXPECTED_FILE_IN_UPLOAD_TREE")
        if any(p.is_symlink() for p in root.rglob("*")):
            fail("UNEXPECTED_FILE_IN_UPLOAD_TREE")
        ref = json.loads((root / PUBLIC_REFERENCE_FILE).read_text(encoding="utf-8"))
        delta = json.loads((root / PUBLIC_DELTA_FILE).read_text(encoding="utf-8"))
        validate_outputs(ref, delta)
        if "SHA256SUMS" in files:
            for line in (root / "SHA256SUMS").read_text().splitlines():
                m = re.fullmatch(r"([0-9a-f]{64})  ([A-Za-z0-9._/+-]{1,300})", line)
                if not m or _sha((root / m.group(2)).read_bytes()) != m.group(1):
                    fail("SHA256SUMS_MISMATCH")
    except Exception as exc:
        for p in (root / "public").glob("*") if (root / "public").is_dir() else []:
            p.unlink(missing_ok=True)
        code = str(exc) if isinstance(exc, RosterCompareFailure) else "EXCEPTION:" + type(exc).__name__
        print("MXM_ROSTER_COMPARE_GUARD_FAILED " + code, file=sys.stderr)
        return 1
    print("MXM_ROSTER_COMPARE_GUARD_OK")
    return 0


def compare(reference_zip: Path, d0_zip: Path, out: Path, key: bytes, pins: dict = None) -> int:
    pins = pins or {}
    out = Path(out)
    try:
        reference = read_reference(reference_zip, key, **pins.get("reference", {}))
        observed = read_d0(d0_zip, key, **pins.get("d0", {}))
        ref_doc, delta_doc = build_outputs(reference, observed)
        validate_outputs(ref_doc, delta_doc)
        (out / "public").mkdir(parents=True, exist_ok=True)
        (out / PUBLIC_REFERENCE_FILE).write_text(json.dumps(ref_doc, sort_keys=True, indent=1) + "\n", encoding="utf-8")
        (out / PUBLIC_DELTA_FILE).write_text(json.dumps(delta_doc, sort_keys=True, indent=1) + "\n", encoding="utf-8")
    except Exception as exc:
        if (out / "public").is_dir():
            for p in (out / "public").glob("*"):
                p.unlink(missing_ok=True)
        code = str(exc) if isinstance(exc, RosterCompareFailure) else "EXCEPTION:" + type(exc).__name__
        print("MXM_ROSTER_COMPARE_FAILED_CLOSED " + code, file=sys.stderr)
        return 1
    print("MXM_ROSTER_COMPARE_DONE reference=%d observed=%d added=%d removed=%d" % (
        len(reference), len(observed), delta_doc["addedCount"], delta_doc["removedCount"]))
    return 0


def main(argv=None) -> int:
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="cmd", required=True)
    c = sub.add_parser("compare")
    c.add_argument("--reference-zip", required=True)
    c.add_argument("--d0-zip", required=True)
    c.add_argument("--out", required=True)
    t = sub.add_parser("check-tree")
    t.add_argument("root")
    a = ap.parse_args(argv)
    if a.cmd == "check-tree":
        return check_tree(Path(a.root))
    key = os.environ.get("R3_CUSTODY_PRIVATE_KEY_PEM", "").encode()
    return compare(Path(a.reference_zip), Path(a.d0_zip), Path(a.out), key)


if __name__ == "__main__":
    sys.exit(main())
