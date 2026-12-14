"""Exact protected readback of #1158's two terminated native domains.

No original pilot or native branch execution. Public output contains only
registered derived source-authority facts and hashes, never raw snapshots.
"""
import argparse,json,os,tempfile,subprocess
from decimal import Decimal as D
from pathlib import Path
from . import owner_authentic_common_path as original
from . import owner_remaining_incremental as host
from . import owner_remaining_worker as worker
from .custody import unseal_new
from .decode import need
from .verified_research_cache import sha

REG=Path("ops/authentic-gap-readback-20261214.json")
OUT=Path("evidence/authentic-gap-readback")
def check():
    p=json.loads(REG.read_text())
    need(p["OriginalRun"]=="49227455131" and p["EvidenceCommit"]=="2566c043e627f15f7d7e179813c18c547cd72bf9" and
        p["ManifestBlob"]=="c9de76ea95109f5a693d4b1620248aaf459cb3de" and
        p["CustodyBlob"]=="a004ab9213927bdbce77311fbc46a60500724cd6" and
        p["SourceSha256"]==original.check()["SourceSha256"] and
        p["OriginalPilotReplays"]==p["BranchAdvances"]==p["Orders"]==p["BrokerRequests"]==0 and
        not p["CloudActivated"],"AUTHENTIC_GAP_READBACK_REGISTRATION")
    return p

def immutable(p,name,blob):
    spec=p["EvidenceCommit"]+":evidence/authentic-common-path/"+name
    need(subprocess.check_output(["git","rev-parse",spec],text=True).strip()==blob,"AUTHENTIC_GAP_MANIFEST_BLOB")
    return json.loads(subprocess.check_output(["git","show",spec]),parse_float=D)

def prepare(work):
    p=check();host.authority()
    m=immutable(p,"observed-path-manifest.json",p["ManifestBlob"])
    c=immutable(p,"durable-custody.json",p["CustodyBlob"])
    need(m["Run"]==c["Run"]==p["OriginalRun"] and m["SourceSha256"]==c["SourceSha256"]==p["SourceSha256"] and
        len(m["Results"])==len(c["Results"])==2 and all(m[k]==c[k] for k in m if k!="Results"),
        "AUTHENTIC_GAP_MANIFEST_BINDING")
    for a,b in zip(m["Results"],c["Results"]):
        need(a=={k:v for k,v in b.items() if k!="Custody"} and b["Custody"]["ReleaseId"]==481202323 and
            b["Custody"]["AssetId"] in (878215663,878215779) and
            a["Status"]=="REMAINING_FORK_EARLY_PATH_UNSUPPORTED","AUTHENTIC_GAP_CUSTODY_BINDING")
    j=worker.journal_blob(json.loads(original.OLD.read_text()))
    need(j["InputSha256"]==p["SourceSha256"] and j["SourcePins"]==host.original.PINS and
        j["Orders"]==j["SourceBrokerRequests"]==0 and not j["CloudActivated"],"AUTHENTIC_GAP_SOURCE_JOURNAL")
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    with tempfile.TemporaryDirectory() as tmp:
        folder=Path(tmp);cache=j["SourceCheckpoint"];cachefolder=folder/"cache";cachefolder.mkdir()
        for row in cache["Items"]:
            need(host.CACHE_SAFE.fullmatch(row["Name"]) is not None,"AUTHENTIC_GAP_CACHE_NAME")
            original.download(row["Custody"],row["Name"],row["Bytes"],row["Sha256"],cachefolder/row["Name"])
        host.restore_source_checkpoint(cache,work,cachefolder,key,j["InputSha256"])
        receipts=[]
        for row in c["Results"]:
            need(row["Path"] in ("observed-0-0.json","observed-1-0.json") and
                row["SealedName"]==row["Path"]+".sealed","AUTHENTIC_GAP_PATH")
            target=folder/row["SealedName"]
            original.download(row["Custody"],row["SealedName"],row["Bytes"],row["SealedSha256"],target)
            raw=host.unpacked(unseal_new(target.read_bytes(),key,p["OriginalRun"]),row["PlainZipSha256"],row["RawSha256"])
            native=json.loads(raw,parse_float=D)
            domain=m["Domains"][row["Domain"]]
            need(native["InputSha256"]==p["SourceSha256"] and native["CostScenario"]==domain["Cost"] and
                native["OfferIndex"]==domain["OfferIndex"] and native["SeedSha256"]==domain["SeedSha256"] and
                native["Result"]["Status"]==row["Status"] and native["Result"]["AdvancedFrames"]==row["AdvancedChunkFrames"] and
                native["Orders"]==native["BrokerRequests"]==0 and not native["CloudActivated"],"AUTHENTIC_GAP_NATIVE_BINDING")
            (work/row["Path"]).write_bytes(raw)
            receipts.append(dict(Path=row["Path"],Cost=domain["Cost"],RawSha256=row["RawSha256"],
                PlainZipSha256=row["PlainZipSha256"],SealedSha256=row["SealedSha256"],Custody=row["Custody"]))
    OUT.mkdir(parents=True,exist_ok=False)
    receipt=dict(OriginalRun=p["OriginalRun"],SourceSha256=p["SourceSha256"],SourceBinding=j["SourceBinding"],
        EvidenceCommit=p["EvidenceCommit"],ExactNativeStates=receipts,OriginalPilotReplays=0,BranchAdvances=0,Orders=0,CloudActivated=False)
    host.write(work/"readback-receipt.json",receipt);host.write(OUT/"source-receipt.json",receipt)

def evaluate(work):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","GITHUB_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_CLI_PASSWORD")),"AUTHENTIC_GAP_NO_CREDENTIALS")
    need(sha(work/"source.json")==p["SourceSha256"],"AUTHENTIC_GAP_SOURCE_SHA")
    receipt=json.loads((work/"readback-receipt.json").read_text())
    need(len(receipt["ExactNativeStates"])==2 and receipt["EvidenceCommit"]==p["EvidenceCommit"],"AUTHENTIC_GAP_RECEIPT")
    result=[]
    for row in receipt["ExactNativeStates"]:
        state=work/row["Path"];need(sha(state)==row["RawSha256"],"AUTHENTIC_GAP_LOCAL_RAW_SHA")
        output=work/("gap-"+row["Path"])
        subprocess.run(["dotnet",str(host.original.source.EVALUATOR.resolve()),"--common-book-remaining-gap-readback",
            str(work/"source.json"),str(state),str(output)],check=True)
        data=json.loads(output.read_text(),parse_float=D)
        need(data["SourceSha256"]==p["SourceSha256"] and data["OriginalGuardWitnesses"]>0 and
            data["OriginalPilotReplays"]==data["BranchAdvances"]==data["Orders"]==0 and not data["CloudActivated"] and
            not data["ContinuousIntervalCertified"] and not data["PortfolioQualified"],"AUTHENTIC_GAP_RESULT")
        result.append(dict(Cost=row["Cost"],OriginalRawSha256=row["RawSha256"],Readback=data))
    host.write(OUT/"first-gap-readback.json",dict(OriginalRun=p["OriginalRun"],Results=result,Orders=0,CloudActivated=False,
        OriginalPilotReplays=0,BranchAdvances=0,PortfolioQualified=False))
    print("AUTHENTIC_GAP_READBACK_COMPLETE",len(result),flush=True)

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    else:globals()[v.stage](v.work)
