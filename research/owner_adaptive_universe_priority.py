"""Adaptive priority queues from verified, dated evidence. No trading or source requests.
All symbols remain present; ranks are allocation hypotheses, not qualification.
"""
import argparse,hashlib
from collections import Counter,defaultdict,deque
from decimal import Decimal
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .owner_earlier_lifecycle_digest_recovery import verified_download
REG=Path('research/adaptive_universe_priority_1.json')
FRAMES={'M1','M5','M15','M30','H1','H4','D1'}
def check():
    p=read(REG)
    need(p['Study']=='OWNER_ADAPTIVE_UNIVERSE_PRIORITY_1' and p['CapitalEur']==300
        and p['MaxMarginFraction']==Decimal('.7') and p['NoPermanentExclusions']
        and p['SourceBrokerRequests']==p['Orders']==0 and not p['CloudActivated'],'ADAPTIVE_REGISTRATION')
    return p
def tie(name):
    return hashlib.sha256(('MXM_ADAPTIVE_UNIVERSE_1|'+name).encode()).hexdigest()
def amount(row,key):
    return Decimal(row[key]).scaleb(-row['marginMoneyDigits']) if row.get(key) is not None and row.get('marginMoneyDigits') is not None else None
def optional_desc(x):
    return (x is None,-x if x is not None else Decimal(0))
def prioritize(roster,manifest,monetary,info,p):
    by=defaultdict(dict)
    for r in manifest:
        need(r['Timeframe'] not in by[r['Symbol']],'ADAPTIVE_HISTORY_UNIQUENESS')
        by[r['Symbol']][r['Timeframe']]=r['Rows']
    names={r['name'] for r in roster if r.get('name')}
    need(len(names)==len(roster),'ADAPTIVE_ROSTER_NAMES')
    # Supplemental aliases outside inventory stay in contextual output,
    # but do not become silently authorized account symbols.
    signals=defaultdict(list)
    for r in info['Results']:
        if r['Phase']=='SELECTION' and r.get('MeanDailyAfterIllustrativeHurdleAtr') is not None:
            signals[r['Symbol']].append(r)
    categories=Counter(r.get('category') for r in roster)
    covered=Counter(r.get('category') for r in roster if r['name'] in by)
    economic=set(monetary['Evidence']['EconomicMarkets'])
    rows=[]
    for r in roster:
        name=r['name'];series=by.get(name,{})
        estimates=signals[name]
        best=max(estimates,key=lambda x:(x['MeanDailyAfterIllustrativeHurdleAtr'],x['Days'],x['Method'],x['Timeframe'],x['HorizonBars'])) if estimates else None
        buy,sell=amount(r,'buyMarginRaw'),amount(r,'sellMarginRaw')
        low=min(buy,sell) if buy is not None and sell is not None else None
        capacity=None if low is None else low<=p['CapitalEur']*p['MaxMarginFraction']
        mode=r.get('tradingMode');visible=r.get('visible')
        # Conditional observed minimum margin only; eligibility needs dated
        # offer, actual stop-adjusted capacity, cost and financing evidence.
        row=dict(Symbol=name,SymbolId=r['symbolId'],Category=r.get('category'),AssetClass=None,
            OfficialInventory=True,InventoryObservedAt=r.get('contractAvailableAt'),Visible=visible,TradingMode=mode,
            ContractStatus=r['contractStatus'],MinimumVolumeProtocolCents=r.get('minVolume'),StepVolumeProtocolCents=None,
            MarginStatus=r['marginStatus'],MarginObservedAt=r.get('marginAvailableAt'),BuyMinimumMarginEur=buy,SellMinimumMarginEur=sell,
            CurrentMinimumMarginCapacityPossible=capacity,HistoricalTermsCertified=False,
            InformationContext=name in by,CollectedHistory=bool(series),SeriesRows=series,MissingStandardFrames=sorted(FRAMES-set(series)),
            MonetaryCoverage=name in economic,PortfolioEligibility='NOT_CERTIFIED',EconomicQualification=False,
            ExecutionCostEur=None,FundingCostEur=None,OpportunityCostRatio=None,Schedule=None,Redundancy=None,CrossPredictiveContribution=None,
            PriorExposedSelectionMeanAtr=best['MeanDailyAfterIllustrativeHurdleAtr'] if best else None,
            PriorExposedSelectionDays=best['Days'] if best else None,PriorExposedSelectionMethod=best['Method'] if best else None,
            PriorExposedSelectionTimeframe=best['Timeframe'] if best else None,
            PriorExposedSelectionHorizon=best['HorizonBars'] if best else None,
            PriorSelectionMultiplicity=len(estimates),CategoryHistoryCoverage=Decimal(covered[r.get('category')])/categories[r.get('category')],
            HistoryAvailability='OBSERVED_PARTIAL_OR_COMPLETE_NOT_CERTIFIED' if series else 'NOT_COLLECTED_IN_RECONCILED_ESTATE',
            NextEvidence=['MARGIN_AT_MINIMUM_AND_STEP_VOLUME','DATED_COSTS_AND_SCHEDULE'] if low is None else ['DATED_COSTS_AND_SCHEDULE'],
            NameTie=tie(name))
        if not series:row['NextEvidence'].append('LOW_COST_CLOSED_BAR_PROBE')
        elif row['MissingStandardFrames']:row['NextEvidence'].append('MISSING_TIMEFRAME_AND_CONTINUITY')
        else:row['NextEvidence'].append('CONTINUITY_AND_EXECUTABLE_COVERAGE')
        rows.append(row)
    # Multi-queue ranking: no scalar mixing of incomparable units or imputation.
    # Only existing positive exposed information/monetary coverage gets
    # completion priority; missing evidence continues in exploration.
    econ=sorted((r for r in rows if r['MonetaryCoverage'] or r['CollectedHistory'] and r['PriorExposedSelectionMeanAtr'] is not None),
        key=lambda r:(r['CurrentMinimumMarginCapacityPossible'] is False,r['TradingMode'] not in (None,0),
            optional_desc(r['PriorExposedSelectionMeanAtr']),not r['MonetaryCoverage'],
            r['BuyMinimumMarginEur'] is None,r['BuyMinimumMarginEur'] or 0,r['NameTie']))
    context=sorted((r for r in rows if r['CollectedHistory']),
        key=lambda r:(optional_desc(r['PriorExposedSelectionMeanAtr']),-len(r['MissingStandardFrames']),
            r['CategoryHistoryCoverage'],r['NameTie']))
    groups=defaultdict(list)
    for r in rows:groups[r['Category']].append(r)
    for g in groups.values():
        g.sort(key=lambda r:(r['CollectedHistory'],r['MarginObservedAt'] is not None,
            r['Visible'] is False,r['TradingMode'] not in (None,0),r['NameTie']))
    # Progressive coverage balancing: choose class with lowest observed +
    # newly scheduled fraction; no class is dropped or capped.
    gq={k:deque(v) for k,v in groups.items()};scheduled=Counter();explore=[]
    while gq:
        k=min(gq,key=lambda k:(Decimal(covered[k]+scheduled[k])/categories[k],str(k)))
        explore.append(gq[k].popleft());scheduled[k]+=1
        if not gq[k]:del gq[k]
    queues=[deque(econ),deque(context),deque(explore)];seen=set();ordered=[]
    while any(queues):
        for lane,q in zip(p['RankLanes'],queues):
            while q and q[0]['Symbol'] in seen:q.popleft()
            if q:
                r=q.popleft();seen.add(r['Symbol']);r['PriorityLane']=lane;r['Rank']=len(ordered)+1;ordered.append(r)
    need(len(ordered)==len(roster),'ADAPTIVE_COMPLETE_INVENTORY')
    return ordered,sorted(set(by)-names)
def main():
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','rank']);a.add_argument('--work',type=Path);args=a.parse_args();p=check()
    if args.stage=='check':return
    args.work.mkdir(mode=0o700,parents=True);d={}
    for key,s in p['Sources'].items():
        dest=args.work/key;verified_download(s['Id'],s['Run'],s['Sha256'],dest);d[key]=read(dest/s['File'])
    roster=d['Roster']['contractRoster'];manifest=d['Overlay']
    need(len(roster)==5343 and len(manifest)==701 and sum(x['Rows'] for x in manifest)==15641331 and
        len({x['Symbol'] for x in manifest})==111,'ADAPTIVE_AUTHENTIC_SCOPE')
    rows,external=prioritize(roster,manifest,d['Monetary'],d['Information'],p)
    s2=d['S2'];need(s2['SharedPortfolioEvaluations']==5 and s2['Orders']==0 and not s2['CloudActivated'],'ADAPTIVE_S2_CONSERVATION')
    books=[dict(Id=x['Id'],Result={k:x['Result'].get(k) for k in ('Closed','ClosedNetEur','AllTerminalNetEur','SampledDrawdown','UnknownEquityClocks','Hard21AllFullRegisteredWeeks')}) for x in s2['CommonBooks']]
    summary=dict(Study=p['Study'],OfficialInventory=len(rows),InformationalMarkets=111,HistorySeries=701,HistoryBars=15641331,
        MonetaryMarkets=len(d['Monetary']['Evidence']['EconomicMarkets']),PortfolioEligibleCertified=0,EconomicQualified=0,
        OutsideOriginalRosterContext=external,ObservedMinimumMargins=sum(r['BuyMinimumMarginEur'] is not None for r in rows),
        ConditionalMinMarginCapacity=sum(r['CurrentMinimumMarginCapacityPossible'] is True for r in rows),
        CategoryCoverage={str(k):dict(Inventory=sum(r['Category']==k for r in rows),Collected=sum(r['Category']==k and r['CollectedHistory'] for r in rows)) for k in set(r['Category'] for r in rows)},
        S2=books,AuthenticBenchmark=d['Benchmark'],FirstPriorities=[{k:r[k] for k in ('Rank','Symbol','PriorityLane','Category','NextEvidence')} for r in rows[:30]],
        AllInventoryRetained=True,NoProfitGate=True,NoPermanentExclusions=True,SourceBrokerRequests=0,Orders=0,CloudActivated=False)
    out=Path('adaptive-priority-public');out.mkdir();write(out/'ranked-inventory.json',rows);write(out/'summary.json',summary)
    print('ADAPTIVE_PRIORITY_SUMMARY '+exact_json(summary),flush=True)
if __name__=='__main__':main()
