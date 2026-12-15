"""New chronological common-book comparison: grid effect, then paired objective effect.
No previous allocation week replay, source refit, or historical broker qualification.
"""
import argparse,os,subprocess
from pathlib import Path
from . import owner_annual_independent_observation as observer
from . import owner_annual_capital_and_observation_successor as prior
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .custody_new import derive_recipient
from .decode import need
REG=Path("ops/annual-marginal-volume-frontier-20261215.json")
OUT=Path("evidence/annual-marginal-volume-frontier")
STUDY="OWNER_ANNUAL_MARGINAL_VOLUME_FRONTIER_1"
EXPECTED={"Study":"OWNER_ANNUAL_MARGINAL_VOLUME_FRONTIER_1","From":1729468800000,"Until":1730073600000,"PriorAllocationEvidence":"c37de4dbfbeaf0d72e45a683b07eac2999995ece","PriorAllocationRun":49562629552,"InitialCapitalEurPerAlternative":300,"VolumeEvaluationBudget":64,"MinimumCommonOrigins":24,"MinimumCommonDays":5,"Alternatives":["SAMPLED_VOLUME_FRONTIER","EXPANDED_VOLUME_FRONTIER","PAIRED_MARGINAL_FRONTIER"],"CapitalResets":0,"OriginalPoliciesReplayed":0,"OriginalForecastsRefitted":0,"SourceBrokerRequests":0,"Orders":0,"CloudActivated":False,"AnnualQualification":False}
def check():
    p=read(REG);old=prior.check()
    need(p==EXPECTED and p["From"]==old["AllocationUntil"] and p["Until"]-p["From"]==7*86400000,"MARGINAL_STUDY_SCOPE")
    return p,old
def prepare(work):
    p,old=check();observer.OUT=OUT
    observer.prepare(work,old,REG)
    root=work/"model-input";m=read(root/"manifest.json");b=read(OUT/"input-binding.json")
    need(m["RegistrationSha256"]==sha(REG) and b["Files"]==m["Files"] and sha(root/"manifest.json")==b["ManifestSha256"],"MARGINAL_SOURCE_BINDING")
    m.update(Until=p["Until"],SegmentFrom=p["From"],NativeAnnualJointOpening=True,IndependentCycleObservation=False,
        AvailabilityAwareObservation=False,ObservationStart=None,SeparateQuoteGapGeometry=False)
    write(root/"manifest.json",m)
    write(OUT/"allocation-binding.json",dict(ManifestSha256=sha(root/"manifest.json"),CommonInputFiles=m["Files"],
        ObserverFeedConsumed=False,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0))
def evaluate(work):
    p,_=check();root=work/"model-input";m=read(root/"manifest.json");b=read(OUT/"allocation-binding.json")
    need(m["RegistrationSha256"]==sha(REG) and sha(root/"manifest.json")==b["ManifestSha256"] and
        m["Files"]==b["CommonInputFiles"] and all(sha(root/n)==v for n,v in m["Files"].items()) and
        not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN")),"MARGINAL_OFFLINE_INPUT")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll","--annual-marginal-volume-frontier",str(work),str(OUT)],check=True)
    s=read(OUT/"summary.json")
    need(s["Study"]==STUDY and s["From"]==p["From"] and s["Until"]==p["Until"] and
        [x["Name"] for x in s["Books"]]==p["Alternatives"] and s["InitialCapitalEurPerAlternative"]==300 and
        s["CapitalResets"]==s["Orders"]==s["SourceBrokerRequests"]==0 and not s["AlternativeProfitsSummed"] and not s["AnnualQualification"],"MARGINAL_NATIVE_RESULT")
    rows=[]
    for arm in p["Alternatives"]:
        idx=read(OUT/(arm+"-admissions-index.json"))
        admissions=[]
        for x in idx:
            file=OUT/x["File"];need(sha(file)==x["Sha256"],"MARGINAL_ADMISSION_HASH")
            batch=read(file);need(len(batch)==x["Rows"],"MARGINAL_ADMISSION_COUNT");admissions.extend(batch)
        grid=[x for x in admissions if x.get("Decision")=="MARGINAL_LEGAL_GRID_CENSUS"]
        pairs=[x for x in admissions if x.get("Decision")=="PAIRED_MARGINAL_VOLUME"]
        common=[x for x in admissions if x.get("Decision")=="PAIRED_COMMON_FRONTIER_OBJECTIVE"]
        need(all(0<x["CandidateCount"]<=x["LegalGridCount"] and x["LegacyCandidates"]<=x["CandidateCount"]<=64 for x in grid),"MARGINAL_GRID_SCOPE")
        rows.append(dict(Name=arm,GridRequests=len(grid),LegalGridPoints=sum(x["LegalGridCount"] for x in grid),
            CandidatePoints=sum(x["CandidateCount"] for x in grid),LegacyPoints=sum(x["LegacyCandidates"] for x in grid),
            FullGridRequests=sum(x["CompleteGrid"] for x in grid),PairedComparisons=len(pairs),
            PairedPositive=sum(x["Comparison"] is not None and x["Comparison"]["Positive"] for x in pairs),
            JointCommonComparisons=len(common),JointCommonSupported=sum(x["Comparison"] is not None for x in common),
            JointCommonDecisionChanges=sum(x["ActualUse"]!=x["PriorAdditiveUse"] for x in common)))
    write(OUT/"marginal-result.json",dict(Arms=rows,SearchAndObjectiveAblated=True,QualifiedPortfolioNetEur=None,
        ActualJointTailCertified=False,ContinuousResourceTimeCertified=False,AnnualQualification=False,Orders=0))
def seal(work):
    root=work/"model-input";paths=[]
    if (root/"protected").is_dir():
        paths.extend((f,f.name) for f in sorted((root/"protected").glob("*.json")))
    if not paths:return
    public,_=derive_recipient(observer.installed_key())
    seal_files(paths,OUT/"protected-cipher",public,os.environ["GITHUB_RUN_ID"],STUDY,
        sha(OUT/"allocation-binding.json"),complete=(OUT/"marginal-result.json").is_file(),protocol_sha=sha(REG))
    write(OUT/"private-preservation.json",dict(Protected=True,ReceiptSha256=sha(OUT/"protected-cipher/checkpoint-receipt.json"),Orders=0))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","seal"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    else:seal(v.work)
