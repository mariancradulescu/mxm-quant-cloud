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
from .guard import CaptureContractError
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
def unique_by(rows,key,reason):
    out={x[key]:x for x in rows}
    need(len(out)==len(rows),reason)
    return out

def reconcile_arm(arm,admissions,events,closed,reference,seed,own):
    """Match actual ledger events, not distribution-gate admissions; no policy rerun."""
    request=unique_by([x for x in events if x["Kind"]=="REQUEST_OPEN"],"PositionId","COMMON_LEDGER_REQUEST_UNIQUE")
    terminal=unique_by([x for x in events if x["Kind"] in ("OPEN_FILL","MODEL_OPEN_INTENT_EXPIRED")],"PositionId","COMMON_LEDGER_TERMINAL_UNIQUE")
    joint=unique_by([x for x in admissions if x.get("Decision")=="JOINT_REQUEST_OPEN"],"Id","COMMON_JOINT_REQUEST_UNIQUE")
    receipts=unique_by([x for x in admissions if x.get("Decision")=="OBSERVER_COMMON_REQUEST_SOURCES"],"Id","COMMON_SOURCE_REQUEST_UNIQUE")
    need(set(request)==set(joint)==set(receipts) and set(terminal)<=set(request),"COMMON_EXACT_REQUEST_ROSTER")
    sources=dict(reference)
    need(not (set(sources)&set(own)) and not (set(sources)&set(seed)) and not (set(own)&set(seed)),"COMMON_SOURCE_DOMAIN_DISJOINT")
    sources.update(own)
    if arm=="OBSERVER_ENRICHED_COMMON":sources.update(seed)
    fills={i:x for i,x in terminal.items() if x["Kind"]=="OPEN_FILL"}
    expiries=set(terminal)-set(fills)
    groups={}
    for x in closed:
        i=x["PositionId"]
        need(i in fills and x["Symbol"]==fills[i]["Symbol"] and x["OpenedAt"]==fills[i]["At"] and x["ClosedAt"]>=x["OpenedAt"],"COMMON_CLOSED_FILL_IDENTITY")
        groups.setdefault(i,[]).append(x)
    complete=set()
    for i,fragments in groups.items():
        end=[x for x in fragments if x["CompletesRoundTrip"]]
        need(len(end)<=1 and sum(x["Units"] for x in fragments)<=fills[i]["Units"],"COMMON_CLOSE_VOLUME")
        if end:
            need(sum(x["Units"] for x in fragments)==fills[i]["Units"],"COMMON_COMPLETE_VOLUME")
            complete.add(i)
    fill_gates={}
    for x in admissions:
        if x.get("Decision")=="ROBUST_FILL_DISTRIBUTION_REVALIDATION" and x.get("Admitted"):
            fill_gates.setdefault((x["Id"],x["At"]),[]).append(x)
    for i,x in receipts.items():
        q=request[i];j=joint[i]
        need(all(x[k]==q[k]==j[k] for k in ("At","Symbol","Side","Units")) and all(x[k]==j[k] for k in ("H","OriginalForecastAt")),"COMMON_REQUEST_IDENTITY")
        ids=x["SourceIds"];weights=x["SourceWeights"]
        need(len(ids)==len(set(ids))==len(weights) and all(w>0 for w in weights) and set(ids)<=set(sources),"COMMON_SOURCE_IDS_AND_WEIGHTS")
        need(x["ObserverSourceIds"]==[z for z in ids if z in seed],"COMMON_OBSERVER_PROVENANCE")
        need(all(sources[z]["MonetaryComplete"] and sources[z]["OriginAt"]<x["OriginalForecastAt"] and sources[z]["AvailableAt"]<x["At"] for z in ids),"COMMON_ALL_REQUEST_SOURCE_CAUSALITY")
        need(x["LatestAvailableAt"]==(max(sources[z]["AvailableAt"] for z in ids) if ids else None),"COMMON_REQUEST_SOURCE_LATEST")
        need(bool(ids)==(j["DistributionAuthority"]=="MATURE_COMPLETE_CYCLE"),"COMMON_REQUEST_FALLBACK_AUTHORITY")
        if i in terminal:
            t=terminal[i]
            need(t["At"]>q["At"] and all(t[k]==q[k] for k in ("Symbol","Side","Units")),"COMMON_TERMINAL_IDENTITY")
        if i in fills:
            f=fills[i];g=fill_gates.get((i,f["At"]),[])
            need(len(g)==1,"COMMON_ACTUAL_FILL_DISTRIBUTION_RECEIPT")
            g=g[0]
            need(all(g[k]==x[k] for k in ("Symbol","Side","H","Units")) and g["RequestedAt"]==x["At"],"COMMON_ACTUAL_FILL_REVALIDATION_IDENTITY")
            op=g.get("CompleteCycleOperands")
            need((op["SourceIds"] if op else [])==ids,"COMMON_FILL_SOURCE_IDS")
            if ids:
                need(g["ScenarioWeights"]==weights and op["LatestAvailableAt"]==x["LatestAvailableAt"] and op["LatestAvailableAt"]<f["At"],"COMMON_FILL_WEIGHTS_AND_CAUSALITY")
    def sums(rows):
        return dict(GrossEur=sum(x["GrossEur"] for x in rows),ClosedFragmentNetEur=sum(x["NetEur"] for x in rows),
                    CommissionsEur=sum(x["CommissionsEur"] for x in rows),FinancingEur=sum(x["FinancingEur"] for x in rows))
    def group_sum(ids):
        return sums([x for i in ids for x in groups.get(i,[])])
    observed={i for i,x in receipts.items() if x["ObserverSourceIds"]}
    used={z for x in receipts.values() for z in x["SourceIds"]}
    return dict(Requests=len(request),Fills=len(fills),Expired=len(expiries),PendingWithoutTerminal=len(request)-len(terminal),
        CompleteEpisodes=len(complete),OpenFilledEpisodes=len(fills)-len(complete),ClosedFragments=len(closed),
        RequestsUsingObserver=len(observed),ActualFillsUsingObserver=len(observed&set(fills)),CompleteEpisodesUsingObserver=len(observed&complete),
        DistinctObserverSources=len(used&set(seed)),DistinctReferenceSources=len(used&set(reference)),DistinctOwnSources=len(used&set(own)),
        ObserverSourceWeightMass=sum(w for x in receipts.values() for z,w in zip(x["SourceIds"],x["SourceWeights"]) if z in seed),
        DistributionFillAdmitted=sum(map(len,fill_gates.values())),ActualFillRosterReconciled=True,AllRequestSourcesReconciled=True,
        ObserverLinkedClosureAccounting=group_sum(observed),AllClosureAccounting=sums(closed),ObserverLinkedClosureAccountingIsCausalAttribution=False),receipts

def compare_requests(a,b,seed,reference):
    key=lambda x:(x["At"],x["Symbol"],x["H"],x["Side"],x["OriginalForecastAt"])
    def by_key(rows):
        out={}
        for x in rows.values():out.setdefault(key(x),[]).append(x)
        return out
    left,right=by_key(a),by_key(b)
    common=set(left)&set(right)
    matched=[(left[k][0],right[k][0]) for k in common if len(left[k])==len(right[k])==1]
    return dict(ReferenceOnlyDecisionKeys=len(set(left)-set(right)),EnrichedOnlyDecisionKeys=len(set(right)-set(left)),
        CommonDecisionKeys=len(common),AmbiguousCommonDecisionKeys=len(common)-len(matched),
        MatchedChangedUnits=sum(x["Units"]!=y["Units"] for x,y in matched),
        MatchedChangedSourceSets=sum(set(x["SourceIds"])!=set(y["SourceIds"]) for x,y in matched),
        MatchedAddedObserverOccurrences=sum(len((set(y["SourceIds"])-set(x["SourceIds"]))&set(seed)) for x,y in matched),
        MatchedRemovedReferenceOccurrences=sum(len((set(x["SourceIds"])-set(y["SourceIds"]))&set(reference)) for x,y in matched),
        UnmatchedRequestIsNotProofOfExplicitWait=True)

def reconciliation_self_check():
    a=dict(At=10,Id="r",Symbol="X",Side=1,H=1,Units=1,OriginalForecastAt=9,SourceIds=["s"],ObserverSourceIds=["s"],SourceWeights=[1],LatestAvailableAt=8)
    q=dict(At=10,PositionId="r",Kind="REQUEST_OPEN",Symbol="X",Side=1,Units=1)
    f=dict(q,At=11,Kind="OPEN_FILL")
    j=dict(a,Decision="JOINT_REQUEST_OPEN",DistributionAuthority="MATURE_COMPLETE_CYCLE")
    g=dict(a,At=11,RequestedAt=10,Decision="ROBUST_FILL_DISTRIBUTION_REVALIDATION",Admitted=True,ScenarioWeights=[1],CompleteCycleOperands=dict(SourceIds=["s"],LatestAvailableAt=8))
    receipt=dict(a,Decision="OBSERVER_COMMON_REQUEST_SOURCES")
    seed={"s":dict(MonetaryComplete=True,OriginAt=7,AvailableAt=8)}
    end=dict(PositionId="r",Symbol="X",OpenedAt=11,ClosedAt=12,Units=1,CompletesRoundTrip=True,GrossEur=2,NetEur=1,CommissionsEur=1,FinancingEur=0)
    args=("OBSERVER_ENRICHED_COMMON",[j,receipt,g],[q,f],[end],{},seed,{})
    result,_=reconcile_arm(*args)
    need(result["Fills"]==result["CompleteEpisodes"]==result["ActualFillsUsingObserver"]==1,"COMMON_SELF_CHECK")
    expired,_=reconcile_arm(args[0],args[1],[q,dict(f,Kind="MODEL_OPEN_INTENT_EXPIRED")],[],{},seed,{})
    need(expired["DistributionFillAdmitted"]==1 and expired["Fills"]==0 and expired["Expired"]==1,"COMMON_SELF_CHECK_GATE_NOT_FILL")
    for bad in ([j,g],[j,receipt,receipt,g],[j,receipt,dict(g,ScenarioWeights=[2])]):
        rejected=False
        try:reconcile_arm(args[0],bad,*args[2:])
        except CaptureContractError:rejected=True
        need(rejected,"COMMON_SELF_CHECK_REJECT_INVALID_ROSTER_OR_WEIGHTS")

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
    rows=[];keys=[];matched_receipts=[]
    seed=unique_by(read(root/"observer-seed.json"),"Id","COMMON_SEED_UNIQUE")
    reference=unique_by(read(root/"cycle-bank.json"),"Id","COMMON_REFERENCE_UNIQUE")
    need(len(seed)==77 and len(reference)==541,"COMMON_EXACT_SOURCE_BANK_COUNTS")
    for arm in p["Alternatives"]:
        admissions=[]
        for x in read(OUT/(arm+"-admissions-index.json")):
            file=OUT/x["File"];need(sha(file)==x["Sha256"],"COMMON_OBSERVER_ADMISSION_HASH")
            batch=read(file);need(len(batch)==x["Rows"],"COMMON_OBSERVER_ADMISSION_COUNT");admissions.extend(batch)
        events=read(root/"protected"/(arm+"-events.json"))
        closed=read(OUT/(arm+"-closed.json"))
        own=unique_by(read(OUT/(arm+"-complete-cycle-feedback.json")),"Id","COMMON_OWN_CYCLE_UNIQUE")
        result,req=reconcile_arm(arm,admissions,events,closed,reference,seed,own)
        capital=next(x for x in s["Capital"] if x["Name"]==arm)
        book=next(x for x in s["Books"] if x["Name"]==arm)
        need(all(result[k]==capital[k] for k in ("Requests","Fills","Expired","CompleteEpisodes")) and
            result["PendingWithoutTerminal"]==capital["CensoredPendingRequests"] and result["OpenFilledEpisodes"]==book["OpenPositions"],"COMMON_NATIVE_LEDGER_SUMMARY_RECONCILIATION")
        keys.append(Counter((x["At"],x["Symbol"],x["H"],x["Side"],x["Units"],x["OriginalForecastAt"]) for x in req.values()))
        matched_receipts.append(req)
        rows.append(dict(Name=arm,**result,RequestsH2=sum(x["H"]==2 for x in req.values()),
            ModelCashEur=book["ModelCashEur"],ModelClosedNetEur=book["ModelClosedNetEur"],
            ObservedReservedMarginEurHours=capital["ObservedReservedMarginEurHours"],UnknownEquityClocks=book["UnknownEquityClocks"],
            UnknownFundingClocks=book["UnknownFundingClocks"],MaximumSampledDrawdown=book["MaximumSampledDrawdown"]))
    write(OUT/"observer-common-result.json",dict(Arms=rows,ReferenceOnlyRequests=sum((keys[0]-keys[1]).values()),
        EnrichedOnlyRequests=sum((keys[1]-keys[0]).values()),IdenticalRequests=sum((keys[0]&keys[1]).values()),
        MatchedDecisionSources=compare_requests(*matched_receipts,seed,reference),
        ModelClosedNetDeltaEur=rows[1]["ModelClosedNetEur"]-rows[0]["ModelClosedNetEur"],
        ModelGrossDeltaEur=rows[1]["AllClosureAccounting"]["GrossEur"]-rows[0]["AllClosureAccounting"]["GrossEur"],
        ModelCashDeltaEur=rows[1]["ModelCashEur"]-rows[0]["ModelCashEur"],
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
    if v.stage=="check":check();reconciliation_self_check()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    else:seal(v.work)
