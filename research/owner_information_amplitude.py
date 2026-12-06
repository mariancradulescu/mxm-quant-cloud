"""Original-study moment reconstruction; no original economic or funding replay."""
import argparse,os,subprocess
from pathlib import Path
from decimal import Decimal as D
from . import owner_information_sufficiency as original
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
REG=Path("ops/information-amplitude-diagnostic-20261206.json")
OUT=Path("evidence/information-amplitude-diagnostic")
PARTIAL=Path("evidence/partial-price-compact")
DLL=Path("research/GlobalInnovation/bin/Release/net10.0/Mxm.Replay.dll").resolve()
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_INFORMATION_AMPLITUDE_DIAGNOSTIC_1" and p["SourceSha256"]==original.check()["SourceSha256"] and p["OriginalRun"]==47649301397 and p["PartialPriceRun"]==47656545066 and p["NoEconomicReplay"] and p["NoSelectionOnEvaluation"] and p["Orders"]==0 and not p["CloudActivated"],"AMPLITUDE_REGISTRATION")
    return p
def compact(work):
    p=check();verified_download(p["PartialPriceArtifact"],p["PartialPriceRun"],p["PartialPriceArchiveSha256"],work)
    source=work/"summary.json";need(sha(source)==p["PartialPriceSummarySha256"],"PARTIAL_ORIGINAL_SUMMARY_HASH")
    s=read(source);need(s["Study"]=="OWNER_PARTIAL_PRICE_COMPONENTS_1" and not s["PortfolioEvaluated"] and s["Orders"]==0,"PARTIAL_SCOPE")
    PARTIAL.mkdir(parents=True,exist_ok=True)
    daily=s.pop("Daily");s.update(OriginalSummarySha256=sha(source),OriginalArtifact=p["PartialPriceArtifact"],OriginalRun=p["PartialPriceRun"],OriginalDailyRows=len(daily),CompactDerivative=True)
    write(PARTIAL/"summary.json",s)
def prepare(work):
    p=check();original.prepare(work)
    b=read(work/"binding.json");need(b["SourceSha256"]==p["SourceSha256"] and b["PlanSha256"]==p["ProtocolSha256"],"ORIGINAL_EXACT_PLAN")
    dest=work/"original-summary.json"
    with dest.open("wb") as stream:
        subprocess.run(["gh","api","-H","Accept: application/vnd.github.raw+json",f"repos/{os.environ['GITHUB_REPOSITORY']}/contents/evidence/information-sufficiency/summary.json?ref={p['OriginalSummaryCommit']}"],stdout=stream,check=True)
    need(sha(dest)==p["OriginalSummarySha256"],"ORIGINAL_SUMMARY_SHA")
def evaluate(work):
    p=check();b=read(work/"binding.json");src=Path(b["Source"]);plan=work/"information-plan.json"
    need(sha(src)==p["SourceSha256"] and sha(plan)==p["ProtocolSha256"] and sha(work/"original-summary.json")==p["OriginalSummarySha256"],"AMPLITUDE_SOURCE_EXACT")
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"AMPLITUDE_NO_CREDENTIALS")
    OUT.mkdir(parents=True,exist_ok=True)
    subprocess.run(["dotnet",str(DLL),"--information-amplitude",str(plan),str(src),str(OUT/"summary.json")],check=True)
    result=read(OUT/"summary.json");old=read(work/"original-summary.json")
    key=lambda row:(row["Phase"],row["Horizon"],row["Model"])
    expected={key(x):x for x in old["Summaries"]};actual={key(x):x for x in result["Summaries"]}
    need(expected.keys()==actual.keys() and result["SourceSha256"]==p["SourceSha256"] and result["ProtocolSha256"]==p["ProtocolSha256"],"AMPLITUDE_MATCHED_ROSTER")
    for k,row in actual.items():
        ref=expected[k]
        need(row["Observations"]==ref["Observations"] and abs(row["Mse"]-ref["DayBalancedMse"])<D("1e-22") and abs(row["SignedPrice"]-ref["DayBalancedSignedPriceR"])<D("1e-22"),"AMPLITUDE_ORIGINAL_SCORE_MISMATCH "+str(k))
    write(OUT/"original-binding.json",dict(OriginalRun=p["OriginalRun"],OriginalSummarySha256=p["OriginalSummarySha256"],OriginalRowsMatched=len(actual),ExactPopulationAndScoresWithinDecimalTolerance=True,NoOriginalEconomicReplay=True))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","compact","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="compact":compact(v.work)
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
