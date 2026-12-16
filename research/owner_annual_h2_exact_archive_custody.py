"""Recover the exact #1230 ZIP, without rerunning its evaluation.
The original ZIP (including large receipts and existing ciphertext) is itself
sealed in the established bounded custody format. No plaintext enters Git.
"""
import argparse, hashlib, json, os, tempfile, zipfile
from pathlib import Path, PurePosixPath
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha, seal_files
from .custody_new import derive_recipient
from . import bounded_result_restore as bounded
from . import owner_annual_complete_monetary_readback as accepted
from . import owner_annual_h2_renewal_readback as previous
from .owner_earlier_lifecycle_digest_recovery import verified_download

REG=Path("ops/annual-h2-exact-archive-custody-20261216.json")
PIN={"Study":"OWNER_ANNUAL_H2_EXACT_ARCHIVE_CUSTODY_1","SourceRun":49775492110,"SourceJob":153345484046,"SourceRevision":"ae35dc593fa5e5577d1ae6e1f22034ea950dc0b7","Artifact":16990581283,"ArchiveBytes":352874016,"ArchiveSha256":"753a28f9d4a54d8f037014f3f2b96eb35bc7654c84e3315b66fe57d90ba5b119","OriginalStudy":"OWNER_ANNUAL_H2_OBSERVER_RENEWAL_1","OriginalPoliciesReplayed":0,"SourceBrokerRequests":0,"Orders":0,"CloudActivated":False,"CapitalResets":0,"Qualification":False}
ROOT="evidence/annual-h2-exact-archive-custody/"
BRANCH="evidence/annual-h2-exact-archive-custody-16990581283"
READBACK="evidence/annual-h2-exact-archive-readback-16990581283"

def safe_name(n):
    p=PurePosixPath(n)
    need(bool(n) and not p.is_absolute() and ".." not in p.parts and
         n==p.as_posix() and "\\" not in n, "ANNUAL_ARCHIVE_SAFE_NAME")
    return n

def inventory(archive):
    with zipfile.ZipFile(archive) as z:
        names=z.namelist()
        need(len(names)==len(set(names)), "ANNUAL_ARCHIVE_DUPLICATE_MEMBER")
        members={}
        for i in z.infolist():
            safe_name(i.filename.rstrip("/"))
            if i.is_dir(): continue
            with z.open(i) as s:
                digest=hashlib.file_digest(s,"sha256").hexdigest()
            members[i.filename]={"Bytes":i.file_size,"Sha256":digest}
        expected={}
        for line in z.read("SHA256SUMS").decode("utf-8").splitlines():
            digest,name=line.split("  ",1)
            name=safe_name(name.removeprefix("./"))
            need(name not in expected and len(digest)==64, "ANNUAL_ARCHIVE_MANIFEST_UNIQUE")
            expected[name]=digest
        need(expected=={n:v["Sha256"] for n,v in members.items() if n!="SHA256SUMS"},
             "ANNUAL_ARCHIVE_MANIFEST_COMPLETE_EXACT")
        return members

def validate(archive):
    need(archive.stat().st_size==PIN["ArchiveBytes"] and sha(archive)==PIN["ArchiveSha256"],
         "ANNUAL_ARCHIVE_ORIGINAL_BYTES")
    members=inventory(archive)
    need("donor-transfer-receipts.json" in members and "summary.json" in members
         and "registration.json" in members and "revision.txt" in members,
         "ANNUAL_ARCHIVE_REQUIRED_MEMBERS")
    with zipfile.ZipFile(archive) as z:
        need(z.read("revision.txt").decode().strip()==PIN["SourceRevision"] and
             json.loads(z.read("registration.json"))["Study"]==PIN["OriginalStudy"],
             "ANNUAL_ARCHIVE_SOURCE_IDENTITY")
    return members

def check():
    need(read(REG)==PIN, "ANNUAL_ARCHIVE_REGISTRATION")
    # Positive and negative exact manifest fixture, no real data or credentials.
    with tempfile.TemporaryDirectory() as td:
        path=Path(td)/"fixture.zip"
        raw=b"original\x00bytes\n"
        for good in (True,False):
            with zipfile.ZipFile(path,"w") as z:
                z.writestr("a",raw)
                z.writestr("SHA256SUMS",hashlib.sha256(raw if good else b"wrong").hexdigest()+"  ./a\n")
            if good:
                need(inventory(path)["a"]["Bytes"]==len(raw),"ANNUAL_ARCHIVE_FIXTURE")
            else:
                from .guard import CaptureContractError
                try: inventory(path)
                except CaptureContractError as e:
                    need(str(e)=="ANNUAL_ARCHIVE_MANIFEST_COMPLETE_EXACT","ANNUAL_ARCHIVE_NEGATIVE_REASON")
                else: raise AssertionError("ANNUAL_ARCHIVE_INVALID_MANIFEST_ACCEPTED")

def conserve(work):
    check()
    job=previous.source_job("evaluate")
    need(job["id"]==PIN["SourceJob"] and job["conclusion"]=="success",
         "ANNUAL_ARCHIVE_ORIGINAL_EVALUATE")
    a=previous.artifact("annual-h2-observer-renewal")
    need(a["id"]==PIN["Artifact"] and a["size_in_bytes"]==PIN["ArchiveBytes"]
         and a["digest"]=="sha256:"+PIN["ArchiveSha256"],"ANNUAL_ARCHIVE_ARTIFACT_IDENTITY")
    need(previous.branch_commit(BRANCH) is None,"ANNUAL_ARCHIVE_NO_OVERWRITE")
    work.mkdir(parents=True,mode=0o700,exist_ok=False)
    archive=work/"original.zip"
    verified_download(PIN["Artifact"],PIN["SourceRun"],PIN["ArchiveSha256"],
                      work/"original",archive_copy=archive)
    members=validate(archive)
    root=Path(ROOT);root.mkdir(parents=True,exist_ok=False)
    (root/"registration.json").write_bytes(REG.read_bytes())
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    public,_=derive_recipient(key)
    run=os.environ["GITHUB_RUN_ID"]
    receipt=seal_files([(archive,"original.zip")],root/"protected-cipher",public,
                       run,PIN["Study"],PIN["ArchiveSha256"],protocol_sha=sha(REG))
    need(receipt["Files"][0]["Sha256"]==PIN["ArchiveSha256"] and
         receipt["Files"][0]["Bytes"]==PIN["ArchiveBytes"],"ANNUAL_ARCHIVE_SEALED_IDENTITY")
    need(all(p.stat().st_size<100*1024*1024 for p in (root/"protected-cipher").iterdir()),
         "ANNUAL_ARCHIVE_GIT_FILE_LIMIT")
    write(root/"binding.json",dict(**PIN,CustodyRun=run,ProtocolSha256=sha(REG),
                                   Members=members,EncryptedOnly=True))
    previous.durable_push(root,BRANCH)

def readback(work):
    check()
    commit=previous.branch_commit(BRANCH)
    need(commit is not None,"ANNUAL_ARCHIVE_DURABLE_BRANCH")
    work.mkdir(parents=True,mode=0o700,exist_ok=False)
    folder=work/"durable"
    accepted.restore_git(commit,ROOT,folder,"DURABLE_SHA256SUMS")
    b=read(folder/"binding.json")
    need(all(b[k]==v for k,v in PIN.items()) and b["EncryptedOnly"] and
         b["ProtocolSha256"]==sha(folder/"registration.json")==sha(REG) and
         b["CustodyRun"]==os.environ["GITHUB_RUN_ID"],"ANNUAL_ARCHIVE_READBACK_BINDING")
    got=bounded.restore(folder/"protected-cipher",work/"clear",
         os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),b["CustodyRun"],PIN["Study"],
         PIN["ArchiveSha256"],b["ProtocolSha256"],required_paths=["original.zip"])
    need(got=={"original.zip":PIN["ArchiveSha256"]} and
         validate(work/"clear/original.zip")==b["Members"],"ANNUAL_ARCHIVE_EXACT_READBACK")
    root=Path("evidence/annual-h2-exact-archive-readback")
    root.mkdir(parents=True,exist_ok=False)
    write(root/"readback.json",dict(**b,SourceCommit=commit,ExactArchiveRestored=True,
          AllMembersRehashed=True,DistinctRunner=True))
    previous.durable_push(root,READBACK)

if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("stage",choices=["check","conserve","readback"])
    p.add_argument("--work",type=Path)
    args=p.parse_args()
    if args.stage=="check": check()
    else:
        need(args.work is not None,"ANNUAL_ARCHIVE_WORK_REQUIRED")
        {"conserve":conserve,"readback":readback}[args.stage](args.work)
