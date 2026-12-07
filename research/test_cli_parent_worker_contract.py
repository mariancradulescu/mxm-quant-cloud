import unittest
from .cli_parent_worker_contract import permitted
class ParentAuthorityBoundary(unittest.TestCase):
    def test_only_compilation_metadata_and_capability_inventory(self):
        for command in ("build","metadata","--commands","--help"):self.assertTrue(permitted([command]))
        for command in ("run","backtest","optimize","accounts","symbols","login","authenticate"):self.assertFalse(permitted([command]))
        self.assertFalse(permitted([]))
if __name__=="__main__":unittest.main()
