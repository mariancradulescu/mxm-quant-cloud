"""Chronological VIEW collection with verified terminal-leaf exclusion and targeted resume.
No credential rotation, repeated verified interval, or implied annual completeness.
"""
import argparse,os,re
from collections import defaultdict
from pathlib import Path
from . import owner_annual_view_tick_week as week
from . import owner_annual_context_m15_tick_extension as original
from . import owner_confirmation_context as context
from . import owner_confirmation_readiness as readiness
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
DAY=week.DAY
GOOD=week.GOOD
PLAN=week.PLAN
PUBLIC=week.PUBLIC
def check(reg):
    need(re.fullmatch(r"ops/annual-view-tick-resume-[0-9]{8}-[0-9]{2}\.json",str(reg)) is not None,"RESUME_MARKER_PATH")
    p=read(reg);old=original.check();readiness.registered()
    if "Recovery" in p:
        prior=Path("ops/annual-view-tick-resume-20261209-01.json")
        need(p["Recovery"]==dict(FailedRun=48248370365,FailedRevision="ccd93aff0f08ea651db148105f440336a4129aba",JobsStarted=0,OriginalRegistration=str(prior)) and
            {k:v for k,v in p.items() if k!="Recovery"}==read(prior),
            "RESUME_RECOVERY_EXACT_UNSTARTED_SCOPE")
    need(p["Study"]=="OWNER_ANNUAL_VIEW_TARGETED_RESUME_2" and p["Scope"]=="accounts" and
        p["InitialFullDayRun"]==48232076758 and p["InitialFullDayPublicArtifact"]==16250624392 and
        p["InitialFullDayPublicSha256"]=="c066bfdeefbf8fdf93e73b12f2606ca19adbbbd20ad72ca495f6d821ae3a855c" and
        old["FromMs"]<=week.ms(p["FromUtc"])<week.ms(p["UntilExclusiveUtc"])<=old["UntilMs"] and
        week.ms(p["FromUtc"])>=week.ms(old["TickDay"])+DAY and
        p["PageBudgetPerSymbolSideDay"]==64 and p["MaximumRequestsPerDay"]==1800 and p["DayDeadlineSeconds"]==1080 and
        0<p["ExpectedNewSymbolSideDays"]<=7*13*2 and p["ExpectedNewWindows"]>=p["ExpectedNewSymbolSideDays"] and
        p["Orders"]==0 and not p["CloudActivated"] and not p["RefreshAuthorized"] and not p["PairMigrationCompleted"] and
        not p["HistoricalQualification"] and bool(p["Prior"]) and len({x["Run"] for x in p["Prior"]})==len(p["Prior"]) and
        all(isinstance(x["Run"],int) and x["Run"]>0 and isinstance(x["Artifact"],int) and x["Artifact"]>0 and
            re.fullmatch("[0-9a-f]{64}",x["Sha256"]) and x["Study"] in
            ("OWNER_ANNUAL_VIEW_TICK_WEEK_CONTINUATION_1","OWNER_ANNUAL_VIEW_TARGETED_RESUME_2") for x in p["Prior"]),
        "RESUME_REGISTRATION")
    return p,old
def grid(p,old):
    first=[(at,at+60000) for _,_,at in context.windows()]
    second=[(int(d.timestamp()*1000),int(d.timestamp()*1000)+60000) for d in readiness.dates()]
    rows=[]
    for day in range(week.ms(p["FromUtc"]),week.ms(p["UntilExclusiveUtc"]),DAY):
        for symbol in old["Symbols"]:
            ex=first+(second if symbol in readiness.SYMBOLS else [])
            for side in ("BID","ASK"):
                rows.append(dict(Day=day,Symbol=symbol,Side=side,Windows=week.subtract(day,day+DAY-1,ex)))
    return rows
def key(r):return r["Day"],r["Symbol"],r["Side"]
def partition(window):
    """Only exactly witnessed terminal leaves remove future collection demand."""
    leaves=window["Leaves"];cursor=window["From"];verified=[];n=0
    for lo,hi,status,at,count in sorted(leaves):
        need(lo==cursor and lo<=hi<=window["Through"] and isinstance(count,int) and count>=0,"RESUME_PRIOR_LEAF_PARTITION")
        cursor=hi+1
        if status in GOOD:
            need(at is not None and at>0 and (status!="PROVIDER_NO_QUOTES" or count==0),"RESUME_PRIOR_LEAF_WITNESS")
            verified.append([lo,hi]);n+=count
        else:need(count==0,"RESUME_UNVERIFIED_COUNT")
    need(cursor==window["Through"]+1 and n==window["Rows"] and
        window["Complete"]==(bool(leaves) and len(verified)==len(leaves)),"RESUME_PRIOR_LEAF_PARITY")
    return verified
def inspect_summary(spec,s,old):
    need(s["Study"]==spec["Study"] and s["RunId"]==str(spec["Run"]) and s["Orders"]==0 and
        not s["CloudActivated"] and not s["RefreshAttempted"] and s["PriorProbeWindowsExcluded"] and
        not s["AnnualExecutionCoverageCertified"] and not s["HistoricalQualification"] and
        s["VerifiedPackets"]>=0 and s["UnverifiedPackets"]>=0,"RESUME_PRIOR_SUMMARY_BINDING")
    if spec["Study"]=="OWNER_ANNUAL_VIEW_TICK_WEEK_CONTINUATION_1":
        need(spec=={"Run":48237176242,"Artifact":16254411446,"Sha256":"7ca82e47d4061f5856449a7ef3f0939ee7779a7781da595f36c4fa18b76888fb","Study":"OWNER_ANNUAL_VIEW_TICK_WEEK_CONTINUATION_1"},"RESUME_FIRST_WEEK_IDENTITY")
        _,planned=week.check()
    else:
        planned=s["PlannedRows"]
        need(s["ProcessVerified"] is True,"RESUME_PROCESS_UNVERIFIED")
    allowed={key(r):r["Windows"] for r in planned}
    need(len(allowed)==len(planned) and len(allowed)==s["SymbolSideDaysPlanned"] and
        sum(len(x) for x in allowed.values())==s["WindowsPlanned"],"RESUME_PRIOR_PLAN_CARDINALITY")
    rows=s["Rows"]
    need(len(rows)==s["SymbolSideDaysVerified"] and len({key(r) for r in rows})==len(rows),"RESUME_PRIOR_REPORT_CARDINALITY")
    coverage=defaultdict(list);windows=[]
    for r in rows:
        day,symbol,side=key(r)
        need(key(r) in allowed and day%DAY==0 and old["FromMs"]<=day<old["UntilMs"] and symbol in old["Symbols"] and side in ("BID","ASK") and
            [[w["From"],w["Through"]] for w in r["Windows"]]==allowed[key(r)] and
            all(day<=w["From"]<=w["Through"]<day+DAY for w in r["Windows"]),"RESUME_PRIOR_SCOPE")
        for w in r["Windows"]:
            coverage[key(r)].extend(partition(w));windows.append(w)
    complete=len(rows)==len(planned) and len(windows)==s["WindowsPlanned"] and all(w["Complete"] for w in windows) and s["UnverifiedPackets"]==0
    need(len(windows)==s["WindowsVerified"] and sum(w["Complete"] for w in windows)==s["CompleteWindows"] and
        sum(w["Rows"] for w in windows)==s["NewAcceptedTickRecords"] and
        s["ScopeComplete"]==complete and (not rows or s["AccountAuthenticated"] and s["ProviderViewScopeVerified"] and s["VerifiedPackets"]>0),
        "RESUME_PRIOR_COVERAGE_PARITY")
    return coverage
def remaining(rows,coverage):
    result=[]
    for r in rows:
        pieces=[]
        for a,b in r["Windows"]:pieces.extend(week.subtract(a,b,coverage.get(key(r),[])))
        if pieces:result.append(dict(r,Windows=pieces))
    return result
def load_prior(reg,p,old):
    covered=defaultdict(list);summaries=[]
    for i,spec in enumerate(p["Prior"]):
        path=PLAN/f"prior-{i}.json";s=read(path)
        for k,ranges in inspect_summary(spec,s,old).items():covered[k].extend(ranges)
        summaries.append(dict(spec,SummarySha256=sha(path)))
    rows=remaining(grid(p,old),covered)
    need(rows and len(rows)==p["ExpectedNewSymbolSideDays"] and
        sum(len(r["Windows"]) for r in rows)==p["ExpectedNewWindows"] and
        len({r["Day"] for r in rows})<=7,"RESUME_NEW_SCOPE_CARDINALITY")
    return rows,summaries
def plan(reg):
    p,old=check(reg);PLAN.mkdir(exist_ok=False)
    if "Recovery" in p:
        import urllib.request,json
        base="https://api.github.com/repos/mariancradulescu/mxm-quant-cloud/actions/runs/"+str(p["Recovery"]["FailedRun"])
        def get(url):
            req=urllib.request.Request(url,headers={"Authorization":"Bearer "+os.environ["GH_TOKEN"],"Accept":"application/vnd.github+json","User-Agent":"MXM-readonly-recovery"})
            with urllib.request.urlopen(req,timeout=30) as reply:return json.load(reply)
        run=get(base);jobs=get(base+"/jobs")
        need(run["head_sha"]==p["Recovery"]["FailedRevision"] and run["status"]=="completed" and run["conclusion"]=="failure" and
            jobs["total_count"]==0 and not jobs["jobs"],"RESUME_RECOVERY_NO_EXECUTION")

    initial=PLAN/"initial-original"
    verified_download(p["InitialFullDayPublicArtifact"],p["InitialFullDayRun"],p["InitialFullDayPublicSha256"],initial)
    s=read(initial/"summary.json");a=read(initial/"auth-diagnostic.json")
    need(s["RunId"]==a["RunId"]==str(p["InitialFullDayRun"]) and s["RegistrationSha256"]==sha(original.REG) and
        a["AccountAuthenticated"] and a["ProviderViewScopeVerified"] and a["CompletedPartitions"]==[0,1,2] and
        not a["RefreshAttempted"] and s["FullyVerifiedM15Windows"]==156 and s["FullyVerifiedTwoSidedDays"]==13 and
        s["NewClosedM15Bars"]==313593 and s["NewTickRecords"]==1622421 and
        all(len(x["TickSides"])==2 and all(y["AllTerminalResponsesVerified"] for y in x["TickSides"].values()) for x in s["Symbols"]),
        "RESUME_INITIAL_SCOPE")
    import shutil
    shutil.rmtree(initial)
    for i,spec in enumerate(p["Prior"]):
        folder=PLAN/f"archive-{i}"
        verified_download(spec["Artifact"],spec["Run"],spec["Sha256"],folder)
        (PLAN/f"prior-{i}.json").write_bytes((folder/"summary.json").read_bytes());shutil.rmtree(folder)
    rows,summaries=load_prior(reg,p,old)
    write(PLAN/"plan.json",dict(Study=p["Study"],RunId=os.environ["GITHUB_RUN_ID"],RegistrationSha256=sha(reg),
        PriorPublicSha256=p["Prior"][-1]["Sha256"],PriorSummaries=summaries,Rows=rows,
        PriorProbeWindowsExcluded=True,GlobalSourceInventoryComplete=False,Orders=0,CloudActivated=False))
def load_plan(reg):
    p,old=check(reg);rows,summaries=load_prior(reg,p,old);v=read(PLAN/"plan.json")
    need(v["Study"]==p["Study"] and v["RunId"]==os.environ["GITHUB_RUN_ID"] and v["RegistrationSha256"]==sha(reg) and
        v["PriorPublicSha256"]==p["Prior"][-1]["Sha256"] and v["PriorSummaries"]==summaries and
        v["Rows"]==rows and v["Orders"]==0 and not v["CloudActivated"] and not v["GlobalSourceInventoryComplete"],
        "RESUME_PLAN_BINDING")
    return dict(p,PriorPublicSha256=p["Prior"][-1]["Sha256"]),v
def verify(reg):
    p,v=load_plan(reg)
    week.verify(lambda:load_plan(reg))
    path=PUBLIC/"summary.json";s=read(path)
    s["PlannedRows"]=v["Rows"];s["ProcessVerified"]=True
    cover=defaultdict(list)
    for row in s["Rows"]:
        for window in row["Windows"]:cover[key(row)].extend(partition(window))
    missing=remaining(v["Rows"],cover)
    s["MissingRanges"]=missing
    s["MissingWindowFragments"]=sum(len(r["Windows"]) for r in missing)
    s["ScopeComplete"]=not missing and s["UnverifiedPackets"]==0 and s["AccountAuthenticated"] and s["ProviderViewScopeVerified"]
    s["RegistrationSha256"]=sha(reg);s["PriorSummaries"]=v["PriorSummaries"]
    write(path,s)
    inspect_summary({"Study":p["Study"],"Run":int(os.environ["GITHUB_RUN_ID"])},s,original.check())
    print("RESUME_COVERAGE",s["CompleteWindows"],s["WindowsPlanned"],s["VerifiedPackets"],s["UnverifiedPackets"],s["ScopeComplete"],s["MissingWindowFragments"],flush=True)
def coverage():
    s=read(PUBLIC/"summary.json")
    need(s["ProcessVerified"] and s["ScopeComplete"] and s["CompleteWindows"]==s["WindowsPlanned"] and
        s["VerifiedPackets"]>0 and s["UnverifiedPackets"]==0 and not s["MissingRanges"],"RESUME_SCOPE_INCOMPLETE_ARTIFACT_RETAINED")
def main():
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","plan","capture","verify","coverage"]);a.add_argument("--registration",type=Path,required=True);v=a.parse_args()
    p,old=check(v.registration)
    if v.stage=="check":
        week.recovery.check_manual_view()
        row=dict(Day=0,Symbol="X",Side="BID",Windows=[[0,10]])
        need(remaining([row],{key(row):[[0,2],[5,7],[9,10]]})==[dict(row,Windows=[[3,4],[8,8]])],"RESUME_PARTIAL_LITERAL")
        need(remaining([row],{key(row):[[0,10]]})==[],"RESUME_COMPLETE_NOT_REPEATED")
    elif v.stage=="plan":plan(v.registration)
    elif v.stage=="capture":week.capture(lambda:load_plan(v.registration))
    elif v.stage=="verify":verify(v.registration)
    else:coverage()
if __name__=="__main__":main()
