"""Distinct NET-prior attribution and funding-execution correction. GitHub only."""
import argparse,hashlib,json,os,subprocess,urllib.request
from pathlib import Path
from . import owner_information_sufficiency as source
from .decode import need
from .merge_eur_scenarios import read
from .verified_research_cache import sha
REG=Path("ops/joint-net-attribution-20261207.json")
OUT=Path("evidence/joint-net-attribution")
REPO="mariancradulescu/mxm-quant-cloud"
MODES=["NET_PRIOR","NET_PRIOR_CONTEXT_GRID","NET_CONTEXT_PRIOR_GRID","NET_PRIOR_FIXED_PRICE","NET_CONTEXT_FIXED_PRICE","NET_LONG_PRIOR","NET_SHORT_PRIOR","ENDPOINT_PRIOR_FUND_SEPARATED"]
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_JOINT_NET_ATTRIBUTION_1" and p["SourceSha256"]==source.check()["SourceSha256"] and
        p["MinimumRows"]==24 and p["MinimumDays"]==5 and p["TrainingMaturedMax"]==168 and
        p["GeometryQuantiles"]==[.25,.5,.75] and p["NewCommonBookPolicies"]==MODES and p["Costs"]==[0,2] and
        p["InitialCapitalEur"]==300 and p["ContextKernelUnchanged"] and p["UncertaintyRuleUnchanged"] and
        p["OriginalCompletedPolicyBooksReplayed"]==0 and p["SourceBrokerRequests"]==p["Orders"]==0 and
        p["AllPeriodsAlreadyExposed"] and not p["IndependentConfirmation"] and not p["CloudActivated"] and
        not p["Promotion"] and not p["OptimizerSelectedFromNewOutcomes"],"NET_ATTRIBUTION_REGISTRATION")
    return p
def get(url):
    request=urllib.request.Request(url,headers={"User-Agent":"MXM-source-bound-frozen-witness-readback"})
    with urllib.request.urlopen(request,timeout=180) as response:return response.read()
def gitblob(data):return hashlib.sha1(b"blob "+str(len(data)).encode()+b"\0"+data).hexdigest()
def prepare(work):
    p=check();source.prepare(work)
    frozen=work/"frozen";frozen.mkdir()
    api="https://api.github.com/repos/"+REPO+"/contents/evidence/joint-net-capital?ref="+p["FrozenEvidenceCommit"]
    entries=json.loads(get(api));wanted={e["name"]:e for e in entries if e["name"]=="summary.json" or e["name"].startswith("book-") and e["name"].endswith(".json")}
    need(len(wanted)==9,"NINE_IMMUTABLE_FROZEN_WITNESSES")
    receipts=[]
    for name,e in sorted(wanted.items()):
        need(e["type"]=="file" and "/" not in name and e["path"]=="evidence/joint-net-capital/"+name,"FROZEN_WITNESS_PATH")
        data=get("https://raw.githubusercontent.com/"+REPO+"/"+p["FrozenEvidenceCommit"]+"/"+e["path"])
        need(gitblob(data)==e["sha"],"FROZEN_WITNESS_GIT_BLOB")
        (frozen/name).write_bytes(data);receipts.append(dict(Name=name,Blob=e["sha"],Sha256=sha(frozen/name)))
    need(wanted["summary.json"]["sha"]==p["FrozenSummaryBlob"] and wanted["book-NET_CONTEXT-S2.json"]["sha"]==p["FrozenContextS2Blob"],"OWNER_FROZEN_BLOB_BINDING")
    (frozen/"receipts.json").write_text(json.dumps(receipts,indent=2)+"\n")
def evaluate(work):
    p=check();b=read(work/"binding.json");src=Path(b["Source"]);plan=work/"information-plan.json";frozen=work/"frozen"
    need(sha(src)==p["SourceSha256"] and sha(plan)==b["PlanSha256"],"ATTRIBUTION_INPUT_BINDING")
    for r in read(frozen/"receipts.json"):need(sha(frozen/r["Name"])==r["Sha256"] and gitblob((frozen/r["Name"]).read_bytes())==r["Blob"],"FROZEN_BYTES_CHANGED")
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"ATTRIBUTION_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True)
    (OUT/"registration.json").write_bytes(REG.read_bytes());(OUT/"frozen-witness-receipts.json").write_bytes((frozen/"receipts.json").read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),"--net-attribution",str(plan),str(src),str(frozen),str(OUT/"summary.json")],check=True)
    d=read(OUT/"summary.json")
    need(d["Study"]==p["Study"] and d["SourceSha256"]==p["SourceSha256"] and d["ProtocolSha256"]==sha(plan) and
        d["RegistrationSha256"]==sha(REG) and d["OriginalCompletedPolicyBooksReplayed"]==0 and
        d["Orders"]==d["SourceBrokerRequests"]==0 and not d["GlobalDrawdownCertified"] and not d["IndependentConfirmation"] and
        not d["CloudActivated"],"ATTRIBUTION_RESULT_BINDING")
    books=d["CommonBooks"]["Policies"]
    need(len(books)==16 and sorted((r["Policy"],r["Cost"]) for r in books)==sorted((m,c) for m in MODES for c in (0,2)),"ONLY_REGISTERED_NEW_POLICY_BOOKS_EXECUTED")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
