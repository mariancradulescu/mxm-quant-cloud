"""Isolate marginal allocation on the already evaluated normalized RISK profiles."""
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
from . import owner_pav1_normalized_transition as parent
from .owner_pav1_market_time import REPLAY
REG=Path('research/monetary_pav1_source_factorial_1.json')
OUT=Path('pav1-source-factorial-public')
def variants():
    base=next(v for v in parent.variants() if v['Id']=='PAV1_NORM_RISK_25')
    return [dict(Id='PAV1_NORM_RISK_ASYM_HOLD_25',UniverseCount=25,
        Profile=dict(base['Profile'],CapturePairedTransitionEvidence=True,EconomicManagement='ASYMMETRIC_PATH_HOLD'))]
def check():
    p=read(REG);parent.check()
    need(p['Study']=='MONETARY_PAV1_SOURCE_FACTORIAL_1' and p['Models']==[v['Id'] for v in variants()] and
        p['Stresses']==[0,Decimal('.5'),1] and p['CapitalEur']==300 and p['ActiveEvaluations']==3 and p['CashControls']==3 and
        p['ParentRun']==46197172932 and len(p['ParentArtifacts'])==3 and len({x['Id'] for x in p['ParentArtifacts']})==3 and
        p['Orders']==p['SourceBrokerRequests']==0 and not p['CloudActivated'] and not p['IndependentConfirmation'],'SOURCE_FACTORIAL_REGISTRATION')
    return p
def evaluate(work,cost):
    p=check();base=parent.check()
    root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==base['SourceSha256'] and receipt['ProtocolSha256']==base['ParentProtocolSha256'],'SOURCE_FACTORIAL_SOURCE')
    names=read(Path('research/pav1_market_time_fx_1.json'))['Instruments'];plan0=read(root/'plan.json')
    need(len(names)==25 and len(plan0['OriginalInstruments'])==61 and set(names)<=set(plan0['OriginalInstruments']),'SOURCE_FACTORIAL_SCOPE')
    artifact=p['ParentArtifacts'][cost];verified_download(artifact['Id'],p['ParentRun'],artifact['Sha256'],work/'controls')
    old=read(work/'controls/result.json');oldplan=read(work/'controls/registered-plan.json');summary=read(work/'controls/summary.json')
    registry=estate.risk.restore_registry(work,estate.check())
    need(old['Study']==base['Study'] and old['SourceSha256']==base['SourceSha256'] and old['Stress']==p['Stresses'][cost] and
        old['ProtocolSha256']==sha(work/'controls/registered-plan.json') and old['Orders']==0 and not old['CloudActivated'] and
        oldplan['Variants']==parent.variants() and summary['RegistrySha256']==sha(registry),'SOURCE_FACTORIAL_PARENT')
    plan=dict(plan0,Study=p['Study'],OriginalInstruments=names,Variants=variants());path=work/'source-factorial-plan.json';write(path,plan)
    OUT.mkdir();write(OUT/'registered-plan.json',plan)
    out=work/'result';out.mkdir()
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS='1',MXM_ECONOMIC_PAIRED_DISTRIBUTION='1',MXM_ECONOMIC_COMPACT_REGISTRY='1',
        MXM_ECONOMIC_COMPACT_PATH='1',MXM_ECONOMIC_STREAM_REGISTRY='1',MXM_ECONOMIC_MAPPED_PROTECTION='1',MXM_ECONOMIC_COMPACT_CLOCK_INDEX='1',DOTNET_GCHeapHardLimit='0x280000000')
    with (OUT/'progress.log').open('w') as log:
        proc=subprocess.Popen(['dotnet',REPLAY,'--owner-standalone-estate-controls',str(path),str(root/'source.json'),str(out),
            str(root/'verified-protection'),str(p['Stresses'][cost]),str(registry)],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,'SOURCE_FACTORIAL_NATIVE_EXECUTION')
    result=read(out/'result.json')
    need(result['Study']==p['Study'] and result['SourceSha256']==base['SourceSha256'] and result['ProtocolSha256']==sha(path) and
        result['SharedPortfolioEvaluations']==2 and result['Orders']==0 and not result['CloudActivated'] and
        not result['IndependentConfirmationCertified'],'SOURCE_FACTORIAL_RESULT')
    prior={b['Id']:b['Result'] for b in old['CommonBooks']};current={b['Id']:b['Result'] for b in result['CommonBooks']}
    fields=('Closed','ClosedNetEur','AllTerminalNetEur','UnknownEquityClocks','SampledDrawdown','Hard21AllFullRegisteredWeeks',
        'CommissionEur','SpreadEur','SlippageEur','ConversionEur','FundingSettlementsEur')
    h=p['AsymmetricArtifacts'][cost];verified_download(h['Id'],p['AsymmetricRun'],h['Sha256'],work/'asymmetric-control')
    hist=read(work/'asymmetric-control/result.json');need(hist['Study']=='MONETARY_PAV1_ASYMMETRIC_PATH_1' and hist['ProtocolSha256']==sha(work/'asymmetric-control/registered-plan.json') and hist['SourceSha256']==base['SourceSha256'] and hist['Stress']==p['Stresses'][cost] and hist['Orders']==0 and not hist['CloudActivated'],'SOURCE_FACTORIAL_ASYMMETRIC_BINDING')
    existing={b['Id']:b['Result'] for b in hist['CommonBooks']};pairs=[]
    for v in variants():
        n=25;control='PAV1_NORM_RISK_25';alternative=v['Id'];a=prior[control];b=current[alternative]
        pair=dict(Control=control,Alternative=alternative,Scope=n,ControlResult={k:a.get(k) for k in fields},
            AlternativeResult={k:b.get(k) for k in fields},Delta={k:b[k]-a[k] if type(a.get(k)) in (int,Decimal) and type(b.get(k)) in (int,Decimal) else None for k in fields})
        cells=[a['ClosedNetEur'],existing['PAV1_ASYMMETRIC_ENTRY_25']['ClosedNetEur'],b['ClosedNetEur'],existing['PAV1_ASYMMETRIC_HOLD_25']['ClosedNetEur']]
        pair['FactorialClosedNetCells']=cells
        pair['EntryEffectOriginalManagement']=cells[1]-cells[0] if all(x is not None for x in cells[:2]) else None
        pair['ManagementEffectOriginalEntry']=cells[2]-cells[0] if cells[2] is not None and cells[0] is not None else None
        pair['Interaction']=cells[3]-cells[2]-cells[1]+cells[0] if all(x is not None for x in cells) else None
        pairs.append(pair);print('SOURCE_FACTORIAL_CONTRAST '+exact_json(pair),flush=True)
    for name in ('result.json','holding-valuation-gaps.json','paired-transition-evidence.json'):(OUT/name).write_bytes((out/name).read_bytes())
    write(OUT/'summary.json',dict(Study=p['Study'],Stress=result['Stress'],SourceSha256=base['SourceSha256'],RegistrySha256=sha(registry),
        ParentArtifact=artifact,NewActiveEvaluations=1,ParentControlsReplayed=False,Pairs=pairs,Orders=0,CloudActivated=False,
        IndependentConfirmation=False,EconomicPromotion=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);a.add_argument('--cost',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.cost)
