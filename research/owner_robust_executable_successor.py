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
BOOKS=("ROBUST_DIRECT","ROBUST_GRAPH","ROBUST_GRAPH_MANAGEMENT")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_ROBUST_EXECUTABLE_SUCCESSOR_1" and p["SourceRun"]==48980810911 and
        p["SourceRevision"]=="cc821c49bee7219d558db745c9a0c68fe87b3fa2" and
        p["From"]==1727740800000 and p["Until"]==1733011200000 and p["InitialCapitalEurPerAlternative"]==300 and
        p["CapitalResets"]==p["OriginalStrategiesReplayed"]==p["OriginalModelsRefitted"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        not p["HistoricalTermsCertified"] and not p["PortfolioQualified"],"ROBUST_SUCCESSOR_SCOPE")
    return p
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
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
    files=bounded.restore(root/"prepared-input-cache",work,key,p["SourceRun"],"OWNER_ANNUAL_MONETARY_CAUSES_1",
        sha(root/"input-binding.json"),sha(root/"registration.json"))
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
    p=check()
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
    root=work/"protected"
    if not root.is_dir():return
    p=check();public,_=derive_recipient(os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode())
    paths=sorted(root.glob("*.json"))
    if not paths:return
    complete=(OUT/"summary.json").is_file()
    receipt=seal_files([(f,f.name) for f in paths],OUT/"protected-cipher",public,os.environ["GITHUB_RUN_ID"],p["Study"],
        sha(OUT/"input-binding.json"),complete=complete,protocol_sha=sha(REG))
    write(OUT/"protected-preservation.json",dict(Complete=complete,Files=len(paths),ProtectedOriginalsPreserved=True,
        LedgerPreservationIndependentOfAuxiliaryProjection=True,KeyDurabilityCertified=False,Orders=0))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","seal"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="seal":seal(v.work)
    else:evaluate(v.work)
