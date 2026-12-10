import unittest
from .owner_common_remaining_resource_continuation import attempt_stage
class AttemptStage(unittest.TestCase):
    def test_prepare_failure_only(self):
        j=dict(status='completed',conclusion='failure',started_at='x',steps=[dict(name='Evaluate exact refused domains',conclusion='skipped',started_at=None)])
        self.assertEqual(attempt_stage(j,1,2),'PREPARATION_FAILED')
        self.assertNotEqual(attempt_stage(dict(j,steps=[]),1,2),'PREPARATION_FAILED')
        for conclusion in ('success','failure','cancelled'):
            self.assertNotEqual(attempt_stage(dict(j,steps=[dict(name='Evaluate exact refused domains',conclusion=conclusion,started_at='x')]),1,2),'PREPARATION_FAILED')
    def test_active_and_skipped(self):
        self.assertEqual(attempt_stage(dict(status='in_progress',started_at='x'),1,2),'ACTIVE_OR_AMBIGUOUS')
        self.assertEqual(attempt_stage(dict(status='queued',started_at=None),3,2),'NOT_STARTED')
        self.assertEqual(attempt_stage(dict(conclusion='skipped'),1,2),'SKIPPED')
