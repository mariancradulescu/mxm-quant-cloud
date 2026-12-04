"""Exact official local Linux edition closure; no account or credential binding."""
import hashlib,json,os,pathlib,subprocess,tarfile,urllib.request
URL="https://getctrader.spotware.com/cli/homebrew/ctrader-cli-5.9.0-linux-x64.tar.gz"
SHA="da0f5fb0c58980be9143fafca9839de784084b6e323321d9e03e5c3e64bec562"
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
    env={"PATH":os.defpath,"HOME":str(root/"home"),"DOTNET_CLI_TELEMETRY_OPTOUT":"1"};pathlib.Path(env["HOME"]).mkdir()
    inventory=[dict(Path=str(p.relative_to(package)),Bytes=p.stat().st_size,
        Sha256=hashlib.sha256(p.read_bytes()).hexdigest()) for p in sorted(package.rglob("*")) if p.is_file()]
    (out/"executable-closure.json").write_text(json.dumps(inventory,indent=2))
    results={}
    for name,args in (("version",["--version"]),("help",["--help"])):
        # No credentials or broker identifiers; help/version are officially unauthenticated.
        done=subprocess.run([str(cli),*args],env=env,stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=60)
        (out/(name+".txt")).write_bytes(done.stdout);results[name]=done.returncode
    result=dict(OfficialUrl=URL,ArchiveSha256=SHA,FormulaBlob="61e5d5fb3602675b299801d740438b6444f4ad02",
        Executable=str(cli.relative_to(package)),Files=len(inventory),ExitCodes=results,
        AlgorithmWorkers=[x for x in inventory if "algohost" in x["Path"].lower() and x["Path"].endswith("algohost.netcore")],
        RuntimeConfigs=[dict(Path=str(p.relative_to(package)),Value=json.loads(p.read_text())) for p in package.rglob("*.runtimeconfig.json")],
        ActualAlgorithmWorkerExecuted=False,CredentialIsolationCertified=False,RealCredentialsUsed=False,
        AccountAuthorityExtended=False,NativeBacktestPasses=0,NativeOptimizationPasses=0,Orders=0,CloudActivated=False)
    (out/"result.json").write_text(json.dumps(result,indent=2))
    print(json.dumps({k:v for k,v in result.items() if k not in ("AlgorithmWorkers","RuntimeConfigs")}))
    assert results["version"]==results["help"]==0
if __name__=="__main__":main()
