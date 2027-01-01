"""OWNER primary_readonly OAuth refresh orchestration (DIRECTOR decision 2027-01-01).

ONE manual workflow_dispatch on main, first attempt, OWNER actor only. It wires the
existing reviewed building blocks and does not reimplement them:
  * research.openapi_pair_transaction  (intent IN_FLIGHT, staged execution, READY readback)
  * research.openapi_spotware_refresh  (official single POST /apps/token, never retried)
  * research.owner_openapi_operational_custody (claim tag, HMAC commitment, proof receipt)
  * research.owner_openapi_pair_preflight (GitHub App installation token, exact scope)
  * research.owner_readonly_auth (application auth + account list + bound account auth)

Stages (one per workflow job, fresh secret injection between jobs):
  preflight -> intent -> claim -> refresh -> readback -> readonly -> receipt

Hard properties:
  * exactly one provider POST per run; any rejected/uncertain outcome stops, no retry;
  * a durable IN_FLIGHT intent and a unique immutable source-generation claim exist
    BEFORE the provider call;
  * secret writes only to a strict allowlist, values only through stdin;
  * new values are masked (::add-mask::) before their first use;
  * read-only verification is limited to three allowlisted messages and SCOPE_VIEW;
  * public output is a closed set of status codes; no token, account id or body.
The other (temporary) VIEW lane is outside this module and is never touched.
"""
import argparse,hmac,json,os,re,sys,hashlib,subprocess
from dataclasses import dataclass
from pathlib import Path
from typing import Callable
from .openapi_pair_transaction import Pair,PairFailure,READY,IN_FLIGHT,stage_intent,readback_ready,need
from .openapi_spotware_refresh import execute_official_staged
from . import openapi_spotware_refresh as spotware
from .owner_openapi_pair_preflight import api,installation_token,REPO,ENV,APP_ID,APP_KEY,SafeError
from . import owner_openapi_operational_custody as custody

WORKFLOW=".github/workflows/owner-primary-token-refresh.yml"
OWNER_LOGIN="mariancradulescu"
OWNER_ID="322088485"
CLIENT_ID="R3_CTRADER_CLIENT_ID"
CLIENT_SECRET="R3_CTRADER_CLIENT_SECRET"
ACCESS="R3_CTRADER_ACCESS_TOKEN"
REFRESH="R3_CTRADER_REFRESH_TOKEN"
PAIR="R3_CTRADER_OAUTH_PAIR_V1"
WRITE_ALLOWLIST=frozenset({ACCESS,REFRESH,PAIR})
REQUIRED_SECRETS=(CLIENT_ID,CLIENT_SECRET,ACCESS,REFRESH,APP_KEY)
PROOF_FILE="oauth-pair-preflight-receipt.json"
STAMP=re.compile(r"^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2}):(\d{2})Z$")
READONLY_MESSAGES=frozenset({"ProtoOAApplicationAuthReq","ProtoOAGetAccountListByAccessTokenReq","ProtoOAAccountAuthReq"})
STUDY="MXM_PRIMARY_READONLY_TOKEN_REFRESH_V1"

STAGES=("preflight","intent","claim","refresh","readback","readonly")
PUBLIC_CODES=frozenset({
    "NOT_RUN","CONTEXT_REJECTED","FOREIGN_LANE_SECRET_INJECTED","UNEXPECTED_DETAILS_WITHHELD",
    "PREFLIGHT_OK","PREFLIGHT_SECRET_MISSING","PREFLIGHT_PROOF_UNAVAILABLE","PREFLIGHT_WRITER_UNAVAILABLE",
    "PREFLIGHT_TARGET_NOT_ALLOWLISTED","PREFLIGHT_CLAIM_PROTECTION_FAILED","PREFLIGHT_FAILED",
    "PRIOR_ROTATION_UNRESOLVED_OWNER_ACTION_REQUIRED","PAIR_LEGACY_DIVERGENCE_OWNER_ACTION_REQUIRED",
    "CLAIM_ALREADY_EXISTS_NO_REFRESH",
    "INTENT_STAGED","INTENT_WRITE_FAILED_NO_REFRESH",
    "CLAIM_CREATED","CLAIM_FAILED_NO_REFRESH",
    "REFRESH_OK_WRITTEN","REFRESH_PRECONDITION_FAILED_NO_REFRESH","REFRESH_REJECTED_OR_UNRESOLVED_NO_RETRY",
    "REFRESH_OK_WRITE_FAILED_OWNER_ACTION_REQUIRED","REFRESH_OK_PAIR_SAVED_LEGACY_WRITE_FAILED",
    "READBACK_READY","READBACK_MISMATCH",
    "READONLY_VERIFIED_SCOPE_VIEW","READONLY_SCOPE_NOT_VIEW","READONLY_MESSAGE_FORBIDDEN","READONLY_AUTH_FAILED"})
SUCCESS={"preflight":"PREFLIGHT_OK","intent":"INTENT_STAGED","claim":"CLAIM_CREATED","refresh":"REFRESH_OK_WRITTEN",
    "readback":"READBACK_READY","readonly":"READONLY_VERIFIED_SCOPE_VIEW"}
DEFAULT_FAILURE={"preflight":"PREFLIGHT_FAILED","intent":"INTENT_WRITE_FAILED_NO_REFRESH","claim":"CLAIM_FAILED_NO_REFRESH",
    "refresh":"REFRESH_PRECONDITION_FAILED_NO_REFRESH","readback":"READBACK_MISMATCH","readonly":"READONLY_AUTH_FAILED"}

class PublicStop(Exception):
    """Carries exactly one closed public code."""
    def __init__(self,code):
        if code not in PUBLIC_CODES:code="UNEXPECTED_DETAILS_WITHHELD"
        super().__init__(code);self.code=code

def stop(test,code):
    if not test:raise PublicStop(code)

def same(a,b):
    return isinstance(a,str) and isinstance(b,str) and hmac.compare_digest(a.encode(),b.encode())

# ---------------------------------------------------------------- context
def context():
    e=os.environ
    stop(e.get("GITHUB_REPOSITORY")==REPO,"CONTEXT_REJECTED")
    stop(e.get("GITHUB_EVENT_NAME")=="workflow_dispatch","CONTEXT_REJECTED")
    stop(e.get("GITHUB_REF")=="refs/heads/main","CONTEXT_REJECTED")
    stop(e.get("GITHUB_WORKFLOW_REF")==REPO+"/"+WORKFLOW+"@refs/heads/main","CONTEXT_REJECTED")
    stop(e.get("GITHUB_ACTOR")==OWNER_LOGIN and e.get("GITHUB_ACTOR_ID")==OWNER_ID,"CONTEXT_REJECTED")
    stop(e.get("GITHUB_TRIGGERING_ACTOR")==OWNER_LOGIN,"CONTEXT_REJECTED")
    stop(e.get("GITHUB_RUN_ATTEMPT")=="1","CONTEXT_REJECTED")
    run=e.get("GITHUB_RUN_ID","");sha=e.get("GITHUB_SHA","")
    stop(re.fullmatch(r"[1-9][0-9]{0,19}",run) is not None and custody.HEX.fullmatch(sha) is not None,"CONTEXT_REJECTED")
    # No other OAuth lane may be injected into any job of this workflow.
    stop(not any(k.startswith("R3_") and "MANUAL" in k.upper() for k in e),"FOREIGN_LANE_SECRET_INJECTED")
    return run,sha

def next_generation(run):
    return "primary-"+run

def source_generation_from_metadata(updated_at):
    m=STAMP.fullmatch(updated_at or "")
    need(m is not None,"SOURCE_GENERATION_METADATA")
    return "primary-src-"+"".join(m.groups()[:3])+"T"+"".join(m.groups()[3:])+"Z"

def require_target(name):
    stop(name in WRITE_ALLOWLIST,"PREFLIGHT_TARGET_NOT_ALLOWLISTED")
    return name

# ---------------------------------------------------------------- writer
class SecretWriter:
    """Same reviewed App writer mechanism as custody.PairStore (gh secret set via
    stdin, no plaintext on disk) but bound to the strict primary allowlist."""
    def __init__(self,token,request=api,runner=subprocess.run):
        self.token=token;self.request=request;self.runner=runner
        self.root="/repos/"+REPO+"/environments/"+ENV+"/secrets"
    def metadata(self,name):
        require_target(name)
        try:meta=self.request(self.root+"/"+name,self.token)
        except SafeError as e:
            if str(e)=="GITHUB_API_HTTP_404":return None
            raise
        need(isinstance(meta,dict) and meta.get("name")==name and bool(meta.get("updated_at")),"SECRET_META_IDENTITY")
        return meta
    def put(self,name,value):
        require_target(name)
        need(isinstance(value,str) and bool(value) and value==value.strip(),"SECRET_VALUE_SHAPE")
        env={k:os.environ[k] for k in ("PATH","HOME") if k in os.environ}
        env.update(GH_TOKEN=self.token,GH_PROMPT_DISABLED="1",GH_HOST="github.com",GH_NO_UPDATE_NOTIFIER="1")
        try:
            p=self.runner(["gh","secret","set",name,"--repo",REPO,"--env",ENV],
                input=value.encode("ascii"),env=env,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL,timeout=45)
        except Exception:raise PairFailure("SECRET_WRITE_TRANSPORT") from None
        need(p.returncode==0 and self.metadata(name) is not None,"SECRET_WRITE_UNCONFIRMED")
    def revoke(self):
        try:self.request("/installation/token",self.token,"DELETE")
        except Exception:pass

def write_secret(writer,name,value):
    require_target(name)
    writer.put(name,value)

# ---------------------------------------------------------------- deps
@dataclass
class Deps:
    api:Callable=api
    installation_token:Callable=installation_token
    writer_factory:Callable=SecretWriter
    recover_proof:Callable=custody.recover_proof
    connection_factory:Callable=None
    transport_factory:Callable=None
    out:Callable=print
    err:Callable=lambda s:print(s,file=sys.stderr,flush=True)

def real_deps():
    import http.client
    from .ctrader_transport import StdlibCTraderTransport
    return Deps(connection_factory=http.client.HTTPSConnection,transport_factory=lambda:StdlibCTraderTransport())

def mask(deps,value):
    # GitHub runner workflow command; the runner consumes it and never echoes it.
    if isinstance(value,str) and value:deps.out("::add-mask::"+value)

def output(key,value):
    need(re.fullmatch(r"[a-z_]{1,40}",key) is not None and re.fullmatch(r"[A-Za-z0-9_-]{1,128}",value) is not None,"OUTPUT_SHAPE")
    path=os.environ.get("GITHUB_OUTPUT","")
    need(bool(path),"OUTPUT_PATH")
    with open(path,"a") as f:f.write(key+"="+value+"\n")

def proof_from(path):
    return custody.verify_proof_file(Path(path)/PROOF_FILE)

def expected_source_generation():
    g=os.environ.get("MXM_SOURCE_GENERATION","")
    need(custody.GEN.fullmatch(g) is not None,"SOURCE_GENERATION_INPUT")
    return g

def current_pair(source_generation):
    """READY pair that the intent will protect. Existing pair slot must be READY
    and identical to the primary secrets; otherwise OWNER must resolve."""
    access=os.environ.get(ACCESS,"");refresh=os.environ.get(REFRESH,"")
    raw=os.environ.get(PAIR,"")
    if raw:
        p=Pair.decode(raw)
        stop(p.state==READY,"PRIOR_ROTATION_UNRESOLVED_OWNER_ACTION_REQUIRED")
        stop(same(p.access,access) and same(p.refresh,refresh),"PAIR_LEGACY_DIVERGENCE_OWNER_ACTION_REQUIRED")
        return p
    return Pair(source_generation,READY,access,refresh)

def session(deps):
    try:token=deps.installation_token()
    except Exception:raise PublicStop("PREFLIGHT_WRITER_UNAVAILABLE") from None
    return deps.writer_factory(token,deps.api)

# ---------------------------------------------------------------- stages
def preflight(deps,proof_dir):
    run,sha=context()
    present={n:bool(os.environ.get(n,"").strip()) for n in REQUIRED_SECRETS}
    present[APP_ID]=bool(os.environ.get(APP_ID,"").strip())
    stop(all(present.values()),"PREFLIGHT_SECRET_MISSING")
    try:deps.recover_proof(Path(proof_dir));proof_from(proof_dir).require()
    except Exception:raise PublicStop("PREFLIGHT_PROOF_UNAVAILABLE") from None
    token=os.environ.get("GH_TOKEN","")
    try:custody.require_claim_protection(token,deps.api)
    except Exception:raise PublicStop("PREFLIGHT_CLAIM_PROTECTION_FAILED") from None
    for name in sorted(WRITE_ALLOWLIST):require_target(name)
    w=session(deps)
    try:
        try:
            meta_access=w.metadata(ACCESS);meta_refresh=w.metadata(REFRESH)
        except Exception:raise PublicStop("PREFLIGHT_WRITER_UNAVAILABLE") from None
        stop(meta_access is not None and meta_refresh is not None,"PREFLIGHT_SECRET_MISSING")
        src=source_generation_from_metadata(meta_refresh.get("updated_at"))
    finally:w.revoke()
    p=current_pair(src)
    stop(not custody.read_claim(p.generation,sha,token,deps.api),"CLAIM_ALREADY_EXISTS_NO_REFRESH")
    output("source_generation",p.generation)
    return "PREFLIGHT_OK"

def intent(deps,proof_dir):
    run,sha=context()
    proof=proof_from(proof_dir)
    w=session(deps)
    try:
        # Re-derive the source generation from live metadata in this fresh job;
        # the preflight output is an expectation, never an authority.
        meta=w.metadata(REFRESH)
        stop(meta is not None,"INTENT_WRITE_FAILED_NO_REFRESH")
        p=current_pair(source_generation_from_metadata(meta.get("updated_at")))
        stop(p.generation==expected_source_generation(),"INTENT_WRITE_FAILED_NO_REFRESH")
        staged=stage_intent(p,next_generation(run),proof,lambda enc:write_secret(w,PAIR,enc))
    finally:w.revoke()
    output("intent_commitment",custody.commitment(staged.encode(),run,"intent"))
    return "INTENT_STAGED"

def claim(deps,proof_dir=None):
    run,sha=context()
    g=expected_source_generation()
    token=os.environ.get("GH_TOKEN","")
    # Atomic create-only immutable tag; an existing claim forbids any refresh.
    stop(custody.claim_once(g,sha,token,deps.api) is True,"CLAIM_ALREADY_EXISTS_NO_REFRESH")
    return "CLAIM_CREATED"

def verify_commitment(raw,run,phase,env_name):
    expected=os.environ.get(env_name,"")
    need(re.fullmatch(r"[0-9a-f]{64}",expected) is not None and hmac.compare_digest(custody.commitment(raw,run,phase),expected),"COMMITMENT_MISMATCH")

def refresh(deps,proof_dir):
    run,sha=context()
    proof=proof_from(proof_dir)
    raw=os.environ.get(PAIR,"")
    verify_commitment(raw,run,"intent","MXM_INTENT_COMMITMENT")
    p=Pair.decode(raw)
    stop(p.state==IN_FLIGHT and p.generation==expected_source_generation() and p.next_generation==next_generation(run),"REFRESH_PRECONDITION_FAILED_NO_REFRESH")
    stop(same(p.refresh,os.environ.get(REFRESH,"")),"REFRESH_PRECONDITION_FAILED_NO_REFRESH")
    token=os.environ.get("GH_TOKEN","")
    stop(custody.read_claim(p.generation,sha,token,deps.api),"REFRESH_PRECONDITION_FAILED_NO_REFRESH")
    client_id=os.environ.get(CLIENT_ID,"");client_secret=os.environ.get(CLIENT_SECRET,"")
    calls=[];masked=[];saved=[]
    def connection(*a,**k):
        # Belt and braces around the adapter's single-attempt contract.
        need(not calls,"PROVIDER_SECOND_CALL_FORBIDDEN")
        calls.append(True)
        return deps.connection_factory(*a,**k)
    w=session(deps)
    try:
        def write_pair(encoded):
            q=Pair.decode(encoded)
            if not masked:
                for v in (q.access,q.refresh,encoded):mask(deps,v)
                masked.append(True)
            write_secret(w,PAIR,encoded);saved.append(encoded)
        try:
            receipt=execute_official_staged(p,p.next_generation,proof,lambda g:g==p.next_generation,
                write_pair,client_id,client_secret,connection_factory=connection)
        except PairFailure as e:
            code=str(e)
            if code=="PAIR_WRITE_UNCONFIRMED_NO_PROVIDER_RETRY":raise PublicStop("REFRESH_OK_WRITE_FAILED_OWNER_ACTION_REQUIRED") from None
            if code=="PROVIDER_OUTCOME_UNRESOLVED_NO_RETRY":raise PublicStop("REFRESH_REJECTED_OR_UNRESOLVED_NO_RETRY") from None
            raise PublicStop("REFRESH_PRECONDITION_FAILED_NO_REFRESH") from None
        stop(len(calls)==1 and len(saved)==1 and receipt.get("WriteAcknowledged") is True,"REFRESH_OK_WRITE_FAILED_OWNER_ACTION_REQUIRED")
        q=Pair.decode(saved[0])
        try:
            write_secret(w,REFRESH,q.refresh)
            write_secret(w,ACCESS,q.access)
        except Exception:raise PublicStop("REFRESH_OK_PAIR_SAVED_LEGACY_WRITE_FAILED") from None
    finally:w.revoke()
    output("ready_commitment",custody.commitment(saved[0],run,"ready"))
    return "REFRESH_OK_WRITTEN"

def readback(deps,proof_dir=None):
    run,sha=context()
    raw=os.environ.get(PAIR,"")
    try:
        verify_commitment(raw,run,"ready","MXM_READY_COMMITMENT")
        q=readback_ready(raw,next_generation(run))
    except Exception:raise PublicStop("READBACK_MISMATCH") from None
    stop(same(q.access,os.environ.get(ACCESS,"")) and same(q.refresh,os.environ.get(REFRESH,"")),"READBACK_MISMATCH")
    return "READBACK_READY"

class ReadOnlyTransport:
    """Exactly three allowlisted read-only messages; SCOPE_VIEW required before
    the bound-account authentication may proceed."""
    def __init__(self,inner):
        self.inner=inner;self.sent=[]
    def request(self,q,**kw):
        from .guard import require_read_only_request
        from .ctrader_proto import OpenApiMessages_pb2 as m, OpenApiModelMessages_pb2 as e
        name=type(q).__name__
        stop(name in READONLY_MESSAGES,"READONLY_MESSAGE_FORBIDDEN")
        try:require_read_only_request(q)
        except Exception:raise PublicStop("READONLY_MESSAGE_FORBIDDEN") from None
        self.sent.append(name)
        r=self.inner.request(q,**kw)
        if name=="ProtoOAGetAccountListByAccessTokenReq" and isinstance(r,m.ProtoOAGetAccountListByAccessTokenRes):
            stop(r.HasField("permissionScope") and r.permissionScope==e.SCOPE_VIEW,"READONLY_SCOPE_NOT_VIEW")
        return r
    def close(self):
        c=getattr(self.inner,"close",None)
        if c:c()

def readonly(deps,proof_dir=None):
    run,sha=context()
    from .owner_readonly_auth import authenticate
    t=ReadOnlyTransport(deps.transport_factory())
    try:
        try:authenticate(t)
        except PublicStop:raise
        except Exception:raise PublicStop("READONLY_AUTH_FAILED") from None
        stop(t.sent==["ProtoOAApplicationAuthReq","ProtoOAGetAccountListByAccessTokenReq","ProtoOAAccountAuthReq"],"READONLY_AUTH_FAILED")
    finally:t.close()
    return "READONLY_VERIFIED_SCOPE_VIEW"

def run_stage(stage,deps,proof_dir=None):
    """Return a closed public code; never raises, never prints values."""
    need(stage in STAGES,"STAGE")
    try:code=globals()[stage](deps,proof_dir)
    except PublicStop as e:code=e.code
    except (PairFailure,SafeError):code=DEFAULT_FAILURE[stage]
    except Exception:code="UNEXPECTED_DETAILS_WITHHELD"
    if code not in PUBLIC_CODES:code="UNEXPECTED_DETAILS_WITHHELD"
    deps.out("MXM_PRIMARY_REFRESH "+stage.upper()+" "+code)
    return code

# ---------------------------------------------------------------- receipt
def build_receipt(codes,revision,run):
    need(custody.HEX.fullmatch(revision or "") is not None and re.fullmatch(r"[1-9][0-9]{0,19}",run or "") is not None,"RECEIPT_IDENTITY")
    clean={s:(codes.get(s) if codes.get(s) in PUBLIC_CODES else ("NOT_RUN" if not codes.get(s) else "UNEXPECTED_DETAILS_WITHHELD")) for s in STAGES}
    attempted=clean["refresh"] in ("REFRESH_OK_WRITTEN","REFRESH_REJECTED_OR_UNRESOLVED_NO_RETRY",
        "REFRESH_OK_WRITE_FAILED_OWNER_ACTION_REQUIRED","REFRESH_OK_PAIR_SAVED_LEGACY_WRITE_FAILED")
    ok=all(clean[s]==SUCCESS[s] for s in STAGES)
    return dict(Study=STUDY,Run=run,Revision=revision,Environment=ENV,Codes=clean,
        ProviderRefreshAttempted=attempted,ProviderRefreshCallsMax=1,Complete=ok,
        TradingMessages=0,TokenValuesPublished=False,AccountIdsPublished=False,OtherOAuthLaneTouched=False)

def write_receipt(directory,codes,revision,run):
    d=Path(directory);d.mkdir(parents=True,exist_ok=True)
    receipt=build_receipt(codes,revision,run)
    (d/"refresh-receipt.json").write_text(json.dumps(receipt,sort_keys=True,indent=1)+"\n")
    (d/"revision.txt").write_text(revision+"\n")
    lines=[hashlib.sha256((d/n).read_bytes()).hexdigest()+"  "+n for n in ("refresh-receipt.json","revision.txt")]
    (d/"SHA256SUMS").write_text("\n".join(lines)+"\n")
    return receipt

def main(argv=None):
    a=argparse.ArgumentParser()
    a.add_argument("stage",choices=STAGES+("receipt",))
    a.add_argument("--proof",default="proof")
    a.add_argument("--out",default="refresh-receipt")
    v=a.parse_args(argv)
    if v.stage=="receipt":
        codes={s:os.environ.get("MXM_CODE_"+s.upper(),"") for s in STAGES}
        try:r=write_receipt(v.out,codes,os.environ.get("GITHUB_SHA",""),os.environ.get("GITHUB_RUN_ID",""))
        except Exception:
            print("MXM_PRIMARY_REFRESH RECEIPT UNEXPECTED_DETAILS_WITHHELD",flush=True);raise SystemExit(1)
        print("MXM_PRIMARY_REFRESH RECEIPT "+("COMPLETE" if r["Complete"] else "INCOMPLETE"),flush=True)
        return
    deps=real_deps()
    code=run_stage(v.stage,deps,v.proof)
    try:output("code",code)
    except Exception:pass
    if code!=SUCCESS[v.stage]:raise SystemExit(1)

if __name__=="__main__":main()
