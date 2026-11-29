"""Verify actual archived trade endpoints against original grid and raw tick evidence."""
import argparse,os,subprocess,tempfile
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_estate_staged_recovery as staged
from . import owner_pav1_risk_marginal as marginal
from . import owner_risk_marginal_archive as recovered
from .owner_pav1_market_time import REPLAY
STUDY='OWNER_ARCHIVED_EXECUTION_QUOTE_ATTRIBUTION_1'
OUT=Path('archived-quote-attribution-public')
SOURCE='8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4'
def convert(result,tag):
    need(result['SourceSha256']==SOURCE and result['Orders']==0 and not result['CloudActivated'],'QUOTE_ATTRIBUTION_RESULT_SOURCE')
    rows=[]
    for b in result['CommonBooks']:
        if b['Id'].startswith('CASH'):continue
        details=b['Details'];admissions={a['PositionId']:a for a in details['Admissions']}
        episodes=[]
        for e in details['Episodes']:
            a=admissions.get(e['PositionId'])
            episodes.append(dict(PositionId=e['PositionId'],Symbol=e['Symbol'],Family=e['Family'],DecisionAt=a['DecisionAt'] if a else None,
                OpenAt=e['OpenAt'],CloseAt=e['CloseAt'],Units=e['Units'],NetEur=e['NetEur'],ExplicitExecutionCostsEur=e['ExplicitExecutionCostsEur']))
        need(len(episodes)==b['Result']['Closed'],'QUOTE_ATTRIBUTION_EPISODE_COUNT')
        rows.append(dict(Id=tag+'/'+str(result['Stress'])+'/'+b['Id'],Stress=result['Stress'],SpreadEur=b['Result']['SpreadEur'],
            SlippageEur=b['Result']['SlippageEur'],Episodes=episodes))
    return rows
def invoke(root,source,tape,books,expected):
    p=root/'quote-attribution-input.json';write(p,dict(Study=STUDY,SourceSha256=expected,Books=books))
    OUT.mkdir(exist_ok=True)
    env=dict(os.environ);env.pop('R3_CUSTODY_PRIVATE_KEY_PEM',None)
    subprocess.run(['dotnet',REPLAY,'--owner-archived-quote-attribution',str(source),str(tape),str(p),str(OUT/'summary.json')],env=env,check=True)
    report=read(OUT/'summary.json');need(report['Study']==STUDY and report['SourceSha256']==expected and
        len(report['Reports'])==len(books) and report['Orders']==0 and not report['CloudActivated'],'QUOTE_ATTRIBUTION_NATIVE_RESULT')
    return report
def run(work):
    p=marginal.check();root,receipt=staged.restore_source(work);need(receipt['SourceSha256']==SOURCE,'QUOTE_ATTRIBUTION_PINNED_SOURCE')
    original=dict(Id=15283736752,Run=46191491520,Sha256='9dbef8a1358d59328ad169f21700f9aa1aa5e253060f698fd8d012b920a78bf0')
    verified_download(original['Id'],original['Run'],original['Sha256'],work/'estate-results')
    books=[]
    for i in range(3):
        result=read(work/'estate-results'/f'S{i}-result.json')
        need(result['ProtocolSha256']==sha(work/'estate-results/registered-plan.json'),'QUOTE_ATTRIBUTION_ESTATE_PROTOCOL')
        books+=convert(result,'ESTATE')
        for tag,run_id,spec in [('NORMALIZED',p['ParentRun'],p['ParentArtifacts'][i]),('MARGINAL',recovered.RUN,recovered.ARTIFACTS[i])]:
            target=work/f'{tag}-S{i}';verified_download(spec['Id'],run_id,spec['Sha256'],target)
            result=read(target/'result.json');need(result['ProtocolSha256']==sha(target/'registered-plan.json'),'QUOTE_ATTRIBUTION_PARENT_PROTOCOL')
            books+=convert(result,tag)
    need(len(books)==36,'QUOTE_ATTRIBUTION_SCOPE')
    result=invoke(work,root/'source.json',root/'verified-protection',books,SOURCE)
    print('ARCHIVED_QUOTE_ATTRIBUTION '+exact_json(dict(Books=len(books),Episodes=sum(x['Episodes'] for x in result['Reports']))),flush=True)
def selftest():
    from .test_owner_eur_checkpoint import fixture
    with tempfile.TemporaryDirectory() as d:
        root=Path(d);fixture(root);source=root/'source.json'
        r=invoke(root,source,root/'verified-protection',[],sha(source));need(r['Reports']==[],'QUOTE_ATTRIBUTION_EMPTY_FIXTURE')
        (OUT/'summary.json').unlink();OUT.rmdir()
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args()
    if v.stage=='check':selftest()
    else:run(v.work)
