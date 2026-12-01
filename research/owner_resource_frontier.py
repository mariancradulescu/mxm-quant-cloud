"""Selection-only common-book resource-frontier experiment; frozen controls."""
import argparse,os,subprocess
from decimal import Decimal
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_estate_staged_recovery as staged
from . import owner_estate_monetary_competition as estate
from .owner_pav1_market_time import REPLAY
REG=Path('research/monetary_resource_frontier_1.json')
OUT=Path('resource-frontier-public')
STUDY='MONETARY_RESOURCE_FRONTIER_1'
CONTROL='RECOVERED_DISTRIBUTION'
MODEL='RESOURCE_FRONTIER_DISTRIBUTION'
def variants(n):
    base=next(v for v in estate.variants(n) if v['Id']==CONTROL)
    return [dict(Id=MODEL,UniverseCount=n,Profile=dict(base['Profile'],UseResourceFrontierAllocation=True))]
def check():
    p=read(REG);estate.check()
    need(p['Study']==STUDY and p['Exposure']=='PROJECT_EXPOSED_CONDITIONAL_DEVELOPMENT' and
        p['Models']==[MODEL] and p['ControlId']==CONTROL and p['ControlRun']==46191491520 and p['ControlArtifact']==15283736752 and
        len(p['SourceSha256'])==len(p['ParentProtocolSha256'])==len(p['RegistrySha256'])==len(p['ControlSha256'])==64 and
        p['Stresses']==[0,Decimal('.5'),1] and p['CapitalEur']==300 and p['ActiveEvaluations']==p['CashControls']==3 and
        p['SearchWidth']==8 and p['FrontierLanes']==['LOWER_NET','LOWER_NET_PER_MARGIN','LOWER_NET_PER_TAIL_RISK_PROXY'] and
        p['FinalObjective']=='MAXIMUM_FEASIBLE_LOWER_NET' and not p['ReleaseAssumed'] and
        p['SourceBrokerRequests']==p['Orders']==0 and not p['CloudActivated'] and not p['IndependentConfirmation'] and not p['EconomicPromotion'],
        'RESOURCE_FRONTIER_REGISTRATION')
    return p
def evaluate(work,cost):
    p=check();root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==p['SourceSha256'] and receipt['ProtocolSha256']==p['ParentProtocolSha256'],'RESOURCE_FRONTIER_SOURCE')
    original=read(root/'plan.json');n=len(original['OriginalInstruments']);need(n==61,'RESOURCE_FRONTIER_SCOPE')
    verified_download(p['ControlArtifact'],p['ControlRun'],p['ControlSha256'],work/'control')
    control=read(work/'control'/f'S{cost}-result.json');control_plan=read(work/'control/registered-plan.json')
    need(control['Study']==estate.STUDY and control['SourceSha256']==p['SourceSha256'] and
        control['ProtocolSha256']==sha(work/'control/registered-plan.json') and control['Stress']==p['Stresses'][cost] and
        control['Orders']==0 and not control['CloudActivated'] and not control['IndependentConfirmationCertified'],
        'RESOURCE_FRONTIER_CONTROL_BINDING')
    base=next(v for v in control_plan['Variants'] if v['Id']==CONTROL)
    candidate=variants(n)[0];need(dict(candidate['Profile'],UseResourceFrontierAllocation=False)==
        dict(base['Profile'],UseResourceFrontierAllocation=False) and candidate['UniverseCount']==base['UniverseCount'],
        'RESOURCE_FRONTIER_SELECTION_ONLY')
    registry=estate.risk.restore_registry(work,estate.check())
    need(sha(registry)==p['RegistrySha256']==read(work/'control'/f'S{cost}-registry-binding.json')['RegistrySha256'],
        'RESOURCE_FRONTIER_SAME_REGISTRY')
    plan=dict(original,Study=STUDY,Variants=[candidate]);path=work/'resource-frontier-plan.json';write(path,plan)
    need(all(plan[k]==control_plan[k] for k in ('Start','SelectionFrom','EvaluationFrom','End','OriginalInstruments','EvidenceManifestSha256')),
        'RESOURCE_FRONTIER_SAME_CLOCKS')
    OUT.mkdir();write(OUT/'registered-plan.json',plan);out=work/'result';out.mkdir()
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS='1',MXM_ECONOMIC_PAIRED_DISTRIBUTION='1',MXM_ECONOMIC_COMPACT_REGISTRY='1',
        MXM_ECONOMIC_COMPACT_PATH='1',MXM_ECONOMIC_STREAM_REGISTRY='1',MXM_ECONOMIC_COMPACT_OBSERVER='1',
        MXM_ECONOMIC_COMPACT_COMMON_BOOKS='1',MXM_ECONOMIC_MAPPED_PROTECTION='1',MXM_ECONOMIC_COMPACT_CLOCK_INDEX='1',
        DOTNET_GCHeapHardLimit='0x280000000')
    with (OUT/'progress.log').open('w') as log:
        proc=subprocess.Popen(['dotnet',REPLAY,'--owner-path-distribution',str(path),str(root/'source.json'),str(out),
            str(root/'verified-protection'),str(p['Stresses'][cost]),str(registry)],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,'RESOURCE_FRONTIER_NATIVE')
    result=read(out/'result.json')
    need(result['Study']==STUDY and result['SourceSha256']==p['SourceSha256'] and result['ProtocolSha256']==sha(path) and
        result['SharedPortfolioEvaluations']==2 and result['SharedCapitalEur']==300 and result['Orders']==0 and not result['CloudActivated'] and
        not result['IndependentConfirmationCertified'] and not result['EconomicPromotionCertified'],'RESOURCE_FRONTIER_RESULT')
    traces=read(out/'resource-frontier-evidence.json')
    for b in traces:
        for x in b['Rows']:
            a=x['ResourceAllocation']
            need(not a['ReleaseAssumed'] and a['ConditionalDifferenceEur']>=0 and a['SelectedSetLowerNetEur']>=a['BestRetainedWithoutSymbolEur'] and
                a['ExploredStates']>0,'RESOURCE_FRONTIER_TRACE')
    fields=('Closed','ClosedGrossEur','ClosedNetEur','AllTerminalNetEur','UnknownEquityClocks','SampledDrawdown',
        'Hard21AllFullRegisteredWeeks','CommissionEur','SpreadEur','SlippageEur','ConversionEur','FundingSettlementsEur')
    def describe(b):return dict(Id=b['Id'],Result={k:b['Result'].get(k) for k in fields},Later=b['HeldOutMonetary'])
    baseline=next(b for b in control['CommonBooks'] if b['Id']==CONTROL)
    for name in ('result.json','holding-valuation-gaps.json','persistent-risk-audit.json','resource-frontier-evidence.json'):
        (OUT/name).write_bytes((out/name).read_bytes())
    write(OUT/'summary.json',dict(Study=STUDY,Stress=result['Stress'],SourceSha256=p['SourceSha256'],RegistrySha256=sha(registry),
        ProtocolSha256=sha(path),Control=describe(baseline),Alternatives=[describe(b) for b in result['CommonBooks']],
        AllocationReceipts=sum(len(b['Rows']) for b in traces),ControlReplayed=False,ReleaseAssumed=False,
        Orders=0,SourceBrokerRequests=0,CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);a.add_argument('--cost',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.cost)
