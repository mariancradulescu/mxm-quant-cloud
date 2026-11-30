"""Isolate source value, filtering and monetary destination on the positive RANGE control."""
import argparse,os,subprocess,time
from decimal import Decimal
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .custody_new import derive_recipient
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_complementary_sources as parent
from . import owner_estate_staged_recovery as staged
from . import owner_estate_monetary_competition as estate
REG=Path('research/monetary_range_source_geometry_1.json');OUT=Path('range-source-geometry-public')
MODES=[('RANGE_ORTHOGONAL_FILTER_61','ORTHOGONAL_FILTER'),('RANGE_LOCAL_AMPLITUDE_61','ORTHOGONAL_AMPLITUDE_LOCAL'),
       ('RANGE_PEER_AMPLITUDE_61','ORTHOGONAL_AMPLITUDE_PEERS')]
def variants():
    base=next(v for v in parent.variants() if v['Id']=='RANGE_ORTHOGONAL_AMPLITUDE_61')
    return [dict(Id=name,UniverseCount=61,Profile=dict(base['Profile'],PredictiveSignalSource=mode)) for name,mode in MODES]
def check():
    p=read(REG);base=parent.check()
    need(p['Study']=='MONETARY_RANGE_SOURCE_GEOMETRY_1' and p['ParentRun']==46527384755 and
        p['Models']==[v['Id'] for v in variants()] and p['SourceSha256']==base['SourceSha256'] and
        p['Stresses']==[0,Decimal('.5'),1] and p['CapitalEur']==300 and p['ActiveEvaluations']==9 and
        len(p['ParentArtifacts'])==3 and p['Orders']==p['SourceBrokerRequests']==0 and
        not p['CloudActivated'] and not p['IndependentConfirmation'],'RANGE_SOURCE_GEOMETRY_REGISTRATION')
    original=next(v for v in parent.variants() if v['Id']=='RANGE_ORTHOGONAL_AMPLITUDE_61')['Profile']
    need(all({k:v for k,v in x['Profile'].items() if k!='PredictiveSignalSource'}==
             {k:v for k,v in original.items() if k!='PredictiveSignalSource'} for x in variants()),'RANGE_FACTORIAL_ONLY_SOURCE_OR_TARGET')
    return p
def evaluate(work,cost):
    p=check();root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==p['SourceSha256'],'RANGE_GEOMETRY_SOURCE')
    spec=p['ParentArtifacts'][cost];verified_download(spec['Id'],p['ParentRun'],spec['Sha256'],work/'control')
    old=read(work/'control/result.json');summary=read(work/'control/summary.json')
    need(old['Study']==parent.check()['Study'] and old['ProtocolSha256']==sha(work/'control/registered-plan.json') and
        old['SourceSha256']==p['SourceSha256'] and old['Stress']==p['Stresses'][cost] and old['Orders']==0 and
        not old['CloudActivated'],'RANGE_GEOMETRY_CONTROL')
    prior=next(b for b in old['CommonBooks'] if b['Id']=='RANGE_ORTHOGONAL_AMPLITUDE_61')
    original=next(b for b in summary['Pairs'] if b['Alternative']==prior['Id'])
    names=read(Path('research/pav1_market_time_fx_1.json'))['Instruments'];plan0=read(root/'plan.json')
    plan=dict(plan0,Study=p['Study'],OriginalInstruments=names,Variants=variants());path=work/'range-plan.json';write(path,plan)
    registry=estate.risk.restore_registry(work,estate.check());need(sha(registry)==summary['RegistrySha256'],'RANGE_GEOMETRY_SAME_REGISTRY')
    OUT.mkdir();write(OUT/'registered-plan.json',plan);out=work/'result';out.mkdir()
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS='1',MXM_ECONOMIC_PAIRED_DISTRIBUTION='1',MXM_ECONOMIC_COMPACT_REGISTRY='1',
        MXM_ECONOMIC_COMPACT_PATH='1',MXM_ECONOMIC_STREAM_REGISTRY='1',MXM_ECONOMIC_MAPPED_PROTECTION='1',
        MXM_ECONOMIC_COMPACT_CLOCK_INDEX='1',MXM_ECONOMIC_CHRONOLOGICAL_CLOCK_CURSOR='1',MXM_ECONOMIC_CAPTURE_CLOCK_TRACE='1',
        DOTNET_GCHeapHardLimit='0x280000000')
    started=time.monotonic()
    with (OUT/'progress.log').open('w') as log:
        proc=subprocess.Popen(['dotnet',parent.REPLAY,'--owner-standalone-estate-controls',str(path),str(root/'source.json'),str(out),
            str(root/'verified-protection'),str(p['Stresses'][cost]),str(registry)],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,'RANGE_GEOMETRY_NATIVE_EXECUTION')
    elapsed=Decimal(str(time.monotonic()-started));result=read(out/'result.json')
    need(result['Study']==p['Study'] and result['SourceSha256']==p['SourceSha256'] and result['ProtocolSha256']==sha(path) and
        result['SharedPortfolioEvaluations']==4 and result['Orders']==0 and not result['CloudActivated'],'RANGE_GEOMETRY_RESULT')
    rows=[]
    fields=('Closed','ClosedNetEur','AllTerminalNetEur','UnknownEquityClocks','SampledDrawdown','Hard21AllFullRegisteredWeeks')
    for book in result['CommonBooks']:
        if book['Id'].startswith('CASH'):continue
        row=dict(Id=book['Id'],Result={k:book['Result'].get(k) for k in fields},Full=parent.metrics(book),
            Later=parent.metrics(book,result['EvaluationFrom']))
        rows.append(row);print('RANGE_SOURCE_GEOMETRY '+exact_json(row),flush=True)
    write(OUT/'summary.json',dict(Study=p['Study'],Stress=result['Stress'],SourceSha256=p['SourceSha256'],RegistrySha256=sha(registry),
        ParentArtifact=spec,FullAmplitudeControl=dict(Id=prior['Id'],Result={k:prior['Result'].get(k) for k in fields},
            Full=parent.metrics(prior),Later=parent.metrics(prior,result['EvaluationFrom'])),
        OriginalRangeControl=dict(Result=original['ControlResult'],Full=original['ControlFull'],Later=original['ControlLater']),
        Alternatives=rows,NativeSeconds=elapsed,OriginalControlsReplayed=0,SourceBrokerRequests=0,
        Orders=0,CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False))
    for file in ('result.json','holding-valuation-gaps.json','clock-trace-benchmark.json'):(OUT/file).write_bytes((out/file).read_bytes())
    checkpoints=sorted((out/'checkpoints').glob('*/*.json'))
    need(len(checkpoints)==8,'RANGE_GEOMETRY_FULL_NATIVE_CHECKPOINTS')
    public,_=derive_recipient(os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode())
    seal_files([(f,f.relative_to(out)) for f in checkpoints]+[(path,Path('registered-plan.json')),(out/'result.json',Path('result.json'))],
        Path('range-source-geometry-protected'),public,os.environ['GITHUB_RUN_ID'],p['Study'],p['SourceSha256'],protocol_sha=sha(path))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path)
    a.add_argument('--cost',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.cost)
