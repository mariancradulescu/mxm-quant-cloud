"""Separate management information from entry/fill; increase V33 history support.
No changes to original geometry, risk horizon or minimum contract volume.
"""
import argparse, os, subprocess
from pathlib import Path
from decimal import Decimal as D
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .custody_new import derive_recipient
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_common_family_components as common
from . import owner_explicit_horizon_robust_repair as dual
from . import owner_family_conditioned_barrier as barrier
from . import owner_estate_staged_recovery as staged
from . import owner_estate_monetary_competition as estate
from . import owner_lifecycle_estimation as selection
from .owner_pav1_market_time import REPLAY

STUDY='MONETARY_MULTISCALE_REPAIR_PRODUCTIVITY_1'
OUT=Path('multiscale-repair-productivity-public')
PROTECTED=Path('multiscale-repair-productivity-protected')
SOURCE=common.SOURCE;REGISTRY=common.REGISTRY;STRESSES=common.STRESSES

from .owner_capital_productivity import summarize

BASES=('PAV1_NORM_DUAL_FILL_61','EQUILIBRIUM_REVERSION_ROBUST_CENTER_61','INTERMARKET_DISLOCATION_ROBUST_CENTER_61')

def specs():
    p={v['Id']:v for v,_ in dual.specs()}
    rows=[]
    for k in BASES:
        rows.append((dict(Id=k+'_MULTISCALE',UniverseCount=61,Profile=dict(p[k]['Profile'],
            UseMultiscaleBoundaryManagement=True)),k))
    for k,source in zip(BASES[1:],('ROBUST_EQUILIBRIUM_REPAIR_AMPLITUDE','ROBUST_INTERMARKET_REPAIR_AMPLITUDE')):
        rows.append((dict(Id=k+'_AMPLITUDE',UniverseCount=61,Profile=dict(p[k]['Profile'],PredictiveSignalSource=source)),k))
    return rows

def original_profile(v,k):
    base=next(x['Profile'] for x,_ in dual.specs() if x['Id']==k)
    a=dict(v['Profile'])
    if a.pop('UseMultiscaleBoundaryManagement',False):return a
    a['PredictiveSignalSource']=base['PredictiveSignalSource'];return a

def check():
    rows=specs();need(len(rows)==5 and len({v['Id'] for v,_ in rows})==5,'PRODUCTIVITY_REGISTRATION')
    replay=Path('src/Mxm.Replay/IntegratedEconomicReplay.Pav1MarketTime.cs').read_text()
    need('p.Study=="'+STUDY+'"' in replay and 'PRODUCTIVE_REPAIR_AXES' in replay,'PRODUCTIVITY_NATIVE_BINDING')
    for v,k in rows:
        a=v['Profile'];need(original_profile(v,k)==next(x['Profile'] for x,_ in dual.specs() if x['Id']==k),
            'PRODUCTIVITY_ONE_AXIS')
        need(all(a[x] for x in ('KeepAdmissionRiskAtFill','ResizeWithinAdmissionRiskAtFill','ReservePreventiveDrawdownHeadroom',
            'ReserveMarginForStopRisk','UseWitnessedPortfolioDrawdownGuard','PersistWitnessedPortfolioCloseUntilExecutable',
            'MinimumContractVolumeOnly','UseStandaloneEconomicProtection')),'PRODUCTIVITY_SAFETY')

def load(work,plan,cost):
    aid,digest=common.DUAL_PINS[cost];run=common.DUAL_RUN
    root=work/'control';verified_download(aid,run,digest,root);d=read(root/'result.json');s=read(root/'summary.json')
    need(d['Study']==dual.STUDY and d['SourceSha256']==SOURCE and d['Stress']==STRESSES[cost] and
        s['RegistrySha256']==REGISTRY and d['ProtocolSha256']==sha(root/'registered-plan.json') and
        all(d[k]==plan[k] for k in ('Start','SelectionFrom','EvaluationFrom','End','EvidenceManifestSha256')) and
        d['Orders']==0 and not d['CloudActivated'],'PRODUCTIVITY_CONTROL_BINDING')
    p=read(root/'registered-plan.json');books={b['Id']:b for b in d['CommonBooks'] if b['Id'] in BASES}
    need(set(books)==set(BASES),'PRODUCTIVITY_CONTROL_INVENTORY')
    for v,k in specs():
        need(original_profile(v,k)==next(x['Profile'] for x in p['Variants'] if x['Id']==k) and
            books[k]['Result']['InitialCapitalEur']==300,'PRODUCTIVITY_CONTROL_PROFILE')
    return books,[dict(Run=run,Artifact=aid,Sha256=digest,ResultSha256=sha(root/'result.json'))]

def evaluate(work,cost):
    check();root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==SOURCE,'PRODUCTIVITY_SOURCE')
    old=read(root/'plan.json');names=read(Path('research/pav1_market_time_fx_1.json'))['Instruments']
    need(len(names)==25 and len(old['OriginalInstruments'])==61 and set(names)<=set(old['OriginalInstruments']),'PRODUCTIVITY_UNIVERSE')
    plan=dict(old,Study=STUDY,OriginalInstruments=names,Variants=[v for v,_ in specs()]);path=work/'productivity-plan.json';write(path,plan)
    prior,pins=load(work,plan,cost);registry=estate.risk.restore_registry(work,estate.check());need(sha(registry)==REGISTRY,'PRODUCTIVITY_REGISTRY')
    OUT.mkdir();write(OUT/'registered-plan.json',plan);out=work/'result';out.mkdir()
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS='1',MXM_ECONOMIC_PAIRED_DISTRIBUTION='1',
        MXM_ECONOMIC_COMPACT_REGISTRY='1',MXM_ECONOMIC_COMPACT_PATH='1',MXM_ECONOMIC_STREAM_REGISTRY='1',
        MXM_ECONOMIC_MAPPED_PROTECTION='1',MXM_ECONOMIC_COMPACT_CLOCK_INDEX='1',MXM_ECONOMIC_CHRONOLOGICAL_CLOCK_CURSOR='1',
        DOTNET_GCHeapHardLimit='0x280000000')
    with (OUT/'progress.log').open('w') as log:
        proc=subprocess.Popen(['dotnet',REPLAY,'--owner-standalone-estate-controls',str(path),str(root/'source.json'),
            str(out),str(root/'verified-protection'),str(STRESSES[cost]),str(registry)],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,'PRODUCTIVITY_NATIVE')
    for name in ('result.json','holding-valuation-gaps.json'):(OUT/name).write_bytes((out/name).read_bytes())
    files=sorted((out/'checkpoints').glob('*/*.json'));need(len(files)==12,'PRODUCTIVITY_CHECKPOINTS')
    public,_=derive_recipient(os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode())
    seal_files([(f,f.relative_to(out)) for f in files]+[(path,Path('registered-plan.json')),(out/'result.json',Path('result.json'))],
        PROTECTED,public,os.environ['GITHUB_RUN_ID'],STUDY,SOURCE,protocol_sha=sha(path))
    r=read(OUT/'result.json');need(r['Study']==STUDY and r['SourceSha256']==SOURCE and r['Stress']==STRESSES[cost] and
        r['ProtocolSha256']==sha(path) and r['SharedPortfolioEvaluations']==6 and r['Orders']==0 and not r['CloudActivated'] and
        not r['IndependentConfirmationCertified'] and not r['EconomicPromotionCertified'],'PRODUCTIVITY_RESULT')
    books={b['Id']:b for b in r['CommonBooks']};reports=[];split=r['EvaluationFrom']
    for v,k in specs():
        b=books[v['Id']];a=prior[k]
        reports.append(dict(Id=b['Id'],Control=k,Original=common.describe(a,split),New=common.describe(b,split),
            AdmissionContrast=common.compare_admissions(a,b,a['Profile']['EconomicMechanism']),
            OriginalProductivity=summarize(a,r['SelectionFrom'],r['End']),NewProductivity=summarize(b,r['SelectionFrom'],r['End']),
            OriginalLaterProductivity=summarize(a,split,r['End']),NewLaterProductivity=summarize(b,split,r['End'])))
        print('PRODUCTIVITY_NATIVE_RESULT '+exact_json(dict(Id=b['Id'],Closed=b['Result']['Closed'],
            Net=b['Result']['ClosedNetEur'],Terminal=b['Result']['AllTerminalNetEur'],Hard21=b['Result']['Hard21AllFullRegisteredWeeks'])),flush=True)
    write(OUT/'summary.json',dict(Study=STUDY,Stress=STRESSES[cost],SourceSha256=SOURCE,RegistrySha256=REGISTRY,
        ProtocolSha256=sha(path),PriorControls=pins,Reports=reports,NativeEvaluations=5,CashControls=1,ControlsReplayed=0,
        SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False))

def combine(work):
    summaries=[];rows=[]
    for cost in range(3):
        folder=work/f'S{cost}';s=read(folder/'summary.json');r=read(folder/'result.json')
        need(s['Study']==r['Study']==STUDY and s['Stress']==r['Stress']==STRESSES[cost] and
            s['SourceSha256']==r['SourceSha256']==SOURCE and s['ProtocolSha256']==r['ProtocolSha256']==sha(folder/'registered-plan.json') and
            s['NativeEvaluations']==5 and s['Orders']==r['Orders']==0,'PRODUCTIVITY_COMBINE')
        summaries.append(s);rows.extend(r['Selection'])
    need(len({s['ProtocolSha256'] for s in summaries})==1,'PRODUCTIVITY_PLAN')
    OUT.mkdir();write(OUT/'aggregate.json',dict(Study=STUDY,NativeEvaluations=15,CashControls=3,Scenarios=summaries,
        ChronologicalSelectionDiagnostic=selection.corrected_selection(rows,D('2.78')),SelectionMultiplicity=15,
        SelectionPenalty=D('2.78'),CapitalAdditive=False,IndependentConfirmation=False,EconomicPromotion=False,Orders=0,CloudActivated=False))

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate','combine']);a.add_argument('--work',type=Path)
    a.add_argument('--cost',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.cost)
    elif v.stage=='combine':combine(v.work)
