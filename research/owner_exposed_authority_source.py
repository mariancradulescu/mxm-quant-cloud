"""Targeted source diagnosis using the existing authenticated prepared cache.
No original policy rerun, new collection, source price publication or authority promotion.
"""
import argparse,os,shutil,subprocess
from pathlib import Path
from . import owner_annual_complete_monetary_readback as accepted
from . import owner_robust_executable_successor as shared
from .verified_research_cache import sha
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/exposed-authority-source-20261213.json")
OUT=Path("evidence/exposed-authority-source")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_EXPOSED_AUTHORITY_SOURCE_1" and p["TargetCount"]==5350 and
         p["OriginalStrategyReplays"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
         not p["RealCredentialsAuthorized"] and not p["CloudActivated"] and
         not p["HistoricalContractCertified"],"EXPOSED_SOURCE_SCOPE")
    return p
def prepare(work,targets):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    need((targets/"revision.txt").read_text().strip()==p["TargetRevision"],"EXPOSED_TARGET_REVISION")
    target=targets/"symbol-clock-candidates.json"
    values=read(target);need(len(values)==p["TargetCount"] and
        len({(x["Symbol"],x["At"]) for x in values})==len(values),"EXPOSED_TARGET_COUNT")
    original=work/"original-evidence"
    members=accepted.restore_git(p["OriginalBooksCommit"],"evidence/complete-cycle-joint-capital/",original,
        "DURABLE_SHA256SUMS",required_prefixes=("input-binding.json","registration.json","revision.txt"))
    need((original/"revision.txt").read_text().strip()==p["OriginalBooksRevision"] and
         subprocess.check_output(["git","hash-object",str(original/"input-binding.json")]).decode().strip()==p["OriginalInputBindingBlob"],
         "EXPOSED_ORIGINAL_BINDING")
    binding=read(original/"input-binding.json");manifest=binding["ConsumerManifest"]
    need(binding["SourceCacheCommit"]==p["SourceCacheCommit"] and
        manifest["From"]==p["From"] and manifest["Until"]==p["Until"] and
        manifest["RegistrationSha256"]==sha(original/"registration.json") and
        manifest["Policy"]=="COMPLETE_CYCLE_JOINT_CAPITAL_V2","EXPOSED_ORIGINAL_CONSUMER")
    source=work/"prepared-evidence"
    source_members=accepted.restore_git(p["SourceCacheCommit"],"evidence/annual-monetary-causes/",source,
        "DURABLE_SHA256SUMS",required_prefixes=("input-binding.json","registration.json","prepared-input-cache/"))
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    inputs=shared.restore_inputs(source/"prepared-input-cache",work,key,p["SourceCacheRun"],
        "OWNER_ANNUAL_MONETARY_CAUSES_1",sha(source/"input-binding.json"),sha(source/"registration.json"))
    model=work/"model-input";prepared=read(model/"manifest.json")
    required=set(manifest["Files"])-{"cycle-bank.json"}
    need(set(prepared["Files"])==required and all(sha(model/n)==manifest["Files"][n] for n in required) and
         all(prepared[k]==manifest[k] for k in ("From","Until","SourceSha256","Symbols","Ticks","CurrencyGraph","H1")),
         "EXPOSED_SOURCE_IDENTICAL_ORIGINAL_INPUTS")
    write(model/"manifest.json",manifest)
    shutil.copyfile(target,model/"exposed-targets.json")
    write(OUT/"input-binding.json",dict(Study=p["Study"],OriginalMembers=members,
        SourceMembers=source_members,ProtectedInputFiles=inputs,OriginalConsumerManifest=manifest,
        TargetSha256=sha(target),TargetArtifact=p["TargetArtifact"],RegistrationSha256=sha(REG),
        OmittedCycleBankNotConsumed=True,SourceBrokerRequests=0,OriginalStrategyReplays=0))
    shutil.rmtree(original);shutil.rmtree(source)
def evaluate(work):
    p=check();model=work/"model-input";binding=read(OUT/"input-binding.json")
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"EXPOSED_OFFLINE_NO_CREDENTIALS")
    manifest=read(model/"manifest.json")
    need(binding["RegistrationSha256"]==sha(REG) and manifest==binding["OriginalConsumerManifest"] and
        sha(model/"exposed-targets.json")==binding["TargetSha256"] and
        all(sha(model/n)==h for n,h in manifest["Files"].items() if n!="cycle-bank.json"),"EXPOSED_INPUT_PREFLIGHT")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll",
        "--exposed-authority-source",str(model),str(OUT)],check=True)
    s=read(OUT/"summary.json")
    need(s["Targets"]==p["TargetCount"] and s["ConditionalQuoteKnown"]+s["ConditionalQuoteUnknown"]==s["Targets"] and
        s["OriginalStrategyReplays"]==s["SourceBrokerRequests"]==s["Orders"]==0 and
        not s["HistoricalEquityRestored"] and not s["ContinuousRiskAuthorityRestored"],"EXPOSED_RESULT_SCOPE")
    print("EXPOSED_AUTHORITY_SOURCE_SUMMARY",s,flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"])
    a.add_argument("--work",type=Path);a.add_argument("--targets",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work,v.targets)
    else:evaluate(v.work)
