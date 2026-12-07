"""Read-only, SHA-pinned prequential monetary reward calibration.
The observer outcomes and funded outcomes are different lanes. The SOFT
observer duplicates BOTH exactly and is used only once per stress.
No original predictions are inferred, no alternative funded book is run.
"""
import argparse
from pathlib import Path
from decimal import Decimal as D
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_soft_frozen_demand_union as soft
import subprocess

STUDY='OWNER_MATURE_REWARD_FEEDBACK_1'
CONTROL_RUN=46886330211
CONTROL_PINS=((15608246973,'ef809c7aa4782916189ad46e6b78c401e0ee1bd8e2f2250a67f26010e35b6508'),
              (15608167329,'ee1cef5afa47f667dd2d18a4125b641a51ac84c65786f42c5f89ff1f2c97c511'),
              (15608781838,'1f80ea6bc872e61a102de988450b68bc04c81f93189e01ae0e76731f26a84b3c'))
CONTROL_SOURCE='4dd4f48851048e284d18240c2921bfd0a5d3c71b8a470b9b02ced6f61f30cccc'
CONTROL_PROTOCOL='fa3d3e08b831d82636401a04ce8609bd7cb876f0a37e68ac8c93f9986eb60388'

def source(folder,study,source,protocol,stress):
    d=read(folder/'result.json');r=read(folder/'scenario-receipt.json');p=read(folder/'source-receipt.json')
    need(d['Study']==r['Study']==p['Study']==study and d['SourceSha256']==r['SourceSha256']==p['SourceSha256']==source and
        d['ProtocolSha256']==r['ProtocolSha256']==p['ProtocolSha256']==protocol==sha(folder/'registered-plan.json') and
        r['ResultSha256']==sha(folder/'result.json') and d['Stress']==D(stress)/2 and r['Cost']==stress and
        p['Proof']['OriginalSourceSha256']==soft.ORIGINAL and p['Proof']['RegistrySha256']==soft.REGISTRY and
        d['Orders']==r['Orders']==0 and not d['CloudActivated'] and not r['CloudActivated'],'MATURE_SOURCE_BINDING')
    return d,p['Proof'],read(folder/'registered-plan.json')

def normalize(b):
    r=b['Result'];d=b['Details'];by={x['PositionId']:x for x in d['Admissions']}
    need(len(by)==len(d['Admissions']) and len(d['Episodes'])==r['Closed'] and r['OpenPositions']==r['PendingIntents']==0,
        'MATURE_BOOK_IDENTITY')
    intents=[]
    for a in by.values():
        parts=a['PositionId'].split('/')
        need(len(parts)==5 and parts[2]==a['Symbol'] and int(parts[4])==a['DecisionAt'],'MATURE_INTENT_KEY')
        intents.append(dict(Symbol=a['Symbol'],Family=parts[3],Side=a['Side'],At=a['DecisionAt'],Filled=a['FillAt'] is not None))
    eps=[]
    for e in d['Episodes']:
        a=by[e['PositionId']]
        need(a['Symbol']==e['Symbol'] and a['Side']==e['Side'] and e['Family']==e['PositionId'].split('/')[3] and
            a['DecisionAt']<=a['FillAt']==e['OpenAt']<=e['CloseAt'] and a['Units']>0 and e['Units']>0,'MATURE_EPISODE_BINDING')
        ar,fr=e['ReservedRiskAtAdmissionEur'],e['ReservedRiskAtFillEur']
        complete=e['NetEur'] is not None and e['ReconciledAt'] is not None and ar is not None and fr is not None and not e['CrossedUnknownHistory']
        if complete:
            need(ar>0 and fr>0 and e['CloseAt']<=e['ReconciledAt'] and
                abs(fr-ar-e['RiskChangeAtFillEur'])<=D('.00000001') and
                abs(e['GrossEur']-e['ExplicitExecutionCostsEur']+e['ReconciledFinancingEur']-e['NetEur'])<=D('.00000001'),
                'MATURE_RECONCILED_MONETARY_IDENTITY')
        eps.append(dict(Id=e['PositionId'],Symbol=e['Symbol'],Family=e['Family'],Side=e['Side'],DecisionAt=a['DecisionAt'],
            FillAt=a['FillAt'],ClosedAt=e['CloseAt'],AvailableAt=e['ReconciledAt'] or e['CloseAt'],AdmissionRisk=ar or 0,
            FillRisk=fr or 0,GrossEur=e['GrossEur'],NetEur=e['NetEur'] or 0,Complete=complete))
    need(len({e['Id'] for e in eps})==len(eps),'MATURE_EPISODE_UNIQUENESS')
    return dict(Name=b['Id'],Episodes=eps,Intents=intents,ClosedOriginal=r['Closed'])

def evaluate(work,out):
    work.mkdir(parents=True,exist_ok=False);out.mkdir(parents=True,exist_ok=False)
    scenarios=[];proof=[]
    for s,((a,ad),(b,bd)) in enumerate(zip(CONTROL_PINS,soft.PINS)):
        cf=work/f'control-{s}';sf=work/f'soft-{s}'
        verified_download(a,CONTROL_RUN,ad,cf);verified_download(b,soft.RUN,bd,sf)
        old,op,plan=source(cf,'MONETARY_EARLIER_OPPORTUNITY_SOURCE_1',CONTROL_SOURCE,CONTROL_PROTOCOL,s)
        new,np,new_plan=source(sf,'MONETARY_EARLIER_SOFT_REGIME_1',soft.SOURCE,soft.PROTOCOL,s)
        need(all(op[k]==np[k] for k in ('OriginalSourceSha256','OriginalProtocolSha256','RegistrySha256','Overlay',
            'RecoveryArchiveSha256','FundingForecastHorizonMs')) and
            all(plan[k]==new_plan[k] for k in ('Start','SelectionFrom','EvaluationFrom','End','OriginalInstruments','Stresses')),
            'MATURE_MATCHED_SOURCE')
        labels=next(x['Report']['Labels'] for x in old['ObserverReceipts'] if x['Id']=='BOTH')
        need(len(new['ObserverReceipts'])==1 and new['ObserverReceipts'][0]['Report']['Labels']==labels and
            len(labels)==(5691,5626,5658)[s],'MATURE_OBSERVER_EXACT_PARITY')
        obs=[]
        for x in labels:
            need(x['RiskEur']>0 and x['DecisionAt']<=x['ClosedAt']<=x['AvailableAt'],'MATURE_OBSERVER_RISK_CLOCK')
            obs.append(dict(Id=x['PositionId'],Symbol=x['Symbol'],Family=x['Family'],Side=x['Side'],
                At=x['DecisionAt'],ClosedAt=x['ClosedAt'],AvailableAt=x['AvailableAt'],
                GrossR=x['GrossEur']/x['RiskEur'],NetR=x['NetEur']/x['RiskEur']))
        books=[normalize(next(x for x in old['CommonBooks'] if x['Id']=='BOTH'))]+[
            normalize(x) for x in new['CommonBooks'] if x['Id'] in ('SOFT_FAST','SOFT_ALL')]
        scenarios.append(dict(Stress=s,Observer=obs,Books=books,LaterFrom=plan['EvaluationFrom']))
        proof.append(dict(Stress=s,ControlArchive=a,ControlSha256=ad,SoftArchive=b,SoftSha256=bd,
            ObserverDistinct=len(obs),ObserverDuplicateCopyExcluded=len(labels),Books=[dict(Name=x['Name'],Closed=x['ClosedOriginal'],
            Complete=sum(e['Complete'] for e in x['Episodes'])) for x in books]))
    inp=work/'input.json';write(inp,dict(Study=STUDY,Scenarios=scenarios))
    dest=out/'feedback.json'
    subprocess.run(['dotnet','src/Mxm.PathResearch/bin/Release/net10.0/Mxm.PathResearch.dll',
        '--mature-reward-feedback',str(inp),str(dest)],check=True)
    d=read(dest)
    need(d['Study']==STUDY and d['OutcomeAvailableStrictlyBeforeDecision'] and d['DistinctStageFeedback'] and
        not d['PortfolioEvaluated'] and not d['ManagementFeedbackEvaluated'] and
        d['OriginalPoliciesReplayed']==d['Orders']==0 and not d['CloudActivated'],'MATURE_RESULT_SCOPE')
    need(sum(x['ObserverLabels'] for x in d['Scenarios'])==16975 and sum(len(x['Books']) for x in d['Scenarios'])==9,
        'MATURE_RESULT_INVENTORY')
    write(out/'receipt.json',dict(Study=STUDY,InputSha256=sha(inp),ResultSha256=sha(dest),Proof=proof,
        ObserverDuplicateCopiesExcluded=16975,DistinctStressDomains=3,PortfolioEvaluated=False,
        Orders=0,CloudActivated=False,IndependentConfirmation=False))
    print('MATURE_REWARD_FEEDBACK_COMPLETE',sum(x['ObserverLabels'] for x in d['Scenarios']),flush=True)

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('--work',type=Path,required=True);a.add_argument('--out',type=Path,required=True)
    v=a.parse_args();evaluate(v.work,v.out)
