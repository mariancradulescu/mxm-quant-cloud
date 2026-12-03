"""Retry only the original unfinished S2 after hosted-runner communication loss.
No S2 checkpoint artifact was conserved by that lost runner. This necessity is
distinct from replaying a completed policy, and from autonomous Cloud recovery.
"""
import argparse,os
from pathlib import Path
from .decode import need
from .verified_research_cache import sha
from .bounded_exact_json import write
from . import owner_original_stage_feedback as original
from . import owner_original_stage_recovery as provenance

def check():
    provenance.check()
    need(provenance.RUN==47039569231 and len(provenance.SOURCE)==len(provenance.PROTOCOL)==64,
        'ORIGINAL_S2_FAILED_ORIGIN_BINDING')

def prepare(work):
    original.prepare(work,origin_run=str(provenance.RUN),origin_revision=provenance.REVISION)
    need(sha(work/'grid-source.json')==provenance.SOURCE and sha(work/'grid-plan.json')==provenance.PROTOCOL,
        'ORIGINAL_S2_EXACT_SOURCE_PROTOCOL')
    write(original.OUT/'retry-registration.json',dict(OriginalRun=provenance.RUN,
        OriginalEconomicRevision=provenance.REVISION,InterruptedJob=144024764473,
        ActualRecoveryRun=os.environ['GITHUB_RUN_ID'],ActualRecoveryRevision=os.environ['GITHUB_SHA'],Cost=2,
        GitHubAnnotation='The hosted runner lost communication with the server.',
        AnnotationUrl='https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47039569231/job/144024764473',
        UnderlyingResourceCauseProven=False,OriginalS2CheckpointArtifactConserved=False,
        NoCompletedFinalEvaluationRepeated=True,UncommittedIncompleteS2RecomputationNecessary=True,
        NativeIoPatchRevision='0d5383bcdc7caefb83257fa7619dd538cb960d42',GcHeapBudgetBytes=8589934592,
        SourceSha256=provenance.SOURCE,ProtocolSha256=provenance.PROTOCOL,
        EachAlternativeCapitalEur=300,AlternativeCapitalOrPnlSummed=False,SourceBrokerRequests=0,
        CloudAutonomousRecoveryCertified=False,Orders=0,CloudActivated=False))

def evaluate(work):
    native=Path(os.environ['MXM_ORIGINAL_REPLAY_DLL']).resolve()
    need(native.is_file() and 'MXM_ORIGINAL_STAGE_RECOVERY_DIRECTORY' not in os.environ,
        'ORIGINAL_S2_DECLARED_BINARY_NO_INVENTED_CHECKPOINT')
    previous=original.REPLAY;original.REPLAY=str(native)
    os.environ['MXM_ORIGINAL_RESOURCE_LOG']=str((original.OUT/'native-resource-usage.txt').resolve())
    try:original.evaluate(work,2)
    finally:original.REPLAY=previous

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('stage',choices=['check','prepare','evaluate','conserve'])
    p.add_argument('--work',type=Path);a=p.parse_args();check()
    if a.stage=='prepare':prepare(a.work)
    if a.stage=='evaluate':evaluate(a.work)
    if a.stage=='conserve':original.conserve(a.work)
