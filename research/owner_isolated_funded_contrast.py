"""Compare authentic isolated opportunity outcomes with funded fills, without hindsight trading."""
import argparse,itertools
from collections import defaultdict
from decimal import Decimal
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_multifamily_archived_context import SOURCE,ESTATE
RUN=46377047050
ARTIFACTS=[
 (15356899662,'84ff474b70825d7e31ff843bcf42111bd32089ff3a1fe6f334b6dd750c6a58d3'),
 (15358720099,'36f73deb8bc132175c93c1aa6d9bbbb9cfdb52291b5b770d1533c121711fde80'),
 (15358210916,'3b1a41ca8965563c95aa30f4ed504cbf0fcbb8544766d60bbaf308e14526b1da')]
OUT=Path('isolated-funded-contrast-public')
DAY=86400000
def avg(x):return sum(x,Decimal(0))/len(x) if x else None
def key(x,at=None):return x['Symbol'],x['Family'],x['Side'],x['DecisionAt'] if at is None else at
def index_labels(labels):
    groups=defaultdict(list);invalid=0
    for x in labels:
        if x['DecisionAt'] is None or x['Symbol'] is None or x['RiskEur']<=0 or not x['DecisionAt']<x['ClosedAt']<=x['AvailableAt']:
            invalid+=1;continue
        groups[key(x)].append(x)
    rows={};duplicates=conflicts=0
    for k,v in groups.items():
        sig=lambda x:tuple(x[t] for t in ('ClosedAt','GrossEur','NetEur','RiskEur'))
        if len({sig(x) for x in v})!=1:conflicts+=1;continue
        rows[k]=dict(v[0],AvailableAt=max(x['AvailableAt'] for x in v));duplicates+=len(v)-1
    return rows,dict(Input=len(labels),Unique=len(rows),EquivalentDuplicates=duplicates,ConflictingGroups=conflicts,Invalid=invalid)
def stats(rows):
    days=defaultdict(list)
    for k,x in rows:
        days[k[3]//DAY].append(x)
    return dict(Count=len(rows),Days=len(days),MeanNetR=avg([x for _,x in rows]),EqualDayMeanNetR=avg([avg(v) for v in days.values()]),
        Positive=sum(x>0 for _,x in rows))
def contrast(book,labels,start,end):
    d=book['Details'];a={x['PositionId']:x for x in d['Admissions']}
    need(len(a)==len(d['Admissions']),'FUNDED_DUPLICATE_ADMISSION_ID')
    episodes={x['PositionId']:x for x in d['Episodes']}
    need(len(episodes)==len(d['Episodes'])==book['Result']['Closed'],'FUNDED_EPISODE_COUNT')
    admitted=defaultdict(list);unknownFamily=0
    for pid,v in a.items():
        if pid in episodes:family=episodes[pid]['Family']
        else:
            # Request ids are emitted by the native general book and include
            # symbol/family/decision clock. Verify the known identity fields.
            prefix='UCP1/EUR_GENERAL_SELECT/'+v['Symbol']+'/'
            suffix='/'+str(v['DecisionAt'])
            if not pid.startswith(prefix) or not pid.endswith(suffix):unknownFamily+=1;continue
            family=pid[len(prefix):-len(suffix)]
        admitted[(v['Symbol'],family,v['Side'],v['DecisionAt'])].append(v)
    by=defaultdict(list);paired=defaultdict(list);ambiguous=0
    for k,shadow in labels.items():
        if not start<=k[3]<end:continue
        matches=admitted.get(k,[])
        if len(matches)>1:ambiguous+=1;continue
        state='NO_MATCHED_ADMISSION'
        if matches:
            v=matches[0]
            state='MATCHED_UNFILLED' if v['FillAt'] is None else 'MATCHED_FILLED'
            actual=episodes.get(v['PositionId'])
            if actual is not None and actual['NetEur'] is not None and actual['ReservedRiskAtFillEur'] is not None and actual['ReservedRiskAtFillEur']>0:
                shadow_r=Decimal(shadow['NetEur'])/Decimal(shadow['RiskEur']);actual_r=Decimal(actual['NetEur'])/Decimal(actual['ReservedRiskAtFillEur'])
                paired[k[1]].append((k,shadow_r,actual_r,actual['NetEur'],shadow['NetEur'],actual['ReservedRiskAtFillEur']==shadow['RiskEur']))
        by[(k[1],state)].append((k,Decimal(shadow['NetEur'])/Decimal(shadow['RiskEur'])))
    result=[]
    for family,rows in sorted(paired.items()):
        result.append(dict(Family=family,Isolated=stats([(k,s) for k,s,_,_,_,_ in rows]),
            Funded=stats([(k,f) for k,_,f,_,_,_ in rows]),Delta=stats([(k,f-s) for k,s,f,_,_,_ in rows]),
            EqualReservedRisk=sum(eq for *_,eq in rows),FundedNetSubtotalEur=sum(v for _,_,_,v,_,_ in rows)))
    phase=[x for pid,x in episodes.items() if pid in a and start<=a[pid]['DecisionAt']<end]
    known=[x for x in phase if x['NetEur'] is not None]
    return dict(Id=book['Id'],Closed=len(phase),KnownClosed=len(known),NetKnownSubtotal=sum(x['NetEur'] for x in known),
        MeanKnownNetEur=avg([x['NetEur'] for x in known]),AmbiguousAdmissions=ambiguous,UnattributedAdmissionFamily=unknownFamily,
        Cohorts=[dict(Family=f,Participation=s,**stats(rows)) for (f,s),rows in sorted(by.items())],MatchedFundedOutcomes=result)
def complement(labels,start,end):
    clocks=defaultdict(dict)
    for (symbol,family,side,at),x in labels.items():
        if start<=at<end:clocks[symbol,side,at][family]=Decimal(x['NetEur'])/Decimal(x['RiskEur'])
    pairs=defaultdict(list)
    for (_,_,at),rows in clocks.items():
        for a,b in itertools.combinations(sorted(rows),2):pairs[a,b].append((at,rows[a],rows[b]))
    out=[]
    for (a,b),rows in sorted(pairs.items()):
        day=defaultdict(list)
        for at,x,y in rows:day[at//DAY].append((x,y))
        d=[(avg([x for x,_ in v]),avg([y for _,y in v])) for v in day.values()]
        out.append(dict(FamilyA=a,FamilyB=b,MatchedOpportunities=len(rows),Days=len(d),
            EqualDayMeanA=avg([x for x,_ in d]),EqualDayMeanB=avg([y for _,y in d]),
            EqualDayDifferenceAminusB=avg([x-y for x,y in d]),
            OppositeSigns=sum((x>0 and y<0) or (x<0 and y>0) for _,x,y in rows),
            BothPositive=sum(x>0 and y>0 for _,x,y in rows),BothNonpositive=sum(x<=0 and y<=0 for _,x,y in rows)))
    return out
def selftest():
    row=dict(Symbol='X',Family='A',Side=1,DecisionAt=10,ClosedAt=20,AvailableAt=21,NetEur=Decimal('1'),GrossEur=Decimal('2'),RiskEur=Decimal('1'))
    rows,r=index_labels([row,dict(row,AvailableAt=22),dict(row,Family='B',NetEur=Decimal('-1'))])
    assert r['Unique']==2 and r['EquivalentDuplicates']==1 and rows[key(row)]['AvailableAt']==22
    pairs=complement(rows,0,30);assert len(pairs)==1 and pairs[0]['OppositeSigns']==1
    rows,r=index_labels([row,dict(row,NetEur=Decimal('-1'))]);assert not rows and r['ConflictingGroups']==1
def evaluate(work):
    work.mkdir(parents=True);OUT.mkdir();results=[]
    verified_download(ESTATE['Id'],ESTATE['Run'],ESTATE['Sha256'],work/'estate')
    for i,(aid,digest) in enumerate(ARTIFACTS):
        root=work/f'matched-{i}';verified_download(aid,RUN,digest,root)
        data=read(root/'result.json');plan=read(root/'registered-plan.json')
        base=read(work/'estate'/f'S{i}-result.json')
        for report,proto in ((data,root/'registered-plan.json'),(base,work/'estate/registered-plan.json')):
            need(report['SourceSha256']==SOURCE and report['ProtocolSha256']==sha(proto) and report['Stress']==Decimal(i)/2 and
                report['Orders']==0 and not report['CloudActivated'],'ISOLATED_FUNDED_ARCHIVE_BINDING')
        need(data['Study']=='MONETARY_MATCHED_OPPORTUNITY_1' and len(data['CommonBooks'])==3,'ISOLATED_FUNDED_STUDY')
        for report,ids in ((data,['MATCHED_CONTEXT','MATCHED_CONTEXT_PEER']),(base,['RECOVERED_FAMILIES'])):
            observers={v['Id']:v['Report'] for v in report['ObserverReceipts']}
            for bid in ids:
                observer=observers.get(bid)
                if observer is None:
                    # Identical observed calibration hashes certify reuse only
                    # when the native report omitted a shared observer receipt.
                    fits={v['AvailableBefore']:v['ModelSha256'] for v in report['Fits'] if v['Id']==bid}
                    aliases=[v for v in observers if fits and fits=={x['AvailableBefore']:x['ModelSha256'] for x in report['Fits'] if x['Id']==v}]
                    need(len(aliases)==1,'ISOLATED_FUNDED_OBSERVER_BINDING')
                    observer=observers[aliases[0]]
                need(observer['IndependentSamples']==False and observer['CountedAsSharedBookRoundTrips']==False,'ISOLATED_FUNDED_OBSERVER_AUTHORITY')
                labels,receipt=index_labels(observer['Labels'])
                b=next(x for x in report['CommonBooks'] if x['Id']==bid)
                for phase,start,end in [('SELECTION',plan['SelectionFrom'],plan['EvaluationFrom']),('LATER',plan['EvaluationFrom'],plan['End'])]:
                    results.append(dict(Study=report['Study'],Stress=data['Stress'],Phase=phase,Labels=receipt,
                        Funded=contrast(b,labels,start,end),Pairs=complement(labels,start,end)))
    need(len(results)==18,'ISOLATED_FUNDED_SCOPE')
    write(OUT/'summary.json',dict(Study='OWNER_ISOLATED_FUNDED_CONTRAST_1',SourceSha256=SOURCE,Reports=results,
        RetrospectiveOnly=True,NoMatchedAdmissionIsNotProofOfRejection=True,IndependentSamples=False,
        SourceBrokerRequests=0,OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False))
    print('ISOLATED_FUNDED_REPORTS',len(results),flush=True)
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();selftest()
    if v.stage=='evaluate':evaluate(v.work)
