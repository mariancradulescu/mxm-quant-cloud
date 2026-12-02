"""Decision-relevant genetic objectives on the exact frozen observer support.
Not a financed portfolio: overlapping observer outcomes are never added to capital.
"""
import argparse,json,random
from collections import defaultdict
from pathlib import Path
from statistics import mean
from zipfile import ZipFile
from . import owner_genetic_monetary_context as old
STUDY='OWNER_GENETIC_ECONOMIC_UTILITY_1'
PRIOR=15598822305
PRIOR_SHA='e50730ada6f4fc4bb298a69cb44fa1f184b92e423767372c570e50012a50c973'
OBJECTIVES=('NET_REGRET','WORST_SCENARIO_NET')
def decision_metrics(rows,w):
    if not rows:return None
    d=defaultdict(lambda:[0,0,0.,0.,0.,0.,0.])
    for s,phase,f,day,gs,ns,g,n in rows:
        v=d[s,day];v[0]+=1
        active=sum(a*b for a,b in zip(w,gs))>0 and sum(a*b for a,b in zip(w,ns))>0
        if active:
            v[1]+=1;v[2]+=g;v[3]+=n;v[4]+=max(0.,-n)
        else:v[5]+=max(0.,n)
        v[6]+=max(0.,n)
    by=defaultdict(list)
    for (s,_),v in d.items():by[s].append(v)
    scenarios=[dict(Scenario=s,Days=len(days),Labels=sum(v[0] for v in days),
        MeanNetR=mean(v[3]/v[0] for v in days),MeanRegretR=mean((v[4]+v[5])/v[0] for v in days),
        MeanOpportunityR=mean(v[6]/v[0] for v in days)) for s,days in sorted(by.items())]
    return dict(Labels=len(rows),ScenarioDays=len(d),CostScenarios=len(by),Active=sum(v[1] for v in d.values()),
        GrossR=sum(v[2] for v in d.values()),NetR=sum(v[3] for v in d.values()),
        AdverseActiveR=sum(v[4] for v in d.values()),MissedPositiveR=sum(v[5] for v in d.values()),
        MeanNetR=mean(x['MeanNetR'] for x in scenarios),MeanRegretR=mean(x['MeanRegretR'] for x in scenarios),
        WorstScenarioMeanNetR=min(x['MeanNetR'] for x in scenarios),Scenarios=scenarios)

def evolve(rows,seed,objective):
    base=decision_metrics(rows,old.BASE)
    if base is None or base['ScenarioDays']<15 or base['CostScenarios']!=3:return old.BASE,0
    rng=random.Random(seed)
    def norm(w):
        s=sum(w);return tuple(round(x/s,12) for x in w) if s else old.BASE
    pop=[old.BASE]+[tuple(float(i==j) for i in range(4)) for j in (1,2,3)]
    pop += [norm([rng.random() for _ in range(4)]) for _ in range(old.POP-len(pop))]
    cache={}
    def score(w):
        if w not in cache:
            m=decision_metrics(rows,w)
            # CASH is implicitly zero on inactive opportunities. Missed
            # positive outcomes are charged only to validation regret.
            cache[w]=(m['MeanRegretR'],-m['WorstScenarioMeanNetR']) if objective=='NET_REGRET' else (
                -m['WorstScenarioMeanNetR'],m['MeanRegretR'])
        return cache[w]
    for _ in range(old.GENERATIONS):
        pop=sorted(pop,key=lambda w:(score(w),w))
        elite=pop[:3];nextpop=list(elite)
        while len(nextpop)<old.POP:
            a,b=rng.choice(elite),rng.choice(pop[:6]);child=[(x+y)/2 for x,y in zip(a,b)]
            k=rng.randrange(4);child[k]=max(0.,child[k]+rng.uniform(-.35,.35))
            nextpop.append(norm(child))
        pop=nextpop
    # Keep baseline on exact utility ties: no gratuitous complexity.
    best=min(pop+[old.BASE],key=lambda w:(score(w),w!=old.BASE,w))
    return best,len(cache)

def evaluate(root):
    p=root/f'github-actions-artifact-{PRIOR}.zip'
    old.need(old.digest(p)==PRIOR_SHA,'UTILITY_PRIOR_SHA')
    with ZipFile(p) as z:prior=json.loads(z.read('result.json'))
    rows=[];plans=[]
    for s,(aid,_) in enumerate(old.PINS):
        labels,plan=old.load(root/f'github-actions-artifact-{aid}.zip',s);plans.append(plan)
        rows.extend(old.features(labels,plan,s))
    old.need(prior['Study']==old.STUDY and prior['MatchedScoredLabels']==len(rows)==28128 and prior['Families']==16 and
        prior['SelectionExcludesLateMaturity'] and not prior['PortfolioEvaluated'],'UTILITY_EXACT_PRIOR_SUPPORT')
    previous={v['Family']:v for v in prior['Reports']}
    reports=[]
    for i,f in enumerate(sorted(previous)):
        selection=[x for x in rows if x[2]==f and x[1]=='SELECTION'];later=[x for x in rows if x[2]==f and x[1]=='LATER']
        original=tuple(previous[f]['Weights'][a] for a in old.AXES)
        record=dict(Family=f,Models=[])
        for name,w,n in [('FAMILY_ALL',old.BASE,0),('ORIGINAL_PREDICTIVE_GENETIC',original,0)]+[
            (name,*evolve(selection,7041+i,name)) for name in OBJECTIVES]:
            record['Models'].append(dict(Id=name,Weights=dict(zip(old.AXES,w)),UniqueCandidates=n,
                Selection=decision_metrics(selection,w),Later=decision_metrics(later,w),
                LaterPredictive=old.metrics(later,w)))
        reports.append(record)
    aggregate={}
    for name in ('FAMILY_ALL','ORIGINAL_PREDICTIVE_GENETIC',*OBJECTIVES):
        vals=[m['Later'] for f in reports for m in f['Models'] if m['Id']==name and m['Later'] is not None]
        aggregate[name]={k:sum(v[k] for v in vals) for k in ('Labels','Active','GrossR','NetR','AdverseActiveR','MissedPositiveR')}
    return dict(Study=STUDY,PriorArtifact=PRIOR,PriorSha256=PRIOR_SHA,MatchedScoredLabels=len(rows),
        OriginalLabels=30205,Families=len(reports),Population=old.POP,Generations=old.GENERATIONS,
        UniqueCandidateEvaluations=sum(m['UniqueCandidates'] for f in reports for m in f['Models']),
        SelectionExcludesLateMaturity=True,ExposedLater=True,AggregateLater=aggregate,Reports=reports,
        PortfolioEvaluated=False,IndependentConfirmation=False,Orders=0,CloudActivated=False)

def selftest():
    rows=[(0,'SELECTION','F',1,(1.,1.,1.,1.),(1.,-1.,1.,1.),1.,-2.),
          (0,'SELECTION','F',1,(1.,1.,1.,1.),(-1.,1.,1.,1.),3.,2.)]
    a=decision_metrics(rows,old.BASE);b=decision_metrics(rows,(0.,1.,0.,0.))
    old.need(a['AdverseActiveR']==2 and a['MissedPositiveR']==2 and a['MeanRegretR']==2 and b['MeanRegretR']==0,
        'UTILITY_REGRET_SYMMETRY')
    old.need(a['NetR']==-2 and b['NetR']==2,'UTILITY_ACTUAL_SIGN')
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('--archives',type=Path);a.add_argument('--output',type=Path);a.add_argument('--selftest',action='store_true');v=a.parse_args()
    selftest()
    if not v.selftest:
        result=evaluate(v.archives);v.output.write_text(json.dumps(result,indent=2)+'\n')
        print('GENETIC_ECONOMIC_UTILITY',result['UniqueCandidateEvaluations'],result['AggregateLater'],flush=True)
