"""Recover original 2024 operands once from the authenticated prepared cache.
Reuse historical latest-prefix and the native ledger. No strategy/model replay,
new broker collection or transfer of a 2026 quote/rate authority into 2024.
"""
import argparse,os,shutil,subprocess
from pathlib import Path
from . import owner_annual_complete_monetary_readback as accepted
from . import owner_robust_executable_successor as shared
from . import bounded_result_restore as bounded
from .custody_new import derive_recipient
from .verified_research_cache import sha,seal_files
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/authentic-funding-source-recovery-20261213.json")
OUT=Path("evidence/authentic-funding-source-recovery")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_AUTHENTIC_FUNDING_SOURCE_RECOVERY_1" and
        p["SourceCacheCommit"]=="618cd28acab933218db1be0d71b5a2ce77911e9f" and
        p["OriginalBooksCommit"]=="db2cdaa123a913c2fe0c3eb892513fb44c245ab1" and len(p["Debts"])==8 and
        p["OriginalStrategyReplays"]==p["ModelsRefitted"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        not p["RealCredentialsAuthorized"] and not p["PortfolioQualified"],"AUTHENTIC_FUNDING_RECOVERY_SCOPE")
    return p
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    original=work/"original-evidence"
    original_members=accepted.restore_git(p["OriginalBooksCommit"],"evidence/complete-cycle-joint-capital/",original,
        "DURABLE_SHA256SUMS",required_prefixes=("input-binding.json","registration.json","revision.txt","protected-cipher/"))
    need((original/"revision.txt").read_text().strip()==p["OriginalBooksRevision"],"RECOVERY_ORIGINAL_EXECUTION_REVISION")
    names=sorted({r["Book"]+"-"+suffix+".json" for r in p["Debts"] for suffix in ("checkpoint","events")})
    protected=bounded.restore(original/"protected-cipher",work/"original-native",key,p["OriginalBooksRun"],
        "OWNER_COMPLETE_CYCLE_JOINT_CAPITAL_1",sha(original/"input-binding.json"),sha(original/"registration.json"),
        required_paths=names)
    source=work/"prepared-evidence"
    source_members=accepted.restore_git(p["SourceCacheCommit"],"evidence/annual-monetary-causes/",source,
        "DURABLE_SHA256SUMS",required_prefixes=("input-binding.json","registration.json","prepared-input-cache/"))
    inputs=shared.restore_inputs(source/"prepared-input-cache",work,key,p["SourceCacheRun"],
        "OWNER_ANNUAL_MONETARY_CAUSES_1",sha(source/"input-binding.json"),sha(source/"registration.json"))
    model=work/"model-input";manifest=read(model/"manifest.json")
    need(manifest["From"]==p["From"] and manifest["Until"]==p["Until"] and
        all(sha(model/n)==h for n,h in manifest["Files"].items()),"RECOVERY_PREPARED_INPUT_HASHES")
    write(model/"recovery-targets.json",p["Debts"])
    shutil.move(work/"original-native",model/"original-native")
    manifest["Files"]["recovery-targets.json"]=sha(model/"recovery-targets.json")
    manifest.update(ExecutionStudy=p["Study"],RegistrationSha256=sha(REG),ReconcileFundingCharges=True)
    write(model/"manifest.json",manifest)
    write(OUT/"input-binding.json",dict(Study=p["Study"],ConsumerManifest=manifest,OriginalVerifiedMembers=original_members,
        OriginalProtectedFiles=protected,SourceCacheVerifiedMembers=source_members,SourceProtectedInputs=inputs,
        RegistrationSha256=sha(REG),SourceBrokerRequests=0,OriginalStrategyReplays=0,
        PartialGitRestoration=True,AllUnrequestedPublicFilesNotMaterialized=True))
    shutil.rmtree(original);shutil.rmtree(source)
def evaluate(work):
    check();model=work/"model-input"
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"RECOVERY_OFFLINE_NO_CREDENTIALS")
    m=read(model/"manifest.json")
    need(m["RegistrationSha256"]==sha(REG) and all(sha(model/n)==h for n,h in m["Files"].items()),"RECOVERY_INPUT_PREFLIGHT")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll",
        "--funding-source-recovery",str(model),str(OUT)],check=True)
    s=read(OUT/"summary.json");need(s["ExistingV2Charges"]==8 and s["OriginalStrategyReplays"]==s["Orders"]==0 and
        not s["PortfolioQualified"],"RECOVERY_OUTPUT_SCOPE")
    print("AUTHENTIC_FUNDING_RECOVERY_SUMMARY",s,flush=True)
def seal(work):
    root=work/"model-input/recovered-operands"
    if not root.is_dir():return
    p=check();public,_=derive_recipient(os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode())
    files=sorted(root.glob("*.json"))
    if files:seal_files([(f,f.name) for f in files],OUT/"protected-operands",public,os.environ["GITHUB_RUN_ID"],
        p["Study"],sha(OUT/"input-binding.json"),complete=(OUT/"summary.json").is_file(),protocol_sha=sha(REG))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","seal"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="seal":seal(v.work)
    else:evaluate(v.work)
