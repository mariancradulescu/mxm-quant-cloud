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
REG=Path("ops/native-fund-exact-source-supplement-20261215.json")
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
        RecoveredMonetaryAppearances=0,HistoricalTermsCertified=False,HistoricalFixingConventionCertified=False,GlobalDrawdownCertified=False,\n        HistoricalSourceAvailableAtIsNot2024DecisionTime=True,ActualModeledPositionsNotBrokerDeals=True,
        OriginalPoliciesReplayed=0,NoFreshnessRelaxation=True,Orders=0,CloudActivated=False,RefreshAttempted=False))
    print("NATIVE_FUND_EXACT_SOURCE_RESULT",read(PUBLIC/"summary.json")["EligibleFreshSideCandidates"],verified,flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","plan","capture","verify"]);v=a.parse_args();globals()[v.stage]()
