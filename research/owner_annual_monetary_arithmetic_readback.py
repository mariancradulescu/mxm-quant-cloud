"""Restore conserved annual money facts, without replaying prices or decisions."""
import argparse,datetime,gzip,hashlib,json,os,subprocess
from decimal import Decimal,localcontext
from pathlib import Path
from . import decimal96_monetary as d96
from . import custody
from .decode import need
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .verified_research_cache import sha
REG=Path("ops/annual-monetary-arithmetic-readback-20261212.json")
OUT=Path("evidence/annual-monetary-arithmetic-readback")
BOOKS=("ENTRY_AND_PROTECTION","ECONOMIC_MANAGEMENT")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_ANNUAL_MONETARY_ARITHMETIC_READBACK_1" and p["Run"]==48939897628 and
        p["SourceCommit"]=="b4f654944f6d03e36ebcfd75db121a575cd107bf" and p["NumericContract"]==d96.VERSION and
        p["OriginalStrategiesReplayed"]==p["OriginalTicksDecoded"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        not p["HistoricalBrokerAuthorityCertified"],"ANNUAL_MONEY_READBACK_SCOPE")
    return p
def gitbytes(commit,path):return subprocess.check_output(["git","show",commit+":"+path])
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",p["SourceCommit"]],check=True)
    root="evidence/annual-conditional-monetary-prefix/"
    sums=gitbytes(p["SourceCommit"],root+"DURABLE_SHA256SUMS").decode().splitlines();members={}
    for line in sums:
        digest,name=line.split("  ",1);name=name.removeprefix("./")
        need(not Path(name).is_absolute() and ".." not in Path(name).parts and name not in members,"ANNUAL_MONEY_READBACK_PATH")
        data=gitbytes(p["SourceCommit"],root+name)
        need(hashlib.sha256(data).hexdigest()==digest,"ANNUAL_MONEY_READBACK_GIT_MEMBER_SHA")
        path=work/name;path.parent.mkdir(parents=True,exist_ok=True);path.write_bytes(data);members[name]=digest
    receipt=read(work/"protected-cipher/receipt.json")
    need(receipt["RunId"]==str(p["Run"]) and receipt["Complete"] and len(receipt["Files"])==9,"ANNUAL_MONEY_DURABLE_COMPLETE_LEDGER")
    private=work/"restored";private.mkdir(mode=0o700)
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    for f in receipt["Files"]:
        cipher=work/"protected-cipher"/f["File"];need(sha(cipher)==f["CipherSha256"],"ANNUAL_MONEY_CIPHER")
        raw=custody.unseal_new(cipher.read_bytes(),key,str(p["Run"]))
        need(hashlib.sha256(raw).hexdigest()==f["PlainSha256"],"ANNUAL_MONEY_COMPRESSED_PLAIN")
        clear=gzip.decompress(raw);target=private/f["SourceFile"]
        need(Path(f["SourceFile"]).name==f["SourceFile"],"ANNUAL_MONEY_PRIVATE_SAFE_PATH")
        target.write_bytes(clear);need(sha(target)==f["SourceSha256"],"ANNUAL_MONEY_ORIGINAL_LEDGER_BYTES")
    write(work/"restore-binding.json",dict(SourceCommit=p["SourceCommit"],Run=p["Run"],Files=members,
        RestoredFiles={f.name:sha(f) for f in private.iterdir()},OriginalActionsArchivesUsed=False,ExactCipherAndPlainVerified=True))
    write(OUT/"durable-restoration.json",read(work/"restore-binding.json"))
def max_delta(a,b):
    with localcontext() as c:c.prec=100;return abs(a-b)
def public_book(work,name):
    money=read(work/(name+"-money.json"));summary=read(work/(name+"-summary.json"));cash=Decimal(300);peak=Decimal(300);dd=Decimal(0)
    bad=[];legacy_mismatch=0;greatest_legacy=Decimal(0);unknown=0
    for i,r in enumerate(money):
        need(r["CashBefore"]==cash,"ANNUAL_MONEY_CASH_BEFORE")
        cash=d96.add(cash,r["CashDelta"])
        need(cash==r["CashAfter"],"ANNUAL_MONEY_CASH_DELTA")
        if r["Equity"] is None:unknown+=1;continue
        need(all(x["FloatingLiquidationEur"] is not None for x in r["HeldOperands"]),"ANNUAL_MONEY_KNOWN_EQUITY_OPERANDS")
        reconstructed=d96.add(cash,d96.total(x["FloatingLiquidationEur"] for x in r["HeldOperands"]))
        if reconstructed!=r["Equity"]:bad.append(dict(Row=i,At=r["At"],Reported=r["Equity"],Recalculated=reconstructed,Delta=max_delta(reconstructed,r["Equity"])))
        with localcontext() as c:
            c.prec=28;legacy=cash+sum(x["FloatingLiquidationEur"] for x in r["HeldOperands"])
        if legacy!=r["Equity"]:legacy_mismatch+=1;greatest_legacy=max(greatest_legacy,max_delta(legacy,r["Equity"]))
        if r["Kind"] in ("MARK","OPEN_FILL","CLOSE_FILL","FINANCING","CLOSED_FUNDING_SETTLEMENT"):
            peak=max(peak,r["Equity"]);dd=max(dd,d96.sub(1,d96.div(r["Equity"],peak)))
        need(r["Peak"]==peak and r["SampledDrawdown"]==dd,"ANNUAL_MONEY_RECORDED_SAMPLING_CONTRACT")
    result=dict(Book=name,Rows=len(money),CashEur=cash,PeakEur=peak,SampledDrawdown=dd,UnknownEquityRows=unknown,
        Decimal96EquityMismatches=len(bad),FirstDecimal96Mismatches=bad[:12],LegacyContext28Mismatches=legacy_mismatch,
        MaximumLegacyContext28DifferenceEur=greatest_legacy,NumericContract=d96.VERSION)
    write(OUT/(name+"-numeric-diagnostic.json"),result)
    need(not bad and cash==summary["CashEur"] and peak==summary["ObservedPeakEur"] and dd==summary["MaximumSampledDrawdown"],
        "ANNUAL_MONEY_EXACT_DECIMAL96_PUBLIC_RECALCULATION")
    # All public close fragments are genuine distinct modeled settlements.
    closed=read(work/(name+"-closed.json"));weeks={}
    original=read(work/"registration.json");start=original["From"];end=original["Until"]
    first=datetime.datetime.fromtimestamp(start/1000,datetime.timezone.utc)
    for day in range(start,end,86400000):
        dt=datetime.datetime.fromtimestamp(day/1000,datetime.timezone.utc)
        if dt.weekday()==0 and day+7*86400000<=end:weeks[day]=0
    for row in closed:
        if not row["CompletesRoundTrip"]:continue
        dt=datetime.datetime.fromtimestamp(row["ClosedAt"]/1000,datetime.timezone.utc)
        monday=int((dt-datetime.timedelta(days=dt.weekday())).replace(hour=0,minute=0,second=0,microsecond=0).timestamp()*1000)
        if monday in weeks:weeks[monday]+=1
    write(OUT/(name+"-weeks.json"),[dict(From=k,Until=k+7*86400000,CompleteEpisodes=v) for k,v in sorted(weeks.items())])
    result.update(ClosedFragments=len(closed),CompleteEpisodes=sum(x["CompletesRoundTrip"] for x in closed),
        PartialFragments=sum(not x["CompletesRoundTrip"] for x in closed),ClosedNetEur=d96.total(x["NetEur"] for x in closed),
        FinancingEur=d96.total(x["FinancingEur"] for x in closed),ByInstrument=[
            dict(Symbol=s,NetEur=d96.total(x["NetEur"] for x in closed if x["Symbol"]==s),Episodes=sum(x["CompletesRoundTrip"] for x in closed if x["Symbol"]==s))
            for s in sorted({x["Symbol"] for x in closed})])
    need(result["CompleteEpisodes"]==summary["CompleteRoundTrips"] and result["ClosedNetEur"]==summary["ClosedNetEur"],"ANNUAL_MONEY_CLOSED_RECALCULATION")
    return result
def protected_book(work,name):
    events=read(work/"restored"/(name+"-events.json"));public=read(work/(name+"-money.json"))
    need(len(events)==len(public),"ANNUAL_MONEY_EVENT_PROJECTION_ROWS")
    positions={};quotes={};cash=Decimal(300);counts={};mismatches=[]
    def fee(q,units,side):
        rate=q.get("SellFeePerUnit") if side<0 and q.get("SellFeePerUnit") is not None else q["ExitFeePerUnit"]
        return max(d96.mul(rate,units),q["ExitFeeFloor"])
    def converted(q,v):return d96.mul(v,q["EurCredit"] if v>=0 else q["EurDebit"])
    for i,(e,r) in enumerate(zip(events,public)):
        for symbol in e.get("UnavailableQuoteSymbols") or []:quotes.pop(symbol,None)
        for q in e["Quotes"]:quotes[q["Symbol"]]=q
        kind=e["Kind"];counts[kind]=counts.get(kind,0)+1;pid=e["PositionId"]
        if kind=="OPEN_FILL":
            q=quotes[e["Symbol"]];need(e["ExecutionPrice"]==(q["Ask"] if e["Side"]>0 else q["Bid"]) and
                e["FeeEur"]==fee(q,e["Units"],e["Side"]),"ANNUAL_MONEY_PROTECTED_OPEN_PRICE_AND_FEE")
            positions[pid]=dict(Symbol=e["Symbol"],Side=e["Side"],Units=e["Units"],Entry=e["ExecutionPrice"])
            cash=d96.sub(cash,e["FeeEur"])
        elif kind=="CLOSE_FILL":
            pos=positions[pid];q=quotes[pos["Symbol"]]
            need(e["ExecutionPrice"]==(q["Bid"] if pos["Side"]>0 else q["Ask"]) and
                e["FeeEur"]==fee(q,e["Units"],-pos["Side"]),"ANNUAL_MONEY_PROTECTED_CLOSE_PRICE_AND_FEE")
            movement=d96.mul(d96.mul(pos["Side"],e["Units"]),d96.sub(e["ExecutionPrice"],pos["Entry"]))
            cash=d96.sub(d96.add(cash,converted(q,movement)),e["FeeEur"])
            if e["Units"]==pos["Units"]:positions.pop(pid)
            else:pos["Units"]=d96.sub(pos["Units"],e["Units"])
        elif kind=="FINANCING":cash=d96.add(cash,e["SignedFinancingEur"])
        else:need(kind in ("MARK","REQUEST_OPEN","REQUEST_CLOSE","MODEL_OPEN_INTENT_EXPIRED"),"ANNUAL_MONEY_EVENT_ALLOWLIST")
        need(cash==r["CashAfter"],"ANNUAL_MONEY_PROTECTED_CASH_RECONCILIATION")
        if r["Equity"] is not None:
            floating=[]
            for pos in positions.values():
                q=quotes[pos["Symbol"]]
                movement=d96.mul(d96.mul(pos["Side"],pos["Units"]),d96.sub(q["Bid"] if pos["Side"]>0 else q["Ask"],pos["Entry"]))
                floating.append(d96.sub(converted(q,movement),fee(q,pos["Units"],-pos["Side"])))
            need(d96.add(cash,d96.total(floating))==r["Equity"],"ANNUAL_MONEY_PROTECTED_EQUITY_RECONCILIATION")
    return dict(Book=name,Events=len(events),ByKind=counts,RawQuoteOperandsReconciledWithinProtectedLedger=True,
        OriginalBrokerTicksRecertified=False,HistoricalTariffsCertified=False,FinalCashEur=cash)
def evaluate(work):
    p=check();need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"ANNUAL_MONEY_READBACK_CREDENTIAL_FREE")
    binding=read(work/"restore-binding.json")
    need(all(sha(work/n)==digest for n,digest in binding["Files"].items()) and
        all(sha(work/"restored"/n)==digest for n,digest in binding["RestoredFiles"].items()),"ANNUAL_MONEY_READBACK_INPUTS")
    results=[];protected=[]
    for name in BOOKS:
        results.append(public_book(work,name));protected.append(protected_book(work,name))
    with localcontext() as c:
        c.prec=100;delta=results[1]["ClosedNetEur"]-results[0]["ClosedNetEur"]
    write(OUT/"summary.json",dict(Study=p["Study"],SourceRun=p["Run"],Books=results,ProtectedReconciliation=protected,
        ManagementDeltaClosedNetEur=delta,StrategiesReplayed=0,TicksDecoded=0,ExactDecimal96Recalculation=True,
        IndependentAuditorConfirmation=False,HistoricalBrokerAuthorityCertified=False,ContinuousDrawdownCertified=False,
        AnnualQualification=False,SourceBrokerRequests=0,Orders=0,CloudActivated=False))
def literal(vectors=None):
    from fractions import Fraction
    x=Decimal("283.17501955273773073463275314")
    need(d96.add(x,Decimal(0))==x and d96.decimal96(Fraction(1,3))==Decimal("0.3333333333333333333333333333") and
        d96.add(Decimal(d96.MAX_COEFFICIENT),0)==Decimal(d96.MAX_COEFFICIENT),"DECIMAL96_BOUNDARY_LITERAL")
    need(d96.decimal96(Fraction(5,2*10**28))==Decimal("0.0000000000000000000000000002") and
        d96.decimal96(Fraction(7,2*10**28))==Decimal("0.0000000000000000000000000004"),"DECIMAL96_BANKERS_ROUNDING")
    if vectors is not None:
        data=read(vectors);need(data["Runtime"].startswith("10."),"DECIMAL96_VECTOR_RUNTIME")
        for i,v in enumerate(data["Vectors"]):
            operation={"ADD":d96.add,"SUB":d96.sub,"MUL":d96.mul,"DIV":d96.div}[v["Kind"]]
            error=None;answer=None
            try:answer=operation(Decimal(v["A"]),Decimal(v["B"]))
            except (OverflowError,ZeroDivisionError) as e:error=type(e).__name__
            need(error==v["Error"] and (error is not None or answer==Decimal(v["Value"])),"DECIMAL96_NATIVE_VECTOR_"+str(i))
        print("DECIMAL96_NATIVE_VECTORS",len(data["Vectors"]),flush=True)
    print("DECIMAL96_EXACT_SCALE96_BOUNDARY_AND_TIE_LITERAL_PASS")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","literal","prepare","evaluate"]);a.add_argument("--work",type=Path);a.add_argument("--vectors",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="literal":literal(v.vectors)
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
