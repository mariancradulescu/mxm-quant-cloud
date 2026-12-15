"""Consume the exact completed gap/tail acquisition on the previously accepted view.
Restore the old inputs only as dependencies, not the already scored old window."""
import argparse,collections,hashlib,os,subprocess
from pathlib import Path
from . import owner_recent_estate_context_consumption as prior
from . import owner_annual_complete_monetary_readback as accepted
from . import owner_canonical_partition_checkpoint as cp
from . import owner_estate_staged_recovery as staged
from .verified_research_cache import sha
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/recent-estate-gap-tail-consumption-20261215.json")
OUT=Path("evidence/recent-estate-gap-tail-consumption")
STUDY="OWNER_RECENT_ESTATE_GAP_TAIL_CONSUMPTION_2"
def check():
    p=read(REG)
    need(p=={"Study":"OWNER_RECENT_ESTATE_GAP_TAIL_CONSUMPTION_2","SourceRun":49550488889,"SourceRevision":"2c3be0c964c04195033b194e74c71c64ca4a03fb","PriorCombinedCommit":"1b5a14e805300c77c3b0033b7e4542dfd1cc0315","PriorCombinedReceiptSHA256":"0d0cf5120f88311d2606f91dfc1b26ee802a8bb17b59a4196db56d66a2cf034e","PriorCombinedManifestSHA256":"66bc85da2ef85b3423b016a3a745b89182cf9b8f99000ce259677f7688d6636f","SourceReceiptSHA256":"f610731308d3f468507fb454ab91157e6bbf3458997fa8853da16a5bccb215d9","PlanSHA256":"58e290b735b03ea79865e17548d84d8a393f3193f43c119a504bedee71fc452b","CanonicalManifestSHA256":"5ceb0f85c7f1202e38b35647256c6cd9c096ed05dea394b6c6b7d31e9ed15d38","DeltaManifestSHA256":"ca12405a0b6020806214b35cc79a89d2a58992c2864993ab8853547753bfe438","Artifacts":{"Source":{"Id":16884013427,"Sha256":"51f0d040119984a0bf6dabed02fc05a5b28235f69ec1e142b2cdbe9cf03e650c"},"Canonical":{"Id":16884798104,"Sha256":"447e049c54d7d34945a7968bc94cd4a7f800a669d0c34c67c7bbae3725fee381"},"Receipt":{"Id":16884833096,"Sha256":"808c3caff684d4aae9ea8446aa3f3bcd40193275cbb8dffd6267a0f7aabdc235"},"Delta":{"Id":16884948126,"Sha256":"e09e142a235fd49eff01a4b91056d9530e7ea21fb508ad505b928b258e892be5"},"Plan":{"Id":16883947501,"Sha256":"7e32cea0a0b40602b1b36802e0a2cf9a360e576e343ac5400539f8952dc5fdd1"}},"From":1797292800000,"Until":1797336000000,"NativeSeries":220,"Markets":111,"TargetSeries":222,"GapRequests":242,"TailRequests":222,"EmptyTailResponses":26,"GapBars":109121,"TailBars":4371,"RawBars":113492,"CanonicalPartitions":4006,"Orders":0,"NewBrokerRequests":0,"PriorScoresRepeated":False,"CloudActivated":False},"GAP_TAIL_EXACT_REGISTRATION")
    prior.literal()
    return p
def census(p,q,plan):
    rows=q["Rows"]
    keys=("Symbol","Timeframe","From","UntilExclusive","Purpose")
    k=lambda x:tuple(x[n] for n in keys)
    need(len(rows)==len({k(x) for x in rows})==464 and {k(x) for x in rows}=={k(x) for x in plan["Targets"]} and
        q["SourceRequests"]==465 and all(x["ResponseStatus"]=="COMPLETE_RESPONSE" and
            x["Status"] in ("CLOSED_ROWS_VERIFIED","EXPECTED_RESPONSE_WITH_EMPTY_SERIES") and
            x["Diagnostics"]["hasMore"] is False and x["Diagnostics"]["acceptedRows"]==x["AcceptedRows"] for x in rows),
        "GAP_TAIL_COMPLETE_RESPONSE_ROSTER")
    groups={}
    for purpose,n,bars,empty in (("KNOWN_TAIL_GAP",242,109121,0),("NEW_CLOSED_TAIL",222,4371,26)):
        rr=[x for x in rows if x["Purpose"]==purpose]
        need(len(rr)==n and sum(x["AcceptedRows"] for x in rr)==bars and sum(x["AcceptedRows"]==0 for x in rr)==empty,
            "GAP_TAIL_EXACT_RESPONSE_COUNTS")
        groups[purpose]=dict(Requests=n,AcceptedRows=bars,EmptyResponses=empty)
    return groups
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    prior.fetch(p,"Receipt",work/"public");prior.fetch(p,"Plan",work/"plan")
    q=read(work/"public/summary.json");plan=read(work/"plan/plan.json")
    need(sha(work/"public/summary.json")==p["SourceReceiptSHA256"] and sha(work/"plan/plan.json")==p["PlanSHA256"]==q["PlanSHA256"] and
        q["Study"]=="OWNER_RECENT_ESTATE_GAP_TAIL_2" and q["Run"]==str(p["SourceRun"]) and q["Revision"]==p["SourceRevision"] and
        q["SourceArtifact"]==p["Artifacts"]["Source"]["Id"] and q["SourceSHA256"]==p["Artifacts"]["Source"]["Sha256"] and
        q["ParentManifestSHA256"]==plan["ParentManifestSHA256"]==p["PriorCombinedManifestSHA256"] and
        q["CanonicalManifestSHA256"]==p["CanonicalManifestSHA256"] and q["NativeDeltaManifestSHA256"]==p["DeltaManifestSHA256"] and
        q["VerifiedRawClosedBars"]==q["NormalizedBars"]==p["RawBars"] and q["CanonicalPartitions"]==p["CanonicalPartitions"] and
        q["Orders"]==q["ReadbackBrokerRequests"]==0 and not q["CloudActivated"],"GAP_TAIL_EXACT_CAPTURE_BINDING")
    groups=census(p,q,plan)
    prior.fetch(p,"Canonical",work/"canonical-cipher")
    m=cp.restore_store(work/"canonical-cipher",work/"canonical",key,str(p["SourceRun"]),"RECENT_ESTATE_GAP_TAIL_20261215",[q["SourceArtifact"]])
    need(m["AggregateManifestSHA256"]==p["CanonicalManifestSHA256"] and len(m["Partitions"])==p["CanonicalPartitions"] and
        sum(x["ObservationRecords"] for x in m["Partitions"])==p["RawBars"] and
        m["InformationAuthority"]["SourceSHA256"]==q["SourceSHA256"] and m["InformationAuthority"]["Rows"]==q["Rows"],
        "GAP_TAIL_CANONICAL_DISTINCT_RESTORE")
    OUT.mkdir(parents=True,exist_ok=False);(OUT/"registration.json").write_bytes(REG.read_bytes())
    write(OUT/"canonical-readback.json",dict(Study=STUDY,SourceRun=p["SourceRun"],CanonicalManifestSHA256=p["CanonicalManifestSHA256"],
        Partitions=p["CanonicalPartitions"],RawClosedBars=p["RawBars"],DistinctRunner=True,Responses=groups,Orders=0,NewBrokerRequests=0))
    original=work/"original-evidence"
    accepted.restore_git(p["PriorCombinedCommit"],"evidence/recent-estate-context-consumption/",original,"DURABLE_SHA256SUMS",
        required_prefixes=["combined-receipt.json"])
    need(sha(original/"combined-receipt.json")==p["PriorCombinedReceiptSHA256"],"GAP_TAIL_PRIOR_RECEIPT_EXACT")
    prior.OUT=work/"prior-restore-proof";oldwork=work/"prior"
    prior.prepare(oldwork)
    oldproof=read(oldwork/"proof.json")
    need(oldproof==read(original/"combined-receipt.json") and sha(oldwork/"view/manifest.json")==p["PriorCombinedManifestSHA256"],
        "GAP_TAIL_RESTORED_PRIOR_VIEW_EXACT")
    deltaRoot=work/"delta";sealed=staged.restore_artifact(dict(p["Artifacts"]["Delta"],RunId=p["SourceRun"]),deltaRoot)
    delta=read(deltaRoot/"source.json")
    need(sealed["Study"]==q["Study"] and sealed["SourceSha256"]==sha(deltaRoot/"source.json")==p["DeltaManifestSHA256"] and
        delta==read(work/"public/manifest.json") and len(delta)==p["NativeSeries"] and sum(x["Rows"] for x in delta)==p["RawBars"],
        "GAP_TAIL_NATIVE_DELTA_EXACT")
    by={(x["Symbol"],x["Timeframe"]):x for x in delta}
    need(len(by)==len(delta),"GAP_TAIL_UNIQUE_DELTA_SERIES")
    windows=collections.defaultdict(list)
    for x in q["Rows"]:windows[(x["Symbol"],x["Timeframe"])].append(x)
    oldManifest=read(oldwork/"view/manifest.json");view=work/"view";view.mkdir()
    combined=[];proof=[];used=set()
    for item in oldManifest:
        k=item["Symbol"],item["Timeframe"]
        if item["Timeframe"] not in ("H1","M15"):
            combined.append(item);continue
        old=prior.series(oldwork/"view"/item["File"],item);newitem=by.get(k)
        new=prior.series(deltaRoot/"reconciled-estate"/newitem["File"],newitem) if newitem else []
        if newitem:used.add(k)
        for row in windows[k]:
            count=sum(row["From"]<=x["OpenAt"]<x["CloseAt"]<=row["UntilExclusive"] for x in new)
            need(count==row["AcceptedRows"],"GAP_TAIL_WINDOW_CLOSED_ROWS")
        need(sum(x["AcceptedRows"] for x in windows[k])==len(new),"GAP_TAIL_NO_OUTSIDE_WINDOW")
        rows,details=prior.combine(old,new)
        f=view/item["File"];write(f,dict(Symbol=k[0],Timeframe=k[1],Bars=rows))
        combined.append(dict(Symbol=k[0],Timeframe=k[1],File=f.name,Sha256=sha(f),Rows=len(rows)))
        proof.append(dict(Symbol=k[0],Timeframe=k[1],PriorSha256=item["Sha256"],CombinedSha256=sha(f),
            DeltaSha256=None if newitem is None else newitem["Sha256"],PriorLastClose=old[-1]["CloseAt"] if old else None,
            CombinedLastClose=rows[-1]["CloseAt"] if rows else None,
            PriorInteriorCalendarGapIntervals=sum(a["CloseAt"]<b["OpenAt"] for a,b in zip(old,old[1:])),
            CombinedInteriorCalendarGapIntervals=sum(a["CloseAt"]<b["OpenAt"] for a,b in zip(rows,rows[1:])),
            **details))
    need(used==set(by) and len(proof)==p["TargetSeries"] and sum(x["NewRows"] for x in proof)==p["RawBars"],"GAP_TAIL_COMBINATION_ROSTER")
    write(view/"manifest.json",combined)
    write(OUT/"combined-receipt.json",dict(Study=STUDY,PriorManifestSHA256=p["PriorCombinedManifestSHA256"],
        CombinedManifestSHA256=sha(view/"manifest.json"),CombinedSeries=len(combined),NativeTargetSeries=len(proof),
        Series=proof,NewBrokerRequests=0,Orders=0,PriorScoresRepeated=False,MissingProviderBarInventoryCertified=False,
        HistoricalSessionsCertified=False,SourceResponseCensus=groups))
def evaluate(work):
    p=check();v=read(OUT/"combined-receipt.json");view=work/"view"
    need(sha(view/"manifest.json")==v["CombinedManifestSHA256"] and not any(os.environ.get(k) for k in
        ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN")),"GAP_TAIL_OFFLINE_SCOPE")
    subprocess.run(["dotnet","src/Mxm.PathResearch/bin/Release/net10.0/Mxm.PathResearch.dll","--estate-recent-context",str(view),
        str(OUT/"information.json"),str(p["From"]),str(p["Until"])],check=True)
    s=read(OUT/"information.json")
    need(s["Study"]==prior.STUDY and s["ManifestSha256"]==v["CombinedManifestSHA256"] and s["EvaluatedSeries"]==p["TargetSeries"] and
        s["EvaluatedMarkets"]==p["Markets"] and s["MaturedLabelClocksAcrossSeries"]>0 and s["PriceInformationOnly"] and
        not s["PortfolioEvaluated"] and not s["IndependentConfirmationCertified"] and s["Orders"]==0 and not s["CloudActivated"],
        "GAP_TAIL_NATIVE_INFORMATION_CONSUMED")
    print("GAP_TAIL_NATIVE_CONTEXT",s["MaturedLabelClocksAcrossSeries"],sum(x["NewRows"] for x in v["Series"]),flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
