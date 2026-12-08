import unittest
from .openapi_pair_transaction import Pair,PairFailure,READY,IN_FLIGHT
from .owner_openapi_pair_access import install_pair_access,PAIR_NAME,REQUIRED_JOBS,ROTATION_WORKFLOW
class PairAccessTests(unittest.TestCase):
    def setUp(self):
        self.env={PAIR_NAME:Pair("g-123",READY,"dummy-access","dummy-refresh").encode(),"GH_TOKEN":"dummy-github"}
        self.run=dict(id=123,path=ROTATION_WORKFLOW,event="push",head_branch="main",head_repository={"full_name":"mariancradulescu/mxm-quant-cloud"},actor={"id":322088485},run_attempt=1,status="completed",conclusion="success",head_sha="a"*40)
        self.jobs=[dict(name=j,status="completed",conclusion="success",run_id=123,head_sha="a"*40) for j in REQUIRED_JOBS]
        self.calls=0
    def api(self,path,token):
        self.calls+=1
        self.assertEqual(token,"dummy-github")
        if "/jobs?" in path:return {"jobs":self.jobs,"total_count":len(self.jobs)}
        return self.run
    def test_exact_ready_no_refresh_or_writer(self):
        install_pair_access(self.env,"g-123",self.api)
        self.assertEqual(self.env,{"R3_CTRADER_ACCESS_TOKEN":"dummy-access"})
    def test_missing_or_inflight_never_falls_back(self):
        self.env[PAIR_NAME]=Pair("g-123",IN_FLIGHT,"dummy-access","dummy-refresh","g-124").encode()
        with self.assertRaises(PairFailure):install_pair_access(self.env,"g-123",self.api)
        self.assertEqual(self.calls,0)
    def test_legacy_or_writer_input_rejected(self):
        for k in ("R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_GITHUB_OAUTH_WRITER_PRIVATE_KEY"):
            with self.assertRaises(PairFailure):install_pair_access(dict(self.env,**{k:"dummy"}),"g-123",self.api)
        self.assertEqual(self.calls,0)
    def test_missing_successful_readback_blocks(self):
        self.jobs=[j for j in self.jobs if j["name"]!="readback"]
        with self.assertRaises(PairFailure):install_pair_access(self.env,"g-123",self.api)
    def test_wrong_run_or_generation_blocks(self):
        with self.assertRaises(PairFailure):install_pair_access(self.env,"g-124",self.api)
        self.run["run_attempt"]=2
        with self.assertRaises(PairFailure):install_pair_access(self.env,"g-123",self.api)
    def test_failed_or_unfinished_rotation_blocks(self):
        self.run["conclusion"]="failure"
        with self.assertRaises(PairFailure):install_pair_access(self.env,"g-123",self.api)
if __name__=="__main__":unittest.main()
