import hashlib,json,unittest
from .cli_optimizer_adapter_v5 import compile_parameters,command
class OptimizerAdapter(unittest.TestCase):
    def setUp(self):
        self.raw=json.dumps({"Type":"cBot","AccessRights":"None","Parameters":[
            {"PropertyName":"Count","Type":"Int32","DefaultValue":5,"MinValue":1,"MaxValue":100},
            {"PropertyName":"Risk","Type":"Double","DefaultValue":.5,"MinValue":.1,"MaxValue":2},
            {"PropertyName":"Enabled","Type":"Boolean","DefaultValue":False},
            {"PropertyName":"Symbol","Type":"String","DefaultValue":"EURUSD"}]}).encode()
        self.digest=hashlib.sha256(self.raw).hexdigest()
    def test_numeric_discrete_pinned_default_closure(self):
        p,n=compile_parameters(self.raw,self.digest,{"Count":{"From":2,"Through":6,"Step":2},
            "Symbol":{"Values":["EURUSD","GBPUSD"]}},{"Enabled":True})
        self.assertEqual(n,6);self.assertEqual(len(p["parameters"]),4)
        self.assertEqual(p["parameters"][0],{"Name":"Count","Optimize":True,"Min":"2","Max":"6","Step":"2"})
        self.assertEqual(p["parameters"][2]["Value"],"true")
        self.assertEqual(p["parameters"][1]["Value"],"0.5")
    def test_explicit_pin_for_omitted_default(self):
        raw=json.loads(self.raw);del raw["Parameters"][-1]["DefaultValue"]
        raw=json.dumps(raw).encode();digest=hashlib.sha256(raw).hexdigest()
        p,n=compile_parameters(raw,digest,{"Count":{"Values":[1,2]}},{"Symbol":""})
        self.assertEqual(n,2);self.assertEqual(p["parameters"][-1],{"Name":"Symbol","Optimize":False,"Value":""})
        with self.assertRaisesRegex(ValueError,"V5_EXPLICIT_PIN_REQUIRED_FOR_OMITTED_DEFAULT"):
            compile_parameters(raw,digest,{"Count":{"Values":[1,2]}},{})
    def test_unknown_property_rejected_instead_of_vendor_skip(self):
        with self.assertRaises(ValueError):compile_parameters(self.raw,self.digest,{"Typo":{"Values":[1]}},{})
    def test_outside_native_metadata_rejected(self):
        with self.assertRaises(ValueError):compile_parameters(self.raw,self.digest,{"Count":{"Values":[101]}},{})
    def test_grid_and_multiobjective(self):
        c=command("candidate.algo","parameters.json",["m5","m15"],{"m5":5,"m15":15},"grid",
            [("NetProfit","max"),("MaxEquityDrawdownPercentages","min")],data_mode="open",cores=2)
        self.assertIn("--timeframe=m5,m15",c["Arguments"]);self.assertFalse(c["MayExecute"])
        self.assertNotIn("--period",c["Arguments"]);self.assertFalse(c["Net10OnThisCliEditionCertified"])
    def test_genetic_fitness(self):
        c=command("candidate.algo","parameters.json",["h1"],{"h1":60},"genetic",fitness=True)
        self.assertIn("--fitness",c["Arguments"])
    def test_mutually_exclusive(self):
        with self.assertRaises(ValueError):command("a.algo","p.json",["h1"],{"h1":60},"grid",[("NetProfit","max")],True)
    def test_data_timeframe_compatibility(self):
        with self.assertRaises(ValueError):command("a.algo","p.json",["m5","m7"],{"m5":5,"m7":7},"grid",[("NetProfit","max")],data_mode="open")
    def test_unknown_period(self):
        with self.assertRaises(ValueError):command("a.algo","p.json",["renko7"],{"m5":5},"grid",[("NetProfit","max")])
if __name__=="__main__":unittest.main()
