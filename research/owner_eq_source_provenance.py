"""Acquisition provenance and cross-archive prefix availability.
No new quote calculation, source replay, price publication or broker request."""
import argparse,gzip,json,os,re
from bisect import bisect_left,bisect_right
from collections import defaultdict,Counter
from decimal import Decimal, InvalidOperation
from tempfile import TemporaryDirectory
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .custody import unseal_new
from .custody_new import derive_recipient
from .owner_frozen_risk_decimal_oracle import blob
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_estate_compact_observer_resume import StreamJson
from .funded_history_economic_development import verify_recovery_binding
from . import owner_frozen_risk_equity_stage_readback as original
from . import owner_frozen_lifecycle_cause_readback as lifecycle
from . import owner_authentic_funding_equity_source as base

STUDY="OWNER_EQ_ACQUISITION_PROVENANCE_1"
REG=Path("ops/eq-source-provenance-20261207.json")
OUT=Path("evidence/eq-source-provenance")
ROOT="evidence/frozen-equity-registry-cause"
HOUR=3600000
MAXAGE=345600000
class Bounded(StreamJson):
    def fill(self):
        chunk=self.stream.read(16384)
        if not chunk:self.eof=True
        else:self.buffer+=chunk

def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["SourceSha256"]==original.SOURCE and p["ProtocolSha256"]==original.PROTOCOL and
        p["PriorRun"]==47713334172 and p["UnknownEquity"]==17830 and p["PositionAppearances"]==22321 and p["MissingMarks"]==21146 and
        p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==p["Orders"]==p["EquityRestated"]==0 and
        not p["CloudActivated"] and not p["GlobalDrawdownCertified"],"EQ_PROVENANCE_REGISTRATION")
    return p

def restore(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();ref=p["PriorCommit"]
    raw=original.get(ROOT+"/summary.json",ref);need(blob(raw)==p["SummaryBlob"],"EQ_PROVENANCE_SUMMARY")
    d=json.loads(raw);(work/"prior-summary.json").write_bytes(raw)
    need(d["ProtectedValuationWitnessSha256"]==p["WitnessSha256"] and d["SourceSha256"]==original.SOURCE and
        d["OriginalPoliciesReplayed"]==d["SourceBrokerRequests"]==d["Orders"]==0 and not d["CloudActivated"],"EQ_PROVENANCE_PRIOR")
    raw=original.get(ROOT+"/protected/checkpoint-receipt.json",ref);need(blob(raw)==p["ReceiptBlob"],"EQ_PROVENANCE_RECEIPT")
    receipt=json.loads(raw);cipher=original.get(ROOT+"/protected/manifest.sealed",ref)
    need(original.digest(cipher)==receipt["ManifestCipherSha256"]==p["ManifestSha256"],"EQ_PROVENANCE_MANIFEST_SHA")
    m=json.loads(gzip.decompress(unseal_new(cipher,key,str(p["PriorRun"]))))
    need(m=={k:v for k,v in receipt.items() if k!="ManifestCipherSha256"} and m["Complete"] and
        m["RunId"]==str(p["PriorRun"]) and m["Study"]==d["Study"] and m["SourceSha256"]==original.SOURCE and
        m["ProtocolSha256"]==original.PROTOCOL and len(m["Files"])==1 and m["Orders"]==0 and not m["CloudActivated"],"EQ_PROVENANCE_MANIFEST")
    row=m["Files"][0];need(row["Path"]=="held-valuation-witnesses.json" and row["Sha256"]==p["WitnessSha256"],"EQ_PROVENANCE_WITNESS")
    lifecycle.restore_file(lambda name:original.get(ROOT+"/protected/"+name,ref),row,work/"witnesses.json",key,str(p["PriorRun"]))
    qdir=work/"queries";qdir.mkdir()
    pins=base.check()["LifecycleWitnesses"];need(pins==d["Binding"]["LifecycleWitnesses"],"EQ_PROVENANCE_QUERY_PINS")
    for x in pins:
        ref=x["Commit"];root="evidence/frozen-lifecycle-cause-readback/protected"
        public=json.loads(original.get(root+"/checkpoint-receipt.json",ref));cipher=original.get(root+"/manifest.sealed",ref)
        need(original.digest(cipher)==public["ManifestCipherSha256"]==x["ManifestSha256"],"EQ_PROVENANCE_QUERY_MANIFEST_SHA")
        m=json.loads(gzip.decompress(unseal_new(cipher,key,str(x["Run"]))))
        need(m=={k:v for k,v in public.items() if k!="ManifestCipherSha256"} and m["Complete"] and m["RunId"]==str(x["Run"]) and
            m["Study"]==lifecycle.STUDY and m["SourceSha256"]==original.SOURCE and m["ProtocolSha256"]==original.PROTOCOL and
            m["Orders"]==0 and not m["CloudActivated"],"EQ_PROVENANCE_QUERY_MANIFEST")
        row=next(y for y in m["Files"] if y["Path"]=="equity-queries.json")
        need(row["Sha256"]==x["EquitySha256"],"EQ_PROVENANCE_QUERY_HASH")
        lifecycle.restore_file(lambda name:original.get(root+"/"+name,ref),row,qdir/f"S{x['Cost']}-B{x['Book']}.json",key,str(x["Run"]))
    for label,folder in (("OriginalPublic","original"),("AcquisitionRecovery","coverage"),("AlternativeRegistry","alternative")):
        x=p[label];verified_download(x["Artifact"],x["Run"],x["ArchiveSha256"],work/folder)
    public,_=derive_recipient(key);(work/"recipient.pem").write_bytes(public)

def exact_price(v):
    need(not isinstance(v,bool) and isinstance(v,(str,int,Decimal)),"EQ_PRICE_TYPE")
    try: p=Decimal(v)
    except (InvalidOperation,ValueError): raise ValueError("EQ_PRICE_DECIMAL")
    need(p.is_finite() and p>0,"EQ_PRICE_DOMAIN")
    return p

def scan_alternative(path,demands,expected):
    # All rows counted, only demanded symbol/side and genuinely covered
    # clocks retained. Never extend beyond the proof's SearchThrough.
    clocks={k:sorted(v) for k,v in demands.items()}
    matches={};conflicts=set();count=0;fields={}
    with path.open(encoding="utf-8") as f:
        j=Bounded(f);j.consume("{")
        while True:
            name=j.value();j.consume(":")
            if name=="Rows":
                for x in j.array():
                    count+=1;k=x["Symbol"],x["Side"]
                    if k not in clocks:continue
                    w=x["Witness"];at=w["At"];end=w["SearchThrough"];start=w["SearchFrom"]
                    need(w["Status"]=="AUTHENTIC_LATEST_PREFIX" and w["PrefixNewestFirst"] and w["LeadingTimestampComplete"] and
                        0<=start<=at<=end and end-at<=MAXAGE and exact_price(w["Price"])>0 and re.fullmatch(r"[0-9a-fA-F]{64}",x["EvidenceSha256"]),
                        "EQ_PROVENANCE_ALTERNATIVE_PREFIX")
                    a=clocks[k];lo=bisect_left(a,at);hi=bisect_right(a,end)
                    for t in a[lo:hi]:
                        key=(*k,t);old=matches.get(key)
                        if old is not None and (old["Witness"]["At"],exact_price(old["Witness"]["Price"]))!=(at,exact_price(w["Price"])):
                            conflicts.add(key)
                        if old is None or end==t:matches[key]=x
                fields["Rows"]=count
            else:
                # The large member is Rows only. All other fields are metadata.
                fields[name]=j.value()
            if j.peek()=="}":j.consume("}");break
            j.consume(",")
        need(j.peek()=="","EQ_PROVENANCE_ALTERNATIVE_TRAILING")
    need(count==expected,"EQ_PROVENANCE_ALTERNATIVE_COUNT")
    for k in conflicts:matches.pop(k,None)
    return matches,conflicts,count

def acquisition_class(name,at,side,hours,earlier):
    hour=at//HOUR*HOUR
    row=hours.get((name,hour))
    state="NO_ACTIVE_HOUR_REQUEST_IN_MANIFEST" if row is None else row["SideEvidence"][side]["QuoteEvidence"]
    known=earlier.get((name,side),[])
    i=bisect_left(known,hour)
    earlier_hour=known[i-1] if i else None
    if earlier_hour is not None and earlier_hour+HOUR<at-MAXAGE:earlier_hour=None
    return state,earlier_hour

def evaluate(work):
    p=check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"EQ_PROVENANCE_NO_CREDENTIALS")
    need(sha(work/"witnesses.json")==p["WitnessSha256"] and blob((work/"prior-summary.json").read_bytes())==p["SummaryBlob"],"EQ_PROVENANCE_WITNESS_BINDING")
    old,manifest,names=verify_recovery_binding((work/"original/source.json").read_bytes(),(work/"coverage/recovery-receipt.json").read_bytes(),
        (work/"coverage/coverage-manifest.json").read_bytes(),(work/"coverage/gap-requests.json").read_bytes())
    hours={(x["Market"],x["HourUtcMs"]):x for x in manifest["ActiveHourCoverage"]}
    need(len(hours)==len(manifest["ActiveHourCoverage"]),"EQ_PROVENANCE_HOUR_ID")
    earlier=defaultdict(list)
    for (name,at),x in hours.items():
        for side in ("BID","ASK"):
            if x["SideEvidence"][side]["ObservedTicks"]>0:earlier[name,side].append(at)
    for a in earlier.values():a.sort()
    # Do not recreate any held valuation. Reuse its exact prior witness.
    witness={}
    with (work/"witnesses.json").open(encoding="utf-8") as f:
        j=Bounded(f)
        for x in j.array():
            if x["Mode"]!="COMPOSED_OFFICIAL_FX":continue
            m=x["Mark"];k=(x["Cost"],x["Id"],m["Symbol"],m["At"])
            need(k not in witness,"EQ_PROVENANCE_DUPLICATE_MARK");witness[k]=x
        need(j.peek()=="","EQ_PROVENANCE_WITNESS_TRAILING")
    demands=defaultdict(set);rows=[];counts=Counter();report=read(work/"prior-summary.json")
    used=set();queries=[]
    for pin in base.check()["LifecycleWitnesses"]:
        cost,book=pin["Cost"],pin["Book"];file=work/"queries"/f"S{cost}-B{book}.json"
        need(sha(file)==pin["EquitySha256"],"EQ_PROVENANCE_QUERY_BINDING")
        d=read(file);need(d["Id"]==original.BOOKS[book] and d["Cost"]==cost and d["HeldRosterMismatchCount"]==0,"EQ_PROVENANCE_QUERY_BOOK")
        counts["Equity"]+=len(d["Queries"])
        for q in d["Queries"]:
            need(q["Held"]==len(q["Positions"]),"EQ_PROVENANCE_HELD_ROSTER")
            qrows=[]
            for pos in q["Positions"]:
                at=q["At"];name=pos["Symbol"];k=(cost,d["Id"],name,at);x=witness[k];used.add(k);m=x["Mark"];status=m["Status"]
                counts["Positions"]+=1;counts[status]+=1
                if m.get("Quote") is not None:continue
                counts["Missing"]+=1
                own=next(v for v in x["Components"]["Symbols"] if v["Symbol"]==name)
                sides={"MISSING_BOTH_CLOSED_PREFIXES":["BID","ASK"],"MISSING_CLOSED_BID_PREFIX":["BID"],
                    "MISSING_CLOSED_ASK_PREFIX":["ASK"],"NO_FRESH_PAIR_AT_OPEN_OR_AMBIGUOUS_CLOCK":["BID","ASK"]}.get(status,[])
                record=dict(Cost=cost,Book=book,Symbol=name,At=at,PositionId=pos["PositionId"],Side=pos["Side"],
                    Status=status,VerifiedClosed=own["VerifiedClosed"],CalendarValid=own["CalendarValid"],Sides=[])
                for side in sides:
                    s=next(v for v in own["Sides"] if v["Side"]==side)
                    if status=="NO_FRESH_PAIR_AT_OPEN_OR_AMBIGUOUS_CLOCK" and (s["GridFresh"] or s["RegistryFresh"] or
                        s["TickWallAgeMs"] is not None and 0<=s["TickWallAgeMs"]<=30000):
                        continue
                    state,previous=acquisition_class(name,at,side,hours,earlier)
                    reason="CONFLICT" if s["TapeConflict"] or s["RegistryConflict"] else (
                        "COVERED_PREFIX_BUT_MARK_UNSUPPORTED" if s["TickCoveredPrefix"] or s["RegistryCoveredPrefix"] else
                        "NO_CERTIFIED_PREFIX_IN_TESTED_ADAPTER")
                    record["Sides"].append(dict(Side=side,QueryHourEvidence=state,PriorObservedCompleteHour=previous,
                        AdapterEvidence=reason,GridPresent=s["GridPresent"],GridObservedAt=s["GridObservedAt"]))
                    demands[name,side].add(at)
                rows.append(record);qrows.append(record)
            queries.append((cost,book,q["At"],qrows))
    need(used==set(witness) and counts["Equity"]==p["UnknownEquity"] and counts["Positions"]==p["PositionAppearances"] and
        counts["Missing"]==p["MissingMarks"],"EQ_PROVENANCE_EXACT_ROSTER")
    spec=p["AlternativeRegistry"];alt=work/"alternative"
    summary=read(alt/"remaining-source-summary.json");recent=read(alt/"recent-summary.json")
    need(summary["RunId"]==str(spec["Run"]) and summary["OriginalCaptureRun"]==45973360072 and
        summary["ProvenPrefixes"]==spec["ProvenPrefixes"] and summary["IncompleteSides"]==summary["MissingRequestWindows"]==0 and
        recent["Scope"]=="recent" and recent["OriginalPoliciesReplayed"]==recent["Orders"]==0 and not recent["CloudActivated"],"EQ_PROVENANCE_ALTERNATIVE_SOURCE")
    registry=alt/"verified-valuation-registry.json"
    matches,conflicts,n=scan_alternative(registry,demands,spec["ProvenPrefixes"])
    source_classes=Counter();adapter_classes=Counter();market_classes=Counter();group=defaultdict(Counter)
    for x in rows:
        k=x["Cost"],x["Book"];g=group[k];g["MissingMarks"]+=1
        g["VerifiedClosed"]+=bool(x["VerifiedClosed"])
        for s in x["Sides"]:
            key=x["Symbol"],s["Side"],x["At"];m=matches.get(key)
            s["AlternativeCoverage"]="CONFLICT" if key in conflicts else "NONE" if m is None else (
                "EXACT_QUERY_THROUGH" if m["Witness"]["SearchThrough"]==x["At"] else "WITHIN_AUTHENTIC_PROOF_INTERVAL")
            if m is not None:
                s["AlternativeWitness"]=m
                s["AlternativeFresh"]=x["At"]-m["Witness"]["At"]<=30000
            source_classes[s["QueryHourEvidence"]]+=1;adapter_classes[s["AdapterEvidence"]]+=1
            g["MissingSideAppearances"]+=1;g["AlternativeSideCandidates"]+=m is not None
            g["EarlierObservedHourWithinLookback"]+=s["PriorObservedCompleteHour"] is not None
        candidate=bool(x["Sides"]) and all(s["AlternativeCoverage"] not in ("NONE","CONFLICT") and
            (x["VerifiedClosed"] or s.get("AlternativeFresh",False)) for s in x["Sides"])
        # Coverage candidate, NOT mark restoration: original and new sources
        # can conflict, or cost/FX/calendar evidence can still be insufficient.
        x["AllMissingPrimarySidesCandidate"]=candidate
        g["AllMissingPrimarySidesCandidate"]+=candidate
        market_classes[x["Symbol"],x["Status"]]+=1
    all_candidates=sum(bool(q) and all(x["AllMissingPrimarySidesCandidate"] for x in q) for _,_,_,q in queries)
    short_without_bound=sum(any(x["Side"]<0 for x in q) for _,_,_,q in queries)
    OUT.mkdir(parents=True,exist_ok=True)
    file=work/"provenance-private.json";write(file,rows)
    m=seal_files([(file,Path("provenance-individual.json"))],OUT/"protected",(work/"recipient.pem").read_bytes(),
        os.environ["GITHUB_RUN_ID"],STUDY,original.SOURCE,protocol_sha=original.PROTOCOL)
    write(OUT/"summary.json",dict(Study=STUDY,Binding=p,OriginalAcquisitionScope=dict(Start=old["Start"],End=old["End"],
        Markets=names,RequestsVerified=old["Requests"],ActiveHourRows=len(hours),ManifestSha256=sha(work/"coverage/coverage-manifest.json")),
        OriginalRoster=dict(counts),DistinctMissingPrimarySideClocks=sum(map(len,demands.values())),AcquisitionHourEvidence=dict(source_classes),
        AdapterEvidence=dict(adapter_classes),ByBook=[dict(Cost=c,Book=b,**g) for (c,b),g in sorted(group.items())],
        ByMarketStatus=[dict(Symbol=n,Status=s,Appearances=v) for (n,s),v in sorted(market_classes.items())],
        AlternativeRegistryRows=n,AlternativeRegistrySha256=sha(registry),AlternativeDistinctSideCandidates=len(matches),AlternativeConflictingSideClocks=len(conflicts),
        EquityClocksWithAllMissingPrimarySideCandidates=all_candidates,UnknownEquityClocksWithMissingShortMark=short_without_bound,
        NoActiveHourRowDoesNotProveClosedOrNoQuotes=True,HourTickPresenceDoesNotProveInstantPrefix=True,
        CandidateCoverageIsNotMonetaryValuation=True,FiniteWorstCasePriceFxFeeBoundsCertified=False,GlobalHistoricalPeakUpperBoundCertified=False,
        ProtectedWitnessSha256=m["Files"][0]["Sha256"],OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,EquityRestated=0,
        GlobalDrawdownCertified=False,IndependentConfirmation=False))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","restore","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":
        check()
        with TemporaryDirectory() as d:
            p=Path(d)/"registry.json"
            def row(price,at,end):
                return {"Symbol":"X","Side":"BID","EvidenceSha256":"a"*64,"Witness":{"Status":"AUTHENTIC_LATEST_PREFIX","PrefixNewestFirst":True,"LeadingTimestampComplete":True,"SearchFrom":0,"At":at,"SearchThrough":end,"Price":price}}
            p.write_text(json.dumps({"Rows":[row("1.20",10,20),row("1.200",10,21),row("1.30",19,21)]}))
            m,c,n=scan_alternative(p,{("X","BID"):{9,10,18,19,21,22}},3)
            need(set(m)=={("X","BID",10),("X","BID",18)} and c=={("X","BID",19),("X","BID",21)} and n==3,"EQ_DECIMAL_PREFIX_TEST")
    elif v.stage=="restore":restore(v.work)
    else:evaluate(v.work)
