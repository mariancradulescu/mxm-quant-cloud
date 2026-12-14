"""Absolute static dependency oracles; no imports of discovered sources or remote execution."""
import json
import tempfile
import unittest
from unittest.mock import patch
from . import common_source_assurance as source
from pathlib import Path
from .common_source_assurance import impacted_modules

class StaticContractClosure(unittest.TestCase):
    def tree(self, root, files):
        research=root/"research"
        research.mkdir()
        for name,source in files.items():
            (research/(name+".py")).write_text(source,encoding="utf-8")
    def test_indirect_tests_are_discovered_without_importing_executors(self):
        with tempfile.TemporaryDirectory() as work:
            root=Path(work)
            self.tree(root,dict(shared="raise RuntimeError('MUST_NOT_EXECUTE')\n",
                consumer="from . import shared\n",bridge="import research.consumer\n",
                test_direct="from .shared import api\n",test_indirect="from . import bridge\n",
                unrelated="import json\n",test_unrelated="from . import unrelated\n"))
            result=impacted_modules(root,["research.shared"])
            self.assertEqual(result["Modules"],["research.bridge","research.consumer","research.shared",
                "research.test_direct","research.test_indirect"])
            self.assertEqual(result["Tests"],["research.test_direct","research.test_indirect"])
            self.assertEqual(result["DirectTests"],["research.test_direct"])
            self.assertFalse(result["Exhaustive"])
    def test_dynamic_paths_stay_explicit_and_never_become_a_claim_of_static_coverage(self):
        with tempfile.TemporaryDirectory() as work:
            root=Path(work)
            self.tree(root,dict(shared="",dynamic="import importlib\nimportlib.import_module('research.shared')\n",
                test_dynamic="from . import dynamic\n"))
            result=impacted_modules(root,["research.shared"])
            self.assertEqual(result["Modules"],["research.shared"])
            self.assertEqual(result["Tests"],[])
            self.assertEqual(result["DynamicImportModules"],["research.dynamic"])
            self.assertFalse(result["Exhaustive"])
    def test_actual_runner_rejects_an_omitted_indirect_test_before_any_command(self):
        with tempfile.TemporaryDirectory() as work:
            root=Path(work)
            self.tree(root,dict(shared="",consumer="from . import shared\n",
                test_direct="from . import shared\n",test_indirect="from . import consumer\n"))
            plan=dict(ContractRoots=dict(contract=["research.shared"]),
                ContractChecks=dict(contract=[["python","-m","unittest","research.test_direct"]]))
            (root/"research/common-source-assurance-v1.json").write_text(json.dumps(plan))
            with patch.object(source,"__file__",str(root/"research/common_source_assurance.py")), \
                 patch.object(source.sys,"argv",["assurance","--contract","contract"]), \
                 patch.object(source.subprocess,"run") as executed:
                with self.assertRaisesRegex(ValueError,"UNREGISTERED_STATIC_TEST"):
                    source.main()
                executed.assert_not_called()
    def test_unknown_root_is_refused(self):
        with tempfile.TemporaryDirectory() as work:
            root=Path(work)
            self.tree(root,dict(shared=""))
            with self.assertRaisesRegex(ValueError,"UNKNOWN_CONTRACT_MODULE"):
                impacted_modules(root,["research.absent"])

if __name__=="__main__":unittest.main()
