import json
import unittest
from .cli_authorized_inventory import presence


class CredentialAvailabilityChecks(unittest.TestCase):
    def test_receipt_cannot_contain_secret_or_variable_values(self):
        secret = "PRIVATE-CLI-PASSWORD-MUST-NOT-APPEAR"
        token = "PRIVATE-OAUTH-TOKEN-MUST-NOT-APPEAR"
        result = presence({"R3_CTRADER_ACCESS_TOKEN": token,
            "CTRADER_CLI_PASSWORD": secret, "GITHUB_TOKEN": "PRIVATE-GITHUB"},
            {"CTID": "private-account@example.invalid"}, "scope")
        output = json.dumps(result)
        for value in (secret, token, "PRIVATE-GITHUB", "private-account@example.invalid"):
            self.assertNotIn(value, output)
        self.assertEqual(result["PasswordNamedCandidates"], ["CTRADER_CLI_PASSWORD"])
        self.assertFalse(result["AuthenticationTested"])

    def test_oauth_alone_does_not_establish_cli_credentials(self):
        result = presence({"R3_CTRADER_REFRESH_TOKEN": "refresh",
            "R3_CTRADER_CLIENT_SECRET": "secret"}, {}, "scope")
        self.assertEqual(result["PasswordNamedCandidates"], [])
        self.assertFalse(result["OtherEnvironmentsProvenAbsent"])
        self.assertFalse(result["RefreshTokenConsumed"])

    def test_empty_and_absent_remain_distinct_from_tested_validity(self):
        result = presence({"CTRADER_CLI_PASSWORD": ""}, {}, "scope")
        self.assertFalse(result["SecretNamesAndAvailability"]["CTRADER_CLI_PASSWORD"])
        self.assertFalse(result["CredentialValidityTested"])
        self.assertFalse(result["SecretMetadataApiRead"])


if __name__ == "__main__":
    unittest.main()
