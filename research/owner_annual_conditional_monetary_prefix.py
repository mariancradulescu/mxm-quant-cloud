"""Declared current-terms monetary replay of an incremental annual prefix.
Original prices and forecasts stay protected and unchanged. No broker requests.
"""
import argparse,collections,datetime,gzip,hashlib,heapq,json,os,shutil,sqlite3,struct,subprocess
from pathlib import Path
from decimal import Decimal
from io import StringIO
from . import owner_annual_ag_quote_decomposition as ag
from . import owner_canonical_annual_quote_information as q
from . import owner_canonical_source_store as core
from . import owner_canonical_annual_increment as inc
from . import owner_annual_h1_adaptive_prediction as h1
from . import owner_estate_staged_recovery as staged
from . import custody
from .custody_new import derive_recipient
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .decode import need
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .verified_research_cache import sha
REG=Path("ops/annual-conditional-monetary-prefix-20261212.json")
RECOVERY=Path("ops/annual-conditional-monetary-decimal-recovery-20261212.json")
NUMERIC_RECOVERY=Path("ops/annual-conditional-monetary-numeric-recovery-20261212.json")
OUT=Path("evidence/annual-conditional-monetary-prefix")
SEALED=Path("annual-conditional-monetary-protected")
DAY=86400000
STUDY="OWNER_ANNUAL_CONDITIONAL_MONETARY_PREFIX_1"
def positive_decimal(value):
    if value is None or isinstance(value,bool):return False
    need(isinstance(value,(int,str,Decimal)),"MONETARY_SOURCE_DECIMAL_REPRESENTATION")
    number=Decimal(value)
    need(number.is_finite(),"MONETARY_SOURCE_NONFINITE_DECIMAL")
    return number>0

def frozen_json(stream):
    value=json.load(stream,parse_float=Decimal)
    def walk(v):
        need(not isinstance(v,float),"FROZEN_BINARY_FLOAT_FORBIDDEN")
        if isinstance(v,dict):
            for x in v.values():walk(x)
        elif isinstance(v,list):
            for x in v:walk(x)
    walk(value)
    return value

def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["SourceSha256"]=="8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4" and
        p["From"]==1727740800000 and p["Until"]==1728950400000 and p["FreshnessMs"]==30000 and
        p["OriginalForecastsRefitted"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        p["MonetaryDomain"]=="DECLARED_CURRENT_TERMS_MODEL_REPLAY" and
        p["Books"]==["ENTRY_AND_PROTECTION","ECONOMIC_MANAGEMENT"] and p["InitialCapitalEur"]==300 and
        not p["HistoricalBrokerAuthorityCertified"] and not p["AnnualQualification"] and
        p["PoliciesRegisteredBeforeOutcomes"],"ANNUAL_MONETARY_REGISTRATION")
    if RECOVERY.exists():
        r=read(RECOVERY)
        need(r["RecoveryOf"]==dict(Run=48937292567,Revision="689f5ec30e54b48628554cb71ce44a9afa62f92d",Cause="BINARY_FLOAT_READ_OF_FROZEN_DECIMALS") and
            r["OriginalForecastsRefitted"]==r["SourceBrokerRequests"]==r["Orders"]==0 and not r["EconomicProtocolChanged"],"MONETARY_DECIMAL_RECOVERY_BINDING")
    if NUMERIC_RECOVERY.exists():
        n=read(NUMERIC_RECOVERY)
        need(n["RecoveryOf"]==48939147450 and n["Revision"]=="cdee380faa7ee710b8a451c24fe4c08fad59f17b" and
            n["Cause"]=="ORIGINAL_DECIMAL_STRING_COMPARED_WITH_INT_IN_AUTHORITY_MATRIX" and not n["EconomicProtocolChanged"],"MONETARY_NUMERIC_RECOVERY_BINDING")
    need(positive_decimal("0.001") and positive_decimal(Decimal("0.001")) and not positive_decimal(None) and
        not positive_decimal("0") and not positive_decimal(False),"SOURCE_DECIMAL_STRING_PREFLIGHT")
    sample="0.1234567890123456789012345678"
    need(frozen_json(StringIO(sample))==Decimal(sample),"EXACT_FROZEN_DECIMAL_PREFLIGHT")
    return p
def restore_metadata(work,key,p,load_source=True):
    spec=staged.monetary_resume()["Artifacts"]["PreparedSource"];folder=work/"metadata-cipher"
    verified_download(spec["Id"],spec["RunId"],spec["Sha256"],folder)
    receipt=read(folder/"checkpoint-receipt.json")
    cipher=(folder/"manifest.sealed").read_bytes()
    need(sha(folder/"manifest.sealed")==receipt["ManifestCipherSha256"],"ANNUAL_TERMS_MANIFEST_CIPHER")
    manifest=json.loads(gzip.decompress(custody.unseal_new(cipher,key,str(spec["RunId"]))))
    need(manifest=={k:v for k,v in receipt.items() if k!="ManifestCipherSha256"} and manifest["Complete"] and
        manifest["SourceSha256"]==p["SourceSha256"] and manifest["RunId"]==str(spec["RunId"]) and
        manifest["ExpectedFiles"]==len(manifest["Files"]),"ANNUAL_TERMS_SOURCE_MANIFEST")
    selected=[r for r in manifest["Files"] if r["Path"]=="source.json"];need(len(selected)==1,"ANNUAL_TERMS_SOURCE_REQUIRED")
    row=selected[0];target=work/"captured-source.json";digest=hashlib.sha256();offset=0
    with target.open("xb") as f:
        for part in row["Parts"]:
            need(Path(part["File"]).name==part["File"] and part["Offset"]==offset,"ANNUAL_TERMS_PART_PATH")
            raw=(folder/part["File"]).read_bytes()
            need(hashlib.sha256(raw).hexdigest()==part["CipherSha256"],"ANNUAL_TERMS_PART_CIPHER")
            clear=gzip.decompress(custody.unseal_new(raw,key,str(spec["RunId"])))
            need(len(clear)==part["Bytes"] and hashlib.sha256(clear).hexdigest()==part["PlainSha256"],"ANNUAL_TERMS_PART_PLAIN")
            f.write(clear);digest.update(clear);offset+=len(clear)
    need(offset==row["Bytes"] and digest.hexdigest()==row["Sha256"]==p["SourceSha256"],"ANNUAL_TERMS_SOURCE_IDENTITY")
    source=read(target) if load_source else target;shutil.rmtree(folder)
    return source,dict(Artifact=spec,SourceSha256=p["SourceSha256"],SelectedFiles=1,SourceFiles=len(manifest["Files"]),
        RawProtectionTapesRestored=False,OriginalSourceUnchanged=True)
def side(parents,key,work,identifier,which,day,metrics,ordinal):
    d=q.domain(identifier,which);name=core.digest(core.canon([d,day]));history=parents.rows.get(name)
    if not history:return [],[]
    row,folder,run=history[-1];target=work/(name+".sqlite3");inc.restore_part(folder,row,key,run,target)
    metrics["RestoredSidePartitions"]+=1
    try:
        with sqlite3.connect(target.resolve().as_uri()+"?mode=ro",uri=True) as db:
            need(json.loads(db.execute("SELECT identity FROM domain").fetchone()[0])==[d,day],"MONETARY_TICK_DOMAIN")
            part=core.Partition.__new__(core.Partition);part.db=db;part.domain=d;part.day=day;part.compact=True
            records=db.execute("SELECT id,lo,hi,complete FROM accessions ORDER BY id").fetchall()
            values=[];count=0
            for accession,_,_,_ in records:
                ticks=part.read(accession);count+=len(ticks);values.extend(ticks)
            need(count==row["ObservationRecords"],"MONETARY_TICK_ACTUAL_COUNT")
            metrics["ObservationRecordsDecoded"]+=count
            values.sort();result=[];last=None;price=None
            for t,v in values:
                need(type(t) is int and type(v) is int and v>0 and day<=t<day+DAY,"MONETARY_TICK_EXACT")
                if t!=last:
                    if last is not None:result.append((last,ordinal,0 if which=="BID" else 1,price))
                    last=t;price=v
                elif price!=v:price=0;metrics["ConflictingLatestGroups"]+=1
            if last is not None:result.append((last,ordinal,0 if which=="BID" else 1,price))
            metrics["EconomicTimestampGroups"]+=len(result)
            return result,core.union([[a,b] for _,a,b,c in records if c])
    finally:target.unlink()
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    if RECOVERY.exists():(OUT/"execution-recovery.json").write_bytes(RECOVERY.read_bytes())
    if NUMERIC_RECOVERY.exists():(OUT/"numeric-recovery.json").write_bytes(NUMERIC_RECOVERY.read_bytes())
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    source,source_receipt=restore_metadata(work,key,p)
    h1.prepare(work/"h1")
    forecasts=work/"forecasts";pin=p["Forecasts"];verified_download(*pin,forecasts)
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=forecasts,check=True)
    records=[]
    for f in sorted(forecasts.glob("forecast-receipts*.json.gz")):
        with gzip.open(f,"rt") as g:records.extend(frozen_json(g))
    need(records and len({(r["Symbol"],r["At"],r["H"],r["Target"]) for r in records})==len(records),"MONETARY_FROZEN_FORECAST_IDENTITY")
    # Keep exact original records and warmup forecasts; fitting is never repeated.
    write(work/"frozen.json",[r for r in records if r["At"]<p["Until"]])
    roster=q.roster(work,key);symbols=sorted(roster);terms=[];matrix=[]
    by={e["Market"]["Name"]:e for e in source["Markets"]}
    for symbol in symbols:
        e=by.get(symbol);d=None if e is None else e["Market"].get("DatedDevelopment")
        actual=None if e is None else e.get("TermsAcquiredAt")
        if d is not None and type(actual) is int and actual>0:
            # Recover acquisition time from its separately preserved original field.
            # Do not mutate the immutable source or call its projected date historical.
            original=d["Contract"]["ObservedAtUtcMs"];d=dict(d,Contract=dict(d["Contract"],ObservedAtUtcMs=actual))
            terms.append(dict(Symbol=symbol,SourceProjectedAt=original,SourceAcquiredAt=actual,Terms=d))
            for field in ("Contract","MinimumUnits","VolumeStep","Commission","Margin","Financing","TradingMode","SessionCalendar","Leverage"):
                c=d["Contract"]
                available={"Contract":True,"MinimumUnits":positive_decimal(c.get("MinimumUnits")),
                    "VolumeStep":positive_decimal(c.get("VolumeStepUnits")),"Commission":c.get("PreciseRateWire") is not None and c.get("CommissionType") is not None,
                    "Margin":bool(d.get("Margin")),"Financing":all(c.get(k) is not None for k in ("SwapCalculationType","LongSwap","ShortSwap","SwapPeriodHours","SwapTimeUtcMinute")),
                    "TradingMode":d.get("TradingMode") is not None,"SessionCalendar":False,"Leverage":False}[field]
                status="AVAILABLE_DECLARED_CURRENT_TERMS_MODEL" if available else "NOT_INTEGRATED_OR_UNAVAILABLE_IN_CONSUMED_SOURCE"
                matrix.append(dict(Symbol=symbol,From=p["From"],Until=p["Until"],Field=field,
                    SourceSha256=p["SourceSha256"],SourceObservedAt=actual,State=status,
                    HistoricalApplicability="UNKNOWN_NOT_RETROACTIVELY_CERTIFIED"))
        else:matrix.append(dict(Symbol=symbol,Field="Contract",State="NOT_AVAILABLE_IN_CONSUMED_SOURCE_NOT_GLOBAL_ABSENCE"))
    write(work/"terms.json",terms);write(OUT/"monetary-authority-matrix.json",matrix);write(OUT/"terms-provenance.json",source_receipt)
    # This is a new monetary consumer: only selected prefix partitions are decoded.
    parents,_=ag.load(work,key,ag.check());metrics=collections.Counter();coverage=[]
    binary=work/"ticks.bin"
    with binary.open("xb") as f:
        for day in range(p["From"],p["Until"],DAY):
            streams=[]
            for ordinal,symbol in enumerate(symbols):
                for which in ("BID","ASK"):
                    values,intervals=side(parents,key,work,roster[symbol],which,day,metrics,ordinal)
                    streams.append(iter(values));coverage.append(dict(Symbol=symbol,Side=which,Day=day,Intervals=intervals))
            last=-1
            for at,symbol,which,price in heapq.merge(*streams):
                need(at>=last,"MONETARY_TICK_MERGE_CLOCK");last=at
                f.write(struct.pack("<qiBq",at,symbol,which,price))
            write(OUT/"prepare-progress.json",dict(DaysCompleted=(day-p["From"])//DAY+1,Metrics=dict(metrics),Complete=False))
            print("MONETARY_PREFIX_DAY",day,flush=True)
    write(work/"coverage.json",coverage);write(work/"symbols.json",symbols)
    manifest=dict(Study=STUDY,RegistrationSha256=sha(REG),From=p["From"],Until=p["Until"],
        DeclaredAt=p["DeclaredAt"],FreshnessMs=p["FreshnessMs"],SourceSha256=p["SourceSha256"],
        Symbols=symbols,Metrics=dict(metrics),Files={n:sha(work/n) for n in ("terms.json","frozen.json","ticks.bin","coverage.json")},
        H1="h1/source.json",H1Sha256=sha(work/"h1/source.json"),Orders=0)
    write(work/"manifest.json",manifest);write(OUT/"input-binding.json",manifest)
    write(OUT/"prepare-progress.json",dict(Complete=True,Metrics=dict(metrics)))
    for stage in "ABCDEFG":shutil.rmtree(work/("checkpoint-"+stage))
    # No protected source is put into the public evidence tree.
def evaluate(work):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"MONETARY_PREFIX_CREDENTIAL_FREE")
    m=read(work/"manifest.json")
    need(m["RegistrationSha256"]==sha(REG) and all(sha(work/n)==s for n,s in m["Files"].items()) and
        sha(work/m["H1"])==m["H1Sha256"],"MONETARY_PREFIX_INPUT_PREFLIGHT")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll",str(work),str(OUT)],check=True)
    s=read(OUT/"summary.json")
    need(s["Study"]==STUDY and len(s["Books"])==2 and s["Orders"]==0 and
        not s["AnnualQualification"] and not s["HistoricalBrokerAuthorityCertified"],"MONETARY_PREFIX_RESULT_SCOPE")
def seal(work):
    # Independent of the public verifier: keep genuine partial and complete ledgers.
    if not (work/"protected").exists():return
    SEALED.mkdir(mode=0o700,exist_ok=False);rid=os.environ["GITHUB_RUN_ID"]
    public,_=derive_recipient(os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode())
    rows=[]
    for f in sorted((work/"protected").iterdir()):
        if not f.is_file():continue
        raw=gzip.compress(f.read_bytes(),mtime=0);target=SEALED/(f.name+".sealed")
        target.write_bytes(custody.seal_new(raw,public,rid))
        rows.append(dict(File=target.name,SourceFile=f.name,SourceSha256=sha(f),PlainSha256=hashlib.sha256(raw).hexdigest(),CipherSha256=sha(target)))
    write(SEALED/"receipt.json",dict(Study=STUDY,RunId=rid,Files=rows,Complete=(OUT/"summary.json").exists(),Orders=0))
def verify():
    from decimal import Decimal
    for book in ("ENTRY_AND_PROTECTION","ECONOMIC_MANAGEMENT"):
        path=OUT/(book+"-money.json");rows=read(path);cash=Decimal(300);peak=Decimal(300);dd=Decimal(0)
        for r in rows:
            need(r["CashBefore"]==cash,"MONETARY_PUBLIC_CASH_BEFORE")
            cash+=r["CashDelta"]
            need(r["CashAfter"]==cash,"MONETARY_PUBLIC_CASH_ARITHMETIC")
            if r["Equity"] is not None:
                need(r["Equity"]==cash+sum(x["FloatingLiquidationEur"] for x in r["HeldOperands"]),"MONETARY_PUBLIC_EQUITY_ARITHMETIC")
                peak=max(peak,r["Equity"]);dd=max(dd,(peak-r["Equity"])/peak)
        s=read(OUT/(book+"-summary.json"))
        need(s["CashEur"]==cash and abs(s["MaximumSampledDrawdown"]-dd)<Decimal(".00000000000000000001"),
            "MONETARY_PUBLIC_SUMMARY_RECALCULATION")
    write(OUT/"arithmetic-readback.json",dict(Verified=True,IndependentAuditorConfirmation=False,RawBrokerOperandsCertified=False,Books=2,Orders=0))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","seal","verify"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    elif v.stage=="seal":seal(v.work)
    else:verify()
