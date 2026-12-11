"""New source-bound peak authority on exactly matched conserved #1058 forecasts."""
import argparse,os,subprocess
from pathlib import Path
from . import owner_native_context_pool_capital as parent
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need

REG=Path("ops/native-context-peak-bound-20261211.json")
OUT=Path("evidence/native-context-peak-bound")
STUDY="OWNER_NATIVE_CONTEXT_PEAK_BOUND_CAPITAL_1"

def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["ParentStudy"]==parent.STUDY and p["Policies"]==parent.POLICIES and
        p["Costs"]==[0,2] and p["CapitalPerAlternativeEur"]==300 and p["ExpectedMatchedScores"]==[21456,41290] and
        p["OriginalResult"]["Id"]==16501091206 and p["CauseEvidence"]["Artifact"]==16502864594 and
        p["ExecutableFreshnessMs"]==30000 and p["ContinuousConditionalPeakUpperRequired"] and
        p["OriginalPoliciesReplayed"]==p["OriginalLabelsRegenerated"]==p["OriginalPredictorsRefitted"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        not any(p[k] for k in ("CapitalReset","PeakReset","MissingHistoryCleared","RefreshConsumed","CloudActivated","IndependentConfirmation","ContinuousDrawdownCertified","OperationalQualification")),
        "CONTEXT_PEAK_REGISTRATION")
    return p

def prepare(work):
    p=check();parent.prepare(work)
    a=p["OriginalResult"];original=work/"original-context-result"
    verified_download(a["Id"],a["Run"],a["Sha256"],original)
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=original,stdout=subprocess.DEVNULL,check=True)
    s=read(original/"summary.json")
    need(s["Study"]==parent.STUDY and s["ManifestSha256"]==a["ManifestSha256"] and
        [x["Source"] for x in s["Sources"]]==p["Sources"] and
        [x["Forecasts"] for x in s["Sources"]]==p["ExpectedMatchedScores"],"CONTEXT_PEAK_ORIGINAL_BINDING")
    m=read(work/"context-manifest.json");m.update(Study=STUDY,ContextComparisonDirectory=str(original.resolve()))
    write(work/"peak-manifest.json",m)
    write(work/"peak-binding.json",dict(RegistrationSha256=sha(REG),ManifestSha256=sha(work/"peak-manifest.json"),
        OriginalResult=a,OriginalSummarySha256=sha(original/"summary.json"),
        ParentReadbackSha256=sha(work/"context-receipt.json")))

def evaluate(work):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_CLI_PASSWORD")),"CONTEXT_PEAK_CREDENTIAL_FREE")
    b=read(work/"peak-binding.json")
    need(b["RegistrationSha256"]==sha(REG) and b["ManifestSha256"]==sha(work/"peak-manifest.json"),"CONTEXT_PEAK_BINDING")
    OUT.mkdir(parents=True,exist_ok=False)
    for name,file in (("registration.json",REG),("binding.json",work/"peak-binding.json"),
                      ("source-provenance.json",work/"action-provenance.json")):
        (OUT/name).write_bytes(file.read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),
        "--pooled-action-capital",str(work/"peak-manifest.json"),str(OUT)],check=True)
    s=read(OUT/"summary.json")
    need(s["Study"]==STUDY and s["ManifestSha256"]==b["ManifestSha256"] and s["ConditionalObservedPeakBoundEnabled"] and
        [x["Source"] for x in s["Sources"]]==p["Sources"] and
        [x["FrozenContextScoresMatched"] for x in s["Sources"]]==p["ExpectedMatchedScores"] and
        all(x["FrozenContextForecastsExact"] and x["ConditionalObservedPeakBoundEnabled"] for x in s["Sources"]) and
        s["OriginalPoliciesReplayed"]==s["OriginalLabelsRegenerated"]==s["OriginalPredictorsRefitted"]==s["SourceBrokerRequests"]==s["Orders"]==0 and
        not s["CloudActivated"] and not s["ContinuousDrawdownCertified"],"CONTEXT_PEAK_RESULT_SCOPE")

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path)
    v=a.parse_args();check()
    if v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
