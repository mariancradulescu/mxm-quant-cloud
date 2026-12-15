"""Read the original annual evidence by stage and month without policy replay.
Do not reconstruct the unpreserved admission-authority series or infer causality
from overlapping gates. Only the original two protected observer files are decoded.
"""
import argparse, collections, datetime, os, subprocess
from decimal import Decimal
from pathlib import Path
from . import owner_annual_terminal_report_recovery as terminal
from . import owner_annual_complete_monetary_readback as accepted
from . import bounded_result_restore as bounded
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .verified_research_cache import sha
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need

REG=Path("ops/annual-inactivity-readback-20261215.json")
OUT=Path("evidence/annual-inactivity-readback")
BOOK="ADAPTIVE_NATIVE"
START=1727740800000
END=1759276800000
GAP_FROM=1733011200000
GAP_UNTIL=1756684800000
def check():
    p=read(REG);t=terminal.check()
    need(p["Study"]=="OWNER_ANNUAL_INACTIVITY_CAUSAL_READBACK_1" and
        p["OriginalRun"]==t["OriginalRun"]==49504657907 and p["SourceCommit"]==t["SourceCommit"] and
        p["Artifact"]==16863227628 and p["ArchiveSha256"]=="43bcb92d6751f4f1d39e66e4075c0eaa1c61c8fd6fe82c68458e68e52b63080c" and
        [p[k] for k in ("AdmissionRows","FinalizedClockRows","MoneyRows","Requests","Fills")]==[17726,534997,535644,259,205] and
        p["ReplayTicksConsumed"]==p["OriginalPoliciesReplayed"]==p["NewBrokerRequests"]==p["Orders"]==0 and
        not p["CloudActivated"],"ANNUAL_INACTIVITY_REGISTRATION")
    return p,t
def month(at):
    need(START<=at<END,"ANNUAL_INACTIVITY_CLOCK_SCOPE")
    return datetime.datetime.fromtimestamp(at//1000,datetime.timezone.utc).strftime("%Y-%m")
def shards(root,stem,expected):
    idx=read(root/(BOOK+"-"+stem+"-index.json"));seen=set();count=0;last=-1
    for entry in idx:
        name=bounded.safe_name(entry["File"])
        need(name not in seen and sha(root/name)==entry["Sha256"],"ANNUAL_INACTIVITY_SHARD_HASH")
        seen.add(name);n=0
        for row in accepted.array(root/name):
            need(last<=row["At"],"ANNUAL_INACTIVITY_SHARD_CLOCK_ORDER")
            last=row["At"];n+=1;count+=1
            yield row
        need(n==entry["Rows"],"ANNUAL_INACTIVITY_SHARD_COUNT")
    need(count==expected and seen=={f.name for f in root.glob(BOOK+"-"+stem+"-*.json")
        if f.name!=BOOK+"-"+stem+"-index.json"},"ANNUAL_INACTIVITY_EXACT_ROSTER")
def admit(c,x):
    k=x["Decision"];c[k]+=1
    if k=="JOINT_WAIT_NO_LEGAL_VOLUME":
        c["NoLegalVolumeHypothetical" if x.get("Hypothetical") else "NoLegalVolumeActual"]+=1
        for name in ("IndividualRiskExceeded","GlobalRiskExceeded","MarginExceeded","MonetaryRiskUnknown"):
            if x.get(name) is True:c["NoLegalVolume_"+name]+=1
    elif k=="JOINT_ACTUAL_LEGAL_VOLUME":
        if x["Feasible"]:c["FeasibleActualVolumes"]+=1
        else:
            c["InfeasibleActualVolumes"]+=1
            if x["LowerMeanEur"]<=0:c["LowerMeanNonpositive"]+=1
            if x["LowerExpectedLog"] is None or x["LowerExpectedLog"]<=0:c["LowerLogNonpositiveOrUnknown"]+=1
            if x["MeanEur"]>0:c["PositiveMeanButInfeasible"]+=1
    elif k=="ROBUST_FILL_OVERLAPPING_GATES":
        for name in ("FundingKnown","FundingHistoryAllowsOpen","DistributionAndCurrentContractAllowed"):
            if x.get(name) is False:c["FillFalse_"+name]+=1
        for name in ("IndividualRiskExceeded","MarginExceeded","StopAlreadyReached"):
            if x.get(name) is True:c["Fill_"+name]+=1
        if x.get("UnderwritingPeakEur") is None:c["FillRiskPeakUnknown"]+=1
        elif x.get("GlobalProjectedRiskEur") is not None and x["GlobalProjectedRiskEur"]>=Decimal(".30")*x["UnderwritingPeakEur"]:
            c["FillGlobalRiskExceeded"]+=1
def check_index(root,t):
    expected={BOOK+"-summary.json":t["OriginalSummarySha256"],BOOK+"-closed.json":t["OriginalClosedSha256"],
        BOOK+"-admissions-index.json":t["OriginalAdmissionIndexSha256"],"annual-source-consumption.json":t["OriginalConsumptionSha256"],
        "input-binding.json":t["OriginalInputSha256"],"registration.json":t["OriginalProtocolSha256"],
        "successor-binding.json":t["OriginalSuccessorBindingSha256"],
        "protected-cipher/checkpoint-receipt.json":t["OriginalReceiptSha256"]}
    need(all(sha(root/n)==h for n,h in expected.items()) and
        (root/"revision.txt").read_text().strip()==t["OriginalRevision"],"ANNUAL_INACTIVITY_ORIGINAL_BINDING")
    return expected
def prepare(work):
    p,t=check();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    root=work/"original"
    verified_download(p["Artifact"],p["OriginalRun"],p["ArchiveSha256"],root)
    expected=check_index(root,t)
    # Independent binding to the original durable Git manifest, including
    # every selected public index and shard, not a later generated population.
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",p["SourceCommit"]],check=True)
    raw=subprocess.check_output(["git","show",p["SourceCommit"]+":"+terminal.ROOT+"DURABLE_SHA256SUMS"],text=True)
    durable={}
    for line in raw.splitlines():
        h,n=line.split("  ",1);n=bounded.safe_name(n.removeprefix("./"))
        need(n not in durable,"ANNUAL_INACTIVITY_DURABLE_UNIQUE");durable[n]=h
    public_names=["annual-causal-source-selection.json","annual-prospective-charge-support.json",
        "annual-selected-source-census.json","annual-source-consumption.json",BOOK+"-monthly-restores.json",BOOK+"-closed.json",BOOK+"-summary.json"]
    for stem in ("admissions","finalized-clocks","money"):
        n=BOOK+"-"+stem+"-index.json";public_names.append(n)
        public_names.extend(x["File"] for x in read(root/n))
    need(len(public_names)==len(set(public_names)) and all(durable[n]==sha(root/n) for n in public_names),
        "ANNUAL_INACTIVITY_DURABLE_PUBLIC_EXACT")
    selected=[BOOK+"-continuation.json","annual-causal-selected-forecasts.json"]
    actual=bounded.restore(root/"protected-cipher",work/"restored",os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),
        p["OriginalRun"],t["OriginalStudy"],t["OriginalInputSha256"],t["OriginalProtocolSha256"],required_paths=selected,expected_complete=False)
    need(actual=={n:t["PlainFiles"][n] for n in selected},"ANNUAL_INACTIVITY_PROTECTED_BINDING")
    write(work/"binding.json",dict(OriginalRun=p["OriginalRun"],OriginalArtifact=p["Artifact"],OriginalArchiveSha256=p["ArchiveSha256"],
        SourceCommit=p["SourceCommit"],ProtectedFiles=actual,PublicFileCount=len(public_names),ExactDurablePublicHashes=True,
        OriginalLedgerNotRestored=True,Orders=0))
def evaluate(work):
    p,t=check();root=work/"original";binding=read(work/"binding.json")
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN")),
        "ANNUAL_INACTIVITY_NO_EXECUTION_CREDENTIALS")
    need(binding["ExactDurablePublicHashes"] and binding["SourceCommit"]==p["SourceCommit"] and
        all(sha(work/"restored"/n)==h for n,h in binding["ProtectedFiles"].items()),"ANNUAL_INACTIVITY_OFFLINE_BINDING")
    continuation=read(work/"restored"/(BOOK+"-continuation.json"))
    need(continuation["Complete"] and not continuation["Held"] and not continuation["Pending"] and
        continuation["UnknownEquity"]==52 and continuation["UnknownFunding"]==0,"ANNUAL_INACTIVITY_CONTINUATION")
    issued=read(work/"restored"/"annual-causal-selected-forecasts.json")
    by_origin={(f["Symbol"],f["H"],f["At"]):f["SelectionSource"] for f in issued}
    need(len(issued)==len(by_origin)==63106,"ANNUAL_INACTIVITY_ISSUED_ROSTER")
    counts=collections.Counter(by_origin.values())
    need(counts=={x["Source"]:x["Issued"] for x in read(root/"annual-selected-source-census.json")},"ANNUAL_INACTIVITY_ISSUED_CENSUS")
    months=collections.defaultdict(collections.Counter);symbols=collections.defaultdict(collections.Counter)
    issued_month=collections.defaultdict(collections.Counter)
    for (symbol,h,at),source in by_origin.items():issued_month[month(at)][source]+=1
    requests={};fill_ids=set();expire_ids=set();money_requests=set();complete_ids=set();source_counts=collections.Counter()
    gap=collections.Counter()
    for x in shards(root,"admissions",p["AdmissionRows"]):
        k=month(x["At"]);admit(months[k],x)
        if GAP_FROM<=x["At"]<GAP_UNTIL:admit(gap,x);admit(symbols[x["Symbol"]],x)
        if x["Decision"]=="JOINT_REQUEST_OPEN":
            key=(x["Symbol"],x["H"],x["OriginalForecastAt"])
            need(key in by_origin and x["OriginalForecastAt"]<=x["At"] and x["Id"] not in requests,"ANNUAL_INACTIVITY_REQUEST_IDENTITY")
            requests[x["Id"]]=(x["At"],x["Symbol"],by_origin[key]);source_counts[(by_origin[key],"REQUEST_OPEN")]+=1
    money_month=collections.defaultdict(collections.Counter);last=None
    for x in shards(root,"money",p["MoneyRows"]):
        k=month(x["At"]);c=money_month[k];c["Rows"]+=1;c["Event_"+x["Kind"]]+=1
        if x["FundingAuthorityKnown"] is False:c["FundingUnknownEventRows"]+=1
        if x["Equity"] is None:c["EquityUnknownEventRows"]+=1
        if x["Held"] or x["Pending"]:c["HeldOrPendingEventRows"]+=1
        if last is not None:need(x["CashBefore"]==last["CashAfter"],"ANNUAL_INACTIVITY_MONEY_CHAIN")
        last=x
        pid=x["Id"]
        if x["Kind"]=="REQUEST_OPEN":
            need(pid in requests and pid not in money_requests and requests[pid][:2]==(x["At"],x["Symbol"]),
                "ANNUAL_INACTIVITY_MONEY_REQUEST_MATCH");money_requests.add(pid)
        elif x["Kind"]=="OPEN_FILL":
            need(pid in money_requests and pid not in fill_ids and x["At"]>requests[pid][0],
                "ANNUAL_INACTIVITY_FILL_REQUEST_MATCH");fill_ids.add(pid);source_counts[(requests[pid][2],"OPEN_FILL")]+=1
        elif x["Kind"]=="MODEL_OPEN_INTENT_EXPIRED":
            need(pid in money_requests and pid not in expire_ids and pid not in fill_ids,"ANNUAL_INACTIVITY_EXPIRY_IDENTITY")
            expire_ids.add(pid)
    need(len(requests)==len(money_requests)==p["Requests"] and len(fill_ids)==p["Fills"] and
        fill_ids|expire_ids==money_requests and source_counts=={(x["Source"],x["Action"]):x["Count"] for x in read(root/"annual-source-consumption.json")} and
        last["CashAfter"]==read(root/(BOOK+"-summary.json"))["CashEur"],"ANNUAL_INACTIVITY_EXACT_EVENT_CENSUS")
    for x in read(root/(BOOK+"-closed.json")):
        if x["CompletesRoundTrip"]:complete_ids.add(x["PositionId"])
    need(complete_ids==fill_ids,"ANNUAL_INACTIVITY_TERMINAL_EPISODES")
    clocks=collections.defaultdict(collections.Counter);last_at=-1
    for x in shards(root,"finalized-clocks",p["FinalizedClockRows"]):
        need(x["At"]>last_at,"ANNUAL_INACTIVITY_DISTINCT_FINALIZED_CLOCK");last_at=x["At"]
        c=clocks[month(x["At"])];c["FinalizedClocks"]+=1
        if x["FundingComplete"] is False:c["FundingUnknownFinalizedClocks"]+=1
        if x["EquityEur"] is None:c["EquityUnknownFinalizedClocks"]+=1
        if x["FundingAdjustedEquityEur"] is None:c["FundingAdjustedEquityUnknownClocks"]+=1
        if x["OpenPositions"] or x["PendingIntents"]:c["HeldOrPendingFinalizedClocks"]+=1
        if x["At"]%3600000==15000:c["FinalizedHourlyOffsetClocks"]+=1
    funding=collections.defaultdict(collections.Counter);funding_ids=set()
    for x in continuation["FundingEvidence"]:
        at=x["ChargeAt"];key=(x["Symbol"],at)
        need(key not in funding_ids and x["Observation"]["At"]==at and x["AvailableAt"]>=at,"ANNUAL_INACTIVITY_FIXING_IDENTITY")
        funding_ids.add(key);q=x["Observation"]["Quote"];c=funding[x["Symbol"]];c["ObservedOrRestoredSlots"]+=1
        bid=q.get("Bid");fx=q.get("QuoteToEur");valid=fx is not None and fx["CreditToEur"]>0 and fx["DebitToEur"]>=fx["CreditToEur"]
        c["BothOperandsAvailable" if bid is not None and bid>0 and valid else "AtLeastOneOperandUnavailable"]+=1
        if bid is None or bid<=0:c["BidUnavailable"]+=1
        if not valid:c["FxUnavailable"]+=1
        if x["AvailableAt"]>at:c["LaterAcquiredEvidence"]+=1
    support=collections.Counter()
    for x in read(root/"annual-prospective-charge-support.json"):support[x["Reason"]]+=x["DistinctDecisionObservations"]
    need(sum(support.values())==74695 and support["PRIOR_EXACT_SLOT_SUPPORT_INCOMPLETE"]==44302,"ANNUAL_INACTIVITY_PREVENTIVE_CENSUS")
    OUT.mkdir(parents=True,exist_ok=False);(OUT/"registration.json").write_bytes(REG.read_bytes())
    write(OUT/"binding.json",binding)
    write(OUT/"monthly.json",[dict(Month=k,SelectedForecastRows=issued_month[k],AdmissionRows=months[k],MoneyRows=money_month[k],
        FinalizedClockRows=clocks[k]) for k in sorted(issued_month)])
    write(OUT/"summary.json",dict(Study=p["Study"],OriginalRun=p["OriginalRun"],ExactAdmissionRows=p["AdmissionRows"],
        ExactMoneyRows=p["MoneyRows"],ExactFinalizedClockRows=p["FinalizedClockRows"],Requests=len(requests),Fills=len(fill_ids),
        ExpiredWithoutFill=len(expire_ids),StagnationAdmissionCounts=gap,StagnationBySymbol=symbols,
        OriginalRejectCounters=continuation["Rejects"],FundingSupportCensus=support,FundingOperandSnapshotBySymbol=funding,
        FundingSupportIsNotAnActualRejectionCensus=True,FundingSnapshotIsNotContractSpecificChargeAuthority=True,
        OriginalHourlyAdmissionAuthoritySeriesRecovered=False,OriginalMarginHoursRecovered=False,
        NoMarginalCounterfactualCertified=True,Orders=0,CloudActivated=False,ReplayTicksConsumed=0,OriginalPoliciesReplayed=0))
    print("ANNUAL_INACTIVITY_EXACT_READBACK",len(requests),len(fill_ids),len(expire_ids),dict(gap),flush=True)
def literal():
    check();c=collections.Counter()
    admit(c,dict(Decision="JOINT_WAIT_NO_LEGAL_VOLUME",Hypothetical=False,IndividualRiskExceeded=True,
        GlobalRiskExceeded=True,MarginExceeded=False,MonetaryRiskUnknown=False))
    admit(c,dict(Decision="JOINT_ACTUAL_LEGAL_VOLUME",Feasible=False,LowerMeanEur=-1,LowerExpectedLog=-1,MeanEur=1))
    need(c["NoLegalVolumeActual"]==c["NoLegalVolume_IndividualRiskExceeded"]==c["NoLegalVolume_GlobalRiskExceeded"]==1 and
        c["LowerMeanNonpositive"]==c["PositiveMeanButInfeasible"]==1 and month(GAP_FROM)=="2024-12","ANNUAL_INACTIVITY_OVERLAPPING_GATE_FIXTURE")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":literal()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
