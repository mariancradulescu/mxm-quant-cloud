"""One-time continuation of exact resource-refused common-book seeds.
The existing active population must finish successfully; no pilot replay.
"""
import argparse,hashlib,json,os,subprocess
from pathlib import Path
from . import owner_common_remaining_population as original
from . import owner_terminal_ciphertext_custody as remote
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody import unseal_new,seal_new
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .verified_research_cache import sha
from .decode import need
REG=Path('ops/common-book-remaining-resource-continuation-20261210.json')
PINS=json.loads("{\"Study\":\"OWNER_COMMON_BOOK_REMAINING_RESOURCE_CONTINUATION_1\",\"OriginalRun\":48516796391,\"OriginalRevision\":\"f2897643b67c04e87a8ef55ac23dad21e72fa962\",\"WorkflowId\":448134433,\"ConcurrentLimit\":64,\"BranchBudgetPerScenario\":512,\"OriginalPopulationArtifactName\":\"common-book-remaining-population\",\"OriginalSealedArtifactName\":\"common-book-remaining-population-sealed\",\"OriginalObservationBooksReplayed\":0,\"Orders\":0,\"SourceBrokerRequests\":0,\"CloudActivated\":false}")
OUT=Path('common-remaining-resume-public')
SEALED=Path('common-remaining-resume-sealed')
def check():
    p=read(REG);need(p==PINS,'COMMON_REMAINING_RESUME_REGISTRATION');original.check();return p
FALLBACK=Path('ops/common-book-remaining-resource-fallback-48516796391.json')
def fallback_registration(p):
    need(read(FALLBACK)==dict(Study=p['Study'],OriginalRun=p['OriginalRun'],
        OriginalRevision=p['OriginalRevision'],OriginalWorkflowId=p['WorkflowId'],Reason='MISSED_COMPLETION_EVENT',
        OriginalPopulationReplayed=False,Orders=0,CloudActivated=False),'COMMON_REMAINING_EXACT_FALLBACK')
def authority(p):
    event=os.environ.get('GITHUB_EVENT_NAME')
    need(event in ('workflow_run','push') and os.environ.get('GITHUB_REF')=='refs/heads/main' and
        os.environ.get('GITHUB_REPOSITORY')==remote.REPO and os.environ.get('GITHUB_RUN_ATTEMPT')=='1','COMMON_REMAINING_RESUME_EVENT')
    if event=='workflow_run':
        v=read(Path(os.environ['GITHUB_EVENT_PATH']))['workflow_run']
    else:
        fallback_registration(p)
        need(os.environ.get('GITHUB_ACTOR_ID')=='322088485','COMMON_REMAINING_FALLBACK_OWNER')
        v=remote.api(f"actions/runs/{p['OriginalRun']}")
    need(v['id']==p['OriginalRun'] and v['head_sha']==p['OriginalRevision'] and v['workflow_id']==p['WorkflowId'] and
        v['head_branch']=='main' and v['event']=='push' and v['conclusion']=='success' and v['run_attempt']==1 and
        v['actor']['id']==322088485 and v['head_repository']['full_name']==remote.REPO,'COMMON_REMAINING_RESUME_PINNED_ORIGINAL_EVENT')
    # Both legitimate trigger routes share a concurrency group. Do not start a
    # second economic evaluation when a prior attempt actually started.
    current=int(os.environ['GITHUB_RUN_ID'])
    pages=json.loads(remote.gh(['api','--paginate','--slurp',
        f'repos/{remote.REPO}/actions/workflows/owner-common-remaining-resource-continuation.yml/runs?per_page=100']))
    for page in pages:
        for run in page['workflow_runs']:
            if run['id']==current or run['event'] not in ('workflow_run','push'):continue
            jobs=json.loads(remote.gh(['api','--paginate','--slurp',f"repos/{remote.REPO}/actions/runs/{run['id']}/jobs?per_page=100"]))
            for jobpage in jobs:
                for job in jobpage['jobs']:
                    if job['name']!='evaluate':continue
                    stage=attempt_stage(job,run['id'],current)
                    need(stage in ('NOT_STARTED','PREPARATION_FAILED','SKIPPED'),
                        'COMMON_REMAINING_PREVIOUS_EVALUATION_MAY_HAVE_RUN_'+stage)

def attempt_stage(job,run_id,current):
    """Distinguish a known preparation-only failure from an ambiguous attempt.
    A started evaluator must never be repeated by this fallback, even if upload
    failed. Historical unnamed step lists are not assumed safe.
    """
    if job.get('conclusion')=='skipped':return 'SKIPPED'
    if not job.get('started_at') and run_id>current:return 'NOT_STARTED'
    if job.get('status')!='completed':return 'ACTIVE_OR_AMBIGUOUS'
    steps=job.get('steps') or []
    evals=[s for s in steps if s.get('name')=='Evaluate exact refused domains']
    if not evals:evals=[s for s in steps if s.get('name','').startswith('Run /usr/bin/time -v -o')]
    if len(evals)!=1:return 'UNKNOWN_EVALUATION_STEP'
    e=evals[0]
    if e.get('conclusion')=='skipped' and not e.get('started_at') and job.get('conclusion') in ('failure','cancelled','timed_out'):
        return 'PREPARATION_FAILED'
    if e.get('conclusion')=='success':return 'EVALUATED_UPLOAD_OR_RESULT_RECONCILIATION_REQUIRED'
    return 'EVALUATION_STARTED_OR_AMBIGUOUS'
def prepare(work):
    p=check();authority(p);original.prepare_source(work,original.check())
    pages=json.loads(remote.gh(['api','--paginate','--slurp',f"repos/{remote.REPO}/actions/runs/{p['OriginalRun']}/artifacts?per_page=100"]))
    artifacts=[a for page in pages for a in page['artifacts']]
    pins={}
    for name,dest in [(p['OriginalPopulationArtifactName'],'prior-public'),(p['OriginalSealedArtifactName'],'prior-sealed')]:
        matches=[a for a in artifacts if a['name']==name]
        need(len(matches)==1 and not matches[0]['expired'] and matches[0]['workflow_run']['head_sha']==p['OriginalRevision'],'COMMON_REMAINING_RESUME_ARTIFACT_IDENTITY')
        a=matches[0];digest=a['digest'];need(digest.startswith('sha256:') and len(digest)==71,'COMMON_REMAINING_RESUME_ARTIFACT_DIGEST')
        verified_download(a['id'],p['OriginalRun'],digest[7:],work/dest)
        pins[name]=[a['id'],p['OriginalRun'],digest[7:]]
    s=read(work/'prior-public/summary.json')
    need(s['Run']==str(p['OriginalRun']) and s['Revision']==p['OriginalRevision'] and
        s['Study']=='OWNER_COMMON_BOOK_REMAINING_POPULATION_1' and s['Provenance']['InputSha256']==sha(work/'source.json') and
        s['Orders']==s['BrokerRequests']==0 and not s['CloudActivated'],'COMMON_REMAINING_RESUME_PUBLIC_BINDING')
    cipher=(work/'prior-sealed/population.sealed').read_bytes()
    need(hashlib.sha256(cipher).hexdigest()==s['SealedPopulationSha256'],'COMMON_REMAINING_RESUME_ENVELOPE')
    raw=unseal_new(cipher,os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode(),str(p['OriginalRun']))
    need(hashlib.sha256(raw).hexdigest()==s['RawPopulationSha256'],'COMMON_REMAINING_RESUME_RAW_POPULATION')
    (work/'prior.json').write_bytes(raw)
    write(work/'resume-binding.json',dict(Artifacts=pins,PriorRawSha256=s['RawPopulationSha256'],SourceSha256=sha(work/'source.json')))
def evaluate(work):
    p=check()
    need(not any(os.environ.get(k) for k in ('GH_TOKEN','R3_CUSTODY_PRIVATE_KEY_PEM','R3_CTRADER_ACCESS_TOKEN','R3_CTRADER_REFRESH_TOKEN','R3_CTRADER_CLI_PASSWORD')),'COMMON_REMAINING_RESUME_CREDENTIAL_FREE')
    bind=read(work/'resume-binding.json')
    need(sha(work/'prior.json')==bind['PriorRawSha256'] and sha(work/'source.json')==bind['SourceSha256'],'COMMON_REMAINING_RESUME_LOCAL_BINDING')
    out=work/'continued.json';log=work/'resume-private.log'
    with log.open('w') as f:
        subprocess.run(['dotnet',str(original.source.EVALUATOR.resolve()),'--common-book-remaining-resume',str(work/'source.json'),str(work/'prior.json'),str(out)],stdout=f,stderr=subprocess.STDOUT,check=True,timeout=19500)
    v=read(out);res=v['Result']
    need(v['InputSha256']==bind['SourceSha256'] and v['ResearchMechanism']=='COMMON_BOOK_REMAINING_RESOURCE_CONTINUATION_NOT_PILOT_REPLAY' and
        res['Study']==p['Study'] and res['NewContinuousObservationBooksExecuted']==res['OriginalPoliciesReplayed']==res['Orders']==res['BrokerRequests']==0 and not res['CloudActivated'],'COMMON_REMAINING_RESUME_RESULT')
    summaries=[]
    for name in ('Central','Adverse'):
        q=res[name];rows=q['Observations']
        need(q['ConcurrentLimit']==p['ConcurrentLimit'] and q['BranchBudget']==p['BranchBudgetPerScenario'] and
            len(rows)==q['OriginalResourceRefusals'] and sum(q['StatusCounts'].values())==len(rows) and
            q['OriginalAcceptedOffersReevaluated']==0 and not q['OriginalObservationBookReplayed'],'COMMON_REMAINING_RESUME_ROSTER')
        evaluated=[x for x in rows if x['Status']!='NOT_RUN_EXPLICIT_SCENARIO_BRANCH_BUDGET']
        settled=[x for x in evaluated if x['Status']=='SETTLED_MATCHED_COMMON_BOOK']
        need(sum(x['ContractAlternatives'] for x in evaluated)==q['BranchBudgetConsumed'] and
            sum(len(x['Branches']) for x in settled)==q['NewSettledBranches'] and
            all(len(x['Branches'])==x['ContractAlternatives'] for x in settled),'COMMON_REMAINING_RESUME_COMPLETE_DOMAIN')
        by={}
        for x in rows:
            symbol=x['Offer']['Symbol'];a=by.setdefault(symbol,dict(Refused=0,Evaluated=0,Settled=0,Branches=0))
            a['Refused']+=1
            if x in evaluated:a['Evaluated']+=1
            if x in settled:a['Settled']+=1;a['Branches']+=len(x['Branches'])
        summaries.append(dict({k:x for k,x in q.items() if k!='Observations'},BySymbol=by,
            ElapsedMilliseconds=sum(x['ElapsedMilliseconds'] for x in evaluated),MaturityMilliseconds=[x['AvailableAt']-x['Offer']['At'] for x in settled],
            HindsightBestMinusClose=[x['HindsightBestMinusClose'] for x in settled],
            HindsightBestMinusHold=[x['HindsightBestMinusHold'] for x in settled],HindsightNotAdditivePortfolioProfit=True))
    OUT.mkdir(exist_ok=False);SEALED.mkdir(exist_ok=False)
    cipher=seal_new(out.read_bytes(),(work/'recipient.pem').read_bytes(),os.environ['GITHUB_RUN_ID'])
    (SEALED/'continued.sealed').write_bytes(cipher)
    write(OUT/'summary.json',dict(Study=p['Study'],Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA'],
        Binding=bind,Scenarios=summaries,RawSha256=sha(out),SealedSha256=hashlib.sha256(cipher).hexdigest(),
        OriginalObservationBooksReplayed=0,Orders=0,SourceBrokerRequests=0,CloudActivated=False,CurrentDecisionAuthorityTransferQualified=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args()
    if v.stage=='check':check()
    else:globals()[v.stage](v.work)
