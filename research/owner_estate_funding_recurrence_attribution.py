"""Economic attribution on two immutable exposed-development common-book estates.
No replay, fitting, policy selection, broker requests or additive capital.
Separate known monetary loss, activity, and recorded funding/equity evidence.
"""
import argparse
from collections import Counter, defaultdict
from datetime import datetime, timezone
from decimal import Decimal as D, localcontext
from pathlib import Path
from .decode import need
from .bounded_exact_json import write
from .owner_observer_union_estate_recurrence import bound, ESTATE, EARLIER
from .owner_rotating_observer_frozen_recovery import download

DAY=86400000
def amount(rows,key):
    vals=[r.get(key) for r in rows]
    with localcontext() as ctx:
        ctx.prec=100
        return sum((D(x) for x in vals),D(0)) if all(x is not None for x in vals) else None

def matched(rows):
    known=[r for r in rows if r.get('NetEur') is not None and r.get('GrossEur') is not None]
    gross=amount(known,'GrossEur')
    net=amount(known,'NetEur')
    n=len(known)
    return dict(Rounds=len(rows),KnownNetRounds=n,UnknownNetRounds=len(rows)-n,
        AllGrossEur=amount(rows,'GrossEur'),AllNetEur=amount(rows,'NetEur'),
        MatchedGrossEur=gross if n else None,MatchedNetEur=net if n else None,
        MatchedGrossMinusNetEur=gross-net if n else None,
        MatchedGrossPerRoundEur=gross/n if n else None,MatchedNetPerRoundEur=net/n if n else None,
        PositiveGrossRounds=sum(r['GrossEur']>0 for r in known),
        PositiveNetRounds=sum(r['NetEur']>0 for r in known),
        MatchedExplicitExecutionCostsEur=amount(known,'ExplicitExecutionCostsEur') if n else None,
        MatchedReconciledFinancingEur=amount(known,'ReconciledFinancingEur') if n else None)

def day(t):return datetime.fromtimestamp((t//DAY)*86400,tz=timezone.utc).date().isoformat()
def phase(t,p):
    return 'PRE_SELECTION' if t<p['SelectionFrom'] else 'SELECTION' if t<p['EvaluationFrom'] else 'LATER_DEVELOPMENT'

def book_report(b,p):
    r=b['Result'];w=r['Weeks'];details=b.get('Details') or {}
    active=[x for x in w if x['Rounds']>0]
    first_zero=None
    for i,x in enumerate(w):
        if i and w[i-1]['Rounds']>0 and x['Rounds']==0:first_zero=x['Week'];break
    largest=max((x['Rounds'] for x in w),default=0)
    total=sum(x['Rounds'] for x in w)
    decisions=r.get('NativeDecisions')
    out=dict(Id=b['Id'],Original=dict(Closed=r['Closed'],GrossEur=r['ClosedGrossEur'],
        ClosedNetEur=r['ClosedNetEur'],TerminalNetEur=r['AllTerminalNetEur'],
        Hard21=r['Hard21AllFullRegisteredWeeks'],UnknownFundingWindows=r['UnknownFundingWindows'],
        UnknownEquityClocks=r['UnknownEquityClocks'],SampledDrawdown=r['SampledDrawdown']),
        RegisteredWeeks=len(w),ActiveWeeks=len(active),ZeroRoundWeeks=len(w)-len(active),
        FirstZeroWeekAfterActivity=first_zero,RegisteredRounds=total,
        LargestWeekShare=D(largest)/total if total else None,
        ActivePositiveGrossWeeks=sum(x['GrossEur'] is not None and x['GrossEur']>0 for x in active),
        ActivePositiveNetWeeks=sum(x['NetEur'] is not None and x['NetEur']>0 for x in active),
        ActiveUnknownNetWeeks=sum(x['NetEur'] is None for x in active),
        Weeks=w,NativeDecisionCounts=decisions,ByMarketFamily=r['ByMarketFamily'])
    required=('Episodes','EquityPath','Admissions','OutstandingFunding')
    if not all(k in details for k in required):
        out.update(DetailStatus='MISSING_OR_COMPACT_ORIGINAL_DETAIL',MissingDetails=[k for k in required if k not in details])
        return out
    episodes=details['Episodes'];eq=details['EquityPath'];ad=details['Admissions'];fund=details['OutstandingFunding']
    need(len(episodes)==r['Closed'] and len({e['PositionId'] for e in episodes})==len(episodes),'ATTRIBUTION_EPISODE_IDENTITY')
    # Retain exact original totals and independently computed detail totals. Native
    # decimal aggregation can differ in the last digits; do not silently round or
    # assert a cause. Any mismatch remains an explicit unresolved comparison.
    def delta(a,b):
        if a is None or b is None:return None
        with localcontext() as ctx:
            ctx.prec=100
            return D(a)-D(b)
    gross=amount(episodes,'GrossEur');net=amount(episodes,'NetEur')
    parity=dict(DetailGrossEur=gross,DetailNetEur=net,
        GrossExact=gross==r['ClosedGrossEur'],NetExact=net==r['ClosedNetEur'],
        GrossDeltaEur=delta(gross,r['ClosedGrossEur']),NetDeltaEur=delta(net,r['ClosedNetEur']),
        DetailFundingWindows=len(fund),FundingCountExact=len(fund)==r['UnknownFundingWindows'])
    group=defaultdict(list)
    for e in episodes:
        group[(e['Family'],'ALL')].append(e)
        group[(e['Family'],phase(e['OpenAt'],p))].append(e)
    groups=[dict(Family=k[0],EntryFillClockPhase=k[1],**matched(v)) for k,v in sorted(group.items())]
    days=defaultdict(Counter)
    first_unknown=first_unbounded=last_fill=None
    for e in eq:
        t=e['At'];x=days[day(t)];x['EquityClocks']+=1
        if e['EquityEur'] is None:
            x['UnknownEquityClocks']+=1
            first_unknown=t if first_unknown is None else min(t,first_unknown)
        n=e.get('FundingWindowsWithoutCeiling')
        if n is not None and n>0:
            x['UnboundedFundingClocks']+=1
            first_unbounded=t if first_unbounded is None else min(t,first_unbounded)
    for a in ad:
        days[day(a['DecisionAt'])]['Requests']+=1
        if a['FillAt'] is not None:
            days[day(a['FillAt'])]['Fills']+=1
            last_fill=a['FillAt'] if last_fill is None else max(last_fill,a['FillAt'])
    for e in episodes:days[day(e['CloseAt'])]['ClosedRounds']+=1
    parity['DetailUnknownEquityClocks']=sum(x['UnknownEquityClocks'] for x in days.values())
    parity['EquityCountExact']=parity['DetailUnknownEquityClocks']==r['UnknownEquityClocks']
    parity['AllExact']=all(parity[k] for k in ('GrossExact','NetExact','FundingCountExact','EquityCountExact'))
    witnesses=[]
    for f in fund:
        witnesses.append(dict(Symbol=f['Symbol'],Side=f['Side'],FromExclusive=f['FromExclusive'],ClosedAt=f['ClosedAt'],
            Through=f['Through'],QuoteAsset=f.get('QuoteAsset'),ContractRateAvailable=f.get('ContractRateAvailable'),
            AdditionalDebitCeilingEur=f.get('AdditionalDebitCeilingEur'),ChargeEvidence=f['ChargeEvidence']))
    out.update(DetailStatus='BOUND_ORIGINAL_DETAIL',OriginalDetailComparison=parity,AllEpisodes=matched(episodes),Families=groups,
        FundingWitnesses=witnesses,FirstUnknownEquityAt=first_unknown,FirstUnboundedFundingAt=first_unbounded,
        LastFillAt=last_fill,DailyRecordedActivity=[dict(Day=k,**v) for k,v in sorted(days.items())],
        TemporalAssociationOnly=True,Activity=details.get('Activity'))
    return out

def study(path,pin,member,name):
    books=[]
    for s in range(3):
        data,p=bound(path,pin,member.format(s),name,s)
        for b in data['CommonBooks']:
            if not b['Id'].startswith('CASH'):
                books.append(dict(Scenario=s,SourceSha256=data['SourceSha256'],ProtocolSha256=data['ProtocolSha256'],
                    **book_report(b,p)))
    return dict(Study=name,OriginalArchiveSha256=pin[2],Books=books)

def check():
    rows=[dict(GrossEur=D(5),NetEur=D(2),ExplicitExecutionCostsEur=D(3),ReconciledFinancingEur=0),
          dict(GrossEur=D(9),NetEur=None)]
    m=matched(rows)
    assert m['AllGrossEur']==14 and m['AllNetEur'] is None and m['MatchedGrossMinusNetEur']==3
    assert m['KnownNetRounds']==1 and m['UnknownNetRounds']==1 and m['MatchedNetPerRoundEur']==2
    assert matched([])['MatchedNetPerRoundEur'] is None
    assert amount([{'x':D('100.00000000000000000000000001')},{'x':D('0.00000000000000000000000001')}],'x')==D('100.00000000000000000000000002')
    assert phase(3,dict(SelectionFrom=2,EvaluationFrom=3))=='LATER_DEVELOPMENT'

def evaluate(root):
    root.mkdir(parents=True,exist_ok=False)
    estate=root/'estate.zip';earlier=root/'earlier.zip'
    download(estate,ESTATE);download(earlier,EARLIER)
    a=study(estate,ESTATE,'S{}-result.json','MONETARY_FULL_ESTATE_COMPETITION_1')
    b=study(earlier,EARLIER,'S{}.json','MONETARY_EARLIER_LIFECYCLE_ESTIMATION_1')
    need(len(a['Books'])==12 and len(b['Books'])==27,'ATTRIBUTION_STUDY_INVENTORY')
    write(root/'summary.json',dict(Study='OWNER_ESTATE_FUNDING_RECURRENCE_ATTRIBUTION_1',
        Exposure='PROJECT_EXPOSED_CONDITIONAL_DEVELOPMENT',Studies=[a,b],
        Note='Same recorded episodes; matched known subset is not total NET. Daily association is not a causal counterfactual. No summing capital or selecting mechanisms retrospectively.',
        OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False,Promotion=False))

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--root',type=Path)
    v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.root)
