"""Paired and natural-support conditional path study on pinned exposed history."""
import argparse
from collections import defaultdict
from decimal import Decimal
from pathlib import Path
import subprocess
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from . import owner_complementary_sources as parent
from . import owner_estate_staged_recovery as staged

REG=Path('research/conditional_trajectory_1.json')
OUT=Path('conditional-trajectory-public')
STUDY='OWNER_CONDITIONAL_TRAJECTORY_1'
MASKS=[0,3,4,7]

def check():
    p=read(REG);base=parent.check()
    need(p['Study']==STUDY and p['ParentStudy']==base['Study'] and p['SourceSha256']==base['SourceSha256'] and
        p['ParentProtocolSha256']==base['ParentProtocolSha256'] and p['Exposure']=='PROJECT_EXPOSED_CONDITIONAL_DEVELOPMENT' and
        p['Masks']==MASKS and p['HorizonBars']==[1,2] and p['Support']==['NATURAL','COMMON'] and
        p['Method']=='DAY_BALANCED_EMPIRICAL_JOINT_PATH_KERNEL_HALF_SHRINKAGE' and
        (p['MaximumRows'],p['LookbackDays'],p['PilotMinimumRows'],p['PilotMinimumDays'])==(72,8,12,3) and
        p['Quantiles']==[Decimal('.1'),Decimal('.5'),Decimal('.9')] and
        p['BoundaryPairs']==[[Decimal('.5'),Decimal('.5')],[1,Decimal('.5')],[Decimal('.5'),1],[1,1]] and
        p['SameBarOrder']=='AMBIGUOUS' and p['PortfolioEvaluations']==p['SourceBrokerRequests']==p['Orders']==0 and
        not any(p[k] for k in ('EconomicPolicyChanged','CloudActivated','IndependentConfirmation','EconomicPromotion')),
        'TRAJECTORY_REGISTRATION')
    return p

def summarize(result):
    groups=defaultdict(list)
    for r in result['Daily']:
        groups[(r['Phase'],r['Horizon'],r['Support'],r['Mask'],r['Model'])].append(r)
    rows=[]
    for key,rs in sorted(groups.items()):
        phase,h,support,mask,model=key
        ref=groups[(phase,h,support,7 if support=='COMMON' else mask,'EMPIRICAL')]
        indexed={(r['Day'],r['Symbol']):r['Metrics'] for r in ref}
        need(len(indexed)==len(ref)==len(rs),'TRAJECTORY_PAIRED_SUPPORT')
        need(all(indexed[(r['Day'],r['Symbol'])]['Count']==r['Metrics']['Count'] for r in rs),'TRAJECTORY_PAIRED_COUNTS')
        metrics=[k for k in rs[0]['Metrics'] if k!='Count']
        byday=defaultdict(list)
        for r in rs:byday[r['Day']].append(r)
        count=sum(r['Metrics']['Count'] for r in rs)
        def aggregate(key,subset,weighted):
            return sum(r['Metrics'][key]*(r['Metrics']['Count'] if weighted else 1) for r in subset)/sum(r['Metrics']['Count'] if weighted else 1 for r in subset)
        def delta(k,subset):
            return sum((r['Metrics'][k]-indexed[(r['Day'],r['Symbol'])][k])*r['Metrics']['Count'] for r in subset)/sum(r['Metrics']['Count'] for r in subset)
        def day_delta(k,subset):
            days=defaultdict(list)
            for r in subset:days[r['Day']].append(r)
            return sum(delta(k,v) for v in days.values())/len(days)
        days=sorted(byday); symbols=sorted({r['Symbol'] for r in rs})
        sensitivity={}
        for k in ('TerminalPinball','UpPinball','DownPinball','LongTouchBrier','ShortTouchBrier'):
            dd=[day_delta(k,[r for r in rs if r['Day']!=d]) for d in days] if len(days)>1 else []
            ss=[day_delta(k,[r for r in rs if r['Symbol']!=s]) for s in symbols] if len(symbols)>1 else []
            sensitivity[k]=dict(OmitOneDay=[min(dd),max(dd)] if dd else None,OmitOneSymbol=[min(ss),max(ss)] if ss else None)
        rows.append(dict(Phase=phase,Horizon=h,Support=support,Mask=mask,Model=model,Observations=count,Days=len(days),Symbols=len(symbols),
            ObservationWeighted={k:aggregate(k,rs,True) for k in metrics},
            DayBalanced={k:sum(aggregate(k,v,True) for v in byday.values())/len(byday) for k in metrics},
            ObservationWeightedDeltaVsEmpirical={k:delta(k,rs) for k in metrics},
            DayBalancedDeltaVsEmpirical={k:day_delta(k,rs) for k in metrics},Sensitivity=sensitivity))
    return rows

def evaluate(work):
    p=check();root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==p['SourceSha256'] and receipt['ProtocolSha256']==p['ParentProtocolSha256'],'TRAJECTORY_SOURCE_IDENTITY')
    old=read(root/'plan.json');names=read(Path('research/pav1_market_time_fx_1.json'))['Instruments']
    need(len(names)==25 and len(old['OriginalInstruments'])==61 and set(names)<=set(old['OriginalInstruments']),'TRAJECTORY_SOURCE_UNIVERSE')
    plan=dict(old,Study=STUDY,OriginalInstruments=names,Variants=parent.variants());path=work/'trajectory-plan.json';write(path,plan)
    OUT.mkdir();write(OUT/'registered-plan.json',plan)
    with (OUT/'progress.log').open('w') as log:
        proc=subprocess.Popen(['dotnet',parent.REPLAY,'--owner-conditional-trajectory',str(path),str(root/'source.json'),str(OUT/'information.json')],
            stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,'TRAJECTORY_NATIVE')
    result=read(OUT/'information.json')
    need(result['Study']==STUDY and result['SourceSha256']==p['SourceSha256'] and result['ProtocolSha256']==sha(path) and
        result['Masks']==MASKS and result['Horizons']==[1,2] and result['PriceProxyOnly'] and result['SameBarOrderUnresolved'] and
        not result['PortfolioEvaluated'] and not result['IndependentConfirmation'] and result['Orders']==0 and not result['CloudActivated'],
        'TRAJECTORY_RESULT_BINDING')
    rows=summarize(result);need(rows and result['ValidLabels']>0,'TRAJECTORY_AUTHENTIC_SUPPORT')
    write(OUT/'summary.json',dict(Study=STUDY,RegistrationSha256=sha(REG),SourceSha256=p['SourceSha256'],
        ProtocolSha256=sha(path),InformationSha256=sha(OUT/'information.json'),States=result['States'],
        ValidLabels=result['ValidLabels'],Missing=result['Missing'],Summaries=rows,
        PortfolioEvaluations=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False))

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work)
