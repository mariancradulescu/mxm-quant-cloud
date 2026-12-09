import unittest
from .owner_openapi_operational_custody import claim_once,read_claim,claim_ref
from .owner_openapi_pair_preflight import SafeError
from .openapi_pair_transaction import PairFailure
from .owner_oauth_claim_protection import RULESET_PATH
from .test_owner_oauth_claim_protection import protected_ruleset
class TestClaim(unittest.TestCase):
    def setUp(self):
        self.rows={};self.posts=0;self.sha="a"*40;self.g="synthetic-1-old";self.lost=False
    def api(self,path,token,method="GET",body=None):
        if path==RULESET_PATH:return protected_ruleset()
        if method=="POST":
            self.posts+=1
            r=body["ref"]
            if r in self.rows:raise SafeError("GITHUB_API_HTTP_422")
            row=dict(ref=r,object=dict(type="commit",sha=body["sha"]));self.rows[r]=row
            if self.lost:raise SafeError("GITHUB_API_TRANSPORT_OR_FORMAT")
            return row
        key="refs/"+path.split("/git/ref/")[1]
        if key not in self.rows:raise SafeError("GITHUB_API_HTTP_404")
        return self.rows[key]
    def test_create_once(self):
        self.assertTrue(claim_once(self.g,self.sha,"dummy",self.api))
        self.assertTrue(read_claim(self.g,self.sha,"dummy",self.api))
        self.assertFalse(claim_once(self.g,self.sha,"dummy",self.api));self.assertEqual(self.posts,1)
    def test_lost_ack_never_reclaimed(self):
        self.lost=True
        with self.assertRaises(SafeError):claim_once(self.g,self.sha,"dummy",self.api)
        self.assertFalse(claim_once(self.g,self.sha,"dummy",self.api));self.assertEqual(self.posts,1)
    def test_different_revision_never_reclaimed(self):
        claim_once(self.g,self.sha,"dummy",self.api)
        with self.assertRaises(PairFailure):claim_once(self.g,"b"*40,"dummy",self.api)
        self.assertEqual(self.posts,1)
    def test_bad_generation(self):
        with self.assertRaises(PairFailure):claim_ref("../main")
if __name__=="__main__":unittest.main()
