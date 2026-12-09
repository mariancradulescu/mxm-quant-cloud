"""Exact command and trigger closure for three credential-free PR jobs only."""
import hashlib,json,re,subprocess,sys,time
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
MANIFEST=ROOT/"research/shared-economic-pr-v3.json"
WF=ROOT/".github/workflows/owner-shared-economic-pr-v3.yml"
EXTRA={".github/workflows/owner-shared-economic-pr-v3.yml","research/shared_economic_pr_v3.py","research/shared-economic-pr-v3.json"}
def git(*args):
    return subprocess.check_output(["git",*args],cwd=ROOT,text=True)
def main():
    m=json.loads(MANIFEST.read_text())
    assert m["Base"]=="d735ccda7db9da0d5475cddfa06ade57ded0c471" and m["Study"]=="OWNER_SHARED_ECONOMIC_PR_V3"
    globs=set(EXTRA);original=[]
    for row in m["Workflows"]:
        p=row["Path"];old=git("show",m["Base"]+":"+p)
        data=old.encode()
        assert hashlib.sha1(("blob "+str(len(data))).encode()+bytes([0])+data).hexdigest()==row["OriginalBlob"]
        trigger=re.search(r"^  pull_request:\n    paths: \[([^\n]+)\]\n",old,re.M)
        assert trigger and re.findall(r"'([^']+)'",trigger[1])==row["Paths"]
        assert (ROOT/p).read_text()==old[:trigger.start()]+old[trigger.end():],"PUSH_OR_JOB_CHANGED:"+p
        tech=re.split(r"\n  [a-zA-Z_][\w-]*:\n",old.split("\n  technical:\n")[1])[0]
        cs=[line[13:] for line in tech.splitlines() if line.startswith("      - run: ")]
        assert cs==row["Commands"] and "secrets." not in tech and "upload-artifact" not in tech
        original.extend(cs);globs.update(row["Paths"])
    assert set(re.findall(r"^      - '([^']+)'$",WF.read_text(),re.M))==globs
    unique=list(dict.fromkeys(original))
    assert len(original)==m["OriginalInvocations"] and len(unique)==m["DistinctInvocations"]
    # Preserve complete coverage on every selected PR; no source or broker requests.
    receipt={"Source":git("rev-parse","HEAD").strip(),"Study":m["Study"],"OriginalInvocations":len(original),"DistinctInvocations":len(unique),
        "OriginalWorkflowTriggersPreservedByUnion":True,"OriginalResearchPushJobsUnchanged":True,"RequiredFoundationUnchanged":True,
        "Checks":[],"Orders":0,"CloudActivated":False}
    out=ROOT/"shared-economic-pr-v3-receipt.json"
    for cmd in unique:
        t=time.monotonic();result=subprocess.run(cmd.split(),cwd=ROOT,check=False)
        receipt["Checks"].append({"Command":cmd,"Seconds":time.monotonic()-t,"ExitCode":result.returncode})
        out.write_text(json.dumps(receipt,indent=2)+"\n")
        result.check_returncode()
    print("SHARED_ECONOMIC_PR_V3",len(original),len(unique),flush=True)
if __name__=="__main__":main()
