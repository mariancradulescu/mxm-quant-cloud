"""Distinct durable restoration and exact arithmetic for the new funded-clock books.
No original annual/prefix replay, model fitting or canonical decoding.
"""
import argparse,collections,datetime,hashlib,itertools,json,math,os,subprocess
from decimal import Decimal
from pathlib import Path
from . import decimal96_monetary as d96
from . import bounded_result_restore as bounded
from . import owner_annual_complete_monetary_readback as accepted
from .verified_research_cache import sha
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/robust-successor-readback-20261212.json")
OUT=Path("evidence/robust-successor-readback")
BOOKS=("ROBUST_DIRECT","ROBUST_GRAPH","ROBUST_GRAPH_MANAGEMENT")
array=accepted.array
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_ROBUST_SUCCESSOR_READBACK_1" and p["SourceRun"]==48985028905 and p["SourceRevision"]=="a98f3262f9007803f9b6ed308b76855566d26bad" and
        p["From"]==1727740800000 and p["Until"]==1733011200000 and
        p["Orders"]==p["StrategyReplays"]==p["TicksDecoded"]==p["ModelsRefitted"]==0 and not p["IndependentConfirmation"],
        "ROBUST_READBACK_SCOPE")
    return p
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    ref="refs/heads/evidence/robust-executable-successor-"+str(p["SourceRun"])
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",ref],check=True)
    commit=subprocess.check_output(["git","rev-parse","FETCH_HEAD"]).decode().strip()
    members=accepted.restore_git(commit,"evidence/robust-executable-successor/",work,"DURABLE_SHA256SUMS")
    need((work/"revision.txt").read_text().strip()==p["SourceRevision"],"ROBUST_READBACK_SOURCE_REVISION")
    registration=read(work/"registration.json")
    need(registration["Study"]=="OWNER_ROBUST_EXECUTABLE_SUCCESSOR_1","ROBUST_READBACK_STUDY")
    files=bounded.restore(work/"protected-cipher",work/"restored",os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),
        p["SourceRun"],registration["Study"],sha(work/"input-binding.json"),sha(work/"registration.json"))
    required={n+"-"+suffix+".json" for n in BOOKS for suffix in ("checkpoint","continuation","events","status")}|{
        "DIRECT-funding-fixings.json","GRAPH-funding-fixings.json"}
    need(set(files)==required,"ROBUST_READBACK_CONSUMER_INVENTORY")
    write(OUT/"durable-restoration.json",dict(SourceCommit=commit,SourceRun=p["SourceRun"],Members=members,ProtectedFiles=files,
        ActionsArchivesUsed=False,RawSourceDecodedAgain=False,KeyDurabilityCertified=False))
def shards(work,prefix):
    seen=set()
    for part in read(work/(prefix+"-index.json")):
        name=part["File"];bounded.safe_name(name)
        need(name not in seen and sha(work/name)==part["Sha256"],"ROBUST_READBACK_SHARD_SHA");seen.add(name)
        n=0
        for r in array(work/name):n+=1;yield r
        need(n==part["Rows"],"ROBUST_READBACK_SHARD_COUNT")
def verify_book(work,name,p):
    root=work;summary=read(root/(name+"-summary.json"));cash=Decimal(300);peak=Decimal(300);dd=Decimal(0)
    positions={};quotes={};pending={};kinds=collections.Counter();n=0;unknown=0;partial=0;financing_events=0;financing_cash=Decimal(0)
    closed=iter(array(root/(name+"-closed.json")));last=-1;lastHash=None;expired=0;max_wait=0;reduction_requests=0
    clocks=iter(shards(work,name+"-finalized-clocks"));previous=None;finalized_count=0;unknown_finalized=0
    def finalize(at,row):
        nonlocal peak,dd,finalized_count,unknown_finalized
        receipt=next(clocks,None);need(receipt is not None and receipt["At"]==at and receipt["CashEur"]==cash and
            receipt["EventChainHash"]==lastHash and receipt["OpenPositions"]==len(positions) and
            receipt["PendingIntents"]==len(pending),"ROBUST_FINALIZED_CLOCK_IDENTITY")
        value=row["Equity"] if receipt["FundingComplete"] else None
        need(receipt["EquityEur"]==row["Equity"] and receipt["FundingAdjustedEquityEur"]==value,"ROBUST_FINALIZED_FUNDED_EQUITY")
        if value is None:unknown_finalized+=1
        else:peak=max(peak,value);dd=max(dd,d96.sub(1,d96.div(value,peak)))
        need(peak==receipt["ObservedPeakEur"] and dd==receipt["MaximumSampledDrawdown"],"ROBUST_COMPLETE_EVENT_CLOCK_DD")
        finalized_count+=1
    def fee(q,units,side):
        rate=q.get("SellFeePerUnit") if side<0 and q.get("SellFeePerUnit") is not None else q["ExitFeePerUnit"]
        return max(d96.mul(rate,units),q["ExitFeeFloor"])
    def converted(q,v):return d96.mul(v,q["EurCredit"] if v>=0 else q["EurDebit"])
    sentinel=object()
    for e,r in itertools.zip_longest(array(work/"restored"/(name+"-events.json")),shards(work,name+"-money"),fillvalue=sentinel):
        need(e is not sentinel and r is not sentinel,"ROBUST_READBACK_PROJECTION_ROWS")
        if last>=0 and e["At"]>last:finalize(last,previous)
        need(e["At"]==r["At"] and e["At"]>=last and e["Kind"]==r["Kind"] and r["CashBefore"]==cash,"ROBUST_READBACK_EVENT_ORDER_AND_CASH")
        last=e["At"];n+=1
        for symbol in e.get("UnavailableQuoteSymbols") or []:quotes.pop(symbol,None)
        for q in e["Quotes"]:quotes[q["Symbol"]]=q
        kind=e["Kind"];kinds[kind]+=1;pid=e["PositionId"]
        if kind=="REQUEST_OPEN":
            need(pid not in positions and pid not in pending,"ROBUST_READBACK_OPEN_INTENT_IDENTITY")
            pending[pid]=dict(Kind=kind,Units=e["Units"],At=e["At"],Reason=e["Reason"])
        elif kind=="REQUEST_CLOSE":
            need(pid in positions and pid not in pending and 0<e["Units"]<=positions[pid]["Units"],"ROBUST_READBACK_CLOSE_INTENT_IDENTITY")
            pending[pid]=dict(Kind=kind,Units=e["Units"],At=e["At"],Reason=e["Reason"])
            reduction_requests+=e["Units"]<positions[pid]["Units"]
        elif kind in ("MODEL_GLOBAL_PROTECTION_SUPERSEDE","MODEL_NATIVE_STOP_TRIGGER"):
            need(pid in positions and pid in pending and pending[pid]["Kind"]=="REQUEST_CLOSE" and
                e["Units"]==positions[pid]["Units"] and not e["Quotes"] and e["FeeEur"]==e["ExecutionPrice"]==0,
                "ROBUST_PROTECTION_PREEMPTION_PRESERVES_HELD")
            pending[pid]=dict(Kind="REQUEST_CLOSE",Units=e["Units"],At=e["At"],Reason=e["Reason"])
        elif kind=="MODEL_OPEN_INTENT_EXPIRED":
            need(pid in pending and pid not in positions and pending[pid]["Kind"]=="REQUEST_OPEN","ROBUST_READBACK_LOCAL_EXPIRY")
            pending.pop(pid);expired+=1
        elif kind=="OPEN_FILL":
            q=quotes[e["Symbol"]];request=pending.pop(pid)
            need(request["Kind"]=="REQUEST_OPEN" and e["At"]>request["At"] and e["ExecutionPrice"]==(q["Ask"] if e["Side"]>0 else q["Bid"]) and
                e["FeeEur"]==fee(q,e["Units"],e["Side"]),"ROBUST_READBACK_PROTECTED_ENTRY")
            positions[pid]=dict(Symbol=e["Symbol"],Side=e["Side"],Units=e["Units"],Entry=e["ExecutionPrice"],
                EntryFee=e["FeeEur"],Finance=Decimal(0),OpenedAt=e["At"],Margin=e["MarginPerUnit"],EntryQuote=q,Slippage=e["SlippagePerSide"])
            cash=d96.sub(cash,e["FeeEur"])
        elif kind=="CLOSE_FILL":
            pos=positions[pid];q=quotes[pos["Symbol"]];request=pending.pop(pid)
            need(request["Kind"]=="REQUEST_CLOSE" and e["At"]>request["At"] and request["Units"]==e["Units"] and
                e["ExecutionPrice"]==(q["Bid"] if pos["Side"]>0 else q["Ask"]) and e["FeeEur"]==fee(q,e["Units"],-pos["Side"]),
                "ROBUST_READBACK_PROTECTED_EXIT")
            max_wait=max(max_wait,e["At"]-request["At"])
            movement=d96.mul(d96.mul(pos["Side"],e["Units"]),d96.sub(e["ExecutionPrice"],pos["Entry"]))
            price=converted(q,movement);fraction=d96.div(e["Units"],pos["Units"])
            allocation=d96.mul(pos["EntryFee"],fraction);finance=d96.mul(pos["Finance"],fraction)
            net=d96.add(d96.sub(d96.sub(price,allocation),e["FeeEur"]),finance)
            eq=pos["EntryQuote"];reference=d96.div(d96.add(q["EurCredit"],q["EurDebit"]),2)
            midpoint=d96.sub(d96.div(d96.add(q["Bid"],q["Ask"]),2),d96.div(d96.add(eq["Bid"],eq["Ask"]),2))
            gross=d96.mul(d96.mul(d96.mul(pos["Side"],e["Units"]),midpoint),reference)
            spread=d96.mul(d96.div(d96.mul(e["Units"],d96.add(d96.sub(eq["Ask"],eq["Bid"]),d96.sub(q["Ask"],q["Bid"]))),2),reference)
            slippage=d96.mul(d96.mul(e["Units"],d96.add(pos["Slippage"],e.get("ObservedExitSlippagePerSide",pos["Slippage"]))),reference)
            conversion=max(Decimal(0),d96.sub(d96.sub(d96.sub(gross,spread),slippage),price))
            row=next(closed,sentinel);complete=e["Units"]==pos["Units"]
            need(row is not sentinel and row["PositionId"]==pid and row["Symbol"]==pos["Symbol"] and row["OpenedAt"]==pos["OpenedAt"] and
                row["ClosedAt"]==e["At"] and row["Units"]==e["Units"] and row["NetEur"]==net and
                row["CommissionsEur"]==d96.add(allocation,e["FeeEur"]) and row["FinancingEur"]==d96.sub(0,finance) and
                row["GrossEur"]==gross and row["SpreadEur"]==spread and row["SlippageEur"]==slippage and row["ConversionEur"]==conversion and
                row["CompletesRoundTrip"]==complete,"ROBUST_READBACK_PARTIAL_NET_AND_COST_ALLOCATION")
            cash=d96.sub(d96.add(cash,price),e["FeeEur"])
            if complete:positions.pop(pid)
            else:
                partial+=1;pos["Units"]=d96.sub(pos["Units"],e["Units"])
                pos["EntryFee"]=d96.sub(pos["EntryFee"],allocation);pos["Finance"]=d96.sub(pos["Finance"],finance)
        elif kind=="FINANCING":
            positions[pid]["Finance"]=d96.add(positions[pid]["Finance"],e["SignedFinancingEur"])
            cash=d96.add(cash,e["SignedFinancingEur"]);financing_cash=d96.add(financing_cash,e["SignedFinancingEur"]);financing_events+=1
        else:need(kind=="MARK","ROBUST_READBACK_EVENT_KIND")
        need(d96.add(r["CashBefore"],r["CashDelta"])==r["CashAfter"]==cash,"ROBUST_READBACK_EXACT_PUBLIC_PROTECTED_CASH")
        need(r["Held"]==len(positions) and r["Pending"]==len(pending),"ROBUST_READBACK_HELD_PENDING_COUNTS")
        if r["Equity"] is None:unknown+=1
        else:
            floating=[]
            for pos in positions.values():
                q=quotes[pos["Symbol"]]
                movement=d96.mul(d96.mul(pos["Side"],pos["Units"]),d96.sub(q["Bid"] if pos["Side"]>0 else q["Ask"],pos["Entry"]))
                floating.append(d96.sub(converted(q,movement),fee(q,pos["Units"],-pos["Side"])))
            margin=d96.total(d96.mul(pos["Units"],max(pos["Margin"],quotes[pos["Symbol"]]["MarginPerUnit"])) for pos in positions.values())
            need(margin==r["UsedMargin"],"ROBUST_READBACK_USED_MARGIN_RECONCILIATION")
            public=d96.add(cash,d96.total(x["FloatingLiquidationEur"] for x in r["HeldOperands"]))
            need(d96.add(cash,d96.total(floating))==public==r["Equity"],"ROBUST_READBACK_EXACT_PUBLIC_PROTECTED_EQUITY")

        need(peak==r["Peak"] and dd==r["SampledDrawdown"],"ROBUST_READBACK_CONTINUOUS_PEAK_SAMPLED_DD")
        lastHash=r["EventChainHash"];previous=r
    if previous is not None:finalize(last,previous)
    need(next(clocks,None) is None,"ROBUST_NO_UNCHECKED_FINALIZED_CLOCK")
    need(next(closed,sentinel) is sentinel and cash==summary["CashEur"] and peak==summary["ObservedPeakEur"] and dd==summary["MaximumSampledDrawdown"] and
        len(positions)==summary["OpenPositions"] and len(pending)==summary["PendingIntents"] and lastHash==summary["EventChainHash"],
        "ROBUST_READBACK_FINAL_NATIVE_RECONCILIATION")
    closed_rows=read(root/(name+"-closed.json"))
    weeks={day:0 for day in range(p["From"],p["Until"],86400000) if
        datetime.datetime.fromtimestamp(day/1000,datetime.timezone.utc).weekday()==0 and day+7*86400000<=p["Until"]}
    for r in closed_rows:
        if not r["CompletesRoundTrip"]:continue
        dt=datetime.datetime.fromtimestamp(r["ClosedAt"]/1000,datetime.timezone.utc)
        monday=int((dt-datetime.timedelta(days=dt.weekday())).replace(hour=0,minute=0,second=0,microsecond=0).timestamp()*1000)
        if monday in weeks:weeks[monday]+=1
    write(OUT/(name+"-weeks.json"),[dict(From=k,Until=k+7*86400000,CompleteEpisodes=v) for k,v in sorted(weeks.items())])
    months=collections.defaultdict(list)
    for r in closed_rows:
        months[datetime.datetime.fromtimestamp(r["ClosedAt"]/1000,datetime.timezone.utc).strftime("%Y-%m")].append(r)
    write(OUT/(name+"-months.json"),[dict(Month=month,CompleteEpisodes=sum(r["CompletesRoundTrip"] for r in rows),
        ClosedNetEur=d96.total(r["NetEur"] for r in rows)) for month,rows in sorted(months.items())])
    write(OUT/(name+"-close-reasons.json"),[dict(Reason=reason,Fragments=len(rows),ClosedNetEur=d96.total(r["NetEur"] for r in rows))
        for reason in sorted({r["Reason"] for r in closed_rows}) for rows in [[r for r in closed_rows if r["Reason"]==reason]]])
    net=d96.total(r["NetEur"] for r in closed_rows)
    need(net==summary["ClosedNetEur"] and sum(r["CompletesRoundTrip"] for r in closed_rows)==summary["CompleteRoundTrips"] and
        partial==sum(not r["CompletesRoundTrip"] for r in closed_rows),"ROBUST_READBACK_ALL_CLOSED_FRAGMENTS")
    funding=read(work/(name+"-funding-authority.json"));continuation=read(work/"restored"/(name+"-continuation.json"))
    need(funding["FundingAuthorityKnown"]==(not continuation["FundingGaps"]) and
        funding["FundingAdjustedEquityEur"]==(summary["LiquidationEquityEur"] if funding["FundingAuthorityKnown"] else None),
        "ROBUST_FINAL_FUNDING_AUTHORITY_RECONCILIATION")
    terminal=None if funding["FundingAdjustedEquityEur"] is None else d96.sub(funding["FundingAdjustedEquityEur"],300)
    return dict(Book=name,ModelTerminalNetEur=terminal,FundingAuthorityKnown=funding["FundingAuthorityKnown"],MonetaryRows=n,FinalizedClocks=finalized_count,UnknownFundingAdjustedFinalizedClocks=unknown_finalized,CashEur=cash,LiquidationEquityEur=summary["LiquidationEquityEur"],UsedMarginEur=summary["UsedMarginEur"],
        FreeMarginEur=summary["FreeMarginEur"],PeakEur=peak,SampledDrawdown=dd,UnknownEquityRows=unknown,
        HistoryEvidenceIncomplete=summary["HistoryEvidenceIncomplete"],ClosedNetEur=net,OpenPositions=len(positions),PendingIntents=len(pending),
        CompleteEpisodes=summary["CompleteRoundTrips"],PartialFillFragments=partial,PartialRequests=reduction_requests,
        FirstEntryAt=min((r["OpenedAt"] for r in closed_rows),default=None),LastEntryAt=max((r["OpenedAt"] for r in closed_rows),default=None),
        LastClosedAt=max((r["ClosedAt"] for r in closed_rows),default=None),
        GrossEur=d96.total(r["GrossEur"] for r in closed_rows),SpreadEur=d96.total(r["SpreadEur"] for r in closed_rows),
        CommissionsEur=d96.total(r["CommissionsEur"] for r in closed_rows),SlippageEur=d96.total(r["SlippageEur"] for r in closed_rows),
        ConversionEur=d96.total(r["ConversionEur"] for r in closed_rows),FinancingCostEur=d96.total(r["FinancingEur"] for r in closed_rows),
        FinancingEvents=financing_events,FinancingCashEur=financing_cash,ExpiredUnfilledRequests=expired,MaximumCloseRequestToModelFillMs=max_wait,
        CompleteIsoWeeks=len(weeks),WeeksWithAtLeast21Episodes=sum(v>=21 for v in weeks.values()),WeeklyEpisodes=list(weeks.values()),
        ByKind=dict(kinds),ExactPublicArithmetic=True,ProtectedQuoteOperandsReconciled=True,HistoricalBrokerAuthorityCertified=False,
        ByInstrument=[dict(Symbol=s,NetEur=d96.total(r["NetEur"] for r in closed_rows if r["Symbol"]==s),
            Episodes=sum(r["CompletesRoundTrip"] for r in closed_rows if r["Symbol"]==s),
            PartialFragments=sum(not r["CompletesRoundTrip"] for r in closed_rows if r["Symbol"]==s)) for s in sorted({r["Symbol"] for r in closed_rows})])

def verify_distributions(work,name):
    n=0;origins=set();active_days=set()
    for r in shards(work,name+"-admissions"):
        if r["Decision"] not in ("ROBUST_LEGAL_VOLUME_CANDIDATE","ROBUST_FILL_DISTRIBUTION_REVALIDATION"):continue
        net=r["ScenarioNetEur"];weights=r["ScenarioWeights"];days=r["ScenarioDays"];oo=r["ScenarioOrigins"]
        need(len(net)==len(weights)==len(days)==len(oo) and len(oo)==len(set(oo)) and all(w>0 for w in weights),
            "ROBUST_PUBLIC_DISTINCT_ORIGIN_OPERANDS")
        h=r["H"];at=r["At"];equity=r["EquityEur"]
        need(all(origin+h*3600000<at and day==(origin+h*3600000)//86400000 for origin,day in zip(oo,days)),
            "ROBUST_PUBLIC_STRICT_FEEDBACK_MATURITY")
        mass=d96.total(weights)
        mean=d96.div(d96.total(d96.mul(x,w) for x,w in zip(net,weights)),mass)
        need(mean==r["MeanEur"],"ROBUST_PUBLIC_EXACT_SCENARIO_MONETARY_MEAN")
        groups=collections.defaultdict(list)
        for i,day in enumerate(days):groups[day].append(i);origins.add((r["Symbol"],h,oo[i]));active_days.add(day)
        for ix in groups.values():
            with __import__("decimal").localcontext() as c:
                c.prec=100;need(abs(sum(weights[i] for i in ix)-Decimal(1)/len(groups))<Decimal("1e-23"),
                    "ROBUST_PUBLIC_EQUAL_MATURITY_DAY_MASS")
        daily=[float(d96.div(d96.total(d96.mul(net[i],weights[i]) for i in ix),d96.total(weights[i] for i in ix)))
            for _,ix in sorted(groups.items())]
        def se(values):
            average=sum(values)/len(values);count=len(values)
            if count<2:return float("inf")
            variance=sum((v-average)**2 for v in values)/count;lag=min(7,count-1)
            for k in range(1,lag+1):
                covariance=sum((values[j]-average)*(values[j-k]-average) for j in range(k,count))
                variance+=2*(1-k/(lag+1))*covariance/count
            return math.sqrt(max(0,variance)/count)
        lower=float(mean)-1.645*se(daily)
        need(abs(lower-float(r["LowerMeanEur"]))<=1e-10*(1+abs(lower)),"ROBUST_PUBLIC_MONETARY_HAC_STATISTIC")
        log_values=[]
        for _,ix in sorted(groups.items()):
            if any(net[i]<=-equity or 1+float(d96.div(net[i],equity))<=0 for i in ix):log_values=None;break
            log_values.append(sum(float(weights[i])*math.log(1+float(d96.div(net[i],equity))) for i in ix)/
                float(d96.total(weights[i] for i in ix)))
        expected=None if log_values is None else sum(log_values)/len(log_values)-1.645*se(log_values)
        observed=r["LowerExpectedLog"]
        need((expected is None and observed is None) or (expected is not None and observed is not None and
            abs(expected-observed)<=1e-12*(1+abs(expected))),"ROBUST_PUBLIC_EXPECTED_LOG_HAC_STATISTIC")
        if "PositiveProbability" in r:
            pp=d96.div(d96.total(w for x,w in zip(net,weights) if x>0),mass)
            need(pp==r["PositiveProbability"],"ROBUST_PUBLIC_EXACT_POSITIVE_NET_PROBABILITY")
            cumulative=Decimal(0);down=None
            for i in sorted(range(len(net)),key=lambda i:net[i]):
                cumulative=d96.add(cumulative,weights[i])
                if cumulative>=d96.mul(mass,Decimal(".1")):down=net[i];break
            need(down==r["DownsideEur"],"ROBUST_PUBLIC_EXACT_DOWNSIDE_QUANTILE")
        n+=1
    return dict(Book=name,PublicDistributionRows=n,DistinctSymbolHorizonOrigins=len(origins),DistinctMaturityDays=len(active_days),
        UniqueOriginsWithinEveryDistribution=True,FeedbackStrictlyMature=True,EqualMaturityDayWeight=True,
        MonetaryMeansProbabilitiesQuantilesExact=True,LogAndHacRelativeTolerances=[1e-12,1e-10],
        RowsNotIndependentExperiments=True,FormalUncertaintyCoverageCertified=False)

def cause_synopsis():
    # Read only the already accepted new cause outputs. No source decode.
    commit="618cd28acab933218db1be0d71b5a2ce77911e9f";root="evidence/annual-monetary-causes/"
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",commit],check=True)
    def value(name):return json.loads(accepted.prefix.gitbytes(commit,root+name),parse_float=Decimal)
    result=[]
    for book in ("ENTRY_AND_PROTECTION","ECONOMIC_MANAGEMENT"):
        rows=[r for r in value("source-unknown-cases.json") if r["Book"]==book]
        targets=[r for r in value("nonpositive-target-cases.json") if r["Book"]==book]
        wait=value(book+"-late-wait-gates.json")
        result.append(dict(Book=book,UnknownSourceCases=len(rows),
            OriginalCauseCounts=dict(collections.Counter(c for r in rows for c in r["Original"]["Causes"])),
            UnresolvedAlternativeCauseCounts=dict(collections.Counter(c for r in rows if not r["Alternative"]["Known"] for c in r["Alternative"]["Causes"])),
            AlternativeRecovered=sum(r["RecoveredConditionalAuthority"] for r in rows),
            TargetFailureCauses=dict(collections.Counter(r["Cause"] for r in targets)),
            TargetFailureSegments=dict(collections.Counter(r["InitialProtocolSegment"] for r in targets)),
            LateWaitRows=len(wait),LateWaitOverlappingFlags={f:sum(r[f] for r in wait) for f in
                ("GlobalRiskInsufficient","IndividualRiskInsufficient","MarginInsufficient","ContractMaximumInsufficient")},
            NoCausalProfitClaim=True))
    write(OUT/"original-cause-synopsis.json",result)
def evaluate(work):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"ROBUST_READBACK_CREDENTIAL_FREE")
    b=read(OUT/"durable-restoration.json")
    need(all(sha(work/n)==digest for n,digest in b["Members"].items()) and
        all(sha(work/"restored"/n)==digest for n,digest in b["ProtectedFiles"].items()),"ROBUST_READBACK_RESTORED_HASH_PREFLIGHT")
    rows=[];models=[]
    for name in BOOKS:
        row=verify_book(work,name,p);rows.append(row);write(OUT/(name+"-result.json"),row)
        model=verify_distributions(work,name);models.append(model);write(OUT/(name+"-distribution-verification.json"),model)
    write(OUT/"summary.json",dict(Study=p["Study"],Books=rows,Distributions=models,
        GraphEffectTerminalNetEur=None if any(r["ModelTerminalNetEur"] is None for r in rows[:2]) else
            d96.sub(rows[1]["ModelTerminalNetEur"],rows[0]["ModelTerminalNetEur"]),
        ManagementEffectTerminalNetEur=None if any(r["ModelTerminalNetEur"] is None for r in rows[1:]) else
            d96.sub(rows[2]["ModelTerminalNetEur"],rows[1]["ModelTerminalNetEur"]),
        ExactPublicProtectedMonetaryArithmetic=True,
        FinalizedEventClockDdRecalculated=True,HistoricalBrokerAuthorityCertified=False,
        ContinuousDrawdownCertified=False,IndependentConfirmation=False,AnnualQualification=False,
        SourceBrokerRequests=0,Orders=0,OriginalStrategyReplays=0))
    for r in rows:print("ROBUST_RESTORED_ARITHMETIC",r,flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","causes"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work);cause_synopsis()
    elif v.stage=="causes":cause_synopsis()
    else:evaluate(v.work)
