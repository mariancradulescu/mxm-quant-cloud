from decimal import Decimal as D
import unittest
from .owner_capital_productivity import summarize,DAY

class Productivity(unittest.TestCase):
    def test_unknown_and_sampled_resource(self):
        book={'Result':{'InitialCapitalEur':300},'Details':{'Episodes':[{'OpenAt':0,'CloseAt':200000,'GrossEur':D(3),'NetEur':D(2),'ReservedRiskAtAdmissionEur':D(1)}],
            'EquityPath':[{'At':0,'UsedMarginEur':D(30),'PendingMarginEur':D(6)},{'At':300000,'UsedMarginEur':D(30),'PendingMarginEur':D(6)}]}}
        a=summarize(book,0,300000)
        self.assertEqual(a['SampledHeldPendingMarginHoursEur'],D(3))
        self.assertEqual(a['SampledMarginCoverageFraction'],D(1))
        self.assertGreater(a['NetFractionInitialCapital'],D('0.006'))
        self.assertLess(a['NetFractionInitialCapital'],D('0.007'))
        self.assertEqual(a['NetPerAdmissionRiskEur'],D(2))
        book['Details']['Episodes'][0]['NetEur']=None
        book['Details']['EquityPath'][1]['PendingMarginEur']=None
        b=summarize(book,0,DAY)
        self.assertIsNone(b['NetClosedEur'])
        self.assertIsNone(b['NetPerSampledMarginHourEur'])
        self.assertEqual(b['UnknownWeeks'],1)
