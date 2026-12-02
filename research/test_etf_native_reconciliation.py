import unittest
from .owner_etf_native_reconciliation import reconcile
class EtfReconciliation(unittest.TestCase):
    def row(self,t):return dict(OpenAt=t,CloseAt=t+1,Open=100,High=102,Low=99,Close=101,TickVolume=10)
    def test_equal_or_volume_only_has_one_canonical_clock(self):
        a=self.row(0);b=dict(a,TickVolume=11)
        rows,r=reconcile([a],[b]);self.assertEqual(rows,[b]);self.assertEqual((r['SharedClock'],r['Canonical'],r['VolumeOnlyDifferences']),(1,1,1))
    def test_conflicting_prices_remain_excluded(self):
        a=self.row(0);rows,r=reconcile([a],[dict(a,Close=100)]);self.assertEqual(rows,[]);self.assertEqual(r['OhlcConflicts'],1)
    def test_duplicate_identity_is_rejected(self):
        a=self.row(0)
        with self.assertRaises(Exception):reconcile([a,a],[])
