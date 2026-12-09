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
    need(re.fullmatch(r"ops/annual-view-campaign-[0-9]{8}-[0-9]{2}\\.json",str(reg)) is not None and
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
def load(reg,index):
    p,o=check(reg);m=read(ROOT/"manifest.json");f=ROOT/f"shard-{index:02}.json";v=read(f)
    need(m["Study"]==v["Study"]==STUDY and m["RunId"]==v["RunId"]==os.environ["GITHUB_RUN_ID"] and
        m["RegistrationSha256"]==v["RegistrationSha256"]==sha(reg) and 0<=index<len(m["Shards"]) and
        m["Shards"][index]["Index"]==v["Shard"]==index and sha(f)==m["Shards"][index]["Sha256"] and
        v["PriorPublicSha256"]==p["Prior"][-1]["Sha256"] and v["Orders"]==m["Orders"]==0 and
        not v["CloudActivated"] and not m["CloudActivated"] and not v["GlobalSourceInventoryComplete"],"CAMPAIGN_PLAN_BINDING")
    allowed={resume.key(x):x["Windows"] for x in resume.grid(p,o)}
    rows=v["Rows"];q=m["Shards"][index]
    need(len(rows)==len({resume.key(x) for x in rows})==q["SymbolSideDays"] and
        0<len({x["Day"] for x in rows})==q["Days"]<=p["ShardDays"] and sum(len(x["Windows"]) for x in rows)==q["Windows"] and
        all(resume.key(x) in allowed and x["Windows"] and all(any(a<=lo<=hi<=b for a,b in allowed[resume.key(x)]) for lo,hi in x["Windows"]) for x in rows),"CAMPAIGN_SHARD_SCOPE")
    week.PLAN.mkdir(exist_ok=True)
    (week.PLAN/"plan.json").write_bytes(f.read_bytes())
    return dict(p,PriorPublicSha256=p["Prior"][-1]["Sha256"]),v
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
    print("CAMPAIGN_READBACK",index,s["ScopeComplete"],s["NewAcceptedTickRecords"],s["MissingWindowFragments"],flush=True)
def check_literals():
    rows=[dict(Day=i*week.DAY,Symbol="X",Side="BID",Windows=[[i*week.DAY,i*week.DAY+10]]) for i in range(31)]
    r=resume.remaining(rows,{resume.key(rows[0]):rows[0]["Windows"],resume.key(rows[1]):[[week.DAY,week.DAY+4]]})
    need(len(r)==30 and r[0]["Windows"]==[[week.DAY+5,week.DAY+10]] and [len(x) for x in shards(r,14)]==[14,14,2],"CAMPAIGN_RESUME_LITERAL")
def main():
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","plan","capture","verify","coverage"]);a.add_argument("--registration",type=Path,required=True);a.add_argument("--shard",type=int,default=0);v=a.parse_args()
    check(v.registration);check_literals()
    if v.stage=="plan":plan(v.registration)
    elif v.stage=="capture":week.capture(lambda:load(v.registration,v.shard))
    elif v.stage=="verify":verify(v.registration,v.shard)
    elif v.stage=="coverage":resume.coverage()
if __name__=="__main__":main()
