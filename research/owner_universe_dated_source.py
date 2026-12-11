"""Read-only new market evidence for a bounded, non-permanent expansion tranche.
No historical tariff inference, no trading, no credential rotation.
"""
import argparse, os, time, json
from datetime import datetime, timezone
from decimal import Decimal
from collections import Counter
from pathlib import Path
from bisect import bisect_right
from . import source_history_universe as src
from . import owner_eur_rollover_continuity as roll
from . import owner_eer1_source as custody
from . import owner_annual_auth_cause_recovery as recovery
from . import owner_readonly_auth as auth
from .ctrader_proto import OpenApiMessages_pb2 as m, OpenApiModelMessages_pb2 as e
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody_new import checked_public
from .p05_safe_transport import P05ReadOnlyTransport
from .decode import need
from .verified_research_cache import sha

REG=Path("ops/universe-dated-source-20261211.json")
PLAN=Path("universe-source-plan")
OUT=Path("universe-source-protected")
PUBLIC=Path("universe-source-public")
EXPECTED={"Study":"OWNER_UNIVERSE_DATED_SOURCE_1","Inventory":{"Run":48727742359,"Artifact":16493246126,"Sha256":"0e6fa954d969e5a533d1fab990f2bbbfaafb7fd200a79c6c2f0ebb62fd70f833"},"Monetary":{"Run":46165016715,"Artifact":15271114536,"Sha256":"aaa6707110af95b5cbdbab4a962ce9d98c18fcea106ac5bdb6aa178acd4be3a4"},"CandidateBatch":12,"ExtendedLane":6,"WindowsUtc":["2026-12-05T14:00:00","2026-12-06T14:00:00","2026-12-07T08:00:00","2026-12-07T14:00:00","2026-12-08T00:00:00","2026-12-08T20:00:00"],"WindowMinutes":30,"ClockMinutes":5,"FreshnessMs":30000,"MaxRequests":640,"PageBudgetPerSideWindow":12,"DeadlineSeconds":1500,"Scope":"VIEW","Orders":0,"CloudActivated":False,"RefreshAuthorized":False,"HistoricalTariffsCertified":False,"PortfolioEligibleCertified":False}
GOOD={"VERIFIED_COMPLETE_PAGE","PROVIDER_NO_QUOTES"}
FIELDS=("minVolume","maxVolume","stepVolume","lotSize","tradingMode","enableShortSelling","leverageId",
    "commissionType","preciseTradingCommissionRate","minCommissionType","preciseMinCommission","minCommissionAsset",
    "pnlConversionFeeRate","swapCalculationType","swapLong","swapShort","swapPeriod","swapTime",
    "swapRollover3Days","chargeSwapAtWeekends","skipSWAPPeriods","scheduleTimeZone","digits","pipPosition")
def read(p):return json.loads(Path(p).read_bytes())
def write(p,v):Path(p).write_bytes(src.canonical(v))
def check():
    p=read(REG);need(p==EXPECTED,"UNIVERSE_DATED_REGISTRATION")
    recovery.check_manual_view()
    return p
def stamp(s):return int(datetime.fromisoformat(s).replace(tzinfo=timezone.utc).timestamp()*1000)
def select(rows, monetary,p):
    names={x["Symbol"] for x in rows}
    need(len(names)==len(rows)==5343,"UNIVERSE_DATED_INVENTORY")
    pool=[x for x in rows if not x["InAnnual13"] and x["ExistingClosedBarSeries"] and x["ContractKnown"] and x["VolumeGridKnown"] and x["NominalSchedule"]]
    # No permanent margin, hours, or asset-class exclusions. A dated trading-mode
    # preference and prior-evidence gap determine collection priority, not expected return.
    def key(x):return (x["Symbol"] in monetary,x["TradingMode"]!=0,x["ObservedMinimumMarginEur"] is not None,
        -x["NominalSchedule"]["WeeklySeconds"],x["Symbol"])
    ordered=sorted(pool,key=key)
    # First lane prioritizes extended coverage; second spreads collection across categories.
    first=sorted(ordered,key=lambda x:(x["NominalSchedule"]["WeeklySeconds"]<160*3600,*key(x)))[:p["ExtendedLane"]]
    chosen=list(first);used={x["Symbol"] for x in chosen};cats=Counter(str(x["CategoryId"]) for x in chosen)
    while len(chosen)<p["CandidateBatch"] and len(chosen)<len(pool):
        x=min((r for r in ordered if r["Symbol"] not in used),key=lambda r:(cats[str(r["CategoryId"])],*key(r)))
        chosen.append(x);used.add(x["Symbol"]);cats[str(x["CategoryId"])]+=1
    return chosen,ordered
def plan():
    p=check();PLAN.mkdir(exist_ok=False);work=Path(os.environ["RUNNER_TEMP"])/"universe-dated-input"
    work.mkdir(exist_ok=False)
    for k in ("Inventory","Monetary"):
        s=p[k];verified_download(s["Artifact"],s["Run"],s["Sha256"],work/k)
    inventory=read(work/"Inventory"/"inventory.json")
    summary=read(work/"Inventory"/"summary.json")
    need(summary["Inventory"]==5343 and summary["NewBrokerRequests"]==0 and summary["PortfolioEligibleCertified"]==0,"UNIVERSE_DATED_SOURCE")
    money=read(work/"Monetary"/"source-receipt.json")["Evidence"]["EconomicMarkets"]
    need(isinstance(money,list) and all(isinstance(s,str) for s in money),"UNIVERSE_DATED_MONETARY_ROSTER")
    chosen,pool=select(inventory,set(money),p)
    need(len(chosen)==p["CandidateBatch"],"UNIVERSE_DATED_BATCH")
    write(PLAN/"plan.json",dict(Study=p["Study"],RunId=os.environ["GITHUB_RUN_ID"],RegistrationSha256=sha(REG),
        InventorySha256=sha(work/"Inventory"/"inventory.json"),MonetaryReceiptSha256=sha(work/"Monetary"/"source-receipt.json"),
        ExistingMonetaryMarkets=sorted(set(money)),CandidatePool=[x["Symbol"] for x in pool],
        Selected=[dict(Symbol=x["Symbol"],Category=x["CategoryId"],PriorNominalSeconds=x["NominalSchedule"]["WeeklySeconds"],
            PriorMarginEur=x["ObservedMinimumMarginEur"],PriorMarginAt=x["MarginObservedAt"],PriorContractAt=x["ContractObservedAt"],
            PriorBarSeries=x["ExistingClosedBarSeries"],ExistingMonetaryEvidence=x["Symbol"] in money) for x in chosen],
        Windows=[[stamp(s),stamp(s)+p["WindowMinutes"]*60000-1] for s in p["WindowsUtc"]],
        NoPermanentExclusions=True,Orders=0,CloudActivated=False))
def load_plan():
    p=check();v=read(PLAN/"plan.json")
    need(v["Study"]==p["Study"] and v["RunId"]==os.environ["GITHUB_RUN_ID"] and v["RegistrationSha256"]==sha(REG)
        and len(v["Selected"])==p["CandidateBatch"]==len({x["Symbol"] for x in v["Selected"]})
        and all(x["Symbol"] in v["CandidatePool"] for x in v["Selected"])
        and v["Windows"]==[[stamp(s),stamp(s)+p["WindowMinutes"]*60000-1] for s in p["WindowsUtc"]]
        and v["Orders"]==0 and not v["CloudActivated"],"UNIVERSE_DATED_PLAN")
    return p,v
def quote_clock(rows, at, freshness,*,historical_single_predecessor=False):
    # Repeated prices at one millisecond are safe; distinct prices at the
    # latest millisecond have no proven last-event ordering across accessions.
    i=bisect_right(rows,[at,10**40])-1
    if i<0 or at-rows[i][0]>freshness:return None
    t,price=rows[i]
    while i>0 and rows[i-1][0]==t:
        i-=1
        if rows[i][1]!=price:return None
        if historical_single_predecessor:break
    return price
def quote_samples(bid,ask,lo,hi,p,*,historical_single_predecessor=False):
    # Sort same-time prices only to detect ambiguity, never to infer arrival order.
    bid=sorted(bid);ask=sorted(ask);out=[]
    for at in range(lo+p["ClockMinutes"]*60000,hi+1,p["ClockMinutes"]*60000):
        b=quote_clock(bid,at,p["FreshnessMs"],historical_single_predecessor=historical_single_predecessor)
        a=quote_clock(ask,at,p["FreshnessMs"],historical_single_predecessor=historical_single_predecessor)
        out.append(dict(At=at,BidRaw=b,AskRaw=a,SpreadBps=str(Decimal(20000)*(a-b)/(a+b)) if b is not None and a is not None and a>=b>0 else None))
    return out
def collect(j,account,p,v,on_ticks=None,*,historical_single_predecessor=False):
    trader,_,_=j.query(m.ProtoOATraderReq(ctidTraderAccountId=account))
    assets,_,_=j.query(m.ProtoOAAssetListReq(ctidTraderAccountId=account))
    binding=src.matching(trader,m.ProtoOATraderRes,account) and src.matching(assets,m.ProtoOAAssetListRes,account) and trader.trader.HasField("brokerName") and "pepperstone" in trader.trader.brokerName.casefold() and {a.assetId:a.name for a in assets.asset}.get(trader.trader.depositAssetId)=="EUR"
    if not binding:return dict(AccountEurPepperstone=False,Symbols=[],Orders=0,CloudActivated=False)
    roster,_,_=j.query(m.ProtoOASymbolsListReq(ctidTraderAccountId=account,includeArchivedSymbols=False))
    raw=roster.symbol if src.matching(roster,m.ProtoOASymbolsListRes,account) else []
    output=[]
    def query(q):
        res,at,status=j.query(q)
        if isinstance(res,m.ProtoOAErrorRes) and not src.matching(res,m.ProtoOAErrorRes,account):return None,at,status
        return res,at,status
    for candidate in v["Selected"]:
        name=candidate["Symbol"];exact=[x for x in raw if x.symbolName==name]
        row=dict(Symbol=name,Contract=None,Margin=None,Windows=[],HistoricalTariffsCertified=False,PortfolioEligibleCertified=False)
        output.append(row)
        if len(exact)!=1:row["Status"]="CURRENT_SYMBOL_UNRESOLVED";continue
        sid=exact[0].symbolId
        res,at,st=j.query(m.ProtoOASymbolByIdReq(ctidTraderAccountId=account,symbolId=[sid]))
        if src.matching(res,m.ProtoOASymbolByIdRes,account) and len(res.symbol)==1 and res.symbol[0].symbolId==sid:
            c=res.symbol[0]
            row["Contract"]=dict(ObservedAt=at,Fields={k:src.field(c,k) for k in FIELDS if k in c.DESCRIPTOR.fields_by_name and c.HasField(k)},
                Schedule=[[s.startSecond,s.endSecond] for s in c.schedule],HolidayEntries=len(c.holiday))
            if c.HasField("minVolume") and c.HasField("stepVolume") and c.HasField("maxVolume") and 0<c.minVolume<=c.maxVolume and c.stepVolume>0 and c.minVolume%c.stepVolume==0:
                volumes=[c.minVolume];n=c.minVolume+c.stepVolume
                if n<=c.maxVolume:volumes.append(n)
                reply,mt,_=j.query(m.ProtoOAExpectedMarginReq(ctidTraderAccountId=account,symbolId=sid,volume=volumes))
                if src.matching(reply,m.ProtoOAExpectedMarginRes,account) and reply.HasField("moneyDigits") and 0<=reply.moneyDigits<=12 and sorted(x.volume for x in reply.margin)==volumes and all(min(x.buyMargin,x.sellMargin)>=0 for x in reply.margin):
                    row["Margin"]=dict(ObservedAt=mt,MoneyDigits=reply.moneyDigits,Values=[dict(VolumeProtocolCents=x.volume,BuyEur=str(Decimal(x.buyMargin).scaleb(-reply.moneyDigits)),SellEur=str(Decimal(x.sellMargin).scaleb(-reply.moneyDigits))) for x in sorted(reply.margin,key=lambda x:x.volume)])
        row["Status"]="OBSERVATIONS_ATTEMPTED"
        for lo,hi in v["Windows"]:
            sides={};data={}
            for nameSide,side in (("BID",e.BID),("ASK",e.ASK)):
                ticks,leaves=roll.tick_window(query,account,sid,side,lo,hi,[p["PageBudgetPerSideWindow"]])
                cursor=lo
                for a,b,*_ in sorted(leaves):need(a==cursor and a<=b<=hi,"UNIVERSE_DATED_LEAF_PARTITION");cursor=b+1
                need(cursor==hi+1,"UNIVERSE_DATED_LEAF_COVERAGE")
                sides[nameSide]=dict(Count=len(ticks),Leaves=leaves,Complete=bool(leaves) and all(x[2] in GOOD for x in leaves))
                data[nameSide]=ticks
            complete=all(x["Complete"] for x in sides.values())
            samples=quote_samples(data["BID"],data["ASK"],lo,hi,p,
                historical_single_predecessor=historical_single_predecessor) if complete else []
            if on_ticks is not None:
                on_ticks(name,lo,hi,complete,data)
            row["Windows"].append(dict(From=lo,Through=hi,Sides=sides,TwoSidedComplete=complete,Samples=samples))
    return dict(AccountEurPepperstone=True,Symbols=output,Orders=0,CloudActivated=False)
def capture():
    p,v=load_plan()
    need(os.environ.get("GITHUB_EVENT_NAME")=="push" and os.environ.get("GITHUB_REF")=="refs/heads/main" and
        os.environ.get("GITHUB_RUN_ATTEMPT")=="1" and os.environ.get("GITHUB_ACTOR")=="mariancradulescu" and os.environ.get("GITHUB_ACTOR_ID")=="322088485","UNIVERSE_DATED_OWNER")
    need(not any(os.environ.get(k) for k in ("R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CUSTODY_PRIVATE_KEY_PEM","R3_GITHUB_OAUTH_WRITER_PRIVATE_KEY")),"UNIVERSE_DATED_CREDENTIAL_SEPARATION")
    rid=os.environ["GITHUB_RUN_ID"];recipient=checked_public(Path("new-recipient-output"),rid);OUT.mkdir(exist_ok=False)
    t=P05ReadOnlyTransport(response_timeout=20);observed=recovery.ObservedAuth(t,True);j=None
    receipt=dict(Study=p["Study"],RunId=rid,PlanSha256=sha(PLAN/"plan.json"),AuthRequests=observed.rows,AccountAuthenticated=False,ProviderViewScopeVerified=False,RefreshAttempted=False,Orders=0,CloudActivated=False)
    try:
        account=auth.authenticate(observed);need(src.original_account(account),"UNIVERSE_DATED_ACCOUNT")
        receipt["AccountAuthenticated"]=receipt["ProviderViewScopeVerified"]=True
        src.MAX_REQUESTS=p["MaxRequests"];j=src.Journal(t,account);j.deadline=time.monotonic()+p["DeadlineSeconds"]
        result=collect(j,account,p,v)
        receipt["Sealed"]=custody.seal(OUT/"source.sealed",dict(RunId=rid,PlanSha256=receipt["PlanSha256"],Packets=j.packets,Result=result),recipient,rid)
        receipt["SourceRequests"]=len(j.packets)
    except Exception as exc:
        receipt["FailureType"]=type(exc).__name__
        if j is not None:receipt["PartialSealed"]=custody.seal(OUT/"partial.sealed",dict(RunId=rid,Packets=j.packets),recipient,rid)
    finally:t.close();write(OUT/"receipt.json",receipt)
def verify():
    p,v=load_plan();receipt=read(OUT/"receipt.json");rid=os.environ["GITHUB_RUN_ID"];PUBLIC.mkdir(exist_ok=False)
    write(PUBLIC/"auth-receipt.json",receipt)
    need(receipt["RunId"]==rid and receipt["PlanSha256"]==sha(PLAN/"plan.json") and receipt["AccountAuthenticated"] and receipt["ProviderViewScopeVerified"] and not receipt["RefreshAttempted"] and receipt["Orders"]==0 and not receipt["CloudActivated"] and any(x["Stage"]=="ACCESS_TOKEN_ACCOUNT_LIST" and x.get("PermissionScope")=="VIEW" for x in receipt["AuthRequests"]),"UNIVERSE_DATED_AUTH")
    need("Sealed" in receipt and "FailureType" not in receipt,"UNIVERSE_DATED_CAPTURE")
    data=custody.unpack(OUT,receipt["Sealed"],os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),rid)
    need(data["RunId"]==rid and data["PlanSha256"]==receipt["PlanSha256"] and len(data["Packets"])==receipt["SourceRequests"]<=p["MaxRequests"] and bool(data["Packets"]),"UNIVERSE_DATED_READBACK")
    account=src.decode(data["Packets"][0]["reqType"],data["Packets"][0]["req"]).ctidTraderAccountId;need(src.original_account(account),"UNIVERSE_DATED_READBACK_ACCOUNT")
    j=src.ReadbackJournal(data["Packets"]);result=collect(j,account,p,v)
    need(result==data["Result"] and j.index==len(data["Packets"]) and result["AccountEurPepperstone"],"UNIVERSE_DATED_PACKET_PARITY")
    rows=result["Symbols"];windows=[w for x in rows for w in x["Windows"]];samples=[s for w in windows for s in w["Samples"]]
    write(PUBLIC/"observations.json",rows)
    summary=dict(Study=p["Study"],RunId=rid,PlanSha256=receipt["PlanSha256"],Selected=len(v["Selected"]),
        CurrentContracts=sum(x["Contract"] is not None for x in rows),CurrentMarginSymbols=sum(x["Margin"] is not None for x in rows),
        CompleteTwoSidedWindows=sum(w["TwoSidedComplete"] for w in windows),RequestedWindows=len(v["Selected"])*len(v["Windows"]),
        TickRecords=sum(s["Count"] for w in windows for s in w["Sides"].values()),SpreadSamplesKnown=sum(s["SpreadBps"] is not None for s in samples),
        SpreadSamplesUnknown=sum(s["SpreadBps"] is None for s in samples),VerifiedSourceRequests=j.index,ReadbackBrokerRequests=0,
        HistoricalTariffsCertified=False,ExecutionSpreadCertified=False,PortfolioEligibleCertified=0,Orders=0,CloudActivated=False,
        NoPermanentExclusions=True,HistoricalQuoteSampleNotFill=True)
    write(PUBLIC/"summary.json",summary);print("UNIVERSE_DATED_SOURCE",json.dumps(summary),flush=True)
    need(summary["CurrentContracts"]>0 and summary["CompleteTwoSidedWindows"]>0,"UNIVERSE_DATED_NO_NEW_EVIDENCE")
def selftest():
    p=check()
    need(quote_clock([[1,10],[1,11]],1,30) is None and quote_clock([[1,10],[1,10]],1,30)==10 and quote_clock([[1,10]],32,30) is None and quote_clock([[2,10]],1,30) is None,"UNIVERSE_DATED_QUOTE_ORACLE")
    need(quote_clock([[1,10],[1,11],[1,11]],1,30) is None and
        quote_clock([[1,10],[1,11],[1,11]],1,30,historical_single_predecessor=True)==11,
        "UNIVERSE_DATED_FULL_TIMESTAMP_CONFLICT_AND_FROZEN_READBACK")
    q=quote_samples([[300000,100000]],[[300000,100100]],0,599999,p)
    need(len(q)==1 and q[0]["SpreadBps"] is not None and Decimal(q[0]["SpreadBps"])>0,"UNIVERSE_DATED_SPREAD_ORACLE")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","plan","capture","verify"]);x=a.parse_args().stage
    {"check":selftest,"plan":plan,"capture":capture,"verify":verify}[x]()
