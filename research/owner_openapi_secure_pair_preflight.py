"""Verify durable GitHub environment secret write/read with dummy pair only.
Never contact Spotware or rotate, read or publish actual tokens.
No secret contents, hashes, HTTP response text or stdout of gh are printed.
"""
import argparse,json,os,re,subprocess,tempfile
from pathlib import Path
REPO="mariancradulescu/mxm-quant-cloud"
ENV="mxm-r3-pepperstone-v1"
CANARY="R3_CTRADER_OAUTH_PAIR_PREFLIGHT"
PAIR="R3_CTRADER_OAUTH_PAIR_JSON"
WRITER="R3_GITHUB_OAUTH_PAIR_WRITER_TOKEN"
NAMES=("R3_CTRADER_CLIENT_ID","R3_CTRADER_CLIENT_SECRET","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN",PAIR,WRITER)
ROOT="repos/"+REPO+"/environments/"+ENV+"/secrets"
REG=Path("ops/openapi-secure-pair-writeback-preflight-20261208.json")
OUT=Path("oauth-pair-preflight")
def need(x,code):
    if not x:raise RuntimeError(code)
def pair(raw):
    obj=json.loads(raw)
    need(isinstance(obj,dict) and set(obj)=={"schema","accessToken","refreshToken"} and obj["schema"]=="MXM_OAUTH_PAIR_V1","PAIR_SCHEMA")
    need(all(isinstance(obj[k],str) and bool(obj[k].strip()) for k in ("accessToken","refreshToken")),"PAIR_EMPTY")
    return obj
def dummy(run):
    # Not a real token or a random credential; can be reproduced without
    # propagating any sensitive value through GitHub job outputs.
    return json.dumps(dict(schema="MXM_OAUTH_PAIR_V1",accessToken="DUMMY_ACCESS_"+run,refreshToken="DUMMY_REFRESH_"+run),sort_keys=True)
def check():
    p=json.loads(REG.read_text())
    need(p["Study"]=="OWNER_OPENAPI_SECURE_PAIR_WRITEBACK_PREFLIGHT_1" and p["SourceAuthRun"]==48053883124 and p["Repository"]==REPO and p["Environment"]==ENV and p["CanarySecret"]==CANARY and p["PairSecret"]==PAIR and p["WriterSecret"]==WRITER and p["RefreshRequests"]==p["BrokerRequests"]==p["Orders"]==0 and not p["CloudActivated"],"PREFLIGHT_SCOPE")
    need(pair(dummy("1"))["refreshToken"]=="DUMMY_REFRESH_1","PAIR_ROUNDTRIP")
    for bad in ('{}','{"schema":"MXM_OAUTH_PAIR_V1","accessToken":"x","refreshToken":""}'):
        try:pair(bad)
        except (RuntimeError,ValueError):continue
        raise RuntimeError("PAIR_INVALID_ACCEPTED")
    return p
def owner():
    check()
    need(os.environ["GITHUB_REPOSITORY"]==REPO and os.environ["GITHUB_EVENT_NAME"]=="push" and os.environ["GITHUB_REF"]=="refs/heads/main" and os.environ["GITHUB_ACTOR"]=="mariancradulescu" and os.environ["GITHUB_RUN_ATTEMPT"]=="1","OWNER_PROTECTED_EVENT")
def gh(token,args,body=None):
    if not token:return "NOT_INJECTED"
    # No shell, no token in arguments, no response/body in console output.
    # Do not inherit any broker credential or the other GitHub token.
    with tempfile.TemporaryDirectory(prefix="mxm-gh-preflight-") as config:
        env={k:os.environ[k] for k in ("PATH","HOME","LANG","LC_ALL","SSL_CERT_FILE","SSL_CERT_DIR") if k in os.environ}
        env.update(GH_TOKEN=token,GH_PROMPT_DISABLED="1",GH_HOST="github.com",
            GH_CONFIG_DIR=config,GH_NO_UPDATE_NOTIFIER="1")
        result=subprocess.run(["gh",*args],input=body,text=True,stdout=subprocess.PIPE,stderr=subprocess.PIPE,env=env,timeout=40)
    if result.returncode==0:return "SUCCESS"
    match=re.search(r"HTTP (401|403|404|409|422|429|500|502|503|504)\b",result.stderr)
    return "HTTP_"+match.group(1) if match else "FAILED_DETAIL_WITHHELD"
def receipt(name,data):
    OUT.mkdir(exist_ok=True)
    (OUT/name).write_text(json.dumps(data,sort_keys=True,indent=2)+"\n")
    print("OAUTH_PAIR_PREFLIGHT",json.dumps(data,sort_keys=True),flush=True)
def write():
    owner();run=os.environ["GITHUB_RUN_ID"]
    presence={k:bool(os.environ.get(k)) for k in NAMES}
    default=os.environ.get("MXM_DEFAULT_GITHUB_TOKEN","")
    writer=os.environ.get(WRITER,"")
    a=gh(default,["api",ROOT+"/public-key"])
    b=gh(writer,["api",ROOT+"/public-key"])
    selected=writer if b=="SUCCESS" else default if a=="SUCCESS" else ""
    r=dict(RunId=run,Presence=presence,DefaultPublicKeyAccess=a,ConfiguredWriterPublicKeyAccess=b,
        WriterSelected="CONFIGURED" if selected and selected==writer else "DEFAULT" if selected else "NONE",
        CanaryCreated=False,CanaryPriorStatus="NOT_ATTEMPTED",CanaryWriteStatus="NOT_ATTEMPTED",
        RealPairChanged=False,RefreshRequests=0,BrokerRequests=0,Orders=0,CloudActivated=False)
    if selected:
        # Never overwrite an existing canary or any real credential.
        prior=gh(selected,["api",ROOT+"/"+CANARY])
        r["CanaryPriorStatus"]=prior
        if prior=="HTTP_404":
            r["CanaryWriteStatus"]=gh(selected,["secret","set",CANARY,"--env",ENV,"--repo",REPO],dummy(run))
            r["CanaryCreated"]=r["CanaryWriteStatus"]=="SUCCESS"
    receipt("write.json",r)
    with open(os.environ["GITHUB_OUTPUT"],"a") as f:f.write("canary_created="+str(r["CanaryCreated"]).lower()+"\nwriter_kind="+r["WriterSelected"]+"\n")
def readback():
    owner();run=os.environ["GITHUB_RUN_ID"]
    actual=os.environ.get(CANARY,"")
    valid=False
    try:valid=pair(actual)==pair(dummy(run))
    except (RuntimeError,ValueError):pass
    receipt("readback.json",dict(RunId=run,CanaryReadBackExact=valid,ReaderSeparateJob=True,
        RealPairChanged=False,RefreshRequests=0,BrokerRequests=0,Orders=0,CloudActivated=False))
    need(valid,"DURABLE_CANARY_READBACK_FAILED")
def cleanup(kind):
    owner();run=os.environ["GITHUB_RUN_ID"]
    token=os.environ.get(WRITER,"") if kind=="CONFIGURED" else os.environ.get("MXM_DEFAULT_GITHUB_TOKEN","")
    # Delete only the canary that was created for this run, and only if
    # its injected value is still the expected dummy. No real pair touched.
    actual=os.environ.get(CANARY,"")
    need(actual==dummy(run),"CANARY_CLEANUP_IDENTITY")
    result=gh(token,["api","--method","DELETE",ROOT+"/"+CANARY])
    receipt("cleanup.json",dict(RunId=run,CanaryDeleted=result=="SUCCESS",DeleteStatus=result,RealPairChanged=False,
        RefreshRequests=0,BrokerRequests=0,Orders=0,CloudActivated=False))
    need(result=="SUCCESS","CANARY_DELETE_FAILED")
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("stage",choices=["check","write","readback","cleanup"]);p.add_argument("--writer-kind",choices=["CONFIGURED","DEFAULT"]);a=p.parse_args()
    try:
        if a.stage=="check":check()
        elif a.stage=="write":write()
        elif a.stage=="readback":readback()
        else:cleanup(a.writer_kind)
    except Exception as exc:
        # Fixed code or type only; no request payload or token in traceback.
        print("OAUTH_PAIR_PREFLIGHT_FAILURE_TYPE",type(exc).__name__,flush=True)
        raise SystemExit(1)
