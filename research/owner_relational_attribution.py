"""Native single-book marginal composition; isolated controls are immutable.
No synthetic pooling, no retrospective fill selection, no broker orders.
"""
import argparse, os, subprocess
from collections import Counter, defaultdict
from decimal import Decimal as D, localcontext
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read, exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_explicit_horizon_robust_repair as dual
from . import owner_family_conditioned_barrier as barrier
from . import owner_estate_staged_recovery as staged
from . import owner_estate_monetary_competition as estate
from . import owner_lifecycle_estimation as selection
from .owner_pav1_market_time import REPLAY
from .owner_range_source_geometry import derive_recipient, seal_files

STUDY='MONETARY_RELATIONAL_ATTRIBUTION_1'
OUT=Path('relational-attribution-public')
PROTECTED=Path('relational-attribution-protected')
SOURCE=barrier.SOURCE
REGISTRY=barrier.REGISTRY
STRESSES=barrier.STRESS
PAV='PAV1_NORM_DUAL_FILL_61'
RANGE='RANGE_PEER_AMPLITUDE_61'
V33='V33_MULTISCALE_ACTIVITY_BARRIER_H2'
DUAL_RUN=46829881758
DUAL_PINS=((15580715086,'febcfddf73f51cc990ef0787ae70dacbb7dbe90ae562e7ca90bf5824e4cb5d94'),
           (15579153100,'a9ee4b4c77572af03f0bc75390a223592d3d608653c73bd40244ea9c0b89cdfd'),
           (15580660141,'c9beb8ca5b3d9b13cc49777efd066100369f8ca11eec1cb86ed635a933fefe90'))
BARRIER_RUN=46827930675
BARRIER_PINS=((15579003162,'ed07cb2a4d685b64b96b9d6292da119092aea3bc2e7734c096e7818a7830f6ba'),
             (15577624239,'8a70d2c6e04f3f4fd157dc77572b8d0f90eab491fb01235ac4fd36356f2a1dac'),
             (15578303165,'72c0be6dfec134a1f0622adbf954e529d50f70a360de0fdc3c479bd3677e4d9a'))
MODELS=(('PAV1_RANGE_V33_ORIGINAL_GREEDY',(RANGE,V33),'ORIGINAL_GREEDY'),
        ('PAV1_RANGE_V33_PROXY_GREEDY',(RANGE,V33),'PROXY_GREEDY'))
COMMON_RUN=46834627362
COMMON_PINS=((15582635508,'b08e956b6d8758423fc43d619c6cc99d786687a7f6c72f65c4a85acd94675775'),
             (15581382489,'b0c7931be561c254ec143a8a4e33a95880edaf57292f56420e64687bfb2114c0'),
             (15581798829,'c3783fe94883a89b1874413895ac8dfde787e11eefbc7f2ddacf80baff7b6911'))

def load_common(work,plan,cost):
    aid,digest=COMMON_PINS[cost]
    folder=work/'common-original';verified_download(aid,COMMON_RUN,digest,folder)
    d=read(folder/'result.json');p=read(folder/'registered-plan.json');s=read(folder/'summary.json')
    need(d['Study']=='MONETARY_COMMON_FAMILY_COMPONENTS_1' and d['SourceSha256']==SOURCE and
         d['Stress']==STRESSES[cost] and d['ProtocolSha256']==sha(folder/'registered-plan.json') and
         s['RegistrySha256']==REGISTRY and all(d[k]==plan[k] for k in
         ('Start','SelectionFrom','EvaluationFrom','End','EvidenceManifestSha256')) and
         d['Orders']==0 and not d['CloudActivated'],'RELATIONAL_COMMON_CONTROL_BINDING')
    originals={v['Id']:v['Profile'] for v in p['Variants']}
    for v in variants():
        need(originals['PAV1_RANGE_V33']=={k:x for k,x in v['Profile'].items() if k not in ('UseRelationalCommonAdmission','RelationalAllocationMode')},
             'RELATIONAL_EXACT_COMMON_CONTROL')
    return {b['Id']:b for b in d['CommonBooks']},dict(Run=COMMON_RUN,Artifact=aid,Sha256=digest,ResultSha256=sha(folder/'result.json'))

FRONTIER_RUN=46845453001
FRONTIER_PINS=((15587457125,'f72025d3ee5e81e1cd17131ba165c45e321fabc8d6ccc98422ad5414aa92d3e9'),
               (15587475946,'e79b72e2bb5f2b5c3cd7a12e1e9c25c7828775ebaea32669bae10db751652999'),
               (15587117830,'f3bb05a2bf989bc87a3291d950f7da8834d430032451f074b90426b99a49aac3'))

def load_frontier(work,plan,cost):
    aid,digest=FRONTIER_PINS[cost]
    folder=work/'frontier-original';verified_download(aid,FRONTIER_RUN,digest,folder)
    d=read(folder/'result.json');p=read(folder/'registered-plan.json');s=read(folder/'summary.json')
    need(d['Study']=='MONETARY_RELATIONAL_COMMON_ADMISSION_1' and d['SourceSha256']==SOURCE and
         d['Stress']==STRESSES[cost] and d['ProtocolSha256']==sha(folder/'registered-plan.json') and
         s['RegistrySha256']==REGISTRY and all(d[k]==plan[k] for k in
         ('Start','SelectionFrom','EvaluationFrom','End','EvidenceManifestSha256')) and
         d['Orders']==0 and not d['CloudActivated'],'RELATIONAL_FRONTIER_BINDING')
    profile=next(v['Profile'] for v in p['Variants'] if v['Id']=='PAV1_RANGE_V33')
    need(all(profile=={k:x for k,x in v['Profile'].items() if k!='RelationalAllocationMode'} for v in variants()),
         'RELATIONAL_FRONTIER_PROFILE')
    book=next(b for b in d['CommonBooks'] if b['Id']=='PAV1_RANGE_V33')
    need(book['Result']['InitialCapitalEur']==300,'RELATIONAL_FRONTIER_CAPITAL')
    return book,dict(Run=FRONTIER_RUN,Artifact=aid,Sha256=digest,ResultSha256=sha(folder/'result.json'))

def controls():
    return {PAV:next(v['Profile'] for v,_ in dual.specs() if v['Id']==PAV),
        RANGE:next(x['Profile'] for x in barrier.bases() if x['Id']==RANGE),
        V33:next(v['Profile'] for v in barrier.variants() if v['Id']==V33)}

def variants():
    p=controls()
    return [dict(Id=name,UniverseCount=61,Profile=dict(p[PAV],ComponentProfiles=[p[x] for x in extra],
        UseRelationalCommonAdmission=True,RelationalAllocationMode=mode)) for name,extra,mode in MODELS]

def check():
    replay=Path('src/Mxm.Replay/IntegratedEconomicReplay.Pav1MarketTime.cs').read_text()
    need('p.Study=="'+STUDY+'"' in replay and 'v.Profile.UseRelationalCommonAdmission!=relationalStudy' in replay,
         'RELATIONAL_NATIVE_PROTOCOL_BINDING')
    p=controls();rows=variants()
    need(len(rows)==2 and len({v['Id'] for v in rows})==2,'COMPONENT_SCOPE')
    shared=('UseStandaloneEconomicProtection','ReserveObservedBarGaps','ReserveMarginForStopRisk',
        'UseWitnessedPortfolioDrawdownGuard','ReservePreventiveDrawdownHeadroom','PersistWitnessedPortfolioCloseUntilExecutable',
        'KeepAdmissionRiskAtFill','ResizeWithinAdmissionRiskAtFill','MinimumContractVolumeOnly','UseMarketTimeFxValuation')
    need(all(all(x[k] for k in shared) for x in p.values()),'COMPONENT_SAFETY')
    need(all({k:v for k,v in x['Profile'].items() if k not in ('ComponentProfiles','UseRelationalCommonAdmission','RelationalAllocationMode')}==p[PAV] for x in rows),
        'COMPONENT_ROOT_PARITY')
    need(p[PAV]['RequirePav1DualHorizonAtFill'] and p[V33]['FamilyBarrierHorizonBars']==2 and
         p[RANGE]['PredictiveSignalSource']=='ORTHOGONAL_AMPLITUDE_PEERS','COMPONENT_RECIPE')

def load_controls(work,plan,cost):
    specs=[(DUAL_PINS[cost],DUAL_RUN,dual.STUDY,PAV),
           (barrier.RANGE_PINS[cost],barrier.RANGE_RUN,'MONETARY_RANGE_SOURCE_GEOMETRY_1',RANGE),
           (BARRIER_PINS[cost],BARRIER_RUN,barrier.STUDY,V33)]
    result={};proof=[]
    for i,((aid,digest),run,study,name) in enumerate(specs):
        folder=work/f'control-{i}';verified_download(aid,run,digest,folder)
        d=read(folder/'result.json');p=read(folder/'registered-plan.json');s=read(folder/'summary.json')
        need(d['Study']==study and d['SourceSha256']==SOURCE and d['Stress']==STRESSES[cost] and
            d['ProtocolSha256']==sha(folder/'registered-plan.json') and
            s['RegistrySha256']==REGISTRY and all(d[k]==plan[k] for k in
            ('Start','SelectionFrom','EvaluationFrom','End','EvidenceManifestSha256')) and
            d['Orders']==0 and not d['CloudActivated'],'COMPONENT_CONTROL_BINDING')
        original=next(v['Profile'] for v in p['Variants'] if v['Id']==name)
        need(original==controls()[name],'COMPONENT_EXACT_ORIGINAL_RECIPE')
        book=next(b for b in d['CommonBooks'] if b['Id']==name)
        need(book['Result']['InitialCapitalEur']==300,'COMPONENT_CONTROL_CAPITAL')
        result[name]=book;proof.append(dict(Id=name,Run=run,Artifact=aid,Sha256=digest,ResultSha256=sha(folder/'result.json')))
    return result,proof

def family_metrics(book,start=None):
    rows=[e for e in book['Details']['Episodes'] if start is None or e['CloseAt']>=start]
    groups=defaultdict(list)
    for e in rows:groups[e['Family']].append(e)
    with localcontext() as ctx:
        ctx.prec=80
        result={}
        for f,es in sorted(groups.items()):
            known=[e['NetEur'] for e in es if e['NetEur'] is not None]
            net=sum(known,D(0)) if len(known)==len(es) else None
            risk=sum((e['ReservedRiskAtAdmissionEur'] for e in es),D(0))
            result[f]=dict(Closed=len(es),Known=len(known),GrossEur=sum((e['GrossEur'] for e in es),D(0)),
                NetEur=net,NetPerClosed=net/len(es) if net is not None else None,
                NetPerReservedRisk=net/risk if net is not None and risk>0 else None,
                Symbols=len({e['Symbol'] for e in es}),Positive=sum(v>0 for v in known),Negative=sum(v<0 for v in known))
        return result

def admission_index(book,family):
    # Position identity binds family; absence is not a counterfactual rejection.
    rows={}
    for a in book['Details']['Admissions']:
        if a['PositionId'].split('/')[-2]!=family:continue
        k=a['Symbol'],a['Side'],a['DecisionAt'];need(k not in rows,'COMPONENT_DUPLICATE_ADMISSION')
        rows[k]=a
    return rows

def compare_admissions(old,new,family):
    a=admission_index(old,family);b=admission_index(new,family);common=a.keys()&b.keys()
    return dict(Original=len(a),CommonBook=len(b),Shared=len(common),
        OriginalOnly=len(a.keys()-b.keys()),NewOnly=len(b.keys()-a.keys()),
        OriginalFilled=sum(x['FillAt'] is not None for x in a.values()),
        NewFilled=sum(x['FillAt'] is not None for x in b.values()),
        SameActualFill=sum(a[k]['FillAt'] is not None and a[k]['FillAt']==b[k]['FillAt'] and a[k]['Units']==b[k]['Units'] for k in common),
        MissingAdmissionNotRejection=True)

def describe(book,split):
    result=book['Result'];need(result['InitialCapitalEur']==300,'COMPONENT_BOOK_CAPITAL')
    fields=('Closed','ClosedGrossEur','ClosedNetEur','AllTerminalNetEur','UnknownEquityClocks','UnknownFundingWindows',
            'SampledDrawdown','MaxSampledHeldPendingMarginFraction','Hard21AllFullRegisteredWeeks','Weeks','OpenPositions','PendingIntents')
    path=book['Details']['EquityPath'];episodes=book['Details']['Episodes']
    # Overlap uses actual closed episodes only, not inferred open positions.
    events=[]
    for e in episodes:
        if e['OpenAt']<e['CloseAt']:
            events.extend(((e['OpenAt'],1,e['Family']),(e['CloseAt'],-1,e['Family'])))
    active=Counter();last=None;multi=0
    import itertools
    for at,group in itertools.groupby(sorted(events),key=lambda x:x[0]):
        if last is not None and sum(x>0 for x in active.values())>=2:multi+=at-last
        for _,n,f in group:active[f]+=n
        last=at
    return dict(Result={k:result.get(k) for k in fields},Full=dual.profile_metrics(book),
        Later=dual.profile_metrics(book,split),ByFamily=family_metrics(book),LaterByFamily=family_metrics(book,split),
        NativeDecisions=result['NativeDecisions'],ConcurrentClosedEpisodeDifferentFamilyMilliseconds=multi,
        SampledMaxHeld=max((x['Held'] for x in path),default=0),SampledMaxPending=max((x['Pending'] for x in path),default=0))

def evaluate(work,cost):
    check();root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==SOURCE,'COMPONENT_SOURCE')
    old=read(root/'plan.json');names=read(Path('research/pav1_market_time_fx_1.json'))['Instruments']
    need(len(names)==25 and len(old['OriginalInstruments'])==61 and set(names)<=set(old['OriginalInstruments']),'COMPONENT_UNIVERSE')
    plan=dict(old,Study=STUDY,OriginalInstruments=names,Variants=variants());path=work/'component-plan.json';write(path,plan)
    prior,pins=load_controls(work,plan,cost)
    common,common_pin=load_common(work,plan,cost)
    frontier,frontier_pin=load_frontier(work,plan,cost)
    registry=estate.risk.restore_registry(work,estate.check());need(sha(registry)==REGISTRY,'COMPONENT_REGISTRY')
    OUT.mkdir();write(OUT/'registered-plan.json',plan)
    out=work/'result';out.mkdir()
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS='1',MXM_ECONOMIC_PAIRED_DISTRIBUTION='1',
        MXM_ECONOMIC_COMPACT_REGISTRY='1',MXM_ECONOMIC_COMPACT_PATH='1',MXM_ECONOMIC_STREAM_REGISTRY='1',
        MXM_ECONOMIC_MAPPED_PROTECTION='1',MXM_ECONOMIC_COMPACT_CLOCK_INDEX='1',MXM_ECONOMIC_CHRONOLOGICAL_CLOCK_CURSOR='1',
        DOTNET_GCHeapHardLimit='0x280000000')
    with (OUT/'progress.log').open('w') as log:
        proc=subprocess.Popen(['dotnet',REPLAY,'--owner-standalone-estate-controls',str(path),str(root/'source.json'),
            str(out),str(root/'verified-protection'),str(STRESSES[cost]),str(registry)],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,'COMPONENT_NATIVE_EXECUTION')
    for name in ('result.json','holding-valuation-gaps.json'):(OUT/name).write_bytes((out/name).read_bytes())
    # Conserve native monetary checkpoints BEFORE analytical postprocessing.
    files=sorted((out/'checkpoints').glob('*/*.json'))
    need(len(files)==6,'COMPONENT_CHECKPOINT_INVENTORY')
    public,_=derive_recipient(os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode())
    seal_files([(f,f.relative_to(out)) for f in files]+[(path,Path('registered-plan.json')),(out/'result.json',Path('result.json'))],
        PROTECTED,public,os.environ['GITHUB_RUN_ID'],STUDY,SOURCE,protocol_sha=sha(path))
    result=read(OUT/'result.json')
    need(result['Study']==STUDY and result['SourceSha256']==SOURCE and result['ProtocolSha256']==sha(path) and
         result['Stress']==STRESSES[cost] and result['SharedPortfolioEvaluations']==3 and result['Orders']==0 and
         not result['CloudActivated'] and not result['EconomicPromotionCertified'] and not result['IndependentConfirmationCertified'],'COMPONENT_RESULT')
    books={b['Id']:b for b in result['CommonBooks']};reports=[];split=result['EvaluationFrom']
    control_reports={k:describe(b,split) for k,b in prior.items()}
    for name,extra,_ in MODELS:
        book=books[name];d=describe(book,split);comparisons={}
        for k in (PAV,*extra):
            family=prior[k]['Profile']['EconomicMechanism']
            comparisons[k]=compare_admissions(prior[k],book,family)
        baseline=prior[PAV]['Result'];actual=book['Result']
        delta={k:actual[k]-baseline[k] if actual[k] is not None and baseline[k] is not None else None
               for k in ('Closed','ClosedNetEur','AllTerminalNetEur','SampledDrawdown')}
        original=common['PAV1_RANGE_V33']
        original_result=original['Result']
        marginal={k:actual[k]-original_result[k] if actual[k] is not None and original_result[k] is not None else None
                  for k in ('Closed','ClosedNetEur','AllTerminalNetEur','SampledDrawdown')}
        reports.append(dict(Id=name,Common=d,OriginalCommon=describe(original,split),AdmissionContrasts=comparisons,
            DeltaVsOriginalPav1=delta,DeltaVsOriginalCommon=marginal,
            CommonAdmissionContrasts={k:compare_admissions(original,book,prior[k]['Profile']['EconomicMechanism']) for k in (PAV,*extra)}))
        print('COMPONENT_NATIVE_RESULT '+exact_json(dict(Id=name,Closed=actual['Closed'],Net=actual['ClosedNetEur'],
            Terminal=actual['AllTerminalNetEur'],Hard21=actual['Hard21AllFullRegisteredWeeks'])),flush=True)
    stages=[common['PAV1_RANGE_V33'],books[MODELS[0][0]],books[MODELS[1][0]],frontier]
    fields=('Closed','ClosedGrossEur','ClosedNetEur','AllTerminalNetEur','SampledDrawdown')
    def delta(a,b):
        x=a['Result'];y=b['Result']
        return {k:y[k]-x[k] if x[k] is not None and y[k] is not None else None for k in fields}
    attribution=dict(CommonOriginalToMatchedGuard=delta(*stages[:2]),
        EstimatorAtFixedGreedy=delta(*stages[1:3]),FrontierAtFixedEstimator=delta(*stages[2:]),
        Total=delta(stages[0],stages[-1]),PathDependent=True,NotFactorialInteractionCertificate=True,
        FrontierControl=describe(frontier,split),Stages=[describe(b,split) for b in stages])
    write(OUT/'summary.json',dict(Study=STUDY,Stress=STRESSES[cost],SourceSha256=SOURCE,RegistrySha256=REGISTRY,
        Attribution=attribution,FrontierControlPin=frontier_pin,
        ProtocolSha256=sha(path),PriorControls=pins,OriginalCommonControl=common_pin,Original=control_reports,Reports=reports,
        NativeEvaluations=2,CashControls=1,ControlsReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        IndependentConfirmation=False,EconomicPromotion=False,CapitalAdditive=False))

def combine(work):
    summaries=[];rows=[]
    for cost in range(3):
        folder=work/f'S{cost}';s=read(folder/'summary.json');r=read(folder/'result.json')
        need(s['Study']==r['Study']==STUDY and s['Stress']==r['Stress']==STRESSES[cost] and
            s['SourceSha256']==r['SourceSha256']==SOURCE and s['ProtocolSha256']==r['ProtocolSha256']==sha(folder/'registered-plan.json') and
            s['NativeEvaluations']==2 and s['Orders']==r['Orders']==0,'COMPONENT_COMBINE')
        summaries.append(s);rows.extend(r['Selection'])
    need(len({s['ProtocolSha256'] for s in summaries})==1,'COMPONENT_PLAN')
    OUT.mkdir();write(OUT/'aggregate.json',dict(Study=STUDY,NativeEvaluations=6,CashControls=3,Scenarios=summaries,
        ChronologicalSelectionDiagnostic=selection.corrected_selection(rows,D('2.64')),SelectionMultiplicity=6,
        SelectionPenalty=D('2.64'),CapitalAdditive=False,IndependentConfirmation=False,EconomicPromotion=False,
        Orders=0,CloudActivated=False))

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate','combine']);a.add_argument('--work',type=Path)
    a.add_argument('--cost',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.cost)
    elif v.stage=='combine':combine(v.work)
