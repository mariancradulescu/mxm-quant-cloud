"""Official credential-free metadata operation with executable phase witnesses.
No compiler-child isolation repetition, authentication or fabricated vendor IPC.
"""
import argparse,hashlib,os,shutil,subprocess,tempfile
from pathlib import Path
from .cli_net10_offline_executor import flags,IMAGE
from .cli_security_contracts import remove_and_verify
from .ctrader_net10_validation import PACKAGE,PACKAGE_SHA
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/native-metadata-phase-witness-20261212.json")
OUT=Path("evidence/native-metadata-phase-witness")
def check():
    p=read(REG)
    need(p["Study"]=="NATIVE_OFFICIAL_METADATA_PHASE_WITNESS_1" and p["OfficialImage"]==IMAGE and
        p["Operations"]==["metadata"] and not p["RealCredentialsAuthorized"] and
        p["Orders"]==p["SourceBrokerRequests"]==0 and not p["OnStartQualification"],"METADATA_PHASE_REGISTRATION")
    return p
def execute():
    p=check()
    package=Path(os.environ.get("NUGET_PACKAGES",str(Path.home()/".nuget/packages")))/"ctrader.automate"/PACKAGE/("ctrader.automate."+PACKAGE+".nupkg")
    need(hashlib.sha256(package.read_bytes()).hexdigest()==PACKAGE_SHA,"METADATA_OFFICIAL_PACKAGE_PIN")
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","GITHUB_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_CLI_CTID","R3_CTRADER_CLI_ACCOUNT")),"METADATA_REAL_CREDENTIALS_PROHIBITED")
    OUT.mkdir(parents=True,exist_ok=False);(OUT/"registration.json").write_bytes(REG.read_bytes())
    root=Path(tempfile.mkdtemp(prefix="mxm-metadata-",dir=os.environ["RUNNER_TEMP"]));names=[]
    result=dict(Study=p["Study"],OfficialImage=IMAGE,RealCredentialsUsed=False,AuthenticationRepeated=False,
        RefreshConsumed=False,Orders=0,SourceBrokerRequests=0,VendorIpcFabricated=False,CloudActivated=False,
        WorkerQualified=False,CredentialIsolationCertified=False,OnStartQualified=False)
    def call(stage,args,entry=None):
        name="mxm-metadata-"+os.environ["GITHUB_RUN_ID"]+"-"+str(len(names));names.append(name)
        cmd=["docker","run","--name",name,*flags(root.resolve(),os.getuid(),"none"),
            "-e","DOTNET_STARTUP_HOOKS=/work/hook/NativeMetadataObserver.dll","-e","MXM_METADATA_TRACE=/work/trace"]
        if entry:cmd+=["--entrypoint",entry]
        done=subprocess.run(cmd+[IMAGE,*args],env={"PATH":os.defpath},stdin=subprocess.DEVNULL,
            stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=180)
        (OUT/(stage+".txt")).write_bytes(done.stdout)
        rows=[read(f) for f in (root/"trace").glob("*.json")]
        write(OUT/(stage+"-processes.json"),rows)
        for f in (root/"trace").glob("*.json"):f.unlink()
        need(done.returncode==0,"METADATA_OFFICIAL_OPERATION_REFUSED_"+stage)
        return done.stdout.decode(errors="replace"),rows
    try:
        subprocess.run(["docker","pull",IMAGE],env={"PATH":os.defpath},stdout=subprocess.DEVNULL,check=True,timeout=600)
        for folder,name in (("hook","NativeMetadataObserver"),("probe","NativeMetadataLoadProbe"),("control","NativeMetadataWitnessControl")):
            shutil.copytree(Path("research")/name/"bin/Release/net10.0",root/folder)
        (root/"trace").mkdir()
        algos=list((root/"probe").glob("*.algo"));need(len(algos)==1,"METADATA_EXACT_ONE_ALGO")
        control,control_rows=call("witness-positive-control",["/work/control/NativeMetadataWitnessControl.dll"],entry="dotnet")
        need("MXM_METADATA_MODULE_INITIALIZER_OBSERVED" in control and "MXM_METADATA_CONTROL_MAIN_OBSERVED" in control and
            {r["Stage"] for r in control_rows}=={"START","EXIT"},"METADATA_WITNESS_POSITIVE_CONTROL")
        actual,rows=call("official-parent-metadata",["metadata","/work/probe/"+algos[0].name])
        result.update(WitnessPositiveControlPassed=True,OfficialMetadataSucceeded=True,
            ModuleInitializerObserved="MXM_METADATA_MODULE_INITIALIZER_OBSERVED" in actual,
            RobotConstructorObserved="MXM_METADATA_ROBOT_CONSTRUCTOR_OBSERVED" in actual,
            AlgorithmOnStartObserved="MXM_METADATA_ONSTART_OBSERVED" in actual,ObservedProcesses=rows,
            OfficialChildHostPaths=sorted({r["Path"] for r in rows if "algohost" in (r["Path"] or "")}),
            MetadataTextSha256=hashlib.sha256(actual.encode()).hexdigest(),
            ProbeAlgoSha256=hashlib.sha256(algos[0].read_bytes()).hexdigest(),
            RealCredentialAssociationGateUnchanged=True)
        need(rows and all(r["Runtime"].startswith("10.") for r in rows),"METADATA_OFFICIAL_PROCESS_OBSERVED")
        # This command is not permitted to start a strategy, even if a future
        # vendor metadata implementation invokes some earlier loading phase.
        need(not result["AlgorithmOnStartObserved"],"METADATA_UNEXPECTED_STRATEGY_LIFECYCLE")
        shutil.copyfile(algos[0],OUT/"METADATA-ONLY-UNQUALIFIED.algo")
    finally:
        removed=True
        for n in names:
            try:remove_and_verify(n)
            except ValueError:removed=False
        result["ContainersRemoved"]=removed;shutil.rmtree(root);result["PrivateWorkRemoved"]=not root.exists()
        write(OUT/"result.json",result)
    need(result.get("OfficialMetadataSucceeded") and result["ContainersRemoved"],"METADATA_PHASE_EXECUTION_INCOMPLETE")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","execute"]);v=a.parse_args()
    if v.stage=="check":check()
    else:execute()
