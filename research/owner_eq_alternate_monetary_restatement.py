"""Conditional monetary restatement of the exact prior unknown roster.
Reuse proved alternative intervals only, original position/cash facts unchanged."""
import argparse,gzip,json,os,subprocess
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .custody import unseal_new
from .owner_frozen_risk_decimal_oracle import blob
from . import owner_frozen_risk_equity_stage_readback as original
from . import owner_frozen_lifecycle_cause_readback as lifecycle
from . import owner_authentic_funding_equity_source as base
from . import owner_eq_source_provenance as provenance
STUDY="OWNER_EQ_ALTERNATE_MONETARY_RESTATEMENT_1"
REG=Path("ops/eq-alternate-monetary-restatement-20261207.json")
OUT=Path("evidence/eq-alternate-monetary-restatement")
def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["SourceSha256"]==original.SOURCE and p["ProtocolSha256"]==original.PROTOCOL and
        p["OriginalRegistrySha256"]==base.source.REGISTRY and p["OriginalUnknown"]==17830 and
        p["CandidateSideClocks"]==17231 and p["CandidateEquityClocks"]==16830 and
        p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        not p["CloudActivated"] and not p["GlobalDrawdownCertified"] and not p["IndependentConfirmation"],"EQ_ALT_REGISTRATION")
    return p
def restore_member(work,root,ref,run,study,summaryblob,receiptblob,manifestsha,witnesssha,member,dest,key):
    raw=original.get(root+"/summary.json",ref);need(blob(raw)==summaryblob,"EQ_ALT_SUMMARY")
    d=json.loads(raw);need(d["Study"]==study and d["OriginalPoliciesReplayed"]==d["SourceBrokerRequests"]==d["Orders"]==0 and
        not d["CloudActivated"] and not d["GlobalDrawdownCertified"],"EQ_ALT_SUMMARY_SCOPE")
    root+="/protected";raw=original.get(root+"/checkpoint-receipt.json",ref);need(blob(raw)==receiptblob,"EQ_ALT_RECEIPT")
    receipt=json.loads(raw);cipher=original.get(root+"/manifest.sealed",ref)
    need(original.digest(cipher)==receipt["ManifestCipherSha256"]==manifestsha,"EQ_ALT_MANIFEST_SHA")
    m=json.loads(gzip.decompress(unseal_new(cipher,key,str(run))))
    need(m=={k:v for k,v in receipt.items() if k!="ManifestCipherSha256"} and m["Complete"] and
        m["Study"]==study and m["RunId"]==str(run) and m["SourceSha256"]==original.SOURCE and
        m["ProtocolSha256"]==original.PROTOCOL and m["Orders"]==0 and not m["CloudActivated"] and len(m["Files"])==1,"EQ_ALT_MANIFEST")
    w=m["Files"][0];need(w["Path"]==member and w["Sha256"]==witnesssha,"EQ_ALT_MEMBER")
    lifecycle.restore_file(lambda name:original.get(root+"/"+name,ref),w,work/dest,key,str(run))
    return d
def prepare(work):
    p=check();base.prepare(work,query_kinds=("equity",))
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();q=provenance.check()
    d=restore_member(work,"evidence/eq-source-provenance",p["PriorCommit"],p["PriorRun"],provenance.STUDY,
        p["SummaryBlob"],p["ReceiptBlob"],p["ManifestSha256"],p["WitnessSha256"],"provenance-individual.json","candidates.json",key)
    need(d["AlternativeDistinctSideCandidates"]==p["CandidateSideClocks"] and d["EquityClocksWithAllMissingPrimarySideCandidates"]==p["CandidateEquityClocks"] and
        d["ProtectedWitnessSha256"]==p["WitnessSha256"] and d["AlternativeConflictingSideClocks"]==0,"EQ_ALT_PRIOR_CANDIDATES")
    prev=restore_member(work,provenance.ROOT,q["PriorCommit"],q["PriorRun"],"OWNER_FROZEN_EQUITY_REGISTRY_CAUSE_1",
        q["SummaryBlob"],q["ReceiptBlob"],q["ManifestSha256"],q["WitnessSha256"],"held-valuation-witnesses.json","prior-marks.json",key)
    need(prev["ProtectedValuationWitnessSha256"]==q["WitnessSha256"],"EQ_ALT_PRIOR_MARKS")
def evaluate(work,dll):
    p=check();q=provenance.check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"EQ_ALT_NO_CREDENTIALS")
    b=read(work/"binding.json")
    need(b["LifecycleWitnesses"]==base.check()["LifecycleWitnesses"] and sha(work/"original-source.json")==p["SourceSha256"] and
        sha(work/"candidates.json")==p["WitnessSha256"] and sha(work/"prior-marks.json")==q["WitnessSha256"],"EQ_ALT_BINDING")
    for x in b["LifecycleWitnesses"]:
        need(sha(work/"queries"/f"S{x['Cost']}-B{x['Book']}-equity.json")==x["EquitySha256"],"EQ_ALT_QUERY")
    # Keep full original authenticated intervals; deduplicate exact rows only.
    rows={};clocks=set()
    for x in read(work/"candidates.json"):
        for s in x["Sides"]:
            if s["AlternativeCoverage"] not in ("EXACT_QUERY_THROUGH","WITHIN_AUTHENTIC_PROOF_INTERVAL"):continue
            r=s["AlternativeWitness"];w=r["Witness"];t=x["At"]
            need(r["Symbol"]==x["Symbol"] and r["Side"]==s["Side"] and w["At"]<=t<=w["SearchThrough"] and
                w["SearchFrom"]<=w["At"] and w["Status"]=="AUTHENTIC_LATEST_PREFIX" and w["PrefixNewestFirst"] and w["LeadingTimestampComplete"],
                "EQ_ALT_INTERVAL")
            clocks.add((r["Symbol"],r["Side"],t))
            key=(r["Symbol"],r["Side"],w["SearchFrom"],w["SearchThrough"],w["At"],str(w["Price"]),r["EvidenceSha256"])
            rows[key]=r
    need(len(clocks)==p["CandidateSideClocks"],"EQ_ALT_SIDE_ROSTER")
    write(work/"alternate.json",list(rows.values()))
    with (work/"prior-marks.json").open(encoding="utf-8") as f:
        parser=provenance.Bounded(f);old=[{"Id":x["Id"],"Cost":x["Cost"],"Mark":x["Mark"]} for x in parser.array() if x["Mode"]=="COMPOSED_OFFICIAL_FX"]
        need(parser.peek()=="","EQ_ALT_PRIOR_TRAILING")
    write(work/"prior-compact.json",old)
    dest=work/"native.json";registry=work/"frozen-funding-recovery/verified-prefix-registry.json"
    need(sha(registry)==p["OriginalRegistrySha256"],"EQ_ALT_ORIGINAL_REGISTRY")
    subprocess.run(["dotnet",str(dll),"--alternate-equity",str(work/"original-source.json"),str(work/"source/verified-protection"),
        str(registry),str(work/"alternate.json"),str(work/"prior-compact.json"),str(work/"queries"),str(dest)],check=True)
    d=read(dest)
    need(d["Study"]==STUDY and d["SourceSha256"]==p["SourceSha256"] and d["OriginalRegistrySha256"]==p["OriginalRegistrySha256"] and
        d["AlternateRegistrySha256"]==sha(work/"alternate.json") and d["PriorSupportedMarkAppearances"]==1175 and d["PositionAppearances"]==22321 and
        sum(x["Requested"] for x in d["Reports"])==17830 and d["OriginalPoliciesReplayed"]==d["SourceBrokerRequests"]==d["Orders"]==0 and
        not d["GlobalDrawdownCertified"] and not d["ExecutableLiquidityCertified"] and not d["HistoricalTariffCertified"] and not d["IndependentConfirmation"] and
        not d["CloudActivated"] and d["PolicyUnchanged"],"EQ_ALT_RESULT_BINDING")
    OUT.mkdir(parents=True,exist_ok=True)
    m=seal_files([(Path(str(dest)+".private"),Path("conditional-equity-witnesses.json"))],OUT/"protected",(work/"recipient.pem").read_bytes(),
        os.environ["GITHUB_RUN_ID"],STUDY,original.SOURCE,protocol_sha=original.PROTOCOL)
    d.update(Binding=b,Registration=p,ProtectedWitnessSha256=m["Files"][0]["Sha256"])
    write(OUT/"summary.json",d)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"])
    a.add_argument("--work",type=Path);a.add_argument("--dll",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work,v.dll)
