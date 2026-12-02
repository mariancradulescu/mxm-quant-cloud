"""Rotate the observer schedule without increasing its scheduled hourly budget."""
import argparse,os,subprocess
from decimal import Decimal as D
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_resource_frontier as parent
from . import owner_estate_staged_recovery as staged
from . import owner_estate_monetary_competition as estate
from .owner_pav1_market_time import REPLAY
REG=Path('research/monetary_rotating_observer_1.json')
OUT=Path('rotating-observer-calibration-public')
STUDY='MONETARY_ROTATING_OBSERVER_1'
CONTROL='RESOURCE_FRONTIER_DISTRIBUTION'
MODEL='ROTATING_OBSERVER_DISTRIBUTION'
def variants(n):
    base=parent.variants(n)[0]
    return [dict(Id=MODEL,UniverseCount=n,Profile=dict(base['Profile'],UseRotatingOpportunityObservationClock=True))]
def check():
    p=read(REG);base=parent.check()
    need(p['Study']==STUDY and p['Exposure']=='PROJECT_EXPOSED_CONDITIONAL_DEVELOPMENT' and
        all(p[k]==base[k] for k in ('SourceSha256','ParentProtocolSha256','RegistrySha256','Stresses','CapitalEur')) and
        p['Models']==[MODEL] and p['ControlId']==CONTROL and p['ControlRun']==46669596943 and len(p['ControlArtifacts'])==3 and
        p['ObservationClock']=='ONE_ROTATING_M5_PHASE_PER_SYMBOL_HOUR' and p['Phases']==12 and p['ActiveEvaluations']==p['CashControls']==3 and
        p['SourceBrokerRequests']==p['Orders']==0 and not p['CloudActivated'] and not p['IndependentConfirmation'] and not p['EconomicPromotion'],
        'ROTATING_OBSERVER_REGISTRATION')
    return p
def evaluate(work,cost):
    p=check();root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==p['SourceSha256'] and receipt['ProtocolSha256']==p['ParentProtocolSha256'],'ROTATING_OBSERVER_SOURCE')
    original=read(root/'plan.json');n=len(original['OriginalInstruments']);need(n==61,'ROTATING_OBSERVER_SCOPE')
    pin=p['ControlArtifacts'][cost];verified_download(pin['Id'],p['ControlRun'],pin['Sha256'],work/'control')
    control=read(work/'control/result.json');cp=read(work/'control/registered-plan.json');cs=read(work/'control/summary.json')
    need(control['Study']==parent.STUDY and control['SourceSha256']==p['SourceSha256'] and control['ProtocolSha256']==sha(work/'control/registered-plan.json') and
        control['Stress']==p['Stresses'][cost] and control['Orders']==0 and not control['CloudActivated'] and not control['IndependentConfirmationCertified'],
        'ROTATING_OBSERVER_CONTROL_BINDING')
    base=next(v for v in cp['Variants'] if v['Id']==CONTROL);candidate=variants(n)[0]
    need(dict(base['Profile'],UseRotatingOpportunityObservationClock=False)==dict(candidate['Profile'],UseRotatingOpportunityObservationClock=False) and
        base['UniverseCount']==candidate['UniverseCount'],'ROTATING_OBSERVER_ONLY_CLOCK_AXIS')
    registry=estate.risk.restore_registry(work,estate.check());need(sha(registry)==p['RegistrySha256']==cs['RegistrySha256'],'ROTATING_OBSERVER_REGISTRY')
    plan=dict(original,Study=STUDY,Variants=[candidate]);path=work/'rotating-observer-plan.json';write(path,plan)
    need(all(plan[k]==cp[k] for k in ('Start','SelectionFrom','EvaluationFrom','End','OriginalInstruments','EvidenceManifestSha256')),'ROTATING_OBSERVER_CLOCKS')
    OUT.mkdir();write(OUT/'registered-plan.json',plan);out=work/'result';out.mkdir()
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS='1',MXM_ECONOMIC_PAIRED_DISTRIBUTION='1',MXM_ECONOMIC_COMPACT_REGISTRY='1',
        MXM_ECONOMIC_COMPACT_PATH='1',MXM_ECONOMIC_STREAM_REGISTRY='1',MXM_ECONOMIC_COMPACT_OBSERVER='1',
        MXM_ECONOMIC_COMPACT_COMMON_BOOKS='1',MXM_ECONOMIC_MAPPED_PROTECTION='1',MXM_ECONOMIC_COMPACT_CLOCK_INDEX='1',
        DOTNET_GCHeapHardLimit='0x280000000')
    with (OUT/'progress.log').open('w') as log:
        proc=subprocess.Popen(['dotnet',REPLAY,'--owner-path-distribution',str(path),str(root/'source.json'),str(out),
            str(root/'verified-protection'),str(p['Stresses'][cost]),str(registry)],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,'ROTATING_OBSERVER_NATIVE')
    result=read(out/'result.json')
    need(result['Study']==STUDY and result['SourceSha256']==p['SourceSha256'] and result['ProtocolSha256']==sha(path) and
        result['SharedPortfolioEvaluations']==2 and result['SharedCapitalEur']==300 and result['Orders']==0 and not result['CloudActivated'] and
        not result['IndependentConfirmationCertified'] and not result['EconomicPromotionCertified'],'ROTATING_OBSERVER_RESULT')
    traces=read(out/'resource-frontier-evidence.json')
    for b in traces:
        for x in b['Rows']:
            need(not x['ResourceAllocation']['ReleaseAssumed'],'ROTATING_OBSERVER_TRACE')
    def describe_observer(r):
        observer=r['ObserverReceipts'][0]['Report'];labels=observer['Labels'];counts=observer['Counts']
        need(observer['CountedAsSharedBookRoundTrips']==False and observer['IndependentSamples']==False and
            len(labels)==counts.get('MATURED_RECONCILED_LABEL',0) and
            len({l['PositionId'] for l in labels})==len(labels) and all(l['DecisionAt']<l['ClosedAt']<=l['AvailableAt'] for l in labels),
            'ROTATING_OBSERVER_LABEL_BINDING')
        from collections import Counter
        return dict(Labels=len(labels),Families=len({x['Family'] for x in labels}),Symbols=len({x['Symbol'] for x in labels}),
            LabelClockPhases=dict(Counter(str((x['DecisionAt']%3600000)//300000) for x in labels)),
            LabelCountsByFamily=dict(Counter(x['Family'] for x in labels)),Counts=counts,
            RightCensored=observer['RightCensoredEpisodes'],Observation=observer['Observation'],
            LaterLabels=sum(x['DecisionAt']>=plan['EvaluationFrom'] for x in labels))
    oldobs=describe_observer(control);newobs=describe_observer(result)
    need(newobs['Observation']=='ROTATING_HOURLY_BUDGET_M5_PHASE_V1' and set(oldobs['LabelClockPhases'])=={'0'},'ROTATING_OBSERVER_CLOCK_SCOPE')
    fields=('Closed','ClosedGrossEur','ClosedNetEur','AllTerminalNetEur','UnknownEquityClocks','SampledDrawdown',
        'Hard21AllFullRegisteredWeeks','CommissionEur','SpreadEur','SlippageEur','ConversionEur','FundingSettlementsEur')
    def describe(b):return dict(Id=b['Id'],Result={k:b['Result'].get(k) for k in fields},Later=b['HeldOutMonetary'])
    baseline=next(b for b in control['CommonBooks'] if b['Id']==CONTROL)
    for name in ('result.json','holding-valuation-gaps.json','persistent-risk-audit.json','resource-frontier-evidence.json'):
        (OUT/name).write_bytes((out/name).read_bytes())
    write(OUT/'summary.json',dict(Study=STUDY,Stress=result['Stress'],SourceSha256=p['SourceSha256'],RegistrySha256=sha(registry),
        ProtocolSha256=sha(path),Control=describe(baseline),Alternatives=[describe(b) for b in result['CommonBooks']],
        ObserverControl=oldobs,ObserverAlternative=newobs,
        ControlReplayed=False,Orders=0,SourceBrokerRequests=0,CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);a.add_argument('--cost',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.cost)
