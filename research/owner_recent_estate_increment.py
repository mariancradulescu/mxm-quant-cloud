"""Incremental closed-bar refresh of the authenticated common estate.
Keep original archives, packet identity, coverage and price/monetary authority separate.
"""
import argparse, hashlib, json, os, time
from datetime import datetime, timezone
from pathlib import Path
from . import owner_authentic_estate_overlay_benchmark as parent
from . import owner_annual_complete_monetary_readback as accepted
from . import owner_estate_incremental_context as overlay
from . import owner_estate_staged_recovery as staged
from . import owner_source_history_use as history
from . import owner_eer1_source as custody
from . import owner_annual_auth_cause_recovery as auth_proof
from . import source_history_universe as src
from . import owner_canonical_source_ingest as ingest
from . import owner_canonical_partition_checkpoint as cp
from . import owner_official_breadth_spans as spans
from . import owner_readonly_auth as auth
from .owner_confirmation_readiness import classify
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .ctrader_proto import OpenApiMessages_pb2 as m, OpenApiModelMessages_pb2 as e
from .custody_new import checked_public, derive_recipient
from .p05_safe_transport import P05ReadOnlyTransport
from .verified_research_cache import sha, seal_files
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .decode import need

REG=Path("ops/recent-estate-increment-20261215.json")
PLAN=Path("recent-estate-plan")
PRIVATE=Path("recent-estate-protected")
PUBLIC=Path("recent-estate-public")
CANON=Path("recent-estate-canonical")
DELTA=Path("recent-estate-delta-sealed")
STUDY="OWNER_RECENT_ESTATE_INCREMENT_1"
STAGE="RECENT_ESTATE_20261215"
GAP_TAIL=os.environ.get("MXM_RECENT_GAP_TAIL")=="1"
if GAP_TAIL:
    REG=Path("ops/recent-estate-gap-and-tail-20261215.json");STUDY="OWNER_RECENT_ESTATE_GAP_TAIL_2";STAGE="RECENT_ESTATE_GAP_TAIL_20261215"

def stamp(s):
    return int(datetime.fromisoformat(s).replace(tzinfo=timezone.utc).timestamp()*1000)

def registered():
    p=read(REG)
    if GAP_TAIL:
        need(p=={"Study":"OWNER_RECENT_ESTATE_GAP_TAIL_2","PriorCombinedCommit":"1b5a14e805300c77c3b0033b7e4542dfd1cc0315","PriorCombinedReceiptSHA256":"0d0cf5120f88311d2606f91dfc1b26ee802a8bb17b59a4196db56d66a2cf034e","PriorCaptureRun":49521113373,"GapUntil":"2026-12-09","From":"2026-12-15","UntilExclusive":"2026-12-15T12:00:00","Timeframes":["H1","M15"],"InventoryMarkets":111,"KnownGapSeries":218,"MaxWindowDays":21,"MaxRequests":520,"DeadlineSeconds":2400,"Scope":"VIEW","Exposure":"DEVELOPMENT_ONLY_NO_INDEPENDENT_CLAIM","Orders":0,"CloudActivated":False},"RECENT_GAP_TAIL_REGISTRATION")
        return p
    need(p=={"Study":"OWNER_RECENT_ESTATE_INCREMENT_1","From":"2026-12-09","UntilExclusive":"2026-12-15","Timeframes":["H1","M15"],"InventoryMarkets":111,"ParentSeries":701,"ParentBars":15641331,"BaseArtifact":15271737592,"OverlayArtifact":15276973849,"LatestKnownDatedTickRun":48741942948,"MaxRequests":224,"DeadlineSeconds":1200,"Scope":"VIEW","Exposure":"DEVELOPMENT_ONLY_NO_INDEPENDENT_CLAIM","Orders":0,"CloudActivated":False},"RECENT_ESTATE_REGISTRATION")
    return p

def owner_scope():
    need(os.environ.get("GITHUB_REPOSITORY")=="mariancradulescu/mxm-quant-cloud" and
        os.environ.get("GITHUB_EVENT_NAME")=="push" and os.environ.get("GITHUB_REF")=="refs/heads/main" and
        os.environ.get("GITHUB_ACTOR")=="mariancradulescu" and os.environ.get("GITHUB_ACTOR_ID")=="322088485" and
        os.environ.get("GITHUB_RUN_ATTEMPT")=="1","RECENT_ESTATE_OWNER_EVENT")

def tail_start(start, end, last):
    return min(end,max(start,last if last is not None else start))

def gap_targets(p,receipt):
    need(receipt["Study"]=="OWNER_RECENT_ESTATE_CONTEXT_CONSUMPTION_1" and receipt["SourceRun"]==p["PriorCaptureRun"] and
        receipt["NativeTargetSeries"]==222 and receipt["CanonicalDistinctRunnerRestored"] and receipt["OldSourcesUnmodified"] and
        receipt["Orders"]==0 and not receipt["CloudActivated"],"RECENT_GAP_PRIOR_AUTHORITY")
    rows=receipt["Series"];cut=stamp(p["GapUntil"]);start,end=stamp(p["From"]),stamp(p["UntilExclusive"])
    need(len(rows)==len({(x["Symbol"],x["Timeframe"]) for x in rows})==222 and len({x["Symbol"] for x in rows})==p["InventoryMarkets"] and
        sum((x["PriorTailToIncrementMs"] or 0)>0 for x in rows)==p["KnownGapSeries"],"RECENT_GAP_ROSTER")
    targets=[];width=p["MaxWindowDays"]*86400000
    for x in sorted(rows,key=lambda x:(x["Symbol"],x["Timeframe"])):
        need(x["Timeframe"] in p["Timeframes"] and x["DeltaFirstOpen"]>=cut,"RECENT_GAP_ORIGINAL_WINDOW")
        last=x["PriorLastClose"]
        # The previous broker request already covered [Dec9,Dec15).
        # Only query the disjoint older interval and the new closed tail.
        intervals=[]
        if last is not None and last<cut:
            intervals.extend((lo,min(lo+width,cut),"KNOWN_TAIL_GAP") for lo in range(last,cut,width))
        intervals.append((start,end,"NEW_CLOSED_TAIL"))
        for lo,hi,purpose in intervals:
            targets.append(dict(Symbol=x["Symbol"],Timeframe=x["Timeframe"],From=lo,UntilExclusive=hi,PriorLastClose=last,
                PriorSeriesSHA256=x["CombinedSha256"],PriorOrigin=x["PriorOrigin"],AlreadyCoveredTail=False,Purpose=purpose))
    need(len(targets)+1<=p["MaxRequests"] and len(targets)==len({(x["Symbol"],x["Timeframe"],x["From"],x["UntilExclusive"]) for x in targets}),
        "RECENT_GAP_REQUEST_BOUND")
    return targets

def gap_plan(work,p):
    work.mkdir(mode=0o700,parents=True,exist_ok=False);PLAN.mkdir()
    folder=work/"prior"
    got=accepted.restore_git(p["PriorCombinedCommit"],"evidence/recent-estate-context-consumption/",folder,"DURABLE_SHA256SUMS",
        required_prefixes=["combined-receipt.json"])
    need(got["combined-receipt.json"]==p["PriorCombinedReceiptSHA256"],"RECENT_GAP_PRIOR_EXACT")
    receipt=read(folder/"combined-receipt.json");targets=gap_targets(p,receipt)
    need(stamp(p["UntilExclusive"])<=int(time.time()*1000),"RECENT_GAP_CLOSED_CUTOFF")
    write(PLAN/"plan.json",dict(Study=STUDY,RunId=os.environ["GITHUB_RUN_ID"],RegistrationSHA256=sha(REG),
        ParentManifestSHA256=receipt["CombinedManifestSHA256"],Targets=targets,InventoryMarkets=p["InventoryMarkets"],
        ExistingParentRestored=True,PriorReceiptRestored=True,GlobalOtherArchiveAbsenceCertified=False,Orders=0,CloudActivated=False))
    print("RECENT_GAP_TAIL_PLAN",len(targets),flush=True)

def plan(work):
    p=registered();owner_scope()
    if GAP_TAIL:return gap_plan(work,p)
    work.mkdir(mode=0o700,parents=True,exist_ok=False);PLAN.mkdir()
    original=parent.check()
    need(original["Base"]["Artifact"]==p["BaseArtifact"] and overlay.OVERLAY["Id"]==p["OverlayArtifact"],
        "RECENT_ESTATE_PARENT_PINS")
    base,_=parent.restore(original,work,"Base")
    old=read(base/"reconciled-estate/manifest.json")
    verified_download(*overlay.PUBLIC,work/"overlay-public")
    delta=work/"overlay";sealed=staged.restore_artifact(overlay.OVERLAY,delta)
    proof=read(work/"overlay-public/overlay-receipt.json")
    manifest=read(delta/"source.json")
    need(proof==read(delta/"overlay-receipt.json") and manifest==read(work/"overlay-public/reconciled-overlay-manifest.json") and
        sha(delta/"source.json")==sealed["SourceSha256"]==proof["OverlayManifestSha256"] and
        len(manifest)==p["ParentSeries"] and sum(x["Rows"] for x in manifest)==p["ParentBars"],
        "RECENT_ESTATE_EXACT_PARENT")
    names=sorted({x["Symbol"] for x in manifest});need(len(names)==p["InventoryMarkets"],"RECENT_ESTATE_ROSTER")
    by={(x["Symbol"],x["Timeframe"]):x for x in manifest};prior={(x["Symbol"],x["Timeframe"]):x for x in old}
    changed={x["New"]["File"] for x in proof["ChangedSeries"]}
    start,end=stamp(p["From"]),stamp(p["UntilExclusive"])
    need(end<=int(time.time()*1000),"RECENT_ESTATE_CLOSED_DAY")
    targets=[]
    for symbol in names:
        for tf in p["Timeframes"]:
            item=by.get((symbol,tf));last=None
            if item:
                name=Path(item["File"]);need(name.name==str(name),"RECENT_ESTATE_SERIES_FILE")
                if item["File"] in changed:path=delta/"reconciled-estate"/name
                else:
                    need(prior[(symbol,tf)]==item,"RECENT_ESTATE_PARENT_SERIES")
                    path=base/"reconciled-estate"/name
                need(sha(path)==item["Sha256"],"RECENT_ESTATE_SERIES_SHA")
                data=read(path);bars=data["Bars"]
                need(data["Symbol"]==symbol and data["Timeframe"]==tf and len(bars)==item["Rows"] and
                    all(a["CloseAt"]<=b["OpenAt"] for a,b in zip(bars,bars[1:])), "RECENT_ESTATE_SERIES_IDENTITY")
                last=int(bars[-1]["CloseAt"]) if bars else None
                del data,bars
            lo=tail_start(start,end,last)
            targets.append(dict(Symbol=symbol,Timeframe=tf,From=lo,UntilExclusive=end,PriorLastClose=last,
                PriorSeriesSHA256=item["Sha256"] if item else None,AlreadyCoveredTail=lo==end))
    write(PLAN/"plan.json",dict(Study=STUDY,RunId=os.environ["GITHUB_RUN_ID"],RegistrationSHA256=sha(REG),
        ParentManifestSHA256=proof["OverlayManifestSha256"],Targets=targets,InventoryMarkets=len(names),
        ExistingParentRestored=True,GlobalOtherArchiveAbsenceCertified=False,Orders=0,CloudActivated=False))
    print("RECENT_ESTATE_PLAN",len(targets),sum(not x["AlreadyCoveredTail"] for x in targets),flush=True)

def load_plan():
    p=registered();v=read(PLAN/"plan.json")
    if GAP_TAIL:
        targets=v["Targets"];cut,start,end=stamp(p["GapUntil"]),stamp(p["From"]),stamp(p["UntilExclusive"])
        need(v["Study"]==STUDY and v["RunId"]==os.environ["GITHUB_RUN_ID"] and v["RegistrationSHA256"]==sha(REG) and
            v["PriorReceiptRestored"] and v["InventoryMarkets"]==p["InventoryMarkets"] and
            len(targets)+1<=p["MaxRequests"] and len(targets)==len({(x["Symbol"],x["Timeframe"],x["From"],x["UntilExclusive"]) for x in targets}) and
            sum(x["Purpose"]=="NEW_CLOSED_TAIL" for x in targets)==222 and
            all(x["Timeframe"] in p["Timeframes"] and not x["AlreadyCoveredTail"] and
                ((x["Purpose"]=="KNOWN_TAIL_GAP" and x["PriorLastClose"] is not None and
                  x["PriorLastClose"]<=x["From"]<x["UntilExclusive"]<=cut and x["UntilExclusive"]-x["From"]<=p["MaxWindowDays"]*86400000) or
                 (x["Purpose"]=="NEW_CLOSED_TAIL" and x["From"]==start and x["UntilExclusive"]==end)) for x in targets),
            "RECENT_GAP_PLAN_BINDING")
        return p,v
    need(v["Study"]==STUDY and v["RunId"]==os.environ["GITHUB_RUN_ID"] and v["RegistrationSHA256"]==sha(REG) and
        v["ExistingParentRestored"] and v["InventoryMarkets"]==p["InventoryMarkets"] and
        len(v["Targets"])==len({(x["Symbol"],x["Timeframe"]) for x in v["Targets"]})==p["InventoryMarkets"]*len(p["Timeframes"]) and
        all(x["Timeframe"] in p["Timeframes"] and x["UntilExclusive"]==stamp(p["UntilExclusive"]) and
            x["From"]==tail_start(stamp(p["From"]),x["UntilExclusive"],x["PriorLastClose"]) and
            x["AlreadyCoveredTail"]==(x["From"]==x["UntilExclusive"]) for x in v["Targets"]),"RECENT_ESTATE_PLAN_BINDING")
    return p,v

def collect(j,account,p,v):
    roster,_,status=j.query(m.ProtoOASymbolsListReq(ctidTraderAccountId=account,includeArchivedSymbols=True))
    bound=src.matching(roster,m.ProtoOASymbolsListRes,account)
    by={}
    if bound:
        for item in roster.symbol:by.setdefault(item.symbolName,[]).append(item.symbolId)
    rows=[];series={}
    for target in v["Targets"]:
        row=dict(target);rows.append(row)
        name,tf=target["Symbol"],target["Timeframe"]
        if target["AlreadyCoveredTail"]:
            row.update(Status="PARENT_TAIL_ALREADY_PRESENT",AcceptedRows=0);continue
        ids=by.get(name,[])
        if len(ids)!=1:
            row.update(Status="EXACT_SYMBOL_UNRESOLVED" if bound else "ROSTER_UNVERIFIED",AcceptedRows=0);continue
        lo,hi=target["From"],target["UntilExclusive"]
        q=m.ProtoOAGetTrendbarsReq(ctidTraderAccountId=account,symbolId=ids[0],period=getattr(e,tf),
            fromTimestamp=lo,toTimestamp=hi-1)
        res,at,state=j.query(q)
        state=classify(res,m.ProtoOAGetTrendbarsRes,account,state);values=[]
        row.update(InstrumentId=ids[0],SourceResponseAt=at,ResponseStatus=state)
        if state=="COMPLETE_RESPONSE":
            info,values=history.inspect_bars(q,res,at,closed_through=hi)
            row.update(Status=info["status"],Diagnostics=info)
            if info["status"] in ("CLOSED_ROWS_VERIFIED","NO_CLOSED_ROWS_WITHIN_WINDOW","EXPECTED_RESPONSE_WITH_EMPTY_SERIES"):
                if hasattr(j,"bars_witness"):j.bars_witness(q,values,at,hi)
        elif state=="PROVIDER_NO_QUOTES":
            row["Status"]=state
            if hasattr(j,"bars_witness"):j.bars_witness(q,[],at,hi)
        else:row["Status"]=state
        need(all(lo<=b[0]<b[1]<=hi for b in values),"RECENT_ESTATE_CLOSED_CLOCK")
        row["AcceptedRows"]=len(values)
        if values:
            if GAP_TAIL:series.setdefault(name+"/"+tf,[]).extend(values)
            else:series[name+"/"+tf]=values
    if GAP_TAIL:
        for values in series.values():
            values.sort();need(all(a[1]<=b[0] for a,b in zip(values,values[1:])),"RECENT_GAP_NONOVERLAP")
    return dict(RosterBound=bound,Rows=rows,Series=series,Orders=0,CloudActivated=False)

def capture():
    p,v=load_plan();owner_scope();rid=os.environ["GITHUB_RUN_ID"]
    need(not any(os.environ.get(k) for k in ("R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1",
        "R3_CUSTODY_PRIVATE_KEY_PEM","R3_GITHUB_OAUTH_WRITER_PRIVATE_KEY")),"RECENT_ESTATE_CREDENTIAL_SEPARATION")
    recipient=checked_public(Path("new-recipient-output"),rid);PRIVATE.mkdir()
    t=P05ReadOnlyTransport(response_timeout=20);observed=auth_proof.ObservedAuth(t,True);j=None
    receipt=dict(Study=STUDY,RunId=rid,PlanSHA256=sha(PLAN/"plan.json"),AuthRequests=observed.rows,
        AccountAuthenticated=False,ProviderViewScopeVerified=False,RefreshAttempted=False,Orders=0,CloudActivated=False)
    try:
        account=auth.authenticate(observed);need(src.original_account(account),"RECENT_ESTATE_ORIGINAL_ACCOUNT")
        receipt["AccountAuthenticated"]=receipt["ProviderViewScopeVerified"]=True
        src.MAX_REQUESTS=p["MaxRequests"];j=src.Journal(t,account);j.deadline=time.monotonic()+p["DeadlineSeconds"]
        result=collect(j,account,p,v)
        receipt["Sealed"]=custody.seal(PRIVATE/"source.sealed",dict(RunId=rid,PlanSHA256=receipt["PlanSHA256"],
            Packets=j.packets,Result=result),recipient,rid)
        receipt["SourceRequests"]=len(j.packets)
    except Exception as exc:
        receipt["FailureType"]=type(exc).__name__
        if j is not None:receipt["PartialSealed"]=custody.seal(PRIVATE/"partial.sealed",dict(RunId=rid,Packets=j.packets),recipient,rid)
    finally:
        t.close();write(PRIVATE/"receipt.json",receipt)

def verify(work,artifact,digest):
    p,v=load_plan();owner_scope();rid=os.environ["GITHUB_RUN_ID"];key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    work.mkdir(mode=0o700,parents=True,exist_ok=False);PUBLIC.mkdir()
    verified_download(artifact,int(rid),digest,work/"source")
    root=work/"source";rec=read(root/"receipt.json");write(PUBLIC/"auth-receipt.json",rec)
    need(rec["Study"]==STUDY and rec["RunId"]==rid and rec["PlanSHA256"]==sha(PLAN/"plan.json") and
        rec["AccountAuthenticated"] and rec["ProviderViewScopeVerified"] and not rec["RefreshAttempted"] and
        any(x["Stage"]=="ACCESS_TOKEN_ACCOUNT_LIST" and x.get("PermissionScope")=="VIEW" for x in rec["AuthRequests"]) and
        "Sealed" in rec and "FailureType" not in rec,"RECENT_ESTATE_AUTHENTIC_CAPTURE")
    data=custody.unpack(root,rec["Sealed"],key,rid)
    need(data["RunId"]==rid and data["PlanSHA256"]==rec["PlanSHA256"] and
        len(data["Packets"])==rec["SourceRequests"]<=p["MaxRequests"] and data["Packets"],"RECENT_ESTATE_PACKET_BINDING")
    account=src.decode(data["Packets"][0]["reqType"],data["Packets"][0]["req"]).ctidTraderAccountId
    need(src.original_account(account),"RECENT_ESTATE_READBACK_ACCOUNT")
    store=ingest.Store(work/"partitions",compact=True)
    j=ingest.Journal(data["Packets"],store,[artifact,int(rid),digest],"source.sealed")
    result=collect(j,account,p,v)
    need(result==data["Result"] and j.index==len(data["Packets"]) and result["RosterBound"],"RECENT_ESTATE_PACKET_PARITY")
    summary=store.finish()
    expected=sum(len(x) for x in result["Series"].values())
    need(expected==j.bars==sum(x["ObservationRecords"] for x in summary["PartitionReceipts"]) and expected>0,
        "RECENT_ESTATE_CANONICAL_OBSERVATIONS")
    source_authority=dict(SourceRun=rid,SourceArtifact=artifact,SourceSHA256=digest,PlanSHA256=rec["PlanSHA256"],
        ParentManifestSHA256=v["ParentManifestSHA256"],Rows=result["Rows"],HistoricalTariffsCertified=False,
        ExecutabilityCertified=False,IndependentConfirmation=False,NativeRuntimeInput=False)
    cp.seal_store(store.root,summary,CANON,key,rid,STAGE,[artifact],None,information_authority=source_authority)
    # Native research-compatible immutable overlay: reuse normalizer and exact
    # sealed-file format. No synthetic ticks, no alternative execution engine.
    view=work/"native";view.mkdir();manifest=[];files=[]
    for name,values in sorted(result["Series"].items()):
        symbol,tf=name.rsplit("/",1);bars,quality=spans.normalize_with_quarantine(values)
        if not bars:continue
        filename=hashlib.sha256((STUDY+"/"+name).encode()).hexdigest()+".json"
        f=view/filename;write(f,dict(Symbol=symbol,Timeframe=tf,Bars=bars))
        manifest.append(dict(Symbol=symbol,Timeframe=tf,File=filename,Sha256=sha(f),Rows=len(bars),Quarantine=quality,SourceFiles=1,
            FirstOpenAt=bars[0]["OpenAt"],LastCloseAt=bars[-1]["CloseAt"]))
        files.append((f,"reconciled-estate/"+filename))
    write(view/"source.json",manifest)
    files.append((view/"source.json","source.json"))
    pub,_=derive_recipient(key)
    seal_files(files,DELTA,pub,rid,STUDY,sha(view/"source.json"))
    write(PUBLIC/"manifest.json",manifest)
    write(PUBLIC/"summary.json",dict(Study=STUDY,Run=rid,Revision=os.environ["GITHUB_SHA"],SourceArtifact=artifact,SourceSHA256=digest,
        PlanSHA256=rec["PlanSHA256"],ParentManifestSHA256=v["ParentManifestSHA256"],CanonicalManifestSHA256=summary["ManifestSHA256"],
        CanonicalPartitions=summary["Partitions"],SourceRequests=j.index,RequestedTargets=len(v["Targets"]),
        VerifiedRawClosedBars=expected,NormalizedBars=sum(x["Rows"] for x in manifest),
        NativeDeltaManifestSHA256=sha(view/"source.json"),Rows=result["Rows"],OriginalSourcePacketsReprocessed=0,
        NewBrokerRequests=j.index,ReadbackBrokerRequests=0,SourceCaptureDistinctRunner=True,CanonicalRestoreCertified=False,
        InformationOnly=True,ExecutableOrFundedValueCertified=False,GlobalOtherArchiveAbsenceCertified=False,
        IndependentConfirmation=False,Orders=0,CloudActivated=False))
    print("RECENT_ESTATE_INCREMENT",j.index,expected,len(manifest),summary["Partitions"],flush=True)

def selftest():
    registered();auth_proof.check_manual_view()
    need([tail_start(10,20,x) for x in (None,5,10,15,20,25)]==[10,10,10,15,20,20],
        "RECENT_ESTATE_NO_PARENT_TAIL_RECOLLECTION")
    need(stamp("2026-12-15")-stamp("2026-12-09")==6*86400000,"RECENT_ESTATE_COMPLETE_DAY_WINDOW")
    if GAP_TAIL:
        p=registered();need(stamp(p["UntilExclusive"])-stamp(p["From"])==43200000 and stamp(p["GapUntil"])<stamp(p["From"]),"RECENT_GAP_DISJOINT_WINDOW")

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","plan","capture","verify"])
    a.add_argument("--work",type=Path);a.add_argument("--artifact",type=int);a.add_argument("--digest")
    v=a.parse_args()
    if v.stage=="check":selftest()
    elif v.stage=="plan":plan(v.work)
    elif v.stage=="capture":capture()
    else:verify(v.work,v.artifact,v.digest)
