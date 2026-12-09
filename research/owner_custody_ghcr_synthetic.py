"""MXM software-test dependency custody probe; metadata only for authentic artifacts.
Never fetch, decrypt or publish authentic archives in this workflow.
"""
import argparse
import datetime as dt
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
import zipfile

REPO = "mariancradulescu/mxm-quant-cloud"
PAYLOAD = b"MXM synthetic custody fixture v1; no market or account data.\n"
NAME = "synthetic.txt"
HASH = hashlib.sha256(PAYLOAD).hexdigest()

def need(condition, message):
    if not condition:
        raise RuntimeError(message)

def sha(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()

def write_json(path, value):
    path.write_text(json.dumps(value, sort_keys=True, indent=2) + "\n", encoding="utf-8")

def make_fixture(path):
    with zipfile.ZipFile(path, "w", compression=zipfile.ZIP_STORED) as z:
        for name, data in [(NAME, PAYLOAD), ("SHA256SUMS", (HASH + "  " + NAME + "\n").encode())]:
            z.writestr(zipfile.ZipInfo(name, (2026, 12, 9, 0, 0, 0)), data)
    verify_fixture(path)

def verify_fixture(path):
    need(path.stat().st_size <= 4096, "FIXTURE_SIZE")
    with zipfile.ZipFile(path) as z:
        need(z.namelist() == [NAME, "SHA256SUMS"], "FIXTURE_ROSTER")
        need(z.testzip() is None, "FIXTURE_CRC")
        need(z.read(NAME) == PAYLOAD, "FIXTURE_CONTENT")
        need(z.read("SHA256SUMS") == (HASH + "  " + NAME + "\n").encode(), "FIXTURE_MANIFEST")
        need(hashlib.sha256(z.read(NAME)).hexdigest() == HASH, "FIXTURE_MEMBER_SHA")
    return sha(path)

def selftest():
    with tempfile.TemporaryDirectory() as d:
        path = Path(d) / "fixture.zip"
        make_fixture(path)
        first = verify_fixture(path)
        make_fixture(path)
        need(first == verify_fixture(path), "FIXTURE_DETERMINISM")
        raw = bytearray(path.read_bytes())
        i = raw.index(PAYLOAD)
        raw[i] ^= 1
        path.write_bytes(raw)
        try:
            verify_fixture(path)
        except (RuntimeError, zipfile.BadZipFile):
            pass
        else:
            raise RuntimeError("CORRUPTION_NOT_REJECTED")
    print("SYNTHETIC_FIXTURE_SELFTEST_PASS")

def artifact_page(page):
    # gh handles authentication via the job-scoped token; no token or responses in logs.
    endpoint = f"repos/{REPO}/actions/artifacts?per_page=100&page={page}"
    return json.loads(subprocess.check_output(["gh", "api", endpoint]))

def normalized(row):
    d = row.get("digest")
    need(d is None or re.fullmatch(r"sha256:[0-9a-f]{64}", d), "ARTIFACT_DIGEST_FORMAT")
    need(isinstance(row["id"], int) and row["id"] > 0 and
         isinstance(row["size_in_bytes"], int) and row["size_in_bytes"] >= 0,
         "ARTIFACT_METADATA")
    name = row["name"]
    # Names are existing repository artifact metadata, not content classification.
    # No automatic approval for migration can be inferred from these hints.
    hint = "CANDIDATE_PROTECTED" if re.search(r"sealed|protect|cipher|encrypt|custody", name, re.I) else "UNCLASSIFIED"
    return dict(Id=row["id"], Name=name, Bytes=row["size_in_bytes"], Digest=d,
                CreatedAt=row["created_at"], ExpiresAt=row["expires_at"], Expired=row["expired"],
                RunId=(row.get("workflow_run") or {}).get("id"), NameHint=hint,
                Reproducibility="NOT_ASSESSED", MigrationEligible=False)

def inventory(path):
    need(os.environ.get("GITHUB_REPOSITORY") == REPO, "REPO_SCOPE")
    start = dt.datetime.now(dt.timezone.utc).isoformat()
    rows = {}
    initial = None
    duplicated = 0
    observed_drift = False
    reached_end = False
    for page in range(1, 501):
        result = artifact_page(page)
        total = result["total_count"]
        if initial is None:
            initial = total
        observed_drift |= total != initial
        batch = result["artifacts"]
        for item in batch:
            row = normalized(item)
            if row["Id"] in rows:
                duplicated += 1
                observed_drift |= rows[row["Id"]] != row
            rows[row["Id"]] = row
        if len(batch) < 100:
            reached_end = True
            break
    last = artifact_page(1)["total_count"]
    observed_drift |= last != initial
    ordered = sorted(rows.values(), key=lambda row: (row["Expired"], row["ExpiresAt"], row["Id"]))
    live = [row for row in ordered if not row["Expired"]]
    report = dict(Study="MXM_ARTIFACT_METADATA_INVENTORY_1", RunId=os.environ["GITHUB_RUN_ID"],
                  StartUtc=start, EndUtc=dt.datetime.now(dt.timezone.utc).isoformat(),
                  TotalAtStart=initial, TotalAtEnd=last, PagesScanned=page, UniqueArtifactIds=len(ordered),
                  DuplicateObservations=duplicated, InventoryDrift=observed_drift,
                  MetadataEnumerationComplete=reached_end and not observed_drift and not duplicated and len(ordered)==last,
                  LiveArtifacts=len(live), LiveBytes=sum(row["Bytes"] for row in live),
                  ExpiredArtifacts=len(ordered)-len(live), MissingDigest=sum(row["Digest"] is None for row in ordered),
                  GlobalTickDeduplicationCertified=False, ReproducibilityCertified=False,
                  OriginalDataMigrated=False, Artifacts=ordered)
    write_json(path, report)
    print("ARTIFACT_METADATA_INVENTORY", json.dumps({k:v for k,v in report.items() if k != "Artifacts"}, sort_keys=True))

def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("mode", choices=["check", "fixture", "verify", "inventory"])
    parser.add_argument("path", nargs="?", type=Path)
    p = parser.parse_args()
    if p.mode == "check":
        selftest()
    else:
        need(p.path is not None, "PATH_REQUIRED")
        if p.mode == "fixture":
            make_fixture(p.path)
        elif p.mode == "verify":
            print(verify_fixture(p.path))
        else:
            inventory(p.path)

if __name__ == "__main__":
    main()
