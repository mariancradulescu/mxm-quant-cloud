"""New causal monetary decision evaluation from conserved labels; no label/book replay."""
import argparse,gzip,hashlib,json,os,shutil,subprocess
from pathlib import Path
from decimal import Decimal
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .custody import unseal_new
REG=Path("ops/remaining-causal-method-value-20261212.json")
STUDY="OWNER_REMAINING_CAUSAL_METHOD_VALUE_1"
OUT=Path("evidence/remaining-causal-method-value")
NATIVE=Path("research/RemainingDecisionStudy/bin/Release/net10.0/Mxm.Replay.dll")
def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["SourceSha256"]=="8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4" and
        p["TargetCommit"]=="a517f74ca3245e5df34bea30bb0ac4133a67afd2" and p["TargetRun"]=="48879941673" and
        p["TargetCheckpointBlob"]=="0896303a20fa5ed0f4ef83bc13089f166f616667" and
        p["HourlyCommit"]=="1bafa4b5b47752ce30d17232e1fba44bf35a367c" and p["HourlyRun"]=="48875077986" and
        p["HourlyCheckpointBlob"]=="31b703045f70b7e1bd6c9aa48ccc070d1800bc31" and
        p["HistoricalCommit"]=="34aee96a0ab1fd2b1e68c821092e9903a78d0d9b" and
        p["HistoricalManifestBlob"]=="e8b1e7942c8c06136ac8fe4f92aa49b511ab228d" and
        p["MinimumOrigins"]==24 and p["MinimumDays"]==5 and not any(p[k] for k in (
            "OriginalLabelsRegenerated","OriginalBooksReplayed","SourceBrokerRequests","Orders","CloudActivated",
            "CommonCapitalOpportunityPriced","PortfolioProfitMeasured","IndependentConfirmation")),"DECISION_REGISTERED_SCOPE")
    return p
def gitbytes(commit,path,blob=None):
    if blob is not None:need(subprocess.check_output(["git","rev-parse",commit+":"+path],text=True).strip()==blob,"DECISION_GIT_BLOB")
    return subprocess.check_output(["git","show",commit+":"+path])
def parse(raw):return json.loads(raw,parse_float=Decimal)
def checkpoint(p,work,kind,key):
    commit=p[kind+"Commit"];run=p[kind+"Run"]
    label="intrahour" if kind=="Target" else "recovered"
    root="evidence/"+label+"-held-action-labels-protected"
    r=parse(gitbytes(commit,root+"/checkpoint-receipt.json",p[kind+"CheckpointBlob"]))
    need(r["Study"]==("OWNER_INTRAHOUR_HELD_ACTION_LABELS_1" if kind=="Target" else "OWNER_RECOVERED_HELD_ACTION_LABELS_1") and r["RunId"]==run and r["SourceSha256"]==p["SourceSha256"] and r["Complete"] and r["ExpectedFiles"]==8 and
        r["Schema"]=="MXM_BOUNDED_FILE_CHECKPOINT_V1" and r["Orders"]==0 and not r["CloudActivated"],"DECISION_CHECKPOINT_SOURCE")
    need({f["Path"] for f in r["Files"]}=={policy+"-S"+str(cost)+suffix+".json" for policy in
        ("CONTEXT_EXPANDING_FLAT_UTILITY_RISK","CONTEXT_EXPANDING_REGIME_UTILITY_RISK") for cost in (0,2) for suffix in ("","-prequential")},
        "DECISION_CHECKPOINT_LOGICAL_ROSTER")
    files={}
    for f in r["Files"]:
        if kind=="Hourly" and f["Path"].endswith("-prequential.json"):continue
        raw=bytearray()
        for part in f["Parts"]:
            need(Path(part["File"]).name==part["File"] and part["Offset"]==len(raw),"DECISION_PART_PATH_ORDER")
            cipher=gitbytes(commit,root+"/"+part["File"])
            need(hashlib.sha256(cipher).hexdigest()==part["CipherSha256"],"DECISION_CIPHER_HASH")
            block=gzip.decompress(unseal_new(cipher,key,run))
            need(len(block)==part["Bytes"] and hashlib.sha256(block).hexdigest()==part["PlainSha256"],"DECISION_PART_PLAIN")
            raw.extend(block)
        need(len(raw)==f["Bytes"] and hashlib.sha256(raw).hexdigest()==f["Sha256"],"DECISION_LOGICAL_PLAIN")
        target=work/(kind+"-"+f["Path"]);target.write_bytes(raw);files[f["Path"]]=target
    return files
def prepare(work):
    p=check();work.mkdir(parents=True,mode=0o700,exist_ok=False)
    for commit in (p["TargetCommit"],p["HourlyCommit"],p["HistoricalCommit"]):
        subprocess.run(["git","fetch","--no-tags","--depth=1","origin",commit],check=True)
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    targets=checkpoint(p,work,"Target",key);hourly=checkpoint(p,work,"Hourly",key)
    commit=p["HistoricalCommit"];root="evidence/native-remaining-action-labels"
    hashes={}
    for line in gitbytes(commit,root+"/SHA256SUMS",p["HistoricalManifestBlob"]).decode().splitlines():
        digest,name=line.split(maxsplit=1);name=name.removeprefix("*").removeprefix("./")
        need(name not in hashes and not Path(name).is_absolute() and ".." not in Path(name).parts,"DECISION_HISTORY_MANIFEST")
        hashes[name]=digest
    def old(name):
        raw=gitbytes(commit,root+"/"+name)
        need(hashlib.sha256(raw).hexdigest()==hashes[name],"DECISION_HISTORY_FILE")
        return raw
    provenance=parse(old("provenance.json"))
    need({s["Label"]:s["SourceSha256"] for s in provenance["Sources"]}["CURRENT_EXPOSED"]==p["SourceSha256"],"DECISION_HISTORY_SOURCE")
    summary=parse(old("summary.json"));history=list(hourly.values())
    for b in summary["Books"]:
        if b["Source"]!="CURRENT_EXPOSED":continue
        name=b["RowFile"];need(Path(name).name==name,"DECISION_HISTORY_PATH")
        target=work/("Historical-"+name);target.write_bytes(old(name));history.append(target)
    stems=[policy+"-S"+str(cost) for policy in
        ("CONTEXT_EXPANDING_FLAT_UTILITY_RISK","CONTEXT_EXPANDING_REGIME_UTILITY_RISK") for cost in (0,2)]
    target=[targets[s+".json"] for s in stems];scores=[targets[s+"-prequential.json"] for s in stems]
    need(len(history)==16,"DECISION_ALL_COMPATIBLE_HISTORY")
    manifest=dict(Study=STUDY,SourceSha256=p["SourceSha256"],Targets=[str(f.resolve()) for f in target],
        History=[str(f.resolve()) for f in history],OriginalScores=[str(f.resolve()) for f in scores],
        Hashes={str(f.resolve()):sha(f) for f in target+history+scores})
    write(work/"manifest.json",manifest)
    write(work/"binding.json",dict(Study=STUDY,RegistrationSha256=sha(REG),ManifestSha256=sha(work/"manifest.json"),
        NativeBinarySha256=sha(NATIVE),SourceSha256=p["SourceSha256"],Inputs=[dict(File=f.name,Sha256=sha(f)) for f in target+history+scores],
        OriginalLabelsRegenerated=False,OriginalBooksReplayed=False,SourceBrokerRequests=0))
def evaluate(work):
    check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"DECISION_CREDENTIAL_FREE")
    b=read(work/"binding.json")
    need(b["RegistrationSha256"]==sha(REG) and b["ManifestSha256"]==sha(work/"manifest.json") and
        b["NativeBinarySha256"]==sha(NATIVE),"DECISION_COMPUTE_BINDING")
    OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes());(OUT/"binding.json").write_bytes((work/"binding.json").read_bytes())
    status=subprocess.run(["dotnet",str(NATIVE.resolve()),str(work/"manifest.json"),str(OUT)])
    write(OUT/"study-status.json",dict(Study=STUDY,Complete=status.returncode==0,ExitCode=status.returncode,
        CommonCapitalOpportunityPriced=False,PortfolioProfitMeasured=False,IndependentConfirmation=False))
    if status.returncode:raise SystemExit(status.returncode)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
