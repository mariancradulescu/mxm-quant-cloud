"""e513_ci_objects: fetch EXACTLY the git objects research.test_annual_e513_replay reads, into a shallow CI checkout.

verify.yml checks out with fetch-depth: 2 (the repository is ~21 GB; fetch-depth: 0 is not acceptable). The E513 suite reads:
  - the 33 pinned public evidence blobs of ops/annual-e513-replay/evidence-blobs.json (commit 030ae7d0, ~19 MB raw);
  - the three pristine research/AnnualMonetaryBook sources at 970d6477 that research/E513Capture/apply_capture.py patches.
This helper turns the checkout into a blob:none partial clone of origin (promisor), fetches the two commits with
--depth=1 --filter=blob:none (commits + trees only), then fetches exactly those 36 blobs by id and verifies every one:
evidence blobs against the pinned sha256, sources against apply_capture.PRISTINE. Any missing or mismatching object => exit 1.
Read-only with respect to the working tree; no data is printed beyond object counts.
"""
from __future__ import annotations

import hashlib
import json
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT))

from research.e513_extract import EVIDENCE_PIN, load_pin  # noqa: E402
sys.path.insert(0, str(ROOT / "research" / "E513Capture"))
import apply_capture  # noqa: E402

AMB_PREFIX = "research/AnnualMonetaryBook/"


def git(*args: str, capture: bool = False) -> bytes:
    p = subprocess.run(["git", "-C", str(ROOT), *args], check=True, stdout=subprocess.PIPE if capture else subprocess.DEVNULL)
    return p.stdout if capture else b""


def required() -> tuple[str, dict, dict]:
    pin = load_pin(ROOT)
    evidence = {rec["blob"]: rec["sha256"] for rec in pin["files"].values()}
    return pin["commit"], evidence, dict(apply_capture.PRISTINE)


def main() -> int:
    commit, evidence, sources = required()
    for k, v in (("extensions.partialClone", "origin"), ("remote.origin.promisor", "true"),
                 ("remote.origin.partialclonefilter", "blob:none")):
        git("config", k, v)
    git("fetch", "--quiet", "--no-tags", "--depth=1", "--filter=blob:none", "origin", commit, apply_capture.SOURCE_COMMIT)
    src_blobs = {git("rev-parse", "%s:%s%s" % (apply_capture.SOURCE_COMMIT, AMB_PREFIX, n), capture=True).decode().strip(): h
                 for n, h in sources.items()}
    want = dict(evidence) | src_blobs
    git("fetch", "--quiet", "--no-tags", "--filter=blob:none", "origin", *sorted(want))
    bad = 0
    for blob, sha in sorted(want.items()):
        try:
            data = git("cat-file", "blob", blob, capture=True)
        except subprocess.CalledProcessError:
            bad += 1
            continue
        if hashlib.sha256(data).hexdigest() != sha:
            bad += 1
    print("MXM_E513_CI_OBJECTS evidence=%d sources=%d bad=%d pin=%s" % (len(evidence), len(src_blobs), bad, EVIDENCE_PIN))
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main())
