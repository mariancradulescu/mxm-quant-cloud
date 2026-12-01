"""Current decision-mark conditional economic information, not portfolio execution."""
import argparse,subprocess
from collections import defaultdict
from decimal import Decimal
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from . import owner_complementary_sources as parent
from . import owner_estate_staged_recovery as staged
REG=Path('research/decision_mark_trajectory_1.json')
OUT=Path('decision-mark-trajectory-public')
STUDY='OWNER_DECISION_MARK_TRAJECTORY_1'
def check():
    p=read(REG);base=parent.check()
    need(p['Study']==STUDY and p['Exposure']=='PROJECT_EXPOSED_CONDITIONAL_DEVELOPMENT' and
        p['SourceSha256']==base['SourceSha256'] and p['ParentProtocolSha256']==base['ParentProtocolSha256'] and
        (p['QuoteStepMs'],p['DecisionOffsetMs'],p['SamplingIntervalMs'])==(300000,15000,900000) and
        p['TrainingPhase']=='MATCHED_INTRAHOUR_PHASE' and p['HorizonSteps']==[3,12] and p['Masks']==[0,3] and
        p['Stresses']==[0,Decimal('.5'),1] and p['Pricing']=='CURRENT_TERMS_FX_CONDITIONAL_SAMPLED_MARK_NET_PROXY' and
        p['Ordering']=='FIRST_SAMPLED_WITNESS_ONLY' and p['PortfolioEvaluations']==p['SourceBrokerRequests']==p['Orders']==0 and
        not p['CloudActivated'] and not p['IndependentConfirmation'] and not p['EconomicPromotion'],'DECISION_MARK_REGISTRATION')
    return p
def summarize(result):
    rows=result['Daily'];keys=('Phase','Minute','Horizon','Side','Mask','Day','Symbol','Family')
    groups=defaultdict(dict)
    for r in rows:
        key=tuple(r[k] for k in keys);need(r['Model'] not in groups[key],'DECISION_MARK_DUPLICATE')
        groups[key][r['Model']]=r['Metrics']
    need(all(set(g)=={'EMPIRICAL','CONDITIONAL'} and g['EMPIRICAL']['Count']==g['CONDITIONAL']['Count'] for g in groups.values()),'DECISION_MARK_PAIRED')
    need(sum(g['EMPIRICAL']['Count'] for g in groups.values())==result['PairedModelEvaluations'],'DECISION_MARK_COUNTS')
    grouped=defaultdict(list)
    for key,g in groups.items():grouped[key[:5]].append((key,g))
    output=[]
    for key,rs in sorted(grouped.items()):
        metrics=[k for k in rs[0][1]['EMPIRICAL'] if k!='Count'];days=defaultdict(list)
        for k,g in rs:days[k[5]].append(g)
        def mean(v,metric,model):return sum((Decimal(g[model][metric])*g[model]['Count'] for g in v),Decimal(0))/Decimal(sum(g[model]['Count'] for g in v))
        def difference(v,metric):return mean(v,metric,'CONDITIONAL')-mean(v,metric,'EMPIRICAL')
        output.append(dict(zip(keys[:5],key),Observations=sum(g['EMPIRICAL']['Count'] for _,g in rs),Days=len(days),
            Symbols=len({k[6] for k,_ in rs}),Families=sorted({k[7] for k,_ in rs}),
            DayBalancedDelta={m:sum(difference(v,m) for v in days.values())/len(days) for m in metrics},
            DayBalancedEmpirical={m:sum(mean(v,m,'EMPIRICAL') for v in days.values())/len(days) for m in metrics},
            DayBalancedConditional={m:sum(mean(v,m,'CONDITIONAL') for v in days.values())/len(days) for m in metrics}))
    return output
def evaluate(work,cost):
    p=check();root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==p['SourceSha256'] and receipt['ProtocolSha256']==p['ParentProtocolSha256'],'DECISION_MARK_SOURCE')
    old=read(root/'plan.json');plan=dict(old,Study=STUDY);path=work/'decision-mark-plan.json';write(path,plan)
    OUT.mkdir();write(OUT/'registered-plan.json',plan)
    with (OUT/'progress.log').open('w') as log:
        proc=subprocess.Popen(['dotnet',parent.REPLAY,'--owner-decision-mark-trajectory',str(path),str(root/'source.json'),
            str(root/'verified-protection'),str(OUT/'information.json'),str(p['Stresses'][cost])],stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,'DECISION_MARK_NATIVE')
    result=read(OUT/'information.json')
    need(result['Study']==STUDY and result['SourceSha256']==p['SourceSha256'] and result['ProtocolSha256']==sha(path) and
        result['Stress']==p['Stresses'][cost] and result['CurrentCostFxConditionalNetProxyOnly'] and result['FirstSampledWitnessOnly'] and
        not result['FillProbabilityCertified'] and not result['ContinuousPathCertified'] and not result['PortfolioEvaluated'] and
        not result['IndependentConfirmation'] and result['Orders']==0 and not result['CloudActivated'],'DECISION_MARK_RESULT')
    write(OUT/'summary.json',dict(Study=STUDY,SourceSha256=p['SourceSha256'],ProtocolSha256=sha(path),InformationSha256=sha(OUT/'information.json'),
        Stress=result['Stress'],States=result['States'],ValidSidePairedHorizonLabels=result['ValidSidePairedHorizonLabels'],
        CandidateOffers=result['CandidateOffers'],PairedModelEvaluations=result['PairedModelEvaluations'],Missing=result['Missing'],
        Summaries=summarize(result),FirstSampledWitnessOnly=True,CurrentCostFxConditionalNetProxyOnly=True,
        Orders=0,SourceBrokerRequests=0,CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);a.add_argument('--cost',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.cost)
