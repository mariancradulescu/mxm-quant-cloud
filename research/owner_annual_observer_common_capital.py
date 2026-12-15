"""Matched chronological portfolio ablation of previously matured observer information.
No old portfolio evaluation or forecast refit. Each alternative retains one EUR300 book."""
import argparse,json,os,subprocess
from pathlib import Path
from collections import Counter
from . import owner_annual_independent_observation as observer
from . import owner_annual_observer_horizon_and_eq_witness as horizon
from . import owner_annual_capital_and_observation_successor as prior
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .custody_new import derive_recipient
from .decode import need
REG=Path("ops/annual-observer-common-capital-20261215.json")
OUT=Path("evidence/annual-observer-common-capital")
STUDY="OWNER_ANNUAL_OBSERVER_COMMON_CAPITAL_1"
EXPECTED={"Study":"OWNER_ANNUAL_OBSERVER_COMMON_CAPITAL_1","From":1734825600000,"Until":1735430400000,"InitialCapitalEurPerAlternative":300,"Alternatives":["OBSERVER_REFERENCE_COMMON","OBSERVER_ENRICHED_COMMON"],"PriorRun":49594116353,"PriorCommit":"b45a4bbdcc612b50644ace3612ced9702b990e50","PriorBindingSha256":"8fa9afc53ef05ccb0488ff43d005bd1fe8c08f08f674f1ff6e9663f7811ce438","PriorProtocolSha256":"07f0fc895b31bacc04ebde0bdf534f1d668fb8a12227adf9581fd76e507e0f00","PriorReceiptSha256":"19644c4517b0099cb4f72689739ed4e0156ca504947cca25c921a8e4730299f5","PriorPlainSha256":"f2a44563306224dded7f3e83a909b66c65729bc262af59a9e4ec51bff6a258d3","SeedMatured":77,"CapitalResets":0,"OriginalPoliciesReplayed":0,"OriginalForecastsRefitted":0,"SourceBrokerRequests":0,"Orders":0,"CloudActivated":False,"AnnualQualification":False}
def check():
    p=read(REG);hp,old=horizon.check()
    need(p==EXPECTED and p["From"]==hp["ObservationUntil"] and p["Until"]-p["From"]==7*86400000,"COMMON_OBSERVER_SCOPE")
    return p,hp,old
def prepare(work):
    p,hp,old=check();key=observer.installed_key();observer.OUT=OUT
    observer.prepare(work,dict(old,ObservationUntil=p["Until"]),REG)
    root=work/"model-input";m=read(root/"manifest.json")
    source=work/"prior-successor"
    horizon.accepted.restore_git(hp["PriorCommit"],"evidence/annual-capital-and-observation-successor/",source,"DURABLE_SHA256SUMS",
        required_prefixes=["protected-cipher/","registration.json","input-binding.json"])
    for n,k in [("input-binding.json","PriorInputSha256"),("registration.json","PriorProtocolSha256"),("protected-cipher/checkpoint-receipt.json","PriorReceiptSha256")]:
        need(sha(source/n)==hp[k],"COMMON_OBSERVER_17_IDENTITY")
    recovered=work/"prior17"
    got=horizon.bounded.restore(source/"protected-cipher",recovered,key,hp["PriorRun"],old["Study"],hp["PriorInputSha256"],hp["PriorProtocolSha256"],required_paths=["observation-private.json"])
    need(got=={"observation-private.json":hp["PriorPlainSha256"]},"COMMON_OBSERVER_17_EXACT")
    seed=read(root/"observer-seed.json")+read(recovered/"observation-private.json")
    need(len(seed)==19,"COMMON_OBSERVER_19")
    source=work/"prior58-source"
    horizon.accepted.restore_git(p["PriorCommit"],"evidence/annual-observer-horizon-and-eq-witness/",source,"DURABLE_SHA256SUMS",
        required_prefixes=["protected-cipher/","registration.json","extension-binding.json","summary.json","eq/eq-readback.json"])
    for n,k in [("extension-binding.json","PriorBindingSha256"),("registration.json","PriorProtocolSha256"),("protected-cipher/checkpoint-receipt.json","PriorReceiptSha256")]:
        need(sha(source/n)==p[k],"COMMON_OBSERVER_58_IDENTITY")
    write(root/"observer-seed.json",seed)
    need(sha(root/"observer-seed.json")==read(source/"extension-binding.json")["NewFiles"]["observer-seed.json"],"COMMON_OBSERVER_EXACT_19")
    recovered=work/"prior58"
    receipt=read(source/"protected-cipher/checkpoint-receipt.json")
    # Recover exact management journals, never recalculate the episode.
    entries=[x for x in receipt["Files"] if x["Path"].startswith("eq/INDEPENDENT_NEXT_") and x["Path"].endswith("-management.jsonl")]
    need(len(entries)==14,"COMMON_OBSERVER_EQ_JOURNAL_ROSTER")
    expected={x["Path"]:x["Sha256"] for x in entries}
    expected["observation-private.json"]=p["PriorPlainSha256"]
    got=horizon.bounded.restore(source/"protected-cipher",recovered,key,p["PriorRun"],hp["Study"],p["PriorBindingSha256"],p["PriorProtocolSha256"],required_paths=list(expected))
    need(got==expected,"COMMON_OBSERVER_58_AND_EQ_JOURNALS_EXACT")
    eq=read(source/"eq/eq-readback.json")
    need(sha(source/"eq/eq-readback.json")=="4efcbfb700b663cb5a14e5c01f22ddc1242b16c7cfbf8d5be9390ad095c5a43c" and eq["TerminalParityCount"]==14,"COMMON_OBSERVER_EQ_READBACK")
    journals=[]
    for n in expected:
        if n.startswith("eq/"):
            with (recovered/n).open() as stream:
                journals.extend(json.loads(line) for line in stream if line.strip())
    exact=[x for x in journals if x.get("Decision")=="HELD_OPERATION_SPECIFIC_SOURCE_AUTHORITY"]
    write(OUT/"eq-directional-journal-readback.json",dict(ExactJournalFiles=14,SourceAuthorityRows=len(exact),
        OppositeOnlyRows=sum(x.get("RequiredSideKnown") is True and x.get("OppositeStale") is True and len(x.get("DirectCauses",[]))==1 for x in exact),
        ConditionalFloatingRows=sum(x.get("ConditionalFloatingEur") is not None for x in exact),
        ConditionalExitFeeRows=sum(x.get("ConditionalExitFeeEur") is not None for x in exact),
        FullEquityCertified=False,FillCertified=False,AdmissionAuthority=False,Retroqualified=0,SourceBrokerRequests=0,Orders=0))
    new=read(recovered/"observation-private.json");seed+=new
    need(len(new)==58 and len(seed)==77 and len({x["Id"] for x in seed})==77 and all(x["MonetaryComplete"] and not x["CurrentPolicy"] and x["AvailableAt"]<p["From"] for x in seed),"COMMON_OBSERVER_CAUSAL_77")
    forecasts,maturities,hs,hc=horizon.restore_h2(work,root,m,dict(hp,ObservationFrom=p["From"]))
    write(root/"observer-seed.json",seed);write(root/"observation-forecasts.json",forecasts);write(root/"observation-h2-maturities.json",maturities)
    m.update(Until=p["Until"],SegmentFrom=p["From"],NativeAnnualJointOpening=True,IndependentCycleObservation=False,
        AvailabilityAwareObservation=False,ObservationStart=None,SeparateQuoteGapGeometry=False)
    m["Files"]={n:sha(root/n) for n in [*m["Files"],"observation-h2-maturities.json"]}
    write(root/"manifest.json",m)
    write(OUT/"allocation-binding.json",dict(ManifestSha256=sha(root/"manifest.json"),CommonInputFiles=m["Files"],SeedMatured=77,
        H2ForecastMemberSha256=hs,H2Forecasts=hc,H2Maturities=len(maturities),OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0))
def evaluate(work):
    p,_,_=check();root=work/"model-input";m=read(root/"manifest.json");b=read(OUT/"allocation-binding.json")
    need(m["RegistrationSha256"]==sha(REG) and sha(root/"manifest.json")==b["ManifestSha256"] and
        m["Files"]==b["CommonInputFiles"] and all(sha(root/n)==v for n,v in m["Files"].items()) and
        not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN")),"COMMON_OBSERVER_OFFLINE_INPUT")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll","--annual-observer-common-capital",str(work),str(OUT)],check=True)
    s=read(OUT/"summary.json")
    need(s["Study"]==STUDY and s["From"]==p["From"] and s["Until"]==p["Until"] and
        [x["Name"] for x in s["Books"]]==p["Alternatives"] and s["InitialCapitalEurPerAlternative"]==300 and
        s["CapitalResets"]==s["Orders"]==s["SourceBrokerRequests"]==0 and not s["AlternativeProfitsSummed"] and not s["AnnualQualification"],"COMMON_OBSERVER_NATIVE_RESULT")
    rows=[];keys=[];seed={x["Id"]:x for x in read(root/"observer-seed.json")}
    for arm in p["Alternatives"]:
        admissions=[]
        for x in read(OUT/(arm+"-admissions-index.json")):
            file=OUT/x["File"];need(sha(file)==x["Sha256"],"COMMON_OBSERVER_ADMISSION_HASH")
            batch=read(file);need(len(batch)==x["Rows"],"COMMON_OBSERVER_ADMISSION_COUNT");admissions.extend(batch)
        req=[x for x in admissions if x.get("Decision")=="OBSERVER_COMMON_REQUEST_SOURCES"]
        ids={i for x in req for i in x["ObserverSourceIds"]}
        need(ids<=set(seed) and (arm!="OBSERVER_REFERENCE_COMMON" or not ids) and len({x["Id"] for x in req})==len(req) and
            all(seed[i]["AvailableAt"]<x["At"] and seed[i]["OriginAt"]<x["OriginalForecastAt"] for x in req for i in x["ObserverSourceIds"]),"COMMON_OBSERVER_REQUEST_CAUSALITY")
        fills=[x for x in admissions if x.get("Decision")=="ROBUST_FILL_DISTRIBUTION_REVALIDATION" and x.get("Admitted")]
        keys.append(Counter((x["At"],x["Symbol"],x["H"],x["Side"],x["Units"],x["OriginalForecastAt"]) for x in req))
        rows.append(dict(Name=arm,Requests=len(req),RequestsUsingObserver=sum(bool(x["ObserverSourceIds"]) for x in req),
            DistinctObserverSources=len(ids),RequestsH2=sum(x["H"]==2 for x in req),DistributionFillAdmitted=len(fills)))
    write(OUT/"observer-common-result.json",dict(Arms=rows,ReferenceOnlyRequests=sum((keys[0]-keys[1]).values()),
        EnrichedOnlyRequests=sum((keys[1]-keys[0]).values()),IdenticalRequests=sum((keys[0]&keys[1]).values()),
        QualifiedPortfolioNetEur=None,AnnualQualification=False,Orders=0))
def seal(work):
    root=work/"model-input";paths=[]
    if (root/"protected").is_dir():
        paths.extend((f,f.name) for f in sorted((root/"protected").glob("*.json")))
    if not paths:return
    public,_=derive_recipient(observer.installed_key())
    seal_files(paths,OUT/"protected-cipher",public,os.environ["GITHUB_RUN_ID"],STUDY,
        sha(OUT/"allocation-binding.json"),complete=(OUT/"observer-common-result.json").is_file(),protocol_sha=sha(REG))
    write(OUT/"private-preservation.json",dict(Protected=True,ReceiptSha256=sha(OUT/"protected-cipher/checkpoint-receipt.json"),Orders=0))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","seal"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    else:seal(v.work)
