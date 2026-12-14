"""Restore exact existing source and seed dependencies, execute a NEW observed-path
instrumentation study only. No original pilot regeneration, no old branch
continuation using a changed worker, no broker credentials or orders.
"""
import argparse,hashlib,json,os,subprocess,tempfile,gc,math
from decimal import Decimal as D,ROUND_CEILING
from pathlib import Path
from . import owner_remaining_incremental as host
from . import owner_remaining_worker as worker
from . import owner_terminal_ciphertext_custody as remote
from . import owner_closed_bar_capital_value as price
from .custody import unseal_new,seal_new
from .decode import need
from .verified_research_cache import sha
from .owner_remaining_state_readback import book
REG=Path("ops/authentic-common-path-20261214.json")
OLD=Path("ops/common-book-remaining-conserved-readback-20261210.json")
PUBLIC=Path("evidence/authentic-common-path")
SEALED=Path("authentic-common-path-sealed")
def check():
    p=json.loads(REG.read_text())
    need(p["JournalBlob"]=="e074feaf0fa780b5809eb8f13af0c940b397c0ac" and p["SourceSha256"]==
        "6850a4dc2f41db29430a9e404422a5277100f78b330e6161dab3c057bd6e0616" and
        p["MaximumChunkFramesPerDomain"]==256 and p["SliceChunkFrames"]==64 and
        p["CompleteLegalDomainLimit"]==512 and p["ConcurrentLimit"]==8 and p["InitialCapitalEur"]==300 and
        p["SeedSha256"]=={"CENTRAL":"be37c7b9b18b4c340437e92c1df4913babb3532a4018d1102266294fbf72707c",
        "ADVERSE":"5654d5ddb95bdbed3ae14de4402fc0039e8505fb8441e6e2d5c4f5349f9e0f12"} and
        p["OriginalPilotReplays"]==p["Orders"]==p["BrokerRequests"]==0 and not p["CloudActivated"],"AUTHENTIC_PATH_REGISTRATION")
    price.check();return p
def download(location,name,size,digest,target):
    r=remote.api("releases/"+str(location["ReleaseId"]))
    need(r["draft"] and r["published_at"] is None and r["tag_name"]==location["Tag"],"AUTHENTIC_PATH_DRAFT")
    a=remote.api("releases/assets/"+str(location["AssetId"]))
    need(a["name"]==name and a["size"]==size and a["digest"]=="sha256:"+digest,"AUTHENTIC_PATH_ASSET")
    created=False
    try:
        with target.open("xb") as out:
            created=True
            remote.read_api("releases/assets/"+str(a["id"]),out,binary=True)
        need(target.stat().st_size==size and sha(target)==digest,"AUTHENTIC_PATH_TRANSFER_SHA")
    except BaseException:
        if created:target.unlink(missing_ok=True)
        raise
def prepare(work,price_only=False):
    p=check();host.authority()
    j=worker.journal_blob(json.loads(OLD.read_text()))
    need(j["InputSha256"]==p["SourceSha256"] and j["SourcePins"]==host.original.PINS and
        j["Orders"]==j["SourceBrokerRequests"]==0 and not j["CloudActivated"],"AUTHENTIC_PATH_JOURNAL")
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    with tempfile.TemporaryDirectory() as tmp:
        folder=Path(tmp);cache=j["SourceCheckpoint"];cachefolder=folder/"cache";cachefolder.mkdir()
        for row in cache["Items"]:
            need(host.CACHE_SAFE.fullmatch(row["Name"]) is not None,"AUTHENTIC_PATH_CACHE_NAME")
            download(row["Custody"],row["Name"],row["Bytes"],row["Sha256"],cachefolder/row["Name"])
        host.restore_source_checkpoint(cache,work,cachefolder,key,j["InputSha256"])
        receipts=[]
        for cost,digest in (() if price_only else p["SeedSha256"].items()):
            matches=[r for r in j["Files"] if r["RawSha256"]==digest and r["Stage"]=="seeds" and r["CostScenario"]==cost]
            need(len(matches)==1,"AUTHENTIC_PATH_SEED_ROSTER")
            row=matches[0];cipher=folder/"seed.sealed"
            download(row["Custody"],row["SealedName"],row["Bytes"],row["SealedSha256"],cipher)
            raw=host.unpacked(unseal_new(cipher.read_bytes(),key,str(row["ContextRun"])),row["PlainZipSha256"],digest)
            cipher.unlink();native=json.loads(raw)
            need(native["Study"]==host.STUDY and native["InputSha256"]==j["InputSha256"] and native["Stage"]=="seeds" and
                native["CostScenario"]==cost and all(native[k]==v for k,v in j["SourceBinding"].items()) and
                native["Orders"]==native["BrokerRequests"]==0 and not native["CloudActivated"],"AUTHENTIC_PATH_SEED_HEADER")
            path=work/("seed-"+cost+".json");path.write_bytes(raw)
            receipts.append(dict(Cost=cost,File=path.name,RawSha256=digest,OldCustody=row["Custody"],Offers=len(native["Result"]["Offers"])))
            del raw,native;gc.collect()
    PUBLIC.mkdir(parents=True,exist_ok=False)
    host.write(PUBLIC/"source-receipt.json",dict(Study=p["Study"],SourceBinding=j["SourceBinding"],SourceSha256=j["InputSha256"],
        JournalBlob=p["JournalBlob"],ExactSeeds=receipts,OriginalPilotReplays=0,SourceRematerializations=0,Orders=0,CloudActivated=False))
    (work/"source-receipt.json").write_bytes((PUBLIC/"source-receipt.json").read_bytes())
def choose(seed,contracts,limit):
    result=seed["Result"];first=None;interior=None;considered=0
    for i,offer in enumerate(result["Offers"]):
        info=offer["Offer"];c=contracts.get(info["Symbol"])
        if c is None:continue
        _,ledger=book(result["Seeds"][offer["InitialBookIdentity"]])
        position=ledger["Positions"].get(info["Key"])
        if not position or position["Symbol"]!=info["Symbol"]:continue
        u=D(position["Units"]);minimum=D(str(c["MinimumUnits"]));step=D(str(c["VolumeStepUnits"]))
        if step<=0 or minimum<=0 or u<minimum or u/step!=(u/step).to_integral_value():continue
        count=2+max(0,int(u/step)-2*int((minimum/step).to_integral_value(rounding=ROUND_CEILING))+1)
        considered+=1
        # Always include first eligible physical offer. Include first legal
        # interior domain independently of outcome, never truncate its grid.
        row=dict(OfferIndex=i,At=info["At"],Symbol=info["Symbol"],InitialBookIdentity=offer["InitialBookIdentity"],
            LegalAlternatives=count,InitialHeld=offer["HeldBefore"],InitialPending=offer["PendingBefore"])
        if first is None:first=row
        if interior is None and 3<=count<=limit:interior=row
        if first is not None and interior is not None:break
    return [x for x in (first,interior) if x is not None and (x is first or x!=first)],considered
def sample_summary(state,domain):
    result=state["Result"]
    need(result["InitialBookIdentity"]==domain["InitialBookIdentity"] and result["Offer"]["At"]==domain["At"] and
        result["ContractAlternatives"]==domain["LegalAlternatives"],"AUTHENTIC_PATH_NATIVE_DOMAIN")
    if result["Status"]=="EXPLICIT_RESOURCE_LIMIT_FULL_VOLUME_DOMAIN_NOT_RUN":
        need(result["Complete"] and not result["Chunks"] and not result["Branches"] and result["AdvancedFrames"]==0,
            "AUTHENTIC_PATH_RESOURCE_REFUSAL")
    else:need(result.get("CaptureObservedPath") is True,"AUTHENTIC_PATH_CAPTURE_REQUIRED")
    counts=[];roster=[]
    for chunk in result["Chunks"]:
        for residual in chunk["Volumes"]:
            roster.append(residual)
            rows=[s for s in chunk.get("ObservedPath",[]) if s["ResidualUnits"]==residual]
            if not rows:
                counts.append(dict(ResidualUnits=residual,ObservedSamples=0));continue
            need(all(a["At"]<b["At"] for a,b in zip(rows,rows[1:])) and all(
                s["Book"]["OpenPositions"]==len(s["Held"]) and s["Book"]["PendingIntents"]==len(s["Pending"]) and
                not s["ContinuousIntervalCertified"] and not s["CurrentDecisionAuthorityTransferQualified"] for s in rows),"AUTHENTIC_PATH_SAMPLE_BINDING")
            counts.append(dict(ResidualUnits=residual,ObservedSamples=len(rows),FirstAt=rows[0]["At"],LastAt=rows[-1]["At"],
                LastCash=rows[-1]["Book"]["CashEur"],LastEquity=rows[-1]["Book"]["LiquidationEquityEur"],
                LastUsedMargin=rows[-1]["Book"]["UsedMarginEur"],LastPending=rows[-1]["Book"]["PendingIntents"],
                LastHeld=rows[-1]["Book"]["OpenPositions"],LastEventChainHash=rows[-1]["Book"]["EventChainHash"],
                KnownEquitySamples=sum(s["Book"]["LiquidationEquityEur"] is not None for s in rows),
                IncompleteSourcePathSamples=sum(not s["HeldSourcePathComplete"] for s in rows),
                ObservedIntraframeRosters=sum(s.get("IntraframeEventRosterObserved",False) for s in rows),
                SettledFragments=sum(len(s["NewSettlements"]) for s in rows),
                NewFundingSettlements=sum(len(s["NewClosedFunding"]) for s in rows)))
    if result["Chunks"]:need(len(roster)==len(set(roster))==domain["LegalAlternatives"],"AUTHENTIC_PATH_FULL_VOLUME_ROSTER")
    return dict(Status=result["Status"],Complete=result["Complete"],AdvancedChunkFrames=result["AdvancedFrames"],Branches=counts,
        NativeSettledAlternatives=result["Branches"],ContinuousIntervalCertified=False,TransferQualified=False)
def isolated_source(work):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","GITHUB_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_CLI_PASSWORD")),"AUTHENTIC_PATH_NO_CREDENTIALS")
    need(sha(work/"source.json")==p["SourceSha256"],"AUTHENTIC_PATH_SOURCE_SHA")
    return p
def price_state(work):
    isolated_source(work)
    source=json.loads((work/"source.json").read_text(),parse_float=D)
    # No raw bars published; this front cannot block the native branch front.
    price.evaluate(source["Markets"],PUBLIC/"relative-price-capital.json")
def evaluate(work):
    p=isolated_source(work)
    source=json.loads((work/"source.json").read_text())
    contracts={m["Name"]:m["Contract"] for m in source["Markets"]}
    del source;gc.collect()
    SEALED.mkdir(exist_ok=False)
    domains=[]
    for cost in ("CENTRAL","ADVERSE"):
        seed=work/("seed-"+cost+".json")
        need(sha(seed)==p["SeedSha256"][cost],"AUTHENTIC_PATH_LOCAL_SEED_SHA")
        ss=json.loads(seed.read_text(),parse_float=D)
        selected,considered=choose(ss,contracts,p["CompleteLegalDomainLimit"])
        domains.extend(dict(x,Cost=cost,Seed=seed.name,SeedSha256=p["SeedSha256"][cost],Considered=considered) for x in selected)
        del ss;gc.collect()
    receipt=dict(Study=p["Study"],Run=os.environ["GITHUB_RUN_ID"],Revision=os.environ["GITHUB_SHA"],SourceSha256=p["SourceSha256"],
        Domains=domains,Results=[],OriginalPilotReplays=0,OldBranchContinuations=0,CurrentDecisionAuthorityTransferQualified=False,
        ContinuousDrawdownCertified=False,PortfolioQualified=False,Orders=0,CloudActivated=False)
    host.write(PUBLIC/"observed-path-manifest.json",receipt)
    with (work/"private-worker.log").open("w") as err:
        proc=subprocess.Popen(["dotnet",str(host.original.source.EVALUATOR.resolve()),"--common-book-remaining-work-server",
            str(work/"source.json"),str(work)],stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=err,text=True,bufsize=1)
        try:
            need(host.read_line(proc,600)=="REMAINING_WORK_SERVER_READY","AUTHENTIC_PATH_WORKER_READY")
            for i,domain in enumerate(domains):
                prior=None
                for n in range(p["MaximumChunkFramesPerDomain"]//p["SliceChunkFrames"]):
                    name="observed-"+str(i)+"-"+str(n)+".json"
                    request=dict(Stage="branches",CostScenario=domain["Cost"],FrameBudget=p["SliceChunkFrames"],Output=name,
                        Seed=domain["Seed"],SeedSha256=domain["SeedSha256"],OfferIndex=domain["OfferIndex"],
                        ConcurrentLimit=p["ConcurrentLimit"],TotalLimit=p["CompleteLegalDomainLimit"],CaptureObservedPath=True)
                    if prior:request.update(Previous=prior["Path"],PreviousSha256=prior["RawSha256"])
                    path=work/name;host.write(work/(name+".request"),request)
                    lost_ack=False
                    try:
                        proc.stdin.write(json.dumps(request)+"\n");proc.stdin.flush()
                        ack=json.loads(host.read_line(proc,600))
                        need(ack["Path"]==name and sha(path)==ack["Sha256"],"AUTHENTIC_PATH_ACK_SHA")
                    except Exception:
                        if proc.poll() is None:proc.kill()
                        proc.wait()
                        # Native writer fsyncs and renames before ACK; never adopt
                        # a partial or an output with different request identity.
                        if not path.exists():raise
                        need(json.loads((work/(name+".request")).read_text())==request,"AUTHENTIC_PATH_ORPHAN_REQUEST")
                        ack=dict(Path=name,Sha256=sha(path));lost_ack=True
                    raw=path.read_bytes();state=json.loads(raw,parse_float=D)
                    need(state["InputSha256"]==p["SourceSha256"] and state["SeedSha256"]==domain["SeedSha256"] and
                        state["OfferIndex"]==domain["OfferIndex"] and state["CostScenario"]==domain["Cost"] and
                        state["PreviousSha256"]==request.get("PreviousSha256") and state["Orders"]==state["BrokerRequests"]==0 and
                        not state["CloudActivated"],"AUTHENTIC_PATH_NATIVE_BINDING")
                    result=sample_summary(state,domain)
                    if not lost_ack:need(result["Complete"]==ack["Complete"] and result["Status"]==ack["Status"],"AUTHENTIC_PATH_ACK_STATUS")
                    archive=host.packed(raw);cipher=seal_new(archive,(work/"recipient.pem").read_bytes(),os.environ["GITHUB_RUN_ID"])
                    sealed=SEALED/(name+".sealed");sealed.write_bytes(cipher)
                    row=dict(Domain=i,Slice=n,Path=name,RawSha256=ack["Sha256"],PlainZipSha256=hashlib.sha256(archive).hexdigest(),
                        SealedName=sealed.name,SealedSha256=sha(sealed),Bytes=sealed.stat().st_size,PreviousSha256=request.get("PreviousSha256"),
                        AtomicOutputConservedWithoutAck=lost_ack,**result)
                    receipt["Results"].append(row);host.write(PUBLIC/"observed-path-manifest.json",receipt);prior=row
                    print("AUTHENTIC_PATH_SLICE",i,n,row["Status"],row["AdvancedChunkFrames"],row["RawSha256"],flush=True)
                    del raw,state,archive,cipher;gc.collect()
                    if lost_ack:raise RuntimeError("AUTHENTIC_PATH_WORKER_ACK_LOST_EXACT_OUTPUT_CONSERVED")
                    if row["Complete"]:break
        finally:
            if proc.poll() is None:proc.kill()
            proc.wait()
    print("AUTHENTIC_PATH_BOUNDED_RESULTS",len(receipt["Results"]),len(domains),flush=True)
def preserve():
    # Ciphertext only. This job has no custody private key and publishes no release.
    host.authority();need(not os.environ.get("R3_CUSTODY_PRIVATE_KEY_PEM"),"AUTHENTIC_PATH_CIPHERTEXT_ONLY")
    manifest=PUBLIC/"observed-path-manifest.json"
    if not manifest.exists():return
    p=json.loads(manifest.read_text(),parse_float=D)
    need(p["Run"]==os.environ["GITHUB_RUN_ID"] and p["Revision"]==os.environ["GITHUB_SHA"],"AUTHENTIC_PATH_CUSTODY_SCOPE")
    if not p["Results"]:return
    tag="research-custody-authentic-common-path-"+p["Run"]
    title="Encrypted authentic common-path research; unpublished custody"
    body="MXM_AUTHENTIC_COMMON_PATH_CIPHERTEXT_ONLY_1\nNo raw source, product release, keys, orders or Cloud."
    pages=json.loads(remote.gh(["api","--paginate","--slurp","repos/"+remote.REPO+"/releases?per_page=100"]))
    existing=[r for page in pages for r in page if r["tag_name"]==tag]
    need(len(existing)<=1,"AUTHENTIC_PATH_CUSTODY_UNIQUE")
    if existing:release=existing[0]
    else:
        with tempfile.TemporaryDirectory() as folder:
            req=Path(folder)/"draft.json";host.write(req,dict(tag_name=tag,target_commitish=os.environ["GITHUB_SHA"],name=title,
                body=body,draft=True,prerelease=True,make_latest="false"))
            release=json.loads(remote.gh(["api","--method","POST","repos/"+remote.REPO+"/releases","--input",str(req)]))
    need(release["draft"] and release["published_at"] is None and release["name"]==title and release["body"]==body,"AUTHENTIC_PATH_CUSTODY_DRAFT")
    for row in p["Results"]:
        path=SEALED/row["SealedName"]
        need(path.name==row["SealedName"] and sha(path)==row["SealedSha256"] and path.stat().st_size==row["Bytes"],"AUTHENTIC_PATH_CIPHERTEXT_SHA")
        asset=remote.upload(path,release["id"],tag=tag);remote.remote_readback(asset,hashlib.sha256())
        row["Custody"]=dict(ReleaseId=release["id"],Tag=tag,AssetId=asset["AssetId"])
    host.write(PUBLIC/"durable-custody.json",p)
    a=remote.upload(PUBLIC/"durable-custody.json",release["id"],tag=tag);remote.remote_readback(a,hashlib.sha256())
def prepare_price(work):
    p=json.loads(Path("ops/closed-bar-schema-recovery-20261214.json").read_text())
    need(p["Study"]=="RELATIVE_CLOSED_BAR_CAPITAL_INFORMATION_1_SCHEMA_RECOVERY" and
        p["OriginalFailedRun"]==49227455131 and p["OriginalRegistration"]==str(REG) and
        p["SourceSha256"]==check()["SourceSha256"] and
        p["NativeReruns"]==p["OriginalPilotReplays"]==p["BrokerRequests"]==p["Orders"]==0 and
        not p["CloudActivated"] and not p["FundedPortfolioQualified"],"PRICE_SCHEMA_RECOVERY_REGISTRATION")
    from .github_read_transport import configured_budget
    with configured_budget():prepare(work,price_only=True)

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","prepare_price","price_state","evaluate","preserve"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage in ("check","preserve"):globals()[v.stage]()
    else:globals()[v.stage](v.work)
