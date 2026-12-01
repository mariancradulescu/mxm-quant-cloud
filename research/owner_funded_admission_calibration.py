"""Funded causal monetary calibration on the same common-book resource frontier."""
import argparse,os,subprocess
from decimal import Decimal as D
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_resource_frontier as parent
from . import owner_estate_staged_recovery as staged
from . import owner_estate_monetary_competition as estate
from .owner_pav1_market_time import REPLAY
REG=Path('research/monetary_funded_admission_calibration_1.json')
OUT=Path('funded-admission-calibration-public')
STUDY='MONETARY_FUNDED_ADMISSION_CALIBRATION_1'
CONTROL='RESOURCE_FRONTIER_DISTRIBUTION'
MODEL='FUNDED_ADMISSION_CALIBRATION'
def variants(n):
    base=parent.variants(n)[0]
    return [dict(Id=MODEL,UniverseCount=n,Profile=dict(base['Profile'],UseFundedAdmissionCalibration=True))]
def check():
    p=read(REG);base=parent.check()
    need(p['Study']==STUDY and p['Exposure']=='PROJECT_EXPOSED_CONDITIONAL_DEVELOPMENT' and
        all(p[k]==base[k] for k in ('SourceSha256','ParentProtocolSha256','RegistrySha256','Stresses','CapitalEur')) and
        p['Models']==[MODEL] and p['ControlId']==CONTROL and p['ControlRun']==46669596943 and len(p['ControlArtifacts'])==3 and
        p['Feedback']=='SIGNED_DAY_BALANCED_UNADJUSTED_ADMISSION_RESIDUAL_SAME_VOLUME_ONLY' and
        p['LocalSupportDays']==p['ZeroResidualPriorDayMass']==3 and p['ActiveEvaluations']==p['CashControls']==3 and
        p['SourceBrokerRequests']==p['Orders']==0 and not p['CloudActivated'] and not p['IndependentConfirmation'] and not p['EconomicPromotion'],
        'FUNDED_ADMISSION_CALIBRATION_REGISTRATION')
    return p
def evaluate(work,cost):
    p=check();root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==p['SourceSha256'] and receipt['ProtocolSha256']==p['ParentProtocolSha256'],'FUNDED_ADMISSION_SOURCE')
    original=read(root/'plan.json');n=len(original['OriginalInstruments']);need(n==61,'FUNDED_ADMISSION_SCOPE')
    pin=p['ControlArtifacts'][cost];verified_download(pin['Id'],p['ControlRun'],pin['Sha256'],work/'control')
    control=read(work/'control/result.json');cp=read(work/'control/registered-plan.json');cs=read(work/'control/summary.json')
    need(control['Study']==parent.STUDY and control['SourceSha256']==p['SourceSha256'] and control['ProtocolSha256']==sha(work/'control/registered-plan.json') and
        control['Stress']==p['Stresses'][cost] and control['Orders']==0 and not control['CloudActivated'] and not control['IndependentConfirmationCertified'],
        'FUNDED_ADMISSION_CONTROL_BINDING')
    base=next(v for v in cp['Variants'] if v['Id']==CONTROL);candidate=variants(n)[0]
    need(dict(base['Profile'],UseFundedAdmissionCalibration=False)==dict(candidate['Profile'],UseFundedAdmissionCalibration=False) and
        base['UniverseCount']==candidate['UniverseCount'],'FUNDED_ADMISSION_ONLY_FEEDBACK_AXIS')
    registry=estate.risk.restore_registry(work,estate.check());need(sha(registry)==p['RegistrySha256']==cs['RegistrySha256'],'FUNDED_ADMISSION_REGISTRY')
    plan=dict(original,Study=STUDY,Variants=[candidate]);path=work/'funded-admission-plan.json';write(path,plan)
    need(all(plan[k]==cp[k] for k in ('Start','SelectionFrom','EvaluationFrom','End','OriginalInstruments','EvidenceManifestSha256')),'FUNDED_ADMISSION_CLOCKS')
    OUT.mkdir();write(OUT/'registered-plan.json',plan);out=work/'result';out.mkdir()
    env=dict(os.environ,MXM_ECONOMIC_BOUNDED_NEIGHBORS='1',MXM_ECONOMIC_PAIRED_DISTRIBUTION='1',MXM_ECONOMIC_COMPACT_REGISTRY='1',
        MXM_ECONOMIC_COMPACT_PATH='1',MXM_ECONOMIC_STREAM_REGISTRY='1',MXM_ECONOMIC_COMPACT_OBSERVER='1',
        MXM_ECONOMIC_COMPACT_COMMON_BOOKS='1',MXM_ECONOMIC_MAPPED_PROTECTION='1',MXM_ECONOMIC_COMPACT_CLOCK_INDEX='1',
        DOTNET_GCHeapHardLimit='0x280000000')
    with (OUT/'progress.log').open('w') as log:
        proc=subprocess.Popen(['dotnet',REPLAY,'--owner-path-distribution',str(path),str(root/'source.json'),str(out),
            str(root/'verified-protection'),str(p['Stresses'][cost]),str(registry)],env=env,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,'FUNDED_ADMISSION_NATIVE')
    result=read(out/'result.json')
    need(result['Study']==STUDY and result['SourceSha256']==p['SourceSha256'] and result['ProtocolSha256']==sha(path) and
        result['SharedPortfolioEvaluations']==2 and result['SharedCapitalEur']==300 and result['Orders']==0 and not result['CloudActivated'] and
        not result['IndependentConfirmationCertified'] and not result['EconomicPromotionCertified'],'FUNDED_ADMISSION_RESULT')
    traces=read(out/'resource-frontier-evidence.json');fills=read(out/'funded-fill-forecast-evidence.json')
    for b in traces:
        for x in b['Rows']:
            f=x['Payoff']['FundedFeedback']
            need(f['Count']>=0 and (f['LatestAvailableAt'] is None or f['LatestAvailableAt']<x['At']) and
                not x['ResourceAllocation']['ReleaseAssumed'],'FUNDED_ADMISSION_TRACE')
    filled=next(x['Rows'] for x in fills if x['Id']==MODEL)
    book=next(b for b in result['CommonBooks'] if b['Id']==MODEL)
    episodes={x['PositionId']:x for x in book['Details']['Episodes']}
    need(len(filled)==len(episodes) and len({x['PositionId'] for x in filled})==len(filled),'FUNDED_FILL_TRACE_COMPLETE')
    matched=[]
    for row in filled:
        e=episodes[row['PositionId']];f=row['Entry']['FundedFillForecast'];payoff=f['Payoff'];feedback=payoff['FundedFeedback']
        need(f['At']==row['OpenAt']==e['OpenAt'] and f['FilledUnits']==row['Units']==e['Units'] and
            row['Entry']['DecisionAt']<f['At'] and f['ReservedRiskEur']==e['ReservedRiskAtFillEur'] and
            payoff['LatestEligibleObservationAt']<f['At'] and
            (feedback['LatestAvailableAt'] is None or feedback['LatestAvailableAt']<f['At']),'FUNDED_FILL_TRACE_IDENTITY')
        matched.append(dict(PositionId=row['PositionId'],DecisionAt=row['Entry']['DecisionAt'],FillAt=f['At'],
            RequestedUnits=f['RequestedUnits'],FilledUnits=f['FilledUnits'],ActualNetEur=e['NetEur'],
            FillPayoff=payoff))
    def score(rows):
        v=[x for x in rows if x['ActualNetEur'] is not None]
        if not v:return dict(Count=0)
        n=D(len(v))
        return dict(Count=len(v),RealizedNetEur=sum(x['ActualNetEur'] for x in v),
            OriginalFillMeanSumEur=sum(x['FillPayoff']['FundedFeedback']['RawNetMeanEur'] for x in v),
            AdjustedFillMeanSumEur=sum(x['FillPayoff']['NetMeanEur'] for x in v),
            OriginalMAE=sum(abs(x['FillPayoff']['FundedFeedback']['RawNetMeanEur']-x['ActualNetEur']) for x in v)/n,
            AdjustedMAE=sum(abs(x['FillPayoff']['NetMeanEur']-x['ActualNetEur']) for x in v)/n)
    fields=('Closed','ClosedGrossEur','ClosedNetEur','AllTerminalNetEur','UnknownEquityClocks','SampledDrawdown',
        'Hard21AllFullRegisteredWeeks','CommissionEur','SpreadEur','SlippageEur','ConversionEur','FundingSettlementsEur')
    def describe(b):return dict(Id=b['Id'],Result={k:b['Result'].get(k) for k in fields},Later=b['HeldOutMonetary'])
    baseline=next(b for b in control['CommonBooks'] if b['Id']==CONTROL)
    for name in ('result.json','holding-valuation-gaps.json','persistent-risk-audit.json','resource-frontier-evidence.json','funded-fill-forecast-evidence.json'):
        (OUT/name).write_bytes((out/name).read_bytes())
    write(OUT/'summary.json',dict(Study=STUDY,Stress=result['Stress'],SourceSha256=p['SourceSha256'],RegistrySha256=sha(registry),
        ProtocolSha256=sha(path),Control=describe(baseline),Alternatives=[describe(b) for b in result['CommonBooks']],
        FillCalibration=score(matched),ResizedFillCalibration=score([x for x in matched if x['RequestedUnits']!=x['FilledUnits']]),
        SameVolumeFillCalibration=score([x for x in matched if x['RequestedUnits']==x['FilledUnits']]),
        ControlReplayed=False,Orders=0,SourceBrokerRequests=0,CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);a.add_argument('--cost',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.cost)
