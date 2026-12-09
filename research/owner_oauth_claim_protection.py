"""Verify GitHub claim immutability; no cTrader/OAuth credential operation.

The live proof uses only a new synthetic tag and the job's GITHUB_TOKEN.
It neither reads environment secrets nor invokes a provider/refresh adapter.
"""
import argparse,json,os,re
from datetime import datetime
from pathlib import Path
from .openapi_pair_transaction import PairFailure,need
from .owner_openapi_pair_preflight import api,REPO,SafeError

RULESET_ID=29076890
RULESET_NAME="mxm-oauth-source-generation-immutable"
APPROVED_UPDATED_AT="2026-12-09T04:54:41.353+01:00"
CLAIM_PREFIX="refs/tags/mxm-oauth-source-generation-"
RULESET_PATH="/repos/"+REPO+"/rulesets/"+str(RULESET_ID)
MARKER=Path("ops/oauth-claim-contract-recovery-20261209.json")
WORKFLOW=".github/workflows/owner-oauth-claim-protection.yml"
EXPECTED_MARKER=dict(Purpose="GITHUB_CLAIM_PROTECTION_ONLY_NO_OAUTH",RulesetId=RULESET_ID,
    OriginalOperationalRun=48120966672,PriorFailedProofRun=48225956057)
SHA=re.compile(r"[0-9a-f]{40}")

def require_claim_protection(token,request=api):
    row=request(RULESET_PATH,token)
    need(isinstance(row,dict) and row.get("id")==RULESET_ID and row.get("name")==RULESET_NAME
        and row.get("target")=="tag" and row.get("source_type")=="Repository"
        and row.get("source")==REPO and row.get("enforcement")=="active","CLAIM_RULESET_IDENTITY_OR_ENFORCEMENT")
    need(row.get("conditions")=={"ref_name":{"include":[CLAIM_PREFIX+"*"],"exclude":[]}},"CLAIM_RULESET_TARGET")
    # GitHub hides bypass_actors unless the caller can WRITE the ruleset.
    # Do not broaden job permissions or interpret omission as an empty list.
    # Bind the complete administrator readback (empty bypass list) to the
    # server-owned revision timestamp; ANY later edit requires new review.
    try:revision=datetime.fromisoformat(row["updated_at"].replace("Z","+00:00"))
    except Exception:raise PairFailure("CLAIM_RULESET_REVISION_MISSING") from None
    need(revision==datetime.fromisoformat(APPROVED_UPDATED_AT),"CLAIM_RULESET_REVISION_CHANGED")
    if "bypass_actors" in row:need(row["bypass_actors"]==[],"CLAIM_RULESET_BYPASS")
    if "current_user_can_bypass" in row:need(row["current_user_can_bypass"]=="never","CLAIM_RULESET_CALLER_BYPASS")
    rules=row.get("rules")
    # No creation restriction: a legitimate first create must remain possible.
    # Extra unknown rules can also block creation, so accept only this contract.
    need(isinstance(rules,list) and len(rules)==3 and
        all(isinstance(r,dict) and set(r)=={"type"} for r in rules) and
        {r["type"] for r in rules}=={"update","deletion","non_fast_forward"},"CLAIM_RULESET_RULES")
    return row

def protected_context():
    need(os.environ.get("GITHUB_REPOSITORY")==REPO and os.environ.get("GITHUB_EVENT_NAME")=="push"
        and os.environ.get("GITHUB_REF")=="refs/heads/main" and os.environ.get("GITHUB_ACTOR_ID")=="322088485"
        and os.environ.get("GITHUB_RUN_ATTEMPT")=="1"
        and os.environ.get("GITHUB_WORKFLOW_REF")==REPO+"/"+WORKFLOW+"@refs/heads/main","CLAIM_PROOF_CONTEXT")
    need(json.loads(MARKER.read_bytes())==EXPECTED_MARKER,"CLAIM_PROOF_MARKER")
    run=os.environ.get("GITHUB_RUN_ID","");sha=os.environ.get("GITHUB_SHA","")
    before=os.environ.get("MXM_BEFORE_SHA","")
    need(re.fullmatch(r"[1-9][0-9]{0,19}",run) is not None and SHA.fullmatch(sha) is not None
        and SHA.fullmatch(before) is not None and before!=sha and before!="0"*40,"CLAIM_PROOF_REVISION")
    return run,sha,before

def prove_protection(run,sha,before,token,request=api):
    need(re.fullmatch(r"[1-9][0-9]{0,19}",run) is not None and SHA.fullmatch(sha) is not None
        and SHA.fullmatch(before) is not None and before!=sha and before!="0"*40,"CLAIM_PROOF_REVISION")
    require_claim_protection(token,request)
    ref=CLAIM_PREFIX+"synthetic-protection-"+run
    path="/repos/"+REPO+"/git/ref/"+ref.removeprefix("refs/")
    mutation="/repos/"+REPO+"/git/refs/"+ref.removeprefix("refs/")
    def unchanged():
        row=request(path,token)
        need(row.get("ref")==ref and row.get("object",{}).get("type")=="commit"
            and row["object"].get("sha")==sha,"CLAIM_PROOF_REF_CHANGED")
    try:request(path,token)
    except SafeError as error:
        need(str(error)=="GITHUB_API_HTTP_404","CLAIM_PROOF_PRIOR_UNKNOWN")
    else:raise PairFailure("CLAIM_PROOF_ALREADY_EXISTS_NO_REPEAT")
    created=request("/repos/"+REPO+"/git/refs",token,"POST",{"ref":ref,"sha":sha})
    need(created.get("ref")==ref and created.get("object",{}).get("sha")==sha,"CLAIM_PROOF_CREATE_UNCONFIRMED")
    unchanged()
    def denied(method,body=None):
        try:request(mutation,token,method,body)
        except SafeError as error:
            code=str(error)
            need(code in ("GITHUB_API_HTTP_403","GITHUB_API_HTTP_422"),"CLAIM_PROOF_DENIAL_UNPROVEN")
            unchanged()
            return code
        raise PairFailure("CLAIM_PROOF_"+method+"_UNEXPECTEDLY_ALLOWED")
    update=denied("PATCH",{"sha":before,"force":True})
    deletion=denied("DELETE")
    require_claim_protection(token,request)
    unchanged()
    policy=require_claim_protection(token,request)
    return dict(Study="MXM_GITHUB_CLAIM_PROTECTION_PROOF_V1",Run=run,Revision=sha,RulesetId=RULESET_ID,
        Reference=ref,InitialCreationAllowed=True,UpdateDenied=update,DeletionDenied=deletion,
        ReferenceUnchanged=True,ApprovedRuleRevisionBound=APPROVED_UPDATED_AT,
        BypassActorsVisible="bypass_actors" in policy,CallerBypassStatus=policy.get("current_user_can_bypass","NOT_RETURNED"),
        NoBypassInApprovedAdministrativeReadback=True,RealClaimsModified=False,EnvironmentSecretsRead=False,
        RealRefreshConsumed=False,SourceRequests=0,Orders=0,CloudActivated=False)

def main():
    parser=argparse.ArgumentParser();parser.add_argument("stage",choices=["prove"]);parser.parse_args()
    try:
        run,sha,before=protected_context();token=os.environ.get("GH_TOKEN","")
        need(bool(token),"CLAIM_PROOF_TOKEN_MISSING")
        receipt=prove_protection(run,sha,before,token)
        Path("oauth-claim-protection-proof.json").write_text(json.dumps(receipt,sort_keys=True)+"\n")
        print("GITHUB_CLAIM_PROTECTION_PROVEN_NO_OAUTH",flush=True)
    except (PairFailure,SafeError) as error:
        code=str(error)
        print("CLAIM_PROTECTION_STOP "+(code if re.fullmatch(r"[A-Z0-9_]+",code) else "DETAIL_WITHHELD"),flush=True)
        raise SystemExit(1)
    except Exception:
        print("CLAIM_PROTECTION_STOP_DETAILS_WITHHELD",flush=True);raise SystemExit(1)

if __name__=="__main__":main()
