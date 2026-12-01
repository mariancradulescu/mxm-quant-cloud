import unittest
from decimal import Decimal as D
from .owner_economic_complementarity import compare, describe, holding_overlap, prepare, subset


def book(rows):
    admissions=[]; episodes=[]
    for i,(side,decision,fill,close,units,net) in enumerate(rows):
        pid=str(i)
        admissions.append(dict(PositionId=pid, Symbol='A', Side=side, DecisionAt=decision, FillAt=fill, Units=units))
        episodes.append(dict(PositionId=pid, Symbol='A', Side=side, OpenAt=fill, CloseAt=close, Units=units,
            NetEur=net, GrossEur=D(2), ExplicitExecutionCostsEur=D(1), ReservedRiskAtAdmissionEur=D(3)))
    return dict(Details=dict(Admissions=admissions,Episodes=episodes))


class EconomicComplementarityTests(unittest.TestCase):
    def test_exact_fill_partition_reconciles(self):
        a=prepare(book([(1,0,1,6,1,D(1)),(1,7,8,10,1,D(-2))]))
        b=prepare(book([(1,0,1,5,1,D(2)),(1,7,8,10,2,D(3))]))
        p=compare(a,b)
        self.assertEqual(p['ExactMatched'],1)
        self.assertEqual(p['SameExitClock'],0)
        self.assertEqual(p['MatchedDeltaNetEur'],D(1))
        self.assertEqual(p['UnmatchedDeltaNetEur'],D(5))
        self.assertEqual(p['TotalClosedDeltaNetEur'],D(6))
        self.assertEqual(compare(subset(a,0,7),subset(b,0,7))['TotalClosedDeltaNetEur'],D(1))

    def test_unknown_net_is_not_zero(self):
        a=prepare(book([(1,0,1,6,1,None)]))
        b=prepare(book([(1,0,1,6,1,D(2))]))
        p=compare(a,b)
        self.assertIsNone(p['MatchedDeltaNetEur'])
        self.assertIsNone(p['TotalClosedDeltaNetEur'])
        self.assertEqual(p['MatchedA']['KnownNet'],0)

    def test_interval_union_and_opposition(self):
        a=prepare(book([(1,0,1,7,1,D(1)),(1,1,2,6,1,D(1))]))
        b=prepare(book([(-1,2,3,5,1,D(1)),(1,5,6,9,1,D(1))]))
        p=holding_overlap(a[0],b[0]); self.assertEqual(p['UnionSymbolMilliseconds'],8)
        self.assertEqual(p['BothHeldSymbolMilliseconds'],3)
        self.assertEqual(p['SameSideSymbolMilliseconds'],1)
        self.assertEqual(p['OppositeSideSymbolMilliseconds'],2)

    def test_refuses_unbound_fill(self):
        b=book([(1,0,1,6,1,D(1))]); b['Details']['Admissions'][0]['FillAt']=2
        with self.assertRaisesRegex(ValueError,'EPISODE_ADMISSION_BINDING'): prepare(b)

if __name__=='__main__': unittest.main()
