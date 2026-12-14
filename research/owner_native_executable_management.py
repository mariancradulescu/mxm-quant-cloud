"""Consume one new management policy on the immutable original native forecasts.
No original policy rerun, refit, new source requests or orders."""
import argparse, collections, os, shutil, subprocess
from pathlib import Path
from decimal import Decimal
from . import owner_robust_executable_successor as prior
from . import owner_annual_complete_monetary_readback as accepted
from . import bounded_result_restore as bounded
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody_new import derive_recipient
from .verified_research_cache import sha,seal_files
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/native-executable-management-comparison-20261215.json")
OUT=Path("evidence/native-executable-management-comparison")
STUDY="OWNER_NATIVE_EXECUTABLE_MANAGEMENT_COMPARISON_1"
SOURCE="606a7f44197fffa0b89169460a6d0bb334a568af"
FILES={"ADAPTIVE_NATIVE-native-forecasts.json":"825330fd310cd655d5fb05412504a584c6d42c77cbc4baf4aa20ab05d6d2cadb",
       "native-complementary-origin-receipts.json":"ee06f5b5165d336f061da225006853e84065aef01186f0de74ea4345711ef3f6"}
ARTIFACT_SHA="51f7d0b95ee07fdbcef892aafbe89dcd75fced8c2287631ba7b8fdb86885ed1e"
def check():
    p=read(REG);old=prior.check()
    need(p["Study"]==STUDY and p["SourceCommit"]==SOURCE and p["From"]==old["From"] and p["Until"]==old["Until"] and
        p["CommonForecasts"]==9649 and p["InitialCapitalEur"]==300 and p["Policy"]=="EXECUTABLE_MANAGEMENT_COMPETITION" and
        p["OriginalPoliciesReplayed"]==p["OriginalForecastsRefitted"]==p["CapitalResets"]==p["Orders"]==p["SourceBrokerRequests"]==0 and
        not p["CloudActivated"] and not p["HistoricalBrokerAuthorityCertified"] and not p["AnnualQualification"],"EXECUTABLE_MANAGEMENT_REGISTRATION")
    return p
def prepare(work):
    p=check();prior.OUT=work/"original-restore-receipt";prior.prepare(work)
    OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    # Exact original PR receipt artifact, verified archive, no reconciliation rerun.
    verified_download(16817763535,49413284337,ARTIFACT_SHA,OUT/"original-realization",archive_copy=OUT/"original-realization.zip")
    rec=OUT/"original-realization"
    expected={"summary.json","details.json","source-targets.json","revision.txt"}
    actual={}
    for line in (rec/"SHA256SUMS").read_text().splitlines():
        h,n=line.split("  ",1);need(n in expected and n not in actual and sha(rec/n)==h,"REALIZATION_MEMBER_HASH");actual[n]=h
    need(set(actual)==expected and (rec/"revision.txt").read_text().strip()=="c2618bce93949db79f0998f979fb62a3e97c91d2","REALIZATION_EXACT_REVISION")
    s=read(rec/"summary.json");targets=read(rec/"source-targets.json")
    need(s["SourceCommit"]==SOURCE and s["SourceTargets"]==len(targets)==980 and
         sum(b["MatchedEpisodes"] for b in s["Books"])==2249 and s["Orders"]==s["OriginalPoliciesReplayed"]==0,"REALIZATION_COMPLETE")
    original=work/"original-evidence"
    members=accepted.restore_git(SOURCE,"evidence/native-complementary-economic-consumption/",original,"DURABLE_SHA256SUMS",
        required_prefixes=["protected-cipher/","summary.json","input-binding.json","registration.json","revision.txt"])
    binding=read(original/"input-binding.json");baseline=read(original/"summary.json")
    need((original/"revision.txt").read_text().strip()=="c81e5595f9143689e60fbc155d1d646b3f0639d8" and
        baseline["Study"]=="OWNER_NATIVE_COMPLEMENTARY_ECONOMIC_CONSUMPTION_1" and baseline["CommonForecasts"]==9649 and
        baseline["RawTimestampGroups"]==41022826 and baseline["Orders"]==0 and
        sha(original/"input-binding.json")=="b7128d3e30d04921759545be4cfe0add3d94aae41f97569a2fa1edd41c17d3a4" and
        sha(original/"registration.json")=="08855866ba61651e6f6cf6cefa763f342617e9b818d0345ddbbde3bd3d3d97f1","ORIGINAL_NATIVE_AUTHORITY")
    restored=bounded.restore(original/"protected-cipher",work/"restored-native",os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),
        49404948521,baseline["Study"],sha(original/"input-binding.json"),sha(original/"registration.json"),required_paths=list(FILES))
    need(restored==FILES,"ORIGINAL_NATIVE_FILES_EXACT")
    root=work/"model-input";manifest=read(root/"manifest.json")
    need(manifest["Files"]==binding["OriginalCacheFiles"] and all(sha(root/n)==h for n,h in manifest["Files"].items()),"ORIGINAL_MONETARY_CACHE_EXACT")
    manifest.update(RegistrationSha256=sha(REG),ContextMode="UNCONDITIONAL",AllowAlternativeFx=True,ExecutableManagementCompetition=True,ExecutionStudy=STUDY)
    write(root/"manifest.json",manifest)
    shutil.copyfile(rec/"source-targets.json",root/"exposed-targets.json")
    write(OUT/"input-binding.json",dict(SourceCommit=SOURCE,OriginalEvidenceMembers=members,OriginalFiles=restored,
        ConsumerManifestSha256=sha(root/"manifest.json"),RegistrationSha256=sha(REG),SourceTargetsSha256=sha(root/"exposed-targets.json"),
        OriginalRealizationArchiveSha256=ARTIFACT_SHA,OriginalCacheFiles=manifest["Files"],NoCanonicalTickDecodeRepeated=True,SourceBrokerRequests=0))
    shutil.copyfile(original/"summary.json",OUT/"original-baseline.json")
    shutil.rmtree(original)
def compare_authority():
    root=OUT/"original-realization";cases=[c for b in read(root/"details.json") for c in b["SourceCases"]]
    rows=read(OUT/"authority/source-authority.json");index={(x["Symbol"],x["At"]):x for x in rows}
    need(len(index)==len(rows)==980 and len(cases)==893 and all(c["UniqueRequest"] for c in cases),"REALIZATION_AUTHORITY_ASSOCIATION")
    counts=collections.Counter();out=[]
    for c in cases:
        req=index[(c["Symbol"],c["CloseRequestedAt"])];fill=index[(c["Symbol"],c["ClosedAt"])]
        matching=not req["ConditionalQuoteKnown"] and fill["ConditionalQuoteKnown"]
        counts["RequestUnknownFillKnown" if matching else "AuthorityMismatch"]+=1
        out.append(dict(Book=c["Book"],PositionId=c["PositionId"],Symbol=c["Symbol"],CloseRequestedAt=c["CloseRequestedAt"],
            ClosedAt=c["ClosedAt"],RequestToFillMs=c["RequestToFillMs"],RequestAuthority=req["Authority"],FillAuthority=fill["Authority"],
            RequestUnknownFillKnown=matching,NetEur=c["NetEur"],GrossEur=c["GrossEur"]))
    write(OUT/"authority-episodes.json",out)
    write(OUT/"authority-association-summary.json",dict(Episodes=len(cases),**counts,CounterfactualSavingsCertified=False))
def evaluate(work):
    check();need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_CLI_PASSWORD")),"EXECUTABLE_MANAGEMENT_CREDENTIAL_FREE")
    root=work/"model-input";b=read(OUT/"input-binding.json");m=read(root/"manifest.json")
    need(b["ConsumerManifestSha256"]==sha(root/"manifest.json") and b["RegistrationSha256"]==sha(REG) and b["SourceTargetsSha256"]==sha(root/"exposed-targets.json") and
        all(sha(root/n)==h for n,h in m["Files"].items()) and all(sha(work/"restored-native"/n)==h for n,h in FILES.items()),"EXECUTABLE_MANAGEMENT_PREFLIGHT")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll","--native-complementary-economic",str(work),str(OUT)],check=True)
    s=read(OUT/"summary.json");before=read(OUT/"original-baseline.json")
    need(s["Study"]==STUDY and s["RawTimestampGroups"]==before["RawTimestampGroups"]==41022826 and s["CommonForecasts"]==9649 and
        len(s["Books"])==1 and s["Books"][0]["Name"]=="ADAPTIVE_NATIVE" and s["InitialCapitalEurPerAlternative"]==300 and
        s["CapitalResets"]==s["Orders"]==s["OriginalPoliciesReplayed"]==s["OriginalForecastsRefitted"]==0 and
        not s["AnnualQualification"] and not s["HistoricalBrokerAuthorityCertified"] and not s["ContinuousDrawdownCertified"],"EXECUTABLE_MANAGEMENT_RESULT_SCOPE")
    compare_authority()
    old=next(x for x in before["Books"] if x["Name"]=="ADAPTIVE_NATIVE");new=s["Books"][0]
    oldMoney=next(x for x in before["Money"] if x["Name"]=="ADAPTIVE_NATIVE");newMoney=s["Money"][0]
    result=dict(Before=old,After=new,BeforeMoney=oldMoney,AfterMoney=newMoney,
        DeltaClosedNetEur=new["ModelClosedNetEur"]-old["ModelClosedNetEur"],SameFrozenForecasts=True,OriginalPoliciesReplayed=0,
        ConditionalExposedComparison=True,IndependentConfirmation=False,AnnualQualification=False,FinalProductEngineMigrated=False)
    write(OUT/"comparison.json",result)
    print("EXECUTABLE_MANAGEMENT_COMPARISON",result,flush=True)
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
