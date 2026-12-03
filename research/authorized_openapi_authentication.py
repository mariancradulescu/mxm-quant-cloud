"""Bounded authentication evidence; credentials never become CLI passwords.
Only existing read-only messages, no prices/trading/token refresh. Raw responses
are encrypted to the existing custody recipient before leaving process memory.
"""
import base64
import hashlib
import json
import os
from pathlib import Path
from .ctrader_proto import OpenApiMessages_pb2 as m
from .ctrader_transport import StdlibCTraderTransport
from .guard import require_read_only_request
from .collect import HISTORIC_ACCOUNT_FINGERPRINT_COMMITMENT, secret
from .custody import seal_new
from .custody_new import checked_public


def probe(t, endpoint, client, client_secret, token, raw):
    receipt = dict(Endpoint=endpoint, ApplicationAuthenticated=False, AccessTokenAuthenticated=False,
        OriginalBoundLiveAccountAuthenticated=False, PepperstoneBrokerVerified=False,
        AuthorizedLiveAccounts=None, AuthorizedDemoAccounts=None, AccountIdentitiesEmitted=False)

    def request(q):
        require_read_only_request(q)
        response = t.request(q)
        raw.append(dict(Endpoint=endpoint, Type=type(response).__name__,
            Protobuf=base64.b64encode(response.SerializeToString()).decode("ascii")))
        return response

    try:
        app = request(m.ProtoOAApplicationAuthReq(clientId=client, clientSecret=client_secret))
        if not isinstance(app, m.ProtoOAApplicationAuthRes):
            receipt["Status"] = "APPLICATION_AUTH_NOT_CONFIRMED"
            return receipt
        receipt["ApplicationAuthenticated"] = True
        accounts = request(m.ProtoOAGetAccountListByAccessTokenReq(accessToken=token))
        if not isinstance(accounts, m.ProtoOAGetAccountListByAccessTokenRes):
            receipt["Status"] = "ACCESS_TOKEN_AUTH_NOT_CONFIRMED"
            return receipt
        receipt["AccessTokenAuthenticated"] = True
        rows = list(accounts.ctidTraderAccount)
        receipt["AuthorizedLiveAccounts"] = sum(a.HasField("isLive") and a.isLive for a in rows)
        receipt["AuthorizedDemoAccounts"] = sum(a.HasField("isLive") and not a.isLive for a in rows)
        receipt["EnvironmentUnspecifiedAccounts"] = sum(not a.HasField("isLive") for a in rows)
        if endpoint == "live":
            def bound(a):
                fingerprint = hashlib.sha256(f"ctrader-account:{int(a.ctidTraderAccountId)}".encode("ascii")).hexdigest()
                return hashlib.sha256(fingerprint.encode("ascii")).hexdigest() == HISTORIC_ACCOUNT_FINGERPRINT_COMMITMENT
            matches = [a for a in rows if a.HasField("isLive") and a.isLive and bound(a)]
            if len(matches) != 1:
                receipt["Status"] = "ORIGINAL_ACCOUNT_BINDING_NOT_CONFIRMED"
                return receipt
            account = matches[0].ctidTraderAccountId
            reply = request(m.ProtoOAAccountAuthReq(ctidTraderAccountId=account, accessToken=token))
            if not isinstance(reply, m.ProtoOAAccountAuthRes) or reply.ctidTraderAccountId != account:
                receipt["Status"] = "ORIGINAL_ACCOUNT_AUTH_NOT_CONFIRMED"
                return receipt
            receipt["OriginalBoundLiveAccountAuthenticated"] = True
            trader = request(m.ProtoOATraderReq(ctidTraderAccountId=account))
            receipt["PepperstoneBrokerVerified"] = isinstance(trader, m.ProtoOATraderRes) and (
                trader.ctidTraderAccountId == account and trader.trader.HasField("brokerName") and
                "pepperstone" in trader.trader.brokerName.casefold())
        receipt["Status"] = "BOUNDED_AUTHENTICATION_PROBE_COMPLETE"
    except Exception:
        receipt["Status"] = "AUTHENTICATION_OR_TRANSPORT_FAILURE_DETAILS_WITHHELD"
    return receipt


def main():
    run = os.environ["GITHUB_RUN_ID"]
    public = checked_public(Path("new-recipient-output"), run)
    client, client_secret, token = (secret(k) for k in (
        "R3_CTRADER_CLIENT_ID", "R3_CTRADER_CLIENT_SECRET", "R3_CTRADER_ACCESS_TOKEN"))
    raw = []
    receipts = []
    for endpoint in ("live", "demo"):
        t = StdlibCTraderTransport(host=endpoint + ".ctraderapi.com", port=5035)
        try:
            receipts.append(probe(t, endpoint, client, client_secret, token, raw))
        finally:
            t.close()
    protected = Path("authorized-openapi-protected")
    protected.mkdir(exist_ok=True)
    cipher = seal_new(json.dumps(raw).encode(), public, run)
    (protected / "authentication-responses.sealed").write_bytes(cipher)
    out = Path("authorized-openapi-public")
    out.mkdir(exist_ok=True)
    result = dict(Study="OWNER_EXISTING_OPENAPI_AUTHENTICATION_20261203", RunId=run,
        Revision=os.environ["GITHUB_SHA"], Results=receipts, ResponsePackets=len(raw),
        CipherSha256=hashlib.sha256(cipher).hexdigest(), RawResponsesOnlyEncrypted=True,
        OpenApiIdIsCliLoginNumber=False, OAuthIsCliPassword=False, SandboxMeaningNotAssumed=True,
        DemoAccountAuthenticated=False, RefreshTokenConsumed=False, TokenRotationPerformed=False,
        MarketDataRequests=0, Orders=0, CloudActivated=False)
    (out / "authentication-result.json").write_text(json.dumps(result, indent=2) + "\n")
    print("BOUNDED_OFFICIAL_OPENAPI_AUTHENTICATION_EVIDENCE_WRITTEN", flush=True)


if __name__ == "__main__":
    try:
        main()
    except Exception:
        print("AUTHENTICATION_EVIDENCE_FAILED_DETAILS_WITHHELD", flush=True)
        raise SystemExit(1)
