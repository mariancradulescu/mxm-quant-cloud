"""Read existing public monetary distributions; no fitting or policy replay."""
import hashlib,json,pathlib,subprocess,sys
from decimal import Decimal
SOURCE="db2cdaa123a913c2fe0c3eb892513fb44c245ab1"
PREFIX="evidence/complete-cycle-joint-capital/"
BOOKS=("MIN_PROXY_PRIOR","JOINT_PRIOR","JOINT_MATCHED_PRIOR","JOINT_CONTEXT","JOINT_CYCLE","JOINT_CYCLE_MANAGEMENT")
def git_bytes(path):
    return subprocess.run(["git","show",SOURCE+":"+PREFIX+path],check=True,stdout=subprocess.PIPE).stdout
def prepare(root):
    root=pathlib.Path(root);root.mkdir(parents=True,exist_ok=True)
    subprocess.run(["git","fetch","--filter=blob:none","--no-tags","--depth=1","origin",SOURCE],check=True)
    paths=[];receipt=[]
    for book in BOOKS:
        index= json.loads(git_bytes(book+"-admissions-index.json"))
        # Fixed source-order sample: first, median and last shard, before
        # reading any outcomes. Covers six books; not a full-domain audit.
        for ordinal in sorted(set((0,len(index)//2,len(index)-1))):
            entry=index[ordinal];name=entry["File"]
            if pathlib.PurePosixPath(name).name!=name:raise ValueError("UTILITY_SOURCE_FILENAME")
            data=git_bytes(name)
            if hashlib.sha256(data).hexdigest()!=entry["Sha256"]:raise ValueError("UTILITY_SOURCE_SHA256")
            target=root/name;target.write_bytes(data);paths.append(str(target.resolve()))
            receipt.append(dict(Book=book,Shard=ordinal,File=name,Rows=entry["Rows"],Sha256=entry["Sha256"]))
    (root/"inputs.json").write_text(json.dumps(paths))
    (root/"selection.json").write_text(json.dumps(dict(SourceCommit=SOURCE,Selection="FIRST_MEDIAN_LAST_SHARD_EACH_BOOK",
        OutcomeIndependentSelection=True,SourceFiles=receipt,CompleteDistributionDomainAudited=False),indent=2))
def compare(root,out):
    root=pathlib.Path(root);out=pathlib.Path(out)
    old=json.loads((out/"utility-original.json").read_text(),parse_float=Decimal)
    new=json.loads((out/"utility-current.json").read_text(),parse_float=Decimal)
    key=lambda r:(r["SourceFile"],r["Row"])
    a={key(r):r for r in old["Results"]};b={key(r):r for r in new["Results"]}
    if a.keys()!=b.keys() or not a:raise ValueError("UTILITY_ROW_ROSTER")
    if any(a[k]["MeanEur"]!=b[k]["MeanEur"] or a[k]["PositiveProbability"]!=b[k]["PositiveProbability"] or
        a[k]["DownsideEur"]!=b[k]["DownsideEur"] for k in a):raise ValueError("UTILITY_MONETARY_ESTIMAND_CHANGED")
    logdiff=[abs(a[k]["ExpectedLog"]-b[k]["ExpectedLog"]) for k in a if a[k]["ExpectedLog"] is not None and b[k]["ExpectedLog"] is not None]
    result=dict(Schema="MXM_UTILITY_WEIGHT_NUMERIC_AUTHENTIC_COMPARISON_V1",SourceCommit=SOURCE,
        Selection=json.loads((root/"selection.json").read_text()),ComparedRows=len(a),
        MeanProbabilityQuantileExactlyUnchanged=True,
        RowsWithUnequalExactDayMass=sum(b[k]["DayMassRange"]!=0 for k in b),
        MaximumDayMassRelativeRange=str(max(b[k]["DayMassRelativeRange"] for k in b)),
        ChangedLowerMeanRows=sum(a[k]["LowerMeanEur"]!=b[k]["LowerMeanEur"] for k in a),
        ChangedHypotheticalGateRows=sum(a[k]["AdmissionGate"]!=b[k]["AdmissionGate"] for k in a),
        OriginalPositiveGates=sum(r["AdmissionGate"] for r in a.values()),
        CurrentPositiveGates=sum(r["AdmissionGate"] for r in b.values()),
        MaximumAbsoluteExpectedLogDifference=str(max(logdiff,default=Decimal(0))),
        PortfolioEconomicEffectCertified=False,FormalConfidenceCertified=False,
        EconomicReplays=0,SourceBrokerRequests=0,IndependentConfirmation=False,Orders=0,CloudActivated=False)
    (out/"utility-comparison.json").write_text(json.dumps(result,indent=2))
    print(json.dumps({k:v for k,v in result.items() if k!="Selection"}))
if __name__=="__main__":
    if sys.argv[1]=="prepare":prepare(sys.argv[2])
    elif sys.argv[1]=="compare":compare(sys.argv[2],sys.argv[3])
    else:raise ValueError("UTILITY_READBACK_PHASE")
