import json
import unittest
from .cli_security_contracts import validate_shell_accounts


class ShellAccountBindingChecks(unittest.TestCase):
    def setUp(self):
        self.row = {"traderLogin": 123456, "brokerName": "Pepperstone",
            "depositCurrency": "EUR", "environment": "live", "traderId": 999}

    def payload(self, rows=None):
        return json.dumps({"accounts": [self.row] if rows is None else rows}, indent=2)

    def test_exact_login_broker_currency_environment_not_banner_or_trader_id(self):
        result = validate_shell_accounts(self.payload(), "123456")
        self.assertTrue(result["ApprovedTradingNumberMatched"])
        self.assertFalse(result["OpenApiAccountIdSubstituted"])
        self.assertFalse(result["ReadOnlyCredentialAuthority"])
        with self.assertRaises(ValueError):
            validate_shell_accounts(self.payload(), "999")
        for field, value in (("brokerName", "Other"), ("depositCurrency", "USD"),
                ("environment", "demo"), ("environment", True), ("environment", None),
                ("traderLogin", True), ("traderLogin", 123456.0)):
            with self.subTest(field=field, value=value), self.assertRaises(ValueError):
                validate_shell_accounts(self.payload([{**self.row, field: value}]), "123456")
        for field in ("traderLogin", "brokerName", "depositCurrency", "environment"):
            with self.subTest(missing=field), self.assertRaises(ValueError):
                validate_shell_accounts(self.payload([{k: v for k, v in self.row.items() if k != field}]), "123456")

    def test_identical_repeated_results_and_documented_log_prefix_are_supported(self):
        raw = "cTrader CLI\nConnecting as PRIVATE_ID...\n" + self.payload() + "\n" + self.payload()
        validate_shell_accounts(raw.encode(), "123456")
        validate_shell_accounts("2026-12-04 10:00:00.0000|INFO|Command|" + self.payload(), "123456")

    def test_conflicting_output_duplicate_logins_and_cross_broker_collisions_fail(self):
        for raw in (self.payload() + "\n" + self.payload([{**self.row, "environment": "demo"}]),
                self.payload([self.row, self.row]),
                self.payload([self.row, {**self.row, "brokerName": "Other"}]),
                self.payload([]), "Using account: #123456 Pepperstone EUR live\n",
                '{"accounts":[],"accounts":[]}',
                self.payload().replace('"traderLogin": 123456', '"traderLogin": 123456,"traderLogin": 999')):
            with self.subTest(raw=raw), self.assertRaises(ValueError):
                validate_shell_accounts(raw, "123456")

    def test_no_batch_schema_or_arbitrary_wrapper_substitution(self):
        for raw in (json.dumps([{"Number": 123456, "Broker": "Pepperstone", "Live": True}]),
                json.dumps({"unrelated": json.loads(self.payload())}),
                '{"accounts": null}', '{"accounts": [true]}',
                self.payload().replace('"accounts":', '"arbitrary":'),
                self.payload().replace('"traderId": 999', '"traderId": NaN')):
            with self.subTest(raw=raw), self.assertRaises(ValueError):
                validate_shell_accounts(raw, "123456")


if __name__ == "__main__":
    unittest.main()
