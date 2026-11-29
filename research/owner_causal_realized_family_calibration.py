"""Use authenticated existing estate labels; native C# performs all forecasts and scoring."""
import argparse,subprocess,tempfile
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_pav1_market_time import REPLAY
STUDY='OWNER_CAUSAL_REALIZED_FAMILY_CALIBRATION_1'
RUN=46191491520
ARTIFACT=15283736752
DIGEST='9dbef8a1358d59328ad169f21700f9aa1aa5e253060f698fd8d012b920a78bf0'
OUT=Path('causal-realized-family-public')
def valid(x):
    return x.get('Symbol') and x.get('DecisionAt') is not None and x.get('AvailableAt') is not None and x.get('RiskEur') is not None and x['RiskEur']>0 and 0<x['DecisionAt']<x['ClosedAt']<=x['AvailableAt'] and x.get('NetEur') is not None
def native(rows,targets,plan,path,output):
    write(path,dict(Study=STUDY,SelectionFrom=plan['SelectionFrom'],EvaluationFrom=plan['EvaluationFrom'],End=plan['End'],Labels=rows,Targets=targets))
    subprocess.run(['dotnet',REPLAY,'--owner-archived-monetary-calibration',str(path),str(output)],check=True)
    result=read(output);need(result['Study']==STUDY and result['TrainingLabels']==len(rows) and result['Targets']==len(targets) and result['Orders']==0,'CAUSAL_CALIBRATION_NATIVE_RESULT')
    return result
def selftest():
    with tempfile.TemporaryDirectory() as d:
        root=Path(d);a=dict(PositionId='A',Symbol='S',Family='F',Side=1,DecisionAt=1,ClosedAt=2,AvailableAt=3,NetEur=2,RiskEur=1,Population='SHADOW')
        b=dict(a,PositionId='B',DecisionAt=3,ClosedAt=4,AvailableAt=5,NetEur=-1)
        c=dict(a,PositionId='C',DecisionAt=4,ClosedAt=5,AvailableAt=6,NetEur=1)
        r=native([a,b],[b,c],dict(SelectionFrom=2,EvaluationFrom=4,End=10),root/'input.json',root/'result.json')
        m=next(x['Metrics'] for x in r['Reports'] if x['Axis']=='POPULATION')
        need(m['Unknown']==1 and m['N']==1 and m['FamilyMse']==1 and m['FamilyBrier']==0,'CAUSAL_CALIBRATION_EQUAL_CLOCK_TEST')
def run(work):
    work.mkdir(parents=True);verified_download(ARTIFACT,RUN,DIGEST,work/'archive')
    root=work/'archive';plan=read(root/'registered-plan.json');receipt=read(root/'source-receipt.json');OUT.mkdir()
    summary=read(root/'summary.json');need(summary['CommonBookEvaluations']==15 and summary['Orders']==0,'CAUSAL_CALIBRATION_ORIGINAL_STUDY')
    reports=[]
    for cost in range(3):
        r=read(root/f'S{cost}-result.json')
        need(r['SourceSha256']==receipt['SourceSha256'] and r['ProtocolSha256']==sha(root/'registered-plan.json') and
            r['SharedPortfolioEvaluations']==5 and r['Orders']==0 and not r['CloudActivated'],'CAUSAL_CALIBRATION_ORIGINAL_PARTITION')
        books={x['Id']:x for x in r['CommonBooks']}
        for observer in r['ObserverReceipts']:
            book=books[observer['Id']];details=book['Details'];admissions={x['PositionId']:x for x in details['Admissions']}
            admitted={(x['Symbol'],x['Side'],x['DecisionAt']) for x in admissions.values()}
            rows=[dict(x,Population='SHADOW_ADMISSION_KEY_PRESENT' if (x['Symbol'],x['Side'],x['DecisionAt']) in admitted else 'SHADOW_NO_ADMISSION_KEY') for x in observer['Report']['Labels'] if valid(x) and x['AvailableAt']<plan['End']]
            targets=list(rows);excluded=0
            for e in details['Episodes']:
                a=admissions.get(e['PositionId'])
                if a is None:excluded+=1;continue
                row=dict(PositionId='FUNDED/'+e['PositionId'],Symbol=e['Symbol'],Family=e['Family'],Side=e['Side'],DecisionAt=a['DecisionAt'],
                    ClosedAt=e['CloseAt'],AvailableAt=e['ReconciledAt'],RiskEur=e['ReservedRiskAtAdmissionEur'],NetEur=e['NetEur'],Population='FUNDED_RECONCILED')
                if not valid(row) or row['AvailableAt']>=plan['End']:excluded+=1;continue
                targets.append(row)
            name=f'S{cost}-{observer["Id"]}'
            result=native(rows,targets,plan,work/(name+'.json'),OUT/(name+'.json'))
            reports.append(dict(Stress=r['Stress'],Id=observer['Id'],Labels=len(rows),FundedExcluded=excluded,Result=result))
    need(len(reports)==9,'CAUSAL_CALIBRATION_NINE_PARTITIONS')
    write(OUT/'summary.json',dict(Study=STUDY,OriginalArtifact=ARTIFACT,OriginalSha256=DIGEST,Reports=reports,NativePortfolioReplays=0,
        Orders=0,CloudActivated=False,IndependentConfirmation=False))
    print('CAUSAL_REALIZED_FAMILY '+exact_json(dict(Partitions=len(reports),TrainingLabels=sum(x['Labels'] for x in reports))),flush=True)
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('stage',choices=['check','evaluate']);p.add_argument('--work',type=Path);a=p.parse_args()
    if a.stage=='check':selftest()
    else:run(a.work)
