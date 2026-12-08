"""New portfolio alternatives from frozen labels and already-authorized source custody."""
import argparse, os, subprocess
from pathlib import Path
from . import owner_executable_action_native_maturity as source
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/native-adaptive-volume-domain-20261208.json")
OUT=Path("evidence/native-adaptive-volume-domain")
def prepare(work):
    p=read(REG)
    need(p["Study"]=="OWNER_NATIVE_ADAPTIVE_VOLUME_DOMAIN_1" and p["SourceBrokerRequests"]==p["Orders"]==0 and not p["CloudActivated"],"POOLED_SCOPE")
    source.prepare(work)
    roots=[]
    for commit,root,prefixes in [(p["ForecastCommit"],"executable-action-native-maturity",("targets-","forecasts-")),(p["PreviousBooks"],"native-execution-utility",("supported-refusals-","book-"))]:
        base="evidence/"+root
        subprocess.run(["git","fetch","--no-tags","--depth=1","origin",commit],check=True)
        names=subprocess.check_output(["git","ls-tree","-r","--name-only",commit,base],text=True).splitlines()
        selected=[n for n in names if Path(n).name.startswith(prefixes) and n.endswith(".json")]
        need(bool(selected),"POOLED_ARCHIVE_ROSTER")
        selected.append(base+"/SHA256SUMS")
        dest=work/root;dest.mkdir()
        with subprocess.Popen(["git","archive",commit,*selected],stdout=subprocess.PIPE) as archive:
            subprocess.run(["tar","-xf","-","-C",str(dest)],stdin=archive.stdout,check=True)
            archive.stdout.close();need(archive.wait()==0,"POOLED_ARCHIVE")
        local=dest/base
        expected={str(Path(n).relative_to(base)) for n in selected if not n.endswith("SHA256SUMS")}
        lines=[l for l in (local/"SHA256SUMS").read_text().splitlines() if l.split(maxsplit=1)[1].removeprefix("*").removeprefix("./") in expected]
        need(len(lines)==len(expected),"POOLED_ARCHIVE_HASH_ROSTER")
        (local/"selected-checksums.txt").write_text("\n".join(lines)+"\n")
        subprocess.run(["sha256sum","-c","selected-checksums.txt"],cwd=local,stdout=subprocess.DEVNULL,check=True)
        roots.append(str(local.resolve()))
    manifest=read(work/"action-manifest.json")
    write(work/"pooled-manifest.json",dict(Sources=manifest["Sources"],FrozenDirectory=roots[0],PreviousBooks=roots[1],Study=p["Study"]))
def evaluate(work):
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"POOLED_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"source-provenance.json").write_bytes((work/"action-provenance.json").read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),"--adaptive-volume-domain",str(work/"pooled-manifest.json"),str(OUT)],check=True)
    result=read(OUT/"summary.json")
    need(result["Study"]=="OWNER_NATIVE_ADAPTIVE_VOLUME_DOMAIN_1" and result["OriginalPoliciesReplayed"]==result["OriginalPredictorsRefitted"]==result["Orders"]==result["SourceBrokerRequests"]==0 and not result["CloudActivated"] and not result["IndependentConfirmation"],"POOLED_RESULT_SCOPE")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["prepare","evaluate"]);a.add_argument("--work",type=Path,required=True);v=a.parse_args()
    (prepare if v.stage=="prepare" else evaluate)(v.work)
