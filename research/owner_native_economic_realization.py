"""Read the immutable #1179 public receipts; no model, policy or source replay."""
import argparse
import collections as C
import hashlib
import json
from decimal import Decimal as D, getcontext
from pathlib import Path
getcontext().prec=80
SOURCE="606a7f44197fffa0b89169460a6d0bb334a568af"
REVISION="c81e5595f9143689e60fbc155d1d646b3f0639d8"
ARMS=("COMMON_H1","FIXED_M15","ADAPTIVE_NATIVE","ADAPTIVE_CALIBRATED","PAST_DRIFT","LAST_BAR_DIRECTION")
Z=D(0)
def need(x,reason):
    if not x: raise ValueError(reason)
def read(p): return json.loads(p.read_text(),parse_float=D)
def sha(p):
    with p.open("rb") as f: return hashlib.file_digest(f,"sha256").hexdigest()
def write(p,x): p.write_text(json.dumps(x,default=str,sort_keys=True,separators=(",",":"))+"\n")
def amount(x): return D(str(x))
def total(rows,k): return sum((amount(x[k]) for x in rows),Z)
def agg(rows): return dict(Count=len(rows),GrossEur=total(rows,"GrossEur"),NetEur=total(rows,"NetEur"))
def key(r): return (r["Symbol"],int(r["At"]),amount(r["Units"]))
class Estate:
    def __init__(self,root):
        self.root=root;self.manifest={};self.checked={}
        for line in (root/"DURABLE_SHA256SUMS").read_text().splitlines():
            digest,rel=line.split(maxsplit=1);rel=rel.removeprefix("*").removeprefix("./")
            name=Path(rel)
            need(not name.is_absolute() and ".." not in name.parts and rel not in self.manifest and len(digest)==64,"manifest")
            self.manifest[rel]=digest
    def load(self,name):
        p=self.root/name;actual=sha(p)
        need(self.manifest.get(name)==actual,"durable identity "+name)
        self.checked[name]=actual
        return read(p)
    def rows(self,prefix):
        for i,item in enumerate(self.load(prefix+"-index.json")):
            name=prefix+"-"+str(i).zfill(5)+".json"
            need(item["File"]==name and item["Sha256"]==self.manifest.get(name),"index identity "+name)
            rows=self.load(name);need(len(rows)==item["Rows"],"index count "+name)
            yield from rows
def reconcile(e,arm,summary):
    fs=e.load(arm+"-closed.json");byid=C.defaultdict(list);byreason=C.defaultdict(list)
    for f in fs: byid[f["PositionId"]].append(f);byreason[f["Reason"]].append(f)
    episodes={}
    for pid,parts in byid.items():
        terminal=[f for f in parts if f["CompletesRoundTrip"]]
        need(len(terminal)==1,"terminal "+pid);last=terminal[0]
        need(all(f["Symbol"]==last["Symbol"] and f["OpenedAt"]==last["OpenedAt"] and f["ClosedAt"]<=last["ClosedAt"] for f in parts),"episode "+pid)
        episodes[pid]=dict(Id=pid,Symbol=last["Symbol"],At=last["OpenedAt"],ClosedAt=last["ClosedAt"],Reason=last["Reason"],Units=total(parts,"Units"),**agg(parts))
    book=next(x for x in summary["Books"] if x["Name"]==arm);money=next(x for x in summary["Money"] if x["Name"]==arm)
    need(len(episodes)==book["CompleteEpisodes"] and abs(total(fs,"NetEur")-amount(money["ModelClosedNetEur"]))<D("1e-20") and abs(total(fs,"GrossEur")-amount(money["ModelClosedGrossEur"]))<D("1e-20"),"original totals "+arm)
    fills=C.defaultdict(list);closefills=C.defaultdict(list);requests=C.defaultdict(list)
    pending={};known={};unknown={};lastclock=-1;moneyrows=0
    for row in e.rows(arm+"-money"):
        moneyrows+=1;at,pid,kind=row["At"],row["Id"],row["Kind"]
        need(at>=lastclock,"money chronology "+arm);lastclock=at
        held=row["HeldOperands"]
        for h in held:
            hid=h["Id"]
            if h["FloatingLiquidationEur"] is None: unknown.setdefault(hid,at)
            else: known[hid]=at;unknown.pop(hid,None)
        if kind=="REQUEST_OPEN": pending[pid]=row["Symbol"]
        elif kind=="OPEN_FILL": fills[pid].append(row);pending.pop(pid,None)
        elif kind=="MODEL_OPEN_INTENT_EXPIRED": pending.pop(pid,None)
        elif kind=="CLOSE_FILL": closefills[pid].append(row)
        elif kind=="REQUEST_CLOSE":
            requests[(pid,at)].append(dict(HeldSymbols=sorted({h["Symbol"] for h in held}),
                PendingOpenSymbols=sorted(set(pending.values())),FirstRecordedUnknownMarkAt=unknown.get(pid),
                LastRecordedKnownMarkAt=known.get(pid),EquityKnown=row["Equity"] is not None,
                FundingAuthorityKnown=row["FundingAuthorityKnown"],EventChainHash=row["EventChainHash"]))
    actual=C.defaultdict(list);missing=[]
    for pid,ep in episodes.items():
        op,cl=fills.get(pid,[]),closefills.get(pid,[])
        if len(op)==1 and key(op[0])==key(ep) and len(cl)==ep["Count"] and total(cl,"Units")==ep["Units"] and max(c["At"] for c in cl)==ep["ClosedAt"]:
            actual[key(ep)].append(pid)
        else: missing.append(pid)
    counts=C.Counter();admitted=C.defaultdict(list)
    for row in e.rows(arm+"-admissions"):
        counts[row["Decision"]]+=1
        if row["Decision"]=="ROBUST_FILL_DISTRIBUTION_REVALIDATION" and row["Admitted"]: admitted[key(row)].append(row)
    joined={};ambiguous=[];notfilled=0
    for k,rows in admitted.items():
        ids=actual.get(k,[])
        if len(rows)==len(ids)==1: joined[ids[0]]=rows[0]
        elif not ids: notfilled+=len(rows)
        else: ambiguous.append(dict(Symbol=k[0],At=k[1],Units=k[2],PositionIds=ids,AdmissionRows=len(rows)))
    groups=C.defaultdict(list)
    for pid,row in joined.items():
        ep=episodes[pid]
        groups[ep["Reason"]].append(dict(Id=pid,ExpectedNetEur=amount(row["MeanEur"]),
            LowerMeanEur=amount(row["LowerMeanEur"]),GrossEur=ep["GrossEur"],NetEur=ep["NetEur"],
            DistributionAuthority=row.get("DistributionAuthority"),DurationMs=ep["ClosedAt"]-ep["At"]))
    def expected(rows):
        return dict(**agg(rows),ExpectedNetEur=total(rows,"ExpectedNetEur"),LowerMeanEur=total(rows,"LowerMeanEur"),
                    GapEur=total(rows,"NetEur")-total(rows,"ExpectedNetEur"))
    remaining={};close_requests=C.defaultdict(list);occupied=[];managementrows=0
    for row in e.rows(arm+"-management"):
        managementrows+=1
        if row.get("Decision")=="REMAINING_DISTRIBUTION_OPERANDS": remaining[(row["Id"],row["At"])]=row["LowerMeanEur"]
        if row.get("Action") not in ("CLOSE","REDUCE"): continue
        pid,at=row["Id"],row["At"];ctx=requests.get((pid,at),[])
        close_requests[pid].append((row,ctx))
        alt,hold=row.get("CompetingSource"),remaining.get((pid,at))
        if row.get("Reason") in ("ECONOMIC_CONTINUATION","ALTERNATIVE_CAPITAL_PRODUCTIVITY") and alt is not None and hold is not None and amount(hold)>0 and len(ctx)==1:
            if alt["Symbol"] in set(ctx[0]["HeldSymbols"]+ctx[0]["PendingOpenSymbols"]):
                occupied.append(dict(PositionId=pid,At=at,Competitor=alt["Symbol"],HeldLowerEur=hold,Action=row["Action"],**ctx[0]))
    cases=[]
    for pid,ep in episodes.items():
        if ep["Reason"]!="CURRENT_MONETARY_SOURCE_UNKNOWN": continue
        req=[(r,c) for r,c in close_requests.get(pid,[]) if r.get("Reason")=="CURRENT_MONETARY_SOURCE_UNKNOWN" and r["At"]<=ep["ClosedAt"]]
        row,ctx=req[0] if len(req)==1 else (None,[])
        when=row["At"] if row is not None else None
        cases.append(dict(Book=arm,PositionId=pid,Symbol=ep["Symbol"],OpenedAt=ep["At"],CloseRequestedAt=when,
            ClosedAt=ep["ClosedAt"],RequestToFillMs=ep["ClosedAt"]-when if when is not None else None,
            GrossEur=ep["GrossEur"],NetEur=ep["NetEur"],UniqueRequest=len(req)==1,Context=ctx[0] if len(ctx)==1 else None,
            MissingOperand="UNCLASSIFIED_PUBLIC_COMPOSITE_MARK"))
    return dict(Arm=arm,Fragments=len(fs),Episodes=len(episodes),MoneyRows=moneyrows,ManagementRows=managementrows,
        AdmissionCounts=counts,OriginalByFragmentReason={r:agg(v) for r,v in byreason.items()},
        ExactFillIdentityMissing=missing,MatchedEpisodes=len(joined),UnmatchedEpisodeIds=sorted(set(episodes)-set(joined)),
        AdmittedRowsWithoutActualFill=notfilled,AmbiguousMatches=ambiguous,
        MatchedTotal=expected([r for rs in groups.values() for r in rs]),
        MatchedByTerminalReason={r:expected(v) for r,v in groups.items()},MatchedDetails=groups,
        OccupiedCompetitorRequests=occupied,SourceCases=cases)
def main(root,out):
    e=Estate(root)
    need((root/"revision.txt").read_text().strip()==REVISION and sha(root/"revision.txt")==e.manifest["revision.txt"],"original revision")
    s=e.load("summary.json")
    need(s["Study"]=="OWNER_NATIVE_COMPLEMENTARY_ECONOMIC_CONSUMPTION_1" and s["OriginalPoliciesReplayed"]==s["Orders"]==0,"scope")
    books=[reconcile(e,a,s) for a in ARMS];out.mkdir(parents=True,exist_ok=False)
    targets=C.defaultdict(set)
    for b in books:
        for c in b["SourceCases"]:
            for clock in (c["CloseRequestedAt"],c["ClosedAt"]):
                if clock is not None: targets[(c["Symbol"],clock)].add(c["Book"])
    write(out/"source-targets.json",[dict(Symbol=s,At=t,Books=sorted(bs)) for (s,t),bs in sorted(targets.items(),key=lambda x:(x[0][1],x[0][0]))])
    write(out/"details.json",books)
    compact=[]
    for b in books:
        compact.append({k:v for k,v in b.items() if k not in ("SourceCases","OccupiedCompetitorRequests","UnmatchedEpisodeIds","AmbiguousMatches","ExactFillIdentityMissing","MatchedDetails")}|dict(
            SourceCases=len(b["SourceCases"]),SourceUniqueRequests=sum(x["UniqueRequest"] for x in b["SourceCases"]),
            OccupiedCompetitorRequests=len(b["OccupiedCompetitorRequests"]),UnmatchedEpisodes=len(b["UnmatchedEpisodeIds"]),
            AmbiguousMatches=len(b["AmbiguousMatches"]),ExactFillIdentityMissing=len(b["ExactFillIdentityMissing"])))
    result=dict(Study="OWNER_NATIVE_ECONOMIC_REALIZATION_READBACK_1",SourceCommit=SOURCE,OriginalRevision=REVISION,
        CheckedFiles=e.checked,Books=compact,SourceTargets=len(targets),Orders=0,SourceBrokerRequests=0,
        OriginalPoliciesReplayed=0,CloudActivated=False,HistoricalAuthorityCertified=False,CounterfactualSavingsCertified=False)
    write(out/"summary.json",result)
    print("REALIZATION_READBACK "+json.dumps({k:v for k,v in result.items() if k!="CheckedFiles"},default=str,sort_keys=True),flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("source",type=Path);a.add_argument("out",type=Path)
    v=a.parse_args();main(v.source,v.out)
