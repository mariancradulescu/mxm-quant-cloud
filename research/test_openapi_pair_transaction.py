import unittest
from .openapi_pair_transaction import Pair,PairFailure,WritebackProof,READY,IN_FLIGHT,stage_intent,execute_staged,readback_ready
class TestPair(unittest.TestCase):
    def setUp(self):
        self.old=Pair("bootstrap",READY,"dummy-access","dummy-refresh")
        self.proof=WritebackProof("mxm-r3-pepperstone-v1",True,True,True,True)
        self.storage=[];self.claims=set();self.requests=[]
    def save(self,value):self.storage.append(value)
    def claim(self,key):
        if key in self.claims:return False
        self.claims.add(key);return True
    def provider(self,token):
        self.requests.append(token);return "dummy-access-new","dummy-refresh-new"
    def staged(self):
        stage_intent(self.old,"g1",self.proof,self.save)
        return Pair.decode(self.storage[-1])
    def test_exact_lifecycle(self):
        p=self.staged()
        self.assertEqual(p.state,IN_FLIGHT)
        self.assertFalse(self.requests)
        with self.assertRaises(PairFailure):p.require_ready()
        receipt=execute_staged(p,"g1",self.proof,self.claim,self.provider,self.save)
        self.assertEqual(len(self.requests),1)
        self.assertTrue(receipt["IndependentReadbackRequired"])
        ready=readback_ready(self.storage[-1],"g1")
        self.assertEqual(ready.refresh,"dummy-refresh-new")
        self.assertNotIn("dummy-refresh",repr(ready))
        with self.assertRaises(PairFailure):execute_staged(p,"g1",self.proof,self.claim,self.provider,self.save)
        self.assertEqual(len(self.requests),1)
    def test_proof_missing(self):
        no=WritebackProof("mxm-r3-pepperstone-v1",True,False,True,True)
        with self.assertRaises(PairFailure):stage_intent(self.old,"g1",no,self.save)
        self.assertEqual(self.storage,[])
    def test_write_intent_failed(self):
        def fail(_):raise OSError("private")
        with self.assertRaisesRegex(PairFailure,"INTENT_WRITE_UNCONFIRMED_NO_REFRESH"):stage_intent(self.old,"g1",self.proof,fail)
        self.assertEqual(self.requests,[])
    def test_lost_provider_response(self):
        p=self.staged()
        def lost(token):self.requests.append(token);raise TimeoutError("private")
        with self.assertRaisesRegex(PairFailure,"PROVIDER_OUTCOME_UNRESOLVED_NO_RETRY"):execute_staged(p,"g1",self.proof,self.claim,lost,self.save)
        self.assertEqual(Pair.decode(self.storage[-1]).state,IN_FLIGHT)
        with self.assertRaises(PairFailure):execute_staged(p,"g1",self.proof,self.claim,self.provider,self.save)
        self.assertEqual(len(self.requests),1)
    def test_write_after_provider_failed(self):
        p=self.staged()
        def fail(_):raise OSError("private")
        with self.assertRaisesRegex(PairFailure,"PAIR_WRITE_UNCONFIRMED_NO_PROVIDER_RETRY"):execute_staged(p,"g1",self.proof,self.claim,self.provider,fail)
        self.assertEqual(Pair.decode(self.storage[-1]).state,IN_FLIGHT)
        self.assertEqual(len(self.requests),1)
    def test_no_stale_readback(self):
        with self.assertRaises(PairFailure):readback_ready(self.old.encode(),"g1")
        with self.assertRaises(PairFailure):Pair.decode('{"schema":"x","schema":"y"}')
if __name__=="__main__":unittest.main()
