"""New bounded isolated native economic observations; reuse conserved quote and forecast inputs.
No prior strategy replay, refit, broker request, or qualification."""
import argparse,hashlib,os,shutil,subprocess
from pathlib import Path
from . import owner_annual_prepared_monetary_cache as annual
from . import owner_annual_complete_monetary_readback as accepted
from . import owner_native_executable_management as shared
from . import owner_annual_terminal_report_recovery as terminal
from . import bounded_result_restore as bounded
from .verified_research_cache import sha,seal_files
from .custody_new import derive_recipient
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/annual-independent-observation-20261215.json")
OUT=Path("evidence/annual-independent-observation")
RECOVERY=Path("ops/annual-independent-observation-custody-recovery-20261215.json")
STUDY="OWNER_ANNUAL_INDEPENDENT_EXECUTABLE_OBSERVATION_1"
def check():
    p=read(REG);a=annual.check();t=terminal.check()
    need(p["Study"]==STUDY and p["WarmupFrom"]==a["From"] and p["ObservationFrom"]==a["ExistingUntil"] and
        p["Until"]==p["ObservationFrom"]+7*annual.DAY and p["AnnualCacheCommit"]=="422c9c529725a32575818be5ab4d5ba851a030e4" and
        p["AnnualCacheRun"]==49406077996 and p["DecemberCommit"]=="1946d73b0bbe29a4a97ff7829c511009e5b818e4" and
        p["SourceRun"]==t["OriginalRun"] and p["SourceCommit"]==t["SourceCommit"] and
        p["ReferenceCommit"]=="db2cdaa123a913c2fe0c3eb892513fb44c245ab1" and
        p["ReferenceSha256"]=="8e4e6efd10214f0f421de6bdd03dc3889e59e3e9a639dc3579b57459a693acef" and
        p["InitialIsolatedObserverCapitalEur"]==300 and p["PreserveAllObservedRiskReserve"] and p["IndependentObservationOnly"] and
        p["OriginalPoliciesReplayed"]==p["OriginalForecastsRefitted"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        not p["AnnualQualification"] and not p["CloudActivated"],"INDEPENDENT_OBSERVATION_REGISTRATION")
    if RECOVERY.exists():
        r=read(RECOVERY);raw=REG.read_bytes()
        need(r["Study"]==STUDY and r["FailedRun"]==49539991039 and r["FailedJob"]==152526826434 and
            r["OriginalProtocolBlob"]==hashlib.sha1(b"blob "+str(len(raw)).encode()+b"\x00"+raw).hexdigest() and
            r["Cause"]=="MISSING_EXISTING_CUSTODY_ENVIRONMENT" and r["Environment"]=="mxm-r3-custody-v1" and
            r["OriginalObserverExecuted"] is False and r["EconomicProtocolUnchanged"] is True and
            r["ProtectionsRelaxed"] is False and r["NewBrokerRequests"]==r["Orders"]==0,"INDEPENDENT_CUSTODY_RECOVERY_BINDING")
        workflow=Path(".github/workflows/owner-annual-independent-observation.yml").read_text()
        job=workflow.split("\n  evaluate:\n",1)[1].split("\n  conserve:\n",1)[0]
        need("\n    environment: mxm-r3-custody-v1\n" in job and
            job.count("R3_CUSTODY_PRIVATE_KEY_PEM:")==2,"INDEPENDENT_CUSTODY_JOB_SCOPE")
    return p,a,t
def installed_key():
    key=os.environ.get("R3_CUSTODY_PRIVATE_KEY_PEM","").encode()
    if not key.strip():raise ValueError("INDEPENDENT_CUSTODY_SECRET_UNAVAILABLE")
    try:
        derive_recipient(key)
    except Exception:
        raise ValueError("INDEPENDENT_CUSTODY_KEY_PREFLIGHT_FAILED") from None
    return key
def prepare(work,successor=None,successor_reg=None):
    p,a,t=check();key=installed_key()
    until=p['Until'] if successor is None else successor['ObservationUntil']
    protocol=REG if successor is None else successor_reg
    need(protocol is not None,'INDEPENDENT_PREPARED_PROTOCOL')
    annual.prior.OUT=work/"prefix-receipt";annual.prior.prepare(work)
    root=work/"model-input";m=read(root/"manifest.json")
    need(sha(root/"ticks.bin.gz")==a["ExistingTickSha256"] and sha(root/"coverage.json")==a["ExistingCoverageSha256"] and
        sha(root/"h1/source.json")==a["H1Sha256"],"INDEPENDENT_EXACT_PREFIX")
    durable=work/"durable";accepted.restore_git(p["AnnualCacheCommit"],"evidence/annual-prepared-monetary-cache/",durable,"DURABLE_SHA256SUMS")
    index=read(durable/"index.json");summary=read(durable/"summary.json")
    need(index["Complete"] and summary["Complete"] and str(index["Run"])==str(p["AnnualCacheRun"]) and
        index["Months"][0]=={"Month":"2024-12","Commit":p["DecemberCommit"]},"INDEPENDENT_DECEMBER_PIN")
    # Annual information panel is exact shared annual H1, not the prefix-only H1 view.
    sharedroot=work/"shared-evidence"
    accepted.restore_git(index["SharedCommit"],"evidence/annual-prepared-monetary-cache/shared/",sharedroot,"DURABLE_SHA256SUMS")
    sb=read(sharedroot/"shared-binding.json")
    need(sha(sharedroot/"shared-binding.json")==summary["SharedBindingSha256"],"INDEPENDENT_SHARED_BINDING")
    got=bounded.restore(sharedroot/"cipher",work/"shared-restored",key,index["Run"],annual.STUDY,sha(sharedroot/"shared-binding.json"),sha(annual.REG))
    need(got==sb["Files"],"INDEPENDENT_SHARED_EXACT")
    for n in annual.SHARED:
        if n=="m15.json":shutil.copyfile(work/"shared-restored"/n,root/n)
        else:need(sha(root/n)==got[n],"INDEPENDENT_SHARED_PARITY")
    src=work/"december-evidence"
    accepted.restore_git(p["DecemberCommit"],"evidence/annual-prepared-monetary-cache/2024-12/",src,"DURABLE_SHA256SUMS")
    mb=read(src/"month-binding.json")
    need(mb["Month"]=="2024-12" and mb["From"]==p["ObservationFrom"] and mb["Until"]>=until and
        sha(src/"month-binding.json")==summary["Months"][0]["BindingSha256"] and
        mb["SharedBindingSha256"]==summary["SharedBindingSha256"],"INDEPENDENT_MONTH_BINDING")
    part=work/"december-restored"
    need(bounded.restore(src/"cipher",part,key,index["Run"],annual.STUDY,sha(src/"month-binding.json"),sha(annual.REG))==mb["Files"],"INDEPENDENT_DECEMBER_BYTES")
    coverage=read(root/"coverage.json")+read(part/"coverage.json")
    annual.coverage_check(coverage,m["Symbols"],m["From"],mb["Until"])
    write(root/"coverage.json",[x for x in coverage if x["Day"]<until])
    # Concatenate verified gzip members. Native reader stops exactly at day 8.
    with (root/"bounded-observation-ticks.bin.gz").open("xb") as target:
        for f in (root/"ticks.bin.gz",part/"ticks.bin.gz"):
            with f.open("rb") as source:shutil.copyfileobj(source,target)
    original=work/"annual-original";accepted.restore_git(p["SourceCommit"],terminal.ROOT,original,"DURABLE_SHA256SUMS",
        required_prefixes=["protected-cipher/","registration.json","input-binding.json"])
    need(sha(original/"input-binding.json")==t["OriginalInputSha256"] and sha(original/"registration.json")==t["OriginalProtocolSha256"] and
        sha(original/"protected-cipher/checkpoint-receipt.json")==t["OriginalReceiptSha256"],"INDEPENDENT_ORIGINAL_FORECAST_BINDING")
    expected={"annual-causal-selected-forecasts.json":t["PlainFiles"]["annual-causal-selected-forecasts.json"],
        "native-complementary-origin-receipts.json":"ca026fb8d14ca14e123fb28d83b0075b98033606657d6a671d2600408f7c5c38"}
    restored=bounded.restore(original/"protected-cipher",work/"annual-forecast-restore",key,t["OriginalRun"],t["OriginalStudy"],
        t["OriginalInputSha256"],t["OriginalProtocolSha256"],required_paths=list(expected),expected_complete=False)
    need(restored==expected,"INDEPENDENT_EXACT_ANNUAL_FORECASTS")
    prefix=work/"native-prefix"
    accepted.restore_git(shared.SOURCE,"evidence/native-complementary-economic-consumption/",prefix,"DURABLE_SHA256SUMS",
        required_prefixes=["protected-cipher/","summary.json","input-binding.json","registration.json"])
    need(sha(prefix/"input-binding.json")=="b7128d3e30d04921759545be4cfe0add3d94aae41f97569a2fa1edd41c17d3a4" and
        sha(prefix/"registration.json")=="08855866ba61651e6f6cf6cefa763f342617e9b818d0345ddbbde3bd3d3d97f1","INDEPENDENT_NATIVE_PREFIX_BINDING")
    need(bounded.restore(prefix/"protected-cipher",work/"prefix-forecast-restore",key,49404948521,
        "OWNER_NATIVE_COMPLEMENTARY_ECONOMIC_CONSUMPTION_1",sha(prefix/"input-binding.json"),sha(prefix/"registration.json"),
        required_paths=["native-complementary-origin-receipts.json"])=={"native-complementary-origin-receipts.json":shared.FILES["native-complementary-origin-receipts.json"]},"INDEPENDENT_PREFIX_MATURITIES")
    forecasts=read(work/"annual-forecast-restore/annual-causal-selected-forecasts.json")
    origins=read(work/"prefix-forecast-restore/native-complementary-origin-receipts.json")+read(work/"annual-forecast-restore/native-complementary-origin-receipts.json")
    need(len(forecasts)==63106 and len({(x["Symbol"],x["H"],x["At"],x["Target"]) for x in forecasts})==len(forecasts) and
        len({(x["Symbol"],x["At"]) for x in origins})==len(origins),"INDEPENDENT_ORIGINAL_ROSTER")
    write(root/"observation-forecasts.json",[x for x in forecasts if x["At"]<until])
    write(root/"observation-origins.json",[x for x in origins if x["At"]<until])
    ref=work/"reference-cycles";accepted.restore_git(p["ReferenceCommit"],"evidence/complete-cycle-joint-capital/",ref,"DURABLE_SHA256SUMS",required_prefixes=["reference-complete-cycles.json"])
    bank=ref/"reference-complete-cycles.json";need(sha(bank)==p["ReferenceSha256"] and len(read(bank))==541,"INDEPENDENT_REFERENCE_BANK")
    shutil.copyfile(bank,root/"cycle-bank.json")
    m.update(Until=until,SegmentFrom=m["From"],RegistrationSha256=sha(protocol),Ticks="bounded-observation-ticks.bin.gz",
        SeparateQuoteGapGeometry=True,IndependentCycleObservation=True,NativeCompleteCycleLearning=True,NativeAnnualJointOpening=False,
        AnnualContinuitySelection=True,DirectionalHeldAuthority=True,ExecutableManagementCompetition=True,ReconcileFundingCharges=True,
        AllowAlternativeFx=True,ContextMode="UNCONDITIONAL",Policy="DAY_BALANCED_EXECUTABLE_DISTRIBUTION_V1")
    m["Files"]={n:sha(root/n) for n in (*annual.SHARED,"coverage.json",m["Ticks"],"cycle-bank.json","observation-forecasts.json","observation-origins.json")}
    if successor is not None:
        source=work/"prior-observer"
        accepted.restore_git(successor["PriorObserverCommit"],"evidence/annual-independent-observation/",source,"DURABLE_SHA256SUMS",
            required_prefixes=["protected-cipher/","registration.json","input-binding.json","observation-result.json"])
        report=read(source/"observation-result.json")
        need(sha(source/"input-binding.json")==successor["PriorInputSha256"] and
            sha(source/"registration.json")==successor["PriorProtocolSha256"] and
            sha(source/"protected-cipher/checkpoint-receipt.json")==successor["PriorReceiptSha256"] and
            report["Matured"]==report["Positive"]==2 and report["Until"]==successor["ObservationFrom"] and report["Orders"]==0 and
            not report["PortfolioEvaluated"],"INDEPENDENT_MATURE_SOURCE_BINDING")
        seed=work/"prior-observer-seed"
        restored_seed=bounded.restore(source/"protected-cipher",seed,key,successor["PriorObserverRun"],STUDY,
            successor["PriorInputSha256"],successor["PriorProtocolSha256"])
        need(restored_seed=={"observation-private.json":successor["PriorPlainSha256"]},"INDEPENDENT_PRIOR_EXACT_MATURE_ROWS")
        shutil.copyfile(seed/"observation-private.json",root/"observer-seed.json")
        m["Files"]["observer-seed.json"]=sha(root/"observer-seed.json")
        m.update(AvailabilityAwareObservation=True,ObservationStart=successor["ObservationFrom"])
    write(root/"manifest.json",m)
    OUT.mkdir(parents=True,exist_ok=False);(OUT/"registration.json").write_bytes(protocol.read_bytes())
    if successor is None and RECOVERY.exists():(OUT/"execution-recovery.json").write_bytes(RECOVERY.read_bytes())
    write(OUT/"input-binding.json",dict(ManifestSha256=sha(root/"manifest.json"),Files=m["Files"],SourceForecasts=restored,
        SourceCommit=p["SourceCommit"],DecemberCommit=p["DecemberCommit"],OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0))
def evaluate(work):
    p,_,_=check();root=work/"model-input";m=read(root/"manifest.json");b=read(OUT/"input-binding.json")
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN")) and
        sha(root/"manifest.json")==b["ManifestSha256"] and m["RegistrationSha256"]==sha(REG) and m["Files"]==b["Files"] and
        all(sha(root/n)==v for n,v in m["Files"].items()),"INDEPENDENT_OFFLINE_INPUT")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll","--annual-independent-observation",str(work),str(OUT)],check=True)
    s=read(OUT/"observation-result.json");rows=read(root/"observation-private.json");gap=read(OUT/"gap-classification.json")
    need(s["From"]==p["ObservationFrom"] and s["Until"]==p["Until"] and s["Scheduled"]==168 and s["QuoteRows"]>=73901744 and
        s["Matured"]==len(rows)==s["Positive"]+s["Negative"]+s["Zero"] and
        all(not x["CurrentPolicy"] and x["PolicySource"]=="ANNUAL_INDEPENDENT_EXECUTABLE_OBSERVER" and x["MonetaryComplete"] for x in rows) and
        all(x["ReservePreserved"] for x in gap) and not s["PortfolioEvaluated"] and not s["ObserverFundsTransferred"] and
        s["Orders"]==s["OriginalPoliciesReplayed"]==0 and not s["AnnualQualification"],"INDEPENDENT_RESULT_SCOPE")
    print("INDEPENDENT_OBSERVATION",s["Issued"],s["Matured"],s["Positive"],s["Negative"],sum(x["ObservedRepriced"] for x in s["Probes"]),flush=True)
def seal(work):
    src=work/"model-input/observation-private.json"
    if not src.is_file():return
    key=installed_key();public,_=derive_recipient(key)
    receipt=seal_files([(src,src.name)],OUT/"protected-cipher",public,os.environ["GITHUB_RUN_ID"],STUDY,
        sha(OUT/"input-binding.json"),complete=(OUT/"observation-result.json").is_file(),protocol_sha=sha(REG))
    write(OUT/"private-preservation.json",dict(Protected=True,ReceiptSha256=sha(OUT/"protected-cipher/checkpoint-receipt.json"),Orders=0))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","seal"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    else:seal(v.work)
