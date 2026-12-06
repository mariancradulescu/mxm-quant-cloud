"""Reconstruct the original exact source and use only pinned compact lifecycle queries.
No native policy advancement, fresh broker data, or monetary portfolio replay.
"""
import argparse,gzip,json,os,re,subprocess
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
from . import owner_soft_regime as source

STUDY="OWNER_AUTHENTIC_FUNDING_EQUITY_SOURCE_1"
REG=Path("ops/authentic-funding-equity-source-20261206.json")
OUT=Path("evidence/authentic-funding-equity-source")
ORIGINAL_ENGINE="c3479505d58a8c1cd849a5d480f84a28924c802b"

def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["SourceSha256"]==original.SOURCE and p["ProtocolSha256"]==original.PROTOCOL and
        p["OriginalEngine"]==ORIGINAL_ENGINE and p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        not p["CloudActivated"],"FUND_EQ_REGISTRATION")
    pins=p["LifecycleWitnesses"]
    need(len(pins)==4 and {(x["Cost"],x["Book"]) for x in pins}==set(lifecycle.CHECKPOINTS),"FUND_EQ_FOUR_BOOK_PINS")
    for x in pins:
        need(re.fullmatch(r"[0-9a-f]{40}",x["Commit"]) and re.fullmatch(r"[0-9a-f]{40}",x["SummaryBlob"]) and
            re.fullmatch(r"[0-9a-f]{64}",x["ManifestSha256"]) and
            all(re.fullmatch(r"[0-9a-f]{64}",x[k]) for k in ("FundingSha256","EquitySha256","RiskSha256")),"FUND_EQ_PIN_FORMAT")
    return p

def prepare(work,query_kinds=('funding','equity','risk')):
    need(bool(query_kinds) and set(query_kinds)<= {'funding','equity','risk'},'FUND_EQ_QUERY_KIND')
    p=check();work.mkdir(parents=True,exist_ok=False)
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    qdir=work/"queries";qdir.mkdir()
    for x in p["LifecycleWitnesses"]:
        cost,book=x["Cost"],x["Book"];ref=x["Commit"]
        root="evidence/frozen-lifecycle-cause-readback"
        summary_raw=original.get(root+"/summary.json",ref)
        need(blob(summary_raw)==x["SummaryBlob"],"FUND_EQ_SUMMARY_BLOB")
        d=json.loads(summary_raw)
        need(d["Study"]==lifecycle.STUDY and d["OriginalRiskIdentitiesAndValuesExact"] and d["OriginalEquityUnknownCountExact"] and
            d["Binding"]["CheckpointSha256"]==lifecycle.CHECKPOINTS[cost,book][0] and
            d["OriginalPoliciesReplayed"]==d["SourceBrokerRequests"]==d["Orders"]==0 and not d["CloudActivated"] and
            d["ProtectedFundingQueriesSha256"]==x["FundingSha256"] and d["ProtectedEquityQueriesSha256"]==x["EquitySha256"] and d["ProtectedIndividualRiskSha256"]==x["RiskSha256"],
            "FUND_EQ_LIFECYCLE_BINDING")
        root+="/protected"
        public=json.loads(original.get(root+"/checkpoint-receipt.json",ref))
        cipher=original.get(root+"/manifest.sealed",ref)
        need(original.digest(cipher)==public["ManifestCipherSha256"]==x["ManifestSha256"],"FUND_EQ_MANIFEST_SHA")
        m=json.loads(gzip.decompress(unseal_new(cipher,key,str(x["Run"]))))
        need(m=={k:v for k,v in public.items() if k!="ManifestCipherSha256"} and m["Complete"] and
            m["RunId"]==str(x["Run"]) and m["Study"]==lifecycle.STUDY and m["SourceSha256"]==original.SOURCE and
            m["ProtocolSha256"]==original.PROTOCOL and m["Orders"]==0 and not m["CloudActivated"] and
            len(m["Files"])==m["ExpectedFiles"]==3,"FUND_EQ_MANIFEST_BINDING")
        for kind,sha_key in (("funding","FundingSha256"),("equity","EquitySha256"),("risk","RiskSha256")):
            if kind not in query_kinds:continue
            rows=[r for r in m["Files"] if r["Path"]==("risk-individual.json" if kind=="risk" else kind+"-queries.json")]
            need(len(rows)==1 and rows[0]["Sha256"]==x[sha_key],"FUND_EQ_QUERY_MEMBER")
            dest=qdir/f"S{cost}-B{book}-{kind}.json"
            lifecycle.restore_file(lambda name:original.get(root+"/"+name,ref),rows[0],dest,key,str(x["Run"]))
            q=read(dest)
            if kind=="risk":need(len(q)==original.PINS[cost][3][book],"FUND_EQ_RISK_ROSTER")
            else:need(q["Id"]==original.BOOKS[book] and q["Cost"]==cost,"FUND_EQ_QUERY_BOOK")
    ref=original.PINS[2][0]
    plan_raw=original.get("evidence/independent-net-component-S2/registered-plan.json",ref)
    need(original.digest(plan_raw)==original.PROTOCOL,"FUND_EQ_ORIGINAL_PLAN_SHA")
    (work/"original-plan.json").write_bytes(plan_raw)
    plan=read(work/"original-plan.json")
    # Use the same frozen source + verified registry overlay as the original.
    # This reconstructs source bytes, not a policy or training run.
    source.prepare(work/"source")
    data=read(work/"source/grid-source.json")
    data.update(ProtocolSha256=plan["SourceProtocolSha256"],EvidenceManifestSha256=plan["EvidenceManifestSha256"],EngineRevision=ORIGINAL_ENGINE)
    write(work/"original-source.json",data)
    need(sha(work/"original-source.json")==original.SOURCE,"FUND_EQ_EXACT_SOURCE_RECONSTRUCTION")
    public_key,_=derive_recipient(key);(work/"recipient.pem").write_bytes(public_key)
    write(work/"binding.json",dict(SourceSha256=original.SOURCE,ProtocolSha256=original.PROTOCOL,LifecycleWitnesses=p["LifecycleWitnesses"]))

def evaluate(work,dll):
    p=check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"FUND_EQ_NO_CREDENTIALS")
    b=read(work/"binding.json")
    need(b["LifecycleWitnesses"]==p["LifecycleWitnesses"] and sha(work/"original-source.json")==b["SourceSha256"]==original.SOURCE and
        sha(work/"original-plan.json")==b["ProtocolSha256"]==original.PROTOCOL,"FUND_EQ_SOURCE_BINDING")
    for x in p["LifecycleWitnesses"]:
        for kind,k in (("funding","FundingSha256"),("equity","EquitySha256"),("risk","RiskSha256")):
            need(sha(work/"queries"/f"S{x['Cost']}-B{x['Book']}-{kind}.json")==x[k],"FUND_EQ_QUERY_HASH")
    dest=work/"native.json"
    # Preserve the protected price witnesses without echoing any raw rows.
    subprocess.run(["dotnet",str(dll),str(work/"original-source.json"),str(work/"original-plan.json"),
        str(work/"source/verified-protection"),str(work/"queries"),str(dest)],check=True)
    d=read(dest)
    need(d["Study"]==STUDY and d["SourceSha256"]==original.SOURCE and d["ProtocolSha256"]==original.PROTOCOL and
        d["OriginalPoliciesReplayed"]==d["SourceBrokerRequests"]==d["Orders"]==0 and not d["CloudActivated"] and
        not d["IndependentConfirmation"] and not d["CapitalAndNetPortfolioEffectCertified"],"FUND_EQ_RESULT_SCOPE")
    need(len(d["Reports"])==4 and {(x["Id"],x["Cost"]) for x in d["Reports"]}==
        {(original.BOOKS[b],c) for c,b in lifecycle.CHECKPOINTS},"FUND_EQ_RESULT_BOOKS")
    OUT.mkdir(parents=True,exist_ok=True)
    m=seal_files([(Path(str(dest)+".private"),Path("recovered-equity-witnesses.json")),(Path(str(dest)+".risk-private"),Path("reconstructed-risk-witnesses.json"))],OUT/"protected",
        (work/"recipient.pem").read_bytes(),os.environ["GITHUB_RUN_ID"],STUDY,original.SOURCE,protocol_sha=original.PROTOCOL)
    d.update(Binding=b,ProtectedRecoveredEquitySha256=m["Files"][0]["Sha256"])
    write(OUT/"summary.json",d)

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"])
    a.add_argument("--work",type=Path);a.add_argument("--dll",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work,v.dll)
