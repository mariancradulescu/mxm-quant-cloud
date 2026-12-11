"""New direct distribution regression over conserved monetary target labels."""
import argparse,os,subprocess
from pathlib import Path
from . import owner_direct_action_regime as previous
from .decode import need
from .merge_eur_scenarios import read
from .verified_research_cache import sha
REG=Path("ops/pooled-geometry-distribution-20261211.json")
OUT=Path("evidence/pooled-geometry-distribution")
def check():
    p=read(REG);q=previous.check()
    need(p=={"Study":"OWNER_POOLED_GEOMETRY_DISTRIBUTION_1","OriginalRun":48258241982,"OriginalArtifact":16263578923,"OriginalZipSha256":"954d43d335a4c5e50ba4ab756c73d7761933d7858fdec6742072621cf88a85ec","OriginalRevision":"aeb389c3ec02444eb4b264fb65492d91efebe058","Sources":["CURRENT_EXPOSED","EARLIER_13W_EXPOSED"],"Cost":2,"ExpectedForecasts":65979,"ExpectedPhysicalOffers":42545,"MinimumRows":24,"MinimumDays":5,"RidgePenalty":1,"CdfThresholdEur":[-20,-10,-5,-2,-1,0,1,2,5,10,20],"Pooling":"SYMBOL_SIDE_UNITS_HORIZON_EXECUTION_COST_SOURCE","Features":"CONTINUOUS_RISK_TARGET_RELATIVE_SCALE_TIME_INTERACTION","DayWeight":"EQUAL_MATURITY_DAY_AND_ORIGIN","Comparison":"POOL_PRIOR_RIDGE_FROZEN_ZERO","OriginalPoliciesReplayed":0,"OriginalLabelsRegenerated":0,"SourceBrokerRequests":0,"Orders":0,"CloudActivated":False,"PortfolioEvaluated":False,"IndependentConfirmation":False},"PGD_REGISTRATION")
    need(all(p[k]==q[k] for k in ("OriginalRun","OriginalArtifact","OriginalZipSha256","OriginalRevision","Sources","Cost","MinimumRows","MinimumDays")),"PGD_ORIGINAL_BINDING")
    return p
def prepare(work):
    check();previous.prepare(work)
def evaluate(work):
    p=check();root=work/"original";receipt=read(work/"receipt.json")
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_CLI_PASSWORD")),"PGD_CREDENTIAL_FREE")
    need(receipt["SummarySha256"]==sha(root/"summary.json") and receipt["RegistrationSha256"]==sha(previous.REG),"PGD_RECEIPT")
    OUT.mkdir(parents=True,exist_ok=False)
    subprocess.run(["dotnet",str(previous.HOST),"--pooled-geometry-distribution",str(root),str(OUT/"summary.json")],check=True)
    s=read(OUT/"summary.json")
    need(s["Study"]==p["Study"] and s["OriginalForecasts"]==p["ExpectedForecasts"] and s["UniquePhysicalOffers"]==p["ExpectedPhysicalOffers"] and
        s["SameSupport"] and s["ExactGeometryIdentityPreserved"] and s["OriginalPoliciesReplayed"]==s["OriginalLabelsRegenerated"]==
        s["SourceBrokerRequests"]==s["Orders"]==0 and not s["PortfolioEvaluated"] and not s["CloudActivated"] and not s["IndependentConfirmation"],"PGD_RESULT_SCOPE")
    (OUT/"registration.json").write_bytes(REG.read_bytes());(OUT/"receipt.json").write_bytes((work/"receipt.json").read_bytes())
    for r in s["Reports"]:print("PGD_COVERAGE",r["Source"],r["Coverage"],flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args();check()
    if v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
