"""Read newly produced archives once; independently recompute closed monetary sums."""
import collections,hashlib,json,os,subprocess,time,zipfile
from pathlib import Path
from decimal import Decimal as D
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .owner_earlier_lifecycle_digest_recovery import verified_download
SOURCE_RUN=47405016046
SOURCE_REV="d8e116aa895b8986fdac2ad8e78de3adb063aee7"
OUT=Path("evidence/director-global-readback")
def api(path):return json.loads(subprocess.check_output(["gh","api",path]))
def main():
    repo=os.environ["GITHUB_REPOSITORY"];work=Path(os.environ["RUNNER_TEMP"])/"global-readback";work.mkdir()
    started=time.monotonic()
    while True:
        run=api(f"repos/{repo}/actions/runs/{SOURCE_RUN}")
        need(run["head_sha"]==SOURCE_REV and run["head_branch"]=="main" and run["path"]==".github/workflows/owner-global-innovation.yml","READBACK_SOURCE_IDENTITY")
        archives=api(f"repos/{repo}/actions/runs/{SOURCE_RUN}/artifacts?per_page=100")["artifacts"]
        required={f"global-innovation-S{c}" for c in (0,2)}|{f"common-valuation-recovered-S{c}" for c in (0,2)}
        found={a["name"]:a for a in archives if a["name"] in required and not a["expired"]}
        if set(found)==required:break
        need(run["status"]!="completed" and time.monotonic()-started<1800,"READBACK_PUBLIC_SOURCE_NOT_READY")
        print("WAIT_NEW_PUBLIC_EVIDENCE",sorted(required-set(found)),flush=True);time.sleep(30)
    OUT.mkdir(parents=True);rows=[];receipts=[];recoveries=[];resource=[]
    for name,a in sorted(found.items()):
        root=work/name;digest=a["digest"].removeprefix("sha256:")
        verified_download(a["id"],SOURCE_RUN,digest,root)
        receipts.append(dict(Name=name,Artifact=a["id"],ZipSha256=digest,Bytes=a["size_in_bytes"],OriginalRun=SOURCE_RUN))
        if name.startswith("global-"):
            source=root/"evidence/global-innovation";report=read(source/"result.json")
            need(report["Study"]=="MONETARY_GLOBAL_RECONSTRUCTIBLE_INNOVATION_1" and report["Orders"]==0 and not report["CloudActivated"] and
                report["SourceSha256"]=="8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4","READBACK_NEW_MONETARY_SCOPE")
            result_fields=("InitialCapitalEur","Closed","ClosedGrossEur","ClosedNetEur","AllTerminalNetEur","UnknownEquityClocks",
                "OpenPositions","PendingIntents","Hard21AllFullRegisteredWeeks","SampledDrawdown","MaxSampledHeldPendingMarginFraction")
            for b in report["CommonBooks"]:
                r=b["Result"];es=b["Details"]["Episodes"]
                need(r["InitialCapitalEur"]==300 and r["Closed"]==len(es),"READBACK_SINGLE_FUNDED_BOOK")
                gross=sum((e["GrossEur"] for e in es),D(0))
                net=sum((e["NetEur"] for e in es),D(0)) if all(e["NetEur"] is not None for e in es) else None
                need(abs(gross-r["ClosedGrossEur"])<D(".0000000001") and net is not None and abs(net-r["ClosedNetEur"])<D(".0000000001"),"READBACK_EXPORTED_MONETARY_PARITY")
                later=[e for e in es if e["CloseAt"]>=report["EvaluationFrom"]]
                lateGross=sum((e["GrossEur"] for e in later),D(0));lateNet=sum((e["NetEur"] for e in later),D(0))
                need(abs(lateGross-b["HeldOutMonetary"]["GrossEur"])<D(".0000000001") and abs(lateNet-b["HeldOutMonetary"]["NetEur"])<D(".0000000001"),"READBACK_LATER_MONETARY_PARITY")
                rows.append(dict(Cost=0 if report["Stress"]==0 else 2,Id=b["Id"],Scope=b["Scope"],Result={k:r[k] for k in result_fields},
                    GrossEur=gross,CostsEur=gross-net,NetEur=net,LaterGrossEur=lateGross,LaterNetEur=lateNet,
                    NativeRemainingValueCloses=r["NativeDecisions"].get("RECONSTRUCTIBLE_REMAINING_NEGATIVE_UPPER_CLOSE",0)))
            resource.append(dict(Case=name,EvaluationMilliseconds=report["EvaluationMilliseconds"],
                ResourceText=(source/"resources.txt").read_text()))
            target=OUT/name;target.mkdir()
            for n in ("result.json","summary.json","registered-plan.json","resources.txt","dotnet-info.txt","revision.txt","SHA256SUMS"):
                if (source/n).is_file():(target/n).write_bytes((source/n).read_bytes())
        else:
            summaries=list(root.rglob("summary.json"));need(len(summaries)==1,"READBACK_NEW_EQUITY_SUMMARY")
            source=summaries[0].parent;summary=read(summaries[0]);proof=read(source/"source-recovery.json")
            need(summary["OriginalPoliciesReplayed"]==0 and summary["Orders"]==0 and not summary["CloudActivated"] and
                proof["PacketsReconciled"]==104 and proof["DistinctTargets"]==52,"READBACK_NATIVE_SOURCE_PACKET_SCOPE")
            for r in summary["Results"]:
                need(r["UnknownBefore"]-r["UnknownAfter"]==r["RecoveredEquityPoints"],"READBACK_EQUITY_REDUCED_UNKNOWN")
            need(sum(r["RecoveredEquityPoints"] for r in summary["Results"])==summary["NewlyRecoveredEquityPoints"],"READBACK_EQUITY_SUM")
            recoveries.append(dict(Summary=summary,SourceRecovery=proof))
            target=OUT/name;target.mkdir()
            for p in source.iterdir():
                if p.is_file():(target/p.name).write_bytes(p.read_bytes())
    need(len(rows)==14 and len(recoveries)==2,"READBACK_COMPLETE_NEW_MATRIX")
    jobs=api(f"repos/{repo}/actions/runs/{SOURCE_RUN}/jobs?per_page=100")["jobs"]
    write(OUT/"summary.json",dict(SourceRun=SOURCE_RUN,SourceRevision=SOURCE_REV,Books=rows,EquityRecovery=recoveries,Resources=resource,
        Archives=receipts,OriginalPoliciesReplayed=0,NewSourceRequests=0,FullPolicyRamLossMonetaryRecovery=False,
        NativeBacktestPasses=0,NativeOptimizerPasses=0,IndependentConfirmation=False,Orders=0,CloudActivated=False))
    write(OUT/"workflow-phase-times.json",dict(Jobs=[dict(Name=j["name"],Started=j["started_at"],Completed=j["completed_at"],
        Status=j["status"],Conclusion=j["conclusion"],Steps=[dict(Name=s["name"],Started=s.get("started_at"),Completed=s.get("completed_at"),
        Conclusion=s.get("conclusion")) for s in j["steps"]]) for j in jobs]))
    lines=["# MXM: new funded ablations, reconstructible information and authentic quote recovery",
        "","Original monetary source revision: "+SOURCE_REV+". Zero real orders or Cloud activation.",
        "","All 14 closed monetary results below were recomputed from exported episodes. They remain conditional modeled outcomes.",
        "","| S | Book | BRUT EUR | Costs EUR | NET EUR | Later NET EUR | HARD21 |",
        "|---|---|---:|---:|---:|---:|---|"]
    for r in rows:
        lines.append(f'| {r["Cost"]} | {r["Id"]} | {r["GrossEur"]:.2f} | {r["CostsEur"]:.2f} | {r["NetEur"]:.2f} | {r["LaterNetEur"]:.2f} | {r["Result"]["Hard21AllFullRegisteredWeeks"]} |')
    lines+=["","Ablations are funded counterfactuals, not attribution subtraction. No retrospective production selection is made.",
        "The two new price sources show positive full-period BRUT and negative NET; no incremental recurring monetary superiority is demonstrated.",
        "Remaining-value management was exercised; its separate monetary benefit was not isolated by a no-management ablation.",
        "Continuous DD remains unqualified wherever historical equity is missing, including the new sources. HARD21 alone is insufficient.",
        "","Native quote acquisition: 52 deduplicated targets, 104 requests in one capture reused across both cost scenarios.",
        "Frozen equity is repriced from authentic quote witnesses without policy replay, new fills or terminal liquidation."]
    for r in recoveries:
        q=r["Summary"];p=r["SourceRecovery"]
        lines.append(f'- S{q["Cost"]}: {q["NewlyRecoveredEquityPoints"]} newly measurable conditional equity observations; {p["AuthenticPrefixes"]} authentic prefixes; '+str(sum(x["UnknownAfter"] for x in q["Results"]))+" equity observations remain unknown across the four frozen books.")
    lines+=["","The same source clock can support several books. Equity counts are book-observations, not distinct broker quotes.",
        "Full-policy monetary reconstruction after complete RAM loss is not certified. The price-model component has separate terminated-process reconstruction evidence.",
        "The checkpoint-free net10 profile remains observation-only. Advanced protection execution and actual Cloud runtime are not newly certified.",
        "Official local CLI compilation-host file denial is a demonstrated primitive; authenticated runtime worker/session/IPC isolation is still open.",
        "Native CLI backtest and optimizer passes: zero. V7 authentication was not rerun.",
        "","Phase timestamps are conserved separately. Source download/custody subphases inside the restore step were not individually instrumented.",
        "The numeric C# evaluation timer includes terminal research-state serialization; process resources include custody sealing and reporting.",
        "","Source artifacts were hash verified and ZIP checked; archive identities and byte sizes are in summary.json."]
    (OUT/"REPORT.md").write_text("\n".join(lines)+"\n")
    print("NEW_READBACK_EXACT_MONETARY_RESULTS",len(rows),flush=True)
    print("NEW_EQUITY_RECOVERY_COUNTS",[(x["Summary"]["Cost"],x["Summary"]["NewlyRecoveredEquityPoints"]) for x in recoveries],flush=True)
if __name__=="__main__":main()
