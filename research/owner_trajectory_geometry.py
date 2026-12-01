"""Funded destination-geometry experiment on the existing EUR300 common ledger."""
import argparse,os,subprocess
from decimal import Decimal
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_complementary_sources as parent
from . import owner_estate_staged_recovery as staged
from . import owner_estate_monetary_competition as estate

REG=Path('research/monetary_trajectory_geometry_1.json')
OUT=Path('trajectory-geometry-public')
STUDY='MONETARY_TRAJECTORY_GEOMETRY_1'
FAMILIES=['RANGE_ORTHOGONAL_AMPLITUDE_61','V33_ORTHOGONAL_AMPLITUDE_61']
MODES=['TRAJECTORY_EMPIRICAL_GEOMETRY','TRAJECTORY_CONDITIONAL_GEOMETRY','TRAJECTORY_AVAILABLE_GEOMETRY']

def variants():
    originals={v['Id']:v for v in parent.variants()}
    return [dict(Id=f.split('_')[0]+'_'+mode+'_61',UniverseCount=61,
        Profile=dict(originals[f]['Profile'],PredictiveSignalSource=mode)) for f in FAMILIES for mode in MODES]

def check():
    p=read(REG);base=parent.check()
    need(p['Study']==STUDY and p['Exposure']=='PROJECT_EXPOSED_CONDITIONAL_DEVELOPMENT' and
        p['SourceSha256']==base['SourceSha256'] and p['ParentProtocolSha256']==base['ParentProtocolSha256'] and
        p['Families']==FAMILIES and p['Modes']==MODES and p['AvailabilityHierarchy']==[7,3,4,0] and
        p['Destination']=='MEDIAN_SIDE_FAVORABLE_PATH_H1_FIXED_AT_CLOSED_STATE' and p['Stresses']==[0,Decimal('.5'),1] and
        p['CapitalEur']==300 and p['ActiveEvaluations']==18 and p['CashControls']==3 and p['ParentRun']==46527384755 and
        p['InformationRun']==46661823890 and len(p['ParentArtifacts'])==3 and
        p['Orders']==p['SourceBrokerRequests']==0 and not p['CloudActivated'] and not p['IndependentConfirmation'] and not p['EconomicPromotion'],
        'TRAJECTORY_GEOMETRY_REGISTRATION')
    originals={v['Id']:v for v in parent.variants()}
    for i,v in enumerate(variants()):
        base=originals[FAMILIES[i//3]]['Profile']
        need({k:w for k,w in v['Profile'].items() if k!='PredictiveSignalSource'}==
             {k:w for k,w in base.items() if k!='PredictiveSignalSource'},'TRAJECTORY_ONLY_DESTINATION_AXIS')
    return p

def evaluate(work,cost):
    p=check();root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==p['SourceSha256'] and receipt['ProtocolSha256']==p['ParentProtocolSha256'],'TRAJECTORY_FUNDED_SOURCE')
    pin=p['ParentArtifacts'][cost];verified_download(pin['Id'],p['ParentRun'],pin['Sha256'],work/'control')
    old=read(work/'control/result.json');summary=read(work/'control/summary.json')
    need(old['Study']==parent.check()['Study'] and old['SourceSha256']==p['SourceSha256'] and old['Stress']==p['Stresses'][cost] and
        old['ProtocolSha256']==sha(work/'control/registered-plan.json') and old['Orders']==0 and not old['CloudActivated'],'TRAJECTORY_CONTROL_BINDING')
    plan0=read(root/'plan.json');names=read(Path('research/pav1_market_time_fx_1.json'))['Instruments']
    need(len(names)==25 and len(plan0['OriginalInstruments'])==61 and set(names)<=set(plan0['OriginalInstruments']),'TRAJECTORY_FUNDED_UNIVERSE')
    plan=dict(plan0,Study=STUDY,OriginalInstruments=names,Variants=variants());path=work/'trajectory-geometry-plan.json';write(path,plan)
    need(all(old[k]==plan[k] for k in ('Start','SelectionFrom','EvaluationFrom','End','EvidenceManifestSha256')),'TRAJECTORY_ALIGNED_CONTROLS')
    registry=estate.risk.restore_registry(work,estate.check());need(sha(registry)==summary['RegistrySha256'],'TRAJECTORY_SAME_REGISTRY')
    OUT.mkdir();write(OUT/'registered-plan.json',plan);out=work/'result';out.mkdir()
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS='1',MXM_ECONOMIC_PAIRED_DISTRIBUTION='1',MXM_ECONOMIC_COMPACT_REGISTRY='1',
        MXM_ECONOMIC_COMPACT_PATH='1',MXM_ECONOMIC_STREAM_REGISTRY='1',MXM_ECONOMIC_MAPPED_PROTECTION='1',
        MXM_ECONOMIC_COMPACT_CLOCK_INDEX='1',MXM_ECONOMIC_CHRONOLOGICAL_CLOCK_CURSOR='1',MXM_ECONOMIC_CAPTURE_CLOCK_TRACE='1',
        DOTNET_GCHeapHardLimit='0x280000000')
    with (OUT/'progress.log').open('w') as log:
        proc=subprocess.Popen(['dotnet',parent.REPLAY,'--owner-standalone-estate-controls',str(path),str(root/'source.json'),str(out),
            str(root/'verified-protection'),str(p['Stresses'][cost]),str(registry)],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,'TRAJECTORY_FUNDED_NATIVE')
    result=read(out/'result.json')
    need(result['Study']==STUDY and result['SourceSha256']==p['SourceSha256'] and result['ProtocolSha256']==sha(path) and
        result['SharedPortfolioEvaluations']==7 and result['Orders']==0 and not result['CloudActivated'] and
        not result['IndependentConfirmationCertified'] and not result['EconomicPromotionCertified'],'TRAJECTORY_FUNDED_RESULT')
    fields=('Closed','ClosedNetEur','AllTerminalNetEur','UnknownEquityClocks','SampledDrawdown','Hard21AllFullRegisteredWeeks')
    def describe(book):
        return dict(Id=book['Id'],Result={k:book['Result'].get(k) for k in fields},
            Full=parent.metrics(book),Later=parent.metrics(book,result['EvaluationFrom']))
    prior={b['Id']:b for b in old['CommonBooks']}
    current={b['Id']:b for b in result['CommonBooks']}
    rows=[]
    for i,f in enumerate(FAMILIES):
        rows.append(dict(Family=f,Original=describe(prior[f]),Alternatives=[describe(current[v['Id']]) for v in variants()[3*i:3*i+3]]))
    write(OUT/'summary.json',dict(Study=STUDY,Stress=p['Stresses'][cost],SourceSha256=p['SourceSha256'],ProtocolSha256=sha(path),
        RegistrySha256=sha(registry),ParentArtifact=pin,Rows=rows,OriginalControlsReplayed=0,SourceBrokerRequests=0,Orders=0,
        CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False))
    for file in ('result.json','holding-valuation-gaps.json','clock-trace-benchmark.json'):
        (OUT/file).write_bytes((out/file).read_bytes())

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);a.add_argument('--cost',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.cost)
