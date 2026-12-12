"""Distinct durable restoration of the six V2 common-capital books.
Executive arithmetic reconciliation, never independent AUDITOR confirmation.
"""
import argparse,collections,math,os,subprocess
from decimal import Decimal
from pathlib import Path
from . import decimal96_monetary as d96
from . import bounded_result_restore as bounded
from . import owner_annual_complete_monetary_readback as accepted
from . import owner_robust_successor_readback as common
from .verified_research_cache import sha
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/complete-cycle-joint-readback-20261212.json")
OUT=Path("evidence/complete-cycle-joint-readback")
RECOVERY=Path("ops/complete-cycle-joint-readback-recovery-20261212.json")
BOOKS=("MIN_PROXY_PRIOR","JOINT_PRIOR","JOINT_MATCHED_PRIOR","JOINT_CONTEXT","JOINT_CYCLE","JOINT_CYCLE_MANAGEMENT")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_COMPLETE_CYCLE_JOINT_READBACK_1" and p["SourceStudy"]=="OWNER_COMPLETE_CYCLE_JOINT_CAPITAL_1" and
        p["SourceRun"]>0 and len(p["SourceRevision"])==40 and
        p["From"]==1727740800000 and p["Until"]==1733011200000 and tuple(p["Books"])==BOOKS and
        p["ResourcePullRequests"]==[1128,1129,1130,1131] and
        p["Orders"]==p["StrategyReplays"]==p["TicksDecoded"]==p["ModelsRefitted"]==0 and
        not p["IndependentConfirmation"],"JOINT_READBACK_REGISTERED_SCOPE")
    if RECOVERY.exists():
        recovery=read(RECOVERY)
        need(recovery["RecoveryOf"]==49031320369 and recovery["FailedRevision"]=="69e42e72c3a50cbc109ecf5c0690d7759f404f52" and
            recovery["FailedJob"]==150815821443 and recovery["OriginalEconomicSourceRun"]==p["SourceRun"] and
            recovery["OriginalEconomicResultsUnchanged"] and not recovery["ControlsRelaxed"],"JOINT_READBACK_RECOVERY_BINDING")
    return p
def prepare(work):
    p=check()
    from . import owner_intervention_resource_closure as metadata
    source=metadata.api("/actions/runs/"+str(p["SourceRun"]))
    need(source["head_sha"]==p["SourceRevision"] and source["head_branch"]=="main" and source["event"]=="push" and
        source["status"]=="completed" and source["conclusion"]=="success","JOINT_SOURCE_AUTHENTIC_EXECUTION_SUCCESS")
    work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    if RECOVERY.exists():(OUT/"execution-recovery.json").write_bytes(RECOVERY.read_bytes())
    ref="refs/heads/evidence/complete-cycle-joint-capital-"+str(p["SourceRun"])
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",ref],check=True)
    commit=subprocess.check_output(["git","rev-parse","FETCH_HEAD"]).decode().strip()
    members=accepted.restore_git(commit,"evidence/complete-cycle-joint-capital/",work,"DURABLE_SHA256SUMS")
    need((work/"revision.txt").read_text().strip()==p["SourceRevision"] and
        read(work/"registration.json")["Study"]==p["SourceStudy"],"JOINT_READBACK_ORIGINAL_IDENTITY")
    required={n+"-"+suffix+".json" for n in BOOKS for suffix in ("checkpoint","continuation","events","status")}|{
        lane+"-funding-fixings.json" for lane in ("UNCONDITIONAL","MATCHED_PRIOR","MATCHED_CONTEXT")}
    files=bounded.restore(work/"protected-cipher",work/"restored",os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),
        p["SourceRun"],p["SourceStudy"],sha(work/"input-binding.json"),sha(work/"registration.json"))
    need(set(files)==required,"JOINT_READBACK_COMPLETE_CONSUMER_INVENTORY")
    for name in BOOKS:
        status=read(work/"restored"/(name+"-status.json"))
        need(status["Complete"] and status["StudyComplete"],"JOINT_SOURCE_COMPLETE_LEDGER_PRESERVED")
    write(OUT/"durable-restoration.json",dict(SourceCommit=commit,SourceRun=p["SourceRun"],Members=members,ProtectedFiles=files,
        ActionsArchivesUsed=False,RawSourceDecodedAgain=False,KeyDurabilityCertified=False))
def cycles(work,name):
    own=read(work/(name+"-complete-cycle-feedback.json"));closed=read(work/(name+"-closed.json"))
    grouped=collections.defaultdict(list)
    for r in closed:grouped[r["PositionId"]].append(r)
    need(len({r["Id"] for r in own})==len(own),"JOINT_OWN_FEEDBACK_IDENTITY")
    for r in own:
        f=grouped[r["Id"]];complete=[x for x in f if x["CompletesRoundTrip"]]
        need(len(complete)==1 and r["ClosedAt"]==r["AvailableAt"]==complete[0]["ClosedAt"] and
            r["OriginAt"]<=r["OpenedAt"]<r["ClosedAt"] and r["CurrentPolicy"] and r["MonetaryComplete"] and
            all(x["Symbol"]==r["Symbol"] and x["OpenedAt"]==r["OpenedAt"] for x in f) and
            d96.total(x["Units"] for x in f)==r["Units"],"JOINT_FULL_CYCLE_AGGREGATES_ALL_PARTIAL_FRAGMENTS")
        for a,b in (("GrossEur","GrossEur"),("SpreadEur","SpreadEur"),("SlippageEur","SlippageEur"),
            ("CommissionsEur","CommissionsEur"),("ConversionEur","ConversionEur"),("NetEur","NetEur")):
            need(d96.total(x[b] for x in f)==r[a],"JOINT_FEEDBACK_ACTUAL_MONETARY_OPERANDS_"+a)
        need(-d96.total(x["FinancingEur"] for x in f)==r["SignedFinancingEur"],"JOINT_SIGNED_FUNDING_NOT_POSITIVE_COST")
    used=0;fallback=0;origins=set()
    for r in common.shards(work,name+"-complete-cycle-support"):
        need(r["LastAvailableAt"] is None or r["LastAvailableAt"]<r["At"],"JOINT_SUPPORT_STRICT_MATURITY")
        used+=r["Authority"]=="COMPLETE_CYCLE_PROJECTION";fallback+=r["Authority"]!="COMPLETE_CYCLE_PROJECTION"
        if r["CompleteCycleOrigins"]:origins.add((r["Symbol"],r["H"],r["Side"],r["Origin"]))
    return dict(Book=name,CompleteOwnFeedback=len(own),LosingCompleteOwnFeedback=sum(r["NetEur"]<0 for r in own),
        PartialFragmentsNotIndependentLabels=True,SupportedQueries=used,FallbackQueries=fallback,
        DistinctSupportedDecisionOrigins=len(origins),ModelTransferCertified=False)
def se_calendar(values,ordered):
    count=len(values)
    if count<2:return float("inf")
    avg=sum(values)/count;variance=sum((x-avg)**2 for x in values)/count
    lag=min(7,ordered[-1]-ordered[0]);by_day=dict(zip(ordered,values))
    for k in range(1,lag+1):
        covariance=sum((by_day[day]-avg)*(by_day[day-k]-avg) for day in ordered if day-k in by_day)
        variance+=2*(1-k/(lag+1))*covariance/count
    return math.sqrt(max(0,variance)/count)
def distributions(work,name):
    n=0;cycle_n=0;origins=set();query=set();day_keys=set();source_by_id={}
    for s in read(work/"reference-complete-cycles.json")+read(work/(name+"-complete-cycle-feedback.json")):source_by_id[s["Id"]]=s
    for r in common.shards(work,name+"-admissions"):
        if r["Decision"] not in ("JOINT_ACTUAL_LEGAL_VOLUME","JOINT_HYPOTHETICAL_RELEASE_VOLUME",
            "ROBUST_LEGAL_VOLUME_CANDIDATE","ROBUST_FILL_DISTRIBUTION_REVALIDATION"):continue
        net=r["ScenarioNetEur"];weights=r["ScenarioWeights"];days=r["ScenarioDays"];oo=r["ScenarioOrigins"]
        need(len(net)==len(weights)==len(days)==len(oo)>0 and len(set(oo))==len(oo) and all(w>0 for w in weights),
            "JOINT_DISTRIBUTION_DISTINCT_ORIGINS")
        maturity=r.get("LatestMaturity")
        need(maturity is None or maturity<r["At"],"JOINT_LATEST_FEEDBACK_STRICTLY_BEFORE_DECISION")
        op=r.get("CompleteCycleOperands")
        if op is not None:
            cycle_n+=1;sources=[source_by_id[identity] for identity in op["SourceIds"]];financing=op["ProjectedSignedFinancingEur"]
            need(len(sources)==len(financing)==len(net) and not op["HistoricalNetScaled"] and
                op["ReferencePolicyTransferAssumption"] and not op["PolicyTransferCertified"],"JOINT_FULL_CYCLE_REPRICING_SCOPE")
            for i,s in enumerate(sources):
                need(s["AvailableAt"]<r["At"] and s["OriginAt"]<r["At"] and s["OriginAt"]==oo[i] and
                    s["AvailableAt"]//86400000==days[i],"JOINT_MATURE_REFERENCE_SOURCE_BINDING")
                need(abs(s["GrossEur"]-s["SpreadEur"]-s["SlippageEur"]-s["CommissionsEur"]-s["ConversionEur"]+
                    s["SignedFinancingEur"]-s["NetEur"])<=Decimal("1e-20"),"JOINT_SOURCE_MONETARY_IDENTITY")
                expected=d96.add(d96.add(d96.mul(d96.div(s["GrossEur"],s["InitialRiskEur"]),op["CurrentRiskEur"]),
                    op["CurrentRoundTripCostNetEur"]),financing[i])
                need(expected==net[i],"JOINT_FULL_CYCLE_GROSS_RISK_CURRENT_COST_FINANCING_RECALCULATION")
        else:
            need(all(origin+r["H"]*3600000<r["At"] and day==(origin+r["H"]*3600000)//86400000
                for origin,day in zip(oo,days)),"JOINT_ENDPOINT_FALLBACK_STRICT_MATURITY")
        groups=collections.defaultdict(list)
        for i,day in enumerate(days):groups[day].append(i);origins.add((r["Symbol"],r["H"],oo[i]));day_keys.add(day)
        ordered=sorted(groups);mass=d96.total(weights)
        mean=d96.div(d96.total(d96.mul(x,w) for x,w in zip(net,weights)),mass)
        need(mean==r["MeanEur"],"JOINT_EXACT_MONETARY_DISTRIBUTION_MEAN")
        for ix in groups.values():
            with __import__("decimal").localcontext() as c:
                c.prec=100;need(abs(sum(weights[i] for i in ix)-Decimal(1)/len(groups))<Decimal("1e-23"),
                    "JOINT_EQUAL_MATURE_DAY_MASS")
        daily=[float(d96.div(d96.total(d96.mul(net[i],weights[i]) for i in groups[day]),
            d96.total(weights[i] for i in groups[day]))) for day in ordered]
        lower=float(mean)-1.645*se_calendar(daily,ordered)
        need(common.close_statistic(lower,r["LowerMeanEur"],1e-10),"JOINT_CALENDAR_DISTANCE_MONETARY_HAC")
        equity=r["EquityEur"];logs=[]
        for day in ordered:
            ix=groups[day]
            if any(net[i]<=-equity or 1+float(d96.div(net[i],equity))<=0 for i in ix):logs=None;break
            logs.append(sum(float(weights[i])*math.log(1+float(d96.div(net[i],equity))) for i in ix)/
                float(d96.total(weights[i] for i in ix)))
        expected=None if logs is None else sum(logs)/len(logs)-1.645*se_calendar(logs,ordered)
        need(common.close_statistic(expected,r["LowerExpectedLog"],1e-12),"JOINT_CALENDAR_DISTANCE_EXPECTED_LOG")
        if "PositiveProbability" in r:
            pp=d96.div(d96.total(w for x,w in zip(net,weights) if x>0),mass);cumulative=Decimal(0);down=None
            for i in sorted(range(len(net)),key=lambda i:net[i]):
                cumulative=d96.add(cumulative,weights[i])
                if cumulative>=d96.mul(mass,Decimal(".1")):down=net[i];break
            need(pp==r["PositiveProbability"] and down==r["DownsideEur"],"JOINT_EXACT_PROBABILITY_AND_DOWNSIDE")
        query.add((r["At"],r["Symbol"],r["H"],r.get("Side")));n+=1
    return dict(Book=name,DistributionRows=n,CompleteCycleProjectionRows=cycle_n,DistinctDecisionGroups=len(query),
        DistinctSymbolHorizonOrigins=len(origins),DistinctMaturityDays=len(day_keys),CalendarDistanceHac=True,
        RowsAreNotIndependentExperiments=True,FormalUncertaintyCoverageCertified=False,
        PublicCycleProjectionOperandsRecalculated=True,HistoricalBrokerAuthorityCertified=False)
def outcome_metrics(net,weights,actual):
    mass=d96.total(weights)
    mean=d96.div(d96.total(d96.mul(x,w) for x,w in zip(net,weights)),mass)
    probability=d96.div(d96.total(w for x,w in zip(net,weights) if x>0),mass)
    difference=d96.sub(probability,Decimal(actual>0))
    return dict(ForecastMeanEur=mean,PositiveProbability=probability,
        AbsoluteErrorEur=abs(d96.sub(actual,mean)),Brier=d96.mul(difference,difference))
def day_origin_weighted(rows,field):
    # Reused horizons, directions and fragments never create extra origin mass.
    days=collections.defaultdict(lambda:collections.defaultdict(lambda:collections.defaultdict(list)))
    for r in rows:days[r["OriginAt"]//86400000][r["OriginAt"]][r["Symbol"]].append(r[field])
    if not days:return None
    clock_means=[]
    for clocks in days.values():
        values=[]
        for symbols in clocks.values():
            values.append(d96.div(d96.total(d96.div(d96.total(v),len(v)) for v in symbols.values()),len(symbols)))
        clock_means.append(d96.div(d96.total(values),len(values)))
    return d96.div(d96.total(clock_means),len(clock_means))
def calibrate_cycles(work,name):
    own={r["Id"]:r for r in read(work/(name+"-complete-cycle-feedback.json"))}
    opens={}
    for e in accepted.array(work/"restored"/(name+"-events.json")):
        if e["Kind"]!="OPEN_FILL":continue
        key=(e["At"],e["Symbol"],e["Units"])
        need(key not in opens,"JOINT_CALIBRATION_UNIQUE_FILLED_IDENTITY");opens[key]=e["PositionId"]
    rows=[];fallback=0;unsettled=0
    for r in common.shards(work,name+"-admissions"):
        if r["Decision"]!="ROBUST_FILL_DISTRIBUTION_REVALIDATION":continue
        pid=opens.get((r["At"],r["Symbol"],r["Units"]))
        if pid is None:continue
        if r.get("CompleteCycleOperands") is None:fallback+=1;continue
        actual=own.get(pid)
        if actual is None:unsettled+=1;continue
        value=outcome_metrics(r["ScenarioNetEur"],r["ScenarioWeights"],actual["NetEur"])
        rows.append(dict(PositionId=pid,Symbol=r["Symbol"],H=r["H"],OriginAt=actual["OriginAt"],
            ForecastAt=r["At"],OutcomeAvailableAt=actual["AvailableAt"],ActualCompleteNetEur=actual["NetEur"],**value))
    origins={(r["Symbol"],r["OriginAt"]) for r in rows};clocks={r["OriginAt"] for r in rows}
    origin_days={r["OriginAt"]//86400000 for r in rows}
    def weighted(field):return day_origin_weighted(rows,field)
    write(OUT/(name+"-complete-cycle-calibration.json"),dict(Rows=rows,
        WholeCycleProjectionFilledCompleteEpisodes=len(rows),DistinctPhysicalSymbolOrigins=len(origins),DistinctCommonOriginClocks=len(clocks),DistinctOriginDays=len(origin_days),
        DayOriginWeightedBrier=weighted("Brier"),DayOriginWeightedAbsoluteErrorEur=weighted("AbsoluteErrorEur"),
        ConstantHalfProbabilityBrier=Decimal(".25") if rows else None,
        EndpointFallbackFillsNotScoredAsWholeCycle=fallback,UnsettledOrIncompleteOutcomesNotScored=unsettled,
        EvaluationOnAcceptedPositionsOnly=True,FormalCalibrationCertified=False,PolicyTransferCertified=False,
        OutcomesScoredOnlyAfterCompleteClosure=True,CounterfactualProfitClaimed=False))
    return dict(Book=name,CompleteCycleCalibrationEpisodes=len(rows),DistinctPhysicalSymbolOrigins=len(origins),DistinctCommonOriginClocks=len(clocks),DistinctOriginDays=len(origin_days),
        DayOriginWeightedBrier=weighted("Brier"),DayOriginWeightedAbsoluteErrorEur=weighted("AbsoluteErrorEur"),
        EndpointFallbackFillsNotScoredAsWholeCycle=fallback,UnsettledOrIncompleteOutcomesNotScored=unsettled,
        FormalCalibrationCertified=False,SelectionBiasAndTemporalDependenceRemain=True)
def evaluate(work):
    p=check();common.OUT=OUT
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"JOINT_READBACK_CREDENTIAL_FREE")
    binding=read(OUT/"durable-restoration.json")
    need(all(sha(work/n)==h for n,h in binding["Members"].items()) and
        all(sha(work/"restored"/n)==h for n,h in binding["ProtectedFiles"].items()),"JOINT_READBACK_CONSUMER_HASHES")
    rows=[];stats=[];feedback=[];calibration=[]
    for name in BOOKS:
        row=common.verify_book(work,name,p);rows.append(row);write(OUT/(name+"-result.json"),row)
        model=distributions(work,name);stats.append(model);write(OUT/(name+"-distribution-verification.json"),model)
        labels=cycles(work,name);feedback.append(labels);write(OUT/(name+"-cycle-verification.json"),labels)
        calibration.append(calibrate_cycles(work,name))
    funding_sources=[]
    for name in BOOKS:
        lane="MATCHED_PRIOR" if name=="JOINT_MATCHED_PRIOR" else "MATCHED_CONTEXT" if name=="JOINT_CONTEXT" else "UNCONDITIONAL"
        fixings=read(work/"restored"/(lane+"-funding-fixings.json"))
        for g in read(work/(name+"-funding-authority.json"))["Witnesses"]:
            observed=[v for k,v in fixings.items() if k.startswith(g["Symbol"]+":") and g["FromExclusive"]<v["At"]<=g["ThroughInclusive"]]
            funding_sources.append(dict(Book=name,Position=g["PositionId"],Symbol=g["Symbol"],Units=g["Units"],
                FromExclusive=g["FromExclusive"],ThroughInclusive=g["ThroughInclusive"],
                ChargeObservations=[dict(At=v["At"],BidKnown=v["Quote"]["Bid"] is not None,
                    FxKnown=v["Quote"]["QuoteToEur"] is not None) for v in observed],
                RepeatedWitnessesNotAdditiveCharges=True,MissingAuthorityNotZero=True))
    write(OUT/"financing-source-operands.json",funding_sources)
    pairs=[]
    for a,b in ((0,1),(1,2),(2,3),(1,4),(4,5)):
        left=rows[a]["ModelTerminalNetEur"];right=rows[b]["ModelTerminalNetEur"]
        pairs.append(dict(Reference=BOOKS[a],Successor=BOOKS[b],
            ConditionalTerminalNetDeltaEur=None if left is None or right is None else d96.sub(right,left),
            CommonSourceAndProtocol=True,EarlierV1FxRecoveryCausalEffectClaimed=False))
    write(OUT/"summary.json",dict(Study=p["Study"],Books=rows,Distributions=stats,CycleFeedback=feedback,CompleteCycleCalibration=calibration,PolicyPairs=pairs,
        MonetaryRows=sum(r["MonetaryRows"] for r in rows),FinalizedClocks=sum(r["FinalizedClocks"] for r in rows),
        CompleteEpisodes=sum(r["CompleteEpisodes"] for r in rows),ExactPublicProtectedMonetaryArithmetic=True,
        ContinuousDrawdownCertified=False,HistoricalBrokerAuthorityCertified=False,IndependentConfirmation=False,
        AnnualQualification=False,Orders=0,SourceBrokerRequests=0,OriginalStrategyReplays=0,RawTicksDecoded=0))
    for row in rows:print("JOINT_RESTORED_EXACT_MONETARY_RESULT",row,flush=True)
def resources():
    from . import owner_intervention_resource_closure as metrics
    p=check()
    need(os.environ.get("GITHUB_REPOSITORY")==metrics.REPO and not os.environ.get("R3_CUSTODY_PRIVATE_KEY_PEM"),
        "JOINT_RESOURCE_METADATA_ONLY_NO_KEY")
    try:
        refs=[];commits=set();runs={};jobs=[]
        for number in p["ResourcePullRequests"]:
            pr=metrics.api("/pulls/"+str(number));need(pr["merged_at"] is not None,"JOINT_RESOURCE_SOURCE_PR_NOT_MERGED")
            rows=metrics.pages("/pulls/"+str(number)+"/commits")
            need(len(rows)==pr["commits"],"JOINT_RESOURCE_PR_COMMIT_COMPLETENESS")
            hashes=[r["sha"] for r in rows];commits.update(hashes);commits.add(pr["merge_commit_sha"])
            refs.append(dict(Pr=number,Heads=hashes,Merge=pr["merge_commit_sha"]))
        for head in sorted(commits):
            for r in metrics.pages("/actions/runs?head_sha="+head,"workflow_runs"):
                need(r["head_sha"]==head,"JOINT_RESOURCE_EXACT_COMMIT");runs[r["id"]]=r
        for rid,r in sorted(runs.items()):
            for attempt in range(1,r["run_attempt"]+1):
                for j in metrics.pages("/actions/runs/"+str(rid)+"/attempts/"+str(attempt)+"/jobs","jobs"):
                    j["run_attempt"]=attempt;jobs.append(metrics.timed(j))
        need(len({(r["Run"],r["Attempt"],r["Id"]) for r in jobs})==len(jobs),"JOINT_RESOURCE_JOB_IDENTITIES")
        known=[r["ElapsedSeconds"] for r in jobs if r["ElapsedSeconds"] is not None]
        unknown=[r for r in jobs if r["TimingStatus"] not in ("EXECUTED_JOB_OBSERVED_ELAPSED","NOT_EXECUTED_SKIPPED_JOB")]
        write(OUT/"resource-usage.json",dict(PullRequests=refs,CommitCount=len(commits),RunCount=len(runs),Jobs=jobs,
            AllAttemptsIncluded=True,TechnicalFailuresIncluded=True,ObservedJobSeconds=sum(known,Decimal(0)),
            ObservedJobMinutes=sum(known,Decimal(0))/60,ExecutedJobsWithKnownTiming=len(known),
            SkippedJobs=sum(r["Conclusion"]=="skipped" for r in jobs),ExecutedJobsWithUnknownTiming=len(unknown),
            TimingCompleteForDeclaredScope=not unknown,ReadbackRegistrationAndLaterCommitsExcluded=True,
            TotalInterventionClaimed=False,BilledMinutes=False,ControlledSavingsBenchmark=False))
    except Exception as e:
        write(OUT/"resource-fetch-failure.json",dict(Complete=False,ExceptionType=type(e).__name__,
            ObservedJobSeconds=None,ConsumptionUnknownNotZero=True,MonetaryResultsPreserved=True,BilledMinutes=False))
        print("AUXILIARY_RESOURCE_CAPTURE_INCOMPLETE_MONETARY_RESULTS_PRESERVED")
def literal():
    check();common.literal()
    need(Decimal("2")-Decimal("1")-Decimal(".25")==Decimal(".75"),"JOINT_SIGNED_FINANCING_OPERAND_BOUNDARY")
    need(abs(se_calendar([1.,2.,-1.,-2.],[1,2,10,11])**2-1.0625)<1e-14,
        "JOINT_EXACT_IRREGULAR_CALENDAR_COVARIANCE_FIXTURE")
    fixture=outcome_metrics([Decimal(2),Decimal(-2)],[Decimal(".75"),Decimal(".25")],Decimal(1))
    need(fixture["ForecastMeanEur"]==1 and fixture["AbsoluteErrorEur"]==0 and fixture["Brier"]==Decimal(".0625"),
        "JOINT_WHOLE_CYCLE_OUTCOME_CALIBRATION_TYPED_OPERANDS")
    origin_rows=[dict(Symbol="S",OriginAt=86400001,Brier=Decimal(".25"))]*20+[
        dict(Symbol="T",OriginAt=172800001,Brier=Decimal(".75"))]
    need(day_origin_weighted(origin_rows,"Brier")==Decimal(".5"),"JOINT_REUSED_HORIZONS_DONT_MULTIPLY_DAY_ORIGIN_SUPPORT")
    print("JOINT_READBACK_TYPED_MONETARY_STATISTICAL_AND_CALENDAR_CONTRACT_PASS")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","literal","prepare","evaluate","resources"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="literal":literal()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="resources":resources()
    else:evaluate(v.work)
