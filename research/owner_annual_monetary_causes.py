"""New consumer of accepted annual facts: cause attribution and shared successor inputs.
No old strategy/model replay; original response and price identities remain unchanged.
"""
import argparse,bisect,collections,datetime,gzip,hashlib,heapq,json,os,shutil,struct,subprocess
from pathlib import Path
from . import owner_annual_complete_monetary_readback as accepted
from . import owner_annual_conditional_monetary_prefix as base
from . import owner_annual_ag_quote_decomposition as ag
from . import owner_canonical_annual_quote_information as q
from . import owner_annual_h1_adaptive_prediction as h1
from . import owner_contract_schedule_inventory as contracts
from . import source_history_universe as src
from .ctrader_proto import OpenApiMessages_pb2 as m
from .custody import unseal_new
from .owner_eer1_source import unpack
from .custody_new import derive_recipient
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .verified_research_cache import sha,seal_files
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/annual-monetary-causes-20261212.json")
OUT=Path("evidence/annual-monetary-causes")
DAY=86400000
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_ANNUAL_MONETARY_CAUSES_1" and p["SourceRun"]==48945955063 and
        p["SourceCommit"]=="57375b2c8bfb3cc3ccb7f5b3452e7db7a1aaf9ff" and
        p["From"]==1727740800000 and p["Until"]==1733011200000 and p["Days"]==61 and
        p["OriginalStrategiesReplayed"]==p["OriginalModelsRefitted"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        not p["HistoricalTermsCertified"] and not p["PortfolioQualified"],"ANNUAL_CAUSES_SCOPE")
    return p
def cases(work):
    rows=[];late=[];targets=set()
    for book in accepted.BOOKS:
        root=work/"original";closed=read(root/"year"/(book+"-closed.json"));by={r["PositionId"]:r for r in closed}
        need(len(closed)==len(by)==576,"CAUSES_ORIGINAL_576_COMPLETE_EPISODES")
        positions={};requests={};last=max(r["ClosedAt"] for r in closed);changed_after=False
        for e in accepted.events(root,book):
            pid=e["PositionId"]
            if e["At"]>last and e["Kind"] in ("OPEN_FILL","CLOSE_FILL","REQUEST_OPEN","FINANCING"):changed_after=True
            if e["Kind"]=="OPEN_FILL":positions[pid]=dict(Open=e,Finance=0)
            elif e["Kind"]=="FINANCING":positions[pid]["Finance"]+=e["SignedFinancingEur"]
            elif e["Kind"]=="REQUEST_CLOSE":requests[pid]=e
            elif e["Kind"]=="CLOSE_FILL":
                need(pid in by and pid in positions and pid in requests and e["Units"]==positions[pid]["Open"]["Units"],
                    "CAUSES_ORIGINAL_EXACT_FULL_FILL")
                row=dict(Book=book,Closed=by[pid],Open=positions[pid]["Open"],Request=requests[pid],Fill=e,
                    PostedFinancingEur=positions[pid]["Finance"])
                rows.append(row);targets.update(x["At"] for x in (row["Open"],row["Request"],row["Fill"]))
                del positions[pid];del requests[pid]
        need(not positions and not changed_after,"CAUSES_LATE_WAIT_FLAT_NO_CASH_EVENTS")
        admissions=list(accepted.array(root/"prefix"/(book+"-admissions.json")))
        for f in read(root/"year"/(book+"-admissions-index.json")):
            need(sha(root/"year"/f["File"])==f["Sha256"],"CAUSES_ADMISSION_SHARD_SHA")
            a=list(accepted.array(root/"year"/f["File"]));need(len(a)==f["Rows"],"CAUSES_ADMISSION_SHARD_ROWS");admissions.extend(a)
        wait=[r for r in admissions if r["At"]>last and r["Decision"]=="WAIT_COMMON_CAPITAL"]
        need(len(wait)==(36305 if book=="ENTRY_AND_PROTECTION" else 36315),"CAUSES_AUDITED_LATE_WAIT_COUNT")
        late.append(dict(Book=book,Summary=read(root/"year"/(book+"-summary.json")),LateWait=wait,LastClosedAt=last))
    write(work/"cases.json",rows);write(work/"late-waits.json",late)
    need(len(rows)==1152 and all(check()["From"]<=t<check()["Until"] for t in targets),"CAUSES_CASE_SCOPE")
    return sorted(targets)
def official_graph(work,key,symbols,roster):
    p=contracts.check()
    for name in ("Original","Public","Readback"):verified_download(*p[name],work/("inventory-"+name))
    pub=read(work/"inventory-Public/receipt.json");proof=read(next((work/"inventory-Readback").glob("*.json")))
    cipher=(work/"inventory-Original/original.sealed").read_bytes()
    need(proof["fullRawReadbackMatched"] and proof["receiptSha256"]==sha(work/"inventory-Public/receipt.json") and
        proof["ciphertextSha256"]==pub["ciphertextSha256"]==hashlib.sha256(cipher).hexdigest() and
        proof["originalSha256"]==pub["originalSha256"] and proof["runId"]==pub["runId"]==str(p["Original"][1]),"CAUSES_ASSET_PACKET_BINDING")
    raw=unseal_new(cipher,key,str(p["Original"][1]));need(hashlib.sha256(raw).hexdigest()==pub["originalSha256"],"CAUSES_ASSET_SOURCE_SHA")
    payload=json.loads(raw);need(payload["report"]["sourceBindingVerified"] and payload["report"]["ordersSubmitted"]==0,"CAUSES_ASSET_ORIGINAL_ACCOUNT")
    asset={};light={};account=None;observed=0
    for packet in payload["packets"]:
        if packet["res"] is None:continue
        value=src.decode(packet["resType"],packet["res"]);observed=max(observed,packet["availableAt"])
        if packet["resType"]=="ProtoOAAssetListRes":
            account=value.ctidTraderAccountId
            need(src.original_account(account),"CAUSES_ASSET_ACCOUNT")
            for a in value.asset:
                need(a.assetId not in asset or asset[a.assetId]==a.name,"CAUSES_CONFLICTING_ASSET_NAME");asset[a.assetId]=a.name
        if packet["resType"]=="ProtoOASymbolsListRes":
            need(src.original_account(value.ctidTraderAccountId),"CAUSES_LIGHT_SYMBOL_ACCOUNT")
            for s in value.symbol:
                if s.HasField("symbolName"):light[s.symbolName]=s
    graph=[]
    for symbol in symbols:
        s=light.get(symbol)
        if s is None or not s.HasField("baseAssetId") or not s.HasField("quoteAssetId"):continue
        need(s.symbolId==roster[symbol],"CAUSES_CROSS_CAPTURE_SYMBOL_ID")
        a=asset.get(s.baseAssetId);b=asset.get(s.quoteAssetId)
        if a and b and a!=b:graph.append(dict(Symbol=symbol,BaseAsset=a,QuoteAsset=b,SourceSha256=pub["originalSha256"],MetadataAcquiredAt=observed))
    need({"EURUSD","EURJPY","USDJPY"}<=set(r["Symbol"] for r in graph),"CAUSES_OFFICIAL_FX_GRAPH_REQUIRED")
    write(work/"currency-graph.json",graph)
    write(OUT/"official-asset-metadata.json",dict(OriginalArtifact=p["Original"],OriginalPlainSha256=pub["originalSha256"],
        Symbols=len(graph),Pairs=[{k:v for k,v in r.items() if k!="SourceSha256"} for r in graph],
        NameInferenceUsed=False,NewBrokerRequests=0,HistoricalMappingCertified=False,ConditionalCapturedMetadata=True))
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes());key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    accepted.prepare(work/"original")
    clocks=cases(work);byday=collections.defaultdict(list)
    for t in clocks:byday[t//DAY*DAY].append(t)
    h1.prepare(work/"h1")
    hp=h1.check();archive=work/"h1/original";rr=read(archive/"receipt.json")
    payload=unpack(archive,rr["Sealed"],key,str(hp["OriginalRun"]))
    response=src.decode(payload["Packets"][0]["resType"],payload["Packets"][0]["res"])
    need(src.original_account(response.ctidTraderAccountId),"CAUSES_ANNUAL_ROSTER_ACCOUNT")
    symbols=read(work/"original/year/input-binding.json")["Symbols"];roster={}
    for symbol in symbols:
        a=[s for s in response.symbol if s.symbolName==symbol];need(len(a)==1,"CAUSES_SYMBOL_IDENTITY");roster[symbol]=a[0].symbolId
    del payload;official_graph(work,key,symbols,roster)
    source,receipt=base.restore_metadata(work,key,base.check(),load_source=False)
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll","--extract-terms",str(source),
        str(work/"all-terms.json"),str(OUT/"source-metadata-scope.json")],check=True)
    terms={r["Symbol"]:r for r in read(work/"all-terms.json")};write(work/"terms.json",[terms[s] for s in symbols])
    write(OUT/"terms-provenance.json",receipt);source.unlink()
    forecasts=work/"forecasts";verified_download(*base.check()["Forecasts"],forecasts)
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=forecasts,check=True)
    frozen=[]
    for f in forecasts.glob("forecast-receipts*.json.gz"):
        with gzip.open(f,"rt") as g:frozen.extend(base.frozen_json(g))
    write(work/"frozen.json",frozen);del frozen
    parents,_=ag.load(work,key,ag.check());coverage=[];metrics=collections.Counter();snapshots={}
    previous={};binary=work/"ticks.bin.gz"
    with binary.open("xb") as raw:
        with gzip.GzipFile(fileobj=raw,mode="wb",compresslevel=1,mtime=0) as writer:
            for day in range(p["From"],p["Until"],DAY):
                streams=[]
                for ordinal,symbol in enumerate(symbols):
                    for side in ("BID","ASK"):
                        values,intervals=base.side(parents,key,work,roster[symbol],side,day,metrics,ordinal)
                        coverage.append(dict(Symbol=symbol,Side=side,Day=day,Intervals=intervals))
                        times=[r[0] for r in values];old=previous.get((symbol,side))
                        for at in byday.get(day,[]):
                            rows=snapshots.setdefault(at,{s:dict(Symbol=s,BidAt=-1,Bid=None,AskAt=-1,Ask=None) for s in symbols})
                            index=bisect.bisect_right(times,at)-1;point=values[index] if index>=0 else old
                            prefix="Bid" if side=="BID" else "Ask"
                            if point is not None:rows[symbol][prefix+"At"]=point[0];rows[symbol][prefix]=point[3]
                        if values:previous[symbol,side]=values[-1]
                        streams.append(iter(values))
                for row in heapq.merge(*streams):writer.write(struct.pack("<qiBq",*row))
                done=(day-p["From"])//DAY+1
                write(OUT/"prepare-progress.json",dict(Complete=False,DaysCompleted=done,Metrics=dict(metrics)))
                if done%7==0:print("MONETARY_CAUSES_AND_SUCCESSOR_INPUT_DAYS",done,flush=True)
    need(set(snapshots)==set(clocks),"CAUSES_ALL_ORIGINAL_CLOCKS_MAPPED")
    write(work/"snapshots.json",[dict(At=t,Points=list(snapshots[t].values())) for t in sorted(snapshots)])
    write(work/"coverage.json",coverage)
    manifest=dict(Study=base.STUDY,From=p["From"],Until=p["Until"],DeclaredAt=read(work/"original/year/registration.json")["DeclaredAt"],
        SourceSha256=base.check()["SourceSha256"],RegistrationSha256=sha(REG),Symbols=symbols,Ticks="ticks.bin.gz",CurrencyGraph="currency-graph.json",
        H1="h1/source.json",H1Sha256=sha(work/"h1/source.json"),AllowAlternativeFx=False,ExecutionStudy=p["Study"])
    files=["cases.json","late-waits.json","snapshots.json","terms.json","currency-graph.json","coverage.json","frozen.json","ticks.bin.gz","h1/source.json"]
    manifest["Files"]={n:sha(work/n) for n in files};write(work/"manifest.json",manifest);write(OUT/"input-binding.json",manifest)
    write(OUT/"prepare-progress.json",dict(Complete=True,DaysCompleted=61,Metrics=dict(metrics),OriginalStrategiesReplayed=0,SourceBrokerRequests=0))
    write(work/"cache-files.json",files+["manifest.json"])
    for stage in "ABCDEFG":shutil.rmtree(work/("checkpoint-"+stage))
    shutil.rmtree(work/"original");shutil.rmtree(forecasts)
def evaluate(work):
    p=check();need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"CAUSES_CREDENTIAL_FREE")
    manifest=read(work/"manifest.json")
    need(manifest["RegistrationSha256"]==sha(REG) and all(sha(work/n)==d for n,d in manifest["Files"].items()),"CAUSES_INPUT_PREFLIGHT")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll","--authority-cases",str(work),str(OUT)],check=True)
def seal(work):
    if not (work/"cache-files.json").exists():return
    p=check();public,_=derive_recipient(os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode())
    names=read(work/"cache-files.json")
    receipt=seal_files([(work/n,n) for n in names],OUT/"prepared-input-cache",public,os.environ["GITHUB_RUN_ID"],p["Study"],
        sha(work/"manifest.json"),complete=True,protocol_sha=sha(REG))
    write(OUT/"cache-reuse.json",dict(PreparedFiles=len(names),EncryptedParts=sum(len(r["Parts"]) for r in receipt["Files"]),
        Use="NEW_REGISTERED_SUCCESSOR_COMPARISONS_WITHOUT_RESTORING_CANONICAL_PARTITIONS_AGAIN",
        RawOriginalBooksDuplicated=False,OriginalStrategiesReplayed=0,KeyDurabilityCertified=False,Orders=0))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","seal"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="seal":seal(v.work)
    else:evaluate(v.work)
