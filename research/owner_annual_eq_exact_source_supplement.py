"""One exact supplementary read-only source attempt for four stale liquidation sides.
The previous canonical response coverage was present; this is a targeted
attempt to find additional eligible official observations, not a missing-page
claim, a general recollection, or an economic replay.
"""
import argparse,collections,hashlib,os,shutil,subprocess
from pathlib import Path
from unittest.mock import patch
from . import owner_annual_view_tick_week as week
from . import owner_canonical_annual_quote_information as q
from . import owner_canonical_source_store as core
from . import owner_annual_complete_monetary_readback as accepted
from . import owner_eur_rollover_continuity as roll
from . import owner_eer1_source as custody
from . import source_history_universe as src
from .ctrader_proto import OpenApiMessages_pb2 as m,OpenApiModelMessages_pb2 as e
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
REG=Path("ops/annual-eq-exact-source-supplement-20261215.json")
PLAN=Path("annual-eq-exact-plan");CAP=Path("annual-eq-exact-protected");PUBLIC=Path("annual-eq-exact-public")
DAY=86400000
EXPECTED={"Study":"OWNER_ANNUAL_EQ_EXACT_SOURCE_SUPPLEMENT_1","PriorAuthorityCommit":"b3fa493d081f72e3c6471134f553e5d92d47105c","PriorAuthorityBlob":"dc2b85c35c69c21a5b8cf2a6abe0b29830277dbe","PriorRestatementCommit":"e06fa8e75465f4a34e55116548396606e24cc4d8","PriorRestatementBlob":"c7a2c8d1d679cc9a4ade5d6e053003ea38e41bb0","FreshnessMs":30000,"Targets":[{"Symbol":"SpotCrude","Side":"BID","At":1728676936145,"PriorAt":1728676905969,"Appearances":6},{"Symbol":"SpotCrude","Side":"ASK","At":1729479840000,"PriorAt":1729479797421,"Appearances":1},{"Symbol":"SpotCrude","Side":"ASK","At":1729577146520,"PriorAt":1729577116377,"Appearances":1},{"Symbol":"SpotBrent","Side":"ASK","At":1729789447370,"PriorAt":1729789417354,"Appearances":1}],"Scope":"accounts","PageBudgetPerSymbolSideDay":8,"MaximumRequestsPerDay":16,"DayDeadlineSeconds":90,"RefreshAuthorized":False,"PriorWindowsWereCovered":True,"OneTargetedAttempt":True,"NoCredentialChange":True,"Orders":0,"CloudActivated":False,"HistoricalTermsCertified":False}

def check():
    p=read(REG);need(p==EXPECTED,"ANNUAL_EQ_EXACT_REGISTRATION")
    need(len(p["Targets"])==4 and sum(x["Appearances"] for x in p["Targets"])==9 and
        all(x["At"]-x["PriorAt"]>p["FreshnessMs"] and (x["At"]-30000)//DAY==x["At"]//DAY for x in p["Targets"]),
        "ANNUAL_EQ_EXACT_TARGETS")
    week.recovery.check_manual_view()
    return p
def rows(p):
    return [dict(Day=x["At"]//DAY*DAY,Symbol=x["Symbol"],Side=x["Side"],Windows=[[x["At"]-p["FreshnessMs"],x["At"]]]) for x in p["Targets"]]
def plan():
    p=check();PLAN.mkdir(exist_ok=False)
    work=PLAN/"verified-source"
    work.mkdir(mode=0o700)
    # Bind the original exact source witnesses, not a fabricated missing interval.
    root=work/"authority"
    accepted.restore_git(p["PriorAuthorityCommit"],"evidence/exposed-authority-source/",root,"DURABLE_SHA256SUMS",
        required_prefixes=["source-authority.json"])
    actual=subprocess.check_output(["git","rev-parse",p["PriorAuthorityCommit"]+":evidence/exposed-authority-source/source-authority.json"]).decode().strip()
    need(actual==p["PriorAuthorityBlob"],"ANNUAL_EQ_EXACT_ORIGINAL_AUTHORITY_BLOB")
    prior_rows=read(root/"source-authority.json")
    for x in p["Targets"]:
        a=[r for r in prior_rows if r["Symbol"]==x["Symbol"] and r["At"]==x["At"]]
        need(len(a)==1,"ANNUAL_EQ_EXACT_ORIGINAL_CLOCK")
        d=a[0]["Authority"]["Direct"];side=x["Side"].title()
        need(d[side+"At"]==x["PriorAt"] and d[side+"AgeMs"]==x["At"]-x["PriorAt"] and
            d[side+"Coverage"] and d[side+"ResponseAtDecisionCovered"],"ANNUAL_EQ_EXACT_ORIGINAL_STALE_WITNESS")
    del prior_rows
    roster=q.roster(work,os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode())
    ids={s:roster[s] for s in sorted({x["Symbol"] for x in p["Targets"]})}
    write(PLAN/"plan.json",dict(Study=p["Study"],RunId=os.environ["GITHUB_RUN_ID"],RegistrationSha256=sha(REG),
        PriorAuthoritySha256=sha(root/"source-authority.json"),Rows=rows(p),Ids=ids,PriorWindowsWereCovered=True,Orders=0,CloudActivated=False))
    shutil.rmtree(work)
def load_plan():
    p=check();v=read(PLAN/"plan.json")
    need(v["Study"]==p["Study"] and v["RunId"]==os.environ["GITHUB_RUN_ID"] and v["RegistrationSha256"]==sha(REG) and
        v["Rows"]==rows(p) and set(v["Ids"])=={x["Symbol"] for x in p["Targets"]} and
        all(type(i) is int and i>0 for i in v["Ids"].values()) and len(set(v["Ids"].values()))==2 and
        v["PriorWindowsWereCovered"] and v["Orders"]==0 and not v["CloudActivated"],"ANNUAL_EQ_EXACT_PLAN_BINDING")
    return p,v
original_collect=week.collect
original_tick=roll.tick_window
def collect(j,account,p,group,observed=None):
    _,v=load_plan()
    expected={(v["Ids"][r["Symbol"]],e.BID if r["Side"]=="BID" else e.ASK,a,b):(r["Symbol"],r["Side"],b)
              for r in group for a,b in r["Windows"]}
    def exact(request,acct,sid,side,lo,hi,budget):
        k=(sid,side,lo,hi);need(k in expected,"ANNUAL_EQ_EXACT_SOURCE_ID_WINDOW")
        ticks,leaves=original_tick(request,acct,sid,side,lo,hi,budget)
        if observed is not None:observed(expected[k],ticks,leaves)
        return ticks,leaves
    with patch.object(roll,"tick_window",exact):
        return original_collect(j,account,p,group)
def capture():
    week.PLAN=PLAN;week.OUT=CAP;week.PUBLIC=PUBLIC
    with patch.object(week,"collect",collect):week.capture(load_plan)
def verify():
    p,v=load_plan();receipt=read(CAP/"receipt.json");rid=os.environ["GITHUB_RUN_ID"]
    need(receipt["Study"]==p["Study"] and receipt["RunId"]==rid and receipt["PlanSha256"]==sha(PLAN/"plan.json") and
        receipt["Orders"]==0 and not receipt["CloudActivated"] and not receipt["RefreshAttempted"] and
        len(receipt["AuthRequests"])<=3,"ANNUAL_EQ_EXACT_AUTH_RECEIPT")
    if receipt["AccountAuthenticated"]:
        need(receipt["ProviderViewScopeVerified"] and any(x["Stage"]=="ACCESS_TOKEN_ACCOUNT_LIST" and x["PermissionScope"]=="VIEW"
            for x in receipt["AuthRequests"]),"ANNUAL_EQ_EXACT_VIEW_ATTESTATION")
    days=sorted({r["Day"] for r in v["Rows"]});captured=[d["Day"] for d in receipt["Days"]]
    need(captured==days[:len(captured)] and (not captured or receipt["AccountAuthenticated"]),"ANNUAL_EQ_EXACT_CAPTURE_CHRONOLOGY")
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();results={};verified=0;unverified=0
    for d in receipt["Days"]:
        raw=custody.unpack(CAP,d["Sealed"],key,rid)
        need(raw["Study"]==p["Study"] and raw["RunId"]==rid and raw["PlanSha256"]==receipt["PlanSha256"] and raw["Day"]==d["Day"] and
            raw["FailureType"]==d["FailureType"] and len(raw["Packets"])==d["Requests"] and raw["Orders"]==0 and not raw["CloudActivated"],
            "ANNUAL_EQ_EXACT_PACKET_BINDING")
        if raw["FailureType"] or not raw["Packets"]:
            unverified+=d["Requests"];continue
        acct=src.decode(raw["Packets"][0]["reqType"],raw["Packets"][0]["req"]).ctidTraderAccountId
        need(src.original_account(acct),"ANNUAL_EQ_EXACT_ORIGINAL_ACCOUNT")
        def observe(identity,ticks,leaves):
            symbol,side,at=identity
            complete=bool(leaves) and all(z[2] in week.GOOD for z in leaves)
            coverage=core.union([[z[0],z[1]] for z in leaves if z[2] in week.GOOD])
            point=q.project(ticks,[at],coverage).get(at) if complete else None
            # A fresh unique side is new relative to the prior stale witness,
            # but it is a separate late-acquired source, not automatic ledger authority.
            results[identity]=dict(Symbol=symbol,Side=side,At=at,Complete=complete,ReturnedTickRecords=len(ticks),
                LatestEligibleAt=point[0] if point else None,EligibleFreshSideWitness=point is not None,
                ExactCandidateDigest=hashlib.sha256(core.canon([symbol,side,at,point[0],point[1]])).hexdigest() if point else None,
                TerminalLeaves=leaves,OriginalRawCustody=d["Sealed"]["plainSha256"])
        j=src.ReadbackJournal(raw["Packets"])
        reread=collect(j,acct,p,[r for r in v["Rows"] if r["Day"]==d["Day"]],observe)
        need(reread==raw["Rows"] and j.index==d["Requests"],"ANNUAL_EQ_EXACT_PACKET_PARITY")
        verified+=j.index
    need(verified+unverified==receipt["HistoricalRequests"],"ANNUAL_EQ_EXACT_REQUEST_RECONCILIATION")
    rows_out=[]
    for x in p["Targets"]:
        row=results.get((x["Symbol"],x["Side"],x["At"]))
        rows_out.append(dict(Target=x,Result=row,Status="NEW_SOURCE_CANDIDATE_REQUIRES_LEDGER_RECONCILIATION" if row and row["EligibleFreshSideWitness"] else
            "NO_FRESH_WITNESS_IN_VERIFIED_RESPONSE" if row and row["Complete"] else "UNVERIFIED_OR_AUTHORITY_UNAVAILABLE"))
    PUBLIC.mkdir(exist_ok=False)
    write(PUBLIC/"summary.json",dict(Study=p["Study"],Run=rid,Revision=os.environ["GITHUB_SHA"],PlanSha256=sha(PLAN/"plan.json"),
        PriorAuthorityBlob=p["PriorAuthorityBlob"],PriorWindowsWereCovered=True,Targets=rows_out,
        VerifiedPackets=verified,UnverifiedPackets=unverified,HistoricalRequests=receipt["HistoricalRequests"],
        AuthRequests=receipt["AuthRequests"],ProviderViewScopeVerified=receipt["ProviderViewScopeVerified"],
        EligibleFreshSideCandidates=sum(bool(x["Result"] and x["Result"]["EligibleFreshSideWitness"]) for x in rows_out),
        RecoveredMonetaryAppearances=0,HistoricalTermsCertified=False,GlobalDrawdownCertified=False,
        OriginalPoliciesReplayed=0,NoFreshnessRelaxation=True,Orders=0,CloudActivated=False,RefreshAttempted=False))
    print("ANNUAL_EQ_EXACT_SOURCE_RESULT",read(PUBLIC/"summary.json")["EligibleFreshSideCandidates"],verified,flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","plan","capture","verify"]);v=a.parse_args();globals()[v.stage]()
