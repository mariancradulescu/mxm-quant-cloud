"""Distinct authorized readback of an immutable custody commit. Output aggregate only."""
import argparse
import os
from pathlib import Path
from . import owner_annual_h2_exact_archive_custody as original
from . import owner_annual_h2_cost_exact_readback as cost
from .bounded_exact_json import write
from .decode import need

SOURCE_COMMIT = "2f60e98dad2679978b2e32e9f991e784fc0fc8f2"
SOURCE_RUN = "49789284327"
SOURCE_PROTOCOL = "2e7c57155d7fe443f50a8e601a82197d052e36a089b4f0e6ade81b2b877bcdde"
STUDY = "OWNER_ANNUAL_H2_EXACT_COST_COMPONENT_READBACK_1"

def execute(work, output):
    original.check()
    cost.fixture()
    work.mkdir(parents=True, mode=0o700, exist_ok=False)
    folder = work / "durable"
    original.accepted.restore_git(SOURCE_COMMIT, original.ROOT, folder, "DURABLE_SHA256SUMS")
    b = original.read(folder / "binding.json")
    need(all(b[k] == v for k,v in original.PIN.items()) and b["EncryptedOnly"] is True
         and b["ProtocolSha256"] == original.sha(folder / "registration.json") == SOURCE_PROTOCOL
         and b["CustodyRun"] == SOURCE_RUN and len(b["Members"]) == 4981,
         "COST_READBACK_PINNED_CUSTODY")
    got = original.bounded.restore(folder / "protected-cipher", work / "clear",
        os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(), SOURCE_RUN, original.PIN["Study"],
        original.PIN["ArchiveSha256"], SOURCE_PROTOCOL, required_paths=["original.zip"])
    archive = work / "clear" / "original.zip"
    need(got == {"original.zip": original.PIN["ArchiveSha256"]} and
         original.validate(archive) == b["Members"], "COST_READBACK_EXACT_ARCHIVE")
    result = cost.read_archive(archive)
    output.parent.mkdir(parents=True, exist_ok=True)
    need(not output.exists(), "COST_READBACK_NO_OVERWRITE")
    write(output, dict(Study=STUDY, CustodyCommit=SOURCE_COMMIT, CustodyRun=SOURCE_RUN,
         ExactArchiveRestored=True, AllMembersRehashed=True, OriginalPoliciesReplayed=0,
         Orders=0, CapitalResets=0, **result))

if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--work", type=Path, required=True)
    p.add_argument("--output", type=Path, required=True)
    v = p.parse_args()
    execute(v.work, v.output)
