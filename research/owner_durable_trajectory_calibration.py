"""Recover exact public development archives; summarize existing native results only."""
import argparse,hashlib,json,os,subprocess
from pathlib import Path
from decimal import Decimal as D, localcontext
from zipfile import ZipFile
from collections import defaultdict, Counter

SOURCE='8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4'
PINS={
'conditional-trajectory-public.zip':(46661823890,15495061979,'9f29b382faa23b0fcd6237ab7677d84911bcd02c4d5181662407ffab1ccc0cb3'),
'trajectory-geometry-S0-public.zip':(46666490126,15499436004,'4b32de1fc329bfbb9cb1112f1b9d4b0e1dec8a7aa286424ea8386b9a2e44431a'),
'trajectory-geometry-S1-public.zip':(46666490126,15497677319,'cdeb1c3344367de6c5df211fb9ac4df7045ccc340c044e73dda567709335e0ba'),
'trajectory-geometry-S2-public.zip':(46666490126,15499366157,'25810d96af60fcd0a930e78855e2d58f1fbe3b3a67a7e26f5f0669309b9009d9'),
'resource-S0.zip':(46669596943,15502490842,'1cd310c2c29bc2ae98ce3a4411a00399614d1748441f22ceac67552d00cbb280'),
'resource-S1.zip':(46669596943,15500903534,'7eb27cb6c4b73228da47669c37c034d4b607266605cbe669086d455ffb15ec3b'),
'resource-S2.zip':(46669596943,15501922155,'360a3acb7431c202666f2d0dff17906b050454ce1dbd4e4ffc6e0be6d19d7280'),
'decision-mark-S0.zip':(46678999222,15505437238,'87b345ef86fee515ad9d953c980f7fc75bdfb0bd9e34117d8a4d1751a524c54d'),
'decision-mark-S1.zip':(46678999222,15504278262,'35ce39afac85d26c93bdf61d277776e04229d18b4808420a7dd3dc8a375c2822'),
'decision-mark-S2.zip':(46678999222,15503058874,'cc0f3cc89bb39c739f3c9d7de314517116c7c1d11d62e71b151711d0e2050bf2')}
DAY=86400000
def need(test,reason):
    if not test:raise ValueError(reason)
def sha(p):
    with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def load(z,name):return json.loads(z.read(name),parse_float=D)
def save(p,obj):p.write_text(json.dumps(obj,default=str,indent=2)+'\n')
def recover(root):
    root.mkdir(parents=True,exist_ok=False)
    repo=os.environ['GITHUB_REPOSITORY'];need(repo=='mariancradulescu/mxm-quant-cloud','REPOSITORY')
    for name,(run,aid,digest) in PINS.items():
        meta=json.loads(subprocess.check_output(['gh','api',f'repos/{repo}/actions/artifacts/{aid}']))
        need(meta['id']==aid and not meta['expired'] and meta['workflow_run']['id']==run and meta['digest']=='sha256:'+digest,'ARTIFACT_METADATA '+name)
        with (root/name).open('xb') as f:subprocess.run(['gh','api',f'repos/{repo}/actions/artifacts/{aid}/zip'],stdout=f,check=True)
        need(sha(root/name)==digest,'ARCHIVE_SHA '+name)

def mark_summary(root,s):
    from .owner_decision_mark_trajectory import summarize
    path=root/f'decision-mark-S{s}.zip'
    with ZipFile(path) as z:
        d=load(z,'information.json')
        need(d['Study']=='OWNER_DECISION_MARK_TRAJECTORY_1' and d['SourceSha256']==SOURCE and
             d['ProtocolSha256']==hashlib.sha256(z.read('registered-plan.json')).hexdigest() and d['Stress']==D(s)/2 and
             d['CurrentCostFxConditionalNetProxyOnly'] and d['FirstSampledWitnessOnly'] and
             not d['PortfolioEvaluated'] and not d['FillProbabilityCertified'] and not d['ContinuousPathCertified'] and
             not d['IndependentConfirmation'] and d['Orders']==0 and not d['CloudActivated'],'MARK_SCOPE')
        summary={k:v for k,v in d.items() if k!='Daily'}
        summary['InformationSha256']=hashlib.sha256(z.read('information.json')).hexdigest()
    summary['Summaries']=summarize(d)
    return summary

def resource_rows(root,s):
    with ZipFile(root/f'resource-S{s}.zip') as z:
        d=load(z,'result.json');t=load(z,'resource-frontier-evidence.json')
        need(d['Study']=='MONETARY_RESOURCE_FRONTIER_1' and d['SourceSha256']==SOURCE and
             d['ProtocolSha256']==hashlib.sha256(z.read('registered-plan.json')).hexdigest() and d['Stress']==D(s)/2 and
             d['SharedCapitalEur']==300 and d['Orders']==0 and not d['CloudActivated'] and
             not d['IndependentConfirmationCertified'] and not d['EconomicPromotionCertified'],'RESOURCE_SCOPE')
        b=next(x for x in d['CommonBooks'] if x['Id']=='RESOURCE_FRONTIER_DISTRIBUTION')
        traces=next(x['Rows'] for x in t if x['Id']==b['Id'])
        key=lambda x:(x['At'],x['Symbol'],x['Family'],x['Side'],x['Units'])
        ix={key(x):x for x in traces};a={x['PositionId']:x for x in b['Details']['Admissions']}
        need(len(ix)==len(traces) and len(a)==len(b['Details']['Admissions']),'DUPLICATE_TRACE')
        out=[]
        for e in b['Details']['Episodes']:
            ad=a[e['PositionId']];x=ix[ad['DecisionAt'],e['Symbol'],e['Family'],e['Side'],ad['Units']]
            need(ad['FillAt']==e['OpenAt'] and ad['Symbol']==e['Symbol'] and ad['Side']==e['Side'] and
                 x['Payoff']['LatestEligibleObservationAt']<ad['DecisionAt']<e['OpenAt']<=e['CloseAt']<=e['ReconciledAt'] and
                 x['ReservedRiskEur']==e['ReservedRiskAtAdmissionEur'] and e['NetEur'] is not None,'EXACT_LIFECYCLE_BINDING')
            out.append((e,ad,x))
        need(len(out)==b['Result']['Closed'],'CLOSED_COUNT')
        return out,b['Result'],load(z,'registered-plan.json'),traces

def calibration(root,s):
    rows,result,plan,traces=resource_rows(root,s)
    same=[r for r in rows if r[0]['Units']==r[1]['Units']]
    resized=[r for r in rows if r[0]['Units']!=r[1]['Units']]
    def totals(rs):
        return dict(Count=len(rs),RealizedNetEur=sum(e['NetEur'] for e,a,x in rs),
            RealizedGrossEur=sum(e['GrossEur'] for e,a,x in rs),
            AdmissionForecastMeanSumEur=sum(x['Payoff']['NetMeanEur'] for e,a,x in rs),
            AdmissionForecastLowerSumEur=sum(x['Payoff']['NetLowerEur'] for e,a,x in rs),
            AdmissionForecastGrossSumEur=sum(x['Payoff']['GrossMeanEur'] for e,a,x in rs),
            PositiveCount=sum(e['NetEur']>0 for e,a,x in rs),
            ExplicitCostsEur=sum(e['ExplicitExecutionCostsEur'] for e,a,x in rs))
    # A descriptive comparison on fixed realized admissions only; not a new portfolio.
    evaluated=[]
    for e,a,x in sorted(same,key=lambda r:r[1]['DecisionAt']):
        at=a['DecisionAt'];f=x['Payoff'];risk=x['ReservedRiskEur']
        prior=[r for r in same if r[0]['ReconciledAt']<at and r[0]['Family']==e['Family'] and r[0]['Side']==e['Side']]
        local=[r for r in prior if r[0]['Symbol']==e['Symbol']]
        pool=local if len({r[0]['ReconciledAt']//DAY for r in local})>=3 else prior
        groups=defaultdict(list)
        for pe,pa,px in pool:
            pf=px['Payoff'];pr=px['ReservedRiskEur']
            groups[pe['ReconciledAt']//DAY].append(((pe['NetEur']-pf['NetMeanEur'])/pr,D(pe['NetEur']>0)-pf['ObservedPositiveNetFraction']))
        mass=D(len(groups)+3)
        delta=sum((sum(v[0] for v in g)/len(g) for g in groups.values()),D(0))/mass
        dp=sum((sum(v[1] for v in g)/len(g) for g in groups.values()),D(0))/mass
        base=f['NetMeanEur'];p=f['ObservedPositiveNetFraction']
        evaluated.append(dict(DecisionAt=at,PositionId=e['PositionId'],Family=e['Family'],Symbol=e['Symbol'],Side=e['Side'],
            Realized=e['NetEur'],Base=base,Adjusted=base+delta*risk,Probability=p,
            AdjustedProbability=max(D(0),min(D(1),p+dp)),PriorDays=len(groups),PriorCount=len(pool)))
    def score(rs):
        n=D(len(rs));need(n>0,'EMPTY_SCORE')
        def metric(name,p):
            return dict(MAE=sum(abs(r[name]-r['Realized']) for r in rs)/n,
                MSE=sum((r[name]-r['Realized'])**2 for r in rs)/n,
                Brier=sum((r[p]-D(r['Realized']>0))**2 for r in rs)/n,
                MeanPrediction=sum(r[name] for r in rs)/n)
        return dict(Count=len(rs),RealizedMean=sum(r['Realized'] for r in rs)/n,
            Original=metric('Base','Probability'),Adjusted=metric('Adjusted','AdjustedProbability'))
    clocks=defaultdict(list)
    for x in traces:clocks[x['At']].append(x['ResourceAllocation']['ExploredStates'])
    return dict(Scenario=s,Total=totals(rows),ExactVolume=totals(same),Resized=totals(resized),
        ResizedForecastScope='ORIGINAL_REQUESTED_VOLUME_ONLY_NOT_FILL_ESTIMATE',
        All=score(evaluated),Later=score([r for r in evaluated if r['DecisionAt']>=plan['EvaluationFrom']]),
        ExploredStatesByDecisionClock=dict(Counter(max(v) for v in clocks.values())),
        Rows=[dict(PositionId=e['PositionId'],Symbol=e['Symbol'],Family=e['Family'],Side=e['Side'],DecisionAt=a['DecisionAt'],
            FillAt=a['FillAt'],AvailableAt=e['ReconciledAt'],RequestedUnits=a['Units'],FilledUnits=e['Units'],
            AdmissionRiskEur=x['ReservedRiskEur'],FillRiskEur=e['ReservedRiskAtFillEur'],RealizedGrossEur=e['GrossEur'],
            RealizedNetEur=e['NetEur'],AdmissionPayoff=x['Payoff']) for e,a,x in rows],
        Prequential=evaluated,IndependentConfirmation=False,NewPortfolioEvaluated=False)

def verify(root):
    for name,(_,_,digest) in PINS.items():need(sha(root/name)==digest,'ARCHIVE_SHA '+name)
    with localcontext() as c:
        c.prec=50
        for s in range(3):
            save(root/f'decision-mark-S{s}-recovered-summary.json',mark_summary(root,s))
            save(root/f'resource-S{s}-calibration.json',calibration(root,s))
    save(root/'PROVENANCE.json',dict(Archives=PINS,NativeRunsRepeated=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False,
        Note='Full exact original ZIPs, including successful native output from failed Python summary. Reconciliation and prequential diagnostics are exposed development only.'))
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('stage',choices=['recover','verify']);p.add_argument('root',type=Path);a=p.parse_args()
    if a.stage=='recover':recover(a.root)
    verify(a.root)
