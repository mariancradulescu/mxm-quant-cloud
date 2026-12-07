"""Targeted funding-evidence remediation for frozen prior/context regime policies."""
import argparse,hashlib,os,subprocess
from pathlib import Path
from . import owner_monetary_support_audit as audit
from . import owner_financing_preflight_calendar_2 as pre
from . import owner_native_funding_recovery_2 as recovery
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_pav1_market_time import restore_checkpoint
from .verified_research_cache import sha
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/monetary-funding-transfer-20261207.json")
OUT=Path("evidence/monetary-funding-transfer")
FUNDING=(15172246535,45938256450,"61ef7a266613eeadf4b0c39688c77d14fba094004f819aa9db01e5d38f43ad6b")
REGISTRY="70b9584c73efa7ddad357a42346287356074c6c341c02e9642a8ae79575a007f"
FROZEN="034433f34d95243fc38725b7ea94ccbae92351c1"
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_MONETARY_FUNDING_TRANSFER_1" and p["SourceSha256"]==audit.EARLIER_SHA and p["RegistrySha256"]==REGISTRY and
        p["FrozenForecasts"] and not p["ForecastsReoptimized"] and p["Policies"]==["NET_PRIOR_RAW","NET_CONTEXT_RAW"] and
        p["MinimumRows"]==24 and p["MinimumDays"]==5 and p["Orders"]==p["SourceBrokerRequests"]==0 and
        not p["IndependentConfirmation"],"MONETARY_FUNDING_REGISTERED_SCOPE")
    return p
def prepare(work):
    check();work.mkdir(parents=True,exist_ok=True)
    cipher=work/"earlier-cipher";old=work/"earlier";reg=work/"verified-funding"
    verified_download(*pre.CACHE,cipher)
    restore_checkpoint(cipher,old,os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),str(pre.CACHE[1]),audit.EARLIER_SHA,source_only=True)
    verified_download(*FUNDING,reg)
    witness=reg/"verified-prefix-registry.json";settlement=read(reg/"native-0.json")
    need(sha(witness)==REGISTRY and sha(old/"source.json")==audit.EARLIER_SHA and settlement["SourceSha256"]==audit.EARLIER_SHA and
        settlement["OriginalWindows"]==settlement["ReconciledWindows"]==40,"MONETARY_FUNDING_EXISTING_WITNESS")
    source=read(old/"source.json")
    def controls(s):
        return hashlib.sha256(exact_json(dict(Markets=s["Markets"],Routes=s["Routes"],
            Tapes=[{k:v for k,v in t.items() if k!="FundingQuotes"} for t in s["Tapes"]])).encode()).hexdigest()
    before=controls(source);overlay=recovery.apply_recovered_registry(source,read(witness),audit.EARLIER_SHA)
    need(controls(source)==before and overlay["Filled"]>0,"MONETARY_FUNDING_ONLY_PREFIXES_CHANGED")
    child=work/"supported-source.json";write(child,source)
    frozen=work/"frozen";frozen.mkdir();receipts=[]
    roster=frozen/"roster.json"
    receipts.append(audit.download(FROZEN,"evidence/monetary-regime-transfer/EARLIER_13W_EXPOSED/decision-roster.json",roster))
    books=[]
    for policy in ("NET_PRIOR_RAW","NET_CONTEXT_RAW"):
        target=frozen/(policy+".json");books.append(str(target))
        receipts.append(audit.download(FROZEN,"evidence/monetary-regime-transfer/EARLIER_13W_EXPOSED/book-"+policy+"-S2.json",target))
    write(work/"funding-manifest.json",dict(BaseSource=str(old/"source.json"),FundedSource=str(child),Plan=str(old/"pav-market-protocol.json"),
        TickDirectory=str(old/"verified-protection"),FrozenRoster=str(roster),FrozenBooks=books,
        BaseSha256=audit.EARLIER_SHA,FundedSha256=sha(child),RegistrySha256=REGISTRY))
    write(work/"funding-provenance.json",dict(RegistrySha256=REGISTRY,FundingArchiveSha256=FUNDING[2],FundingRun=FUNDING[1],
        Overlay=overlay,UnchangedPriceContractsCalendarRoutesSha256=before,FrozenWitnesses=receipts,
        SourceBrokerRequests=0,OriginalArchivesUnchanged=True))
def evaluate(work):
    check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"MONETARY_FUNDING_EVAL_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True);(OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"provenance.json").write_bytes((work/"funding-provenance.json").read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),"--monetary-funding-transfer",
        str(work/"funding-manifest.json"),str(OUT/"summary.json")],check=True)
    d=read(OUT/"summary.json")
    need(d["Study"]=="OWNER_MONETARY_FUNDING_TRANSFER_1" and d["ManifestSha256"]==sha(work/"funding-manifest.json") and
        d["FrozenForecastsExact"] and not d["ForecastsReoptimized"] and d["MinimumRows"]==24 and d["MinimumDays"]==5 and
        d["Orders"]==d["SourceBrokerRequests"]==0 and not d["IndependentConfirmation"],"MONETARY_FUNDING_RESULT_SCOPE")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
