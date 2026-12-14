"""Prepare the missing annual monetary cache from accepted A-G, not a policy replay.
Reuse the sealed 61-day cache, shared monetary operands and the existing daily
partition reader. Seal monthly increments and verify them through native consumers.
"""
import argparse,collections,datetime,gzip,heapq,os,shutil,struct,subprocess
from pathlib import Path
from . import owner_robust_executable_successor as prior
from . import owner_annual_conditional_monetary_prefix as base
from . import owner_annual_ag_quote_decomposition as ag
from . import owner_canonical_annual_quote_information as q
from . import owner_annual_m15_incremental_prediction as bars
from . import bounded_result_restore as bounded
from . import owner_annual_complete_monetary_readback as accepted
from .custody_new import derive_recipient
from .verified_research_cache import sha,seal_files
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/annual-prepared-monetary-cache-20261215.json")
OUT=Path("evidence/annual-prepared-monetary-cache")
STUDY="OWNER_ANNUAL_PREPARED_MONETARY_CACHE_1"
DAY=86400000
SHARED=("terms.json","currency-graph.json","frozen.json","h1/source.json","m15.json")
def months(p):
    t=p["ExistingUntil"]
    for month in p["Months"]:
        start=datetime.datetime.fromtimestamp(t/1000,datetime.timezone.utc)
        need(start.strftime("%Y-%m")==month and start.day==1 and t%DAY==0,"ANNUAL_CACHE_MONTH_IDENTITY")
        nxt=start.replace(day=28)+datetime.timedelta(days=4);nxt=nxt.replace(day=1)
        end=int(nxt.timestamp())*1000
        yield month,t,end
        t=end
    need(t==p["Until"],"ANNUAL_CACHE_MONTH_TERMINAL")
def check():
    p=read(REG);a=ag.check();old=prior.check();bars.native_check()
    need(p["Study"]==STUDY and p["From"]==old["From"] and p["ExistingUntil"]==old["Until"] and p["Until"]==1759276800000 and
        p["Days"]==365 and p["ExistingDays"]==61 and p["NewDays"]==304 and p["ExistingTickRecords"]==73901744 and
        p["ExistingTickRecords"]+p["NewTickRecords"]==p["AnnualTickRecords"]==524180558 and
        p["AnnualSidePartitions"]==9490 and p["ExistingSidePartitions"]==1586 and p["NewSidePartitions"]==7904 and
        p["LogicalManifestSha256"]==a["Manifest"] and p["PriorSourceRun"]==old["SourceRun"] and len(list(months(p)))==10 and
        p["OriginalPoliciesReplayed"]==p["OriginalForecastsRefitted"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        not p["CloudActivated"] and not p["PortfolioEvaluated"] and not p["HistoricalTermsCertified"],"ANNUAL_PREPARED_CACHE_REGISTRATION")
    return p
def coverage_check(rows,symbols,lo,hi):
    expected={(s,side,day) for day in range(lo,hi,DAY) for s in symbols for side in ("BID","ASK")}
    actual={(r["Symbol"],r["Side"],r["Day"]) for r in rows}
    need(actual==expected and len(actual)==len(rows),"ANNUAL_CACHE_EXACT_SIDE_DAY_ROSTER")
    for r in rows:
        day=r["Day"];end=day-1
        for a,b in r["Intervals"]:
            need(day<=a<=b<day+DAY and a>end,"ANNUAL_CACHE_COVERAGE_RANGE")
            end=b
def link_shared(shared,month):
    for n in SHARED:
        target=month/n;target.parent.mkdir(parents=True,exist_ok=True)
        os.link(shared/n,target)
def isolated_native(root,output,rows):
    # The native readback sees neither custody credentials nor a network.
    path=os.environ["PATH"]
    subprocess.run(["sudo","unshare","--net","--","setpriv","--reuid",str(os.getuid()),"--regid",str(os.getgid()),
        "--init-groups","env","-i","PATH="+path,"DOTNET_CLI_TELEMETRY_OPTOUT=1",
        "TMPDIR="+os.environ.get("RUNNER_TEMP","/tmp"),"dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll",
        "--annual-prepared-money-readback",str(root),str(output),str(rows)],env={"PATH":path},check=True)
def prepare(work):
    p=check();key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();public,_=derive_recipient(key);run=os.environ["GITHUB_RUN_ID"]
    OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    # The prefix is not decoded from A-G again. Restore the exact already
    # prepared consumer cache and preserve shared monetary field provenance.
    prior.OUT=work/"original-restore-receipt";prior.prepare(work)
    binding=read(prior.OUT/"input-binding.json");need(binding["SourceCommit"]==p["PriorSourceCommit"],"ANNUAL_CACHE_PINNED_PREFIX")
    first=work/"model-input";original=read(first/"manifest.json");symbols=original["Symbols"]
    need(len(symbols)==len(set(symbols))==13 and symbols==sorted(symbols) and
        sha(first/"ticks.bin.gz")==p["ExistingTickSha256"] and sha(first/"coverage.json")==p["ExistingCoverageSha256"] and
        sha(first/"h1/source.json")==p["H1Sha256"],"ANNUAL_CACHE_EXISTING_BYTES")
    coverage_check(read(first/"coverage.json"),symbols,p["From"],p["ExistingUntil"])
    # Restore the original native M15 input once, not the #1176 evaluation.
    bars.prepare(work/"native-info")
    native=work/"native-info"
    need(sha(native/"h1/source.json")==p["H1Sha256"] and sha(native/"m15.json")==p["M15Sha256"],"ANNUAL_CACHE_NATIVE_BAR_IDENTITY")
    shared=work/"shared";shared.mkdir(mode=0o700)
    for n in SHARED:
        target=shared/n;target.parent.mkdir(parents=True,exist_ok=True)
        shutil.copyfile(native/n if n=="m15.json" else first/n,target)
    shutil.copyfile(native/"provenance.json",shared/"native-provenance.json")
    shutil.copyfile(prior.OUT/"input-binding.json",shared/"prefix-restore-binding.json")
    source_root=OUT/"shared";source_root.mkdir()
    shared_files=SHARED+("native-provenance.json","prefix-restore-binding.json")
    shared_summary=dict(Study=STUDY,From=p["From"],Until=p["Until"],Symbols=symbols,
        Files={n:sha(shared/n) for n in shared_files},PrefixCommit=p["PriorSourceCommit"],PrefixRun=p["PriorSourceRun"],
        PrefixTicksSha256=p["ExistingTickSha256"],PrefixCoverageSha256=p["ExistingCoverageSha256"],
        H1Bars=78605,M15Bars=313593,HistoricalContractApplicability="UNKNOWN_CURRENT_CAPTURED_TERMS_CONDITIONAL",
        HistoricalFinancingAndFixingCertified=False,SourceBrokerRequests=0,Orders=0)
    write(source_root/"shared-binding.json",shared_summary)
    seal_files([(shared/n,n) for n in shared_files],source_root/"cipher",public,run,STUDY,
        sha(source_root/"shared-binding.json"),protocol_sha=sha(REG))
    restored=work/"verified-shared"
    verified=bounded.restore(source_root/"cipher",restored,key,run,STUDY,sha(source_root/"shared-binding.json"),sha(REG))
    need(verified==shared_summary["Files"],"ANNUAL_CACHE_SHARED_RESTORE")
    shutil.rmtree(shared);shared=restored
    shutil.rmtree(native);shutil.rmtree(first)
    # Original annual A-G restore, once for all missing days; no requests to broker.
    parents,_=ag.load(work,key,ag.check());roster=q.roster(work,key)
    need(parents.logical()==p["LogicalManifestSha256"] and sorted(roster)==symbols,"ANNUAL_CACHE_ANNUAL_SOURCE")
    results=[];total=collections.Counter()
    write(OUT/"progress.json",dict(Complete=False,Months=results,NewDays=0,SourceBrokerRequests=0,Orders=0))
    for month,lo,hi in months(p):
        root=work/"month";root.mkdir(mode=0o700)
        target=OUT/month;target.mkdir();metrics=collections.Counter();coverage=[]
        with (root/"ticks.bin.gz").open("xb") as raw:
            with gzip.GzipFile(fileobj=raw,mode="wb",compresslevel=1,mtime=0) as writer:
                for day in range(lo,hi,DAY):
                    streams=[]
                    for ordinal,symbol in enumerate(symbols):
                        for side in ("BID","ASK"):
                            values,intervals=base.side(parents,key,work,roster[symbol],side,day,metrics,ordinal)
                            coverage.append(dict(Symbol=symbol,Side=side,Day=day,Intervals=intervals))
                            streams.append(iter(values))
                    for row in heapq.merge(*streams):writer.write(struct.pack("<qiBq",*row))
        coverage_check(coverage,symbols,lo,hi)
        need(metrics["RestoredSidePartitions"]==len(coverage),"ANNUAL_CACHE_SOURCE_SIDE_PARTITIONS")
        write(root/"coverage.json",coverage)
        files={n:sha(root/n) for n in ("ticks.bin.gz","coverage.json")}
        month_binding=dict(Study=STUDY,Month=month,From=lo,Until=hi,Symbols=symbols,Metrics=dict(metrics),
            Files=files,SharedBindingSha256=sha(source_root/"shared-binding.json"),
            LogicalManifestSha256=p["LogicalManifestSha256"],NoCoveredIntervalClaimsBeyondOriginal=True,
            EmptyCoverageDays=[dict(Symbol=x["Symbol"],Side=x["Side"],Day=x["Day"]) for x in coverage if not x["Intervals"]],
            SourceBrokerRequests=0,Orders=0,HistoricalTermsCertified=False)
        write(target/"month-binding.json",month_binding)
        seal_files([(root/n,n) for n in files],target/"cipher",public,run,STUDY,
            sha(target/"month-binding.json"),protocol_sha=sha(REG))
        shutil.rmtree(root)
        got=bounded.restore(target/"cipher",root,key,run,STUDY,sha(target/"month-binding.json"),sha(REG))
        need(got==files,"ANNUAL_CACHE_EXACT_MONTH_RESTORE")
        link_shared(shared,root)
        manifest=dict(Study=base.STUDY,From=lo,Until=hi,DeclaredAt=original["DeclaredAt"],SourceSha256=original["SourceSha256"],
            RegistrationSha256=sha(REG),Symbols=symbols,H1="h1/source.json",H1Sha256=p["H1Sha256"],
            Ticks="ticks.bin.gz",CurrencyGraph="currency-graph.json",AllowAlternativeFx=True,
            Policy="DAY_BALANCED_EXECUTABLE_DISTRIBUTION_V1",ContextMode="UNCONDITIONAL")
        write(root/"manifest.json",manifest)
        isolated_native(root,target/"native-readback.json",metrics["EconomicTimestampGroups"])
        native_receipt=read(target/"native-readback.json")
        need(native_receipt["NativeTickRows"]==metrics["EconomicTimestampGroups"] and native_receipt["NativeEnvironmentDataConsumed"] and
            native_receipt["Orders"]==0 and not native_receipt["PortfolioEvaluated"],"ANNUAL_CACHE_NATIVE_CONSUMER")
        shutil.rmtree(root);total.update(metrics)
        results.append(dict(Month=month,From=lo,Until=hi,BindingSha256=sha(target/"month-binding.json"),
            NativeReadbackSha256=sha(target/"native-readback.json"),Metrics=dict(metrics)))
        write(OUT/"progress.json",dict(Complete=False,Months=results,NewDays=sum((x["Until"]-x["From"])//DAY for x in results),
            Metrics=dict(total),SourceBrokerRequests=0,Orders=0))
        print("ANNUAL_CACHE_MONTH_VERIFIED",month,dict(metrics),flush=True)
    need(total["ObservationRecordsDecoded"]==p["NewTickRecords"] and total["RestoredSidePartitions"]==p["NewSidePartitions"],
        "ANNUAL_CACHE_ANNUAL_EXACT_COUNTS")
    write(OUT/"summary.json",dict(Study=STUDY,Complete=True,From=p["From"],Until=p["Until"],Days=365,
        ExistingDays=61,NewDays=304,ExistingTickRecords=p["ExistingTickRecords"],NewTickRecords=total["ObservationRecordsDecoded"],
        AnnualTickRecords=p["AnnualTickRecords"],AnnualSidePartitions=p["AnnualSidePartitions"],Months=results,
        SharedBindingSha256=sha(source_root/"shared-binding.json"),PreparedNativeH1Bars=78605,PreparedNativeM15Bars=313593,
        AllNewMonthsDecryptedAndNativeReadback=True,Prior61CacheReusedWithoutTickDecode=True,
        OriginalPoliciesReplayed=0,OriginalForecastsRefitted=0,SourceBrokerRequests=0,Orders=0,
        HistoricalTermsCertified=False,ContinuousDrawdownCertified=False,PortfolioEvaluated=False,CloudActivated=False))
    write(OUT/"progress.json",dict(Complete=True,Months=results,NewDays=304,Metrics=dict(total),SourceBrokerRequests=0,Orders=0))
    for stage in "ABCDEFG":shutil.rmtree(work/("checkpoint-"+stage))
def assemble(work,commit):
    """Actual consumer input: restore exact durable monthly increments and
    concatenate the verified gzip members. No strategy invocation or cash reset."""
    p=check();key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    prior.OUT=work/"original-restore-receipt";prior.prepare(work)
    need(read(prior.OUT/"input-binding.json")["SourceCommit"]==p["PriorSourceCommit"],"ANNUAL_CACHE_ASSEMBLE_PREFIX")
    root=work/"model-input";original=read(root/"manifest.json")
    durable=work/"durable";accepted.restore_git(commit,"evidence/annual-prepared-monetary-cache/",durable,"DURABLE_SHA256SUMS")
    index=read(durable/"index.json");summary=read(durable/"summary.json")
    need(index["Complete"] and summary["Complete"] and summary["AnnualTickRecords"]==p["AnnualTickRecords"] and
        [x["Month"] for x in index["Months"]]==p["Months"],"ANNUAL_CACHE_ASSEMBLY_COMPLETE")
    run=index["Run"];shared_root=work/"shared-evidence"
    accepted.restore_git(index["SharedCommit"],"evidence/annual-prepared-monetary-cache/shared/",shared_root,"DURABLE_SHA256SUMS")
    shared_binding=read(shared_root/"shared-binding.json")
    need(sha(shared_root/"shared-binding.json")==summary["SharedBindingSha256"],"ANNUAL_CACHE_ASSEMBLE_SHARED_BINDING")
    shared=work/"shared-restored";got=bounded.restore(shared_root/"cipher",shared,key,run,STUDY,sha(shared_root/"shared-binding.json"),sha(REG))
    need(got==shared_binding["Files"] and sha(root/"ticks.bin.gz")==p["ExistingTickSha256"] and
        sha(root/"coverage.json")==p["ExistingCoverageSha256"],"ANNUAL_CACHE_ASSEMBLE_ORIGINAL_BYTES")
    for n in SHARED:
        if n=="m15.json":shutil.copyfile(shared/n,root/n)
        else:need(sha(root/n)==got[n],"ANNUAL_CACHE_ASSEMBLE_SHARED_PARITY")
    coverage=read(root/"coverage.json");symbols=original["Symbols"]
    with (root/"annual-ticks.bin.gz").open("xb") as writer:
        with (root/"ticks.bin.gz").open("rb") as stream:shutil.copyfileobj(stream,writer)
        for rec,(month,lo,hi) in zip(index["Months"],months(p)):
            source=work/"month-evidence";part=work/"month-restored"
            accepted.restore_git(rec["Commit"],"evidence/annual-prepared-monetary-cache/"+month+"/",source,"DURABLE_SHA256SUMS")
            bind=read(source/"month-binding.json")
            registered=next(x for x in summary["Months"] if x["Month"]==month)
            need(sha(source/"month-binding.json")==registered["BindingSha256"] and bind["From"]==lo and bind["Until"]==hi and
                bind["SharedBindingSha256"]==summary["SharedBindingSha256"],"ANNUAL_CACHE_ASSEMBLY_MONTH")
            got=bounded.restore(source/"cipher",part,key,run,STUDY,sha(source/"month-binding.json"),sha(REG))
            need(got==bind["Files"],"ANNUAL_CACHE_ASSEMBLY_MONTH_BYTES")
            rows=read(part/"coverage.json");coverage_check(rows,symbols,lo,hi);coverage.extend(rows)
            with (part/"ticks.bin.gz").open("rb") as stream:shutil.copyfileobj(stream,writer)
            shutil.rmtree(source);shutil.rmtree(part)
    coverage_check(coverage,symbols,p["From"],p["Until"]);write(root/"coverage.json",coverage)
    original.update(Until=p["Until"],Ticks="annual-ticks.bin.gz",RegistrationSha256=sha(REG),
        Files={n:sha(root/n) for n in SHARED+("annual-ticks.bin.gz","coverage.json")},ExecutionStudy=STUDY,
        AnnualPreparedCacheCommit=commit)
    write(root/"manifest.json",original)
    print("ANNUAL_CACHE_ASSEMBLED",sha(root/"annual-ticks.bin.gz"),flush=True)
def literal():
    p=check();m=list(months(p));need(sum((hi-lo)//DAY for _,lo,hi in m)==304,"ANNUAL_CACHE_MONTHS")
    coverage_check([dict(Symbol="S",Side=s,Day=DAY,Intervals=[[DAY,2*DAY-1]]) for s in ("BID","ASK")],["S"],DAY,2*DAY)
    print("ANNUAL_CACHE_MONTH_AND_COVERAGE_LITERAL_PASS")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","literal","prepare","assemble"]);a.add_argument("--work",type=Path);a.add_argument("--commit");v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="literal":literal()
    elif v.stage=="prepare":prepare(v.work)
    else:assemble(v.work,v.commit)
