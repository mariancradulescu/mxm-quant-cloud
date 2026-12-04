"""New native quote recovery and frozen monetary restatement; never a policy replay."""
import argparse,collections,gzip,json,os,subprocess,time
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from . import owner_held_equity_recovery as collector
from . import source_history_universe as src
from . import owner_eer1_source as eer
from .owner_readonly_auth import authenticate
from .p05_safe_transport import P05ReadOnlyTransport
from .custody_new import checked_public
from .custody import unseal_new
from . import owner_common_book_interruption as base
from . import owner_common_family_components as components
from . import owner_estate_frozen_recovery as frozen
from .owner_net10_frozen_equity_supplement import append_registry
from .owner_earlier_lifecycle_digest_recovery import verified_download
REG=Path("ops/common-book-valuation-recovery-20261204.json")
OUT=Path("evidence/common-valuation-recovery");CAP=Path("common-valuation-protected")
PINS={0:(15855288739,"296e6e1959fbec3ee4d24946b51a40127b714a03708b83c807f1501c9487993d"),
      2:(15854936883,"119a0e15ab5cdffbdcde3ce88833b74923a62099923d537117e592195bbfe0e1")}
def registered():
    p=read(REG)
    need(p["Study"]=="OWNER_COMMON_BOOK_TARGETED_VALUATION_RECOVERY_1" and p["OriginalEconomicRun"]==47361318773 and
        p["SourceSha256"]==components.SOURCE and p["Costs"]==[0,2] and p["Minutes"]==[0] and
        p["Orders"]==p["OriginalPoliciesReplayed"]==0 and not p["CloudActivated"],"COMMON_RECOVERY_SCOPE")
    return p
def targets():
    p=registered();demands=collections.defaultdict(set)
    for r in p["Demands"]:
        name="EURUSD" if r["Reason"].startswith("MISSING_QUOTE_CONVERSION:USD") else r["Symbol"]
        for at in r["Clocks"]:demands[name,at].add(r["Symbol"]+"/"+r["Reason"])
    # A newest-prefix query is shared by every family, alternative and held position needing the same symbol/clock.
    return [dict(Symbol=n,Mode="CLOSED_PREFIX",Session=at,From=at-345600000,Through=at,Clocks=[at],
        Uses=sorted(uses)) for (n,at),uses in sorted(demands.items())]
def capture():
    p=registered();rid=os.environ["GITHUB_RUN_ID"];groups=targets()
    need(os.environ["GITHUB_EVENT_NAME"]=="push" and os.environ["GITHUB_REF"]=="refs/heads/main" and
        os.environ["GITHUB_RUN_ATTEMPT"]=="1","COMMON_CAPTURE_CONTEXT")
    t=P05ReadOnlyTransport(response_timeout=20);coverage=[]
    try:
        account=authenticate(t);need(src.original_account(account),"COMMON_CAPTURE_ACCOUNT")
        src.MAX_REQUESTS=p["CapturePageBudget"];journal=src.Journal(t,account);journal.deadline=time.monotonic()+1200
        rows=collector.collect(journal,account,groups,coverage,page_budget=p["CapturePageBudget"])
    finally:t.close()
    CAP.mkdir();seal=eer.seal(CAP/"packets.sealed",dict(Study=p["Study"],RunId=rid,
        RegistrationSha256=sha(REG),Targets=groups,Rows=rows,Coverage=coverage,Packets=journal.packets),
        checked_public(Path("new-recipient-output"),rid),rid)
    write(CAP/"receipt.json",dict(Study=p["Study"],RunId=rid,RegistrationSha256=sha(REG),sealed=seal,
        Requests=len(journal.packets),DistinctTargets=len(groups),Orders=0,CloudActivated=False))
    print("AUTHENTIC_COMMON_VALUATION_CAPTURE",len(groups),len(journal.packets),flush=True)
def prepare(work,cost,capture_run=None):
    p=registered();rid=str(capture_run or os.environ["GITHUB_RUN_ID"]);receipt=read(CAP/"receipt.json")
    payload=eer.unpack(CAP,receipt["sealed"],os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),rid)
    need(payload["RegistrationSha256"]==sha(REG) and payload["Targets"]==targets() and payload["RunId"]==rid,"COMMON_CAPTURE_BINDING")
    packets=payload["Packets"];account=src.decode(packets[0]["reqType"],packets[0]["req"]).ctidTraderAccountId
    need(src.original_account(account),"COMMON_PACKET_ACCOUNT")
    journal=src.ReadbackJournal(packets);coverage=[]
    rows=collector.collect(journal,account,payload["Targets"],coverage,page_budget=p["CapturePageBudget"])
    need(rows==payload["Rows"] and coverage==payload["Coverage"] and journal.index==len(packets)==receipt["Requests"],"COMMON_EXACT_PACKET_READBACK")
    prefixes=[dict(Symbol=r["Symbol"],Side=r["Side"],Witness=r["Witness"],EvidenceSha256=receipt["sealed"]["plainSha256"])
        for r in rows if r["Witness"]["Status"]=="AUTHENTIC_LATEST_PREFIX"]
    OUT.mkdir(parents=True,exist_ok=True)
    write(OUT/"new-authentic-valuation-registry.json",dict(Rows=prefixes))
    write(OUT/"source-recovery.json",dict(Study=p["Study"],RunId=rid,PacketsReconciled=len(packets),DistinctTargets=len(payload["Targets"]),
        AuthenticPrefixes=len(prefixes),Coverage=coverage,NewEquityValuesNotYetDemonstrated=True,Orders=0,CloudActivated=False))
    base.prepare(work);paths=read(work/"paths.json")
    updated=work/"updated-registry.json";append_registry(Path(paths["Registry"]),updated,prefixes)
    paths["UpdatedRegistry"]=str(updated.resolve());write(work/"paths.json",paths)
    aid,digest=PINS[cost];archive=work/"original-archive";verified_download(aid,p["OriginalEconomicRun"],digest,archive)
    report=archive/"evidence/common-book-interruption/result.json";raw=read(report)
    need(raw["SourceSha256"]==components.SOURCE and raw["ProtocolSha256"]=="1be58e172aef99a08f9848adfaf64c04efdf6bae36ab66af12fc7afffccb9b24" and
        raw["Stress"]==(0 if cost==0 else 1) and not raw["PriorProcessMemoryLost"],"COMMON_ORIGINAL_REPORT")
    protected=archive/"common-book-interruption-protected";public=read(protected/"checkpoint-receipt.json")
    need(public["ManifestCipherSha256"]==sha(protected/"manifest.sealed"),"COMMON_MANIFEST_CIPHER")
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    manifest=json.loads(gzip.decompress(unseal_new((protected/"manifest.sealed").read_bytes(),key,str(p["OriginalEconomicRun"]))))
    need(manifest["SourceSha256"]==components.SOURCE and manifest["ProtocolSha256"]==raw["ProtocolSha256"] and manifest["Complete"],"COMMON_ORIGINAL_CHECKPOINT")
    files={f["Path"]:f for f in manifest["Files"]};cases=[]
    for b in raw["CommonBooks"]:
        if b["Id"].startswith("CASH"):continue
        cp=work/(b["Id"]+".json")
        frozen.decrypt_file(files["checkpoints/TERMINAL/"+b["Id"]+".json"],protected,cp,key,str(p["OriginalEconomicRun"]))
        cases.append(dict(Id=b["Id"],Checkpoint=str(cp.resolve())))
    paths.update(OriginalReport=str(report.resolve()),Cases=cases);write(work/"paths.json",paths)
def evaluate(work,cost):
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN")),"COMMON_RESTATE_NO_CREDENTIALS")
    paths=read(work/"paths.json");root=Path(paths["Root"]);results=[]
    env=dict(os.environ,MXM_ECONOMIC_BOTH_COVERED_HELD_MARKS="1",MXM_ECONOMIC_FROZEN_MARKET_TIME_PREFIX="1",
        MXM_ECONOMIC_FROZEN_WALL_TIME_FX="1",MXM_ECONOMIC_COMPACT_REGISTRY="1",MXM_ECONOMIC_STREAM_REGISTRY="1")
    for item in paths["Cases"]:
        target=OUT/(item["Id"]+"-equity.json")
        subprocess.run(["dotnet",str(Path("research/GlobalInnovation/bin/Release/net10.0/Mxm.Replay.dll").resolve()),"--frozen",
            str(root/"source.json"),str(root/"verified-protection"),paths["UpdatedRegistry"],item["Checkpoint"],
            paths["OriginalReport"],item["Id"],str(target)],env=env,check=True)
        r=read(target);results.append(dict(Id=item["Id"],UnknownBefore=r["UnknownBefore"],UnknownAfter=r["UnknownAfter"],
            RecoveredEquityPoints=r["RecoveredEquityPoints"],CashEur=r["CashEur"],EventChainHash=r["EventChainHash"]))
    write(OUT/"summary.json",dict(Study=registered()["Study"],Cost=cost,Results=results,
        NewlyRecoveredEquityPoints=sum(r["RecoveredEquityPoints"] for r in results),OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","capture","prepare","evaluate"])
    a.add_argument("--work",type=Path);a.add_argument("--cost",type=int,choices=[0,2]);x=a.parse_args()
    if x.stage=="check":registered();print("COMMON_RECOVERY_TARGETS",len(targets()))
    elif x.stage=="capture":capture()
    elif x.stage=="prepare":prepare(x.work,x.cost)
    else:evaluate(x.work,x.cost)
