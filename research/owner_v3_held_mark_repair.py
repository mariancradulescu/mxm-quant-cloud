"""Targeted repair of existing coherent V3, not another predictive variant."""
import argparse,os,subprocess
from pathlib import Path
from . import owner_v3_coherent_expert as original
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
from .verified_research_cache import sha
REG=Path("ops/v3-held-mark-repair-20261209.json")
OUT=Path("evidence/v3-held-mark-repair")
def check():
    p=read(REG);original.check()
    need(p["Study"]=="OWNER_V3_HELD_MARK_REPAIR_1" and p["OriginalRun"]==48342585682 and
        p["OriginalArtifact"]==16305211778 and len(p["Targets"])==2 and
        all(t["PriorClock"]<t["At"]<t["ProtectiveFillAt"] for t in p["Targets"]),"HELD_REPAIR_SCOPE")
    return p
def prepare(work):
    p=check();original.prepare(work)
    prior=work/"original-coherent";verified_download(p["OriginalArtifact"],p["OriginalRun"],p["OriginalZipSha256"],prior)
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=prior,stdout=subprocess.DEVNULL,check=True)
    for t in p["Targets"]:
        for cost in (0,2):
            book=read(prior/t["Source"]/f"book-V3_COHERENT_EXPERT-S{cost}.json")
            missing=[x for x in book["Curve"] if x["ConditionalEquityEur"] is None]
            need(len(missing)==1 and missing[0]["At"]==t["At"] and missing[0]["FundingKnown"] and missing[0]["Held"]==1,
                "HELD_REPAIR_ORIGINAL_GAP")
            need(any(x["At"]==t["At"] and x["Reason"]=="UNKNOWN_HELD_PROTECTION" and not x["CurrentMarkKnown"] for x in book["NativeManagementReceipts"]),"HELD_REPAIR_PROTECTIVE_WITNESS")
def evaluate(work):
    p=check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"HELD_REPAIR_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    dll=str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve())
    subprocess.run(["dotnet",dll,"--v3-held-gap-readback",str(work/"v3-manifest.json"),str(REG),str(OUT/"source-readback.json")],check=True)
    proof=read(OUT/"source-readback.json")
    need(proof["OriginalArtifact"]==p["OriginalArtifact"] and proof["OriginalZipSha256"]==p["OriginalZipSha256"] and
        proof["PolicyEvaluations"]==proof["SourceBrokerRequests"]==proof["Orders"]==0 and not proof["CloudActivated"],"HELD_REPAIR_READBACK_SCOPE")
    # No unchanged strategy rerun. If either cause remains unsupported,
    # preserve the exact reason; do not fabricate marks or clear uncertainty.
    if not proof["BothOriginalGapsRecovered"]:
        write(OUT/"result.json",dict(AuthenticSourceReadback=True,RecoveryQualified=False,
            CorrectedEvaluationExecuted=False,OriginalPolicyReplayed=False,Orders=0,CloudActivated=False))
        return
    manifest=read(work/"v3-manifest.json");manifest["RecoverHeldCoveredValuations"]=True
    target=work/"v3-held-repair-manifest.json";write(target,manifest)
    corrected=OUT/"corrected"
    subprocess.run(["dotnet",dll,"--v3-causal-expert",str(target),str(corrected)],check=True)
    summary=read(corrected/"summary.json")
    need(summary["ExactCoveredHeldValuationRepair"] and summary["ManifestSha256"]==sha(target) and
        summary["OriginalPoliciesReplayed"]==summary["OriginalPredictorsRefitted"]==summary["Orders"]==0 and not summary["CloudActivated"],
        "HELD_REPAIR_RESULT_SCOPE")
    comparisons=[]
    for t in p["Targets"]:
        for cost in (0,2):
            name=f"book-V3_COHERENT_EXPERT-S{cost}.json"
            old=read(work/"original-coherent"/t["Source"]/name);new=read(corrected/t["Source"]/name)
            def stats(b):
                return dict(Closed=len(b["Closed"]),NetEur=sum(x["NetEur"] for x in b["Closed"]),
                    UnknownEquityClocks=sum(x["ConditionalEquityEur"] is None for x in b["Curve"]),
                    RiskBufferRejections=sum(x.get("Reason")=="COMMON_SAMPLED_DRAWDOWN_OR_EMPIRICAL_RISK_BUFFER" for x in b["Decisions"]),
                    RecoveredHeldMarks=sum(x.get("ExecutionPermission") is False for x in b["HeldValuationRecoveries"]))
            comparisons.append(dict(Source=t["Source"],Cost=cost,Before=stats(old),After=stats(new)))
    write(OUT/"result.json",dict(AuthenticSourceReadback=True,RecoveryQualified=True,CorrectedEvaluationExecuted=True,
        Comparisons=comparisons,SameFrozenPredictions=True,NoNewPredictiveVariant=True,ContinuousDrawdownCertified=False,
        Orders=0,CloudActivated=False))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
