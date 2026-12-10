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
RESIDUAL=Path("ops/v3-held-residual-repair-20261210.json")
def check(reg=REG):
    p=read(reg);original.check()
    if reg==RESIDUAL:
        need(p=={"Study":"OWNER_V3_HELD_RESIDUAL_REPAIR_1","OriginalRun":48465617973,"OriginalArtifact":16363238813,"OriginalZipSha256":"01baec78f747a65d658ed9278bcc8ac9328372859872ec4436022e5a76eeed38","Targets":[{"Source":"CURRENT_EXPOSED","Symbol":"US500","At":1793916315000,"PriorClock":1793915880190,"ProtectiveFillAt":1793919601034,"Count":11,"Costs":[0,2]},{"Source":"EARLIER_13W_EXPOSED","Symbol":"US500","At":1788296715000,"PriorClock":1788296304532,"ProtectiveFillAt":1788300001108,"Count":11,"Costs":[0]},{"Source":"EARLIER_13W_EXPOSED","Symbol":"XAUUSD","At":1785963915000,"PriorClock":1785963539049,"ProtectiveFillAt":1785967260734,"Count":12,"Costs":[2]}]},
            "HELD_RESIDUAL_REGISTRATION")
        return p
    need(p["Study"]=="OWNER_V3_HELD_MARK_REPAIR_1" and p["OriginalRun"]==48342585682 and
        p["OriginalArtifact"]==16305211778 and len(p["Targets"])==2 and
        all(t["PriorClock"]<t["At"]<t["ProtectiveFillAt"] for t in p["Targets"]),"HELD_REPAIR_SCOPE")
    return p
def prepare(work,reg=REG):
    p=check(reg);original.prepare(work)
    prior=work/"original-coherent";verified_download(p["OriginalArtifact"],p["OriginalRun"],p["OriginalZipSha256"],prior)
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=prior,stdout=subprocess.DEVNULL,check=True)
    for t in p["Targets"]:
        for cost in t.get("Costs",[0,2]):
            root=prior/"corrected" if reg==RESIDUAL else prior
            book=read(root/t["Source"]/f"book-V3_COHERENT_EXPERT-S{cost}.json")
            missing=[x for x in book["Curve"] if x["ConditionalEquityEur"] is None]
            need([x["At"] for x in missing]==[t["At"]+300000*i for i in range(t.get("Count",1))] and
                all(x["FundingKnown"] and x["Held"]==1 for x in missing),"HELD_REPAIR_ORIGINAL_GAP")
            matches=[x for x in book["NativeManagementReceipts"] if x["At"]==t["At"] and
                x["Reason"]=="UNKNOWN_HELD_PROTECTION" and not x["CurrentMarkKnown"]]
            need(len(matches)==1,"HELD_REPAIR_PROTECTIVE_WITNESS")
            need(any(x["Id"]==matches[0]["Id"] and x["Kind"]=="CLOSE_FILL" and
                x["At"]==t["ProtectiveFillAt"] and x["Quote"]["Symbol"]==t["Symbol"] for x in book["Fills"]),
                "HELD_REPAIR_PROTECTIVE_FILL")
def evaluate(work,reg=REG,registry=None):
    p=check(reg)
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"HELD_REPAIR_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True)
    (OUT/"registration.json").write_bytes(reg.read_bytes())
    dll=str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve())
    manifest_path=work/"v3-manifest.json"
    if registry is not None:
        need(reg==RESIDUAL and registry.is_file(),"HELD_ALTERNATIVE_REGISTRY_SCOPE")
        alternative=read(manifest_path);alternative.update(RecoverHeldCoveredValuations=True,RecoverClosedCoveredValuations=True,
            RecoveryRegistry=str(registry.resolve()),RecoveryRegistrySha256=sha(registry))
        manifest_path=work/"v3-alternative-manifest.json";write(manifest_path,alternative)
    subprocess.run(["dotnet",dll,"--v3-held-gap-readback",str(manifest_path),str(reg),str(OUT/"source-readback.json")],check=True)
    proof=read(OUT/"source-readback.json")
    need(proof["OriginalArtifact"]==p["OriginalArtifact"] and proof["OriginalZipSha256"]==p["OriginalZipSha256"] and
        proof["PolicyEvaluations"]==proof["SourceBrokerRequests"]==proof["Orders"]==0 and not proof["CloudActivated"],"HELD_REPAIR_READBACK_SCOPE")
    # No unchanged strategy rerun. If either cause remains unsupported,
    # preserve the exact reason; do not fabricate marks or clear uncertainty.
    affected={(x["Source"],x["Cost"]) for x in proof.get("AffectedBooks",[])}
    if not (affected if reg==RESIDUAL else proof["BothOriginalGapsRecovered"]):
        write(OUT/"result.json",dict(AuthenticSourceReadback=True,RecoveryQualified=False,
            CorrectedEvaluationExecuted=False,OriginalPolicyReplayed=False,Orders=0,CloudActivated=False))
        return
    manifest=read(manifest_path);manifest["RecoverHeldCoveredValuations"]=True
    if reg==RESIDUAL:
        manifest["RecoverClosedCoveredValuations"]=True
        registered={(t["Source"],cost) for t in p["Targets"] for cost in t["Costs"]}
        need(affected<=registered,"HELD_AFFECTED_BOOK_SCOPE")
        manifest["RecoveryAffectedBooks"]={source:sorted(cost for label,cost in affected if label==source)
            for source in sorted({label for label,_ in affected})}
    target=work/"v3-held-repair-manifest.json";write(target,manifest)
    corrected=OUT/"corrected"
    subprocess.run(["dotnet",dll,"--v3-causal-expert",str(target),str(corrected)],check=True)
    summary=read(corrected/"summary.json")
    need(summary["ExactCoveredHeldValuationRepair"] and summary["ManifestSha256"]==sha(target) and
        summary["OriginalPoliciesReplayed"]==summary["OriginalPredictorsRefitted"]==summary["Orders"]==0 and not summary["CloudActivated"],
        "HELD_REPAIR_RESULT_SCOPE")
    comparisons=[]
    for t in p["Targets"]:
        for cost in t.get("Costs",[0,2]):
            if reg==RESIDUAL and (t["Source"],cost) not in affected:continue
            name=f"book-V3_COHERENT_EXPERT-S{cost}.json"
            prior=work/"original-coherent"
            if reg==RESIDUAL:prior=prior/"corrected"
            old=read(prior/t["Source"]/name);new=read(corrected/t["Source"]/name)
            def stats(b):
                return dict(Closed=len(b["Closed"]),NetEur=sum(x["NetEur"] for x in b["Closed"]),
                    UnknownEquityClocks=sum(x["ConditionalEquityEur"] is None for x in b["Curve"]),
                    RiskBufferRejections=sum(x.get("Reason")=="COMMON_SAMPLED_DRAWDOWN_OR_EMPIRICAL_RISK_BUFFER" for x in b["Decisions"]),
                    RecoveredHeldMarks=sum(x.get("ExecutionPermission") is False for x in b["HeldValuationRecoveries"]))
            comparisons.append(dict(Source=t["Source"],Cost=cost,Before=stats(old),After=stats(new)))
    write(OUT/"result.json",dict(AuthenticSourceReadback=True,RecoveryQualified=proof["BothOriginalGapsRecovered"],CorrectedEvaluationExecuted=True,
        Comparisons=comparisons,ActionAuthorityPopulation=proof.get("ActionAuthorityPopulation",[]),
        UnreplayedRegisteredBooks=[dict(Source=t["Source"],Cost=c) for t in p["Targets"] for c in t.get("Costs",[0,2])
            if reg==RESIDUAL and (t["Source"],c) not in affected],
        SameFrozenPredictions=True,NoNewPredictiveVariant=True,ContinuousDrawdownCertified=False,
        Orders=0,CloudActivated=False))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);a.add_argument("--residual",action="store_true");v=a.parse_args()
    reg=RESIDUAL if v.residual else REG
    if v.stage=="check":check(reg)
    elif v.stage=="prepare":prepare(v.work,reg)
    else:evaluate(v.work,reg)
