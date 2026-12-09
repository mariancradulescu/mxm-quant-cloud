"""Evaluate only the new corrected native selection on conserved annual H1 source."""
import argparse,os,subprocess
from pathlib import Path
from . import owner_annual_h1_adaptive_prediction as original
from .decode import need
from .merge_eur_scenarios import read
from .verified_research_cache import sha
REG=Path("ops/native-partial-compatible-history-20261209.json")
OUT=Path("evidence/native-partial-compatible-history")
EXPECTED={"Study":"OWNER_NATIVE_PARTIAL_COMPATIBLE_HISTORY_2","SourceRun":46529725758,"SourceArtifact":15431236247,"SourcePlainSha256":"e88f0ea330db424c3d4d40ce1237f758eb622a5e1dbc43475ae92b922f2845d9","Bars":78605,"Symbols":13,"Window":72,"Masks":[0,3],"Horizons":[1,2],"Targets":["Endpoint","Favorable","Adverse","ObservedBarExtremaOrder"],"Exposure":"EXPOSED_OR_UNRESOLVED_DEVELOPMENT","OriginalPoliciesReplayed":0,"OriginalAdaptiveForecastsRefitted":0,"SourceBrokerRequests":0,"Orders":0,"CloudActivated":False,"PortfolioEvaluated":False,"IndependentConfirmation":False}
def check():
    p=read(REG);a=original.check()
    need(p==EXPECTED and p["SourceRun"]==a["OriginalRun"] and p["SourceArtifact"]==a["OriginalArtifact"] and p["SourcePlainSha256"]==a["OriginalPlainSha256"] and p["Bars"]==a["ExpectedBars"],"COMPATIBLE_REGISTRATION")
    return p
def prepare(work):
    check();original.prepare(work)
def evaluate(work):
    p=check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1")),"COMPATIBLE_CREDENTIAL_FREE")
    need(sha(work/"source.json")==read(work/"provenance.json")["DerivedSourceSha256"],"COMPATIBLE_SOURCE_HASH")
    OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"provenance.json").write_bytes((work/"provenance.json").read_bytes())
    subprocess.run(["dotnet","research/NativeCompatibleHistory/bin/Release/net10.0/Mxm.Replay.dll",str(work/"source.json"),str(OUT)],check=True)
    s=read(OUT/"summary.json")
    need(s["Study"]==p["Study"] and s["SourceSha256"]==p["SourcePlainSha256"] and s["Bars"]==p["Bars"] and
        s["OriginalPoliciesReplayed"]==s["SourceBrokerRequests"]==s["Orders"]==0 and not s["PortfolioEvaluated"] and not s["CloudActivated"],"COMPATIBLE_RESULT")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    check()
    if v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
