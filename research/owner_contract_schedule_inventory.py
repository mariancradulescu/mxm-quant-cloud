"""Read the previously verified raw contract packets, not a new account request.
Nominal weekly schedule, min/max/step and field census remain dated witnesses.
No observed spread, historical term continuity, or funded eligibility is imputed.
"""
import argparse,collections,hashlib,json,os
from pathlib import Path
from . import source_history_universe as src
from . import owner_annual_context_m15_tick_extension as annual
from . import owner_canonical_partition_checkpoint as cp
from .ctrader_proto import OpenApiMessages_pb2 as m
from .custody import unseal_new
from .decode import need
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .bounded_exact_json import write
from .verified_research_cache import sha
REG=Path("ops/contract-schedule-inventory-20261211.json")
DAY=86400;WEEK=7*DAY
FIELDS=("minVolume","maxVolume","stepVolume","lotSize","maxExposure","enableShortSelling","tradingMode",
    "commissionType","preciseTradingCommissionRate","minCommissionType","preciseMinCommission","minCommissionAsset",
    "pnlConversionFeeRate","swapCalculationType","swapLong","swapShort","swapPeriod","swapTime",
    "swapRollover3Days","chargeSwapAtWeekends","skipSWAPPeriods","leverageId","scheduleTimeZone")
def check():
    p=json.loads(REG.read_text())
    need(p=={"Study":"OWNER_CONTRACT_SCHEDULE_INVENTORY_1","Original":[14920674158,45396314675,"5985eb35622f2f28480e4992f41e6c27641ddcbd953ab9c0da7e0d9853523491"],"Public":[14922310335,45396314675,"d978b97e08d75a9ca92638c570d1ff77f9ceb300733244b0c9da2346a3c6faba"],"Readback":[14922335369,45396314675,"319e6f8851df196d6321c3ad776d8be3e2234d92b02ccdf967678e5380f6acc8"],"Overlay":[15276929133,46179900817,"b94ee2640a9d4d49d9c424d2a96647aa20bd8874798a3da9dc4acb393d027295"],"Roster":5343,"InitialCapitalEur":300,"SourceBrokerRequests":0,"Orders":0,"CloudActivated":False,"HistoricalTermsCertified":False},"CONTRACT_SCHEDULE_REGISTRATION")
    return p
def schedule(intervals):
    # Official seconds since Sunday 00:00 in the contract's timezone.
    # Empty/malformed intervals are unknown, not zero opening time.
    if not intervals or any(not 0<=a<b<=WEEK for a,b in intervals):return None
    union=[]
    for a,b in sorted(intervals):
        if union and a<=union[-1][1]:union[-1][1]=max(b,union[-1][1])
        else:union.append([a,b])
    daily=[sum(max(0,min(b,(d+1)*DAY)-max(a,d*DAY)) for a,b in union) for d in range(7)]
    need(sum(daily)==sum(b-a for a,b in union),"CONTRACT_SCHEDULE_UNION")
    return dict(WeeklySeconds=sum(daily),DailySecondsSundayFirst=daily,Intervals=union,
        WeekendSeconds=daily[0]+daily[6],BothWeekendDaysFull=daily[0]==daily[6]==DAY,
        Nominal24x7=sum(daily)==WEEK)
def run(work,out):
    cp.owner_scope();p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);out.mkdir(parents=True,exist_ok=False)
    for k in ("Original","Public","Readback","Overlay"):verified_download(*p[k],work/k)
    public_path=work/"Public"/"receipt.json";public=json.loads(public_path.read_text())
    receipt_path=next((work/"Readback").glob("*.json"));proof=json.loads(receipt_path.read_text())
    cipher=(work/"Original"/"original.sealed").read_bytes()
    need(proof["fullRawReadbackMatched"] and proof["receiptSha256"]==sha(public_path) and
        proof["ciphertextSha256"]==public["ciphertextSha256"]==src.digest(cipher) and
        proof["originalSha256"]==public["originalSha256"] and proof["runId"]==public["runId"]==str(p["Original"][1]),"CONTRACT_SCHEDULE_ORIGINAL_READBACK")
    raw=unseal_new(cipher,os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),str(p["Original"][1]))
    need(src.digest(raw)==public["originalSha256"],"CONTRACT_SCHEDULE_ORIGINAL_PLAIN")
    data=json.loads(raw);packets=data["packets"];report=data["report"]
    need(public==dict(report,originalSha256=src.digest(raw),ciphertextSha256=src.digest(cipher)) and
        len(packets)==report["requestCount"]==proof["requestCount"] and report["sourceBindingVerified"] and
        report["ordersSubmitted"]==0 and not report["cloudActivated"],"CONTRACT_SCHEDULE_REPORT_PARITY")
    account=src.decode(packets[0]["reqType"],packets[0]["req"]).ctidTraderAccountId
    need(src.original_account(account),"CONTRACT_SCHEDULE_ACCOUNT")
    roster={r["symbolId"]:r for r in report["contractRoster"]};need(len(roster)==p["Roster"],"CONTRACT_SCHEDULE_ROSTER")
    contracts={}
    for packet in packets:
        if packet["reqType"]!="ProtoOASymbolByIdReq":continue
        q=src.decode(packet["reqType"],packet["req"]);need(q.ctidTraderAccountId==account and 0<packet["requestAt"]<=packet["availableAt"],"CONTRACT_SCHEDULE_REQUEST")
        if packet["res"] is None:continue
        res=src.decode(packet["resType"],packet["res"])
        if not src.matching(res,m.ProtoOASymbolByIdRes,account):continue
        ids=[c.symbolId for c in res.symbol]
        need(len(ids)==len(set(ids)) and set(ids)<=set(q.symbolId),"CONTRACT_SCHEDULE_RESPONSE_SCOPE")
        for c in res.symbol:
            r=roster[c.symbolId]
            need(c.symbolId not in contracts and r["contractStatus"]==src.VERIFIED and
                r["contractAvailableAt"]==packet["availableAt"] and r.get("minVolume")==src.field(c,"minVolume") and
                r.get("tradingMode")==src.field(c,"tradingMode"),"CONTRACT_SCHEDULE_PUBLIC_CONTRACT_PARITY")
            contracts[c.symbolId]=c
    need(len(contracts)==sum(r["contractStatus"]==src.VERIFIED for r in roster.values()),"CONTRACT_SCHEDULE_CONTRACT_COUNT")
    overlay=json.loads((work/"Overlay"/"reconciled-overlay-manifest.json").read_text())
    hist=collections.defaultdict(dict)
    for row in overlay:
        need(row["Timeframe"] not in hist[row["Symbol"]],"CONTRACT_SCHEDULE_HISTORY_IDENTITY")
        hist[row["Symbol"]][row["Timeframe"]]=row["Rows"]
    need(len(hist)==111 and len(overlay)==701,"CONTRACT_SCHEDULE_HISTORY_SCOPE")
    annual_names=set(annual.check()["Symbols"]);rows=[];counts=collections.Counter()
    for sid,r in sorted(roster.items()):
        c=contracts.get(sid);known={k:bool(c is not None and c.HasField(k)) for k in FIELDS}
        s=schedule([(x.startSecond,x.endSecond) for x in c.schedule]) if c is not None else None
        # The timezone must be supplied for a time-labelled schedule. It is
        # not used here to extrapolate historical DST or holidays.
        if not known["scheduleTimeZone"]:s=None
        minv=src.field(c,"minVolume") if c is not None else None;step=src.field(c,"stepVolume") if c is not None else None
        maxv=src.field(c,"maxVolume") if c is not None else None
        volume_known=all(x is not None and x>0 for x in (minv,step,maxv)) and minv<=maxv and minv%step==0
        margin=None
        if r["marginStatus"]==src.VERIFIED:
            d=r["marginMoneyDigits"];margin=[r["buyMarginRaw"]/10**d,r["sellMarginRaw"]/10**d]
        status="UNKNOWN" if margin is None else "OBSERVED_MINIMUM_BELOW_CAPITAL" if min(margin)<p["InitialCapitalEur"] else "OBSERVED_MINIMUM_NOT_BELOW_CAPITAL"
        if c is not None:counts["ContractKnown"]+=1
        if s is not None:counts["ScheduleKnown"]+=1
        if volume_known:counts["VolumeGridKnown"]+=1
        if s is not None and s["Nominal24x7"]:counts["Nominal24x7"]+=1
        counts[status]+=1
        fields=[k for k,v in known.items() if v]
        rows.append(dict(Symbol=r["name"],CategoryId=r["category"],ContractObservedAt=r.get("contractAvailableAt"),
            ContractKnown=c is not None,Visible=r["visible"],TradingMode=r.get("tradingMode"),VolumeGridKnown=volume_known,
            MinimumVolumeProtocolCents=minv,StepVolumeProtocolCents=step,MaximumVolumeProtocolCents=maxv,
            ScheduleTimeZone=src.field(c,"scheduleTimeZone") if c is not None else None,
            NominalSchedule=s,HolidayEntries=len(c.holiday) if c is not None else None,FieldsPresent=fields,
            MarginObservedAt=r.get("marginAvailableAt"),ObservedMinimumMarginEur=margin,MarginObservationStatus=status,
            ExistingClosedBarSeries=hist.get(r["name"],{}),InAnnual13=r["name"] in annual_names,
            HistoricalScheduleCertified=False,HistoricalTariffCertified=False,ExecutionSpreadKnown=False,PortfolioEligibleCertified=False))
    categories=[]
    for cat in sorted({str(r["CategoryId"]) for r in rows}):
        rr=[r for r in rows if str(r["CategoryId"])==cat]
        categories.append(dict(CategoryId=cat,Inventory=len(rr),ScheduleKnown=sum(r["NominalSchedule"] is not None for r in rr),
            Nominal24x7=sum(bool(r["NominalSchedule"] and r["NominalSchedule"]["Nominal24x7"]) for r in rr),
            MarginObserved=sum(r["ObservedMinimumMarginEur"] is not None for r in rr),ExistingBarHistory=sum(bool(r["ExistingClosedBarSeries"]) for r in rr)))
    # An information-completion queue, not a ranking of expected return.
    # No class or instrument is permanently dropped; unknown margin remains unknown.
    ordered=sorted(rows,key=lambda r:(r["InAnnual13"],r["TradingMode"]!=0,r["NominalSchedule"] is None,
        -(r["NominalSchedule"]["WeeklySeconds"] if r["NominalSchedule"] else 0),
        r["MarginObservationStatus"]=="OBSERVED_MINIMUM_NOT_BELOW_CAPITAL",r["ObservedMinimumMarginEur"] is not None,
        not bool(r["ExistingClosedBarSeries"]),r["Symbol"] or ""))
    write(out/"inventory.json",ordered)
    write(out/"summary.json",dict(Study=p["Study"],Inventory=len(rows),Counts=dict(counts),Categories=categories,
        FieldCoverage={k:sum(k in r["FieldsPresent"] for r in rows) for k in FIELDS},
        Candidate24x7=[r["Symbol"] for r in rows if r["NominalSchedule"] and r["NominalSchedule"]["Nominal24x7"]],
        NominalScheduleNotHistoricalAvailability=True,NoFixedResearchUniverse=True,AllInventoryRetained=True,
        InformationQueueNotEconomicRanking=True,OriginalPacketsRead=len(packets),NewBrokerRequests=0,Orders=0,CloudActivated=False,
        HistoricalTermsCertified=False,PortfolioEligibleCertified=0,IndependentConfirmation=False))
    print("CONTRACT_SCHEDULE_COUNTS",dict(counts),flush=True)
def literal():
    check()
    need(schedule([(0,DAY),(DAY//2,2*DAY)])["WeeklySeconds"]==2*DAY,"CONTRACT_OVERLAP_ORACLE")
    need(schedule([(0,WEEK)])["Nominal24x7"] and schedule([(DAY,6*DAY)])["WeekendSeconds"]==0,"CONTRACT_WEEK_ORACLE")
    need(schedule([]) is None and schedule([(WEEK,0)]) is None,"CONTRACT_UNKNOWN_ORACLE")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","run"]);a.add_argument("--work",type=Path);a.add_argument("--out",type=Path);v=a.parse_args()
    if v.stage=="check":literal()
    else:run(v.work,v.out)
