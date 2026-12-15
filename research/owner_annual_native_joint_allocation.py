"""One material new annual common-book policy; reuse actual immutable monthly estate.
The prepared annual cache is assembled once with its existing consumer. No
source decode/collection, repeated original policy, or original forecast refit."""
import argparse,os,shutil,subprocess
from pathlib import Path
from . import owner_annual_prepared_monetary_cache as annual
from . import owner_native_executable_management as shared
from . import owner_annual_complete_monetary_readback as accepted
from . import bounded_result_restore as bounded
from .verified_research_cache import sha
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/annual-native-joint-allocation-20261215.json")
OUT=Path("evidence/annual-native-joint-allocation")
STUDY="OWNER_ANNUAL_NATIVE_JOINT_ALLOCATION_1"
def check():
    p=read(REG);a=annual.check()
    need(p["Study"]==STUDY and p["AnnualCacheCommit"]=="422c9c529725a32575818be5ab4d5ba851a030e4" and
        p["AnnualCacheRun"]==49406077996 and p["SourceCommit"]==shared.SOURCE and
        p["ReferenceCommit"]=="db2cdaa123a913c2fe0c3eb892513fb44c245ab1" and
        p["ReferenceSha256"]=="8e4e6efd10214f0f421de6bdd03dc3889e59e3e9a639dc3579b57459a693acef" and
        p["From"]==a["From"] and p["ExposedUntil"]==a["ExistingUntil"] and p["Until"]==a["Until"] and
        p["Days"]==365 and p["RawTickRecords"]==a["AnnualTickRecords"] and p["ReusedFrozenForecasts"]==9649 and
        p["InitialCapitalEur"]==300 and p["Policy"]=="NATIVE_ACTUAL_LEGAL_VOLUME_JOINT_OPENING_ALLOCATION" and
        p["ReconcileFundingCharges"] and p["RequireContinuousRiskUpper"] and p["PreserveBlockedCalendarWeeks"] and
        p["CumulativePeakRecoveryRequired"] and p["ExactContractChargeClockScheduler"] and
        p["OriginalPoliciesReplayed"]==p["OriginalForecastsRefitted"]==p["CapitalResets"]==p["Orders"]==p["SourceBrokerRequests"]==0 and
        not p["CloudActivated"] and not p["HistoricalBrokerAuthorityCertified"] and not p["AnnualQualification"],"ANNUAL_NATIVE_REGISTRATION")
    return p
def prepare(work):
    p=check()
    # Existing verified assembly, not original preparation or new acquisition.
    annual.assemble(work,p["AnnualCacheCommit"])
    root=work/"model-input";manifest=read(root/"manifest.json")
    need(manifest["AnnualPreparedCacheCommit"]==p["AnnualCacheCommit"] and
        manifest["From"]==p["From"] and manifest["Until"]==p["Until"] and
        manifest["Ticks"]=="annual-ticks.bin.gz" and all(sha(root/n)==h for n,h in manifest["Files"].items()),"ANNUAL_NATIVE_ASSEMBLED_IDENTITY")
    OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    original=work/"original-native-evidence"
    members=accepted.restore_git(shared.SOURCE,"evidence/native-complementary-economic-consumption/",original,"DURABLE_SHA256SUMS",
        required_prefixes=["protected-cipher/","summary.json","input-binding.json","registration.json","revision.txt"])
    s=read(original/"summary.json")
    need(s["Study"]=="OWNER_NATIVE_COMPLEMENTARY_ECONOMIC_CONSUMPTION_1" and s["CommonForecasts"]==9649 and
        sha(original/"input-binding.json")=="b7128d3e30d04921759545be4cfe0add3d94aae41f97569a2fa1edd41c17d3a4" and
        sha(original/"registration.json")=="08855866ba61651e6f6cf6cefa763f342617e9b818d0345ddbbde3bd3d3d97f1","ANNUAL_NATIVE_PREFIX_AUTHORITY")
    restored=bounded.restore(original/"protected-cipher",work/"restored-native",os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),
        49404948521,s["Study"],sha(original/"input-binding.json"),sha(original/"registration.json"),required_paths=list(shared.FILES))
    need(restored==shared.FILES,"ANNUAL_NATIVE_PREFIX_FILES")
    reference=work/"reference-cycles"
    accepted.restore_git(p["ReferenceCommit"],"evidence/complete-cycle-joint-capital/",reference,"DURABLE_SHA256SUMS",
        required_prefixes=["reference-complete-cycles.json"])
    bank=reference/"reference-complete-cycles.json"
    need(sha(bank)==p["ReferenceSha256"] and len(read(bank))==541,"ANNUAL_NATIVE_REFERENCE_BANK")
    shutil.copyfile(bank,root/"cycle-bank.json");manifest["Files"]["cycle-bank.json"]=sha(bank)
    manifest.update(RegistrationSha256=sha(REG),ContextMode="UNCONDITIONAL",AllowAlternativeFx=True,
        ExecutableManagementCompetition=True,DirectionalHeldAuthority=True,NativeCompleteCycleLearning=True,
        NativeAnnualJointOpening=True,ReconcileFundingCharges=True,ExecutionStudy=STUDY,SegmentFrom=p["From"])
    write(root/"manifest.json",manifest)
    write(OUT/"input-binding.json",dict(AnnualCacheCommit=p["AnnualCacheCommit"],AnnualCacheRun=p["AnnualCacheRun"],
        AssembledFiles=manifest["Files"],ConsumerManifestSha256=sha(root/"manifest.json"),RegistrationSha256=sha(REG),
        OriginalForecastFiles=restored,OriginalEvidenceMembers=members,ReferenceBankSha256=sha(bank),
        OriginalPreparationRepeated=False,OriginalPoliciesReplayed=0,SourceBrokerRequests=0))
    shutil.rmtree(original)
def evaluate(work):
    p=check();root=work/"model-input";b=read(OUT/"input-binding.json");m=read(root/"manifest.json")
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"ANNUAL_NATIVE_OFFLINE")
    need(m["ReconcileFundingCharges"] is True and sha(root/"manifest.json")==b["ConsumerManifestSha256"] and sha(REG)==b["RegistrationSha256"] and
        m["Files"]==b["AssembledFiles"] and all(sha(root/n)==h for n,h in m["Files"].items()) and
        all(sha(work/"restored-native"/n)==h for n,h in shared.FILES.items()),"ANNUAL_NATIVE_PREFLIGHT")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll","--native-complementary-economic",str(work),str(OUT)],check=True)
    s=read(OUT/"summary.json")
    need(s["Study"]==STUDY and s["From"]==p["From"] and s["Until"]==p["Until"] and
        s["RawTickRecords"]==p["RawTickRecords"] and s["NativeAnnualJointOpening"] and
        s["Coverage"]["ReusedFrozenPrefixForecasts"]==9649 and s["Coverage"]["NewAnnualForecasts"]>0 and
        s["CommonForecasts"]==9649+s["Coverage"]["NewAnnualForecasts"] and
        len(s["Books"])==1 and s["Books"][0]["Name"]=="ADAPTIVE_NATIVE" and s["InitialCapitalEurPerAlternative"]==300 and
        s["CapitalResets"]==s["Orders"]==s["OriginalPoliciesReplayed"]==s["OriginalForecastsRefitted"]==0 and
        not s["AnnualQualification"] and not s["ContinuousDrawdownCertified"] and not s["HistoricalBrokerAuthorityCertified"],"ANNUAL_NATIVE_ACTUAL_RESULT_SCOPE")
    authority=read(OUT/"ADAPTIVE_NATIVE-annual-authority-summary.json")
    need(authority["FundingReconciliationEnabled"] and authority["ObservedDecisionClocks"]==365*24 and
        authority["ReconciledClosedNetEur"]==s["Books"][0]["ModelClosedNetEur"] and authority["CapitalResets"]==0 and
        sum(w["DecisionClocks"] for w in authority["Weeks"])==365*24 and
        sum(w["CompleteRoundTrips"] for w in authority["Weeks"])==s["Books"][0]["CompleteEpisodes"] and
        not authority["ProspectiveEligibilityCertified"] and not authority["Hard21Qualified"],"ANNUAL_NATIVE_ACTUAL_AUTHORITY_RECEIPT")
    print("ANNUAL_NATIVE_JOINT_BOOK",s["Books"][0],"RAW_TICKS",s["RawTickRecords"],"NEW_FORECASTS",s["Coverage"]["NewAnnualForecasts"],
        "LAST_ADMISSION_AUTHORITY",authority["LastAdmissionAuthorityAt"],"FUND_UNSETTLED",authority["UnsettledCharges"],flush=True)
def seal(work):
    shared.REG=REG;shared.OUT=OUT;shared.STUDY=STUDY;shared.seal(work)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","seal"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    else:seal(v.work)
