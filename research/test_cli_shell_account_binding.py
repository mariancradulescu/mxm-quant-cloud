import json
import unittest
from .cli_security_contracts import validate_shell_accounts
from .cli_security_contracts import inspect_cli_account_response, require_safe_account_evidence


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

    def test_documented_schemas_use_semantic_enum_and_numeric_login_normalization(self):
        for environment in ("live", "Live", "LIVE", " live "):
            with self.subTest(environment=environment):
                raw=self.payload([{**self.row,"environment":environment,"traderLogin":"00123456"}])
                result=inspect_cli_account_response(raw,"123456")
                self.assertTrue(result["Verified"])
                self.assertIn("LOGIN",result["NormalizedFields"])
                self.assertEqual("ENVIRONMENT" in result["NormalizedFields"],environment!="live")
                require_safe_account_evidence(result)

    def test_batch_and_shell_must_independently_match_the_approved_tuple(self):
        batch=[{"Number":123456,"Broker":"Pepperstone","DepositCurrency":"EUR","Live":True,"Id":999}]
        raw=json.dumps(batch)
        self.assertTrue(inspect_cli_account_response(raw,"123456")["Verified"])
        result=inspect_cli_account_response(raw+"\n"+self.payload(),"123456")
        self.assertTrue(result["Verified"])
        self.assertEqual(result["Shape"],"MIXED")
        batch[0]["Live"]=False
        result=inspect_cli_account_response(json.dumps(batch)+"\n"+self.payload(),"123456")
        self.assertFalse(result["Verified"])
        self.assertEqual(result["Status"],"CONFLICTING_PAYLOADS")

    def test_indentation_log_prefix_bom_ansi_and_nonidentity_metadata_do_not_change_binding(self):
        raw=json.dumps({"accounts":[self.row],"count":1,"success":True},indent=2)
        raw="\ufeffcTrader CLI\n2026-12-04T10:00:00|INFO|Command|"+raw
        result=inspect_cli_account_response(raw.encode("utf-8"),"123456")
        self.assertTrue(result["Verified"])
        result=inspect_cli_account_response("\x1b[32m"+self.payload()+"\x1b[0m","123456")
        self.assertTrue(result["Verified"])
        raw="\n".join("  "+line for line in self.payload().splitlines())
        self.assertTrue(inspect_cli_account_response(raw,"123456")["Verified"])

    def test_mismatch_reports_only_fixed_fields_and_types_never_protected_values(self):
        for field,target in (("brokerName","BrokerMatch"),("depositCurrency","CurrencyMatch"),("environment","LiveMatch")):
            row={**self.row,field:"PRIVATE_WRONG_VALUE", "accountName":"PRIVATE_ACCOUNT_NAME"}
            result=inspect_cli_account_response(self.payload([row]),"123456")
            self.assertFalse(result["Verified"])
            self.assertFalse(result[target])
            require_safe_account_evidence(result)
            for secret in ("123456","PRIVATE_WRONG_VALUE","PRIVATE_ACCOUNT_NAME"):
                self.assertNotIn(secret,json.dumps(result))

    def test_demo_missing_fields_bool_login_and_native_id_substitution_never_verify(self):
        rows=[{**self.row,"environment":"Demo"},{**self.row,"environment":True},
            {**self.row,"traderLogin":True},{**self.row,"traderLogin":654321,"traderId":123456},
            {k:v for k,v in self.row.items() if k!="depositCurrency"}]
        for row in rows:
            with self.subTest(row=row):
                result=inspect_cli_account_response(self.payload([row]),"123456")
                self.assertFalse(result["Verified"])
                require_safe_account_evidence(result)

    def test_duplicate_keys_logins_cross_broker_collisions_and_nested_wrappers_fail_closed(self):
        for raw in (self.payload([self.row,self.row]),self.payload([self.row,{**self.row,"brokerName":"Other"}]),
                '{"accounts":[],"accounts":[]}', json.dumps({"unrelated":json.loads(self.payload())},indent=2),
                self.payload().replace('"traderId": 999','"traderId": NaN'),
                json.dumps({"accounts":[self.row],"error":"PRIVATE_ERROR"})):
            with self.subTest(raw=raw):
                result=inspect_cli_account_response(raw,"123456")
                self.assertFalse(result["Verified"])
                require_safe_account_evidence(result)

    def test_only_identity_fields_are_compared_across_repeated_results(self):
        first={**self.row,"balance":100}
        second={**self.row,"balance":101}
        self.assertTrue(inspect_cli_account_response(self.payload([first])+"\n"+self.payload([second]),"123456")["Verified"])

    def test_safe_account_evidence_refuses_raw_values_arbitrary_types_or_false_verification(self):
        value=inspect_cli_account_response(self.payload(),"123456")
        for changed in ({**value,"Status":"PRIVATE_VALUE"}, {**value,"KnownKeysPresent":["PRIVATE_ID"]},
                {**value,"FieldTypes":{**value["FieldTypes"],"LOGIN":"PRIVATE_VALUE"}},
                {**value,"BrokerMatch":False},{**value,"RawAccountDataPublished":True}):
            with self.subTest(changed=changed), self.assertRaises(ValueError):
                require_safe_account_evidence(changed)

    def test_official_pepperstone_legal_names_require_exact_closed_catalogue_membership(self):
        names=("Pepperstone Group Limited", "Pepperstone Markets Limited",
            "Pepperstone EU Limited", "Pepperstone Financial Services (DIFC) Limited",
            "Pepperstone Financial Services LLC", "Pepperstone GmbH",
            "Pepperstone Markets Kenya Limited", "Pepperstone Limited")
        for name in names:
            with self.subTest(name=name):
                shell=inspect_cli_account_response(self.payload([{**self.row,"brokerName":" "+name.upper()+" "}]),"123456")
                batch=inspect_cli_account_response(json.dumps([{"Number":123456,"Broker":name,
                    "DepositCurrency":"EUR","Live":True}]),"123456")
                for evidence in (shell,batch):
                    self.assertTrue(evidence["Verified"])
                    self.assertTrue(evidence["BrokerMatch"])
                    self.assertIn("BROKER",evidence["NormalizedFields"])
                    self.assertNotIn(name,json.dumps(evidence))
                    require_safe_account_evidence(evidence)

    def test_legal_name_binding_rejects_spoofs_wrong_tuples_and_duplicate_logins(self):
        for name in ("Fake Pepperstone Group Limited", "Pepperstone Limited Fake",
                "PepperstoneEU", "Pepperstone Global", "Pepperstone Ltd",
                "Pepperstone  Group Limited", "Pepperstone Limited.example.com",
                "Pepperstоne Limited", "Other"):
            with self.subTest(name=name):
                evidence=inspect_cli_account_response(self.payload([{**self.row,"brokerName":name}]),"123456")
                self.assertFalse(evidence["Verified"])
                self.assertFalse(evidence["BrokerMatch"])
        row={**self.row,"brokerName":"Pepperstone Group Limited"}
        for rows in ([{**row,"environment":"demo"}], [{**row,"depositCurrency":"USD"}],
                [{**row,"traderLogin":654321,"traderId":123456}],
                [row,{**row,"brokerName":"Pepperstone EU Limited"}], [row,self.row]):
            self.assertFalse(inspect_cli_account_response(self.payload(rows),"123456")["Verified"])

    def test_publisher_owned_european_platform_labels_and_safe_broker_classification(self):
        for name in ("Pepperstone - Europe", "Pepperstone Europe", "Pepperstone - Europe cTrader"):
            evidence=inspect_cli_account_response(self.payload([{**self.row,"brokerName":name}]),"123456")
            self.assertTrue(evidence["Verified"])
            self.assertEqual(evidence["BrokerIdentityClass"],"PLATFORM_LABEL")
            self.assertIn("BROKER",evidence["NormalizedFields"])
            self.assertNotIn(name,json.dumps(evidence))
            require_safe_account_evidence(evidence)
        for name,expected in (("Pepperstone","BRAND"),("Pepperstone EU Limited","LEGAL_ENTITY"),
                ("","EMPTY"),("  ","EMPTY"),(None,"INVALID_TYPE"),(42,"INVALID_TYPE"),
                ("PRIVATE_UNREGISTERED_VALUE","UNKNOWN"),("Pepperstone - Europe Fake","UNKNOWN")):
            evidence=inspect_cli_account_response(self.payload([{**self.row,"brokerName":name}]),"123456")
            self.assertEqual(evidence["BrokerIdentityClass"],expected)
            require_safe_account_evidence(evidence)
            self.assertNotIn("PRIVATE_UNREGISTERED_VALUE",json.dumps(evidence))
        evidence=inspect_cli_account_response(self.payload(),"123456")
        for category in ("PRIVATE_VALUE","EMPTY"):
            with self.assertRaises(ValueError):
                require_safe_account_evidence({**evidence,"BrokerIdentityClass":category})

    def test_different_broker_identities_in_repeated_payloads_never_verify(self):
        for name in ("Pepperstone EU Limited", "Pepperstone - Europe"):
            raw=self.payload()+"\n"+self.payload([{**self.row,"brokerName":name}])
            evidence=inspect_cli_account_response(raw,"123456")
            self.assertFalse(evidence["Verified"])
            self.assertEqual(evidence["Status"],"CONFLICTING_PAYLOADS")
            require_safe_account_evidence(evidence)


if __name__ == "__main__":
    unittest.main()
