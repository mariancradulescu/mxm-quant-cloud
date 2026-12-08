"""Read authentic immutable results and diagnose REDUCE support; never replay a policy."""
import argparse,collections,hashlib,json,math,os,subprocess
from decimal import Decimal,ROUND_CEILING
from pathlib import Path
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .decode import need
SRC="34aee96a0ab1fd2b1e68c821092e9903a78d0d9b"
def load(path):return json.loads(Path(path).read_bytes(),parse_float=Decimal)
def emit(tag,obj):print(tag,json.dumps(obj,default=str,separators=(",",":")),flush=True)
def verify(root):
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=root,stdout=subprocess.DEVNULL,check=True)
def geometry(root):
    groups=collections.defaultdict(list);counts=collections.Counter()
    fields=("Source","Cost","Symbol","Side","OpenedAt","Origin","At","HorizonHours","OriginalUnits","MinimumUnits","UnitStep","EntryPrice","Stop","Target","CurrentExitSide")
    def row_counts(r):
        n,m,s=(Decimal(r[k]) for k in ("OriginalUnits","MinimumUnits","UnitStep"))
        need(m>0 and s>0 and n>=m and n%s==0,"INVALID_CONTRACT_GRID")
        smallest=(m/s).to_integral_value(rounding=ROUND_CEILING)*s
        legal=n>=2*smallest
        reductions=[a for a in r["Actions"] if a["ClosedUnits"]>0 and a["ResidualUnits"]>0]
        labels=[a["Label"] for a in reductions if a.get("Label") is not None]
        if reductions:need(legal,"REDUCE_OUTSIDE_CONTRACT_GRID")
        return {"States":1,"AtMinimum":int(n==m),"NoLegalReduce":int(not legal),
                "LegalReduce":int(legal),"EnumeratedReduce":int(bool(reductions)),
                "LabeledReduce":int(bool(labels)),
                "FundedNetReduce":int(any(l.get("FutureSignedFunding") is not None and l.get("IncrementalNet") is not None for l in labels))}
    for source in ("CURRENT_EXPOSED","EARLIER_13W_EXPOSED"):
        for model in ("ACTION_PRIOR","ACTION_LOCAL","ACTION_RELATIONAL"):
            for variant in ("RISK","UTILITY_RISK"):
                for cost in (0,2):
                    policy=model+"_"+variant
                    for r in load(root/f"{source}-{policy}-S{cost}.json"):
                        need(r["Source"]==source and r["Policy"]==policy and r["Cost"]==cost,"SOURCE_IDENTITY")
                        counts[r["Status"]]+=1
                        if r["Status"]!="ACTION_DOMAIN_EVALUATED":continue
                        key=tuple(r[k] for k in fields);groups[key].append(r)
    need(sum(len(v) for v in groups.values())==1834 and len(groups)==1410,"HELD_ROSTER_MISMATCH")
    all_c=collections.Counter();unique_c=collections.Counter();by=collections.defaultdict(collections.Counter)
    for k,rows in groups.items():
        facts=[row_counts(r) for r in rows]
        need(all(x==facts[0] for x in facts),"GEOMETRY_IDENTITY_CONFLICT")
        for f in facts:all_c.update(f)
        unique_c.update(facts[0]);by[(k[0],k[1],k[2])].update(facts[0])
    return {"SourceCommit":SRC,"Statuses":dict(counts),"Appearances":dict(all_c),"Unique":dict(unique_c),
            "BySourceCostSymbol":[dict(Source=k[0],Cost=k[1],Symbol=k[2],**v) for k,v in sorted(by.items())],
            "OriginalPoliciesReplayed":0,"OriginalLabelsRegenerated":0,"SourceBrokerRequests":0,"Orders":0,"CloudActivated":False}
def read(root,out):
    need(os.environ.get("GITHUB_REPOSITORY")=="mariancradulescu/mxm-quant-cloud","REPOSITORY")
    out.mkdir(parents=True,exist_ok=False)
    verified_download(16168022150,48059905589,"6707be8f1f7cb28502c16bebe29b9984c33494ac0c376c378c0f8c15730f1120",out/"regime")
    verified_download(16167248294,48060970491,"48516d4f96aa4169688901b65e425d816bb963e824f4bf2ef7c35a187a8321fb",out/"held")
    for d in (out/"regime",out/"held",root):verify(d)
    s=load(out/"regime"/"summary.json")
    need(s["Study"]=="OWNER_NATIVE_REGIME_COMPONENT_CALIBRATION_1" and all(s[k]==0 for k in ("OriginalPoliciesReplayed","OriginalLabelsRegenerated","OriginalPredictorsRefitted","SourceBrokerRequests","Orders")) and not s["CloudActivated"],"REGIME_SCOPE")
    need(len(s["Sources"])==2 and all(len(x["Books"]["Policies"])==4 and x["RegimeComponentCalibration"] for x in s["Sources"]),"REGIME_ROSTER")
    def compact(x,depth=0):
        if depth>5:return None
        if isinstance(x,dict):return {k:compact(v,depth+1) for k,v in x.items() if not isinstance(v,list) or len(v)<=12}
        if isinstance(x,list):return [compact(v,depth+1) for v in x]
        return x
    for a in s["Sources"]:
        for name in ("OriginalBooks","Books"):
            emit("REGIME_BOOKS",{"Source":a["Source"],"Kind":name,"Policies":compact(a[name]["Policies"])})
    h=load(out/"held"/"summary.json")
    need(h["Study"]=="OWNER_MATURE_HELD_MATCHED_PROPOSALS_1" and h["Appearances"]==1834 and h["Unique"]==1410 and h["MatchedReviews"]==1170 and h["ReductionReviews"]==0 and h["OriginalPoliciesReplayed"]==h["OriginalLabelsRegenerated"]==h["Orders"]==h["SourceBrokerRequests"]==0 and not h["CloudActivated"],"HELD_SCOPE")
    emit("HELD_AUTHENTIC",h)
    g=geometry(root);emit("HELD_GEOMETRY",g)
    (out/"geometry.json").write_text(json.dumps(g,default=str,indent=2)+"\n")
    # Keep only receipts and their original immutable summary bytes, not large original output copies.
    receipt=out/"receipt";receipt.mkdir()
    for name in ("regime","held"):
        (receipt/(name+"-summary.json")).write_bytes((out/name/"summary.json").read_bytes())
    (receipt/"geometry.json").write_bytes((out/"geometry.json").read_bytes())
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("root",type=Path);a.add_argument("out",type=Path);v=a.parse_args();read(v.root,v.out)
