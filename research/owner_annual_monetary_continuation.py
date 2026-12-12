"""Continue the conserved annual common books; never reset or rerun their prefix."""
import argparse,collections,datetime,gzip,hashlib,heapq,json,os,shutil,sqlite3,struct,subprocess
from pathlib import Path
from . import owner_annual_conditional_monetary_prefix as base
from . import owner_annual_monetary_arithmetic_readback as restored
from . import owner_annual_ag_quote_decomposition as ag
from . import owner_canonical_annual_quote_information as q
from . import owner_canonical_source_store as core
from . import owner_canonical_annual_increment as inc
from . import owner_canonical_partition_checkpoint as checkpoint
from . import owner_annual_h1_adaptive_prediction as h1
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .verified_research_cache import sha,seal_files
from .custody_new import derive_recipient
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .decode import need
REG=Path("ops/annual-monetary-continuation-20261212.json")
RECOVERY=Path("ops/annual-monetary-continuation-recovery-20261212.json")
FILL_BASIS=Path("ops/annual-monetary-bid-fill-continuation-20261212.json")
OUT=Path("evidence/annual-monetary-continuation")
DAY=86400000
STUDY="OWNER_ANNUAL_MONETARY_CONTINUATION_1"
def check():
    p=read(REG);old=base.check();rp=restored.check()
    need(p["Study"]==STUDY and p["OriginalFrom"]==old["From"]==1727740800000 and
        p["From"]==old["Until"]==1728950400000 and p["Until"]==1759276800000 and
        p["PrefixRun"]==rp["Run"]==48939897628 and p["PrefixCommit"]==rp["SourceCommit"]==
        "b4f654944f6d03e36ebcfd75db121a575cd107bf" and
        p["ArithmeticReadbackRun"]==48942166412 and p["ArithmeticReadbackCommit"]=="12eae4239c7d40ecae3b7fc7efa03cf878a828a0" and
        p["PrefixCashEur"]=={"ENTRY_AND_PROTECTION":"283.33475655952429798470474018","ECONOMIC_MANAGEMENT":"283.17501955273773073463275314"} and
        p["PrefixTickRows"]==15984633 and p["AnnualTickRows"]==524180558 and
        p["InitialCapitalEur"]==300 and p["CapitalResets"]==p["PrefixStrategiesReplayed"]==p["OriginalForecastsRefitted"]==
        p["SourceBrokerRequests"]==p["Orders"]==0 and not p["AnnualQualification"] and
        p["PrefixResultsPreserved"] and p["HistoricalTermsRemainConditional"],"ANNUAL_CONTINUATION_REGISTRATION")
    if RECOVERY.exists():
        r=read(RECOVERY)
        need(r["RecoveryOf"]==48943605670 and r["Revision"]=="4f3c1757974d9781c4034b86f1cffd2718622a44" and
            r["Cause"]=="BOUNDARY_TARGET_BASENAME_VIOLATED_CANONICAL_PARTITION_CONTRACT" and not r["EconomicProtocolChanged"],
            "ANNUAL_CONTINUATION_RECOVERY_BINDING")
    f=read(FILL_BASIS)
    need(f["SupersedesRun"]==48944960989 and f["SupersedesRevision"]=="c6be2d862430be3c18830220f2efb0a1cf3ac59c" and
        f["EffectiveFrom"]==p["From"] and f["PrefixReplayed"]==f["CapitalResets"]==0 and
        f["Projection"]=="ORIGINAL_BID_TARGET_PLUS_CURRENT_EXECUTABLE_SPREAD","ANNUAL_CONTINUATION_BID_FILL_BINDING")
    return p,old
def boundary(parents,key,work,roster,day):
    coverage=[];count=0
    for symbol,identifier in roster.items():
        for which in ("BID","ASK"):
            d=q.domain(identifier,which);name=core.digest(core.canon([d,day]));history=parents.rows.get(name)
            need(bool(history),"ANNUAL_CONTINUATION_BOUNDARY_PARTITION")
            row,folder,run=history[-1];target=checkpoint.partition_target(work,row);inc.restore_part(folder,row,key,run,target)
            try:
                with sqlite3.connect(target.resolve().as_uri()+"?mode=ro",uri=True) as db:
                    need(json.loads(db.execute("SELECT identity FROM domain").fetchone()[0])==[d,day],"ANNUAL_CONTINUATION_BOUNDARY_DOMAIN")
                    intervals=core.union([[a,b] for a,b in db.execute("SELECT lo,hi FROM accessions WHERE complete=1")])
                    coverage.append(dict(Symbol=symbol,Side=which,Day=day,Intervals=intervals));count+=1
            finally:target.unlink()
    return coverage,count
def prepare(work):
    p,old=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"bid-fill-protocol.json").write_bytes(FILL_BASIS.read_bytes())
    if RECOVERY.exists():(OUT/"execution-recovery.json").write_bytes(RECOVERY.read_bytes())
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    prior=work/"prior"
    restored.prepare(prior)
    summary=read(prior/"summary.json")
    need(summary["From"]==p["OriginalFrom"] and summary["Until"]==p["From"] and not summary["AnnualQualification"],
        "ANNUAL_CONTINUATION_ORIGINAL_SCOPE")
    resume=work/"resume";resume.mkdir(mode=0o700)
    required=["market-continuation.json"]
    for book in base.check()["Books"]:required += [book+"-checkpoint.json",book+"-continuation.json"]
    need(len(required)==5,"ANNUAL_CONTINUATION_CONSUMER_INVENTORY")
    for name in required:
        src=prior/"restored"/name;need(src.is_file(),"ANNUAL_CONTINUATION_REQUIRED_"+name);shutil.copyfile(src,resume/name)
    for book in old["Books"]:
        status=read(prior/"restored"/(book+"-status.json"))
        need(status["Complete"] and str(status["Summary"]["CashEur"])==p["PrefixCashEur"][book] and
            status["Summary"]["OpenPositions"]==status["Summary"]["PendingIntents"]==0,"ANNUAL_CONTINUATION_PREFIX_CASH")
    write(OUT/"prefix-consumption.json",dict(PrefixRun=p["PrefixRun"],PrefixCommit=p["PrefixCommit"],
        ReadbackRun=p["ArithmeticReadbackRun"],RequiredFiles=required,Files={n:sha(resume/n) for n in required},
        PrefixCashEur=p["PrefixCashEur"],PrefixStrategyReplayed=False,CapitalReset=False,PeakReset=False))
    h1.prepare(work/"h1")
    original=work/"original-forecasts";verified_download(*old["Forecasts"],original)
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=original,check=True)
    records=[]
    for f in original.glob("forecast-receipts*.json.gz"):
        with gzip.open(f,"rt") as g:records.extend(base.frozen_json(g))
    need(records and len({(r["Symbol"],r["At"],r["H"],r["Target"]) for r in records})==len(records),"ANNUAL_CONTINUATION_FROZEN_IDENTITY")
    write(work/"frozen.json",records);del records
    source,receipt=base.restore_metadata(work,key,old,load_source=False)
    env={"PATH":os.defpath,"DOTNET_CLI_TELEMETRY_OPTOUT":"1","DOTNET_SKIP_FIRST_TIME_EXPERIENCE":"1","DOTNET_NOLOGO":"1"}
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll","--extract-terms",str(source),
        str(work/"all-terms.json"),str(OUT/"source-metadata-scope.json")],env=env,check=True)
    need(sha(source)==old["SourceSha256"],"ANNUAL_CONTINUATION_UNCHANGED_SOURCE")
    write(OUT/"terms-provenance.json",receipt);source.unlink()
    parents,_=ag.load(work,key,ag.check());roster=q.roster(work,key);symbols=sorted(roster)
    terms=read(work/"all-terms.json");by={r["Symbol"]:r for r in terms}
    write(work/"terms.json",[by[s] for s in symbols if s in by])
    write(OUT/"monetary-authority.json",[dict(Symbol=s,SourceSha256=old["SourceSha256"],
        SourceObservedAt=by[s]["SourceAcquiredAt"] if s in by else None,
        ConditionalModelTermsAvailable=s in by,HistoricalContractApplicability="UNKNOWN",
        Margin="CAPTURED_EUR_PER_UNIT_FIXED_MODEL",Leverage="HISTORICAL_NOT_CERTIFIED",
        Sessions="FRESH_ORIGINAL_QUOTE_OBSERVATIONS_NOT_HISTORICAL_SESSION_CERTIFICATION",
        Financing="DECLARED_CAPTURED_SCHEDULE_ACTUAL_CHARGE_CLOCK_FX_WHERE_KNOWN",
        OriginalSourceUnchanged=True) for s in symbols])
    metrics=collections.Counter();coverage,n=boundary(parents,key,work,roster,p["From"]-DAY)
    metrics["BoundaryCoverageMetadataPartitions"]=n
    binary=work/"ticks.bin.gz"
    with binary.open("xb") as raw:
        with gzip.GzipFile(fileobj=raw,mode="wb",compresslevel=1,mtime=0) as writer:
            for day in range(p["From"],p["Until"],DAY):
                streams=[]
                for ordinal,symbol in enumerate(symbols):
                    for which in ("BID","ASK"):
                        values,intervals=base.side(parents,key,work,roster[symbol],which,day,metrics,ordinal)
                        streams.append(iter(values));coverage.append(dict(Symbol=symbol,Side=which,Day=day,Intervals=intervals))
                for at,symbol,which,price in heapq.merge(*streams):writer.write(struct.pack("<qiBq",at,symbol,which,price))
                completed=(day-p["From"])//DAY+1
                write(OUT/"prepare-progress.json",dict(Complete=False,DaysCompleted=completed,Metrics=dict(metrics)))
                if completed%15==0:print("ANNUAL_MONETARY_CONTINUATION_DAYS",completed,flush=True)
    need(metrics["ObservationRecordsDecoded"]+p["PrefixTickRows"]==p["AnnualTickRows"] and
        metrics["RestoredSidePartitions"]+364==9490,"ANNUAL_CONTINUATION_FULL_TICK_SCOPE")
    write(work/"coverage.json",coverage)
    names=["terms.json","frozen.json","ticks.bin.gz","coverage.json",*["resume/"+n for n in required]]
    manifest=dict(Study=base.STUDY,From=p["OriginalFrom"],SegmentFrom=p["From"],Until=p["Until"],DeclaredAt=p["DeclaredAt"],
        SourceSha256=old["SourceSha256"],RegistrationSha256=sha(REG),Symbols=symbols,Resume="resume",Ticks="ticks.bin.gz",
        H1="h1/source.json",H1Sha256=sha(work/"h1/source.json"),Files={n:sha(work/n) for n in names},
        LogicalManifestSha256=parents.logical(),Metrics=dict(metrics),PrefixRun=p["PrefixRun"],Orders=0)
    write(work/"manifest.json",manifest);write(OUT/"input-binding.json",manifest)
    write(OUT/"prepare-progress.json",dict(Complete=True,DaysCompleted=351,Metrics=dict(metrics)))
    for stage in "ABCDEFG":shutil.rmtree(work/("checkpoint-"+stage))
    shutil.rmtree(prior);shutil.rmtree(original)
def evaluate(work):
    p,_=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"ANNUAL_CONTINUATION_CREDENTIAL_FREE")
    m=read(work/"manifest.json")
    need(m["RegistrationSha256"]==sha(REG) and m["PrefixRun"]==p["PrefixRun"] and
        all(sha(work/n)==digest for n,digest in m["Files"].items()) and sha(work/m["H1"])==m["H1Sha256"],"ANNUAL_CONTINUATION_INPUT_PREFLIGHT")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll",str(work),str(OUT)],check=True)
    s=read(OUT/"summary.json")
    need(s["From"]==p["OriginalFrom"] and s["Until"]==p["Until"] and len(s["Books"])==2 and
        not s["AnnualQualification"] and s["Orders"]==0,"ANNUAL_CONTINUATION_RESULT")
    s["ExecutionStudy"]=STUDY;s["PrefixRun"]=p["PrefixRun"];s["PrefixNotReplayed"]=True;s["CapitalResets"]=0
    write(OUT/"summary.json",s)
def seal(work):
    if not (work/"protected").exists():return
    p,_=check();public,_=derive_recipient(os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode())
    files=[(f,f.name) for f in sorted((work/"protected").iterdir()) if f.is_file()]
    complete=(OUT/"summary.json").is_file()
    receipt=seal_files(files,OUT/"protected-cipher",public,os.environ["GITHUB_RUN_ID"],STUDY,sha(work/"manifest.json"),
        complete=complete,protocol_sha=sha(REG))
    write(OUT/"protected-custody-status.json",dict(Complete=complete,Files=len(files),Parts=sum(len(x["Parts"]) for x in receipt["Files"]),
        MaximumPlainChunkBytes=receipt["MaximumPlainChunkBytes"],GlobalKeyDurabilityCertified=False,Orders=0))
def literal():
    import tempfile
    from .guard import CaptureContractError
    with tempfile.TemporaryDirectory() as d:
        root=Path(d);row={"Partition":"a"*64};bad=root/"alias.boundary.sqlite3"
        try:inc.restore_part(root/"absent-source",row,b"","fixture",bad)
        except CaptureContractError as e:need(str(e)=="CANONICAL_PARTITION_TARGET_NAME" and not bad.exists(),"CANONICAL_TARGET_PREFLIGHT_BEFORE_IO")
        else:raise AssertionError("CANONICAL_TARGET_ACCEPTED_ALIAS")
        need(checkpoint.partition_target(root,row).name=="a"*64+".sqlite3","CANONICAL_EXACT_TARGET")
    print("CANONICAL_TARGET_REJECTED_BEFORE_SOURCE_IO_PASS")

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","literal","prepare","evaluate","seal"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="literal":literal()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    else:seal(v.work)
