"""Causal executable action targets in the one native C# product, existing sources only."""
import argparse,hashlib,os,subprocess
from pathlib import Path
from . import owner_monetary_support_audit as audit
from . import owner_monetary_funding_transfer as funding
from . import owner_native_funding_recovery_2 as recovery
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .bounded_exact_json import write
from .merge_eur_scenarios import read,exact_json
from .verified_research_cache import sha
from .decode import need
REG=Path("ops/executable-action-native-maturity-20261207.json")
OUT=Path("evidence/executable-action-native-maturity")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_EXECUTABLE_ACTION_NATIVE_MATURITY_2" and p["Models"]==["ACTION_PRIOR","ACTION_LOCAL","ACTION_RELATIONAL"]
        and p["MinimumRows"]==24 and p["MinimumDays"]==5 and p["Costs"]==[0,2] and
        p["AllPeriodsPreviouslyExposed"] and not p["IndependentConfirmation"] and
        p["Orders"]==p["SourceBrokerRequests"]==0 and not p["CloudActivated"],"ACTION_REGISTERED_SCOPE")
    return p
def prepare(work):
    check();audit.prepare(work)
    manifest=read(work/"support-manifest.json")
    registry=work/"existing-funding";verified_download(*funding.FUNDING,registry)
    witness=registry/"verified-prefix-registry.json"
    need(sha(witness)==funding.REGISTRY,"ACTION_EXISTING_FUNDING_HASH")
    overlay=None
    for s in manifest["Sources"]:
        if s["Label"]!="EARLIER_13W_EXPOSED":continue
        source=read(Path(s["Source"]))
        def controls(x):
            return hashlib.sha256(exact_json(dict(Markets=x["Markets"],Routes=x["Routes"],
                Tapes=[{k:v for k,v in t.items() if k!="FundingQuotes"} for t in x["Tapes"]])).encode()).hexdigest()
        before=controls(source)
        overlay=recovery.apply_recovered_registry(source,read(witness),audit.EARLIER_SHA)
        need(controls(source)==before and overlay["Filled"]>0,"ACTION_ONLY_SUPPORTED_FUNDING_OVERLAY")
        target=work/"earlier-supported-source.json";write(target,source)
        s["Source"]=str(target);s["SourceSha256"]=sha(target)
    write(work/"action-manifest.json",dict(Sources=manifest["Sources"],Study="OWNER_EXECUTABLE_ACTION_NATIVE_MATURITY_2"))
    frozen=work/"frozen-v1";frozen.mkdir()
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin","b4693f5649d0e8767d90b2faa129eefee3ab0a6e"],check=True)
    with subprocess.Popen(["git","archive","b4693f5649d0e8767d90b2faa129eefee3ab0a6e","evidence/executable-action-target"],stdout=subprocess.PIPE) as archive:
        subprocess.run(["tar","-x","-C",str(frozen)],stdin=archive.stdout,check=True)
        need(archive.wait()==0,"ACTION_FROZEN_GIT_EXPORT")
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=frozen/"evidence/executable-action-target",check=True,stdout=subprocess.DEVNULL)
    write(work/"action-provenance.json",dict(Sources=manifest["Sources"],RegistrySha256=funding.REGISTRY,
        Overlay=overlay,OriginalSourceProvenance=read(work/"source-provenance.json"),
        OriginalArchivesUnchanged=True,SourceBrokerRequests=0))
def evaluate(work):
    p=check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),
        "ACTION_CREDENTIAL_FREE_EVALUATION")
    OUT.mkdir(parents=True,exist_ok=True)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"provenance.json").write_bytes((work/"action-provenance.json").read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),
        "--executable-action-frozen-readback",str(work/"frozen-v1/evidence/executable-action-target"),str(OUT/"v1-frozen-readback.json")],check=True)
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),
        "--executable-action-study",str(work/"action-manifest.json"),str(OUT/"summary.json")],check=True)
    result=read(OUT/"summary.json")
    need(result["Study"]==p["Study"] and result["ManifestSha256"]==sha(work/"action-manifest.json") and
        len(result["Sources"])==2 and result["Orders"]==result["SourceBrokerRequests"]==0 and
        not result["IndependentConfirmation"] and not result["CloudActivated"],"ACTION_RESULT_SCOPE")
if __name__=="__main__":
    parser=argparse.ArgumentParser();parser.add_argument("stage",choices=["check","prepare","evaluate"])
    parser.add_argument("--work",type=Path);args=parser.parse_args()
    if args.stage=="check":check()
    elif args.stage=="prepare":prepare(args.work)
    else:evaluate(args.work)
