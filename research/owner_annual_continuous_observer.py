"""Offline continuous-observation successor using conserved annual operands.
This adapter is a distinct research entry point. It has no execution scheduler.
"""
import argparse, os, subprocess
from decimal import Decimal, localcontext
from pathlib import Path
from . import owner_annual_h2_observer_renewal as original
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
from .continuous_observer_semantic_readback import validate_semantics, strict_read, fixture as check_semantics

REG=Path("ops/annual-continuous-observer-20261216.json")
OUT=Path("evidence/annual-continuous-observer")
STUDY="OWNER_ANNUAL_CONTINUOUS_OBSERVER_COMMON_BOOK_1"

# Result conservation is independent of economic qualification.
FUNNEL_FIELDS=("Combinations","Available","Unavailable","MatchedCommon","PreviouslySampled",
    "KnownHistoricalOrigin","CapacityOmitted","Attempted","NotSelected","Issued","Refused")
FUNNEL_TOTALS=dict(Combinations="PotentialCombinations",Available="AvailableOffers",
    Unavailable="UnavailableOffers",MatchedCommon="MatchedCommonOffers",
    PreviouslySampled="PreviouslySampledOffers",KnownHistoricalOrigin="KnownHistoricalOriginOffers",CapacityOmitted="CapacityOmittedOffers",
    Attempted="Attempted",NotSelected="NotSelectedOffers",Issued="Issued",Refused="RefusedAttempts")

def validate_funnel(funnel,summary,start,until):
    need(type(start) is int and type(until) is int and start<until and start%3600000==until%3600000==0,
        "CONTINUOUS_FUNNEL_CLOCK_DOMAIN")
    need(len(funnel)==summary["Scheduled"]==(until-start)//3600000,"CONTINUOUS_FUNNEL_CLOCK_COUNT")
    totals=dict.fromkeys(FUNNEL_FIELDS,0)
    for i,row in enumerate(funnel):
        need(row["At"]==start+i*3600000+15000 and
            all(type(row[k]) is int and row[k]>=0 for k in FUNNEL_FIELDS),
            "CONTINUOUS_FUNNEL_ROW_DOMAIN")
        causes=row["UnavailableCauses"]
        need(isinstance(causes,dict) and all(k and k!="OFFER_AVAILABLE" and type(v) is int and v>0
            for k,v in causes.items()),"CONTINUOUS_FUNNEL_CAUSE_DOMAIN")
        need(row["Combinations"]==row["Available"]+row["Unavailable"] and
            row["Unavailable"]==sum(causes.values()) and
            row["Available"]==sum(row[k] for k in ("MatchedCommon","PreviouslySampled",
                "KnownHistoricalOrigin","CapacityOmitted","Attempted","NotSelected")) and
            row["Attempted"]==row["Issued"]+row["Refused"] and row["Issued"]<=1 and
            not (row["CapacityOmitted"] and (row["Attempted"] or row["NotSelected"])),
            "CONTINUOUS_FUNNEL_CONSERVATION")
        identities=row["OpportunityIdentities"]
        classes=dict(MATCHED_COMMON="MatchedCommon",PREVIOUSLY_SAMPLED="PreviouslySampled",
            KNOWN_HISTORICAL_ORIGIN="KnownHistoricalOrigin",CAPACITY_OMITTED="CapacityOmitted",
            NOT_SELECTED="NotSelected",ISSUED="Issued",REFUSED="Refused")
        need(len(identities)==row["Available"] and
            len({(x["Symbol"],x["H"],x["Side"],x["Origin"]) for x in identities})==len(identities) and
            all(x["Classification"] in classes and type(x["Symbol"]) is str and x["Symbol"] and
                type(x["H"]) is int and x["H"] in (1,2) and type(x["Side"]) is int and x["Side"] in (-1,1) and
                type(x["Origin"]) is int and x["Origin"]<=row["At"] and
                len(set(x["PriorHistoricalSources"]))==len(x["PriorHistoricalSources"]) and
                (x["Classification"]!="KNOWN_HISTORICAL_ORIGIN" or x["PriorHistoricalSources"])
                for x in identities) and
            all(sum(x["Classification"]==k for x in identities)==row[v] for k,v in classes.items()),
            "CONTINUOUS_OFFER_IDENTITY_CONSERVATION")
        for k in totals:totals[k]+=row[k]
    need(all(totals[k]==summary[v] for k,v in FUNNEL_TOTALS.items()),
        "CONTINUOUS_FUNNEL_SUMMARY_RECONCILIATION")
    return totals

def validate_journals(root,summary,start,until):
    paths={name:root/("continuous-observer-"+name+".json") for name in
        ("generated","attempts","funnel","terminals","witnesses","common-lineage","provenance","common-authority","common-events")}
    censored=root/"continuous-observer-censored.json"
    need(censored.is_file()==summary["Censored"],"CONTINUOUS_CENSORED_JOURNAL")
    if summary["Censored"]:paths["censored"]=censored
    funnel=strict_read(paths["funnel"])
    validate_funnel(funnel,summary,start,until)
    attempts=strict_read(paths["attempts"]);terminals=strict_read(paths["terminals"]);witnesses=strict_read(paths["witnesses"])
    issued={x["Identity"] for x in attempts if x["Issued"]}
    all_attempts={x["Identity"] for x in attempts}
    terminal_ids={x["Identity"] for x in terminals}
    witness_ids={x["Identity"] for x in witnesses}
    need(len(attempts)==len(all_attempts)==summary["Attempted"] and
        len(issued)==summary["Issued"] and
        len(terminal_ids)==len(terminals)==len(witness_ids)==len(witnesses) and
        terminal_ids==witness_ids and terminal_ids<=issued and
        len(terminals)==summary["Matured"]+summary["UnqualifiedTerminals"] and
        sum(x["Matured"] for x in terminals)==summary["Matured"] and
        {x["Identity"]: (x["At"],x["Matured"]) for x in terminals}==
        {x["Identity"]: (x["At"],x["Matured"]) for x in witnesses},
        "CONTINUOUS_OBSERVER_JOURNAL_LIFECYCLE")
    remaining=issued-terminal_ids
    need(remaining==({strict_read(censored)["Identity"]} if summary["Censored"] else set()),
        "CONTINUOUS_OBSERVER_UNACCOUNTED_ISSUE")
    generated=strict_read(paths["generated"]);provenance=strict_read(paths["provenance"])
    key=lambda x:(x["Symbol"],x["Horizon"],x["Side"],x["OriginAt"])
    need(len(generated)==len(provenance)==summary["Matured"] and
        len({key(x) for x in generated})==len(generated) and
        {(x["Id"],key(x),x["AvailableAt"]) for x in generated}==
        {(x["Id"],key(x),x["AvailableAt"]) for x in provenance} and
        all(not x["DistinctIndependentOriginCertified"] and
            all(y["AvailableAt"]>x["AvailableAt"] for y in x["LaterHistoricalSources"])
            for x in provenance),"CONTINUOUS_OBSERVER_PROVENANCE_BINDING")
    authority=strict_read(paths["common-authority"])
    need(len(authority)==summary["ActualConsumption"]["NativeSelections"],"CONTINUOUS_NATIVE_SELECTION_COUNT")
    lineage=strict_read(paths["common-lineage"])
    validate_semantics(funnel,attempts,terminals,witnesses,generated,provenance,lineage,
        authority,strict_read(paths["common-events"]))
    c=summary["ActualConsumption"]
    by_stage={k:[x for x in lineage if x["Stage"]==k] for k in ("REQUEST","FILL","SUPPORT_SELECTED")}
    req,fill,support=(by_stage[k] for k in ("REQUEST","FILL","SUPPORT_SELECTED"))
    need(c["Requests"]==len(req) and c["Fills"]==len(fill) and c["SupportSelectionOccurrences"]==len(support)
        and c["DistinctGeneratedSources"]==len({v for x in req+fill for v in x["Sources"]})
        and c["DistinctSupportSelectedSources"]==len({v for x in support for v in x["Sources"]})
        and type(c["CompleteCycles"]) is int and 0<=c["CompleteCycles"]<=len(fill)
        and c["EconomicCausalAttributionCertified"] is False,"CONTINUOUS_CONSUMPTION_COUNT_RECONCILIATION")
    with localcontext() as ctx:
        ctx.prec=100
        for rows,k in ((req,"RequestWeightMass"),(fill,"FillWeightMass")):
            need(type(c[k]) in (int,Decimal) and abs(sum(Decimal(x["Weight"]) for x in rows)-Decimal(c[k]))<=Decimal("1e-20"),
                "CONTINUOUS_CONSUMPTION_WEIGHT_RECONCILIATION")
    return {p.name:{"Bytes":p.stat().st_size,"Sha256":sha(p)} for p in paths.values()}

def check_funnel():
    import copy
    row=dict(At=15000,Combinations=4,Available=3,Unavailable=1,UnavailableCauses={"NO_QUOTE":1},
        MatchedCommon=1,PreviouslySampled=0,KnownHistoricalOrigin=0,CapacityOmitted=0,Attempted=1,NotSelected=1,Issued=1,Refused=0,
        OpportunityIdentities=[dict(Symbol="X",H=1,Side=side,Origin=15000,Classification=cls,PriorHistoricalSources=[])
            for side,cls in ((1,"MATCHED_COMMON"),(-1,"ISSUED"))]+
            [dict(Symbol="Y",H=2,Side=1,Origin=15000,Classification="NOT_SELECTED",PriorHistoricalSources=[])])
    summary=dict(Scheduled=1,**{v:row[k] for k,v in FUNNEL_TOTALS.items()})
    validate_funnel([row],summary,0,3600000)
    for key,value in (("At",16000),("Combinations",5),("UnavailableCauses",{"OFFER_AVAILABLE":1}),
        ("NotSelected",0),("Issued",2),("CapacityOmitted",1),("Refused",-1),("Available",True),("OpportunityIdentities",[])):
        bad=copy.deepcopy(row);bad[key]=value
        try:validate_funnel([bad],summary,0,3600000)
        except Exception:continue
        raise AssertionError("CONTINUOUS_FUNNEL_NEGATIVE_ACCEPTED:"+key)
    bad=dict(summary,Issued=0)
    try:validate_funnel([row],bad,0,3600000)
    except Exception:return
    raise AssertionError("CONTINUOUS_FUNNEL_BAD_SUMMARY_ACCEPTED")

def check():
    check_funnel()
    check_semantics()
    from .continuous_observer_public_shards import selftest as check_shards
    check_shards()
    expected=dict(original.check(),Study=STUDY,OriginalResultRun=49775492110,
        OriginalResultReadbackBlob="6476421e2b57f6714ee5a185b33430ce1011b1ce",
        ContinuousObservation=True,ObserverFundsTransferred=False,ObserverProfitIncluded=False)
    need(read(REG)==expected,"CONTINUOUS_OBSERVER_REGISTRATION")
    return expected

def prepare(work):
    # Reuse the existing restoration routine without executing its old evaluator.
    p=check()
    original.OUT=OUT
    original.prepare(work)
    binding=read(OUT/"renewal-binding.json")
    root=work/"model-input"
    manifest=read(root/"manifest.json")
    need(binding["RegistrationSha256"]==sha(original.REG) and
        manifest["ExecutionStudy"]==original.STUDY,"CONTINUOUS_ORIGINAL_RESTORATION_IDENTITY")
    (OUT/"registration.json").rename(OUT/"prior-observer-registration.json")
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    manifest["ExecutionStudy"]=STUDY
    write(root/"manifest.json",manifest)
    binding.update(RegistrationSha256=sha(REG),ManifestSha256=sha(root/"manifest.json"))
    write(OUT/"renewal-binding.json",binding)

def evaluate(work):
    # This offline entry accepts only its exact bound files, never collects data.
    p=check()
    root=work/"model-input"
    binding=read(OUT/"renewal-binding.json")
    manifest=read(root/"manifest.json")
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM",
        "R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")) and
        manifest["From"]==p["From"] and manifest["Until"]==p["Until"] and
        manifest["ExecutionStudy"]==STUDY and sha(REG)==binding["RegistrationSha256"] and
        manifest["Files"]==binding["OriginalFiles"] and
        sha(root/"manifest.json")==binding["ManifestSha256"] and
        sha(OUT/"input-binding.json")==binding["OriginalInputSha256"]==original.prior.base.recovery_check()["FailedInputSha256"] and
        all(sha(root/n)==h for n,h in {**binding["OriginalFiles"],**binding["AdditionalFiles"]}.items()) and
        all(sha(work/"restored-native"/n)==h for n,h in original.shared.FILES.items()) and
        all(sha(work/"failed-annual-forecasts"/n)==h for n,h in binding["ReusedForecastFiles"].items()),
        "CONTINUOUS_OBSERVER_EXACT_INPUT_BINDING")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll",
                    "--annual-continuous-observer",str(work),str(OUT)],check=True)
    s=read(OUT/"summary.json");r=read(OUT/"continuous-observer-summary.json")
    rows=strict_read(root/"protected/continuous-observer-generated.json")
    need(s["Study"]==STUDY and len(s["Books"])==1 and s["RawTickRecords"]==p["OriginalTickRecords"] and
        s["InitialCapitalEurPerAlternative"]==300 and s["CapitalResets"]==s["Orders"]==0 and
        not s["AnnualQualification"] and r["Complete"] and r["Scheduled"]==8760 and
        r["Matured"]==len(rows) and not r["ObserverCashTransferred"] and not r["ObserverProfitIncluded"],
        "CONTINUOUS_OBSERVER_RESULT_BINDING")
    need(len({x["Id"] for x in rows})==len(rows) and all(x["MonetaryComplete"] and not x["CurrentPolicy"] and
        x["OriginAt"]<=x["OpenedAt"]<x["ClosedAt"]<=x["AvailableAt"]<p["Until"] for x in rows),
        "CONTINUOUS_OBSERVER_GENERATED_AUTHORITY")
    journals=validate_journals(root/"protected",r,manifest["From"],manifest["Until"])
    write(OUT/"continuous-observer-result-binding.json",dict(Study=STUDY,RegistrationSha256=sha(REG),
        ObserverJournals=journals,JournalLifecycleReconciled=True,
        ScopedCrossJournalSemanticJoinsVerified=True,FullDecisionEconomicAttributionCertified=False,
        SummarySha256=sha(OUT/"summary.json"),ObserverSummarySha256=sha(OUT/"continuous-observer-summary.json"),
        GeneratedSha256=sha(root/"protected/continuous-observer-generated.json"),
        Qualification=False,Orders=0,CapitalResets=0))

def seal(work):
    # Preserve even failed native evaluation, but never mark it complete
    # until the distinct semantic result binding has been written.
    from .verified_research_cache import seal_files
    from .custody_new import derive_recipient
    root=work/"model-input/protected"
    if not root.is_dir() or not (OUT/"input-binding.json").is_file():return
    paths=sorted(root.glob("*.json"))
    if not paths:return
    public,_=derive_recipient(os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode())
    complete=(OUT/"continuous-observer-result-binding.json").is_file()
    seal_files([(f,f.name) for f in paths],OUT/"protected-cipher",public,os.environ["GITHUB_RUN_ID"],STUDY,
        sha(OUT/"input-binding.json"),complete=complete,protocol_sha=sha(REG))
    write(OUT/"protected-preservation.json",dict(Complete=complete,Files=len(paths),ProtectedOriginalsPreserved=True,Orders=0))

if __name__=="__main__":
    a=argparse.ArgumentParser()
    a.add_argument("stage",choices=["check","prepare","evaluate","seal"])
    a.add_argument("--work",type=Path)
    v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    else:seal(v.work)
