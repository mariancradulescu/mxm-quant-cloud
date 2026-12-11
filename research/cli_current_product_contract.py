"""Bind the current already-built native .algo to official read-only CLI metadata.
No credential inputs, execution/optimization command, broker account or OnStart.
Produce a complete typed REVIEW-ONLY parameter matrix, not a runnable cbotset.
"""
import argparse,hashlib,json,os,shutil,subprocess
from pathlib import Path
from .cli_historical_contract_v2 import require
from .cli_historical_receipt_v4 import typed_key
from .owner_earlier_lifecycle_digest_recovery import verified_download
REG=Path("ops/cli-current-product-contract-20261211.json")
STUDY="OWNER_CLI_CURRENT_PRODUCT_PARAMETER_CONTRACT_1"
IMAGE="ghcr.io/spotware/ctrader-console@sha256:6a339e15ee895de270be4a4e293fdb3f2fcdbecfbbace460105703125742e5ad"
SOURCE="d81956c8310359093945005d09424880d7b6451b"
# Exact source property definitions from the pinned native tree. The official
# CLI omits DefaultValue for empty String defaults in the preserved official output.
# Retain field presence; only the exact pinned empty-string properties allow omission.
DEFAULT_UNIVERSE="EURUSD,GBPUSD,AUDUSD,USDJPY,USDCAD,US500,NAS100,XAUUSD"
DEFAULTS={
    "ObserveClosedMarketBars":False,"ObserveStructuralPortfolio":False,"FundedActionSnapshot":"",
    "EnableCommonBookFitness":False,"CommonBookFitnessFromUtc":"","CommonBookFitnessToUtc":"",
    "ReadOnlyResearchUniverse":DEFAULT_UNIVERSE,"DiscoverOfficialResearchInventory":False,
    "EnableExploratoryReplay":True,"ActiveM5ResearchWatchlist":DEFAULT_UNIVERSE,"CalibrationCutoffUtc":"",
    "FridayInventoryResearch":False,"IntegratedDevelopmentModel":"","EnableUnifiedReadOnlyPolicy":False,
    "EnableFullSessionObservation":False,"CompletePolicySnapshot":"","Scp1FrozenModelEnvelope":"",
    "EurResearchPolicy":"","EurResearchStartUtc":"","EurCalibrationJson":"","EurCalibrationSha256":"",
    "EurFundingIntervalsJson":"","EurFundingIntervalsSha256":"","EurResearchRecovery":""}
def sha(p):
    with p.open("rb") as f:return hashlib.file_digest(f,"sha256").hexdigest()
def write(p,x):p.write_text(json.dumps(x,sort_keys=True,indent=2)+"\n")
def check():
    p=json.loads(REG.read_text())
    require(p["Study"]==STUDY and p["SourceRun"]==48714494871 and p["SourceRevision"]==SOURCE and
        p["FrameworkArtifact"]==[16487586472,48714494871,"8404b1582fca99df7c30cbbf543d341ab07b365a12d5ffc3c16150cc0ffe340d"] and
        p["ProductArtifact"]==[16487631324,48714494871,"538ca9823f78a4828ad4ddd11d070abddb810d349d728009a34991a12557f3f4"] and
        p["NativeInputs"]=={"src":"82adb18e21fc1f72f65c6d87720e5517133c3430","Directory.Build.props":"62620fcf28bf4114bda2219a04039def59ab7e2f","Directory.Build.targets":"603b5afa7f150d8b18d31364070674aeccd1ce34","global.json":"f3a39b572c6d66f0ca2c71543cd25749ea87116a"} and p["OfficialImage"]==IMAGE and
        p["Operation"]=="METADATA_ONLY" and not p["AuthenticationRepeated"] and not p["ActualAlgorithmWorkerExecuted"] and p["Orders"]==0 and not p["CloudActivated"],"CLI_CURRENT_PRODUCT_REGISTRATION")
    return p
def exact_tree(p):
    for name,digest in p["NativeInputs"].items():
        value=subprocess.check_output(["git","rev-parse","HEAD:"+name],text=True).strip()
        require(value==digest,"CLI_PRODUCT_NATIVE_TREE_CHANGED_"+name)
def prepare(work):
    p=check();exact_tree(p)
    work.mkdir(parents=True,mode=0o700,exist_ok=False)
    verified_download(*p["FrameworkArtifact"],work/"framework")
    verified_download(*p["ProductArtifact"],work/"product")
    proof=json.loads((work/"framework"/"receipt.json").read_text())
    algos=list((work/"product").rglob("*.algo"))
    require(len(algos)==1 and proof["Revision"]==p["SourceRevision"] and str(proof["Run"])==str(p["SourceRun"]) and
        proof["AlgoSha256"]==sha(algos[0]) and proof["BundleFramework"]=="net10.0" and proof["FrameworkDowngradeRejected"] and
        proof["Orders"]==proof["SourceBrokerRequests"]==0 and not proof["CloudActivated"] and not proof["OperationalQualification"],
        "CLI_CURRENT_FRAMEWORK_PRODUCT_BINDING")
    isolated=work/"input";isolated.mkdir();shutil.copyfile(algos[0],isolated/"Mxm.Cloud.algo")
    write(work/"binding.json",dict(Revision=p["SourceRevision"],Run=p["SourceRun"],AlgoSha256=proof["AlgoSha256"],
        FrameworkReceiptSha256=sha(work/"framework"/"receipt.json"),NativeInputs=p["NativeInputs"]))
    shutil.rmtree(work/"framework");shutil.rmtree(work/"product")
def decode(text):
    dec=json.JSONDecoder();matches=[]
    for i,c in enumerate(text):
        if c!="{":continue
        try:value,_=dec.raw_decode(text[i:])
        except ValueError:continue
        if isinstance(value,dict) and value.get("Type")=="cBot" and "Parameters" in value:matches.append(value)
    require(len(matches)==1,"CLI_CURRENT_UNIQUE_METADATA")
    metadata=matches[0]
    require(metadata["AccessRights"]=="None","CLI_CURRENT_ACCESS_RIGHTS")
    rows=metadata["Parameters"];params={x["PropertyName"]:x for x in rows}
    require(len(params)==len(rows) and set(params)==set(DEFAULTS),"CLI_CURRENT_EXACT_PARAMETER_ROSTER")
    for name,row in params.items():
        expected=DEFAULTS[name];kind="Boolean" if type(expected) is bool else "String"
        require(row["Type"]==kind,"CLI_CURRENT_PARAMETER_TYPE_"+name)
        present="DefaultValue" in row
        require(present or kind=="String" and expected=="","CLI_CURRENT_MISSING_DEFAULT_"+name)
        observed=row.get("DefaultValue")
        require(type(observed)==type(expected) and observed==expected or kind=="String" and expected=="" and observed is None,
            "CLI_CURRENT_PARAMETER_DEFAULT_"+name)
        typed_key({"Type":kind},expected)
    return metadata,params
def matrix(params):
    # Old request was deliberately historical and not a qualified policy.
    old=json.loads(Path("research/cli-product-optimization-v1.json").read_text())["parameters"]
    prior={x["Name"]:x for x in old}
    require(len(prior)==len(old) and set(prior)<=set(params),"CLI_CURRENT_PRIOR_PLAN_ROSTER")
    require(prior["EnableCommonBookFitness"]["Value"]=="true" and prior["EnableExploratoryReplay"]["Value"]=="false" and
        prior["EurResearchPolicy"]["Values"]==["EUR_FIRST","EUR_GENERAL_PROBE"],"CLI_CURRENT_PRIOR_PLAN_SCOPE")
    # Explicit annual-boundary contract for future review, NOT a runnable
    # native optimization request. No funding or recovery blob invented.
    values=dict(DEFAULTS,EnableCommonBookFitness=True,EnableExploratoryReplay=False,
        CommonBookFitnessFromUtc="2024-10-01T00:00:00Z",CommonBookFitnessToUtc="2025-10-01T00:00:00Z",
        EurResearchStartUtc="2024-10-01T00:00:15Z",
        ReadOnlyResearchUniverse="EURUSD,US500,XAUUSD,BTCUSD,AAPL.US,SpotBrent,GBPUSD,USDJPY,EURJPY,GER40-F,XAGUSD,ETHUSD,SpotCrude")
    rows=[]
    for name,p in sorted(params.items()):
        if name=="EurResearchPolicy":
            domain=["EUR_FIRST","EUR_GENERAL_PROBE"]
        else:domain=[values[name]]
        for x in domain:typed_key({"Type":p["Type"]},x)
        rows.append(dict(Property=name,Type=p["Type"],ReviewDomain=domain,NativeDefault=p.get("DefaultValue"),NativeDefaultFieldPresent="DefaultValue" in p,
            SourceDefault=DEFAULTS[name],ExplicitInPreviousPlan=name in prior))
    return dict(ReviewOnly=True,NotCbotsetOrOptimizerInput=True,ParameterMatrix=rows,CompletePropertyRoster=True,
        PreviousPlanParameters=len(prior),CurrentParameters=len(rows),PreviouslyImplicitParameters=sorted(set(params)-set(prior)),
        PlannedCombinations=2,GridPassesExecuted=0,GeneticPassesExecuted=0,BacktestsExecuted=0,
        AnnualSourceAuthorityBound=False,AnnualFundingAuthorityBound=False,DynamicEligibilityCertified=False,
        CurrentOnStartInitialClockProven=False,GetFitnessInvokedByOfficialOptimizer=False,
        NativeOptimizerResultCertified=False,ExecutionAuthorized=False)
def inspect(work,out):
    p=check();exact_tree(p)
    require(not any(k in os.environ for k in ("GH_TOKEN","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN",
        "R3_CTRADER_CLI_PASSWORD","R3_CTRADER_CLI_CTID","R3_CTRADER_CLI_ACCOUNT","R3_CUSTODY_PRIVATE_KEY_PEM",
        "R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN","R3_CTRADER_OAUTH_PAIR_V1")),"CLI_CURRENT_NO_CREDENTIAL_ENV")
    binding=json.loads((work/"binding.json").read_text());algo=work/"input"/"Mxm.Cloud.algo"
    require(binding["Revision"]==SOURCE and binding["NativeInputs"]==p["NativeInputs"] and binding["AlgoSha256"]==sha(algo),"CLI_CURRENT_INPUT_READBACK")
    out.mkdir(parents=True,exist_ok=False)
    env={"PATH":os.defpath,"HOME":str(work/"docker-home")};Path(env["HOME"]).mkdir()
    subprocess.run(["docker","pull",IMAGE],env=env,check=True,timeout=600,stdout=subprocess.DEVNULL)
    image=json.loads(subprocess.check_output(["docker","image","inspect",IMAGE],env=env))[0]
    require(IMAGE in image["RepoDigests"] and image["Os"]=="linux","CLI_CURRENT_OFFICIAL_IMAGE")
    # Exactly one read-only metadata command, no worker session.
    done=subprocess.run(["docker","run","--rm","--network","none","--read-only","--cap-drop=ALL",
        "--security-opt=no-new-privileges","--pids-limit=128","--memory=2g","--cpus=1","--user",str(os.getuid())+":"+str(os.getgid()),
        "--tmpfs","/tmp:rw,nosuid,nodev,size=536870912","--mount","type=bind,source="+str((work/"input").resolve())+",target=/work,readonly",
        "-e","HOME=/tmp/cli-home","-e","DOTNET_CLI_HOME=/tmp/cli-home","--workdir","/work",IMAGE,"metadata","/work/Mxm.Cloud.algo"],
        env=env,stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=180)
    (out/"official-metadata.txt").write_bytes(done.stdout)
    require(done.returncode==0 and sha(algo)==binding["AlgoSha256"],"CLI_CURRENT_METADATA_EXIT_OR_MUTATION")
    metadata,params=decode(done.stdout.decode());result=matrix(params)
    write(out/"parameter-review.json",result)
    receipt=dict(Study=STUDY,Source=binding,CurrentRevision=os.environ["GITHUB_SHA"],OfficialImage=IMAGE,ImageId=image["Id"],
        Operation="METADATA_ONLY",MetadataSha256=sha(out/"official-metadata.txt"),ParameterReviewSha256=sha(out/"parameter-review.json"),
        Parameters=len(params),PreviouslyImplicitParameters=result["PreviouslyImplicitParameters"],MetadataExitCode=done.returncode,
        NewProductBuilds=0,AuthenticationRepeated=False,RealCredentialsUsed=False,NetworkDuringMetadata="none",
        ActualAlgorithmWorkerExecuted=False,OnStartExecuted=False,GetFitnessInvokedByOfficialOptimizer=False,
        GridPassesExecuted=0,GeneticPassesExecuted=0,BacktestsExecuted=0,Orders=0,CloudActivated=False,IndependentConfirmation=False)
    write(out/"receipt.json",receipt);print("CLI_CURRENT_PARAMETER_CONTRACT",json.dumps(receipt),flush=True)
RECOVERY=Path("ops/cli-current-product-metadata-recovery-20261211.json")
RECOVERY_PIN=[16487684031,48716639295,"6656217daa723f8a358c400a9ff6faceb0a825da7de526617df55b129bd101f9"]
def recovery_registration():
    p=json.loads(RECOVERY.read_text())
    require(p==dict(Study="OWNER_CLI_CURRENT_PRODUCT_METADATA_RECOVERY_1",OriginalRun=48716639295,
        OriginalRevision="195840b1b16f44a6d90c65a82a9e6baba1d39e21",OriginalArtifact=RECOVERY_PIN,
        OriginalFailure="KeyError: DefaultValue",Operation="PRESERVED_METADATA_ONLY",NewCliCommands=0,Orders=0,CloudActivated=False),
        "CLI_METADATA_RECOVERY_REGISTRATION")
    return p
def recover_prepare(work):
    recovery_registration()
    prepare(work)
    verified_download(*RECOVERY_PIN,work/"preserved")
    require(set(x.name for x in (work/"preserved").iterdir())=={"official-metadata.txt"},"CLI_METADATA_RECOVERY_EXACT_FILES")
def recover(work,out):
    r=recovery_registration();p=check();exact_tree(p)
    require(not any(k in os.environ for k in ("GH_TOKEN","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN",
        "R3_CTRADER_CLI_PASSWORD","R3_CTRADER_CLI_CTID","R3_CTRADER_CLI_ACCOUNT","R3_CUSTODY_PRIVATE_KEY_PEM",
        "R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN","R3_CTRADER_OAUTH_PAIR_V1")),"CLI_CURRENT_NO_CREDENTIAL_ENV")
    binding=json.loads((work/"binding.json").read_text())
    require(binding["Revision"]==SOURCE and binding["NativeInputs"]==p["NativeInputs"] and
        binding["AlgoSha256"]==sha(work/"input"/"Mxm.Cloud.algo"),"CLI_METADATA_RECOVERY_BINDING")
    raw=work/"preserved"/"official-metadata.txt"
    metadata,params=decode(raw.read_text());result=matrix(params)
    absent=sorted(n for n,v in params.items() if "DefaultValue" not in v)
    require(absent==sorted(n for n,v in DEFAULTS.items() if v==""),"CLI_METADATA_RECOVERY_EXACT_OMISSION_ROSTER")
    out.mkdir(parents=True,exist_ok=False);shutil.copyfile(raw,out/"official-metadata.txt")
    write(out/"parameter-review.json",result)
    receipt=dict(Study=r["Study"],OriginalRun=r["OriginalRun"],OriginalRevision=r["OriginalRevision"],
        OriginalArtifact=r["OriginalArtifact"],Source=binding,CurrentRevision=os.environ["GITHUB_SHA"],OfficialImage=IMAGE,
        Operation="PRESERVED_METADATA_ONLY",MetadataSha256=sha(raw),ParameterReviewSha256=sha(out/"parameter-review.json"),
        Parameters=len(params),AbsentDefaultFields=absent,PreviouslyImplicitParameters=result["PreviouslyImplicitParameters"],
        NewCliCommands=0,NewProductBuilds=0,AuthenticationRepeated=False,RealCredentialsUsed=False,
        ActualAlgorithmWorkerExecuted=False,OnStartExecuted=False,GetFitnessInvokedByOfficialOptimizer=False,
        GridPassesExecuted=0,GeneticPassesExecuted=0,BacktestsExecuted=0,Orders=0,CloudActivated=False,IndependentConfirmation=False)
    write(out/"receipt.json",receipt);print("CLI_CURRENT_METADATA_RECOVERY",json.dumps(receipt),flush=True)
def literals():
    check()
    raw=dict(Type="cBot",AccessRights="None",Parameters=[dict(PropertyName=n,Type="Boolean" if type(v) is bool else "String",
        **({} if v=="" else {"DefaultValue":v})) for n,v in DEFAULTS.items()])
    _,params=decode(json.dumps(raw));x=matrix(params)
    require(x["CurrentParameters"]==24 and x["PreviousPlanParameters"]==7 and len(x["PreviouslyImplicitParameters"])==17 and
        x["PlannedCombinations"]==2 and not x["ExecutionAuthorized"],"CLI_CURRENT_EXPLICIT_MATRIX_ORACLE")
    require(all(row["NativeDefaultFieldPresent"]==(DEFAULTS[row["Property"]]!="") for row in x["ParameterMatrix"]), "CLI_CURRENT_DEFAULT_PRESENCE_ORACLE")
    bad=json.loads(json.dumps(raw));del bad["Parameters"][0]["DefaultValue"]
    try:decode(json.dumps(bad))
    except ValueError:pass
    else:raise ValueError("CLI_CURRENT_MISSING_BOOLEAN_DEFAULT_NOT_REJECTED")
    raw["Parameters"].pop()
    try:decode(json.dumps(raw))
    except ValueError:pass
    else:raise ValueError("CLI_CURRENT_MISSING_PARAMETER_NOT_REJECTED")
    print("CLI_CURRENT_PARAMETER_LITERAL_SUCCESS")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","inspect","recover-prepare","recover"])
    a.add_argument("--work",type=Path);a.add_argument("--out",type=Path);v=a.parse_args()
    if v.stage=="check":literals();recovery_registration()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="inspect":inspect(v.work,v.out)
    elif v.stage=="recover-prepare":recover_prepare(v.work)
    else:recover(v.work,v.out)
