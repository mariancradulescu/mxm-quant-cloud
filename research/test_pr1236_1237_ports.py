"""Comprehensive deterministic unit tests for selective PR #1236 & PR #1237 ports
and remediation of every independent audit finding."""
from decimal import Decimal
import unittest

from . import owner_annual_h2_cost_exact_readback as h2_cost
from . import owner_global_adaptive_evidence_frontier as frontier
from . import owner_recent_estate_abc_contract_recovery as abc_recovery


class Pr1236And1237PortsTests(unittest.TestCase):
    def test_h2_cost_exact_readback_fixture_and_nonfinite_guards(self):
        h2_cost.fixture()
        for bad in (True, False, 1.5, "1", Decimal("NaN"), Decimal("Infinity"), Decimal("-Infinity"), None):
            with self.assertRaises(ValueError):
                h2_cost.number(bad)

    def test_recent_estate_abc_protection_roster_fixture(self):
        abc_recovery.verify_protection_fixture()

    def test_global_frontier_rejects_malformed_negative_and_nonfinite_margins(self):
        base = dict(
            Symbol="SYM_A",
            CategoryId=1,
            ContractObservedAt=1,
            ContractKnown=True,
            VolumeGridKnown=True,
            NominalSchedule={"WeeklySeconds": 100},
            ObservedMinimumMarginEur=None,
            MarginObservedAt=None,
            ExistingClosedBarSeries={},
            InAnnual13=False,
            TradingMode=0,
            MinimumVolumeProtocolCents=100,
        )
        # Unknown margin stays in SEARCH_ESTATE_BEFORE_MINIMUM_MARGIN_PROBE
        rows, queues, _ = frontier.plan([base], [], [], 10)
        self.assertIsNone(rows[0]["DatedMargin"])
        self.assertIn("SYM_A", queues["SEARCH_ESTATE_BEFORE_MINIMUM_MARGIN_PROBE"])

        # Valid finite nonnegative margin clears the minimum-margin probe queue
        valid = dict(base, ObservedMinimumMarginEur=[Decimal("0"), Decimal("12.50")], MarginObservedAt=5)
        rows, queues, _ = frontier.plan([valid], [], [], 10)
        self.assertEqual(rows[0]["DatedMargin"], {"Buy": Decimal("0"), "Sell": Decimal("12.50"), "ObservedAt": 5})
        self.assertNotIn("SYM_A", queues.get("SEARCH_ESTATE_BEFORE_MINIMUM_MARGIN_PROBE", []))

        # Audit Witness G: negative, non-numeric, NaN, Infinity, float, bool, wrong-length rejected fail-closed
        bad_margins = [
            [-5, -3],
            [Decimal("-0.01"), Decimal("1")],
            ["not-numeric", "??"],
            [Decimal("NaN"), Decimal("1")],
            [Decimal("Infinity"), Decimal("1")],
            [Decimal("-Infinity"), Decimal("1")],
            [float("nan"), 1],
            [float("inf"), 1],
            [1.5, 2.5],
            [True, 1],
            [1, False],
            [1],
            [1, 2, 3],
            "10",
        ]
        for bad in bad_margins:
            with self.subTest(inventory_margin=bad):
                with self.assertRaises(ValueError):
                    frontier.plan([dict(base, ObservedMinimumMarginEur=bad, MarginObservedAt=5)], [], [], 10)

        # Adaptive margin ingestion rejects negative/nonfinite/half-missing pairs
        for buy_m, sell_m in (
            (-1, 1),
            (Decimal("NaN"), 1),
            (Decimal("Infinity"), 1),
            ("bad", "1"),
            (1, None),
            (None, 1),
            (True, 1),
        ):
            with self.subTest(adaptive_margin=(buy_m, sell_m)):
                adaptive = [dict(
                    Symbol="SYM_A",
                    Category=1,
                    InventoryObservedAt=2,
                    BuyMinimumMarginEur=buy_m,
                    SellMinimumMarginEur=sell_m,
                    MarginObservedAt=6,
                )]
                with self.assertRaises(ValueError):
                    frontier.plan([base], [], [], 10, adaptive=adaptive)

        # Quote DatedMargin ingestion rejects negative/nonfinite/bool margins
        for buy_m, sell_m in ((-1, 1), (Decimal("NaN"), 1), (Decimal("Infinity"), 1), ("oops", "1"), (True, 1)):
            with self.subTest(quote_margin=(buy_m, sell_m)):
                quote = [dict(
                    Symbol="SYM_A",
                    KnownQuoteClocks=10,
                    SampleClocks=10,
                    ExposedPositivePolicies=[],
                    DatedMargin=dict(
                        ObservedAt=7,
                        Values=[dict(VolumeProtocolCents=100, BuyEur=buy_m, SellEur=sell_m)],
                    ),
                )]
                with self.assertRaises(ValueError):
                    frontier.plan([base], [], quote, 10)


if __name__ == "__main__":
    unittest.main()
