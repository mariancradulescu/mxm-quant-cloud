"""Causal archive-only and regularized own-book feedback; controls never rerun."""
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
from . import owner_pav1_normalized_transition as parent
from . import owner_pav1_funded_calibration as funded
from .owner_pav1_market_time import REPLAY
REG=Path('research/monetary_pav1_archive_feedback_1.json')
OUT=Path('pav1-archive-feedback-public')
def variants(archives=None):
    rows=[]
    for v in parent.variants():
        if '_NORM_RISK_' not in v['Id']:continue
        n=v['UniverseCount']
        for mode in ('REGULARIZED','ARCHIVED'):
            archived=mode=='ARCHIVED'
            row=dict(Id=f'PAV1_NORM_RISK_{mode}_{n}',UniverseCount=n,Profile=dict(v['Profile'],
                CalibrateTransitionFromFundedOutcomes=True,FundedTransitionPriorDays=12,UseArchivedTransitionOutcomes=archived))
            if archived:row['ArchivedOutcomes']=(archives or {}).get(n,[])
            rows.append(row)
    return rows
def check():
    p=read(REG);funded.check()
    need(p['Study']=='MONETARY_PAV1_ARCHIVE_FEEDBACK_1' and p['Models']==[v['Id'] for v in variants()] and
        p['Stresses']==[0,Decimal('.5'),1] and p['CapitalEur']==300 and p['PriorDays']==12 and p['ActiveEvaluations']==12 and
        p['CashControls']==3 and p['ParentRun']==46316204317 and len(p['ParentArtifacts'])==3 and
        len({a['Id'] for a in p['ParentArtifacts']})==3 and all(len(a['Sha256'])==64 for a in p['ParentArtifacts']) and
        p['Orders']==p['SourceBrokerRequests']==0 and not p['CloudActivated'] and not p['IndependentConfirmation'],'ARCHIVE_FEEDBACK_REGISTRATION')
    return p
def labels(book,selection,end):
    admissions={a['PositionId']:a for a in book['Details']['Admissions']}
    result=[]
    for e in book['Details']['Episodes']:
        a=admissions.get(e['PositionId'])
        if (not a or e.get('ReconciledAt') is None or e.get('NetEur') is None or e.get('GrossEur') is None or
            e.get('CrossedUnknownHistory') or not (e.get('ReservedRiskAtFillEur') or 0)>0):continue
        if not selection<=a['DecisionAt']<=e['OpenAt']<=e['CloseAt']<=e['ReconciledAt']<end:continue
        result.append(dict(PositionId=e['PositionId'],Family=e['Family'],Side=e['Side'],ClosedAt=e['CloseAt'],
            AvailableAt=e['ReconciledAt'],GrossEur=e['GrossEur'],NetEur=e['NetEur'],RiskEur=e['ReservedRiskAtFillEur'],
            ArchiveSymbol=e['Symbol'],DecisionAt=a['DecisionAt']))
    need(len({x['PositionId'] for x in result})==len(result),'ARCHIVE_DUPLICATE_LABEL')
    return sorted(result,key=lambda x:(x['AvailableAt'],x['PositionId']))
def evaluate(work,cost):
    p=check();base=parent.check();prior=funded.check()
    root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==base['SourceSha256'] and receipt['ProtocolSha256']==base['ParentProtocolSha256'],'ARCHIVE_FEEDBACK_SOURCE')
    names=read(Path('research/pav1_market_time_fx_1.json'))['Instruments'];plan0=read(root/'plan.json')
    need(len(names)==25 and len(plan0['OriginalInstruments'])==61 and set(names)<=set(plan0['OriginalInstruments']),'ARCHIVE_FEEDBACK_SCOPE')
    oldspec=prior['ParentArtifacts'][cost];newspec=p['ParentArtifacts'][cost]
    verified_download(oldspec['Id'],prior['ParentRun'],oldspec['Sha256'],work/'control')
    verified_download(newspec['Id'],p['ParentRun'],newspec['Sha256'],work/'funded')
    registry=estate.risk.restore_registry(work,estate.check())
    reports=[]
    for tag,study in (('control',base['Study']),('funded',prior['Study'])):
        folder=work/tag;res=read(folder/'result.json');summary=read(folder/'summary.json')
        need(res['Study']==study and res['SourceSha256']==base['SourceSha256'] and res['Stress']==p['Stresses'][cost] and
            res['ProtocolSha256']==sha(folder/'registered-plan.json') and res['Orders']==0 and not res['CloudActivated'] and
            summary['RegistrySha256']==sha(registry),'ARCHIVE_FEEDBACK_PARENT_BINDING')
        reports.append({b['Id']:b for b in res['CommonBooks']})
    old,new=reports
    archives={n:labels(old[f'PAV1_NORM_RISK_{n}'],plan0['SelectionFrom'],plan0['End']) for n in (25,61)}
    need(all(archives.values()),'ARCHIVE_FEEDBACK_NO_RECONCILED_CONTROL_LABELS')
    plan=dict(plan0,Study=p['Study'],OriginalInstruments=names,Variants=variants(archives));path=work/'archive-feedback-plan.json';write(path,plan)
    OUT.mkdir();write(OUT/'registered-plan.json',plan)
    out=work/'result';out.mkdir()
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS='1',MXM_ECONOMIC_PAIRED_DISTRIBUTION='1',MXM_ECONOMIC_COMPACT_REGISTRY='1',
        MXM_ECONOMIC_COMPACT_PATH='1',MXM_ECONOMIC_STREAM_REGISTRY='1',DOTNET_GCHeapHardLimit='0x280000000')
    with (OUT/'progress.log').open('w') as log:
        proc=subprocess.Popen(['dotnet',REPLAY,'--owner-standalone-estate-controls',str(path),str(root/'source.json'),str(out),
            str(root/'verified-protection'),str(p['Stresses'][cost]),str(registry)],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,'ARCHIVE_FEEDBACK_NATIVE_EXECUTION')
    result=read(out/'result.json')
    need(result['Study']==p['Study'] and result['SourceSha256']==base['SourceSha256'] and result['ProtocolSha256']==sha(path) and
        result['SharedPortfolioEvaluations']==5 and result['Orders']==0 and not result['CloudActivated'] and
        not result['IndependentConfirmationCertified'],'ARCHIVE_FEEDBACK_RESULT')
    fields=('Closed','ClosedNetEur','AllTerminalNetEur','UnknownEquityClocks','SampledDrawdown','Hard21AllFullRegisteredWeeks',
        'CommissionEur','SpreadEur','SlippageEur','ConversionEur','FundingSettlementsEur')
    current={b['Id']:b['Result'] for b in result['CommonBooks']}
    pairs=[]
    for n in (25,61):
        for mode in ('REGULARIZED','ARCHIVED'):
            alternative=f'PAV1_NORM_RISK_{mode}_{n}'
            row=dict(Alternative=alternative,Scope=n,ArchivedLabels=len(archives[n]),Results={
                'Original':{k:old[f'PAV1_NORM_RISK_{n}']['Result'].get(k) for k in fields},
                'Funded3':{k:new[f'PAV1_NORM_RISK_FUNDED_{n}']['Result'].get(k) for k in fields},
                'Alternative':{k:current[alternative].get(k) for k in fields}})
            pairs.append(row);print('ARCHIVE_FEEDBACK_CONTRAST '+exact_json(row),flush=True)
    for name in ('result.json','holding-valuation-gaps.json'):(OUT/name).write_bytes((out/name).read_bytes())
    write(OUT/'summary.json',dict(Study=p['Study'],Stress=result['Stress'],SourceSha256=base['SourceSha256'],RegistrySha256=sha(registry),
        OriginalArtifact=oldspec,FundedArtifact=newspec,Pairs=pairs,ParentControlsReplayed=False,Orders=0,CloudActivated=False,
        IndependentConfirmation=False,EconomicPromotion=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);a.add_argument('--cost',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.cost)
