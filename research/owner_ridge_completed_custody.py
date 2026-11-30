"""Conserve the completed Ridge economic report without rerunning research."""
import argparse,shutil
from pathlib import Path
from decimal import Decimal
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_causal_ridge_common_book as ridge
PIN=(15387467959,46407543056,'051310bcb0e20a071769565749635629c37e928e29ed5082f95705b0de405751')
OUT=Path('ridge-completed-custody-public')
def check():
    ridge.check();need(len(PIN[2])==64,'RIDGE_COMPLETED_ARTIFACT_PIN')
def evaluate(work):
    check();work.mkdir();OUT.mkdir()
    folder=work/'original';verified_download(*PIN,folder)
    receipt=read(folder/'source-receipt.json');corrected=read(folder/'source-corrected-receipt.json');summary=read(folder/'summary.json')
    need(summary['Study']==ridge.STUDY and summary['CommonBookEvaluations']==20 and summary['PrimaryEvaluations']==15 and
        summary['SourceSha256']==receipt['SourceSha256'] and summary['Orders']==0 and not summary['CloudActivated'],'RIDGE_COMPLETED_SUMMARY')
    reports=[]
    for name,spec,stress in [(f'S{i}-result.json',receipt,Decimal(i)/2) for i in range(3)]+[('source-corrected-S1-result.json',corrected,Decimal('.5'))]:
        result=read(folder/name);need(result['Study']==ridge.STUDY and result['SourceSha256']==spec['SourceSha256'] and
            result['ProtocolSha256']==spec['ProtocolSha256'] and result['Stress']==stress and result['SharedPortfolioEvaluations']==5 and
            result['Orders']==0 and not result['CloudActivated'],'RIDGE_COMPLETED_RESULT_BINDING')
        for b in result['CommonBooks']:
            row=b['Result'];reports.append(dict(Report=name,Id=b['Id'],Closed=row['Closed'],ClosedNetEur=row['ClosedNetEur'],
                TerminalNetEur=row['AllTerminalNetEur'],Hard21=row['Hard21AllFullRegisteredWeeks'],UnknownEquityClocks=row['UnknownEquityClocks'],
                SampledDrawdown=row['SampledDrawdown']))
    need(len(reports)==20 and len([r for r in reports if not r['Id'].startswith('CASH')])==16,'RIDGE_COMPLETED_INVENTORY')
    for i in range(3):need(all(read(folder/f'S{i}-control-equivalence.json').values()),'RIDGE_CONTROL_EQUIVALENCE')
    inventory=[dict(Path=str(f.relative_to(folder)),Bytes=f.stat().st_size,Sha256=sha(f)) for f in sorted(folder.rglob('*')) if f.is_file()]
    shutil.copytree(folder,OUT/'original')
    write(OUT/'receipt.json',dict(Study='RIDGE_COMPLETED_ECONOMIC_CUSTODY_1',OriginalArtifact=PIN[0],OriginalRun=PIN[1],
        OriginalArchiveSha256=PIN[2],OriginalFiles=inventory,Evaluations=reports,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,
        PublicReportPreserved=True,FinalCheckpointBytesRecovered=False,OriginalCheckpointConservationFailureNotOverwritten=True,
        Orders=0,CloudActivated=False,EconomicPromotion=False))
    print('RIDGE_COMPLETED_REPORTS_PRESERVED',len(reports),flush=True)
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work)
