"""Compare standalone legacy families on the frozen 61-market monetary source.
Same valuation registry and current common protective policy across every book.
"""
import argparse,json,os,subprocess
from pathlib import Path
from decimal import Decimal
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from . import owner_estate_staged_recovery as staged
from . import owner_estate_monetary_competition as estate
from .owner_pav1_market_time import REPLAY
REG=Path('research/monetary_standalone_estate_controls_1.json')
OUT=Path('standalone-estate-public')
def variants():
    original=read(Path('research/pav1_market_time_fx_1.json'))
    profiles={x['Id']:x['Profile'] for x in original['Variants']}
    safety=dict(UseStandaloneEconomicProtection=True,UseMarketTimeFxValuation=True,ReserveObservedBarGaps=True,ReserveMarginForStopRisk=True,
        UseWitnessedPortfolioDrawdownGuard=True,ReservePreventiveDrawdownHeadroom=True,PersistWitnessedPortfolioCloseUntilExecutable=True)
    rows=[]
    def add(name,count,profile,**changes):
        rows.append(dict(Id=name,UniverseCount=count,Profile=dict(profile,**(safety|changes))))
    risk=profiles['MT25_RISK_CONTROL'];clock=profiles['MT25_CLOCK']
    for count in (25,61):
        add(f'PAV1_RISK_{count}',count,risk);add(f'PAV1_CLOCK_{count}',count,clock)
    add('PAV1_TRANSITION_61',61,clock,EconomicManagement='TRANSITION_VALUE')
    add('PAV1_REDUCE_61',61,clock,EconomicManagement='MONETARY_REDUCE')
    add('PAV1_VOLUME_61',61,clock,MinimumContractVolumeOnly=False,
        OptimizeTransitionNetVolume=True,RequireMaturedCashForLargerVolume=True)
    legacy=read(Path('research/monetary_causal_lifecycle_1.json'))
    for x in sorted(legacy['Variants'],key=lambda x:x['Id']):
        f=x['Profile']['EconomicMechanism']
        if x['Id'].endswith('__RISK_CONTROL') and f!='PAV1_LOCAL_TRANSITION':
            add(f+'_61',61,x['Profile'])
    return rows
def check():
    p=read(REG)
    need(p['Study']=='MONETARY_STANDALONE_ESTATE_CONTROLS_1' and p['Scopes']==[25,61] and p['Stresses']==[0,Decimal('.5'),1] and
        p['Models']==[v['Id'] for v in variants()] and len(p['Models'])==13 and p['CommonBookEvaluations']==42 and
        p['CapitalEur']==300 and p['Orders']==p['SourceBrokerRequests']==0 and not p['CloudActivated'] and not p['IndependentConfirmation'],
        'STANDALONE_ESTATE_REGISTRATION')
    return p
def plan(parent,names):
    return dict(parent,Study=check()['Study'],OriginalInstruments=names,Variants=variants())
def evaluate(work,cost):
    p=check()
    # Existing successful preparation only; no changes to the active
    # competitive-family run or its source, registry, dates or result.
    need(os.environ.get('MXM_ESTATE_MONETARY_RESUME')=='1','STANDALONE_ESTATE_PINNED_RESTORE')
    root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==p['PreparedSourceSha256'] and receipt['ProtocolSha256']==p['PreparedProtocolSha256'],
        'STANDALONE_ESTATE_PARENT_BINDING')
    names=read(Path('research/pav1_market_time_fx_1.json'))['Instruments'];parent=read(root/'plan.json')
    need(len(names)==25 and set(names)<=set(parent['OriginalInstruments']) and len(parent['OriginalInstruments'])==61,
        'STANDALONE_ESTATE_UNIVERSE')
    candidate=plan(parent,names);path=work/'standalone-plan.json';write(path,candidate)
    registry=estate.risk.restore_registry(work,estate.check())
    OUT.mkdir();write(OUT/'registered-plan.json',candidate)
    write(OUT/'source-binding.json',dict(SourceSha256=p['PreparedSourceSha256'],ParentProtocolSha256=p['PreparedProtocolSha256'],
        ProtocolSha256=sha(path),RegistrySha256=sha(registry),Orders=0,CloudActivated=False))
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS='1',MXM_ECONOMIC_PAIRED_DISTRIBUTION='1',
        MXM_ECONOMIC_COMPACT_REGISTRY='1',MXM_ECONOMIC_COMPACT_PATH='1',MXM_ECONOMIC_STREAM_REGISTRY='1',DOTNET_GCHeapHardLimit='0x280000000')
    out=work/'result';out.mkdir()
    with (OUT/'progress.log').open('w') as log:
        proc=subprocess.Popen(['dotnet',REPLAY,'--owner-standalone-estate-controls',str(path),str(root/'source.json'),str(out),
            str(root/'verified-protection'),str(p['Stresses'][cost]),str(registry)],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,'STANDALONE_ESTATE_NATIVE_EXECUTION')
    result=read(out/'result.json')
    need(result['Study']==p['Study'] and result['SourceSha256']==p['PreparedSourceSha256'] and result['ProtocolSha256']==sha(path)
        and result['SharedPortfolioEvaluations']==14 and result['Orders']==0 and not result['CloudActivated']
        and not result['IndependentConfirmationCertified'],'STANDALONE_ESTATE_RESULT_BINDING')
    (OUT/'result.json').write_bytes((out/'result.json').read_bytes())
    write(OUT/'completion.json',dict(Study=p['Study'],Cost=cost,Books=14,ResultSha256=sha(OUT/'result.json'),Orders=0,CloudActivated=False,
        IndependentConfirmation=False,EconomicPromotion=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);a.add_argument('--cost',type=int,choices=range(3));args=a.parse_args();check()
    if args.stage=='evaluate':evaluate(args.work,args.cost)
