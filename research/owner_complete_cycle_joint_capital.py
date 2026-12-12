"""Registered complete-cycle learning and common-capital joint decisions.
Reuse immutable normalized inputs and actual mature complete monetary episodes.
"""
import argparse,hashlib,os,shutil,subprocess
from pathlib import Path
from . import owner_annual_complete_monetary_readback as accepted
from . import owner_robust_executable_successor as shared
from . import bounded_result_restore as bounded
from .custody_new import derive_recipient
from .verified_research_cache import sha,seal_files
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/complete-cycle-joint-capital-20261212.json")
OUT=Path("evidence/complete-cycle-joint-capital")
BOOKS=("MIN_PROXY_PRIOR","JOINT_PRIOR","JOINT_MATCHED_PRIOR","JOINT_CONTEXT","JOINT_CYCLE","JOINT_CYCLE_MANAGEMENT")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_COMPLETE_CYCLE_JOINT_CAPITAL_1" and p["SourceCommit"]=="af937a7d762930e317a94e657afe87d33d7cdde1" and
        p["SourceRun"]==48985028905 and p["SourceCacheCommit"]=="618cd28acab933218db1be0d71b5a2ce77911e9f" and
        p["From"]==1727740800000 and p["Until"]==1733011200000 and p["InitialCapitalEurPerAlternative"]==300 and
        tuple(p["Books"])==BOOKS and p["CapitalResets"]==p["OriginalStrategiesReplayed"]==p["OriginalModelsRefitted"]==
        p["SourceBrokerRequests"]==p["Orders"]==0 and not p["HistoricalTermsCertified"] and not p["PortfolioQualified"],
        "JOINT_CYCLE_SCOPE")
    return p
def bank(original,restored,members,protected):
    name="ROBUST_GRAPH";closed=read(original/(name+"-closed.json"))
    need(len(closed)==542 and all(r["CompletesRoundTrip"] for r in closed),"CYCLE_REFERENCE_COMPLETE_EPISODES")
    gaps=read(original/(name+"-funding-authority.json"))["Witnesses"];unsettled={r["PositionId"] for r in gaps}
    need(unsettled=={"ROBUST_GRAPH-P67371"},"CYCLE_EXPLICIT_UNSETTLED_REFERENCE")
    requests={};opens={}
    for e in accepted.array(restored/(name+"-events.json")):
        if e["Kind"]=="REQUEST_OPEN":requests[e["PositionId"]]=e
        elif e["Kind"]=="OPEN_FILL":opens[e["PositionId"]]=e
    metadata={}
    for item in read(original/(name+"-admissions-index.json")):
        path=original/item["File"];need(sha(path)==item["Sha256"],"CYCLE_REFERENCE_ADMISSION_SHA")
        rows=list(accepted.array(path));need(len(rows)==item["Rows"],"CYCLE_REFERENCE_ADMISSION_COUNT")
        for r in rows:
            if r["Decision"] not in ("ROBUST_FILL_DISTRIBUTION_REVALIDATION","ROBUST_FILL_OVERLAPPING_GATES"):continue
            key=(r["Symbol"],r["At"],r["Units"]);cell=metadata.setdefault(key,{})
            if r["Decision"]=="ROBUST_FILL_DISTRIBUTION_REVALIDATION":cell["H"]=r["H"]
            else:cell.update(Risk=r["NewRiskEur"],FundingKnown=r["FundingKnown"],FundingHistoryAllowsOpen=r["FundingHistoryAllowsOpen"])
    result=[]
    for c in closed:
        pid=c["PositionId"];o=opens[pid];request=requests[pid]
        need(o["At"]==c["OpenedAt"] and o["Units"]==c["Units"] and o["Symbol"]==c["Symbol"] and
            request["At"]<o["At"] and request["Side"]==o["Side"] and request["Units"]==o["Units"],"CYCLE_NATIVE_ENTRY_BINDING")
        if pid in unsettled:continue
        row=metadata[(c["Symbol"],o["At"],o["Units"])]
        need(row["Risk"]>0 and row["FundingKnown"] and row["FundingHistoryAllowsOpen"] and row["H"] in (1,2) and
            all(c[k] is not None for k in ("SpreadEur","SlippageEur","ConversionEur")),"CYCLE_COMPLETE_MONETARY_OPERANDS")
        evidence=hashlib.sha256((members[name+"-closed.json"]+protected[name+"-events.json"]+pid).encode()).hexdigest()
        result.append(dict(Id=pid,Symbol=c["Symbol"],Side=o["Side"],Horizon=row["H"],OriginAt=request["At"],
            OpenedAt=o["At"],ClosedAt=c["ClosedAt"],AvailableAt=c["ClosedAt"],Units=c["Units"],InitialRiskEur=row["Risk"],
            GrossEur=c["GrossEur"],SpreadEur=c["SpreadEur"],SlippageEur=c["SlippageEur"],CommissionsEur=c["CommissionsEur"],
            ConversionEur=c["ConversionEur"],SignedFinancingEur=-c["FinancingEur"],NetEur=c["NetEur"],
            BookDomain="DECLARED_CURRENT_TERMS_MODEL_REPLAY",PolicySource="IMMUTABLE_ROBUST_GRAPH_V1",
            EvidenceSha256=evidence,MonetaryComplete=True,CurrentPolicy=False))
    need(len(result)==541 and len({r["Id"] for r in result})==541,"CYCLE_ONE_UNSETTLED_EPISODE_EXCLUDED_NOT_IMPUTED")
    return result
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes());key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    original=work/"reference"
    members=accepted.restore_git(p["SourceCommit"],"evidence/robust-executable-successor/",original,"DURABLE_SHA256SUMS")
    protected=bounded.restore(original/"protected-cipher",work/"reference-native",key,p["SourceRun"],
        "OWNER_ROBUST_EXECUTABLE_SUCCESSOR_1",sha(original/"input-binding.json"),sha(original/"registration.json"),
        required_paths=["ROBUST_GRAPH-events.json"])
    cycles=bank(original,work/"reference-native",members,protected)
    write(OUT/"reference-complete-cycles.json",cycles)
    source=work/"prepared-source"
    source_members=accepted.restore_git(p["SourceCacheCommit"],"evidence/annual-monetary-causes/",source,"DURABLE_SHA256SUMS")
    inputs=shared.restore_inputs(source/"prepared-input-cache",work,key,48980810911,"OWNER_ANNUAL_MONETARY_CAUSES_1",
        sha(source/"input-binding.json"),sha(source/"registration.json"))
    model=work/"model-input";manifest=read(model/"manifest.json")
    need(manifest["From"]==p["From"] and manifest["Until"]==p["Until"] and all(sha(model/n)==d for n,d in manifest["Files"].items()),
        "JOINT_CACHE_SOURCE_CONTRACT")
    write(model/"cycle-bank.json",cycles);manifest["Files"]["cycle-bank.json"]=sha(model/"cycle-bank.json")
    manifest.update(Policy="COMPLETE_CYCLE_JOINT_CAPITAL_V2",ContextMode="UNCONDITIONAL",SegmentFrom=p["From"],
        RegistrationSha256=sha(REG),ExecutionStudy=p["Study"])
    write(model/"manifest.json",manifest)
    write(OUT/"input-binding.json",dict(Study=p["Study"],ConsumerManifest=manifest,ProtectedInputFiles=inputs,
        ReferenceSourceCommit=p["SourceCommit"],ReferenceSourceRun=p["SourceRun"],ReferenceMembers=members,
        ReferenceProtectedFiles=protected,ReferenceCycles=len(cycles),ExcludedUnsettledCycles=1,
        SourceCacheCommit=p["SourceCacheCommit"],SourceCacheMembers=source_members,RegistrationSha256=sha(REG),
        OriginalModelsRefitted=0,OriginalStrategiesReplayed=0,CanonicalTicksDecoded=0,SourceBrokerRequests=0,
        LabelAuthority="IMMUTABLE_REALIZED_COMPLETE_MODEL_CYCLES_NOT_HISTORICAL_BROKER_CERTIFICATION"))
    shutil.rmtree(original);shutil.rmtree(work/"reference-native");shutil.rmtree(source)
def evaluate(work):
    p=check();model=work/"model-input"
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"JOINT_CREDENTIAL_FREE")
    manifest=read(model/"manifest.json")
    need(manifest["RegistrationSha256"]==sha(REG) and all(sha(model/n)==d for n,d in manifest["Files"].items()),"JOINT_CONSUMER_PREFLIGHT")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll","--joint-cycle",str(model),str(OUT)],check=True)
    s=read(OUT/"summary.json")
    need(tuple(b["Name"] for b in s["Books"])==BOOKS and s["CapitalResets"]==s["Orders"]==0 and
        s["InitialCapitalEurPerAlternative"]==300 and not s["AnnualQualification"],"JOINT_RESULT_SCOPE")
    for book in s["Books"]:print("JOINT_COMPLETE_CYCLE_BOOK",book,flush=True)
def seal(work):
    root=work/"model-input/protected"
    if not root.is_dir():return
    p=check();paths=sorted(root.glob("*.json"))
    if not paths:return
    public,_=derive_recipient(os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode())
    complete=(OUT/"summary.json").is_file()
    seal_files([(f,f.name) for f in paths],OUT/"protected-cipher",public,os.environ["GITHUB_RUN_ID"],p["Study"],
        sha(OUT/"input-binding.json"),complete=complete,protocol_sha=sha(REG))
    write(OUT/"protected-preservation.json",dict(Complete=complete,Files=len(paths),ProtectedOriginalsPreserved=True,
        LedgerPreservationIndependentOfAuxiliaryProjection=True,KeyDurabilityCertified=False,Orders=0))
def literal():
    check();shared.literal();bounded.literal()
    print("JOINT_COMPLETE_CYCLE_CONSUMER_INVENTORY_FRESH_ROOT_AND_TYPED_SOURCE_PREFLIGHT_PASS")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","literal","prepare","evaluate","seal"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="literal":literal()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="seal":seal(v.work)
    else:evaluate(v.work)
