"""Compare mechanism-specific natural clocks against both frozen observer controls."""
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
REG=Path('research/monetary_mechanism_observer_1.json')
OUT=Path('mechanism-observer-calibration-public')
STUDY='MONETARY_MECHANISM_OBSERVER_1'
CONTROL='RESOURCE_FRONTIER_DISTRIBUTION'
MODEL='MECHANISM_OBSERVER_DISTRIBUTION'
def variants(n):
    base=parent.variants(n)[0]
    return [dict(Id=MODEL,UniverseCount=n,Profile=dict(base['Profile'],UseMechanismOpportunityObservationClock=True))]
def check():
    p=read(REG);base=parent.check()
    need(p['Study']==STUDY and p['Exposure']=='PROJECT_EXPOSED_CONDITIONAL_DEVELOPMENT' and
        all(p[k]==base[k] for k in ('SourceSha256','ParentProtocolSha256','RegistrySha256','Stresses','CapitalEur')) and
        p['Models']==[MODEL] and p['ControlId']==CONTROL and p['ControlRun']==46669596943 and len(p['ControlArtifacts'])==3 and
        p['ObservationClock']=='ONE_NATIVE_PHASE_PER_FAMILY_SYMBOL_HOUR' and p['Phases']==12 and p['RotatingRun']==46750801776 and len(p['RotatingArtifacts'])==3 and p['ActiveEvaluations']==p['CashControls']==3 and
        p['SourceBrokerRequests']==p['Orders']==0 and not p['CloudActivated'] and not p['IndependentConfirmation'] and not p['EconomicPromotion'],
        'MECHANISM_OBSERVER_REGISTRATION')
    return p
def evaluate(work,cost):
    p=check();root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==p['SourceSha256'] and receipt['ProtocolSha256']==p['ParentProtocolSha256'],'MECHANISM_OBSERVER_SOURCE')
    original=read(root/'plan.json');n=len(original['OriginalInstruments']);need(n==61,'MECHANISM_OBSERVER_SCOPE')
    pin=p['ControlArtifacts'][cost];verified_download(pin['Id'],p['ControlRun'],pin['Sha256'],work/'control')
    control=read(work/'control/result.json');cp=read(work/'control/registered-plan.json');cs=read(work/'control/summary.json')
    need(control['Study']==parent.STUDY and control['SourceSha256']==p['SourceSha256'] and control['ProtocolSha256']==sha(work/'control/registered-plan.json') and
        control['Stress']==p['Stresses'][cost] and control['Orders']==0 and not control['CloudActivated'] and not control['IndependentConfirmationCertified'],
        'MECHANISM_OBSERVER_CONTROL_BINDING')
    rp=p['RotatingArtifacts'][cost];verified_download(rp['Id'],p['RotatingRun'],rp['Sha256'],work/'rotating-control')
    rotating=read(work/'rotating-control/result.json');rotplan=read(work/'rotating-control/registered-plan.json')
    need(rotating['Study']=='MONETARY_ROTATING_OBSERVER_1' and rotating['SourceSha256']==p['SourceSha256'] and
        rotating['ProtocolSha256']==sha(work/'rotating-control/registered-plan.json') and
        rotating['Stress']==p['Stresses'][cost] and rotating['Orders']==0 and not rotating['CloudActivated'] and
        not rotating['IndependentConfirmationCertified'] and
        all(rotplan[k]==cp[k] for k in ('Start','SelectionFrom','EvaluationFrom','End','OriginalInstruments','EvidenceManifestSha256')),
        'MECHANISM_OBSERVER_ROTATING_CONTROL')
    rotprofile=next(v['Profile'] for v in rotplan['Variants'] if v['Id']=='ROTATING_OBSERVER_DISTRIBUTION')
    need(rotprofile.get('UseRotatingOpportunityObservationClock') is True and
        dict(rotprofile,UseRotatingOpportunityObservationClock=False)==dict(cp['Variants'][0]['Profile'],UseRotatingOpportunityObservationClock=False),
        'MECHANISM_OBSERVER_ROTATING_PROFILE')
    base=next(v for v in cp['Variants'] if v['Id']==CONTROL);candidate=variants(n)[0]
    need(dict(base['Profile'],UseMechanismOpportunityObservationClock=False)==dict(candidate['Profile'],UseMechanismOpportunityObservationClock=False) and
        base['UniverseCount']==candidate['UniverseCount'],'MECHANISM_OBSERVER_ONLY_CLOCK_AXIS')
    registry=estate.risk.restore_registry(work,estate.check());need(sha(registry)==p['RegistrySha256']==cs['RegistrySha256'],'MECHANISM_OBSERVER_REGISTRY')
    plan=dict(original,Study=STUDY,Variants=[candidate]);path=work/'mechanism-observer-plan.json';write(path,plan)
    need(all(plan[k]==cp[k] for k in ('Start','SelectionFrom','EvaluationFrom','End','OriginalInstruments','EvidenceManifestSha256')),'MECHANISM_OBSERVER_CLOCKS')
    OUT.mkdir();write(OUT/'registered-plan.json',plan);out=work/'result';out.mkdir()
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS='1',MXM_ECONOMIC_PAIRED_DISTRIBUTION='1',MXM_ECONOMIC_COMPACT_REGISTRY='1',
        MXM_ECONOMIC_COMPACT_PATH='1',MXM_ECONOMIC_STREAM_REGISTRY='1',MXM_ECONOMIC_COMPACT_OBSERVER='1',
        MXM_ECONOMIC_COMPACT_COMMON_BOOKS='1',MXM_ECONOMIC_MAPPED_PROTECTION='1',MXM_ECONOMIC_COMPACT_CLOCK_INDEX='1',
        DOTNET_GCHeapHardLimit='0x280000000')
    with (OUT/'progress.log').open('w') as log:
        proc=subprocess.Popen(['dotnet',REPLAY,'--owner-path-distribution',str(path),str(root/'source.json'),str(out),
            str(root/'verified-protection'),str(p['Stresses'][cost]),str(registry)],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,'MECHANISM_OBSERVER_NATIVE')
    result=read(out/'result.json')
    need(result['Study']==STUDY and result['SourceSha256']==p['SourceSha256'] and result['ProtocolSha256']==sha(path) and
        result['SharedPortfolioEvaluations']==2 and result['SharedCapitalEur']==300 and result['Orders']==0 and not result['CloudActivated'] and
        not result['IndependentConfirmationCertified'] and not result['EconomicPromotionCertified'],'MECHANISM_OBSERVER_RESULT')
    traces=read(out/'resource-frontier-evidence.json')
    for b in traces:
        for x in b['Rows']:
            need(not x['ResourceAllocation']['ReleaseAssumed'],'MECHANISM_OBSERVER_TRACE')
    def describe_observer(r):
        observer=r['ObserverReceipts'][0]['Report'];labels=observer['Labels'];counts=observer['Counts']
        need(observer['CountedAsSharedBookRoundTrips']==False and observer['IndependentSamples']==False and
            len(labels)==counts.get('MATURED_RECONCILED_LABEL',0) and
            len({l['PositionId'] for l in labels})==len(labels) and all(l['DecisionAt']<l['ClosedAt']<=l['AvailableAt'] for l in labels),
            'MECHANISM_OBSERVER_LABEL_BINDING')
        from collections import Counter
        return dict(Labels=len(labels),Families=len({x['Family'] for x in labels}),Symbols=len({x['Symbol'] for x in labels}),
            LabelClockPhases=dict(Counter(str((x['DecisionAt']%3600000)//300000) for x in labels)),
            LabelCountsByFamily=dict(Counter(x['Family'] for x in labels)),Counts=counts,
            RightCensored=observer['RightCensoredEpisodes'],Observation=observer['Observation'],
            LaterLabels=sum(x['DecisionAt']>=plan['EvaluationFrom'] for x in labels))
    oldobs=describe_observer(control);newobs=describe_observer(result)
    rotobs=describe_observer(rotating)
    need(rotobs['Observation']=='ROTATING_HOURLY_BUDGET_M5_PHASE_V1','MECHANISM_OBSERVER_ROTATION_SCOPE')
    def key(l):return l['Symbol'],l['Family'],l['Side'],l['DecisionAt']
    families={}
    observed=[{key(l):l for l in d['ObserverReceipts'][0]['Report']['Labels']} for d in (control,rotating,result)]
    for k in observed[2]:
        if k in observed[0]:need(observed[2][k]==observed[0][k],'MECHANISM_FIXED_SHARED_IDENTITY')
        if k in observed[1]:need(observed[2][k]==observed[1][k],'MECHANISM_ROTATING_SHARED_IDENTITY')
    for f in sorted({k[1] for ix in observed for k in ix}):
        fixed,rot,new=({k for k in ix if k[1]==f} for ix in observed)
        families[f]=dict(Fixed=len(fixed),Rotating=len(rot),Mechanism=len(new),SharedWithFixed=len(new&fixed),
            SharedWithRotating=len(new&rot),NewToBoth=len(new-fixed-rot))

    need(newobs['Observation']=='MECHANISM_NATIVE_PHASE_V1' and set(oldobs['LabelClockPhases'])=={'0'},'MECHANISM_OBSERVER_CLOCK_SCOPE')
    fields=('Closed','ClosedGrossEur','ClosedNetEur','AllTerminalNetEur','UnknownEquityClocks','SampledDrawdown',
        'Hard21AllFullRegisteredWeeks','CommissionEur','SpreadEur','SlippageEur','ConversionEur','FundingSettlementsEur')
    def describe(b):return dict(Id=b['Id'],Result={k:b['Result'].get(k) for k in fields},Later=b['HeldOutMonetary'])
    baseline=next(b for b in control['CommonBooks'] if b['Id']==CONTROL)
    for name in ('result.json','holding-valuation-gaps.json','persistent-risk-audit.json','resource-frontier-evidence.json'):
        (OUT/name).write_bytes((out/name).read_bytes())
    write(OUT/'summary.json',dict(Study=STUDY,Stress=result['Stress'],SourceSha256=p['SourceSha256'],RegistrySha256=sha(registry),
        ProtocolSha256=sha(path),Control=describe(baseline),Alternatives=[describe(b) for b in result['CommonBooks']],
        ObserverControl=oldobs,ObserverRotatingControl=rotobs,ObserverAlternative=newobs,
        RotatingControl=describe(next(b for b in rotating['CommonBooks'] if b['Id']=='ROTATING_OBSERVER_DISTRIBUTION')),
        FamilySupport=families,
        ControlReplayed=False,RotatingControlReplayed=False,Orders=0,SourceBrokerRequests=0,CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False))
    read(OUT/'summary.json')
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);a.add_argument('--cost',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.cost)
