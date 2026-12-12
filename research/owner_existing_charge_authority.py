"""One authentic unresolved charge, original protected fixing versus preserved normalized source.
No strategy/model replay, canonical partition decode, new broker calls or guessed rates.
"""
import argparse,hashlib,os,shutil,subprocess
from pathlib import Path
from . import owner_annual_complete_monetary_readback as accepted
from . import owner_robust_executable_successor as shared
from . import bounded_result_restore as bounded
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
REG=Path("ops/existing-charge-authority-20261212.json")
OUT=Path("evidence/existing-charge-authority")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_EXISTING_CHARGE_AUTHORITY_1" and p["SourceRun"]==48985028905 and
        p["SourceCommit"]=="af937a7d762930e317a94e657afe87d33d7cdde1" and
        p["PositionId"]=="ROBUST_GRAPH-P67371" and p["Symbol"]=="ETHUSD" and
        p["FromExclusive"]==1731448740000 and p["ThroughInclusive"]==1731448860000 and
        p["StrategyReplays"]==p["CanonicalTickDecodes"]==p["Orders"]==p["NewBrokerRequests"]==0 and
        not p["PortfolioNetAdjusted"],"CHARGE_AUTHORITY_SCOPE")
    return p
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    original=work/"original";members=accepted.restore_git(p["SourceCommit"],"evidence/robust-executable-successor/",original,"DURABLE_SHA256SUMS")
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    restored=work/"restored-book"
    files=bounded.restore(original/"protected-cipher",restored,key,p["SourceRun"],"OWNER_ROBUST_EXECUTABLE_SUCCESSOR_1",
        sha(original/"input-binding.json"),sha(original/"registration.json"))
    openings=[e for e in accepted.array(restored/"ROBUST_GRAPH-events.json") if e["Kind"]=="OPEN_FILL" and e["PositionId"]==p["PositionId"]]
    need(len(openings)==1,"CHARGE_EXACT_ORIGINAL_ENTRY");entry=openings[0]
    gaps=read(original/"ROBUST_GRAPH-funding-authority.json")["Witnesses"]
    need(len(gaps)==3 and all(g["PositionId"]==p["PositionId"] and g["Symbol"]==p["Symbol"] and
        g["FromExclusive"]==p["FromExclusive"] and g["Units"]==entry["Units"] for g in gaps),"CHARGE_REPEATED_WINDOWS_NOT_ADDITIVE")
    source=work/"prepared-evidence"
    source_members=accepted.restore_git("618cd28acab933218db1be0d71b5a2ce77911e9f","evidence/annual-monetary-causes/",source,"DURABLE_SHA256SUMS")
    inputs=shared.restore_inputs(source/"prepared-input-cache",work,key,48980810911,"OWNER_ANNUAL_MONETARY_CAUSES_1",
        sha(source/"input-binding.json"),sha(source/"registration.json"))
    model=work/"model-input"
    write(model/"charge-case.json",dict(PositionId=p["PositionId"],Symbol=p["Symbol"],Side=entry["Side"],Units=entry["Units"],
        OpenedAt=entry["At"],FromExclusive=p["FromExclusive"],ThroughInclusive=p["ThroughInclusive"],
        OriginalFixings=read(restored/"GRAPH-funding-fixings.json")))
    write(OUT/"input-binding.json",dict(PortfolioSource=p["SourceCommit"],PortfolioRun=p["SourceRun"],PortfolioMembers=members,
        ProtectedBookFiles=files,PreparedSourceCommit="618cd28acab933218db1be0d71b5a2ce77911e9f",PreparedMembers=source_members,
        AuthenticatedInputFiles=inputs,CaseSha256=sha(model/"charge-case.json"),NoNewBrokerRequests=True))
    shutil.rmtree(original);shutil.rmtree(restored);shutil.rmtree(source)
def evaluate(work):
    check();model=work/"model-input"
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"CHARGE_CREDENTIAL_FREE")
    binding=read(OUT/"input-binding.json")
    need(all(sha(model/n)==d for n,d in binding["AuthenticatedInputFiles"].items()) and
        sha(model/"charge-case.json")==binding["CaseSha256"],"CHARGE_CONSUMER_PREFLIGHT")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll","--charge-authority",str(model),str(OUT)],check=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
