"""One new chronological official VIEW-only tick tranche; no prior full-day or probe requests."""
import argparse,os,time
from datetime import datetime,timezone,timedelta
from pathlib import Path
from . import owner_annual_context_m15_tick_extension as original
from . import owner_confirmation_context as context
from . import owner_confirmation_readiness as readiness
from . import owner_annual_auth_cause_recovery as recovery
from . import source_history_universe as src
from . import owner_eur_rollover_continuity as roll
from . import owner_eer1_source as custody
from . import owner_readonly_auth as auth
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .p05_safe_transport import P05ReadOnlyTransport
from .custody_new import checked_public
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .ctrader_proto import OpenApiMessages_pb2 as m,OpenApiModelMessages_pb2 as e
REG=Path("ops/annual-view-tick-week-continuation-20261209.json")
PLAN=Path("annual-week-plan")
OUT=Path("annual-week-protected")
PUBLIC=Path("annual-week-public")
EXPECTED={"Study":"OWNER_ANNUAL_VIEW_TICK_WEEK_CONTINUATION_1","PriorRun":48232076758,"PriorPublicArtifact":16250624392,"PriorPublicSha256":"c066bfdeefbf8fdf93e73b12f2606ca19adbbbd20ad72ca495f6d821ae3a855c","PriorClosedM15":313593,"PriorTickRecords":1622421,"PriorVerifiedM15Windows":156,"PriorVerifiedTwoSidedDays":13,"FromUtc":"2024-10-08","UntilExclusiveUtc":"2024-10-15","Scope":"accounts","PageBudgetPerSymbolSideDay":64,"MaximumRequestsPerDay":1800,"DayDeadlineSeconds":1080,"PriorProbeExclusion":"FIRST_WEDNESDAY_CONTEXT_AND_SECOND_WEDNESDAY_READINESS_INCLUSIVE","RefreshAuthorized":False,"PairMigrationCompleted":False,"Orders":0,"CloudActivated":False,"HistoricalQualification":False}
GOOD={"VERIFIED_COMPLETE_PAGE","PROVIDER_NO_QUOTES"}
DAY=86400000
def ms(d):
    return int(datetime.fromisoformat(d).replace(tzinfo=timezone.utc).timestamp()*1000)
def subtract(a,b,exclusions):
    result=[];cursor=a
    for lo,hi in sorted(exclusions):
        if hi<cursor or lo>b:continue
        if lo>cursor:result.append([cursor,min(b,lo-1)])
        cursor=max(cursor,hi+1)
    if cursor<=b:result.append([cursor,b])
    return result
def check():
    p=read(REG);old=original.check();readiness.registered()
    need(p==EXPECTED and ms(p["FromUtc"])==ms(old["TickDay"])+DAY and
        ms(p["UntilExclusiveUtc"])-ms(p["FromUtc"])==7*DAY and
        old["FromMs"]<=ms(p["FromUtc"])<ms(p["UntilExclusiveUtc"])<=old["UntilMs"],
        "WEEK_REGISTRATION_SCOPE")
    # These are registered inclusive probe bounds, not asserted globally complete coverage.
    first=[(at,at+60000) for _,_,at in context.windows()]
    second=[(int(d.timestamp()*1000),int(d.timestamp()*1000)+60000) for d in readiness.dates()]
    rows=[]
    for day in range(ms(p["FromUtc"]),ms(p["UntilExclusiveUtc"]),DAY):
        for symbol in old["Symbols"]:
            ex=first+(second if symbol in readiness.SYMBOLS else [])
            for side in ("BID","ASK"):
                windows=subtract(day,day+DAY-1,ex)
                need(windows and all(day<=a<=b<day+DAY and
                    all(b<lo or a>hi for lo,hi in ex) for a,b in windows),"WEEK_NO_PROBE_REPEAT")
                rows.append(dict(Day=day,Symbol=symbol,Side=side,Windows=windows))
    need(len(rows)==7*13*2 and len({(r["Day"],r["Symbol"],r["Side"]) for r in rows})==len(rows) and
        sum(len(r["Windows"]) for r in rows)==194,"WEEK_PLAN_CARDINALITY")
    return p,rows
def plan():
    p,rows=check()
    PLAN.mkdir(exist_ok=False)
    folder=PLAN/"prior"
    verified_download(p["PriorPublicArtifact"],p["PriorRun"],p["PriorPublicSha256"],folder)
    s=read(folder/"summary.json");a=read(folder/"auth-diagnostic.json")
    need(s["RunId"]==a["RunId"]==str(p["PriorRun"]) and s["RegistrationSha256"]==sha(original.REG) and
        a["AccountAuthenticated"] and a["ProviderViewScopeVerified"] and a["ManualOwnerViewGrant"] and
        a["CompletedPartitions"]==[0,1,2] and not a["RefreshAttempted"] and a["Orders"]==s["Orders"]==0 and
        not a["CloudActivated"] and not s["CloudActivated"] and
        s["NewClosedM15Bars"]==p["PriorClosedM15"] and s["NewTickRecords"]==p["PriorTickRecords"] and
        s["FullyVerifiedM15Windows"]==p["PriorVerifiedM15Windows"] and
        s["FullyVerifiedTwoSidedDays"]==p["PriorVerifiedTwoSidedDays"],"WEEK_PRIOR_COMPLETION")
    need({x["Symbol"] for x in s["Symbols"]}=={r["Symbol"] for r in rows} and
        all(len(x["TickSides"])==2 and all(y["From"]==ms(original.check()["TickDay"]) and
        y["Until"]==ms(p["FromUtc"]) and y["AllTerminalResponsesVerified"] for y in x["TickSides"].values())
        for x in s["Symbols"]),"WEEK_PRIOR_DAY_IDENTITY")
    write(PLAN/"plan.json",dict(Study=p["Study"],RunId=os.environ["GITHUB_RUN_ID"],RegistrationSha256=sha(REG),
        PriorPublicSha256=p["PriorPublicSha256"],PriorSummarySha256=sha(folder/"summary.json"),Rows=rows,
        PriorProbeWindowsExcluded=True,GlobalSourceInventoryComplete=False,Orders=0,CloudActivated=False))
    import shutil
    shutil.rmtree(folder)
def load_plan():
    p,rows=check();v=read(PLAN/"plan.json")
    need(v["Study"]==p["Study"] and v["RunId"]==os.environ["GITHUB_RUN_ID"] and
        v["RegistrationSha256"]==sha(REG) and v["PriorPublicSha256"]==p["PriorPublicSha256"] and
        isinstance(v["PriorSummarySha256"],str) and len(v["PriorSummarySha256"])==64 and v["Rows"]==rows and
        v["Orders"]==0 and not v["CloudActivated"] and not v["GlobalSourceInventoryComplete"],"WEEK_PLAN_BINDING")
    return p,v
def collect(j,account,p,rows):
    roster,_,_=j.query(m.ProtoOASymbolsListReq(ctidTraderAccountId=account,includeArchivedSymbols=True))
    raw=roster.symbol if src.matching(roster,m.ProtoOASymbolsListRes,account) else []
    report=[]
    def query(q):
        res,at,status=j.query(q)
        if isinstance(res,m.ProtoOAErrorRes) and not src.matching(res,m.ProtoOAErrorRes,account):
            return None,at,status
        return res,at,status
    for row in rows:
        exact=[x for x in raw if x.symbolName==row["Symbol"]]
        budget=[p["PageBudgetPerSymbolSideDay"]];results=[]
        for a,b in row["Windows"]:
            if len(exact)!=1:
                results.append(dict(From=a,Through=b,Rows=0,Complete=False,Leaves=[[a,b,"EXACT_SYMBOL_UNRESOLVED",None,0]]))
                continue
            ticks,leaves=roll.tick_window(query,account,exact[0].symbolId,e.BID if row["Side"]=="BID" else e.ASK,a,b,budget)
            cursor=a
            for lo,hi,_,_,_ in sorted(leaves):
                need(lo==cursor and lo<=hi<=b,"WEEK_TERMINAL_LEAF_PARTITION")
                cursor=hi+1
            need(cursor==b+1,"WEEK_TERMINAL_LEAF_COVERAGE")
            results.append(dict(From=a,Through=b,Rows=len(ticks),
                Complete=bool(leaves) and all(x[2] in GOOD for x in leaves),Leaves=leaves))
        report.append(dict(Day=row["Day"],Symbol=row["Symbol"],Side=row["Side"],Windows=results))
    return report
def capture(load_plan_fn=load_plan):
    p,v=load_plan_fn()
    need(os.environ.get("GITHUB_EVENT_NAME")=="push" and os.environ.get("GITHUB_REF")=="refs/heads/main" and
        os.environ.get("GITHUB_RUN_ATTEMPT")=="1" and os.environ.get("GITHUB_ACTOR")=="mariancradulescu" and
        os.environ.get("GITHUB_ACTOR_ID")=="322088485","WEEK_OWNER_EVENT")
    need(not any(os.environ.get(k) for k in ("R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1",
        "R3_GITHUB_OAUTH_WRITER_APP_ID","R3_GITHUB_OAUTH_WRITER_PRIVATE_KEY","R3_CUSTODY_PRIVATE_KEY_PEM")),
        "WEEK_CREDENTIAL_SEPARATION")
    rid=os.environ["GITHUB_RUN_ID"];recipient=checked_public(Path("new-recipient-output"),rid)
    OUT.mkdir(exist_ok=False);t=P05ReadOnlyTransport(response_timeout=20);observed=recovery.ObservedAuth(t,True)
    receipt=dict(Study=p["Study"],RunId=rid,PlanSha256=sha(PLAN/"plan.json"),AuthRequests=observed.rows,
        AccountAuthenticated=False,ProviderViewScopeVerified=False,RefreshAttempted=False,Orders=0,CloudActivated=False,
        Days=[],HistoricalRequests=0)
    try:
        try:
            account=auth.authenticate(observed);need(src.original_account(account),"ANNUAL_ORIGINAL_ACCOUNT")
            receipt["AccountAuthenticated"]=receipt["ProviderViewScopeVerified"]=True
        except Exception as exc:
            receipt["FailureType"]=type(exc).__name__
            return
        src.MAX_REQUESTS=p["MaximumRequestsPerDay"]
        for day in sorted({r["Day"] for r in v["Rows"]}):
            j=src.Journal(t,account);j.deadline=time.monotonic()+p["DayDeadlineSeconds"]
            rows=[];failure=None
            try:rows=collect(j,account,p,[r for r in v["Rows"] if r["Day"]==day])
            except Exception as exc:failure=type(exc).__name__
            sealed=custody.seal(OUT/f"day-{day}.sealed",dict(Study=p["Study"],RunId=rid,
                PlanSha256=receipt["PlanSha256"],Day=day,Rows=rows,Packets=j.packets,
                FailureType=failure,Orders=0,CloudActivated=False),recipient,rid)
            receipt["Days"].append(dict(Day=day,Sealed=sealed,Requests=len(j.packets),FailureType=failure))
            receipt["HistoricalRequests"]+=len(j.packets)
            write(OUT/"receipt.json",receipt)
            print("WEEK_SOURCE_DAY",day,len(j.packets),failure or "CAPTURE_RECORDED",flush=True)
            if j.halted or failure:break
    finally:
        t.close();write(OUT/"receipt.json",receipt)
def verify(load_plan_fn=load_plan):
    p,v=load_plan_fn();receipt=read(OUT/"receipt.json");rid=os.environ["GITHUB_RUN_ID"]
    need(receipt["Study"]==p["Study"] and receipt["RunId"]==rid and receipt["PlanSha256"]==sha(PLAN/"plan.json") and
        receipt["Orders"]==0 and not receipt["CloudActivated"] and not receipt["RefreshAttempted"] and
        len(receipt["AuthRequests"])<=3,"WEEK_RECEIPT_IDENTITY")
    if receipt["AccountAuthenticated"]:
        need(receipt["ProviderViewScopeVerified"] and any(x["Stage"]=="ACCESS_TOKEN_ACCOUNT_LIST" and x["PermissionScope"]=="VIEW"
            for x in receipt["AuthRequests"]),"WEEK_VIEW_ATTESTATION")
    days=sorted({r["Day"] for r in v["Rows"]});observed=[d["Day"] for d in receipt["Days"]]
    need(observed==days[:len(observed)] and (not observed or receipt["AccountAuthenticated"]),"WEEK_CHRONOLOGY")
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();reports=[];verified=0;unverified=0
    for d in receipt["Days"]:
        q=custody.unpack(OUT,d["Sealed"],key,rid)
        need(q["RunId"]==rid and q["Study"]==p["Study"] and q["PlanSha256"]==receipt["PlanSha256"] and
            q["Day"]==d["Day"] and q["FailureType"]==d["FailureType"] and len(q["Packets"])==d["Requests"] and
            q["Orders"]==0 and not q["CloudActivated"],"WEEK_DAY_CUSTODY")
        if q["FailureType"] or not q["Packets"]:
            unverified+=d["Requests"];continue
        account=src.decode(q["Packets"][0]["reqType"],q["Packets"][0]["req"]).ctidTraderAccountId
        need(src.original_account(account),"WEEK_ORIGINAL_ACCOUNT_READBACK")
        j=src.ReadbackJournal(q["Packets"]);rows=collect(j,account,p,[r for r in v["Rows"] if r["Day"]==d["Day"]])
        need(rows==q["Rows"] and j.index==d["Requests"],"WEEK_PACKET_PARITY")
        verified+=j.index;reports.extend(rows)
    need(verified+unverified==receipt["HistoricalRequests"],"WEEK_REQUEST_RECONCILIATION")
    windows=[w for row in reports for w in row["Windows"]]
    PUBLIC.mkdir(exist_ok=False)
    write(PUBLIC/"summary.json",dict(Study=p["Study"],RunId=rid,PlanSha256=receipt["PlanSha256"],
        PriorPublicSha256=p["PriorPublicSha256"],DaysRequested=len(days),DaysCaptured=len(observed),
        SymbolSideDaysVerified=len(reports),SymbolSideDaysPlanned=len(v["Rows"]),CompleteWindows=sum(w["Complete"] for w in windows),
        WindowsVerified=len(windows),WindowsPlanned=sum(len(r["Windows"]) for r in v["Rows"]),
        NewAcceptedTickRecords=sum(w["Rows"] for w in windows),VerifiedPackets=verified,UnverifiedPackets=unverified,
        AccountAuthenticated=receipt["AccountAuthenticated"],ProviderViewScopeVerified=receipt["ProviderViewScopeVerified"],
        ScopeComplete=len(reports)==len(v["Rows"]) and all(w["Complete"] for w in windows),
        PriorProbeWindowsExcluded=True,GlobalSourceInventoryComplete=False,Rows=reports,Orders=0,CloudActivated=False,
        RefreshAttempted=False,HistoricalTariffsCertified=False,AnnualExecutionCoverageCertified=False,
        HistoricalQualification=False))
    print("WEEK_READBACK",len(reports),len(windows),sum(w["Rows"] for w in windows),verified,flush=True)
def main():
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","plan","capture","verify"]);v=a.parse_args()
    if v.stage=="check":
        check();recovery.check_manual_view()
        need(subtract(0,10,[(3,5),(8,9)])==[[0,2],[6,7],[10,10]],"WEEK_EXCLUSION_TEST")
    else:globals()[v.stage]()
if __name__=="__main__":main()
