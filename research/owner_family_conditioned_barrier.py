"""Mechanism-specific closed-state monetary barrier hypotheses, not a promotion.
Use original isolated funded books as controls. All active alternatives have
EUR300 each for comparison; their capital/returns are never aggregated.
"""
import argparse, os, subprocess
from pathlib import Path
from decimal import Decimal as D
from .decode import need
from .merge_eur_scenarios import read, exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_standalone_estate_controls as standalone
from . import owner_range_source_geometry as range_source
from . import owner_complementary_sources as complementary
from . import owner_estate_staged_recovery as staged
from . import owner_estate_monetary_competition as estate
from . import owner_lifecycle_estimation as selection
from .owner_pav1_market_time import REPLAY

STUDY='MONETARY_FAMILY_CONDITIONED_BARRIER_1'
OUT=Path('family-conditioned-barrier-public')
SOURCE='8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4'
REGISTRY='41528a208fa402ce05a3277de4ccc485ed0ffb786ec456e591022ab2692111dc'
STRESS=(D(0),D('.5'),D(1))
CONTROLS=('M5_FOLLOW_61','M5_REVERSE_61','RANGE_PEER_AMPLITUDE_61','V33_ORTHOGONAL_AMPLITUDE_61')
FAMILIES=('M5_FOLLOW','M5_REVERSE','RANGE_CONTINUATION','V33_MULTISCALE_ACTIVITY')
RANGE_RUN=46531156613
RANGE_PINS=((15432102435,'7f4fcf4fa7cef3c7124c98e4cc96c06260a0ca260d8c7cf129bd5533ea91ec8e'),
    (15431653689,'55f94e838c562f24d2052755d92789e837b72ddb22a4d7740a1c3e2ff5bb1abc'),
    (15433390281,'845624423f2f131e7322f007a6fc7f071704c362116c7bb2bed5180cb993007d'))

def bases():
    rows=standalone.variants()+range_source.variants()+complementary.variants()
    d={v['Id']:v for v in rows}
    return [d[c] for c in CONTROLS]

def variants():
    return [dict(Id=f+'_BARRIER_H'+str(h),UniverseCount=61,Profile=dict(b['Profile'],FamilyBarrierHorizonBars=h))
        for f,b in zip(FAMILIES,bases()) for h in (1,2)]

def check():
    rows=variants();bs=bases()
    need(len(rows)==8 and len({v['Id'] for v in rows})==8 and
         tuple(b['Profile']['EconomicMechanism'] for b in bs)==FAMILIES,'FAMILY_BARRIER_SCOPE')
    for i,b in enumerate(bs):
        for v in rows[2*i:2*i+2]:
            p=v['Profile'];need({k:x for k,x in p.items() if k!='FamilyBarrierHorizonBars'}==b['Profile'] and
                p['UseStandaloneEconomicProtection'] and p['MinimumContractVolumeOnly'] and
                p['ReservePreventiveDrawdownHeadroom'] and p['PersistWitnessedPortfolioCloseUntilExecutable'] and
                p['ReserveMarginForStopRisk'] and p['KeepAdmissionRiskAtFill'] and p['ResizeWithinAdmissionRiskAtFill'],
                'FAMILY_BARRIER_CONTROL_PARITY')

def load_controls(work,plan,cost):
    pins=read(Path('research/standalone_estate_consolidation_1.json'))
    pin=pins['Artifacts'][cost];rp=RANGE_PINS[cost]
    comp=read(Path('research/monetary_range_source_geometry_1.json'));cp=comp['ParentArtifacts'][cost]
    specs=[(pin['Id'],pins['Run'],pin['Sha256'],'MONETARY_STANDALONE_ESTATE_CONTROLS_1',CONTROLS[:2]),
        (rp[0],RANGE_RUN,rp[1],'MONETARY_RANGE_SOURCE_GEOMETRY_1',CONTROLS[2:3]),
        (cp['Id'],comp['ParentRun'],cp['Sha256'],'MONETARY_COMPLEMENTARY_SOURCES_1',CONTROLS[3:])]
    controls={};proof=[]
    for i,(aid,run,digest,study,names) in enumerate(specs):
        folder=work/f'control-{i}';verified_download(aid,run,digest,folder)
        d=read(folder/'result.json')
        need(d['Study']==study and d['SourceSha256']==SOURCE and d['Stress']==STRESS[cost] and
            d['ProtocolSha256']==sha(folder/'registered-plan.json') and
            all(d[k]==plan[k] for k in ('Start','SelectionFrom','EvaluationFrom','End','EvidenceManifestSha256')) and
            d['Orders']==0 and not d['CloudActivated'],'FAMILY_BARRIER_CONTROL_BINDING')
        if i==0:need(read(folder/'source-binding.json')['RegistrySha256']==REGISTRY,'FAMILY_BARRIER_CONTROL_REGISTRY')
        else:need(read(folder/'summary.json')['RegistrySha256']==REGISTRY,'FAMILY_BARRIER_CONTROL_REGISTRY')
        for b in d['CommonBooks']:
            if b['Id'] in names:
                base=next(x for x in bases() if x['Id']==b['Id'])['Profile']
                need(all(b['Profile'].get(k,False if type(v) is bool else None)==v for k,v in base.items()) and
                     b['Result']['InitialCapitalEur']==300,'FAMILY_BARRIER_CONTROL_PROFILE')
                controls[b['Id']]=b
        proof.append(dict(Artifact=aid,Run=run,Sha256=digest,ResultSha256=sha(folder/'result.json')))
    need(set(controls)==set(CONTROLS),'FAMILY_BARRIER_CONTROL_SET')
    return controls,proof

def evaluate(work,cost):
    check();root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==SOURCE,'FAMILY_BARRIER_SOURCE')
    old=read(root/'plan.json');names=read(Path('research/pav1_market_time_fx_1.json'))['Instruments']
    need(len(names)==25 and len(old['OriginalInstruments'])==61 and set(names)<=set(old['OriginalInstruments']),'FAMILY_BARRIER_UNIVERSE')
    plan=dict(old,Study=STUDY,OriginalInstruments=names,Variants=variants());path=work/'family-barrier-plan.json';write(path,plan)
    prior,pins=load_controls(work,plan,cost)
    registry=estate.risk.restore_registry(work,estate.check());need(sha(registry)==REGISTRY,'FAMILY_BARRIER_VALUATION_PARITY')
    OUT.mkdir();write(OUT/'registered-plan.json',plan)
    out=work/'result';out.mkdir()
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS='1',MXM_ECONOMIC_PAIRED_DISTRIBUTION='1',
        MXM_ECONOMIC_COMPACT_REGISTRY='1',MXM_ECONOMIC_COMPACT_PATH='1',MXM_ECONOMIC_STREAM_REGISTRY='1',
        MXM_ECONOMIC_MAPPED_PROTECTION='1',MXM_ECONOMIC_COMPACT_CLOCK_INDEX='1',MXM_ECONOMIC_CHRONOLOGICAL_CLOCK_CURSOR='1',
        DOTNET_GCHeapHardLimit='0x280000000')
    with (OUT/'progress.log').open('w') as log:
        proc=subprocess.Popen(['dotnet',REPLAY,'--owner-standalone-estate-controls',str(path),str(root/'source.json'),
            str(out),str(root/'verified-protection'),str(STRESS[cost]),str(registry)],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,'FAMILY_BARRIER_NATIVE_EXECUTION')
    result=read(out/'result.json')
    need(result['Study']==STUDY and result['SourceSha256']==SOURCE and result['ProtocolSha256']==sha(path) and
        result['Stress']==STRESS[cost] and result['SharedPortfolioEvaluations']==9 and result['Orders']==0 and
        not result['CloudActivated'] and not result['EconomicPromotionCertified'] and not result['IndependentConfirmationCertified'],
        'FAMILY_BARRIER_RESULT_BINDING')
    current={b['Id']:b for b in result['CommonBooks']};fields=('Closed','ClosedGrossEur','ClosedNetEur','AllTerminalNetEur',
        'UnknownEquityClocks','UnknownFundingWindows','SampledDrawdown','Hard21AllFullRegisteredWeeks',
        'MaxSampledHeldPendingMarginFraction','NativeDecisions','Weeks')
    pairs=[]
    for i,f in enumerate(FAMILIES):
        a=prior[CONTROLS[i]]
        for v in variants()[2*i:2*i+2]:
            b=current[v['Id']];need(b['Result']['InitialCapitalEur']==300,'FAMILY_BARRIER_CAPITAL')
            def describe(book):
                return dict(Result={k:book['Result'].get(k) for k in fields},
                    Full=complementary.metrics(book),Later=complementary.metrics(book,result['EvaluationFrom']),
                    HeldOutMonetary=book['HeldOutMonetary'])
            pair=dict(Family=f,Control=a['Id'],Alternative=b['Id'],Original=describe(a),New=describe(b))
            pairs.append(pair);print('FAMILY_BARRIER_NATIVE_CONTRAST '+exact_json(pair),flush=True)
    for name in ('result.json','holding-valuation-gaps.json'):(OUT/name).write_bytes((out/name).read_bytes())
    write(OUT/'summary.json',dict(Study=STUDY,Stress=STRESS[cost],SourceSha256=SOURCE,RegistrySha256=REGISTRY,
        ProtocolSha256=sha(path),PriorControls=pins,Pairs=pairs,NativeEvaluations=8,CashControls=1,
        SelectionMultiplicity=24,ControlsReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        IndependentConfirmation=False,EconomicPromotion=False))
    print('FAMILY_BARRIER_SCENARIO_COMPLETE',cost,flush=True)

def combine(work):
    rows=[];summaries=[]
    for cost in range(3):
        folder=work/f'S{cost}';s=read(folder/'summary.json');r=read(folder/'result.json')
        need(s['Study']==r['Study']==STUDY and s['Stress']==r['Stress']==STRESS[cost] and
            s['SourceSha256']==r['SourceSha256']==SOURCE and s['ProtocolSha256']==r['ProtocolSha256']==sha(folder/'registered-plan.json') and
            s['NativeEvaluations']==8 and s['Orders']==r['Orders']==0,'FAMILY_BARRIER_COMBINE')
        rows.extend(r['Selection']);summaries.append(s)
    need(len({x['ProtocolSha256'] for x in summaries})==1,'FAMILY_BARRIER_COMBINE_PLAN')
    decision=selection.corrected_selection(rows,D('2.87'))
    OUT.mkdir();write(OUT/'aggregate.json',dict(Study=STUDY,NativeEvaluations=24,CashControls=3,
        ChronologicalSelectionDiagnostic=decision,SelectionMultiplicity=24,SelectionPenalty=D('2.87'),
        Scenarios=summaries,CapitalAdditive=False,PortfolioComplementarityCertified=False,
        IndependentConfirmation=False,EconomicPromotion=False,Orders=0,CloudActivated=False))

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate','combine']);a.add_argument('--work',type=Path)
    a.add_argument('--cost',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.cost)
    elif v.stage=='combine':combine(v.work)
