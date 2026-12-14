"""Shared bounded GitHub repository GET transport; never a write or integrity retry.

Extracts the earlier artifact read retry into one explicit authority. Failed
partial bytes cannot survive a retry or be adopted. 403/404 and unclassified
failures are not transient successes. Caller still binds metadata and hashes.
"""
import os,re,subprocess,time
from .decode import need
from .guard import CaptureContractError

TRANSIENT_HTTP={408,429,500,502,503,504}
TRANSIENT_NETWORK=("connection reset by peer","i/o timeout","tls handshake timeout",
    "temporary failure in name resolution","unexpected eof","context deadline exceeded")

def read_scope(command):
    need(type(command) is list and command[:2]==["gh","api"],"GITHUB_READ_COMMAND")
    repo=os.environ.get("GITHUB_REPOSITORY","")
    need(re.fullmatch(r"[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+",repo) is not None,"GITHUB_READ_REPOSITORY")
    args=command[2:];endpoint=None;i=0
    while i<len(args):
        arg=args[i]
        if arg in ("--paginate","--slurp"):i+=1;continue
        if arg=="-H":
            need(i+1<len(args) and args[i+1]=="Accept: application/octet-stream","GITHUB_READ_HEADER")
            i+=2;continue
        need(endpoint is None and type(arg) is str and arg.startswith("repos/"+repo+"/")
            and not any(x in arg for x in ("..","\\","\n","\r")),"GITHUB_READ_ENDPOINT_OR_WRITE")
        endpoint=arg;i+=1
    need(endpoint is not None,"GITHUB_READ_ENDPOINT")

def classify(stderr):
    text=stderr.decode(errors="replace") if isinstance(stderr,bytes) else str(stderr or "")
    codes={int(x) for x in re.findall(r"\bHTTP\s+(\d{3})\b",text,re.I)}
    # An authorization / permanent HTTP failure always takes precedence over
    # a transport phrase elsewhere in the message.
    if codes:
        if len(codes)==1 and codes<=TRANSIENT_HTTP:return "HTTP_"+str(next(iter(codes))),True
        return "HTTP_"+("_".join(map(str,sorted(codes)))),False
    if any(x in text.lower() for x in TRANSIENT_NETWORK):return "TRANSIENT_NETWORK",True
    return "UNCLASSIFIED",False

def read(command,stream=None):
    read_scope(command)
    def clear():
        if stream is not None:stream.seek(0);stream.truncate()
    for attempt in range(4):
        clear()
        try:
            p=subprocess.run(command,stdout=stream if stream is not None else subprocess.PIPE,
                stderr=subprocess.PIPE,check=False)
        except BaseException:
            clear();raise
        if p.returncode==0:return p.stdout if stream is None else None
        clear();reason,retry=classify(p.stderr)
        if not retry or attempt==3:raise CaptureContractError("GITHUB_READ_FAILED_"+reason)
        print("GITHUB_READ_TRANSIENT_RETRY",reason,attempt+1,flush=True)
        time.sleep(2**attempt)
