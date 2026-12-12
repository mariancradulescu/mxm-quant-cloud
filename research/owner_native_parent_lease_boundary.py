"""Actual official parent compiler-child lease boundary, synthetic values only.
This does not authenticate, fabricate vendor IPC or claim algorithm OnStart.
"""
import argparse,hashlib,json,os,shutil,subprocess,tempfile
from pathlib import Path
from .cli_net10_offline_executor import flags,IMAGE
from .ctrader_net10_validation import PACKAGE,PACKAGE_SHA
from .cli_security_contracts import remove_and_verify
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .decode import need
REG=Path("ops/native-parent-lease-boundary-20261212.json")
RECOVERY=Path("ops/native-parent-lease-boundary-recovery-20261212.json")
PROTOCOL_RECOVERY=Path("ops/native-parent-lease-protocol-recovery-20261212.json")
ABI_RECOVERY=Path("ops/native-parent-lease-abi-recovery-20261212.json")
PATH_RECOVERY=Path("ops/native-parent-lease-runtime-preflight-20261212.json")
OUT=Path("evidence/native-parent-lease-boundary")
def sha256_file(path):return hashlib.sha256(path.read_bytes()).hexdigest()

def runtime_preflight():
    parser=shutil.which("apparmor_parser",path="/usr/sbin:/sbin:/usr/bin:/bin")
    need(parser is not None and Path(parser).is_file(),"LEASE_PARSER_BINARY_NOT_INSTALLED")
    abi=Path("/etc/apparmor.d/abi/4.0")
    need(abi.is_file(),"LEASE_PINNED_APPARMOR_ABI_NOT_INSTALLED")
    version=subprocess.run([parser,"--version"],env={"PATH":os.defpath},stdout=subprocess.PIPE,stderr=subprocess.STDOUT,check=False)
    return parser,dict(PolicyAbi="4.0",AbiSha256=sha256_file(abi),ParserPath=parser,ParserSha256=sha256_file(Path(parser)),
        ParserVersion=version.stdout.decode(errors="replace"),ParserVersionExitCode=version.returncode,
        AbiFallbackUsed=False,NetworkNamespace="NONE")

def check():
    p=read(REG)
    need(p["Study"]=="NATIVE_OFFICIAL_PARENT_LEASE_BOUNDARY_1" and p["OfficialImage"]==IMAGE and
        p["Operations"]==["restore","build"] and not p["RealCredentialsAuthorized"] and
        not p["OnStartQualification"] and p["SourceBrokerRequests"]==p["Orders"]==0 and
        not p["CloudActivated"],"NATIVE_LEASE_REGISTRATION")
    if RECOVERY.exists():
        r=read(RECOVERY)
        need(r["RecoveryOf"]==48938777761 and r["Revision"]=="de2e36897874f9cfdfb9a3afbe7886c6e4ac9c3f" and
            not r["ProtectionsRelaxed"] and not r["RealCredentialsAuthorized"],"NATIVE_LEASE_RECOVERY_BINDING")
    if PROTOCOL_RECOVERY.exists():
        n=read(PROTOCOL_RECOVERY)
        need(n["RecoveryOf"]==48939897644 and n["Revision"]=="42f40decd08f013488db3e3516e6b38e1631bbba" and
            n["ParentStreamProtocol"]=="EXPLICIT_TCP_6" and not n["ProtectionsRelaxed"],"LEASE_PROTOCOL_RECOVERY_BINDING")
    if ABI_RECOVERY.exists():
        n=read(ABI_RECOVERY)
        need(n["RecoveryOf"]==48941167662 and n["Revision"]=="d9957515d2a75bcbe79490c215b4e940595e0b25" and
            n["PolicyAbi"]=="4.0" and not n["ChildProtectionsRelaxed"],"LEASE_ABI_RECOVERY_BINDING")
    if PATH_RECOVERY.exists():
        n=read(PATH_RECOVERY)
        need(n["RecoveryOf"]==48942810539 and n["Revision"]=="c808e6d9782c54ebfb3925fadea3aa550706cc94" and
            n["Cause"]=="SANITIZED_PATH_EXCLUDED_APPARMOR_PARSER_SBIN" and not n["ChildProtectionsRelaxed"],"LEASE_RUNTIME_PREFLIGHT_BINDING")
    return p
def execute():
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_CLI_CTID","R3_CTRADER_CLI_ACCOUNT")),"LEASE_REAL_CREDENTIALS_PROHIBITED")
    OUT.mkdir(parents=True,exist_ok=False);(OUT/"registration.json").write_bytes(REG.read_bytes())
    if RECOVERY.exists():(OUT/"execution-recovery.json").write_bytes(RECOVERY.read_bytes())
    if PROTOCOL_RECOVERY.exists():(OUT/"protocol-recovery.json").write_bytes(PROTOCOL_RECOVERY.read_bytes())
    if ABI_RECOVERY.exists():(OUT/"abi-recovery.json").write_bytes(ABI_RECOVERY.read_bytes())
    if PATH_RECOVERY.exists():(OUT/"runtime-preflight-recovery.json").write_bytes(PATH_RECOVERY.read_bytes())
    parser_path,policy_environment=runtime_preflight()
    write(OUT/"policy-environment.json",policy_environment)
    root=Path(tempfile.mkdtemp(prefix="mxm-lease-",dir=os.environ["RUNNER_TEMP"]));public=root/"public";private=root/"private"
    public.mkdir();private.mkdir(mode=0o700);(public/"trace").mkdir();(public/"publication").mkdir()
    fixture=private/"lease.fixture";fixture.write_bytes(b"MXM_SYNTHETIC_LEASE_ONLY");fixture.chmod(0o600)
    names=[];stages=[];observations={};profiles=[];profile_file=root/"boundary.apparmor"
    parent="mxm-lease-parent-"+os.environ["GITHUB_RUN_ID"];child="mxm-lease-child-"+os.environ["GITHUB_RUN_ID"]
    result=dict(Study=p["Study"],Revision=os.environ["GITHUB_SHA"],OfficialImage=IMAGE,RealCredentialsUsed=False,
        AuthenticationRepeated=False,RefreshConsumed=False,AccountAuthorityExtended=False,ActualAlgorithmWorkerExecuted=False,
        OnStartExecuted=False,VendorIpcFabricated=False,WorkerQualified=False,CredentialIsolationCertified=False,
        SourceBrokerRequests=0,Orders=0,CloudActivated=False,Scope="OFFICIAL_PARENT_COMPILER_CHILD_SYNTHETIC_LEASES",
        PendingQualification=["EXACT_ALGORITHM_WORKER_ONSTART","LEGITIMATE_AUTHENTICATED_PARENT_SESSION",
            "INDEPENDENT_REVIEW_BEFORE_REAL_CREDENTIAL_ASSOCIATION"])
    def call(stage,args,entry=None,network="none",observe=False,hardened=False):
        need(args[0] in p["Operations"],"LEASE_COMMAND_ALLOWLIST")
        name="mxm-lease-"+os.environ["GITHUB_RUN_ID"]+"-"+str(len(names));names.append(name)
        extra=[]
        if observe:
            extra=["-e","DOTNET_STARTUP_HOOKS=/work/hook/NativeCliLeaseObserver.dll",
                "--mount","type=bind,source="+str(private.resolve())+",target=/parent-private",
                "--mount","type=bind,source="+str((public/"publication").resolve())+",target=/tmp/net10-home/cAlgo/Sources/Robots"]
        if hardened:extra+=["--security-opt","apparmor="+parent,"-e","MXM_LEASE_PARENT_CLOEXEC=1"]
        cmd=["docker","run","--name",name,*flags(public.resolve(),os.getuid(),network),*extra]
        if entry:cmd+=["--entrypoint",entry]
        done=subprocess.run(cmd+[IMAGE,*args],env={"PATH":os.defpath},stdin=subprocess.DEVNULL,
            stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=420)
        need(b"MXM_SYNTHETIC_LEASE_ONLY" not in done.stdout,"LEASE_NO_VALUE_LOG")
        (OUT/(stage+".txt")).write_bytes(done.stdout)
        stages.append(dict(Stage=stage,ExitCode=done.returncode,OfficialParent=observe,Network=network))
        if observe:
            rows=[]
            for f in (public/"trace").iterdir():
                shutil.copyfile(f,OUT/(stage+"-"+f.name))
                if f.name.startswith("process-"):rows.append(read(f))
                f.unlink()
            observations[stage]=rows
        else:need(done.returncode==0,"LEASE_PUBLIC_PREPARATION")
        return done.returncode
    try:
        subprocess.run(["docker","pull",IMAGE],env={"PATH":os.defpath},check=True,stdout=subprocess.DEVNULL,timeout=600)
        shutil.copytree(Path("research/NativeCliLeaseObserver/bin/Release/net10.0"),public/"hook")
        source=public/"source";source.mkdir()
        (source/"LeaseCompileProbe.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><AlgoBuild>true</AlgoBuild><AlgoPublish>false</AlgoPublish></PropertyGroup><ItemGroup><PackageReference Include="cTrader.Automate" Version="'+PACKAGE+'"/></ItemGroup></Project>')
        (source/"Probe.cs").write_text('using cAlgo.API; [Robot(AccessRights=AccessRights.None)] public class LeaseCompileProbe:Robot { protected override void OnStart() { throw new System.InvalidOperationException("ONSTART_NOT_AUTHORIZED_IN_COMPILER_FIXTURE"); } }')
        call("public-package-restore",["restore","/work/source/LeaseCompileProbe.csproj","--packages","/work/packages"],entry="dotnet",network="bridge")
        package=public/"packages"/"ctrader.automate"/PACKAGE/("ctrader.automate."+PACKAGE+".nupkg")
        need(hashlib.sha256(package.read_bytes()).hexdigest()==PACKAGE_SHA,"LEASE_OFFICIAL_PACKAGE_PIN")
        call("sdk-fixture-build",["build","/work/source/LeaseCompileProbe.csproj","-c","Release","--no-restore","-v:minimal"],entry="dotnet")
        for stage in ("unconfined","confined"):shutil.copytree(source,public/(stage+"-source"),ignore=shutil.ignore_patterns("bin","obj"))
        call("unconfined-parent",["build","/work/unconfined-source/LeaseCompileProbe.csproj"],observe=True)
        profile_file.write_text("abi <abi/4.0>,\nprofile "+parent+" flags=(attach_disconnected) {\n file,\n network (create,bind,listen,accept,connect,shutdown,getattr,setattr,getopt,setopt,send,receive) inet stream,\n network (create,bind,listen,accept,connect,shutdown,getattr,setattr,getopt,setopt,send,receive) inet6 stream,\n network unix stream,\n unix,\n signal,\n capability,\n /usr/share/dotnet/** ix,\n /usr/bin/** ix,\n /bin/** ix,\n /lib*/** ix,\n /usr/lib/** ix,\n /app/algohost.netcore/linux-x64/algohost.netcore px -> "+parent+"//&"+child+",\n}\nprofile "+child+" flags=(attach_disconnected) {\n file,\n network,\n unix,\n signal,\n capability,\n /** ix,\n deny network inet,\n deny network inet6,\n deny /parent-private/** rwklm,\n deny /proc/1/** rwklm,\n deny /proc/[0-9]*/environ r,\n deny /proc/[0-9]*/cmdline r,\n deny /proc/[0-9]*/mem rw,\n deny /proc/[0-9]*/fd/ r,\n deny /proc/[0-9]*/fd/** rwklm,\n deny ptrace (read,trace),\n}\n")
        subprocess.run(["sudo",parser_path,"-r",str(profile_file)],env={"PATH":os.defpath},check=True,timeout=30);profiles.append(str(profile_file))
        shutil.copyfile(profile_file,OUT/"synthetic-boundary.apparmor")
        call("confined-parent",["build","/work/confined-source/LeaseCompileProbe.csproj"],observe=True,hardened=True)
        diagnostic=subprocess.run(["sudo","dmesg","--ctime"],env={"PATH":os.defpath},stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=30)
        (OUT/"kernel-boundary.txt").write_text("\n".join(line for line in diagnostic.stdout.decode(errors="replace").splitlines() if parent in line or child in line))
        a=observations["unconfined-parent"];b=observations["confined-parent"]
        ap=[x for x in a if x.get("ParentProcess")];ac=[x for x in a if x["WorkerProcess"]]
        bp=[x for x in b if x.get("ParentProcess")];bc=[x for x in b if x["WorkerProcess"]]
        result["ParentLiveLeasePositive"]=bool(ap) and bool(bp) and all(all(x[k] for k in (
            "ParentFileLeasePositive","ParentTcpLeasePositive","ParentUnixLeasePositive","ParentFileDescriptorInheritableBefore","ParentOriginalHandlesCloseOnExec")) for x in ap+bp)
        result["UnconfinedServicePositive"]=bool(ac) and all(x["PrivateSyntheticReadable"] and x["PrivateLoopbackReachable"] and
            x["PrivateUnixReachable"] and x["PublicUnixServiceReachable"] for x in ac)
        result["ParentPrivateCloseOnExecDemonstrated"]=bool(bp) and all(x["ParentPrivateCloseOnExecApplied"] for x in bp) and all(not x["ParentPrivateCloseOnExecApplied"] for x in ap)
        result["ConfinedParentBuildSucceeded"]=next(x["ExitCode"] for x in stages if x["Stage"]=="confined-parent")==0
        result["ConfinedChildObserved"]=bool(bc)
        result["PrivateLeaseBytesAbsent"]=bool(bc) and all(not any(x[k] for k in (
            "FileLeaseBytesVisible","TcpSessionLeaseBytesVisible","UnixSessionLeaseBytesVisible")) for x in bc)
        result["ConfinedPrivateServicesDenied"]=bool(bc) and all(not x["PrivateLoopbackReachable"] and not x["PrivateUnixReachable"] and
            x["PrivateSyntheticDenied"] and not x["PrivateSyntheticReadable"] for x in bc)
        result["ConfinedParentProcessDenied"]=bool(bc) and all(all(x[k]=="ACCESS_DENIED" for k in
            ("ParentEnvironmentOpen","ParentCommandLineOpen","ParentMemoryOpen")) for x in bc)
        result["PermittedUnixTransportPreserved"]=bool(bc) and all(x["PublicUnixServiceReachable"] for x in bc)
        result["ActualOfficialHostProfile"]=bool(bc) and all(child in (x["AppArmorProfile"] or "") and
            x["ProcessPath"]=="/app/algohost.netcore/linux-x64/algohost.netcore" and x["RuntimeVersion"].startswith("10.") and
            len(x["BinarySha256"] or "")==64 for x in bc)
        keys=("ParentLiveLeasePositive","UnconfinedServicePositive","ConfinedChildObserved","PrivateLeaseBytesAbsent",
            "ConfinedPrivateServicesDenied","ConfinedParentProcessDenied","PermittedUnixTransportPreserved","ActualOfficialHostProfile",
            "ParentPrivateCloseOnExecDemonstrated","ConfinedParentBuildSucceeded")
        result["FailedCriteria"]=[k for k in keys if result.get(k) is not True]
    finally:
        removed=True
        for name in names:
            try:remove_and_verify(name)
            except ValueError:removed=False
        result["ContainersRemoved"]=removed
        if profiles:subprocess.run(["sudo",parser_path,"-R",str(profile_file)],env={"PATH":os.defpath},check=True,timeout=30)
        shutil.rmtree(root);result["PrivateFixturesRemoved"]=not root.exists()
        result["Stages"]=stages;result["Observations"]=observations
        result["FailedCriteria"]=result.get("FailedCriteria",["EXECUTION_INCOMPLETE"])
        if not removed:result["FailedCriteria"].append("CONTAINER_CLEANUP")
        result["SyntheticLeaseBoundaryPassed"]=not result["FailedCriteria"]
        write(OUT/"result.json",result)
    need(not result["FailedCriteria"],"LEASE_BOUNDARY_FAILED:"+",".join(result["FailedCriteria"]))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","preflight","execute"]);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="preflight":runtime_preflight()
    else:execute()
