"""Operational custody primitives and NEW transaction rehearsal, not a repeat
of the completed basic canary preflight. No real broker credentials or calls.

One append-only source-generation claim; one fresh-job intent readback; one
provider invocation (synthetic); bounded same-value persistence; independent
ready-pair and claim readback; cleanup. Real activation is deliberately absent.
"""
import argparse,hashlib,hmac,json,os,re,secrets,subprocess
from pathlib import Path
from .openapi_pair_transaction import Pair,PairFailure,WritebackProof,READY,IN_FLIGHT,stage_intent,execute_staged,readback_ready,need
from .owner_openapi_pair_preflight import api,installation_token,load_app_private_key,APP_KEY,REPO,ENV,SafeError
from cryptography.hazmat.primitives import serialization
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_oauth_claim_protection import require_claim_protection

PREFLIGHT_RUN=48085543135
PREFLIGHT_ARTIFACT=16180050648
PREFLIGHT_DIGEST="07a2c6e76b8e2a9fbbe982f1c095597421ac2cfe197157fbce14be72031be837"
PREFLIGHT_REV="97babb37bedcc3427676a22b4f48b59ece873254"
REHEARSAL="R3_CTRADER_OAUTH_PAIR_TRANSACTION_CANARY"
REAL="R3_CTRADER_OAUTH_PAIR_V1"
CLAIM_PREFIX="refs/tags/mxm-oauth-source-generation-"
HEX=re.compile(r"[0-9a-f]{40}")
GEN=re.compile(r"[A-Za-z0-9_-]{1,80}")

def verify_proof_file(path):
    d=json.loads(Path(path).read_bytes())
    expected=dict(Study="MXM_SYNTHETIC_PAIR_PREFLIGHT_V1",RunId=str(PREFLIGHT_RUN),Revision=PREFLIGHT_REV,
        Repository=REPO,Environment=ENV,SyntheticFirstWriteReadBack=True,SyntheticReplacementReadBack=True,
        FreshJobInjectionVerified=True,RepositoryExclusiveInstallationVerified=True,OfficialGitHubSecretWriteVerified=True,
        SyntheticCanaryRemoved=True,IndependentCleanupReadback=True,SameWriterRevalidated=True,
        RealPairWritten=False,RefreshConsumed=False,SourceRequests=0,Orders=0,CloudActivated=False)
    need(d==expected,"ORIGINAL_PREFLIGHT_RECEIPT_IDENTITY")
    return WritebackProof(ENV,True,True,True,True)

def recover_proof(path):
    need(os.environ.get("GITHUB_REPOSITORY")==REPO,"PROOF_REPO")
    verified_download(PREFLIGHT_ARTIFACT,PREFLIGHT_RUN,PREFLIGHT_DIGEST,path)
    verify_proof_file(path/"oauth-pair-preflight-receipt.json")
    print("ORIGINAL_PREFLIGHT_RECEIPT_VERIFIED_NO_REPEAT",flush=True)

def context():
    need(os.environ.get("GITHUB_REPOSITORY")==REPO and os.environ.get("GITHUB_REF")=="refs/heads/main"
         and os.environ.get("GITHUB_ACTOR_ID")=="322088485" and os.environ.get("GITHUB_RUN_ATTEMPT")=="1"
         and os.environ.get("GITHUB_EVENT_NAME")=="push","OPERATIONAL_PROTECTED_CONTEXT")
    sha=os.environ.get("GITHUB_SHA","");run=os.environ.get("GITHUB_RUN_ID","")
    need(HEX.fullmatch(sha) is not None and run.isdigit(),"OPERATIONAL_CONTEXT_IDENTITY")
    return run,sha

def claim_ref(generation):
    need(isinstance(generation,str) and GEN.fullmatch(generation) is not None,"CLAIM_GENERATION")
    return CLAIM_PREFIX+generation

def read_claim(generation,sha,token,request=api):
    require_claim_protection(token,request)
    ref=claim_ref(generation)
    try:row=request("/repos/"+REPO+"/git/ref/"+ref.removeprefix("refs/"),token)
    except SafeError as e:
        if str(e)=="GITHUB_API_HTTP_404":return False
        raise
    need(row.get("ref")==ref and row.get("object",{}).get("type")=="commit" and row["object"].get("sha")==sha,"CLAIM_IDENTITY_MISMATCH")
    return True

def claim_once(generation,sha,token,request=api):
    # Atomic create-only ref, never update/delete. A timeout is not acceptance,
    # including when the ref actually got created. Caller MUST NOT refresh.
    need(HEX.fullmatch(sha) is not None,"CLAIM_SHA")
    ref=claim_ref(generation)
    if read_claim(generation,sha,token,request):return False
    try:row=request("/repos/"+REPO+"/git/refs",token,"POST",{"ref":ref,"sha":sha})
    except SafeError as e:
        if str(e) in ("GITHUB_API_HTTP_409","GITHUB_API_HTTP_422"):return False
        raise
    need(row.get("ref")==ref and row.get("object",{}).get("sha")==sha,"CLAIM_CREATE_UNCONFIRMED")
    need(read_claim(generation,sha,token,request),"CLAIM_READBACK_UNCONFIRMED")
    return True

class PairStore:
    """Fixed names only; same reviewed App writer, no plaintext on disk."""
    def __init__(self,name,token):
        need(name in (REHEARSAL,REAL),"PAIR_STORE_NAME")
        self.name=name;self.token=token
        self.root="/repos/"+REPO+"/environments/"+ENV+"/secrets"
    def exists(self):
        try:meta=api(self.root+"/"+self.name,self.token)
        except SafeError as e:
            if str(e)=="GITHUB_API_HTTP_404":return False
            raise
        need(meta.get("name")==self.name and bool(meta.get("updated_at")),"PAIR_META_IDENTITY")
        return True
    def write(self,encoded):
        Pair.decode(encoded)
        env={k:os.environ[k] for k in ("PATH","HOME") if k in os.environ}
        env.update(GH_TOKEN=self.token,GH_PROMPT_DISABLED="1",GH_HOST="github.com",GH_NO_UPDATE_NOTIFIER="1")
        try:
            p=subprocess.run(["gh","secret","set",self.name,"--repo",REPO,"--env",ENV],
                input=encoded.encode("ascii"),env=env,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL,timeout=45)
        except Exception:raise PairFailure("PAIR_STORE_WRITE_TRANSPORT") from None
        need(p.returncode==0 and self.exists(),"PAIR_STORE_WRITE_UNCONFIRMED")
    def remove_rehearsal(self):
        need(self.name==REHEARSAL,"REAL_SECRET_DELETE_FORBIDDEN")
        api(self.root+"/"+self.name,self.token,"DELETE")
        need(not self.exists(),"REHEARSAL_CLEANUP_UNCONFIRMED")

def commitment(encoded,run,phase):
    # HMAC using the same normalized private key; no raw token digest or value
    # crosses jobs. Domain separation avoids using a JWT signing operation.
    key=load_app_private_key(os.environ.get(APP_KEY,"")).private_bytes(
        serialization.Encoding.DER,serialization.PrivateFormat.PKCS8,serialization.NoEncryption())
    domain=("MXM_PAIR_CUSTODY_HMAC_V1|"+run+"|"+phase+"|").encode()
    return hmac.new(hashlib.sha256(key).digest(),domain+encoded.encode("ascii"),hashlib.sha256).hexdigest()

def verify_commitment(encoded,run,phase):
    expected=os.environ.get("EXPECTED_COMMITMENT","")
    need(re.fullmatch(r"[0-9a-f]{64}",expected) is not None and hmac.compare_digest(commitment(encoded,run,phase),expected),"PAIR_EXACT_READBACK_UNCONFIRMED")

def emit_commitment(encoded,run,phase):
    with open(os.environ["GITHUB_OUTPUT"],"a") as out:out.write("commitment="+commitment(encoded,run,phase)+"\n")

def writer(fn):
    token=installation_token()
    try:return fn(PairStore(REHEARSAL,token))
    finally:api("/installation/token",token,"DELETE")

def stage(proof):
    run,sha=context()
    current=Pair("synthetic-"+run+"-old",READY,secrets.token_urlsafe(32),secrets.token_urlsafe(32))
    def save(store):
        need(not os.environ.get(REHEARSAL) and not store.exists(),"REHEARSAL_ALREADY_EXISTS_NO_OVERWRITE")
        return stage_intent(current,"synthetic-"+run+"-next",proof,store.write)
    p=writer(save)
    emit_commitment(p.encode(),run,"intent")
    print("TRANSACTION_INTENT_STAGED_NO_PROVIDER",flush=True)

def reserve():
    run,sha=context();token=os.environ.get("GH_TOKEN","");need(bool(token),"CLAIM_TOKEN")
    g="synthetic-"+run+"-old"
    need(claim_once(g,sha,token),"CLAIM_CREATE_FAILED")
    need(not claim_once(g,sha,token),"CLAIM_DUPLICATE_ACCEPTED")
    print("SOURCE_GENERATION_CLAIM_DURABLE_DUPLICATE_DENIED",flush=True)

def execute(proof):
    run,sha=context();raw=os.environ.get(REHEARSAL,"")
    verify_commitment(raw,run,"intent")
    p=Pair.decode(raw)
    need(p.generation=="synthetic-"+run+"-old" and p.next_generation=="synthetic-"+run+"-next" and p.state==IN_FLIGHT,"INTENT_IDENTITY")
    # Claim job succeeded before this first-attempt-only job. Verify the
    # durable ref again with read-only GITHUB_TOKEN. No contents write here.
    need(read_claim(p.generation,sha,os.environ.get("GH_TOKEN","")),"CLAIM_MISSING")
    calls=[];saved=[]
    def provider(old):
        need(old==p.refresh and not calls,"REHEARSAL_PROVIDER_REPEAT")
        calls.append(True)
        return secrets.token_urlsafe(32),secrets.token_urlsafe(32)
    def save(store):
        def persist(raw):
            store.write(raw);saved.append(raw)
        return execute_staged(p,p.next_generation,proof,lambda g:g==p.next_generation,provider,persist,same_value_write_attempts=3)
    receipt=writer(save)
    need(len(calls)==1 and len(saved)==1 and receipt["WriteAcknowledged"],"REHEARSAL_PROVIDER_COUNT")
    emit_commitment(saved[0],run,"ready")
    print("TRANSACTION_SYNTHETIC_PROVIDER_ONCE_PAIR_PERSISTED",flush=True)

def finish():
    run,sha=context();raw=os.environ.get(REHEARSAL,"")
    verify_commitment(raw,run,"ready")
    readback_ready(raw,"synthetic-"+run+"-next")
    need(read_claim("synthetic-"+run+"-old",sha,os.environ.get("GH_TOKEN","")),"CLAIM_READBACK_MISSING")
    writer(lambda store:store.remove_rehearsal())
    print("TRANSACTION_FRESH_JOB_READY_READBACK_AND_CLEANUP",flush=True)

def confirm():
    run,sha=context()
    need(not os.environ.get(REHEARSAL),"REHEARSAL_STILL_INJECTED")
    writer(lambda store:need(not store.exists(),"REHEARSAL_STILL_PRESENT"))
    need(read_claim("synthetic-"+run+"-old",sha,os.environ.get("GH_TOKEN","")),"CLAIM_READBACK_MISSING")
    receipt=dict(Study="MXM_OAUTH_OPERATIONAL_REHEARSAL_V1",Run=run,Revision=sha,OriginalPreflightRun=PREFLIGHT_RUN,
        DurableIntentFreshReadback=True,SourceGenerationClaimCreated=True,DuplicateClaimDenied=True,
        SyntheticProviderInvocations=1,ReadyPairFreshReadback=True,RehearsalRemoved=True,
        OriginalCredentialsModified=False,RealRefreshConsumed=False,SourceRequests=0,Orders=0,CloudActivated=False)
    Path("oauth-operational-rehearsal.json").write_text(json.dumps(receipt,sort_keys=True)+"\n")
    print("OPERATIONAL_REHEARSAL_COMPLETE_NO_REAL_REFRESH",flush=True)

def main():
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["proof","stage","reserve","execute","finish","confirm"]);a.add_argument("--proof",type=Path);v=a.parse_args()
    try:
        if v.stage=="proof":recover_proof(v.proof)
        elif v.stage in ("stage","execute"):globals()[v.stage](verify_proof_file(v.proof))
        else:globals()[v.stage]()
    except (PairFailure,SafeError) as e:
        # Only closed, constant internal error codes; no HTTP bodies or values.
        code=str(e)
        print("OAUTH_OPERATIONAL_STOP "+(code if re.fullmatch(r"[A-Z0-9_]+",code) else "DETAIL_WITHHELD"),flush=True)
        raise SystemExit(1)
    except Exception:
        print("OAUTH_OPERATIONAL_STOP_UNEXPECTED_DETAILS_WITHHELD",flush=True);raise SystemExit(1)
if __name__=="__main__":main()
