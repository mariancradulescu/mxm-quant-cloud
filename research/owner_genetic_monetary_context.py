"""Deterministic genetic selection of family-specific monetary forecast mixtures.
Only archived observer labels, not funded portfolio returns. No future inputs.
"""
import argparse,hashlib,json,random,subprocess
from collections import defaultdict,deque
from pathlib import Path
from zipfile import ZipFile
from statistics import mean
DAY=86400000
STUDY='OWNER_GENETIC_MONETARY_CONTEXT_1'
PINS=((15502490842,'1cd310c2c29bc2ae98ce3a4411a00399614d1748441f22ceac67552d00cbb280'),
      (15500903534,'7eb27cb6c4b73228da47669c37c034d4b607266605cbe669086d455ffb15ec3b'),
      (15501922155,'360a3acb7431c202666f2d0dff17906b050454ce1dbd4e4ffc6e0be6d19d7280'))
RUN=46669596943
SOURCE='8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4'
BASE=(1.,0.,0.,0.)
AXES=('FAMILY_ALL','FAMILY_RECENT7','FAMILY_RECENT28','SYMBOL_ALL')
POP=12
GENERATIONS=8
def need(test,why):
    if not test:raise ValueError(why)
def digest(path):
    with path.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def load(path,stress):
    aid,sha=PINS[stress];need(digest(path)==sha,'GENETIC_ARCHIVE_SHA')
    with ZipFile(path) as z:
        r=json.loads(z.read('result.json'));raw=z.read('registered-plan.json');p=json.loads(raw)
    need(r['Study']=='MONETARY_RESOURCE_FRONTIER_1' and r['SourceSha256']==SOURCE and r['Stress']==stress/2 and
        r['ProtocolSha256']==hashlib.sha256(raw).hexdigest() and r['Orders']==0 and not r['CloudActivated'] and
        not r['IndependentConfirmationCertified'] and not r['EconomicPromotionCertified'],'GENETIC_SOURCE')
    rows=r['ObserverReceipts'][0]['Report']['Labels']
    need(len(rows)==(10599,10107,9499)[stress] and len({x['PositionId'] for x in rows})==len(rows),'GENETIC_LABEL_IDENTITY')
    need(all(x['DecisionAt']<x['ClosedAt']<=x['AvailableAt'] and x['RiskEur']>0 and x['NetEur'] is not None
        and x['GrossEur'] is not None for x in rows),'GENETIC_LABEL_MATURITY')
    return rows,p

def features(rows,plan,stress):
    # Process source labels only once; use strict maturity before each decision.
    ordered=sorted(rows,key=lambda x:(x['AvailableAt'],x['PositionId']))
    groups=defaultdict(lambda:defaultdict(lambda:[0,0.,0.]))
    local=defaultdict(lambda:defaultdict(lambda:[0,0.,0.]))
    def update(table,key,day,g,n):
        v=table[key][day];v[0]+=1;v[1]+=g;v[2]+=n
    def forecast(table,key,lo=None):
        vals=[v for d,v in table.get(key,{}).items() if lo is None or d>=lo]
        if len(vals)<3 or sum(v[0] for v in vals)<8:return None
        return mean(v[1]/v[0] for v in vals),mean(v[2]/v[0] for v in vals)
    pos=0;out=[]
    for x in sorted(rows,key=lambda x:(x['DecisionAt'],x['PositionId'])):
        at=x['DecisionAt']
        while pos<len(ordered) and ordered[pos]['AvailableAt']<at:
            q=ordered[pos];pos+=1;k=(q['Family'],q['Side']);day=q['AvailableAt']//DAY
            g=q['GrossEur']/q['RiskEur'];n=q['NetEur']/q['RiskEur']
            update(groups,k,day,g,n);update(local,k+(q['Symbol'],),day,g,n)
        if at<plan['SelectionFrom'] or at>=plan['End'] or x['AvailableAt']>=plan['End']:continue
        # A selection outcome must have matured before the later boundary.
        phase='SELECTION' if at<plan['EvaluationFrom'] else 'LATER'
        if phase=='SELECTION' and x['AvailableAt']>=plan['EvaluationFrom']:continue
        k=(x['Family'],x['Side']);a=forecast(groups,k)
        if a is None:continue
        fs=(a,forecast(groups,k,at//DAY-6) or a,forecast(groups,k,at//DAY-27) or a,forecast(local,k+(x['Symbol'],)) or a)
        out.append((stress,phase,x['Family'],at//DAY,tuple(f[0] for f in fs),tuple(f[1] for f in fs),
            x['GrossEur']/x['RiskEur'],x['NetEur']/x['RiskEur']))
    return out

def metrics(rows,w):
    # Equal weight per cost scenario and mature decision day; alternatives
    # sharing a market clock are not independent samples.
    by=defaultdict(lambda:[0,0.,0.,0.,0,0.,0.])
    for s,phase,f,day,gs,ns,g,n in rows:
        pg=sum(a*b for a,b in zip(w,gs));pn=sum(a*b for a,b in zip(w,ns))
        v=by[s,day];v[0]+=1;v[1]+=abs(pg-g);v[2]+=abs(pn-n)
        if pg>0 and pn>0:
            v[4]+=1;v[5]+=g;v[6]+=n
            if n<0:v[3]+=-n
    if not by:return None
    costs=defaultdict(list)
    for (s,_),v in by.items():costs[s].append([v[i]/v[0] for i in (1,2,3)])
    vals=[tuple(mean(v[i] for v in days) for i in range(3)) for days in costs.values()]
    gross,net,adverse=(mean(v[i] for v in vals) for i in range(3))
    return dict(Labels=len(rows),ScenarioDays=len(by),GrossMAE=gross,NetMAE=net,FalsePositiveAdverseNet=adverse,
        Loss=gross+net+adverse,Active=sum(v[4] for v in by.values()),ActiveGrossR=sum(v[5] for v in by.values()),
        ActiveNetR=sum(v[6] for v in by.values()),CostScenarios=len(costs))

def evolve(rows,seed):
    # No later-period outcome reaches this function.
    baseline=metrics(rows,BASE)
    if baseline is None or baseline['ScenarioDays']<15 or baseline['CostScenarios']!=3:return BASE,0
    rng=random.Random(seed)
    def norm(w):
        s=sum(w);return tuple(round(x/s,12) for x in w) if s else BASE
    pop=[BASE]+[tuple(float(i==j) for i in range(4)) for j in (1,2,3)]
    pop += [norm([rng.random() for _ in range(4)]) for _ in range(POP-len(pop))]
    cache={}
    def score(w):
        if w not in cache:cache[w]=metrics(rows,w)['Loss']
        return cache[w]
    for _ in range(GENERATIONS):
        pop=sorted(pop,key=lambda w:(score(w),w))
        elite=pop[:3];nextpop=list(elite)
        while len(nextpop)<POP:
            a,b=rng.choice(elite),rng.choice(pop[:6]);child=[(x+y)/2 for x,y in zip(a,b)]
            k=rng.randrange(4);child[k]=max(0.,child[k]+rng.uniform(-.35,.35))
            nextpop.append(norm(child))
        pop=nextpop
    best=min(pop+[BASE],key=lambda w:(score(w),w))
    return best,len(cache)

def evaluate(paths):
    allrows=[];plans=[]
    for s,path in enumerate(paths):
        rows,p=load(path,s);plans.append(p);allrows.extend(features(rows,p,s))
    need(all(all(p[k]==plans[0][k] for k in ('Start','SelectionFrom','EvaluationFrom','End')) for p in plans),'GENETIC_SHARED_CLOCKS')
    report=[]
    for i,f in enumerate(sorted({x[2] for x in allrows})):
        selected=[x for x in allrows if x[2]==f and x[1]=='SELECTION'];later=[x for x in allrows if x[2]==f and x[1]=='LATER']
        w,n=evolve(selected,7041+i)
        report.append(dict(Family=f,Weights=dict(zip(AXES,w)),UniqueCandidates=n,
            SelectionBaseline=metrics(selected,BASE),SelectionGenetic=metrics(selected,w),
            LaterBaseline=metrics(later,BASE),LaterGenetic=metrics(later,w)))
    return dict(Study=STUDY,SourceSha256=SOURCE,OriginalLabels=30205,MatchedScoredLabels=len(allrows),
        Families=len(report),Population=POP,Generations=GENERATIONS,UniqueCandidateEvaluations=sum(r['UniqueCandidates'] for r in report),
        SelectionFrom=plans[0]['SelectionFrom'],EvaluationFrom=plans[0]['EvaluationFrom'],End=plans[0]['End'],Reports=report,
        SelectionExcludesLateMaturity=True,PortfolioEvaluated=False,IndependentConfirmation=False,Orders=0,CloudActivated=False)

def selftest():
    p=dict(SelectionFrom=0,EvaluationFrom=9*DAY,End=20*DAY)
    rows=[dict(PositionId=str(i),Family='F',Side=1,Symbol='X',DecisionAt=i*DAY,ClosedAt=i*DAY+1,
        AvailableAt=(i+1)*DAY,GrossEur=2.,NetEur=1.,RiskEur=1.) for i in range(12)]
    first=features(rows,p,0)
    need(first and all(x[3]>=9 for x in first),'GENETIC_EQUAL_CLOCK_SUPPORT')
    changed=[dict(x) for x in rows];changed[-1]['GrossEur']=1000.
    need(features(changed,p,0)[:-1]==first[:-1],'GENETIC_FUTURE_LABEL_EXCLUSION')

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('--archives',type=Path);a.add_argument('--output',type=Path);a.add_argument('--selftest',action='store_true');v=a.parse_args()
    selftest()
    if not v.selftest:
        paths=[v.archives/f'github-actions-artifact-{aid}.zip' for aid,_ in PINS]
        result=evaluate(paths);v.output.write_text(json.dumps(result,indent=2)+'\n')
        print('GENETIC_MONETARY_CONTEXT',result['Families'],result['MatchedScoredLabels'],result['UniqueCandidateEvaluations'],flush=True)
