import unittest
from decimal import Decimal
from .owner_predictive_calibration_audit import analyze,check
class PredictiveCalibrationAudit(unittest.TestCase):
 def test_matched_deduplicated_and_unknown_excluded(self):
    check();row=dict(DecisionAt=10,Symbol='SYNTH',Family='F',Side=1,Units=1,ClosedAt=11,
        H1Direction=1,CostRiskFraction=Decimal('.1'),RealizedNetEur=Decimal(2),
        Payoff=dict(NetMeanEur=Decimal(1),NetLowerEur=Decimal(0),ObservedPositiveNetFraction=Decimal('.75')))
    r=analyze([row,row,dict(row,DecisionAt=12,ClosedAt=13,RealizedNetEur=None)],0,20,30)
    self.assertEqual(r['Matched']['N'],1);self.assertEqual(r['DuplicateMatchedRows'],1);self.assertEqual(r['UnmatchedKeys'],1)
    self.assertEqual(r['Matched']['EmpiricalProbabilityBrier'],Decimal('.0625'))
    self.assertEqual(r['Matched']['MeanForecastMinusRealizedEur'],-1)
    self.assertEqual(analyze([row,dict(row,RealizedNetEur=3)],0,20,30)['AmbiguousKeys'],1)
