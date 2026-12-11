"""Shared file/manifest preflight for the existing pooled-capital native consumer.
No quote, rate, monetary label or forecast is created or modified.
"""
import hashlib, re, subprocess
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .verified_research_cache import sha

VERSION="MXM_POOLED_CAPITAL_INPUT_CONTRACT_V1"
POP="CURRENT_EXPOSED"
CONSUMERS={
 "src/Mxm.Replay/IntegratedEconomicReplay.PooledActionCapital.cs":"022776207fd18696160fa82c454d2614e5bb8c09",
 "src/Mxm.Replay/IntegratedEconomicReplay.ExecutionUtility.cs":"45786216fd22db5475b5f4046bef2eb7d3402caa",
 "research/JointNetCapital/Program.cs":"79c16794a23495379d3a5851e569e9f1fb86aa48",
}
CONTEXT=("CONTEXT_EXPANDING_FLAT_UTILITY_RISK","CONTEXT_EXPANDING_REGIME_UTILITY_RISK")
KINDS={
 "executable-action-native-maturity":(("targets","forecasts"),()),
 "native-execution-utility":(("supported-refusals",),("ACTION_PRIOR_UTILITY_RISK","ACTION_LOCAL_RISK","ACTION_RELATIONAL_UTILITY_RISK")),
 "native-pooled-action-capital":(("identities","stop-quote-witnesses"),("POOLED_ALL_UTILITY_RISK","POOLED_SELECTED_UTILITY_RISK")),
}
def code_binding():
    for path,blob in CONSUMERS.items():
        need(subprocess.check_output(["git","hash-object",path],text=True).strip()==blob,"INPUT_CONTRACT_CONSUMER_VERSION")
    dispatch=Path("research/JointNetCapital/Program.cs").read_text()
    need('"--pooled-action-capital"' in dispatch and "RunPooledActionCapital" in dispatch,"INPUT_CONTRACT_DISPATCH")
    return dict(CONSUMERS)

def required(root,population=POP):
    need(root in KINDS and population==POP,"INPUT_CONTRACT_SCOPE")
    prefixes,books=KINDS[root]
    result={population+"/"+p+"-index.json" for p in prefixes}
    result.update(population+"/book-"+p+"-S"+str(c)+".json" for p in books for c in (0,2))
    if root=="native-pooled-action-capital":
        result.update(("summary.json","registration.json","revision.txt",population+"/summary.json"))
    return result

def require_roster(names,base,root,population=POP):
    need(len(names)==len(set(names)),"INPUT_CONTRACT_DUPLICATE_GIT_PATH")
    relative={str(Path(n).relative_to(base)) for n in names}
    missing=(required(root,population)|{"SHA256SUMS"})-relative
    need(not missing,"INPUT_CONTRACT_MISSING_FILES:"+",".join(sorted(missing)))
    return sorted(required(root,population))

def manifest(root):
    entries={}
    for line in (root/"SHA256SUMS").read_text().splitlines():
        bits=line.split(maxsplit=1)
        need(len(bits)==2 and re.fullmatch(r"[a-f0-9]{64}",bits[0]) is not None,"INPUT_CONTRACT_MANIFEST_LINE")
        name=bits[1].removeprefix("*").removeprefix("./")
        p=Path(name)
        need(not p.is_absolute() and ".." not in p.parts and name not in entries,"INPUT_CONTRACT_MANIFEST_PATH")
        entries[name]=bits[0]
    return entries

def verify_selected(root,kind):
    need(all((root/n).is_file() for n in required(kind)),"INPUT_CONTRACT_RESTORED_REQUIRED")
    hashes=manifest(root);files={};counts={}
    def verified(name):
        need(name in hashes and (root/name).is_file() and sha(root/name)==hashes[name],"INPUT_CONTRACT_FILE_SHA:"+name)
        files[name]=dict(File=name,Sha256=hashes[name],Bytes=(root/name).stat().st_size)
        return root/name
    def shards(prefix):
        index=read(verified(POP+"/"+prefix+"-index.json"))
        need(type(index) is list,"INPUT_CONTRACT_INDEX_TYPE")
        names=set();rows=0
        for part in index:
            need(type(part) is dict and set(part)=={"File","Rows","Sha256"} and type(part["Rows"]) is int and
                part["Rows"]>=0 and Path(part["File"]).name==part["File"] and part["File"] not in names and
                part["File"].startswith(prefix+"-") and part["File"].endswith(".json"),"INPUT_CONTRACT_SHARD")
            names.add(part["File"]);name=POP+"/"+part["File"]
            path=verified(name);need(sha(path)==part["Sha256"],"INPUT_CONTRACT_INDEX_SHA")
            data=read(path)
            need(type(data) is list and len(data)==part["Rows"],"INPUT_CONTRACT_INDEX_ROWS")
            rows+=len(data)
        counts[prefix]=rows
    for p in KINDS[kind][0]:shards(p)
    for n in required(kind):verified(n)
    if kind=="native-pooled-action-capital":
        p=read(root/POP/"summary.json")
        need(p["DistinctIdentities"]==counts["identities"] and p["RiskWitnesses"]==counts["stop-quote-witnesses"],
            "INPUT_CONTRACT_POPULATION_COUNTS")
    return dict(Kind=kind,Counts=counts,Files=[files[n] for n in sorted(files)],ManifestSha256=sha(root/"SHA256SUMS"))

def prepared(work,m,p):
    need(m["Study"]==p["Study"] and len(m["Sources"])==1 and m["Sources"][0]["Label"]==POP and
        m["Sources"][0]["SourceSha256"]==p["SourceSha256"],"INPUT_CONTRACT_PREPARED_SCOPE")
    source=m["Sources"][0]
    need(sha(Path(source["Source"]))==p["SourceSha256"] and Path(source["Plan"]).is_file() and
        Path(source["TickDirectory"]).is_dir() and any(Path(source["TickDirectory"]).iterdir()),"INPUT_CONTRACT_SOURCE")
    groups=[]
    for field,kind in (("FrozenDirectory","executable-action-native-maturity"),("PreviousBooks","native-execution-utility"),
                       ("ReadbackDirectory","native-pooled-action-capital")):
        groups.append(verify_selected(Path(m[field]),kind))
    counts={x["Kind"]:x["Counts"] for x in groups}
    rb=read(Path(m["ReadbackDirectory"])/POP/"summary.json")
    need(rb["SourceSha256"]==p["SourceSha256"] and rb["Appearances"]==counts["executable-action-native-maturity"]["forecasts"]==
        counts["executable-action-native-maturity"]["targets"],"INPUT_CONTRACT_SOURCE_POPULATION")
    comparisons=[]
    for field,policies in (("GeometryComparisonDirectory",("GEOMETRY_FLAT_UTILITY_RISK","GEOMETRY_KERNEL_UTILITY_RISK")),
        ("ContextComparisonDirectory",CONTEXT),("FxComparisonDirectory",CONTEXT)):
        root=Path(m[field]);hashes=manifest(root)
        for policy in policies:
            for cost in (0,2):
                name=POP+"/book-"+policy+"-S"+str(cost)+".json"
                need(name in hashes and sha(root/name)==hashes[name],"INPUT_CONTRACT_COMPARISON_SHA:"+name)
                book=read(root/name)
                need(book["Policy"]==policy and book["Cost"]==cost and type(book["Closed"]) is list,
                    "INPUT_CONTRACT_COMPARISON_ID")
                comparisons.append(dict(Role=field,File=name,Sha256=hashes[name]))
    root=Path(m["ContextComparisonDirectory"])
    for prefix in ("scores",):
        idx=read(root/POP/(prefix+"-index.json"));total=0
        hashes=manifest(root)
        for x in idx:
            name=POP+"/"+x["File"]
            need(Path(x["File"]).name==x["File"] and name in hashes and
                sha(root/name)==hashes[name]==x["Sha256"] and len(read(root/name))==x["Rows"],"INPUT_CONTRACT_SCORE_INDEX")
            total+=x["Rows"]
        need(total==p["ExpectedMatchedScores"],"INPUT_CONTRACT_EXACT_SCORE_COUNT")
    need(sha(Path(m["RecoveredFxWitness"]))==m["RecoveredFxSha256"],"INPUT_CONTRACT_FX_WITNESS_HASH")
    return dict(Contract=VERSION,ConsumerBlobs=code_binding(),Population=POP,SourceSha256=p["SourceSha256"],
        Archives=groups,Comparisons=comparisons,FrozenScores=total,PreparedDependenciesVerified=True,
        NumericalSemanticsChanged=False,EarlierSourceRestored=False,Orders=0,SourceBrokerRequests=0)
