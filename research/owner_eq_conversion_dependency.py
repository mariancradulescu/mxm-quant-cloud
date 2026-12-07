"""FX dependency-specific reuse of authenticated archive intervals; native valuation only."""
import argparse,os,subprocess
from collections import defaultdict
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from . import owner_eq_alternate_monetary_restatement as alt
from . import owner_eq_source_provenance as prov
from . import owner_authentic_funding_equity_source as base
from . import owner_frozen_risk_equity_stage_readback as original

STUDY="OWNER_EQ_CONVERSION_DEPENDENCY_1"
REG=Path("ops/eq-conversion-dependency-20261207.json")
OUT=Path("evidence/eq-conversion-dependency")

def paths_to_eur(asset,routes):
    graph=defaultdict(set);edges={}
    for route in routes.values():
        for hop in route:
            s,a,b=hop["Symbol"],hop["BaseAsset"],hop["QuoteAsset"]
            need(a!=b and (s not in edges or edges[s]==(a,b)),"EQ_FX_OFFICIAL_EDGE")
            edges[s]=(a,b);graph[a].add((b,s));graph[b].add((a,s))
    found=set()
    def visit(a,seen,path):
        if a=="EUR":
            found.add(tuple(path));return
        if len(path)==4:return
        for b,s in sorted(graph[a]):
            if b not in seen:visit(b,seen|{b},path+[s])
    visit(asset,{asset},[])
    return sorted(found)

def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["PriorRun"]==47755600848 and
        p["OriginalUnknown"]==17830 and p["PriorConditional"]==3086 and p["Remaining"]==14744 and
        p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        not p["CloudActivated"] and not p["GlobalDrawdownCertified"],"EQ_FX_REGISTRATION")
    alt.check();prov.check()
    sample={"USD":[{"Symbol":"EURUSD","BaseAsset":"EUR","QuoteAsset":"USD"}],
        "GBP":[{"Symbol":"GBPUSD","BaseAsset":"GBP","QuoteAsset":"USD"}]}
    need(paths_to_eur("GBP",sample)==[("GBPUSD","EURUSD")] and paths_to_eur("EUR",sample)==[()] and
        paths_to_eur("JPY",sample)==[],"EQ_FX_PATH_TEST")
    return p

def prepare(work):
    p=check();alt.prepare(work)
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    d=alt.restore_member(work,"evidence/eq-alternate-monetary-restatement",p["PriorCommit"],p["PriorRun"],alt.STUDY,
        p["SummaryBlob"],p["ReceiptBlob"],p["ManifestSha256"],p["WitnessSha256"],
        "conditional-equity-witnesses.json","previous-equity.json",key)
    need(d["ProtectedWitnessSha256"]==p["WitnessSha256"] and
        sum(x["RecoveredConditionalModelEquity"] for x in d["Reports"])==p["PriorConditional"],"EQ_FX_PRIOR")
    x=prov.check()["AlternativeRegistry"]
    prov.verified_download(x["Artifact"],x["Run"],x["ArchiveSha256"],work/"fx-archive")

def row_key(r):
    w=r["Witness"]
    return (r["Symbol"],r["Side"],w["SearchFrom"],w["SearchThrough"],w["At"],prov.exact_price(w["Price"]),r["EvidenceSha256"])

def clock_key(x):return (x["Id"],x["Cost"],x["At"])

def evaluate(work,dll):
    p=check();a=alt.check();q=prov.check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"EQ_FX_NO_CREDENTIALS")
    b=read(work/"binding.json")
    need(b["LifecycleWitnesses"]==base.check()["LifecycleWitnesses"] and sha(work/"original-source.json")==a["SourceSha256"] and
        sha(work/"candidates.json")==a["WitnessSha256"] and sha(work/"prior-marks.json")==q["WitnessSha256"] and
        sha(work/"previous-equity.json")==p["WitnessSha256"],"EQ_FX_BINDING")
    prior=read(work/"previous-equity.json");old={clock_key(x):x for x in prior}
    need(len(prior)==len(old)==p["PriorConditional"],"EQ_FX_PRIOR_ROSTER")
    src=read(work/"original-source.json");routes=src["Routes"]
    contracts={m["Market"]["Name"]:m["Market"]["DatedDevelopment"]["Contract"] for m in src["Markets"]
        if m["Market"].get("DatedDevelopment") is not None}
    del src
    queries=[];demand=defaultdict(set);asset_clocks=set();no_route=set();route_cache={}
    for pin in b["LifecycleWitnesses"]:
        path=work/"queries"/f"S{pin['Cost']}-B{pin['Book']}-equity.json"
        need(sha(path)==pin["EquitySha256"],"EQ_FX_QUERY")
        book=read(path)
        for x in book["Queries"]:
            key=(book["Id"],book["Cost"],x["At"])
            if key in old:continue
            assets=set()
            for pos in x["Positions"]:
                c=contracts[pos["Symbol"]]
                # USD candidate conservative; native fees decide actual dependency.
                assets.update(v for v in (c["QuoteAsset"],c.get("MinimumCommissionAsset"),"USD") if v and v!="EUR")
            queries.append((key,sorted(assets)))
            for asset in assets:
                if asset not in route_cache:route_cache[asset]=paths_to_eur(asset,routes)
                t=x["At"];asset_clocks.add((asset,t))
                if not route_cache[asset]:no_route.add((asset,t))
                for path in route_cache[asset]:
                    for sym in path:
                        for side in ("BID","ASK"):demand[sym,side].add(t)
    need(len(queries)==p["Remaining"],"EQ_FX_REMAINING_ROSTER")
    spec=q["AlternativeRegistry"]
    matches,conflicts,count=prov.scan_alternative(work/"fx-archive/verified-valuation-registry.json",demand,spec["ProvenPrefixes"])
    candidate_assets=set()
    for asset,t in asset_clocks:
        if any(all((sym,s,t) in matches for sym in path for s in ("BID","ASK")) for path in route_cache[asset]):
            candidate_assets.add((asset,t))
    all_assets=sum(bool(assets) and all((v,k[2]) in candidate_assets for v in assets) for k,assets in queries)
    rows={};primary_clocks=set()
    for x in read(work/"candidates.json"):
        for s in x["Sides"]:
            if s["AlternativeCoverage"] not in ("EXACT_QUERY_THROUGH","WITHIN_AUTHENTIC_PROOF_INTERVAL"):continue
            r=s["AlternativeWitness"];w=r["Witness"];t=x["At"]
            need(r["Symbol"]==x["Symbol"] and r["Side"]==s["Side"] and w["At"]<=t<=w["SearchThrough"],"EQ_FX_PRIMARY_INTERVAL")
            rows[row_key(r)]=r;primary_clocks.add((r["Symbol"],r["Side"],t))
    need(len(primary_clocks)==a["CandidateSideClocks"] and len(rows)==104,"EQ_FX_PRIMARY_REUSE")
    for r in matches.values():rows[row_key(r)]=r
    coverage=dict(ArchiveRows=count,DemandedSideClocks=sum(map(len,demand.values())),CandidateSideClocks=len(matches),
        ConflictingSideClocks=len(conflicts),DistinctAssetClocks=len(asset_clocks),AssetsWithNoOfficialRoute=len(no_route),
        CompleteArchiveOnlyAssetRouteClocks=len(candidate_assets),AllPotentialAssetRoutesCandidateQueryAppearances=all_assets,
        UniqueCombinedPrefixRows=len(rows),DemandedSymbols=sorted({s for s,_ in demand}))
    OUT.mkdir(parents=True,exist_ok=True)
    result=dict(Study=STUDY,Registration=p,Coverage=coverage,PriorConditionalPreserved=p["PriorConditional"],
        AdditionalConditionalAccepted=0,RemainingUnknown=p["Remaining"],NativeEvaluationPerformed=False,
        PriorPreservationGate=None,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        ExecutableLiquidityCertified=False,GlobalDrawdownCertified=False,IndependentConfirmation=False,PolicyUnchanged=True)
    if not conflicts:
        write(work/"combined.json",list(rows.values()))
        with (work/"prior-marks.json").open(encoding="utf-8") as f:
            parser=prov.Bounded(f)
            compact=[{"Id":x["Id"],"Cost":x["Cost"],"Mark":x["Mark"]} for x in parser.array() if x["Mode"]=="COMPOSED_OFFICIAL_FX"]
            need(parser.peek()=="","EQ_FX_MARK_TRAILING")
        write(work/"prior-compact.json",compact)
        registry=work/"frozen-funding-recovery/verified-prefix-registry.json"
        need(sha(registry)==a["OriginalRegistrySha256"],"EQ_FX_REGISTRY")
        dest=work/"native-fx.json"
        subprocess.run(["dotnet",str(dll),"--alternate-equity",str(work/"original-source.json"),str(work/"source/verified-protection"),
            str(registry),str(work/"combined.json"),str(work/"prior-compact.json"),str(work/"queries"),str(dest)],check=True)
        d=read(dest);new=read(Path(str(dest)+".private"));by={clock_key(x):x for x in new}
        need(d["Study"]==alt.STUDY and d["AlternateRegistrySha256"]==sha(work/"combined.json") and
            d["PriorSupportedMarkAppearances"]==1175 and d["PositionAppearances"]==22321 and
            d["OriginalPoliciesReplayed"]==d["SourceBrokerRequests"]==d["Orders"]==0 and not d["GlobalDrawdownCertified"] and
            len(new)==len(by)==sum(x["RecoveredConditionalModelEquity"] for x in d["Reports"]),"EQ_FX_NATIVE_SCOPE")
        missing=sum(k not in by for k in old);changed=sum(k in by and by[k]!=v for k,v in old.items())
        gate=missing==changed==0 and all(x["PriorSupportedMarkChanged"]==0 for x in d["Reports"])
        result.update(NativeEvaluationPerformed=True,PriorPreservationGate=gate,PriorConditionalMissing=missing,
            PriorConditionalChanged=changed,NativeReports=d["Reports"],AdditionalConditionalAccepted=len(by)-len(old) if gate else 0,
            RemainingUnknown=p["OriginalUnknown"]-len(by) if gate else p["Remaining"])
        m=seal_files([(Path(str(dest)+".private"),Path("conditional-equity-witnesses.json"))],OUT/"protected",
            (work/"recipient.pem").read_bytes(),os.environ["GITHUB_RUN_ID"],STUDY,original.SOURCE,protocol_sha=original.PROTOCOL)
        result["ProtectedWitnessSha256"]=m["Files"][0]["Sha256"]
    write(OUT/"summary.json",result)

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"])
    a.add_argument("--work",type=Path);a.add_argument("--dll",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work,v.dll)
