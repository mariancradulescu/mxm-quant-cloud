"""New readback of preserved public projections; no raw ticks, replay, or orders."""
import argparse
import collections
import hashlib
import json
from decimal import Decimal as D, localcontext
from pathlib import Path

DAY = 86400000
BOOKS = ("MIN_PROXY_PRIOR", "JOINT_PRIOR", "JOINT_MATCHED_PRIOR",
         "JOINT_CONTEXT", "JOINT_CYCLE", "JOINT_CYCLE_MANAGEMENT")
EXPECTED = (4178, 1166, 1166, 198, 1163, 1166)

def need(x, message):
    if not x:
        raise ValueError(message)

def load(path):
    return json.loads(path.read_bytes(), parse_float=D)

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def write(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, default=str, sort_keys=True, separators=(",", ":"))+"\n")

def manifest(root):
    result = {}
    for line in (root/"DURABLE_SHA256SUMS").read_text().splitlines():
        h, name = line.split("  ", 1)
        name = name.removeprefix("./")
        need(name not in result, "DUPLICATE_MANIFEST_MEMBER")
        result[name] = h
    return result

def verified(root, hashes, name):
    path = root/name
    need(name in hashes and digest(path)==hashes[name], "ORIGINAL_MEMBER_SHA "+name)
    return load(path)

def indexed(root, hashes, book, kind):
    index = verified(root, hashes, book+"-"+kind+"-index.json")
    seen=set()
    for part in index:
        name=part["File"]
        need(name not in seen and hashes.get(name)==part["Sha256"], "SHARD_INDEX_IDENTITY")
        seen.add(name)
        rows=verified(root, hashes, name)
        need(len(rows)==part["Rows"], "SHARD_ROWS")
        yield from rows

def update_pending(pending, row):
    kind, pid = row["Kind"], row["Id"]
    if kind in ("REQUEST_OPEN", "REQUEST_CLOSE"):
        need(pid and pid not in pending, "DUPLICATE_PENDING_REQUEST")
        pending[pid] = dict(Id=pid, Symbol=row["Symbol"], Units=row["Units"],
                            At=row["At"], Kind=kind)
    elif kind in ("MODEL_AUTHORITY_PROTECTION_SUPERSEDE", "MODEL_GLOBAL_PROTECTION_SUPERSEDE",
                  "MODEL_NATIVE_STOP_TRIGGER"):
        need(pid and (pid not in pending or pending[pid]["Kind"]=="REQUEST_CLOSE"),
             "PROTECTIVE_PENDING_IDENTITY")
        pending[pid] = dict(Id=pid, Symbol=row["Symbol"], Units=row["Units"],
                            At=row["At"], Kind="REQUEST_CLOSE")
    elif kind in ("OPEN_FILL","CLOSE_FILL","MODEL_OPEN_INTENT_EXPIRED",
                  "MODEL_CLOSE_INTENT_EXPIRED","CONFIRMED_CANCEL"):
        need(pid in pending, "PENDING_TERMINATION_WITHOUT_REQUEST")
        pending.pop(pid)
    elif kind not in ("MARK","FINANCING","CLOSED_FUNDING_SETTLEMENT",
                      "MODEL_FUNDING_CHARGE_DUE","MODEL_FUNDING_CHARGE_SETTLEMENT"):
        raise ValueError("UNKNOWN_PENDING_EVENT_KIND "+kind)
    need(len(pending)==row["Pending"], "PENDING_ROSTER_COUNT")

def risk(root, out):
    hashes=manifest(root)
    reports=[]
    unique=collections.defaultdict(set)
    position_domains=collections.defaultdict(list)
    for book, expected in zip(BOOKS,EXPECTED):
        missing={}
        count=0
        last=-1
        for row in indexed(root,hashes,book,"finalized-clocks"):
            need(row["At"]>last, "FINAL_CLOCK_ORDER")
            last=row["At"]; count+=1
            if row["EquityEur"] is None:
                key=(row["At"],row["EventChainHash"])
                need(key not in missing, "DUPLICATE_UNKNOWN_CLOCK")
                missing[key]=row
        need(len(missing)==expected, "ORIGINAL_UNKNOWN_CLOCK_COUNT "+book)
        witness=[]
        pending={}
        last=-1
        last_cash=D(300)
        for row in indexed(root,hashes,book,"money"):
            need(row["At"]>=last and row["CashBefore"]==last_cash, "PUBLIC_LEDGER_CONTINUITY")
            last=row["At"]; last_cash=row["CashAfter"]
            update_pending(pending,row)
            key=(row["At"],row["EventChainHash"])
            if key not in missing: continue
            clock=missing.pop(key)
            held=row["HeldOperands"]
            checks=dict(RawEquity=row["Equity"] is None,
                        Held=clock["OpenPositions"]==row["Held"]==len(held),
                        Pending=clock["PendingIntents"]==row["Pending"],
                        Cash=clock["CashEur"]==row["CashAfter"])
            need(all(checks.values()),"EXACT_CLOCK_LEDGER_BINDING "+str((book, key, checks, clock, row)))
            # Original Clock() emits MARK before fundingGaps mutation. Close() can
            # return without another Event when a close is already pending.
            # FinalizeEconomicClock reads fundingGaps afterwards. Chain equality
            # binds ledger state, not the intervening external funding authority.
            # Preserve both snapshots, never substitute known for incomplete.
            need(isinstance(clock["FundingComplete"],bool) and isinstance(row["FundingAuthorityKnown"],bool),
                 "FUNDING_SNAPSHOT_TYPES")
            need(not clock["FundingComplete"] or row["FundingAuthorityKnown"],
                 "UNEXPECTED_FUNDING_AUTHORITY_RECOVERY")
            need(len({p["Id"] for p in held})==len(held),"HELD_IDENTITIES")
            unknown=[p for p in held if p["FloatingLiquidationEur"] is None]
            for p in unknown:
                unique[(p["Symbol"],row["At"])].add(book)
                position_domains[(book,p["Id"],p["Symbol"])].append(row["At"])
            witness.append(dict(At=row["At"],Chain=row["EventChainHash"],
                Held=held,Pending=list(pending.values()),UnknownFloatingPositions=[p["Id"] for p in unknown],
                UsedMarginKnown=row["UsedMargin"] is not None,FundingAuthorityKnown=row["FundingAuthorityKnown"],FinalizedFundingComplete=clock["FundingComplete"],
                FundingSnapshotDisagrees=clock["FundingComplete"]!=row["FundingAuthorityKnown"],
                OperandCause="QUOTE_OR_FX_OR_OTHER_MONETARY_DEPENDENCY_NOT_YET_IDENTIFIED"))
        need(not missing,"UNBOUND_ORIGINAL_UNKNOWN_CLOCKS "+book)
        write(out/(book+"-exposed-witnesses.json"),witness)
        reports.append(dict(Book=book,OriginalClocks=count,MissingRawClocks=len(witness),
            ExposedClocks=sum(bool(x["Held"]) for x in witness),
            PendingClocks=sum(bool(x["Pending"]) for x in witness),
            UnknownFloatingClocks=sum(bool(x["UnknownFloatingPositions"]) for x in witness),
            FundingOverlap=sum(not x["FinalizedFundingComplete"] for x in witness),
            FundingSnapshotDisagreements=sum(x["FundingSnapshotDisagrees"] for x in witness),
            MissingMarginClocks=sum(not x["UsedMarginKnown"] for x in witness)))
    need(sum(x["OriginalClocks"] for x in reports)==539593,"ORIGINAL_CLOCK_TOTAL")
    need(sum(x["MissingRawClocks"] for x in reports)==9037,"UNKNOWN_TOTAL")
    need(sum(x["FundingOverlap"] for x in reports)==7667,"FUNDING_OVERLAP")
    dependencies=[dict(Symbol=s,At=t,Books=sorted(b)) for (s,t),b in sorted(unique.items())]
    domains=[dict(Book=b,Position=p,Symbol=s,FirstUnknownSample=min(t),LastUnknownSample=max(t),
                  UnknownSamples=len(t),DistinctUnknownSamples=len(set(t)),
                  ContinuousIntervalCertified=False) for (b,p,s),t in sorted(position_domains.items())]
    write(out/"symbol-clock-candidates.json",dependencies)
    write(out/"position-exposure-domains.json",domains)
    write(out/"summary.json",dict(Study="OWNER_EXPOSED_MONETARY_WITNESS_BINDING_1",
        Reports=reports,DistinctCandidateSymbolClocks=len(dependencies),
        DistinctBookPositionDomains=len(domains),SourceQuoteOrFxCauseCertified=False,
        ContinuousRiskAuthorityRestored=False,AdmissionAuthorityRestored=False,
        OriginalPoliciesReplayed=0,SourceTicksRestored=0,Orders=0,CloudActivated=False))

def balance(rows, measure):
    groups=collections.defaultdict(lambda: collections.defaultdict(list))
    for row in rows:
        groups[row["OriginAt"]//DAY][row["OriginAt"]].append(measure(row))
    need(groups, "EMPTY_BALANCED_MEAN")
    return sum(sum(sum(values,D(0))/len(values) for values in origins.values())/len(origins)
               for origins in groups.values())/len(groups)

def pool(source, query):
    mature=[r for r in source if r["BookDomain"]==query["BookDomain"]
            and r["Side"]==query["Side"] and r["Horizon"]==query["Horizon"]
            and r["OriginAt"]<query["OriginAt"] and r["AvailableAt"]<query["OpenedAt"]
            and r["MonetaryComplete"]]
    groups={}
    for r in sorted(mature,key=lambda r:(not r["CurrentPolicy"],r["PolicySource"],r["Id"])):
        groups.setdefault((r["Symbol"],r["OriginAt"]),r)
    return list(groups.values())

def forecast(source, query, previous):
    rows=pool(source,query)
    if len({r["OriginAt"] for r in rows})<24 or len({r["OriginAt"]//DAY for r in rows})<5:
        return None
    risk=query["InitialRiskEur"]
    normalized=balance(rows,lambda r:r["GrossEur"]/r["InitialRiskEur"])*risk
    empirical=balance(rows,lambda r:D(r["GrossEur"]>0))
    direct=balance(rows,lambda r:D(r["GrossEur"]))
    net=balance(rows,lambda r:r["NetEur"]/r["InitialRiskEur"])*risk
    direct_net=balance(rows,lambda r:D(r["NetEur"]))
    # Prequential residual correction on the same book/side/horizon only.
    # No use of future outcomes or retrospective selection of the best variant.
    residuals=[p for p in previous if p["BookDomain"]==query["BookDomain"]
               and p["Side"]==query["Side"] and p["Horizon"]==query["Horizon"]
               and p["OriginAt"]<query["OriginAt"] and p["AvailableAt"]<query["OpenedAt"]]
    correction_supported=(len({p["OriginAt"] for p in residuals})>=24
                          and len({p["OriginAt"]//DAY for p in residuals})>=5)
    correction=balance(residuals,lambda p:p["ResidualNormalized"]) if correction_supported else D(0)
    return dict(PooledNormalizedGross=normalized,DirectEurGross=direct,
                PooledEmpiricalPositive=empirical,PooledNormalizedNet=net,DirectEurNet=direct_net,
                ResidualCorrectedGross=normalized+correction*risk,CorrectionSupported=correction_supported,
                PoolOrigins=len({r["OriginAt"] for r in rows}),
                LatestAvailableAt=max([r["AvailableAt"] for r in rows]+
                    ([p["AvailableAt"] for p in residuals] if correction_supported else [])))

def predict(source_path, original_path, out):
    source=load(source_path);original=load(original_path)
    need(len(source)==len(original)==541,"ORIGINAL_CYCLE_COUNT")
    byid={r["Id"]:r for r in original}
    need(len(byid)==len({r["Id"] for r in source})==541,"ORIGINAL_IDENTITIES")
    history=[];scored=[]
    for q in sorted(source,key=lambda r:(r["OriginAt"],r["Id"])):
        ref=byid[q["Id"]]
        need(q["InitialRiskEur"]>0 and q["OriginAt"]<=q["OpenedAt"]<q["ClosedAt"]<=q["AvailableAt"],
             "SOURCE_CYCLE_CLOCKS")
        f=forecast(source,q,history)
        need(bool(f)==ref["Supported"],"MATCHED_SUPPORT")
        if f is None:continue
        need(ref["DecisionAt"]==q["OpenedAt"] and ref["ActualCompleteCycleGrossEur"]==q["GrossEur"]
             and ref["ActualNetEur"]==q["NetEur"] and f["LatestAvailableAt"]<q["OpenedAt"],
             "ORIGINAL_TARGET_OR_CAUSAL_BINDING")
        old=ref["Forecast"]
        need(abs(f["PooledNormalizedGross"]-old["PooledMeanGrossEur"])<D("1e-22"),"POOLED_COMPARATOR_RECONCILIATION")
        row=dict(Id=q["Id"],Symbol=q["Symbol"],Side=q["Side"],Horizon=q["Horizon"],
            OriginAt=q["OriginAt"],DecisionAt=q["OpenedAt"],AvailableAt=q["AvailableAt"],
            ActualGross=q["GrossEur"],ActualNet=q["NetEur"],OriginalAdaptiveGross=old["MeanGrossEur"],
            OriginalAdaptiveProbability=old["PositiveGrossProbability"],LocalSupported=old["LocalMeanGrossEur"] is not None,**f)
        scored.append(row)
        history.append(dict(BookDomain=q["BookDomain"],Side=q["Side"],Horizon=q["Horizon"],
            OriginAt=q["OriginAt"],AvailableAt=q["AvailableAt"],
            ResidualNormalized=(q["GrossEur"]-f["PooledNormalizedGross"])/q["InitialRiskEur"]))
    need(len(scored)==399,"ALIGNED_SUPPORTED_COHORT")
    def metrics(rows):
        if not rows:return dict(Rows=0)
        gross={k:balance(rows,lambda r:(r[k]-r["ActualGross"])**2) for k in
            ("OriginalAdaptiveGross","PooledNormalizedGross","DirectEurGross","ResidualCorrectedGross")}
        net={k:balance(rows,lambda r:(r[k]-r["ActualNet"])**2) for k in ("PooledNormalizedNet","DirectEurNet")}
        gross["Zero"]=balance(rows,lambda r:r["ActualGross"]**2)
        net["Zero"]=balance(rows,lambda r:r["ActualNet"]**2)
        brier={k:balance(rows,lambda r:(r[k]-D(r["ActualGross"]>0))**2) for k in
            ("OriginalAdaptiveProbability","PooledEmpiricalPositive")}
        brier["Neutral"]=D(".25")
        bias={k:balance(rows,lambda r:r[k]-r["ActualGross"]) for k in
            ("OriginalAdaptiveGross","PooledNormalizedGross","DirectEurGross","ResidualCorrectedGross")}
        return dict(Rows=len(rows),OriginDays=len({r["OriginAt"]//DAY for r in rows}),
                    GrossMse=gross,NetMse=net,GrossBrier=brier,GrossBias=bias,
                    ActualMeanNet=balance(rows,lambda r:r["ActualNet"]))
    write(out/"matched-forecasts.json",scored)
    write(out/"summary.json",dict(Study="OWNER_CAUSAL_CYCLE_STRONG_BASELINES_1",
        AllSupported=metrics(scored),MatchedLocalSupport=metrics([r for r in scored if r["LocalSupported"]]),
        ResidualCorrectionSupported=metrics([r for r in scored if r["CorrectionSupported"]]),
        DataExposed=True,SelectedReferencePolicyOutcomesOnly=True,ActualFillRiskUsed=True,
        AdmissionTransferCertified=False,NewPortfolioExecuted=False,OriginalStrategiesReplayed=0,
        NetAdvantageDemonstrated=False,Orders=0,CloudActivated=False))

def check():
    pending={}
    row=dict(Id="p",Symbol="X",Units=D(1),At=1,Kind="REQUEST_OPEN",Pending=1)
    update_pending(pending,row)
    update_pending(pending,dict(row,Kind="OPEN_FILL",At=2,Pending=0))
    update_pending(pending,dict(row,Kind="MODEL_NATIVE_STOP_TRIGGER",At=3))
    update_pending(pending,dict(row,Kind="CLOSE_FILL",At=4,Pending=0))
    need(not pending,"PENDING_FIXTURE")
    try:
        update_pending(pending,dict(row,Kind="CLOSE_FILL",Pending=0))
    except ValueError:pass
    else:raise ValueError("INVALID_PENDING_FIXTURE_ACCEPTED")
    q=dict(BookDomain="D",Side=1,Horizon=1,OriginAt=40*DAY,OpenedAt=40*DAY+1,InitialRiskEur=D(2))
    rows=[dict(q,Id=str(i),Symbol="S",OriginAt=i*DAY,AvailableAt=i*DAY+2,
               MonetaryComplete=True,CurrentPolicy=False,PolicySource="P",GrossEur=D(1),NetEur=D("-0.5"))
          for i in range(1,31)]
    f=forecast(rows,q,[])
    future=dict(rows[0],Id="future",Symbol="OTHER",AvailableAt=q["OpenedAt"],GrossEur=D(999))
    need(f is not None and f==forecast(rows+[future],q,[]) and f["PooledEmpiricalPositive"]==1,
         "FUTURE_SOURCE_FIXTURE")
    need(forecast(rows[:3],q,[]) is None,"SUPPORT_FIXTURE")
    need(balance([dict(OriginAt=DAY,v=D(1)),dict(OriginAt=DAY,v=D(3)),
                  dict(OriginAt=2*DAY,v=D(6))],lambda r:r["v"])==4,"DAY_ORIGIN_WEIGHT_FIXTURE")

if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("mode",choices=("check","risk","predict"))
    p.add_argument("paths",nargs="*",type=Path)
    a=p.parse_args()
    with localcontext() as ctx:
        ctx.prec=55
        check()
        if a.mode=="risk":risk(*a.paths)
        if a.mode=="predict":predict(*a.paths)
