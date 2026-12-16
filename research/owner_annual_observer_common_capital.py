"""Matched chronological portfolio ablation of previously matured observer information.
No old portfolio evaluation or forecast refit. Each alternative retains one EUR300 book."""
import argparse,json,os,subprocess
from pathlib import Path
from collections import Counter
from decimal import Decimal,localcontext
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
def context_scope():
    global REG, OUT, STUDY, EXPECTED
    REG=Path("ops/managed-cycle-context-20261216.json")
    OUT=Path("evidence/managed-cycle-context")
    STUDY="OWNER_MANAGED_CYCLE_CONTEXT_1"
    EXPECTED=dict(EXPECTED,Study=STUDY,Alternatives=["MANAGED_CYCLE_CONTEXT_STRICT","MANAGED_CYCLE_CONTEXT_SPARSE"],ComparatorCommit="d5cbd421837949a42a3376e0b7f34d97f3b24281",ContextSupports=[[24,5],[8,3]],Method="Mature complete cycles, causal context mass, all outcomes retained; compare strict and sparse support; original enriched comparator preserved")
def integrated_scope():
    global REG, OUT, STUDY, EXPECTED
    context_scope()
    REG=Path("ops/integrated-donor-cycle-20261216.json")
    OUT=Path("evidence/integrated-donor-cycle")
    STUDY="OWNER_INTEGRATED_DONOR_CYCLE_ATTRIBUTION_1"
    EXPECTED=dict(EXPECTED,Study=STUDY,Alternatives=["MANAGED_CYCLE_SPARSE_UNWEIGHTED","MANAGED_CYCLE_CONTEXT_DONOR"],ContextSupports=[[8,3],[24,5]],Method="Sparse unweighted attribution control; strict contextual donor residual transfer on original 2024 H1/issued forecasts; no fitted 2026 parameters")
def path_scope():
    global REG, OUT, STUDY, EXPECTED
    context_scope()
    REG=Path("ops/joint-path-economic-convergence-20261216.json")
    OUT=Path("evidence/joint-path-economic-convergence")
    STUDY="OWNER_JOINT_PATH_ECONOMIC_CONVERGENCE_1"
    EXPECTED=dict(EXPECTED,Study=STUDY,Alternatives=["MANAGED_CYCLE_CONTEXT_LOCAL","JOINT_PATH_FIXED","JOINT_PATH_SEARCH","JOINT_PATH_CYCLE_CALIBRATED"],ContextSupports=[[24,5],[1,1]],
        Method="Matched causal M15 paths on original H1/H2 origins; fixed geometry, legal-volume target search, paired managed residual; separate local correction control on identical donor application mask; residual risk shadow only",StrictComparatorCommit="bd0b00580aed54db9f123e7d329c5977f1d10317")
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
    if STUDY in ("OWNER_MANAGED_CYCLE_CONTEXT_1","OWNER_INTEGRATED_DONOR_CYCLE_ATTRIBUTION_1","OWNER_JOINT_PATH_ECONOMIC_CONVERGENCE_1"):
        comparator=work/"original-common-comparator"
        horizon.accepted.restore_git(p["ComparatorCommit"],"evidence/annual-observer-common-capital/",comparator,"DURABLE_SHA256SUMS",
            required_prefixes=["allocation-binding.json","observer-common-result.json"]+(
                ["OBSERVER_ENRICHED_COMMON-admissions-","OBSERVER_ENRICHED_COMMON-closed.json",
                 "OBSERVER_ENRICHED_COMMON-complete-cycle-feedback.json"] if STUDY=="OWNER_INTEGRATED_DONOR_CYCLE_ATTRIBUTION_1" else []))
        need(read(comparator/"allocation-binding.json")["CommonInputFiles"]==m["Files"],"CYCLE_CONTEXT_COMPARATOR_INPUT_IDENTITY")
        (OUT/"conserved-comparator.json").write_bytes((comparator/"observer-common-result.json").read_bytes())
        if STUDY=="OWNER_INTEGRATED_DONOR_CYCLE_ATTRIBUTION_1":
            # Use original public per-position records; no replay of reference.
            paths=["OBSERVER_ENRICHED_COMMON-admissions-index.json","OBSERVER_ENRICHED_COMMON-closed.json",
                "OBSERVER_ENRICHED_COMMON-complete-cycle-feedback.json"]
            need(all((comparator/x).is_file() for x in paths),"INTEGRATED_COMPARATOR_RECORDS")
            original=[]
            for x in read(comparator/paths[0]):
                file=comparator/x["File"]
                need(sha(file)==x["Sha256"],"INTEGRATED_COMPARATOR_SHARD_HASH")
                original.extend(read(file))
            req=[x for x in original if x.get("Decision")=="OBSERVER_COMMON_REQUEST_SOURCES"]
            gates=[x for x in original if x.get("Decision")=="ROBUST_FILL_DISTRIBUTION_REVALIDATION" and x.get("Admitted")]
            write(OUT/"conserved-comparator-requests.json",dict(Requests=req,AdmittedGates=gates,
                CompleteFeedback=read(comparator/paths[2])))
    if STUDY=="OWNER_JOINT_PATH_ECONOMIC_CONVERGENCE_1":
        strict=work/"strict-comparator"
        arm="MANAGED_CYCLE_CONTEXT_STRICT"
        horizon.accepted.restore_git(p["StrictComparatorCommit"],"evidence/managed-cycle-context/",strict,"DURABLE_SHA256SUMS",
            required_prefixes=["allocation-binding.json","observer-common-result.json",arm+"-admissions-",arm+"-complete-cycle-feedback.json"])
        need(read(strict/"allocation-binding.json")["CommonInputFiles"]==m["Files"],"PATH_STRICT_ORIGINAL_INPUTS")
        original=[]
        for x in read(strict/(arm+"-admissions-index.json")):
            file=strict/x["File"]
            need(sha(file)==x["Sha256"],"PATH_STRICT_SHARD_HASH")
            batch=read(file);need(len(batch)==x["Rows"],"PATH_STRICT_SHARD_COUNT");original.extend(batch)
        write(OUT/"strict-comparator-requests.json",dict(Requests=[x for x in original if x.get("Decision")=="OBSERVER_COMMON_REQUEST_SOURCES"],
            CompleteFeedback=read(strict/(arm+"-complete-cycle-feedback.json"))))
        (OUT/"strict-comparator-result.json").write_bytes((strict/"observer-common-result.json").read_bytes())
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
    if arm in ("OBSERVER_ENRICHED_COMMON","MANAGED_CYCLE_CONTEXT_STRICT","MANAGED_CYCLE_CONTEXT_SPARSE","MANAGED_CYCLE_SPARSE_UNWEIGHTED","MANAGED_CYCLE_CONTEXT_DONOR","MANAGED_CYCLE_CONTEXT_LOCAL","JOINT_PATH_FIXED","JOINT_PATH_SEARCH","JOINT_PATH_CYCLE_CALIBRATED","ANNUAL_H2_OBSERVER_RENEWAL"):sources.update(seed)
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
    path_use={}
    if arm.startswith("JOINT_PATH_"):
        pr=unique_by([x for x in admissions if x.get("Decision")=="JOINT_PATH_REQUEST"],"Id","PATH_REQUEST_UNIQUE")
        need(set(pr)==set(request),"PATH_REQUEST_ROSTER")
        actual={ (x["Id"],x["At"]):x for x in admissions if x.get("Decision")=="JOINT_PATH_FILL_REVALIDATION"}
        applied=[]
        for i,x in pr.items():
            a=x["Operands"];need(a is not None and a["Matched"]>0,"PATH_ACTUAL_REQUEST_SUPPORT")
            c=a.get("Calibration")
            if c:
                ids=c["SourceIds"];weights=c["Weights"]
                need(len(ids)==len(set(ids))==len(weights) and all(w>0 for w in weights) and set(ids)<=set(sources),"PATH_CALIBRATION_SOURCE_SET")
                need(all(sources[z]["MonetaryComplete"] and sources[z]["OriginAt"]<receipts[i]["OriginalForecastAt"] and
                    sources[z]["AvailableAt"]<x["At"] for z in ids),"PATH_CALIBRATION_SOURCE_CAUSAL")
                need(c["Origins"]==[sources[z]["OriginAt"] for z in ids] and c["LatestAvailableAt"]==max(sources[z]["AvailableAt"] for z in ids),"PATH_CALIBRATION_SOURCE_IDENTITY")
            if i in fills:
                g=actual.get((i,fills[i]["At"]))
                need(g is not None and g["RequestedAt"]==x["At"] and g["Operands"]["Matched"]==a["Matched"],"PATH_FILL_IDENTITY")
                b=g["Operands"].get("Calibration")
                need(bool(c)==bool(b) and (not c or (c["SourceIds"],c["Weights"],c["Origins"])==(b["SourceIds"],b["Weights"],b["Origins"])),"PATH_CALIBRATION_FILL_RECONCILIATION")
                if b:applied.append(i)
        path_use=dict(PathRequests=len(pr),PathFills=len(fills),CalibratedFills=len(applied),CalibratedFillIds=applied,
            DirectScenarioSourceAccountingDistinctFromCalibration=True)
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
        ObserverLinkedClosureAccounting=group_sum(observed),AllClosureAccounting=sums(closed),ObserverLinkedClosureAccountingIsCausalAttribution=False,**path_use),receipts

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

def reconcile_money(events,closed,book,terminal):
    """Independent scoped bridge from original fills, fragments and booked funding.
    Funding signs: fragment FinancingEur is a cost; ledger events are signed cash.
    Late settlements are allocated to closed and still-held units, never charged twice.
    No missing funding or mark is imputed.
    """
    with localcontext() as ctx:
        ctx.prec=80
        zero=Decimal(0)
        eps=Decimal("0.000000001") # existing native cash identity tolerance
        def equal(a,b,reason):
            need(abs(a-b)<=eps,reason)
        def total(rows,key):
            return sum((Decimal(x[key]) for x in rows),zero)
        opened=unique_by([e for e in events if e["Kind"]=="OPEN_FILL"],"PositionId","COMMON_MONEY_OPEN_UNIQUE")
        exits={}
        for e in events:
            if e["Kind"]=="CLOSE_FILL":
                k=(e["PositionId"],e["At"])
                need(k not in exits,"COMMON_MONEY_CLOSE_EVENT_UNIQUE")
                exits[k]=e
        seen=set();groups={}
        for x in closed:
            k=(x["PositionId"],x["ClosedAt"])
            need(k in exits and k not in seen and x["PositionId"] in opened,"COMMON_MONEY_FRAGMENT_EVENT")
            e=exits[k];o=opened[x["PositionId"]];seen.add(k)
            need(x["Units"]==e["Units"] and x["Symbol"]==e["Symbol"]==o["Symbol"] and x["OpenedAt"]==o["At"],"COMMON_MONEY_FRAGMENT_IDENTITY")
            need(all(x[k] is not None for k in ("SpreadEur","SlippageEur","ConversionEur")),"COMMON_MONEY_FRAGMENT_COSTS_KNOWN")
            equal(x["NetEur"],x["GrossEur"]-x["SpreadEur"]-x["SlippageEur"]-x["ConversionEur"]-x["CommissionsEur"]-x["FinancingEur"],"COMMON_MONEY_FRAGMENT_NET")
            need(x["CommissionsEur"]>=e["FeeEur"]-eps,"COMMON_MONEY_ENTRY_COMMISSION_ALLOCATION")
            groups.setdefault(x["PositionId"],[]).append(x)
        need(seen==set(exits),"COMMON_MONEY_EXACT_CLOSE_EVENT_ROSTER")
        remaining={i:Decimal(o["Units"])-total(groups.get(i,[]),"Units") for i,o in opened.items()}
        need(all(v>=0 for v in remaining.values()) and sum(v>0 for v in remaining.values())==book["OpenPositions"],"COMMON_MONEY_HELD_ROSTER")
        entry=total(opened.values(),"FeeEur");exit_fee=total(exits.values(),"FeeEur")
        closed_commission=total(closed,"CommissionsEur")
        entry_closed=closed_commission-exit_fee
        entry_held=entry-entry_closed
        for i,o in opened.items():
            fragments=groups.get(i,[])
            allocated=total(fragments,"CommissionsEur")-sum((Decimal(exits[(i,x["ClosedAt"])]["FeeEur"]) for x in fragments),zero)
            need(-eps<=allocated<=o["FeeEur"]+eps,"COMMON_MONEY_ENTRY_FEE_BOUND")
            if not remaining[i]:equal(allocated,o["FeeEur"],"COMMON_MONEY_COMPLETE_ENTRY_FEE")
        ordinary=[e for e in events if e["Kind"]=="FINANCING"]
        late=[e for e in events if e["Kind"] in ("CLOSED_FUNDING_SETTLEMENT","MODEL_FUNDING_CHARGE_SETTLEMENT")]
        need(all(e["PositionId"] in opened for e in ordinary+late),"COMMON_MONEY_FUNDING_POSITION")
        regular_signed=total(ordinary,"SignedFinancingEur")
        regular_closed=-total(closed,"FinancingEur")
        regular_held=regular_signed-regular_closed
        for i in opened:
            if not remaining[i]:
                equal(total((e for e in ordinary if e["PositionId"]==i),"SignedFinancingEur"),-total(groups.get(i,[]),"FinancingEur"),"COMMON_MONEY_COMPLETE_ORDINARY_FUNDING")
        late_closed=zero
        for e in late:
            i=e["PositionId"];through=e["CalibratedThrough"]
            units=total((x for x in groups.get(i,[]) if x["ClosedAt"]>=through),"Units")
            need(e["Units"]>0 and units+remaining[i]==e["Units"],"COMMON_MONEY_LATE_FUNDING_EXPOSURE")
            late_closed+=Decimal(e["SignedFinancingEur"])*units/Decimal(e["Units"])
        late_signed=total(late,"SignedFinancingEur");late_held=late_signed-late_closed
        fragment_net=total(closed,"NetEur");native_net=fragment_net+late_closed
        equal(native_net,book["ModelClosedNetEur"],"COMMON_MONEY_NATIVE_CLOSED_NET")
        expected_cash=Decimal(300)+native_net-entry_held+regular_held+late_held
        equal(expected_cash,book["ModelCashEur"],"COMMON_MONEY_NATIVE_CASH")
        equal(terminal["CashAfter"],book["ModelCashEur"],"COMMON_MONEY_TERMINAL_CASH")
        held=unique_by(terminal["HeldOperands"],"Id","COMMON_MONEY_TERMINAL_HELD_UNIQUE")
        need(set(held)=={i for i,v in remaining.items() if v>0} and all(x["Units"]==remaining[i] for i,x in held.items()),"COMMON_MONEY_TERMINAL_HELD_IDENTITY")
        floating=None if any(x["FloatingLiquidationEur"] is None for x in held.values()) else total(held.values(),"FloatingLiquidationEur")
        equity=book["ModelLiquidationEquityEur"]
        if equity is not None:
            need(floating is not None and terminal["Equity"] is not None,"COMMON_MONEY_EQUITY_OPERANDS")
            equal(book["ModelCashEur"]+floating,equity,"COMMON_MONEY_NATIVE_EQUITY")
            equal(terminal["Equity"],equity,"COMMON_MONEY_TERMINAL_EQUITY")
        return dict(GrossEur=total(closed,"GrossEur"),SpreadEur=total(closed,"SpreadEur"),
            SlippageEur=total(closed,"SlippageEur"),ConversionEur=total(closed,"ConversionEur"),
            EntryCommissionsBookedEur=entry,EntryCommissionsClosedEur=entry_closed,EntryCommissionsHeldEur=entry_held,
            ExitCommissionsBookedEur=exit_fee,OrdinaryFundingSignedClosedEur=regular_closed,OrdinaryFundingSignedHeldEur=regular_held,
            LateFundingSignedClosedEur=late_closed,LateFundingSignedHeldEur=late_held,FragmentNetEur=fragment_net,
            ReconstructedClosedNetEur=native_net,ReconstructedCashEur=expected_cash,
            ClosedNetResidualEur=native_net-book["ModelClosedNetEur"],CashResidualEur=expected_cash-book["ModelCashEur"],
            ConditionalFloatingAfterExitCostsEur=floating,ModelLiquidationEquityEur=equity,
            EquityReconciled=equity is not None,MonetaryToleranceEur=eps,HistoricalFundingCertified=False)

def money_self_check():
    # Partial closure with sunk entry costs, ordinary financing, and a late
    # charge divided between closed and still-held units.
    o=dict(Kind="OPEN_FILL",PositionId="p",At=1,Symbol="X",Units=10,FeeEur=2)
    e=dict(Kind="CLOSE_FILL",PositionId="p",At=3,Symbol="X",Units=4,FeeEur=1)
    ordinary=dict(Kind="FINANCING",PositionId="p",SignedFinancingEur=-5)
    late=dict(Kind="MODEL_FUNDING_CHARGE_SETTLEMENT",PositionId="p",CalibratedThrough=2,Units=10,SignedFinancingEur=-10)
    x=dict(PositionId="p",Symbol="X",OpenedAt=1,ClosedAt=3,Units=4,GrossEur=10,SpreadEur=1,SlippageEur=0,ConversionEur=0,
        CommissionsEur=Decimal("1.8"),FinancingEur=2,NetEur=Decimal("5.2"))
    b=dict(OpenPositions=1,ModelClosedNetEur=Decimal("1.2"),ModelCashEur=291,ModelLiquidationEquityEur=294)
    t=dict(CashAfter=291,Equity=294,HeldOperands=[dict(Id="p",Units=6,FloatingLiquidationEur=3)])
    # 300+1.2-1.2-3-6 = 291; no double debit of late funding.
    args=([o,e,ordinary,late],[x],b,t)
    need(reconcile_money(*args)["EquityReconciled"],"COMMON_MONEY_SELF_CHECK")
    need(not reconcile_money(args[0],args[1],dict(b,ModelLiquidationEquityEur=None),t)["EquityReconciled"],"COMMON_MONEY_SELF_CHECK_UNKNOWN")
    for bad in (dict(b,ModelClosedNetEur=Decimal("5.2")),dict(b,ModelCashEur=290),dict(b,ModelLiquidationEquityEur=293)):
        rejected=False
        try:reconcile_money(args[0],args[1],bad,t)
        except CaptureContractError:rejected=True
        need(rejected,"COMMON_MONEY_SELF_CHECK_REJECT")

def evaluate(work):
    p,_,_=check();root=work/"model-input";m=read(root/"manifest.json");b=read(OUT/"allocation-binding.json")
    need(m["RegistrationSha256"]==sha(REG) and sha(root/"manifest.json")==b["ManifestSha256"] and
        m["Files"]==b["CommonInputFiles"] and all(sha(root/n)==v for n,v in m["Files"].items()) and
        not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN")),"COMMON_OBSERVER_OFFLINE_INPUT")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll",("--joint-path-economic" if STUDY=="OWNER_JOINT_PATH_ECONOMIC_CONVERGENCE_1" else "--integrated-donor-cycle" if STUDY=="OWNER_INTEGRATED_DONOR_CYCLE_ATTRIBUTION_1" else "--managed-cycle-context" if STUDY=="OWNER_MANAGED_CYCLE_CONTEXT_1" else "--annual-observer-common-capital"),str(work),str(OUT)],check=True)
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
        money_index=read(OUT/(arm+"-money-index.json"))
        need(bool(money_index),"COMMON_MONEY_TERMINAL_INDEX")
        last=money_index[-1];file=OUT/last["File"]
        need(sha(file)==last["Sha256"],"COMMON_MONEY_TERMINAL_HASH")
        money=read(file);need(len(money)==last["Rows"] and bool(money),"COMMON_MONEY_TERMINAL_COUNT")
        bridge=reconcile_money(events,closed,book,money[-1])
        keys.append(Counter((x["At"],x["Symbol"],x["H"],x["Side"],x["Units"],x["OriginalForecastAt"]) for x in req.values()))
        matched_receipts.append(req)
        rows.append(dict(Name=arm,**result,MonetaryBridge=bridge,RequestsH2=sum(x["H"]==2 for x in req.values()),
            ModelCashEur=book["ModelCashEur"],ModelClosedNetEur=book["ModelClosedNetEur"],
            ObservedReservedMarginEurHours=capital["ObservedReservedMarginEurHours"],UnknownEquityClocks=book["UnknownEquityClocks"],
            UnknownFundingClocks=book["UnknownFundingClocks"],MaximumSampledDrawdown=book["MaximumSampledDrawdown"]))
    if STUDY=="OWNER_INTEGRATED_DONOR_CYCLE_ATTRIBUTION_1":
        old=read(OUT/"conserved-comparator-requests.json")
        old_req=unique_by(old["Requests"],"Id","INTEGRATED_ORIGINAL_REQUEST_UNIQUE")
        # Actual fill is established by complete feedback, never by gate alone.
        old_closed=unique_by(old["CompleteFeedback"],"Id","INTEGRATED_ORIGINAL_COMPLETE_UNIQUE")
        key=lambda x:(x["At"],x["Symbol"],x["H"],x["Side"],x["OriginalForecastAt"])
        def index(rows):
            result={}
            for r in rows.values():result.setdefault(key(r),[]).append(r)
            return result
        left=index(old_req);comparisons=[]
        for arm,requests in zip(p["Alternatives"],matched_receipts):
            right=index(requests)
            matched=[(left[k][0],right[k][0]) for k in sorted(left.keys()&right.keys()) if len(left[k])==len(right[k])==1]
            new_feedback=unique_by(read(OUT/(arm+"-complete-cycle-feedback.json")),"Id","INTEGRATED_NEW_COMPLETE_UNIQUE")
            comparisons.append(dict(Name=arm,MatchedRequests=len(matched),OriginalOnlyKeys=len(left.keys()-right.keys()),
                CandidateOnlyKeys=len(right.keys()-left.keys()),ChangedWeights=sum(x["SourceWeights"]!=y["SourceWeights"] for x,y in matched),
                OriginalOnly=[dict(Request=r,Complete=old_closed.get(r["Id"])) for k in sorted(left.keys()-right.keys()) for r in left[k]],
                CandidateOnly=[dict(Request=r,Complete=new_feedback.get(r["Id"])) for k in sorted(right.keys()-left.keys()) for r in right[k]],
                Pairs=[dict(Original=x,Candidate=y,OriginalComplete=old_closed.get(x["Id"]),CandidateComplete=new_feedback.get(y["Id"])) for x,y in matched]))
        write(OUT/"original-request-comparison.json",comparisons)
    if STUDY=="OWNER_JOINT_PATH_ECONOMIC_CONVERGENCE_1":
        old=read(OUT/"strict-comparator-requests.json")
        key=lambda x:(x["At"],x["Symbol"],x["H"],x["Side"],x["OriginalForecastAt"])
        def index(rows):
            out={}
            for r in rows:out.setdefault(key(r),[]).append(r)
            return out
        left=index(old["Requests"]);prior=unique_by(old["CompleteFeedback"],"Id","PATH_STRICT_FEEDBACK_UNIQUE")
        comparisons=[]
        for arm,requests in zip(p["Alternatives"],matched_receipts):
            right=index(requests.values())
            feedback=unique_by(read(OUT/(arm+"-complete-cycle-feedback.json")),"Id","PATH_NEW_FEEDBACK_UNIQUE")
            common=[(left[k][0],right[k][0]) for k in sorted(left.keys()&right.keys()) if len(left[k])==len(right[k])==1]
            comparisons.append(dict(Name=arm,MatchedRequests=len(common),AmbiguousCommonKeys=len(left.keys()&right.keys())-len(common),
                OriginalOnly=[dict(Request=x,Complete=prior.get(x["Id"])) for k in sorted(left.keys()-right.keys()) for x in left[k]],
                CandidateOnly=[dict(Request=x,Complete=feedback.get(x["Id"])) for k in sorted(right.keys()-left.keys()) for x in right[k]],
                Pairs=[dict(Original=a,Candidate=b,OriginalComplete=prior.get(a["Id"]),CandidateComplete=feedback.get(b["Id"])) for a,b in common]))
        write(OUT/"strict-request-comparison.json",comparisons)
    comparator_fields={}
    if STUDY in ("OWNER_MANAGED_CYCLE_CONTEXT_1","OWNER_INTEGRATED_DONOR_CYCLE_ATTRIBUTION_1","OWNER_JOINT_PATH_ECONOMIC_CONVERGENCE_1"):
        old=next(x for x in read(OUT/"conserved-comparator.json")["Arms"] if x["Name"]=="OBSERVER_ENRICHED_COMMON")
        comparator_fields=dict(ConservedComparatorCommit=p["ComparatorCommit"],ComparatorInputsMatched=True,OriginalComparatorReplayed=False,
            DeltasAgainstConservedEnriched=[dict(Name=x["Name"],NetEur=x["ModelClosedNetEur"]-old["ModelClosedNetEur"],
                GrossEur=x["AllClosureAccounting"]["GrossEur"]-old["AllClosureAccounting"]["GrossEur"],
                CompleteEpisodes=x["CompleteEpisodes"]-old["CompleteEpisodes"]) for x in rows])
    if STUDY=="OWNER_JOINT_PATH_ECONOMIC_CONVERGENCE_1":
        strict=next(x for x in read(OUT/"strict-comparator-result.json")["Arms"] if x["Name"]=="MANAGED_CYCLE_CONTEXT_STRICT")
        comparator_fields.update(StrictComparatorCommit=p["StrictComparatorCommit"],StrictComparatorInputsMatched=True,
            AgainstStrict=[dict(Name=x["Name"],NetEur=x["ModelClosedNetEur"]-strict["ModelClosedNetEur"],
                GrossEur=x["AllClosureAccounting"]["GrossEur"]-strict["AllClosureAccounting"]["GrossEur"],
                CompleteEpisodes=x["CompleteEpisodes"]-strict["CompleteEpisodes"]) for x in rows])
    write(OUT/"observer-common-result.json",dict(Arms=rows,**comparator_fields,ReferenceOnlyRequests=sum((keys[0]-keys[1]).values()),
        EnrichedOnlyRequests=sum((keys[1]-keys[0]).values()),IdenticalRequests=sum((keys[0]&keys[1]).values()),
        MatchedDecisionSources=compare_requests(matched_receipts[0],matched_receipts[1],seed,reference),
        **(dict(PairwiseRequests=[dict(First=p["Alternatives"][i],Second=p["Alternatives"][j],Comparison=compare_requests(matched_receipts[i],matched_receipts[j],seed,reference)) for i in range(len(rows)) for j in range(i+1,len(rows))]) if STUDY=="OWNER_JOINT_PATH_ECONOMIC_CONVERGENCE_1" else {}),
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
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","seal"]);a.add_argument("--work",type=Path);a.add_argument("--context",action="store_true");a.add_argument("--integrated",action="store_true");a.add_argument("--path",action="store_true");v=a.parse_args()
    if v.path:path_scope()
    elif v.integrated:integrated_scope()
    elif v.context:context_scope()
    if v.stage=="check":check();reconciliation_self_check();money_self_check()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    else:seal(v.work)
