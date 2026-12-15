"""One exact supplementary read-only source attempt for two contractual funding clocks.
Original coverage metadata is checked per window; this is a targeted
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
REG=Path("ops/native-fund-exact-source-20261215.json")
PLAN=Path("native-fund-exact-plan");CAP=Path("native-fund-exact-protected");PUBLIC=Path("native-fund-exact-public")
DAY=86400000
EXPECTED={"Study":"OWNER_NATIVE_FUND_EXACT_SOURCE_1","PriorChargeCommit":"7c186e307904a2c9f23d2a364b5f6fed8986abd6","PriorChargeBlob":"d3dbd3b1143015eda871c154f167be447857dab5","PriorEthCommit":"e3d5f9567979dec160cb973b6805aad57bb1a906","OriginalCoverageCommit":"618cd28acab933218db1be0d71b5a2ce77911e9f","OriginalCoverageSha256":"bdda54daa46f97911b0f157ac5fa718fe03055f4681675662e2c876733e02a2a","FreshnessMs":30000,"Targets":[{"Symbol":"US500","Side":"BID","At":1730412000000},{"Symbol":"ETHUSD","Side":"BID","At":1731016800000},{"Symbol":"EURUSD","Side":"BID","At":1731016800000},{"Symbol":"EURUSD","Side":"ASK","At":1731016800000}],"Scope":"accounts","PageBudgetPerSymbolSideDay":8,"MaximumRequestsPerDay":32,"DayDeadlineSeconds":90,"RefreshAuthorized":False,"OneTargetedAttempt":True,"NoCredentialChange":True,"Orders":0,"CloudActivated":False,"HistoricalTermsCertified":False}
def check():
    p=read(REG);need(p==EXPECTED,"NATIVE_FUND_EXACT_REGISTRATION")
    need(len(p["Targets"])==4 and len({(x["Symbol"],x["Side"],x["At"]) for x in p["Targets"]})==4 and
        all((x["At"]-p["FreshnessMs"])//DAY==x["At"]//DAY for x in p["Targets"]),"NATIVE_FUND_EXACT_TARGETS")
    week.recovery.check_manual_view()
    return p
def rows(p):
    return [dict(Day=x["At"]//DAY*DAY,Symbol=x["Symbol"],Side=x["Side"],Windows=[[x["At"]-p["FreshnessMs"],x["At"]]]) for x in p["Targets"]]
def plan():
    p=check();PLAN.mkdir(exist_ok=False)
    work=PLAN/"verified-source"
    work.mkdir(mode=0o700)
    # #1190 established exact missing operands, not source exhaustion.
    root=work/"authority"
    accepted.restore_git(p["PriorChargeCommit"],"evidence/native-funding-discontinuity-readback/",root,"DURABLE_SHA256SUMS",
        required_prefixes=["charge-authority.json","summary.json"])
    actual=subprocess.check_output(["git","rev-parse",p["PriorChargeCommit"]+":evidence/native-funding-discontinuity-readback/charge-authority.json"]).decode().strip()
    need(actual==p["PriorChargeBlob"],"NATIVE_FUND_EXACT_ORIGINAL_CHARGE_BLOB")
    prior=read(root/"charge-authority.json")
    need(len(prior)==3 and all(x["UniqueContractCharge"] and x["BidRequired"] and not x["AsOfBidKnown"] and
        x["ConditionalStrictSignedChargeEur"] is None for x in prior) and
        {(x["Symbol"],x["ChargeAt"]) for x in prior}=={("US500",1730412000000),("ETHUSD",1731016800000)} and
        all(x["AsOfFxKnown"]==(x["Symbol"]=="US500") for x in prior),"NATIVE_FUND_EXACT_PRIOR_OPERANDS")
    old=work/"eth-authority"
    accepted.restore_git(p["PriorEthCommit"],"evidence/authentic-funding-source-recovery/",old,"DURABLE_SHA256SUMS",
        required_prefixes=["source-operands-authority.json"])
    eth=next(x for x in read(old/"source-operands-authority.json") if x["Symbol"]=="ETHUSD" and x["ChargeAt"]==1731016800000)
    need(not eth["FreshBidKnown"] and not eth["FreshFxKnown"] and eth["BidAgeMs"]==61414 and
        eth["FxBidAgeMs"]==eth["FxAskAgeMs"]==69332,"NATIVE_FUND_EXACT_PRIOR_ETH_SOURCE")
    # Restore only the authenticated coverage metadata, not one tick record.
    from . import bounded_result_restore as bounded
    origin=work/"source-coverage"
    accepted.restore_git(p["OriginalCoverageCommit"],"evidence/annual-monetary-causes/",origin,"DURABLE_SHA256SUMS",
        required_prefixes=["prepared-input-cache/","input-binding.json","registration.json"])
    metadata=work/"coverage"
    got=bounded.restore(origin/"prepared-input-cache",metadata,os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),48980810911,
        "OWNER_ANNUAL_MONETARY_CAUSES_1",sha(origin/"input-binding.json"),sha(origin/"registration.json"),required_paths=["coverage.json"])
    need(got["coverage.json"]==p["OriginalCoverageSha256"],"NATIVE_FUND_EXACT_COVERAGE_HASH")
    coverage=read(metadata/"coverage.json");old_coverage=[]
    for x in p["Targets"]:
        intervals=core.union([r for c in coverage if c["Symbol"]==x["Symbol"] and c["Side"]==x["Side"] for r in c["Intervals"]])
        old_coverage.append(dict(**x,OriginalWindowCovered=any(lo<=x["At"]-p["FreshnessMs"] and hi>=x["At"] for lo,hi in intervals)))
    roster=q.roster(work,os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode())
    ids={s:roster[s] for s in sorted({x["Symbol"] for x in p["Targets"]})}
    write(PLAN/"plan.json",dict(Study=p["Study"],RunId=os.environ["GITHUB_RUN_ID"],RegistrationSha256=sha(REG),
        PriorAuthoritySha256=sha(root/"charge-authority.json"),Rows=rows(p),Ids=ids,PriorCoverage=old_coverage,
        Orders=0,CloudActivated=False))
    shutil.rmtree(work)
def load_plan():
    p=check();v=read(PLAN/"plan.json")
    need(v["Study"]==p["Study"] and v["RunId"]==os.environ["GITHUB_RUN_ID"] and v["RegistrationSha256"]==sha(REG) and
        v["Rows"]==rows(p) and set(v["Ids"])=={x["Symbol"] for x in p["Targets"]} and
        all(type(i) is int and i>0 for i in v["Ids"].values()) and len(set(v["Ids"].values()))==3 and
        len(v["PriorCoverage"])==4 and all({k:x[k] for k in ("Symbol","Side","At")}==t for x,t in zip(v["PriorCoverage"],p["Targets"])) and v["Orders"]==0 and not v["CloudActivated"],"NATIVE_FUND_EXACT_PLAN_BINDING")
    return p,v
original_collect=week.collect
original_tick=roll.tick_window
def collect(j,account,p,group,observed=None):
    _,v=load_plan()
    expected={(v["Ids"][r["Symbol"]],e.BID if r["Side"]=="BID" else e.ASK,a,b):(r["Symbol"],r["Side"],b)
              for r in group for a,b in r["Windows"]}
    def exact(request,acct,sid,side,lo,hi,budget):
        k=(sid,side,lo,hi);need(k in expected,"NATIVE_FUND_EXACT_SOURCE_ID_WINDOW")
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
        len(receipt["AuthRequests"])<=3,"NATIVE_FUND_EXACT_AUTH_RECEIPT")
    if receipt["AccountAuthenticated"]:
        need(receipt["ProviderViewScopeVerified"] and any(x["Stage"]=="ACCESS_TOKEN_ACCOUNT_LIST" and x["PermissionScope"]=="VIEW"
            for x in receipt["AuthRequests"]),"NATIVE_FUND_EXACT_VIEW_ATTESTATION")
    days=sorted({r["Day"] for r in v["Rows"]});captured=[d["Day"] for d in receipt["Days"]]
    need(captured==days[:len(captured)] and (not captured or receipt["AccountAuthenticated"]),"NATIVE_FUND_EXACT_CAPTURE_CHRONOLOGY")
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();results={};verified=0;unverified=0
    for d in receipt["Days"]:
        raw=custody.unpack(CAP,d["Sealed"],key,rid)
        need(raw["Study"]==p["Study"] and raw["RunId"]==rid and raw["PlanSha256"]==receipt["PlanSha256"] and raw["Day"]==d["Day"] and
            raw["FailureType"]==d["FailureType"] and len(raw["Packets"])==d["Requests"] and raw["Orders"]==0 and not raw["CloudActivated"],
            "NATIVE_FUND_EXACT_PACKET_BINDING")
        if raw["FailureType"] or not raw["Packets"]:
            unverified+=d["Requests"];continue
        acct=src.decode(raw["Packets"][0]["reqType"],raw["Packets"][0]["req"]).ctidTraderAccountId
        need(src.original_account(acct),"NATIVE_FUND_EXACT_ORIGINAL_ACCOUNT")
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
                TerminalLeaves=leaves,AvailableAt=max(z["availableAt"] for z in raw["Packets"]),OriginalRawCustody=d["Sealed"]["plainSha256"])
        j=src.ReadbackJournal(raw["Packets"])
        reread=collect(j,acct,p,[r for r in v["Rows"] if r["Day"]==d["Day"]],observe)
        need(reread==raw["Rows"] and j.index==d["Requests"],"NATIVE_FUND_EXACT_PACKET_PARITY")
        verified+=j.index
    need(verified+unverified==receipt["HistoricalRequests"],"NATIVE_FUND_EXACT_REQUEST_RECONCILIATION")
    rows_out=[]
    for x in p["Targets"]:
        row=results.get((x["Symbol"],x["Side"],x["At"]))
        rows_out.append(dict(Target=x,Result=row,Status="NEW_SOURCE_CANDIDATE_REQUIRES_LEDGER_RECONCILIATION" if row and row["EligibleFreshSideWitness"] else
            "NO_FRESH_WITNESS_IN_VERIFIED_RESPONSE" if row and row["Complete"] else "UNVERIFIED_OR_AUTHORITY_UNAVAILABLE"))
    PUBLIC.mkdir(exist_ok=False)
    write(PUBLIC/"summary.json",dict(Study=p["Study"],Run=rid,Revision=os.environ["GITHUB_SHA"],PlanSha256=sha(PLAN/"plan.json"),
        PriorChargeBlob=p["PriorChargeBlob"],PriorCoverage=v["PriorCoverage"],Targets=rows_out,
        VerifiedPackets=verified,UnverifiedPackets=unverified,HistoricalRequests=receipt["HistoricalRequests"],
        AuthRequests=receipt["AuthRequests"],ProviderViewScopeVerified=receipt["ProviderViewScopeVerified"],
        EligibleFreshSideCandidates=sum(bool(x["Result"] and x["Result"]["EligibleFreshSideWitness"]) for x in rows_out),
        RecoveredMonetaryAppearances=0,HistoricalTermsCertified=False,HistoricalFixingConventionCertified=False,GlobalDrawdownCertified=False,
        HistoricalSourceAvailableAtIsNot2024DecisionTime=True,ActualModeledPositionsNotBrokerDeals=True,
        OriginalPoliciesReplayed=0,NoFreshnessRelaxation=True,Orders=0,CloudActivated=False,RefreshAttempted=False))
    print("NATIVE_FUND_EXACT_SOURCE_RESULT",read(PUBLIC/"summary.json")["EligibleFreshSideCandidates"],verified,flush=True)

# Separate historical-clock hypothesis. Reuse the original A-G custody and
# exact side projection; never repeat the four-window official capture.
ALT_REG=Path("ops/native-fund-alternate-clock-readback-20261215.json")
ALT_EXPECTED={"Study":"OWNER_NATIVE_FUND_ALTERNATE_CLOCK_READBACK_1","PriorChargeCommit":"7c186e307904a2c9f23d2a364b5f6fed8986abd6","PriorChargeBlob":"d3dbd3b1143015eda871c154f167be447857dab5","AnnualSourceManifest":"7964e11e3caca4a391901669ff2b8e429b2a3e09348a6eace4b971ec7e97d534","OriginalChargeAt":1730412000000,"AlternateChargeAt":1730408400000,"FreshnessMs":30000,"Targets":[["US500","BID"],["EURUSD","BID"],["EURUSD","ASK"]],"SourceBrokerRequests":0,"OriginalPoliciesReplayed":0,"OriginalLedgerMutated":0,"Orders":0,"CloudActivated":False,"HistoricalTermsCertified":False,"HistoricalFixingConventionCertified":False}
ALT_OUT=Path("evidence/native-fund-alternate-clock-readback")
def alternate_check():
    a=read(ALT_REG)
    need(a==ALT_EXPECTED and a["OriginalChargeAt"]-a["AlternateChargeAt"]==3600000 and q.AGE==a["FreshnessMs"],
        "ALTERNATE_CLOCK_REGISTRATION")
    t=a["AlternateChargeAt"];intervals=[[t-30000,t]]
    need(q.project([(t-30000,100),(t+1,200)],[t],intervals)=={t:(t-30000,100)} and
        q.project([(t-1,100),(t-1,200)],[t],intervals)=={} and
        q.project([(t-30001,100)],[t],[[t-30001,t]])=={},"ALTERNATE_CLOCK_CAUSAL_AGE_AND_CONFLICT")
    return a
def alternate_prepare(work):
    from . import owner_annual_ag_quote_decomposition as ag
    q.cp.owner_scope()
    a=alternate_check();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    ALT_OUT.mkdir(parents=True,exist_ok=False)
    (ALT_OUT/"registration.json").write_bytes(ALT_REG.read_bytes())
    prior=work/"prior"
    accepted.restore_git(a["PriorChargeCommit"],"evidence/native-funding-discontinuity-readback/",prior,
        "DURABLE_SHA256SUMS",required_prefixes=["charge-authority.json"])
    actual=subprocess.check_output(["git","rev-parse",a["PriorChargeCommit"]+":evidence/native-funding-discontinuity-readback/charge-authority.json"]).decode().strip()
    need(actual==a["PriorChargeBlob"],"ALTERNATE_CLOCK_PRIOR_CHARGE_IDENTITY")
    t=a["AlternateChargeAt"];rows=[x for x in read(prior/"charge-authority.json") if x["Symbol"]=="US500"]
    need(len(rows)==2 and {x["Protocol"] for x in rows}=={"1184","1186"} and
        all(x["OpenedAt"]<t<x["ClosedAt"] and x["ChargeAt"]==a["OriginalChargeAt"] and
            x["UniqueContractCharge"] and x["ConditionalStrictSignedChargeEur"] is None for x in rows),
        "ALTERNATE_CLOCK_ACTUAL_EXPOSURE")
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();p=ag.check()
    need(p["Manifest"]==a["AnnualSourceManifest"],"ALTERNATE_CLOCK_CANONICAL_PIN")
    parents,_=ag.load(work,key,p);roster=q.roster(work,key)
    metrics=collections.Counter();observations=[]
    for symbol,side in a["Targets"]:
        found,coverage=q.read_side(parents,key,work,roster[symbol],side,t//DAY*DAY,[t],metrics)
        point=found.get(t)
        observations.append(dict(Symbol=symbol,Side=side,At=t,Point=point,
            OriginalWindowCovered=q.covered(coverage,t-a["FreshnessMs"],t),
            Coverage=coverage))
    write(work/"alternate-input.json",dict(Study=a["Study"],RegistrationSha256=sha(ALT_REG),
        SourceManifest=a["AnnualSourceManifest"],OriginalCases=[dict(Protocol=x["Protocol"],PositionId=x["PositionId"],
        Side=x["Side"],Units=x["Units"],OpenedAt=x["OpenedAt"],ClosedAt=x["ClosedAt"]) for x in rows],
        Observations=observations,Metrics=dict(metrics)))
    write(ALT_OUT/"input-binding.json",dict(InputSha256=sha(work/"alternate-input.json"),RegistrationSha256=sha(ALT_REG),
        SourceManifest=a["AnnualSourceManifest"],SourceBrokerRequests=0,OriginalPoliciesReplayed=0))
def alternate_evaluate(work):
    a=alternate_check();t=a["AlternateChargeAt"];b=read(ALT_OUT/"input-binding.json")
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN")) and
        b["InputSha256"]==sha(work/"alternate-input.json") and b["RegistrationSha256"]==sha(ALT_REG),
        "ALTERNATE_CLOCK_OFFLINE_BINDING")
    x=read(work/"alternate-input.json")
    need(x["Study"]==a["Study"] and x["SourceManifest"]==a["AnnualSourceManifest"] and x["RegistrationSha256"]==sha(ALT_REG) and
        [[y["Symbol"],y["Side"]] for y in x["Observations"]]==a["Targets"],"ALTERNATE_CLOCK_EXACT_SCOPE")
    out=[]
    for z in x["Observations"]:
        point=z["Point"]
        need(z["At"]==t and (point is None or (0<=t-point[0]<=a["FreshnessMs"] and point[1]>0 and
            q.covered(z["Coverage"],point[0],t))),"ALTERNATE_CLOCK_OBSERVATION_AUTHORITY")
        out.append(dict(Symbol=z["Symbol"],Side=z["Side"],At=t,OriginalWindowCovered=z["OriginalWindowCovered"],
            FreshSourceCandidate=point is not None,AgeMs=t-point[0] if point else None,
            PointDigest=core.digest(core.canon([z["Symbol"],z["Side"],t,*point])) if point else None))
    write(ALT_OUT/"summary.json",dict(Study=a["Study"],OriginalChargeAt=a["OriginalChargeAt"],AlternateChargeAt=t,
        SourceManifest=a["AnnualSourceManifest"],OriginalCases=x["OriginalCases"],Observations=out,Metrics=x["Metrics"],
        HistoricalTermsCertified=False,HistoricalFixingConventionCertified=False,HistoricalSourceAvailableAtIsNot2024DecisionTime=True,
        RecoveredMonetaryAppearances=0,OriginalLedgerMutated=0,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,
        Orders=0,CloudActivated=False,GlobalDrawdownCertified=False))
    print("ALTERNATE_CLOCK_CONSERVED_SOURCE_READBACK",sum(y["FreshSourceCandidate"] for y in out),flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","plan","capture","verify","alternate_check","alternate_prepare","alternate_evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage in ("alternate_prepare","alternate_evaluate"):
        need(v.work is not None,"ALTERNATE_CLOCK_WORK_REQUIRED");globals()[v.stage](v.work)
    else:globals()[v.stage]()

