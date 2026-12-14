"""Shared bounded GitHub repository GET transport; never a write or integrity retry.

Extracts the earlier artifact read retry into one explicit authority. Failed
partial bytes cannot survive a retry or be adopted. 403/404 and unclassified
failures are not transient successes. Caller still binds metadata and hashes.
"""
import os,re,subprocess,time,math
from contextlib import contextmanager
from contextvars import ContextVar
from pathlib import Path
from .decode import need
from .guard import CaptureContractError

class ReadFailure(CaptureContractError):
    """Machine-readable final read failure; no raw CLI stderr or URL."""
    def __init__(self,reason):
        self.reason=reason
        super().__init__("GITHUB_READ_FAILED_"+reason)

    @property
    def original_absent(self):
        # Mixed statuses, permanent auth errors and exhausted retries cannot
        # certify absence. 404/410 are not retried by this transport.
        return self.reason in ("HTTP_404","HTTP_410")


TRANSIENT_HTTP={408,500,502,503,504}
# gh's stderr does not provide authoritative Retry-After/rate-reset headers.
# A 429 therefore fails closed instead of guessing when requests may resume.
METADATA_TIMEOUT_SECONDS=120
BINARY_TIMEOUT_SECONDS=600
MAX_ATTEMPTS=4
TRANSIENT_NETWORK=("connection reset by peer","i/o timeout","tls handshake timeout",
    "temporary failure in name resolution","unexpected eof","context deadline exceeded")

_DEADLINE=ContextVar("github_read_deadline",default=None)

@contextmanager
def operation_budget(seconds,reserve):
    """One monotonic deadline for all reads in a stage, including time
    spent between reads. Never consume the caller's reserved tail."""
    need(type(seconds) is int and type(reserve) is int and
        0<reserve<seconds,"GITHUB_READ_BUDGET_CONFIGURATION")
    stop=time.monotonic()+seconds-reserve
    parent=_DEADLINE.get()
    token=_DEADLINE.set(min(stop,parent) if parent is not None else stop)
    try:yield
    finally:_DEADLINE.reset(token)

@contextmanager
def configured_budget():
    seconds=os.environ.get("MXM_GITHUB_READ_BUDGET_SECONDS")
    reserve=os.environ.get("MXM_GITHUB_READ_RESERVE_SECONDS")
    if seconds is None and reserve is None:
        yield
    else:
        need(seconds is not None and reserve is not None and
            seconds.isascii() and seconds.isdecimal() and
            reserve.isascii() and reserve.isdecimal(),"GITHUB_READ_BUDGET_CONFIGURATION")
        with operation_budget(int(seconds),int(reserve)):yield

def remaining():
    deadline=_DEADLINE.get()
    return math.inf if deadline is None else deadline-time.monotonic()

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
            and not any(x in arg for x in ("..","\\","\n","\r","#")) and "%" not in arg.split("?",1)[0],"GITHUB_READ_ENDPOINT_OR_WRITE")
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
    # Explicit GitHub host and GET; caller cannot supply method/host overrides.
    argv=["gh","api","--hostname","github.com","--method","GET",*command[2:]]
    return _run_read(argv,stream,clear,BINARY_TIMEOUT_SECONDS if stream is not None else METADATA_TIMEOUT_SECONDS)

def _run_read(argv,stream,clear,nominal_timeout):
    for attempt in range(MAX_ATTEMPTS):
        clear()
        # Leave one second for terminating the subprocess and cleaning its
        # partial output. This is a conservative budget, not an OS hard SLA.
        available=remaining()
        need(available>1,"GITHUB_READ_OPERATION_DEADLINE")
        timeout=min(nominal_timeout,available-1)
        try:
            p=subprocess.run(argv,stdout=stream if stream is not None else subprocess.PIPE,
                stderr=subprocess.PIPE,check=False,timeout=timeout)
        except subprocess.TimeoutExpired as exc:
            clear()
            reason,retry=classify(exc.stderr)
            if reason=="UNCLASSIFIED" and not exc.stderr:
                reason,retry="ATTEMPT_TIMEOUT",True
        except BaseException:
            clear();raise
        else:
            if p.returncode==0:
                if remaining()<=0:
                    clear();raise CaptureContractError("GITHUB_READ_OPERATION_DEADLINE")
                return p.stdout if stream is None else None
            clear();reason,retry=classify(p.stderr)
        if not retry or attempt==MAX_ATTEMPTS-1:raise ReadFailure(reason)
        backoff=2**attempt
        need(remaining()>backoff+1,"GITHUB_READ_OPERATION_DEADLINE")
        print("GITHUB_READ_TRANSIENT_RETRY",reason,attempt+1,flush=True)
        time.sleep(backoff)

def release_download(tag,name,directory):
    """Existing release CLI route with same retry/deadline authority.
    Exact literal names only; no patterns, overwrite or cross-repo reads."""
    repo=os.environ.get("GITHUB_REPOSITORY","")
    need(re.fullmatch(r"[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+",repo) is not None,
        "GITHUB_READ_REPOSITORY")
    need(type(tag) is str and type(name) is str and
        re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_.-]*",tag) is not None and
        re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_.-]*",name) is not None and
        ".." not in tag and ".." not in name,"GITHUB_RELEASE_EXACT_NAME")
    directory=Path(directory)
    need(directory.is_dir() and not directory.is_symlink() and not any(directory.iterdir()),
        "GITHUB_RELEASE_EMPTY_DESTINATION")
    target=directory/name
    def clear():
        target.unlink(missing_ok=True)
        need(not any(directory.iterdir()),"GITHUB_RELEASE_UNEXPECTED_OUTPUT")
    _run_read(["gh","release","download",tag,"--repo","github.com/"+repo,
        "--pattern",name,"--dir",str(directory)],None,clear,BINARY_TIMEOUT_SECONDS)
    need(target.is_file() and not target.is_symlink() and list(directory.iterdir())==[target],
        "GITHUB_RELEASE_EXACT_OUTPUT")
    return target
