import json,unittest
from urllib.parse import urlsplit,parse_qs
from .openapi_pair_transaction import Pair,PairFailure,READY,WritebackProof,stage_intent,readback_ready
from .openapi_spotware_refresh import execute_official_staged

class Response:
    def __init__(self,status,raw):self.status=status;self.raw=raw
    def read(self,n):return self.raw[:n]
class Connection:
    def __init__(self,owner):self.owner=owner
    def set_debuglevel(self,n):
        if n!=0:raise AssertionError("debug")
    def request(self,method,target,body,headers):
        self.owner.requests.append((method,target,body,headers))
    def getresponse(self):
        if self.owner.lost:raise TimeoutError("dummy-private")
        return Response(self.owner.status,self.owner.raw)
    def close(self):self.owner.closed+=1

class TestOfficialAdapter(unittest.TestCase):
    def setUp(self):
        self.proof=WritebackProof("mxm-r3-pepperstone-v1",True,True,True,True)
        self.old=Pair("old",READY,"dummy-old-access","dummy-old-refresh")
        self.storage=[];self.claims=set();self.requests=[];self.closed=0;self.lost=False;self.status=200
        self.data=dict(accessToken="dummy-new-access",refreshToken="dummy-new-refresh",tokenType="bearer",expiresIn=2628000,errorCode=None,description=None)
        self.raw=json.dumps(self.data).encode()
        self.intent=stage_intent(self.old,"next",self.proof,self.storage.append)
    def factory(self,host,port,timeout,context):
        self.assertEqual((host,port,timeout),("openapi.ctrader.com",443,20))
        self.assertTrue(context.check_hostname)
        return Connection(self)
    def claim(self,k):
        if k in self.claims:return False
        self.claims.add(k);return True
    def execute(self,writer=None,proof=None):
        return execute_official_staged(self.intent,"next",proof or self.proof,self.claim,writer or self.storage.append,
            "dummy+id","dummy&secret",connection_factory=self.factory)
    def test_exact_request_and_same_value_retry(self):
        writes=[]
        def writer(v):
            writes.append(v)
            if len(writes)==1:raise TimeoutError("dummy-private")
            self.storage.append(v)
        r=self.execute(writer)
        self.assertEqual(len(self.requests),1);self.assertEqual(writes[0],writes[1])
        self.assertEqual(r["SameValueWriteAttempts"],2)
        method,target,body,headers=self.requests[0]
        self.assertEqual(method,"POST");self.assertEqual(urlsplit(target).path,"/apps/token")
        self.assertEqual(parse_qs(urlsplit(target).query),{"grant_type":["refresh_token"],"client_id":["dummy+id"],"client_secret":["dummy&secret"],"refresh_token":["dummy-old-refresh"]})
        self.assertEqual(body,b"");self.assertEqual(readback_ready(self.storage[-1],"next").refresh,"dummy-new-refresh")
        self.assertEqual(self.closed,1)
    def test_no_retry_after_transport_loss(self):
        self.lost=True
        with self.assertRaises(PairFailure):self.execute()
        self.lost=False
        with self.assertRaises(PairFailure):self.execute()
        self.assertEqual(len(self.requests),1);self.assertEqual(len(self.storage),1)
    def test_no_redirect_or_error_response_retry(self):
        self.status=302
        with self.assertRaises(PairFailure):self.execute()
        self.assertEqual(len(self.requests),1);self.assertEqual(len(self.storage),1)
    def test_reject_invalid_success(self):
        self.data["refreshToken"]="dummy-old-refresh";self.raw=json.dumps(self.data).encode()
        with self.assertRaises(PairFailure):self.execute()
        self.assertEqual(len(self.requests),1);self.assertEqual(len(self.storage),1)
    def test_missing_proof_prevents_claim_and_request(self):
        with self.assertRaises(PairFailure):self.execute(proof=WritebackProof("mxm-r3-pepperstone-v1",True,False,True,True))
        self.assertEqual(self.claims,set());self.assertEqual(self.requests,[])
    def test_unacknowledged_storage_retains_same_pair_only(self):
        attempts=[]
        def fail(v):attempts.append(v);raise TimeoutError("dummy-private")
        with self.assertRaisesRegex(PairFailure,"PAIR_WRITE_UNCONFIRMED_NO_PROVIDER_RETRY"):self.execute(fail)
        self.assertEqual(len(attempts),3);self.assertEqual(len(set(attempts)),1)
        self.assertEqual(len(self.requests),1)
        with self.assertRaises(PairFailure):self.execute()
        self.assertEqual(len(self.requests),1)
if __name__=="__main__":unittest.main()
