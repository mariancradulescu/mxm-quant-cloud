"""Recover only unproved official side windows for the exact held FX demand.
Reuse CURRENT tape and authenticated alternative registry before broker reads.
Protected raw packets and prices never enter the public receipt.
"""
import argparse, hashlib, os, struct, time
from pathlib import Path
from collections import defaultdict
from decimal import Decimal
from . import owner_information_sufficiency as current
from . import owner_eq_source_provenance as provenance
from . import owner_source_history_use as historical
from . import owner_annual_auth_cause_recovery as recovery
from . import owner_eur_rollover_continuity as roll
from . import owner_eer1_source as custody
from . import owner_readonly_auth as auth
from . import source_history_universe as src
from . import owner_canonical_source_ingest as ingest
from . import owner_canonical_partition_checkpoint as cp
from .canonical_tick_accessions import CanonicalTickAccessions
from .ctrader_proto import OpenApiMessages_pb2 as m, OpenApiModelMessages_pb2 as e
from .p05_safe_transport import P05ReadOnlyTransport
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody_new import checked_public
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need

REG=Path("ops/held-fx-bridge-recovery-20261211.json")
PLAN=Path("held-fx-plan")
OUT=Path("held-fx-protected")
PUBLIC=Path("held-fx-public")
CANON=Path("held-fx-canonical")
STUDY="OWNER_HELD_FX_BRIDGE_RECOVERY_1"
CLOCKS=[1794249413177,1794251761455,1794251761656,1794251762058]
NAMES=["USDJPY","EURJPY"]
SIDES=["BID","ASK"]
AGE=30000
GOOD={"VERIFIED_COMPLETE_PAGE","PROVIDER_NO_QUOTES"}

def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["SourceSha256"]==current.check()["SourceSha256"] and
        p["PriorDiagnostic"]==[16516715587,48770119595,"cab0f7252508f0505b5e36ce2426d9dea12346c63c066d18da6194ad4e6831e2"] and
        p["PriorRoster"]==[14922310335,45396314675,"d978b97e08d75a9ca92638c570d1ff77f9ceb300733244b0c9da2346a3c6faba"] and
        p["AlternativeRegistry"]==[15193665248,45983234609,"bc2135886c49dd8504c75141bad1f2794756f7dad145bb5663e593e66d9352e3"] and
        p["RegistryRows"]==3068616 and p["Clocks"]==CLOCKS and p["Bridge"]==NAMES and p["FreshnessMs"]==AGE and
        p["MaxRequests"]==100 and p["PageBudgetPerSideWindow"]==12 and p["Scope"]=="VIEW" and p["Orders"]==0 and
        not any(p[k] for k in ("RefreshAuthorized","CloudActivated","HistoricalBrokerConversionCertified")),"HELD_FX_REGISTRATION")
    recovery.check_manual_view()
    return p

def merge(spans):
    out=[]
    for a,b in sorted(spans):
        need(0<a<=b,"HELD_FX_INTERVAL")
        if out and a<=out[-1][1]+1:out[-1][1]=max(out[-1][1],b)
        else:out.append([a,b])
    return out

def subtract(lo,hi,spans):
    out=[];cursor=lo
    for a,b in merge(spans):
        if b<cursor:continue
        if a>hi:break
        if a>cursor:out.append([cursor,min(hi,a-1)])
        cursor=max(cursor,b+1)
        if cursor>hi:break
    if cursor<=hi:out.append([cursor,hi])
    return out

def desired():
    return merge([(t-AGE,t) for t in CLOCKS])

def pairs(path):
    if not path.exists():return
    need(path.stat().st_size%16==0,"HELD_FX_TAPE_WIDTH")
    with path.open("rb") as f:
        while block:=f.read(16*8192):
            yield from struct.iter_unpack("<qq",block)

def project(tape,symbol,side):
    prefix=hashlib.sha256(symbol.encode()).hexdigest()+"-"+side.lower()+"-"
    spans=[];ticks=[];files=[]
    windows=desired()
    for lane in ("full-session","eer1"):
        cov=tape/(prefix+lane+".coverage");raw=tape/(prefix+lane+".ticks")
        if not cov.exists() and not raw.exists():continue
        files.append(dict(Lane=lane,CoverageSHA256=sha(cov) if cov.exists() else None,
            TickSHA256=sha(raw) if raw.exists() else None))
        for a,b in pairs(cov):
            for lo,hi in windows:
                if a<=hi and b>=lo:spans.append([max(a,lo),min(b,hi)])
        for at,price in pairs(raw):
            if any(lo<=at<=hi for lo,hi in windows):
                need(price>0,"HELD_FX_RAW_PRICE");ticks.append([at,price])
    return dict(Symbol=symbol,Side=side,Spans=merge(spans),Rows=sorted(ticks),Files=files,Prefixes=[],Conflicts=[])

def witness(row,at):
    # Every usable latest observation has continuous evidence through the
    # decision clock. A later captured response is not a later market event.
    if at in row["Conflicts"]:return None,"REGISTRY_CONFLICT"
    xs=[(t,v) for t,v in row["Rows"] if at-AGE<=t<=at]
    spans=list(row["Spans"])
    for q in row["Prefixes"]:
        t=q["At"];end=q["Through"]
        if at-AGE<=t<=at<=end:
            # Contradiction is a blocker, not an invitation to select a price.
            if any(u>t or u==t and v!=q["Raw"] for u,v in xs):
                return None,"RAW_PREFIX_CONTRADICTION"
            xs.append((t,q["Raw"]));spans.append([t,at])
    if not xs:return None,"NO_FRESH_OBSERVATION"
    latest=max(t for t,_ in xs);values={v for t,v in xs if t==latest}
    if len(values)!=1:return None,"LATEST_TIMESTAMP_CONFLICT"
    if subtract(latest,at,spans):return None,"UNCOVERED_PREFIX"
    return (latest,next(iter(values))),"SUPPORTED"

def requests(rows):
    result=[]
    for row in rows:
        wanted=[]
        for at in CLOCKS:
            v,status=witness(row,at)
            if v is not None or status in ("REGISTRY_CONFLICT","RAW_PREFIX_CONTRADICTION","LATEST_TIMESTAMP_CONFLICT"):continue
            wanted.extend(subtract(at-AGE,at,row["Spans"]))
        for lo,hi in merge(wanted):
            result.append(dict(Symbol=row["Symbol"],Side=row["Side"],From=lo,Through=hi))
    return result

def owner():
    need(os.environ.get("GITHUB_EVENT_NAME")=="push" and os.environ.get("GITHUB_REF")=="refs/heads/main" and
        os.environ.get("GITHUB_RUN_ATTEMPT")=="1" and os.environ.get("GITHUB_ACTOR")=="mariancradulescu" and
        os.environ.get("GITHUB_ACTOR_ID")=="322088485","HELD_FX_OWNER")

def prepare():
    owner();p=check();run=os.environ["GITHUB_RUN_ID"];PLAN.mkdir(exist_ok=False)
    work=Path(os.environ["RUNNER_TEMP"])/"held-fx-reuse";work.mkdir(mode=0o700)
    verified_download(*p["PriorDiagnostic"],work/"diagnostic")
    diag=read(work/"diagnostic"/"summary.json")
    need(diag["Study"]=="OWNER_HELD_GAP_CAUSAL_READBACK_1" and
        diag["Statuses"]=={"QUOTE_ASSET_FX_UNAVAILABLE/USD":8} and
        sorted({x["At"] for x in diag["OriginalUnknownClockReports"]})==CLOCKS,"HELD_FX_DIAGNOSIS")
    verified_download(*p["PriorRoster"],work/"roster")
    rf=work/"roster"/"receipt.json"
    need(sha(rf)==historical.RECEIPT_SHA,"HELD_FX_ORIGINAL_ROSTER_HASH")
    roster=read(rf);need(roster["sourceBindingVerified"],"HELD_FX_ORIGINAL_ROSTER")
    identities={}
    for name in NAMES:
        matches=[x for x in roster["contractRoster"] if x["name"]==name]
        need(len(matches)==1,"HELD_FX_ORIGINAL_INSTRUMENT")
        identities[name]=matches[0]["symbolId"]
    need(len(set(identities.values()))==2,"HELD_FX_DISTINCT_ID")
    current.prepare(work/"current")
    now=Path(read(work/"current"/"binding.json")["Source"])
    need(sha(now)==p["SourceSha256"],"HELD_FX_SOURCE")
    rows=[project(now.parent/"verified-protection",n,s) for n in NAMES for s in SIDES]
    verified_download(*p["AlternativeRegistry"],work/"alternative")
    alt=work/"alternative";summary=read(alt/"remaining-source-summary.json");recent=read(alt/"recent-summary.json")
    need(summary["RunId"]==str(p["AlternativeRegistry"][1]) and summary["OriginalCaptureRun"]==45973360072 and
        summary["ProvenPrefixes"]==p["RegistryRows"] and summary["IncompleteSides"]==summary["MissingRequestWindows"]==0 and
        recent["Scope"]=="recent" and recent["OriginalPoliciesReplayed"]==recent["Orders"]==0 and not recent["CloudActivated"],
        "HELD_FX_ALTERNATIVE_SOURCE")
    demands={(n,s):set(CLOCKS) for n in NAMES for s in SIDES}
    found,conflicts,count=provenance.scan_alternative(alt/"verified-valuation-registry.json",demands,p["RegistryRows"])
    for row in rows:
        n,s=row["Symbol"],row["Side"]
        row["Conflicts"]=[t for t in CLOCKS if (n,s,t) in conflicts]
        for t in CLOCKS:
            w=found.get((n,s,t))
            if w is None:continue
            q=w["Witness"];raw=Decimal(q["Price"])*100000
            need(raw==raw.to_integral_value() and raw>0,"HELD_FX_PREFIX_WIRE_PRICE")
            row["Prefixes"].append(dict(At=q["At"],Through=q["SearchThrough"],Raw=int(raw),EvidenceSHA256=w["EvidenceSha256"]))
    plan=dict(Study=STUDY,RunId=run,RegistrationSha256=sha(REG),SourceSha256=p["SourceSha256"],
        Identity=identities,Clocks=CLOCKS,Requests=requests(rows),RegistryRowsScanned=count,
        PriorRosterSha256=sha(rf),KnownBefore=[dict(Symbol=x["Symbol"],Side=x["Side"],At=t,Status=witness(x,t)[1])
            for x in rows for t in CLOCKS],GlobalEstateExhaustive=False,Orders=0,CloudActivated=False)
    need(len(plan["Requests"])<=16,"HELD_FX_BOUNDED_REQUESTS")
    write(PLAN/"plan.json",plan)
    public=checked_public(Path("new-recipient-output"),run)
    ref=custody.seal(PLAN/"prior.sealed",dict(RunId=run,PlanSha256=sha(PLAN/"plan.json"),Rows=rows),public,run)
    write(PLAN/"prior-receipt.json",ref)
    print("HELD_FX_UNPROVED_SIDE_WINDOWS",len(plan["Requests"]),flush=True)

def load_plan(source_run=None):
    p=check();v=read(PLAN/"plan.json")
    need(v["Study"]==STUDY and v["RunId"]==(source_run or os.environ["GITHUB_RUN_ID"]) and v["RegistrationSha256"]==sha(REG) and
        v["SourceSha256"]==p["SourceSha256"] and v["Clocks"]==CLOCKS and v["RegistryRowsScanned"]==p["RegistryRows"] and
        set(v["Identity"])==set(NAMES) and len(set(v["Identity"].values()))==2 and len(v["Requests"])<=16 and
        all(x["Symbol"] in NAMES and x["Side"] in SIDES and any(a<=x["From"]<=x["Through"]<=b for a,b in desired()) for x in v["Requests"]) and
        v["Orders"]==0 and not v["CloudActivated"],"HELD_FX_PLAN")
    for n in NAMES:
        for s in SIDES:
            spans=[[x["From"],x["Through"]] for x in v["Requests"] if x["Symbol"]==n and x["Side"]==s]
            need(spans==merge(spans),"HELD_FX_PLAN_NO_OVERLAP")
    return p,v

def collect(j,account,p,v):
    trader,_,_=j.query(m.ProtoOATraderReq(ctidTraderAccountId=account))
    assets,_,_=j.query(m.ProtoOAAssetListReq(ctidTraderAccountId=account))
    roster,_,_=j.query(m.ProtoOASymbolsListReq(ctidTraderAccountId=account,includeArchivedSymbols=False))
    need(src.matching(trader,m.ProtoOATraderRes,account) and src.matching(assets,m.ProtoOAAssetListRes,account) and
        src.matching(roster,m.ProtoOASymbolsListRes,account) and "pepperstone" in trader.trader.brokerName.casefold(),"HELD_FX_CURRENT_ACCOUNT")
    codes={a.assetId:a.name for a in assets.asset};need(codes.get(trader.trader.depositAssetId)=="EUR","HELD_FX_EUR_ACCOUNT")
    for n,base in (("USDJPY","USD"),("EURJPY","EUR")):
        exact=[x for x in roster.symbol if x.symbolName==n]
        need(len(exact)==1 and exact[0].symbolId==v["Identity"][n] and
            codes.get(exact[0].baseAssetId)==base and codes.get(exact[0].quoteAssetId)=="JPY","HELD_FX_ACCOUNT_INSTRUMENT_BINDING")
    def query(q):
        res,at,status=j.query(q)
        if isinstance(res,m.ProtoOAErrorRes) and not src.matching(res,m.ProtoOAErrorRes,account):return None,at,status
        return res,at,status
    windows=[]
    for x in v["Requests"]:
        lo,hi=x["From"],x["Through"]
        rows,leaves=roll.tick_window(query,account,v["Identity"][x["Symbol"]],e.BID if x["Side"]=="BID" else e.ASK,
            lo,hi,[p["PageBudgetPerSideWindow"]])
        cursor=lo
        for a,b,*_ in sorted(leaves):
            need(a==cursor and a<=b<=hi,"HELD_FX_PAGE_COVERAGE");cursor=b+1
        need(cursor==hi+1,"HELD_FX_PAGE_PARTITION")
        windows.append(dict(**x,Rows=rows,Leaves=leaves))
    return dict(AccountAndInstrumentIdentityVerified=True,Windows=windows)

def capture():
    owner();p,v=load_plan();run=os.environ["GITHUB_RUN_ID"];OUT.mkdir(exist_ok=False)
    need(not any(os.environ.get(k) for k in ("R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CUSTODY_PRIVATE_KEY_PEM","R3_GITHUB_OAUTH_WRITER_PRIVATE_KEY")),"HELD_FX_CREDENTIAL_SEPARATION")
    recipient=checked_public(Path("new-recipient-output"),run)
    receipt=dict(Study=STUDY,RunId=run,PlanSha256=sha(PLAN/"plan.json"),AccountAuthenticated=False,
        ProviderViewScopeVerified=False,RefreshAttempted=False,Orders=0,CloudActivated=False,SourceRequests=0)
    if not v["Requests"]:
        receipt["SkippedBecauseExistingEvidenceSufficientOrCovered"]=True
        write(OUT/"receipt.json",receipt);return
    t=P05ReadOnlyTransport(response_timeout=20);observed=recovery.ObservedAuth(t,True);j=None
    receipt["AuthRequests"]=observed.rows
    try:
        account=auth.authenticate(observed);need(src.original_account(account),"HELD_FX_ORIGINAL_ACCOUNT")
        receipt["AccountAuthenticated"]=receipt["ProviderViewScopeVerified"]=True
        src.MAX_REQUESTS=p["MaxRequests"];j=src.Journal(t,account);j.deadline=time.monotonic()+300
        result=collect(j,account,p,v)
        receipt["Sealed"]=custody.seal(OUT/"source.sealed",dict(RunId=run,PlanSha256=receipt["PlanSha256"],Packets=j.packets,Result=result),recipient,run)
        receipt["SourceRequests"]=len(j.packets)
    except Exception as exc:
        receipt["FailureType"]=type(exc).__name__
        if j is not None:receipt["PartialSealed"]=custody.seal(OUT/"partial.sealed",dict(RunId=run,Packets=j.packets),recipient,run)
    finally:t.close();write(OUT/"receipt.json",receipt)

def verify(artifact,digest,source_run=None,retain_valuation=False):
    owner();run=os.environ["GITHUB_RUN_ID"];source_run=source_run or run
    p,v=load_plan(source_run);PUBLIC.mkdir(exist_ok=False)
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();receipt=read(OUT/"receipt.json")
    write(PUBLIC/"capture-receipt.json",receipt)
    need(receipt["RunId"]==source_run and receipt["PlanSha256"]==sha(PLAN/"plan.json") and
        receipt["Orders"]==0 and not receipt["CloudActivated"] and not receipt["RefreshAttempted"],"HELD_FX_CAPTURE_BINDING")
    prior=custody.unpack(PLAN,read(PLAN/"prior-receipt.json"),key,source_run)
    need(prior["RunId"]==source_run and prior["PlanSha256"]==receipt["PlanSha256"] and requests(prior["Rows"])==v["Requests"],"HELD_FX_PRIOR_PROJECTION")
    rows=prior["Rows"];store=None;windows=[];canonical=None;leaf_receipts=[]
    if v["Requests"]:
        need(receipt["AccountAuthenticated"] and receipt["ProviderViewScopeVerified"] and
            any(x["Stage"]=="ACCESS_TOKEN_ACCOUNT_LIST" and x.get("PermissionScope")=="VIEW" for x in receipt["AuthRequests"]) and
            "Sealed" in receipt and "FailureType" not in receipt,"HELD_FX_CAPTURE_AUTH")
        data=custody.unpack(OUT,receipt["Sealed"],key,source_run)
        need(data["RunId"]==source_run and data["PlanSha256"]==receipt["PlanSha256"] and len(data["Packets"])==receipt["SourceRequests"]<=p["MaxRequests"],"HELD_FX_PACKET_BINDING")
        account=src.decode(data["Packets"][0]["reqType"],data["Packets"][0]["req"]).ctidTraderAccountId
        need(src.original_account(account),"HELD_FX_READBACK_ACCOUNT")
        store=ingest.Store(Path(os.environ["RUNNER_TEMP"])/"held-fx-canonical-store",compact=True)
        j=ingest.Journal(data["Packets"],store,[int(artifact),int(source_run),digest],"source.sealed")
        result=collect(j,account,p,v)
        need(result==data["Result"] and j.index==len(data["Packets"]),"HELD_FX_PACKET_PARITY")
        windows=result["Windows"]
        for w in windows:
            row=next(x for x in rows if x["Symbol"]==w["Symbol"] and x["Side"]==w["Side"])
            row["Rows"].extend(w["Rows"]);row["Rows"].sort()
            row["Spans"]=merge(row["Spans"]+[[a,b] for a,b,status,*_ in w["Leaves"] if status in GOOD])
        for w in windows:
            for a,b,status,available,count in w["Leaves"]:
                if status not in GOOD:continue
                values=sorted(x for x in w["Rows"] if a<=x[0]<=b)
                need(len(values)==count,"HELD_FX_LEAF_COUNT")
                leaf_receipts.append(dict(InstrumentId=v["Identity"][w["Symbol"]],Symbol=w["Symbol"],Side=w["Side"],
                    From=a,Through=b,Count=count,SourceCaptureAt=available,MultisetSHA256=hashlib.sha256(src.canonical(values)).hexdigest()))
        summary=store.finish()
        need(j.ticks==sum(x["Count"] for x in leaf_receipts),"HELD_FX_CANONICAL_PACKET_COUNT")
        if summary["Partitions"]:
            canonical=cp.seal_store(store.root,summary,CANON,key,run,"HELD_FX_BRIDGE_20261211",[int(artifact)],None,
                information_authority=dict(SourceSHA256=p["SourceSha256"],PlanSHA256=receipt["PlanSha256"],
                    CaptureRun=source_run,HistoricalBrokerConversionCertified=False,NoRuntimeInput=True))
    else:need(receipt["SourceRequests"]==0 and receipt["SkippedBecauseExistingEvidenceSufficientOrCovered"],"HELD_FX_NO_REQUEST_SCOPE")
    reports=[];valuation=[]
    for at in CLOCKS:
        components={};report=[]
        for row in rows:
            val,status=witness(row,at)
            report.append(dict(Symbol=row["Symbol"],Side=row["Side"],Status=status,
                ObservedAt=val[0] if val else None,AgeMs=at-val[0] if val else None))
            if val is not None:components[row["Symbol"],row["Side"]]=val[1]
        complete=len(components)==4 and all(components[n,"ASK"]>=components[n,"BID"] for n in NAMES)
        # Directional conditional rate: USD sale uses USDJPY BID and
        # EUR purchase uses EURJPY ASK; debit uses reciprocal side. No mid.
        if complete:
            credit=Decimal(components["USDJPY","BID"])/components["EURJPY","ASK"]
            debit=Decimal(components["USDJPY","ASK"])/components["EURJPY","BID"]
            need(0<credit<=debit,"HELD_FX_SIGNED_CONVERSION")
        if complete:
            valuation.append(dict(At=at,Components=[dict(Symbol=n,Side=s,Raw=components[n,s],ObservedAt=next(x["ObservedAt"] for x in report if x["Symbol"]==n and x["Side"]==s)) for n in NAMES for s in SIDES],
                HistoricalBrokerConversionCertified=False))
        reports.append(dict(At=at,Components=report,CompleteConditionalRoute=complete,
            DirectionalBidAskIdentityVerified=complete,HistoricalBrokerConversionCertified=False,RatePublished=False))
    valuation_receipt=None
    if retain_valuation:
        from .custody_new import derive_recipient
        folder=Path("held-fx-valuation-protected");folder.mkdir(mode=0o700,exist_ok=False)
        public,_=derive_recipient(key)
        valuation_receipt=custody.seal(folder/"valuation.sealed",dict(Study=STUDY,RunId=run,CaptureRun=source_run,
            PlanSha256=receipt["PlanSha256"],SourceSha256=p["SourceSha256"],CaptureArtifact=int(artifact),
            CaptureArchiveSHA256=digest,InstrumentIdentity=v["Identity"],Clocks=valuation,
            HistoricalBrokerConversionCertified=False,Orders=0,CloudActivated=False),public,run)
        write(folder/"receipt.json",valuation_receipt)
    write(PUBLIC/"summary.json",dict(Study=STUDY,Run=run,CaptureRun=source_run,ValuationReceipt=valuation_receipt,PlanSha256=receipt["PlanSha256"],PriorDiagnostic=p["PriorDiagnostic"],
        OriginalSourcesScanned=["CURRENT_VERIFIED_PROTECTION","AUTHENTIC_ALTERNATIVE_PREFIX_REGISTRY"],RegistryRowsScanned=v["RegistryRowsScanned"],
        GlobalEstateExhaustive=False,RequestedSideWindows=len(v["Requests"]),SourceRequests=receipt["SourceRequests"],
        AcceptedTickRecords=sum(len(x["Rows"]) for x in windows),VerifiedLeaves=sum(sum(l[2] in GOOD for l in x["Leaves"]) for x in windows),
        Reports=reports,CompleteConditionalClocks=sum(x["CompleteConditionalRoute"] for x in reports),
        CanonicalCheckpoint=canonical,CanonicalLeafReceipts=leaf_receipts,OriginalPoliciesReplayed=0,RecoveredMarksApplied=False,PortfolioEvaluated=False,
        HistoricalBrokerConversionCertified=False,ContinuousDrawdownCertified=False,IndependentConfirmation=False,
        Orders=0,CloudActivated=False,RawPricesPublished=False))
    print("HELD_FX_COMPLETE_CONDITIONAL_CLOCKS",sum(x["CompleteConditionalRoute"] for x in reports),flush=True)

def readback(artifact,digest,public_artifact,public_digest):
    owner();p=check();run=os.environ["GITHUB_RUN_ID"];work=Path(os.environ["RUNNER_TEMP"])/"held-fx-distinct-readback";work.mkdir(mode=0o700)
    verified_download(int(public_artifact),int(run),public_digest,work/"public")
    report=read(work/"public"/"summary.json")
    need(report["Study"]==STUDY and report["Run"]==run and report["Orders"]==0 and not report["CloudActivated"],"HELD_FX_PUBLIC_SCOPE")
    summary=dict(Study=STUDY,Run=run,SummarySHA256=sha(work/"public"/"summary.json"),DistinctRunnerRestoreCertified=False,
        CommonConsumerExact=False,CanonicalLeaves=0,TickRecords=0,Orders=0,CloudActivated=False,HistoricalBrokerConversionCertified=False)
    if report["CanonicalCheckpoint"] is not None:
        verified_download(int(artifact),int(run),digest,work/"sealed")
        receipt=read(work/"sealed"/"receipt.json")
        need(receipt==report["CanonicalCheckpoint"],"HELD_FX_CANONICAL_RECEIPT")
        manifest=cp.restore_store(work/"sealed",work/"partitions",os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),run,
            "HELD_FX_BRIDGE_20261211",receipt["SourceArtifacts"])
        authority=manifest["InformationAuthority"]
        need(authority["SourceSHA256"]==p["SourceSha256"] and authority["PlanSHA256"]==report["PlanSha256"],"HELD_FX_CANONICAL_AUTHORITY")
        reader=CanonicalTickAccessions(work/"partitions");records=0
        for leaf in report["CanonicalLeafReceipts"]:
            v=reader.window(leaf["InstrumentId"],leaf["Side"],leaf["From"],leaf["Through"],receipt["SourceArtifacts"][0])
            need(v["Complete"] and len(v["Rows"])==leaf["Count"] and v["SourceCaptureAt"]==leaf["SourceCaptureAt"] and
                hashlib.sha256(src.canonical(v["Rows"])).hexdigest()==leaf["MultisetSHA256"],"HELD_FX_COMMON_CONSUMER_PARITY")
            records+=len(v["Rows"])
        need(records==report["AcceptedTickRecords"] and len(report["CanonicalLeafReceipts"])==report["VerifiedLeaves"],"HELD_FX_DISTINCT_COUNTS")
        summary.update(DistinctRunnerRestoreCertified=True,CommonConsumerExact=True,CanonicalLeaves=len(report["CanonicalLeafReceipts"]),TickRecords=records)
    else:
        need(not report["CanonicalLeafReceipts"] and report["AcceptedTickRecords"]==0,"HELD_FX_EMPTY_CANONICAL_SCOPE")
        summary["NoNewCompleteAccession"]=True
    dest=Path("evidence/held-fx-bridge-recovery");dest.mkdir(parents=True,exist_ok=False)
    (dest/"summary.json").write_bytes((work/"public"/"summary.json").read_bytes())
    write(dest/"readback.json",summary)

def selftest():
    check()
    need(subtract(1,10,[[2,4],[5,7],[9,9]])==[[1,1],[8,8],[10,10]],"HELD_FX_SUBTRACT")
    at=CLOCKS[0];row=dict(Rows=[[at-10,100],[at-10,100]],Spans=[[at-10,at]],Prefixes=[],Conflicts=[])
    need(witness(row,at)==((at-10,100),"SUPPORTED"),"HELD_FX_RAW_LITERAL")
    need(witness(dict(row,Rows=row["Rows"]+[[at-10,101]]),at)[0] is None,"HELD_FX_CONFLICT_LITERAL")
    need(witness(dict(row,Spans=[[at-10,at-1]]),at)[0] is None,"HELD_FX_COVERAGE_LITERAL")
    need(witness(dict(row,Rows=[[at+1,100]]),at)[0] is None,"HELD_FX_FUTURE_LITERAL")
    need(witness(dict(row,Rows=[[at-9,100]],Prefixes=[dict(At=at-10,Through=at,Raw=100)]),at)[1]=="RAW_PREFIX_CONTRADICTION",
        "HELD_FX_CROSS_SOURCE_CONFLICT_LITERAL")

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","plan","capture","verify","readback"])
    a.add_argument("--artifact");a.add_argument("--digest");a.add_argument("--public-artifact");a.add_argument("--public-digest");v=a.parse_args()
    if v.stage=="check":selftest()
    elif v.stage=="plan":prepare()
    elif v.stage=="capture":capture()
    elif v.stage=="verify":verify(v.artifact,v.digest)
    else:readback(v.artifact,v.digest,v.public_artifact,v.public_digest)
