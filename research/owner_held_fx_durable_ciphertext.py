"""Retain the four small, already authenticated encrypted FX archives beyond Actions retention.
Never decrypt, reauthenticate, collect, publish a product or change original receipts.
"""
import argparse, base64, hashlib, json, os, re, subprocess, zipfile
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha

REG=Path("ops/held-fx-durable-ciphertext-20261211.json")
STUDY="OWNER_HELD_FX_DURABLE_CIPHERTEXT_1"
REPO="mariancradulescu/mxm-quant-cloud"
PINS=[
    {
        "Id": 16519649731,
        "Run": 48777995800,
        "Bytes": 256285,
        "Sha256": "55ea39142c1cce4de4795d25190077f394468fb099dd6ac1b678ce38095e29a4",
        "Kind": "CAPTURE"
    },
    {
        "Id": 16518279182,
        "Run": 48777995800,
        "Bytes": 2317,
        "Sha256": "9d8217e5749438427dde636e3209d995e1fce80fafb4f803ecbc1d1bae94381f",
        "Kind": "PLAN"
    },
    {
        "Id": 16520262463,
        "Run": 48780087498,
        "Bytes": 1460,
        "Sha256": "06686d5661fafc74a126373e2f61d2b8f5b2795674be307e1ebf8bf360b6dc90",
        "Kind": "VALUATION"
    },
    {
        "Id": 16521660266,
        "Run": 48780087498,
        "Bytes": 102830,
        "Sha256": "a24cd8fa4ec9e11d4261a6de0c407598a4037356082374549fd4146004793720",
        "Kind": "CANONICAL"
    }
]
OUT=Path("evidence/held-fx-durable-ciphertext")
def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["Artifacts"]==PINS and p["OriginalSemanticReadback"]==48780087498 and
        p["SourceBrokerRequests"]==p["Orders"]==0 and not p["AuthenticationRepeated"] and
        not p["CloudActivated"] and not p["OperationalDependencyIntroduced"],"FX_CUSTODY_REGISTRATION")
    return p
def owner():
    need(os.environ.get("GITHUB_REPOSITORY")==REPO and os.environ.get("GITHUB_EVENT_NAME")=="push" and
        os.environ.get("GITHUB_REF")=="refs/heads/main" and os.environ.get("GITHUB_ACTOR_ID")=="322088485" and
        os.environ.get("GITHUB_RUN_ATTEMPT")=="1","FX_CUSTODY_OWNER_SCOPE")
    need(not any(os.environ.get(k) for k in ("R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN","R3_CTRADER_CLIENT_SECRET","R3_CTRADER_OAUTH_PAIR_V1")),"FX_CUSTODY_CREDENTIAL_FREE")
def envelope(data,run):
    e=json.loads(data)
    need(set(e)=={"version","namespace","workflowRunId","recipient","wrapped","nonce","ciphertext"} and
        e["version"]==2 and e["namespace"]=="MXM_NEW_PEPPERSTONE_READ_ONLY_SOURCE" and e["workflowRunId"]==str(run) and
        re.fullmatch(r"[a-f0-9]{64}",e["recipient"]) is not None,"FX_CUSTODY_ENVELOPE_SCOPE")
    need(len(base64.b64decode(e["wrapped"],validate=True))>=256 and len(base64.b64decode(e["nonce"],validate=True))==12 and
        len(base64.b64decode(e["ciphertext"],validate=True))>=16,"FX_CUSTODY_ENVELOPE_SHAPE")
    return e["recipient"]
def scalar(o,fields):
    need(type(o) is dict and set(o)<=set(fields.split()) and
        all(v is None or type(v) in (str,int,bool) for v in o.values()),"FX_CUSTODY_PUBLIC_METADATA")
def seal_receipt(o,z):
    scalar(o,"file plainSha256 cipherSha256")
    need(set(o)=={"file","plainSha256","cipherSha256"} and o["file"].endswith(".sealed") and
        re.fullmatch(r"[a-f0-9]{64}",o["plainSha256"]) and hashlib.sha256(z.read(o["file"])).hexdigest()==o["cipherSha256"],
        "FX_CUSTODY_RECEIPT_CIPHER")
def archive(path,pin):
    need(path.stat().st_size==pin["Bytes"] and sha(path)==pin["Sha256"],"FX_CUSTODY_ARCHIVE_BYTES")
    with zipfile.ZipFile(path) as z:
        names=z.namelist();kind=pin["Kind"];run=pin["Run"]
        expected={"CAPTURE":{"receipt.json","source.sealed"},"PLAN":{"plan.json","prior.sealed","prior-receipt.json"},
            "VALUATION":{"receipt.json","valuation.sealed"},"CANONICAL":{"receipt.json","manifest.sealed","part-0000000.sealed","part-0000001.sealed"}}[kind]
        need(len(names)==len(set(names)) and set(names)==expected and z.testzip() is None,"FX_CUSTODY_ARCHIVE_ROSTER")
        recipients={envelope(z.read(n),run) for n in names if n.endswith(".sealed")}
        need(len(recipients)==1,"FX_CUSTODY_RECIPIENT")
        if kind=="CAPTURE":
            v=json.loads(z.read("receipt.json"));seal_receipt(v["Sealed"],z)
            scalar({k:x for k,x in v.items() if k not in ("AuthRequests","Sealed")},
                "Study RunId PlanSha256 AccountAuthenticated ProviderViewScopeVerified RefreshAttempted Orders CloudActivated SourceRequests")
            need(v["RunId"]==str(run) and v["AccountAuthenticated"] and v["ProviderViewScopeVerified"] and
                not v["RefreshAttempted"] and v["Orders"]==0 and not v["CloudActivated"] and v["SourceRequests"]==7,"FX_CUSTODY_CAPTURE_RECEIPT")
            for x in v["AuthRequests"]:scalar(x,"Stage ResponseType OfficialCode Initialized PermissionScope")
            need(len(v["AuthRequests"])==3,"FX_CUSTODY_AUTH_ROSTER")
        elif kind=="PLAN":
            v=json.loads(z.read("plan.json"));seal_receipt(json.loads(z.read("prior-receipt.json")),z)
            scalar({k:x for k,x in v.items() if k not in ("Identity","Clocks","Requests","KnownBefore")},
                "Study RunId RegistrationSha256 SourceSha256 RegistryRowsScanned PriorRosterSha256 GlobalEstateExhaustive Orders CloudActivated")
            need(v["RunId"]==str(run) and set(v["Identity"])=={"USDJPY","EURJPY"} and
                all(type(x) is int for x in v["Identity"].values()) and len(v["Clocks"])==4 and all(type(x) is int for x in v["Clocks"]) and
                v["Orders"]==0 and not v["CloudActivated"],"FX_CUSTODY_PLAN_RECEIPT")
            for x in v["Requests"]:scalar(x,"Symbol Side From Through")
            for x in v["KnownBefore"]:scalar(x,"Symbol Side At Status")
        elif kind=="VALUATION":
            seal_receipt(json.loads(z.read("receipt.json")),z)
        else:
            v=json.loads(z.read("receipt.json"))
            scalar({k:x for k,x in v.items() if k!="SourceArtifacts"},
                "Schema RunId Stage ManifestCipherSHA256 RecipientFingerprint Partitions Parts PlainBytes Parent SealedOnly DurableCustodyQualified PublicContainsRawRecords")
            need(v["RunId"]==str(run) and v["Stage"]=="HELD_FX_BRIDGE_20261211" and v["Partitions"]==v["Parts"]==2 and
                v["SourceArtifacts"]==[16519649731] and v["SealedOnly"] and not v["PublicContainsRawRecords"] and
                v["ManifestCipherSHA256"]==hashlib.sha256(z.read("manifest.sealed")).hexdigest() and
                v["RecipientFingerprint"] in recipients,"FX_CUSTODY_CANONICAL_RECEIPT")
        return dict(**pin,File=path.name,Members=[dict(Name=n,Bytes=z.getinfo(n).file_size,Sha256=hashlib.sha256(z.read(n)).hexdigest()) for n in sorted(names)],
            OriginalCiphertextOnly=True,RecipientFingerprint=next(iter(recipients)),CRCVerified=True)
def preserve():
    owner();p=check();OUT.mkdir(parents=True,exist_ok=False);receipts=[]
    for pin in PINS:
        url=f"repos/{REPO}/actions/runs/{pin['Run']}/artifacts?per_page=100"
        pages=json.loads(subprocess.check_output(["gh","api","--paginate","--slurp",url]))
        matches=[a for page in pages for a in page["artifacts"] if a["id"]==pin["Id"]]
        need(len(matches)==1,"FX_CUSTODY_ARTIFACT_UNIQUE")
        a=matches[0]
        need(a["workflow_run"]["id"]==pin["Run"] and not a["expired"] and a["size_in_bytes"]==pin["Bytes"] and
            a["digest"]=="sha256:"+pin["Sha256"],"FX_CUSTODY_ARTIFACT_IDENTITY")
        path=OUT/(str(pin["Id"])+".zip")
        with path.open("xb") as f:subprocess.run(["gh","api",f"repos/{REPO}/actions/artifacts/{pin['Id']}/zip"],stdout=f,check=True)
        receipts.append(archive(path,pin))
    write(OUT/"receipt.json",dict(Study=STUDY,RegistrationSha256=sha(REG),OriginalSemanticReadback=p["OriginalSemanticReadback"],
        Archives=receipts,ArchiveBytes=sum(x["Bytes"] for x in receipts),SourceDecrypted=False,SourceBrokerRequests=0,
        AuthenticationRepeated=False,Orders=0,CloudActivated=False,RetainedOutsideActions=False))
def verify(root):
    p=check();v=read(root/"receipt.json")
    need(v["Study"]==STUDY and v["RegistrationSha256"]==sha(REG) and v["OriginalSemanticReadback"]==48780087498 and
        not v["SourceDecrypted"] and v["SourceBrokerRequests"]==v["Orders"]==0 and not v["AuthenticationRepeated"] and
        not v["CloudActivated"],"FX_CUSTODY_MANIFEST")
    expected=[archive(root/(str(x["Id"])+".zip"),x) for x in PINS]
    need(expected==v["Archives"] and v["ArchiveBytes"]==sum(x["Bytes"] for x in PINS) and
        {x.name for x in root.iterdir()}=={"receipt.json","SHA256SUMS"}|{x["File"] for x in expected},"FX_CUSTODY_READBACK")
    return v
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","preserve","verify"]);a.add_argument("--root",type=Path);v=a.parse_args()
    if v.stage=="check":check();print("FX_CUSTODY_PINS_OK")
    elif v.stage=="preserve":preserve()
    else:verify(v.root);print("FX_CUSTODY_EXACT_REMOTE_ARCHIVES_VERIFIED")
