"""Exact residual identity map from prior compact proofs, no new registry scan or valuation."""
import argparse,os,json
from collections import Counter,defaultdict
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .owner_frozen_risk_decimal_oracle import blob
from . import owner_frozen_risk_equity_stage_readback as original
from . import owner_authentic_funding_equity_source as base
from . import owner_eq_alternate_monetary_restatement as alt
from . import owner_eq_source_provenance as prov
from . import owner_eq_conversion_dependency as conversion
REG=Path("ops/eq-residual-identity-20261207.json")
OUT=Path("evidence/eq-residual-identity")
STUDY="OWNER_EQ_RESIDUAL_IDENTITY_1"
def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["PriorRun"]==47758195831 and p["ChronologicalRun"]==47764575116 and
        p["OriginalUnknown"]==17830 and p["ConditionalRecovered"]==16670 and p["Remaining"]==1160 and
        p["NoGeneralRegistryScan"] and p["Orders"]==0 and not p["CloudActivated"] and not p["GlobalDrawdownCertified"],"EQ_RESIDUAL_REGISTRATION")
    need(dependencies(dict(QuoteAsset="USD",CommissionType=2,PreciseRateWire=1,PreciseMinimumWire=1,MinimumCommissionType=1,MinimumCommissionAsset="GBP"))==["GBP","USD"],"EQ_RESIDUAL_ASSET_LITERAL")
    return p
def dependencies(c):
    # Match the native cost adapter's actual dependencies. EUR requires no route.
    assets={c["QuoteAsset"]}
    if c["CommissionType"]==2 and c["PreciseRateWire"]>0:assets.add("USD")
    if c["PreciseMinimumWire"]>0 and c["MinimumCommissionType"]==1:
        assets.add(c.get("MinimumCommissionAsset"))
    assets.discard("EUR");assets.discard(None);assets.discard("")
    return sorted(assets)
def restore(work):
    p=check();base.prepare(work,query_kinds=("equity",))
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    accepted=alt.restore_member(work,"evidence/eq-conversion-dependency",p["PriorCommit"],p["PriorRun"],"OWNER_EQ_CONVERSION_DEPENDENCY_1",
        p["SummaryBlob"],p["ReceiptBlob"],p["ManifestSha256"],p["WitnessSha256"],"conditional-equity-witnesses.json","accepted.json",key)
    need(accepted["PriorPreservationGate"] and accepted["PriorConditionalMissing"]==accepted["PriorConditionalChanged"]==0 and
        accepted["AdditionalConditionalAccepted"]+accepted["PriorConditionalPreserved"]==16670,"EQ_RESIDUAL_ACCEPTED")
    q=alt.check()
    d=alt.restore_member(work,"evidence/eq-source-provenance",q["PriorCommit"],q["PriorRun"],prov.STUDY,
        q["SummaryBlob"],q["ReceiptBlob"],q["ManifestSha256"],q["WitnessSha256"],"provenance-individual.json","prior-candidates.json",key)
    need(d["AlternativeDistinctSideCandidates"]==q["CandidateSideClocks"] and d["AlternativeConflictingSideClocks"]==0,"EQ_RESIDUAL_PROVENANCE")
    raw=original.get("evidence/eq-chronological-union/summary.json",p["ChronologicalCommit"])
    need(blob(raw)==p["ChronologicalBlob"],"EQ_RESIDUAL_CHRONOLOGICAL")
    (work/"chronology.json").write_bytes(raw)
def evaluate(work):
    p=check();q=alt.check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"EQ_RESIDUAL_NO_CREDENTIALS")
    need(sha(work/"accepted.json")==p["WitnessSha256"] and sha(work/"prior-candidates.json")==q["WitnessSha256"] and
        sha(work/"original-source.json")==original.SOURCE and blob((work/"chronology.json").read_bytes())==p["ChronologicalBlob"],"EQ_RESIDUAL_BINDING")
    a=read(work/"accepted.json");accepted={(x["Cost"],x["Id"],x["At"]):x for x in a}
    need(len(a)==len(accepted)==16670,"EQ_RESIDUAL_ACCEPTED_ROSTER")
    marks={}
    for x in a:
        for m in x["Marks"]:
            k=(x["Cost"],m["Symbol"],x["At"])
            need(k not in marks or marks[k]==m,"EQ_RESIDUAL_CROSS_BOOK_MARK_CONTRADICTION")
            marks[k]=m
    old=read(work/"prior-candidates.json")
    by={(x["Cost"],original.BOOKS[x["Book"]],x["At"],x["PositionId"]):x for x in old}
    need(len(old)==len(by)==21146,"EQ_RESIDUAL_PRIOR_POSITION_ROSTER")
    src=read(work/"original-source.json");routes=src["Routes"]
    contracts={m["Market"]["Name"]:m["Market"]["DatedDevelopment"]["Contract"] for m in src["Markets"] if m["Market"].get("DatedDevelopment") is not None}
    del src
    chrono=read(work/"chronology.json");need(sum(x["Union"]["Unknown"] for x in chrono["Reports"])==1160,"EQ_RESIDUAL_CHRONOLOGY_ROSTER")
    records=[];seen=set();reports=[];symbols=Counter();sides=Counter();assets=Counter();market_hours=set();fx_hours=set();all_positions=0
    for pin in base.check()["LifecycleWitnesses"]:
        cost,book=pin["Cost"],pin["Book"];name=original.BOOKS[book];path=work/"queries"/f"S{cost}-B{book}-equity.json"
        need(sha(path)==pin["EquitySha256"],"EQ_RESIDUAL_QUERY")
        d=read(path);need(d["Id"]==name and d["Cost"]==cost and d["HeldRosterMismatchCount"]==0,"EQ_RESIDUAL_BOOK")
        summary=Counter();by_market=Counter();by_prior=Counter();clock_times=[]
        for x in d["Queries"]:
            at=x["At"];k=(cost,name,at);need(k not in seen and x["Held"]==len(x["Positions"]),"EQ_RESIDUAL_QUERY_ID")
            seen.add(k)
            if k in accepted:
                w=accepted[k];need(w["CashEur"]==x["CashEur"] and w["Positions"]==x["Positions"],"EQ_RESIDUAL_ACCEPTED_POSITION_ID")
                continue
            clock_times.append(at);summary["UnknownEquity"]+=1
            if x["FundingCeilingEur"] is None:summary["FundingCeilingUnknown"]+=1
            if x["OriginalRawEquityEur"] is not None:summary["OriginalRawEquityKnown"]+=1
            if any(y["Side"]<0 for y in x["Positions"]):summary["AnyShort"]+=1
            if all(y["Side"]>0 for y in x["Positions"]):summary["AllLong"]+=1
            rows=[];same=0
            for y in x["Positions"]:
                symbol=y["Symbol"];all_positions+=1;summary["HeldAppearances"]+=1;symbols[symbol]+=1;by_market[symbol]+=1
                prior=by.get((*k,y["PositionId"]))
                status="PRE850_SUPPORTED_MARK" if prior is None else prior["Status"];by_prior[status]+=1
                if prior is not None:
                    need(prior["Symbol"]==symbol and prior["Side"]==y["Side"],"EQ_RESIDUAL_POSITION_BINDING")
                    for side in prior["Sides"]:
                        evidence=side["AlternativeCoverage"];sides[(symbol,side["Side"],evidence,side["QueryHourEvidence"])]+=1
                        market_hours.add((symbol,side["Side"],at//3600000*3600000))
                deps=dependencies(contracts[symbol]);official=[]
                for asset in deps:
                    assets[asset]+=1
                    route=routes.get(asset);names=[] if route is None else [z["Symbol"] for z in route]
                    alternatives=conversion.paths_to_eur(asset,routes)
                    for n in {v for a in alternatives for v in a}:
                        for side in ("BID","ASK"):fx_hours.add((n,side,at//3600000*3600000))
                    official.append(dict(Asset=asset,OriginalRoute=names,AlternativeRoutes=alternatives))
                exact=marks.get((cost,symbol,at))
                if exact is not None:same+=1;summary["AcceptedOtherBookSameClockMarkAppearances"]+=1
                rows.append(dict(Position=y,PriorMissingPrimary=prior,PotentialOfficialConversionDependencies=official,
                    AcceptedSameCostSymbolClockMark=exact))
            if same==len(rows):summary["AllPositionMarksObservedInAcceptedOtherBooks"]+=1
            records.append(dict(Cost=cost,Book=book,Id=name,At=at,CashEur=x["CashEur"],FundingCeilingEur=x["FundingCeilingEur"],
                OriginalRawEquityEur=x["OriginalRawEquityEur"],Positions=rows,FullMonetaryBoundCertified=False))
        expected=next(z["Union"]["Unknown"] for z in chrono["Reports"] if z["Cost"]==cost and z["Id"]==name)
        need(summary["UnknownEquity"]==expected,"EQ_RESIDUAL_BOOK_COUNT")
        reports.append(dict(Cost=cost,Book=book,Id=name,Counts=dict(summary),Earliest=min(clock_times),Latest=max(clock_times),
            Instruments=dict(by_market),Prior850MarkStatuses=dict(by_prior)))
    need(len(seen)==17830 and set(accepted)<=seen and len(records)==1160,"EQ_RESIDUAL_TOTAL")
    OUT.mkdir(parents=True,exist_ok=True);target=work/"residual.json";write(target,records)
    receipt=seal_files([(target,Path("residual-identities.json"))],OUT/"protected",(work/"recipient.pem").read_bytes(),
        os.environ["GITHUB_RUN_ID"],STUDY,original.SOURCE,protocol_sha=original.PROTOCOL)
    write(OUT/"summary.json",dict(Study=STUDY,Registration=p,Reports=reports,RemainingUnknown=1160,HeldAppearances=all_positions,
        InstrumentAppearances=dict(symbols),PotentialConversionAssetAppearances=dict(assets),DistinctPotentialPrimarySideHours=len(market_hours),
        DistinctPotentialConversionSideHours=len(fx_hours),PriorPrimarySideEvidence=[dict(Symbol=k[0],Side=k[1],AlternativeCoverage=k[2],AcquisitionHourEvidence=k[3],Appearances=v) for k,v in sorted(sides.items())],
        ProtectedWitnessSha256=receipt["Files"][0]["Sha256"],PriorStatusesNotFinalPost850Causes=True,
        PotentialDependenciesNotDemonstratedMissingQuotes=True,GeneralRegistryRowsRescanned=0,NewMonetaryRecovery=0,
        GlobalDrawdownCertified=False,FullMonetaryBoundsCertified=0,UnknownPeakUpperBound=None,NoUnknownValueImputed=True,
        OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","restore","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="restore":restore(v.work)
    else:evaluate(v.work)
