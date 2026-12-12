"""One registered research cancellation, before native economics starts; no general cancellation authority."""
import json,os,urllib.request
def need(value,reason):
    if not value:raise RuntimeError(reason)
from .merge_eur_scenarios import read
from pathlib import Path
def registration():
    p=read(Path("ops/annual-monetary-bid-fill-continuation-20261212.json"))
    need(p["SupersedesRun"]==48944960989 and p["SupersedesRevision"]=="c6be2d862430be3c18830220f2efb0a1cf3ac59c","SUPERSEDED_REGISTRATION")
    return p

def request(path,method="GET"):
    req=urllib.request.Request("https://api.github.com/repos/"+os.environ["GITHUB_REPOSITORY"]+path,
        headers={"Authorization":"Bearer "+os.environ["GH_TOKEN"],"Accept":"application/vnd.github+json"},method=method)
    with urllib.request.urlopen(req,timeout=60) as response:
        raw=response.read();return json.loads(raw) if raw else {}
def main():
    p=registration();run=p["SupersedesRun"]
    need(run==48944960989 and p["SupersedesRevision"]=="c6be2d862430be3c18830220f2efb0a1cf3ac59c" and
        os.environ["GITHUB_REPOSITORY"]=="mariancradulescu/mxm-quant-cloud" and
        os.environ["GITHUB_REF"]=="refs/heads/main" and os.environ["GITHUB_ACTOR"]=="mariancradulescu" and
        os.environ["GITHUB_ACTOR_ID"]=="322088485" and os.environ["GITHUB_RUN_ATTEMPT"]=="1","ANNUAL_SUPERSEDED_SCOPE")
    
    r=request("/actions/runs/"+str(run))
    need(r["head_sha"]==p["SupersedesRevision"] and r["event"]=="push" and r["head_branch"]=="main" and
        r["path"]==".github/workflows/owner-annual-monetary-continuation.yml" and r["run_attempt"]==1,
        "ANNUAL_SUPERSEDED_RUN_IDENTITY")
    if r["status"]=="completed":print("SUPERSEDED_RUN_ALREADY_COMPLETED",r["conclusion"])
    else:
        jobs=request("/actions/runs/"+str(run)+"/jobs?per_page=100")["jobs"]
        started=[s for j in jobs if j["name"]=="evaluate" for s in j["steps"]
            if s["name"]=="Consume common-book monetary authority without credentials or network" and
            s["status"] in ("in_progress","completed") and s.get("conclusion")!="skipped"]
        need(not started,"NATIVE_ECONOMICS_ALREADY_STARTED_DO_NOT_CANCEL_PARTIAL_LEDGER")
        request("/actions/runs/"+str(run)+"/cancel","POST")
        print("CANCELLED_REGISTERED_PREPARATION_BEFORE_NATIVE_ECONOMICS",run)

if __name__=="__main__":
    import sys
    if sys.argv[1:]==["--check"]:registration();print("STDLIB_ONLY_PREPARATION_CONTROL_PREFLIGHT")
    else:main()
