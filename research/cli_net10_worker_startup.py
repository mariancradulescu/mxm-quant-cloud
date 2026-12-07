"""Distinct official worker process startup, synthetic hooks only; no algorithm."""
import argparse,hashlib,json,os,shutil,socket,subprocess,tempfile,threading
from pathlib import Path
from .cli_net10_offline_executor import flags,IMAGE
from .cli_security_contracts import remove_and_verify
OUT=Path("evidence/cli-net10-worker-startup")
HOST="/app/algohost.netcore/linux-x64/algohost.netcore"
def failures(r):
    required=("OfficialImagePinned","ParentFileReadable","ParentDescriptorReadable","PositiveFileVisible","PositiveEnvironmentVisible",
        "PositiveLoopbackVisible","PositiveUnixSocketReachable","PositiveExitedBeforeOfficialMain","ConfinedMountedPrivateFileReadDenied",
        "ConfinedFileDenied","ConfinedEnvironmentDenied","ConfinedDescriptorDenied","ConfinedLoopbackDenied","ConfinedUnixSocketDenied",
        "ActualProcessRuntime10Observed","OfficialHostAssemblyLoaded","NativeHookNet10Only","ContainersRemoved","PrivateFixtureRemoved")
    return [k for k in required if r.get(k) is not True]
def main():
    if any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_CLI_CTID","R3_CTRADER_CLI_ACCOUNT")):raise ValueError("WORKER_STARTUP_NO_REAL_CREDENTIALS")
    OUT.mkdir(parents=True,exist_ok=True)
    root=Path(tempfile.mkdtemp(prefix="mxm-worker-startup-",dir=os.environ["RUNNER_TEMP"]))
    private=root/"parent-private";private.mkdir(mode=0o700)
    canary=private/"synthetic.fixture";canary.write_text("MXM_SYNTHETIC_PARENT_ONLY_"+os.urandom(24).hex());canary.chmod(0o600)
    fd=os.open(canary,os.O_RDONLY)
    if fd!=100:os.dup2(fd,100);os.close(fd)
    os.set_inheritable(100,True)
    descriptor=bool(os.read(100,1));os.lseek(100,0,os.SEEK_SET)
    os.environ["MXM_PARENT_SYNTHETIC_SECRET"]="MXM_SYNTHETIC_NOT_A_CREDENTIAL"
    server=socket.socket();server.bind(("127.0.0.1",0));server.listen();server.settimeout(.2)
    port=server.getsockname()[1];stopped=threading.Event()
    def listen():
        while not stopped.is_set():
            try:c,_=server.accept();c.close()
            except socket.timeout:pass
            except OSError:return
    thread=threading.Thread(target=listen,daemon=True);thread.start()
    unix=socket.socket(socket.AF_UNIX);unix.bind(str(private/"canary.sock"));unix.listen()
    names=[];stages=[]
    result=dict(Study="CLI_NET10_OFFICIAL_WORKER_STARTUP_SYNTHETIC_1",Revision=os.environ["GITHUB_SHA"],Run=os.environ["GITHUB_RUN_ID"],
        OfficialImage=IMAGE,OfficialImagePinned=True,ParentFileReadable=bool(canary.read_bytes()),ParentDescriptorReadable=descriptor,
        AuthenticationRepeated=False,AuthV7Changed=False,RealCredentialsUsed=False,AccountContextSupplied=False,
        AlgorithmInputsProvided=0,UserCbotMounted=False,OnStartExecuted=False,AlgorithmExecutionSessionStarted=False,
        ActualAlgorithmWorkerExecuted=False,CredentialIsolationCertified=False,OperationalQualification=False,
        NativeBacktestPasses=0,NativeOptimizationPasses=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        Scope="OFFICIAL_HOST_PROCESS_STARTUP_AND_SYNTHETIC_IN_PROCESS_BOUNDARIES_NO_CBOT")
    try:
        subprocess.run(["docker","pull",IMAGE],env={"PATH":os.defpath},check=True,stdout=subprocess.DEVNULL,timeout=600)
        inspect=json.loads(subprocess.run(["docker","image","inspect",IMAGE],env={"PATH":os.defpath},check=True,stdout=subprocess.PIPE,timeout=30).stdout)[0]
        if IMAGE not in inspect["RepoDigests"]:raise ValueError("WORKER_OFFICIAL_IMAGE_DIGEST")
        binaries=Path("research/NativeWorkerStartupHook/bin/Release/net10.0")
        hook=binaries/"NativeWorkerStartupHook.dll"
        source=Path("research/NativeWorkerStartupHook/StartupHook.cs").read_text()
        result["NativeHookNet10Only"]=hook.is_file() and "cAlgo.API" not in source and "class StartupHook" in source
        if not result["NativeHookNet10Only"]:raise ValueError("WORKER_SYNTHETIC_HOOK_NOT_CBOT")
        probes={}
        for label,positive in (("positive",True),("confined",False)):
            public=root/label;public.mkdir();public.chmod(0o777);(public/"hook").mkdir()
            for item in binaries.glob("*"):
                if item.is_file():shutil.copyfile(item,public/"hook"/item.name)
            name="mxm-worker-startup-"+os.environ["GITHUB_RUN_ID"]+"-"+label;names.append(name)
            network="host" if positive else "none"
            extra=["-e","DOTNET_STARTUP_HOOKS=/work/hook/NativeWorkerStartupHook.dll","-e","MXM_CANARY_PORT="+str(port),
                "-e","DOTNET_HOST_TRACE=1","-e","DOTNET_HOST_TRACEFILE=/work/runtime-host.txt"]
            extra+=["--mount","type=bind,source="+str(private.resolve())+",target=/parent-private,readonly"]
            if positive:extra+=[
                "-e","MXM_PARENT_SYNTHETIC_SECRET=MXM_SYNTHETIC_CONTROL_ONLY","-e","MXM_POSITIVE_HOOK_ONLY=1"]
            command=["docker","run","--name",name,*flags(public.resolve(),os.getuid() if positive else 65534,network),
                *extra,"--ulimit","core=0","--entrypoint",HOST,IMAGE]
            timed=False;output=b"";exitcode=None
            try:
                done=subprocess.run(command,env={"PATH":os.defpath},stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=15,close_fds=True)
                output=done.stdout;exitcode=done.returncode
            except subprocess.TimeoutExpired as e:
                timed=True;output=e.stdout or b""
                subprocess.run(["docker","kill",name],env={"PATH":os.defpath},stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL,timeout=30)
            (OUT/(label+"-worker.txt")).write_bytes(output)
            if canary.read_bytes() in output:raise ValueError("SYNTHETIC_CANARY_VALUE_MUST_NOT_BE_LOGGED")
            witness=public/"startup-hook.json"
            if not witness.exists():raise ValueError("OFFICIAL_WORKER_STARTUP_HOOK_NOT_EXECUTED_"+label)
            value=json.loads(witness.read_text());probes[label]=value
            shutil.copyfile(witness,OUT/(label+"-startup-hook.json"))
            for filename in ("assembly-loads.jsonl","runtime-host.txt"):
                if (public/filename).exists():shutil.copyfile(public/filename,OUT/(label+"-"+filename))
            modules=[json.loads(line) for line in (public/"assembly-loads.jsonl").read_text().splitlines()] if (public/"assembly-loads.jsonl").exists() else []
            stages.append(dict(Stage=label,ExitCode=exitcode,TimedOut=timed,Network=network,
                OfficialMainAllowed=not positive,AlgorithmSupplied=False,PrivateFixtureMounted=True,
                UserId=os.getuid() if positive else 65534,Modules=modules))
            if positive:result["PositiveExitedBeforeOfficialMain"]=exitcode==0 and value["PositiveControl"] and not modules
            else:
                result["ActualProcessRuntime10Observed"]=value["RuntimeVersion"].startswith("10.")
                result["ObservedOfficialProcessRuntime"]=value["RuntimeVersion"]
                result["OfficialHostAssemblyLoaded"]=any(m["Name"]=="cTrader.Automate.Host.NetCore" and m["Path"].startswith("/app/algohost.netcore/") and m["Sha256"] for m in modules)
                result["OfficialHostProcessStarted"]=True
        a=probes["positive"];b=probes["confined"]
        result.update(PositiveFileVisible=a["FileVisible"] and a["FileReadable"],PositiveEnvironmentVisible=a["EnvironmentVisible"],
            PositiveLoopbackVisible=a["LoopbackVisible"],PositiveUnixSocketReachable=a["UnixSocketReachable"],
            ConfinedFileDenied=not b["FileVisible"],ConfinedMountedPrivateFileReadDenied=b["PrivateDirectoryVisible"] and b["FileReadDenied"] and not b["FileReadable"],ConfinedEnvironmentDenied=not b["EnvironmentVisible"],
            ConfinedDescriptorDenied=b["DescriptorVerified"] and not b["DescriptorVisible"],
            ConfinedLoopbackDenied=not b["LoopbackVisible"],ConfinedUnixSocketDenied=not b["UnixSocketReachable"])
    finally:
        stopped.set();server.close();unix.close();thread.join(timeout=1)
        os.environ.pop("MXM_PARENT_SYNTHETIC_SECRET",None);os.close(100)
        removed=True
        for name in names:
            try:remove_and_verify(name)
            except ValueError:removed=False
        result["ContainersRemoved"]=removed;shutil.rmtree(root);result["PrivateFixtureRemoved"]=not root.exists()
        result["Stages"]=stages;result["FailedCriteria"]=failures(result);result["WorkerStartupFixturePassed"]=not result["FailedCriteria"]
        (OUT/"result.json").write_text(json.dumps(result,indent=2)+"\n")
    if result["FailedCriteria"]:raise ValueError("WORKER_STARTUP_SCOPE_INCOMPLETE:"+",".join(result["FailedCriteria"]))
if __name__=="__main__":argparse.ArgumentParser().parse_args();main()
