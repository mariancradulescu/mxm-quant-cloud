"""Source-only causal readback of residual held gaps; no re-evaluation of predictions.
Restore only the existing CURRENT source, use original candidate ledgers and
publish support metadata, not raw ticks or conversion rates.
"""
import argparse, os, subprocess
from collections import defaultdict, Counter
from pathlib import Path
from . import owner_information_sufficiency as current
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need

REG=Path("ops/held-gap-causal-readback-20261211.json")
OUT=Path("evidence/held-gap-causal-readback")
STUDY="OWNER_HELD_GAP_CAUSAL_READBACK_1"
POLICY="CONTEXT_EXPANDING_REGIME_UTILITY_RISK"
CLOCKS=[1794249413177,1794251761455,1794251761656,1794251762058]
ORIGINS=[1794247215000,1794250815000]

def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["Candidate"]["Id"]==16506328329 and
         p["Candidate"]["Sha256"]=="bc2a9e832acf5e15918e35eaa9dde98731c2fe0ba40848bc4017582e5e1b5a96" and
         p["Source"]=="CURRENT_EXPOSED" and p["SourceSha256"]==current.check()["SourceSha256"] and
         p["Costs"]==[0,2] and p["FreshnessMs"]==30000 and
         [w["Origin"] for w in p["Witnesses"]]==ORIGINS and
         [t for w in p["Witnesses"] for t in w["Clocks"]]==CLOCKS and
         all(w["Symbol"]=="US500" and w["Horizon"]=="H2" for w in p["Witnesses"]) and
         p["OriginalPolicyEvaluations"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
         not any(p[k] for k in ("FeatureEvaluation","CloudActivated","IndependentConfirmation",
                                 "ContinuousDrawdownCertified","RecoveredMarksApplied")),"HELD_GAP_SCOPE")
    return p

def roster(folder,p):
    summary=read(folder/"summary.json")
    need(summary["Study"]=="OWNER_NATIVE_CONTEXT_PEAK_BOUND_CAPITAL_1" and
         summary["ManifestSha256"]==p["Candidate"]["ManifestSha256"],"HELD_GAP_CANDIDATE_IDENTITY")
    demands=defaultdict(lambda:dict(Costs=set(),Roles=set()))
    receipts=[]
    def add(symbol,at,cost,role):
        d=demands[(symbol,at)];d["Costs"].add(cost);d["Roles"].add(role)
    for cost in p["Costs"]:
        path=folder/p["Source"]/("book-"+POLICY+"-S"+str(cost)+".json")
        book=read(path)
        need(book["Policy"]==POLICY and book["Cost"]==cost and
             book["ConditionalObservedPeakBoundEnabled"],"HELD_GAP_BOOK")
        unknown=[x for x in book["Curve"] if x["ConditionalEquityEur"] is None]
        need([x["At"] for x in unknown]==CLOCKS and all(x["RiskBudgetPeakEur"] is None and
             x["PeakEvidence"]["MissingSampledHistory"] for x in unknown),"HELD_GAP_UNKNOWN_ROSTER")
        for w in p["Witnesses"]:
            fills=[f for f in book["Fills"] if f["Id"].split("/")[-2:]==[w["Symbol"],w["Horizon"]]
                   and len(f["Id"].split("/"))==5 and int(f["Id"].split("/")[2])==w["Origin"]]
            opens=[f for f in fills if f["Kind"]=="OPEN_FILL"]
            need(len(opens)==1 and opens[0]["RequestedAt"]==w["Origin"],"HELD_GAP_ORIGIN_BINDING")
            ident=opens[0]["Id"]
            matching=[u for u in book["NativeManagementReceipts"] if u["Id"]==ident and
                      u.get("Reason")=="UNKNOWN_HELD_PROTECTION"]
            need(len(matching)==1 and matching[0]["At"]==w["Clocks"][0] and
                 not matching[0]["EconomicDominanceDemonstrated"] and not matching[0]["CurrentMarkKnown"],
                 "HELD_GAP_PROTECTION_RECEIPT")
            need(opens[0]["At"]<=min(w["Clocks"]) and max(f["At"] for f in fills)>=max(w["Clocks"]),
                 "HELD_GAP_EXPOSURE_BRACKET")
            for f in fills:add(w["Symbol"],f["At"],cost,f["Kind"])
            for at in w["Clocks"]:
                add(w["Symbol"],at,cost,"ORIGINAL_UNKNOWN_EQUITY_CLOCK")
                add(w["Symbol"],at-1,cost,"BEFORE_UNKNOWN_CLOCK")
                add(w["Symbol"],at+1,cost,"AFTER_UNKNOWN_CLOCK")
            receipts.append(dict(Cost=cost,Origin=w["Origin"],PositionId=ident,BookSha256=sha(path),
                PreviouslyDiagnosed=w["PreviouslyDiagnosed"],UnknownClocks=w["Clocks"],
                ProtectionReceipt={k:matching[0].get(k) for k in
                    ("At","Action","Reason","EconomicDominanceDemonstrated","CurrentMarkKnown","RetainedRisk")},
                OriginalFillClocks=[dict(At=f["At"],Kind=f["Kind"]) for f in fills]))
    return [dict(Source=p["Source"],Symbol=s,At=t,Costs=sorted(v["Costs"]),Roles=sorted(v["Roles"]))
            for (s,t),v in sorted(demands.items())],receipts

def prepare(work):
    p=check();current.prepare(work)
    binding=read(work/"binding.json");now=Path(binding["Source"])
    tape=now.parent/"verified-protection"
    need(sha(now)==p["SourceSha256"] and tape.is_dir(),"HELD_GAP_CURRENT_SOURCE")
    pin=p["Candidate"];original=work/"candidate"
    verified_download(pin["Id"],pin["Run"],pin["Sha256"],original)
    need(len((original/"SHA256SUMS").read_text().splitlines())==p["ExpectedManifestMembers"],
         "HELD_GAP_CANDIDATE_MANIFEST_ROSTER")
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=original,stdout=subprocess.DEVNULL,check=True)
    demands,receipts=roster(original,p)
    manifest=dict(Study=STUDY,Sources=[dict(Label=p["Source"],Source=str(now),Plan=str(work/"information-plan.json"),
        TickDirectory=str(tape),SourceSha256=p["SourceSha256"])],FrozenBook="",FrozenRisk="",FrozenSelection="")
    write(work/"held-gap-manifest.json",manifest)
    write(work/"held-gap-demands.json",demands);write(work/"held-gap-receipts.json",receipts)
    write(work/"held-gap-binding.json",dict(RegistrationSha256=sha(REG),Candidate=pin,
        ManifestSha256=sha(work/"held-gap-manifest.json"),DemandsSha256=sha(work/"held-gap-demands.json"),
        ReceiptsSha256=sha(work/"held-gap-receipts.json"),SourceSha256=sha(now),
        OriginalResultsRewritten=False,OnlyCurrentSourceRestored=True))

def evaluate(work):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_CLI_PASSWORD")),"HELD_GAP_CREDENTIAL_FREE")
    b=read(work/"held-gap-binding.json")
    need(b["RegistrationSha256"]==sha(REG) and b["ManifestSha256"]==sha(work/"held-gap-manifest.json") and
         b["DemandsSha256"]==sha(work/"held-gap-demands.json") and
         b["ReceiptsSha256"]==sha(work/"held-gap-receipts.json"),"HELD_GAP_INPUT_BINDING")
    OUT.mkdir(parents=True,exist_ok=False)
    for name,file in (("registration.json",REG),("binding.json",work/"held-gap-binding.json"),
                      ("demands.json",work/"held-gap-demands.json"),("original-receipts.json",work/"held-gap-receipts.json")):
        (OUT/name).write_bytes(file.read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),
        "--transversal-source-recovery",str(work/"held-gap-manifest.json"),str(work/"held-gap-demands.json"),str(OUT)],check=True)
    result=read(OUT/"native-source-readback.json")
    need(result["Study"]==STUDY and result["ManifestSha256"]==b["ManifestSha256"] and
         result["DemandsSha256"]==b["DemandsSha256"] and result["FeatureReports"]==[] and
         result["OriginalPolicyEvaluations"]==result["SourceBrokerRequests"]==result["Orders"]==0 and
         not result["CloudActivated"],"HELD_GAP_RESULT_BINDING")
    rows=[row for row in result["QuoteReports"] if "ORIGINAL_UNKNOWN_EQUITY_CLOCK" in row["Roles"]]
    need(sorted((x["At"],x["Cost"]) for x in rows)==sorted((t,c) for t in CLOCKS for c in p["Costs"]),
         "HELD_GAP_RESULT_ROSTER")
    write(OUT/"summary.json",dict(Study=STUDY,OriginalUnknownClockReports=rows,
        Statuses=dict(Counter(x["RawValuationStatus"] for x in rows)),
        NativeReadbackSha256=sha(OUT/"native-source-readback.json"),FeatureEvaluation=False,
        OriginalPolicyEvaluations=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        RecoveredMarksApplied=False,IndependentConfirmation=False,ContinuousDrawdownCertified=False,
        Scope="Source-bound diagnostic only; not qualified management, point reconstruction or economic improvement."))

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"])
    a.add_argument("--work",type=Path);v=a.parse_args();check()
    if v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
