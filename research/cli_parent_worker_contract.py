"""Official parent CLI compilation/metadata contract, synthetic account-free inputs."""
import argparse,hashlib,json,os,shutil,subprocess,tempfile
from pathlib import Path
from .cli_net10_offline_executor import flags,IMAGE
from .ctrader_net10_validation import PACKAGE,PACKAGE_SHA
from .cli_security_contracts import remove_and_verify
OUT=Path("evidence/cli-parent-worker-hardening")
def permitted(args):
    return bool(args) and args[0] in ("build","metadata","--commands","--help")
def protected_worker_observed(row,child_profile):
    return (row.get("WorkerProcess") is True and row.get("PrivateSyntheticDenied") is True
        and row.get("PrivateSyntheticReadable") is False
        and row.get("EnvironmentInheritedBeforeSanitization") is False
        and row.get("EnvironmentSyntheticVisible") is False
        and row.get("ParentPid",0)>0
        and all(row.get(k)=="ACCESS_DENIED" for k in ("ParentEnvironmentOpen","ParentCommandLineOpen","ParentMemoryOpen","ParentDescriptorsOpen"))
        and child_profile in (row.get("AppArmorProfile") or ""))
def synthetic_environment_comparison(injected,scrubbed,profile):
    a=[r for r in injected if r.get("WorkerProcess") is True]
    b=[r for r in scrubbed if r.get("WorkerProcess") is True]
    parent=lambda rows:[r for r in rows if r.get("WorkerProcess") is False]
    positive=bool(a) and any(r.get("EnvironmentInheritedBeforeSanitization") is True for r in a) and any(
        r.get("EnvironmentSyntheticVisible") is True for r in parent(injected))
    parent_scrub=any(r.get("ParentSyntheticScrubObserved") is True for r in parent(scrubbed))
    return dict(ProtectedInjectedWorkerCount=len(a),ProtectedScrubbedWorkerCount=len(b),
        ProtectedInheritancePositiveControl=positive,ParentSyntheticScrubObserved=parent_scrub,
        ParentScrubbedCompilerBoundaryDemonstrated=positive and parent_scrub and bool(b) and all(protected_worker_observed(r,profile) for r in b),
        WorkerSanitizationUsed=False,ProductionCredentialIsolationCertified=False)

def main():
    if any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_CLI_CTID","R3_CTRADER_CLI_ACCOUNT")):raise ValueError("PARENT_CONTRACT_NO_CREDENTIAL_ENV")
    OUT.mkdir(parents=True,exist_ok=True)
    root=Path(tempfile.mkdtemp(prefix="mxm-parent-contract-",dir=os.environ["RUNNER_TEMP"]))
    public=root/"public";public.mkdir();(public/"trace").mkdir();(public/"publication").mkdir()
    private=root/"parent-private";private.mkdir(mode=0o700)
    canary=private/"synthetic.fixture";canary.write_text("MXM_SYNTHETIC_PARENT_ONLY_"+os.urandom(24).hex());canary.chmod(0o600)
    names=[];stages=[];observed=[];loaded=[]
    profile="mxm-cli-parent-"+os.environ["GITHUB_RUN_ID"];child_profile="mxm-cli-worker-"+os.environ["GITHUB_RUN_ID"]
    profile_file=root/"worker.apparmor";profile_loaded=False
    result=dict(Study="CLI_NET10_PARENT_WORKER_SYNTHETIC_INHERITANCE_3",Revision=os.environ["GITHUB_SHA"],Run=os.environ["GITHUB_RUN_ID"],
        OfficialImage=IMAGE,RealCredentialsUsed=False,AuthenticationRepeated=False,AuthV7Changed=False,AccountContextSupplied=False,
        AlgorithmExecutionSessionStarted=False,ActualAlgorithmWorkerExecuted=False,OnStartExecuted=False,
        CredentialIsolationCertified=False,OperationalQualification=False,Orders=0,SourceBrokerRequests=0,CloudActivated=False,
        ParentAndChildSyntheticVisibilityIsDiagnosticOnly=True)
    def call(label,args,entry=None,network="none",parent=False,required=True,hardened=False,inject=False,scrub=False):
        if parent and not permitted(args):raise ValueError("PARENT_FORBIDDEN_OPERATION")
        name="mxm-parent-"+os.environ["GITHUB_RUN_ID"]+"-"+str(len(names));names.append(name)
        extra=[]
        if parent:
            extra=["-e","DOTNET_STARTUP_HOOKS=/work/hook/NativeCliParentObserver.dll",
                "--mount","type=bind,source="+str(private.resolve())+",target=/parent-private,readonly",
                "--mount","type=bind,source="+str((public/"publication").resolve())+",target=/tmp/net10-home/cAlgo/Sources/Robots"]
        if parent and (not hardened or inject):extra+=["-e","MXM_PARENT_SYNTHETIC_SECRET=MXM_SYNTHETIC_CONTROL_ONLY"]
        if scrub:
            if not (parent and hardened and inject):raise ValueError("SYNTHETIC_PARENT_SCRUB_SCOPE")
            extra+=["-e","MXM_SYNTHETIC_PARENT_SCRUB=1"]
        if hardened:extra+=["--security-opt","apparmor="+profile,"-e","MXM_HARDENED_CHILD=1"]
        command=["docker","run","--name",name,*flags(public.resolve(),os.getuid(),network),*extra]
        if entry:command+=["--entrypoint",entry]
        command+=[IMAGE,*args]
        try:
            done=subprocess.run(command,env={"PATH":os.defpath},stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=420)
            data=done.stdout;code=done.returncode
        except subprocess.TimeoutExpired as e:
            subprocess.run(["docker","kill",name],env={"PATH":os.defpath},stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL,timeout=30)
            data=e.stdout or b"";code=124
        if canary.read_bytes() in data:raise ValueError("SYNTHETIC_VALUE_NOT_LOGGABLE")
        (OUT/(label+".txt")).write_bytes(data)
        stages.append(dict(Stage=label,Operation=args[0],ParentCli=parent,Network=network,ExitCode=code))
        if parent:
            for file in sorted((public/"trace").glob("*")):
                shutil.copyfile(file,OUT/(label+"-"+file.name))
                if file.name.endswith("-startup.json"):observed.append(dict(Stage=label,**json.loads(file.read_text())))
                elif file.name.endswith("-assemblies.jsonl"):loaded.extend(dict(Stage=label,**json.loads(line)) for line in file.read_text().splitlines())
                file.unlink()
        if required and code:raise ValueError("PARENT_CONTRACT_STAGE_"+label)
        return code
    try:
        subprocess.run(["docker","pull",IMAGE],env={"PATH":os.defpath},check=True,stdout=subprocess.DEVNULL,timeout=600)
        hook=Path("research/NativeCliParentObserver/bin/Release/net10.0");shutil.copytree(hook,public/"hook")
        source=public/"sdk-source";source.mkdir()
        (source/"CliCompileOnlyProbe.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><AlgoBuild>true</AlgoBuild><AlgoPublish>false</AlgoPublish></PropertyGroup><ItemGroup><PackageReference Include="cTrader.Automate" Version="'+PACKAGE+'"/></ItemGroup></Project>')
        (source/"Probe.cs").write_text('using cAlgo.API; [Robot(AccessRights=AccessRights.None)] public class CliCompileOnlyProbe:Robot { protected override void OnStart() { throw new System.InvalidOperationException("ALGORITHM_EXECUTION_NOT_AUTHORIZED_BY_COMPILER_FIXTURE"); } }')
        result["ProbeSourceSha256"]=hashlib.sha256((source/"Probe.cs").read_bytes()).hexdigest()
        call("public-package-restore",["restore","/work/sdk-source/CliCompileOnlyProbe.csproj","--packages","/work/packages"],entry="dotnet",network="bridge")
        package=public/"packages"/"ctrader.automate"/PACKAGE/("ctrader.automate."+PACKAGE+".nupkg")
        if hashlib.sha256(package.read_bytes()).hexdigest()!=PACKAGE_SHA:raise ValueError("PARENT_PINNED_OFFICIAL_PACKAGE")
        call("sdk-fixture-build",["build","/work/sdk-source/CliCompileOnlyProbe.csproj","-c","Release","--no-restore","-p:AlgoPublish=false"],entry="dotnet")
        algos=list((source/"bin/Release/net10.0").glob("*.algo"))
        if len(algos)!=1:raise ValueError("PARENT_SDK_ONE_TECHNICAL_FIXTURE")
        result["InputAlgoSha256"]=hashlib.sha256(algos[0].read_bytes()).hexdigest()
        cli=public/"cli-source";shutil.copytree(source,cli,ignore=shutil.ignore_patterns("bin","obj"))
        call("official-commands",["--commands"],parent=True,required=False)
        call("official-metadata",["metadata","/work/"+str(algos[0].relative_to(public))],parent=True)
        build_rc=call("official-parent-build",["build","/work/cli-source/CliCompileOnlyProbe.csproj"],parent=True,required=False)
        profile_file.write_text("profile "+profile+" flags=(attach_disconnected) {\n file,\n network,\n unix,\n signal,\n capability,\n /usr/share/dotnet/** ix,\n /usr/bin/** ix,\n /bin/** ix,\n /lib*/** ix,\n /usr/lib/** ix,\n /app/algohost.netcore/linux-x64/algohost.netcore px -> "+profile+"//&"+child_profile+",\n}\nprofile "+child_profile+" flags=(attach_disconnected) {\n file,\n network,\n unix,\n signal,\n capability,\n /** ix,\n deny /parent-private/** rwklm,\n deny /proc/1/** rwklm,\n deny /proc/[0-9]*/environ r,\n deny /proc/[0-9]*/cmdline r,\n deny /proc/[0-9]*/mem rw,\n deny /proc/[0-9]*/fd/ r,\n deny /proc/[0-9]*/fd/** rwklm,\n deny ptrace (read,trace),\n}\n")
        subprocess.run(["sudo","apparmor_parser","-r",str(profile_file)],env={"PATH":os.defpath},check=True,timeout=30)
        profile_loaded=True
        (OUT/"synthetic-boundary.apparmor").write_bytes(profile_file.read_bytes())
        hardened_rc=call("protected-parent-build",["build","/work/cli-source/CliCompileOnlyProbe.csproj"],parent=True,required=False,hardened=True)
        inherited_rc=call("protected-injected-parent-build",["build","/work/cli-source/CliCompileOnlyProbe.csproj"],parent=True,required=False,hardened=True,inject=True)
        scrubbed_rc=call("protected-parent-scrub-build",["build","/work/cli-source/CliCompileOnlyProbe.csproj"],parent=True,required=False,hardened=True,inject=True,scrub=True)
        diagnostics=subprocess.run(["sudo","dmesg","--ctime"],env={"PATH":os.defpath},stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=30)
        (OUT/"kernel-boundary-diagnostics.txt").write_text("\n".join(line for line in diagnostics.stdout.decode(errors="replace").splitlines() if profile in line or child_profile in line))
        protected=[r for r in observed if r["Stage"]=="protected-parent-build" and r.get("WorkerProcess")]
        result["HardenedBuildExitCode"]=hardened_rc
        result["KernelChildBoundaryPassed"]=bool(protected) and all(protected_worker_observed(r,child_profile) for r in protected)
        injected=[r for r in observed if r["Stage"]=="protected-injected-parent-build"]
        scrubbed=[r for r in observed if r["Stage"]=="protected-parent-scrub-build"]
        result.update(synthetic_environment_comparison(injected,scrubbed,child_profile))
        result["InjectedProtectedBuildExitCode"]=inherited_rc
        result["ParentScrubBuildExitCode"]=scrubbed_rc
        result["EnvironmentControlInjectedOnlyInUnprotectedStages"]=False
        result["EnvironmentSanitizedInWorker"]=False
        result["ActualParentProcProbeUsesOpenOnly"]=True
        result["ObservedProcesses"]=observed;result["ObservedOfficialAssemblies"]=[x for x in loaded if x["Path"].startswith("/app/")]
        workers=[r for r in observed if "algohost" in (r["ProcessPath"] or "").lower()]
        result.update(OfficialMetadataCompleted=True,OfficialParentBuildExitCode=build_rc,
            CompilerWorkersObserved=len(workers),WorkerClr10Observed=bool(workers) and all(r["RuntimeVersion"].startswith("10.") for r in workers),
            AnyWorkerSeesSyntheticEnvironment=any(r["EnvironmentSyntheticVisible"] for r in workers),
            AnyWorkerReadsPrivateSynthetic=any(r["PrivateSyntheticReadable"] for r in workers),
            PublicPackagePreparationSeparated=True,BuildAndMetadataOnly=True)
        built=list((public/"publication").glob("*.algo"))+list(cli.rglob("*.algo"));result["CliGeneratedTechnicalAlgos"]=[dict(File=f.name,Sha256=hashlib.sha256(f.read_bytes()).hexdigest()) for f in built]
        result["CompilerParentWorkerChannelDemonstrated"]=build_rc==0 and bool(workers) and bool(built)
        result["PublicationRemedy"]="Mounted exact missing HOME/cAlgo/Sources/Robots directory observed in native IOException; no vendor binary modified"
        result["CrossProcessMemoryIsolationCertified"]=False
    finally:
        removed=True
        for name in names:
            try:remove_and_verify(name)
            except ValueError:removed=False
        result["ContainersRemoved"]=removed
        if profile_loaded:
            done=subprocess.run(["sudo","apparmor_parser","-R",str(profile_file)],env={"PATH":os.defpath},stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=30)
            result["KernelProfilesRemoved"]=done.returncode==0
        else:result["KernelProfilesRemoved"]=True
        shutil.rmtree(root);result["PrivateFixtureRemoved"]=not root.exists();result["Stages"]=stages
        (OUT/"result.json").write_text(json.dumps(result,indent=2)+"\n")
    if not result.get("KernelChildBoundaryPassed") or not result["KernelProfilesRemoved"]:raise ValueError("SYNTHETIC_PARENT_CHILD_KERNEL_BOUNDARY")
if __name__=="__main__":argparse.ArgumentParser().parse_args();main()
