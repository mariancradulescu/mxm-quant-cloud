"""Cross-consumer absolute oracles. No broker or original economics replay."""
import unittest
from decimal import Decimal as D, localcontext
from unittest.mock import patch
from collections import Counter
from . import closed_bar_numeric_contract as shared
from . import owner_closed_bar_capital_value as projected
from .guard import CaptureContractError

class ClosedBarConsumerContract(unittest.TestCase):
    def test_existing_full_contract(self):
        shared.literal()
    def test_absolute_numeric_domain_and_actual_consumption(self):
        for v in (1.2,True,None," 1","1_000","01","1e-29","NaN","Infinity",
                  "1.00000000000000000000000000001","7922816251426433759354395033.6"):
            with self.subTest(v=v):
                with self.assertRaises(CaptureContractError):shared.price(v)
                self.assertIsNone(projected.bar_decimal(v))
        for v,expected in (("1.2500",D("1.25")),("1e-28",D("1e-28")),
              ("79228162514264337593543950335",D("79228162514264337593543950335"))):
            with localcontext() as context:
                context.prec=5
                self.assertEqual(projected.bar_decimal(v),expected)
        with patch.object(shared,"price",wraps=shared.price) as witness:
            self.assertEqual(projected.bar_decimal("1.25"),D("1.25"))
            witness.assert_called_once_with("1.25")
        with patch.object(shared,"i64",wraps=shared.i64) as witness:
            self.assertEqual(projected.bar_time("3600000"),3600000)
            witness.assert_called_once_with("3600000")
        for v in ("01"," 1",1.0,True,-1,2**63):
            with self.subTest(v=v):
                with self.assertRaises(CaptureContractError):projected.bar_time(v)
    def test_projection_is_not_volume_or_imputation(self):
        bars=[dict(OpenAt=i*3600000,CloseAt=(i+1)*3600000,
                   Open="100",High="102",Low="99",Close="101") for i in range(4)]
        indexed=projected.index_bars(bars)
        self.assertEqual(indexed[1][3600000]["Open"],D(100))
        with localcontext() as context:
            context.prec=60
            self.assertEqual(projected.bar_state(indexed,14400000,3600000,4),D(1)/D(3))
        with self.assertRaises(CaptureContractError):
            shared.bar(bars[0],3600000,{k:Counter() for k in shared.FIELDS})
        self.assertEqual(shared.bar(dict(bars[0],TickVolume=0),3600000,{k:Counter() for k in shared.FIELDS})["Close"],D(101))
        with self.assertRaises(CaptureContractError):projected.index_bars(bars+[dict(bars[0])])
        for invalid in ("1_000",1.2,"1e-29"):
            bad=[dict(x) for x in bars];bad[0]["Low"]=invalid
            self.assertIsNone(projected.bar_state(projected.index_bars(bad),14400000,3600000,4))
        self.assertIsNone(projected.bar_state(projected.index_bars(bars[1:]),14400000,3600000,4))
    def test_existing_projection_controls(self):
        projected.check()

if __name__=="__main__":unittest.main()
