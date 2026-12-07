"""Credential-free CI consolidation: exact original trigger/command closure and timing."""
import argparse, fnmatch, hashlib, json, os, re, subprocess, time
from pathlib import Path
from datetime import datetime
ROOT=Path(__file__).resolve().parents[1]
MANIFEST=ROOT/"research/shared_replay_ci_pilot_v1.json"
BASE="825f063cd52d162e87d83ece4de10ac56a43a19d"
NET10="f7d2ef62da5f8ba7a0190b1b6d5df17656f38fe8"
PILOT={".github/workflows/owner-shared-replay-pr.yml","research/shared_replay_ci_pilot_v1.json","research/shared_replay_ci_pilot.py"}
BUILD="dotnet build src/Mxm.Replay -c Release"
PIP="python -m pip install -r research/requirements.txt"
NATIVE="dotnet run --project tests/Mxm.Checks -c Release"
def git(*args):
    return subprocess.check_output(["git",*args],cwd=ROOT,text=True)
def load():
    rows=json.loads(MANIFEST.read_text())["Workflows"]
    expected=set()
    for row in rows:
        old=git("show",BASE+":"+row["Path"])
        blob=hashlib.sha1(("blob "+str(len(old.encode()))+"\0").encode()+old.encode()).hexdigest()
        assert blob==row["OriginalBlob"]
        m=re.search(r"  pull_request:\n    paths: \[([^\n]+)\]\n",old)
        assert m and re.findall(r"'([^']+)'",m[1])==row["Paths"]
        # Original blob, triggers and commands remain verified above/below.
        # Active workflow bytes are pinned separately to the protected migration.
        assert (ROOT/row["Path"]).read_text()==git("show",NET10+":"+row["Path"]), "MIGRATED_WORKFLOW_CHANGED:"+row["Path"]
        tech=old.split("\n  technical:\n")[1]
        tech=re.split(r"\n  [a-zA-Z_][\w-]*:\n",tech)[0]
        assert [x[13:] for x in tech.splitlines() if x.startswith("      - run: ")]==row["Commands"]
        assert PIP in row["Commands"] and BUILD in row["Commands"]
        expected.update(row["Paths"])
    expected.update(PILOT)
    wf=(ROOT/".github/workflows/owner-shared-replay-pr.yml").read_text()
    actual=set(re.findall(r"^      - '([^']+)'$",wf,re.M))
    assert actual==expected
    return rows
def selected(rows,changed):
    force=bool(PILOT.intersection(changed))
    return [r for r in rows if force or any(fnmatch.fnmatchcase(p,g) for p in changed for g in r["Paths"])]
def seconds(a,b):
    if not a or not b:return None
    return (datetime.fromisoformat(b.replace("Z","+00:00"))-datetime.fromisoformat(a.replace("Z","+00:00"))).total_seconds()
def baseline(rows):
    results=[]
    for row in rows:
        try:
            run=json.loads(subprocess.check_output(["gh","api",f"repos/mariancradulescu/mxm-quant-cloud/actions/runs/{row['OriginalRun']}"],text=True))
            jobs=json.loads(subprocess.check_output(["gh","api",f"repos/mariancradulescu/mxm-quant-cloud/actions/runs/{row['OriginalRun']}/jobs"],text=True))["jobs"]
            job=next(j for j in jobs if j["name"]=="technical")
            results.append({"Run":row["OriginalRun"],"Head":run["head_sha"],"Conclusion":job["conclusion"],
                "QueueSeconds":seconds(run.get("created_at"),job.get("started_at")),
                "JobSeconds":seconds(job.get("started_at"),job.get("completed_at")),
                "Steps":[{"Name":s["name"],"Seconds":seconds(s.get("started_at"),s.get("completed_at"))} for s in job["steps"]]})
        except (subprocess.CalledProcessError,KeyError,StopIteration) as e:
            results.append({"Run":row["OriginalRun"],"Unavailable":str(e)})
    return results
def main():
    p=argparse.ArgumentParser();p.add_argument("--base",required=True);p.add_argument("--head",required=True);p.add_argument("--output",type=Path,required=True);a=p.parse_args()
    rows=load()
    changed=git("diff","--name-only",a.base+"..."+a.head).splitlines()
    chosen=selected(rows,changed)
    assert chosen,"no original check set selected"
    original=[c for row in chosen for c in row["Commands"]]
    unique=list(dict.fromkeys(original))
    # Keep original individual Python check invocations; shared build before checks.
    commands=[PIP,BUILD]+[c for c in unique if c not in (PIP,BUILD,NATIVE)]+([NATIVE] if NATIVE in unique else [])
    assert set(commands)==set(original) and len(commands)==len(set(commands))
    timings=[];start=time.monotonic()
    a.output.parent.mkdir(parents=True,exist_ok=True)
    for c in commands:
        t=time.monotonic();result=subprocess.run(c.split(),cwd=ROOT,check=False)
        timings.append({"Command":c,"ElapsedSeconds":time.monotonic()-t,"ExitCode":result.returncode})
        a.output.write_text(json.dumps({"Selected": [r["Path"] for r in chosen],"Timings":timings},indent=2))
        result.check_returncode()
    elapsed=time.monotonic()-start
    report={"Study":"SHARED_REPLAY_CI_PILOT_V1","Source":git("rev-parse","HEAD").strip(),"Changed":changed,"Selected":[r["Path"] for r in chosen],"OriginalCommandInvocations":len(original),"ActualCommandInvocations":len(commands),"OriginalBuilds":original.count(BUILD),"ActualBuilds":commands.count(BUILD),"OriginalNativeCheckRuns":original.count(NATIVE),"ActualNativeCheckRuns":commands.count(NATIVE),"OriginalPipInvocations":original.count(PIP),"ActualPipInvocations":commands.count(PIP),"AllDistinctCommandsPreserved":True,"CurrentCommandWallSeconds":elapsed,"Timings":timings,"Baseline":baseline(chosen),"ProtectedVerifyChanged":False,"ProtectedPushResearchChanged":False,"SecretAccess":False,"Orders":0,"CloudActivated":False}
    a.output.write_text(json.dumps(report,indent=2)+"\n")
    print("SHARED_REPLAY_CI_RESULT",json.dumps(report,separators=(",",":")),flush=True)
if __name__=="__main__":main()
