"""Compare full-position marginal HOLD/CLOSE and V33 activity edge with authentic original controls."""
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
from . import owner_standalone_estate_controls as parent
from .owner_pav1_market_time import REPLAY
REG=Path('research/monetary_family_marginal_hold_close_1.json')
OUT=Path('family-marginal-hold-close-public')
def variants():
    rows=[dict(Id=v['Id'].removesuffix('_61')+'_HOLD_CLOSE_61',UniverseCount=61,Profile=dict(v['Profile'],EconomicManagement='MARGINAL_HOLD_CLOSE'))
        for v in parent.variants() if not v['Id'].startswith('PAV1_')]
    v=next(v for v in rows if v['Id'].startswith('V33_'))
    return rows+[dict(v,Id='V33_MULTISCALE_ACTIVITY_EDGE_HOLD_CLOSE_61',Profile=dict(v['Profile'],UseActivityMonetaryGate=True))]
def control_id(v):
    return v.replace('_EDGE_HOLD_CLOSE_61','_61').replace('_HOLD_CLOSE_61','_61')
def check():
    p=read(REG);base=parent.check()
    need(p['Study']=='MONETARY_FAMILY_MARGINAL_HOLD_CLOSE_1' and p['Models']==[v['Id'] for v in variants()] and
        len(p['Models'])==7 and p['Stresses']==[0,Decimal('.5'),1] and p['CapitalEur']==300 and
        p['ActiveEvaluations']==21 and p['CashControls']==3 and p['ParentRun']==46190644511 and
        p['ParentArtifact']==15280464933 and len(p['ParentSha256'])==64 and p['SourceSha256']==base['PreparedSourceSha256'] and
        p['ParentProtocolSha256']==base['PreparedProtocolSha256'] and p['Orders']==p['SourceBrokerRequests']==0 and
        not p['CloudActivated'] and not p['IndependentConfirmation'],'FAMILY_MARGINAL_HOLD_CLOSE_REGISTRATION')
    return p
def evaluate(work,cost):
    p=check();root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==p['SourceSha256'] and receipt['ProtocolSha256']==p['ParentProtocolSha256'],'FAMILY_MARGINAL_HOLD_CLOSE_SOURCE')
    names=read(Path('research/pav1_market_time_fx_1.json'))['Instruments'];plan0=read(root/'plan.json')
    need(len(names)==25 and len(plan0['OriginalInstruments'])==61 and set(names)<=set(plan0['OriginalInstruments']),'FAMILY_MARGINAL_HOLD_CLOSE_SCOPE')
    verified_download(p['ParentArtifact'],p['ParentRun'],p['ParentSha256'],work/'parent')
    original=read(work/'parent/summary.json')
    need(original['Rows']==42 and original['SourceSha256']==p['SourceSha256'] and original['Orders']==0,'FAMILY_MARGINAL_HOLD_CLOSE_PARENT')
    prior={b['Id']:b['Result'] for b in original['Books'] if b['Stress']==p['Stresses'][cost]}
    need(all(control_id(v['Id']) in prior for v in variants()),'FAMILY_MARGINAL_HOLD_CLOSE_CONTROLS')
    registry=estate.risk.restore_registry(work,estate.check())
    plan=dict(plan0,Study=p['Study'],OriginalInstruments=names,Variants=variants());path=work/'marginal-hold-close-plan.json';write(path,plan)
    OUT.mkdir();write(OUT/'registered-plan.json',plan)
    out=work/'result';out.mkdir()
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS='1',MXM_ECONOMIC_PAIRED_DISTRIBUTION='1',MXM_ECONOMIC_COMPACT_REGISTRY='1',
        MXM_ECONOMIC_COMPACT_PATH='1',MXM_ECONOMIC_STREAM_REGISTRY='1',MXM_ECONOMIC_MAPPED_PROTECTION='1',DOTNET_GCHeapHardLimit='0x280000000')
    with (OUT/'progress.log').open('w') as log:
        proc=subprocess.Popen(['dotnet',REPLAY,'--owner-standalone-estate-controls',str(path),str(root/'source.json'),str(out),
            str(root/'verified-protection'),str(p['Stresses'][cost]),str(registry)],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,'FAMILY_MARGINAL_HOLD_CLOSE_NATIVE_EXECUTION')
    result=read(out/'result.json')
    need(result['Study']==p['Study'] and result['SourceSha256']==p['SourceSha256'] and result['ProtocolSha256']==sha(path) and
        result['SharedPortfolioEvaluations']==8 and result['Orders']==0 and not result['CloudActivated'] and
        not result['IndependentConfirmationCertified'],'FAMILY_MARGINAL_HOLD_CLOSE_RESULT')
    fields=('Closed','ClosedGrossEur','ClosedNetEur','AllTerminalNetEur','UnknownEquityClocks','SampledDrawdown',
        'Hard21AllFullRegisteredWeeks','CommissionEur','SpreadEur','SlippageEur','ConversionEur','FundingSettlementsEur','Reductions')
    pairs=[]
    for b in result['CommonBooks']:
        if b['Id'].startswith('CASH'):continue
        control=control_id(b['Id']);a=prior[control];y=b['Result']
        row=dict(Control=control,Alternative=b['Id'],Family=b['Profile']['EconomicMechanism'],
            ControlResult={k:a.get(k) for k in fields},AlternativeResult={k:y.get(k) for k in fields},
            Delta={k:y[k]-a[k] if type(a.get(k)) in (int,Decimal) and type(y.get(k)) in (int,Decimal) else None for k in fields})
        pairs.append(row);print('FAMILY_MARGINAL_HOLD_CLOSE_CONTRAST '+exact_json(row),flush=True)
    need(len(pairs)==7,'FAMILY_MARGINAL_HOLD_CLOSE_CONTRAST_COUNT')
    for name in ('result.json','holding-valuation-gaps.json'):(OUT/name).write_bytes((out/name).read_bytes())
    write(OUT/'summary.json',dict(Study=p['Study'],Stress=result['Stress'],SourceSha256=p['SourceSha256'],RegistrySha256=sha(registry),
        Pairs=pairs,ParentControlsReplayed=False,Orders=0,CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);a.add_argument('--cost',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.cost)
