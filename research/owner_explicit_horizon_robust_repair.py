"""Explicit H1 plus M15 fill corroboration; robust natural repair destinations.
Frozen standalone controls are evidence, not policies to replay.
All alternatives each use the same 300 EUR book, never pooled by addition.
"""
import argparse, os, subprocess
from collections import Counter
from decimal import Decimal as D, localcontext
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read, exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_standalone_estate_controls as parent
from . import owner_pav1_normalized_transition as normalized
from . import owner_family_conditioned_barrier as prior_family
from . import owner_estate_staged_recovery as staged
from . import owner_estate_monetary_competition as estate
from . import owner_lifecycle_estimation as selection
from .owner_pav1_market_time import REPLAY

STUDY='MONETARY_EXPLICIT_HORIZON_ROBUST_REPAIR_1'
OUT=Path('explicit-horizon-robust-repair-public')
SOURCE=prior_family.SOURCE
REGISTRY=prior_family.REGISTRY
STRESSES=prior_family.STRESS
NORM_RUN=46197172932
NORM_PINS=((15284570921,'ece46ab06661327d17e66bb53495d740c48d385592b647d878f5b0b98b6feebd'),
           (15284491279,'0f14b990d7dd11bd66d7897623850a7a9ba65bd8b3def42a28b0d30b326c8a50'),
           (15284128568,'011e07c07908cdf995de64bfedee3b8b699946456cdcf6990563bf404e12a7df'))

def specs():
    original={v['Id']:v for v in parent.variants()}
    norm={v['Id']:v for v in normalized.variants()}
    rows=[]
    for n in (25,61):
        for normal in (False,True):
            prefix='PAV1_NORM_' if normal else 'PAV1_'
            risk=f'{prefix}RISK_{n}';clock=f'{prefix}CLOCK_{n}'
            base=(norm if normal else original)[clock]
            p=dict(base['Profile'],RequirePav1DualHorizonAtFill=True)
            rows.append((dict(Id=f'{prefix}DUAL_FILL_{n}',UniverseCount=n,Profile=p),(risk,clock)))
    for family,source in (('EQUILIBRIUM_REVERSION','ROBUST_EQUILIBRIUM'),('INTERMARKET_DISLOCATION','ROBUST_INTERMARKET')):
        name=family+'_61';base=original[name]
        for mode in ('CENTER','DISPERSION'):
            p=dict(base['Profile'],PredictiveSignalSource=source+'_'+mode)
            rows.append((dict(Id=family+'_ROBUST_'+mode+'_61',UniverseCount=61,Profile=p),(name,)))
    return rows

def check():
    rows=specs();need(len(rows)==8 and len({v['Id'] for v,_ in rows})==8,'DUAL_REPAIR_REGISTRATION')
    for v,controls in rows:
        p=v['Profile']
        need(all(p.get(k) is True for k in ('UseStandaloneEconomicProtection','ReserveObservedBarGaps',
            'ReserveMarginForStopRisk','UseWitnessedPortfolioDrawdownGuard','ReservePreventiveDrawdownHeadroom',
            'PersistWitnessedPortfolioCloseUntilExecutable','KeepAdmissionRiskAtFill','ResizeWithinAdmissionRiskAtFill',
            'MinimumContractVolumeOnly','UseMarketTimeFxValuation')),'DUAL_REPAIR_PROTECTION')
        if v['Id'].startswith('PAV1'):
            need(p['MatchEconomicTransitionHorizonAtFill'] and p['RequirePav1DualHorizonAtFill'] and
                not p.get('RequirePav1FastAgreement') and p['EconomicGeometryTimeframe']=='H1' and len(controls)==2,'DUAL_REPAIR_HORIZONS')
    assert set(('RISK','CLOCK'))==set(x.split('_')[-2] for x in rows[0][1])

def load_controls(work,plan,cost):
    pins=read(Path('research/standalone_estate_consolidation_1.json'))
    pin=pins['Artifacts'][cost];np=NORM_PINS[cost]
    pairs=((pin['Id'],pins['Run'],pin['Sha256'],'MONETARY_STANDALONE_ESTATE_CONTROLS_1'),
           (np[0],NORM_RUN,np[1],'MONETARY_PAV1_NORMALIZED_TRANSITION_1'))
    wanted={x for _,ids in specs() for x in ids};books={};proof=[]
    for i,(aid,run,digest,study) in enumerate(pairs):
        folder=work/f'control-{i}';verified_download(aid,run,digest,folder)
        d=read(folder/'result.json')
        need(d['Study']==study and d['SourceSha256']==SOURCE and d['Stress']==STRESSES[cost] and
            d['ProtocolSha256']==sha(folder/'registered-plan.json') and
            all(d[k]==plan[k] for k in ('Start','SelectionFrom','EvaluationFrom','End','EvidenceManifestSha256')) and
            d['Orders']==0 and not d['CloudActivated'],'DUAL_REPAIR_CONTROL_BINDING')
        evidence=read(folder/('source-binding.json' if i==0 else 'summary.json'))
        need(evidence['RegistrySha256']==REGISTRY,'DUAL_REPAIR_CONTROL_REGISTRY')
        for b in d['CommonBooks']:
            if b['Id'] in wanted:
                need(b['Result']['InitialCapitalEur']==300 and b['Id'] not in books,'DUAL_REPAIR_CONTROL_CAPITAL')
                books[b['Id']]=b
        proof.append(dict(Artifact=aid,Run=run,Sha256=digest,ResultSha256=sha(folder/'result.json')))
    need(set(books)==wanted,'DUAL_REPAIR_CONTROL_INVENTORY')
    for v,ids in specs():
        anchor=books[ids[-1]]['Profile'];alter=v['Profile']
        keys=set(alter)-{'RequirePav1DualHorizonAtFill','PredictiveSignalSource'}
        need(all(anchor.get(k,False if type(alter[k]) is bool else None)==alter[k] for k in keys),'DUAL_REPAIR_PROFILE_PARITY')
    return books,proof

def profile_metrics(book,from_at=None):
    rows=[e for e in book['Details']['Episodes'] if from_at is None or e['CloseAt']>=from_at]
    known=[e for e in rows if e['NetEur'] is not None]
    with localcontext() as ctx:
        ctx.prec=80
        gross=sum((e['GrossEur'] for e in rows),D(0));net=sum((e['NetEur'] for e in known),D(0))
        risk=sum((e['ReservedRiskAtAdmissionEur'] for e in rows),D(0))
        top=sorted((e['NetEur'] for e in known),reverse=True)[:5]
        return dict(Closed=len(rows),Known=len(known),GrossEur=gross,NetEur=net if len(rows)==len(known) else None,
            NetPerClosedEur=net/len(rows) if rows and len(known)==len(rows) else None,
            NetPerAdmissionRisk=net/risk if risk>0 and len(known)==len(rows) else None,
            Positive=sum(e['NetEur']>0 for e in known),Negative=sum(e['NetEur']<0 for e in known),
            TopFiveNetEur=sum(top,D(0)),ResidualWithoutTopFiveDescriptive=net-sum(top,D(0)) if len(known)==len(rows) else None,
            ExitReasons=dict(Counter(e['ExitReason'] for e in rows)))

def admissions(book):
    d={}
    for a in book['Details']['Admissions']:
        k=(a['Symbol'],a['Side'],a['DecisionAt'])
        need(k not in d,'DUAL_REPAIR_ADMISSION_KEY')
        d[k]=a
    return d

def paired(a,b):
    x=admissions(a);y=admissions(b);common=x.keys()&y.keys()
    return dict(ControlAdmissions=len(x),AlternativeAdmissions=len(y),CommonAdmissions=len(common),
        ControlOnly=len(x.keys()-y.keys()),AlternativeOnly=len(y.keys()-x.keys()),
        ControlFilled=sum(v['FillAt'] is not None for v in x.values()),AlternativeFilled=sum(v['FillAt'] is not None for v in y.values()),
        SameActualFill=sum(x[k]['FillAt'] is not None and x[k]['FillAt']==y[k]['FillAt'] and x[k]['Units']==y[k]['Units'] for k in common),
        MissingAdmissionNotRejection=True)

def evaluate(work,cost):
    check();root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==SOURCE,'DUAL_REPAIR_SOURCE')
    old=read(root/'plan.json');names=read(Path('research/pav1_market_time_fx_1.json'))['Instruments']
    need(len(names)==25 and len(old['OriginalInstruments'])==61 and set(names)<=set(old['OriginalInstruments']),'DUAL_REPAIR_UNIVERSE')
    plan=dict(old,Study=STUDY,OriginalInstruments=names,Variants=[v for v,_ in specs()]);path=work/'dual-repair-plan.json';write(path,plan)
    prior,pins=load_controls(work,plan,cost)
    registry=estate.risk.restore_registry(work,estate.check());need(sha(registry)==REGISTRY,'DUAL_REPAIR_REGISTRY')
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
        need(proc.wait()==0,'DUAL_REPAIR_NATIVE_EXECUTION')
    for name in ('result.json','holding-valuation-gaps.json'):(OUT/name).write_bytes((out/name).read_bytes())
    result=read(OUT/'result.json')
    need(result['Study']==STUDY and result['SourceSha256']==SOURCE and result['ProtocolSha256']==sha(path) and
         result['Stress']==STRESSES[cost] and result['SharedPortfolioEvaluations']==9 and result['Orders']==0 and
         not result['CloudActivated'] and not result['EconomicPromotionCertified'] and not result['IndependentConfirmationCertified'],
         'DUAL_REPAIR_RESULT')
    current={b['Id']:b for b in result['CommonBooks']};reports=[]
    fields=('Closed','ClosedGrossEur','ClosedNetEur','AllTerminalNetEur','UnknownEquityClocks','UnknownFundingWindows',
            'SampledDrawdown','Hard21AllFullRegisteredWeeks','Weeks','MaxSampledHeldPendingMarginFraction')
    def describe(b):
        return dict(Result={k:b['Result'].get(k) for k in fields},
            Full=profile_metrics(b),Later=profile_metrics(b,result['EvaluationFrom']),
            NativeDecisions=b['Result']['NativeDecisions'])
    for v,ids in specs():
        b=current[v['Id']];need(b['Result']['InitialCapitalEur']==300,'DUAL_REPAIR_CAPITAL')
        comparisons=[dict(Control=k,Original=describe(prior[k]),AdmissionContrast=paired(prior[k],b)) for k in ids]
        reports.append(dict(Alternative=b['Id'],New=describe(b),Comparisons=comparisons))
        print('DUAL_REPAIR_RESULT '+exact_json(dict(Id=b['Id'],Closed=b['Result']['Closed'],Net=b['Result']['ClosedNetEur'],
            Terminal=b['Result']['AllTerminalNetEur'],Hard21=b['Result']['Hard21AllFullRegisteredWeeks'])),flush=True)
    write(OUT/'summary.json',dict(Study=STUDY,Stress=STRESSES[cost],SourceSha256=SOURCE,RegistrySha256=REGISTRY,
        ProtocolSha256=sha(path),PriorControls=pins,Reports=reports,NativeEvaluations=8,CashControls=1,
        ControlsReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False))

def combine(work):
    summaries=[];rows=[]
    for cost in range(3):
        folder=work/f'S{cost}';s=read(folder/'summary.json');r=read(folder/'result.json')
        need(s['Study']==r['Study']==STUDY and s['Stress']==r['Stress']==STRESSES[cost] and
            s['SourceSha256']==r['SourceSha256']==SOURCE and s['ProtocolSha256']==r['ProtocolSha256']==sha(folder/'registered-plan.json') and
            s['NativeEvaluations']==8 and s['Orders']==r['Orders']==0,'DUAL_REPAIR_COMBINE')
        summaries.append(s);rows.extend(r['Selection'])
    need(len({s['ProtocolSha256'] for s in summaries})==1,'DUAL_REPAIR_PLAN')
    OUT.mkdir();write(OUT/'aggregate.json',dict(Study=STUDY,NativeEvaluations=24,CashControls=3,
        Scenarios=summaries,ChronologicalSelectionDiagnostic=selection.corrected_selection(rows,D('2.87')),
        SelectionMultiplicity=24,SelectionPenalty=D('2.87'),CapitalAdditive=False,PortfolioComplementarityCertified=False,
        IndependentConfirmation=False,EconomicPromotion=False,Orders=0,CloudActivated=False))

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate','combine']);a.add_argument('--work',type=Path)
    a.add_argument('--cost',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.cost)
    elif v.stage=='combine':combine(v.work)
