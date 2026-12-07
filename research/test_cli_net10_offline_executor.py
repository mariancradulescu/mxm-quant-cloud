import unittest
from . import cli_net10_offline_executor as c
class OfflineNet10ExecutorChecks(unittest.TestCase):
    def test_denies_runtime_and_account_commands(self):
        for command in ("run","backtest","optimize","account","accounts","positions","orders","deal","authenticate","auth","shell","-q"):
            self.assertFalse(c.allowed([command]),command)
        self.assertFalse(c.allowed([]))
    def test_scope_and_controls_fail_closed(self):
        self.assertTrue(c.criteria({}))
        names=c.criteria({})
        complete={k:True for k in names}
        self.assertEqual(c.criteria(complete),[])
        for key in names:
            r=complete.copy();r[key]=False
            self.assertIn(key,c.criteria(r))
    def test_confined_executor_does_not_mount_parent(self):
        args=c.flags("/fixture/public",1001)
        self.assertIn("none",args)
        self.assertIn("--read-only",args)
        self.assertIn("--cap-drop=ALL",args)
        self.assertIn("--security-opt=no-new-privileges",args)
        self.assertNotIn("MXM_PARENT_SYNTHETIC_SECRET"," ".join(args))
        self.assertNotIn("/fixture/parent-private"," ".join(args))
        with self.assertRaises(ValueError):c.flags("/fixture/public",1001,"arbitrary")
if __name__=="__main__":unittest.main()
