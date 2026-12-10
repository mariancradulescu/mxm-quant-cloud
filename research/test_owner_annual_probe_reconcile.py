import unittest
from unittest.mock import patch
from . import owner_annual_probe_reconcile as module
from .guard import CaptureContractError

class OriginalProbeCoverage(unittest.TestCase):
    def test_inclusive_minute_and_no_quotes_are_distinct_from_unverified(self):
        spec=dict(Name='context',Study='fixture',Run=1,Registration='fixture.json',Public=[2,1,'a'*64],Protected=[3,1,'b'*64])
        row=dict(Symbol='EURUSD',TickFrom=1000,TickUntil=61000,BidStatus='COMPLETE_RESPONSE',BidRecords=0,
            AskStatus='COMPLETENESS_UNWITNESSED',AskRecords=None)
        summary=dict(Study='fixture',RunId='1',RegistrationSha256='c'*64,Orders=0,CloudActivated=False,
            OutcomesScored=0,VerifiedPackets=2,Rows=[row])
        with patch.object(module,'sha',return_value='c'*64):
            accepted,evidence=module.probes(spec,summary,0,module.week.DAY,['EURUSD'])
            self.assertEqual(accepted[(0,'EURUSD','BID')],[[1000,61000]])
            self.assertNotIn((0,'EURUSD','ASK'),accepted)
            row['AskStatus']='PROVIDER_NO_QUOTES'
            accepted,_=module.probes(spec,summary,0,module.week.DAY,['EURUSD'])
            self.assertEqual(accepted[(0,'EURUSD','ASK')],[[1000,61000]])
            row['TickUntil']=60999
            with self.assertRaises(CaptureContractError):module.probes(spec,summary,0,module.week.DAY,['EURUSD'])
    def test_excluded_window_can_be_recovered_without_inventing_ticks(self):
        self.assertEqual(module.week.subtract(1000,61000,[[1000,61000]]),[])
        self.assertEqual(module.week.subtract(1000,61000,[[1000,60999]]),[[61000,61000]])

if __name__=='__main__':unittest.main()
