"""Read conserved dynamic forecasts for distribution attribution only."""
import argparse,os,subprocess
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from . import owner_management_forecast_events as prior
from . import owner_frozen_risk_equity_stage_readback as original
REG=Path("ops/management-distribution-attribution-20261207.json")
OUT=Path("evidence/management-distribution-attribution")
STUDY="OWNER_MANAGEMENT_DISTRIBUTION_ATTRIBUTION_1"
def check():
    p=read(REG)
    q=prior.check()
    need(p["Study"]==STUDY and p["PriorRun"]==q["PriorRun"] and p["SourceSha256"]==q["SourceSha256"] and p["ProtocolSha256"]==q["ProtocolSha256"] and p["Modes"]==["ORIGINAL_IN_SAMPLE_EUR","PREQUENTIAL_CENTERED_EUR","PREQUENTIAL_CENTERED_RISK"] and p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==p["Orders"]==0 and not p["CloudActivated"] and not p["IndependentConfirmation"],"DIST_REGISTRATION")
    return p,q
def evaluate(work,cost,book,dll):
    p,q=check()
    pin=next(x for x in q["Pins"] if (x["Cost"],x["Book"])==(cost,book))
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"DIST_NO_CREDENTIALS")
    need(sha(work/"prior.json")==pin["WitnessSha256"],"DIST_INPUT_SHA")
    dest=work/"distribution.json"
    subprocess.run(["dotnet",str(dll),"--distribution-witness",str(work/"prior.json"),original.BOOKS[book],str(dest)],check=True)
    d=read(dest)
    need(d["Id"]==original.BOOKS[book] and d["CausalMarks"]==pin["CausalMarks"] and d["OriginalForecasts"]==d["OriginalDistributionComparisons"] and d["MatchedQueries"]+d["Unsupported"]==d["OriginalForecasts"] and d["MeanUnchanged"] and d["PolicyUnchanged"] and d["OriginalPoliciesReplayed"]==d["SourceBrokerRequests"]==d["Orders"]==0 and not d["CloudActivated"] and not d["IndependentConfirmation"] and not d["PortfolioEconomicEffectCertified"],"DIST_RESULT_BINDING")
    OUT.mkdir(parents=True,exist_ok=True)
    d.update(Study=STUDY,Cost=cost,Book=book,Binding=pin,Registration=p)
    write(OUT/"summary.json",d)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","evaluate"]);a.add_argument("--work",type=Path);a.add_argument("--cost",type=int,choices=[0,2]);a.add_argument("--book",type=int,choices=[0,1]);a.add_argument("--dll",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    else:evaluate(v.work,v.cost,v.book,v.dll)
