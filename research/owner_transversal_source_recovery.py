"""Read conserved #1058 books and authentic source, without policy evaluation."""
import argparse, os, subprocess
from collections import Counter, defaultdict
from decimal import Decimal
from pathlib import Path
from . import owner_monetary_support_audit as source
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need

REG=Path("ops/transversal-source-recovery-20261211.json")
OUT=Path("evidence/transversal-source-recovery")
STUDY="OWNER_TRANSVERSAL_SOURCE_RECOVERY_1"
POLICY="CONTEXT_EXPANDING_REGIME_UTILITY_RISK"

def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["OriginalResult"]["Id"]==16501091206 and
         p["OriginalResult"]["Sha256"]=="6490e8247765604488103eb162f5d8fa02caa447206a50b2879b1440ff9aea2b" and
         p["WitnessAt"]==1794249413177 and p["WitnessSymbol"]=="US500" and
         p["Costs"]==[0,2] and p["OriginalPolicyEvaluations"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
         not p["CloudActivated"] and not p["IndependentConfirmation"],"TRANSVERSAL_REGISTRATION")
    return p

def read_original(folder,p):
    summary=read(folder/"summary.json")
    need(summary["Study"]=="OWNER_NATIVE_CONTEXT_POOL_CAPITAL_1" and
         summary["ManifestSha256"]==p["OriginalResult"]["ExecutionManifestSha256"],"TRANSVERSAL_ORIGINAL_MANIFEST")
    demands=defaultdict(lambda:dict(Costs=set(),Roles=set()))
    receipts=[]
    def demand(source_label,symbol,at,cost,role):
        d=demands[(source_label,symbol,at)];d["Costs"].add(cost);d["Roles"].add(role)
    for label in p["Sources"]:
        for cost in p["Costs"]:
            book=read(folder/label/("book-"+POLICY+"-S"+str(cost)+".json"))
            need(book["Policy"]==POLICY and book["Cost"]==cost,"TRANSVERSAL_ORIGINAL_BOOK")
            curve={x["At"]:x for x in book["Curve"]}
            unknown=[x for x in book["NativeManagementReceipts"] if x.get("Reason")=="UNKNOWN_HELD_PROTECTION"]
            generic=[d for d in book["Decisions"] if d["Reason"]=="COMMON_SAMPLED_DRAWDOWN_OR_EMPIRICAL_RISK_BUFFER"]
            breakdown=Counter(); details=[]
            for d in generic:
                c=curve[d["At"]]
                # This is exact branch attribution only when the original
                # final clock has no held/pending or cash change from admission.
                stable=(d["ExistingHeld"]==c["Held"]==0 and d["ExistingPending"]==c["Pending"]==0 and
                        d["ConditionalEquityBefore"]==c["ConditionalEquityEur"] and
                        d["RiskBefore"]==c["RiskReserved"]==0)
                peak=c["RiskBudgetPeakEur"]
                branch=("PEAK_UNKNOWN_HEADROOM_ZERO_FALLBACK" if stable and peak is None else
                        "KNOWN_SAMPLED_DRAWDOWN_LIMIT" if stable and c["MaximumSampledDrawdown"]>=Decimal(".30") else
                        "KNOWN_EMPIRICAL_RESERVE_LIMIT" if stable else "INTRA_CLOCK_CAUSE_NOT_RECOVERABLE")
                breakdown[branch]+=1
                details.append(dict(Decision=d,FinalClock=c,RecoveredBranch=branch,IntraClockStable=stable))
                demand(label,d["Symbol"],d["At"],cost,"POST_GAP_REFUSAL")
            for u in unknown:
                c=curve[u["At"]]
                own=[f for f in book["Fills"] if f["Id"]==u["Id"]]
                for f in own:demand(label,p["WitnessSymbol"],f["At"],cost,f["Kind"])
                demand(label,p["WitnessSymbol"],u["At"],cost,"UNKNOWN_HELD_PROTECTION")
                demand(label,p["WitnessSymbol"],u["At"]-1,cost,"BEFORE_UNKNOWN_CLOCK")
                demand(label,p["WitnessSymbol"],u["At"]+1,cost,"AFTER_UNKNOWN_CLOCK")
                need(c["ConditionalEquityEur"] is None and c["PeakEvidence"]["MissingSampledHistory"],"TRANSVERSAL_UNKNOWN_CLOCK")
            if label=="CURRENT_EXPOSED":
                need(len(unknown)==1 and unknown[0]["At"]==p["WitnessAt"] and len(generic)==41,"TRANSVERSAL_CURRENT_WITNESS")
            receipts.append(dict(Source=label,Cost=cost,BookSha256=sha(folder/label/("book-"+POLICY+"-S"+str(cost)+".json")),
                ProtectiveUnknownReceipts=unknown,RefusalReasons=dict(breakdown),Refusals=details,
                MatchingFills=[f for f in book["Fills"] if any(f["Id"]==u["Id"] for u in unknown)],
                TotalClosedNetEur=sum(x["NetEur"] for x in book["Closed"]),
                AllCurveClocks=len(curve),UnknownCurveClocks=sum(x["ConditionalEquityEur"] is None for x in curve.values()),
                OriginalPoliciesReplayed=0))
    return [dict(Source=s,Symbol=n,At=t,Costs=sorted(v["Costs"]),Roles=sorted(v["Roles"]))
            for (s,n,t),v in sorted(demands.items())],receipts

def prepare(work):
    p=check();source.prepare(work)
    m=read(work/"support-manifest.json")
    need([s["Label"] for s in m["Sources"]]==p["Sources"] and
         [s["SourceSha256"] for s in m["Sources"]]==p["SourceSha256"],"TRANSVERSAL_SOURCE_BINDING")
    a=p["OriginalResult"];original=work/"original-context"
    verified_download(a["Id"],a["Run"],a["Sha256"],original)
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=original,stdout=subprocess.DEVNULL,check=True)
    demands,receipts=read_original(original,p)
    write(work/"transversal-demands.json",demands);write(work/"original-refusal-readback.json",receipts)
    write(work/"transversal-binding.json",dict(RegistrationSha256=sha(REG),ManifestSha256=sha(work/"support-manifest.json"),
        DemandsSha256=sha(work/"transversal-demands.json"),OriginalReadbackSha256=sha(work/"original-refusal-readback.json"),
        OriginalResult=a,SourceProvenanceSha256=sha(work/"source-provenance.json")))

def evaluate(work):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_CLI_PASSWORD")),"TRANSVERSAL_CREDENTIAL_FREE")
    b=read(work/"transversal-binding.json")
    need(b["RegistrationSha256"]==sha(REG) and b["ManifestSha256"]==sha(work/"support-manifest.json") and
        b["DemandsSha256"]==sha(work/"transversal-demands.json") and
        b["OriginalReadbackSha256"]==sha(work/"original-refusal-readback.json"),"TRANSVERSAL_BINDING")
    OUT.mkdir(parents=True,exist_ok=False)
    for name,file in (("registration.json",REG),("source-provenance.json",work/"source-provenance.json"),
                      ("binding.json",work/"transversal-binding.json"),("demands.json",work/"transversal-demands.json"),
                      ("original-refusal-readback.json",work/"original-refusal-readback.json")):
        (OUT/name).write_bytes(file.read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),
        "--transversal-source-recovery",str(work/"support-manifest.json"),str(work/"transversal-demands.json"),str(OUT)],check=True)
    r=read(OUT/"native-source-readback.json")
    need(r["Study"]==STUDY and r["ManifestSha256"]==b["ManifestSha256"] and r["DemandsSha256"]==b["DemandsSha256"] and
        r["OriginalPolicyEvaluations"]==r["SourceBrokerRequests"]==r["Orders"]==0 and not r["CloudActivated"],"TRANSVERSAL_NATIVE_RESULT")
    write(OUT/"summary.json",dict(Study=STUDY,OriginalResult=p["OriginalResult"],
        FeatureReports=r["FeatureReports"],RefusalAttribution=[{k:v for k,v in x.items() if k not in ("Refusals","MatchingFills")} for x in read(work/"original-refusal-readback.json")],
        QuoteStatuses=dict(Counter(x["RawValuationStatus"] for x in r["QuoteReports"])),
        NativeSourceReadbackSha256=sha(OUT/"native-source-readback.json"),OriginalPoliciesReplayed=0,
        SourceBrokerRequests=0,Orders=0,CloudActivated=False,EconomicImpactCertified=False))

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"])
    a.add_argument("--work",type=Path);v=a.parse_args();check()
    if v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
