"""Pair-only admission for existing official annual collector.

No refresh capability, no App key, no legacy fallback. The exact generation
must have a completed protected rotation and original account readback.
Existing collector modules remain byte-identical.
"""
import json,os,re
from pathlib import Path
from .openapi_pair_transaction import Pair,PairFailure,need
from .owner_openapi_pair_preflight import api,REPO,SafeError

PAIR_NAME="R3_CTRADER_OAUTH_PAIR_V1"
LEGACY_ACCESS="R3_CTRADER_ACCESS_TOKEN"
LEGACY_REFRESH="R3_CTRADER_REFRESH_TOKEN"
ROTATION_WORKFLOW=".github/workflows/owner-openapi-real-rotation.yml"
REQUIRED_JOBS={"verify","stage","reserve","rotate","readback","complete"}
GEN=re.compile(r"g-([1-9][0-9]{0,19})")
SHA=re.compile(r"[0-9a-f]{40}")

def ready_access(raw,expected,token,request=api):
    need(isinstance(expected,str) and GEN.fullmatch(expected) is not None,"PAIR_GENERATION_INVALID")
    p=Pair.decode(raw).require_ready()
    need(p.generation==expected,"PAIR_GENERATION_MISMATCH")
    run_id=int(GEN.fullmatch(expected).group(1))
    root="/repos/"+REPO+"/actions/runs/"+str(run_id)
    row=request(root,token)
    need(row.get("id")==run_id and row.get("path")==ROTATION_WORKFLOW and
        row.get("event")=="push" and row.get("head_branch")=="main" and
        row.get("head_repository",{}).get("full_name")==REPO and
        row.get("actor",{}).get("id")==322088485 and row.get("run_attempt")==1 and
        row.get("status")=="completed" and row.get("conclusion")=="success" and
        isinstance(row.get("head_sha"),str) and SHA.fullmatch(row["head_sha"]) is not None,
        "PAIR_ROTATION_COMPLETION_UNPROVEN")
    jobs=request(root+"/jobs?filter=latest&per_page=100",token)
    rows=jobs.get("jobs",[])
    need(jobs.get("total_count")==len(REQUIRED_JOBS)==len(rows) and {j.get("name") for j in rows}==REQUIRED_JOBS and
         all(j.get("status")=="completed" and j.get("conclusion")=="success" and j.get("run_id")==run_id and
            j.get("head_sha")==row["head_sha"] for j in rows),"PAIR_FRESH_READBACK_OR_ACCOUNT_PROOF_UNPROVEN")
    return p.access

def install_pair_access(env,expected,request=api):
    # Reject even if a legacy value is available. The only post-migration
    # access route is the independently verified generation.
    need(not env.get(LEGACY_ACCESS) and not env.get(LEGACY_REFRESH),"LEGACY_OAUTH_INPUT_FORBIDDEN")
    need(not env.get("R3_GITHUB_OAUTH_WRITER_PRIVATE_KEY") and not env.get("R3_GITHUB_OAUTH_WRITER_APP_ID"),"COLLECTOR_WRITER_CREDENTIAL_FORBIDDEN")
    raw=env.get(PAIR_NAME,"");token=env.get("GH_TOKEN","")
    need(bool(raw) and bool(token),"PAIR_OR_COMPLETION_EVIDENCE_MISSING")
    access=ready_access(raw,expected,token,request)
    # Pass only access to the existing in-process collector, never the
    # refresh or App credential. No persistence to GITHUB_ENV or disk.
    env.pop(PAIR_NAME,None);env.pop("GH_TOKEN",None)
    env[LEGACY_ACCESS]=access

def capture(expected):
    need(os.environ.get("GITHUB_REPOSITORY")==REPO and os.environ.get("GITHUB_EVENT_NAME")=="push" and
         os.environ.get("GITHUB_REF")=="refs/heads/main" and os.environ.get("GITHUB_ACTOR_ID")=="322088485" and
         os.environ.get("GITHUB_RUN_ATTEMPT")=="1","PAIR_COLLECTION_CONTEXT")
    install_pair_access(os.environ,expected)
    try:
        # Exact already-registered M15/tick partitions, same source and custody.
        from .owner_annual_auth_cause_recovery import capture as collect
        collect(require_view=True)
    finally:os.environ.pop(LEGACY_ACCESS,None)

if __name__=="__main__":
    try:
        capture(os.environ.get("EXPECTED_PAIR_GENERATION",""))
    except (PairFailure,SafeError) as e:
        s=str(e);print("PAIR_COLLECTION_STOP "+(s if re.fullmatch(r"[A-Z0-9_]+",s) else "DETAIL_WITHHELD"),flush=True);raise SystemExit(1)
    except Exception:
        print("PAIR_COLLECTION_STOP_DETAILS_WITHHELD",flush=True);raise SystemExit(1)
