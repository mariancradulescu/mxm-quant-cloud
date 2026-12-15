"""Read original fill margin operands, preserving request identity and exact pending-clock overlap.
This is not a replay, a new policy, or reconstruction of unknown request-time EUR margin.
"""
import argparse,collections,os
from decimal import Decimal as D, localcontext
from pathlib import Path
from . import owner_annual_pending_revalidation as prior
from . import owner_annual_inactivity_readback as original
from . import owner_annual_complete_monetary_readback as accepted
from . import owner_annual_terminal_report_recovery as terminal
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
REG=Path("ops/annual-pending-margin-operands-20261215.json")
OUT=Path("evidence/annual-pending-margin-operands")
STUDY="OWNER_ANNUAL_PENDING_MARGIN_OPERANDS_1"
def check():
    p=read(REG);a,t=prior.check()
    need(p["Study"]==STUDY and p["OriginalRun"]==a["OriginalRun"] and p["SourceCommit"]==a["SourceCommit"] and
        p["RequestReadbackRun"]==49534585558 and p["RequestReadbackCommit"]=="a3847054849336fc532ea8de00811be421f2e81d" and
        p["RequestReadbackSHA256"]=="94c7349f66ebc8964f34516f063237bf285bea33e9212fbf0dc5a583bd2c8278" and
        [p[k] for k in ("AdmissionRows","Requests","Fills","Expired","MarginRefused")]==[17726,259,205,54,47] and
        p["Orders"]==p["OriginalPoliciesReplayed"]==p["ReplayTicksConsumed"]==p["NewBrokerRequests"]==0 and
        not p["CloudActivated"],"PENDING_MARGIN_REGISTRATION")
    return p,t
def prepare(work):
    p,t=check();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    members=accepted.restore_git(p["SourceCommit"],terminal.ROOT,work/"admissions","DURABLE_SHA256SUMS",
        required_prefixes=[original.BOOK+"-admissions-"])
    need(sha(work/"admissions"/(original.BOOK+"-admissions-index.json"))==t["OriginalAdmissionIndexSha256"],"PENDING_MARGIN_ORIGINAL_ADMISSION_INDEX")
    files=accepted.restore_git(p["RequestReadbackCommit"],"evidence/annual-pending-revalidation/",work/"requests","DURABLE_SHA256SUMS",
        required_prefixes=["requests.json","summary.json","binding.json","registration.json"])
    need(files["requests.json"]==p["RequestReadbackSHA256"],"PENDING_MARGIN_REQUEST_EXACT")
    write(work/"binding.json",dict(RegistrationSha256=sha(REG),SourceCommit=p["SourceCommit"],AdmissionFiles=members,
        RequestCommit=p["RequestReadbackCommit"],RequestFiles=files,Orders=0,NewBrokerRequests=0))
def k(at,symbol,units):return at,symbol,units
def occupancy(rows):
    result={};events=collections.Counter()
    for x in rows:
        a,b=x["RequestedAt"],x["TerminalAt"];need(a<b and b-a==x["ElapsedMs"],"PENDING_MARGIN_INTERVAL")
        events[a]+=1;events[b]-=1
    clocks=sorted(events);active=union=multiple=peak=0
    for i,at in enumerate(clocks):
        active+=events[at];peak=max(peak,active)
        if i+1<len(clocks):
            dt=clocks[i+1]-at;union+=dt if active else 0;multiple+=dt if active>1 else 0
    need(active==0 and sum(x["ElapsedMs"] for x in rows)>=union,"PENDING_MARGIN_INTERVAL_CENSUS")
    return dict(UnionMs=union,MultiplePendingMs=multiple,PeakConcurrent=peak)
def evaluate(work):
    p,_=check();b=read(work/"binding.json")
    need(b["RegistrationSha256"]==sha(REG) and b["SourceCommit"]==p["SourceCommit"] and
        b["RequestCommit"]==p["RequestReadbackCommit"] and
        all(sha(work/"admissions"/n)==h for n,h in b["AdmissionFiles"].items()) and
        all(sha(work/"requests"/n)==h for n,h in b["RequestFiles"].items()) and
        not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN")),
        "PENDING_MARGIN_OFFLINE_BINDING")
    requests=read(work/"requests/requests.json")
    need(len(requests)==len({x["Id"] for x in requests})==p["Requests"] and
        sum(x["Terminal"]=="FILLED" for x in requests)==p["Fills"],"PENDING_MARGIN_REQUEST_ROSTER")
    term=collections.defaultdict(list);admit=collections.defaultdict(list)
    for x in original.shards(work/"admissions","admissions",p["AdmissionRows"]):
        if x["Decision"]=="ROBUST_FILL_OVERLAPPING_GATES":term[k(x["At"],x["Symbol"],x["Units"])].append(x)
        elif x["Decision"]=="JOINT_ACTUAL_LEGAL_VOLUME":
            admit[(x["At"],x["Symbol"],x["H"],x["Side"],x["Units"])].append(x)
    rows=[];stats=collections.defaultdict(collections.Counter)
    with localcontext() as ctx:
        ctx.prec=80
        for x in requests:
            key=k(x["TerminalAt"],x["Symbol"],x["Units"]);g=term[key]
            need(len(g)==1 and x["GateBinding"]=="UNIQUE_ORIGINAL_CLOCK_SYMBOL_UNITS" and
                g[0]["NewRiskEur"]==x["FillRiskEur"],"PENDING_MARGIN_GATE_BINDING")
            g=g[0];free=g["FreeMarginEur"];required=g["PendingRequiredMarginEur"]
            cap=None if free is None else free*D(".70")
            flag=g["MarginExceeded"]
            need(flag==("MarginExceeded" in x["OverlappingFlags"]) and
                flag==(cap is None or required>=cap),"PENDING_MARGIN_GATE_EXACT")
            other=[y for y in requests if y["Id"]!=x["Id"] and y["RequestedAt"]<x["TerminalAt"] and y["TerminalAt"]>x["RequestedAt"]]
            at_request=sum(y["RequestedAt"]<=x["RequestedAt"]<y["TerminalAt"] for y in other)
            at_terminal=sum(y["RequestedAt"]<x["TerminalAt"]<y["TerminalAt"] for y in other)
            c=stats[(x["Terminal"],"MARGIN" if flag else "OTHER")]
            c["Requests"]+=1;c["IntentMs"]+=x["ElapsedMs"];c["Overlaps"]+=bool(other);c["OtherAtRequest"]+=at_request>0;c["OtherAtTerminal"]+=at_terminal>0
            c["KnownFillHeadroom"]+=cap is not None
            if cap is not None:c["SumPositiveFillDeficitEur"]+=max(D(0),required-cap)
            matches=[a for a in admit[(x["RequestedAt"],x["Symbol"],x["H"],x["Side"],x["Units"])]
                if a["CompleteRiskEur"]==x["RequestRiskEur"] and a["LowerMeanEur"]==x["RequestLowerNetEur"] and a["LowerExpectedLog"]==x["RequestLowerLog"]]
            known={(a["EquityEur"],a["AvailableMarginEur"]) for a in matches}
            pair=next(iter(known)) if len(known)==1 else (None,None)
            rows.append(dict(Id=x["Id"],Symbol=x["Symbol"],Terminal=x["Terminal"],RequestedAt=x["RequestedAt"],TerminalAt=x["TerminalAt"],
                ElapsedMs=x["ElapsedMs"],OtherPendingAtRequestClock=at_request,OtherPendingAtTerminalClock=at_terminal,
                OriginalFillFreeMarginEur=free,OriginalFillAggregateRequiredMarginEur=required,OriginalFillCapEur=cap,
                OriginalFillHeadroomEur=None if cap is None else cap-required,OriginalMarginExceeded=flag,
                OriginalAdmissionMatchedRows=len(matches),OriginalAdmissionEquityEur=pair[0],OriginalAdmissionHeadroomEur=pair[1],
                OriginalAdmissionOtherPendingMarginEur=None,OriginalAdmissionFreeMarginEur=None,OwnIntentMarginEur=None,
                NewAdmissionWouldRejectOriginalRequest=None,CounterfactualNetEur=None))
        need(sum(x["OriginalMarginExceeded"] for x in rows)==p["MarginRefused"],"PENDING_MARGIN_ORIGINAL_REFUSALS")
        OUT.mkdir(parents=True,exist_ok=False);(OUT/"registration.json").write_bytes(REG.read_bytes())
        write(OUT/"binding.json",b);write(OUT/"operands.json",rows)
        write(OUT/"summary.json",dict(Study=STUDY,Requests=len(rows),Groups=[dict(Terminal=t,Class=c,Metrics=v) for (t,c),v in sorted(stats.items())],
            PendingClockOccupancy=occupancy(requests),OriginalAdmissionOperandsComplete=False,ActualMarginTimeCertified=False,
            CounterfactualEconomicImpactCertified=False,NoNewAdmissibleFillClaim=True,OriginalPoliciesReplayed=0,ReplayTicksConsumed=0,
            NewBrokerRequests=0,Orders=0,CloudActivated=False))
    print("PENDING_MARGIN_OPERAND_READBACK",len(rows),p["MarginRefused"],flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":
        check();need(occupancy([dict(RequestedAt=1,TerminalAt=4,ElapsedMs=3),dict(RequestedAt=2,TerminalAt=5,ElapsedMs=3)])==dict(UnionMs=4,MultiplePendingMs=2,PeakConcurrent=2),"PENDING_MARGIN_OCCUPANCY_FIXTURE")
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
