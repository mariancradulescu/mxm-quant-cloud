"""Exact official local Linux edition closure; no account or credential binding."""
import hashlib,json,os,pathlib,subprocess,tarfile,urllib.request,shutil
URL="https://getctrader.spotware.com/cli/homebrew/ctrader-cli-5.9.0-linux-x64.tar.gz"
SHA="da0f5fb0c58980be9143fafca9839de784084b6e323321d9e03e5c3e64bec562"
def compilation_probe_failures(exit_codes, worker):
    """Every mandatory compilation-host witness must pass; absent is failure."""
    required_true=("ProfileLoaded","OfficialHostExecObserved","CanaryOpenDeniedInTrace",
                   "UnconfinedControlBuildSucceeded","ConfinedBuildDenied",
                   "ProfileRemoved","SyntheticPasswordRemoved")
    failed=[name for name in required_true if worker.get(name) is not True]
    for name in ("help","version"):
        if type(exit_codes.get(name)) is not int or exit_codes[name]!=0:
            failed.append("CLI_"+name.upper())
    if type(worker.get("UnconfinedControlExitCode")) is not int or worker["UnconfinedControlExitCode"]!=0:
        failed.append("UnconfinedControlExitCode")
    if type(worker.get("BuildExitCode")) is not int:
        failed.append("BuildExitCode")
    if "ProbeError" in worker:
        failed.append("ProbeError")
    return failed

def build_payload(output, project):
    text=output.decode("utf-8",errors="replace"); decoder=json.JSONDecoder(); found=[]
    for i,c in enumerate(text):
        if c!="{":continue
        try:value,_=decoder.raw_decode(text[i:])
        except (ValueError,TypeError):continue
        if isinstance(value,dict) and value.get("projectPath")==str(project) and type(value.get("success")) is bool:
            found.append(value)
    return found[0] if len(found)==1 else None

def main():
    out=pathlib.Path("evidence/cli-official-closure");out.mkdir(parents=True,exist_ok=True)
    root=pathlib.Path(os.environ["RUNNER_TEMP"])/"mxm-official-cli";root.mkdir(mode=0o700)
    archive=root/"cli.tar.gz";urllib.request.urlretrieve(URL,archive)
    assert hashlib.sha256(archive.read_bytes()).hexdigest()==SHA
    package=root/"package";package.mkdir()
    with tarfile.open(archive) as tar:
        tar.extractall(package,filter="data")
    # Apply precisely the executable-bit repair published by the official Homebrew formula.
    for p in package.rglob("*"):
        if p.is_file() and ("." not in p.name or p.name=="algohost.netcore"):p.chmod(0o755)
    cli=next(p for p in package.rglob("ctrader-cli") if p.is_file())
    env={"PATH":os.defpath,"HOME":str(root/"home"),"DOTNET_CLI_TELEMETRY_OPTOUT":"1"};
    env.update({k:os.environ[k] for k in ("DOTNET_ROOT","DOTNET_ROOT_X64") if k in os.environ})
    pathlib.Path(env["HOME"]).mkdir()
    inventory=[dict(Path=str(p.relative_to(package)),Bytes=p.stat().st_size,
        Sha256=hashlib.sha256(p.read_bytes()).hexdigest()) for p in sorted(package.rglob("*")) if p.is_file()]
    (out/"executable-closure.json").write_text(json.dumps(inventory,indent=2))
    results={}
    for name,args in (("version",["--version"]),("help",["--help"])):
        # No credentials or broker identifiers; help/version are officially unauthenticated.
        done=subprocess.run([str(cli),*args],env=env,stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=60)
        (out/(name+".txt")).write_bytes(done.stdout);results[name]=done.returncode
    # Exercise the documented, unauthenticated build command in the genuine native host.
    # This is compilation-host evidence, not an authenticated algorithm runtime pass.
    host=next(p for p in package.rglob("algohost.netcore") if p.is_file())
    # Use the vendor's exact scaffold/publish layout instead of inferring it.
    created=subprocess.run([str(cli),"create","cbot","MxmIsolationProbe","csharp","-q"],env=env,
        stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=60)
    (out/"official-scaffold.txt").write_bytes(created.stdout)
    projects=list(pathlib.Path(env["HOME"]).rglob("MxmIsolationProbe.csproj"))
    if created.returncode!=0 or len(projects)!=1:
        (out/"scaffold-boundary.json").write_text(json.dumps(dict(ExitCode=created.returncode,Projects=len(projects))))
        raise RuntimeError("OFFICIAL_SCAFFOLD_NOT_ACQUIRED")
    csproj=projects[0];project=csproj.parent
    (out/"official-scaffold-project.xml").write_bytes(csproj.read_bytes())
    import xml.etree.ElementTree as ET
    tree=ET.parse(csproj);doc=tree.getroot();groups=doc.findall("PropertyGroup")
    properties=groups[0] if groups else ET.SubElement(doc,"PropertyGroup")
    target=properties.find("TargetFramework")
    if target is None:target=ET.SubElement(properties,"TargetFramework")
    target.text="net6.0"
    publish=properties.find("AlgoPublish")
    if publish is None:publish=ET.SubElement(properties,"AlgoPublish")
    publish.text="true"
    tree.write(csproj,encoding="unicode")
    # Keep project structure from Spotware; compile only two harmless source files.
    for source in project.rglob("*.cs"):
        if not any(n in ("obj","bin") for n in source.relative_to(project).parts):source.unlink()
    (project/"MxmIsolationProbe.cs").write_text("using cAlgo.API; [Robot(AccessRights=AccessRights.None)] public class MxmIsolationProbe:Robot { protected override void OnStart() { Print(CredentialCanary.Value); } }")
    canary=project/"CredentialCanary.cs"
    canary.write_text('internal static class CredentialCanary { internal const string Value="MXM_SYNTHETIC_ISOLATION_CANARY"; }')
    canary.chmod(0o600)
    assert "MXM_SYNTHETIC_ISOLATION_CANARY" in canary.read_text()
    (out/"effective-probe-project.xml").write_bytes(csproj.read_bytes())
    profile=root/"worker.apparmor"
    name="mxm-cli-compiler-"+os.environ["GITHUB_RUN_ID"]
    profile.write_text('profile '+name+' '+str(host)+' flags=(attach_disconnected) {\n'+
        '  file,\n  network,\n  unix,\n  signal,\n  /** ix,\n'+
        '  ptrace (readby,tracedby) peer=unconfined,\n  deny '+str(canary)+' rwklm,\n  deny /proc/*/mem rw,\n  deny /proc/*/environ r,\n'+
        '  deny /proc/*/cmdline r,\n  deny /proc/*/fd/** rw,\n  deny ptrace (read,trace),\n}\n')
    (out/"worker.apparmor").write_bytes(profile.read_bytes())
    parser=shutil.which("apparmor_parser") or "/usr/sbin/apparmor_parser"
    loaded=False;worker={}
    # net6 is retained solely to reach the genuine compiler's file access after
    # the distinct 5.9 net10 entrypoint returned CT0004 in run 47403221997.
    control=subprocess.run([str(cli),"build",str(csproj),"-q"],env=env,
        stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=180)
    (out/"unconfined-control-build.txt").write_bytes(control.stdout)
    worker["UnconfinedControlExitCode"]=control.returncode
    positive=build_payload(control.stdout,csproj)
    worker["UnconfinedControlBuildSucceeded"]=positive is not None and positive["success"] is True and positive.get("errors")==[]
    # A cached positive build cannot serve as the negative control.
    for generated in (project/"bin",project/"obj"):
        if generated.exists():shutil.rmtree(generated)
    canary.write_text('internal static class CredentialCanary { internal const string Value="MXM_SYNTHETIC_ISOLATION_CANARY_REBUILT"; }')
    try:
        load=subprocess.run(["sudo",parser,"-r",str(profile)],stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=30)
        (out/"profile-load.txt").write_bytes(load.stdout);loaded=load.returncode==0
        env.update(MXM_SYNTHETIC_CANARY_PATH=str(canary),MXM_SYNTHETIC_RESULT_PATH=str(out.resolve()/"worker-readback.json"))
        # Explicit environment allowlist. No GitHub/OAuth/cTrader secret is inherited.
        trace=root/"exec.trace"
        command=[str(cli),"build",str(csproj),"-q"]
        if shutil.which("strace"):command=["strace","-f","-e","trace=process,openat","-s","180","-o",str(trace),*command]
        done=subprocess.run(command,env=env,stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=180)
        (out/"official-build.txt").write_bytes(done.stdout)
        negative=build_payload(done.stdout,csproj)
        worker["ConfinedBuildDenied"]=negative is not None and negative["success"] is False and bool(negative.get("errors"))
        if trace.exists():
            (out/"official-worker-execve.txt").write_bytes(trace.read_bytes())
            worker["CanaryOpenDeniedInTrace"]=any(str(canary) in line and "EACCES" in line for line in trace.read_text().splitlines())
        worker.update(BuildExitCode=done.returncode,ProfileLoaded=loaded,
            OfficialHostExecObserved=trace.exists() and str(host) in trace.read_text())
    except (OSError,subprocess.TimeoutExpired) as e:
        worker.update(ProbeError=type(e).__name__,ProfileLoaded=loaded)
    finally:
        if loaded:
            removed=subprocess.run(["sudo",parser,"-R",str(profile)],stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=30)
            worker["ProfileRemoved"]=removed.returncode==0
        canary.unlink(missing_ok=True)
        worker["SyntheticPasswordRemoved"]=not canary.exists()
    failures=compilation_probe_failures(results,worker)
    result=dict(CompilationHostProbePassed=not failures,CompilationHostFailedCriteria=failures,
        ProbeTargetFramework="net6.0",ProbeReason="RETAINED_COMPATIBILITY_HOST_FILE_ISOLATION_ONLY",
        PriorNet10LocalCompilerRun=47403221997,PriorNet10LocalCompilerOutcome="CT0004_NET10_NOT_SUPPORTED",
        OfficialUrl=URL,ArchiveSha256=SHA,FormulaBlob="61e5d5fb3602675b299801d740438b6444f4ad02",
        Executable=str(cli.relative_to(package)),Files=len(inventory),ExitCodes=results,
        AlgorithmWorkers=[x for x in inventory if "algohost" in x["Path"].lower() and x["Path"].endswith("algohost.netcore")],
        RuntimeConfigs=[dict(Path=str(p.relative_to(package)),Value=json.loads(p.read_text())) for p in package.rglob("*.runtimeconfig.json")],
        OfficialCompilationWorkerProbe=worker,ActualAlgorithmWorkerExecuted=False,CredentialIsolationCertified=False,RealCredentialsUsed=False,
        AccountAuthorityExtended=False,NativeBacktestPasses=0,NativeOptimizationPasses=0,Orders=0,CloudActivated=False)
    (out/"result.json").write_text(json.dumps(result,indent=2))
    print(json.dumps({k:v for k,v in result.items() if k not in ("AlgorithmWorkers","RuntimeConfigs")}))
    if failures:raise RuntimeError("OFFICIAL_COMPILATION_ISOLATION_INCOMPLETE:"+",".join(failures))
if __name__=="__main__":main()
