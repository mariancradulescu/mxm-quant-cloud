"""Exact request-to-terminal monetary identity, separate overlapping fill gates.
Reuse original conserved public shards only; no ticks, decrypted data, or model replay."""
import argparse,collections,os,subprocess
from decimal import Decimal as D
from pathlib import Path
from . import owner_annual_inactivity_readback as original
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
REG=Path("ops/annual-pending-revalidation-20261215.json")
OUT=Path("evidence/annual-pending-revalidation")
STUDY="OWNER_ANNUAL_PENDING_REVALIDATION_READBACK_1"
def check():
    p=read(REG);prior,t=original.check()
    need(p["Study"]==STUDY and all(p[k]==prior[k] for k in ("OriginalRun","SourceCommit","Artifact","ArchiveSha256","Requests","Fills","AdmissionRows","MoneyRows")) and
        p["Expired"]==p["Requests"]-p["Fills"]==54 and p["Orders"]==p["OriginalPoliciesReplayed"]==p["ReplayTicksConsumed"]==0 and not p["CloudActivated"],"PENDING_EXACT_REGISTRATION")
    return p,t
def prepare(work):
    p,t=check();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    root=work/"original";verified_download(p["Artifact"],p["OriginalRun"],p["ArchiveSha256"],root)
    original.check_index(root,t)
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",p["SourceCommit"]],check=True)
    raw=subprocess.check_output(["git","show",p["SourceCommit"]+":"+original.terminal.ROOT+"DURABLE_SHA256SUMS"],text=True)
    durable={}
    for line in raw.splitlines():
        h,n=line.split("  ",1);n=n.removeprefix("./")
        need(n not in durable,"PENDING_DURABLE_UNIQUE");durable[n]=h
    paths=[]
    for stem in ("admissions","money"):
        idx=original.BOOK+"-"+stem+"-index.json";paths.append(idx)
        paths.extend(x["File"] for x in read(root/idx))
    need(len(paths)==len(set(paths)) and all(durable[n]==sha(root/n) for n in paths),"PENDING_DURABLE_EXACT_SHARDS")
    write(work/"binding.json",dict(SourceCommit=p["SourceCommit"],OriginalRun=p["OriginalRun"],ArchiveSha256=p["ArchiveSha256"],
        RegistrationSha256=sha(REG),ShardFiles=len(paths),AdmissionIndexSha256=sha(root/(original.BOOK+"-admissions-index.json")),
        MoneyIndexSha256=sha(root/(original.BOOK+"-money-index.json")),DecryptedFiles=0,Orders=0))
def key(x):return x["At"],x["Symbol"],x["Units"]
def flags(g,d):
    out=[]
    if g is None:out.append("OVERLAPPING_GATE_ROW_UNKNOWN")
    else:
        for name in ("FundingKnown","FundingHistoryAllowsOpen","DistributionAndCurrentContractAllowed"):
            if g.get(name) is False:out.append(name+"_FALSE")
            elif g.get(name) is None:out.append(name+"_UNKNOWN")
        for name in ("IndividualRiskExceeded","MarginExceeded","StopAlreadyReached"):
            if g.get(name) is True:out.append(name)
        if g.get("UnderwritingPeakEur") is None or g.get("GlobalProjectedRiskEur") is None:out.append("GLOBAL_RISK_UNKNOWN")
        elif g["GlobalProjectedRiskEur"]>=D(".30")*g["UnderwritingPeakEur"]:out.append("GLOBAL_RISK_EXCEEDED")
    if d is None:out.append("DISTRIBUTION_ROW_UNKNOWN")
    else:
        if d["LowerMeanEur"]<=0:out.append("LOWER_NET_NONPOSITIVE")
        if d["LowerExpectedLog"] is None:out.append("LOWER_LOG_UNKNOWN")
        elif d["LowerExpectedLog"]<=0:out.append("LOWER_LOG_NONPOSITIVE")
    return sorted(out)
def evaluate(work):
    p,t=check();root=work/"original";b=read(work/"binding.json")
    need(b["RegistrationSha256"]==sha(REG) and b["SourceCommit"]==p["SourceCommit"] and
        b["AdmissionIndexSha256"]==sha(root/(original.BOOK+"-admissions-index.json")) and
        b["MoneyIndexSha256"]==sha(root/(original.BOOK+"-money-index.json")) and
        not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN")),"PENDING_OFFLINE")
    req={};gates=collections.defaultdict(list);dist=collections.defaultdict(list)
    for x in original.shards(root,"admissions",p["AdmissionRows"]):
        k=x["Decision"]
        if k=="JOINT_REQUEST_OPEN":
            need(x["Id"] not in req,"PENDING_DUP_REQUEST");req[x["Id"]]=x
        elif k=="ROBUST_FILL_OVERLAPPING_GATES":gates[key(x)].append(x)
        elif k=="ROBUST_FILL_DISTRIBUTION_REVALIDATION":dist[key(x)].append(x)
    term={};start={};terminal_keys=collections.Counter()
    for x in original.shards(root,"money",p["MoneyRows"]):
        kind=x["Kind"]
        if kind=="REQUEST_OPEN":
            i=x["Id"];need(i in req and i not in start and key(x)==key(req[i]),"PENDING_REQUEST_LEDGER_BINDING");start[i]=x
        elif kind in ("OPEN_FILL","MODEL_OPEN_INTENT_EXPIRED"):
            i=x["Id"];need(i in start and i not in term and x["At"]>start[i]["At"] and
                x["Symbol"]==req[i]["Symbol"] and x["Units"]==req[i]["Units"],"PENDING_TERMINAL_IDENTITY")
            term[i]=x;terminal_keys[key(x)]+=1
    need(len(req)==len(start)==len(term)==p["Requests"] and
        sum(x["Kind"]=="OPEN_FILL" for x in term.values())==p["Fills"],"PENDING_ALL_TERMINALS")
    rows=[];by=collections.defaultdict(collections.Counter)
    for i,x in sorted(term.items(),key=lambda z:(z[1]["At"],z[0])):
        q=req[i];k=key(x);unique=terminal_keys[k]==1
        g=gates[k][0] if unique and len(gates[k])==1 else None
        d=dist[k][0] if unique and len(dist[k])==1 else None
        outcome="FILLED" if x["Kind"]=="OPEN_FILL" else "EXPIRED"
        labels=flags(g,d);c=by[(outcome,q["Symbol"])];c["Requests"]+=1
        c["UniqueGateBinding"]+=g is not None;c["UniqueDistributionBinding"]+=d is not None
        for label in labels:c[label]+=1
        delta=None if g is None else g["NewRiskEur"]-q["RiskEur"]
        row=dict(Id=i,Symbol=q["Symbol"],Side=q["Side"],H=q["H"],Units=q["Units"],
            RequestedAt=q["At"],TerminalAt=x["At"],ElapsedMs=x["At"]-q["At"],Terminal=outcome,
            RequestRiskEur=q["RiskEur"],RequestLowerNetEur=q["LowerMeanEur"],RequestLowerLog=q["LowerLog"],
            FillRiskEur=None if g is None else g["NewRiskEur"],RiskDeltaEur=delta,
            FillLowerNetEur=None if d is None else d["LowerMeanEur"],
            FillLowerLog=None if d is None else d["LowerExpectedLog"],OverlappingFlags=labels,
            GateBinding="UNIQUE_ORIGINAL_CLOCK_SYMBOL_UNITS" if g is not None else "UNRESOLVED",
            DistributionBinding="UNIQUE_ORIGINAL_CLOCK_SYMBOL_UNITS" if d is not None else "UNRESOLVED",
            CashDeltaAtTerminal=x["CashDelta"],TerminalEventHash=x["EventChainHash"])
        if outcome=="EXPIRED":need(x["CashDelta"]==0,"PENDING_EXPIRY_NO_EXECUTION_CASH")
        rows.append(row)
    summary={}
    for o in ("FILLED","EXPIRED"):
        rr=[x for x in rows if x["Terminal"]==o];times=sorted(x["ElapsedMs"] for x in rr)
        risks=[x["RiskDeltaEur"] for x in rr if x["RiskDeltaEur"] is not None]
        summary[o]=dict(Requests=len(rr),UniqueGateBindings=sum(x["GateBinding"]!="UNRESOLVED" for x in rr),
            UniqueDistributionBindings=sum(x["DistributionBinding"]!="UNRESOLVED" for x in rr),
            ElapsedMs=dict(Min=times[0],Median=times[len(times)//2],Max=times[-1]),
            RiskIncreased=sum(x>0 for x in risks),RiskSame=sum(x==0 for x in risks),RiskDecreased=sum(x<0 for x in risks),
            OverlappingFlags=dict(collections.Counter(k for x in rr for k in x["OverlappingFlags"])))
    OUT.mkdir(parents=True,exist_ok=False);(OUT/"registration.json").write_bytes(REG.read_bytes())
    write(OUT/"binding.json",b);write(OUT/"requests.json",rows)
    write(OUT/"summary.json",dict(Study=STUDY,OriginalRun=p["OriginalRun"],Requests=len(rows),Results=summary,
        BySymbol=[dict(Terminal=o,Symbol=s,Counts=c) for (o,s),c in sorted(by.items())],
        OriginalFillGateRows=sum(map(len,gates.values())),OriginalDistributionRows=sum(map(len,dist.values())),
        NoCounterfactualProfitInferred=True,OriginalHourlyAuthorityRecovered=False,OriginalPoliciesReplayed=0,ReplayTicksConsumed=0,
        Orders=0,CloudActivated=False))
    print("ANNUAL_PENDING_REVALIDATION_EXACT",summary,flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":
        check();need(flags(None,None)==["DISTRIBUTION_ROW_UNKNOWN","OVERLAPPING_GATE_ROW_UNKNOWN"],"PENDING_UNKNOWN_NOT_ZERO")
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
