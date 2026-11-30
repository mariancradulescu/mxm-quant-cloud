"""Evaluate conditional multi-timeframe discrimination and paired family ranking."""
import argparse,os,subprocess
from decimal import Decimal
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_estate_staged_recovery as staged
from . import owner_estate_monetary_competition as estate
from .owner_pav1_market_time import REPLAY
REG=Path('research/monetary_common_asymmetric_management_1.json')
OUT=Path('common-asymmetric-management-public')
def variants(n):
    control=next(v for v in estate.variants(n) if v['Id']=='RECOVERED_FAMILIES')
    return [dict(Id=m,UniverseCount=n,Profile=dict(control['Profile'],LifecycleEstimator='HIERARCHICAL_CONTEXT',UseCompetitiveAsymmetricManagement=True))
        for m in ('COMMON_ASYMMETRIC_MANAGEMENT',)]
def check():
    p=read(REG);estate.check()
    need(p['Study']=='MONETARY_COMMON_ASYMMETRIC_MANAGEMENT_1' and p['Models']==[v['Id'] for v in variants(61)] and
        p['Stresses']==[0,Decimal('.5'),1] and p['CapitalEur']==300 and p['ActiveEvaluations']==3 and p['CashControls']==3 and
        p['ControlRun']==46191491520 and p['ControlArtifact']==15283736752 and len(p['ControlSha256'])==64 and
        p['Orders']==0 and not p['CloudActivated'] and not p['IndependentConfirmation'],'COMMON_ASYMMETRIC_MANAGEMENT_REGISTRATION')
    return p
def evaluate(work,cost):
    p=check();root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==p['SourceSha256'] and receipt['ProtocolSha256']==p['ParentProtocolSha256'],'COMMON_ASYMMETRIC_MANAGEMENT_SOURCE')
    original=read(root/'plan.json');n=len(original['OriginalInstruments']);need(n==61,'COMMON_ASYMMETRIC_MANAGEMENT_SCOPE')
    verified_download(p['ControlArtifact'],p['ControlRun'],p['ControlSha256'],work/'control')
    control=read(work/'control'/f'S{cost}-result.json')
    need(control['SourceSha256']==p['SourceSha256'] and control['Stress']==p['Stresses'][cost] and
        control['ProtocolSha256']==sha(work/'control/registered-plan.json') and control['Orders']==0 and not control['CloudActivated'],
        'COMMON_ASYMMETRIC_MANAGEMENT_CONTROL')
    h=p['HierarchyArtifacts'][cost];verified_download(h['Id'],p['HierarchyRun'],h['Sha256'],work/'hierarchy-control')
    hierarchy=read(work/'hierarchy-control/result.json')
    need(hierarchy['Study']=='MONETARY_HIERARCHICAL_OPPORTUNITY_1' and hierarchy['SourceSha256']==p['SourceSha256'] and
        hierarchy['ProtocolSha256']==sha(work/'hierarchy-control/registered-plan.json') and hierarchy['Stress']==p['Stresses'][cost] and
        hierarchy['Orders']==0 and not hierarchy['CloudActivated'],'HIERARCHICAL_DIRECT_CONTROL_BINDING')
    registry=estate.risk.restore_registry(work,estate.check())
    plan=dict(original,Study=p['Study'],Variants=variants(n));path=work/'hierarchical-plan.json';write(path,plan)
    OUT.mkdir();write(OUT/'registered-plan.json',plan)
    out=work/'result';out.mkdir()
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS='1',MXM_ECONOMIC_PAIRED_DISTRIBUTION='1',MXM_ECONOMIC_COMPACT_REGISTRY='1',
        MXM_ECONOMIC_COMPACT_PATH='1',MXM_ECONOMIC_STREAM_REGISTRY='1',MXM_ECONOMIC_COMPACT_OBSERVER='1',MXM_ECONOMIC_COMPACT_COMMON_BOOKS='1',MXM_ECONOMIC_MAPPED_PROTECTION='1',MXM_ECONOMIC_COMPACT_CLOCK_INDEX='1',DOTNET_GCHeapHardLimit='0x280000000')
    with (OUT/'progress.log').open('w') as log:
        proc=subprocess.Popen(['dotnet',REPLAY,'--owner-path-distribution',str(path),str(root/'source.json'),str(out),
            str(root/'verified-protection'),str(p['Stresses'][cost]),str(registry)],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,'COMMON_ASYMMETRIC_MANAGEMENT_NATIVE_EXECUTION')
    result=read(out/'result.json')
    need(result['Study']==p['Study'] and result['SourceSha256']==p['SourceSha256'] and result['ProtocolSha256']==sha(path) and
        result['SharedPortfolioEvaluations']==2 and result['Orders']==0 and not result['CloudActivated'] and
        not result['IndependentConfirmationCertified'],'COMMON_ASYMMETRIC_MANAGEMENT_RESULT')
    baseline=next(b['Result'] for b in control['CommonBooks'] if b['Id']=='RECOVERED_FAMILIES')
    fields=('Closed','ClosedGrossEur','ClosedNetEur','AllTerminalNetEur','UnknownEquityClocks','SampledDrawdown',
        'Hard21AllFullRegisteredWeeks','CommissionEur','SpreadEur','SlippageEur','ConversionEur','FundingSettlementsEur')
    hierarchy_baseline=next(b['Result'] for b in hierarchy['CommonBooks'] if b['Id']=='HIERARCHICAL_CONTEXT')
    rows=[]
    for b in result['CommonBooks']:
        row=dict(Id=b['Id'],Original={k:baseline.get(k) for k in fields},HierarchicalControl={k:hierarchy_baseline.get(k) for k in fields},Result={k:b['Result'].get(k) for k in fields})
        rows.append(row);print('COMMON_ASYMMETRIC_MANAGEMENT_CONTRAST '+exact_json(row),flush=True)
    for name in ('result.json','holding-valuation-gaps.json','persistent-risk-audit.json','hierarchical-fit-diagnostics.json'):(OUT/name).write_bytes((out/name).read_bytes())
    write(OUT/'summary.json',dict(Study=p['Study'],Stress=result['Stress'],SourceSha256=p['SourceSha256'],RegistrySha256=sha(registry),
        Comparisons=rows,ParentControlsReplayed=False,Orders=0,CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);a.add_argument('--cost',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.cost)
