import json
import unittest
from .authorized_openapi_authentication import probe
from .ctrader_proto import OpenApiMessages_pb2 as m


class AuthenticationEvidenceChecks(unittest.TestCase):
    def test_account_counts_do_not_emit_identities_or_tokens(self):
        class Fake:
            def request(self, q):
                if isinstance(q, m.ProtoOAApplicationAuthReq):
                    return m.ProtoOAApplicationAuthRes()
                r = m.ProtoOAGetAccountListByAccessTokenRes(accessToken="PRIVATE-ACCESS-TOKEN")
                r.ctidTraderAccount.add(ctidTraderAccountId=987654321, isLive=False)
                return r
        raw = []
        result = probe(Fake(), "demo", "PRIVATE-CLIENT", "PRIVATE-SECRET", "PRIVATE-TOKEN", raw)
        text = json.dumps(result)
        self.assertNotIn("PRIVATE", text)
        self.assertNotIn("987654321", text)
        self.assertEqual(result["AuthorizedDemoAccounts"], 1)
        self.assertTrue(result["AccessTokenAuthenticated"])
        self.assertFalse(result["OriginalBoundLiveAccountAuthenticated"])

    def test_broker_exception_details_are_withheld(self):
        class Fake:
            def request(self, q):
                raise ValueError("PRIVATE-ERROR-INCLUDING-SECRET")
        result = probe(Fake(), "live", "a", "b", "c", [])
        self.assertNotIn("PRIVATE", json.dumps(result))
        self.assertFalse(result["ApplicationAuthenticated"])


if __name__ == "__main__":
    unittest.main()
