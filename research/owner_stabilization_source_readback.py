"""Readback of two already known deficiencies, not another economic study.
Join preserved #1049 day-gap classifications to #1162's exact terminal guard;
compare original and canonical closed-bar projections on the pinned source.
No broker requests, native advance, forecast refit or policy replay.
"""
import argparse,hashlib,json,os,subprocess,types
from collections import Counter
from decimal import Decimal as D
from pathlib import Path
from . import owner_authentic_common_path as original
from . import owner_closed_bar_capital_value as current
from . import closed_bar_numeric_contract as numeric
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .bounded_exact_json import write
from .decode import need
from .guard import CaptureContractError
from .verified_research_cache import sha
REG=Path("ops/stabilization-source-readback-20261214.json")
GAP_ARTIFACT=[16489984415,48722443638,"09bfaab62a1d989b7092506771243e3de6deae9443aa589512b86fee40eb705d"]
NATIVE_COMMIT="2d67f2419e44eff5417b624af17327d9b5c19083"
PRICE_COMMIT="e693d8edf214cdeb94d4af3c11a2f64f55acf10c"
OLD_REVISION="29b554676d750ae38201f81f7c4a93ebb3be1b0d"
OLD_BLOB="ae0242bdcf4bbeceb06e63a8c8b8663cab486c81"
SOURCE_SHA="6850a4dc2f41db29430a9e404422a5277100f78b330e6161dab3c057bd6e0616"
AT=1785125505000

def check():
    p=json.loads(REG.read_text())
    need(p==dict(Study="OWNER_STABILIZATION_EXACT_SOURCE_READBACK_1",GapArtifact=GAP_ARTIFACT,
        NativeCommit=NATIVE_COMMIT,PriceCommit=PRICE_COMMIT,OriginalParserRevision=OLD_REVISION,
        OriginalParserBlob=OLD_BLOB,SourceSha256=SOURCE_SHA,TerminalAt=AT,Symbol="EURUSD",
        OriginalPolicyReplays=0,BranchAdvances=0,ForecastRefits=0,BrokerRequests=0,Orders=0,CloudActivated=False),
        "STABILIZATION_READBACK_REGISTRATION")
    # Absolute test: a present current mark is not a continuous path; do not
    # accept a missing, duplicate, differently timed or differently sided row.
    row=dict(Market="EURUSD",At=AT,Status="CURRENT_QUOTE_PATH_INCOMPLETE",Reasons=["BID_PATH_INTERIOR_STALE_GAP"])
    need(match_gap([row],AT,"EURUSD")==row,"STABILIZATION_GAP_MATCH_ABSOLUTE")
    for bad in ([],[row,row],[dict(row,At=AT+1)],[dict(row,Market="AUDUSD")],[dict(row,Reasons=[])],[dict(row,Status="COMPLETE_NORMALIZED_PATH")]):
        try:match_gap(bad,AT,"EURUSD")
        except CaptureContractError:pass
        else:raise AssertionError("STABILIZATION_INVALID_GAP_MATCH_ACCEPTED")
    return p

def immutable(commit,path,blob=None,digest=None):
    spec=commit+":"+path
    if blob is not None:need(subprocess.check_output(["git","rev-parse",spec],text=True).strip()==blob,"STABILIZATION_BLOB")
    raw=subprocess.check_output(["git","show",spec])
    if digest is not None:need(hashlib.sha256(raw).hexdigest()==digest,"STABILIZATION_MEMBER_SHA")
    return raw

def match_gap(rows,at,symbol):
    matched=[r for r in rows if r["At"]==at and r["Market"]==symbol]
    need(len(matched)==1,"STABILIZATION_GAP_IDENTITY")
    row=matched[0]
    need(row["Status"]=="CURRENT_QUOTE_PATH_INCOMPLETE" and any(
        x.startswith(("BID_PATH_","ASK_PATH_")) for x in row["Reasons"]),"STABILIZATION_GAP_CLASSIFICATION")
    return row

def gap(work,out):
    p=check()
    # Read only exact already conserved public result. No original tick shard
    # decryption or duplicate #1049 scan.
    work.mkdir(parents=True,exist_ok=False);out.mkdir(parents=True,exist_ok=False)
    archive=work/"original-1049";verified_download(*p["GapArtifact"],archive)
    expected={"summary.json","gap-clocks.json","revision.txt","SHA256SUMS"}
    need({x.name for x in archive.iterdir()}==expected,"STABILIZATION_GAP_ARCHIVE_MEMBERS")
    hashes={}
    for line in (archive/"SHA256SUMS").read_text().splitlines():
        h,name=line.split(None,1);name=name.strip().lstrip("*")
        need(name in expected-{"SHA256SUMS"} and name not in hashes and sha(archive/name)==h,"STABILIZATION_GAP_MEMBER_SHA")
        hashes[name]=h
    need(set(hashes)==expected-{"SHA256SUMS"} and (archive/"revision.txt").read_text().strip()==
        "751b38f53f2e704c3f9ce78b2d40edb03e7c8f1b","STABILIZATION_GAP_REVISION")
    oldreg=json.loads(immutable("751b38f53f2e704c3f9ce78b2d40edb03e7c8f1b","ops/management-gap-attribution-20261211.json"))
    need(all(oldreg[k]==x for k,x in original.host.original.PINS.items()) and oldreg["MaxSideAgeMs"]==30000 and
        oldreg["GridMs"]==30000 and oldreg["SourceDay"]<=AT<=oldreg["Through"],"STABILIZATION_GAP_ORIGINAL_SOURCE_PINS")
    summary=json.loads((archive/"summary.json").read_text())
    rows=json.loads((archive/"gap-clocks.json").read_text())
    need(summary["Study"]==oldreg["Study"] and summary["OriginalHourMarkParity"] and summary["PerClockMarketQuoteCauseRecovered"] and
        summary["GapClockRows"]==len(rows) and summary["SourceDay"]==oldreg["SourceDay"] and summary["Through"]==oldreg["Through"] and
        summary["SourceBrokerRequests"]==summary["Orders"]==summary["BranchStatesRecomputed"]==0 and not summary["CloudActivated"],
        "STABILIZATION_GAP_ORIGINAL_AUTHORITY")
    native=json.loads(immutable(NATIVE_COMMIT,"evidence/authentic-gap-readback/first-gap-readback.json",
        "dc0b036f1f999eb7be1fb0a1a3a663dc5c05e1c8","46e0fdf4648c6ef9de7c2dda90d6943df8f8021d89ec7e8ffc75cf12c5d05068"),parse_float=D)
    domains=native["Results"];witnesses=[]
    need(len(domains)==2 and {x["Cost"] for x in domains}=={"CENTRAL","ADVERSE"},"STABILIZATION_NATIVE_ROSTER")
    for domain in domains:
        report=domain["Readback"]
        need(report["SourceSha256"]==SOURCE_SHA and report["OriginalGuardWitnesses"]==2 and report["BranchAdvances"]==0 and
            report["OriginalStatus"]=="REMAINING_FORK_EARLY_PATH_UNSUPPORTED" and len(report["Evidence"])==2 and
            {x["ResidualUnits"] for x in report["Evidence"]}=={0,1000},"STABILIZATION_NATIVE_DOMAIN")
        for w in report["Evidence"]:
            need(w["At"]==AT and w["OriginalGuardTriggered"] and w["OriginalMissingPathSymbols"]==["EURUSD"] and
                w["ExpandedMissingPathSymbols"]==["EURUSD"] and not w["HeldLiquidationEquityUnknown"],"STABILIZATION_NATIVE_WITNESS")
            facts=[x for x in w["SourceFacts"] if x["Symbol"]=="EURUSD"]
            need(len(facts)==1 and facts[0]["Reasons"]==["SOURCE_INTERVAL_PATH_INCOMPLETE"] and
                facts[0]["MarketFramePresent"] and not facts[0]["CompletePath"],"STABILIZATION_NATIVE_SOURCE_FACT")
            witnesses.append(dict(Cost=domain["Cost"],ResidualUnits=w["ResidualUnits"],At=w["At"],EventChain=w["OriginalEventChainHash"]))
    row=match_gap(rows,AT,"EURUSD")
    for name in expected:
        (out/("original-1049-"+name)).write_bytes((archive/name).read_bytes())
    result=dict(Study=p["Study"],OriginalGapArchive=p["GapArtifact"],OriginalGapMembers=hashes,
        NativeCommit=NATIVE_COMMIT,SourceSha256=SOURCE_SHA,ExactClock=AT,MatchedWitnesses=witnesses,
        SourcePathClassification=row,OriginalResponseCoverageComplete=summary["OriginalHourMarkParity"],
        OriginalPolicyReplays=0,BranchAdvances=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        GapRemedied=False,ContinuousIntervalCertified=False,PortfolioQualified=False)
    write(out/"gap-cause.json",result)
    print("STABILIZATION_GAP_CAUSE",json.dumps(result,default=str),flush=True)

def numeric_readback(work,out):
    p=check();out.mkdir(parents=True,exist_ok=False)
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","GITHUB_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM",
        "R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_CLI_PASSWORD")),
        "STABILIZATION_NUMERIC_NO_CREDENTIALS")
    need(sha(work/"source.json")==SOURCE_SHA,"STABILIZATION_NUMERIC_SOURCE")
    receipt=json.loads((work/"source-receipt.json").read_text())
    need(receipt["SourceSha256"]==SOURCE_SHA and receipt["ExactSeeds"]==[] and receipt["OriginalPilotReplays"]==0 and
        receipt["SourceRematerializations"]==0,"STABILIZATION_NUMERIC_SOURCE_RECEIPT")
    # Load only the exact old implementation as a diagnostic comparator, not
    # a second maintained parser. No calls to its forecast/evaluate functions.
    old=types.ModuleType("research._frozen_1160_parser");old.__package__="research"
    raw=immutable(OLD_REVISION,"research/owner_closed_bar_capital_value.py",OLD_BLOB)
    exec(compile(raw,"<immutable-1160-parser>","exec"),old.__dict__)
    previous=json.loads(immutable(PRICE_COMMIT,"evidence/authentic-common-path/relative-price-capital.json",
        "71288f3f8dcf91a702391372929b2085eac6726f","699a94aeb8cf556bc658c155f921b42a0d7129259433ee60ed09c4d252c91f9f"),parse_float=D)
    source=json.loads((work/"source.json").read_text(),parse_float=D)
    symbols={x["Symbol"] for x in previous["Coverage"]}
    origins=set(range(min(x["FirstOrigin"] for x in previous["Coverage"]),
        max(x["LastOrigin"] for x in previous["Coverage"])+1,3600000))
    markets=[m for m in source["Markets"] if m["Name"] in symbols]
    counts=[];valid=True
    for m in markets:
        for tf in ("H1","M15"):
            rows=m[tf];bad=Counter()
            for row in rows:
                for k in numeric.PRICE:
                    try:numeric.price(row.get(k))
                    except CaptureContractError as err:bad[str(err)]+=1
                for k in ("OpenAt","CloseAt"):
                    try:current.bar_time(row.get(k))
                    except CaptureContractError as err:bad[str(err)]+=1
            oldidx=old.index_bars(rows)
            try:
                newidx=current.index_bars(rows)
                changed=sum(oldidx[1].get(t)!=newidx[1].get(t) for t in set(oldidx[1])|set(newidx[1]))
                status="IDENTICAL" if changed==0 else "DIFFERENT"
            except CaptureContractError as err:
                status="REFUSED_"+str(err);changed=None;valid=False
            counts.append(dict(Symbol=m["Name"],Timeframe=tf,Rows=len(rows),InvalidOperands=dict(bad),
                DistinctOldClocks=len(oldidx[0]),ChangedNormalizedClocks=changed,Status=status))
    if valid:
        first=old.states(markets,origins,symbols);second=current.states(markets,origins,symbols)
        changed=sum(first.get(k)!=second.get(k) for k in set(first)|set(second))
        first_only=len(set(first)-set(second));second_only=len(set(second)-set(first))
        feature=dict(Old=len(first),New=len(second),Changed=changed,OldOnly=first_only,NewOnly=second_only)
    else:feature=None
    identical=valid and feature["Changed"]==0 and all(x["Status"]=="IDENTICAL" and not x["InvalidOperands"] for x in counts)
    result=dict(Study=p["Study"],OriginalEconomicCommit=PRICE_COMMIT,OriginalParserBlob=OLD_BLOB,
        Contract=numeric.VERSION,SourceSha256=SOURCE_SHA,OriginalQuerySymbols=sorted(symbols),
        SourceSymbols=sorted(m["Name"] for m in markets),GridOrigins=len(origins),Series=counts,FeatureParity=feature,
        IdenticalProjectionOnPinnedSource=identical,OriginalEconomicOutcomeUnchanged=identical,
        OriginalPoliciesReplayed=0,ForecastRefits=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        FundedPortfolioQualified=False)
    (out/"source-receipt.json").write_bytes((work/"source-receipt.json").read_bytes())
    write(out/"numeric-impact.json",result)
    print("STABILIZATION_NUMERIC_IMPACT",json.dumps(result),flush=True)

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","gap","numeric_readback"]);a.add_argument("--work",type=Path);a.add_argument("--out",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    else:globals()[v.stage](v.work,v.out)
