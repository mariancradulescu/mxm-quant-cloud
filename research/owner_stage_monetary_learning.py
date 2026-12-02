"""Native stage-specific learning and observer-only transfer on immutable exposed reports."""
import argparse,hashlib,json,os,subprocess
from decimal import Decimal as D
from pathlib import Path
from zipfile import ZipFile
from collections import Counter
from .decode import need
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_pav1_market_time import REPLAY
from .owner_durable_trajectory_calibration import PINS as PRIOR,SOURCE
STUDY='OWNER_STAGE_SEPARATED_MONETARY_LEARNING_1'
PINS={
'funded-S0.zip':(46736253628,15538555352,'dc2f7770f330d9d42c90d7164236af282196911ce311b5b073908ec2d4310a17'),
'funded-S1.zip':(46736253628,15537495352,'c41568638e8ef409a77d854ed7d05d087f61c1e84268c5160cdccb3c6e39dd45'),
'funded-S2.zip':(46736253628,15537846516,'15a263a9bf90eedf70e87aa013838cf048fe0192235f5049ac5c52a1de877681'),
'range-recovery.zip':(46736302583,15535044076,'aaafba04ed3af1aed2aa30d074d0da2ae911ff90fc2dc7490530113d9102625d')}
PRIOR_BRANCH='8490c652e271bd7ba35b8cdc16783615df464131'
PRIOR_PATH='evidence/frozen-trajectory-calibration-20261201'
def download(path,pin):
    run,aid,digest=pin;repo=os.environ['GITHUB_REPOSITORY']
    need(repo=='mariancradulescu/mxm-quant-cloud','STAGE_LEARNING_REPOSITORY')
    meta=json.loads(subprocess.check_output(['gh','api',f'repos/{repo}/actions/artifacts/{aid}']))
    need(meta['id']==aid and meta['workflow_run']['id']==run and not meta['expired'] and meta['digest']=='sha256:'+digest,'STAGE_ARCHIVE_METADATA')
    with path.open('xb') as f:subprocess.run(['gh','api',f'repos/{repo}/actions/artifacts/{aid}/zip'],stdout=f,check=True)
    need(sha(path)==digest,'STAGE_ARCHIVE_HASH')
def get(z,n):return json.loads(z.read(n),parse_float=D)
def reports(path,pin,study,s):
    need(sha(path)==pin[2],'STAGE_SOURCE_ARCHIVE_HASH')
    with ZipFile(path) as z:
        d=get(z,'result.json');p=get(z,'registered-plan.json')
        need(d['Study']==study and d['SourceSha256']==SOURCE and d['Stress']==D(s)/2 and
            d['ProtocolSha256']==hashlib.sha256(z.read('registered-plan.json')).hexdigest() and
            d['SharedCapitalEur']==300 and d['Orders']==0 and not d['CloudActivated'] and
            not d['IndependentConfirmationCertified'] and not d['EconomicPromotionCertified'],'STAGE_SOURCE_BINDING')
        t=get(z,'resource-frontier-evidence.json')
        f=get(z,'funded-fill-forecast-evidence.json') if study=='MONETARY_FUNDED_ADMISSION_CALIBRATION_1' else None
    return d,p,t,f
def key(x,at):return x['Symbol'],x['Family'],x['Side'],at
def admissions(b):
    rows=b['Details']['Admissions'];a={x['PositionId']:x for x in rows}
    need(len(a)==len(rows),'STAGE_ADMISSION_DUPLICATE')
    keys=set()
    for x in rows:
        parts=x['PositionId'].split('/')
        need(len(parts)==5 and parts[2]==x['Symbol'] and int(parts[4])==x['DecisionAt'],'STAGE_ADMISSION_ID')
        keys.add((x['Symbol'],parts[3],x['Side'],x['DecisionAt']))
    return a,keys
def forecast(at,units,risk,cost,funding,p):
    r=p['FundedFeedback']
    need(p['LatestEligibleObservationAt']<at and (r['LatestAvailableAt'] is None or r['LatestAvailableAt']<at),'STAGE_FORECAST_CAUSALITY')
    return dict(At=at,Units=units,Risk=risk,Cost=cost,FundingCeiling=funding,FittedThrough=p['LatestEligibleObservationAt'],
        Gross=r['RawGrossMeanEur'],Net=r['RawNetMeanEur'],Positive=r['RawPositiveFraction'],OriginalAdjustedNet=p['NetMeanEur'])
def prepare(root,prior,s):
    name=f'funded-S{s}.zip';old=f'resource-S{s}.zip'
    d,p,t,f=reports(root/name,PINS[name],'MONETARY_FUNDED_ADMISSION_CALIBRATION_1',s)
    c,cp,_,_=reports(prior/old,PRIOR[old],'MONETARY_RESOURCE_FRONTIER_1',s)
    need(all(p[k]==cp[k] for k in ('Start','SelectionFrom','EvaluationFrom','End','OriginalInstruments','EvidenceManifestSha256')),'STAGE_SAME_CLOCKS')
    b=next(x for x in d['CommonBooks'] if x['Id']=='FUNDED_ADMISSION_CALIBRATION')
    cb=next(x for x in c['CommonBooks'] if x['Id']=='RESOURCE_FRONTIER_DISTRIBUTION')
    labels=d['ObserverReceipts'][0]['Report']['Labels']
    need(labels==c['ObserverReceipts'][0]['Report']['Labels'] and len({l['PositionId'] for l in labels})==len(labels),'STAGE_IDENTICAL_OBSERVER')
    obs={key(x,x['DecisionAt']):x for x in labels}
    need(len(obs)==len(labels),'STAGE_OBSERVER_KEY_DUPLICATE')
    a,admitted=admissions(b);ca,ck=admissions(cb);admitted|=ck
    matches={}
    for book,ads in [(b,a),(cb,ca)]:
        pairs=[]
        for e in book['Details']['Episodes']:
            l=obs.get(key(e,ads[e['PositionId']]['DecisionAt']))
            if l is not None:pairs.append((e,l))
        matches[book['Id']]=dict(Count=len(pairs),IdenticalMoneyRiskClose=sum(
            e['NetEur']==l['NetEur'] and e['GrossEur']==l['GrossEur'] and e['ReservedRiskAtFillEur']==l['RiskEur'] and e['CloseAt']==l['ClosedAt']
            for e,l in pairs))
    lr=[dict(x,Population='OBSERVER_ADMISSION_KEY' if key(x,x['DecisionAt']) in admitted else 'OBSERVER_NO_ADMISSION_KEY') for x in labels]
    traces=next(x['Rows'] for x in t if x['Id']==b['Id']);ix={(key(x,x['At']),x['Units']):x for x in traces}
    need(len(ix)==len(traces),'STAGE_TRACE_DUPLICATE')
    fills=next(x['Rows'] for x in f if x['Id']==b['Id']);fi={x['PositionId']:x for x in fills}
    need(len(fi)==len(fills)==len(b['Details']['Episodes']),'STAGE_FILL_INVENTORY')
    episodes=[]
    for e in b['Details']['Episodes']:
        ad=a[e['PositionId']];x=ix[key(e,ad['DecisionAt']),ad['Units']];entry=fi[e['PositionId']]['Entry'];fill=entry['FundedFillForecast']
        need(entry['EpisodeId']==e['PositionId'] and entry['DecisionAt']==ad['DecisionAt'] and entry['FillAt']==ad['FillAt']==e['OpenAt'] and
            fill['RequestedUnits']==ad['Units'] and fill['FilledUnits']==e['Units'] and fill['At']==e['OpenAt'] and
            x['ReservedRiskEur']==entry['AdmissionReservedRiskEur']==e['ReservedRiskAtAdmissionEur'] and
            fill['ReservedRiskEur']==entry['ReservedRiskEur']==e['ReservedRiskAtFillEur'] and
            e['NetEur'] is not None and e['ReconciledAt'] is not None,'STAGE_EPISODE_BINDING')
        episodes.append(dict(Id=e['PositionId'],Symbol=e['Symbol'],Family=e['Family'],Side=e['Side'],DecisionAt=ad['DecisionAt'],FillAt=e['OpenAt'],
            CloseAt=e['CloseAt'],AvailableAt=e['ReconciledAt'],FilledUnits=e['Units'],AdmissionRisk=e['ReservedRiskAtAdmissionEur'],
            FillRisk=e['ReservedRiskAtFillEur'],Gross=e['GrossEur'],Net=e['NetEur'],ExecutionCosts=e['ExplicitExecutionCostsEur'],
            Financing=e['ReconciledFinancingEur'],Admission=forecast(x['At'],x['Units'],x['ReservedRiskEur'],x['KnownRoundTripCostEur'],
                x['NextManagementFundingCeilingEur'],x['Payoff']),Fill=forecast(fill['At'],fill['FilledUnits'],fill['ReservedRiskEur'],
                fill['KnownRoundTripCostEur'],fill['FundingCeilingEur'],fill['Payoff'])))
    return dict(Study=STUDY,Scenario=s,SelectionFrom=p['SelectionFrom'],EvaluationFrom=p['EvaluationFrom'],End=p['End'],Labels=lr,Episodes=episodes),matches
def evaluate(root,prior):
    root.mkdir(parents=True,exist_ok=False)
    for n,pin in PINS.items():download(root/n,pin)
    results=[]
    for s in range(3):
        data,matches=prepare(root,prior,s);path=root/f'S{s}-stage-input.json';out=root/f'S{s}-stage-result.json';write(path,data)
        subprocess.run(['dotnet',REPLAY,'--owner-stage-monetary-learning',str(path),str(out)],check=True)
        r=json.loads(out.read_bytes(),parse_float=D)
        need(r['InputSha256']==sha(path) and r['Study']==STUDY and r['ObserverLabels']==len(data['Labels']) and
            r['UniqueFundedEpisodes']==len(data['Episodes']) and not r['StageHistoriesPooled'] and
            r['Orders']==r['OriginalPoliciesReplayed']==0 and not r['CloudActivated'],'STAGE_NATIVE_OUTPUT')
        results.append(dict(Scenario=s,ObserverFamilies=len({x['Family'] for x in data['Labels']}),
            ObserverWithoutAdmission=sum(x['Population']=='OBSERVER_NO_ADMISSION_KEY' for x in data['Labels']),
            ObserverExactKeyMatches=matches,Result=r))
    write(root/'summary.json',dict(Study=STUDY,Results=results,OriginalArchives=PINS,PreviousEvidenceCommit=PRIOR_BRANCH,
        SourceSha256=SOURCE,ObserverConditionalNotActualFills=True,NewFundedPortfolio=False,Orders=0,CloudActivated=False,IndependentConfirmation=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--root',type=Path);a.add_argument('--prior',type=Path);v=a.parse_args()
    need(len(PINS)==4 and all(len(p[2])==64 for p in PINS.values()),'STAGE_ARCHIVE_PINS')
    if v.stage=='evaluate':evaluate(v.root,v.prior)
