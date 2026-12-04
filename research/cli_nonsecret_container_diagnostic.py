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
    report={"Schema":"MXM_CLI_SYNTHETIC_SHELL_ROUTING_DIAGNOSTIC_V4","Image":IMAGE,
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
    for mode in ("documented-shell-accounts-explicit-password-file",):
        name="mxm-cli-startup-"+os.environ["GITHUB_RUN_ID"]+"-"+str(len(report["Cases"]))
        row={"Mode":mode,"ContainerAbsenceVerified":False}
        with password_file(synthetic_password,os.environ["RUNNER_TEMP"]) as pwd:
            command=docker_auth_command(pwd,name)
            command.insert(2,"--network=none")
            image_index=command.index(IMAGE)
            if command[image_index-4:image_index] != ["-e","CTID","-e","PWD-FILE"]:
                raise ValueError("UNEXPECTED_AUTH_COMMAND_PREFIX")
            command=command[:image_index-4]+[IMAGE,"accounts","-q","--ctid="+synthetic_id,
                "--pwd-file=/auth/ctid.pwd"]
            env={"PATH":os.defpath}
            row["CliArguments"]=["accounts","-q","--ctid=[SYNTHETIC_CTID]","--pwd-file=/auth/ctid.pwd"]
            try:
                result=subprocess.run(command,env=env,stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,
                    stderr=subprocess.PIPE,timeout=60,check=False)
                row["DockerProcessExitCode"]=result.returncode
                row["UsageRejected"]=b"Usage:" in result.stdout or b"Algo file is not specified" in result.stdout
                for key,data in (("SyntheticStdout",result.stdout),("SyntheticStderr",result.stderr)):
                    text=data.decode("utf-8",errors="replace").replace(synthetic_id,"[SYNTHETIC_CTID]").replace(synthetic_password,"[SYNTHETIC_PASSWORD]")
                    row[key]=text[:16000];row[key+"Truncated"]=len(text)>16000
            except subprocess.TimeoutExpired as error:
                row["TimedOut"]=True
                row["SyntheticPartialStdout"]=(error.stdout or b"").decode("utf-8",errors="replace").replace(synthetic_id,"[SYNTHETIC_CTID]").replace(synthetic_password,"[SYNTHETIC_PASSWORD]")[:16000]
            finally:
                row["ContainerAbsenceVerified"]=remove_and_verify(name)
        row["TemporaryPasswordRemoved"]=not pwd.exists()
        report["Cases"].append(row)
        (root/"diagnostic.json").write_text(json.dumps(report,indent=2)+"\n")
    print(json.dumps(report))
    conserve(report)
    if not all(r["ContainerAbsenceVerified"] and r["TemporaryPasswordRemoved"] for r in report["Cases"]):
        raise SystemExit(1)

if __name__=="__main__":
    main()
