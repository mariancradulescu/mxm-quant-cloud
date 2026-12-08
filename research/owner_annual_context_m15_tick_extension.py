"""Read-only annual M15 and whole-day tick extension, distinct from old H1 context."""
import argparse,json,os,time
from collections import Counter,deque
from datetime import datetime,timezone
from pathlib import Path
from . import owner_confirmation_context as prior
from . import owner_eer1_source as custody
from . import source_history_universe as src
from . import owner_source_history_use as history
from . import owner_source_history_expand as extension
from . import owner_eur_rollover_continuity as roll
from .ctrader_proto import OpenApiMessages_pb2 as m,OpenApiModelMessages_pb2 as e
from .owner_readonly_auth import authenticate
from .p05_safe_transport import P05ReadOnlyTransport
from .custody_new import checked_public
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
REG=Path("ops/annual-context-m15-tick-extension-20261208.json")
OLD=Path("research/confirmation_context_result_receipt_20261201.json")
PARTS=Path("annual-extension-protected")
PUBLIC=Path("annual-extension-public")
def check():
    p=read(REG);old=read(OLD);r=old["NativeSourceResult"];registered=read(prior.REG)
    need(p["Study"]=="OWNER_ANNUAL_CONTEXT_M15_TICK_EXTENSION_1" and p["PriorRun"]==old["Run"]==46529725758 and
        p["PriorPublicArtifact"]==old["PublicArtifact"] and p["PriorProtectedArtifact"]==old["ProtectedArtifact"] and
        p["PriorProtectedArchiveSha256"]==old["ProtectedArchiveSha256"] and p["PriorH1Bars"]==old["TotalClosedH1Bars"]==78605 and
        p["Symbols"]==registered["Symbols"] and len(p["Symbols"])==len(set(p["Symbols"]))==13 and
        all(s["MonthsWithClosedH1"]==12 for s in r["Symbols"]) and
        p["FromMs"]==registered["FromMs"]==prior.windows()[0][0] and p["UntilMs"]==registered["UntilMs"]==prior.windows()[-1][1] and
        p["BarPeriod"]=="M15" and p["TickDay"]=="2024-10-07" and p["PartitionCount"]==3 and
        p["TickPageBudgetPerSymbol"]==64 and p["Orders"]==0 and not p["CloudActivated"] and not p["HistoricalQualification"],
        "ANNUAL_EXTENSION_SCOPE")
    return p
def names(p,index):
    need(0<=index<p["PartitionCount"],"ANNUAL_PARTITION")
    return p["Symbols"][index::p["PartitionCount"]]
def bars_window(j,account,sid,lo,hi):
    pending=deque([(lo,hi-1)]);leaves=[];rows={}
    while pending:
        a,b=pending.popleft()
        q=m.ProtoOAGetTrendbarsReq(ctidTraderAccountId=account,symbolId=sid,period=e.M15,fromTimestamp=a,toTimestamp=b)
        r,at,status=j.query(q)
        if r is None:
            leaves.append(dict(From=a,Through=b,Status=status,Rows=0));continue
        if extension.page_pair(q,r) and r.HasField("hasMore") and r.hasMore and b-a>=2*900000:
            pending.extendleft(reversed(src.split_window(a,b)));continue
        if src.matching(r,m.ProtoOAErrorRes,account) and r.errorCode=="NO_QUOTES":
            leaves.append(dict(From=a,Through=b,Status="PROVIDER_NO_QUOTES",Rows=0));continue
        desc,accepted=history.inspect_bars(q,r,at,closed_through=hi)
        for bar in accepted:
            need(bar[0] not in rows and lo<=bar[0] and bar[1]<=hi,"ANNUAL_BAR_IDENTITY")
            rows[bar[0]]=bar
        leaves.append(dict(From=a,Through=b,Status=desc["status"],Rows=len(accepted)))
    good={"CLOSED_ROWS_VERIFIED","NO_CLOSED_ROWS_WITHIN_WINDOW","EXPECTED_RESPONSE_WITH_EMPTY_SERIES","PROVIDER_NO_QUOTES"}
    ordered=sorted(rows)
    return dict(From=lo,Until=hi,ClosedRows=len(rows),FirstOpen=min(ordered,default=None),
        LastClose=rows[ordered[-1]][1] if ordered else None,AllTerminalResponsesVerified=all(x["Status"] in good for x in leaves),
        Leaves=leaves)
def collect(j,account,p,index):
    roster,_,status=j.query(m.ProtoOASymbolsListReq(ctidTraderAccountId=account,includeArchivedSymbols=True))
    raw=roster.symbol if src.matching(roster,m.ProtoOASymbolsListRes,account) else []
    tick=int(datetime.fromisoformat(p["TickDay"]).replace(tzinfo=timezone.utc).timestamp()*1000)
    reports=[]
    for symbol in names(p,index):
        exact=[x for x in raw if x.symbolName==symbol]
        if len(exact)!=1:
            reports.append(dict(Symbol=symbol,Status="EXACT_OFFICIAL_SYMBOL_UNRESOLVED",Months=[],TickSides={}))
            continue
        sid=exact[0].symbolId
        months=[bars_window(j,account,sid,lo,hi) for lo,hi,_ in prior.windows()]
        sides={}
        # Whole day, not the old one-minute probe. No claim of continuity
        # from a response that has not witnessed all requested leaf pages.
        budget=[p["TickPageBudgetPerSymbol"]]
        for side,label in ((e.BID,"BID"),(e.ASK,"ASK")):
            # One independent budget per side avoids starving ASK.
            rows,leaves=roll.tick_window(j.query,account,sid,side,tick,tick+86400000-1,[budget[0]])
            sides[label]=dict(From=tick,Until=tick+86400000,Rows=len(rows),
                AllTerminalResponsesVerified=bool(leaves) and all(x[2] in ("VERIFIED_COMPLETE_PAGE","PROVIDER_NO_QUOTES") for x in leaves),
                LeafStatuses=dict(Counter(x[2] for x in leaves)),Leaves=leaves,
                FirstAt=rows[0][0] if rows else None,LastAt=rows[-1][0] if rows else None)
        reports.append(dict(Symbol=symbol,Status="REQUESTED",Months=months,TickSides=sides))
        print("ANNUAL_EXTENSION_SYMBOL",symbol,sum(x["ClosedRows"] for x in months),sum(x["Rows"] for x in sides.values()),flush=True)
    return reports
def capture(index):
    p=check();need(os.environ["GITHUB_EVENT_NAME"]=="push" and os.environ["GITHUB_REF"]=="refs/heads/main" and
        os.environ["GITHUB_RUN_ATTEMPT"]=="1" and os.environ["GITHUB_ACTOR"]=="mariancradulescu","ANNUAL_OWNER_EVENT")
    run=os.environ["GITHUB_RUN_ID"];recipient=checked_public(Path("new-recipient-output"),run)
    t=P05ReadOnlyTransport(response_timeout=20);j=None;rows=[];failure=None
    try:
        account=authenticate(t);need(src.original_account(account),"ANNUAL_ORIGINAL_ACCOUNT")
        src.MAX_REQUESTS=1000;j=src.Journal(t,account);j.deadline=time.monotonic()+2400
        rows=collect(j,account,p,index)
    except Exception as exc:failure=type(exc).__name__
    finally:t.close()
    need(j is not None,"ANNUAL_AUTHENTICATION_INCOMPLETE")
    PARTS.mkdir(exist_ok=True)
    ref=custody.seal(PARTS/f"part-{index}.sealed",dict(Study=p["Study"],RunId=run,Partition=index,
        RegistrationSha256=sha(REG),Rows=rows,Packets=j.packets,LocalFailureClass=failure,
        Orders=0,CloudActivated=False,OutcomesScored=0),recipient,run)
    write(PARTS/f"receipt-{index}.json",dict(Study=p["Study"],RunId=run,Partition=index,RegistrationSha256=sha(REG),
        Sealed=ref,Requests=len(j.packets),CaptureCompleted=failure is None,Orders=0,CloudActivated=False))
    need(failure is None,"ANNUAL_PARTIAL_PACKETS_PRESERVED")
def verify():
    p=check();run=os.environ["GITHUB_RUN_ID"];reports=[];receipts=[]
    for index in range(p["PartitionCount"]):
        folder=PARTS/f"annual-extension-part-{index}"
        rec=read(folder/f"receipt-{index}.json")
        payload=custody.unpack(folder,rec["Sealed"],os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),run)
        need(rec["RunId"]==payload["RunId"]==run and rec["Partition"]==payload["Partition"]==index and
            rec["RegistrationSha256"]==payload["RegistrationSha256"]==sha(REG) and payload["Study"]==p["Study"] and
            rec["CaptureCompleted"] and payload["LocalFailureClass"] is None and
            payload["Orders"]==rec["Orders"]==payload["OutcomesScored"]==0 and not payload["CloudActivated"] and not rec["CloudActivated"],
            "ANNUAL_CUSTODY_BINDING")
        packets=payload["Packets"];need(bool(packets),"ANNUAL_PACKETS")
        account=src.decode(packets[0]["reqType"],packets[0]["req"]).ctidTraderAccountId
        need(src.original_account(account),"ANNUAL_READBACK_ACCOUNT")
        j=src.ReadbackJournal(packets);rows=collect(j,account,p,index)
        need(rows==payload["Rows"] and j.index==len(packets)==rec["Requests"],"ANNUAL_PACKET_PARITY")
        reports.extend(rows);receipts.append(rec)
    need({x["Symbol"] for x in reports}==set(p["Symbols"]),"ANNUAL_SYMBOL_ROSTER")
    PUBLIC.mkdir(exist_ok=True)
    write(PUBLIC/"summary.json",dict(Study=p["Study"],RunId=run,RegistrationSha256=sha(REG),PriorH1Bars=p["PriorH1Bars"],
        PriorH1Run=p["PriorRun"],Symbols=reports,VerifiedPackets=sum(x["Requests"] for x in receipts),Receipts=receipts,
        NewClosedM15Bars=sum(m["ClosedRows"] for s in reports for m in s["Months"]),
        NewTickRecords=sum(x["Rows"] for s in reports for x in s["TickSides"].values()),
        FullyVerifiedM15Windows=sum(m["AllTerminalResponsesVerified"] for s in reports for m in s["Months"]),
        FullyVerifiedTwoSidedDays=sum(len(s["TickSides"])==2 and all(x["AllTerminalResponsesVerified"] and x["Rows"]>0 for x in s["TickSides"].values()) for s in reports),
        AnnualExecutionCoverageCertified=False,HistoricalTariffsCertified=False,IndependentConfirmationCertified=False,
        HistoricalQualification=False,OutcomesScored=0,Orders=0,CloudActivated=False))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","capture","verify"]);a.add_argument("--index",type=int);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="capture":capture(v.index)
    else:verify()
