"""Read conserved predictions and quote evidence; never fit a predictor or replay a policy."""
import argparse,collections,gzip,json,os,subprocess
from pathlib import Path
from decimal import Decimal
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .custody import unseal_new
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_estate_frozen_recovery import decrypt_file
from .owner_net10_frozen_equity_supplement import append_registry
from . import owner_common_book_interruption as base
REG=Path("ops/ordinal-frozen-evidence-reuse-20261205.json")
OUT=Path("evidence/ordinal-readback-repair")
REPAIR=Path("ops/ordinal-readback-repair-20261206.json")
HORIZONS={"RECONSTRUCTIBLE_PEER_INNOVATION":(1,(72,288)),
    "RECONSTRUCTIBLE_LOCAL_SHOCK":(1,(72,288)),
    "RECONSTRUCTIBLE_PATH_PERSISTENCE":(4,(72,288)),
    "RECONSTRUCTIBLE_ORDINAL_COHORT_TRANSITION":(2,(288,)),
    "RECONSTRUCTIBLE_ORDINAL_COHORT_ADAPTIVE":(2,(288,))}
def verify_origin(item,report,revision):
    f=item["Forecast"];rule=HORIZONS.get(f["Source"])
    need(item["SourceSha256"]==report["SourceSha256"],"PREDICTIVE_SOURCE_BINDING")
    need(item["ProtocolSha256"]==report["ProtocolSha256"],"PREDICTIVE_PROTOCOL_BINDING")
    need(item["PredictorRevision"]==revision,"PREDICTIVE_REVISION_BINDING")
    need(rule is not None and type(f["HorizonBars"]) is int and f["HorizonBars"]==rule[0] and
        type(item["HistoryBars"]) is int and item["HistoryBars"] in rule[1],"PREDICTIVE_HORIZON_CONFIG_BINDING:"+f["Source"])
    need(f["ValidUntil"]==f["OriginAt"]+f["HorizonBars"]*HOUR and f["OriginAt"]<f["At"]<f["ValidUntil"],"PREDICTIVE_CLOCK_BINDING")
HOUR=3600000
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_ORDINAL_FROZEN_EVIDENCE_REUSE_1" and p["OriginalRun"]==47521398420 and
        [r["Cost"] for r in p["Books"]]==[0,2] and sum(r["Unknown"] for r in p["Books"])==6335 and
        p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==p["Orders"]==0 and not p["CloudActivated"],"ORDINAL_FROZEN_SCOPE")
    return p
def manifest(folder,key,run,source,protocol):
    pub=read(folder/"checkpoint-receipt.json")
    need(sha(folder/"manifest.sealed")==pub["ManifestCipherSha256"],"FROZEN_MANIFEST_CIPHER")
    m=json.loads(gzip.decompress(unseal_new((folder/"manifest.sealed").read_bytes(),key,str(run))))
    need(m=={k:v for k,v in pub.items() if k!="ManifestCipherSha256"} and m["RunId"]==str(run) and
        m["SourceSha256"]==source and m["ProtocolSha256"]==protocol and m["Complete"] and m["Orders"]==0 and not m["CloudActivated"] and
        len(m["Files"])==m["ExpectedFiles"]==len({x["Path"] for x in m["Files"]}),"FROZEN_MANIFEST_BINDING")
    return {f["Path"]:f for f in m["Files"]}
def classify(f,bars,last):
    if f["ValidUntil"]>=last:return "NOT_MATURED_BY_LAST_SCORE_CLOCK"
    b=bars[f["Symbol"]]
    if f["ValidUntil"] not in b:return "MATURED_TARGET_BAR_MISSING"
    path=[b.get(f["OriginAt"]+j*HOUR) for j in range(1,f["HorizonBars"]+1)]
    if any(v is None for v in path):return "MATURED_INTERIOR_BAR_MISSING"
    if any(v!=f["OriginAt"]+j*HOUR for j,v in enumerate(path)):return "MATURED_NONADJACENT_PATH"
    return "EVALUATED"
def predictive(report,source,records,revision):
    # The original scoring loop processes strictly earlier maturities, ending
    # at the last actual grid clock, not the nominal end of the calendar.
    last=report["EvaluationFrom"]+15000
    last+=(report["End"]-1-last)//300000*300000
    bars={x["Market"]["Name"]:{b["CloseAt"]:b["OpenAt"] for b in x["Market"]["H1"]} for x in source["Markets"]}
    all_counts=collections.Counter();first_counts=collections.Counter();identity=collections.Counter()
    groups=collections.defaultdict(collections.Counter);seen=set();prior={};reasons=collections.Counter()
    with records.open() as file:
        for line in file:
            item=json.loads(line,parse_float=Decimal);f=item["Forecast"]
            verify_origin(item,report,revision)
            opportunity=(f["Symbol"],f["OriginAt"],f["ValidUntil"],f["HorizonBars"])
            predictor=(item["PredictorRevision"],item["ProtocolSha256"],f["Source"],item["HistoryBars"])
            k=(opportunity,predictor)
            status=classify(f,bars,last);kind=item["Classification"];identity[kind]+=1
            # Same immutable predictor configuration; only observation clock is ignored.
            normalized={a:v for a,v in f.items() if a!="At"}
            previous=prior.get(k)
            if previous is not None:
                need(previous[0]<=f["At"],"PREDICTIVE_NONMONOTONIC_REVISION")
                need(kind==("REPEATED_FORECAST_OUTPUT" if previous[1]==normalized else "REVISED_FORECAST_OUTPUT"),"PREDICTIVE_ORIGINAL_REVISION_PARITY")
            prior[k]=(f["At"],normalized)
            reasons[(f["Source"],f["HorizonBars"])]+=1
            g=(f["Source"],item["HistoryBars"],"EARLIER" if f["OriginAt"]<report["EvaluationFrom"] else "LATER")
            all_counts[status]+=1;groups[g]["ALL/"+status]+=1
            if k not in seen:
                need(kind=="DISTINCT_OPPORTUNITY","PREDICTIVE_FIRST_CLASSIFICATION")
                seen.add(k);first_counts[status]+=1;groups[g]["FIRST/"+status]+=1
            else:need(kind in ("REPEATED_FORECAST_OUTPUT","REVISED_FORECAST_OUTPUT"),"PREDICTIVE_REVISION_CLASSIFICATION")
    need(dict(identity)==report["ForecastIdentityCounts"] and len(seen)==identity["DISTINCT_OPPORTUNITY"] and
        all_counts["EVALUATED"]==sum(x["Count"] for x in report["PredictiveComparisons"]) and
        first_counts["EVALUATED"]==sum(x["Count"] for x in report["FirstObservationComparisons"]) and
        all_counts["NOT_MATURED_BY_LAST_SCORE_CLOCK"]==report["UnmaturedPredictiveObservations"] and
        first_counts["NOT_MATURED_BY_LAST_SCORE_CLOCK"]==report["UnmaturedDistinctObservations"],"PREDICTIVE_EXACT_POPULATION_RECONCILIATION")
    return dict(LastScoreClock=last,Emitted=sum(all_counts.values()),DistinctPredictorOpportunityIdentities=len(seen),
        DistinctPriceOpportunityClocks=len({k[0] for k in seen}),Identity=dict(identity),All=dict(all_counts),First=dict(first_counts),
        Groups=[dict(Source=k[0],HistoryBars=k[1],Phase=k[2],Counts=dict(v)) for k,v in sorted(groups.items())],
        PredictorHorizons=[dict(Source=k[0],HorizonBars=k[1],Emitted=v) for k,v in sorted(reasons.items())],
        OriginalPredictionsRecomputed=0,OriginalScoresModified=False)
def selftest():
    f=dict(Symbol="X",OriginAt=10,ValidUntil=10+2*HOUR,HorizonBars=2)
    assert classify(f,{"X":{}},f["ValidUntil"])=="NOT_MATURED_BY_LAST_SCORE_CLOCK"
    assert classify(f,{"X":{}},f["ValidUntil"]+1)=="MATURED_TARGET_BAR_MISSING"
    assert classify(f,{"X":{10+2*HOUR:10+HOUR}},f["ValidUntil"]+1)=="MATURED_INTERIOR_BAR_MISSING"
    assert classify(f,{"X":{10+HOUR:11,10+2*HOUR:10+HOUR}},f["ValidUntil"]+1)=="MATURED_NONADJACENT_PATH"
    assert classify(f,{"X":{10+HOUR:10,10+2*HOUR:10+HOUR}},f["ValidUntil"]+1)=="EVALUATED"
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True);OUT.mkdir(parents=True,exist_ok=True)
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    base.prepare(work/"source");paths=read(work/"source/paths.json");root=Path(paths["Root"])
    need(sha(root/"source.json")==p["SourceSha256"],"FROZEN_SOURCE_SHA")
    catalog=work/"catalog";spec=p["Catalog"];verified_download(spec["Artifact"],spec["Run"],spec["Sha256"],catalog)
    old=read(catalog/"evidence/reusable-valuation-evidence/catalog.json")
    need(old["SourceSha256"]==p["SourceSha256"] and old["ReusableAuthenticFacts"]==108,"FROZEN_REUSE_CATALOG")
    old_req={(r["Symbol"],r["At"],r["Reason"]) for r in old["Requirements"]}
    demand=collections.defaultdict(set);matched=collections.defaultdict(set);prepared=[];stats=[]
    facts=collections.defaultdict(set)
    for f in old["Facts"]:facts[f["Symbol"],f["SearchThrough"]].add(f["FactSha256"])
    for spec in p["Books"]:
        cost=spec["Cost"];folder=work/f"ordinal-S{cost}"
        verified_download(spec["Artifact"],p["OriginalRun"],spec["Sha256"],folder)
        reportpath=folder/"evidence/ordinal-cohort/result.json";report=read(reportpath)
        need(report["Study"]=="MONETARY_ORDINAL_COHORT_1" and report["SourceSha256"]==p["SourceSha256"] and
            report["Stress"]==(0 if cost==0 else 1) and len(report["CommonBooks"])==3 and report["Orders"]==0 and
            not report["CloudActivated"] and sum(b["Result"]["UnknownEquityClocks"] for b in report["CommonBooks"])==spec["Unknown"],"FROZEN_ORDINAL_REPORT")
        protected=folder/"ordinal-cohort-protected"
        files=manifest(protected,key,p["OriginalRun"],p["SourceSha256"],report["ProtocolSha256"])
        for g in read(folder/"evidence/ordinal-cohort/holding-valuation-gaps.json"):
            for at in g["Clocks"]:
                k=(g["Symbol"],at,g["Reason"]);demand[k].add(cost)
                symbol="EURUSD" if g["Reason"]=="MISSING_QUOTE_CONVERSION:USD" else g["Symbol"]
                if facts.get((symbol,at)):matched[cost].add(at)
        for book in report["CommonBooks"]:
            rr=book["Result"];unknown={q["At"] for q in book["Details"]["EquityPath"] if q["EquityEur"] is None}
            need(len(unknown)==rr["UnknownEquityClocks"],"FROZEN_BOOK_EQUITY_COUNT")
            candidate=bool(unknown&matched[cost])
            stats.append(dict(Cost=cost,Id=book["Id"],UnknownBefore=len(unknown),MatchingUnknownClocks=len(unknown&matched[cost]),SelectedForRestatement=candidate))
            if not candidate:continue
            cp=work/f"S{cost}-{book['Id']}.json"
            decrypt_file(files["checkpoints/TERMINAL/"+book["Id"]+".json"],protected,cp,key,str(p["OriginalRun"]))
            prepared.append(dict(Cost=cost,Id=book["Id"],Report=str(reportpath.resolve()),Checkpoint=str(cp.resolve()),
                CheckpointSha256=sha(cp),ReportSha256=sha(reportpath),UnknownBefore=len(unknown),EventChainHash=rr["EventChainHash"],CashEur=rr["CashEur"]))
    current=set(demand)
    write(OUT/"requirement-union.json",dict(SourceSha256=p["SourceSha256"],OriginalUnknownBookObservations=6335,
        PriorDistinctRequirements=len(old_req),OrdinalDistinctRequirements=len(current),Overlap=len(old_req&current),
        GlobalDistinctRequirements=len(old_req|current),AdditionalDistinctRequirements=len(current-old_req),
        ReusableFacts=108,MatchingClockCandidatesByScenario={str(c):len(matched[c]) for c in (0,2)},Books=stats,
        Requirements=[dict(Symbol=k[0],At=k[1],Reason=k[2],Costs=sorted(v),PresentInPrior=k in old_req) for k,v in sorted(demand.items())],
        CandidateMatchesAreNotRecoveredEquity=True,OriginalPoliciesReplayed=0,SourceBrokerRequests=0))
    plan=dict(Cases=prepared,Root=str(root.resolve()),SourceSha256=p["SourceSha256"])
    if prepared:
        protected=catalog/"reusable-valuation-evidence-protected"
        files=manifest(protected,key,p["Catalog"]["Run"],p["SourceSha256"],sha(Path("ops/reusable-valuation-evidence-20261204.json")))
        recovered=work/"recovered-registry.json"
        decrypt_file(files["reusable-registry.json"],protected,recovered,key,str(p["Catalog"]["Run"]))
        rows=read(recovered)["Rows"];need(len(rows)==108,"FROZEN_108_FACTS")
        updated=work/"combined-registry.json";append_registry(Path(paths["Registry"]),updated,rows);recovered.unlink()
        binary=work/"ordinal-binary";spec=p["Binary"];verified_download(spec["Artifact"],p["OriginalRun"],spec["Sha256"],binary)
        dll=list(binary.rglob("Mxm.Replay.dll"));need(len(dll)==1,"EXACT_ORIGINAL_REPRICER")
        plan.update(Binary=str(dll[0].resolve()),Registry=str(updated.resolve()),RegistrySha256=sha(updated))
    write(work/"execution.json",plan)
def evaluate(work):
    p=check();need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"FROZEN_CREDENTIAL_FREE_REPRICE")
    x=read(work/"execution.json");root=Path(x["Root"]);results=[]
    need(sha(root/"source.json")==p["SourceSha256"],"FROZEN_SOURCE_RECHECK")
    if x["Cases"]:need(sha(x["Registry"])==x["RegistrySha256"],"FROZEN_REGISTRY_RECHECK")
    env=dict(os.environ,MXM_ECONOMIC_BOTH_COVERED_HELD_MARKS="1",MXM_ECONOMIC_FROZEN_MARKET_TIME_PREFIX="1",
        MXM_ECONOMIC_FROZEN_WALL_TIME_FX="1",MXM_ECONOMIC_COMPACT_REGISTRY="1",MXM_ECONOMIC_STREAM_REGISTRY="1")
    for item in x["Cases"]:
        target=OUT/f"S{item['Cost']}-{item['Id']}-equity.json"
        need(sha(item["Report"])==item["ReportSha256"] and sha(item["Checkpoint"])==item["CheckpointSha256"],"FROZEN_ORIGINAL_INPUT")
        subprocess.run(["dotnet",x["Binary"],"--frozen",str(root/"source.json"),str(root/"verified-protection"),
            x["Registry"],item["Checkpoint"],item["Report"],item["Id"],str(target)],env=env,check=True)
        r=read(target)
        need(r["OriginalReportSha256"]==item["ReportSha256"] and r["CheckpointSha256"]==item["CheckpointSha256"] and
            r["EventChainHash"]==item["EventChainHash"] and abs(r["CashEur"]-item["CashEur"])<Decimal(".00000001") and
            r["UnknownBefore"]==item["UnknownBefore"] and r["UnknownAfter"]+r["RecoveredEquityPoints"]==r["UnknownBefore"] and
            r["NewAdmissions"]==r["OriginalPoliciesReplayed"]==r["Orders"]==0 and not r["CloudActivated"],"FROZEN_REPRICE_PARITY")
        results.append(dict(Cost=item["Cost"],Id=item["Id"],UnknownBefore=r["UnknownBefore"],UnknownAfter=r["UnknownAfter"],
            RecoveredEquityPoints=r["RecoveredEquityPoints"],EventChainHash=r["EventChainHash"],CashEur=r["CashEur"]))
        Path(item["Checkpoint"]).unlink()
        write(OUT/"partial-equity.json",dict(Results=results,Complete=False))
        print("FROZEN_ORDINAL_REPRICE",item["Cost"],item["Id"],r["RecoveredEquityPoints"],flush=True)
    n=sum(r["RecoveredEquityPoints"] for r in results)
    write(OUT/"summary.json",dict(Study=p["Study"],RepricedBooks=len(results),Results=results,
        AdditionalEquityPoints=n,RemainingOrdinalBookObservations=6335-n,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,
        Orders=0,CloudActivated=False,ContinuousDrawdownCertified=False,IndependentConfirmationCertified=False))

def predictive_only(work):
    from . import owner_estate_staged_recovery as staged
    p=check();OUT.mkdir(parents=True,exist_ok=True);work.mkdir(mode=0o700,parents=True)
    os.environ["MXM_ESTATE_MONETARY_RESUME"]="1"
    root,receipt=staged.restore_source(work/"source")
    need(sha(root/"source.json")==p["SourceSha256"]==receipt["SourceSha256"],"PREDICTIVE_AUTHENTIC_SOURCE")
    spec=p["Books"][0];folder=work/"ordinal-S0"
    verified_download(spec["Artifact"],p["OriginalRun"],spec["Sha256"],folder)
    reportpath=folder/"evidence/ordinal-cohort/result.json";report=read(reportpath)
    need(report["Study"]=="MONETARY_ORDINAL_COHORT_1" and report["Stress"]==0 and
        report["SourceSha256"]==p["SourceSha256"] and report["Orders"]==0 and not report["CloudActivated"],"PREDICTIVE_ORIGINAL_REPORT")
    protected=folder/"ordinal-cohort-protected"
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    files=manifest(protected,key,p["OriginalRun"],p["SourceSha256"],report["ProtocolSha256"])
    prediction=work/"predictions.jsonl"
    decrypt_file(files["checkpoints/PREDICTIVE/predictions.jsonl"],protected,prediction,key,str(p["OriginalRun"]))
    result=predictive(report,read(root/"source.json"),prediction,p["OriginalRevision"])
    result.update(OriginalResultSha256=sha(reportpath),OriginalPredictionsSha256=sha(prediction),SourceSha256=p["SourceSha256"])
    write(OUT/"predictive-population.json",result);prediction.unlink()
    print("PREDICTIVE_RECONCILED",result["All"],result["First"],flush=True)

def classification_only(work):
    p=read(REPAIR);work.mkdir(mode=0o700,parents=True);OUT.mkdir(parents=True,exist_ok=True)
    registration=read(Path("research/estate_staged_monetary_resume_4.json"))
    spec=registration["Artifacts"]["PreparedSource"]
    need(spec["Id"]==p["SourceArtifact"] and spec["RunId"]==p["SourceRun"] and spec["Sha256"]==p["SourceArchiveSha256"] and
        registration["SourceSha256"]==p["SourceSha256"],"CLASSIFICATION_SOURCE_MANIFEST")
    # Read the already recovered receipt, no key, no broker call, no repeat decryption.
    folder=work/"partial";verified_download(p["Artifact"],p["Run"],p["Sha256"],folder)
    path=folder/"official-classification-receipt.json"
    d=read(path);rows=d["Rows"]
    need(d["SourceSha256"]==p["SourceSha256"] and d["ClassificationOrigin"]=="EXACT_AUTHENTIC_REPLAY_SOURCE_OFFICIAL_ASSET_CLASS" and
        d["NoNameInference"] is True and d["AccountCurrentMappingCertified"] is False and d["CloudRuntimeCertified"] is False and
        len(rows)==len({x["Symbol"] for x in rows})==d["Mapped"]==61 and d["Unmapped"]==0 and
        len({x["OfficialAssetClass"] for x in rows})==16 and
        all(isinstance(x["Symbol"],str) and x["Symbol"] and isinstance(x["OfficialAssetClass"],str) and x["OfficialAssetClass"] for x in rows),
        "CLASSIFICATION_AUTHENTIC_PARTIAL_RECEIPT")
    (OUT/"official-classification-receipt.json").write_bytes(path.read_bytes())
    write(OUT/"classification-provenance.json",dict(PartialArtifact=p["Artifact"],PartialArchiveSha256=p["Sha256"],
        ReceiptSha256=sha(path),PreparedSource=spec,SourceSha256=p["SourceSha256"],SourceAcquiredAt=d["SourceAcquiredAt"],
        Symbols=61,DistinctOfficialClasses=16,Unmapped=0,ConflictingDuplicateNames=0,
        CrossCaptureConflictsChecked=False,CurrentAccountCompletenessCertified=False,NoBrokerRequests=True))
    print("VERIFIED_CLASSIFICATION_RECEIPT "+json.dumps(d,separators=(",",":")),flush=True)
    print("VERIFIED_CLASSIFICATION_SHA "+sha(path),flush=True)

def origin_selftest():
    from .guard import CaptureContractError
    report=dict(SourceSha256="s",ProtocolSha256="p")
    for source,(h,windows) in HORIZONS.items():
        for window in windows:
            f=dict(Source=source,HorizonBars=h,OriginAt=10,At=11,ValidUntil=10+h*HOUR)
            x=dict(Forecast=f,HistoryBars=window,SourceSha256="s",ProtocolSha256="p",PredictorRevision="r")
            verify_origin(x,report,"r")
            for bad in (dict(x,HistoryBars=999),dict(x,PredictorRevision="wrong"),
                        dict(x,Forecast=dict(f,HorizonBars=3,ValidUntil=10+3*HOUR))):
                try:verify_origin(bad,report,"r")
                except CaptureContractError:pass
                else:raise AssertionError("ORIGIN_NEGATIVE_CONTROL")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","predictive","classification","prepare","evaluate"])
    a.add_argument("--work",type=Path);v=a.parse_args();selftest();origin_selftest();check()
    if v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    elif v.stage=="predictive":predictive_only(v.work)
    elif v.stage=="classification":classification_only(v.work)
