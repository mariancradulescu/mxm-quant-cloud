"""Read only protected compact states from authentic prior dynamic study."""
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
STUDY="OWNER_MANAGEMENT_FORECAST_EVENTS_1"
REG=Path("ops/management-forecast-events-20261207.json")
OUT=Path("evidence/management-forecast-events")
ROOT="evidence/management-dynamic-utility"
def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["PriorRun"]==47748385030 and p["SourceSha256"]==original.SOURCE and p["ProtocolSha256"]==original.PROTOCOL and
        len(p["Pins"])==4 and {(x["Cost"],x["Book"]) for x in p["Pins"]}==set(lifecycle.CHECKPOINTS) and
        sum(x["Qualified"] for x in p["Pins"])==22487 and sum(x["CausalMarks"] for x in p["Pins"])==35152 and
        p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==p["Orders"]==0 and not p["CloudActivated"] and
        not p["IndependentConfirmation"] and not p["PortfolioEconomicEffectCertified"],"EVENT_REGISTRATION")
    return p
def restore(work,cost,book):
    p=check();pin=next(x for x in p["Pins"] if (x["Cost"],x["Book"])==(cost,book))
    ref=pin["Commit"];work.mkdir(mode=0o700,parents=True,exist_ok=False)
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    raw=original.get(ROOT+"/summary.json",ref);need(blob(raw)==pin["SummaryBlob"],"EVENT_PRIOR_SUMMARY")
    d=json.loads(raw)
    need(d["Study"]=="OWNER_MANAGEMENT_DYNAMIC_UTILITY_1" and d["Qualified"]==pin["Qualified"] and
        d["CausalMarks"]==pin["CausalMarks"] and d["PathMarks"]==pin["PathMarks"] and d["ForecastChangeMarks"]==0 and
        d["ProtectedWitnessSha256"]==pin["WitnessSha256"] and d["OriginalPoliciesReplayed"]==d["SourceBrokerRequests"]==d["Orders"]==0 and
        not d["CloudActivated"] and not d["PortfolioEconomicEffectCertified"],"EVENT_PRIOR_BINDING")
    root=ROOT+"/protected";raw=original.get(root+"/checkpoint-receipt.json",ref)
    need(blob(raw)==pin["ReceiptBlob"],"EVENT_RECEIPT")
    receipt=json.loads(raw);cipher=original.get(root+"/manifest.sealed",ref)
    need(original.digest(cipher)==receipt["ManifestCipherSha256"]==pin["ManifestSha256"],"EVENT_MANIFEST_SHA")
    m=json.loads(gzip.decompress(unseal_new(cipher,key,str(p["PriorRun"]))))
    need(m=={k:v for k,v in receipt.items() if k!="ManifestCipherSha256"} and m["Complete"] and
        m["RunId"]==str(p["PriorRun"]) and m["Study"]==d["Study"] and m["SourceSha256"]==original.SOURCE and
        m["ProtocolSha256"]==original.PROTOCOL and m["Orders"]==0 and not m["CloudActivated"] and len(m["Files"])==1,"EVENT_MANIFEST")
    w=m["Files"][0];need(w["Path"]=="causal-states-and-forecasts.json" and w["Sha256"]==pin["WitnessSha256"] and w["Bytes"]==pin["Bytes"],"EVENT_WITNESS")
    lifecycle.restore_file(lambda name:original.get(root+"/"+name,ref),w,work/"prior.json",key,str(p["PriorRun"]))
    public,_=derive_recipient(key);(work/"recipient.pem").write_bytes(public)
def evaluate(work,cost,book,dll):
    p=check();pin=next(x for x in p["Pins"] if (x["Cost"],x["Book"])==(cost,book))
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"EVENT_NO_CREDENTIALS")
    need(sha(work/"prior.json")==pin["WitnessSha256"],"EVENT_INPUT_SHA")
    dest=work/"native.json"
    subprocess.run(["dotnet",str(dll),"--event-witness",str(work/"prior.json"),original.BOOKS[book],str(dest)],check=True)
    d=read(dest)
    need(d["Id"]==original.BOOKS[book] and d["Qualified"]==pin["Qualified"] and d["CausalMarks"]==pin["CausalMarks"] and
        d["OriginalPoliciesReplayed"]==d["SourceBrokerRequests"]==d["Orders"]==0 and d["PolicyUnchanged"] and
        not d["CloudActivated"] and not d["IndependentConfirmation"] and not d["PortfolioEconomicEffectCertified"],"EVENT_RESULT_BINDING")
    OUT.mkdir(parents=True,exist_ok=True)
    m=seal_files([(Path(str(dest)+".private"),Path("forecast-event-pairs.json"))],OUT/"protected",
        (work/"recipient.pem").read_bytes(),os.environ["GITHUB_RUN_ID"],STUDY,original.SOURCE,protocol_sha=original.PROTOCOL)
    d.update(Study=STUDY,Cost=cost,Book=book,Binding=pin,Registration=p,ProtectedWitnessSha256=m["Files"][0]["Sha256"])
    write(OUT/"summary.json",d)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","restore","evaluate"]);a.add_argument("--work",type=Path)
    a.add_argument("--cost",type=int,choices=[0,2]);a.add_argument("--book",type=int,choices=[0,1]);a.add_argument("--dll",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="restore":restore(v.work,v.cost,v.book)
    else:evaluate(v.work,v.cost,v.book,v.dll)
