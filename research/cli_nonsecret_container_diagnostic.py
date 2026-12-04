"""Fixed official-image startup diagnostic: synthetic input, network none.
No environment is attached, no real secret is referenced, no cBot is loaded.
"""
import json
import os
from pathlib import Path
import subprocess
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
    report={"Schema":"MXM_CLI_SYNTHETIC_ONLINE_ERROR_BEHAVIOUR_V1","Image":IMAGE,
        "RealCredentialsUsed":False,"EnvironmentAttached":False,"Network":"default",
        "BrokerRequests":None,"CbotLoaded":False,"Orders":0,"CloudActivated":False,
        "Purpose":"One invalid synthetic principal; establish official CLI error shape, never test a real account"}
    synthetic_id="mxm-cli-synthetic-error-20261204@example.invalid"
    synthetic_password="MXM_SYNTHETIC_INVALID_PASSWORD"
    name="mxm-cli-synthetic-error-"+os.environ["GITHUB_RUN_ID"]
    uid,gid=os.getuid(),os.getgid()
    with password_file(synthetic_password,os.environ["RUNNER_TEMP"]) as pwd:
        command=["docker","run","--rm","--name",name,"--user",f"{uid}:{gid}","--read-only",
            "--cap-drop=ALL","--security-opt=no-new-privileges","--pids-limit=512",
            "--tmpfs=/tmp:rw,noexec,nosuid,size=1g",f"--tmpfs=/root:rw,nosuid,size=2g,uid={uid},gid={gid},mode=0700",
            "--mount",f"type=bind,src={pwd},dst=/auth/ctid.pwd,readonly",
            IMAGE,"accounts","-q","--ctid="+synthetic_id,"--pwd-file=/auth/ctid.pwd"]
        try:
            completed=subprocess.run(command,env={"PATH":os.defpath},stdin=subprocess.DEVNULL,
                stdout=subprocess.PIPE,stderr=subprocess.PIPE,timeout=60,check=False)
            report["ExitCode"]=completed.returncode
            for key,raw in (("SyntheticStdout",completed.stdout),("SyntheticStderr",completed.stderr)):
                report[key]=raw.decode("utf-8",errors="replace").replace(synthetic_id,"[SYNTHETIC_CTID]").replace(synthetic_password,"[SYNTHETIC_PASSWORD]")[:16000]
        except subprocess.TimeoutExpired as error:
            report["TimedOut"]=True
            for key,raw in (("SyntheticStdout",error.stdout),("SyntheticStderr",error.stderr)):
                report[key]=(raw or b"").decode("utf-8",errors="replace").replace(synthetic_id,"[SYNTHETIC_CTID]").replace(synthetic_password,"[SYNTHETIC_PASSWORD]")[:16000]
        finally:
            report["ContainerAbsenceVerified"]=remove_and_verify(name)
    report["TemporaryPasswordRemoved"]=not pwd.exists()
    (root/"diagnostic.json").write_text(json.dumps(report,indent=2)+"\n")
    print(json.dumps(report))
    conserve(report)
    if not report["ContainerAbsenceVerified"] or not report["TemporaryPasswordRemoved"]:
        raise SystemExit(1)

if __name__=="__main__":
    main()
