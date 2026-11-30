"""Registered source ablations and native common-book amplitude development."""
import argparse,os,subprocess,time
from decimal import Decimal,localcontext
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
REG=Path('research/monetary_complementary_sources_1.json')
OUT=Path('complementary-sources-public')
STUDY='MONETARY_COMPLEMENTARY_SOURCES_1'
SPECS=[('INTERMARKET_ORTHOGONAL_BASE_61','INTERMARKET_DISLOCATION_61','ORTHOGONAL_BASE'),
       ('INTERMARKET_ORTHOGONAL_PEERS_61','INTERMARKET_DISLOCATION_61','ORTHOGONAL_PEERS'),
       ('INTERMARKET_ORTHOGONAL_ALL_61','INTERMARKET_DISLOCATION_61','ORTHOGONAL_ALL'),
       ('RANGE_ORTHOGONAL_AMPLITUDE_61','RANGE_CONTINUATION_61','ORTHOGONAL_AMPLITUDE'),
       ('V33_ORTHOGONAL_AMPLITUDE_61','V33_MULTISCALE_ACTIVITY_61','ORTHOGONAL_AMPLITUDE')]
def variants():
    originals={v['Id']:v for v in parent.variants()}
    return [dict(Id=name,UniverseCount=61,Profile=dict(originals[control]['Profile'],PredictiveSignalSource=source))
            for name,control,source in SPECS]
def check():
    p=read(REG);base=parent.check()
    need(p['Study']==STUDY and p['SourceSha256']==base['PreparedSourceSha256'] and
        p['ParentProtocolSha256']==base['PreparedProtocolSha256'] and p['Models']==[v['Id'] for v in variants()] and
        p['Masks']==[0,1,2,4,3,5,6,7] and p['HorizonBars']==[1,2] and p['CapitalEur']==300 and
        p['Stresses']==[0,Decimal('.5'),1] and p['ActiveEvaluations']==15 and p['CashControls']==3 and
        p['ControlsRegistrationSha256']==sha(Path('research/standalone_estate_consolidation_1.json')) and
        p['Orders']==p['SourceBrokerRequests']==0 and not p['CloudActivated'] and not p['IndependentConfirmation'],
        'COMPLEMENTARY_SOURCE_REGISTRATION')
    need(len({exact_json(v['Profile']) for v in variants()})==5,'COMPLEMENTARY_DISTINCT_REGISTERED_PROFILES')
    return p
def metrics(book,from_at=None):
    episodes=book['Details']['Episodes']
    if from_at is not None:episodes=[e for e in episodes if e['OpenAt']>=from_at]
    known=[e for e in episodes if e['NetEur'] is not None]
    with localcontext() as ctx:
        ctx.prec=100
        net=sum((e['NetEur'] for e in known),Decimal(0)) if len(known)==len(episodes) else None
        risk=sum((e['ReservedRiskAtAdmissionEur'] for e in episodes),Decimal(0))
        normalized=[e['NetEur']/e['ReservedRiskAtAdmissionEur'] for e in known if e['ReservedRiskAtAdmissionEur']>0]
        return dict(Closed=len(episodes),KnownNet=len(known),GrossEur=sum((e['GrossEur'] for e in episodes),Decimal(0)),
            NetEur=net,NetPerClosedEur=net/len(episodes) if net is not None and episodes else None,
            SumReservedRiskEur=risk,NetPerSumReservedRisk=net/risk if net is not None and risk>0 else None,
            MeanEpisodeNetOverReservedRisk=sum(normalized,Decimal(0))/len(normalized) if len(normalized)==len(episodes) and normalized else None,
            ExecutionCostEur=sum((e['ExplicitExecutionCostsEur'] for e in episodes),Decimal(0))
                if all(e['ExplicitExecutionCostsEur'] is not None for e in episodes) else None,
            Positive=sum(e['NetEur']>0 for e in known),Negative=sum(e['NetEur']<0 for e in known))
def evaluate(work,cost):
    p=check();root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==p['SourceSha256'] and receipt['ProtocolSha256']==p['ParentProtocolSha256'],
        'COMPLEMENTARY_SOURCE_IDENTITY')
    names=read(Path('research/pav1_market_time_fx_1.json'))['Instruments'];oldplan=read(root/'plan.json')
    need(len(names)==25 and len(oldplan['OriginalInstruments'])==61 and set(names)<=set(oldplan['OriginalInstruments']),
        'COMPLEMENTARY_SOURCE_UNIVERSE')
    plan=dict(oldplan,Study=STUDY,OriginalInstruments=names,Variants=variants());path=work/'complementary-plan.json';write(path,plan)
    controlpins=read(Path('research/standalone_estate_consolidation_1.json'));spec=controlpins['Artifacts'][cost]
    verified_download(spec['Id'],controlpins['Run'],spec['Sha256'],work/'controls')
    control=read(work/'controls/result.json')
    need(control['Study']==parent.check()['Study'] and control['SourceSha256']==p['SourceSha256'] and
        control['ProtocolSha256']==sha(work/'controls/registered-plan.json') and control['Stress']==p['Stresses'][cost] and
        tuple(control[k] for k in ('Start','SelectionFrom','EvaluationFrom','End'))==tuple(plan[k] for k in ('Start','SelectionFrom','EvaluationFrom','End')) and
        control['Orders']==0 and not control['CloudActivated'],'COMPLEMENTARY_ORIGINAL_CONTROL')
    prior={b['Id']:b for b in control['CommonBooks']};registry=estate.risk.restore_registry(work,estate.check())
    OUT.mkdir();write(OUT/'registered-plan.json',plan)
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS='1',MXM_ECONOMIC_PAIRED_DISTRIBUTION='1',MXM_ECONOMIC_COMPACT_REGISTRY='1',
        MXM_ECONOMIC_COMPACT_PATH='1',MXM_ECONOMIC_STREAM_REGISTRY='1',MXM_ECONOMIC_MAPPED_PROTECTION='1',
        MXM_ECONOMIC_COMPACT_CLOCK_INDEX='1',MXM_ECONOMIC_CHRONOLOGICAL_CLOCK_CURSOR='1',
        MXM_ECONOMIC_CAPTURE_CLOCK_TRACE='1',DOTNET_GCHeapHardLimit='0x280000000')
    timings={}
    def run(tag,args):
        start=time.monotonic()
        with (OUT/(tag+'.log')).open('w') as log:
            proc=subprocess.Popen(['dotnet',REPLAY,*map(str,args)],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
            for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
            need(proc.wait()==0,'COMPLEMENTARY_NATIVE_'+tag)
        timings[tag]=Decimal(str(time.monotonic()-start))
    if cost==0:
        run('information',['--owner-complementary-information',path,root/'source.json',OUT/'information.json'])
        info=read(OUT/'information.json')
        need(info['SourceSha256']==p['SourceSha256'] and info['ProtocolSha256']==sha(path) and
            info['Masks']==p['Masks'] and info['SameSupportAcrossAblations'] and info['Orders']==0 and
            not info['PortfolioEvaluated'],'COMPLEMENTARY_INFORMATION_BINDING')
    out=work/'result';out.mkdir()
    run('economics',['--owner-standalone-estate-controls',path,root/'source.json',out,root/'verified-protection',p['Stresses'][cost],registry])
    result=read(out/'result.json')
    need(result['Study']==STUDY and result['SourceSha256']==p['SourceSha256'] and result['ProtocolSha256']==sha(path) and
        result['SharedPortfolioEvaluations']==6 and result['Orders']==0 and not result['CloudActivated'] and
        not result['IndependentConfirmationCertified'],'COMPLEMENTARY_RESULT_IDENTITY')
    current={b['Id']:b for b in result['CommonBooks']};pairs=[]
    fields=('Closed','ClosedNetEur','AllTerminalNetEur','UnknownEquityClocks','SampledDrawdown','Hard21AllFullRegisteredWeeks')
    for name,ctrl,_ in SPECS:
        a=prior[ctrl];b=current[name]
        pair=dict(Control=ctrl,Alternative=name,ControlResult={k:a['Result'].get(k) for k in fields},
            AlternativeResult={k:b['Result'].get(k) for k in fields},
            ControlFull=metrics(a),AlternativeFull=metrics(b),
            ControlLater=metrics(a,result['EvaluationFrom']),AlternativeLater=metrics(b,result['EvaluationFrom']))
        pairs.append(pair);print('COMPLEMENTARY_ECONOMIC_CONTRAST '+exact_json(pair),flush=True)
    for file in ('result.json','holding-valuation-gaps.json','clock-trace-benchmark.json'):(OUT/file).write_bytes((out/file).read_bytes())
    write(OUT/'summary.json',dict(Study=STUDY,Stress=p['Stresses'][cost],SourceSha256=p['SourceSha256'],ProtocolSha256=sha(path),
        RegistrySha256=sha(registry),ParentArtifact=spec,Pairs=pairs,TimingsSeconds=timings,IndependentConfirmation=False,
        ControlsReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,EconomicPromotion=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path)
    a.add_argument('--cost',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.cost)
