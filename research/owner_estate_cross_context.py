"""Restore exact existing estate and test new causal information channels.
No re-scoring of the preceding persistence study; no new broker requests."""
import argparse,os,subprocess
from pathlib import Path
from . import owner_recent_estate_gap_tail_consumption as gap
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
REG=Path("ops/estate-cross-context-20261216.json")
OUT=Path("evidence/estate-cross-context")
EXPECTED={"Study":"OWNER_ESTATE_CROSS_CONTEXT_1","PriorEvidenceCommit":"30548e6c9fb56de488ff1166ece14232154113d7","CombinedManifestSHA256":"7859b4b0f2f36e0b6fb2b3d6531a024023df17749e9fca0dff7196899c8fdde4","Series":709,"Markets":111,"ReferenceTargets":13,"SelectionFrom":"2026-05-01","ExposedFrom":"2026-08-01","PriceInformationOnly":True,"SourceBrokerRequests":0,"OriginalStudiesReplayed":0,"Orders":0,"CloudActivated":False,"PortfolioEvaluated":False}
def adaptive_scope():
    global REG, OUT, EXPECTED
    REG=Path('ops/estate-adaptive-donor-20261216.json')
    OUT=Path('evidence/estate-adaptive-donor')
    EXPECTED=dict(EXPECTED,Study='OWNER_ESTATE_ADAPTIVE_DONOR_1',PriorInformationBlob='0216791891e70c099c7822fe7c5977d166558583',Method='Matured prequential paired donor skill; signed ridge correction; top1/top4 H1 zero and one hour lags, optional local M15/M5; equal pool comparator on common clocks; no future selection')
def v2_scope():
    global REG, OUT, EXPECTED
    adaptive_scope()
    REG=Path("ops/estate-donor-v2-20261216.json")
    OUT=Path("evidence/estate-donor-v2")
    EXPECTED=dict(EXPECTED,Study="OWNER_ESTATE_DONOR_CAUSAL_V2",Method="Own-only H1 control; optional current/lagged H1 and local fine donors; decayed paired skill; distinct groups; full and missing-pool support; phase lineage")
def check():
    p=read(REG)
    need(p==EXPECTED,"ESTATE_CROSS_SCOPE")
    gap.check()
    return p
def prepare(work):
    p=check()
    gap.OUT=OUT/"restoration"
    gap.prepare(work)
    combined=work/"view/manifest.json"
    need(sha(combined)==p["CombinedManifestSHA256"],"ESTATE_CROSS_PRIOR_MANIFEST")
    roster=read(combined)
    need(len(roster)==p["Series"] and len({(x["Symbol"],x["Timeframe"]) for x in roster})==p["Series"] and
        len({x["Symbol"] for x in roster})==p["Markets"],"ESTATE_CROSS_EXACT_ROSTER")
    base=work/"prior/Base/reconciled-estate"
    overlay=work/"prior/overlay/reconciled-estate"
    prior=read(work/"prior/overlay-public/overlay-receipt.json")
    changed={x["New"]["File"] for x in prior["ChangedSeries"]}
    bound=[]
    for item in roster:
        name=item["File"]
        need(Path(name).name==name,"ESTATE_CROSS_MEMBER_PATH")
        if item["Timeframe"] in ("H1","M15"):
            path=work/"view"/name
        else:
            path=(overlay if name in changed else base)/name
        need(path.is_file() and sha(path)==item["Sha256"],"ESTATE_CROSS_MEMBER_RESTORE")
        bound.append(dict(item,File=str(path.relative_to(work))))
    write(work/"cross-manifest.json",bound)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    write(OUT/"source-binding.json",dict(PriorCombinedManifestSHA256=sha(combined),
        BoundManifestSHA256=sha(work/"cross-manifest.json"),Series=len(bound),Markets=p["Markets"],
        OriginalStudiesReplayed=0,SourceBrokerRequests=0,Orders=0))
def evaluate(work):
    p=check();b=read(OUT/"source-binding.json");manifest=work/"cross-manifest.json"
    need(sha(manifest)==b["BoundManifestSHA256"] and not any(os.environ.get(k) for k in
        ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN")),"ESTATE_CROSS_OFFLINE")
    subprocess.run(["dotnet","src/Mxm.PathResearch/bin/Release/net10.0/Mxm.PathResearch.dll",
        ("--estate-donor-v2" if p["Study"]=="OWNER_ESTATE_DONOR_CAUSAL_V2" else "--estate-adaptive-donor" if p["Study"]=="OWNER_ESTATE_ADAPTIVE_DONOR_1" else "--estate-cross-context"),str(work),str(manifest),str(OUT/"information.json")],check=True)
    s=read(OUT/"information.json")
    need(s["Study"]==p["Study"] and s["ManifestSha256"]==b["BoundManifestSHA256"] and
        len(s["Coverage"])==p["Series"] and len(s["Results"])==p["ReferenceTargets"] and s["PriceInformationOnly"] and
        not s["PortfolioEvaluated"] and not s["IndependentConfirmationCertified"] and s["Orders"]==0 and not s["CloudActivated"],
        "ESTATE_CROSS_NATIVE_OUTPUT")
    if p["Study"]=="OWNER_ESTATE_DONOR_CAUSAL_V2":
        need(sum(x["AdaptiveV2"]["Exposed"]["Matched"] for x in s["Results"])>0,"ESTATE_V2_ACTUAL_CONSUMPTION")
        need(all(x["AdaptiveV2"]["GroupDeduplicated"] and x["AdaptiveV2"]["LocalControl"]=="OWN_CLOSED_H1_ONLY" for x in s["Results"]),"ESTATE_V2_SCOPE")
        print("ESTATE_V2_MATCHED",sum(x["AdaptiveV2"]["Exposed"]["Matched"] for x in s["Results"]),flush=True)
        return
    if p["Study"]=="OWNER_ESTATE_ADAPTIVE_DONOR_1":
        need(all(len(x["Adaptive"]["Exposed"])==4 and len({z["Matched"] for z in x["Adaptive"]["Exposed"]})==1 for x in s["Results"]),"ESTATE_ADAPTIVE_COMMON_SUPPORT")
        need(sum(x["Adaptive"]["Exposed"][0]["Matched"] for x in s["Results"])>0,"ESTATE_ADAPTIVE_ACTUAL_CONSUMPTION")
        print("ESTATE_ADAPTIVE_MATCHED",sum(x["Adaptive"]["Exposed"][0]["Matched"] for x in s["Results"]),flush=True)
        return
    need(sum(x["Breadth"]["Exposed"]["Matched"] for x in s["Results"])>0,"ESTATE_CROSS_ACTUAL_BREADTH_CONSUMPTION")
    print("ESTATE_CROSS_MATCHED",sum(x["Breadth"]["Exposed"]["Matched"] for x in s["Results"]),
        sum(x["M15Increment"]["Exposed"]["Matched"] for x in s["Results"]),sum(x["M5Increment"]["Exposed"]["Matched"] for x in s["Results"]),flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);a.add_argument("--adaptive",action="store_true");a.add_argument("--v2",action="store_true");v=a.parse_args()
    if v.v2:v2_scope()
    elif v.adaptive:adaptive_scope()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
