"""Official parent boundary for a materially changed native source candidate.
No real credential, account association, external data capture or run command.
"""
import argparse,hashlib,json,os,shutil,subprocess,tempfile,time
from pathlib import Path
from .cli_net10_offline_executor import flags,IMAGE
from .ctrader_net10_validation import product_copy,sources,PACKAGE,PACKAGE_SHA
from .cli_security_contracts import remove_and_verify
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/native-asof-official-parent-boundary-20261212.json")
OUT=Path("evidence/native-asof-official-parent-boundary")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_NATIVE_ASOF_OFFICIAL_PARENT_BOUNDARY_1" and p["OfficialImage"]==IMAGE and
        p["FxAgeMs"]==30000 and p["DirectExistingAgeMs"]==60000 and not any(p[k] for k in (
            "FreshnessRelaxed","RealCredentialsUsed","AuthenticationRepeated","RefreshConsumed","AccountAuthorityExtended",
            "Orders","CloudActivated","WorkerQualificationClaimed","OnStartQualificationClaimed","IndependentConfirmation")),
        "NATIVE_PARENT_REGISTERED_SCOPE")
    return p
def main():
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_CLI_CTID","R3_CTRADER_CLI_ACCOUNT",
        "R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN","R3_CTRADER_OAUTH_PAIR_V1")),"NATIVE_PARENT_CREDENTIAL_FREE")
    root=Path(tempfile.mkdtemp(prefix="mxm-asof-parent-",dir=os.environ["RUNNER_TEMP"]));public=root/"public";public.mkdir()
    OUT.mkdir(parents=True,exist_ok=False);names=[];stages=[]
    result=dict(Study=p["Study"],Revision=os.environ["GITHUB_SHA"],OfficialImage=IMAGE,RealCredentialsUsed=False,
        AuthenticationRepeated=False,RefreshConsumed=False,AccountAuthorityExtended=False,Orders=0,CloudActivated=False,
        CredentialIsolationCertified=False,WorkerQualified=False,PortfolioQualified=False,OnStartExecuted=False)
    def call(stage,args,entry=None,network="none",required=True):
        need(args[0] in ("restore","build","metadata","backtest"),"NATIVE_PARENT_OPERATION_ALLOWLIST")
        if args[0]=="backtest":
            need(network=="none" and not any(x.startswith(("--ctid","--pwd-file","--password","--account","--broker",
                "--environment-variables","--full-access")) for x in args),"NATIVE_PARENT_NO_ACCOUNT_CONTEXT")
        name="mxm-asof-"+os.environ["GITHUB_RUN_ID"]+"-"+str(len(names));names.append(name)
        cmd=["docker","run","--name",name,*flags(public.resolve(),os.getuid(),network)]
        if entry:cmd+=["--entrypoint",entry]
        start=time.monotonic()
        done=subprocess.run(cmd+[IMAGE,*args],env={"PATH":os.defpath},stdin=subprocess.DEVNULL,
            stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=420 if required else 90)
        (OUT/(stage+".txt")).write_bytes(done.stdout)
        stages.append(dict(Stage=stage,Operation=args[0],Network=network,ExitCode=done.returncode,Seconds=str(time.monotonic()-start)))
        if required:need(done.returncode==0,"NATIVE_PARENT_REQUIRED_"+stage)
        return done
    try:
        subprocess.run(["docker","pull",IMAGE],env={"PATH":os.defpath},stdout=subprocess.DEVNULL,check=True,timeout=600)
        product=product_copy(public);project="/work/product/src/Mxm.Cloud/Mxm.Cloud.csproj"
        call("public-package-prepare",["restore",project,"-p:MxmTargetFramework=net10.0","-p:MxmOperationalRecovery=true",
            "--packages","/work/packages"],entry="dotnet",network="bridge")
        package=public/"packages"/"ctrader.automate"/PACKAGE/("ctrader.automate."+PACKAGE+".nupkg")
        need(hashlib.sha256(package.read_bytes()).hexdigest()==PACKAGE_SHA,"NATIVE_PARENT_PACKAGE_IDENTITY")
        call("new-native-source-build",["build",project,"-c","Release","--no-restore","-p:MxmTargetFramework=net10.0",
            "-p:MxmOperationalRecovery=true","-p:AlgoPublish=false","-v:minimal"],entry="dotnet")
        algos=list((product/"src/Mxm.Cloud/bin/Release/net10.0").glob("*.algo"))
        need(len(algos)==1 and sources(product)==sources(Path(__file__).resolve().parents[1]),"NATIVE_PARENT_EXACT_SOURCE_AND_ALGO")
        algo=algos[0];relative="/work/product/src/Mxm.Cloud/bin/Release/net10.0/"+algo.name
        call("official-new-candidate-metadata",["metadata",relative])
        result.update(NativeBuildPassed=True,OfficialParentMetadataCompleted=True,NativeSources=sources(product),RuntimeOutcome="NOT_ATTEMPTED")
        # Empty CSV is an explicit security-denial fixture, never market evidence.
        (public/"empty-boundary.csv").write_text("Date,Bid,Ask\n")
        attempt=call("credential-free-native-backtest-boundary",["backtest",relative,"--symbol=EURUSD","--period=h1",
            "--start=01/10/2024","--end=02/10/2024","--data-mode=tick-csv","--data-file=/work/empty-boundary.csv",
            "--balance=300"],required=False)
        text=attempt.stdout.decode(errors="replace")
        result.update(AlgoSha256=hashlib.sha256(algo.read_bytes()).hexdigest(),NativeSources=sources(product),
            OfficialParentMetadataCompleted=True,NativeBuildPassed=True,RuntimeAttemptExitCode=attempt.returncode,
            OnStartExecuted="MXM_NATIVE_START_BOUNDARY_V1" in text,
            RuntimeOutcome="ONSTART_MARKER_OBSERVED_WITHOUT_ACCOUNT_CONTEXT" if "MXM_NATIVE_START_BOUNDARY_V1" in text else
                "DENIED_BEFORE_ONSTART" if attempt.returncode else "NO_ONSTART_WITNESS",
            HistoricalMarketRowsSupplied=0,EmptyCsvIsSecurityFixture=True,NativeEconomicBacktestQualified=False,
            NativeOptimizationPasses=0,OperationalQualification=False)
    finally:
        removed=True
        for name in names:
            try:remove_and_verify(name)
            except ValueError:removed=False
        result.update(Stages=stages,ContainersRemoved=removed)
        shutil.rmtree(root);result["PrivateWorkRemoved"]=not root.exists()
        write(OUT/"result.json",result);(OUT/"registration.json").write_bytes(REG.read_bytes())
    need(result.get("NativeBuildPassed") and result["ContainersRemoved"] and result["PrivateWorkRemoved"],"NATIVE_PARENT_BOUNDARY_INCOMPLETE")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","execute"]);v=a.parse_args()
    if v.stage=="check":check()
    else:main()
