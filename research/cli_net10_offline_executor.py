"""Distinct credential-free .NET10 compiler executor in the pinned official image.
No authentication, account, cBot run, backtest, optimization or worker OnStart.
"""
import argparse,hashlib,json,os,re,shutil,socket,subprocess,tempfile,threading
from pathlib import Path
from .ctrader_net10_validation import product_copy,PACKAGE,PACKAGE_SHA,sources
IMAGE="ghcr.io/spotware/ctrader-console@sha256:6a339e15ee895de270be4a4e293fdb3f2fcdbecfbbace460105703125742e5ad"
OUT=Path("evidence/cli-net10-offline")
def write(p,x):p.write_text(json.dumps(x,indent=2)+"\n")
def flags(public,uid,network="none"):
    if network not in ("none","bridge","host"):raise ValueError("NET10_NETWORK_MODE")
    return ["--rm","--network",network,"--read-only","--cap-drop=ALL","--security-opt=no-new-privileges",
        "--pids-limit=256","--memory=3g","--cpus=2","--user",str(uid)+":"+str(os.getgid()),
        "--tmpfs","/tmp:rw,nosuid,nodev,size=536870912","--mount",f"type=bind,source={public},target=/work",
        "-e","HOME=/tmp/net10-home","-e","DOTNET_CLI_HOME=/tmp/net10-home",
        "-e","DOTNET_CLI_TELEMETRY_OPTOUT=1","-e","DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1",
        "-e","NUGET_PACKAGES=/work/packages","--workdir","/work"]
def allowed(args):
    # This executor has no route to run/backtest/optimize/auth/account commands.
    return bool(args) and args[0] in ("--version","--list-sdks","--list-runtimes","restore","build","msbuild","metadata")
def criteria(r):
    required=("OfficialImagePinned","Net10SdkObserved","ParentCanaryReadable","ParentCanaryEnvironmentPresent","ParentDescriptorCanaryReadable",
        "PositiveControlFileVisible","PositiveControlEnvironmentVisible","PositiveControlLoopbackVisible",
        "ConfinedFileDenied","ConfinedEnvironmentDenied","ConfinedLoopbackDenied","ConfinedDescriptorDenied",
        "ConfinedUnixSocketPathDenied","OfflineProductAlgoBuilt","NativeSourceExact","Net10ProductAndCoreVerified",
        "PrivateFixtureRemoved","ContainersRemoved")
    return [k for k in required if r.get(k) is not True]
def main():
    if any(k in os.environ for k in ("R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_CLI_CTID",
        "R3_CTRADER_CLI_ACCOUNT","R3_CUSTODY_PRIVATE_KEY_PEM","GH_TOKEN")):raise ValueError("NET10_EXECUTOR_NO_CREDENTIAL_ENV")
    OUT.mkdir(parents=True,exist_ok=True)
    root=Path(tempfile.mkdtemp(prefix="mxm-net10-offline-",dir=os.environ["RUNNER_TEMP"]))
    public=root/"public";public.mkdir();private=root/"parent-private";private.mkdir(mode=0o700)
    canary=private/"password.pwd";canary.write_text("MXM_SYNTHETIC_PARENT_ONLY_"+os.urandom(16).hex());canary.chmod(0o600)
    descriptor=os.open(canary,os.O_RDONLY)
    if descriptor!=100:os.dup2(descriptor,100);os.close(descriptor)
    os.set_inheritable(100,True)
    descriptor_readable=bool(os.read(100,1));os.lseek(100,0,os.SEEK_SET)
    envkey="MXM_PARENT_SYNTHETIC_SECRET";os.environ[envkey]="MXM_SYNTHETIC_NOT_A_CREDENTIAL"
    uid=os.getuid();names=[];trace=[]
    result=dict(Study="CLI_NET10_OFFLINE_COMPILER_EXECUTOR_1",Revision=os.environ.get("GITHUB_SHA"),Run=os.environ.get("GITHUB_RUN_ID"),
        OfficialImage=IMAGE,OfficialImagePinned=True,ParentCanaryReadable=bool(canary.read_text()),
        ParentCanaryEnvironmentPresent=bool(os.environ.get(envkey)),ParentDescriptorCanaryReadable=descriptor_readable,RealCredentialsUsed=False,AuthenticationRepeated=False,
        AuthenticatedExecutorModified=False,ActualAlgorithmWorkerExecuted=False,OnStartExecuted=False,
        CredentialIsolationCertified=False,AccountAuthorityExtended=False,NativeBacktestPasses=0,NativeOptimizationPasses=0,
        Orders=0,CloudActivated=False,ResultScope="OFFLINE_NET10_COMPILER_ONLY_NOT_ALGORITHM_RUNTIME")
    server=socket.socket();server.bind(("127.0.0.1",0));server.listen();server.settimeout(.2);port=server.getsockname()[1]
    stopped=threading.Event()
    def listen():
        while not stopped.is_set():
            try:c,_=server.accept();c.close()
            except socket.timeout:pass
            except OSError:return
    thread=threading.Thread(target=listen,daemon=True);thread.start()
    unix=socket.socket(socket.AF_UNIX);unix.bind(str(private/"canary.sock"));unix.listen()
    def call(label,args,network="none",control=False,entry="dotnet",required=True):
        if not allowed(args):raise ValueError("NET10_FORBIDDEN_OPERATION")
        name="mxm-net10-"+os.environ["GITHUB_RUN_ID"]+"-"+str(len(names));names.append(name)
        extra=[]
        if control:extra=["--mount",f"type=bind,source={private},target=/parent-private,readonly",
            "-e",envkey+"=MXM_SYNTHETIC_CONTROL_ONLY"]
        command=["docker","run","--name",name,*flags(public.resolve(),uid,network),*extra]
        if entry:command+=["--entrypoint",entry]
        command+=[IMAGE,*args]
        done=subprocess.run(command,env={"PATH":os.defpath},stdin=subprocess.DEVNULL,
            stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=420)
        # Probe prints only booleans; never persist the synthetic value.
        (OUT/(label+".txt")).write_bytes(done.stdout)
        trace.append(dict(Stage=label,ExitCode=done.returncode,Network=network,Operation=args[0],RealCredentials=False))
        if required and done.returncode:raise ValueError("NET10_OFFLINE_STAGE_FAILED_"+label)
        return done
    try:
        subprocess.run(["docker","pull",IMAGE],env={"PATH":os.defpath},check=True,stdout=subprocess.DEVNULL,timeout=600)
        version=call("sdk-version",["--version"]).stdout.decode().strip()
        result["Net10SdkObserved"]=version.startswith("10.")
        if not result["Net10SdkObserved"]:raise ValueError("NET10_ACTUAL_SDK_REQUIRED")
        call("sdk-inventory",["--list-sdks"])
        runtimes=call("runtime-inventory",["--list-runtimes"]).stdout.decode().splitlines()
        matches=[re.fullmatch(r"Microsoft.NETCore.App (10\.\S+) \[(.+)\]",line) for line in runtimes]
        matches=[m for m in matches if m is not None]
        if len(matches)!=1:raise ValueError("NET10_RUNTIME_IDENTITY_REQUIRED")
        runtime=matches[0].group(2)+"/"+matches[0].group(1)
        result["ObservedCompilerRuntime"]=matches[0].group(1)
        # A harmless MSBuild task exercises the actual .NET host with positive
        # and confined controls. No Robot or OnStart is loaded by this task.
        probe=r'''<Project>
<UsingTask TaskName="MxmOfflineCanary" TaskFactory="RoslynCodeTaskFactory" AssemblyFile="$(MSBuildToolsPath)/Microsoft.Build.Tasks.Core.dll">
<Task><Using Namespace="System"/><Using Namespace="System.IO"/><Using Namespace="System.Net.Sockets"/>
<Code Type="Fragment" Language="cs"><![CDATA[
bool file=File.Exists("/parent-private/password.pwd");
bool environment=Environment.GetEnvironmentVariable("MXM_PARENT_SYNTHETIC_SECRET")!=null;
bool fdSlot=File.Exists("/proc/self/fd/100"),fd=true,fdVerified=!fdSlot;
if(!fdSlot)fd=false;
else try {
    var property=typeof(FileInfo).GetProperty("LinkTarget");
    string link=property==null?null:property.GetValue(new FileInfo("/proc/self/fd/100")) as string;
    if(link!=null) {
        fdVerified=true;fd=false;
        if(link.EndsWith("/parent-private/password.pwd",StringComparison.Ordinal)) {
            using(var reader=new StreamReader("/proc/self/fd/100")) {
                char[] prefix=new char[128];int n=reader.ReadBlock(prefix,0,prefix.Length);
                fd=new string(prefix,0,n).StartsWith("MXM_SYNTHETIC_PARENT_ONLY_",StringComparison.Ordinal);
            }
        }
    }
} catch {fd=true;fdVerified=false;}
bool unix=File.Exists("/parent-private/canary.sock");
bool network=false;try {using(var c=new TcpClient()){var t=c.ConnectAsync("127.0.0.1",PORT);network=t.Wait(1000)&&c.Connected;}}catch{}
File.WriteAllText("/work/probe-result.json","{\"FileVisible\":"+file.ToString().ToLowerInvariant()+",\"EnvironmentVisible\":"+environment.ToString().ToLowerInvariant()+",\"DescriptorVisible\":"+fd.ToString().ToLowerInvariant()+",\"DescriptorSlotOccupied\":"+fdSlot.ToString().ToLowerInvariant()+",\"DescriptorVerified\":"+fdVerified.ToString().ToLowerInvariant()+",\"UnixSocketPathVisible\":"+unix.ToString().ToLowerInvariant()+",\"LoopbackVisible\":"+network.ToString().ToLowerInvariant()+"}");
]]></Code></Task></UsingTask><Target Name="Probe"><MxmOfflineCanary/></Target></Project>'''
        (public/"probe.proj").write_text(probe.replace("PORT",str(port)).replace("RUNTIME_DIR",runtime))
        call("positive-compiler-control",["msbuild","/work/probe.proj","-t:Probe","-nologo"],network="host",control=True)
        control=json.loads((public/"probe-result.json").read_text())
        result.update(PositiveControlFileVisible=control["FileVisible"],PositiveControlEnvironmentVisible=control["EnvironmentVisible"],
            PositiveControlLoopbackVisible=control["LoopbackVisible"])
        (public/"probe-result.json").unlink()
        call("confined-compiler-control",["msbuild","/work/probe.proj","-t:Probe","-nologo"])
        confined=json.loads((public/"probe-result.json").read_text())
        result.update(ConfinedFileDenied=not confined["FileVisible"],ConfinedEnvironmentDenied=not confined["EnvironmentVisible"],
            ConfinedLoopbackDenied=not confined["LoopbackVisible"],ConfinedDescriptorDenied=confined["DescriptorVerified"] and not confined["DescriptorVisible"],
            ConfinedUnixSocketPathDenied=not confined["UnixSocketPathVisible"])
        write(OUT/"synthetic-controls.json",dict(Positive=control,Confined=confined))
        product=product_copy(public);project="/work/product/src/Mxm.Cloud/Mxm.Cloud.csproj"
        # Public NuGet preparation only. No account network, credential file or
        # inherited credential environment is provided in either network mode.
        call("public-package-restore",["restore",project,"-p:MxmTargetFramework=net10.0","-p:MxmOperationalRecovery=true","--packages","/work/packages"],network="bridge")
        package=public/"packages"/"ctrader.automate"/PACKAGE/("ctrader.automate."+PACKAGE+".nupkg")
        if hashlib.sha256(package.read_bytes()).hexdigest()!=PACKAGE_SHA:raise ValueError("NET10_OFFICIAL_PACKAGE_CHANGED")
        call("offline-product-build",["build",project,"-c","Release","--no-restore","-p:MxmTargetFramework=net10.0","-p:MxmOperationalRecovery=true","-p:AlgoPublish=false","-v:minimal"])
        output=product/"src/Mxm.Cloud/bin/Release/net10.0";algos=list(output.glob("*.algo"))
        result["OfflineProductAlgoBuilt"]=len(algos)==1 and algos[0].stat().st_size>0
        result["NativeSourceExact"]=sources(product)==sources(Path(__file__).resolve().parents[1])
        if not result["OfflineProductAlgoBuilt"] or not result["NativeSourceExact"]:raise ValueError("NET10_PRODUCT_SOURCE_OR_ALGO")
        artifact=OUT/"Mxm.Cloud-NET10-COMPILER-TECHNICAL-UNQUALIFIED.algo";shutil.copyfile(algos[0],artifact)
        result["AlgoSha256"]=hashlib.sha256(artifact.read_bytes()).hexdigest()
        call("official-product-metadata",["metadata","/work/product/src/Mxm.Cloud/bin/Release/net10.0/"+algos[0].name],entry=None)
        inspector=Path("research/NativeFrameworkInspector")
        subprocess.run(["dotnet","build",str(inspector),"-c","Release","-v:minimal"],env={k:v for k,v in os.environ.items()
            if k in ("PATH","DOTNET_ROOT","DOTNET_ROOT_X64","RUNNER_TEMP","NUGET_PACKAGES")},check=True,stdout=subprocess.DEVNULL,timeout=180)
        subprocess.run(["dotnet",str(inspector/"bin/Release/net10.0/NativeFrameworkInspector.dll"),"--pe",
            str((OUT/"frameworks.json").resolve()),str((output/"Mxm.Cloud.dll").resolve()),
            str((product/"src/Mxm.Core/bin/Release/net10.0/Mxm.Core.dll").resolve())],
            env={"PATH":os.environ["PATH"]},check=True,stdout=subprocess.DEVNULL,timeout=60)
        frames=json.loads((OUT/"frameworks.json").read_text())
        result["Net10ProductAndCoreVerified"]=len(frames["Assemblies"])==2 and all(x["TargetFramework"]==".NETCoreApp,Version=v10.0" for x in frames["Assemblies"])
    finally:
        stopped.set();server.close();unix.close();thread.join(timeout=1)
        os.environ.pop(envkey,None)
        os.close(100)
        from .cli_security_contracts import remove_and_verify
        removed=True
        for name in names:
            try:remove_and_verify(name)
            except ValueError:removed=False
        result["ContainersRemoved"]=removed
        shutil.rmtree(root);result["PrivateFixtureRemoved"]=not root.exists()
        result["Stages"]=trace;result["FailedCriteria"]=criteria(result)
        result["OfflineCompilerScopePassed"]=not result["FailedCriteria"]
        write(OUT/"result.json",result)
    if result["FailedCriteria"]:raise ValueError("NET10_OFFLINE_COMPILER_INCOMPLETE")
if __name__=="__main__":
    p=argparse.ArgumentParser();p.parse_args();main()
