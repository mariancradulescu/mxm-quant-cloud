"""Static official worker closure: never start a container or algorithm."""
import argparse,hashlib,json,os,re,shutil,subprocess,tarfile,tempfile
from pathlib import Path,PurePosixPath
IMAGE="ghcr.io/spotware/ctrader-console@sha256:6a339e15ee895de270be4a4e293fdb3f2fcdbecfbbace460105703125742e5ad"
OUT=Path("evidence/cli-net10-worker-inventory")
def primary_runtime(path):
    name=PurePosixPath(path).name.lower()
    return name.endswith(".runtimeconfig.json") and ("algohost" in name or "algorithmworker" in name)
def primary_managed(path):
    name=PurePosixPath(path).name.lower()
    return name.endswith(".dll") and ("algohost" in name or "algorithmworker" in name)
def declared_frameworks(config):
    runtime=config.get("runtimeOptions",{});frameworks=runtime.get("frameworks",[])
    if "framework" in runtime:frameworks=[*frameworks,runtime["framework"]]
    return [dict(Name=f.get("name"),Version=f.get("version")) for f in frameworks]
def static_verdict(configs):
    workers=[x for x in configs if primary_runtime(x["Path"])]
    declared=bool(workers) and all(any(f["Name"]=="Microsoft.NETCore.App" and str(f["Version"]).startswith("10.") for f in declared_frameworks(x["Value"])) for x in workers)
    return dict(WorkerRuntimeConfigurations=len(workers),AllCandidateWorkerConfigsDeclareNet10=declared,
        Net10CandidateRuntimeConfigurations=sum(any(f["Name"]=="Microsoft.NETCore.App" and str(f["Version"]).startswith("10.") for f in declared_frameworks(x["Value"])) for x in workers),
        CandidateWorkerRuntimeDeclarations=[dict(Path=x["Path"],Frameworks=declared_frameworks(x["Value"])) for x in workers],
        ActualAlgorithmWorkerExecuted=False,OnStartExecuted=False,CredentialIsolationCertified=False,
        OperationalQualification=False,StaticDeclarationIsExecutionProof=False)
def docker(args,**kw):
    if not args or args[0] not in ("pull","create","export","inspect","rm","image"):raise ValueError("WORKER_INVENTORY_FORBIDDEN_DOCKER_OPERATION")
    return subprocess.run(["docker",*args],env={"PATH":os.defpath},stdin=subprocess.DEVNULL,check=True,**kw)
def main():
    if any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_CLI_CTID","R3_CTRADER_CLI_ACCOUNT")):raise ValueError("WORKER_INVENTORY_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True)
    root=Path(tempfile.mkdtemp(prefix="mxm-worker-static-",dir=os.environ["RUNNER_TEMP"]))
    name="mxm-worker-inventory-"+os.environ["GITHUB_RUN_ID"];created=False
    result=dict(Study="CLI_NET10_STATIC_ALGORITHM_WORKER_CLOSURE_1",Revision=os.environ["GITHUB_SHA"],Run=os.environ["GITHUB_RUN_ID"],
        OfficialImage=IMAGE,RealCredentialsUsed=False,AuthenticationRepeated=False,AuthV7Changed=False,
        ContainerStarted=False,ProductCodeExecuted=False,Orders=0,SourceBrokerRequests=0,CloudActivated=False)
    try:
        docker(["pull",IMAGE],stdout=subprocess.DEVNULL,timeout=600)
        image=json.loads(docker(["image","inspect",IMAGE],stdout=subprocess.PIPE,timeout=30).stdout)[0]
        if IMAGE not in image["RepoDigests"]:raise ValueError("OFFICIAL_WORKER_IMAGE_DIGEST")
        docker(["create","--name",name,"--network","none","--read-only","--cap-drop=ALL","--security-opt=no-new-privileges",
            "--pids-limit=64","--memory=1g","--user","65534:65534","--entrypoint","/usr/bin/true",IMAGE],stdout=subprocess.DEVNULL,timeout=30)
        created=True
        before=json.loads(docker(["inspect",name],stdout=subprocess.PIPE,timeout=30).stdout)[0]
        if before["State"]["Running"] or before["State"]["Status"]!="created" or before["Mounts"]:raise ValueError("WORKER_CONTAINER_MUST_NEVER_START_OR_MOUNT")
        process=subprocess.Popen(["docker","export",name],env={"PATH":os.defpath},stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.PIPE)
        inventory=[];configs=[];managed=[];runtime_paths=set()
        try:
            with tarfile.open(fileobj=process.stdout,mode="r|") as archive:
                for member in archive:
                    if not member.isfile():continue
                    path=member.name;lower=path.lower();base=PurePosixPath(path).name
                    if "/shared/Microsoft.NETCore.App/" in path:runtime_paths.add(path.split("/shared/Microsoft.NETCore.App/",1)[0]+"/shared/Microsoft.NETCore.App/"+path.split("/shared/Microsoft.NETCore.App/",1)[1].split("/",1)[0])
                    wanted=primary_runtime(path) or primary_managed(path) or "algohost" in lower and base in ("algohost.netcore","algohost") or base.lower().startswith("algorithmworker")
                    if not wanted:continue
                    if member.size>67108864:raise ValueError("STATIC_WORKER_FILE_REQUIRES_SEPARATE_SIZE_REVIEW")
                    stream=archive.extractfile(member);data=stream.read() if stream else b""
                    if len(data)!=member.size:raise ValueError("STATIC_WORKER_TRUNCATED_FILE")
                    digest=hashlib.sha256(data).hexdigest();record=dict(Path=path,Bytes=len(data),Sha256=digest,Mode=member.mode)
                    inventory.append(record)
                    if primary_runtime(path):configs.append(dict(Path=path,Sha256=digest,Value=json.loads(data)))
                    if primary_managed(path) and data[:2]==b"MZ":
                        target=root/(digest+".dll");target.write_bytes(data);managed.append(dict(Path=path,Local=str(target),Sha256=digest))
            if process.wait(timeout=60)!=0:raise ValueError("OFFICIAL_WORKER_EXPORT_FAILED")
        finally:
            if process.poll() is None:process.kill();process.wait(timeout=10)
        state=json.loads(docker(["inspect",name],stdout=subprocess.PIPE,timeout=30).stdout)[0]
        if state["State"]["Running"] or state["State"]["Status"]!="created":raise ValueError("WORKER_CONTAINER_STARTED_UNEXPECTEDLY")
        if not inventory or not configs:raise ValueError("OFFICIAL_ALGORITHM_WORKER_CLOSURE_NOT_IDENTIFIED")
        (OUT/"worker-files.json").write_text(json.dumps(inventory,indent=2)+"\n")
        (OUT/"worker-runtimeconfigs.json").write_text(json.dumps(configs,indent=2)+"\n")
        if managed:
            subprocess.run(["dotnet",str(Path("research/NativeFrameworkInspector/bin/Release/net10.0/NativeFrameworkInspector.dll").resolve()),"--pe",
                str((OUT/"worker-frameworks.json").resolve()),*[x["Local"] for x in managed]],env={"PATH":os.environ["PATH"]},
                stdin=subprocess.DEVNULL,check=True,timeout=120)
            (OUT/"worker-managed-identity.json").write_text(json.dumps([{k:v for k,v in m.items() if k!="Local"} for m in managed],indent=2)+"\n")
        result.update(static_verdict(configs),OfficialImageDigestVerified=True,AlgorithmWorkerFiles=len(inventory),
            ManagedWorkerAssemblies=len(managed),InstalledRuntimeDirectories=sorted(runtime_paths),
            ContainerCreatedButNeverStarted=True,CredentialsMounted=False,
            NextExecutorScope="AUDIT_DISTINCT_NET10_WORKER_WITH_SYNTHETIC_ONLY_FIXTURES_BEFORE_ANY_REAL_CREDENTIALS",
            AlgorithmExecutionAuthorizedByThisInventory=False)
    finally:
        if created:docker(["rm","-f",name],stdout=subprocess.DEVNULL,timeout=30)
        shutil.rmtree(root);result["PrivateScratchRemoved"]=not root.exists()
        result["ContainerRemoved"]=True
        (OUT/"result.json").write_text(json.dumps(result,indent=2)+"\n")
if __name__=="__main__":
    argparse.ArgumentParser().parse_args();main()
