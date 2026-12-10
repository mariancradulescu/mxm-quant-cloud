"""Reuse already authenticated held prefixes before any new capture.
Exact 34 V3 clocks only; no broker calls, raw registry not published.
"""
import argparse,collections,hashlib,os,shutil,struct,subprocess
from pathlib import Path
from . import owner_v3_held_mark_repair as repair
from . import owner_eq_source_provenance as provenance
from . import owner_annual_view_tick_week as week
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
REG=Path("ops/v3-held-alternative-prefix-20261210.json")
OUT=Path("evidence/v3-held-alternative-prefix")
PRIOR=(16375706830,48491574928,"9a115368cf3df4f128c638ae5731df351dd563c4c1e95c368bb708d9fa1d8cf2")
ALTERNATIVE=(15193665248,45983234609,"bc2135886c49dd8504c75141bad1f2794756f7dad145bb5663e593e66d9352e3")
def check():
    p=read(REG)
    need(p==dict(Study="OWNER_V3_ALTERNATIVE_HELD_PREFIX_1",Prior=list(PRIOR),Alternative=list(ALTERNATIVE),
        ExpectedClocks=34,ExpectedAppearances=45,ExpectedRegistryRows=3068616,
        SourceBrokerRequests=0,Orders=0,CloudActivated=False),"V3_ALTERNATIVE_REGISTRATION")
    repair.check(repair.RESIDUAL)
    a=provenance.check()["AlternativeRegistry"]
    need([a["Artifact"],a["Run"],a["ArchiveSha256"]]==list(ALTERNATIVE) and a["ProvenPrefixes"]==p["ExpectedRegistryRows"],
        "V3_ALTERNATIVE_ORIGINAL_ACCOUNT_PROVENANCE")
    return p
def demands(report,p):
    need(report["Targets"]==p["ExpectedClocks"] and report["RecoveredOriginalGaps"]==0 and
        report["RecoveredAffectedAppearances"]==0 and not report["AffectedBooks"] and report["Orders"]==0 and
        not report["CloudActivated"],"V3_ALTERNATIVE_PRIOR_RESULT")
    rows=[r for r in report["Receipts"] if r["IsOriginalGap"]]
    need(len(rows)==34 and sum(len(r["Costs"]) for r in rows)==45 and
        len({(r["Source"],r["Symbol"],r["At"]) for r in rows})==34 and
        all(r["RecoveryStatus"]=="CLOSED_PREFIX_COVERAGE_OR_REOPEN_UNSUPPORTED" for r in rows),"V3_ALTERNATIVE_PRIOR_ROSTER")
    targets=collections.defaultdict(set)
    for r in rows:
        for side in ("BID","ASK"):targets[r["Symbol"],side].add(r["At"])
    return rows,targets
def spans(path):
    if not path.exists():return []
    raw=path.read_bytes();need(len(raw)%16==0,"V3_ALTERNATIVE_COVERAGE_WIDTH")
    rows=list(struct.iter_unpack("<qq",raw))
    need(all(0<a<=b for a,b in rows),"V3_ALTERNATIVE_COVERAGE_DOMAIN")
    return rows
def gaps(rows,matches,conflicts,manifest):
    # Reuse actual protected tape coverage, not the age of the last quote.
    # No request for already covered milliseconds; deduplicate each physical side/day.
    requested=collections.defaultdict(list);basis=[]
    for r in rows:
        name=r["Symbol"];at=r["At"];s=next(x for x in manifest["Sources"] if x["Label"]==r["Source"])
        directory=Path(s["TickDirectory"]);symbol=next(x for x in r["SourceSides"] if x["Symbol"]==name)
        for side in ("BID","ASK"):
            k=(name,side,at);observed=symbol[side.title()]["LastObservationAt"]
            need(type(observed) is int and observed<=at and symbol[side.title()]["CompleteThroughClock"] is False,
                "V3_ALTERNATIVE_ORIGINAL_SIDE")
            prefix=hashlib.sha256(name.encode()).hexdigest()+"-"+side.lower()+"-"
            coverage=[v for lane in ("full-session","eer1") for v in spans(directory/(prefix+lane+".coverage"))]
            missing=week.subtract(observed,at,coverage)
            need(bool(missing),"V3_ALTERNATIVE_ADAPTER_COVERAGE_MISMATCH")
            # Alternative prefix at this exact clock still requires native
            # conflict/calendar validation; do not treat it as raw tick coverage.
            basis.append(dict(Source=r["Source"],Symbol=name,Side=side,At=at,ObservedAt=observed,
                Missing=missing,AlternativePrefix=k in matches,AlternativeConflict=k in conflicts))
            for lo,hi in missing:
                for day in range(lo//week.DAY*week.DAY,hi//week.DAY*week.DAY+week.DAY,week.DAY):
                    requested[day,name,side].append((max(lo,day),min(hi,day+week.DAY-1)))
    plan=[]
    for (day,name,side),intervals in sorted(requested.items()):
        merged=[]
        for lo,hi in sorted(intervals):
            if merged and lo<=merged[-1][1]+1:merged[-1][1]=max(hi,merged[-1][1])
            else:merged.append([lo,hi])
        plan.append(dict(Day=day,Symbol=name,Side=side,Windows=merged))
    return basis,plan
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    prior=work/"prior";alternative=work/"alternative"
    verified_download(*PRIOR,prior);subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=prior,stdout=subprocess.DEVNULL,check=True)
    rows,targets=demands(read(prior/"source-readback.json"),p)
    verified_download(*ALTERNATIVE,alternative)
    registry=alternative/"verified-valuation-registry.json"
    matches,conflicts,count=provenance.scan_alternative(registry,targets,p["ExpectedRegistryRows"])
    # A row selected for another clock cannot reintroduce a conflicting witness.
    matches={k:x for k,x in matches.items() if not any((k[0],k[1])==(s,d) and
        x["Witness"]["At"]<=t<=x["Witness"]["SearchThrough"] for s,d,t in conflicts)}
    # Native registry receives only the rows relevant to exact demanded clocks,
    # retaining original witness bounds and evidence identifiers. No invented prices.
    unique={__import__("json").dumps(x,sort_keys=True,default=str):x for x in matches.values()}
    selected=work/"selected-prefixes.json";write(selected,dict(Rows=list(unique.values())))
    shutil.rmtree(alternative);shutil.rmtree(prior)
    child=work/"v3";repair.prepare(child,repair.RESIDUAL)
    basis,plan=gaps(rows,matches,conflicts,read(child/"v3-manifest.json"))
    OUT.mkdir(parents=True,exist_ok=True)
    write(OUT/"coverage-plan.json",dict(Study=p["Study"],Prior=list(PRIOR),Alternative=list(ALTERNATIVE),
        RegistryRowsScanned=count,DistinctDemandSides=sum(len(a) for a in targets.values()),MatchedSides=len(matches),
        ConflictingSides=len(conflicts),PairedClocks=sum((r["Symbol"],"BID",r["At"]) in matches and
            (r["Symbol"],"ASK",r["At"]) in matches for r in rows),
        SelectedRegistrySha256=sha(selected),CoverageEvidence=basis,RawCoverageMissingRows=plan,
        RawCoverageGlobalInventoryComplete=False,SourceBrokerRequests=0,Orders=0,CloudActivated=False))
def evaluate(work):
    p=check();report=read(OUT/"coverage-plan.json")
    selected=work/"selected-prefixes.json"
    need(sha(selected)==report["SelectedRegistrySha256"],"V3_ALTERNATIVE_SELECTED_DIGEST")
    if report["PairedClocks"]==0:
        write(OUT/"result.json",dict(AlternativeRegistryReused=True,PairedClocks=0,PolicyEvaluations=0,
            ExactRawCoveragePlanAvailable=True,Orders=0,CloudActivated=False));return
    repair.evaluate(work/"v3",repair.RESIDUAL,selected)
    # Copy only summary; original raw witnesses remain on protected runner.
    write(OUT/"result.json",read(repair.OUT/"result.json"))
    shutil.copyfile(repair.OUT/"source-readback.json",OUT/"source-readback.json")
def main():
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    else:globals()[v.stage](v.work)
if __name__=="__main__":main()
