"""Prove atomic *synthetic* pair persistence in the existing protected environment.
No cTrader requests, no real OAuth tokens, no refresh, no production secret writes.
GitHub App installation access is narrowed to the exact repository and Environments write.
All API bodies, credentials and subprocess diagnostics stay out of public logs.
"""
import argparse,base64,hashlib,json,os,re,secrets,subprocess,time
import urllib.request,urllib.error
from pathlib import Path
from cryptography.hazmat.primitives import hashes,serialization
from cryptography.hazmat.primitives.asymmetric import padding,rsa
REPO="mariancradulescu/mxm-quant-cloud"
REPO_ID=1442793955
ENV="mxm-r3-pepperstone-v1"
CANARY="R3_CTRADER_OAUTH_PAIR_CANARY"
APP_ID="R3_GITHUB_OAUTH_WRITER_APP_ID"
APP_KEY="R3_GITHUB_OAUTH_WRITER_PRIVATE_KEY"
SCHEMA="MXM_SYNTHETIC_PAIR_PREFLIGHT_V1"
API="https://api.github.com"
class SafeError(Exception):pass
def need(test,code):
    if not test:raise SafeError(code)
def encode(data):return base64.urlsafe_b64encode(data).rstrip(b"=").decode("ascii")
def canonical(obj):return json.dumps(obj,sort_keys=True,separators=(",",":")).encode()
def digest(s):return hashlib.sha256(s.encode("ascii")).hexdigest()
def new_pair(run,phase):
    need(run.isdigit() and phase in (1,2),"CANARY_IDENTITY")
    return encode(canonical(dict(schema=SCHEMA,run=run,phase=phase,access=secrets.token_urlsafe(32),refresh=secrets.token_urlsafe(32))))
def validate_pair(value,run,phase):
    need(bool(value) and len(value)<=4096 and re.fullmatch(r"[A-Za-z0-9_-]+",value) is not None,"CANARY_ENCODING")
    try:d=json.loads(base64.urlsafe_b64decode(value+"="*((-len(value))%4)))
    except Exception:raise SafeError("CANARY_PARSE") from None
    need(set(d)=={"schema","run","phase","access","refresh"} and d["schema"]==SCHEMA and d["run"]==run and d["phase"]==phase
        and all(isinstance(d[k],str) and re.fullmatch(r"[A-Za-z0-9_-]{43}",d[k]) for k in ("access","refresh")) and d["access"]!=d["refresh"],"CANARY_PAIR_BINDING")
    return d
def verify_canary(value,run,phase,expected):
    validate_pair(value,run,phase)
    need(re.fullmatch(r"[0-9a-f]{64}",expected) is not None and secrets.compare_digest(digest(value),expected),"CANARY_READBACK_MISMATCH")
def jwt(app_id,pem):
    need(app_id.isdigit() and bool(pem),"GITHUB_APP_CREDENTIAL_NOT_INJECTED")
    try:key=serialization.load_pem_private_key(pem.encode(),password=None)
    except Exception:raise SafeError("GITHUB_APP_PRIVATE_KEY_INVALID") from None
    need(isinstance(key,rsa.RSAPrivateKey) and key.key_size>=2048,"GITHUB_APP_RSA_KEY")
    now=int(time.time())
    unsigned=encode(canonical(dict(alg="RS256",typ="JWT")))+"."+encode(canonical(dict(iat=now-60,exp=now+480,iss=app_id)))
    return unsigned+"."+encode(key.sign(unsigned.encode(),padding.PKCS1v15(),hashes.SHA256()))
class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self,*args,**kwargs):raise SafeError("GITHUB_UNEXPECTED_REDIRECT")
def api(path,token,method="GET",body=None):
    need(path.startswith("/") and not path.startswith("//"),"GITHUB_PATH")
    q=urllib.request.Request(API+path,method=method,data=canonical(body) if body is not None else None,
        headers={"Authorization":"Bearer "+token,"Accept":"application/vnd.github+json","X-GitHub-Api-Version":"2022-11-28","Content-Type":"application/json","User-Agent":"MXM-OAuth-Pair-Preflight"})
    try:
        with urllib.request.build_opener(NoRedirect()).open(q,timeout=20) as response:return json.loads(response.read(2*1024*1024))
    except urllib.error.HTTPError as e:raise SafeError("GITHUB_API_HTTP_"+str(e.code)) from None
    except Exception:raise SafeError("GITHUB_API_TRANSPORT_OR_FORMAT") from None
def permissions_exact(p):
    return p.get("environments")=="write" and p.get("metadata")=="read" and set(p)<={"environments","metadata"}
def installation_token(request=api):
    app_id=os.environ.get(APP_ID,"");pem=os.environ.get(APP_KEY,"")
    assertion=jwt(app_id,pem)
    app=request("/app",assertion)
    need(str(app.get("id"))==app_id and app.get("owner",{}).get("login")=="mariancradulescu" and app.get("public") is False
        and permissions_exact(app.get("permissions",{})),"GITHUB_APP_OWNER_VISIBILITY_OR_PERMISSIONS")
    inst=request("/repos/"+REPO+"/installation",assertion)
    need(inst.get("app_id")==int(app_id) and inst.get("account",{}).get("login")=="mariancradulescu"
        and inst.get("repository_selection")=="selected" and not inst.get("suspended_at") and permissions_exact(inst.get("permissions",{})),"GITHUB_APP_INSTALLATION_SCOPE")
    # Also verify the actual installed roster, not just the narrowed token.
    # An installation on multiple repositories is forbidden in this project.
    result=request("/app/installations/"+str(int(inst["id"]))+"/access_tokens",assertion,"POST",
        {"permissions":{"environments":"write","metadata":"read"}})
    token=result.get("token","")
    need(isinstance(token,str) and bool(token) and permissions_exact(result.get("permissions",{})),"GITHUB_INSTALLATION_TOKEN_SCOPE")
    roster=request("/installation/repositories?per_page=100",token)
    need(roster.get("total_count")==1 and len(roster.get("repositories",[]))==1 and
        roster["repositories"][0].get("id")==REPO_ID and roster["repositories"][0].get("full_name")==REPO,"GITHUB_INSTALLATION_NOT_EXCLUSIVE")
    # Explicit repository-scoped token for the only write operation.
    narrow=request("/app/installations/"+str(int(inst["id"]))+"/access_tokens",assertion,"POST",
        {"repository_ids":[REPO_ID],"permissions":{"environments":"write","metadata":"read"}})
    need(bool(narrow.get("token")) and permissions_exact(narrow.get("permissions",{})),"GITHUB_NARROW_TOKEN_SCOPE")
    return narrow["token"]
def write_canary(value,token):
    # Fixed environment and fixed synthetic name, with stdin only.
    env={k:os.environ[k] for k in ("PATH","HOME") if k in os.environ}
    env.update(GH_TOKEN=token,GH_PROMPT_DISABLED="1",GH_HOST="github.com",GH_NO_UPDATE_NOTIFIER="1")
    try:
        proc=subprocess.run(["gh","secret","set",CANARY,"--repo",REPO,"--env",ENV],
            input=value.encode("ascii"),env=env,stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL,timeout=45)
    except Exception:raise SafeError("GITHUB_CANARY_WRITE_TRANSPORT") from None
    need(proc.returncode==0,"GITHUB_CANARY_WRITE_REJECTED")
    meta=api("/repos/"+REPO+"/environments/"+ENV+"/secrets/"+CANARY,token)
    need(meta.get("name")==CANARY and bool(meta.get("updated_at")),"GITHUB_CANARY_METADATA_UNCONFIRMED")
def context():
    need(os.environ.get("GITHUB_REPOSITORY")==REPO and os.environ.get("GITHUB_REF")=="refs/heads/main" and
        os.environ.get("GITHUB_EVENT_NAME")=="workflow_dispatch" and os.environ.get("GITHUB_ACTOR")=="mariancradulescu" and
        os.environ.get("GITHUB_RUN_ATTEMPT")=="1","OWNER_PROTECTED_CONTEXT")
    run=os.environ.get("GITHUB_RUN_ID","");need(run.isdigit(),"RUN_ID");return run
def write_phase(phase):
    run=context()
    if phase==2:verify_canary(os.environ.get(CANARY,""),run,1,os.environ.get("EXPECTED_DIGEST",""))
    value=new_pair(run,phase);validate_pair(value,run,phase)
    token=installation_token()
    write_canary(value,token)
    # This digest is strictly for the synthetic value, never a real credential.
    with open(os.environ["GITHUB_OUTPUT"],"a") as out:out.write("digest="+digest(value)+"\n")
    print("SYNTHETIC_PAIR_WRITE_AND_METADATA_VERIFIED_PHASE_"+str(phase),flush=True)
def readback():
    run=context();verify_canary(os.environ.get(CANARY,""),run,2,os.environ.get("EXPECTED_DIGEST",""))
    result=dict(Study=SCHEMA,RunId=run,Revision=os.environ["GITHUB_SHA"],Repository=REPO,Environment=ENV,
        SyntheticFirstWriteReadBack=True,SyntheticReplacementReadBack=True,FreshJobInjectionVerified=True,
        RepositoryExclusiveInstallationVerified=True,OfficialGitHubSecretWriteVerified=True,
        RealPairWritten=False,RefreshConsumed=False,SourceRequests=0,Orders=0,CloudActivated=False)
    Path("oauth-pair-preflight-receipt.json").write_bytes(canonical(result)+b"\n")
    print("SYNTHETIC_PAIR_DURABLE_WRITEBACK_VERIFIED",flush=True)
def check():
    a=new_pair("1",1);b=new_pair("1",2)
    verify_canary(a,"1",1,digest(a));verify_canary(b,"1",2,digest(b))
    for value,run,phase,h in ((a,"1",2,digest(a)),(a,"2",1,digest(a)),(b,"1",2,digest(a)),("", "1",1,digest(a))):
        try:verify_canary(value,run,phase,h)
        except SafeError:continue
        raise SafeError("CANARY_NEGATIVE_TEST")
    need(permissions_exact({"environments":"write","metadata":"read"}) and not permissions_exact({"environments":"write","metadata":"read","contents":"write"}),"PERMISSION_NEGATIVE_TEST")
    print("PAIR_PREFLIGHT_SYNTHETIC_CHECKS_VERIFIED",flush=True)
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("stage",choices=["check","write1","write2","readback"]);a=p.parse_args()
    try:
        if a.stage=="check":check()
        elif a.stage=="readback":readback()
        else:write_phase(int(a.stage[-1]))
    except SafeError as e:
        print("PAIR_PREFLIGHT_STOP "+str(e),flush=True);raise SystemExit(1)
    except Exception:
        print("PAIR_PREFLIGHT_STOP_UNEXPECTED_DETAILS_WITHHELD",flush=True);raise SystemExit(1)
