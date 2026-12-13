"""Read-only monetary restatement of preserved finalized clocks, no market restore."""
import argparse,subprocess
from pathlib import Path
from . import owner_annual_complete_monetary_readback as accepted
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
REG=Path("ops/conditional-funding-risk-restatement-20261213.json")
OUT=Path("evidence/conditional-funding-risk-restatement")
def prepare(work):
    p=read(REG);need(p["OriginalClocks"]==539593 and p["SourceTicksRestored"]==p["Orders"]==0 and
        not p["ContinuousRiskAuthorityRestored"],"RISK_RESTATEMENT_SCOPE")
    work.mkdir(parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    original=accepted.restore_git(p["OriginalCommit"],"evidence/complete-cycle-joint-capital/",work/"original",
        "DURABLE_SHA256SUMS",required_prefixes=tuple(b+"-finalized-clocks-" for b in p["Books"]))
    funding=accepted.restore_git(p["FundingSourceCommit"],"evidence/authentic-funding-source-recovery/",work/"funding",
        "SHA256SUMS",required_prefixes=("conditional-charge-restatement.json","conditional-book-restatement.json","summary.json"))
    need(read(work/"funding/summary.json")["ConditionalReferenceCharges"]==8 and
        not read(work/"funding/summary.json")["HistoricalContractResolved"],"RISK_CONDITIONAL_FUNDING_SOURCE")
    write(OUT/"input-binding.json",dict(OriginalVerifiedMembers=original,FundingVerifiedMembers=funding,
        RegistrationSha256=sha(REG),OriginalCommit=p["OriginalCommit"],FundingSourceCommit=p["FundingSourceCommit"],
        NoMarketSourceRestoration=True,NoOriginalStrategyReplay=True))
def evaluate(work):
    subprocess.run(["dotnet","research/CompleteCycleLearningReadback/bin/Release/net10.0/CompleteCycleLearningReadback.dll",
        "--funding-risk-restatement",str(work),str(OUT)],check=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
