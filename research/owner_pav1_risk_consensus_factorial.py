"""New standalone PAV1 profile interactions; parent controls are reused, not rerun."""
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
from .owner_standalone_estate_controls import variants as parent_variants
from .owner_pav1_market_time import REPLAY
REG=Path('research/monetary_standalone_pav1_factorial_1.json')
OUT=Path('pav1-focused-public')
def variants():
    profiles={x['Id']:x['Profile'] for x in parent_variants()};rows=[]
    for n in (25,61):
        for name,base,change in (
            ('RISK_FAST','RISK',dict(RequirePav1FastAgreement=True)),
            ('CLOCK_FAST','CLOCK',dict(RequirePav1FastAgreement=True)),
            ('RISK_TRANSITION','RISK',dict(EconomicManagement='TRANSITION_VALUE')),
            ('RISK_REDUCE','RISK',dict(EconomicManagement='MONETARY_REDUCE'))):
            rows.append(dict(Id=f'PAV1_{name}_{n}',UniverseCount=n,Profile=dict(profiles[f'PAV1_{base}_{n}'],**change)))
    return rows
def check():
    p=read(REG)
    need(p['Study']=='MONETARY_STANDALONE_PAV1_FACTORIAL_1' and p['Models']==[v['Id'] for v in variants()] and
        p['Stresses']==[0,Decimal('.5'),1] and p['CapitalEur']==300 and p['NewActiveEvaluations']==24 and
        p['NewCashControls']==3 and p['AllTrialsDisclosed'] and not p['ParentControlsReplayed'] and
        not p['IndependentConfirmation'] and p['Orders']==p['SourceBrokerRequests']==0 and not p['CloudActivated'],'FOCUSED_PAV1_REGISTRATION')
    return p
def evaluate(work,cost):
    p=check()
    root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==p['SourceSha256'] and receipt['ProtocolSha256']==p['ParentProtocolSha256'],'FOCUSED_PAV1_SOURCE')
    names=read(Path('research/pav1_market_time_fx_1.json'))['Instruments']
    parent=read(root/'plan.json')
    need(len(names)==25 and len(parent['OriginalInstruments'])==61 and set(names)<=set(parent['OriginalInstruments']),'FOCUSED_PAV1_UNIVERSE')
    plan=dict(parent,Study=p['Study'],OriginalInstruments=names,Variants=variants());path=work/'focused-plan.json';write(path,plan)
    registry=estate.risk.restore_registry(work,estate.check())
    verified_download(p['ParentConsolidatedArtifact'],p['ParentConsolidatedRun'],p['ParentConsolidatedSha256'],work/'parent-controls')
    controls=read(work/'parent-controls/summary.json')
    need(controls['Rows']==42 and controls['SourceSha256']==p['SourceSha256'] and controls['Orders']==0,'FOCUSED_PAV1_CONTROL_RECEIPT')
    prior={x['Id']:x for x in controls['Books'] if x['Stress']==p['Stresses'][cost]}
    OUT.mkdir();write(OUT/'registered-plan.json',plan)
    out=work/'result';out.mkdir();env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS='1',MXM_ECONOMIC_PAIRED_DISTRIBUTION='1',
        MXM_ECONOMIC_COMPACT_REGISTRY='1',MXM_ECONOMIC_COMPACT_PATH='1',MXM_ECONOMIC_STREAM_REGISTRY='1',
        DOTNET_GCHeapHardLimit='0x280000000')
    with (OUT/'progress.log').open('w') as log:
        proc=subprocess.Popen(['dotnet',REPLAY,'--owner-standalone-estate-controls',str(path),str(root/'source.json'),str(out),
            str(root/'verified-protection'),str(p['Stresses'][cost]),str(registry)],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,'FOCUSED_PAV1_NATIVE_EXECUTION')
    r=read(out/'result.json');need(r['Study']==p['Study'] and r['SourceSha256']==p['SourceSha256'] and r['ProtocolSha256']==sha(path) and
        r['SharedPortfolioEvaluations']==9 and r['Orders']==0 and not r['CloudActivated'],'FOCUSED_PAV1_RESULT')
    books={x['Id']:x for x in r['CommonBooks']}
    for name in ('result.json','holding-valuation-gaps.json'):(OUT/name).write_bytes((out/name).read_bytes())
    pairs=[]
    for n in (25,61):
        for axis,control,alternative in (
            ('RISK_FAST',f'PAV1_RISK_{n}',f'PAV1_RISK_FAST_{n}'),
            ('CLOCK_FAST',f'PAV1_CLOCK_{n}',f'PAV1_CLOCK_FAST_{n}'),
            ('RISK_TRANSITION',f'PAV1_RISK_{n}',f'PAV1_RISK_TRANSITION_{n}'),
            ('RISK_REDUCE',f'PAV1_RISK_TRANSITION_{n}',f'PAV1_RISK_REDUCE_{n}')):
            a=(prior.get(control) or books[control])['Result'];b=books[alternative]['Result']
            fields=('Closed','ClosedNetEur','AllTerminalNetEur','UnknownEquityClocks','SampledDrawdown','Hard21AllFullRegisteredWeeks')
            pair=dict(Axis=axis,Control=control,Alternative=alternative,Scope=n,Stress=r['Stress'],
                ControlResult={k:a.get(k) for k in fields},AlternativeResult={k:b.get(k) for k in fields},
                Delta={k:b[k]-a[k] if type(a.get(k)) in (int,Decimal) and type(b.get(k)) in (int,Decimal) else None for k in fields})
            pairs.append(pair);print('FOCUSED_PAV1_CONTRAST '+exact_json(pair),flush=True)
    write(OUT/'summary.json',dict(Study=p['Study'],Stress=r['Stress'],SourceSha256=p['SourceSha256'],RegistrySha256=sha(registry),
        Books=9,NewActiveEvaluations=8,ParentControlsReplayed=False,Pairs=pairs,Orders=0,CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);a.add_argument('--cost',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.cost)
