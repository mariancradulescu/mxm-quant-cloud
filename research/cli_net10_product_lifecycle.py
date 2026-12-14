"""Bounded lifecycle for official credential-free .NET10 build/metadata.
Reuse the existing Evidence and public reader; no runtime, auth or order command.
A compiler JSON success is never a process exit or product qualification.
"""
import argparse,json,os,re,shutil,time,uuid,stat,subprocess
from pathlib import Path
from .ctrader_net10_validation import Evidence,ROOT,product_copy,materialize_cli_targets,sources,sha,write
from .cli_security_contracts import remove_and_verify

IMAGE="ghcr.io/spotware/ctrader-console@sha256:285484fad431e0ffa4ca96662e82ea66cead93c97cf0e3c46006e80cab4734ba"
EXPECTED_FRAMEWORK=".NETCoreApp,Version=v10.0"
REQUIRED_PARAMETERS={"ReadOnlyResearchUniverse","EnableUnifiedReadOnlyPolicy","CompletePolicySnapshot"}
DOCKER_ENV={"PATH":os.defpath}

def compiler_result(text):
    # The embedded CLI writes a multi-line JSON object, possibly after
    # diagnostic text. A truncated object or contradictory reports is not success.
    matches=[]
    decoder=json.JSONDecoder()
    for m in re.finditer(r"(?m)^\s*\{",text):
        try:value,_=decoder.raw_decode(text[m.start():].lstrip())
        except ValueError:continue
        if isinstance(value,dict) and {"success","errorCode","errors"}<=value.keys():
            if type(value["success"]) is not bool or not isinstance(value["errors"],list):continue
            matches.append(value)
    return matches[0] if len(matches)==1 else None

def metadata_valid(text):
    try:record=json.loads(text)
    except ValueError:return False
    return isinstance(record,dict) and record.get("Type")=="cBot" and record.get("AccessRights")=="None" and isinstance(record.get("Parameters"),list) and REQUIRED_PARAMETERS<={x.get("PropertyName") for x in record["Parameters"] if isinstance(x,dict)}

def local_vendor_paths(work):
    # The stock official image runs as root. With capabilities dropped it
    # cannot override runner-owned 0700/0755 permissions. Make only the
    # dedicated credential-free scratch tree traversable and local vendor
    # destinations writable; do not change permissions of checkout/credentials.
    work.chmod(0o755)
    roots=[]
    for name,target in (("vendor-calgo","/root/cAlgo"),("vendor-documents","/root/Documents")):
        path=work/name;path.mkdir(exist_ok=True)
        for folder in (path,path/"Sources",path/"Sources/Robots"):
            folder.mkdir(exist_ok=True)
            if folder.is_symlink():raise ValueError("NET10_VENDOR_DIRECTORY_SYMLINK")
            folder.chmod(0o777)
        roots.append((path,target))
    return tuple(roots)

def sdk_metadata(e,work,artifact):
    # Reuse the same directory layout as the successful 5.10.1 metadata
    # witness. Only read the exact input bytes, with no account or network.
    mounts=local_vendor_paths(work)
    input_dir=work/"sdk-input";input_dir.mkdir(mode=0o755)
    target=input_dir/"product-net10-TECHNICAL-UNQUALIFIED.algo"
    shutil.copyfile(artifact,target);target.chmod(0o644)
    digest=sha(artifact)
    if sha(target)!=digest:raise ValueError("NET10_METADATA_INPUT_IDENTITY")
    row=supervise(e,"sdk-product-metadata",work,["metadata","/work/sdk-input/"+target.name],
        mounts=mounts,timeout=60,report_grace=20)
    row["InputSha256"]=digest
    row["InputUnchanged"]=sha(target)==digest
    row["MetadataVerified"]=qualified_stage(row) and row["InputUnchanged"] and metadata_valid((e.out/"sdk-product-metadata-last.stdout.txt").read_text())
    write(e.out/"sdk-product-metadata.lifecycle.json",row)
    return row

def qualified_stage(row):
    return row.get("NaturalExit") is True and row.get("ExitCode")==0 and row.get("ContainerRemoved") is True and row.get("EvidenceComplete") is True

def allowed(args,entrypoint):
    if entrypoint is None:
        return bool(args) and args[0] in ("build","metadata","--version")
    return entrypoint=="dotnet" and len(args)>=4 and args[0]=="/work/inspector/NativeFrameworkInspector.dll" and args[1]=="--bundle"

def supervise(e,label,work,args,*,entrypoint=None,mounts=(),timeout=180,report_grace=40,
              watch_compiler=False,clock=time.monotonic,sleep=time.sleep,cleanup=remove_and_verify):
    if not allowed(args,entrypoint):raise ValueError("NET10_DIAGNOSTIC_COMMAND_NOT_ALLOWED")
    if not 0<report_grace<=timeout:raise ValueError("NET10_LIFECYCLE_BUDGET")
    name="mxm-net10-lifecycle-"+uuid.uuid4().hex[:16]
    row=dict(Stage=label,NaturalExit=False,ExitCode=None,TimeoutKind=None,CompilerSuccess=None,
        CompilerReportObserved=False,ContainerRemoved=False,Network="none",ProductCodeExecuted=False)
    write(e.out/(label+".lifecycle.json"),row)
    start=clock();report_at=None
    # Reserve cleanup/diagnostic time separately; each ordinary Docker call
    # consumes the same monotonic budget including create/start and polling.
    deadline=start+timeout
    diagnostic_deadline=deadline+60
    cleanup_deadline=diagnostic_deadline+60
    finalizing=False
    def call(s,argv,required=True,limit=15):
        remaining=(diagnostic_deadline if finalizing else deadline)-clock()
        if remaining<=0:raise ValueError("NET10_LIFECYCLE_DEADLINE")
        return e.call(label+"-"+s,argv,env=DOCKER_ENV,timeout=min(limit,remaining),required=required)
    def state(s):
        raw,_=call(s,["docker","inspect","--format","{{json .State}}",name])
        value=json.loads(raw)
        if not isinstance(value,dict) or type(value.get("Running")) is not bool:raise ValueError("NET10_CONTAINER_STATE")
        return value
    def logs():
        raw,code=call("logs",["docker","logs",name],False)
        if code:raise ValueError("NET10_CONTAINER_LOG_READ_FAILED")
        # Save the last successful observation independently of later stop errors.
        for channel in ("stdout","stderr"):
            path=e.out/(label+"-logs."+channel+".txt")
            shutil.copyfile(path,e.out/(label+"-last."+channel+".txt"))
        return raw
    def snapshot(s):
        call(s+"-top",["docker","top",name,"-eo","pid,ppid,stat,etime,comm"],False)
        return state(s+"-state")
    try:
        create=["docker","create","--name",name,"--network","none","--cap-drop","ALL",
            "--security-opt","no-new-privileges","--mount",f"type=bind,source={work.resolve()},target=/work",
            "--workdir","/work"]
        for source,target in mounts:create+=["--mount",f"type=bind,source={source.resolve()},target={target}"]
        if entrypoint:create+=["--entrypoint",entrypoint]
        call("create",[*create,IMAGE,*args],limit=30)
        call("start",["docker","start",name],limit=30)
        while True:
            observed=state("poll-state")
            raw=logs()
            if watch_compiler and report_at is None:
                report=compiler_result(raw)
                if report is not None:
                    report_at=clock()
                    row.update(CompilerReportObserved=True,CompilerReportElapsedSeconds=report_at-start,
                        CompilerSuccess=report["success"] is True and report["errorCode"] is None and report["errors"]==[],
                        CompilerWarningCodes={code:sum(w.get("code")==code for w in report.get("warnings",[]) if isinstance(w,dict))
                            for code in sorted({w.get("code") for w in report.get("warnings",[]) if isinstance(w,dict) and isinstance(w.get("code"),str)})})
                    write(e.out/(label+"-compiler.json"),report)
                    if observed["Running"]:snapshot("at-compiler-report")
                    write(e.out/(label+".lifecycle.json"),row)
            if not observed["Running"]:
                if observed.get("Status")!="exited" or type(observed.get("ExitCode")) is not int:
                    raise ValueError("NET10_CONTAINER_TERMINAL_STATE_UNPROVEN")
                row.update(NaturalExit=True,ExitCode=observed["ExitCode"],FinalState=observed)
                break
            now=clock()
            if now-start>=timeout or report_at is not None and now-report_at>=report_grace:
                row["TimeoutKind"]="POST_COMPILER_REPORT" if report_at is not None else "NO_TERMINAL_RESULT"
                finalizing=True
                row["StateBeforeStop"]=snapshot("at-deadline")
                # Stop the exact named diagnostic container, not the runner.
                call("stop",["docker","stop","--time","5",name],False,20)
                row["FinalState"]=state("after-stop")
                logs()
                break
            sleep(min(2,max(0,deadline-clock())))
        # Re-read complete terminal logs AFTER the observed exit/stop.
        # The first compiler report only starts a grace clock. A later
        # contradictory/truncated report cannot qualify the result.
        finalizing=True
        raw=logs()
        if watch_compiler:
            report=compiler_result(raw)
            row["FinalCompilerReportUnique"]=report is not None
            row["CompilerSuccess"]=bool(report is not None and report["success"] is True and report["errorCode"] is None and report["errors"]==[])
            if report is not None:write(e.out/(label+"-final-compiler.json"),report)
        row["ElapsedSeconds"]=clock()-start
        row["EvidenceComplete"]=True
        return row
    finally:
        try:
            if cleanup is remove_and_verify:
                # The shared cleanup contract has two Docker calls. Bound
                # their combined time, including any elapsed diagnostics.
                end=min(cleanup_deadline,clock()+60)
                def bounded_runner(command,**kwargs):
                    remaining=end-clock()
                    if remaining<=0:raise subprocess.TimeoutExpired(command,0)
                    kwargs["timeout"]=min(kwargs.get("timeout",30),remaining)
                    return subprocess.run(command,**kwargs)
                row["ContainerRemoved"]=cleanup(name,runner=bounded_runner)
            else:row["ContainerRemoved"]=cleanup(name)
        finally:
            row["TotalSupervisorSecondsIncludingCleanup"]=clock()-start
            write(e.out/(label+".lifecycle.json"),row)

def candidate(work):
    # Clean roots with a recorded empty pre-build inventory. Only the exact
    # product names/locations observed or specified by the official build are
    # eligible; multiple distinct bytes are an unresolved identity, not a pick.
    expected=["vendor-calgo/Sources/Robots/Mxm.Cloud.algo","product/src/Mxm.Cloud/bin/Release/net10.0/Mxm.Cloud.algo"]
    files=sorted(p for p in work.rglob("*.algo") if p.is_file() and not p.is_symlink())
    rows=[dict(Path=p.relative_to(work).as_posix(),Bytes=p.stat().st_size,Sha256=sha(p)) for p in files]
    good=[x for x in rows if x["Path"] in expected and x["Bytes"]>0]
    if not good or any(x["Bytes"]==0 for x in rows) or len({x["Sha256"] for x in rows})!=1:return None,rows
    return work/good[0]["Path"],rows

def verified_bundle(record,digest):
    bundles=record.get("Bundles",[])
    if len(bundles)!=1:return False
    b=bundles[0];own={a["Name"]:a for a in b.get("Assemblies",[])}
    return b.get("AlgoSha256")==digest and b.get("Framework")=="net10.0" and all(
        n in own and own[n]["TargetFramework"]==EXPECTED_FRAMEWORK for n in ("Mxm.Core","Mxm.Cloud"))

def diagnose(work,out):
    e=Evidence(out);work.mkdir(parents=True)
    receipt=dict(Study="CLI_NET10_PRODUCT_LIFECYCLE_1",Revision=os.environ.get("GITHUB_SHA"),Run=os.environ.get("GITHUB_RUN_ID"),
        RequestedFramework="net10.0",OfficialImage=IMAGE,DiagnosticComplete=False,EmbeddedBuildQualified=False,
        SDKBuildAuthority="MANDATORY_VERIFY_ACTIVE_NET10",RealCredentialsUsed=False,Orders=0,CloudActivated=False,
        BacktestExecuted=False,OptimizationExecuted=False,OnStartExecuted=False,OperationalQualification=False)
    write(out/"receipt.json",receipt)
    try:
        if any(os.environ.get(k) for k in ("R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CUSTODY_PRIVATE_KEY_PEM","GH_TOKEN")):
            raise ValueError("NET10_DIAGNOSTIC_CREDENTIAL_ENV")
        e.call("official-image-pull",["docker","pull",IMAGE],env=DOCKER_ENV,timeout=300)
        product=product_copy(work)
        # Match the previously successful isolated embedded route. AlgoPublish
        # means LOCAL copy to MyDocuments, not activation or remote deployment.
        # Retain the active project's existing value (true for default product).
        shutil.copyfile(ROOT/"Directory.Build.targets",product/"Directory.Build.targets")
        receipt["OwnProjectFrameworkMaterialization"]=materialize_cli_targets(product,out)
        receipt["ProjectConfigSha256"]={p.relative_to(product).as_posix():sha(p) for p in product.rglob("*.csproj")}
        write(out/"native-source-manifest.json",sources(product))
        receipt["NativeSourceExact"]=sources(product)==sources(ROOT)
        if not receipt["NativeSourceExact"]:raise ValueError("NET10_PRODUCT_SOURCE_MUTATED")
        mounts=local_vendor_paths(work)
        receipt["LocalPublicationDirectories"]=[dict(Path=p.relative_to(work).as_posix(),Mode=oct(stat.S_IMODE(p.stat().st_mode))) for root,_ in mounts for p in (root,root/"Sources/Robots")]
        if list(work.rglob("*.algo")):raise ValueError("NET10_DIAGNOSTIC_PREEXISTING_ALGO")
        row=supervise(e,"embedded-product",work,["build","/work/product/src/Mxm.Cloud/Mxm.Cloud.csproj"],
            mounts=mounts,watch_compiler=True)
        receipt["EmbeddedLifecycle"]=row
        receipt["NativeSourceExactAfter"]=sources(product)==sources(ROOT)
        algo,inventory=candidate(work);receipt["AlgoCandidates"]=inventory
        receipt["ActualProductAlgoFound"]=algo is not None
        receipt["BundleIdentityVerified"]=False;receipt["MetadataVerified"]=False
        if algo is not None:
            digest=sha(algo)
            # Copy the exact identified bytes, not a first find result.
            selected=work/"Mxm.Cloud-DIAGNOSTIC-UNQUALIFIED.algo"
            shutil.copyfile(algo,selected);shutil.copyfile(selected,out/selected.name)
            receipt["AlgoSha256"]=digest
            inspector=ROOT/"research/NativeFrameworkInspector"
            e.call("inspector-build",["dotnet","build",inspector,"-c","Release","-v:minimal"],timeout=120)
            (work/"inspector").mkdir()
            for p in (inspector/"bin/Release/net10.0").glob("NativeFrameworkInspector.*"):
                if p.suffix in (".dll",".json"):shutil.copyfile(p,work/"inspector"/p.name)
            result_dir=work/"reader-result";result_dir.mkdir(mode=0o777);result_dir.chmod(0o777)
            selected.chmod(0o644)
            bundle=supervise(e,"embedded-bundle",work,["/work/inspector/NativeFrameworkInspector.dll",
                "--bundle","/work/reader-result/bundle.json","/app","/work/"+selected.name],entrypoint="dotnet",timeout=60,report_grace=20)
            receipt["BundleLifecycle"]=bundle
            if qualified_stage(bundle) and (result_dir/"bundle.json").is_file():
                shutil.copyfile(result_dir/"bundle.json",out/"bundle.json")
                receipt["BundleIdentityVerified"]=verified_bundle(json.loads((out/"bundle.json").read_text()),digest)
            meta=sdk_metadata(e,work,selected)
            receipt["MetadataLifecycle"]=meta
            receipt["MetadataVerified"]=meta["MetadataVerified"]
        receipt["EmbeddedBuildQualified"]=bool(qualified_stage(row) and row["CompilerSuccess"] and
            receipt["NativeSourceExactAfter"] and receipt["BundleIdentityVerified"] and receipt["MetadataVerified"])
        stages=[v for k,v in receipt.items() if k.endswith("Lifecycle")]
        receipt["DiagnosticComplete"]=all(v.get("EvidenceComplete") is True and v.get("ContainerRemoved") is True for v in stages)
        report_path=out/"embedded-product-final-compiler.json"
        report=json.loads(report_path.read_text()) if report_path.is_file() else {}
        receipt["OwnNullableWarnings"]=[w for w in report.get("warnings",[]) if isinstance(w,dict) and
            w.get("code")=="CS8602" and str(w.get("file","")).startswith("/work/product/src/")]
        if not receipt["DiagnosticComplete"]:raise ValueError("NET10_DIAGNOSTIC_INCOMPLETE")
        if not receipt["EmbeddedBuildQualified"]:raise ValueError("NET10_EMBEDDED_BUILD_NOT_QUALIFIED")
        if receipt["OwnNullableWarnings"]:raise ValueError("NET10_OWN_NULLABLE_WARNING_UNRESOLVED")
    finally:
        receipt["Stages"]=e.rows;write(out/"receipt.json",receipt)

if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("--work",type=Path,required=True);p.add_argument("--out",type=Path,required=True);a=p.parse_args()
    diagnose(a.work.resolve(),a.out.resolve())
