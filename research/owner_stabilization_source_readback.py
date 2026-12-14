"""Readback of two already known deficiencies, not another economic study.
Join preserved #1049 day-gap classifications to #1162's exact terminal guard;
compare original and canonical closed-bar projections on the pinned source.
No broker requests, native advance, forecast refit or policy replay.
"""
import argparse,hashlib,json,os,subprocess,types
from collections import Counter,defaultdict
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
ORIGINAL_QUERY_MODULE_BLOB="28978ec4917494ca4ff27b866877cb1c5e293fb4"
ORIGINAL_QUERY_COMMIT="f567b5089f5520a544b436ae8ad0ddead0ab304b"
ORIGINAL_QUERY_SOURCE="EARLIER_13W_EXPOSED"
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
    for bad in ([],[row,row],[dict(row,At=AT+1)],[dict(row,Market="AUDUSD")],[dict(row,Reasons=[])],[dict(row,Status="COMPLETE_NORMALIZED_PATH")],[dict(row,Reasons=["BID_PATH_UNREGISTERED"])]):
        try:match_gap(bad,AT,"EURUSD")
        except CaptureContractError:pass
        else:raise AssertionError("STABILIZATION_INVALID_GAP_MATCH_ACCEPTED")
    # Exact query roster fixture, including unsupported or unsampled origins.
    q=[dict(Identity="q1",Origin=3600000,DecisionAt=3615000,Symbol="X",Side=1,Target="T"),
       dict(Identity="q2",Origin=10800000,DecisionAt=10815000,Symbol="X",Side=-1,Target="T")]
    coverage=[dict(Symbol="X",Target="T",Queries=2,Origins=2,FirstOrigin=3600000,LastOrigin=10800000)]
    groups=exact_query_domain(q,coverage)
    need(set(groups)=={("X","T")} and {x["Origin"] for x in groups["X","T"]}=={3600000,10800000},
        "STABILIZATION_QUERY_DOMAIN_ABSOLUTE")
    for bad in (q[:1],q+[q[0]],[dict(q[0],Origin=3600001),q[1]],[dict(q[0],Side=0),q[1]]):
        try:exact_query_domain(bad,coverage)
        except CaptureContractError:pass
        else:raise AssertionError("STABILIZATION_INVALID_QUERY_DOMAIN_ACCEPTED")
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
    path_flags={side+"_PATH_"+cause for side in ("BID","ASK") for cause in
        ("START_NO_OBSERVATION","START_STALE","INTERIOR_STALE_GAP")}
    conflict_flags={side+"_ANY_SAME_TIMESTAMP_CONFLICT" for side in ("BID","ASK")}
    reasons=row["Reasons"]
    need(row["Status"]=="CURRENT_QUOTE_PATH_INCOMPLETE" and type(reasons) is list and
        len(reasons)==len(set(reasons)) and bool(set(reasons)&path_flags) and
        set(reasons)<=path_flags|conflict_flags,"STABILIZATION_GAP_CLASSIFICATION")
    return row

def gap(work,out):
    p=check()
    # Read only exact already conserved public result. No original tick shard
    # decryption or duplicate #1049 scan.
    work.mkdir(parents=True,exist_ok=False);out.mkdir(parents=True,exist_ok=False)
    archive=work/"original-1049";original_zip=out/"original-1049.zip"
    verified_download(*p["GapArtifact"],archive,archive_copy=original_zip)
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
        oldreg["GridMs"]==30000 and oldreg["OffsetMs"]==15000 and oldreg["SourceDay"]<=AT<=oldreg["Through"] and
        (AT-oldreg["SourceDay"]-oldreg["OffsetMs"])%oldreg["GridMs"]==0,"STABILIZATION_GAP_ORIGINAL_SOURCE_PINS")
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
            fact=facts[0]
            need(type(fact["BidAt"]) is int and type(fact["AskAt"]) is int and
                0<=AT-fact["BidAt"]<=oldreg["MaxSideAgeMs"] and 0<=AT-fact["AskAt"]<=oldreg["MaxSideAgeMs"],
                "STABILIZATION_TERMINAL_QUOTE_FRESHNESS")
            witnesses.append(dict(Cost=domain["Cost"],ResidualUnits=w["ResidualUnits"],At=w["At"],EventChain=w["OriginalEventChainHash"],
                BidAt=fact["BidAt"],AskAt=fact["AskAt"],BidAgeMs=AT-fact["BidAt"],AskAgeMs=AT-fact["AskAt"]))
    row=match_gap(rows,AT,"EURUSD")
    # The immutable #1049 producer only emits a gap row for an original
    # active hour after checking the selected response coverage is COMPLETE.
    # This proves the scope of its classification, not new raw-response
    # validation or that the market itself never emitted missing updates.
    market=[m for m in summary["Markets"] if m["Market"]=="EURUSD"]
    need(len(market)==1 and market[0]["Counts"]["CompleteResponseClocks"]==
        sum(market[0]["Counts"].get(k,0) for k in ("CURRENT_QUOTE_UNAVAILABLE",
        "CURRENT_QUOTE_PATH_INCOMPLETE","COMPLETE_NORMALIZED_PATH")) and
        market[0]["Counts"].get("CURRENT_QUOTE_PATH_INCOMPLETE",0)>0,
        "STABILIZATION_GAP_RESPONSE_CLASSIFICATION")
    for name in expected:
        (out/("original-1049-"+name)).write_bytes((archive/name).read_bytes())
    result=dict(Study=p["Study"],OriginalGapArchive=p["GapArtifact"],OriginalGapMembers=hashes,
        NativeCommit=NATIVE_COMMIT,SourceSha256=SOURCE_SHA,ExactClock=AT,MatchedWitnesses=witnesses,
        SourcePathClassification=row,PathWindowFrom=AT-oldreg["GridMs"],PathWindowThrough=AT,
        MaxSideAgeMs=oldreg["MaxSideAgeMs"],OriginalHourMarkParity=summary["OriginalHourMarkParity"],
        OriginalSelectedHourResponseCoverageReportedComplete=True,RawResponseCoverageIndependentlyReverified=False,
        ActualMarketUpdateAbsenceCertified=False,OriginalArchiveCopySha256=sha(original_zip),
        OriginalPolicyReplays=0,BranchAdvances=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        GapRemedied=False,ContinuousIntervalCertified=False,PortfolioQualified=False)
    write(out/"gap-cause.json",result)
    print("STABILIZATION_GAP_CAUSE",json.dumps(result,default=str),flush=True)

def exact_query_domain(rows,coverage):
    need(bool(rows) and len({x["Identity"] for x in rows})==len(rows) and
        all(type(x["Origin"]) is int and x["Origin"]%3600000==0 and
            x["DecisionAt"]==x["Origin"]+15000 and type(x["Side"]) is int and
            x["Side"] in (-1,1) for x in rows),"STABILIZATION_ORIGINAL_QUERY_IDENTITY")
    groups=defaultdict(list)
    for x in rows:groups[x["Symbol"],x["Target"]].append(x)
    expected={(x["Symbol"],x["Target"]):x for x in coverage}
    need(len(expected)==len(coverage) and set(groups)==set(expected),"STABILIZATION_ORIGINAL_QUERY_ROSTER")
    for k,q in groups.items():
        origins={x["Origin"] for x in q};e=expected[k]
        need((len(q),len(origins),min(origins),max(origins))==
            (e["Queries"],e["Origins"],e["FirstOrigin"],e["LastOrigin"]),
            "STABILIZATION_ORIGINAL_QUERY_COVERAGE")
    return groups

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
    # Reuse the exact original opportunity shard index and per-shard SHA
    # verification. No labels are scored and no prediction is recomputed.
    query_code=immutable(OLD_REVISION,"research/owner_risk_allocation_readback.py",ORIGINAL_QUERY_MODULE_BLOB)
    need(Path(old.frozen.__file__).read_bytes()==query_code and old.frozen.POOL==ORIGINAL_QUERY_COMMIT and
        previous["OriginalLabelCommit"]==ORIGINAL_QUERY_COMMIT and previous["Source"]==old.SOURCE==ORIGINAL_QUERY_SOURCE and
        previous["BarSourceSha256"]==SOURCE_SHA,"STABILIZATION_ORIGINAL_QUERY_AUTHORITY")
    queries=old.frozen.load_pool(ORIGINAL_QUERY_SOURCE)
    need(len(queries)==22807 and len(previous["Coverage"])==233,"STABILIZATION_ORIGINAL_QUERY_COUNT")
    groups=exact_query_domain(queries,previous["Coverage"])
    symbols={x["Symbol"] for x in queries};origins={x["Origin"] for x in queries}
    all_names=[m["Name"] for m in source["Markets"]]
    markets=[m for m in source["Markets"] if m["Name"] in symbols]
    missing=sorted(symbols-set(all_names));extra=sorted(set(all_names)-symbols)
    need(len({m["Name"] for m in markets})==len(markets),"STABILIZATION_DUPLICATE_SOURCE_SYMBOL")
    query_identity_sha=hashlib.sha256(json.dumps(sorted((x["Identity"],x["Origin"],x["DecisionAt"],x["Symbol"],x["Side"],x["Target"])
        for x in queries),separators=(",",":")).encode()).hexdigest()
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
        key=lambda x:(x["Origin"],x["Symbol"],x["Side"])
        expected={(x["Symbol"],x["Target"]):x["FeatureSupported"] for x in previous["Coverage"]}
        group_parity=[dict(Symbol=k[0],Target=k[1],Queries=len(q),OriginalReportedSupport=expected[k],
            OldSupport=sum(key(x) in first for x in q),NewSupport=sum(key(x) in second for x in q),
            Changed=sum(first.get(key(x))!=second.get(key(x)) for x in q)) for k,q in sorted(groups.items())]
        feature=dict(Old=len(first),New=len(second),Changed=changed,OldOnly=first_only,NewOnly=second_only,
            Queries=len(queries),OldQuerySupport=sum(key(x) in first for x in queries),
            NewQuerySupport=sum(key(x) in second for x in queries),
            ChangedQueries=sum(first.get(key(x))!=second.get(key(x)) for x in queries),
            OriginalSupportReproduced=all(x["OriginalReportedSupport"]==x["OldSupport"] for x in group_parity),
            Coverage=group_parity)
    else:feature=None
    identical=valid and not missing and feature["Changed"]==feature["ChangedQueries"]==0 and feature["OriginalSupportReproduced"] and all(
        x["Status"]=="IDENTICAL" and not x["InvalidOperands"] for x in counts)
    result=dict(Study=p["Study"],OriginalEconomicCommit=PRICE_COMMIT,OriginalParserBlob=OLD_BLOB,
        Contract=numeric.VERSION,SourceSha256=SOURCE_SHA,OriginalQuerySymbols=sorted(symbols),
        OriginalQueryCommit=ORIGINAL_QUERY_COMMIT,OriginalQueryIdentitySha256=query_identity_sha,
        ExactOriginalQueryDomain=True,OriginalQueries=len(queries),OriginalOrigins=len(origins),
        AllPinnedSourceSymbols=sorted(all_names),SourceSymbols=sorted(m["Name"] for m in markets),
        MissingQuerySymbols=missing,AdditionalSourceSymbols=extra,Series=counts,FeatureParity=feature,
        IdenticalProjectionOnPinnedSource=identical,OriginalEconomicOutcomeUnchanged=None,
        OriginalEconomicOutcomeRecomputed=False,
        OriginalPoliciesReplayed=0,ForecastRefits=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        FundedPortfolioQualified=False)
    (out/"source-receipt.json").write_bytes((work/"source-receipt.json").read_bytes())
    write(out/"numeric-impact.json",result)
    print("STABILIZATION_NUMERIC_IMPACT",json.dumps(result),flush=True)

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","gap","numeric_readback"]);a.add_argument("--work",type=Path);a.add_argument("--out",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="gap":
        from .github_read_transport import configured_budget
        with configured_budget():gap(v.work,v.out)
    else:numeric_readback(v.work,v.out)
