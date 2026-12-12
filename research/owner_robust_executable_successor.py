"""Registered materially different executable distribution/common-capital comparison.
Reuses the newly preserved source subset; no original strategy/model or A-G decode.
"""
import argparse,hashlib,os,shutil,subprocess
from pathlib import Path
from . import owner_annual_complete_monetary_readback as accepted
from . import bounded_result_restore as bounded
from .custody_new import derive_recipient
from .verified_research_cache import sha,seal_files
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/robust-executable-successor-20261212.json")
OUT=Path("evidence/robust-executable-successor")
RECOVERY=Path("ops/robust-executable-successor-recovery-20261212.json")
BOOKS=("ROBUST_DIRECT","ROBUST_GRAPH","ROBUST_GRAPH_MANAGEMENT")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_ROBUST_EXECUTABLE_SUCCESSOR_1" and p["SourceRun"]==48980810911 and
        p["SourceRevision"]=="cc821c49bee7219d558db745c9a0c68fe87b3fa2" and
        p["From"]==1727740800000 and p["Until"]==1733011200000 and p["InitialCapitalEurPerAlternative"]==300 and
        p["CapitalResets"]==p["OriginalStrategiesReplayed"]==p["OriginalModelsRefitted"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        not p["HistoricalTermsCertified"] and not p["PortfolioQualified"],"ROBUST_SUCCESSOR_SCOPE")
    if RECOVERY.exists():
        r=read(RECOVERY)
        need(r["RecoveryOf"]==48984185706 and r["Revision"]=="d5a8151dda350e2cb7cc1bcd8f4f27cdf924eb18" and
            r["Cause"]=="BOUNDED_RESTORE_FRESH_TARGET" and r["EconomicProtocolUnchanged"] and
            not r["ProtectionsRelaxed"],"ROBUST_SUCCESSOR_RECOVERY_BINDING")
    return p
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    if RECOVERY.exists():(OUT/"execution-recovery.json").write_bytes(RECOVERY.read_bytes())
    ref="refs/heads/evidence/annual-monetary-causes-"+str(p["SourceRun"])
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",ref],check=True)
    commit=subprocess.check_output(["git","rev-parse","FETCH_HEAD"]).decode().strip()
    root=work/"source-evidence"
    members=accepted.restore_git(commit,"evidence/annual-monetary-causes/",root,"DURABLE_SHA256SUMS")
    need((root/"revision.txt").read_text().strip()==p["SourceRevision"],"ROBUST_SOURCE_EXECUTION_REVISION")
    s=read(root/"summary.json");binding=read(root/"input-binding.json")
    need(s["Study"]=="OWNER_ANNUAL_MONETARY_CAUSES_1" and s["OriginalQuoteComparisons"]==s["ExactOriginalQuotesMatched"]>0 and
        sum(r["Cases"] for r in s["UnknownCases"])==427 and s["NonpositiveTargetCases"]==37 and
        s["Orders"]==0 and not s["PortfolioCounterfactualEvaluated"],"ROBUST_ORIGINAL_OPERAND_PARITY_REQUIRED")
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    files=restore_inputs(root/"prepared-input-cache",work,key,p["SourceRun"],"OWNER_ANNUAL_MONETARY_CAUSES_1",
        sha(root/"input-binding.json"),sha(root/"registration.json"))
    work=work/"model-input"
    m=read(work/"manifest.json")
    need(m["From"]==p["From"] and m["Until"]==p["Until"] and all(sha(work/n)==d for n,d in m["Files"].items()),
        "ROBUST_PREPARED_SOURCE_CONTRACT")
    original_manifest_sha=sha(work/"manifest.json")
    m.update(Policy="DAY_BALANCED_EXECUTABLE_DISTRIBUTION_V1",SegmentFrom=p["From"],RegistrationSha256=sha(REG),
        OriginalInputManifestSha256=original_manifest_sha,ExecutionStudy=p["Study"])
    write(work/"manifest.json",m)
    write(OUT/"input-binding.json",dict(SourceCommit=commit,SourceRun=p["SourceRun"],SourceRevision=p["SourceRevision"],
        SourceManifestSha256=original_manifest_sha,SourceEvidenceMembers=members,ProtectedInputFiles=files,
        RegistrationSha256=sha(REG),ConsumerManifest=m,NoCanonicalTickDecodeRepeated=True,OriginalModelsRefitted=0,
        OriginalStrategiesReplayed=0,SourceBrokerRequests=0))
    shutil.rmtree(root)
def evaluate(work):
    p=check();work=work/"model-input"
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"ROBUST_CREDENTIAL_FREE")
    m=read(work/"manifest.json")
    need(m["RegistrationSha256"]==sha(REG) and all(sha(work/n)==d for n,d in m["Files"].items()),"ROBUST_INPUT_PREFLIGHT")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll","--successor",str(work),str(OUT)],check=True)
    result=read(OUT/"summary.json")
    need([b["Name"] for b in result["Books"]]==list(BOOKS) and result["CapitalResets"]==result["Orders"]==0 and
        result["InitialCapitalEurPerAlternative"]==300 and not result["AnnualQualification"],"ROBUST_RESULT_SCOPE")
    for book in result["Books"]:print("ROBUST_EXECUTABLE_BOOK",book,flush=True)
def seal(work):
    root=work/"model-input/protected"
    if not root.is_dir():return
    p=check();public,_=derive_recipient(os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode())
    paths=sorted(root.glob("*.json"))
    if not paths:return
    complete=(OUT/"summary.json").is_file()
    receipt=seal_files([(f,f.name) for f in paths],OUT/"protected-cipher",public,os.environ["GITHUB_RUN_ID"],p["Study"],
        sha(OUT/"input-binding.json"),complete=complete,protocol_sha=sha(REG))
    write(OUT/"protected-preservation.json",dict(Complete=complete,Files=len(paths),ProtectedOriginalsPreserved=True,
        LedgerPreservationIndependentOfAuxiliaryProjection=True,KeyDurabilityCertified=False,Orders=0))

def restore_inputs(folder,work,key,run,study,source_sha,protocol_sha):
    # The enclosing workspace already holds authenticated source evidence.
    # The common restorer retains exclusive creation of its fresh child.
    return bounded.restore(folder,work/"model-input",key,run,study,source_sha,protocol_sha)
def literal():
    import tempfile
    from cryptography.hazmat.primitives import serialization
    from cryptography.hazmat.primitives.asymmetric import rsa
    from .guard import CaptureContractError
    with tempfile.TemporaryDirectory() as d:
        root=Path(d);work=root/"existing-work";work.mkdir()
        (work/"source-evidence").mkdir();sentinel=work/"source-evidence/preserved";sentinel.write_bytes(b"unchanged")
        source=root/"original";source.write_bytes(b'{"exact":"0.1234567890123456789012345678"}')
        key=rsa.generate_private_key(public_exponent=65537,key_size=2048)
        private=key.private_bytes(serialization.Encoding.PEM,serialization.PrivateFormat.PKCS8,serialization.NoEncryption())
        public=key.public_key().public_bytes(serialization.Encoding.PEM,serialization.PublicFormat.SubjectPublicKeyInfo)
        seal_files([(source,"h1/source.json")],root/"cipher",public,"1","FIXTURE","a"*64,complete=True,protocol_sha="b"*64)
        files=restore_inputs(root/"cipher",work,private,"1","FIXTURE","a"*64,"b"*64)
        need(files=={"h1/source.json":sha(source)} and (work/"model-input/h1/source.json").read_bytes()==source.read_bytes()
            and sentinel.read_bytes()==b"unchanged","ROBUST_EXISTING_WORKSPACE_FRESH_CHILD_EXACT")
        try:restore_inputs(root/"cipher",work,private,"1","FIXTURE","a"*64,"b"*64)
        except CaptureContractError as e:need(str(e)=="BOUNDED_RESTORE_FRESH_TARGET","ROBUST_DUPLICATE_TARGET_STAYS_REJECTED")
        else:raise AssertionError("ROBUST_RESTORE_OVERWRITE_ALLOWED")
    print("ROBUST_EXISTING_WORKSPACE_FRESH_CHILD_AND_DUPLICATE_TARGET_CONTRACT_PASS")

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","literal","prepare","evaluate","seal"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="literal":literal()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="seal":seal(v.work)
    else:evaluate(v.work)
