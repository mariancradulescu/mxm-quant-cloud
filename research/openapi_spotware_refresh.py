"""Official Spotware HTTP refresh adapter, gated by the staged pair transaction.

Reference: https://help.ctrader.com/open-api/account-authentication/#refresh-the-access-token
The refresh example explicitly uses POST /apps/token with query parameters.
No command line, workflow dispatch, environment credential reader or collector
wiring here. Only synthetic tests may execute until the durable writer proof,
claim mechanism and protected runtime integration have been demonstrated.
"""
import http.client,json,ssl
from urllib.parse import urlencode
from .openapi_pair_transaction import PairFailure,execute_staged,need

HOST="openapi.ctrader.com"
PATH="/apps/token"
MAX_RESPONSE=65536

def _token(x):
    return isinstance(x,str) and 0<len(x)<=16384 and x==x.strip() and all(32<ord(c)<127 for c in x)

def _unique(items):
    result={}
    for k,v in items:
        need(k not in result,"SPOTWARE_RESPONSE_DUPLICATE_KEY")
        result[k]=v
    return result

def _refresh_http_once(client_id,client_secret,refresh_token,connection_factory=http.client.HTTPSConnection):
    """Single documented POST. No redirects, retries, proxies or raw logging."""
    need(all(_token(v) for v in (client_id,client_secret,refresh_token)),"SPOTWARE_INPUT_INVALID")
    query=urlencode(dict(grant_type="refresh_token",refresh_token=refresh_token,
                         client_id=client_id,client_secret=client_secret))
    conn=None
    try:
        conn=connection_factory(HOST,443,timeout=20,context=ssl.create_default_context())
        conn.set_debuglevel(0)
        conn.request("POST",PATH+"?"+query,body=b"",headers={
            "Accept":"application/json","Content-Type":"application/json","Cache-Control":"no-store"})
        response=conn.getresponse()
        need(response.status==200,"SPOTWARE_HTTP_OUTCOME_UNRESOLVED")
        raw=response.read(MAX_RESPONSE+1)
        need(0<len(raw)<=MAX_RESPONSE,"SPOTWARE_RESPONSE_SIZE")
        data=json.loads(raw,object_pairs_hook=_unique)
        need(isinstance(data,dict) and set(("accessToken","refreshToken","tokenType","expiresIn","errorCode","description"))<=set(data),"SPOTWARE_RESPONSE_SCHEMA")
        need(data["errorCode"] is None and data["description"] is None,"SPOTWARE_PROVIDER_ERROR")
        need(data["tokenType"]=="bearer" and type(data["expiresIn"]) is int and data["expiresIn"]>0,"SPOTWARE_TOKEN_TYPE_OR_EXPIRY")
        a,r=data["accessToken"],data["refreshToken"]
        need(_token(a) and _token(r) and a!=r and r!=refresh_token,"SPOTWARE_NEW_PAIR_INVALID")
        return a,r
    except Exception:
        # A response body, request target or exception may contain credentials.
        # Treat every uncertain outcome as irreversible: never try again.
        raise PairFailure("SPOTWARE_REFRESH_OUTCOME_UNRESOLVED_NO_RETRY") from None
    finally:
        if conn is not None:
            try:conn.close()
            except Exception:pass

def execute_official_staged(stored_intent,expected_generation,proof,claim_once,write_pair,client_id,client_secret,*,connection_factory=http.client.HTTPSConnection):
    """The actual caller must prove its claim and idempotent fixed-secret writer.
    No production caller is registered by this module. The same-value write
    retries are bounded; HTTP refresh itself is never retried.
    """
    proof.require()
    need(_token(client_id) and _token(client_secret),"SPOTWARE_CLIENT_INPUT_INVALID")
    return execute_staged(stored_intent,expected_generation,proof,claim_once,
        lambda old:_refresh_http_once(client_id,client_secret,old,connection_factory),
        write_pair,same_value_write_attempts=3)
