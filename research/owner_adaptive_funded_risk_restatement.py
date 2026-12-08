"""Targeted valuation restatement, not portfolio replay or qualification."""
import argparse,os,subprocess
from pathlib import Path
from . import owner_native_adaptive_funded_remaining_labels as prior
from .merge_eur_scenarios import read
from .verified_research_cache import sha
from .decode import need
REG=Path("ops/adaptive-funded-risk-restatement-20261208.json")
OUT=Path("evidence/adaptive-funded-risk-restatement")
EXPECTED={"Study":"OWNER_ADAPTIVE_FUNDED_EQUITY_RESERVE_RESTATEMENT_1","OriginalRun":48059905589,"OriginalArtifact":16168022150,"OriginalRevision":"1b15c61045d54656821fd8f8b1a9bf2f61329d9d","OriginalZipSha256":"6707be8f1f7cb28502c16bebe29b9984c33494ac0c376c378c0f8c15730f1120","OriginalPoliciesReplayed":0,"OriginalPredictorsRefitted":0,"Orders":0,"SourceBrokerRequests":0,"CloudActivated":False,"IndependentConfirmation":False}
def check():
    prior.check()
    need(read(REG)==EXPECTED,"ADAPTIVE_RISK_REGISTERED_SCOPE")
def evaluate(work):
    check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_OAUTH_PAIR_V1")),"ADAPTIVE_RISK_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"provenance.json").write_bytes((work/"remaining-provenance.json").read_bytes())
    subprocess.run(["dotnet",str(Path("research/FundingEquitySource/bin/Release/net10.0/Mxm.Replay.dll").resolve()),"--adaptive-risk-restatement",str(work/"remaining-manifest.json"),str(OUT)],check=True)
    d=read(OUT/"summary.json")
    need(d["Study"]==EXPECTED["Study"] and d["ManifestSha256"]==sha(work/"remaining-manifest.json") and len(d["Reports"])==4 and
         d["OriginalKnownEquityChanged"]==d["OriginalPoliciesReplayed"]==d["OriginalPredictorsRefitted"]==d["Orders"]==d["SourceBrokerRequests"]==0 and
         not d["CloudActivated"] and not d["GlobalDrawdownCertified"],"ADAPTIVE_RISK_RESULT_SCOPE")
    for row in d["Reports"]:print("ADAPTIVE_RISK_RESULT",row,flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    check()
    if v.stage=="prepare":prior.prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
