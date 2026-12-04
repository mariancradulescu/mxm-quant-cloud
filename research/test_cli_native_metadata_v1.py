import unittest
from .cli_native_metadata_v1 import FIXTURES,decode,compile_parameters,check
class NativeMetadata(unittest.TestCase):
    def setUp(self):
        self.sdk=(FIXTURES/"sdk-metadata.json").read_bytes();self.cli=(FIXTURES/"cli-metadata.txt").read_bytes()
        self.params=decode(self.sdk,self.cli)
    def test_native_integer_enum_frame_and_sdk_step(self):
        self.assertEqual(self.params["Lookback"]["Type"],"Int32");self.assertEqual(self.params["Lookback"]["Step"],3)
        self.assertEqual(self.params["Mode"]["EnumValues"]["CrossMarket"],2)
        self.assertEqual(self.params["ContextFrame"]["NativeDefaultObject"],{"Type":0,"Size":5})
        self.assertEqual(self.params["ContextFrame"]["DefaultValue"],"m5")
    def test_native_numeric_discrete_request(self):
        p,n=compile_parameters(self.params,{"Lookback":{"Values":[3,6]},"RiskFraction":{"Values":[.01,.02,.03]},
            "Mode":{"Values":[0,1,2]}},{"Enabled":False})
        self.assertEqual(n,18);self.assertEqual(len(p["parameters"]),6)
        self.assertEqual(next(x for x in p["parameters"] if x["Name"]=="ContextFrame")["Value"],"m5")
    def test_reject_undeclared_enum(self):
        with self.assertRaises(ValueError):check(self.params["Mode"],3)
    def test_reject_native_integer_outside_bounds(self):
        with self.assertRaises(ValueError):check(self.params["Lookback"],97)
    def test_do_not_guess_unobserved_frame_encoding(self):
        with self.assertRaises(ValueError):check(self.params["ContextFrame"],"h1")
    def test_original_bytes_are_bound(self):
        with self.assertRaises(ValueError):decode(self.sdk,self.cli+b" ")
if __name__=="__main__":unittest.main()
