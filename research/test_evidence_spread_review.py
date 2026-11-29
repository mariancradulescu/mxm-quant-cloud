import unittest
from .owner_evidence_spread_review import review,check
class SpreadReview(unittest.TestCase):
 def test_zero_not_executable_proof(self):
    check();r=dict(EconomicResearchClass='DIRECT_PROMISING_EXPOSED_CONDITIONAL',Reasons=[],ContextResearchRetained=True,DeepHistoryRequired=False)
    a=review(r,dict(PositiveWithNonzeroMatchedQuote=0))
    self.assertEqual(a['EconomicResearchClass'],'CONTEXT_OR_PRELIMINARY_RESEARCH')
    self.assertFalse(a['ExecutableZeroSpreadCertified']);self.assertTrue(a['ContextResearchRetained'])
    self.assertEqual(review(r,dict(PositiveWithNonzeroMatchedQuote=1))['EconomicResearchClass'],r['EconomicResearchClass'])
