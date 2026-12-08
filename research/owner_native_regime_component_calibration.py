"""New native instrument learning on immutable domain labels and score receipts."""
import argparse,os,subprocess
from pathlib import Path
from . import owner_native_combined_frozen_capital as original
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .decode import need
REG=Path("ops/native-regime-component-calibration-20261208.json")
OUT=Path("evidence/native-regime-component-calibration")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_NATIVE_REGIME_COMPONENT_CALIBRATION_1" and p["OriginalRun"]==48015758747 and p["OriginalArtifact"]==16152325331 and p["Costs"]==[0,2] and p["CapitalPerAlternativeEur"]==300 and p["OriginalPoliciesReplayed"]==p["OriginalLabelsRegenerated"]==p["OriginalPredictorsRefitted"]==p["Orders"]==p["SourceBrokerRequests"]==0 and not p["CloudActivated"],"CALIBRATION_SCOPE")
    original.check();return p
def prepare(work):
    p=check();original.prepare(work,keep_archive=True)
    m=read(work/"combined-manifest.json");m["Study"]=p["Study"]
    write(work/"calibration-manifest.json",m)
def evaluate(work):
    p=check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"CALIBRATION_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"source-provenance.json").write_bytes((work/"combined-provenance.json").read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),"--adaptive-combined-frozen",str(work/"calibration-manifest.json"),str(OUT)],check=True)
    r=read(OUT/"summary.json")
    need(r["Study"]==p["Study"] and all(s["FrozenSelectionRosterMatched"] and s["InstrumentCalibration"] and s["RegimeComponentCalibration"] and len(s["Books"]["Policies"])==4 for s in r["Sources"]) and r["OriginalPoliciesReplayed"]==r["OriginalLabelsRegenerated"]==r["OriginalPredictorsRefitted"]==r["SourceBrokerRequests"]==r["Orders"]==0 and not r["CloudActivated"],"CALIBRATION_RESULT_SCOPE")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    else:(prepare if v.stage=="prepare" else evaluate)(v.work)
