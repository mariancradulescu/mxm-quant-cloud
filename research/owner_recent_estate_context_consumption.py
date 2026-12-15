"""Restore recent canonical partitions and consume verified native delta on old context.
New-window scoring only, no old economic policy replay, no execution authority from bars.
"""
import argparse,hashlib,os,subprocess
from collections import defaultdict
from decimal import Decimal
from tempfile import TemporaryDirectory
from pathlib import Path
from . import owner_authentic_estate_overlay_benchmark as parent
from . import owner_estate_incremental_context as overlay
from . import owner_estate_staged_recovery as staged
from . import owner_canonical_partition_checkpoint as cp
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .verified_research_cache import sha
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need

REG=Path("ops/recent-estate-context-consumption-20261215.json")
OUT=Path("evidence/recent-estate-context-consumption")
STUDY="OWNER_RECENT_ESTATE_CONTEXT_CONSUMPTION_1"
RECOVERY=Path("ops/recent-estate-context-decimal-recovery-20261215.json")
def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["SourceRun"]==49521113373 and p["From"]==1796774400000 and p["Until"]==1797292800000 and
        [p[k] for k in ("RawBars","CanonicalPartitions","NativeSeries","Markets")]==[37640,1332,222,111] and
        [p["Artifacts"][k]["Id"] for k in ("Source","Canonical","Receipt","Delta")]==[16869890893,16869276994,16868423249,16867923980] and
        all(len(x["Sha256"])==64 for x in p["Artifacts"].values()) and
        p["Orders"]==p["SourceBrokerRequests"]==p["OriginalPoliciesReplayed"]==0 and not p["CloudActivated"] and
        not p["IndependentConfirmation"],"RECENT_CONTEXT_REGISTRATION")
    if RECOVERY.exists():
        rec=read(RECOVERY)
        need(rec["RecoveryOf"]==49531757800 and rec["FailedRevision"]=="9f2a4baabae17af54ccd5ae324ca9f719354f0c6" and
            rec["FailedJob"]==152498053214 and rec["Cause"]=="EXACT_PRICE_DECIMAL_STRING_NUMERIC_COMPARISON" and
            rec["OriginalRegistrationGitBlob"]==subprocess.check_output(["git","hash-object",str(REG)],text=True).strip() and rec["Orders"]==rec["NewBrokerRequests"]==0 and
            not rec["BenchmarkRepeated"],"RECENT_CONTEXT_DECIMAL_RECOVERY_BINDING")
    return p
def fetch(p,role,dest):
    a=p["Artifacts"][role];verified_download(a["Id"],p["SourceRun"],a["Sha256"],dest)
def series(path,item):
    need(path.name==item["File"] and sha(path)==item["Sha256"],"RECENT_CONTEXT_SERIES_HASH")
    x=read(path);raw=x["Bars"];width={"H1":3600000,"M15":900000}[item["Timeframe"]]
    need(x["Symbol"]==item["Symbol"] and x["Timeframe"]==item["Timeframe"] and len(raw)==item["Rows"],"RECENT_CONTEXT_SERIES_IDENTITY")
    rows=[exact_bar(r,width) for r in raw]
    need(all(a["CloseAt"]<=b["OpenAt"] for a,b in zip(rows,rows[1:])),"RECENT_CONTEXT_SERIES_ORDER")
    return rows
def exact_price(v):
    need(type(v) in (str,int,Decimal),"RECENT_CONTEXT_EXACT_PRICE_TYPE")
    d=Decimal(v)
    need(d.is_finite() and d>0,"RECENT_CONTEXT_EXACT_PRICE_DOMAIN")
    return d
def exact_bar(r,width):
    # Source ZIP and individual series hashes have already been checked.
    # Convert only the view, without float, rounding or altering a source.
    # Mixed JSON decimal strings/numbers must compare by exact value.
    need(all(type(r[k]) is int for k in ("OpenAt","CloseAt","TickVolume")) and
        r["CloseAt"]-r["OpenAt"]==width and r["TickVolume"]>=0,"RECENT_CONTEXT_BAR_CLOCK_VOLUME")
    out=dict(r)
    for k in ("Open","High","Low","Close"):out[k]=exact_price(r[k])
    need(out["Low"]<=min(out["Open"],out["Close"])<=max(out["Open"],out["Close"])<=out["High"],
        "RECENT_CONTEXT_EXACT_OHLC_ORDER")
    return out
def combine(old,new):
    # Equal complete bars are deduplicated; conflicting or overlapping nominal
    # intervals are quarantined in the combined *view* only. Originals retained.
    by=defaultdict(list)
    for row in old+new:
        if row not in by[row["OpenAt"]]:by[row["OpenAt"]].append(row)
    bad={at for at,v in by.items() if len(v)>1}
    ordered=sorted(by);overlaps=0
    for a,b in zip(ordered,ordered[1:]):
        if max(x["CloseAt"] for x in by[a])>b:
            bad.update((a,b));overlaps+=1
    rows=[by[at][0] for at in ordered if at not in bad]
    need(all(a["CloseAt"]<=b["OpenAt"] for a,b in zip(rows,rows[1:])),"RECENT_CONTEXT_MERGED_ORDER")
    return rows,dict(OldRows=len(old),NewRows=len(new),CombinedRows=len(rows),
        ExactDuplicateRows=len(old)+len(new)-sum(len(v) for v in by.values()),ConflictingOrOverlappingOpenClocks=len(bad),
        AdjacentNominalOverlapPairs=overlaps,QuarantinedOpenClocks=sorted(bad))
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    fetch(p,"Receipt",work/"recent-public");q=read(work/"recent-public/summary.json")
    need(q["Study"]=="OWNER_RECENT_ESTATE_INCREMENT_1" and q["Run"]==str(p["SourceRun"]) and
        q["SourceArtifact"]==p["Artifacts"]["Source"]["Id"] and q["SourceSHA256"]==p["Artifacts"]["Source"]["Sha256"] and
        q["VerifiedRawClosedBars"]==p["RawBars"] and q["CanonicalPartitions"]==p["CanonicalPartitions"] and
        q["RequestedTargets"]==p["NativeSeries"] and q["ReadbackBrokerRequests"]==q["Orders"]==0 and not q["CloudActivated"],
        "RECENT_CONTEXT_ORIGINAL_RECEIPT")
    fetch(p,"Canonical",work/"canonical-cipher")
    m=cp.restore_store(work/"canonical-cipher",work/"canonical",key,str(p["SourceRun"]),"RECENT_ESTATE_20261215",[q["SourceArtifact"]])
    need(m["AggregateManifestSHA256"]==q["CanonicalManifestSHA256"] and len(m["Partitions"])==p["CanonicalPartitions"] and
        sum(x["ObservationRecords"] for x in m["Partitions"])==p["RawBars"] and
        m["InformationAuthority"]["SourceSHA256"]==q["SourceSHA256"] and m["InformationAuthority"]["Rows"]==q["Rows"],
        "RECENT_CONTEXT_DISTINCT_CANONICAL_READBACK")
    # Preserve the authenticated distinct-runner checkpoint receipt even
    # if a later combination or native evaluation fails.
    OUT.mkdir(parents=True,exist_ok=False);(OUT/"registration.json").write_bytes(REG.read_bytes())
    if RECOVERY.exists():(OUT/"recovery-registration.json").write_bytes(RECOVERY.read_bytes())
    write(OUT/"canonical-readback.json",dict(Study=STUDY,SourceRun=p["SourceRun"],SourceReceiptSha256=sha(work/"recent-public/summary.json"),
        CanonicalManifestSHA256=m["AggregateManifestSHA256"],CanonicalDistinctRunnerRestored=True,
        CanonicalPartitions=len(m["Partitions"]),CanonicalRawBars=p["RawBars"],CombinedContextEvaluated=False,
        Orders=0,CloudActivated=False,PriceInformationOnly=True))
    spec=dict(p["Artifacts"]["Delta"],RunId=p["SourceRun"])
    recent=work/"recent";sealed=staged.restore_artifact(spec,recent);delta=read(recent/"source.json")
    need(sealed["Study"]==q["Study"] and sealed["SourceSha256"]==q["NativeDeltaManifestSHA256"]==sha(recent/"source.json") and
        delta==read(work/"recent-public/manifest.json") and len(delta)==p["NativeSeries"] and sum(x["Rows"] for x in delta)==q["NormalizedBars"] and
        len({x["Symbol"] for x in delta})==p["Markets"],"RECENT_CONTEXT_NATIVE_DELTA_EXACT")
    oldreg=parent.check();base,_=parent.restore(oldreg,work,"Base")
    old=read(base/"reconciled-estate/manifest.json")
    verified_download(*overlay.PUBLIC,work/"overlay-public")
    prior=work/"overlay";priorseal=staged.restore_artifact(overlay.OVERLAY,prior)
    receipt=read(work/"overlay-public/overlay-receipt.json");manifest=read(prior/"source.json")
    need(receipt==read(prior/"overlay-receipt.json") and manifest==read(work/"overlay-public/reconciled-overlay-manifest.json") and
        sha(prior/"source.json")==priorseal["SourceSha256"]==receipt["OverlayManifestSha256"]==q["ParentManifestSHA256"] and
        len(manifest)==701 and sum(x["Rows"] for x in manifest)==15641331,"RECENT_CONTEXT_PARENT_EXACT")
    changed={x["New"]["File"] for x in receipt["ChangedSeries"]};oldby={(x["Symbol"],x["Timeframe"]):x for x in old}
    oldby2={(x["Symbol"],x["Timeframe"]):x for x in manifest if x["Timeframe"] in ("H1","M15")}
    newby={(x["Symbol"],x["Timeframe"]):x for x in delta}
    need(len(newby)==len(delta) and {x["Symbol"] for x in manifest}=={x["Symbol"] for x in delta},"RECENT_CONTEXT_ROSTER")
    view=work/"view";view.mkdir();derived=work/"derived";derived.mkdir()
    extra,deriveproof=overlay.derive_missing(prior,derived,manifest)
    extra_by={(x["Symbol"],x["Timeframe"]):x for x in extra}
    combined=[x for x in manifest if x["Timeframe"] not in ("H1","M15")];proof=[]
    for symbol,tf in sorted(set(oldby2)|set(newby)|set(extra_by)):
        k=(symbol,tf);item=oldby2.get(k);newitem=newby.get(k);deriveditem=extra_by.get(k)
        a=[];b=[];origin=None
        if item:
            if item["File"] in changed:path=prior/"reconciled-estate"/item["File"]
            else:
                need(oldby[k]==item,"RECENT_CONTEXT_UNCHANGED_PARENT")
                path=base/"reconciled-estate"/item["File"]
            a=series(path,item);origin="AUTHENTIC_PARENT"
        elif deriveditem:
            a=series(derived/deriveditem["File"],deriveditem);origin="COMPLETE_M5_DERIVATION"
        if newitem:
            b=series(recent/"reconciled-estate"/newitem["File"],newitem)
            need(all(p["From"]<=x["OpenAt"]<x["CloseAt"]<=p["Until"] for x in b),"RECENT_CONTEXT_DELTA_CLOSED_SCOPE")
        rows,details=combine(a,b)
        name=hashlib.sha256((STUDY+"/"+symbol+"/"+tf).encode()).hexdigest()+".json"
        f=view/name;write(f,dict(Symbol=symbol,Timeframe=tf,Bars=rows))
        combined.append(dict(Symbol=symbol,Timeframe=tf,File=name,Sha256=sha(f),Rows=len(rows)))
        prior_last=a[-1]["CloseAt"] if a else None;new_first=b[0]["OpenAt"] if b else None
        proof.append(dict(Symbol=symbol,Timeframe=tf,PriorOrigin=origin,PriorSeriesSha256=(item or deriveditem or {}).get("Sha256"),
            DeltaSeriesSha256=newitem["Sha256"] if newitem else None,CombinedSha256=sha(f),
            PriorLastClose=prior_last,DeltaFirstOpen=new_first,PriorTailToIncrementMs=max(0,p["From"]-prior_last) if prior_last is not None else None,
            PriorInteriorCalendarGapIntervals=sum(x["CloseAt"]<y["OpenAt"] for x,y in zip(a,a[1:])),
            CombinedInteriorCalendarGapIntervals=sum(x["CloseAt"]<y["OpenAt"] for x,y in zip(rows,rows[1:])),
            CalendarGapIsNotProofOfMissingProviderBar=True,**details))
    combined.sort(key=lambda x:(x["Symbol"],x["Timeframe"]))
    write(view/"manifest.json",combined)
    write(work/"proof.json",dict(Study=STUDY,SourceRun=p["SourceRun"],RegistrationSHA256=sha(REG),SourceReceiptSha256=sha(work/"recent-public/summary.json"),
        NativeDeltaManifestSHA256=q["NativeDeltaManifestSHA256"],OriginalParentManifestSHA256=q["ParentManifestSHA256"],
        CanonicalManifestSHA256=m["AggregateManifestSHA256"],CanonicalDistinctRunnerRestored=True,CanonicalPartitions=len(m["Partitions"]),
        CanonicalRawBars=p["RawBars"],NormalizedDeltaRows=q["NormalizedBars"],CombinedManifestSHA256=sha(view/"manifest.json"),
        CombinedSeries=len(combined),NativeTargetSeries=len(proof),Derivation=deriveproof,Series=proof,
        GlobalOtherArchiveOverlapCertified=False,MissingProviderBarInventoryCertified=False,OldSourcesUnmodified=True,
        NewBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False))
def evaluate(work):
    p=check();v=read(work/"proof.json");view=work/"view"
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN")) and
        v["RegistrationSHA256"]==sha(REG) and v["CombinedManifestSHA256"]==sha(view/"manifest.json"),
        "RECENT_CONTEXT_OFFLINE_BINDING")
    need(OUT.is_dir() and sha(OUT/"registration.json")==sha(REG) and
        read(OUT/"canonical-readback.json")["CanonicalManifestSHA256"]==v["CanonicalManifestSHA256"],
        "RECENT_CONTEXT_CANONICAL_PREPARATION_BINDING")
    write(OUT/"combined-receipt.json",v)
    subprocess.run(["dotnet","src/Mxm.PathResearch/bin/Release/net10.0/Mxm.PathResearch.dll","--estate-recent-context",
        str(view),str(OUT/"information.json"),str(p["From"]),str(p["Until"])],check=True)
    s=read(OUT/"information.json")
    need(s["Study"]==STUDY and s["ManifestSha256"]==v["CombinedManifestSHA256"] and s["EvaluatedSeries"]==v["NativeTargetSeries"] and
        s["EvaluatedMarkets"]==p["Markets"] and s["MaturedLabelClocksAcrossSeries"]>0 and s["PriceInformationOnly"] and
        not s["PortfolioEvaluated"] and not s["IndependentConfirmationCertified"] and s["Orders"]==0 and not s["CloudActivated"] and
        all(row["Phase"]=="RECENT_EXPOSED" for series in s["Results"] for row in series["Results"]),"RECENT_CONTEXT_NATIVE_CONSUMPTION")
    print("RECENT_ESTATE_NATIVE_CONTEXT_CONSUMED",s["EvaluatedMarkets"],s["EvaluatedSeries"],s["MaturedLabelClocksAcrossSeries"],flush=True)
def literal():
    check()
    string=dict(OpenAt=0,CloseAt=3600000,Open="9.123456789012345678901",High="11",Low="9",Close="10",TickVolume=2)
    numeric=dict(string,Open=Decimal("9.123456789012345678901"),High=11,Low=9,Close=10)
    with TemporaryDirectory() as d:
        path=Path(d)/"series.json";write(path,dict(Symbol="S",Timeframe="H1",Bars=[string]))
        digest=sha(path);row=series(path,dict(File=path.name,Sha256=digest,Symbol="S",Timeframe="H1",Rows=1))[0]
        need(row==exact_bar(numeric,3600000) and sha(path)==digest,"RECENT_CONTEXT_MIXED_REPRESENTATION_EXACT")
        result,details=combine([row],[exact_bar(numeric,3600000)])
        need(result==[row] and details["ExactDuplicateRows"]==1 and not details["ConflictingOrOverlappingOpenClocks"],
            "RECENT_CONTEXT_SEMANTIC_DUPLICATE_EXACT")
        try:exact_bar(dict(string,Low="12"),3600000)
        except Exception:pass
        else:raise ValueError("RECENT_CONTEXT_MALFORMED_OHLC_NOT_REJECTED")
    a=dict(OpenAt=0,CloseAt=10,Close=1);b=dict(OpenAt=10,CloseAt=20,Close=2);c=dict(OpenAt=10,CloseAt=20,Close=3)
    v,p=combine([a,b],[a,c]);need(v==[a] and p["ExactDuplicateRows"]==1 and p["ConflictingOrOverlappingOpenClocks"]==1,
        "RECENT_CONTEXT_DUPLICATE_AND_CONFLICT")
    v,p=combine([a],[dict(OpenAt=5,CloseAt=15,Close=2)]);need(not v and p["ConflictingOrOverlappingOpenClocks"]==2,
        "RECENT_CONTEXT_NOMINAL_OVERLAP")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":literal()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
