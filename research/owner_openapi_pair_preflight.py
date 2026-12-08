"""Prove atomic *synthetic* pair persistence in the existing protected environment.
No cTrader requests, no real OAuth tokens, no refresh, no production secret writes.
GitHub App installation access is narrowed to the exact repository and Environments write.
All API bodies, credentials and subprocess diagnostics stay out of public logs.
"""
import argparse,base64,hashlib,json,os,re,secrets,subprocess,time
import urllib.request,urllib.error
from pathlib import Path
from datetime import datetime,timezone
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
def load_app_private_key(raw):
    need(isinstance(raw,str) and 0<len(raw)<=32768,"GITHUB_APP_KEY_REPRESENTATION_INVALID")
    # Normalize only recognized encodings of the supplied key; never print any
    # bytes, excerpts, lengths, fingerprints, or parse exception details.
    value=raw.strip().lstrip("\ufeff")
    if value.startswith('"') and value.endswith('"'):
        try:value=json.loads(value)
        except Exception:raise SafeError("GITHUB_APP_KEY_JSON_ENCODING_INVALID") from None
        need(isinstance(value,str),"GITHUB_APP_KEY_JSON_ENCODING_INVALID")
    value=value.strip().lstrip("\ufeff").replace("\r\n","\n").replace("\r","\n")
    value=value.replace("\\r\\n","\n").replace("\\n","\n").replace("\\r","\n")
    candidates=[value.encode("utf-8")]
    flat=re.fullmatch(r"-----BEGIN (RSA PRIVATE KEY|PRIVATE KEY)-----\s*(.*?)\s*-----END \1-----",value,re.S)
    if flat:
        body=re.sub(r"\s+","",flat.group(2))
        if re.fullmatch(r"[A-Za-z0-9+/]+={0,2}",body):
            lines="\n".join(body[i:i+64] for i in range(0,len(body),64))
            candidates.append(("-----BEGIN "+flat.group(1)+"-----\n"+lines+"\n-----END "+flat.group(1)+"-----\n").encode("ascii"))
    encoded=re.sub(r"\s+","",value)
    if re.fullmatch(r"[A-Za-z0-9+/]+={0,2}",encoded):
        try:candidates.append(base64.b64decode(encoded,validate=True))
        except Exception:pass
    for data in candidates:
        for reader in (serialization.load_pem_private_key,serialization.load_der_private_key):
            try:key=reader(data,password=None)
            except Exception:continue
            need(isinstance(key,rsa.RSAPrivateKey) and key.key_size>=2048,"GITHUB_APP_RSA_KEY")
            return key
    raise SafeError("GITHUB_APP_KEY_UNREADABLE_AFTER_SAFE_NORMALIZATION")
def jwt(app_id,pem):
    need(app_id.isdigit() and bool(pem),"GITHUB_APP_CREDENTIAL_NOT_INJECTED")
    key=load_app_private_key(pem)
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
        with urllib.request.build_opener(NoRedirect()).open(q,timeout=20) as response:
            if response.status==204:return {}
            return json.loads(response.read(2*1024*1024))
    except urllib.error.HTTPError as e:raise SafeError("GITHUB_API_HTTP_"+str(e.code)) from None
    except Exception:raise SafeError("GITHUB_API_TRANSPORT_OR_FORMAT") from None
def permissions_exact(p):
    return p.get("environments")=="write" and p.get("metadata")=="read" and set(p)<={"environments","metadata"}
def temporary_token(response):
    token=response.get("token","")
    try:ttl=(datetime.fromisoformat(response["expires_at"].replace("Z","+00:00"))-datetime.now(timezone.utc)).total_seconds()
    except Exception:raise SafeError("GITHUB_TOKEN_EXPIRY_INVALID") from None
    need(isinstance(token,str) and bool(token) and 0<ttl<=3700 and permissions_exact(response.get("permissions",{})),"GITHUB_TEMPORARY_TOKEN_SCOPE")
    return token
def anonymous_public_app_status(slug):
    """Official GET /apps/{slug}, without auth, cookies, proxies or redirects.
    The authenticated /app binds the known application to this exact slug.
    GitHub documents anonymous access for public resources only.
    A 404 for this known existing app is the independent nonpublic witness;
    403, 429, network failure, redirects and all other statuses fail closed.
    """
    need(isinstance(slug,str) and re.fullmatch(r"[a-z0-9][a-z0-9-]{0,99}",slug) is not None,"GITHUB_APP_SLUG_INVALID")
    q=urllib.request.Request(API+"/apps/"+slug,method="GET",
        headers={"Accept":"application/vnd.github+json","X-GitHub-Api-Version":"2022-11-28",
                 "Cache-Control":"no-cache","User-Agent":"MXM-OAuth-Pair-Preflight"})
    try:
        with urllib.request.build_opener(urllib.request.ProxyHandler({}),NoRedirect()).open(q,timeout=20) as response:
            return response.status
    except urllib.error.HTTPError as e:return e.code
    except Exception:raise SafeError("GITHUB_APP_PUBLIC_LOOKUP_TRANSPORT") from None

def verify_app(app,app_id,lookup=anonymous_public_app_status):
    # Official references:
    # https://docs.github.com/en/rest/apps/apps#get-the-authenticated-app
    # https://docs.github.com/en/rest/apps/apps#get-an-app
    # A missing public property was observed in authenticated run 48083289658.
    # Do NOT infer privacy from absence. Verify identity and permissions before
    # an independent anonymous lookup of the authenticated canonical slug.
    need(isinstance(app,dict),"GITHUB_APP_RESPONSE_SCHEMA")
    owner=app.get("owner")
    p=app.get("permissions")
    tests={
        "ID":str(app.get("id"))==app_id,
        "OWNER":isinstance(owner,dict) and owner.get("login")=="mariancradulescu",
        "NAME":app.get("name")=="MXM OAuth Custody",
        "NO_EVENTS":app.get("events")==[],
        "PERMISSIONS_SCHEMA":isinstance(p,dict),
        "ENVIRONMENTS_WRITE":isinstance(p,dict) and p.get("environments")=="write",
        "METADATA_READ":isinstance(p,dict) and p.get("metadata")=="read",
        "NO_EXTRA_PERMISSIONS":isinstance(p,dict) and set(p)<={"environments","metadata"},
    }
    for k,v in tests.items():
        print("GITHUB_APP_CONTRACT_"+k+("_PASS" if v else "_FAIL"),flush=True)
    need(all(tests.values()),"GITHUB_APP_CONTRACT_"+ "_".join(k for k,v in tests.items() if not v))
    if "public" in app:
        need(app["public"] is False,"GITHUB_APP_CONTRACT_PRIVATE_VISIBILITY")
        print("GITHUB_APP_PRIVATE_VISIBILITY_EXPLICIT_PASS",flush=True)
        return
    print("GITHUB_APP_VISIBILITY_FIELD_ABSENT_ALTERNATIVE_VERIFICATION",flush=True)
    slug=app.get("slug")
    need(isinstance(slug,str) and re.fullmatch(r"[a-z0-9][a-z0-9-]{0,99}",slug) is not None
        and app.get("html_url")=="https://github.com/apps/"+slug,"GITHUB_APP_CANONICAL_SLUG_UNCONFIRMED")
    status=lookup(slug)
    need(type(status) is int,"GITHUB_APP_PUBLIC_LOOKUP_STATUS_INVALID")
    need(status!=200,"GITHUB_APP_PUBLICLY_ACCESSIBLE_NO_WRITE")
    need(status==404,"GITHUB_APP_PUBLIC_LOOKUP_UNRESOLVED_NO_WRITE")
    print("GITHUB_APP_PRIVATE_VISIBILITY_KNOWN_ID_ANONYMOUS_404_PASS",flush=True)
def installation_token(request=api):
    app_id=os.environ.get(APP_ID,"");pem=os.environ.get(APP_KEY,"")
    need(app_id=="6116440","GITHUB_APP_ID_NOT_OWNER_APPROVED")
    assertion=jwt(app_id,pem)
    app=request("/app",assertion)
    verify_app(app,app_id)
    inst=request("/repos/"+REPO+"/installation",assertion)
    need(inst.get("app_id")==int(app_id) and inst.get("account",{}).get("login")=="mariancradulescu"
        and inst.get("repository_selection")=="selected" and not inst.get("suspended_at") and permissions_exact(inst.get("permissions",{})),"GITHUB_APP_INSTALLATION_SCOPE")
    all_inst=request("/app/installations?per_page=100",assertion)
    need(isinstance(all_inst,list) and len(all_inst)==1 and all_inst[0].get("id")==inst.get("id"),"GITHUB_APP_INSTALLATIONS_NOT_EXCLUSIVE")
    # Also verify the actual installed roster, not just the narrowed token.
    # An installation on multiple repositories is forbidden in this project.
    result=request("/app/installations/"+str(int(inst["id"]))+"/access_tokens",assertion,"POST",
        {"permissions":{"environments":"write","metadata":"read"}})
    token=temporary_token(result)
    roster=request("/installation/repositories?per_page=100",token)
    need(roster.get("total_count")==1 and len(roster.get("repositories",[]))==1 and
        roster["repositories"][0].get("id")==REPO_ID and roster["repositories"][0].get("full_name")==REPO,"GITHUB_INSTALLATION_NOT_EXCLUSIVE")
    # Explicit repository-scoped token for the only write operation.
    narrow=request("/app/installations/"+str(int(inst["id"]))+"/access_tokens",assertion,"POST",
        {"repository_ids":[REPO_ID],"permissions":{"environments":"write","metadata":"read"}})
    narrowed=temporary_token(narrow)
    # Revoke the broader roster-check token; neither token is persisted.
    request("/installation/token",token,"DELETE")
    return narrowed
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
def require_canary_absent(token):
    root="/repos/"+REPO+"/environments/"+ENV+"/secrets"
    key=api(root+"/public-key",token)
    need(bool(key.get("key_id")) and bool(key.get("key")),"GITHUB_ENVIRONMENT_KEY_UNCONFIRMED")
    try:api(root+"/"+CANARY,token)
    except SafeError as e:
        if str(e)=="GITHUB_API_HTTP_404":return
        raise
    raise SafeError("CANARY_ALREADY_PRESENT_NO_OVERWRITE")
def context():
    need(os.environ.get("GITHUB_REPOSITORY")==REPO and os.environ.get("GITHUB_REF")=="refs/heads/main" and
        os.environ.get("GITHUB_EVENT_NAME") in ("workflow_dispatch","push") and os.environ.get("GITHUB_ACTOR")=="mariancradulescu" and
        os.environ.get("GITHUB_RUN_ATTEMPT")=="1","OWNER_PROTECTED_CONTEXT")
    if os.environ.get("GITHUB_EVENT_NAME")=="push":
        marker=Path("research/owner_openapi_pair_preflight_trigger_20261208.json")
        need(json.loads(marker.read_text())=={"purpose":"SYNTHETIC_PAIR_PREFLIGHT_ONLY","appId":6116440,"ownerMandate":"2026-12-08"},"OWNER_SYNTHETIC_TRIGGER")
        retry=Path("research/owner_openapi_pair_preflight_trigger_20261208_retry1.json")
        if retry.exists():
            need(json.loads(retry.read_text())=={"purpose":"SYNTHETIC_PAIR_PREFLIGHT_ONLY","appId":6116440,"ownerMandate":"2026-12-08","priorRun":48075381758,"priorOutcome":"PRIVATE_KEY_PARSE_FAILED_BEFORE_API"},"OWNER_SYNTHETIC_REMEDIATION_TRIGGER")
        retry2=Path("research/owner_openapi_pair_preflight_trigger_20261208_retry2.json")
        if retry2.exists():
            need(json.loads(retry2.read_text())=={"purpose":"SYNTHETIC_PAIR_PREFLIGHT_ONLY","appId":6116440,"ownerMandate":"2026-12-08","priorRun":48077630872,"priorOutcome":"APP_CONTRACT_FAILED_BEFORE_INSTALLATION_OR_WRITE"},"OWNER_APP_CONTRACT_REMEDIATION_TRIGGER")
        retry3=Path("research/owner_openapi_pair_preflight_trigger_20261208_retry3.json")
        if retry3.exists():
            need(json.loads(retry3.read_text())=={"purpose":"SYNTHETIC_PAIR_PREFLIGHT_ONLY","appId":6116440,"ownerMandate":"2026-12-08","priorRun":48083289658,"priorOutcome":"AUTHENTIC_APP_VISIBILITY_FIELD_ABSENT_BEFORE_INSTALLATION_OR_WRITE"},"OWNER_APP_VISIBILITY_REMEDIATION_TRIGGER")
    run=os.environ.get("GITHUB_RUN_ID","");need(run.isdigit(),"RUN_ID");return run
def write_phase(phase):
    run=context()
    if phase==2:verify_canary(os.environ.get(CANARY,""),run,1,os.environ.get("EXPECTED_DIGEST",""))
    value=new_pair(run,phase);validate_pair(value,run,phase)
    token=installation_token()
    try:
        if phase==1:require_canary_absent(token)
        write_canary(value,token)
    finally:api("/installation/token",token,"DELETE")
    # This digest is strictly for the synthetic value, never a real credential.
    with open(os.environ["GITHUB_OUTPUT"],"a") as out:out.write("digest="+digest(value)+"\n")
    print("SYNTHETIC_PAIR_WRITE_AND_METADATA_VERIFIED_PHASE_"+str(phase),flush=True)
def readback():
    run=context();verify_canary(os.environ.get(CANARY,""),run,2,os.environ.get("EXPECTED_DIGEST",""))
    token=installation_token()
    try:
        api("/repos/"+REPO+"/environments/"+ENV+"/secrets/"+CANARY,token,"DELETE")
        require_canary_absent(token)
    finally:api("/installation/token",token,"DELETE")
    print("SYNTHETIC_PAIR_READBACK_AND_CLEANUP_VERIFIED",flush=True)
def confirm_cleanup():
    run=context();need(not os.environ.get(CANARY,""),"CANARY_STILL_INJECTED")
    token=installation_token()
    try:require_canary_absent(token)
    finally:api("/installation/token",token,"DELETE")
    result=dict(Study=SCHEMA,RunId=run,Revision=os.environ["GITHUB_SHA"],Repository=REPO,Environment=ENV,
        SyntheticFirstWriteReadBack=True,SyntheticReplacementReadBack=True,FreshJobInjectionVerified=True,
        RepositoryExclusiveInstallationVerified=True,OfficialGitHubSecretWriteVerified=True,SyntheticCanaryRemoved=True,IndependentCleanupReadback=True,SameWriterRevalidated=True,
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
    k=rsa.generate_private_key(public_exponent=65537,key_size=2048)
    pem=k.private_bytes(serialization.Encoding.PEM,serialization.PrivateFormat.TraditionalOpenSSL,serialization.NoEncryption()).decode("ascii")
    pkcs8=k.private_bytes(serialization.Encoding.PEM,serialization.PrivateFormat.PKCS8,serialization.NoEncryption()).decode("ascii")
    der=k.private_bytes(serialization.Encoding.DER,serialization.PrivateFormat.PKCS8,serialization.NoEncryption())
    for variant in (pem,pkcs8,"\ufeff"+pem,pem.replace("\n","\r\n"),pem.replace("\n","\\n"),json.dumps(pem),
                    base64.b64encode(pem.encode()).decode(),base64.b64encode(der).decode()," ".join(pem.splitlines())):
        loaded=load_app_private_key(variant)
        need(loaded.public_key().public_numbers()==k.public_key().public_numbers(),"KEY_NORMALIZATION_IDENTITY")
    for variant in ("not-a-key","6116440","",pem.replace("PRIVATE KEY","PUBLIC KEY"),"-----BEGIN RSA PRIVATE KEY-----\ninvalid\n-----END RSA PRIVATE KEY-----"):
        try:load_app_private_key(variant)
        except SafeError:continue
        raise SafeError("KEY_NEGATIVE_TEST")
    app=dict(id=6116440,owner={"login":"mariancradulescu"},public=False,name="MXM OAuth Custody",events=[],permissions={"environments":"write","metadata":"read"})
    verify_app(app,"6116440")
    for field,value,code in (("id",1,"ID"),("owner",{},"OWNER"),("name","other","NAME"),("public",True,"PRIVATE_VISIBILITY"),("events",["push"],"NO_EVENTS"),("permissions",{"environments":"write","metadata":"read","contents":"read"},"NO_EXTRA_PERMISSIONS")):
        try:verify_app(dict(app,**{field:value}),"6116440")
        except SafeError as e:need(str(e)=="GITHUB_APP_CONTRACT_"+code,"APP_DIAGNOSTIC_IDENTITY")
        else:raise SafeError("APP_NEGATIVE_TEST")
    absent=dict(app);del absent["public"]
    def reject(obj,lookup,expected):
        try:verify_app(obj,"6116440",lookup)
        except SafeError as e:need(str(e)==expected,"APP_VISIBILITY_NEGATIVE_IDENTITY")
        else:raise SafeError("APP_VISIBILITY_NEGATIVE_ACCEPTED")
    reject(absent,lambda s:404,"GITHUB_APP_CANONICAL_SLUG_UNCONFIRMED")
    absent.update(slug="mxm-oauth-custody",html_url="https://github.com/apps/mxm-oauth-custody")
    observed=[]
    def private_lookup(s):
        observed.append(s);return 404
    verify_app(absent,"6116440",private_lookup)
    need(observed==["mxm-oauth-custody"],"APP_VISIBILITY_EXACT_SLUG")
    reject(dict(absent,public=True),private_lookup,"GITHUB_APP_CONTRACT_PRIVATE_VISIBILITY")
    reject(dict(absent,public=None),private_lookup,"GITHUB_APP_CONTRACT_PRIVATE_VISIBILITY")
    reject(dict(absent,html_url="https://github.com/apps/other"),private_lookup,"GITHUB_APP_CANONICAL_SLUG_UNCONFIRMED")
    reject(absent,lambda s:200,"GITHUB_APP_PUBLICLY_ACCESSIBLE_NO_WRITE")
    for status in (301,401,403,429,500,503):
        reject(absent,lambda s:status,"GITHUB_APP_PUBLIC_LOOKUP_UNRESOLVED_NO_WRITE")
    need(observed==["mxm-oauth-custody"],"APP_VISIBILITY_INVALID_IDENTITY_NO_LOOKUP")
    print("PAIR_PREFLIGHT_SYNTHETIC_CHECKS_VERIFIED",flush=True)
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("stage",choices=["check","write1","write2","readback","confirm_cleanup"]);a=p.parse_args()
    try:
        if a.stage=="check":check()
        elif a.stage=="readback":readback()
        elif a.stage=="confirm_cleanup":confirm_cleanup()
        else:write_phase(int(a.stage[-1]))
    except SafeError as e:
        print("PAIR_PREFLIGHT_STOP "+str(e),flush=True);raise SystemExit(1)
    except Exception:
        print("PAIR_PREFLIGHT_STOP_UNEXPECTED_DETAILS_WITHHELD",flush=True);raise SystemExit(1)
