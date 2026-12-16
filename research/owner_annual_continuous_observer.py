"""Offline continuous-observation successor using conserved annual operands.
This adapter is a distinct research entry point. It has no execution scheduler.
"""
import argparse, os, subprocess
from pathlib import Path
from . import owner_annual_h2_observer_renewal as original
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need

REG=Path("ops/annual-continuous-observer-20261216.json")
OUT=Path("evidence/annual-continuous-observer")
STUDY="OWNER_ANNUAL_CONTINUOUS_OBSERVER_COMMON_BOOK_1"

def check():
    expected=dict(original.check(),Study=STUDY,OriginalResultRun=49775492110,
        OriginalResultReadbackBlob="6476421e2b57f6714ee5a185b33430ce1011b1ce",
        ContinuousObservation=True,ObserverFundsTransferred=False,ObserverProfitIncluded=False)
    need(read(REG)==expected,"CONTINUOUS_OBSERVER_REGISTRATION")
    return expected

def prepare(work):
    # Reuse the existing restoration routine without executing its old evaluator.
    p=check()
    original.OUT=OUT
    original.prepare(work)
    binding=read(OUT/"renewal-binding.json")
    root=work/"model-input"
    manifest=read(root/"manifest.json")
    need(binding["RegistrationSha256"]==sha(original.REG) and
        manifest["ExecutionStudy"]==original.STUDY,"CONTINUOUS_ORIGINAL_RESTORATION_IDENTITY")
    (OUT/"registration.json").rename(OUT/"prior-observer-registration.json")
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    manifest["ExecutionStudy"]=STUDY
    write(root/"manifest.json",manifest)
    binding.update(RegistrationSha256=sha(REG),ManifestSha256=sha(root/"manifest.json"))
    write(OUT/"renewal-binding.json",binding)

def evaluate(work):
    # This offline entry accepts only its exact bound files, never collects data.
    p=check()
    root=work/"model-input"
    binding=read(OUT/"renewal-binding.json")
    manifest=read(root/"manifest.json")
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM",
        "R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")) and
        manifest["From"]==p["From"] and manifest["Until"]==p["Until"] and
        manifest["ExecutionStudy"]==STUDY and sha(REG)==binding["RegistrationSha256"] and
        manifest["Files"]==binding["OriginalFiles"] and
        sha(root/"manifest.json")==binding["ManifestSha256"] and
        sha(OUT/"input-binding.json")==binding["OriginalInputSha256"]==original.prior.base.recovery_check()["FailedInputSha256"] and
        all(sha(root/n)==h for n,h in {**binding["OriginalFiles"],**binding["AdditionalFiles"]}.items()) and
        all(sha(work/"restored-native"/n)==h for n,h in original.shared.FILES.items()) and
        all(sha(work/"failed-annual-forecasts"/n)==h for n,h in binding["ReusedForecastFiles"].items()),
        "CONTINUOUS_OBSERVER_EXACT_INPUT_BINDING")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll",
                    "--annual-continuous-observer",str(work),str(OUT)],check=True)
    s=read(OUT/"summary.json");r=read(OUT/"continuous-observer-summary.json")
    rows=read(root/"protected/continuous-observer-generated.json")
    need(s["Study"]==STUDY and len(s["Books"])==1 and s["RawTickRecords"]==p["OriginalTickRecords"] and
        s["InitialCapitalEurPerAlternative"]==300 and s["CapitalResets"]==s["Orders"]==0 and
        not s["AnnualQualification"] and r["Complete"] and r["Scheduled"]==8760 and
        r["Matured"]==len(rows) and not r["ObserverCashTransferred"] and not r["ObserverProfitIncluded"],
        "CONTINUOUS_OBSERVER_RESULT_BINDING")
    need(len({x["Id"] for x in rows})==len(rows) and all(x["MonetaryComplete"] and not x["CurrentPolicy"] and
        x["OriginAt"]<=x["OpenedAt"]<x["ClosedAt"]<=x["AvailableAt"]<p["Until"] for x in rows),
        "CONTINUOUS_OBSERVER_GENERATED_AUTHORITY")
    write(OUT/"continuous-observer-result-binding.json",dict(Study=STUDY,RegistrationSha256=sha(REG),
        SummarySha256=sha(OUT/"summary.json"),ObserverSummarySha256=sha(OUT/"continuous-observer-summary.json"),
        GeneratedSha256=sha(root/"protected/continuous-observer-generated.json"),
        Qualification=False,Orders=0,CapitalResets=0))

if __name__=="__main__":
    a=argparse.ArgumentParser()
    a.add_argument("stage",choices=["check","prepare","evaluate"])
    a.add_argument("--work",type=Path)
    v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
