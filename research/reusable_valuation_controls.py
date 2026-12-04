"""Prioritized frozen control repricing from the reusable authentic registry; no policy rerun."""
import argparse,gzip,json,os,subprocess
from pathlib import Path
from decimal import Decimal
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody import unseal_new
from . import owner_estate_frozen_recovery as frozen,owner_common_book_interruption as base
from . import owner_common_family_components as components
from .owner_net10_frozen_equity_supplement import append_registry
REG=Path("ops/reusable-valuation-controls-20261204.json")
OUT=Path("evidence/reusable-valuation-controls")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_REUSABLE_VALUATION_FROZEN_CONTROLS_1" and p["SourceSha256"]==components.SOURCE and
        p["Id"]=="PAV1_V33_CONTROL" and p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        p["Costs"]==[0,2] and not p["CloudActivated"],"REUSABLE_CONTROL_REGISTRATION")
    return p
def manifest(protected,key,run,source,protocol):
    receipt=read(protected/"checkpoint-receipt.json")
    need(receipt["ManifestCipherSha256"]==sha(protected/"manifest.sealed"),"REUSABLE_CONTROL_MANIFEST_CIPHER")
    value=json.loads(gzip.decompress(unseal_new((protected/"manifest.sealed").read_bytes(),key,str(run))))
    need(value["SourceSha256"]==source and value["ProtocolSha256"]==protocol and value["Complete"],"REUSABLE_CONTROL_MANIFEST_BINDING")
    return {f["Path"]:f for f in value["Files"]}
def prepare(work):
    p=check();work.mkdir(parents=True,exist_ok=True);key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    s=p["ReusableCatalog"];registry_archive=work/"registry"
    verified_download(s["Artifact"],s["Run"],s["Sha256"],registry_archive)
    public=read(registry_archive/"evidence/reusable-valuation-evidence/catalog.json")
    need(public["SourceSha256"]==p["SourceSha256"] and public["RecoveredEquityPoints"]==0,"REUSABLE_CONTROL_CATALOG")
    protected=registry_archive/"reusable-valuation-evidence-protected"
    files=manifest(protected,key,s["Run"],p["SourceSha256"],sha(Path("ops/reusable-valuation-evidence-20261204.json")))
    recovered=work/"recovered-registry.json"
    frozen.decrypt_file(files["reusable-registry.json"],protected,recovered,key,str(s["Run"]))
    base.prepare(work/"source")
    paths=read(work/"source/paths.json");need(paths["SourceSha256"]==p["SourceSha256"],"REUSABLE_CONTROL_SOURCE")
    registry=work/"combined-registry.json";append_registry(Path(paths["Registry"]),registry,read(recovered)["Rows"])
    binary=work/"original-binary";s=p["OriginalBinary"]
    verified_download(s["Artifact"],p["OriginalEconomicRun"],s["Sha256"],binary)
    cases=[]
    for s in p["OriginalBooks"]:
        folder=work/("original-S"+str(s["Cost"]))
        verified_download(s["Artifact"],p["OriginalEconomicRun"],s["Sha256"],folder)
        report_path=folder/"evidence/global-innovation/result.json";report=read(report_path)
        need(report["Study"]=="MONETARY_GLOBAL_RECONSTRUCTIBLE_INNOVATION_1" and
            report["SourceSha256"]==p["SourceSha256"] and report["Stress"]==(0 if s["Cost"]==0 else 1),"REUSABLE_CONTROL_ORIGINAL_REPORT")
        book=next(b for b in report["CommonBooks"] if b["Id"]==p["Id"]);r=book["Result"]
        need(r["ClosedNetEur"]>0 and r["UnknownEquityClocks"]==s["UnknownBefore"],"REUSABLE_CONTROL_POSITIVE_PRIORITY")
        protected=folder/"global-innovation-protected"
        files=manifest(protected,key,p["OriginalEconomicRun"],p["SourceSha256"],report["ProtocolSha256"])
        name="checkpoints/TERMINAL/"+p["Id"]+".json";cp=work/("control-S"+str(s["Cost"])+".json")
        frozen.decrypt_file(files[name],protected,cp,key,str(p["OriginalEconomicRun"]))
        cases.append(dict(Cost=s["Cost"],Id=p["Id"],Report=str(report_path.resolve()),Checkpoint=str(cp.resolve()),
            UnknownBefore=s["UnknownBefore"],CashEur=r["CashEur"],EventChainHash=r["EventChainHash"],
            ClosedGrossEur=r["ClosedGrossEur"],ClosedNetEur=r["ClosedNetEur"]))
    write(work/"execution.json",dict(Root=paths["Root"],Registry=str(registry.resolve()),
        Binary=str((binary/"Mxm.Replay.dll").resolve()),Cases=cases,SourceSha256=p["SourceSha256"],
        RegistrySha256=sha(registry),RegistrationSha256=sha(REG)))
def evaluate(work):
    p=check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"REUSABLE_CONTROL_NO_CREDENTIALS")
    x=read(work/"execution.json");root=Path(x["Root"])
    need(sha(root/"source.json")==p["SourceSha256"] and sha(Path(x["Registry"]))==x["RegistrySha256"] and
        sha(REG)==x["RegistrationSha256"],"REUSABLE_CONTROL_INPUT_IMMUTABLE")
    OUT.mkdir(parents=True,exist_ok=True);results=[]
    env=dict(os.environ,MXM_ECONOMIC_BOTH_COVERED_HELD_MARKS="1",MXM_ECONOMIC_FROZEN_MARKET_TIME_PREFIX="1",
        MXM_ECONOMIC_FROZEN_WALL_TIME_FX="1",MXM_ECONOMIC_COMPACT_REGISTRY="1",MXM_ECONOMIC_STREAM_REGISTRY="1")
    for item in x["Cases"]:
        target=OUT/("control-S"+str(item["Cost"])+".json")
        subprocess.run(["dotnet",x["Binary"],"--frozen",str(root/"source.json"),str(root/"verified-protection"),
            x["Registry"],item["Checkpoint"],item["Report"],item["Id"],str(target)],env=env,check=True)
        r=read(target)
        need(r["UnknownBefore"]==item["UnknownBefore"] and r["UnknownAfter"]<=r["UnknownBefore"] and
            r["EventChainHash"]==item["EventChainHash"] and abs(r["CashEur"]-item["CashEur"])<Decimal("0.00000001") and
            r["NewAdmissions"]==r["OriginalPoliciesReplayed"]==r["Orders"]==0 and not r["CloudActivated"],"REUSABLE_CONTROL_FROZEN_PARITY")
        results.append(dict(Cost=item["Cost"],Id=item["Id"],UnknownBefore=r["UnknownBefore"],UnknownAfter=r["UnknownAfter"],
            RecoveredEquityPoints=r["RecoveredEquityPoints"],CashEur=r["CashEur"],EventChainHash=r["EventChainHash"],
            ClosedGrossEur=item["ClosedGrossEur"],ClosedNetEur=item["ClosedNetEur"],
            SampledDrawdownWithRecoveredMarks=r["SampledDrawdownWithRecoveredMarks"]))
    write(OUT/"summary.json",dict(Study=p["Study"],SourceSha256=p["SourceSha256"],Results=results,
        NewlyRecoveredEquityPoints=sum(r["RecoveredEquityPoints"] for r in results),
        OriginalUnknownEquityObservations=10255,RemainingOriginalUnknownEquityObservations=10255-sum(r["RecoveredEquityPoints"] for r in results),
        OtherBooksReconciled=False,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,ContinuousDrawdownCertified=False,IndependentConfirmationCertified=False))
    write(OUT/"registration.json",p);print(json.dumps(results,default=str))
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("stage",choices=["check","prepare","evaluate"]);p.add_argument("--work",type=Path);a=p.parse_args()
    if a.stage=="check":check()
    elif a.stage=="prepare":prepare(a.work)
    else:evaluate(a.work)
