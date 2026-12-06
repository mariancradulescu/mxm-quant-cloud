"""Selective terminal checkpoint readback of four original funded books. No policy replay."""
import argparse,gzip,hashlib,json,os,subprocess
from pathlib import Path
from decimal import Decimal as D, localcontext
from .decode import need
from . import owner_frozen_risk_equity_stage_readback as original
from .owner_frozen_risk_decimal_oracle import blob
from .custody import unseal_new
from .custody_new import derive_recipient
from .verified_research_cache import seal_files,sha
from .merge_eur_scenarios import read
from .bounded_exact_json import write

STUDY="OWNER_FROZEN_LIFECYCLE_CAUSE_READBACK_3"
REG=Path("ops/frozen-lifecycle-cause-readback-20261206.json")
OUT=Path("evidence/frozen-lifecycle-cause-readback")
WITNESS_COMMIT="397960d8b7f3763de63fccfb1301a34bf43f8264"
WITNESS_RUN="47697287962"
END=1792972800000
CHECKPOINTS={
 (0,0):("2730aa628ba22efb65d7fa9cdb2a3df17473bebca557ef8a8531e94d728086da",581091951,18),
 (0,1):("fb51a38bb9c543a4748357be620cffa9c446b90146bfa112d3216e2b62e6f695",581878612,18),
 (2,0):("c798261ed86b75f514746eb15cbe6d5b9a4d66b0167ba77df75c92ac76969a3e",558951680,17),
 (2,1):("8ebe9d325315c63e4accf00d2910a752039a3fca7c20fb3aeb836b041192849b",560159869,17)}
WITNESSES={
 0:("5db6275d8ea43967cec2c61feec502b06d4280f9","75948d3efe30956b35775b46c2180f55680ef97768c783ea1596a5719eec6f4c","46470b0b41cd4ca265a693a6c6b0cbceb2ee1f7c65273eee19335b0ea24e15e7"),
 2:("362b424492005ed73ed8702d82cfcc31780ed066","9241b099f99760bca12cd564a68d7475d1b941a72f7cd11ccb3760ade7c91419","3ca14b8487bb3cfcc5864c927c8eac28b811ce3b2e5c0b902e69733916dd7dac")}

def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["OriginalRun"]==int(original.RUN) and p["TerminalClock"]==END and
         p["WitnessCommit"]==WITNESS_COMMIT and p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
         not p["CloudActivated"] and len(CHECKPOINTS)==4 and sum(v[2] for v in CHECKPOINTS.values())==70,
         "FROZEN_LIFECYCLE_REGISTRATION")
def restore_file(member,row,target,key,run):
    offset=0;h=hashlib.sha256()
    with target.open("xb") as f:
        for part in row["Parts"]:
            name=part["File"];need(Path(name).name==name,"FROZEN_SAFE_PART")
            raw=member(name);need(original.digest(raw)==part["CipherSha256"],"FROZEN_CIPHER_SHA")
            clear=gzip.decompress(unseal_new(raw,key,run))
            need(part["Offset"]==offset and len(clear)==part["Bytes"] and original.digest(clear)==part["PlainSha256"],"FROZEN_PLAIN_PART")
            f.write(clear);h.update(clear);offset+=len(clear)
    need(offset==row["Bytes"] and h.hexdigest()==row["Sha256"],"FROZEN_MEMBER_SHA")
def restore(work,cost,book):
    ref,resultsha,manifestsha,counts,n=original.PINS[cost]
    root=f"evidence/independent-net-component-S{cost}"
    cert=json.loads(original.get(root+"/bounded-custody-receipt.json",ref))
    need(cert["OriginalRun"]==int(original.RUN) and cert["Cost"]==cost and cert["OriginalPoliciesReplayed"]==0 and
         cert["AllMemberCrcVerified"] and cert["AllRemoteBlobSha256Verified"] and len(cert["Files"])==n and
         cert["Orders"]==0 and not cert["CloudActivated"],"FROZEN_CUSTODY_CERTIFICATE")
    by={x["Path"]:x for x in cert["Files"]}
    need(len(by)==n,"FROZEN_CUSTODY_ROSTER")
    def member(name):
        path=root+"/"+name;row=by[path];raw=original.get(path,ref)
        need(len(raw)==row["Bytes"] and original.digest(raw)==row["Sha256"],"FROZEN_ORIGINAL_MEMBER_SHA")
        return raw
    public=json.loads(member("protected/checkpoint-receipt.json"));cipher=member("protected/manifest.sealed")
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    need(original.digest(cipher)==public["ManifestCipherSha256"]==manifestsha,"FROZEN_MANIFEST_SHA")
    m=json.loads(gzip.decompress(unseal_new(cipher,key,original.RUN)))
    need(m=={k:v for k,v in public.items() if k!="ManifestCipherSha256"} and m["Complete"] and
         m["RunId"]==original.RUN and m["Study"]==original.STUDY and m["SourceSha256"]==original.SOURCE and
         m["ProtocolSha256"]==original.PROTOCOL and m["Orders"]==0 and not m["CloudActivated"],"FROZEN_MANIFEST")
    name=original.BOOKS[book];path=f"checkpoints/{END}/{name}.json"
    rows=[x for x in m["Files"] if x["Path"]==path]
    need(len(rows)==1,"FROZEN_TERMINAL_CHECKPOINT_ID")
    row=rows[0];pin=CHECKPOINTS[cost,book]
    need((row["Sha256"],row["Bytes"],len(row["Parts"]))==pin,"FROZEN_TERMINAL_CHECKPOINT_PIN")
    work.mkdir(parents=True,exist_ok=False)
    restore_file(lambda name:member("protected/"+name),row,work/"checkpoint.json",key,original.RUN)
    for name in ("summary.json","component-stage-evidence.json"):
        (work/name).write_bytes(member(name))
    # Reuse the already conserved minimal native risk witness, not result.json.
    wroot=f"evidence/frozen-risk-decimal-oracle/S{cost}-protected"
    wb,wm,ws=WITNESSES[cost]
    raw=original.get(wroot+"/checkpoint-receipt.json",WITNESS_COMMIT)
    need(blob(raw)==wb,"FROZEN_WITNESS_RECEIPT_BLOB")
    wp=json.loads(raw);wc=original.get(wroot+"/manifest.sealed",WITNESS_COMMIT)
    need(original.digest(wc)==wp["ManifestCipherSha256"]==wm,"FROZEN_WITNESS_MANIFEST_SHA")
    decoded=json.loads(gzip.decompress(unseal_new(wc,key,WITNESS_RUN)))
    need(decoded=={k:v for k,v in wp.items() if k!="ManifestCipherSha256"} and decoded["RunId"]==WITNESS_RUN and
         decoded["SourceSha256"]==original.SOURCE and decoded["ProtocolSha256"]==original.PROTOCOL and
         len(decoded["Files"])==1 and decoded["Files"][0]["Sha256"]==ws,"FROZEN_WITNESS_BINDING")
    restore_file(lambda name:original.get(wroot+"/"+name,WITNESS_COMMIT),decoded["Files"][0],work/"witness.json",key,WITNESS_RUN)
    public_key,_=derive_recipient(key);(work/"recipient.pem").write_bytes(public_key)
    write(work/"binding.json",dict(CheckpointPath=path,CheckpointSha256=pin[0],CheckpointBytes=pin[1],CheckpointParts=pin[2],
        OriginalCustodyCommit=ref,OriginalManifestSha256=manifestsha,OriginalRun=original.RUN,OriginalSourceSha256=original.SOURCE,
        OriginalProtocolSha256=original.PROTOCOL,WitnessCommit=WITNESS_COMMIT,WitnessSha256=ws,
        ResultJsonRestored=False,OriginalPoliciesReplayed=0,SourceBrokerRequests=0))
def evaluate(work,cost,book,dll):
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"FROZEN_READBACK_NO_CREDENTIALS")
    b=read(work/"binding.json");need(sha(work/"checkpoint.json")==b["CheckpointSha256"]==CHECKPOINTS[cost,book][0] and
        sha(work/"witness.json")==b["WitnessSha256"]==WITNESSES[cost][2],"FROZEN_INPUT_SHA")
    name=original.BOOKS[book];dest=work/"native.json"
    subprocess.run(["dotnet",str(dll),str(work/"checkpoint.json"),name,str(cost),str(dest)],check=True)
    d=read(dest);risk=read(Path(str(dest)+".private"));w=read(work/"witness.json")
    expected=next(x for x in w["Books"] if x["Id"]==name)["PrivateLosses"]
    by={x["Episode"]["PositionId"]:x for x in expected};actual={x["Trip"]["PositionId"]:x for x in risk}
    need(len(by)==len(expected)==len(actual)==len(risk)==original.PINS[cost][3][book] and by.keys()==actual.keys(),
         "FROZEN_ORIGINAL_RISK_IDENTITIES")
    for pid,x in actual.items():
        e=by[pid]["Episode"];t=x["Trip"];entry=t["EconomicEntry"]
        need(t["OpenAt"]==e["OpenAt"] and t["CloseAt"]==e["CloseAt"] and t["Units"]==e["Units"] and
             t["GrossEur"]==e["GrossEur"] and entry["ReservedRiskEur"]==e["ReservedRiskAtFillEur"] and
             x["Settlement"]["Evidence"]["ClosedNetEur"]==e["NetEur"] and x["Overrun"]==e["LossBeyondReserveEur"],"FROZEN_RISK_VALUE_BINDING")
    s=read(work/"summary.json");stage=read(work/"component-stage-evidence.json")
    old=s["Books"][name]["Result"]
    need(d["Equity"]["Unknown"]==old["UnknownEquityClocks"] and d["Risk"]["Occurrences"]==old["BeyondFillRisk"] and
        d["OriginalPoliciesReplayed"]==d["SourceBrokerRequests"]==d["Orders"]==0 and not d["CloudActivated"],"FROZEN_ORIGINAL_POPULATION_BINDING")
    group=next(x for x in stage["Books"] if x["Id"]==name)["DecisionGroups"]
    rows=[x for x in group if x["Stage"]=="FILL"]
    with localcontext() as c:
        c.prec=100
        expected_fill=dict(Rows=sum(x["Rows"] for x in rows),Active=sum(x["Active"] for x in rows),Shifted=sum(x["NetShifted"] for x in rows),
            AbsoluteNet=sum(x["AbsoluteNetShift"] for x in rows))
    # Decimal aggregation order may differ; expose actual deltas, no ad hoc tolerance.
    actual_fill=dict(Rows=d["Learning"]["ReceiptCounts"].get("FILL/ROWS",0),Active=d["Learning"]["Active"],
        Shifted=d["Learning"]["Shifted"],AbsoluteNet=d["Learning"]["FinalNetAbsolute"])
    d["OriginalFillReceiptComparison"]=dict(Expected=expected_fill,Actual=actual_fill,
        ExactCountParity=all(expected_fill[k]==actual_fill[k] for k in ("Rows","Active","Shifted")),
        ExactAbsoluteNetParity=expected_fill["AbsoluteNet"]==actual_fill["AbsoluteNet"])
    OUT.mkdir(parents=True,exist_ok=True)
    sealed=seal_files([(Path(str(dest)+".private"),Path("risk-individual.json")),(Path(str(dest)+".funding"),Path("funding-queries.json")),(Path(str(dest)+".equity"),Path("equity-queries.json"))],OUT/"protected",(work/"recipient.pem").read_bytes(),
        os.environ["GITHUB_RUN_ID"],STUDY,original.SOURCE,protocol_sha=original.PROTOCOL)
    d.update(Study=STUDY,Binding=b,OriginalRiskIdentitiesAndValuesExact=True,ProtectedIndividualRiskSha256=sealed["Files"][0]["Sha256"],ProtectedFundingQueriesSha256=sealed["Files"][1]["Sha256"],ProtectedEquityQueriesSha256=sealed["Files"][2]["Sha256"],
        OriginalEquityUnknownCountExact=True,IndependentConfirmation=False)
    write(OUT/"summary.json",d)
    need(d["OriginalFillReceiptComparison"]["ExactCountParity"],"FROZEN_ORIGINAL_FILL_COUNT_PARITY")
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("stage",choices=["check","restore","evaluate"]);p.add_argument("--work",type=Path)
    p.add_argument("--cost",type=int,choices=[0,2]);p.add_argument("--book",type=int,choices=[0,1]);p.add_argument("--dll",type=Path);a=p.parse_args()
    check()
    if a.stage=="restore":restore(a.work,a.cost,a.book)
    elif a.stage=="evaluate":evaluate(a.work,a.cost,a.book,a.dll)
