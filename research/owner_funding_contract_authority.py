"""Reconcile preserved official wire funding fields with full universe matrix."""
import argparse,collections,os,shutil
from pathlib import Path
from . import owner_source_history_use as history
from . import source_history_universe as source
from .ctrader_proto import OpenApiMessages_pb2 as messages
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
REG=Path("ops/funding-contract-authority-20261210.json")
FIELDS=("swapPeriod","swapTime","swapCalculationType","swapLong","swapShort","swapRollover3Days",
    "skipSWAPPeriods","chargeSwapAtWeekends","rolloverCommission","skipRolloverDays","rolloverCommission3Days",
    "rolloverChargePeriod","digits","pipPosition","scheduleTimeZone","schedule","holiday")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_FUND_CONTRACT_AUTHORITY_1" and p["OriginalRun"]==int(history.SOURCE_RUN) and
        p["ExpectedContracts"]==5343 and p["SourceBrokerRequests"]==p["Orders"]==0 and not p["CloudActivated"],
        "FUND_CONTRACT_SCOPE")
    return p
def classify(c):
    f=c["Fields"];period=f.get("swapPeriod");minute=f.get("swapTime")
    reasons=[]
    if c["SwapKind"] not in ("PIPS","PERCENTAGE","POINTS"):reasons.append("TYPE_"+c["SwapKind"])
    if type(period) is not int or period<=0 or 24%period:reasons.append("PERIOD_UNSUPPORTED")
    if type(minute) is not int or not 0<=minute<1440:reasons.append("FIRST_CHARGE_UNKNOWN")
    elif type(period) is int and period>0 and minute>=period*60:reasons.append("AMBIGUOUS_FIRST_INTRADAY_PHASE")
    if type(f.get("chargeSwapAtWeekends")) is not bool:reasons.append("WEEKEND_FLAG_NOT_PRESENT")
    if type(f.get("skipSWAPPeriods")) is not int or f["skipSWAPPeriods"]<0:reasons.append("SKIP_PERIODS_UNKNOWN")
    if f.get("swapRollover3Days") not in range(8):reasons.append("TRIPLE_DAY_UNKNOWN")
    if "swapLong" not in f:reasons.append("LONG_RATE_NOT_PRESENT")
    if "swapShort" not in f:reasons.append("SHORT_RATE_NOT_PRESENT")
    if period!=24 and c["SwapKind"]=="PERCENTAGE":reasons.append("INTRADAY_PERCENTAGE_PRORATION_UNQUALIFIED")
    if period!=24 and f.get("swapRollover3Days") in range(1,8):reasons.append("INTRADAY_TRIPLE_SLOT_UNQUALIFIED")
    return reasons
def readback(p,work,out):
    need(os.environ.get("GITHUB_REPOSITORY")=="mariancradulescu/mxm-quant-cloud" and os.environ.get("GITHUB_REF")=="refs/heads/main" and
        os.environ.get("GITHUB_ACTOR")=="mariancradulescu" and os.environ.get("GITHUB_ACTOR_ID")=="322088485" and
        os.environ.get("GITHUB_RUN_ATTEMPT")=="1" and not any(os.environ.get(k) for k in
        ("R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),
        "FUND_ROSTER_OWNER_SCOPE")
    work.mkdir(mode=0o700,parents=True,exist_ok=False)
    original=work/"original";public=work/"public";matrix=work/"matrix"
    verified_download(p["OriginalArtifact"],p["OriginalRun"],p["OriginalArchiveSha256"],original)
    verified_download(p["ReceiptArtifact"],p["OriginalRun"],p["ReceiptArchiveSha256"],public)
    if not (original/"receipt.json").exists():shutil.copyfile(public/"receipt.json",original/"receipt.json")
    verified_download(p["MatrixArtifact"],p["MatrixRun"],p["MatrixArchiveSha256"],matrix)
    path=matrix/"integrated-coverage-matrix.json";need(sha(path)==p["MatrixFileSha256"],"FUND_ROSTER_MATRIX_SHA")
    packets,receipt=history.verified_original(original,os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode())
    contracts,_,_=history.extract(packets,receipt)
    rows=read(path)["matrix"];by={x["symbol"]:x for x in rows}
    need(len(contracts)==len(by)==len(rows)==p["ExpectedContracts"] and
        {c["Symbol"] for c in contracts}==set(by),"FUND_ROSTER_UNIVERSE")
    account=[]
    for packet in packets:
        response=source.decode(packet["resType"],packet["res"])
        if type(response) is messages.ProtoOATraderRes:
            trader=response.trader
            account.append({k:source.field(trader,k) for k in ("swapFree","accountType","moneyDigits")})
    need(account and all(a==account[0] for a in account),"FUND_ROSTER_ACCOUNT_BINDING")
    def hist(values):return dict(collections.Counter(str(v) for v in values))
    def describe(items):
        return dict(Contracts=len(items),FieldsPresent={k:sum(k in c["Fields"] for c in items) for k in FIELDS},
            SwapTypes=hist(c["SwapKind"] for c in items),PeriodHours=hist(c["Fields"].get("swapPeriod") for c in items),
            FirstChargeUtcMinute=hist(c["Fields"].get("swapTime") for c in items),
            TripleDay=hist(c["Fields"].get("swapRollover3Days") for c in items),
            SkipPeriods=hist(c["Fields"].get("skipSWAPPeriods") for c in items),
            Weekend=hist(c["Fields"].get("chargeSwapAtWeekends") for c in items),
            ExplicitBothZero=sum("swapLong" in c["Fields"] and "swapShort" in c["Fields"] and
                c["Fields"]["swapLong"]==c["Fields"]["swapShort"]==0 for c in items),
            BothRatesAbsent=sum("swapLong" not in c["Fields"] and "swapShort" not in c["Fields"] for c in items),
            MissingOrUnsupportedReasons=dict(collections.Counter(reason for c in items for reason in classify(c))),
            FullySpecifiedConditionalContract=sum(not classify(c) for c in items),HistoricalTariffContinuityCertified=False)
    for c in contracts:
        f=c["Fields"];m=by[c["Symbol"]]
        need(m["swapType"]==c["SwapKind"] and m["contractObservedAt"]==c["AvailableAt"] and
            all(m[k]==f.get(v) for k,v in (("swapPeriodHours","swapPeriod"),("swapTimeUtcMinute","swapTime"),
                ("swap3Days","swapRollover3Days"),("skipPeriods","skipSWAPPeriods"))),"FUND_ROSTER_MATRIX_FIELD_PARITY")
    intraday=[c for c in contracts if c["Fields"].get("swapPeriod")!=24]
    result=dict(Study=p["Study"],OriginalRun=p["OriginalRun"],OriginalArtifact=p["OriginalArtifact"],
        OriginalArchiveSha256=p["OriginalArchiveSha256"],OriginalPlaintextSha256=history.PLAIN_SHA,
        MatrixArtifact=p["MatrixArtifact"],MatrixFileSha256=p["MatrixFileSha256"],OriginalWireMatrixParity=True,
        AccountFundingFields=account[0],All=describe(contracts),Intraday=describe(intraday),
        IntradayAssetClasses=hist(by[c["Symbol"]].get("assetClass") for c in intraday),
        NonzeroDealWitnesses=receipt["dealSummary"]["nonzeroSwapDeals"],
        ActualBrokerSettlementCertified=False,SourceBrokerRequests=0,PolicyEvaluations=0,Orders=0,CloudActivated=False)
    out.parent.mkdir(parents=True,exist_ok=True);write(out,result)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","readback"]);a.add_argument("--work",type=Path);a.add_argument("--out",type=Path);v=a.parse_args();p=check()
    if v.stage=="readback":readback(p,v.work,v.out)
