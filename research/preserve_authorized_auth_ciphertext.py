"""Preserve one exact encrypted authentication ZIP in the existing draft custody.
No decryption/key access, new release, token rotation or overwrite is performed.
"""
import argparse
import base64
import hashlib
import json
import os
import re
from pathlib import Path
from zipfile import ZipFile
from . import owner_terminal_ciphertext_custody as custody

REGISTRATION = Path("ops/authorized-auth-ciphertext-custody-20261203.json")


def validate_encrypted_archive(path, run):
    with ZipFile(path) as archive:
        if archive.namelist() != ["authentication-responses.sealed"]:
            raise ValueError("AUTH_CUSTODY_ENCRYPTED_MEMBER_ONLY")
        envelope = json.loads(archive.read("authentication-responses.sealed"))
    if set(envelope) != {"version", "namespace", "workflowRunId", "recipient", "wrapped", "nonce", "ciphertext"}:
        raise ValueError("AUTH_CUSTODY_ENVELOPE_FIELDS")
    if not (envelope["version"] == 2 and envelope["namespace"] == "MXM_NEW_PEPPERSTONE_READ_ONLY_SOURCE" and
            envelope["workflowRunId"] == str(run) and re.fullmatch(r"[0-9a-f]{64}", envelope["recipient"])):
        raise ValueError("AUTH_CUSTODY_ORIGINAL_RUN_AND_NAMESPACE")
    if not (len(base64.b64decode(envelope["wrapped"], validate=True)) >= 256 and
            len(base64.b64decode(envelope["nonce"], validate=True)) == 12 and
            len(base64.b64decode(envelope["ciphertext"], validate=True)) >= 16):
        raise ValueError("AUTH_CUSTODY_ENCRYPTED_SHAPE")
    return True


def preserve(work, out):
    pin = json.loads(REGISTRATION.read_text())
    work.mkdir(parents=True, exist_ok=True)
    out.mkdir(parents=True, exist_ok=True)
    release = custody.validate_release(custody.api("releases/467685775"))
    if release["id"] != pin["ExistingReleaseId"]:
        raise ValueError("AUTH_CUSTODY_EXISTING_DRAFT_ONLY")
    metadata = custody.api(f"actions/artifacts/{pin['OriginalArtifact']}")
    if not (metadata["workflow_run"]["id"] == pin["OriginalRun"] and
            metadata["workflow_run"]["head_sha"] == pin["OriginalRevision"] and
            metadata["name"] == "authorized-openapi-protected-authentication" and
            metadata["digest"] == "sha256:" + pin["OriginalArchiveSha256"] and not metadata["expired"]):
        raise ValueError("AUTH_CUSTODY_ORIGINAL_ARTIFACT_BINDING")
    path = work / f"auth-{pin['OriginalRun']}-encrypted-original.zip"
    with path.open("wb") as stream:
        custody.gh(["api", f"repos/{custody.REPO}/actions/artifacts/{pin['OriginalArtifact']}/zip"], stream)
    if path.stat().st_size != pin["OriginalArchiveBytes"] or custody.sha(path) != pin["OriginalArchiveSha256"]:
        raise ValueError("AUTH_CUSTODY_ORIGINAL_ZIP_EXACT")
    validate_encrypted_archive(path, pin["OriginalRun"])
    asset = custody.upload(path, release["id"])
    digest = hashlib.sha256()
    count = custody.remote_readback(asset, digest)
    if count != pin["OriginalArchiveBytes"] or digest.hexdigest() != pin["OriginalArchiveSha256"]:
        raise ValueError("AUTH_CUSTODY_COMPLETE_REMOTE_READBACK")
    custody.validate_release(custody.api("releases/467685775"))
    receipt = dict(Study=pin["Study"], ActualRun=os.environ["GITHUB_RUN_ID"],
        ActualRevision=os.environ["GITHUB_SHA"], Original=pin, Asset=asset,
        CompleteRemoteOriginalZipReadback=True, DraftRemainsUnpublished=True,
        PrivateKeyAccessed=False, Decrypted=False, SemanticRestorationPerformed=False,
        NoActionsRetentionDependencyForCiphertextCopy=True, OriginalPoliciesReplayed=0,
        Orders=0, CloudActivated=False, ProductionDependencyIntroduced=False)
    (out / "custody-readback.json").write_text(json.dumps(receipt, indent=2) + "\n")
    print("EXACT_AUTHENTICATION_CIPHERTEXT_DURABLY_CONSERVED", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--work", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    try:
        preserve(args.work, args.out)
    except Exception:
        print("AUTHENTICATION_CIPHERTEXT_CUSTODY_FAILED_DETAILS_WITHHELD", flush=True)
        raise SystemExit(1)
