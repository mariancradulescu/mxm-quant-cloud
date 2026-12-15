"""Consume mature actual complete cycles in the existing native economic consumer.
New registered successor; never re-run #1184 or #1186, or reconstruct the reference bank."""
import argparse,collections,os,shutil,subprocess
from pathlib import Path
from . import owner_native_executable_management as shared
from . import owner_robust_executable_successor as prior
from . import owner_annual_complete_monetary_readback as accepted
from . import bounded_result_restore as bounded
from .verified_research_cache import sha
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/native-complete-cycle-consumption-20261215.json")
OUT=Path("evidence/native-complete-cycle-consumption")
STUDY="OWNER_NATIVE_COMPLETE_CYCLE_CONSUMPTION_1"
PREFIX="evidence/native-directional-held-authority/"
def check():
    p=read(REG);old=prior.check()
    need(p["Study"]==STUDY and p["SourceCommit"]==shared.SOURCE and
        p["BaselineRun"]==49468751587 and p["BaselineRevision"]=="009690c12b1b42cab982076fc7d11a44f5e1fe61" and
        p["BaselineCommit"]=="33cf66d076ee40e5d6bdfbde543f0fed98f6a043" and
        p["BestExposedComparatorCommit"]=="2a2b949ccd6531394d9fdba9175d9072e027b7fb" and
        p["ReferenceCommit"]=="db2cdaa123a913c2fe0c3eb892513fb44c245ab1" and
        p["ReferenceSha256"]=="8e4e6efd10214f0f421de6bdd03dc3889e59e3e9a639dc3579b57459a693acef" and
        p["From"]==old["From"] and p["Until"]==old["Until"] and p["CommonForecasts"]==9649 and
        p["InitialCapitalEur"]==300 and p["MinimumCycleOrigins"]==24 and p["MinimumCycleDays"]==5 and
        p["Policy"]=="NATIVE_COMPLETE_CYCLE_CONSUMPTION" and
        p["OriginalPoliciesReplayed"]==p["OriginalForecastsRefitted"]==p["CapitalResets"]==p["Orders"]==p["SourceBrokerRequests"]==0 and
        not p["CloudActivated"] and not p["HistoricalBrokerAuthorityCertified"] and not p["AnnualQualification"],"NATIVE_CYCLE_REGISTRATION")
    return p
def prepare(work):
    p=check()
    # The protected baseline has now completed and been independently pinned.
    # Never resolve a mutable "latest" reference at execution.
    commit=p["BaselineCommit"]
    prior.OUT=work/"original-restore-receipt";prior.prepare(work)
    OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    baseline=work/"directional-baseline"
    bm=accepted.restore_git(commit,PREFIX,baseline,"DURABLE_SHA256SUMS",
        required_prefixes=["summary.json","comparison.json","revision.txt","protected-preservation.json","original-directional-summary.json"])
    before=read(baseline/"summary.json");assoc=read(baseline/"original-directional-summary.json")
    need((baseline/"revision.txt").read_text().strip()==p["BaselineRevision"] and
        before["Study"]=="OWNER_NATIVE_DIRECTIONAL_HELD_AUTHORITY_1" and before["CommonForecasts"]==9649 and
        before["RawTimestampGroups"]==41022826 and before["InitialCapitalEurPerAlternative"]==300 and
        before["Orders"]==before["CapitalResets"]==0 and len(before["Books"])==1 and
        before["Books"][0]["Name"]=="ADAPTIVE_NATIVE" and read(baseline/"protected-preservation.json")["Complete"] and
        assoc["Episodes"]==893 and assoc["ExactEventIdentity"],"NATIVE_CYCLE_BASELINE_COMPLETE")
    shutil.copyfile(baseline/"summary.json",OUT/"original-baseline.json")
    best=work/"best-exposed"
    accepted.restore_git(p["BestExposedComparatorCommit"],"evidence/native-executable-management-comparison/",best,
        "DURABLE_SHA256SUMS",required_prefixes=["summary.json"])
    best_summary=read(best/"summary.json")
    need(best_summary["Study"]=="OWNER_NATIVE_EXECUTABLE_MANAGEMENT_COMPARISON_1" and
        best_summary["CommonForecasts"]==9649 and best_summary["RawTimestampGroups"]==41022826 and
        best_summary["InitialCapitalEurPerAlternative"]==300 and best_summary["Orders"]==0 and
        best_summary["Books"][0]["ModelClosedNetEur"]>before["Books"][0]["ModelClosedNetEur"],"NATIVE_CYCLE_BEST_EXPOSED_COMPARATOR")
    shutil.copyfile(best/"summary.json",OUT/"best-exposed-comparator.json")
    original=work/"original-native-evidence"
    members=accepted.restore_git(shared.SOURCE,"evidence/native-complementary-economic-consumption/",original,"DURABLE_SHA256SUMS",
        required_prefixes=["protected-cipher/","summary.json","input-binding.json","registration.json","revision.txt"])
    b=read(original/"input-binding.json");s=read(original/"summary.json")
    need(s["Study"]=="OWNER_NATIVE_COMPLEMENTARY_ECONOMIC_CONSUMPTION_1" and s["CommonForecasts"]==9649 and
        sha(original/"input-binding.json")=="b7128d3e30d04921759545be4cfe0add3d94aae41f97569a2fa1edd41c17d3a4" and
        sha(original/"registration.json")=="08855866ba61651e6f6cf6cefa763f342617e9b818d0345ddbbde3bd3d3d97f1","NATIVE_CYCLE_ORIGINAL_BINDING")
    restored=bounded.restore(original/"protected-cipher",work/"restored-native",os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),
        49404948521,s["Study"],sha(original/"input-binding.json"),sha(original/"registration.json"),required_paths=list(shared.FILES))
    need(restored==shared.FILES,"NATIVE_CYCLE_FROZEN_FILES")
    reference=work/"reference-cycles"
    accepted.restore_git(p["ReferenceCommit"],"evidence/complete-cycle-joint-capital/",reference,"DURABLE_SHA256SUMS",
        required_prefixes=["reference-complete-cycles.json"])
    bank=reference/"reference-complete-cycles.json";rows=read(bank)
    need(sha(bank)==p["ReferenceSha256"] and len(rows)==len({r["Id"] for r in rows})==541 and
        all(r["MonetaryComplete"] and not r["CurrentPolicy"] and r["BookDomain"]=="DECLARED_CURRENT_TERMS_MODEL_REPLAY" for r in rows),
        "NATIVE_CYCLE_REFERENCE_EXACT")
    root=work/"model-input";manifest=read(root/"manifest.json")
    need(manifest["Files"]==b["OriginalCacheFiles"] and all(sha(root/n)==h for n,h in manifest["Files"].items()),"NATIVE_CYCLE_CACHE_EXACT")
    shutil.copyfile(bank,root/"cycle-bank.json");manifest["Files"]["cycle-bank.json"]=sha(bank)
    manifest.update(RegistrationSha256=sha(REG),ContextMode="UNCONDITIONAL",AllowAlternativeFx=True,
        ExecutableManagementCompetition=True,DirectionalHeldAuthority=True,NativeCompleteCycleLearning=True,ExecutionStudy=STUDY)
    write(root/"manifest.json",manifest)
    write(OUT/"input-binding.json",dict(BaselineRun=p["BaselineRun"],BaselineCommit=commit,BaselineMembers=bm,
        OriginalEvidenceMembers=members,OriginalFiles=restored,ReferenceBankSha256=sha(bank),
        ConsumerManifestSha256=sha(root/"manifest.json"),RegistrationSha256=sha(REG),OriginalCacheFiles=b["OriginalCacheFiles"],
        BaselineSummarySha256=sha(OUT/"original-baseline.json"),BestExposedSummarySha256=sha(OUT/"best-exposed-comparator.json"),
        SourceBrokerRequests=0,NoCanonicalTickDecodeRepeated=True))
    shutil.rmtree(original)
def rows_from_shards(root,prefix):
    for i,item in enumerate(read(root/(prefix+"-index.json"))):
        path=root/item["File"]
        need(item["File"]==prefix+"-"+str(i).zfill(5)+".json" and sha(path)==item["Sha256"],"NATIVE_CYCLE_RECEIPT_SHA")
        rows=read(path);need(len(rows)==item["Rows"],"NATIVE_CYCLE_RECEIPT_ROWS")
        yield from rows
def audit_consumption():
    feedback=read(OUT/"ADAPTIVE_NATIVE-complete-cycle-feedback.json")
    own={r["Id"]:r for r in feedback};need(len(own)==len(feedback),"NATIVE_CYCLE_OWN_UNIQUE")
    counts=collections.Counter();own_ids=set()
    for r in rows_from_shards(OUT,"ADAPTIVE_NATIVE-admissions"):
        c=r.get("CompleteCycleOperands")
        if not c:continue
        need(c["LatestAvailableAt"]<r["At"] and not c["HistoricalNetScaled"],"NATIVE_CYCLE_ACTUAL_CONSUMPTION_CLOCK")
        ids=c["CurrentPolicySourceIds"]
        need(all(i in own and own[i]["AvailableAt"]<r["At"] for i in ids),"NATIVE_CYCLE_OWN_CONSUMPTION_CLOCK")
        own_ids.update(ids);counts[r["Decision"]]+=1
        if ids:counts["OwnPolicyConsumedRows"]+=1
        if r["Decision"]=="ROBUST_FILL_DISTRIBUTION_REVALIDATION" and r["Admitted"]:counts["FillDistributionPassed"]+=1
        if r.get("PairedEndpointFeasible") is not None:
            feasible=r["LowerMeanEur"]>0 and r["LowerExpectedLog"] is not None and r["LowerExpectedLog"]>0
            counts["PairedDifferentFeasibility" if feasible!=r["PairedEndpointFeasible"] else "PairedSameFeasibility"]+=1
    # Public fill admissions are not fills. Join the actual protected event
    # ledger on clock/symbol/units with the issued fill receipt.
    admitted=collections.defaultdict(list)
    for r in rows_from_shards(OUT,"ADAPTIVE_NATIVE-admissions"):
        if r["Decision"]=="ROBUST_FILL_DISTRIBUTION_REVALIDATION" and r.get("Admitted") and r.get("CompleteCycleOperands"):
            admitted[(r["At"],r["Symbol"],r["Units"])].append(r)
    counts["ActualCycleFills"]=0
    return dict(Feedback=len(feedback),FeedbackLosses=sum(r["NetEur"]<0 for r in feedback),OwnPolicySourceIds=sorted(own_ids),
        Counts=dict(counts),AdmittedKeys=admitted)
def evaluate(work):
    check();need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"NATIVE_CYCLE_OFFLINE")
    root=work/"model-input";binding=read(OUT/"input-binding.json");m=read(root/"manifest.json")
    need(sha(root/"manifest.json")==binding["ConsumerManifestSha256"] and sha(REG)==binding["RegistrationSha256"] and
        sha(OUT/"original-baseline.json")==binding["BaselineSummarySha256"] and
        sha(OUT/"best-exposed-comparator.json")==binding["BestExposedSummarySha256"] and
        all(sha(root/n)==h for n,h in m["Files"].items()) and all(sha(work/"restored-native"/n)==h for n,h in shared.FILES.items()),"NATIVE_CYCLE_PREFLIGHT")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll","--native-complementary-economic",str(work),str(OUT)],check=True)
    s=read(OUT/"summary.json");before=read(OUT/"original-baseline.json")
    need(s["Study"]==STUDY and s["RawTimestampGroups"]==before["RawTimestampGroups"]==41022826 and
        s["CommonForecasts"]==9649 and len(s["Books"])==1 and s["InitialCapitalEurPerAlternative"]==300 and
        s["Orders"]==s["CapitalResets"]==s["OriginalForecastsRefitted"]==s["OriginalPoliciesReplayed"]==0 and
        not s["AnnualQualification"] and not s["ContinuousDrawdownCertified"],"NATIVE_CYCLE_RESULT_SCOPE")
    receipt=audit_consumption();admitted=receipt.pop("AdmittedKeys")
    fills=collections.Counter()
    for e in accepted.array(root/"protected/ADAPTIVE_NATIVE-events.json"):
        if e["Kind"]=="OPEN_FILL":fills[(e["At"],e["Symbol"],e["Units"])]+=1
    need(all(n==1 for n in fills.values()),"NATIVE_CYCLE_FILL_IDENTITY")
    receipt["Counts"]["ActualCycleFills"]=sum(fills[k] for k,v in admitted.items() if len(v)==1)
    receipt["Counts"]["AmbiguousCycleFillKeys"]=sum(1 for k,v in admitted.items() if len(v)!=1 and k in fills)
    receipt.update(ConditionalOnly=True,HistoricalBrokerAuthorityCertified=False,TransferCertified=False)
    write(OUT/"cycle-consumption.json",receipt)
    old=before["Books"][0];new=s["Books"][0];best=read(OUT/"best-exposed-comparator.json")
    result=dict(Before=old,After=new,BeforeMoney=before["Money"][0],AfterMoney=s["Money"][0],
        BestExposedComparator=best["Books"][0],BestExposedComparatorMoney=best["Money"][0],
        DeltaVsBestExposedNetEur=new["ModelClosedNetEur"]-best["Books"][0]["ModelClosedNetEur"],
        DeltaClosedNetEur=new["ModelClosedNetEur"]-old["ModelClosedNetEur"],SameFrozenForecasts=True,
        OriginalPoliciesReplayed=0,ConditionalExposedComparison=True,AnnualQualification=False,
        CycleConsumption=receipt,FinalProductEngineMigrated=False)
    write(OUT/"comparison.json",result);print("NATIVE_COMPLETE_CYCLE_CONSUMPTION",receipt,"NET_DELTA",result["DeltaClosedNetEur"],flush=True)
def seal(work):
    shared.REG=REG;shared.OUT=OUT;shared.STUDY=STUDY;shared.seal(work)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","seal"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    else:seal(v.work)
