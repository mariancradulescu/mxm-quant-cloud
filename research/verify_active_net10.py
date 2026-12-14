"""Mandatory active framework regression guard and actual PE/bundle readback.
No authentication, broker connection, product activation or historical replay.
"""
import argparse,hashlib,json,os,re,shutil,subprocess,tempfile
import xml.etree.ElementTree as ET
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
SDK="10.0.404"
IMAGE="ghcr.io/spotware/ctrader-console@sha256:285484fad431e0ffa4ca96662e82ea66cead93c97cf0e3c46006e80cab4734ba"
EXPECTED=".NETCoreApp,Version=v10.0"
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def call(args,required=True):
    p=subprocess.run([str(x) for x in args],cwd=ROOT,text=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=900)
    print(p.stdout,flush=True)
    if required and p.returncode:raise ValueError("ACTIVE_NET10_COMMAND_FAILED "+str(args[1:3]))
    return p
def semantic_workflow_issues(text):
    issues=[]
    for number,line in enumerate(text.splitlines(),1):
        active=line.strip()
        if active.startswith("#"):continue
        # Active workflow/job/step labels and emitted boolean results cannot
        # misdescribe a current native product. Historical fixed-run references
        # are not inferred from their filename.
        if re.search(r"^(?:-\s*)?name\s*:",active,re.I) and re.search(r"\bnet[68](?:\.0)?\b",active,re.I):
            issues.append(number)
        if re.search(r"\b(?:CLI|PRODUCT|ACTIVE|SDK)_NET[68]_[A-Z0-9_]+\s*=\s*(?:true|1)\b",active,re.I):
            issues.append(number)
    return issues

def verify(build_all,out):
    out.mkdir(parents=True,exist_ok=True)
    projects=sorted(p for base in ("src","tests","research") for p in (ROOT/base).rglob("*.csproj") if not {"obj","bin"}&set(p.parts))
    sdk=json.loads((ROOT/"global.json").read_text())["sdk"]
    if sdk!={"version":SDK,"rollForward":"latestPatch","allowPrerelease":False}:raise ValueError("ACTIVE_SDK_POLICY")
    for p in projects:
        values=[e.text for e in ET.parse(p).getroot().iter("TargetFramework") if "Condition" not in e.attrib]
        if values!=["net10.0"]:raise ValueError("ACTIVE_PROJECT_FRAMEWORK "+str(p))
    if "MXM_NATIVE_FRAMEWORK_REGRESSION" not in (ROOT/"Directory.Build.targets").read_text():raise ValueError("BUILD_REGRESSION_GUARD_MISSING")
    for p in (ROOT/".github/workflows").glob("*.y*ml"):
        workflow=p.read_text()
        if semantic_workflow_issues(workflow):raise ValueError("ACTIVE_WORKFLOW_FRAMEWORK_SEMANTICS "+str(p))
        for value in re.findall(r"dotnet-version:\s*['\"]?([^\n]+)",workflow):
            if value.strip()=="|":continue
            if re.match(r"(6|8)\.0",value.strip("'\" ")):raise ValueError("ACTIVE_WORKFLOW_OLD_SDK "+str(p))
    if semantic_workflow_issues("name: net6 current build\n- name: net8 product\necho CLI_NET6_ALGO_METADATA_EXECUTED=true")!=[1,2,3]:
        raise ValueError("WORKFLOW_FRAMEWORK_SEMANTIC_NEGATIVE_GUARD")
    historical={"research/native_framework_parity.py","research/native_framework_phase_profile.py","research/ctrader_net8_probe.py"}
    normalization={"research/migrate_active_net10.py","research/verify_framework_path_only.py","research/verify_owner_policy.py"}
    forbidden=re.compile(r"""bin/Release/net[68]\.0|<TargetFramework>net[68]\.0|MxmTargetFramework=net[68]\.0|target\.text\s*=\s*['"]net[68]\.0""")
    examples=["bin/Release/net8.0","<TargetFramework>net6.0","MxmTargetFramework=net8.0",'target.text="net6.0"']
    if not all(forbidden.search(x) for x in examples):raise ValueError("SCRIPT_FRAMEWORK_NEGATIVE_GUARD")
    for p in list((ROOT/"research").rglob("*.py"))+list((ROOT/"research").rglob("*.ps1")):
        rel=p.relative_to(ROOT).as_posix()
        if rel in historical or rel in normalization or p.name=="verify_active_net10.py":continue
        if forbidden.search(p.read_text()):raise ValueError("ACTIVE_SCRIPT_OLD_FRAMEWORK "+rel)
    version=call(["dotnet","--version"]).stdout.strip()
    if not version.startswith("10.0."):raise ValueError("ACTUAL_ACTIVE_SDK_NOT_TEN")
    if build_all:
        for p in projects:call(["dotnet","build",p,"-c","Release","-v:minimal"])
        call(["dotnet","run","--project","tests/Mxm.Checks","-c","Release","--no-build"])
        call(["dotnet","run","--project","research/JointNetCapital","-c","Release","--no-build","--","--executable-action-proof"])
    inspector=ROOT/"research/NativeFrameworkInspector"
    call(["dotnet","build",inspector,"-c","Release","-v:minimal"])
    dll=inspector/"bin/Release/net10.0/NativeFrameworkInspector.dll"
    selected=projects if build_all else [ROOT/x for x in ("src/Mxm.Core/Mxm.Core.csproj","src/Mxm.Cloud/Mxm.Cloud.csproj","src/Mxm.Replay/Mxm.Replay.csproj","tests/Mxm.Checks/Mxm.Checks.csproj")]
    assemblies=[]
    for p in selected:
        resolved=call(["dotnet","msbuild",p,"-p:Configuration=Release","-getProperty:TargetPath","-verbosity:quiet"]).stdout.strip()
        assembly=Path(resolved)
        if not assembly.is_absolute() or not assembly.is_file():raise ValueError("ACTUAL_RESOLVED_ASSEMBLY_MISSING "+str(p))
        assemblies.append(assembly)
    call(["dotnet",dll,"--pe",out/"actual-assemblies.json",*assemblies])
    metadata=json.loads((out/"actual-assemblies.json").read_text())
    if any(a["TargetFramework"]!=EXPECTED for a in metadata["Assemblies"]):raise ValueError("ACTUAL_PE_FRAMEWORK_REGRESSION")
    for assembly in assemblies:
        runtime=assembly.with_suffix(".runtimeconfig.json")
        if runtime.exists() and json.loads(runtime.read_text())["runtimeOptions"]["tfm"]!="net10.0":raise ValueError("ACTUAL_RUNTIME_CONFIG_REGRESSION")
    negative=call(["dotnet","msbuild","src/Mxm.Core/Mxm.Core.csproj","-t:MxmRequireNativeFramework","-p:TargetFramework=net8.0","-v:minimal"],False)
    (out/"negative-framework-guard.txt").write_text(negative.stdout)
    if negative.returncode==0 or "MXM_NATIVE_FRAMEWORK_REGRESSION" not in negative.stdout:raise ValueError("FRAMEWORK_DOWNGRADE_NOT_REJECTED")
    algos=list((ROOT/"src/Mxm.Cloud/bin/Release/net10.0").glob("*.algo"))
    if len(algos)!=1:raise ValueError("ONE_DEFAULT_PRODUCT_ALGO_REQUIRED")
    package=Path(os.environ.get("NUGET_PACKAGES",str(Path.home()/".nuget/packages")))/"ctrader.automate/1.0.21"
    if sha(package/"ctrader.automate.1.0.21.nupkg")!="571bb550d5b81e9efaf6ae8381bfddba2209ed308c209a4fff770ae88dd96b37":raise ValueError("OFFICIAL_PACKAGE_CHANGED")
    provider=package/"tools/net10.0"
    if (provider/"Core.AlgoFormat.Reader.dll").exists():
        call(["dotnet",dll,"--bundle",out/"bundle-frameworks.json",provider,algos[0]])
        route="PINNED_OFFICIAL_NUGET_PUBLIC_READER"
    else:
        staging=out/"bundle-readback";staging.mkdir(exist_ok=True)
        for p in dll.parent.glob("NativeFrameworkInspector.*"):
            if p.suffix in (".dll",".json"):shutil.copyfile(p,staging/p.name)
        shutil.copyfile(algos[0],staging/"Mxm.Cloud.algo")
        call(["docker","pull",IMAGE])
        call(["docker","run","--rm","--user",str(os.getuid())+":"+str(os.getgid()),"-e","DOTNET_CLI_HOME=/tmp/framework-reader","--network","none","--read-only","--cap-drop","ALL",
            "--security-opt","no-new-privileges","--tmpfs","/tmp:rw,noexec,nosuid",
            "--mount","type=bind,source="+str(staging.resolve())+",target=/work",
            "--entrypoint","dotnet",IMAGE,"/work/NativeFrameworkInspector.dll","--bundle","/work/bundle.json","/app","/work/Mxm.Cloud.algo"])
        shutil.copyfile(staging/"bundle.json",out/"bundle-frameworks.json")
        route="PINNED_OFFICIAL_CONTAINER_PUBLIC_READER_NETWORK_NONE"
    bundles=json.loads((out/"bundle-frameworks.json").read_text())["Bundles"]
    if len(bundles)!=1 or bundles[0]["Framework"]!="net10.0":raise ValueError("ACTUAL_ALGO_FRAMEWORK_REGRESSION")
    own={a["Name"]:a for a in metadata["Assemblies"]}
    embedded={a["Name"]:a for a in bundles[0]["Assemblies"]}
    for name in ("Mxm.Core","Mxm.Cloud"):
        if name not in embedded or embedded[name]["TargetFramework"]!=EXPECTED or embedded[name]["Sha256"]!=own[name]["Sha256"]:raise ValueError("EMBEDDED_PRODUCT_PE_IDENTITY "+name)
    # Read the exact SDK artifact through the same bounded official metadata
    # lifecycle. No separate embedded compilation on normal Core/Cloud changes.
    from .cli_net10_product_lifecycle import supervise,metadata_valid,IMAGE as lifecycle_image
    from .ctrader_net10_validation import Evidence
    if lifecycle_image!=IMAGE:raise ValueError("ACTIVE_CLI_IMAGE_IDENTITY")
    e=Evidence(out/"cli-metadata")
    e.call("image-pull",["docker","pull",IMAGE],timeout=300)
    with tempfile.TemporaryDirectory(prefix="mxm-active-net10-metadata-") as folder:
        work=Path(folder);shutil.copyfile(algos[0],work/"Mxm.Cloud.algo")
        if sha(work/"Mxm.Cloud.algo")!=sha(algos[0]):raise ValueError("ACTIVE_METADATA_ALGO_IDENTITY")
        meta=supervise(e,"sdk-product-metadata",work,["metadata","/work/Mxm.Cloud.algo"],timeout=60,report_grace=20)
        if not meta["NaturalExit"] or meta["ExitCode"]!=0 or not meta["ContainerRemoved"] or not metadata_valid((e.out/"sdk-product-metadata-last.stdout.txt").read_text()):
            raise ValueError("ACTIVE_NET10_CLI_METADATA_NOT_VERIFIED")
    receipt=dict(Revision=os.environ.get("GITHUB_SHA"),Run=os.environ.get("GITHUB_RUN_ID"),SdkVersion=version,
        ProjectCount=len(projects),ActualAssemblies=metadata["Assemblies"],AlgoSha256=sha(algos[0]),
        BundleFramework="net10.0",BundleReaderRoute=route,FrameworkDowngradeRejected=True,
        ActualSdkProductCliMetadataVerified=True,CliMetadataLifecycle=meta,
        CompiledAllActiveProjects=build_all,Orders=0,SourceBrokerRequests=0,CloudActivated=False,AuthenticationRepeated=False,
        OperationalQualification=False,IndependentConfirmation=False,HistoricalPoliciesReplayed=0)
    (out/"receipt.json").write_text(json.dumps(receipt,indent=2)+"\n")
    print("ACTIVE_NET10_FOUNDATION "+json.dumps(receipt),flush=True)
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("--build-all",action="store_true");p.add_argument("--out",type=Path,default=Path("active-net10-public"));a=p.parse_args()
    verify(a.build_all,a.out.resolve())
