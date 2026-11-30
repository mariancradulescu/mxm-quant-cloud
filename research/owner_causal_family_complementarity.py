"""Paired, chronological family discrimination on existing isolated labels.
Not a portfolio simulation: right-censored/unreconciled alternatives are absent.
"""
import argparse,itertools,math
from collections import defaultdict
from decimal import Decimal
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_isolated_funded_contrast import index_labels,ESTATE,SOURCE
D=Decimal;DAY=86400000
RUN=46444347611
PINS=[(15391384472,'a188556f25b43e6c8b887db158caa20a8d1f36ba664a516a5714340a3196c436'),
(15391608960,'33de0ee2b3691612f53d0c3b0fb0e5011cc150ba505e412a82174246e68ec0cb'),
(15392207196,'6947f1d3a46a48b42e00a4ef0357823cd32d3070893aad657c5acd98b21bbfb3')]
OUT=Path('causal-family-complementarity-public')
def avg(xs):return sum(xs,D(0))/len(xs) if xs else None
def sem(xs):
    m=avg(xs)
    return D(str(math.sqrt(float(sum((x-m)**2 for x in xs)/(len(xs)*(len(xs)-1))))))
def lower(xs):return avg(xs)-sem(xs)
def pairs(labels):
    groups=defaultdict(dict)
    for (symbol,family,side,at),row in labels.items():groups[symbol,side,at][family]=row
    result=[]
    for (symbol,side,at),g in groups.items():
        for a,b in itertools.combinations(sorted(g),2):
            x,y=g[a],g[b]
            result.append((at,max(x['AvailableAt'],y['AvailableAt']),symbol,side,a,b,
                D(x['NetEur'])/D(x['RiskEur']),D(y['NetEur'])/D(y['RiskEur'])))
    return sorted(result)
class History:
    def __init__(self):self.days=defaultdict(lambda:[0,D(0),D(0)])
    def add(self,r):
        at,_,symbol,side,a,b,x,y=r
        v=self.days[at//DAY];v[0]+=1;v[1]+=x;v[2]+=y
    def estimate(self):
        if len(self.days)<2:return None
        a=[x[1]/x[0] for x in self.days.values()];b=[x[2]/x[0] for x in self.days.values()]
        d=[x-y for x,y in zip(a,b)]
        return dict(Days=len(a),ALower=lower(a),BLower=lower(b),DifferenceLower=lower(d),
            DifferenceUpper=avg(d)+sem(d),AMean=avg(a),BMean=avg(b))
def evaluate_pairs(rows,start,split,end):
    ordered=sorted(rows,key=lambda x:x[1]);cursor=0
    local=defaultdict(History);pooled=defaultdict(History);cache={};reports=defaultdict(list)
    last=None
    for row in rows:
        at,available,symbol,side,a,b,x,y=row
        if at<start or at>=end:continue
        day=at//DAY*DAY
        if day!=last:
            while cursor<len(ordered) and ordered[cursor][1]<day:
                old=ordered[cursor];_,_,s,di,f,g,_,_=old
                local[s,di,f,g].add(old);pooled[di,f,g].add(old);cursor+=1
            cache.clear();last=day
        k=symbol,side,a,b
        if k not in cache:
            l=local[k].estimate();p=pooled[side,a,b].estimate()
            cache[k]=('LOCAL',l) if l is not None else ('POOLED',p)
        scope,p=cache[k];phase='SELECTION' if at<split else 'LATER'
        choice='UNSUPPORTED';value=None;relative=None;support=0
        if p is not None:
            support=p['Days']
            # Absolute lower monetary edge required. Relative advantage alone
            # never makes a negative absolute estimate a viable opportunity.
            if p['ALower']>0 and p['ALower']>=p['BLower']:choice='A';value=x
            elif p['BLower']>0:choice='B';value=y
            else:choice='CASH';value=D(0)
            if p['DifferenceLower']>0 and p['ALower']>0:relative=x
            elif p['DifferenceUpper']<0 and p['BLower']>0:relative=y
            else:relative=D(0)
        reports[phase,a,b].append(dict(Day=day,Choice=choice,Value=value,Relative=relative,Equal=(x+y)/2,
            Oracle=max(x,y),Scope=scope,Support=support))
    result=[]
    for (phase,a,b),rs in sorted(reports.items()):
        valid=[x for x in rs if x['Value'] is not None];by=defaultdict(list)
        for x in valid:by[x['Day']].append(x)
        def daily(field):return avg([avg([x[field] for x in v]) for v in by.values()])
        chosen=[x for x in valid if x['Choice'] in ('A','B')]
        result.append(dict(Phase=phase,FamilyA=a,FamilyB=b,ResolvedPairObservations=len(rs),Supported=len(valid),
            SupportedDays=len(by),Local=sum(x['Scope']=='LOCAL' for x in valid),Selected=len(chosen),
            EqualDaySelectedOrCashNetR=daily('Value'),EqualDayRelativeAndAbsoluteNetR=daily('Relative'),
            EqualDayEqualFamilyNetR=daily('Equal'),EqualDayRetrospectiveOracleNetR=daily('Oracle'),
            MeanSelectedNetR=avg([x['Value'] for x in chosen]),PositiveSelected=sum(x['Value']>0 for x in chosen)))
    return result
def check():
    a=(DAY+1,DAY+2,'X',1,'A','B',D(2),D(-1))
    b=(2*DAY+1,2*DAY+2,'X',1,'A','B',D(2),D(-1))
    c=(3*DAY+1,3*DAY+2,'X',1,'A','B',D(-3),D(4))
    x=evaluate_pairs([a,b,c],DAY,3*DAY,4*DAY)
    later=next(r for r in x if r['Phase']=='LATER');assert later['Selected']==1 and later['MeanSelectedNetR']==-3
    x=evaluate_pairs([a,(b[0],3*DAY,*b[2:]),c],DAY,3*DAY,4*DAY)
    assert next(r for r in x if r['Phase']=='LATER')['Supported']==0
def evaluate(work):
    check();work.mkdir();OUT.mkdir();reports=[]
    verified_download(ESTATE['Id'],ESTATE['Run'],ESTATE['Sha256'],work/'estate')
    for i,(aid,digest) in enumerate(PINS):
        root=work/f'hierarchy-{i}';verified_download(aid,RUN,digest,root)
        for folder,name,bid in [(work/'estate',f'S{i}-result.json','RECOVERED_FAMILIES'),(root,'result.json','HIERARCHICAL_CONTEXT')]:
            report=read(folder/name);plan=read(folder/'registered-plan.json')
            need(report['SourceSha256']==SOURCE and report['ProtocolSha256']==sha(folder/'registered-plan.json') and
                report['Stress']==D(i)/2 and report['Orders']==0 and not report['CloudActivated'],'CAUSAL_COMPLEMENTARITY_ARCHIVE')
            obs=next(x['Report'] for x in report['ObserverReceipts'] if x['Id']==bid)
            need(not obs['IndependentSamples'] and not obs['CountedAsSharedBookRoundTrips'],'CAUSAL_COMPLEMENTARITY_OBSERVER')
            labels,receipt=index_labels(obs['Labels']);rows=pairs(labels)
            reports.append(dict(Stress=i,Book=bid,LabelReceipt=receipt,MatchedPairs=len(rows),
                Results=evaluate_pairs(rows,plan['SelectionFrom'],plan['EvaluationFrom'],plan['End'])))
            del report,obs,labels,rows
    need(len(reports)==6,'CAUSAL_COMPLEMENTARITY_REPORT_SCOPE')
    write(OUT/'summary.json',dict(Study='OWNER_CAUSAL_FAMILY_COMPLEMENTARITY_1',SourceSha256=SOURCE,Reports=reports,
        PriorMaturityStrictlyBeforeDecisionDay=True,ResolvedPairsOnly=True,IndependentSamples=False,PortfolioSimulated=False,
        CashIsNotAnExecutedTrade=True,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False))
    print('CAUSAL_COMPLEMENTARITY_REPORTS',len(reports),flush=True)
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work)
