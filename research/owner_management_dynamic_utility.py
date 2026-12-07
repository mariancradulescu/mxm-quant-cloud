"""Only original terminal receipts and previously qualified compact monetary labels.
No recalculation of old labels, original policy replay or broker acquisition."""
import argparse,gzip,json,os,subprocess
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .custody import unseal_new
from .custody_new import derive_recipient
from .owner_frozen_risk_decimal_oracle import blob
from . import owner_frozen_risk_equity_stage_readback as original
from . import owner_frozen_lifecycle_cause_readback as lifecycle
STUDY="OWNER_MANAGEMENT_DYNAMIC_UTILITY_1"
REG=Path("ops/management-dynamic-utility-20261207.json")
OUT=Path("evidence/management-dynamic-utility")
ROOT="evidence/frozen-management-value"
def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["PriorRun"]==47715032266 and p["OriginalRun"]==int(original.RUN) and
        p["SourceSha256"]==original.SOURCE and p["ProtocolSha256"]==original.PROTOCOL and
        p["Target"]=="REALIZED_POLICY_CONTINUATION_VS_LIQUIDATE_NOW" and p["MinimumEntryDays"]==p["MinimumEpisodes"]==5 and
        p["FitClock"]=="UTC_DAY_START_STRICTLY_PRIOR_AVAILABLE" and p["RidgePenalty"]=="0.1" and
        p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        not p["CloudActivated"] and not p["IndependentConfirmation"] and not p["PortfolioEconomicEffectCertified"] and
        len(p["Pins"])==4 and {(x["Cost"],x["Book"]) for x in p["Pins"]}==set(lifecycle.CHECKPOINTS) and
        sum(x["Qualified"] for x in p["Pins"])==22487,"DYNAMIC_REGISTRATION")
    return p
def restore(work,cost,book):
    p=check();pin=next(x for x in p["Pins"] if (x["Cost"],x["Book"])==(cost,book))
    ref,_,manifestsha,_,n=original.PINS[cost];root=f"evidence/independent-net-component-S{cost}"
    cert=json.loads(original.get(root+"/bounded-custody-receipt.json",ref))
    need(cert["OriginalRun"]==int(original.RUN) and cert["Cost"]==cost and cert["OriginalPoliciesReplayed"]==0 and
        cert["AllMemberCrcVerified"] and cert["AllRemoteBlobSha256Verified"] and len(cert["Files"])==n and
        cert["Orders"]==0 and not cert["CloudActivated"],"DYNAMIC_ORIGINAL_CERT")
    by={x["Path"]:x for x in cert["Files"]};need(len(by)==n,"DYNAMIC_ORIGINAL_ROSTER")
    def member(name):
        path=root+"/"+name;row=by[path];raw=original.get(path,ref)
        need(len(raw)==row["Bytes"] and original.digest(raw)==row["Sha256"],"DYNAMIC_ORIGINAL_MEMBER")
        return raw
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    public=json.loads(member("protected/checkpoint-receipt.json"));cipher=member("protected/manifest.sealed")
    need(original.digest(cipher)==public["ManifestCipherSha256"]==manifestsha,"DYNAMIC_ORIGINAL_MANIFEST_SHA")
    m=json.loads(gzip.decompress(unseal_new(cipher,key,original.RUN)))
    need(m=={k:v for k,v in public.items() if k!="ManifestCipherSha256"} and m["Complete"] and
        m["RunId"]==original.RUN and m["Study"]==original.STUDY and m["SourceSha256"]==original.SOURCE and
        m["ProtocolSha256"]==original.PROTOCOL and m["Orders"]==0 and not m["CloudActivated"],"DYNAMIC_ORIGINAL_MANIFEST")
    path=f"checkpoints/{lifecycle.END}/{original.BOOKS[book]}.json"
    row=next(x for x in m["Files"] if x["Path"]==path)
    need((row["Sha256"],row["Bytes"],len(row["Parts"]))==lifecycle.CHECKPOINTS[cost,book],"DYNAMIC_CHECKPOINT_PIN")
    work.mkdir(parents=True,exist_ok=False)
    lifecycle.restore_file(lambda name:member("protected/"+name),row,work/"checkpoint.json",key,original.RUN)
    ref2=pin["Commit"];raw=original.get(ROOT+"/summary.json",ref2)
    need(blob(raw)==pin["SummaryBlob"],"DYNAMIC_PRIOR_SUMMARY")
    d=json.loads(raw)
    need(d["Study"]=="OWNER_FROZEN_MANAGEMENT_VALUE_1" and d["QualifiedLabels"]==pin["Qualified"] and
        d["PreviousCashLabelsUnchanged"] and d["Binding"]["CheckpointSha256"]==row["Sha256"] and
        d["ProtectedWitnessSha256"]==pin["WitnessSha256"] and d["OriginalPoliciesReplayed"]==d["SourceBrokerRequests"]==d["Orders"]==0 and
        not d["CloudActivated"],"DYNAMIC_PRIOR_SUMMARY_BINDING")
    (work/"prior-summary.json").write_bytes(raw)
    root2=ROOT+"/protected";raw=original.get(root2+"/checkpoint-receipt.json",ref2)
    need(blob(raw)==pin["ReceiptBlob"],"DYNAMIC_PRIOR_RECEIPT")
    receipt=json.loads(raw);cipher=original.get(root2+"/manifest.sealed",ref2)
    need(original.digest(cipher)==receipt["ManifestCipherSha256"]==pin["ManifestSha256"],"DYNAMIC_PRIOR_MANIFEST_SHA")
    m2=json.loads(gzip.decompress(unseal_new(cipher,key,str(p["PriorRun"]))))
    need(m2=={k:v for k,v in receipt.items() if k!="ManifestCipherSha256"} and m2["Complete"] and
        m2["RunId"]==str(p["PriorRun"]) and m2["Study"]==d["Study"] and m2["SourceSha256"]==original.SOURCE and
        m2["ProtocolSha256"]==original.PROTOCOL and m2["Orders"]==0 and not m2["CloudActivated"] and len(m2["Files"])==1,"DYNAMIC_PRIOR_MANIFEST")
    w=m2["Files"][0];need(w["Path"]=="management-qualified-individual.json" and w["Sha256"]==pin["WitnessSha256"],"DYNAMIC_PRIOR_WITNESS")
    lifecycle.restore_file(lambda name:original.get(root2+"/"+name,ref2),w,work/"prior.json",key,str(p["PriorRun"]))
    public,_=derive_recipient(key);(work/"recipient.pem").write_bytes(public)
    write(work/"binding.json",dict(Pin=pin,OriginalCustodyCommit=ref,OriginalManifestSha256=manifestsha,CheckpointPath=path,
        CheckpointSha256=row["Sha256"],CheckpointBytes=row["Bytes"],CheckpointParts=len(row["Parts"]),
        SourceSha256=original.SOURCE,ProtocolSha256=original.PROTOCOL,OriginalPoliciesReplayed=0,SourceBrokerRequests=0))
def evaluate(work,cost,book,dll):
    p=check();pin=next(x for x in p["Pins"] if (x["Cost"],x["Book"])==(cost,book));binding=read(work/"binding.json")
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"DYNAMIC_NO_CREDENTIALS")
    need(binding["Pin"]==pin and sha(work/"checkpoint.json")==lifecycle.CHECKPOINTS[cost,book][0] and
        sha(work/"prior.json")==pin["WitnessSha256"] and blob((work/"prior-summary.json").read_bytes())==pin["SummaryBlob"],"DYNAMIC_BINDING")
    old=read(work/"prior-summary.json");dest=work/"native.json"
    subprocess.run(["dotnet",str(dll),str(work/"checkpoint.json"),str(work/"prior.json"),original.BOOKS[book],str(dest)],check=True)
    d=read(dest)
    need(d["Id"]==old["Id"]==original.BOOKS[book] and d["TerminalLedgerEventHash"]==old["TerminalLedgerEventHash"] and
        d["PriorLabels"]==old["StrictLabels"] and d["Qualified"]==old["QualifiedLabels"]==pin["Qualified"] and
        d["OriginalGlobalParity"]==d["OriginalGlobalRoster"] and d["PolicyUnchanged"] and
        d["OriginalPoliciesReplayed"]==d["SourceBrokerRequests"]==d["Orders"]==0 and
        not d["CloudActivated"] and not d["IndependentConfirmation"] and not d["PortfolioEconomicEffectCertified"],"DYNAMIC_RESULT_BINDING")
    OUT.mkdir(parents=True,exist_ok=True)
    m=seal_files([(Path(str(dest)+".private"),Path("causal-states-and-forecasts.json"))],OUT/"protected",
        (work/"recipient.pem").read_bytes(),os.environ["GITHUB_RUN_ID"],STUDY,original.SOURCE,protocol_sha=original.PROTOCOL)
    d.update(Study=STUDY,Cost=cost,Book=book,Binding=binding,Registration=p,ProtectedWitnessSha256=m["Files"][0]["Sha256"])
    write(OUT/"summary.json",d)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","restore","evaluate"]);a.add_argument("--work",type=Path)
    a.add_argument("--cost",type=int,choices=[0,2]);a.add_argument("--book",type=int,choices=[0,1]);a.add_argument("--dll",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="restore":restore(v.work,v.cost,v.book)
    else:evaluate(v.work,v.cost,v.book,v.dll)
