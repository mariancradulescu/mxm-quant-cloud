"""Registered exposed-regime transfer and frozen-forecast stop execution alternative."""
import argparse,os,subprocess
from decimal import Decimal as D
from pathlib import Path
from . import owner_monetary_support_audit as audit
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .verified_research_cache import sha
from .decode import need
REG=Path("ops/monetary-transfer-20261207.json")
OUT=Path("evidence/monetary-regime-transfer")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_MONETARY_SUPPORT_REGIME_TRANSFER_1" and p["EarlierSourceSha256"]==audit.EARLIER_SHA and
        p["MinimumRows"]==24 and p["MinimumDays"]==5 and len(p["Profiles"])==9 and
        p["AllPeriodsAlreadyExposed"] and not p["IndependentConfirmation"] and p["Orders"]==p["SourceBrokerRequests"]==0 and
        not p["CloudActivated"] and p["FrozenCurrentForecasts"] and not p["RetuneCurrentSource"],"TRANSFER_REGISTERED_SCOPE")
    return p
def prepare(work):
    check();audit.prepare(work)
def analyse():
    reports=[]
    for source in sorted(p for p in OUT.iterdir() if p.is_dir()):
        for file in sorted(source.glob("book-*.json")):
            b=read(file);closed=b["Closed"];fills=b["Fills"]
            opens={f["Id"]:f for f in fills if f["Kind"]=="OPEN_FILL"}
            def category(f):
                o=opens[f["PositionId"]];bits=f["PositionId"].split("/")
                return dict(Symbol=f["Symbol"],Side=o["Side"],H=int(bits[-1][1:]),
                    EntryDay=f["OpenedAt"]//86400000,UtcSession=(f["OpenedAt"]%86400000)//21600000,
                    Phase="EARLIER_EXPOSED" if f["OpenedAt"]<(1789344000000 if source.name=="EARLIER_13W_EXPOSED" else 1794787200000) else "LATER_EXPOSED")
            groups={}
            for f in closed:
                for key,value in category(f).items():
                    g=groups.setdefault((key,str(value)),[])
                    g.append(f)
            grouped=[dict(Dimension=k,Value=v,Trades=len(a),Gross=sum((f["GrossEur"] for f in a),D(0)),
                Net=sum((f["NetEur"] for f in a),D(0))) for (k,v),a in sorted(groups.items())]
            curve=b["Curve"];unknown=sum(x["ConditionalEquityEur"] is None for x in curve)
            positive=[f for f in closed if f["NetEur"]>0];negative=[f for f in closed if f["NetEur"]<0]
            net=sum((f["NetEur"] for f in closed),D(0))
            top=sorted(closed,key=lambda f:f["NetEur"],reverse=True)[:10]
            capital=dict(CashEurHours=D(0),HeldMarginEurHours=D(0),PendingMarginEurHours=D(0),RiskEurHours=D(0),
                EquityEurHoursKnownOnly=D(0),UnknownElapsedHours=D(0))
            for a,z in zip(curve,curve[1:]):
                dt=D(z["At"]-a["At"])/D(3600000)
                capital["CashEurHours"]+=a["CashEur"]*dt
                for target,field in (("HeldMarginEurHours","UsedMarginEur"),("PendingMarginEurHours","PendingMargin"),("RiskEurHours","RiskReserved")):
                    if a[field] is not None:capital[target]+=a[field]*dt
                if a["ConditionalEquityEur"] is None:capital["UnknownElapsedHours"]+=dt
                else:capital["EquityEurHoursKnownOnly"]+=a["ConditionalEquityEur"]*dt
            decisions=b["Decisions"]
            marginal=[d for d in decisions if d["ConcurrentOffered"]>1]
            risk=[dict(PositionId=f["PositionId"],Net=f["NetEur"],ReservedRisk=opens[f["PositionId"]]["ReservedRisk"],
                Excess=-f["NetEur"]-opens[f["PositionId"]]["ReservedRisk"]) for f in closed if -f["NetEur"]>opens[f["PositionId"]]["ReservedRisk"]]
            reports.append(dict(Source=source.name,Policy=b["Policy"],Cost=b["Cost"],Trades=len(closed),Positive=len(positive),Negative=len(negative),
                Gross=sum((f["GrossEur"] for f in closed),D(0)),Net=net,
                WinRate=None if not closed else D(len(positive))/len(closed),
                MeanWin=None if not positive else sum(f["NetEur"] for f in positive)/len(positive),
                MeanLoss=None if not negative else sum(f["NetEur"] for f in negative)/len(negative),
                ProfitFactor=None if not negative else sum((f["NetEur"] for f in positive),D(0))/-sum(f["NetEur"] for f in negative),
                Top10Net=sum((f["NetEur"] for f in top),D(0)),Top10AccountingRemainder=net-sum((f["NetEur"] for f in top),D(0)),
                Top10IsAccountingNotAlternativePolicy=True,UnknownEquityClocks=unknown,Capital=capital,
                CapitalTimeDenominatorComplete=unknown==0 and not b["Unresolved"] and not b["FundingDebts"],
                CompetingDecisions=len(marginal),CompetingAdmitted=sum(d["Admitted"] for d in marginal),
                RejectedFuturePnlInvented=False,RiskOverruns=risk,
                NativeTriggers=len(b.get("NativeProtectionReceipts",[])),Grouped=grouped,
                ContinuousDrawdownCertified=False,IndependentConfirmation=False))
    write(OUT/"economic-analysis.json",dict(Policies=reports,NoRetrospectiveWinnerSelected=True,SeparatePortfolioCapitalsNotAdditive=True))
    frozen=read(next(p for p in OUT.glob("CURRENT_EXPOSED/book-*-S2.json")))
    # Preserve the old accounting witness; never rerun its policy.
    original=read(Path(os.environ["MXM_TRANSFER_WORK"])/"frozen/book.json")
    def origin(f):return "/".join(f["PositionId"].split("/")[2:])
    a={origin(f):f for f in original["Closed"]};b={origin(f):f for f in frozen["Closed"]}
    common=set(a)&set(b)
    write(OUT/"frozen-stop-comparison.json",dict(OriginalNet=sum((f["NetEur"] for f in a.values()),D(0)),
        NativeStopNet=sum((f["NetEur"] for f in b.values()),D(0)),OriginalTrades=len(a),NativeStopTrades=len(b),CommonFinanced=len(common),
        CommonNetDifference=sum((b[k]["NetEur"]-a[k]["NetEur"] for k in common),D(0)),
        OnlyNativeNet=sum((b[k]["NetEur"] for k in set(b)-set(a)),D(0)),OnlyOriginalNet=sum((a[k]["NetEur"] for k in set(a)-set(b)),D(0)),
        OriginalPolicyReplayed=False,ForecastsReoptimized=False,
        AllDifferencesPropagatedThroughOneCommonCapital=True,ActualBrokerFillCertified=False))
def evaluate(work):
    p=check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"TRANSFER_EVAL_NO_CREDENTIAL")
    m=read(work/"support-manifest.json")
    for s in m["Sources"]:need(sha(Path(s["Source"]))==s["SourceSha256"],"TRANSFER_SOURCE_BINDING")
    OUT.mkdir(parents=True,exist_ok=True)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"source-provenance.json").write_bytes((work/"source-provenance.json").read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),"--monetary-transfer",
        str(work/"support-manifest.json"),str(OUT/"summary.json")],check=True)
    summary=read(OUT/"summary.json")
    need(summary["Study"]==p["Study"] and summary["ManifestSha256"]==sha(work/"support-manifest.json") and
        len(summary["Sources"])==2 and summary["MinimumRows"]==24 and summary["MinimumDays"]==5 and
        not summary["IndependentConfirmation"] and summary["Orders"]==0,"TRANSFER_RESULT_SCOPE")
    os.environ["MXM_TRANSFER_WORK"]=str(work);analyse()
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
