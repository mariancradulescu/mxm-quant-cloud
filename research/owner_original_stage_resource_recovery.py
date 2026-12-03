"""S1-only continuation after runner shutdown, with the same pinned native code.
No market collection, schedule, policy change, or cancellation of S0/S2.
"""
import argparse,os
from pathlib import Path
from . import owner_original_stage_recovery as previous
from . import owner_original_stage_feedback as original
from .bounded_exact_json import write

def main():
    p=argparse.ArgumentParser();p.add_argument('stage',choices=['check','prepare','evaluate','conserve']);p.add_argument('--work',type=Path)
    a=p.parse_args();previous.check()
    if a.stage=='prepare':
        previous.prepare(a.work,1)
        write(original.OUT/'resource-recovery.json',dict(InterruptedRun=47045863297,InterruptedJob=144045791039,
            CauseObserved='RUNNER_SHUTDOWN_SIGNAL',MemoryPressureIsHypothesis=True,
            ObservedPeakWorkingSetBytes=14990950400,NativeIoPatchRevision='0d5383bcdc7caefb83257fa7619dd538cb960d42',
            GcHeapBudgetBytes=8589934592,ForecastHistoryDeleted=False,FailedScenarioOnly=1,
            PriorSavedCheckpointUsed=True,UncommittedSuffixReplayNecessary=True,Orders=0,CloudActivated=False))
    if a.stage=='evaluate':
        os.environ['MXM_ORIGINAL_RESOURCE_LOG']=str((original.OUT/'native-resource-usage.txt').resolve())
        previous.evaluate(a.work,1)
    if a.stage=='conserve':original.conserve(a.work)
if __name__=='__main__':main()
