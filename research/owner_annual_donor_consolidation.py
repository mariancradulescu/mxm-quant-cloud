"""Consolidated annual economic experiment; immutable prior books are not replayed."""
import argparse,os,subprocess
from pathlib import Path
from decimal import Decimal
from . import owner_annual_causal_continuity as prior
from . import owner_annual_complete_monetary_readback as accepted
from . import owner_native_executable_management as shared
from .verified_research_cache import sha
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/annual-donor-consolidation-20261216.json")
OUT=Path("evidence/annual-donor-consolidation")
STUDY="OWNER_ANNUAL_DONOR_CONSOLIDATION_1"
EXPECTED={"Study":"OWNER_ANNUAL_DONOR_CONSOLIDATION_1","From":1727740800000,"Until":1759276800000,"CapitalEur":300,"OriginalTickRecords":524180558,"OriginalForecasts":63106,"Horizons":[1],"ReferenceCycles":541,"AdditionalObserverSeed":0,"MonetarySymbols":13,"WeeklyComparatorCommit":"001c29d18f32414c94c50b9719366952eb28739a","WeeklyComparatorBlob":"116adef2aff778ae9a5015501078c7d67f6afe2e","AnnualComparatorCommit":"8ca2888a3272606a7b6d0b7c7dedb64345f3478b","AnnualComparatorBlob":"e1e64ec6725c4ad22d9dd196b74325aae1bec375","Policy":"ORIGINAL_ISSUED_H1_DONOR_V2_AND_TWO_CONSERVED_PATH_POLICIES_SHARED_TAPE","JointRidgeDiagnostic":{"HalfLifeDays":[7,30],"Lambda":Decimal("0.05"),"CoefficientSnapshot":"DAILY_CAUSAL","NoEconomicPolicySelection":True},"OriginalPoliciesReplayed":0,"CapitalResets":0,"Orders":0,"CloudActivated":False,"AnnualQualification":False,"AnnualAlternatives":["ANNUAL_DONOR_CONSOLIDATED","ANNUAL_PATH_SEARCH","ANNUAL_PATH_CALIBRATED"],"PathComparatorCommit":"304b3665705b3099ca40448c1e39d1234034d0a6","PathComparatorBlob":"f31680cca65cbcd46f2bb5c7ec671982c5e848aa","OrderedRemainingPathShadow":True}
def complete_cycle_attribution(feedback, fragments):
    """Use complete economic cycles, retaining terminal fragments as diagnostics."""
    complete={x["PositionId"]:x for x in fragments if x["CompletesRoundTrip"]}
    cycles={x["Id"]:x for x in feedback}
    need(len(complete)==sum(bool(x["CompletesRoundTrip"]) for x in fragments)
        and len(cycles)==len(feedback) and set(complete)==set(cycles)
        and all(x["MonetaryComplete"] for x in feedback),"ANNUAL_DONOR_COMPLETE_CYCLE_IDENTITY")
    return complete,cycles

def check():
    prior.check()
    p=read(REG)
    need(p==EXPECTED,"ANNUAL_DONOR_REGISTERED_SCOPE")
    terminal,cycles=complete_cycle_attribution([{"Id":"x","NetEur":Decimal("-3"),"MonetaryComplete":True}],
        [{"PositionId":"x","CompletesRoundTrip":False,"NetEur":Decimal("-2")},
         {"PositionId":"x","CompletesRoundTrip":True,"NetEur":Decimal("-1")}])
    need(terminal["x"]["NetEur"]==-1 and cycles["x"]["NetEur"]==-3,"ANNUAL_DONOR_FULL_CYCLE_LITERAL")
    return p
def prepare(work):
    p=check()
    prior.OUT=OUT
    prior.prepare(work)
    root=work/"model-input";m=read(root/"manifest.json");b=read(OUT/"successor-binding.json")
    need(m["From"]==p["From"] and m["Until"]==p["Until"] and len(m["Symbols"])==p["MonetarySymbols"] and
        m["Files"]==b["AssembledFiles"],"ANNUAL_DONOR_EXACT_RESTORED_DOMAIN")
    annual=work/"conserved-annual-terminal"
    accepted.restore_git(p["AnnualComparatorCommit"],"evidence/annual-terminal-report-recovery/",annual,"DURABLE_SHA256SUMS",
        required_prefixes=["terminal-result.json","closed-week-reconciliation.json","terminal-monthly-closures.json"])
    week=work/"conserved-donor-week"
    accepted.restore_git(p["WeeklyComparatorCommit"],"evidence/integrated-donor-cycle/",week,"DURABLE_SHA256SUMS",
        required_prefixes=["observer-common-result.json","allocation-binding.json","MANAGED_CYCLE_CONTEXT_DONOR-complete-cycle-feedback.json"])
    path=work/"conserved-path-week"
    accepted.restore_git(p["PathComparatorCommit"],"evidence/joint-path-economic-convergence/",path,"DURABLE_SHA256SUMS",
        required_prefixes=["observer-common-result.json","allocation-binding.json"])
    path_result=read(path/"observer-common-result.json")
    path_search=next(x for x in path_result["Arms"] if x["Name"]=="JOINT_PATH_SEARCH")
    path_cal=next(x for x in path_result["Arms"] if x["Name"]=="JOINT_PATH_CYCLE_CALIBRATED")
    need(path_search["CompleteEpisodes"]==19 and path_cal["CompleteEpisodes"]==55 and path_cal["CalibratedFills"]==54,
        "ANNUAL_PATH_COMPARATOR_IDENTITY")
    old=read(annual/"terminal-result.json")
    favored=next(x for x in read(week/"observer-common-result.json")["Arms"] if x["Name"]=="MANAGED_CYCLE_CONTEXT_DONOR")
    need(old["From"]==p["From"] and old["Until"]==p["Until"] and old["CompleteEpisodes"]==205 and
        old["OriginalTerminalLedgerRestored"] and favored["CompleteEpisodes"]==25 and favored["ModelClosedNetEur"]>0,
        "ANNUAL_DONOR_COMPARATOR_IDENTITY")
    m["ExecutionStudy"]=STUDY
    write(root/"manifest.json",m)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"conserved-annual-terminal.json").write_bytes((annual/"terminal-result.json").read_bytes())
    (OUT/"conserved-week-donor.json").write_bytes((week/"observer-common-result.json").read_bytes())
    (OUT/"conserved-week-path.json").write_bytes((path/"observer-common-result.json").read_bytes())
    write(OUT/"consolidation-binding.json",dict(ManifestSha256=sha(root/"manifest.json"),RegistrationSha256=sha(REG),
        OriginalInputSha256=b["OriginalInputSha256"],AssembledFiles=b["AssembledFiles"],ReusedForecastFiles=b["ReusedForecastFiles"],
        AnnualComparatorSha256=sha(OUT/"conserved-annual-terminal.json"),WeeklyComparatorSha256=sha(OUT/"conserved-week-donor.json"),
        PathComparatorSha256=sha(OUT/"conserved-week-path.json"),
        PriorOriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0))
def evaluate(work):
    p=check();root=work/"model-input";m=read(root/"manifest.json");b=read(OUT/"consolidation-binding.json")
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"ANNUAL_DONOR_OFFLINE")
    need(m["AnnualContinuitySelection"] is True and m["ReconcileFundingCharges"] is True and
        m["NativeAnnualJointOpening"] is True and m["ExecutionStudy"]==STUDY and
        sha(root/"manifest.json")==b["ManifestSha256"] and sha(REG)==b["RegistrationSha256"] and
        sha(OUT/"input-binding.json")==b["OriginalInputSha256"]==prior.base.recovery_check()["FailedInputSha256"] and
        m["Files"]==b["AssembledFiles"] and all(sha(root/n)==h for n,h in m["Files"].items()) and
        all(sha(work/"restored-native"/n)==h for n,h in shared.FILES.items()) and
        all(sha(work/"failed-annual-forecasts"/n)==h for n,h in b["ReusedForecastFiles"].items()) and
        sha(OUT/"conserved-annual-terminal.json")==b["AnnualComparatorSha256"] and
        sha(OUT/"conserved-week-donor.json")==b["WeeklyComparatorSha256"] and
        sha(OUT/"conserved-week-path.json")==b["PathComparatorSha256"],"ANNUAL_DONOR_PREFLIGHT")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll",
        "--annual-donor-consolidation",str(work),str(OUT)],check=True)
    s=read(OUT/"summary.json");old=read(OUT/"conserved-annual-terminal.json")
    need(s["Study"]==STUDY and s["RawTickRecords"]==p["OriginalTickRecords"] and s["CommonForecasts"]==p["OriginalForecasts"] and
        s["InitialCapitalEurPerAlternative"]==300 and [x["Name"] for x in s["Books"]]==p["AnnualAlternatives"] and
        s["CapitalResets"]==s["Orders"]==s["OriginalForecastsRefitted"]==s["OriginalPoliciesReplayed"]==0 and
        not s["AnnualQualification"] and not s["ContinuousDrawdownCertified"] and not s["HistoricalBrokerAuthorityCertified"],
        "ANNUAL_DONOR_RESULT_SCOPE")
    arms=[]
    for book,money in zip(s["Books"],s["Money"]):
        name=book["Name"];a=read(OUT/(name+"-annual-authority-summary.json"))
        need(a["ObservedDecisionClocks"]==8760 and a["ReconciledClosedNetEur"]==book["ModelClosedNetEur"] and
            sum(w["DecisionClocks"] for w in a["Weeks"])==8760 and
            sum(w["CompleteRoundTrips"] for w in a["Weeks"])==book["CompleteEpisodes"] and not a["Hard21Qualified"],
            "ANNUAL_DONOR_BOOK_SCOPE")
        consumed=read(OUT/(name+"-annual-source-consumption.json"));closed=read(OUT/(name+"-annual-closed-by-selected-source.json"))
        need(all(x["Source"]!="NO_EXACT_SELECTED_ORIGIN" for x in consumed) and
            sum(x["CompleteEpisodes"] for x in closed)==book["CompleteEpisodes"],"ANNUAL_DONOR_SOURCE_CONSUMPTION")
        net=book["ModelClosedNetEur"];gross=money["ModelClosedGrossEur"]
        row=dict(Name=name,GrossEur=gross,NetEur=net,CostEur=gross-net,CompleteEpisodes=book["CompleteEpisodes"],
            SampledDrawdown=book["MaximumSampledDrawdown"],UnknownEquity=book["UnknownEquityClocks"],Weeks=a["Weeks"],
            DeltaGrossEur=gross-old["GrossEur"],DeltaNetEur=net-old["ClosedNetEur"],DeltaEpisodes=book["CompleteEpisodes"]-old["CompleteEpisodes"],
            SourceConsumption=consumed,ClosedBySource=closed)
        if name.startswith("ANNUAL_PATH_"):
            req={};fill={};actual_closed=read(OUT/(name+"-closed.json"))
            complete,cycles=complete_cycle_attribution(read(OUT/(name+"-complete-cycle-feedback.json")),actual_closed)
            for shard in read(OUT/(name+"-admissions-index.json")):
                file=OUT/shard["File"]
                need(sha(file)==shard["Sha256"],"ANNUAL_PATH_SHARD_HASH")
                batch=read(file);need(len(batch)==shard["Rows"],"ANNUAL_PATH_SHARD_COUNT")
                for x in batch:
                    if x.get("Decision")=="JOINT_PATH_REQUEST":
                        need(x["Id"] not in req,"ANNUAL_PATH_REQUEST_UNIQUE");req[x["Id"]]=x
                    elif x.get("Decision")=="JOINT_PATH_FILL_REVALIDATION":
                        fill[(x["Id"],x["At"])]=x
            applied=[];shadow=[]
            for i,c in complete.items():
                k=(i,c["OpenedAt"])
                need(i in req and k in fill,"ANNUAL_PATH_COMPLETE_REQUEST_FILL")
                before=req[i]["Operands"];after=fill[k]["Operands"]
                need(before["Matched"]==after["Matched"] and fill[k]["RequestedAt"]==req[i]["At"],"ANNUAL_PATH_FILL_IDENTITY")
                bcal=before.get("Calibration");acal=after.get("Calibration")
                need(bool(bcal)==bool(acal) and (not bcal or
                    (bcal["SourceIds"],bcal["Origins"],bcal["Weights"])==(acal["SourceIds"],acal["Origins"],acal["Weights"])),
                    "ANNUAL_PATH_CALIBRATION_FROZEN_SOURCES")
                if acal:
                    need(acal["LatestAvailableAt"]<req[i]["At"],"ANNUAL_PATH_CALIBRATION_CAUSALITY")
                    applied.append(dict(Id=i,NetEur=cycles[i]["NetEur"],CompleteCycleNetEur=cycles[i]["NetEur"],
                        TerminalFragmentNetEur=c["NetEur"],Calibration=acal))
                if after.get("OrderedRemainingShadow") is not None:
                    shadow.append(dict(Id=i,Shadow=after["OrderedRemainingShadow"]))
            write(OUT/(name+"-actual-path-calibration-and-shadow.json"),dict(Complete=len(complete),
                CalibratedComplete=len(applied),Calibrated=applied,OrderedRemainingShadows=shadow,
                CounterfactualExecutionCertified=False))
            row.update(CalibratedComplete=len(applied),OrderedRemainingShadowComplete=len(shadow))
        arms.append(row)
    # Same-row paired target errors. These are predictive diagnostics, not
    # a retrospective model selector and not portfolio earnings.
    receipts=read(OUT/"joint-ridge-transfer-receipts.json")
    ridge_methods=("Local","Local7","Joint30","Joint7")
    known=[r for r in receipts if r["Actual"] is not None and r["ActualAvailableAt"] is not None and
        all(r[k]["Ready"] for k in ridge_methods)]
    need(all(all(r[k]["LatestMaturity"]<r["At"] for k in ridge_methods) for r in known),"ANNUAL_JOINT_RIDGE_MATURITY")
    def score(rows):
        if not rows:return None
        def pred(r,k):
            return r[k]["Value"] if k in ridge_methods else r[k]
        methods=["Original","IndividualDonor",*ridge_methods]
        zero=sum(r["Actual"]**2 for r in rows)
        return dict(Rows=len(rows),Methods=[dict(Name=k,Mse=sum((pred(r,k)-r["Actual"])**2 for r in rows)/len(rows),
            NormalizedMse=(sum((pred(r,k)-r["Actual"])**2 for r in rows)/zero if zero>0 else None),
            SignedMove=sum((1 if pred(r,k)>0 else -1 if pred(r,k)<0 else 0)*r["Actual"] for r in rows)/len(rows)) for k in methods])
    by={}
    for r in known:by.setdefault(r["Symbol"],[]).append(r)
    bymonth={}
    import datetime
    for r in known:
        month=datetime.datetime.fromtimestamp(r["At"]/1000,datetime.timezone.utc).strftime("%Y-%m")
        bymonth.setdefault(month,[]).append(r)
    write(OUT/"joint-ridge-comparison.json",dict(AllReceipts=len(receipts),CommonMatureSupport=score(known),
        AppliedDonorCommonSupport=score([r for r in known if r["IndividualApplied"]]),
        BySymbol=[dict(Symbol=k,Score=score(v)) for k,v in sorted(by.items())],
        ByMonth=[dict(Month=k,Score=score(v)) for k,v in sorted(bymonth.items())],
        JointEstimatorConsumedEconomically=False,NoRetrospectivePolicySelection=True))
    write(OUT/"annual-donor-comparison.json",dict(BaselineTerminal=old,Arms=arms,
        SameAnnualSource=True,DistinctContinuousBooks=True,SharedRawTapeRead=True,CapitalSummed=False,
        WeeklyComparatorNotAnAnnualBenchmark=True,WeeklyH2And77ObserverSeedsNotTransferred=True,
        PolicyEffectsSeparatelyIdentified=False,OriginalPolicyReplayed=False,AnnualQualification=False,Orders=0))
    print("ANNUAL_CONSOLIDATION",[(x["Name"],x["NetEur"],x["CompleteEpisodes"]) for x in arms],flush=True)

def seal(work):
    shared.REG=REG;shared.OUT=OUT;shared.STUDY=STUDY;shared.seal(work)
if __name__=="__main__":
    parser=argparse.ArgumentParser();parser.add_argument("stage",choices=["check","prepare","evaluate","seal"]);parser.add_argument("--work",type=Path);args=parser.parse_args()
    if args.stage=="check":check()
    elif args.stage=="prepare":prepare(args.work)
    elif args.stage=="evaluate":evaluate(args.work)
    else:seal(args.work)
