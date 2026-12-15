"""One integrated successor to the completed negative annual book.
Use exact protected issued forecasts and cache; no isolated fixing hunt.
The original book is read-only baseline; the alternative has its own EUR300."""
import argparse,os,subprocess
from pathlib import Path
from . import owner_annual_native_joint_allocation as base
from . import owner_annual_complete_monetary_readback as accepted
from . import owner_native_executable_management as shared
from .verified_research_cache import sha
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/annual-causal-complementary-continuity-20261215.json")
OUT=Path("evidence/annual-causal-complementary-continuity")
STUDY="OWNER_ANNUAL_CAUSAL_COMPLEMENTARY_CONTINUITY_1"
def check():
    p=read(REG);base.check();base.recovery_check()
    need(p["Study"]==STUDY and p["BaselineRun"]==49489876164 and
        p["BaselineCommit"]=="501f1b7fbf5966c2e6c3d85182acf6082d0825f2" and
        p["BaselineSummarySha256"]=="b264c722e961eb09519af9d39f32bda966b649ba4def2000a0f0b5c7c084d59b" and
        p["BaselineAuthoritySha256"]=="7c7048f2ca3965a07d359c4129de36246ec29d160fff61b5cb5227c8357b74e2" and
        p["SourceLookbackDays"]==28 and p["MinimumSourceDays"]==10 and p["ValidationDays"]==5 and
        p["ProspectiveChargeDays"]==7 and p["PriorSameSlotWeeks"]==3 and
        p["SharedInformationalPeerSource"]=="INFORMATIONAL_INTERMARKET_DISPLACEMENT" and
        p["CapturedClassSourceSha256"]=="8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4" and
        p["PeerSourceUsesSameH1Estate"] and not p["HistoricalClassCertified"] and
        not p["AdditionalNativeInventoryHistoricallyCovered"] and not p["OriginalCumulativeAuthorityRestored"] and
        p["CapitalEur"]==300 and p["Orders"]==p["CapitalResets"]==p["OriginalForecastsRefitted"]==0 and
        not p["CloudActivated"] and not p["AnnualQualification"],"CAUSAL_CONTINUITY_REGISTRATION")
    return p
def prepare(work):
    p=check();base.OUT=OUT
    base.prepare(work,recovery=True)
    root=work/"model-input";manifest=read(root/"manifest.json");binding=read(OUT/"input-binding.json")
    original_input=sha(OUT/"input-binding.json")
    need(original_input==base.recovery_check()["FailedInputSha256"],"CAUSAL_CONTINUITY_ORIGINAL_INPUT")
    baseline=work/"baseline"
    accepted.restore_git(p["BaselineCommit"],"evidence/annual-native-joint-allocation/",baseline,"DURABLE_SHA256SUMS",
        required_prefixes=["summary.json","ADAPTIVE_NATIVE-annual-authority-summary.json"])
    need(sha(baseline/"summary.json")==p["BaselineSummarySha256"] and
        sha(baseline/"ADAPTIVE_NATIVE-annual-authority-summary.json")==p["BaselineAuthoritySha256"],"CAUSAL_CONTINUITY_BASELINE")
    # Keep exact original tariff scenario identity; the new protocol is
    # independently bound to the policy flag and immutable original input.
    manifest["AnnualContinuitySelection"]=True
    manifest["ExecutionStudy"]=STUDY
    write(root/"manifest.json",manifest)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    write(OUT/"successor-binding.json",dict(OriginalInputSha256=original_input,SuccessorManifestSha256=sha(root/"manifest.json"),
        SuccessorRegistrationSha256=sha(REG),BaselineCommit=p["BaselineCommit"],BaselineSummarySha256=p["BaselineSummarySha256"],
        BaselineAuthoritySha256=p["BaselineAuthoritySha256"],AssembledFiles=binding["AssembledFiles"],
        ReusedForecastFiles=read(OUT/"recovery-binding.json")["ReusedForecastFiles"],NoOriginalPolicyReplay=True,
        NewCausalSourceSelection=True,OriginalForecastsRefitted=0,SourceBrokerRequests=0,Orders=0))
def evaluate(work):
    p=check();root=work/"model-input";m=read(root/"manifest.json");b=read(OUT/"successor-binding.json")
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"CAUSAL_CONTINUITY_OFFLINE")
    need(m["AnnualContinuitySelection"] is True and m["ReconcileFundingCharges"] is True and
        m["NativeAnnualJointOpening"] is True and m["ExecutionStudy"]==STUDY and
        sha(root/"manifest.json")==b["SuccessorManifestSha256"] and sha(REG)==b["SuccessorRegistrationSha256"] and
        sha(OUT/"input-binding.json")==b["OriginalInputSha256"]==base.recovery_check()["FailedInputSha256"] and
        m["Files"]==b["AssembledFiles"] and all(sha(root/n)==h for n,h in m["Files"].items()) and
        all(sha(work/"restored-native"/n)==h for n,h in shared.FILES.items()) and
        b["ReusedForecastFiles"]==read(OUT/"recovery-binding.json")["ReusedForecastFiles"] and
        all(sha(work/"failed-annual-forecasts"/n)==h for n,h in b["ReusedForecastFiles"].items()),"CAUSAL_CONTINUITY_PREFLIGHT")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll",
        "--native-annual-recovered-forecasts",str(work),str(OUT)],check=True)
    s=read(OUT/"summary.json");a=read(OUT/"ADAPTIVE_NATIVE-annual-authority-summary.json")
    need(s["Study"]==STUDY and s["RawTickRecords"]==524180558 and s["CommonForecasts"]==63106 and
        s["InitialCapitalEurPerAlternative"]==300 and len(s["Books"])==1 and
        s["CapitalResets"]==s["Orders"]==s["OriginalForecastsRefitted"]==s["OriginalPoliciesReplayed"]==0 and
        not s["AnnualQualification"] and not s["ContinuousDrawdownCertified"] and not s["HistoricalBrokerAuthorityCertified"] and
        a["ObservedDecisionClocks"]==8760 and a["ReconciledClosedNetEur"]==s["Books"][0]["ModelClosedNetEur"] and
        sum(w["DecisionClocks"] for w in a["Weeks"])==8760 and
        sum(w["CompleteRoundTrips"] for w in a["Weeks"])==s["Books"][0]["CompleteEpisodes"] and
        not a["Hard21Qualified"],"CAUSAL_CONTINUITY_RESULT_SCOPE")
    baseline=work/"baseline"
    need(sha(baseline/"summary.json")==p["BaselineSummarySha256"] and
        sha(baseline/"ADAPTIVE_NATIVE-annual-authority-summary.json")==p["BaselineAuthoritySha256"],"CAUSAL_CONTINUITY_BASELINE_READBACK")
    old=read(baseline/"summary.json");oa=read(baseline/"ADAPTIVE_NATIVE-annual-authority-summary.json")
    def metrics(x,y):
        book=x["Books"][0];money=x["Money"][0]
        return dict(GrossEur=money["ModelClosedGrossEur"],NetEur=book["ModelClosedNetEur"],
            CostEur=money["ModelClosedGrossEur"]-book["ModelClosedNetEur"],CompleteEpisodes=book["CompleteEpisodes"],
            SampledDrawdown=book["MaximumSampledDrawdown"],AdmissionAuthorityClocks=sum(w["AdmissionAuthorityClocks"] for w in y["Weeks"]),
            UniqueCharges=y["UniqueCharges"],UnsettledCharges=y["UnsettledCharges"],
            ReconstructedPeakReceipts=y["ReconstructedPeakReceipts"],PeakAuthorityAtEnd=y["PeakAuthorityAtEnd"],
            UnresolvedPeakRecoveryGaps=y["UnresolvedPeakRecoveryGaps"],
            SampledMarginHours=money["SampledHeldPendingMarginHours"],UnknownMarginDurationMs=money["UnknownMarginDurationMs"],
            LastAdmissionAuthorityAt=y["LastAdmissionAuthorityAt"],QualifiedNetEur=book["QualifiedPortfolioNetEur"])
    before,after=metrics(old,oa),metrics(s,a)
    peer=read(OUT/"annual-informational-peer-coverage.json")
    selected=read(OUT/"annual-selected-source-census.json")
    consumed=read(OUT/"annual-source-consumption.json")
    closed=read(OUT/"annual-closed-by-selected-source.json")
    funding_support=read(OUT/"annual-prospective-charge-support.json")
    need(peer["Issued"]==63106==sum(x["Issued"] for x in selected) and
        peer["Supported"]+peer["UnknownClass"]+peer["MissingAlignedSupport"]==peer["Issued"] and
        peer["ClassSourceSha256"]==p["CapturedClassSourceSha256"] and not peer["ExecutionAuthorityFromPeers"] and
        sum(x["CompleteEpisodes"] for x in closed)==s["Books"][0]["CompleteEpisodes"] and
        all(x["Source"]!="NO_EXACT_SELECTED_ORIGIN" for x in consumed),"ACTUAL_SHARED_CONSUMER_IDENTITIES")
    name=p["SharedInformationalPeerSource"]
    peer_consumption=dict(SupportedOrigins=peer["Supported"],NonzeroOrigins=peer["Nonzero"],
        SelectedOrigins=sum(x["Issued"] for x in selected if x["Source"]==name),
        Requests=sum(x["Count"] for x in consumed if x["Source"]==name and x["Action"]=="REQUEST_OPEN"),
        Fills=sum(x["Count"] for x in consumed if x["Source"]==name and x["Action"]=="OPEN_FILL"),
        ClosedEconomics=[x for x in closed if x["Source"]==name],MarginalContributionCertified=False)
    write(OUT/"monetary-continuity-distinction.json",dict(OriginalBookReadOnly=True,
        OriginalUnsettledCharges=oa["UnsettledCharges"],OriginalUnresolvedPeakRecoveryGaps=oa["UnresolvedPeakRecoveryGaps"],
        OriginalCumulativeAuthorityRestored=False,ProspectiveSupportCensus=funding_support,
        AlternativeUniqueCharges=a["UniqueCharges"],AlternativeUnsettledCharges=a["UnsettledCharges"],
        AlternativeActualReconstructedPeakReceipts=a["ReconstructedPeakReceipts"],
        AlternativePeakAuthorityAtEnd=a["PeakAuthorityAtEnd"],
        NoUnknownChargeIsNotRecovery=True,CapitalReset=False,Orders=0))
    write(OUT/"common-book-comparison.json",dict(Baseline=before,Successor=after,
        DeltaClosedGrossEur=after["GrossEur"]-before["GrossEur"],DeltaClosedNetEur=after["NetEur"]-before["NetEur"],
        DeltaAdmissionAuthorityClocks=after["AdmissionAuthorityClocks"]-before["AdmissionAuthorityClocks"],
        SharedInformationalPeerConsumption=peer_consumption,OriginalCumulativeAuthorityRestored=False,
        SameAnnualSource=True,DistinctContinuousBooks=True,CapitalSummed=False,ExposedDevelopment=True,
        ComponentEffectsSeparatelyIdentified=False,HistoricalTariffCertified=False,AnnualQualification=False,Orders=0))
    print("CAUSAL_CONTINUITY_COMMON_BOOK",after,flush=True)
def seal(work):
    shared.REG=REG;shared.OUT=OUT;shared.STUDY=STUDY;shared.seal(work)
if __name__=="__main__":
    parser=argparse.ArgumentParser();parser.add_argument("stage",choices=["check","prepare","evaluate","seal"]);parser.add_argument("--work",type=Path);args=parser.parse_args()
    if args.stage=="check":check()
    elif args.stage=="prepare":prepare(args.work)
    elif args.stage=="evaluate":evaluate(args.work)
    else:seal(args.work)
