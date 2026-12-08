"""One registered scenario-factor diagnostic; no artificial execution costs."""
import argparse,os,subprocess
from pathlib import Path
from . import owner_native_combined_frozen_capital as original
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .decode import need
REG=Path("ops/native-adaptive-scenario-causal-factors-20261208.json")
OUT=Path("evidence/adaptive-scenario-causal-factors")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_ADAPTIVE_SCENARIO_CAUSAL_FACTORS_1" and p["OriginalRun"]==48015758747 and p["OriginalArtifact"]==16152325331 and p["Costs"]==[0] and p["CapitalPerAlternativeEur"]==300 and p["OriginalPoliciesReplayed"]==p["OriginalLabelsRegenerated"]==p["OriginalPredictorsRefitted"]==p["Orders"]==p["SourceBrokerRequests"]==0 and not p["CloudActivated"],"FACTOR_SCOPE")
    original.check();return p
def prepare(work):
    p=check();original.prepare(work)
    m=read(work/"combined-manifest.json");m["Study"]=p["Study"]
    write(work/"factor-manifest.json",m)
def evaluate(work):
    p=check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"FACTOR_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"source-provenance.json").write_bytes((work/"combined-provenance.json").read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),"--adaptive-combined-frozen",str(work/"factor-manifest.json"),str(OUT)],check=True)
    r=read(OUT/"summary.json")
    need(r["Study"]==p["Study"] and all(s["FrozenSelectionRosterMatched"] and s["ScenarioFactorDiagnosticOnly"] and len(s["FactorReceipts"])==6 and all(b["Cost"]==0 for b in s["Books"]["Policies"]) for s in r["Sources"]) and r["OriginalPoliciesReplayed"]==r["OriginalLabelsRegenerated"]==r["OriginalPredictorsRefitted"]==r["SourceBrokerRequests"]==r["Orders"]==0 and not r["CloudActivated"],"FACTOR_RESULT_SCOPE")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    else:(prepare if v.stage=="prepare" else evaluate)(v.work)
