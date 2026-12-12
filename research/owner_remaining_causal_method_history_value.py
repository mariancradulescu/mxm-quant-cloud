"""Evaluate the material historical-method successor; leave V1 evidence immutable."""
import argparse,os,subprocess
from pathlib import Path
from decimal import localcontext
from . import owner_remaining_causal_method_value as parent
from . import remaining_causal_method_arithmetic as arithmetic
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
REG=Path("ops/remaining-causal-method-history-value-20261212.json")
STUDY="OWNER_REMAINING_CAUSAL_METHOD_HISTORY_VALUE_2"
OUT=Path("evidence/remaining-causal-method-history-value")
NATIVE=Path("research/RemainingDecisionHistory/bin/Release/net10.0/Mxm.Replay.dll")
def check():
    p=read(REG);base=parent.check()
    need({k:v for k,v in p.items() if k in base and k!="Study"}=={k:v for k,v in base.items() if k!="Study"} and
        p["Study"]==STUDY and p["ParentStudy"]==parent.STUDY and p["ParentRun"]=="48924507982" and
        p["ParentResultSha256"]=="1aba890f2857c094276b3ae00185a543bf87b795fbf0948ab10b32ba4966114c" and
        p["MethodPerformanceHistory"]=="PREQUENTIAL_FORECAST_AT_EACH_PHYSICAL_BANK_DECISION_STRICT_MATURE_OUTCOME" and
        p["PublicArithmeticReadbackRequired"],"DECISION_HISTORY_REGISTRATION")
    return p
def prepare(work):
    check();old=parent.NATIVE
    try:
        parent.NATIVE=NATIVE
        parent.prepare(work)
    finally:parent.NATIVE=old
    manifest=read(work/"manifest.json");manifest["Study"]=STUDY;write(work/"manifest.json",manifest)
    binding=read(work/"binding.json");binding.update(Study=STUDY,ParentRegistrationSha256=binding["RegistrationSha256"],
        RegistrationSha256=sha(REG),ManifestSha256=sha(work/"manifest.json"),MaterialChange="HISTORICAL_PREQUENTIAL_METHOD_PERFORMANCE")
    write(work/"binding.json",binding)
def evaluate(work):
    check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"DECISION_HISTORY_CREDENTIAL_FREE")
    binding=read(work/"binding.json")
    need(binding["RegistrationSha256"]==sha(REG) and binding["ManifestSha256"]==sha(work/"manifest.json") and
        binding["NativeBinarySha256"]==sha(NATIVE),"DECISION_HISTORY_BINDING")
    OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes());(OUT/"binding.json").write_bytes((work/"binding.json").read_bytes())
    status=subprocess.run(["dotnet",str(NATIVE.resolve()),str(work/"manifest.json"),str(OUT)])
    write(OUT/"study-status.json",dict(Study=STUDY,NativeComplete=status.returncode==0,ArithmeticReadbackComplete=False,
        Complete=False,ExitCode=status.returncode,CommonCapitalOpportunityPriced=False,PortfolioProfitMeasured=False,IndependentConfirmation=False))
    if status.returncode:raise SystemExit(status.returncode)
    try:
        with localcontext() as context:
            context.prec=50
            arithmetic.verify(OUT)
    except Exception as error:
        write(OUT/"arithmetic-failure.json",dict(Study=STUDY,ErrorType=type(error).__name__,NativeResultsPreserved=True))
        raise
    write(OUT/"study-status.json",dict(Study=STUDY,NativeComplete=True,ArithmeticReadbackComplete=True,Complete=True,
        ExitCode=0,CommonCapitalOpportunityPriced=False,PortfolioProfitMeasured=False,IndependentConfirmation=False))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
