"""Frozen observational attribution, not counterfactual portfolio replay."""
import argparse
import bisect
import hashlib
import itertools
import json
from collections import defaultdict, Counter
from decimal import Decimal as D, localcontext
from pathlib import Path
from zipfile import ZipFile
from owner_economic_complementarity import PINS, SOURCE, require, prepare, total


def history(book):
    eps, admissions=prepare(book)
    episodes=list(eps.values())
    marks=book['Details']['EquityPath']
    times=[m['At'] for m in marks]
    require(times==sorted(times),'NONCHRONOLOGICAL_EQUITY')
    by_clock=defaultdict(list)
    for a in admissions:by_clock[(a['Symbol'],a['Side'],a['DecisionAt'])].append(a)
    return eps,episodes,marks,times,by_clock


def state_at(hist,clock,symbol,side):
    _,episodes,marks,times,admissions=hist
    # Strictly earlier sampled equity, never a postdecision snapshot. It is not
    # necessarily the exact state at decision. A completed episode witnesses
    # held occupancy only strictly between its recorded fill and close.
    i=bisect.bisect_left(times,clock)-1
    prior=marks[i] if i>=0 else None
    active=[e for e in episodes if e['OpenAt']<clock<e['CloseAt']]
    same=[e for e in active if e['Symbol']==symbol]
    intents=admissions.get((symbol,side,clock),[])
    status='SAME_SYMBOL_HELD' if same else 'OTHER_SYMBOL_HELD' if active else 'NO_WITNESSED_CLOSED_EPISODE_HELD'
    if any(e['Side']==-side for e in same):status='SAME_SYMBOL_OPPOSITE_HELD'
    return dict(Occupancy=status,WitnessedHeld=len(active),SameSymbolHeld=len(same),
        SameClockIntent=bool(intents),SameClockFill=any(a['FillAt'] is not None for a in intents),
        PriorMarkAgeMs=clock-prior['At'] if prior is not None else None,
        PriorEquityEur=prior['EquityEur'] if prior is not None else None,
        PriorUsedMarginEur=prior['UsedMarginEur'] if prior is not None else None,
        PriorPendingMarginEur=prior['PendingMarginEur'] if prior is not None else None,
        PriorHeld=prior['Held'] if prior is not None else None,PriorPending=prior['Pending'] if prior is not None else None)


def unmatched(own,other):
    e1=own[0];e2=other[0]; groups=defaultdict(list)
    clocks2={(k[0],k[1],k[2]) for k in e2}
    for key in sorted(set(e1)-set(e2)):
        symbol,side,clock,*_=key;e=e1[key]
        a=state_at(own,clock,symbol,side);b=state_at(other,clock,symbol,side)
        different=(symbol,side,clock) not in clocks2
        groups[(different,b['Occupancy'],b['SameClockIntent'],b['SameClockFill'])].append((e,a,b))
    out=[]
    for (distinct,occupancy,intent,fill),rows in sorted(groups.items()):
        eps=[e for e,_,_ in rows];dif=[];ages=[];pend=[];stale=0
        for _,a,b in rows:
            if a['PriorMarkAgeMs'] is not None and b['PriorMarkAgeMs'] is not None:
                ages.append(max(a['PriorMarkAgeMs'],b['PriorMarkAgeMs']))
                if max(a['PriorMarkAgeMs'],b['PriorMarkAgeMs'])>300_000:stale+=1
                else:
                    if a['PriorEquityEur'] is not None and b['PriorEquityEur'] is not None:
                        dif.append(a['PriorEquityEur']-b['PriorEquityEur'])
                    if a['PriorPending'] is not None and b['PriorPending'] is not None:
                        pend.append(a['PriorPending']-b['PriorPending'])
        out.append(dict(DistinctDecision=distinct,OtherOccupancy=occupancy,OtherSameClockIntent=intent,OtherSameClockFill=fill,
            Count=len(rows),NetEur=total(eps,'NetEur'),GrossEur=total(eps,'GrossEur'),CostsEur=total(eps,'ExplicitExecutionCostsEur'),
            ExitReasons=dict(Counter(e['ExitReason'] for e in eps)),PriorMarksWithinFiveMinutes=len(rows)-stale-sum(a['PriorMarkAgeMs'] is None or b['PriorMarkAgeMs'] is None for _,a,b in rows),
            PriorMarkMaxAgeMs=max(ages) if ages else None,PairedKnownRecentEquityDifferences=len(dif),
            MeanOwnMinusOtherPriorEquityEur=sum(dif,D(0))/len(dif) if dif else None,
            PairedRecentPendingDifferences=len(pend),MeanOwnMinusOtherPriorPendingCount=D(sum(pend))/len(pend) if pend else None))
    return out


def evaluate(root):
    by_s=defaultdict(dict);sources=[]
    for name,(aid,digest,s) in PINS.items():
        path=root/name;require(hashlib.sha256(path.read_bytes()).hexdigest()==digest,'ARCHIVE_SHA256')
        with ZipFile(path) as z:d=json.loads(z.read('result.json'),parse_float=D)
        require(d['SourceSha256']==SOURCE and d['Stress']==D(s)/2 and d['Orders']==0 and not d['CloudActivated'] and not d['IndependentConfirmationCertified'],'SOURCE_SCOPE')
        sources.append(dict(ArtifactId=aid,Sha256=digest,Scenario=s))
        for b in d['CommonBooks']:
            if not b['Id'].startswith('CASH'):
                require(b['Id'] not in by_s[s],'DUPLICATE_BOOK');by_s[s][b['Id']]=b
    output=[]
    for s,books in sorted(by_s.items()):
        require(len(books)==8,'EIGHT_BOOKS')
        hist={k:history(b) for k,b in books.items()}
        contrasts=[]
        for a,b in itertools.combinations(sorted(books),2):
            ab=unmatched(hist[a],hist[b]);ba=unmatched(hist[b],hist[a]);common=set(hist[a][0])&set(hist[b][0])
            require(sum(r['Count'] for r in ab)+len(common)==len(hist[a][0]) and sum(r['Count'] for r in ba)+len(common)==len(hist[b][0]),'PARTITION')
            contrasts.append(dict(A=a,B=b,ExactMatched=len(common),OnlyA=ab,OnlyB=ba))
        output.append(dict(Scenario=s,Contrasts=contrasts))
    return dict(Study='OWNER_FROZEN_CAPITAL_PATH_ATTRIBUTION_1',SourceSha256=SOURCE,Archives=sources,Scenarios=output,
        Interpretation='Retrospective occupancy of ultimately closed episodes and prior sampled equity only. No pending lifetime inferred, no gate causality, no pooled book, no counterfactual fills. Five minutes is a descriptive recency stratum, not an admission rule.',
        NewBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False)


if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('archives',type=Path);p.add_argument('output',type=Path);a=p.parse_args()
    with localcontext() as c:
        c.prec=80;a.output.write_text(json.dumps(evaluate(a.archives),default=str,indent=2)+'\n')
