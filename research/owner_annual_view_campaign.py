"""One OWNER-authorized annual VIEW campaign; bounded serial jobs, verified leaves.
Existing source gate, recipient separation and read-only socket unchanged.
No automatic retry of authentication or uncertain provider response.
"""
import argparse,json,os,re,shutil,subprocess
from pathlib import Path
from collections import defaultdict
from . import owner_annual_view_tick_resume as resume
from . import owner_annual_view_tick_week as week
from . import owner_annual_context_m15_tick_extension as original
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
ROOT=Path("annual-campaign-plan")
STUDY="OWNER_ANNUAL_VIEW_CAMPAIGN_1"
SEED=Path("ops/annual-view-campaign-20261209-01.json")
def check(reg):
    p=read(reg);o=original.check();base=read(SEED)
    need(re.fullmatch(r"ops/annual-view-campaign-[0-9]{8}-[0-9]{2}\.json",str(reg)) is not None and
        p.keys()==base.keys() and all(p[k]==base[k] for k in base if k!="Prior") and
        p["Study"]==STUDY and week.ms(p["FromUtc"])==o["FromMs"] and week.ms(p["UntilExclusiveUtc"])==o["UntilMs"] and
        p["ShardDays"]==14 and p["MaxShards"]==27 and p["Scope"]=="accounts" and
        not p["RefreshAuthorized"] and not p["PairMigrationCompleted"] and p["Orders"]==0 and
        not p["CloudActivated"] and not p["HistoricalQualification"],"CAMPAIGN_SCOPE")
    need(p["Prior"][:len(base["Prior"])]==base["Prior"] and len({x["Artifact"] for x in p["Prior"]})==len(p["Prior"]) and
        all(x["Study"] in ("OWNER_ANNUAL_VIEW_TICK_WEEK_CONTINUATION_1","OWNER_ANNUAL_VIEW_TARGETED_RESUME_2",STUDY) and
        isinstance(x["Run"],int) and x["Run"]>0 and isinstance(x["Artifact"],int) and x["Artifact"]>0 and
        re.fullmatch("[0-9a-f]{64}",x["Sha256"]) for x in p["Prior"]),"CAMPAIGN_PRIOR_IDENTITY")
    week.recovery.check_manual_view()
    return p,o
def prior_coverage(p,o):
    covered=defaultdict(list); receipts=[];ROOT.mkdir(exist_ok=False)
    initial=ROOT/"initial"
    verified_download(p["InitialFullDayPublicArtifact"],p["InitialFullDayRun"],p["InitialFullDayPublicSha256"],initial)
    s=read(initial/"summary.json");a=read(initial/"auth-diagnostic.json");day=week.ms(o["TickDay"])
    need(s["RunId"]==a["RunId"]==str(p["InitialFullDayRun"]) and s["RegistrationSha256"]==sha(original.REG) and
        a["AccountAuthenticated"] and a["ProviderViewScopeVerified"] and a["CompletedPartitions"]==[0,1,2] and
        not a["RefreshAttempted"] and s["FullyVerifiedTwoSidedDays"]==13 and s["FullyVerifiedM15Windows"]==156 and
        {x["Symbol"] for x in s["Symbols"]}==set(o["Symbols"]),"CAMPAIGN_INITIAL")
    for x in s["Symbols"]:
        need(set(x["TickSides"])=={"BID","ASK"},"CAMPAIGN_INITIAL_SIDES")
        for side,y in x["TickSides"].items():
            need(y["From"]==day and y["Until"]==day+week.DAY and y["AllTerminalResponsesVerified"],"CAMPAIGN_INITIAL_DAY")
            covered[(day,x["Symbol"],side)].append([day,day+week.DAY-1])
    receipts.append(dict(Run=p["InitialFullDayRun"],Artifact=p["InitialFullDayPublicArtifact"],Sha256=p["InitialFullDayPublicSha256"],SummarySha256=sha(initial/"summary.json")))
    shutil.rmtree(initial)
    for i,spec in enumerate(p["Prior"]):
        folder=ROOT/f"prior-{i}"
        verified_download(spec["Artifact"],spec["Run"],spec["Sha256"],folder)
        report=read(folder/"summary.json")
        for k,ranges in resume.inspect_summary(spec,report,o).items():covered[k].extend(ranges)
        receipts.append(dict(spec,SummarySha256=sha(folder/"summary.json")))
        shutil.rmtree(folder)
    return covered,receipts
def shards(rows,size):
    days=sorted({r["Day"] for r in rows})
    groups=[set(days[i:i+size]) for i in range(0,len(days),size)]
    return [[r for r in rows if r["Day"] in group] for group in groups]
def plan(reg):
    p,o=check(reg);covered,receipts=prior_coverage(p,o)
    # Registered older one-minute probes remain excluded, not silently counted
    # as complete. Their terminal coverage needs independent inventory/readback.
    grid=resume.grid(p,o)
    rows=resume.remaining(grid,covered)
    batches=shards(rows,p["ShardDays"])
    need(len(batches)<=p["MaxShards"] and sum(map(len,batches))==len(rows),"CAMPAIGN_SHARD_PARTITION")
    manifest=dict(Study=STUDY,RunId=os.environ["GITHUB_RUN_ID"],RegistrationSha256=sha(reg),
        Prior=receipts,Shards=[],GlobalSourceInventoryComplete=False,PriorProbeWindowsExcluded=True,
        AuthorizedFullYearSymbolSideDays=365*13*2,RemainingSymbolSideDays=len(rows),
        RemainingWindows=sum(len(r["Windows"]) for r in rows),Orders=0,CloudActivated=False)
    for i,batch in enumerate(batches):
        f=ROOT/f"shard-{i:02}.json"
        write(f,dict(Study=STUDY,RunId=manifest["RunId"],RegistrationSha256=sha(reg),
            PriorPublicSha256=p["Prior"][-1]["Sha256"],Rows=batch,Shard=i,
            PriorProbeWindowsExcluded=True,GlobalSourceInventoryComplete=False,Orders=0,CloudActivated=False))
        manifest["Shards"].append(dict(Index=i,Sha256=sha(f),Days=len({r["Day"] for r in batch}),
            SymbolSideDays=len(batch),Windows=sum(len(r["Windows"]) for r in batch)))
    write(ROOT/"manifest.json",manifest)
    print("CAMPAIGN_PLAN",len(batches),len(rows),manifest["RemainingWindows"],flush=True)
def checkpoint_queue(reg,index):
    p,o=check(reg);m=read(ROOT/"manifest.json")
    need(m["Study"]==STUDY and m["RunId"]==os.environ["GITHUB_RUN_ID"] and
        m["RegistrationSha256"]==sha(reg) and m["Orders"]==0 and not m["CloudActivated"],
        "CAMPAIGN_CHECKPOINT_MANIFEST")
    initial=[]
    for i,part in enumerate(m["Shards"]):
        f=ROOT/f"shard-{i:02}.json";v=read(f)
        need(part["Index"]==i and sha(f)==part["Sha256"] and v["Shard"]==i and
            v["RunId"]==m["RunId"] and v["RegistrationSha256"]==sha(reg),"CAMPAIGN_CHECKPOINT_BASE")
        initial.extend(v["Rows"])
    need(len(initial)==len({resume.key(x) for x in initial})==m["RemainingSymbolSideDays"],
        "CAMPAIGN_CHECKPOINT_INITIAL_ROSTER")
    if index==0:return p,o,m,initial,None
    f=Path("annual-campaign-prior-checkpoint/checkpoint.json")
    expected=os.environ.get("PRIOR_CHECKPOINT_SHA","")
    need(re.fullmatch("[0-9a-f]{64}",expected) is not None and sha(f)==expected,
        "CAMPAIGN_CHECKPOINT_DIGEST")
    c=read(f)
    need(c["Study"]==STUDY and c["RunId"]==m["RunId"] and c["Shard"]==index-1 and
        c["ManifestSha256"]==sha(ROOT/"manifest.json") and c["RegistrationSha256"]==sha(reg) and
        c["Orders"]==0 and not c["CloudActivated"] and c["ContinuationAllowed"] is True,
        "CAMPAIGN_CHECKPOINT_IDENTITY")
    remaining=c["RemainingRows"];allowed={resume.key(x):x["Windows"] for x in initial}
    need(len(remaining)==len({resume.key(x) for x in remaining}) and all(
        resume.key(x) in allowed and x["Windows"] and
        all(any(a<=lo<=hi<=b for a,b in allowed[resume.key(x)]) for lo,hi in x["Windows"]) for x in remaining),
        "CAMPAIGN_CHECKPOINT_REMAINING_SCOPE")
    return p,o,m,remaining,expected

def load(reg,index):
    p,o,m,queue,parent=checkpoint_queue(reg,index)
    need(0<=index<p["MaxShards"] and bool(queue),"CAMPAIGN_CHECKPOINT_SLOT")
    rows=shards(queue,p["ShardDays"])[0]
    v=dict(Study=STUDY,RunId=m["RunId"],RegistrationSha256=sha(reg),
        PriorPublicSha256=p["Prior"][-1]["Sha256"],Rows=rows,Shard=index,
        PriorProbeWindowsExcluded=True,GlobalSourceInventoryComplete=False,Orders=0,CloudActivated=False,
        ParentCheckpointSha256=parent)
    week.PLAN.mkdir(exist_ok=True)
    write(week.PLAN/"plan.json",v)
    return dict(p,PriorPublicSha256=p["Prior"][-1]["Sha256"]),v

def coverage_units(rows):
    return sum(hi-lo+1 for r in rows for lo,hi in r["Windows"])

def advance_queue(queue,planned,summary,covered):
    # Only a completely read-back scope or explicitly budget-limited terminal
    # leaves may advance. Authentication, response and integrity failures stop.
    need(summary["ProcessVerified"] is True and summary["AccountAuthenticated"] is True and
        summary["ProviderViewScopeVerified"] is True and summary["UnverifiedPackets"]==0 and
        summary["PlannedRows"]==planned and len(summary["Rows"])==len(planned) and
        summary["VerifiedPackets"]>0,"CAMPAIGN_CONTINUATION_CRITICAL")
    statuses=[leaf[2] for r in summary["Rows"] for w in r["Windows"] for leaf in w["Leaves"]]
    need(all(s in week.GOOD or s=="PENDING_BUDGET" for s in statuses),
        "CAMPAIGN_CONTINUATION_UNSAFE_LEAF")
    missing=resume.remaining(planned,covered)
    need(missing==summary["MissingRanges"] and summary["ScopeComplete"]==(not missing) and
        (not missing or "PENDING_BUDGET" in statuses),"CAMPAIGN_CONTINUATION_COVERAGE")
    left=resume.remaining(queue,covered)
    need(coverage_units(left)<coverage_units(queue),"CAMPAIGN_CONTINUATION_NO_PROGRESS")
    return left

def advance(reg,index):
    p,o,m,queue,parent=checkpoint_queue(reg,index)
    _,v=load(reg,index)
    s=read(Path("annual-campaign-public/summary.json"))
    need(s["Shard"]==index and s["RegistrationSha256"]==sha(reg) and
        s["CampaignManifestSha256"]==sha(ROOT/"manifest.json") and
        s["PlanSha256"]==sha(week.PLAN/"plan.json"),"CAMPAIGN_CONTINUATION_PLAN_BINDING")
    covered=resume.inspect_summary(dict(Study=STUDY,Run=int(m["RunId"])),s,o)
    left=advance_queue(queue,v["Rows"],s,covered)
    f=Path("annual-campaign-checkpoint/checkpoint.json");f.parent.mkdir(exist_ok=False)
    write(f,dict(Study=STUDY,RunId=m["RunId"],Shard=index,ManifestSha256=sha(ROOT/"manifest.json"),
        RegistrationSha256=sha(reg),ParentCheckpointSha256=parent,
        PublicSummarySha256=sha(Path("annual-campaign-public/summary.json")),RemainingRows=left,
        ContinuationAllowed=True,Orders=0,CloudActivated=False))
    with open(os.environ["GITHUB_OUTPUT"],"a") as out:
        out.write("remaining="+str(bool(left)).lower()+"\ncheckpoint_sha="+sha(f)+"\n")
    need(not left or index+1<p["MaxShards"],"CAMPAIGN_CHECKPOINT_SLOT_LIMIT")

def verify(reg,index):
    p,v=load(reg,index);week.verify(lambda:load(reg,index))
    s=read(week.PUBLIC/"summary.json");s["PlannedRows"]=v["Rows"];s["ProcessVerified"]=True;s["Shard"]=index
    s["RegistrationSha256"]=sha(reg);s["CampaignManifestSha256"]=sha(ROOT/"manifest.json")
    covered=defaultdict(list)
    for row in s["Rows"]:
        for window in row["Windows"]:covered[resume.key(row)].extend(resume.partition(window))
    s["MissingRanges"]=resume.remaining(v["Rows"],covered)
    s["MissingWindowFragments"]=sum(len(x["Windows"]) for x in s["MissingRanges"])
    s["ScopeComplete"]=not s["MissingRanges"] and s["UnverifiedPackets"]==0 and s["AccountAuthenticated"] and s["ProviderViewScopeVerified"]
    resume.inspect_summary(dict(Study=STUDY,Run=int(os.environ["GITHUB_RUN_ID"])),s,original.check())
    write(week.PUBLIC/"summary.json",s)
    # A dynamic shard may differ from its initial manifest slot. Preserve
    # its actual byte-exact capture plan for downstream canonical ingestion.
    shutil.copyfile(week.PLAN/"plan.json",week.PUBLIC/"actual-plan.json")
    need(sha(week.PUBLIC/"actual-plan.json")==s["PlanSha256"],"CAMPAIGN_ACTUAL_PLAN_CONSERVATION")
    print("CAMPAIGN_READBACK",index,s["ScopeComplete"],s["NewAcceptedTickRecords"],s["MissingWindowFragments"],flush=True)
def check_literals():
    rows=[dict(Day=i*week.DAY,Symbol="X",Side="BID",Windows=[[i*week.DAY,i*week.DAY+10]]) for i in range(31)]
    r=resume.remaining(rows,{resume.key(rows[0]):rows[0]["Windows"],resume.key(rows[1]):[[week.DAY,week.DAY+4]]})
    need(len(r)==30 and r[0]["Windows"]==[[week.DAY+5,week.DAY+10]] and [len(x) for x in shards(r,14)]==[14,14,2],"CAMPAIGN_RESUME_LITERAL")
    planned=rows[:14];cover={resume.key(x):x["Windows"] for x in planned[:-1]}
    last=planned[-1];lo,hi=last["Windows"][0];cover[resume.key(last)]=[[lo,hi-1]]
    missing=resume.remaining(planned,cover)
    summary=dict(ProcessVerified=True,AccountAuthenticated=True,ProviderViewScopeVerified=True,
        UnverifiedPackets=0,VerifiedPackets=14,PlannedRows=planned,ScopeComplete=False,MissingRanges=missing,
        Rows=[dict(x,Windows=[dict(Leaves=[[0,0,"PENDING_BUDGET",None,0]])]) for x in planned])
    left=advance_queue(rows,planned,summary,cover)
    need(left[0]["Windows"]==[[hi,hi]] and len(left)==18 and
        coverage_units(left)==coverage_units(rows)-coverage_units(planned)+1,"CAMPAIGN_CHECKPOINT_LITERAL")
    for bad in (dict(summary,UnverifiedPackets=1),dict(summary,AccountAuthenticated=False),
                dict(summary,Rows=[dict(Windows=[dict(Leaves=[[0,0,"UNVERIFIED_RESPONSE",None,0]])])]+summary["Rows"][1:])):
        try:advance_queue(rows,planned,bad,cover)
        except Exception:continue
        raise AssertionError("CAMPAIGN_CRITICAL_MUST_STOP")
def main():
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","plan","capture","verify","coverage","advance"]);a.add_argument("--registration",type=Path,required=True);a.add_argument("--shard",type=int,default=0);v=a.parse_args()
    check(v.registration);check_literals()
    if v.stage=="plan":plan(v.registration)
    elif v.stage=="capture":week.capture(lambda:load(v.registration,v.shard))
    elif v.stage=="verify":verify(v.registration,v.shard)
    elif v.stage=="coverage":resume.coverage()
    elif v.stage=="advance":advance(v.registration,v.shard)
if __name__=="__main__":main()
