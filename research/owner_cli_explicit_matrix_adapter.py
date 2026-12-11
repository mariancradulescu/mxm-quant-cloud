"""Use accepted preserved official metadata to verify the optimizer adapter.
No CLI, real credentials, algorithm execution or optimizer invocation.
"""
import argparse,hashlib,json,os,subprocess
from pathlib import Path
from . import cli_current_product_contract as current
from .cli_optimizer_adapter_v5 import compile_parameters
from .cli_historical_contract_v2 import require
from .owner_earlier_lifecycle_digest_recovery import verified_download
REG=Path("ops/cli-explicit-matrix-adapter-20261211.json")
def check():
    p=json.loads(REG.read_text())
    require(p=={"Study":"OWNER_CLI_EXPLICIT_MATRIX_ADAPTER_1","Artifact":[16489139778,48719685409,"91a075d1dbf71de029f60ef2c33ec272c1076844dd12f904f07ded215fc29ae9"],"MetadataSha256":"32ba25289dbfe6396ed023d5d8d194b43f7db29fb90993d7e584915df3e41d33","Parameters":24,"AbsentDefaults":14,"ReviewOnly":True,"Orders":0,"CloudActivated":False},"CLI_EXPLICIT_ADAPTER_REGISTRATION")
    return p
def run(work,out):
    p=check()
    require(not any(os.environ.get(k) for k in ("R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_OAUTH_PAIR_V1")),"CLI_EXPLICIT_ADAPTER_NO_BROKER_CREDENTIALS")
    verified_download(*p["Artifact"],work);subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=work,check=True)
    raw=(work/"official-metadata.txt").read_bytes()
    receipt=json.loads((work/"receipt.json").read_text());review=json.loads((work/"parameter-review.json").read_text())
    require(hashlib.sha256(raw).hexdigest()==receipt["MetadataSha256"]==p["MetadataSha256"] and
        hashlib.sha256((work/"parameter-review.json").read_bytes()).hexdigest()==receipt["ParameterReviewSha256"] and
        review["ReviewOnly"] and not review["ExecutionAuthorized"] and not review["AnnualFundingAuthorityBound"],"CLI_EXPLICIT_ADAPTER_AUTHENTIC_BINDING")
    meta,params=current.decode(raw.decode())
    require(len(params)==p["Parameters"] and sum("DefaultValue" not in v for v in params.values())==p["AbsentDefaults"] and
        current.matrix(params)==review,"CLI_EXPLICIT_ADAPTER_EXACT_REVIEW")
    sweep={};pins={}
    for row in review["ParameterMatrix"]:
        if len(row["ReviewDomain"])>1:sweep[row["Property"]]={"Values":row["ReviewDomain"]}
        else:pins[row["Property"]]=row["ReviewDomain"][0]
    # The derived JSON object has its own identity. Do not equate its bytes
    # to the original CLI output, which is independently preserved.
    derived=json.dumps(meta,separators=(",",":"),sort_keys=True).encode();digest=hashlib.sha256(derived).hexdigest()
    compiled,n=compile_parameters(derived,digest,sweep,pins)
    require(n==review["PlannedCombinations"] and len(compiled["parameters"])==p["Parameters"] and
        all("Value" in x or "Values" in x for x in compiled["parameters"]),"CLI_EXPLICIT_ADAPTER_ROSTER")
    out.mkdir(parents=True,exist_ok=False)
    # Do not publish a runnable optimizer request. Publish only the type/
    # explicit pin coverage and the hash of the review-derived translation.
    serialized=json.dumps(compiled,sort_keys=True,separators=(",",":")).encode()
    report=dict(Study=p["Study"],OriginalMetadataSha256=p["MetadataSha256"],DerivedMetadataObjectSha256=digest,
        TranslatedReviewSha256=hashlib.sha256(serialized).hexdigest(),Properties=len(compiled["parameters"]),
        ExplicitPinnedProperties=len(pins),SweepProperties=sorted(sweep),ReviewCombinations=n,
        AbsentDefaultsExplicitlyPinned=sum("DefaultValue" not in params[k] for k in pins),
        NewCliCommands=0,NewProductBuilds=0,AuthenticationRepeated=False,OnStartExecuted=False,
        OptimizerExecuted=False,ReviewOnly=True,ExecutionAuthorized=False,Orders=0,CloudActivated=False,IndependentConfirmation=False)
    (out/"summary.json").write_text(json.dumps(report,indent=2)+"\n")
    print("CLI_EXPLICIT_ADAPTER",json.dumps(report),flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","run"]);a.add_argument("--work",type=Path);a.add_argument("--out",type=Path);v=a.parse_args();check()
    if v.stage=="run":run(v.work,v.out)
