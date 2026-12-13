"""Targeted immutable conditional monetary restatement, never strategy replay."""
import argparse,collections,itertools,os,subprocess
from pathlib import Path
from decimal import Decimal as D
from . import owner_exposed_authority_source as source
from . import owner_annual_complete_monetary_readback as accepted
from . import owner_robust_successor_readback as common
from . import bounded_result_restore as bounded
from . import decimal96_monetary as d96
from .owner_priority_side_fx_readback import BOOKS
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_original_readback_authority import authority
from .verified_research_cache import sha
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
OUT=Path("evidence/priority-single-side-money")
REG=Path("ops/priority-single-side-money-20261213.json")
def check():
    p=read(REG)
    need(p["CandidatePositions"]==210 and p["BookClocks"]==207 and p["CompleteCandidateClocks"]==198 and
        p["OriginalStrategyReplays"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        not p["RealCredentialsAuthorized"] and not p["CloudActivated"],"PRIORITY_MONEY_SCOPE")
    return p
def prepare(work,targets):
    p=check();authority();source.OUT=OUT
    verified_download(16677107559,49116829930,"228ccfc48d11c8a3dbd387cc5747f9c938b7ffeb5e5cd25c96d07b54741e363f",targets)
    source.prepare(work,targets)
    original=work/"original-books"
    prefixes=("input-binding.json","registration.json","revision.txt","protected-cipher/")+tuple(b+"-money-" for b in BOOKS)
    members=accepted.restore_git(p["OriginalCommit"],"evidence/complete-cycle-joint-capital/",original,
        "DURABLE_SHA256SUMS",required_prefixes=prefixes)
    need((original/"revision.txt").read_text().strip()==p["OriginalRevision"] and
        subprocess.check_output(["git","hash-object",str(original/"input-binding.json")]).decode().strip()==p["OriginalBindingBlob"],
        "PRIORITY_ORIGINAL_BOOK_BINDING")
    protected=bounded.restore(original/"protected-cipher",original/"restored",os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),
        49028662541,"OWNER_COMPLETE_CYCLE_JOINT_CAPITAL_1",sha(original/"input-binding.json"),sha(original/"registration.json"),
        required_paths=[b+"-events.json" for b in BOOKS])
    need(set(protected)=={b+"-events.json" for b in BOOKS},"PRIORITY_PROTECTED_EVENTS")
    priority=work/"priority"
    pm=accepted.restore_git(p["PriorityCommit"],"evidence/priority-side-fx-readback/",priority,"SHA256SUMS")
    witness=work/"witness"
    wm=accepted.restore_git(p["WitnessCommit"],"evidence/exposed-monetary-witnesses/",witness,"SHA256SUMS",
        required_prefixes=tuple(b+"-exposed-witnesses.json" for b in BOOKS))
    write(work/"bindings.json",dict(Members=members,Protected=protected,Priority=pm,Witness=wm))
    (OUT/"priority-registration.json").write_bytes(REG.read_bytes())
def held_row(h):
    return dict(h,Units=D(str(h['Units'])),FloatingLiquidationEur=None if h['FloatingLiquidationEur'] is None else D(str(h['FloatingLiquidationEur'])))
def bind(work):
    p=check()
    b=read(work/"bindings.json");original=work/"original-books"
    for root,hashes in ((original,b["Members"]),(original/"restored",b["Protected"]),
        (work/"priority",b["Priority"]),(work/"witness",b["Witness"])):
        need(all(sha(root/n)==h for n,h in hashes.items()),"PRIORITY_MONEY_RESTORED_HASH")
    candidates=collections.defaultdict(dict)
    for row in read(work/"priority/priority-targets.json"):
        for x in row["PositionWitnesses"]:
            if x["TradeSideFreshCandidate"] is True and not x["FxUnknown"]:
                k=(x["Book"],x["At"]);need(x["Position"] not in candidates[k],"PRIORITY_DUPLICATE_CANDIDATE")
                candidates[k][x["Position"]]=x
    need(len(candidates)==207 and sum(map(len,candidates.values()))==210,"PRIORITY_CANDIDATE_ROSTER")
    result=[]
    for book in BOOKS:
        witnesses={(w["At"],w["Chain"]):w for w in read(work/"witness"/(book+"-exposed-witnesses.json")) if (book,w["At"]) in candidates}
        need(len(witnesses)==sum(k[0]==book for k in candidates),"PRIORITY_CLOCK_ROSTER")
        if not witnesses:continue
        held={};last=-1;sentinel=object()
        for e,r in itertools.zip_longest(accepted.array(original/"restored"/(book+"-events.json")),
            common.shards(original,book+"-money"),fillvalue=sentinel):
            need(e is not sentinel and r is not sentinel and e["At"]==r["At"] and e["Kind"]==r["Kind"] and
                e["PositionId"]==r["Id"] and e["At"]>=last,"PRIORITY_CAUSAL_EVENT_PROJECTION")
            last=e["At"];pid=e["PositionId"];kind=e["Kind"]
            if kind=="OPEN_FILL":
                need(pid not in held and e["Side"] in (-1,1) and e["ExecutionPrice"]>0 and e["Units"]>0,"PRIORITY_OPEN_IDENTITY")
                held[pid]=dict(Id=pid,Symbol=e["Symbol"],Side=e["Side"],Units=e["Units"],EntryPrice=e["ExecutionPrice"],
                    EntryAt=e["At"],SlippagePerSide=e["SlippagePerSide"])
            elif kind=="CLOSE_FILL":
                pos=held[pid];need(0<e["Units"]<=pos["Units"],"PRIORITY_RESIDUAL_VOLUME")
                if e["Units"]==pos["Units"]:del held[pid]
                else:pos["Units"]=d96.sub(pos["Units"],e["Units"])
            key=(r["At"],r["EventChainHash"])
            if key not in witnesses:continue
            w=witnesses.pop(key);want=candidates[(book,r["At"])]
            need([held_row(h) for h in w["Held"]]==[held_row(h) for h in r["HeldOperands"]] and w["FundingAuthorityKnown"] and w["FinalizedFundingComplete"] and
                r["FundingAuthorityKnown"] and r["Equity"] is None and r["Held"]==len(held) and
                set(held)=={p["Id"] for p in w["Held"]} and r["Pending"]==len(w["Pending"]),
                "PRIORITY_CAUSAL_HELD_CLOCK_BINDING")
            operands=[]
            for raw in w["Held"]:
                h=held_row(raw)
                pos=held[h["Id"]];need(pos["Symbol"]==h["Symbol"] and pos["Units"]==h["Units"],"PRIORITY_CAUSAL_HELD_OPERANDS")
                candidate=want.get(h["Id"])
                if candidate is not None:
                    need(candidate["Side"]==pos["Side"] and h["FloatingLiquidationEur"] is None,"PRIORITY_CAUSAL_SIDE_PARITY")
                operands.append(dict(pos,OriginalFloating=h["FloatingLiquidationEur"],RecoverCandidate=candidate is not None))
            result.append(dict(Book=book,At=r["At"],Chain=r["EventChainHash"],Cash=r["CashAfter"],PendingCount=r["Pending"],
                FundingComplete=w["FinalizedFundingComplete"],FundingAuthorityKnown=r["FundingAuthorityKnown"],Held=operands))
            if not witnesses:break
        need(not witnesses,"PRIORITY_UNMATCHED_CLOCK")
    need(len(result)==207 and sum(x["RecoverCandidate"] for r in result for x in r["Held"])==210,"PRIORITY_FINAL_OPERANDS")
    write(work/"model-input/priority-book-clocks.json",result)
    write(OUT/"causal-binding.json",dict(OriginalCommit=p["OriginalCommit"],OriginalRevision=p["OriginalRevision"],
        PriorityCommit=p["PriorityCommit"],WitnessCommit=p["WitnessCommit"],ProtectedEventHashes=b["Protected"],
        PrivateOperandSha256=sha(work/"model-input/priority-book-clocks.json"),BookClocks=207,CandidatePositions=210,
        SideBoundToCausalOpenFill=True,PartialCloseVolumesReconstructed=True,OriginalCashAndFundingPreserved=True))
def evaluate(work):
    check();need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"PRIORITY_OFFLINE_NO_CREDENTIALS")
    model=work/"model-input";manifest=read(model/"manifest.json");binding=read(OUT/"input-binding.json")
    need(manifest==binding["OriginalConsumerManifest"] and all(sha(model/n)==h for n,h in manifest["Files"].items() if n!="cycle-bank.json"),
        "PRIORITY_ORIGINAL_TICK_CACHE_BINDING")
    bind(work)
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll","--priority-single-side-money",str(model),str(OUT)],check=True)
    s=read(OUT/"summary.json");need(0<=s["RecoveredConditionalFloating"]<=210 and 0<=s["CompleteConditionalBookClocks"]<=198 and
        s["OriginalStrategyReplays"]==s["Orders"]==0 and not s["ContinuousDrawdownCertified"],"PRIORITY_MONEY_RESULT_SCOPE")
    print("PRIORITY_MONEY_RESULT",s,flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"])
    a.add_argument("--work",type=Path);a.add_argument("--targets",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work,v.targets)
    else:evaluate(v.work)
