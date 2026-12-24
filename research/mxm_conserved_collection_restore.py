#!/usr/bin/env python3
"""Restore and decrypt the five conserved authentic Wave collection archives.

Reads exact ciphertext zips from pinned evidence/* git commits. Does not use
GitHub Actions artifacts. Decrypts only when R3_CUSTODY_PRIVATE_KEY_PEM is
present. Publishes only aggregate reuse proof: no plaintext market data, no
credentials, no orders, no broker calls.
"""
from __future__ import annotations

import argparse
import csv
import hashlib
import io
import json
import os
import shutil
import subprocess
import sys
import zipfile
from pathlib import Path

from research.custody import unseal_new

SCHEMA = "MXM_CONSERVED_COLLECTION_RESTORE_V1"
OPERATION = "restore_and_decrypt_five_conserved_collections"

PINS = (
    {
        "branch": "evidence/wave2-readonly-collection-50521069681",
        "commit": "b63f4f6ff2920c68aa73befaff0831e278c3bfce",
        "originalRun": "50521069681",
        "artifactId": "17327401614",
        "archiveFile": "17327401614.zip",
        "archiveBytes": 8332329,
        "archiveSha256": "57d6bd0fce377d7f44545ccd8a067cf954c934c34c4e1c5629b74e9244d46679",
        "archiveBlob": "f1eb91eda35721c1b6410de6d5fff8dca9a94ff1",
        "zipMembers": 123,
        "sealedMembers": 90,
        "mode": "h1_m5_bid_ask",
        "symbols": ("JPN225-F",),
    },
    {
        "branch": "evidence/wave2-readonly-collection-50680886349",
        "commit": "d12f6692ef93f1827fd0fe59ff2c9d380f7fcaee",
        "originalRun": "50680886349",
        "artifactId": "17393701023",
        "archiveFile": "17393701023.zip",
        "archiveBytes": 18584537,
        "archiveSha256": "a49add2c73a4fa1ee22045eacc6bb1e25d3e12c65c0c5321015a9c117f603d05",
        "archiveBlob": "b411afdeee9e30a348d237182c3bfc8f3f2fac67",
        "zipMembers": 251,
        "sealedMembers": 222,
        "mode": "h1_m5_bid_ask",
        "symbols": ("AMD.US", "HK50", "JPN225-F", "NatGas"),
    },
    {
        "branch": "evidence/wave2-readonly-collection-50712200021",
        "commit": "87f07a0415362289059b99dc2b72b0b5e63490c0",
        "originalRun": "50712200021",
        "artifactId": "17399929811",
        "archiveFile": "17399929811.zip",
        "archiveBytes": 696441,
        "archiveSha256": "048fd97eba900582beca571ed9d7ca27b9d82c429f8419d4e1c54b86b165b362",
        "archiveBlob": "102cb2be0bbcea9a0022870dd6215d61aca779df",
        "zipMembers": 55,
        "sealedMembers": 26,
        "mode": "contract_specs",
        "symbols": (
            "USDHKD", "NVDA.US", "AMZN.US", "GOOG.US", "GOOGL.US", "MSFT.US",
            "JPM.US", "XOM.US", "PLTR.US", "INTC.US", "TSLA.US", "UBER.US",
            "PFE.US", "F.US", "WMT.US", "ORCL.US", "BABA.US", "HOOD.US",
            "SNAP.US", "CVX.US",
        ),
    },
    {
        "branch": "evidence/wave2-readonly-collection-50712703160",
        "commit": "0525214b15558bca858cbb7afd2fcad54f717b91",
        "originalRun": "50712703160",
        "artifactId": "17403697272",
        "archiveFile": "17403697272.zip",
        "archiveBytes": 12617638,
        "archiveSha256": "0accda608d52ad24ea750e85d4f3d8a1c9036b89b5e1f79fc4ae151ebaccec5a",
        "archiveBlob": "0c861c1a6ed867aa7bddcbc9bd49df0773cba6ab",
        "zipMembers": 251,
        "sealedMembers": 222,
        "mode": "h1_m5_bid_ask",
        "symbols": ("AMZN.US", "NVDA.US", "USDHKD", "XOM.US"),
    },
    {
        "branch": "evidence/wave2-readonly-collection-50712722422",
        "commit": "111edeb364b6939034b07e58a34230f197216d89",
        "originalRun": "50712722422",
        "artifactId": "17405589823",
        "archiveFile": "17405589823.zip",
        "archiveBytes": 7196948,
        "archiveSha256": "bd1a6518f957c2f253796baa08e43f4fb128a0dca65b245c4c01e58d3cfa0058",
        "archiveBlob": "ba8f6d8533a194baea8a6a47e16a16fbaedb0fcf",
        "zipMembers": 251,
        "sealedMembers": 222,
        "mode": "h1_m5_bid_ask",
        "symbols": ("GOOGL.US", "INTC.US", "JPM.US", "PLTR.US"),
    },
)


def fail(code: str) -> None:
    print("MXM_CONSERVED_RESTORE_FAILED_CLOSED " + code, file=sys.stderr, flush=True)
    raise SystemExit(code)


def sha256_bytes(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def sha256_file(path: Path) -> str:
    digest = hashlib.sha256()
    with open(path, "rb") as handle:
        for chunk in iter(lambda: handle.read(1 << 20), b""):
            digest.update(chunk)
    return digest.hexdigest()


def write_json(path: Path, value) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, indent=2, sort_keys=True) + "\n", encoding="utf-8")


def safe_rel(rel: str) -> str:
    text = rel.replace("\\", "/").strip()
    if text.startswith("./"):
        text = text[2:]
    path = Path(text)
    if not text or path.is_absolute() or ".." in path.parts or text.startswith("~"):
        fail("UNSAFE_PATH")
    return path.as_posix()


def git(repo: Path, *args: str, check: bool = True) -> subprocess.CompletedProcess:
    return subprocess.run(
        ["git", "-C", str(repo), *args],
        check=check,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
    )


def git_text(repo: Path, *args: str) -> str:
    return git(repo, *args).stdout.decode("utf-8").strip()


def git_bytes(repo: Path, *args: str) -> bytes:
    return git(repo, *args).stdout


def archive_path(pin: dict) -> str:
    return "evidence/wave2-readonly-collection-%s/%s" % (pin["originalRun"], pin["archiveFile"])


def prefix_path(pin: dict) -> str:
    return "evidence/wave2-readonly-collection-%s" % pin["originalRun"]


def fetch_pin(repo: Path, pin: dict) -> None:
    branch = pin["branch"]
    commit = pin["commit"]
    git(repo, "fetch", "--no-tags", "origin", "+refs/heads/%s:refs/remotes/origin/%s" % (branch, branch))
    remote = git_text(repo, "rev-parse", "refs/remotes/origin/%s" % branch)
    if remote != commit:
        fail("EVIDENCE_BRANCH_COMMIT_MISMATCH:%s" % pin["originalRun"])
    resolved = git_text(repo, "rev-parse", commit)
    if resolved != commit:
        fail("EVIDENCE_COMMIT_UNRESOLVED:%s" % pin["originalRun"])
    blob = git_text(repo, "rev-parse", "%s:%s" % (commit, archive_path(pin)))
    if blob != pin["archiveBlob"]:
        fail("ARCHIVE_BLOB_MISMATCH:%s" % pin["originalRun"])


def parse_sha256sums(text: str) -> dict[str, str]:
    sums = {}
    for line in text.splitlines():
        if not line.strip():
            continue
        digest, rel = line.split(None, 1)
        if len(digest) != 64 or any(c not in "0123456789abcdef" for c in digest):
            fail("SHA256SUMS_DIGEST_INVALID")
        sums[safe_rel(rel)] = digest
    if not sums:
        fail("SHA256SUMS_EMPTY")
    return sums


def extract_zip(data: bytes, dest: Path) -> list[str]:
    dest.mkdir(mode=0o700, parents=True, exist_ok=False)
    names = []
    with zipfile.ZipFile(io.BytesIO(data)) as archive:
        if archive.testzip() is not None:
            fail("ZIP_CRC_FAILED")
        infos = archive.infolist()
        raw_names = [info.filename for info in infos]
        if len(raw_names) != len(set(raw_names)):
            fail("ZIP_DUPLICATE_MEMBER")
        for info in infos:
            name = info.filename
            if name.endswith("/"):
                continue
            rel = safe_rel(name)
            target = dest / rel
            target.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
            target.write_bytes(archive.read(info))
            names.append(rel)
    return names


def restore_pin(repo: Path, pin: dict, work: Path) -> dict:
    fetch_pin(repo, pin)
    commit = pin["commit"]
    prefix = prefix_path(pin)
    zip_bytes = git_bytes(repo, "show", "%s:%s" % (commit, archive_path(pin)))
    if len(zip_bytes) != pin["archiveBytes"] or sha256_bytes(zip_bytes) != pin["archiveSha256"]:
        fail("ARCHIVE_SHA256_MISMATCH:%s" % pin["originalRun"])

    durable_manifest = json.loads(git_bytes(repo, "show", "%s:%s/manifest.json" % (commit, prefix)))
    durable_sums = parse_sha256sums(git_bytes(repo, "show", "%s:%s/SHA256SUMS" % (commit, prefix)).decode("utf-8"))
    if durable_manifest.get("schema") != "MXM_DURABLE_CIPHERTEXT_ARCHIVE_V1":
        fail("DURABLE_MANIFEST_SCHEMA:%s" % pin["originalRun"])
    if int(durable_manifest.get("originalRun")) != int(pin["originalRun"]):
        fail("DURABLE_MANIFEST_RUN:%s" % pin["originalRun"])
    if int(durable_manifest.get("artifactId")) != int(pin["artifactId"]):
        fail("DURABLE_MANIFEST_ARTIFACT:%s" % pin["originalRun"])
    if durable_manifest.get("archiveSha256") != pin["archiveSha256"]:
        fail("DURABLE_MANIFEST_SHA:%s" % pin["originalRun"])
    if durable_manifest.get("decryptionPerformed") is not False:
        fail("DURABLE_MANIFEST_ALREADY_DECRYPTED:%s" % pin["originalRun"])
    if durable_sums.get(pin["archiveFile"]) != pin["archiveSha256"]:
        fail("DURABLE_SHA256SUMS_ARCHIVE:%s" % pin["originalRun"])
    manifest_bytes = git_bytes(repo, "show", "%s:%s/manifest.json" % (commit, prefix))
    if durable_sums.get("manifest.json") != sha256_bytes(manifest_bytes):
        fail("DURABLE_SHA256SUMS_MANIFEST:%s" % pin["originalRun"])

    extracted = work / ("cipher-" + pin["originalRun"])
    members = extract_zip(zip_bytes, extracted)
    if len(members) != pin["zipMembers"]:
        fail("ZIP_MEMBER_COUNT:%s" % pin["originalRun"])
    sealed = [name for name in members if name.endswith(".sealed")]
    if len(sealed) != pin["sealedMembers"]:
        fail("SEALED_MEMBER_COUNT:%s" % pin["originalRun"])
    if any(name.endswith(".csv") or name.endswith(".ticks") for name in members):
        fail("PLAINTEXT_MEMBER_IN_CIPHERTEXT_ARCHIVE:%s" % pin["originalRun"])

    root_sums = parse_sha256sums((extracted / "SHA256SUMS").read_text(encoding="utf-8"))
    for rel, digest in root_sums.items():
        path = extracted / rel
        if not path.is_file() or sha256_file(path) != digest:
            fail("INNER_SHA256SUMS_MISMATCH:%s" % pin["originalRun"])

    chunk_manifest = json.loads((extracted / "chunk-manifest.json").read_text(encoding="utf-8"))
    if chunk_manifest.get("readOnly") is not True or chunk_manifest.get("orderExecutionAllowed") is not False:
        fail("CHUNK_MANIFEST_NOT_READONLY:%s" % pin["originalRun"])
    if chunk_manifest.get("complete") is not True:
        fail("CHUNK_MANIFEST_INCOMPLETE:%s" % pin["originalRun"])
    if chunk_manifest.get("mode") != pin["mode"]:
        fail("CHUNK_MANIFEST_MODE:%s" % pin["originalRun"])
    symbols = tuple(sorted(chunk_manifest.get("symbols") or []))
    if symbols != tuple(sorted(pin["symbols"])):
        fail("CHUNK_MANIFEST_SYMBOLS:%s" % pin["originalRun"])

    chunks = chunk_manifest.get("chunks")
    if not isinstance(chunks, list) or not chunks:
        fail("CHUNK_MANIFEST_CHUNKS:%s" % pin["originalRun"])
    for expected_idx, entry in enumerate(chunks):
        if not isinstance(entry, dict) or entry.get("chunkIndex") != expected_idx:
            fail("CHUNK_INDEX:%s" % pin["originalRun"])
        dirname = str(entry.get("dir") or "")
        if dirname != "chunk-%03d" % expected_idx:
            fail("CHUNK_DIR:%s" % pin["originalRun"])
        chunk_dir = extracted / dirname
        chunk_sums = parse_sha256sums((chunk_dir / "SHA256SUMS").read_text(encoding="utf-8"))
        for rel, digest in chunk_sums.items():
            path = chunk_dir / rel
            if not path.is_file() or sha256_file(path) != digest:
                fail("CHUNK_SHA256SUMS_MISMATCH:%s" % pin["originalRun"])
        inner = json.loads((chunk_dir / "manifest.json").read_text(encoding="utf-8"))
        if inner.get("sealed") is not True or str(inner.get("runId")) != pin["originalRun"]:
            fail("CHUNK_INNER_MANIFEST:%s" % pin["originalRun"])
        files = inner.get("files")
        if not isinstance(files, dict) or not files:
            fail("CHUNK_FILES_MISSING:%s" % pin["originalRun"])
        for meta in files.values():
            sealed_rel = safe_rel(meta["sealed"])
            sealed_path = chunk_dir / sealed_rel
            if chunk_sums.get(sealed_rel) != meta["sealedSha256"] or sha256_file(sealed_path) != meta["sealedSha256"]:
                fail("SEALED_HASH:%s" % pin["originalRun"])

    return {
        "originalRun": pin["originalRun"],
        "artifactId": pin["artifactId"],
        "branch": pin["branch"],
        "commit": pin["commit"],
        "archiveFile": pin["archiveFile"],
        "archiveBytes": pin["archiveBytes"],
        "archiveSha256": pin["archiveSha256"],
        "archiveBlob": pin["archiveBlob"],
        "zipMembers": pin["zipMembers"],
        "sealedMembers": pin["sealedMembers"],
        "mode": pin["mode"],
        "symbols": list(pin["symbols"]),
        "chunkCount": len(chunks),
        "extractedDir": str(extracted),
        "ActionsArchiveUsed": False,
        "ActionsOriginalRequired": False,
        "ExactOriginalArchiveVerified": True,
        "SourceDecrypted": False,
    }


def reuse_plaintext(rel: str, data: bytes, mode: str) -> dict:
    proof = {"kind": "bytes", "bytes": len(data)}
    if rel.endswith(".csv"):
        text = data.decode("utf-8")
        rows = list(csv.reader(io.StringIO(text)))
        if not rows or not rows[0]:
            fail("CSV_HEADER_MISSING")
        body = [row for row in rows[1:] if row]
        if not body:
            fail("CSV_EMPTY")
        stamps = []
        for row in body:
            try:
                stamps.append(int(row[0]))
            except (TypeError, ValueError, IndexError):
                fail("CSV_TIMESTAMP_INVALID")
        if stamps != sorted(stamps) or len(stamps) != len(set(stamps)):
            fail("CSV_TIMESTAMP_ORDER")
        proof = {"kind": "csv", "rows": len(body), "columns": len(rows[0])}
    elif rel.endswith(".json"):
        parsed = json.loads(data.decode("utf-8"))
        proof = {"kind": "json", "topType": type(parsed).__name__}
        if rel.endswith("collection-status.json"):
            if not isinstance(parsed, dict):
                fail("COLLECTION_STATUS_TYPE")
            if parsed.get("complete") is not True or parsed.get("orders") != 0 or parsed.get("readOnly") is not True:
                fail("COLLECTION_STATUS_INVARIANT")
            plan = parsed.get("plan") or {}
            if plan.get("mode") != mode:
                fail("COLLECTION_STATUS_MODE")
            proof["complete"] = True
            proof["orders"] = 0
            proof["readOnly"] = True
        elif rel.endswith("contract_specs.json"):
            if not isinstance(parsed, (dict, list)):
                fail("CONTRACT_SPECS_TYPE")
            proof["parsed"] = True
        elif "/coverage.json" in rel or rel.endswith("-coverage.json"):
            if not isinstance(parsed, dict):
                fail("COVERAGE_TYPE")
            proof["parsed"] = True
        elif rel.endswith("-D4.json") or "/gaps/" in rel:
            if not isinstance(parsed, (dict, list)):
                fail("GAPS_TYPE")
            proof["parsed"] = True
    elif rel.endswith(".ticks"):
        if len(data) % 16 != 0:
            fail("TICKS_TRAILING_PARTIAL")
        proof = {"kind": "ticks", "records": len(data) // 16}
    else:
        fail("UNEXPECTED_PLAINTEXT_PATH")
    return proof


def decrypt_pin(pin: dict, restored: dict, work: Path, key: bytes) -> dict:
    extracted = Path(restored["extractedDir"])
    chunk_manifest = json.loads((extracted / "chunk-manifest.json").read_text(encoding="utf-8"))
    plain_root = work / ("plain-" + pin["originalRun"])
    if plain_root.exists():
        shutil.rmtree(plain_root)
    plain_root.mkdir(mode=0o700, parents=True)

    decrypted = 0
    plaintext_bytes = 0
    csv_files = 0
    csv_rows = 0
    json_files = 0
    tick_files = 0
    tick_records = 0
    status_files = 0

    try:
        for entry in chunk_manifest["chunks"]:
            chunk_dir = extracted / entry["dir"]
            inner = json.loads((chunk_dir / "manifest.json").read_text(encoding="utf-8"))
            for rel, meta in sorted(inner["files"].items()):
                rel = safe_rel(rel)
                sealed_path = chunk_dir / safe_rel(meta["sealed"])
                data = unseal_new(sealed_path.read_bytes(), key, pin["originalRun"])
                if len(data) != int(meta["plainBytes"]) or sha256_bytes(data) != meta["plainSha256"]:
                    fail("PLAIN_HASH:%s" % pin["originalRun"])
                proof = reuse_plaintext(rel, data, pin["mode"])
                target = plain_root / entry["dir"] / rel
                target.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
                target.write_bytes(data)
                decrypted += 1
                plaintext_bytes += len(data)
                if proof["kind"] == "csv":
                    csv_files += 1
                    csv_rows += proof["rows"]
                elif proof["kind"] == "json":
                    json_files += 1
                    if rel.endswith("collection-status.json"):
                        status_files += 1
                elif proof["kind"] == "ticks":
                    tick_files += 1
                    tick_records += proof["records"]
        if decrypted != pin["sealedMembers"]:
            fail("DECRYPTED_COUNT:%s" % pin["originalRun"])
        if status_files != len(chunk_manifest["chunks"]):
            fail("COLLECTION_STATUS_COUNT:%s" % pin["originalRun"])
        if pin["mode"] == "h1_m5_bid_ask" and csv_files == 0:
            fail("D1_CSV_REUSE_MISSING:%s" % pin["originalRun"])
        if pin["mode"] == "contract_specs" and json_files == 0:
            fail("D3_JSON_REUSE_MISSING:%s" % pin["originalRun"])
        result = dict(restored)
        result.update({
            "SourceDecrypted": True,
            "ReuseDemonstrated": True,
            "decryptedFiles": decrypted,
            "plaintextBytes": plaintext_bytes,
            "csvFilesParsed": csv_files,
            "csvRowsParsed": csv_rows,
            "jsonFilesParsed": json_files,
            "tickFilesParsed": tick_files,
            "tickRecordsParsed": tick_records,
            "collectionStatusFiles": status_files,
            "plaintextProtectedDataPublished": False,
        })
        result.pop("extractedDir", None)
        return result
    finally:
        if plain_root.exists():
            shutil.rmtree(plain_root)


def custody_key() -> bytes:
    key = os.environ.get("R3_CUSTODY_PRIVATE_KEY_PEM", "").encode("utf-8")
    if not key.strip():
        fail("CUSTODY_KEY_MISSING")
    return key


def public_receipt(collections: list[dict], decrypted: bool) -> dict:
    return {
        "schema": SCHEMA,
        "operation": OPERATION,
        "status": "VERIFIED" if decrypted else "CIPHERTEXT_RESTORED",
        "collectionCount": len(collections),
        "allFiveRestoredTogether": len(collections) == 5,
        "ActionsArchiveUsed": False,
        "ActionsOriginalRequired": False,
        "ExactOriginalArchiveVerified": all(item.get("ExactOriginalArchiveVerified") is True for item in collections),
        "SourceDecrypted": decrypted,
        "ReuseDemonstrated": decrypted and all(item.get("ReuseDemonstrated") is True for item in collections),
        "plaintextProtectedDataPublished": False,
        "credentialsPublished": False,
        "orders": 0,
        "brokerRequests": 0,
        "liveDemoCloudActivated": False,
        "evaluationLaunched": False,
        "collections": collections,
    }


def restore_all(repo: Path, work: Path) -> list[dict]:
    work.mkdir(mode=0o700, parents=True, exist_ok=True)
    restored = []
    for pin in PINS:
        restored.append(restore_pin(repo, pin, work))
    if len(restored) != 5:
        fail("PIN_COUNT")
    return restored


def decrypt_all(repo: Path, work: Path) -> list[dict]:
    key = custody_key()
    restored = restore_all(repo, work)
    decrypted = []
    try:
        for pin, item in zip(PINS, restored):
            decrypted.append(decrypt_pin(pin, item, work, key))
    finally:
        # Drop the in-memory key reference as soon as unsealing finishes.
        key = b""
        os.environ.pop("R3_CUSTODY_PRIVATE_KEY_PEM", None)
    return decrypted


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("command", choices=("restore-verify", "decrypt-reuse"))
    parser.add_argument("--repo", default=".")
    parser.add_argument("--work", required=True)
    parser.add_argument("--out", required=True)
    args = parser.parse_args(argv)

    repo = Path(args.repo).resolve()
    work = Path(args.work)
    out = Path(args.out)
    if work.exists():
        shutil.rmtree(work)
    work.mkdir(mode=0o700, parents=True)
    out.mkdir(parents=True, exist_ok=True)

    try:
        if args.command == "restore-verify":
            collections = restore_all(repo, work)
            public = []
            for item in collections:
                item = dict(item)
                item.pop("extractedDir", None)
                public.append(item)
            receipt = public_receipt(public, decrypted=False)
        else:
            collections = decrypt_all(repo, work)
            receipt = public_receipt(collections, decrypted=True)
        write_json(out / "receipt.json", receipt)
        print(json.dumps({
            "status": receipt["status"],
            "collectionCount": receipt["collectionCount"],
            "SourceDecrypted": receipt["SourceDecrypted"],
            "ReuseDemonstrated": receipt["ReuseDemonstrated"],
            "ActionsArchiveUsed": False,
        }, sort_keys=True))
        return 0
    finally:
        if work.exists():
            shutil.rmtree(work)


if __name__ == "__main__":
    raise SystemExit(main())
