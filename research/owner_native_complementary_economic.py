"""New native forecast consumption using existing conditional monetary book and exact source cache."""
import argparse, os, shutil, subprocess
from pathlib import Path
from . import owner_robust_executable_successor as prior
from . import owner_annual_m15_incremental_prediction as bars
from .custody_new import derive_recipient
from .verified_research_cache import sha, seal_files
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/native-complementary-economic-consumption-20261214.json")
OUT=Path("evidence/native-complementary-economic-consumption")
STUDY="OWNER_NATIVE_COMPLEMENTARY_ECONOMIC_CONSUMPTION_1"
ARMS=("COMMON_H1","FIXED_M15","ADAPTIVE_NATIVE","ADAPTIVE_CALIBRATED","PAST_DRIFT","LAST_BAR_DIRECTION")
def check():
    p=read(REG); old=prior.check(); bars.native_check()
    need(p["Study"]==STUDY and p["MonetarySourceRun"]==old["SourceRun"] and p["MonetarySourceRevision"]==old["SourceRevision"] and
        p["From"]==old["From"] and p["Until"]==old["Until"] and p["Arms"]==list(ARMS) and p["InitialCapitalEurPerAlternative"]==300 and
        p["Calibration"]=="DAY_BALANCED_PRIOR_MATURED_NONNEGATIVE_ORIGIN_SLOPE" and p["CalibrationMinimumRows"]==24 and p["CalibrationMinimumDays"]==3 and
        p["CapitalResets"]==p["SourceBrokerRequests"]==p["Orders"]==p["OriginalPoliciesReplayed"]==p["OriginalForecastsRefitted"]==0 and
        not any(p[k] for k in ("CloudActivated","HistoricalBrokerAuthorityCertified","ContinuousDrawdownCertified","IndependentConfirmation","AnnualQualification")),
        "NATIVE_ECONOMIC_REGISTRATION")
    return p
def prepare(work):
    p=check()
    # Existing verified restore; its receipt is kept intact as a source receipt,
    # never as a new claim of execution of the old policy.
    prior.OUT=work/"original-restore-receipt"
    prior.prepare(work)
    bars.prepare(work/"native-info")
    OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"original-restore-binding.json").write_bytes((prior.OUT/"input-binding.json").read_bytes())
    (OUT/"native-source-provenance.json").write_bytes((work/"native-info/provenance.json").read_bytes())
    root=work/"model-input"; manifest=read(root/"manifest.json")
    original=sha(root/"manifest.json")
    need(all(sha(root/n)==d for n,d in manifest["Files"].items()),"NATIVE_ECONOMIC_ORIGINAL_CACHE_HASH")
    manifest.update(RegistrationSha256=sha(REG),ContextMode="UNCONDITIONAL",ExecutionStudy=STUDY)
    write(root/"manifest.json",manifest)
    write(OUT/"input-binding.json",dict(OriginalConsumerManifestSha256=original,ConsumerManifestSha256=sha(root/"manifest.json"),
        RegistrationSha256=sha(REG),NativeH1Sha256=sha(work/"native-info/h1/source.json"),NativeM15Sha256=sha(work/"native-info/m15.json"),
        OriginalCacheFiles=manifest["Files"],NoCanonicalTickDecodeRepeated=True,SourceBrokerRequests=0))
def evaluate(work):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_CLI_PASSWORD")),"NATIVE_ECONOMIC_CREDENTIAL_FREE")
    binding=read(OUT/"input-binding.json");root=work/"model-input";manifest=read(root/"manifest.json")
    need(binding["ConsumerManifestSha256"]==sha(root/"manifest.json") and binding["RegistrationSha256"]==sha(REG) and
        binding["NativeH1Sha256"]==sha(work/"native-info/h1/source.json") and binding["NativeM15Sha256"]==sha(work/"native-info/m15.json") and
        all(sha(root/n)==d for n,d in manifest["Files"].items()),"NATIVE_ECONOMIC_INPUT_PREFLIGHT")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll","--native-complementary-economic",str(work),str(OUT)],check=True)
    s=read(OUT/"summary.json")
    need(s["Study"]==STUDY and [x["Name"] for x in s["Books"]]==list(ARMS) and s["CommonForecasts"]>0 and
        s["InitialCapitalEurPerAlternative"]==300 and s["CapitalResets"]==s["Orders"]==s["OriginalPoliciesReplayed"]==s["OriginalForecastsRefitted"]==0 and
        not s["AnnualQualification"] and not s["IndependentConfirmation"] and not s["ContinuousDrawdownCertified"],"NATIVE_ECONOMIC_RESULT_SCOPE")
    for book in s["Books"]:print("NATIVE_COMPLEMENTARY_ECONOMIC_BOOK",book,flush=True)
def seal(work):
    root=work/"model-input/protected"
    if not root.is_dir() or not (OUT/"input-binding.json").is_file():return
    paths=sorted(root.glob("*.json"))
    if not paths:return
    public,_=derive_recipient(os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode())
    complete=(OUT/"summary.json").is_file()
    seal_files([(f,f.name) for f in paths],OUT/"protected-cipher",public,os.environ["GITHUB_RUN_ID"],STUDY,
        sha(OUT/"input-binding.json"),complete=complete,protocol_sha=sha(REG))
    write(OUT/"protected-preservation.json",dict(Complete=complete,Files=len(paths),ProtectedOriginalsPreserved=True,Orders=0))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","seal"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    else:seal(v.work)
