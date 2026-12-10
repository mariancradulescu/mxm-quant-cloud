import os,unittest
from unittest.mock import patch
from .owner_original_readback_authority import authority
from .guard import CaptureContractError

class OriginalReadbackScope(unittest.TestCase):
    def test_only_original_owner_main_and_no_broker_credentials(self):
        base=dict(GITHUB_REPOSITORY='mariancradulescu/mxm-quant-cloud',GITHUB_EVENT_NAME='workflow_dispatch',
            GITHUB_REF='refs/heads/main',GITHUB_ACTOR_ID='322088485',GITHUB_RUN_ATTEMPT='1')
        with patch.dict(os.environ,base,clear=True):authority()
        for key,value in [('GITHUB_REPOSITORY','other/repo'),('GITHUB_EVENT_NAME','pull_request'),
            ('GITHUB_REF','refs/heads/development/test'),('GITHUB_ACTOR_ID','41898282'),
            ('GITHUB_RUN_ATTEMPT','2'),('R3_CTRADER_ACCESS_TOKEN','forbidden')]:
            with patch.dict(os.environ,dict(base,**{key:value}),clear=True):
                with self.assertRaises(CaptureContractError):authority()
