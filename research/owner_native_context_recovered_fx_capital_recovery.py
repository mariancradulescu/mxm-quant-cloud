"""Explicit recovery of #48791594122; same economic protocol and native consumer.
Restoration contract repair only. No completed study is replayed.
"""
import argparse, subprocess
from pathlib import Path
from . import owner_native_context_recovered_fx_capital as base
from . import pooled_capital_input_contract as inputs
from .durable_ciphertext_archive import restore_from_git
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha

REG=Path("ops/native-context-recovered-fx-capital-recovery-20261211.json")
OUT=Path("evidence/native-context-recovered-fx-capital-recovery")
STUDY="OWNER_NATIVE_CONTEXT_RECOVERED_FX_CAPITAL_RECOVERY_1"
def check():
    p=read(REG)
    need(p["ExecutionStudy"]==STUDY and p["RecoveryOf"]==dict(Run=48791594122,
        Revision="9300be894efad63ea394b33b698ed1372bf3c77e",FailedJob=150006373344,
        Cause="SELECTIVE_RESTORE_MISSING_POPULATION_SUMMARY") and
        p["InputContract"]==inputs.VERSION and p["NativeConsumerBlobs"]==inputs.CONSUMERS,"FX_RECOVERY_SCOPE")
    old=read(Path("ops/native-context-recovered-fx-capital-20261211.json"))
    need(all(p[k]==v for k,v in old.items()),"FX_RECOVERY_UNCHANGED_ECONOMIC_PROTOCOL")
    inputs.code_binding()
    base.REG=REG;base.OUT=OUT;base.PROTECTED=Path("native-context-recovered-fx-recovery-protected")
    need(base.check()==p,"FX_RECOVERY_PARENT_CONTRACT")
    return p
def inventory():
    p=check();gp=base.parent.parent.geometry.check();pool=base.parent.parent.geometry.previous;pp=read(pool.REG);reports=[]
    for commit,root in ((pp["ForecastCommit"],"executable-action-native-maturity"),
        (pp["PreviousBooks"],"native-execution-utility"),(gp["ReadbackCommit"],"native-pooled-action-capital")):
        subprocess.run(["git","fetch","--filter=blob:none","--no-tags","--depth=1","origin",commit],check=True)
        path="evidence/"+root
        names=subprocess.check_output(["git","ls-tree","-r","--name-only",commit,path],text=True).splitlines()
        required=inputs.require_roster(names,path,root)
        reports.append(dict(Commit=commit,Root=root,RequiredFiles=required))
    return dict(ExecutionStudy=STUDY,RecoveryOf=p["RecoveryOf"],Contract=inputs.VERSION,ConsumerBlobs=inputs.code_binding(),
        Archives=reports,ArchiveInventoriesVerified=True,ProtectedSourceRestored=False,Orders=0,SourceBrokerRequests=0)
def prepare(work):
    p=check()
    # Inventory all public immutable dependencies BEFORE decrypting the expensive source.
    checked=inventory()
    original_download=base.verified_download;restores=[]
    def download(artifact_id,run_id,digest,destination):
        if (artifact_id,run_id,digest)==(p["Valuation"]["Id"],p["Valuation"]["Run"],p["Valuation"]["Sha256"]):
            restores.append(restore_from_git(p["Valuation"],p["DurableValuation"],destination))
        else:original_download(artifact_id,run_id,digest,destination)
    base.verified_download=download
    base.prepare(work)
    write(work/"recovery-inventory.json",checked)
    write(work/"durable-valuation-readback.json",dict(ExecutionStudy=STUDY,Restores=restores))
    need(len(restores)==1 and restores[0]["ExactOriginalArchiveVerified"] and not restores[0]["ActionsOriginalRequired"],
        "FX_RECOVERY_DURABLE_VALUATION_USED")
    write(work/"recovery-execution.json",dict(ExecutionStudy=STUDY,RecoveryOf=p["RecoveryOf"],RegistrationSha256=sha(REG),
        InventorySha256=sha(work/"recovery-inventory.json"),DurableReadbackSha256=sha(work/"durable-valuation-readback.json"),
        InputPreflightSha256=sha(work/"input-preflight.json"),NativeConsumerBlobs=inputs.code_binding()))
def evaluate(work):
    p=check();binding=read(work/"recovery-execution.json")
    need(binding["RegistrationSha256"]==sha(REG) and binding["RecoveryOf"]==p["RecoveryOf"] and
        binding["InventorySha256"]==sha(work/"recovery-inventory.json") and
        binding["DurableReadbackSha256"]==sha(work/"durable-valuation-readback.json") and
        binding["InputPreflightSha256"]==sha(work/"input-preflight.json"),"FX_RECOVERY_EXECUTION_BINDING")
    try:base.evaluate(work)
    finally:
        if OUT.is_dir():
            for name in ("recovery-execution.json","recovery-inventory.json","durable-valuation-readback.json"):
                (OUT/name).write_bytes((work/name).read_bytes())
            complete=(OUT/"summary.json").is_file() and read(OUT/"summary.json").get("CompleteStudy") is True
            write(OUT/"recovery-status.json",dict(ExecutionStudy=STUDY,RecoveryOf=p["RecoveryOf"],
                CompleteStudy=complete,NativeStudy=p["Study"],RegistrationSha256=sha(REG),
                IndependentConfirmation=False,HistoricalBrokerConversionCertified=False,ContinuousDrawdownCertified=False,
                SourceBrokerRequests=0,Orders=0,CloudActivated=False))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","inventory","prepare","evaluate"])
    a.add_argument("--work",type=Path);a.add_argument("--out",type=Path);v=a.parse_args();check()
    if v.stage=="inventory":
        report=inventory()
        if v.out:write(v.out,report)
        else:print(report)
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    else:print("FX_EXPLICIT_RECOVERY_CONTRACT_OK")
