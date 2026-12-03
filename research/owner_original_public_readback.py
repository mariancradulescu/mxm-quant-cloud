"""Read existing large original-result ZIPs with official Actions/CLI access.
Whole-archive SHA is verified in a bounded stream; only public summaries leave
this job. No policy, source collection, broker account or order is executed.
"""
import argparse,hashlib,json,os,subprocess,tempfile,time,zipfile
from pathlib import Path
from .decode import need
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .owner_earlier_lifecycle_digest_recovery import _gh_read
from . import owner_original_stage_recovery as original

RUN=47061131614
REVISION='e1c1c920dd7c043ff3adde456f20db62d191351f'
OUT=Path('original-readback-public')
FILES={'comparison.json','original-memory-summary.json','control-memory-parity.json','original-boundary-recovery.json',
    'source-receipt.json','scenario-receipt.json','streaming-recovery-registration.json','native-resource-usage.txt','registered-plan.json'}

def streamed_sha(stream):
    digest=hashlib.sha256()
    for data in iter(lambda:stream.read(8*1024*1024),b''):digest.update(data)
    return digest.hexdigest()

def extract_public_summaries(stream,destination,artifact,expected_hash,cost):
    stream.seek(0);need(streamed_sha(stream)==expected_hash,'ORIGINAL_PUBLIC_ZIP_SHA')
    stream.seek(0);destination.mkdir(exist_ok=True)
    hashes={}
    with zipfile.ZipFile(stream) as archive:
        names=archive.namelist()
        need(len(names)==len(set(names)) and all(not Path(n).is_absolute() and '..' not in Path(n).parts for n in names),
            'ORIGINAL_PUBLIC_SAFE_ZIP')
        for name in sorted(FILES&set(names)):
            digest=hashlib.sha256()
            with archive.open(name) as source,(destination/name).open('xb') as target:
                for data in iter(lambda:source.read(8*1024*1024),b''):target.write(data);digest.update(data)
            hashes[name]=digest.hexdigest()
        need({'scenario-receipt.json','comparison.json','source-receipt.json','control-memory-parity.json',
            'streaming-recovery-registration.json'}<=hashes.keys(),'ORIGINAL_PUBLIC_COMPLETE_MONETARY_RESULT')
        receipt=read(destination/'scenario-receipt.json');source_receipt=read(destination/'source-receipt.json')
        registration=read(destination/'streaming-recovery-registration.json');comparison=read(destination/'comparison.json')
        need(receipt['Study']==comparison['Study']==source_receipt['Study']=='MONETARY_ORIGINAL_STAGE_FEEDBACK_1' and
            receipt['Cost']==comparison['Cost']==cost and receipt['SourceSha256']==source_receipt['SourceSha256']==original.SOURCE and
            receipt['ProtocolSha256']==source_receipt['ProtocolSha256']==original.PROTOCOL and
            registration['ActualRun']==str(RUN) and registration['ActualRevision']==REVISION and registration['Cost']==cost and
            receipt['Orders']==0 and not receipt['CloudActivated'],'ORIGINAL_PUBLIC_EXECUTION_AND_SOURCE_BINDING')
        # Verify the original full monetary report and original forecast archive
        # without expanding either into memory or publishing duplicate gigabytes.
        for name,expected in [('result.json',receipt['ResultSha256']),
            ('original-decisions.jsonl.gz',receipt['OriginalDecisionsSha256'])]:
            with archive.open(name) as source:actual=streamed_sha(source)
            need(actual==expected,'ORIGINAL_PUBLIC_INTERNAL_FILE_SHA');hashes[name]=actual
        need(hashes.get('original-memory-summary.json')==receipt['OriginalMemorySummarySha256'],'ORIGINAL_PUBLIC_MEMORY_SUMMARY_SHA')
        parity=read(destination/'control-memory-parity.json')
        need(all(parity[k] for k in ('LedgerSummaryExact','EquityCurveExact','FinancedEpisodeMoneyExact')),
            'ORIGINAL_PUBLIC_CONTROL_MEMORY_PARITY')
    write(destination/'readback-receipt.json',dict(OriginalRun=RUN,OriginalEconomicRevision=original.REVISION,
        ActualRecoveryRevision=REVISION,Cost=cost,ArtifactId=artifact,WholeArchiveSha256=expected_hash,Files=hashes,
        FullZipAndOriginalReportAndForecastArchiveVerified=True,FullZipExpandedInMemory=False,
        MonetaryPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmationCertified=False))

def evaluate(cost):
    repo=os.environ['GITHUB_REPOSITORY'];started=time.monotonic()
    while True:
        run=json.loads(_gh_read(['gh','api',f'repos/{repo}/actions/runs/{RUN}']))
        need(run['head_sha']==REVISION and run['head_branch']=='main','ORIGINAL_PUBLIC_PARENT_RUN_IDENTITY')
        pages=json.loads(_gh_read(['gh','api','--paginate','--slurp',f'repos/{repo}/actions/runs/{RUN}/artifacts?per_page=100']))
        rows=[a for page in pages for a in page['artifacts'] if a['name']==f'original-streaming-S{cost}-public']
        if rows:
            need(len(rows)==1 and not rows[0]['expired'] and rows[0]['workflow_run']['id']==RUN,'ORIGINAL_PUBLIC_ARTIFACT_IDENTITY')
            break
        need(run['status']!='completed' and time.monotonic()-started<18000,'ORIGINAL_PUBLIC_RESULT_NOT_YET_CONSERVED')
        print('WAITING_FOR_CURRENT_ORIGINAL_RESULT',cost,flush=True);time.sleep(20)
    artifact=rows[0];digest=artifact['digest'].removeprefix('sha256:')
    with tempfile.TemporaryFile() as stream:
        _gh_read(['gh','api',f"repos/{repo}/actions/artifacts/{artifact['id']}/zip"],stream)
        extract_public_summaries(stream,OUT,artifact['id'],digest,cost)
    print('ORIGINAL_PUBLIC_STREAMED_READBACK_COMPLETE',cost,artifact['id'],digest,flush=True)

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('stage',choices=['check','evaluate']);p.add_argument('--cost',type=int,choices=[0,1,2]);a=p.parse_args()
    if a.stage=='check':need(RUN==47061131614 and len(REVISION)==40 and len(FILES)==9,'ORIGINAL_PUBLIC_FIXED_READBACK_SCOPE')
    if a.stage=='evaluate':evaluate(a.cost)
