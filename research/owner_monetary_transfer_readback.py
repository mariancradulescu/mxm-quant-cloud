"""Read conserved results only: chronological equity union, paired capital attribution and support scope."""
import hashlib,json,os,urllib.request
from decimal import Decimal as D,getcontext
getcontext().prec=80
from pathlib import Path
from .merge_eur_scenarios import read
from .bounded_exact_json import write
def need(condition,message):
    if not condition:raise ValueError(message)
REG=Path("ops/monetary-transfer-readback-20261207.json")
OUT=Path("evidence/monetary-transfer-readback")
REPO="mariancradulescu/mxm-quant-cloud"
def fetch(commit,path,blob=None):
    url="https://raw.githubusercontent.com/"+REPO+"/"+commit+"/"+path
    with urllib.request.urlopen(urllib.request.Request(url,headers={"User-Agent":"MXM-fixed-result-readback"}),timeout=180) as r:data=r.read()
    found=hashlib.sha1(b"blob "+str(len(data)).encode()+b"\0"+data).hexdigest()
    if blob:need(blob==found,"TRANSFER_READBACK_BLOB")
    binding.append(dict(Commit=commit,Path=path,Blob=found,Sha256=hashlib.sha256(data).hexdigest(),Bytes=len(data)))
    return json.loads(data,parse_float=D)
def drawdown(points):
    peak=D(300);peak_at=None;worst=D(0);pair=None;known=0
    for at,value in sorted(points.items()):
        if value is None:continue
        known+=1
        if value>peak:peak=value;peak_at=at
        dd=D(1)-value/peak
        if dd>worst:worst=dd;pair=dict(PeakAt=peak_at,TroughAt=at,Peak=peak,Equity=value)
    return dict(MaximumSampledDrawdown=worst,Pair=pair,Known=known,Unknown=len(points)-known,
        GlobalDrawdownCertified=False,PriorUnknownPeakUpperBound=None,UnknownEquityLowerBound=None)
def key(f):return "/".join(f["PositionId"].split("/")[2:])
def money(a):return sum((x["NetEur"] for x in a),D(0))
def compare(a,b,name):
    x={key(f):f for f in a["Closed"]};y={key(f):f for f in b["Closed"]};both=set(x)&set(y)
    return dict(Comparison=name,CommonOrigins=len(both),OnlyFirst=len(set(x)-set(y)),OnlySecond=len(set(y)-set(x)),
        CommonNetDifference=sum((y[k]["NetEur"]-x[k]["NetEur"] for k in sorted(both)),D(0)),
        FirstOnlyNet=money(x[k] for k in sorted(set(x)-set(y))),SecondOnlyNet=money(y[k] for k in sorted(set(y)-set(x))),
        TotalNetDifference=money(y.values())-money(x.values()),
        NewFinancedOriginsArePortfolioConsequences=True,RejectedCounterfactualOutcomesInvented=False,
        CashPropagationIncluded=True,DecompositionNotAdditiveIndependentExperiments=True)
def main():
    p=read(REG);need(p["Study"]=="OWNER_MONETARY_TRANSFER_READBACK_1" and p["PolicyReplays"]==p["Orders"]==p["SourceBrokerRequests"]==0 and
        not p["IndependentConfirmation"],"TRANSFER_READBACK_SCOPE")
    OUT.mkdir(parents=True,exist_ok=True)
    old=fetch("01a6796fa6732a4d6edb00def2588e4368004761","evidence/joint-net-capital/book-NET_CONTEXT-S2.json","e68e2836ab161282afaf0bc58d4b646705d9d123")
    marks=fetch(p["SupportCommit"],"evidence/monetary-support-audit/tick-equity-58.json","ff239c11bf6a927d594748a5403794bc060994f5")
    curve={r["At"]:r["ConditionalEquityEur"] for r in old["Curve"]};before=drawdown(curve);recovered=0
    for row in marks["Rows"]:
        need(row["At"] in curve and curve[row["At"]] is None,"TRANSFER_EQ_ORIGINAL_NULL_ONLY")
        if row["ConditionalEquity"] is not None:
            need(row["AllHeldMarksSupported"] and row["FrozenEntryIdentityVerified"],"TRANSFER_EQ_ALL_HELD_AND_ENTRY")
            curve[row["At"]]=row["ConditionalEquity"];recovered+=1
    need(recovered==44,"TRANSFER_EQ_TARGETED_44")
    equity=dict(OriginalPopulation=58,Recovered=recovered,Before=before,After=drawdown(curve),Original1160Rescanned=False,
        AuthenticRawSourceAdded=True,OldConservedBookUnmodified=True,ConditionalMarketTimeValuationNotExecutableFill=True,
        DDUpperNotEvaluableWithoutAuthenticPeakAndEquityBounds=True)
    write(OUT/"equity-chronological.json",equity)
    commit=p["TransferCommit"];base="evidence/monetary-regime-transfer/"
    summary=fetch(commit,base+"summary.json",p["SummaryBlob"])
    analysed=fetch(commit,base+"economic-analysis.json")
    frozen=fetch(commit,base+"CURRENT_EXPOSED/book-FROZEN_CONTEXT_NATIVE_STOP-S2.json")
    current=compare(old,frozen,"FROZEN_CONTEXT_NATIVE_STOP_MINUS_ORIGINAL_COARSE_POLICY")
    profile=p["Profiles"];books={}
    for name in profile:books[name]=fetch(commit,base+"EARLIER_13W_EXPOSED/book-"+name+"-S2.json")
    pairs=[("NET_PRIOR_RAW","NET_CONTEXT_RAW"),("NET_PRIOR_RAW","NET_PRIOR_COMMON168"),
        ("NET_CONTEXT_RAW","NET_CONTEXT_COMMON168"),("NET_PRIOR_COMMON168","NET_PRIOR_336H"),
        ("NET_CONTEXT_COMMON168","NET_CONTEXT_336H"),("NET_CONTEXT_336H","NET_CONTEXT_ROBUST_336H"),
        ("NET_PRIOR_336H","NET_PRIOR_OWN_PRICE_336H"),("NET_CONTEXT_336H","NET_PRODUCTIVITY_336H")]
    comparisons=[compare(books[a],books[b],b+"_MINUS_"+a) for a,b in pairs]
    write(OUT/"capital-paired-attribution.json",dict(Current=current,EarlierExposed=comparisons,PolicyReplays=0,
        SameInitialCapitalAndExecutionModel=True,NoRetrospectiveWinnerSelected=True))
    robust=fetch(commit,base+"EARLIER_13W_EXPOSED/robustness.json")
    robust_report=[]
    for phase in ("EARLIER_EXPOSED","LATER_EXPOSED"):
        for horizon in (1,2):
            a=[r for r in robust if r["Phase"]==phase and r["H"]==horizon]
            if not a:continue
            robust_report.append(dict(Phase=phase,H=horizon,Evaluable=len(a),Changed=sum(r["ChoiceChanged"] for r in a),
                SideChanged=sum(r["SideChanged"] for r in a),MinEffectiveRows=min(r["EffectiveRows"] for r in a),
                MinEffectiveDays=min(r["EffectiveDays"] for r in a),MinDistinctOutcomeVectors=min(r["DistinctMonetaryOutcomeVectors"] for r in a),
                MaxDistinctOutcomeVectors=max(r["DistinctMonetaryOutcomeVectors"] for r in a),
                MeanEstimatedNetDifference=sum(r["EstimatedNetDifference"] for r in a)/len(a),
                MeanPairedDaySe=sum(r["PairedDaySe"] for r in a)/len(a),
                MeanEstimatedCapitalBarsDifference=sum(r["ChosenCapitalBars"]-r["BaselineCapitalBars"] for r in a)/len(a),
                ConfidenceBoundCertified=False,IndependentValidation=False))
    result=[]
    for r in analysed["Policies"]:
        if r["Cost"]!=2:continue
        source=next(s for s in summary["Sources"] if s["Source"]==r["Source"])
        b=next(b for b in source["Book"]["Policies"] if b["Policy"]==r["Policy"] and b["Cost"]==2)
        result.append(dict(Source=r["Source"],Policy=r["Policy"],ClosedAccountingNet=r["Net"],Gross=r["Gross"],
            BookedFriction=r["Gross"]-r["Net"],Components=dict(Spread=b["ClosedSpread"],Slippage=b["ClosedSlippage"],Conversion=b["ClosedConversion"],Commission=b["ClosedCommission"],SignedFundingDebit=b["ClosedFundingDebit"]),
            FullyReconciledClosedNet=b["FullyReconciledClosedNet"],
            FullyReconciledTerminalCash=b["FullyReconciledCash"],Held=b["Summary"]["OpenPositions"],Pending=b["Summary"]["PendingIntents"],
            FinalFundingKnown=b["FinalFundingKnown"],UnknownEquityClocks=r["UnknownEquityClocks"],Trades=r["Trades"],
            MaximumSampledDrawdown=b["Summary"]["MaximumSampledDrawdown"],
            ObservedFrameDenominatorComplete=r["CapitalTimeDenominatorComplete"],FullCapitalProductivityCertified=False,
            CapitalTimeScope="modeled piecewise ledger events; sampled mark availability; calendar edges and continuous equity not certified",RiskOverruns=r["RiskOverruns"],
            NativeTriggers=r["NativeTriggers"],ByDimension=r["Grouped"],Capital=r["Capital"]))
    funding_result=None
    if p.get("FundingCommit"):
        fc=p["FundingCommit"];fb="evidence/monetary-funding-transfer/"
        fs=fetch(fc,fb+"summary.json",p["FundingSummaryBlob"])
        debt=fetch(fc,fb+"targeted-debts.json")
        fbooks={}
        for name in ("NET_PRIOR_RAW_FUND_SOURCE_SUPPORTED","NET_CONTEXT_RAW_FUND_SOURCE_SUPPORTED"):
            fbooks[name]=fetch(fc,fb+"book-"+name+"-S2.json")
        funding_result=dict(Summary=fs,TargetedDebtReconciliation=debt,
            PriorVersusContext=compare(fbooks["NET_PRIOR_RAW_FUND_SOURCE_SUPPORTED"],fbooks["NET_CONTEXT_RAW_FUND_SOURCE_SUPPORTED"],"CONTEXT_MINUS_PRIOR_WITH_SUPPORTED_FUNDING"),
            FundingEvidenceEffects=[compare(books[name],fbooks[name+"_FUND_SOURCE_SUPPORTED"],name+"_SUPPORTED_FUNDING_MINUS_BASE") for name in ("NET_PRIOR_RAW","NET_CONTEXT_RAW")])
        restatements=[]
        for name in ("NET_PRIOR_RAW","NET_CONTEXT_RAW"):
            book=books[name];delta=D(0)
            for item in debt:
                if not item["Id"].startswith(name+"/"):continue
                need(item["AfterSignedFunding"] is not None,"FROZEN_FUNDING_RESTATEMENT_UNKNOWN")
                full=item["AfterSignedFunding"]
                if full<0:full*=2
                delta+=full-item["PreviouslyBooked"]
            need(not book["Unresolved"] and book["Curve"][-1]["Held"]==book["Curve"][-1]["Pending"]==0,"FROZEN_ACCOUNTING_FLAT_ONLY")
            restatements.append(dict(Policy=name,Cost=2,SignedFundingDelta=delta,
                FrozenBookedNet=money(book["Closed"]),RestatedClosedNet=money(book["Closed"])+delta,
                RestatedCash=book["Curve"][-1]["CashEur"]+delta,
                OriginalClosedTrades=len(book["Closed"]),AccountingOnlyNoAdmissionReopened=True,
                OriginalPolicyStoppedOnUnknownFunding=True,GeneralizationNotCertified=True,
                OriginalArtifactUnmodified=True,PolicyReplays=0))
        funding_result["FrozenAccountingRestatements"]=restatements
        funded_dimensions=[]
        roster=fetch(commit,base+"EARLIER_13W_EXPOSED/decision-roster.json")
        roster_index={(r["Model"],r["At"],r["Symbol"],r["H"]):r for r in roster}
        for name,book in fbooks.items():
            opens={f["Id"]:f for f in book["Fills"] if f["Kind"]=="OPEN_FILL"}
            groups={}
            for f in book["Closed"]:
                identity=key(f).split("/");o=opens[f["PositionId"]]
                tags=dict(Symbol=f["Symbol"],Side=o["Side"],H=int(identity[-1][1:]),
                    Phase="EARLIER_EXPOSED" if f["OpenedAt"]<1789344000000 else "LATER_EXPOSED",
                    EntryDay=f["OpenedAt"]//86400000,UtcSession=(f["OpenedAt"]%86400000)//21600000)
                for k,v in tags.items():groups.setdefault((k,str(v)),[]).append(f)
            base_policy=name.removesuffix("_FUND_SOURCE_SUPPORTED")
            comparable=[];without=0
            for f in book["Closed"]:
                identity=key(f).split("/")
                r=roster_index[(base_policy,int(identity[0]),f["Symbol"],int(identity[-1][1:]))]
                if r["DiagnosticNetS2"] is None:without+=1
                else:comparable.append((r,f))
            gross=sum((f["GrossEur"] for f in book["Closed"]),D(0));net=money(book["Closed"]);trades=len(book["Closed"])
            funded_dimensions.append(dict(Policy=name,Trades=trades,Gross=gross,Net=net,BookedFriction=gross-net,
                MeanGross=None if not trades else gross/trades,MeanNet=None if not trades else net/trades,
                MeanFriction=None if not trades else (gross-net)/trades,
                DiagnosticTargetBridge=dict(Comparable=len(comparable),WithoutComparableTarget=without,
                    DiagnosticNet=sum((r["DiagnosticNetS2"] for r,f in comparable),D(0)),
                    NativeNet=sum((f["NetEur"] for r,f in comparable),D(0)),
                    Difference=sum((f["NetEur"]-r["DiagnosticNetS2"] for r,f in comparable),D(0)),
                    OriginalPredictionTargetNetMse=None if not comparable else sum(((r["Net"]-r["DiagnosticNetS2"])**2 for r,f in comparable),D(0))/len(comparable),
                    NativePortfolioProfitNotPredictionCertificate=True,EconomicTargetsDiffer=True),
                Groups=[dict(Dimension=k,Value=v,Trades=len(a),
                Gross=sum((f["GrossEur"] for f in a),D(0)),Net=money(a)) for (k,v),a in sorted(groups.items())],
                UnknownClocks=sum(x["ConditionalEquityEur"] is None for x in book["Curve"]),
                ResidualFundingDebts=book["FundingDebts"],Unresolved=book["Unresolved"]))
        funding_result["Dimensions"]=funded_dimensions
        write(OUT/"funding-supported-transfer.json",funding_result)
    # The original empirical US500 reserve is investigated as a causal trade identity.
    us=[f for f in frozen["Closed"] if key(f)=="1795183215000/US500/H2"]
    us_fills=[f for f in frozen["Fills"] if "/1795183215000/US500/H2" in f["Id"]]
    write(OUT/"us500-native-protection.json",dict(Closed=us,Fills=us_fills,OriginalEmpiricalReserve=D("6.152577"),
        ObservedNativeProtectionIsConditionalModel=True,ExactStopFillAssumed=False,ActualBrokerExecutionCertified=False))
    write(OUT/"summary.json",dict(Study=p["Study"],Policies=result,Robustness=robust_report,Equity=equity,
        CurrentCapitalDecomposition=current,EarlierCapitalDecompositions=comparisons,FundingSupportedTransfer=funding_result,
        NativeSeconds=summary["NativeSeconds"],PeakWorkingSetBytes=summary["PeakWorkingSetBytes"],
        FrozenForecastParity=summary["FrozenForecastParity"],Coverage=[dict(Source=s["Source"],Counts=s.get("Coverage",{}),FeatureInventory=s.get("FeatureInventory",[])) for s in summary["Sources"]],
        FullCapitalProductivityCertified=False,PolicyReplays=0,Orders=0,SourceBrokerRequests=0,
        IndependentConfirmation=False,GlobalDrawdownCertified=False,AllPeriodsAlreadyExposed=True,
        FullTypedVersusLegacyFundingQualification=False,ManagementLearningQualified=False,FullStatelessAutonomyQualified=False))
    write(OUT/"source-bindings.json",dict(Sources=binding,Registration=p))
binding=[]
if __name__=="__main__":main()
