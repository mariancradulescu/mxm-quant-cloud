"""Enrich the frozen full-universe priority with authentic dated official terms."""
import argparse
from collections import Counter,deque
from decimal import Decimal
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download

REG=Path('research/adaptive_contract_enrichment_1.json')
OUT=Path('adaptive-contract-public')
LANES=['ECONOMIC_EVIDENCE_COMPLETION','CONTEXT_INFORMATION_COMPLETION','UNDEREXAMINED_EXPLORATION']

def check():
    p=read(REG)
    need(p['Study']=='OWNER_ADAPTIVE_CONTRACT_ENRICHMENT_1' and p['CapitalEur']==300 and
        p['MaxMarginFraction']==Decimal('.7') and p['OperationalBatchSize']>0 and
        p['NoPermanentExclusions'] and p['SourceBrokerRequests']==p['Orders']==0 and not p['CloudActivated'],'ENRICH_REGISTRATION')
    return p

def enrich(rows,matrix,p):
    by={x['symbol']:x for x in matrix}
    need(len(by)==len(matrix) and len({r['Symbol'] for r in rows})==len(rows),'ENRICH_UNIQUE_NAMES')
    need(set(by)<={r['Symbol'] for r in rows},'ENRICH_MATRIX_SCOPE')
    result=[]
    for old in rows:
        r=dict(old); x=by.get(r['Symbol'])
        if x is not None:
            need(str(r['Category'])==str(x['categoryId']),'ENRICH_CATEGORY_BINDING')
            r['AssetClass']=x.get('assetClass')
            r['CategoryName']=x.get('category')
            r['ContractObservedAt']=x.get('contractObservedAt')
            for a,b in [('MinimumVolumeProtocolCents','minimumVolumeCents'),('StepVolumeProtocolCents','stepVolumeCents'),
                        ('MaximumVolumeProtocolCents','maxVolumeCents'),('QuoteCurrency','currency'),
                        ('ShortSelling','shortSelling'),('LeverageId','leverageId'),('ObservedLeverageTiers','observedLeverageTiers')]:
                r[a]=x.get(b)
            r['Schedule']=dict(TimeZone=x.get('scheduleTimeZone'),Intervals=x.get('scheduleIntervals'))
            r['ObservedFundingTerms']={k:x.get(k) for k in ('swapType','swapPeriodHours','swapTimeUtcMinute','swap3Days','skipPeriods')}
            r['PriorObservedHistory']={k:v for k,v in x.get('timeframes',{}).items() if v is not None}
            r['DatedQuoteAndEurRouteWitness']=x.get('currentQuoteAndEurRouteWitness')
            m=x.get('observedMinimumMargin')
            if m and m.get('BuyEur') is not None and m.get('SellEur') is not None and m.get('VolumeUnits') is not None and x.get('minimumVolumeCents') is not None:
                if Decimal(str(m['VolumeUnits']))==Decimal(x['minimumVolumeCents']).scaleb(-2):
                    buy,sell=Decimal(str(m['BuyEur'])),Decimal(str(m['SellEur']))
                    need(min(buy,sell)>=0,'ENRICH_MARGIN_NONNEGATIVE')
                    r.update(BuyMinimumMarginEur=buy,SellMinimumMarginEur=sell,MarginObservedAt=m.get('AvailableAt'),
                        MarginStatus='DATED_OFFICIAL_MINIMUM_VOLUME_OBSERVATION',CurrentMinimumMarginCapacityPossible=min(buy,sell)<=p['CapitalEur']*p['MaxMarginFraction'])
            r['NextEvidence']=[v for v in r['NextEvidence'] if not (v=='MARGIN_AT_MINIMUM_AND_STEP_VOLUME' and
                r['MarginObservedAt'] is not None and r['StepVolumeProtocolCents'] is not None)]
        r['PriorRank']=r['Rank'];r['HistoricalTermsCertified']=False
        result.append(r)
    def econ_key(r):
        e=r['PriorExposedSelectionMeanAtr'];m=r['BuyMinimumMarginEur']
        return (r['CurrentMinimumMarginCapacityPossible'] is False,r['TradingMode'] not in (None,0),
            e is None,-e if e is not None else Decimal(0),not r['MonetaryCoverage'],
            m is None,m if m is not None else Decimal(0),r['NameTie'])
    groups={lane:[r for r in result if r['PriorityLane']==lane] for lane in LANES}
    groups[LANES[0]].sort(key=econ_key)
    # Context and category-balanced exploration retain the previous exposure-blind order.
    queues=[deque(groups[lane]) for lane in LANES];out=[]
    while any(queues):
        for q in queues:
            if q:
                r=q.popleft();r['Rank']=len(out)+1;out.append(r)
    need(len(out)==len(rows),'ENRICH_RETAIN_ALL')
    return out

def main():
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','enrich']);a.add_argument('--work',type=Path);v=a.parse_args();p=check()
    if v.stage=='check':return
    v.work.mkdir(mode=0o700,parents=True)
    for k in ('Parent','Matrix'):
        s=p[k];verified_download(s['Id'],s['Run'],s['Sha256'],v.work/k)
    m=v.work/'Matrix'/p['Matrix']['File'];need(sha(m)==p['Matrix']['FileSha256'],'ENRICH_MATRIX_HASH')
    rows=read(v.work/'Parent'/p['Parent']['File']);matrix=read(m)['matrix']
    need(len(rows)==len(matrix)==5343,'ENRICH_FULL_SCOPE')
    ranked=enrich(rows,matrix,p);batch=ranked[:p['OperationalBatchSize']]
    summary=dict(Study=p['Study'],OfficialInventory=len(ranked),AssetClassObserved=sum(r.get('AssetClass') is not None for r in ranked),
        StepVolumeObserved=sum(r.get('StepVolumeProtocolCents') is not None for r in ranked),
        MarginObserved=sum(r.get('BuyMinimumMarginEur') is not None for r in ranked),
        ConditionalMinimumMarginCapacity=sum(r.get('CurrentMinimumMarginCapacityPossible') is True for r in ranked),
        ScheduleObserved=sum(r.get('Schedule',{}).get('TimeZone') is not None for r in ranked),
        RankChanged=sum(r['Rank']!=r['PriorRank'] for r in ranked),OperationalBatchSize=len(batch),
        RemainingQueue=len(ranked)-len(batch),PortfolioEligibleCertified=0,EconomicQualified=0,
        HistoricalTermsCertified=False,SourceBrokerRequests=0,Orders=0,CloudActivated=False)
    OUT.mkdir();write(OUT/'ranked-inventory.json',ranked);write(OUT/'next-evidence-batch.json',batch);write(OUT/'summary.json',summary)
    print('ENRICH_SUMMARY '+exact_json(summary),flush=True)
if __name__=='__main__':main()
