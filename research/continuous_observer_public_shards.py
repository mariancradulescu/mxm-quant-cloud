"""Preserve oversized public evidence without changing its logical bytes."""
import hashlib
import json
from pathlib import Path
from tempfile import TemporaryDirectory

LIMIT = 32 * 1024 * 1024
MAX_GIT = 95 * 1024 * 1024

def digest(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()

def verify(root, manifest):
    h = hashlib.sha256()
    size = 0
    for i, member in enumerate(manifest["Parts"]):
        expected = manifest["Original"] + ".part-" + str(i).zfill(5)
        if member["Name"] != expected:
            raise ValueError("PUBLIC_SHARD_ORDER")
        p = root / expected
        if p.stat().st_size != member["Bytes"] or digest(p) != member["Sha256"]:
            raise ValueError("PUBLIC_SHARD_IDENTITY")
        with p.open("rb") as f:
            while chunk := f.read(1024 * 1024):
                h.update(chunk); size += len(chunk)
    if size != manifest["Bytes"] or h.hexdigest() != manifest["Sha256"]:
        raise ValueError("PUBLIC_SHARD_REASSEMBLY")

def split(root, name="donor-transfer-receipts.json", threshold=LIMIT):
    p = root / name
    m = root / (name + ".shards.json")
    if m.exists():
        manifest = json.loads(m.read_text())
        verify(root, manifest)
        if p.exists():
            if digest(p) != manifest["Sha256"]:
                raise ValueError("PUBLIC_SHARD_ORIGINAL_MISMATCH")
            p.unlink()
        return
    if not p.exists() or p.stat().st_size <= threshold:
        return
    manifest = dict(Original=name, Bytes=p.stat().st_size, Sha256=digest(p), Parts=[])
    with p.open("rb") as f:
        i = 0
        while chunk := f.read(threshold):
            out = root / (name + ".part-" + str(i).zfill(5))
            with out.open("xb") as target:
                target.write(chunk)
            manifest["Parts"].append(dict(Name=out.name, Bytes=len(chunk), Sha256=digest(out)))
            i += 1
    verify(root, manifest)
    with m.open("x") as f:
        json.dump(manifest, f, separators=(",", ":")); f.write("\n")
    p.unlink()

def preflight(root):
    for p in root.rglob("*"):
        if p.is_file() and p.stat().st_size >= MAX_GIT:
            raise ValueError("PUBLIC_GIT_BLOB_LIMIT:" + str(p.relative_to(root)))
    m = root / "donor-transfer-receipts.json.shards.json"
    if m.exists():
        verify(root, json.loads(m.read_text()))

def selftest():
    with TemporaryDirectory() as d:
        r = Path(d); p = r / "donor-transfer-receipts.json"
        raw = bytes(range(251)) * 29
        p.write_bytes(raw)
        split(r, threshold=1000); assert not p.exists()
        split(r, threshold=1000); preflight(r)
        m = json.loads((r / (p.name + ".shards.json")).read_text())
        assert m["Sha256"] == hashlib.sha256(raw).hexdigest()
        assert len(m["Parts"]) == 8
        (r / m["Parts"][1]["Name"]).write_bytes(b"bad")
        try: preflight(r)
        except ValueError: pass
        else: raise AssertionError("Corruption accepted")
    print("PUBLIC SHARD FIXTURES PASS")

if __name__ == "__main__":
    import argparse
    parser = argparse.ArgumentParser()
    parser.add_argument("stage", choices=("check","split","verify"))
    parser.add_argument("--root", type=Path)
    a = parser.parse_args()
    if a.stage == "check": selftest()
    else:
        if a.stage == "split": split(a.root)
        preflight(a.root)
