"""Separate-run public evidence arithmetic; no model, label or portfolio rerun."""
import argparse,collections,hashlib,json,os,subprocess
from decimal import Decimal,localcontext
from pathlib import Path
import urllib.parse,urllib.request
from .remaining_causal_method_arithmetic import verify as arithmetic,shards,same
from .owner_intrahour_forecast_readback import resource_job
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
REG=Path("ops/three-front-authentic-readback-20261212.json")
RECOVERY=Path("ops/three-front-authentic-readback-recovery-20261212.json")
OUT=Path("evidence/three-front-authentic-readback")
STUDY="OWNER_THREE_FRONT_AUTHENTIC_READBACK_1"
REPO="mariancradulescu/mxm-quant-cloud"
def timed(job):
    if job["Conclusion"]!="skipped" and (job.get("StartedAt") is None or job.get("CompletedAt") is None):
        return dict(job,ElapsedSeconds=None,TimingStatus="EXECUTION_TIMESTAMPS_UNAVAILABLE_NOT_ZERO")
    return resource_job(job)
def check():
    p=read(REG)
    need(p["Study"]==STUDY and len(p["Evidence"])==5 and p["StudyPullRequests"]==[1094,1095,1096,1097,1098] and
        not any(p[k] for k in ("ModelsRerun","LabelsRegenerated","PortfolioReplayed","IndependentConfirmation",
            "SourceBrokerRequests","Orders","CloudActivated","BilledMinutesClaimed","ControlledSavingsClaimed")),
        "THREE_FRONT_REGISTRATION")
    need(timed(dict(Conclusion="cancelled",StartedAt=None,CompletedAt=None))["ElapsedSeconds"] is None,
        "THREE_FRONT_MISSING_TIME_NOT_ZERO")
    if RECOVERY.is_file():
        recovery=read(RECOVERY)
        need(recovery["Study"]=="OWNER_THREE_FRONT_AUTHENTIC_READBACK_RECOVERY_1" and recovery["RecoveryOf"]==48930693780 and
            recovery["FailedMain"]=="e6b265d2b7a7e8f7774c24023d93841979c629f2" and
            recovery["OriginalRegistrationBlob"]=="496bafa33896c598418e35a99e444b8ae881ccfb" and
            subprocess.check_output(["git","hash-object",str(REG)],text=True).strip()==recovery["OriginalRegistrationBlob"] and
            recovery["Failure"]=="UNDECLARED_REQUESTS_DEPENDENCY_IN_CLEAN_PYTHON_3_12" and
            recovery["ResourcePullRequests"]==[1094,1095,1096,1097,1098,1099] and
            not recovery["OriginalStudiesReexecuted"] and not recovery["ExistingResultsModified"],
            "THREE_FRONT_RECOVERY_IDENTITY")
    return p
def gitbytes(commit,path):return subprocess.check_output(["git","show",commit+":"+path])
def restore(commit,root,target):
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",commit],check=True)
    target.mkdir();manifest=gitbytes(commit,root+"/SHA256SUMS");names=set()
    (target/"SHA256SUMS").write_bytes(manifest)
    for line in manifest.decode().splitlines():
        digest,name=line.split(maxsplit=1);name=name.removeprefix("*").removeprefix("./")
        need(not Path(name).is_absolute() and ".." not in Path(name).parts and name not in names,"THREE_FRONT_PATH")
        raw=gitbytes(commit,root+"/"+name);need(hashlib.sha256(raw).hexdigest()==digest,"THREE_FRONT_SOURCE_HASH")
        path=target/name;path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(raw);names.add(name)
    return dict(Commit=commit,Path=root,Files=len(names),ManifestSha256=sha(target/"SHA256SUMS"),AllFileHashesMatched=True)
def fetch(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);receipts=[]
    for i,source in enumerate(p["Evidence"]):
        receipt=restore(source["Commit"],source["Path"],work/str(i))
        need(sha(work/str(i)/source["Summary"])==source["SummarySha256"],"THREE_FRONT_SUMMARY_BINDING");receipts.append(receipt)
    original=p["OriginalForecastProjection"]
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",original["Commit"]],check=True)
    raw=gitbytes(original["Commit"],original["Path"])
    need(hashlib.sha256(raw).hexdigest()==original["Sha256"],"THREE_FRONT_ACCEPTED_OPERANDS")
    (work/"original-forecast-operands.json").write_bytes(raw)
    dependency=p["ManagementDependencies"]
    restore(dependency["Commit"],dependency["Path"],work/"management-dependencies")
    need(sha(work/"management-dependencies"/"source-needs.json")==dependency["SourceNeedsSha256"],"THREE_FRONT_DEPENDENCY_BINDING")
    write(work/"restore.json",receipts)
    binding=dict(Study=STUDY,RegistrationSha256=sha(REG),NewStudyRestoredFiles=sum(r["Files"] for r in receipts),ResourceMetadataComplete=False,
        RecoveryOf=48930693780 if RECOVERY.is_file() else None,
        RecoveryRegistrationSha256=sha(RECOVERY) if RECOVERY.is_file() else None)
    write(work/"binding.json",binding)
    try:
        def api(path,params=None):
            url="https://api.github.com/repos/"+REPO+path
            if params:url+="?"+urllib.parse.urlencode(params)
            request=urllib.request.Request(url,headers={"Authorization":"Bearer "+os.environ["GH_TOKEN"],"Accept":"application/vnd.github+json"})
            with urllib.request.urlopen(request,timeout=60) as response:return json.load(response)
        commits=set()
        resource_prs=read(RECOVERY)["ResourcePullRequests"] if RECOVERY.is_file() else p["StudyPullRequests"]
        for pr in resource_prs:
            info=api("/pulls/"+str(pr));need(info["merged"] and info["base"]["ref"]=="main","THREE_FRONT_MERGED_SCOPE")
            commits.add(info["merge_commit_sha"]);rows=api("/pulls/"+str(pr)+"/commits",dict(per_page=100))
            need(len(rows)<100,"THREE_FRONT_COMMIT_PAGINATION");commits.update(r["sha"] for r in rows)
        runs={}
        for commit in sorted(commits):
            rows=api("/actions/runs",dict(head_sha=commit,per_page=100));need(rows["total_count"]<=100,"THREE_FRONT_RUN_PAGINATION")
            for r in rows["workflow_runs"]:need(r["head_sha"]==commit,"THREE_FRONT_RUN_SHA");runs[r["id"]]=r
        jobs=[];records=[]
        for r in sorted(runs.values(),key=lambda x:x["id"]):
            need(r["status"]=="completed","THREE_FRONT_RUN_NOT_FINAL")
            records.append(dict(Id=r["id"],Name=r["name"],HeadSha=r["head_sha"],Event=r["event"],Conclusion=r["conclusion"],
                Attempt=r["run_attempt"],StartedAt=r["run_started_at"],CompletedAt=r["updated_at"]))
            for attempt in range(1,r["run_attempt"]+1):
                rows=api("/actions/runs/"+str(r["id"])+"/attempts/"+str(attempt)+"/jobs",dict(per_page=100))
                need(rows["total_count"]<=100,"THREE_FRONT_JOB_PAGINATION")
                for j in rows["jobs"]:
                    need(j["status"]=="completed","THREE_FRONT_JOB_NOT_FINAL")
                    jobs.append(dict(Run=r["id"],Attempt=attempt,Id=j["id"],Name=j["name"],Conclusion=j["conclusion"],
                        StartedAt=j["started_at"],CompletedAt=j["completed_at"]))
        write(work/"runs.json",records);write(work/"jobs.json",jobs)
        binding.update(Commits=sorted(commits),Runs=len(records),Jobs=len(jobs),ResourcePullRequests=resource_prs,ResourceMetadataComplete=True)
        write(work/"binding.json",binding)
    except Exception as error:
        write(work/"resource-fetch-failure.json",dict(ErrorType=type(error).__name__,SourceEvidenceRestored=True,
            MonetaryReadbackMustContinue=True,ResourceConsumptionUnknownNotZero=True))
def evaluate(work):
    p=check();need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"THREE_FRONT_CREDENTIAL_FREE")
    need(read(work/"binding.json")["RegistrationSha256"]==sha(REG) and read(work/"binding.json")["RecoveryRegistrationSha256"]==(sha(RECOVERY) if RECOVERY.is_file() else None),"THREE_FRONT_BINDING")
    OUT.mkdir(parents=True,exist_ok=False);(OUT/"registration.json").write_bytes(REG.read_bytes())
    if RECOVERY.is_file():(OUT/"recovery-registration.json").write_bytes(RECOVERY.read_bytes())
    for name in ("binding.json","restore.json","runs.json"):
        if (work/name).is_file():(OUT/name).write_bytes((work/name).read_bytes())
    write(OUT/"study-status.json",dict(Study=STUDY,Complete=False,PublicSourceRestored=True))
    with localcontext() as c:
        c.prec=80
        write(OUT/"causal-method-arithmetic.json",arithmetic(work/"1"))
        accepted=read(work/"original-forecast-operands.json");lookup=collections.defaultdict(list)
        for row in accepted:lookup[row["Policy"],row["Cost"],row["Identity"]].append(row)
        forecasts=shards((work/"1").resolve(),"forecasts")
        for row in forecasts:
            old=lookup.get((row["Policy"],row["Cost"],row["Identity"]));need(old is not None and len(old)==2,"THREE_FRONT_ACCEPTED_PAIR")
            for source in old:
                for key in ("Position","Origin","CloseLabelIdentity","HoldLabelIdentity"):same(row[key],source[key])
                same(row["At"],source["DecisionAt"]);same(row["AvailableAt"],source["ActualAvailableAt"])
                same(row["ActualAdvantage"],source["HoldIncrementalNet"]-source["CloseIncrementalNet"])
                same(row["ActualAdvantage"],source["ActualAdvantage"])
        write(OUT/"original-monetary-operand-join.json",dict(NewForecastRows=len(forecasts),AcceptedForecastRows=len(accepted),
            AcceptedProjection=p["OriginalForecastProjection"],AllRealizedHoldMinusCloseReconciled=True,LabelIdentitiesAndMaturityReconciled=True,
            RawBrokerPricesRecomputed=False,IndependentAuditorConfirmation=False))
        cells=collections.defaultdict(list)
        for r in read(work/"1"/"support.json"):cells[r["Policy"],r["Cost"],r["Symbol"],r["Horizon"],r["Information"]].append(r)
        causes=[]
        for key,rows in sorted(cells.items()):
            causes.append(dict(Policy=key[0],Cost=key[1],Symbol=key[2],Horizon=key[3],Information=key[4],ReviewRows=len(rows),
                Reasons=dict(collections.Counter(r["Support"]["Status"] for r in rows)),
                MoneyOnlySupportedRows=sum(r["MoneyOnlySupported"] for r in rows),
                MatureMoneyOriginRange=[min(r["Support"]["MatureOrigins"] for r in rows),max(r["Support"]["MatureOrigins"] for r in rows)],
                MatureMoneyDayRange=[min(r["Support"]["MatureDays"] for r in rows),max(r["Support"]["MatureDays"] for r in rows)],
                NotIndependentOpportunities=True))
        write(OUT/"predictive-refusal-causes.json",causes)
        annual=read(work/"3"/"summary.json");full=read(work/"4"/"summary.json")
        need(annual["ClockCount"]==8760 and annual["MonthlyRestores"]==11 and annual["FinancialIntents"]==0 and
            annual["FinalCashEur"]==300 and annual["QualifiedPortfolioNetEur"] is None and full["TickObservationRecordsDecoded"]==524180558 and
            full["AllAcceptedAnnualTickPartitionsConsumed"] and not full["AnnualEconomicQualification"] and full["FinancialAdmissions"]==0,
            "THREE_FRONT_ANNUAL_SCOPE")
        rows=shards((work/"4").resolve(),"annual-admission-source")
        totals=dict(Indications=len(rows),KnownPricePoints=sum(r["SourcePointKnown"] for r in rows),
            CoveredDiagnosticPaths=sum(r["FullSourceResponseCoverageThroughDiagnosticHorizon"] for r in rows),
            LaterObservedPricePoints=sum(r["LaterPointObservedAfterRequest"] for r in rows))
        need(totals==full["Totals"] and len(rows)==151136 and all(not r["FinancialAdmission"] and not r["FuturePathInformationUsedForDecision"]
            for r in rows),"THREE_FRONT_ANNUAL_RECALC")
        write(OUT/"annual-source-readback.json",dict(Totals=totals,TickRows=524180558,CommonBookMonthlyRestores=11,
            HistoricalMonetaryAuthorityCertified=False,ProfitabilityEvaluated=False,AnnualQualified=False))
        dependency=read(work/"management-dependencies"/"summary.json");needs=read(work/"management-dependencies"/"source-needs.json")
        need(dependency["UniqueSourceDependencies"]==len(needs)==19 and dependency["Domains"]==12 and
            all(r["AlreadyOriginalQuoteResponseComplete"] for r in needs),"THREE_FRONT_DEPENDENCY_ROSTER")
        mapped=[dict(Dependency=r["Dependency"],Market=r["Market"],At=r["At"],
            AnnualSourceContainsExactClock=full["From"]<=r["At"]<full["Until"],
            ScopeState="WITHIN_ANNUAL_SOURCE_REQUIRES_EXACT_QUOTE_VALIDATION" if full["From"]<=r["At"]<full["Until"] else
                "OUTSIDE_ANNUAL_SOURCE_NOT_MISSING_ANNUAL_INFORMATION",OriginalResponseComplete=True,
            HistoricalUnknownWitnessRetained=True,IdenticalRecollectionJustified=False) for r in needs]
        write(OUT/"management-annual-scope.json",dict(Dependencies=mapped,SourceNeedsSha256=p["ManagementDependencies"]["SourceNeedsSha256"],
            AnnualFrom=full["From"],AnnualUntil=full["Until"],OutsideAnnualSource=sum(not r["AnnualSourceContainsExactClock"] for r in mapped),
            LegacyDomainsResolved=False,OtherEstateAuthoritiesRuledOut=False,HistoricalUnknownsCleared=False))
        native=read(work/"2"/"result.json")
        need(native["NativeBuildPassed"] and native["OfficialParentMetadataCompleted"] and not native["OnStartExecuted"] and
            native["RuntimeOutcome"]=="DENIED_BEFORE_ONSTART" and not any(native[k] for k in ("RealCredentialsUsed","AuthenticationRepeated",
                "RefreshConsumed","AccountAuthorityExtended","Orders","CloudActivated","CredentialIsolationCertified","WorkerQualified","PortfolioQualified")),
            "THREE_FRONT_NATIVE_SCOPE")
        write(OUT/"native-boundary-readback.json",dict(RuntimeOutcome=native["RuntimeOutcome"],OnStartExecuted=False,NativeBuildPassed=True,
            WorkerQualified=False,RealCredentialsUsed=False,Orders=0))
        unknown=[]
        if read(work/"binding.json")["ResourceMetadataComplete"]:
            jobs=[timed(j) for j in read(work/"jobs.json")];known=[j["ElapsedSeconds"] for j in jobs if j["ElapsedSeconds"] is not None]
            unknown=[j for j in jobs if j["TimingStatus"] not in ("NOT_EXECUTED_SKIPPED_JOB","EXECUTED_JOB_OBSERVED_ELAPSED")]
            write(OUT/"resource-usage.json",dict(Jobs=jobs,ObservedJobSeconds=sum(known,Decimal(0)),ObservedJobMinutes=sum(known,Decimal(0))/60,
                ExecutedJobsWithKnownTiming=len(known),SkippedJobs=sum(j["Conclusion"]=="skipped" for j in jobs),ExecutedJobsWithUnknownTiming=len(unknown),
                TimeTotalCompleteForDeclaredScope=not unknown,IncludesAllPrAndMergeRunsForRegisteredStudies=True,IncludesTechnicalFailures=True,
                ClosingReadbackAndLaterDocumentationExcluded=True,TotalInterventionClaimed=False,BilledMinutes=False,ControlledSavingsBenchmark=False))
        else:
            (OUT/"resource-fetch-failure.json").write_bytes((work/"resource-fetch-failure.json").read_bytes());unknown=[{}]
            write(OUT/"resource-usage.json",dict(ObservedJobSeconds=None,ObservedJobMinutes=None,TimeTotalCompleteForDeclaredScope=False,
                ResourceConsumptionUnknownNotZero=True,TotalInterventionClaimed=False,BilledMinutes=False,ControlledSavingsBenchmark=False))
    write(OUT/"study-status.json",dict(Study=STUDY,Complete=not unknown,ResourceReportComplete=not unknown,PublicSourceRestored=True,
        ModelsRerun=False,LabelsRegenerated=False,PortfolioReplayed=False,IndependentAuditorConfirmation=False))
    if unknown:raise RuntimeError("THREE_FRONT_AUXILIARY_REPORT_INCOMPLETE_MONETARY_RESULTS_PRESERVED")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","fetch","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="fetch":fetch(v.work)
    else:evaluate(v.work)
