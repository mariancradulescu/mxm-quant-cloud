"""Reusable authentic quote facts and deduplicated requirements, never imputed equity."""
import argparse,collections,hashlib,json,os
from pathlib import Path
from decimal import Decimal
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_eer1_source as eer,owner_held_equity_recovery as collector,source_history_universe as src
from .custody_new import derive_recipient
REG=Path("ops/reusable-valuation-evidence-20261204.json")
OUT=Path("evidence/reusable-valuation-evidence")
def identity(value):
    return hashlib.sha256(json.dumps(value,sort_keys=True,separators=(",",":"),default=str).encode()).hexdigest()
def catalog(reports,gaps,registries,source):
    need(len(reports)==len(gaps) and bool(reports),"VALUATION_REPORTS")
    books=[];demands={};facts={};coordinates={}
    for i,report in enumerate(reports):
        need(report["SourceSha256"]==source,"VALUATION_SOURCE_IDENTITY")
        consumer="S"+str(0 if report["Stress"]==0 else 2)
        for b in report["CommonBooks"]:
            r=b["Result"]
            books.append(dict(Consumer=consumer,Id=b["Id"],SourceSha256=source,EventChainHash=r["EventChainHash"],
                ProfileSha256=identity(b["Profile"]),UnknownEquityClocks=r["UnknownEquityClocks"],
                CashEur=r["CashEur"],ClosedGrossEur=r["ClosedGrossEur"],ClosedNetEur=r["ClosedNetEur"]))
        for row in gaps[i]:
            for at in row["Clocks"]:
                need(type(at) is int and at>0 and bool(row["Symbol"]) and bool(row["Reason"]),"VALUATION_DEMAND")
                key=(source,row["Symbol"],at,row["Reason"])
                demands.setdefault(key,set()).add(consumer)
    for origin,rows in registries:
        for row in rows:
            w=row["Witness"]
            need(row["Side"] in ("BID","ASK") and w["Status"]=="AUTHENTIC_LATEST_PREFIX" and
                0<w["At"]<=w["SearchThrough"] and w["SearchFrom"]<=w["At"] and
                w.get("LeadingTimestampComplete") is True and w.get("PrefixNewestFirst") is True and
                len(row["EvidenceSha256"])==64,"VALUATION_AUTHENTIC_FACT")
            price=format(Decimal(str(w["Price"])).normalize(),"f")
            need(Decimal(price)>0,"VALUATION_POSITIVE_PRICE")
            economic=dict(SourceSha256=source,Symbol=row["Symbol"],Side=row["Side"],ObservedAt=w["At"],
                SearchFrom=w["SearchFrom"],SearchThrough=w["SearchThrough"],Price=price,
                LeadingTimestampComplete=w["LeadingTimestampComplete"],PrefixNewestFirst=w["PrefixNewestFirst"])
            coordinate=(source,row["Symbol"],row["Side"],w["At"],w["SearchThrough"])
            need(coordinate not in coordinates or coordinates[coordinate]==price,"VALUATION_PRICE_CONFLICT")
            coordinates[coordinate]=price
            h=identity(economic)
            if h not in facts:facts[h]=dict(Row=row,Origins=set(),EvidenceHashes=set())
            facts[h]["Origins"].add(origin);facts[h]["EvidenceHashes"].add(row["EvidenceSha256"])
    index=[];by_request=collections.defaultdict(list)
    for h,f in sorted(facts.items()):
        r=f["Row"];w=r["Witness"]
        record=dict(FactSha256=h,SourceSha256=source,Symbol=r["Symbol"],Side=r["Side"],
            ObservedAt=w["At"],SearchThrough=w["SearchThrough"],Origins=sorted(f["Origins"]),EvidenceHashes=sorted(f["EvidenceHashes"]))
        index.append(record);by_request[r["Symbol"],w["SearchThrough"]].append(h)
    requirements=[dict(DemandSha256=identity(key),SourceSha256=key[0],Symbol=key[1],At=key[2],Reason=key[3],
        Consumers=sorted(consumers),ExactQueryFactCandidates=by_request[key[1],key[2]],
        Status="OBSERVATION_REUSE_CANDIDATE_REQUIRES_EXACT_MARK_COST_FX_AND_POSITION_RECONCILIATION")
        for key,consumers in sorted(demands.items())]
    totals=collections.Counter()
    for b in books:totals[b["Consumer"]]+=b["UnknownEquityClocks"]
    equal=collections.defaultdict(list)
    for b in books:equal[identity({k:b[k] for k in ("CashEur","ClosedGrossEur","ClosedNetEur")})].append(b)
    aliases=[dict(Books=[dict(Consumer=b["Consumer"],Id=b["Id"],EventChainHash=b["EventChainHash"]) for b in v],
        EventChainsIdentical=len({b["EventChainHash"] for b in v})==1)
        for v in equal.values() if len(v)>1]
    result=dict(Study="OWNER_REUSABLE_VALUATION_EVIDENCE_1",SourceSha256=source,Books=books,
        UnknownEquityByScenario=dict(totals),UnknownEquityObservations=sum(totals.values()),
        DistinctRequirementFacts=len(requirements),ScenarioRequirementUses=sum(len(v) for v in demands.values()),
        ReusableAuthenticFacts=len(index),ExactQueryCandidateRequirements=sum(bool(r["ExactQueryFactCandidates"]) for r in requirements),
        EqualMonetaryResults=aliases,Facts=index,Requirements=requirements,
        RecoveredEquityPoints=0,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        AllEquityPopulationsReconciled=False,IndependentConfirmationCertified=False)
    return result,[f["Row"] for _,f in sorted(facts.items())]
def run(work):
    p=read(REG);need(p["Study"]=="OWNER_REUSABLE_VALUATION_EVIDENCE_1" and p["Orders"]==0,"VALUATION_REGISTRATION")
    work.mkdir(parents=True,exist_ok=True);reports=[];gaps=[]
    for spec in p["OriginalBooks"]:
        folder=work/("original-S"+str(spec["Cost"]))
        verified_download(spec["Artifact"],p["OriginalRun"],spec["Sha256"],folder)
        root=folder/"evidence/global-innovation";reports.append(read(root/"result.json"));gaps.append(read(root/"holding-valuation-gaps.json"))
    recovery=work/"conserved-recovery"
    s=p["ConservedRecovery"];verified_download(s["Artifact"],s["Run"],s["Sha256"],recovery)
    parent=read(recovery/"new-authentic-valuation-registry.json")["Rows"]
    original_fx=Path(p["OriginalFxPath"]);need(sha(original_fx)==p["OriginalFxSha256"],"VALUATION_EXISTING_FX_SHA")
    current=work/"residual-native";s=p["ResidualPackets"]
    verified_download(s["Artifact"],s["Run"],s["Sha256"],current)
    receipt=read(current/"receipt.json");key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    payload=eer.unpack(current,receipt["sealed"],key,str(s["Run"]))
    native_plan=read(Path(p["ResidualRegistration"]))
    need(payload["RegistrationSha256"]==sha(Path(p["ResidualRegistration"])) and
        payload["Targets"]==native_plan["Targets"] and payload["RunId"]==str(s["Run"]),"VALUATION_NATIVE_BINDING")
    packets=payload["Packets"];account=src.decode(packets[0]["reqType"],packets[0]["req"]).ctidTraderAccountId
    need(src.original_account(account),"VALUATION_ORIGINAL_ACCOUNT")
    journal=src.ReadbackJournal(packets);coverage=[]
    rows=collector.collect(journal,account,payload["Targets"],coverage,page_budget=4)
    need(rows==payload["Rows"] and coverage==payload["Coverage"] and journal.index==len(packets)==2,"VALUATION_NATIVE_READBACK")
    new=[dict(Symbol=r["Symbol"],Side=r["Side"],Witness=r["Witness"],EvidenceSha256=receipt["sealed"]["plainSha256"])
        for r in rows if r["Witness"]["Status"]=="AUTHENTIC_LATEST_PREFIX"]
    report,combined=catalog(reports,gaps,[("PARENT_VERIFIED_NATIVE",parent),("ORIGINAL_VERIFIED_FX",read(original_fx)["Rows"]),
        ("RESIDUAL_VERIFIED_NATIVE",new)],p["SourceSha256"])
    need(report["UnknownEquityByScenario"]=={"S0":7288,"S2":2967} and len(report["Books"])==14,"VALUATION_POPULATION_RECONCILIATION")
    OUT.mkdir(parents=True,exist_ok=True)
    write(OUT/"catalog.json",report);write(OUT/"registration.json",p)
    private=work/"reusable-registry.json";write(private,dict(Rows=combined))
    public,_=derive_recipient(key)
    seal_files([(private,Path("reusable-registry.json"))],"reusable-valuation-evidence-protected",public,
        os.environ["GITHUB_RUN_ID"],p["Study"],p["SourceSha256"],protocol_sha=sha(REG))
    write(OUT/"summary.json",{k:v for k,v in report.items() if k not in ("Facts","Requirements","Books")})
    print(json.dumps({k:report[k] for k in ("UnknownEquityByScenario","DistinctRequirementFacts","ScenarioRequirementUses","ReusableAuthenticFacts","ExactQueryCandidateRequirements","RecoveredEquityPoints")}))
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("--work",type=Path,required=True);run(p.parse_args().work)
