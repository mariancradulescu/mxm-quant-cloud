"""Verify original artifacts and summarize new common-book interruption runs."""
import argparse,hashlib,json,os,subprocess,time
from pathlib import Path
from decimal import Decimal
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .owner_earlier_lifecycle_digest_recovery import verified_download
REG=Path("research/interruption_readback_1.json")
OUT=Path("evidence/common-interruption-readback")
def api(path):
    return json.loads(subprocess.check_output(["gh","api",path]))
def main():
    p=read(REG);run=p["SourceRun"];repo=os.environ["GITHUB_REPOSITORY"]
    need(p["Study"]=="MONETARY_EXISTING_COMMON_BOOK_INTERRUPTION_READBACK_1" and
        p["Costs"]==[0,2] and p["Minutes"]==[0,15,180] and p["Orders"]==0 and not p["CloudActivated"],"READBACK_REGISTRATION")
    started=time.monotonic()
    while True:
        r=api(f"repos/{repo}/actions/runs/{run}")
        need(r["head_sha"]==p["SourceRevision"] and r["head_branch"]=="main" and
            r["path"]==".github/workflows/owner-common-book-interruption.yml","READBACK_ORIGINAL_RUN")
        if r["status"]=="completed":break
        need(time.monotonic()-started<6600,"READBACK_SOURCE_TIMEOUT")
        print("WAIT_ORIGINAL_MONETARY_RUN",run,r["status"],flush=True);time.sleep(30)
    need(r["conclusion"]=="success","READBACK_SOURCE_NOT_COMPLETE")
    archives=api(f"repos/{repo}/actions/runs/{run}/artifacts?per_page=100")["artifacts"]
    OUT.mkdir(parents=True,exist_ok=True);rows=[];receipts=[];policy_hashes=set()
    work=Path(os.environ["RUNNER_TEMP"])/"common-interruption-readback";work.mkdir()
    for cost in p["Costs"]:
        for minutes in p["Minutes"]:
            name=f"common-book-interruption-S{cost}-M{minutes}"
            matches=[a for a in archives if a["name"]==name and not a["expired"]]
            need(len(matches)==1,"READBACK_CASE_ARCHIVE")
            a=matches[0];digest=a["digest"].removeprefix("sha256:")
            dest=work/name;verified_download(a["id"],run,digest,dest)
            source=dest/"evidence/common-book-interruption"
            report=read(source/"result.json");experiment=read(source/"experiment.json")
            need(report["Study"]=="MONETARY_EXISTING_COMMON_BOOK_INTERRUPTION_1" and
                report["SourceSha256"]==p["SourceSha256"] and report["Orders"]==0 and not report["CloudActivated"] and
                experiment["Cost"]==cost and experiment["Minutes"]==minutes and
                report["ResearchInterruptions"]["DurationMs"]==minutes*60000 and
                report["SharedPortfolioEvaluations"]==5 and not report["PriorProcessMemoryLost"] and
                not report["FullAutonomousRestartCertified"],"READBACK_CASE_BINDING")
            need((source/"revision.txt").read_text().strip()==p["SourceRevision"],"READBACK_REVISION")
            policy_hashes.add(report["ProtocolSha256"])
            target=OUT/name;target.mkdir()
            for n in ("result.json","summary.json","experiment.json","resources.txt","dotnet-info.txt","revision.txt","SHA256SUMS"):
                if (source/n).exists():(target/n).write_bytes((source/n).read_bytes())
            receipts.append(dict(Name=name,ArtifactId=a["id"],RunId=run,ArchiveSha256=digest,ArchiveBytes=a["size_in_bytes"],
                ResultSha256=hashlib.sha256((source/"result.json").read_bytes()).hexdigest()))
            for b in report["CommonBooks"]:
                v=b["Result"];gross=v["ClosedGrossEur"];net=v["ClosedNetEur"]
                need(v["InitialCapitalEur"]==300,"READBACK_SHARED_CAPITAL")
                rows.append(dict(Cost=cost,Minutes=minutes,Id=b["Id"],GrossEur=gross,
                    CostsEur=gross-net if net is not None else None,NetEur=net,TerminalNetEur=v["AllTerminalNetEur"],
                    Closed=v["Closed"],Held=v["OpenPositions"],Pending=v["PendingIntents"],
                    SampledDrawdown=v["SampledDrawdown"],Hard21=v["Hard21AllFullRegisteredWeeks"],
                    MaximumHeldPendingMarginFraction=v["MaxSampledHeldPendingMarginFraction"],
                    UnknownEquityClocks=v["UnknownEquityClocks"],UnknownFundingWindows=v["UnknownFundingWindows"],
                    ByFamily=v["ByMarketFamily"],Weeks=v["Weeks"],Folds=v["Folds"]))
    need(len(policy_hashes)==1 and len(rows)==30,"READBACK_COMPLETE_MATRIX")
    control={(r["Cost"],r["Id"]):r for r in rows if r["Minutes"]==0}
    for r in rows:
        c=control[(r["Cost"],r["Id"])]
        r["NetDifferenceVsUninterruptedEur"]=r["NetEur"]-c["NetEur"] if r["NetEur"] is not None and c["NetEur"] is not None else None
        r["ClosedDifferenceVsUninterrupted"]=r["Closed"]-c["Closed"]
    summary=dict(Study=p["Study"],SourceRun=run,SourceRevision=p["SourceRevision"],SourceSha256=p["SourceSha256"],
        PolicySha256=next(iter(policy_hashes)),Artifacts=receipts,Rows=rows,CommonBookEvaluations=30,
        InitialCapitalPerAlternativeEur=300,CapitalAdditive=False,HistoricalTariffsCertified=False,
        AuthenticBrokerFillsCertified=False,FullAutonomousRestartCertified=False,
        AdvancedServerProtectionExecutionCertified=False,NativeCliOptimizationExecuted=False,
        NewOriginalEquityValuesRecovered=0,IndependentConfirmationCertified=False,EconomicPromotionCertified=False,
        Orders=0,CloudActivated=False)
    write(OUT/"summary.json",summary)
    lines=["# Common-book interruption monetary readback","","Conditional C# research on authentic archived quotes and retrospective contract terms.",
        "One EUR300 book per alternative. Closed-episode costs = gross minus reconciled net. Retained process memory; no full state-loss proof.",
        "No authentic fills, advanced-protection execution, complete floating DD or independent confirmation is certified.","",
        "| Cost | Absence min | Alternative | Closed | GROSS EUR | Costs EUR | NET EUR | Delta NET vs continuous | Held/Pending | Unknown equity clocks |",
        "|---|---:|---|---:|---:|---:|---:|---:|---:|---:|"]
    def fmt(x):return "unknown" if x is None else format(x,".4f")
    for r in rows:
        lines.append(f'| S{r["Cost"]} | {r["Minutes"]} | {r["Id"]} | {r["Closed"]} | {fmt(r["GrossEur"])} | {fmt(r["CostsEur"])} | {fmt(r["NetEur"])} | {fmt(r["NetDifferenceVsUninterruptedEur"])} | {r["Held"]}/{r["Pending"]} | {r["UnknownEquityClocks"]} |')
    (OUT/"REPORT.md").write_text("\n".join(lines)+"\n")
    print(json.dumps({"Study":p["Study"],"Evaluations":30,"Orders":0,"CloudActivated":False}))
if __name__=="__main__":main()
