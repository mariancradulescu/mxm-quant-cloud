import copy,hashlib,unittest
from pathlib import Path
from .cli_historical_receipt_v3 import check_receipt,exact_json,expected_context
from .cli_historical_contract_v2 import compile_plan
from .test_cli_historical_contract_v2 import HistoricalContractChecks

class ReceiptChecks(unittest.TestCase):
    def setUp(self):
        self.raw=Path("docs/opportunity-reward-distribution-20261203/actual-product-cli-metadata.json").read_bytes()
        self.sha=hashlib.sha256(self.raw).hexdigest()
        self.a={p["PropertyName"]:p.get("DefaultValue","") for p in exact_json(self.raw)["Parameters"]}
        self.plan=HistoricalContractChecks().plan("BACKTEST")
        self.r={"Schema":"MXM_NORMALIZED_HISTORICAL_RECEIPT_V1","Route":"BATCH","PlanSha256":compile_plan(self.plan)["PlanSha256"],"MetadataSha256":self.sha,"InputHashes":self.plan["InputsSha256"],"EffectiveContext":expected_context(self.plan),"Passes":[{"Timeframe":"m5","Parameters":copy.deepcopy(self.a),"NativeTrades":0}]}
    def check(self):return check_receipt(self.plan,self.raw,self.sha,self.a,self.r)
    def test_exact_zero_native_trades_not_discarded(self):
        v=self.check();self.assertEqual(v["NativeTrades"],0);self.assertFalse(v["RealExecutionAuthorized"])
    def test_period_currency_mode_costs_and_route(self):
        for k,v in (("FromUtc","2026-10-08T00:00:00Z"),("Currency","USD"),("StartingBalance","301"),("DataMode","open"),("Cost",{}),("Timeframes",["h1"])):
            saved=copy.deepcopy(self.r)
            self.r["EffectiveContext"][k]=v
            with self.subTest(k=k),self.assertRaises(ValueError):self.check()
            self.r=saved
        self.r["Route"]="INTERACTIVE"
        with self.assertRaises(ValueError):self.check()
    def test_unknown_missing_and_changed_parameters(self):
        self.r["Passes"][0]["Parameters"]["EnableExploratoryReplay"]=False
        with self.assertRaises(ValueError):self.check()
        self.r["Passes"][0]["Parameters"]=copy.deepcopy(self.a)
        self.a["Unknown"]=True
        with self.assertRaises(ValueError):self.check()
        del self.a["Unknown"];del self.a["EnableExploratoryReplay"]
        with self.assertRaises(ValueError):self.check()
    def test_metadata_hash(self):
        self.sha="0"*64
        with self.assertRaises(ValueError):self.check()

if __name__=="__main__":unittest.main()
