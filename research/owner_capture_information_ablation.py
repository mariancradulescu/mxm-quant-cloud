"""Hold CAPTURE_VALUE constant; contrast H1 and same-hour H1/M15 path information.
Reuse immutable original and prior multiscale BoundaryReduce controls; no policy reruns.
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

STUDY='MONETARY_CAPTURE_INFORMATION_ABLATION_1'
OUT=Path('capture-information-ablation-public')
PROTECTED=Path('capture-information-ablation-protected')
SOURCE=common.SOURCE;REGISTRY=common.REGISTRY;STRESSES=common.STRESSES

from .owner_capital_productivity import summarize

BASES=('PAV1_NORM_DUAL_FILL_61',)
MULTI_RUN=46846225943
MULTI_PINS=((15586558000,'ce739749b569c5ef5fbba22b00568c0db6333abad557e659860ed2ad6b0ec150'),
            (15586727801,'d5b664386f5a4a5eb930f748bdf046212ddf0cd6947ee8c466d578d1fcc524cd'),
            (15586178458,'97de7bf9c1dfc5feb62175fe0d09e8dc33a40083bf91f5a8734fd541cabcd339'))

def specs():
    k=BASES[0];base=next(v['Profile'] for v,_ in dual.specs() if v['Id']==k)
    return [(dict(Id=k+'_CAPTURE_'+mode,UniverseCount=61,Profile=dict(base,CaptureBoundaryInformation=mode)),k)
            for mode in ('H1','H1_M15')]

def original_profile(v,k):
    return {name:x for name,x in v['Profile'].items() if name!='CaptureBoundaryInformation'}

def load_multiscale(work,plan,cost):
    aid,digest=MULTI_PINS[cost];folder=work/'multiscale-control'
    verified_download(aid,MULTI_RUN,digest,folder)
    d=read(folder/'result.json');s=read(folder/'summary.json');p=read(folder/'registered-plan.json')
    need(d['Study']=='MONETARY_MULTISCALE_REPAIR_PRODUCTIVITY_1' and d['SourceSha256']==SOURCE and d['Stress']==STRESSES[cost] and
        s['RegistrySha256']==REGISTRY and d['ProtocolSha256']==sha(folder/'registered-plan.json') and
        all(d[k]==plan[k] for k in ('Start','SelectionFrom','EvaluationFrom','End','EvidenceManifestSha256')) and
        d['Orders']==0 and not d['CloudActivated'],'CAPTURE_MULTISCALE_CONTROL_BINDING')
    name=BASES[0]+'_MULTISCALE'
    base=original_profile(*specs()[0])
    need(next(v['Profile'] for v in p['Variants'] if v['Id']==name)==dict(base,UseMultiscaleBoundaryManagement=True),
        'CAPTURE_MULTISCALE_PROFILE')
    book=next(b for b in d['CommonBooks'] if b['Id']==name)
    need(book['Result']['InitialCapitalEur']==300,'CAPTURE_MULTISCALE_CAPITAL')
    return book,dict(Run=MULTI_RUN,Artifact=aid,Sha256=digest,ResultSha256=sha(folder/'result.json'))

def episode_contrast(a,b):
    def index(book):
        rows=book['Details']['Episodes']
        ix={(e['Symbol'],e['Side'],e['OpenAt'],e['Units']):e for e in rows}
        need(len(ix)==len(rows),'CAPTURE_EPISODE_UNIQUE')
        return ix
    x,y=index(a),index(b);matched=x.keys()&y.keys()
    def net(rows):
        return sum((e['NetEur'] for e in rows),D(0)) if all(e['NetEur'] is not None for e in rows) else None
    def contrast(keys):
        aa=net([x[k] for k in keys]);bb=net([y[k] for k in keys])
        return bb-aa if aa is not None and bb is not None else None
    return dict(Common=len(matched),DifferentClose=sum(x[k]['CloseAt']!=y[k]['CloseAt'] for k in matched),
        MatchedNetDelta=contrast(matched),OriginalOnly=len(x.keys()-y.keys()),NewOnly=len(y.keys()-x.keys()),
        OriginalOnlyNet=net([x[k] for k in x.keys()-y.keys()]),NewOnlyNet=net([y[k] for k in y.keys()-x.keys()]),
        MatchedIsDescriptiveNotCounterfactual=True)

def check():
    rows=specs();need(len(rows)==2 and len({v['Id'] for v,_ in rows})==2,'PRODUCTIVITY_REGISTRATION')
    replay=Path('src/Mxm.Replay/IntegratedEconomicReplay.Pav1MarketTime.cs').read_text()
    need('p.Study=="'+STUDY+'"' in replay and 'CAPTURE_INFORMATION_AXES' in replay,'PRODUCTIVITY_NATIVE_BINDING')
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
    prior,pins=load(work,plan,cost);multi,mpin=load_multiscale(work,plan,cost);registry=estate.risk.restore_registry(work,estate.check());need(sha(registry)==REGISTRY,'PRODUCTIVITY_REGISTRY')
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
    files=sorted((out/'checkpoints').glob('*/*.json'));need(len(files)==6,'PRODUCTIVITY_CHECKPOINTS')
    public,_=derive_recipient(os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode())
    seal_files([(f,f.relative_to(out)) for f in files]+[(path,Path('registered-plan.json')),(out/'result.json',Path('result.json'))],
        PROTECTED,public,os.environ['GITHUB_RUN_ID'],STUDY,SOURCE,protocol_sha=sha(path))
    r=read(OUT/'result.json');need(r['Study']==STUDY and r['SourceSha256']==SOURCE and r['Stress']==STRESSES[cost] and
        r['ProtocolSha256']==sha(path) and r['SharedPortfolioEvaluations']==3 and r['Orders']==0 and not r['CloudActivated'] and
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
    h1=books[BASES[0]+'_CAPTURE_H1'];both=books[BASES[0]+'_CAPTURE_H1_M15'];original=prior[BASES[0]]
    contrasts=dict(H1InformationVsOriginal=episode_contrast(original,h1),SecondTimeframeAtFixedCapture=episode_contrast(h1,both),
        CaptureVsBoundaryReduceAtSameInformation=episode_contrast(multi,both),
        OriginalMultiscale=common.describe(multi,split),OriginalMultiscaleProductivity=summarize(multi,r['SelectionFrom'],r['End']))
    write(OUT/'summary.json',dict(Study=STUDY,Stress=STRESSES[cost],SourceSha256=SOURCE,RegistrySha256=REGISTRY,
        PriorMultiscalePin=mpin,Contrasts=contrasts,
        ProtocolSha256=sha(path),PriorControls=pins,Reports=reports,NativeEvaluations=2,CashControls=1,ControlsReplayed=0,
        SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False))

def combine(work):
    summaries=[];rows=[]
    for cost in range(3):
        folder=work/f'S{cost}';s=read(folder/'summary.json');r=read(folder/'result.json')
        need(s['Study']==r['Study']==STUDY and s['Stress']==r['Stress']==STRESSES[cost] and
            s['SourceSha256']==r['SourceSha256']==SOURCE and s['ProtocolSha256']==r['ProtocolSha256']==sha(folder/'registered-plan.json') and
            s['NativeEvaluations']==2 and s['Orders']==r['Orders']==0,'PRODUCTIVITY_COMBINE')
        summaries.append(s);rows.extend(r['Selection'])
    need(len({s['ProtocolSha256'] for s in summaries})==1,'PRODUCTIVITY_PLAN')
    OUT.mkdir();write(OUT/'aggregate.json',dict(Study=STUDY,NativeEvaluations=6,CashControls=3,Scenarios=summaries,
        ChronologicalSelectionDiagnostic=selection.corrected_selection(rows,D('2.78')),SelectionMultiplicity=6,
        SelectionPenalty=D('2.78'),CapitalAdditive=False,IndependentConfirmation=False,EconomicPromotion=False,Orders=0,CloudActivated=False))

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate','combine']);a.add_argument('--work',type=Path)
    a.add_argument('--cost',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.cost)
    elif v.stage=='combine':combine(v.work)
