from datetime import datetime, timezone
import copy
import unittest
from . import cli_historical_contract_v2 as cli


class HistoricalContractChecks(unittest.TestCase):
    def plan(self, op="GRID_COMMON_BOOK"):
        optimize = op.startswith(("GRID_", "GENETIC_"))
        return dict(Schema="MXM_CLI_HISTORICAL_PLAN_V2", Operation=op, SourceRevision="a"*40,
            InputsSha256={"Mxm.Cloud.algo":"b"*64,
                "optimization.json" if optimize else "backtest.cbotset":"c"*64},
            Symbol="EURUSD", FromUtc="2026-10-01T00:00:00Z", ToUtc="2026-10-15T00:00:00Z",
            Timeframes=["m5", "h1"] if optimize else ["m5"], Cores=2 if optimize else None,
            DataMode="m1", Cost=dict(CommissionMode="AUTO", CommissionAmount=None,
                CommissionType=None, SpreadPips=None), Criteria=None, MonteCarlo=None)

    def compile(self, plan):
        return cli.compile_plan(plan, now=datetime(2026,12,4,tzinfo=timezone.utc))

    def test_explicit_auth_templates_not_executable_and_prior_v7_not_repeated(self):
        plan = self.plan()
        result = self.compile(plan)
        args = result["CommandTemplate"]
        self.assertIn("--ctid=<PRIVATE_CTID>", args)
        self.assertIn("--account=<APPROVED_NATIVE_LOGIN>", args)
        self.assertIn("--pwd-file=/auth/ctid.pwd", args)
        self.assertNotIn("--environment-variables", args)
        self.assertNotIn("--full-access", args)
        self.assertNotIn("--skip-empty-passes", args)
        self.assertIn("--fitness", args)
        self.assertEqual(result["AuthenticationTemplateReference"][0:2], ["accounts", "-q"])
        self.assertFalse(result["AuthenticationMountsAlgo"])
        self.assertEqual(result["PriorAuthEvidence"]["Run"], 47316529023)
        self.assertFalse(result["ExecutionAuthorized"])
        self.assertFalse(result["CBotCredentialIsolationCertified"])
        self.assertFalse(result["RealCredentialsRead"])
        self.assertEqual(result, self.compile(copy.deepcopy(plan)))

    def test_one_operation_and_native_criteria_separate(self):
        plan = self.plan("GENETIC_NATIVE_CRITERIA")
        plan["Criteria"] = {"NetProfit":"max", "MaxEquityDrawdownPercentages":"min"}
        args = self.compile(plan)["CommandTemplate"]
        self.assertIn("--method=genetic", args)
        self.assertIn("--criteria=MaxEquityDrawdownPercentages:min,NetProfit:max", args)
        self.assertNotIn("--fitness", args)
        self.assertFalse(any(x.startswith("--period=") for x in args))
        plan["Operation"]="GENETIC_COMMON_BOOK"
        with self.assertRaises(ValueError): self.compile(plan)

    def test_modes_and_explicit_costs(self):
        for mode in sorted(cli.MODES):
            plan = self.plan("BACKTEST")
            plan["DataMode"] = mode
            if mode.endswith("-csv"): plan["InputsSha256"]["authentic-data.csv"]="d"*64
            plan["Cost"] = dict(CommissionMode="FIXED",CommissionAmount="1.25",
                CommissionType="UsdPerOneLot",SpreadPips="1.1")
            if mode in ("ticks","tick-csv"):
                with self.assertRaisesRegex(ValueError,"CLI_V2_TICK_DATA_PROVIDES_SPREAD"): self.compile(plan)
                plan["Cost"]["SpreadPips"]=None
            args = self.compile(plan)["CommandTemplate"]
            self.assertIn("--period=m5", args)
            self.assertIn("--commission=1.25", args)
            self.assertEqual("--spread=1.1" in args,mode not in ("ticks","tick-csv"))
            self.assertEqual("--data-file=/input/authentic-data.csv" in args, mode.endswith("-csv"))
            self.assertFalse(any(x.startswith("--timeframe=") for x in args))

    def test_native_monte_carlo_explicit_reproducibility(self):
        plan = self.plan("BACKTEST_NATIVE_MC")
        plan["MonteCarlo"] = dict(Method="block",Iterations=1000,Seed=0,BlockSize=5)
        result = self.compile(plan)
        self.assertIn("--mc-seed=0", result["CommandTemplate"])
        self.assertIn("--mc-method=block", result["CommandTemplate"])
        self.assertFalse(result["NativeMonteCarloRepresentsCommonBook"])
        plan["MonteCarlo"]["Iterations"]=99
        with self.assertRaises(ValueError): self.compile(plan)

    def test_injection_and_invalid_input_refused(self):
        for field,value in (("Operation","run"),("Symbol","EURUSD --full-access"),
            ("SourceRevision","main"),("Timeframes",["m5","m5"]),("Cores",True),
            ("ToUtc","2027-01-01T00:00:00Z"),("DataMode","tick-csv")):
            plan=self.plan();plan[field]=value
            with self.subTest(field=field),self.assertRaises(ValueError): self.compile(plan)
        plan=self.plan();plan["Credentials"]={"Password":"dummy"}
        with self.assertRaises(ValueError): self.compile(plan)
        plan=self.plan();plan["InputsSha256"]["../outside"]="d"*64
        with self.assertRaises(ValueError): self.compile(plan)
        plan=self.plan();plan["Criteria"]={"NetProfit":"max"}
        with self.assertRaises(ValueError): self.compile(plan)


if __name__ == "__main__":
    unittest.main()
