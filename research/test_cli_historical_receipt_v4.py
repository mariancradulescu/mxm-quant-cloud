import copy,hashlib,json,unittest
from decimal import Decimal
from .cli_historical_receipt_v4 import validate,typed_key,domain,metadata
from .cli_historical_contract_v2 import compile_plan
from .cli_historical_receipt_v3 import expected_context
from .test_cli_historical_contract_v2 import HistoricalContractChecks

class MultipassChecks(unittest.TestCase):
    def setUp(self):
        self.plan=HistoricalContractChecks().plan("GRID_NATIVE_CRITERIA")
        self.plan["Criteria"]={"NetProfit":"max"}
        self.raw=json.dumps({"Type":"cBot","AccessRights":"None","Parameters":[
            {"PropertyName":"Count","Type":"Int32","MinValue":1,"MaxValue":2},
            {"PropertyName":"Threshold","Type":"Double","MinValue":0,"MaxValue":1},
            {"PropertyName":"Mode","Type":"String"},{"PropertyName":"Enabled","Type":"Boolean"}]}).encode()
        self.sha=hashlib.sha256(self.raw).hexdigest()
        self.domains={"Count":{"From":1,"Through":2,"Step":1},"Threshold":{"Values":[.25]},
            "Mode":{"Values":["A","B"]},"Enabled":{"Values":[False]}}
        # Synthetic normalized fixtures; these are not Spotware executions.
        self.artifacts={};passes=[]
        for frame in self.plan["Timeframes"]:
            for count in (1,2):
                for mode in ("A","B"):
                    ident=str(len(passes));raw=("SYNTHETIC_REPORT_"+ident).encode()
                    digest=hashlib.sha256(raw).hexdigest();self.artifacts[digest]=raw
                    passes.append(dict(PassId=ident,Timeframe=frame,Parameters=dict(Count=count,Threshold=.25,Mode=mode,Enabled=False),
                        NativeTrades=0,ReportSha256=digest,CbotsetSha256=digest))
        self.r=dict(Schema="MXM_NORMALIZED_MULTIPASS_V4",PlanSha256=compile_plan(self.plan)["PlanSha256"],
            MetadataSha256=self.sha,InputHashes=self.plan["InputsSha256"],EffectiveContext=expected_context(self.plan),
            Passes=passes,Complete=True)
    def check(self):return validate(self.plan,self.raw,self.sha,self.domains,self.r,self.artifacts)
    def test_numeric_discrete_frames_and_empty_passes(self):
        r=self.check();self.assertEqual((r["ValidatedPasses"],r["ZeroTradePassesPreserved"]),(8,8))
        self.assertFalse(r["AuthenticExecutionCertified"]);self.assertFalse(r["RealExecutionAuthorized"])
    def test_missing_duplicate_pass_and_parameter(self):
        for mutation in ("missing","duplicate","parameter","frame","type","bounds","context","bytes"):
            saved=copy.deepcopy(self.r);art=copy.deepcopy(self.artifacts)
            if mutation=="missing":self.r["Passes"].pop()
            if mutation=="duplicate":self.r["Passes"][-1]=copy.deepcopy(self.r["Passes"][0])
            if mutation=="parameter":del self.r["Passes"][0]["Parameters"]["Count"]
            if mutation=="frame":self.r["Passes"][0]["Timeframe"]="h4"
            if mutation=="type":self.r["Passes"][0]["Parameters"]["Count"]=True
            if mutation=="bounds":self.r["Passes"][0]["Parameters"]["Threshold"]=2
            if mutation=="context":self.r["EffectiveContext"]["Currency"]="USD"
            if mutation=="bytes":self.artifacts[next(iter(self.artifacts))]=b"changed"
            with self.subTest(mutation=mutation),self.assertRaises(ValueError):self.check()
            self.r=saved;self.artifacts=art
    def test_decimal_alignment_nan_and_unknown_enum_fail_closed(self):
        p={"Type":"Double","MinValue":0,"MaxValue":1}
        self.assertEqual(len(domain(p,{"From":0,"Through":1,"Step":.1})),11)
        for value in (float("nan"),float("inf"),True,"0.5"):
            with self.assertRaises(ValueError):typed_key(p,value)
        with self.assertRaises(ValueError):domain(p,{"From":0,"Through":1,"Step":.3})
        with self.assertRaises(ValueError):typed_key({"Type":"UnobservedEnum"},"A")
    def test_genetic_repetitions_preserved_but_ids_unique(self):
        self.plan["Operation"]="GENETIC_NATIVE_CRITERIA"
        self.r["PlanSha256"]=compile_plan(self.plan)["PlanSha256"]
        self.r["Passes"][-1]["Parameters"]=copy.deepcopy(self.r["Passes"][0]["Parameters"])
        self.r["Passes"][-1]["Timeframe"]=self.r["Passes"][0]["Timeframe"]
        self.assertEqual(self.check()["RepeatedGeneticConfigurations"],1)
    def test_native_floating_range_and_effective_precision(self):
        for kind,big,small in (("Double",Decimal("1e1000"),Decimal("1e-1000")),
            ("Single",Decimal("1e40"),Decimal("1e-50"))):
            for value in (big,small):
                with self.subTest(kind=kind,value=value),self.assertRaises(ValueError):
                    typed_key({"Type":kind},value)
        self.assertEqual(typed_key({"Type":"Double"},Decimal("0.100000000000000000001")),
            typed_key({"Type":"Double"},Decimal("0.1")))
        with self.assertRaises(ValueError):typed_key({"Type":"Decimal"},Decimal("1e-29"))
        with self.assertRaises(ValueError):typed_key({"Type":"Decimal"},Decimal("1e29"))
        typed_key({"Type":"Decimal"},Decimal("79228162514264337593543950335"))
        with self.assertRaises(ValueError):typed_key({"Type":"Decimal"},Decimal("7922816251426433759354395033.6"))
    def test_metadata_hash_and_unknown_parameter(self):
        self.sha="0"*64
        with self.assertRaises(ValueError):self.check()

if __name__=="__main__":unittest.main()
