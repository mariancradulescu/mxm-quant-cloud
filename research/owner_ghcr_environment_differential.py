"""Read-only differential environment access check. No secret, package or administration mutation."""
import json,os,urllib.request,urllib.error
from pathlib import Path
REPO="mariancradulescu/mxm-quant-cloud"
BASE="https://api.github.com/repos/"+REPO
TARGET="mxm-ghcr-synthetic-bootstrap-v1"
CONTROL="mxm-r3-custody-v1"
def read(path,token):
    h={"Accept":"application/vnd.github+json","X-GitHub-Api-Version":"2022-11-28","User-Agent":"MXM-owner-environment-readback"}
    if token:h["Authorization"]="Bearer "+token
    try:
        with urllib.request.urlopen(urllib.request.Request(BASE+path,headers=h),timeout=30) as r:
            return r.status,json.load(r)
    except urllib.error.HTTPError as e:return e.code,None
    except (OSError,ValueError):return None,None
def probe(token):
    c,control=read("/environments/"+CONTROL,token)
    t,target=read("/environments/"+TARGET,token)
    names=[];count=None;complete=False;ls=None
    for page in range(1,21):
        ls,data=read(f"/environments?per_page=100&page={page}",token)
        if ls!=200 or not isinstance(data,dict):break
        n=data.get("total_count");items=data.get("environments")
        if type(n) is not int or not isinstance(items,list) or count is not None and count!=n:break
        count=n
        if any(not isinstance(x.get("name"),str) for x in items):break
        names.extend(x["name"] for x in items)
        if len(names)>=count:
            complete=len(names)==count==len(set(names));break
        if len(items)<100:break
    policy_status=None;exact=False
    if t==200 and isinstance(target,dict) and target.get("name")==TARGET:
        policy_status,data=read("/environments/"+TARGET+"/deployment-branch-policies?per_page=100",token)
        branch=target.get("deployment_branch_policy") or {}
        if policy_status==200 and isinstance(data,dict):
            policies=data.get("branch_policies") or []
            exact=branch.get("custom_branch_policies") is True and branch.get("protected_branches") is False and data.get("total_count")==1 and len(policies)==1 and policies[0].get("name")=="main" and policies[0].get("type")=="branch"
    return dict(ControlStatus=c,ControlIdentityConfirmed=c==200 and isinstance(control,dict) and control.get("name")==CONTROL,
        TargetStatus=t,TargetIdentityConfirmed=t==200 and isinstance(target,dict) and target.get("name")==TARGET,
        ListStatus=ls,ListComplete=complete,ControlListed=CONTROL in names if complete else None,
        TargetListed=TARGET in names if complete else None,PolicyStatus=policy_status,ExactMainOnly=exact)
def main():
    if os.environ.get("GITHUB_REPOSITORY")!=REPO or os.environ.get("GITHUB_REF")!="refs/heads/main":raise RuntimeError("OWNER_SCOPE")
    auth=probe(os.environ["GH_TOKEN"]);public=probe(None)
    absent=any(x["ListComplete"] and x["ControlListed"] and x["ControlIdentityConfirmed"] and x["TargetListed"] is False and x["TargetStatus"]==404 for x in (auth,public))
    exists=any(x["TargetIdentityConfirmed"] or x["TargetListed"] is True for x in (auth,public))
    result=dict(Authenticated=auth,Anonymous=public,TargetExistence="CONFIRMED_PRESENT" if exists else
        "ABSENT_FROM_COMPLETE_ACCESSIBLE_LIST" if absent else "UNRESOLVED",
        CredentialRequested=False,EnvironmentModified=False,PackagePublished=False,AuthenticMigrationAuthorized=False)
    path=Path(os.environ["RUNNER_TEMP"])/"ghcr-differential";path.mkdir()
    (path/"summary.json").write_text(json.dumps(result,sort_keys=True,indent=2)+"\n")
    print(json.dumps(result,sort_keys=True))
if __name__=="__main__":main()
