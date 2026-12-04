"""Fixed official-image startup diagnostic: synthetic input, network none.
No environment is attached, no real secret is referenced, no cBot is loaded.
"""
import json
import os
from pathlib import Path
import subprocess
import hashlib
import tarfile
import tempfile
import urllib.request
from .cli_authentication import Api, docker_auth_command, sha256
from .cli_secure_research import IMAGE, password_file
from .cli_security_contracts import remove_and_verify

def conserve(report):
    api = Api(os.environ["GH_TOKEN"])
    branch = "evidence/cli-authentication-diagnostics"
    path = "evidence/cli-startup/" + os.environ["GITHUB_RUN_ID"] + "/diagnostic.json"
    content = json.dumps(report, indent=2) + "\n"
    ref = api.request("git/ref/heads/" + branch, absent=True)
    parent = ref["object"]["sha"] if ref else os.environ["GITHUB_SHA"]
    commit = api.request("git/commits/" + parent)
    blob = api.request("git/blobs", "POST", {"content":content,"encoding":"utf-8"})
    tree = api.request("git/trees","POST",{"base_tree":commit["tree"]["sha"],"tree":[{"path":path,"mode":"100644","type":"blob","sha":blob["sha"]}]})
    saved = api.request("git/commits","POST",{"message":"Conserve synthetic network-disabled CLI startup diagnosis","tree":tree["sha"],"parents":[parent]})
    if ref:
        api.request("git/refs/heads/" + branch,"PATCH",{"sha":saved["sha"],"force":False})
    else:
        api.request("git/refs","POST",{"ref":"refs/heads/" + branch,"sha":saved["sha"]})
    if api.file(path,saved["sha"]) != content.encode():
        raise ValueError("DIAGNOSTIC_REMOTE_BYTES_DIFFER")
    print(json.dumps({"Commit":saved["sha"],"Path":path,"Sha256":sha256(content.encode()),"RemoteBytesVerified":True}))

def main():
    root=Path("cli-nonsecret-diagnostic-public");root.mkdir(exist_ok=True)
    report={"Schema":"MXM_CLI_SYNTHETIC_APPHOST_NATIVE_DIAGNOSTIC_V3","Image":IMAGE,
        "RealCredentialsUsed":False,"EnvironmentAttached":False,"Network":"none",
        "BrokerRequests":0,"CbotLoaded":False,"Orders":0,"CloudActivated":False,"Cases":[]}
    entry=subprocess.run(["docker","image","inspect","--format","{{json .Config.Entrypoint}}",IMAGE],
        stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.DEVNULL,timeout=30,check=True)
    report["ImageEntrypoint"]=json.loads(entry.stdout)
    config=subprocess.run(["docker","image","inspect","--format","{{json .Config}}",IMAGE],
        stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.DEVNULL,timeout=30,check=True)
    config=json.loads(config.stdout)
    report["ImageCommand"]=config.get("Cmd")
    report["ImageWorkingDirectory"]=config.get("WorkingDir")
    entry=subprocess.run(["docker","run","--rm","--network=none","--read-only","--cap-drop=ALL",
        "--security-opt=no-new-privileges","--entrypoint","/bin/cat",IMAGE,
        "/usr/local/bin/ctrader-cli-entrypoint"],stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,timeout=30,check=True)
    report["EntrypointScript"]=entry.stdout.decode("utf-8")
    report["EntrypointScriptSha256"]=sha256(entry.stdout)
    files=subprocess.run(["docker","run","--rm","--network=none","--read-only","--cap-drop=ALL",
        "--security-opt=no-new-privileges","--entrypoint","/bin/ls",IMAGE,"-l","/app"],
        stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.PIPE,timeout=30,check=True)
    report["ImageAppFiles"]=files.stdout.decode("utf-8")[:20000]
    synthetic_id="mxm-synthetic-startup@example.invalid"
    synthetic_password="MXM_SYNTHETIC_STARTUP_ONLY"
    for mode in ("direct-official-apphost-explicit-accounts",):
        name="mxm-cli-startup-"+os.environ["GITHUB_RUN_ID"]+"-"+str(len(report["Cases"]))
        row={"Mode":mode,"ContainerAbsenceVerified":False}
        with password_file(synthetic_password,os.environ["RUNNER_TEMP"]) as pwd:
            command=docker_auth_command(pwd,name)
            command.insert(2,"--network=none")
            image_index=command.index(IMAGE)
            if command[image_index-4:image_index] != ["-e","CTID","-e","PWD-FILE"]:
                raise ValueError("UNEXPECTED_AUTH_COMMAND_PREFIX")
            command=command[:image_index-4]+["--entrypoint","/app/ctrader-cli",IMAGE,"accounts","--ctid="+synthetic_id,
                "--pwd-file=/auth/ctid.pwd"]
            env={"PATH":os.defpath}
            row["CliArguments"]=["accounts","--ctid=[SYNTHETIC_CTID]","--pwd-file=/auth/ctid.pwd"]
            try:
                result=subprocess.run(command,env=env,stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,
                    stderr=subprocess.PIPE,timeout=60,check=False)
                row["DockerProcessExitCode"]=result.returncode
                row["UsageRejected"]=b"Usage:" in result.stdout or b"Algo file is not specified" in result.stdout
                for key,data in (("SyntheticStdout",result.stdout),("SyntheticStderr",result.stderr)):
                    text=data.decode("utf-8",errors="replace").replace(synthetic_id,"[SYNTHETIC_CTID]").replace(synthetic_password,"[SYNTHETIC_PASSWORD]")
                    row[key]=text[:16000];row[key+"Truncated"]=len(text)>16000
            except subprocess.TimeoutExpired:
                row["TimedOut"]=True
            finally:
                row["ContainerAbsenceVerified"]=remove_and_verify(name)
        row["TemporaryPasswordRemoved"]=not pwd.exists()
        report["Cases"].append(row)
        (root/"diagnostic.json").write_text(json.dumps(report,indent=2)+"\n")
    native={"Source":"https://github.com/spotware/homebrew-tap/blob/2ce4aa71a41f3cedc9330d78e19208d1b72c71f5/Formula/ctrader-cli.rb",
        "Url":"https://getctrader.spotware.com/cli/homebrew/ctrader-cli-5.9.0-linux-x64.tar.gz",
        "ExpectedSha256":"da0f5fb0c58980be9143fafca9839de784084b6e323321d9e03e5c3e64bec562"}
    report["OfficialNativeLinux"]=native
    with tempfile.TemporaryDirectory(prefix="mxm-cli-native-synthetic-",dir=os.environ["RUNNER_TEMP"]) as temporary:
        temporary=Path(temporary); archive=temporary/"official.tar.gz"
        try:
            with urllib.request.urlopen(native["Url"],timeout=120) as source,archive.open("wb") as target:
                while block:=source.read(1024*1024):
                    target.write(block)
            native["ActualSha256"]=hashlib.file_digest(archive.open("rb"),"sha256").hexdigest()
            native["HashVerified"]=native["ActualSha256"]==native["ExpectedSha256"]
            if not native["HashVerified"]:
                raise ValueError("OFFICIAL_NATIVE_ARCHIVE_HASH_MISMATCH")
            install=temporary/"install";install.mkdir()
            with tarfile.open(archive) as source:
                source.extractall(install,filter="data")
            for path in install.rglob("*"):
                if path.is_file() and ("." not in path.name or path.name=="algohost.netcore"):
                    path.chmod(0o755)
            launchers=[p for p in install.rglob("ctrader-cli") if p.is_file()]
            if len(launchers)!=1:
                raise ValueError("OFFICIAL_NATIVE_LAUNCHER_NOT_UNIQUE")
            launcher=launchers[0]
            native["LauncherRelativePath"]=str(launcher.relative_to(install))
            native["LauncherSha256"]=hashlib.file_digest(launcher.open("rb"),"sha256").hexdigest()
            home=temporary/"home";home.mkdir()
            prefix=["sudo","-n","unshare","--net","--","/usr/bin/setpriv",
                "--reuid="+str(os.getuid()),"--regid="+str(os.getgid()),"--clear-groups",
                "/usr/bin/env","PATH="+os.defpath,
                "HOME="+str(home),"XDG_DOCUMENTS_DIR="+str(home),str(launcher)]
            native["NetworkNamespace"]="none"
            native["Cases"]=[]
            with password_file(synthetic_password,os.environ["RUNNER_TEMP"]) as pwd:
                for args in (["--version"],["accounts","--ctid="+synthetic_id,"--pwd-file="+str(pwd)]):
                    row={"Arguments":["accounts","--ctid=[SYNTHETIC_CTID]","--pwd-file=[PRIVATE_TEMPORARY_FILE]"] if args[0]=="accounts" else args}
                    try:
                        result=subprocess.run(prefix+args,env={"PATH":os.defpath},stdin=subprocess.DEVNULL,
                            stdout=subprocess.PIPE,stderr=subprocess.PIPE,timeout=60,check=False)
                        row["ExitCode"]=result.returncode
                        for key,data in (("SyntheticStdout",result.stdout),("SyntheticStderr",result.stderr)):
                            safe=data.decode("utf-8",errors="replace").replace(synthetic_id,"[SYNTHETIC_CTID]").replace(synthetic_password,"[SYNTHETIC_PASSWORD]").replace(str(temporary),"[PRIVATE_TEMP]").replace(str(pwd),"[PRIVATE_PASSWORD_PATH]")
                            row[key]=safe[:16000]
                    except subprocess.TimeoutExpired:
                        row["TimedOut"]=True
                    native["Cases"].append(row)
            native["TemporaryPasswordRemoved"]=not pwd.exists()
        except Exception as error:
            native["FailureType"]=type(error).__name__
    native["TemporaryInstallationRemoved"]=not temporary.exists()
    (root/"diagnostic.json").write_text(json.dumps(report,indent=2)+"\n")
    print(json.dumps(report))
    conserve(report)
    if not all(r["ContainerAbsenceVerified"] and r["TemporaryPasswordRemoved"] for r in report["Cases"]):
        raise SystemExit(1)

if __name__=="__main__":
    main()
