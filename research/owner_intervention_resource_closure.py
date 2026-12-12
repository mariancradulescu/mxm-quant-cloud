"""Read-only Actions resources for the exact PR1102-1115 commit closure, including all attempts."""
import argparse,datetime,json,os,urllib.request
from decimal import Decimal
from pathlib import Path
from .bounded_exact_json import write
from .decode import need
REPO="mariancradulescu/mxm-quant-cloud"
OUT=Path("evidence/annual-complete-monetary-readback")
def api(path):
    req=urllib.request.Request("https://api.github.com/repos/"+REPO+path,headers={
        "Authorization":"Bearer "+os.environ["GH_TOKEN"],"Accept":"application/vnd.github+json"})
    with urllib.request.urlopen(req,timeout=60) as response:return json.load(response)
def pages(path,key=None):
    rows=[];page=1
    while True:
        d=api(path+("&" if "?" in path else "?")+"per_page=100&page="+str(page));batch=d[key] if key else d
        rows.extend(batch)
        if len(batch)<100:return rows
        page+=1;need(page<=100,"RESOURCE_PAGE_BOUND")
def timed(job):
    if job["conclusion"]=="skipped":return dict(Run=job["run_id"],Id=job["id"],Name=job["name"],Attempt=job.get("run_attempt"),
        Conclusion="skipped",ElapsedSeconds=None,TimingStatus="NOT_EXECUTED_SKIPPED_JOB")
    a=job.get("started_at");b=job.get("completed_at");elapsed=None
    status="EXECUTION_TIMESTAMPS_UNAVAILABLE_NOT_ZERO"
    if a and b and job["status"]=="completed":
        start=datetime.datetime.fromisoformat(a.replace("Z","+00:00"));end=datetime.datetime.fromisoformat(b.replace("Z","+00:00"))
        interval=end-start
        if interval.total_seconds()>=0:elapsed=Decimal(interval.days*86400+interval.seconds)+Decimal(interval.microseconds)/1000000;status="EXECUTED_JOB_OBSERVED_ELAPSED"
        else:status="INCONSISTENT_TIMESTAMPS_UNKNOWN_NOT_CLAMPED"
    return dict(Run=job["run_id"],Id=job["id"],Name=job["name"],Attempt=job.get("run_attempt"),Conclusion=job["conclusion"],
        StartedAt=a,CompletedAt=b,ElapsedSeconds=elapsed,TimingStatus=status)
def run():
    need(os.environ["GITHUB_REPOSITORY"]==REPO and not os.environ.get("R3_CUSTODY_PRIVATE_KEY_PEM"),"RESOURCE_READ_ONLY_NO_KEY")
    refs=[];commits=set();runs={};jobs=[]
    for number in range(1102,1116):
        pr=api("/pulls/"+str(number));need(pr["merged_at"] is not None,"RESOURCE_SOURCE_PR_NOT_MERGED")
        rows=pages("/pulls/"+str(number)+"/commits")
        need(len(rows)==pr["commits"],"RESOURCE_PR_COMMIT_COMPLETENESS")
        hashes=[x["sha"] for x in rows];commits.update(hashes);commits.add(pr["merge_commit_sha"])
        refs.append(dict(Pr=number,Heads=hashes,Merge=pr["merge_commit_sha"]))
    for head in sorted(commits):
        for r in pages("/actions/runs?head_sha="+head,"workflow_runs"):
            need(r["head_sha"]==head,"RESOURCE_EXACT_COMMIT");runs[r["id"]]=r
    for rid,r in sorted(runs.items()):
        for attempt in range(1,r["run_attempt"]+1):
            for j in pages("/actions/runs/"+str(rid)+"/attempts/"+str(attempt)+"/jobs","jobs"):
                j["run_attempt"]=attempt;jobs.append(timed(j))
    need(len({(j["Run"],j["Attempt"],j["Id"]) for j in jobs})==len(jobs),"RESOURCE_JOB_IDENTITY")
    known=[j["ElapsedSeconds"] for j in jobs if j["ElapsedSeconds"] is not None]
    unknown=[j for j in jobs if j["TimingStatus"] not in ("EXECUTED_JOB_OBSERVED_ELAPSED","NOT_EXECUTED_SKIPPED_JOB")]
    write(OUT/"resource-usage.json",dict(PullRequests=refs,CommitCount=len(commits),RunCount=len(runs),Jobs=jobs,
        AllAttemptsIncluded=True,TechnicalFailuresIncluded=True,ObservedJobSeconds=sum(known,Decimal(0)),
        ObservedJobMinutes=sum(known,Decimal(0))/60,ExecutedJobsWithKnownTiming=len(known),
        SkippedJobs=sum(j["Conclusion"]=="skipped" for j in jobs),ExecutedJobsWithUnknownTiming=len(unknown),
        TimingCompleteForDeclaredScope=not unknown,ReadbackRegistrationAndLaterCommitsExcluded=True,
        TotalInterventionClaimed=False,BilledMinutes=False,ControlledSavingsBenchmark=False))
def literal():
    need(timed(dict(conclusion="skipped",run_id=1,id=2,name="fixture"))["ElapsedSeconds"] is None,"RESOURCE_SKIP_NOT_BILLED_ZERO")
    need(timed(dict(conclusion="failure",run_id=1,id=3,name="fixture",status="completed"))["ElapsedSeconds"] is None,"RESOURCE_MISSING_TIME_UNKNOWN")
    r=timed(dict(conclusion="failure",run_id=1,id=4,name="fixture",status="completed",started_at="2026-12-12T00:00:00Z",completed_at="2026-12-12T00:00:02Z"))
    need(r["ElapsedSeconds"]==2,"RESOURCE_FAILURE_TIME_INCLUDED")
    print("RESOURCE_SKIPPED_UNKNOWN_AND_FAILURE_LITERAL_PASS")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["literal","capture"]);v=a.parse_args()
    if v.stage=="literal":literal()
    else:
        try:run()
        except Exception as e:
            write(OUT/"resource-fetch-failure.json",dict(Complete=False,ExceptionType=type(e).__name__,ObservedJobSeconds=None,
                ConsumptionUnknownNotZero=True,MonetaryResultsPreserved=True,BilledMinutes=False))
            print("AUXILIARY_RESOURCE_CAPTURE_INCOMPLETE_MONETARY_RESULTS_PRESERVED")
