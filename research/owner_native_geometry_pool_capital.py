"""Transfer geometry pooling to new native common books on conserved monetary readbacks.
This is a distinct mechanism/population from PGD ridge; no original policies rerun.
"""
import argparse, os, subprocess
from pathlib import Path
from . import owner_native_pooled_action_capital as previous
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha

REG=Path("ops/native-geometry-pool-capital-20261211.json")
OUT=Path("evidence/native-geometry-pool-capital")
STUDY="OWNER_NATIVE_GEOMETRY_POOL_CAPITAL_1"
COMMIT="2ccfb69f1d269eae0b551c3f913389b7ca33c8d0"
POLICIES=["GEOMETRY_FLAT_UTILITY_RISK","GEOMETRY_KERNEL_UTILITY_RISK"]

def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["ReadbackCommit"]==COMMIT and
         p["ReadbackStudy"]=="OWNER_NATIVE_POOLED_ACTION_CAPITAL_1" and
         p["OriginalRegistration"]==str(previous.REG) and p["Policies"]==POLICIES and
         p["Sources"]==["CURRENT_EXPOSED","EARLIER_13W_EXPOSED"] and
         p["ExpectedPhysicalIdentities"]==[16203,22807] and p["ExpectedAppearances"]==[31229,34474] and
         p["CapitalPerAlternativeEur"]==300 and p["Costs"]==[0,2] and
         p["OriginalPoliciesReplayed"]==p["OriginalLabelsRegenerated"]==p["OriginalPredictorsRefitted"]==
         p["SourceBrokerRequests"]==p["Orders"]==0 and not p["CloudActivated"] and
         not p["IndependentConfirmation"] and not p["ContinuousDrawdownCertified"] and p["NotExactPgdPopulation"],
         "GEOMETRY_CAPITAL_REGISTRATION")
    return p

def prepare(work):
    p=check()
    previous.prepare(work)
    base="evidence/native-pooled-action-capital"
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",COMMIT],check=True)
    names=subprocess.check_output(["git","ls-tree","-r","--name-only",COMMIT,base],text=True).splitlines()
    selected=[n for n in names if Path(n).name.startswith(("identities-","stop-quote-witnesses-","book-POOLED_")) or
              Path(n).name in ("summary.json","registration.json","revision.txt","SHA256SUMS")]
    need(bool(selected) and base+"/SHA256SUMS" in selected,"GEOMETRY_CAPITAL_ARCHIVE_ROSTER")
    dest=work/"readbacks";dest.mkdir()
    with subprocess.Popen(["git","archive",COMMIT,*selected],stdout=subprocess.PIPE) as archive:
        subprocess.run(["tar","-xf","-","-C",str(dest)],stdin=archive.stdout,check=True)
        archive.stdout.close();need(archive.wait()==0,"GEOMETRY_CAPITAL_ARCHIVE")
    local=dest/base
    expected={str(Path(n).relative_to(base)) for n in selected if not n.endswith("SHA256SUMS")}
    lines=[l for l in (local/"SHA256SUMS").read_text().splitlines() if l.split(maxsplit=1)[1].removeprefix("*").removeprefix("./") in expected]
    need(len(lines)==len(expected),"GEOMETRY_CAPITAL_ARCHIVE_HASH_ROSTER")
    (local/"selected-checksums.txt").write_text("\n".join(lines)+"\n")
    subprocess.run(["sha256sum","-c","selected-checksums.txt"],cwd=local,stdout=subprocess.DEVNULL,check=True)
    summary=read(local/"summary.json")
    need(summary["Study"]==p["ReadbackStudy"] and
         [x["Source"] for x in summary["Sources"]]==p["Sources"] and
         [x["DistinctIdentities"] for x in summary["Sources"]]==p["ExpectedPhysicalIdentities"] and
         [x["Appearances"] for x in summary["Sources"]]==p["ExpectedAppearances"] and
         (local/"registration.json").read_bytes()==previous.REG.read_bytes(),"GEOMETRY_CAPITAL_READBACK_POPULATION")
    manifest=read(work/"pooled-manifest.json")
    manifest["ReadbackDirectory"]=str(local.resolve())
    manifest["Study"]=STUDY
    write(work/"geometry-manifest.json",manifest)
    write(work/"geometry-readback.json",dict(Commit=COMMIT,SummarySha256=sha(local/"summary.json"),
        SelectedChecksumsSha256=sha(local/"selected-checksums.txt"),Files=len(expected),
        OriginalReadbackStudy=p["ReadbackStudy"],OriginalSourceIdentity=[x["SourceSha256"] for x in summary["Sources"]],
        ManifestSha256=sha(work/"geometry-manifest.json"),RegistrationSha256=sha(REG)))

def evaluate(work):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_CLI_PASSWORD")),"GEOMETRY_CAPITAL_CREDENTIAL_FREE")
    receipt=read(work/"geometry-readback.json")
    need(receipt["Commit"]==COMMIT and receipt["ManifestSha256"]==sha(work/"geometry-manifest.json") and
         receipt["RegistrationSha256"]==sha(REG),"GEOMETRY_CAPITAL_BOUND_RECEIPT")
    OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"readback-receipt.json").write_bytes((work/"geometry-readback.json").read_bytes())
    (OUT/"source-provenance.json").write_bytes((work/"action-provenance.json").read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),
        "--pooled-action-capital",str(work/"geometry-manifest.json"),str(OUT)],check=True)
    result=read(OUT/"summary.json")
    need(result["Study"]==STUDY and result["ManifestSha256"]==receipt["ManifestSha256"] and
         result["GeometryTransfer"] and result["ConservedReadbacksReused"] and
         [x["Source"] for x in result["Sources"]]==p["Sources"] and
         [x["DistinctIdentities"] for x in result["Sources"]]==p["ExpectedPhysicalIdentities"] and
         all(x["SameSupportFlatAndKernel"] for x in result["Sources"]) and
         result["OriginalPoliciesReplayed"]==result["OriginalLabelsRegenerated"]==result["OriginalPredictorsRefitted"]==
         result["Orders"]==result["SourceBrokerRequests"]==0 and not result["CloudActivated"] and
         not result["IndependentConfirmation"] and not result["ContinuousDrawdownCertified"],"GEOMETRY_CAPITAL_RESULT_SCOPE")

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"])
    a.add_argument("--work",type=Path);v=a.parse_args();check()
    if v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
