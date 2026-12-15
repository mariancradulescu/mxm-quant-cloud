"""One exact source preparation; two distinct native causal economic mechanisms.
Prior observation is not re-executed. Alternatives each use one unreset book.
"""
import argparse,os,subprocess
from pathlib import Path
from . import owner_annual_independent_observation as observer
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .custody_new import derive_recipient
from .decode import need
REG=Path("ops/annual-capital-and-observation-successor-20261215.json")
OUT=Path("evidence/annual-capital-and-observation-successor")
STUDY="OWNER_ANNUAL_CAPITAL_AND_OBSERVATION_SUCCESSOR_1"
def check():
    p=read(REG);old,_,_=observer.check()
    need(p=={"Study":"OWNER_ANNUAL_CAPITAL_AND_OBSERVATION_SUCCESSOR_1","PriorObserverRun":49548384601,"PriorObserverCommit":"995f3f236d52da9dbb957354b55381a587bdcdd7","PriorInputSha256":"3f092874c33d972722ac62ebb3a2f7eb87e45f3b51bbcf767bcc15645181a1ac","PriorProtocolSha256":"04c2b933092e7759823e6c5bbb1bfc823d0fa61936851c26130a18f72141ca47","PriorReceiptSha256":"da83f40963538427084088a491b7e75bf96e10bc3276034fe65085f31cc5956a","PriorPlainSha256":"094058c061faf94a891559d038c0315656d0197f86a7e7f2286bee3404836fb7","ObservationFrom":1733616000000,"ObservationUntil":1734220800000,"AllocationFrom":1728864000000,"AllocationUntil":1729468800000,"SearchWidth":32,"MinimumMatureOrigins":24,"MinimumMatureDays":5,"InitialCapitalEur":300,"OriginalPoliciesReplayed":0,"OriginalForecastsRefitted":0,"NewBrokerRequests":0,"Orders":0,"CloudActivated":False,"AnnualQualification":False} and
        p["ObservationFrom"]==old["Until"] and p["ObservationUntil"]-p["ObservationFrom"]==7*86400000 and
        p["AllocationUntil"]-p["AllocationFrom"]==7*86400000,"CAPITAL_OBSERVATION_SUCCESSOR_SCOPE")
    return p
def prepare(work):
    p=check();observer.OUT=OUT;observer.prepare(work,p,REG)
def evaluate(work):
    p=check();root=work/"model-input";m=read(root/"manifest.json");b=read(OUT/"input-binding.json")
    need(m["RegistrationSha256"]==sha(REG) and sha(root/"manifest.json")==b["ManifestSha256"] and
        m["Files"]==b["Files"] and all(sha(root/n)==h for n,h in m["Files"].items()) and
        not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN")),
        "CAPITAL_OBSERVATION_OFFLINE_BINDING")
    dll="research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll"
    target=OUT/"observation";target.mkdir()
    subprocess.run(["dotnet",dll,"--annual-independent-observation",str(work),str(target)],check=True)
    s=read(target/"observation-result.json");a=read(target/"availability-receipt.json");rows=read(root/"observation-private.json")
    need(s["From"]==p["ObservationFrom"] and s["Until"]==p["ObservationUntil"] and s["Scheduled"]==168 and
        s["Matured"]==len(rows)==s["Positive"]+s["Negative"]+s["Zero"] and a["SeedMatured"]==2 and
        s["Orders"]==0 and not s["PortfolioEvaluated"] and not s["ObserverFundsTransferred"] and
        all(x["ReservePreserved"] for x in read(target/"gap-classification.json")),"CAPITAL_OBSERVATION_NEW_RESULT")
    authority=read(target/"gap-authority.json");need(authority["OriginalEnvelopeExact"] and authority["ReserveUnchanged"] and
        len(authority["Rows"])==26 and (root/"gap-authority-private.json").is_file() and authority["Orders"]==0 and
        not authority["HistoricalSessionContinuityCertified"],"CAPITAL_OBSERVATION_GAP_WITNESS")
    print("AVAILABILITY_OBSERVATION",a["AvailableClocks"],a["CandidateAttempts"],s["Issued"],s["Matured"],sum(x["ObservedRepriced"] for x in s["Probes"]),flush=True)
    # Separately matched exposed allocation comparison, no observer feed,
    # no change to forecasts, stops, funding, risk or fill between arms.
    fm=dict(m,Until=p["AllocationUntil"],SegmentFrom=p["AllocationFrom"],NativeAnnualJointOpening=True,
        IndependentCycleObservation=False,AvailabilityAwareObservation=False,ObservationStart=None,SeparateQuoteGapGeometry=False)
    write(root/"manifest.json",fm)
    write(OUT/"allocation-binding.json",dict(ManifestSha256=sha(root/"manifest.json"),CommonInputFiles=fm["Files"],
        ObserverFeedConsumed=False,OriginalPoliciesReplayed=0,Orders=0))
    target=OUT/"allocation";target.mkdir()
    subprocess.run(["dotnet",dll,"--annual-capital-frontier",str(work),str(target)],check=True)
    c=read(target/"summary.json")
    need(c["From"]==p["AllocationFrom"] and c["Until"]==p["AllocationUntil"] and
        [x["Name"] for x in c["Books"]]==["GREEDY_CORRECTED_MARGIN","JOINT_RESOURCE_FRONTIER"] and
        c["InitialCapitalEurPerAlternative"]==300 and c["Orders"]==c["CapitalResets"]==0 and
        not c["AlternativeProfitsSummed"] and not c["AnnualQualification"],"CAPITAL_FRONTIER_NATIVE_RESULT")
    print("CAPITAL_FRONTIER_RESULT",c["Capital"],flush=True)
    write(OUT/"summary.json",dict(Study=STUDY,Observation=s,Allocation=c,IndependentEffects=True,AnnualQualification=False,Orders=0))
def seal(work):
    root=work/"model-input";paths=[]
    if (root/"observation-private.json").is_file():paths.append((root/"observation-private.json","observation-private.json"))
    if (root/"gap-authority-private.json").is_file():paths.append((root/"gap-authority-private.json","gap-authority-private.json"))
    if (root/"protected").is_dir():
        paths.extend((f,"allocation/"+f.name) for f in sorted((root/"protected").glob("*.json")))
    if not paths:return
    key=observer.installed_key();public,_=derive_recipient(key)
    seal_files(paths,OUT/"protected-cipher",public,os.environ["GITHUB_RUN_ID"],STUDY,
        sha(OUT/"input-binding.json"),complete=(OUT/"summary.json").is_file(),protocol_sha=sha(REG))
    write(OUT/"private-preservation.json",dict(Protected=True,ReceiptSha256=sha(OUT/"protected-cipher/checkpoint-receipt.json"),Orders=0))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","seal"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    else:seal(v.work)
