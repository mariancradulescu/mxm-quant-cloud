"""Recover the remaining common frozen-book clocks with one new quote target and conserved FX."""
import argparse,os,shutil,time
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from . import owner_common_valuation_recovery as parent
from . import owner_held_equity_recovery as collector
from . import owner_eer1_source as eer
from . import source_history_universe as src
from .owner_readonly_auth import authenticate
from .p05_safe_transport import P05ReadOnlyTransport
from .custody_new import checked_public
from .owner_net10_frozen_equity_supplement import append_registry
REG=Path("ops/common-book-valuation-residual-20261204.json")
CAP=Path("common-valuation-residual-protected")
OUT=Path("evidence/common-valuation-residual")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_COMMON_BOOK_RESIDUAL_VALUATION_RECOVERY_2" and p["ParentCaptureRun"]==47405016046 and
        len(p["Targets"])==1 and p["Targets"][0]["Symbol"]=="ETHUSD" and p["Targets"][0]["Through"]==1794677116332 and
        p["Costs"]==[0] and p["QuoteRequestsPlanned"]==2 and p["Orders"]==p["OriginalPoliciesReplayed"]==0 and not p["CloudActivated"],"RESIDUAL_SCOPE")
    need(sha(Path(p["ReuseOriginalFxRegistry"]))==p["ReuseOriginalFxSha256"],"REUSE_AUTHENTIC_ORIGINAL_FX")
    return p
def capture():
    p=check();rid=os.environ["GITHUB_RUN_ID"]
    need(os.environ["GITHUB_EVENT_NAME"]=="push" and os.environ["GITHUB_REF"]=="refs/heads/main" and
        os.environ["GITHUB_RUN_ATTEMPT"]=="1","RESIDUAL_READONLY_CONTEXT")
    t=P05ReadOnlyTransport(response_timeout=20);coverage=[]
    try:
        account=authenticate(t);need(src.original_account(account),"RESIDUAL_ACCOUNT")
        src.MAX_REQUESTS=4;journal=src.Journal(t,account);journal.deadline=time.monotonic()+300
        rows=collector.collect(journal,account,p["Targets"],coverage,page_budget=4)
    finally:t.close()
    need(len(journal.packets)==2,"RESIDUAL_TWO_QUOTE_REQUESTS")
    CAP.mkdir()
    sealed=eer.seal(CAP/"packets.sealed",dict(Study=p["Study"],RunId=rid,RegistrationSha256=sha(REG),Targets=p["Targets"],
        Rows=rows,Coverage=coverage,Packets=journal.packets),checked_public(Path("new-recipient-output"),rid),rid)
    write(CAP/"receipt.json",dict(Study=p["Study"],RunId=rid,sealed=sealed,Requests=2,Orders=0,CloudActivated=False))
    print("NEW_RESIDUAL_NATIVE_QUOTE_REQUESTS",len(journal.packets),flush=True)
def prepare(work):
    p=check();rid=os.environ["GITHUB_RUN_ID"];receipt=read(CAP/"receipt.json")
    data=eer.unpack(CAP,receipt["sealed"],os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),rid)
    need(data["RunId"]==rid and data["RegistrationSha256"]==sha(REG) and data["Targets"]==p["Targets"],"RESIDUAL_CAPTURE_BINDING")
    packets=data["Packets"];account=src.decode(packets[0]["reqType"],packets[0]["req"]).ctidTraderAccountId
    need(src.original_account(account),"RESIDUAL_READBACK_ACCOUNT")
    journal=src.ReadbackJournal(packets);coverage=[]
    rows=collector.collect(journal,account,p["Targets"],coverage,page_budget=4)
    need(rows==data["Rows"] and coverage==data["Coverage"] and journal.index==len(packets)==2,"RESIDUAL_EXACT_PACKET_READBACK")
    new=[dict(Symbol=r["Symbol"],Side=r["Side"],Witness=r["Witness"],EvidenceSha256=receipt["sealed"]["plainSha256"])
        for r in rows if r["Witness"]["Status"]=="AUTHENTIC_LATEST_PREFIX"]
    # Reverify the parent's 104 packets; no parent quote request is transmitted.
    parent.prepare(work,0,capture_run=p["ParentCaptureRun"])
    paths=read(work/"paths.json")
    known=read(Path(p["ReuseOriginalFxRegistry"]))["Rows"]
    updated=work/"residual-updated-registry.json";append_registry(Path(paths["UpdatedRegistry"]),updated,known+new)
    paths["UpdatedRegistry"]=str(updated.resolve());write(work/"paths.json",paths)
    OUT.mkdir(parents=True)
    write(OUT/"source-recovery.json",dict(Study=p["Study"],ActualRun=rid,ParentCaptureRun=p["ParentCaptureRun"],
        InheritedQuoteRequestsReplayed=104,NewAuthenticatedQuoteRequests=2,NewNativePrefixes=len(new),ReusedOriginalFxRows=len(known),
        ReusedOriginalFxSha256=p["ReuseOriginalFxSha256"],OriginalFxRecollected=False,SourceRegistrySha256=sha(updated),
        Orders=0,CloudActivated=False,OriginalPoliciesReplayed=0))
def evaluate(work):
    p=check()
    parent.evaluate(work,0)
    result=read(parent.OUT/"summary.json")
    rows=[]
    for r in result["Results"]:
        need(r["UnknownAfter"]<=p["PreviousUnknownPerBook"],"RESIDUAL_NO_LOST_PRIOR_RECOVERY")
        rows.append(dict(r,AdditionalAfterParent=p["PreviousUnknownPerBook"]-r["UnknownAfter"]))
    for f in parent.OUT.iterdir():
        if f.is_file():shutil.copyfile(f,OUT/("parent-source-recovery.json" if f.name=="source-recovery.json" else f.name))
    write(OUT/"summary.json",dict(Study=p["Study"],Cost=0,Results=rows,
        AdditionalEquityPointsAfterParent=sum(r["AdditionalAfterParent"] for r in rows),
        RecoveredS0FromOriginal=result["NewlyRecoveredEquityPoints"],
        CumulativeRecoveredAcrossS0S2=result["NewlyRecoveredEquityPoints"]+p["PreviousRecoveredS2"],
        OriginalPoliciesReplayed=0,NewAuthenticatedQuoteRequests=2,OriginalFxRecollected=False,Orders=0,CloudActivated=False))
    print("ADDITIONAL_EQUITY_AFTER_PARENT",sum(r["AdditionalAfterParent"] for r in rows),flush=True)
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("stage",choices=["check","capture","prepare","evaluate"]);p.add_argument("--work",type=Path);a=p.parse_args()
    if a.stage=="check":check();print("ONE_NATIVE_TARGET_AND_EXISTING_FX_REUSE")
    elif a.stage=="capture":capture()
    elif a.stage=="prepare":prepare(a.work)
    else:evaluate(a.work)
