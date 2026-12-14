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


    def test_pr_evidence_custody_uses_authorized_base_and_retains_tested_revision(self):
        # The evidence commit's parent is not the tested PR merge revision.
        # Neither the source receipt nor the workflow permissions may be changed
        # merely to let the evidence-only push succeed.
        workflows = Path(__file__).resolve().parents[1] / ".github" / "workflows"
        base = '${{ github.event.pull_request.base.sha || github.sha }}'
        for name in ["owner-native-acquisition","owner-native-metadata-adapter","owner-native-typed-metadata","owner-cli-net10-offline","owner-monetary-transfer-readback","owner-cli-net10-worker-inventory","owner-cli-parent-worker-contract","owner-cli-net10-worker-startup","owner-cli-worker-entry-contract","owner-cli-worker-channel-contract"]:
            with self.subTest(workflow=name):
                content = (workflows / (name + ".yml")).read_text(encoding="utf-8")
                job = content.split("\n  conserve:\n", 1)[1]
                self.assertIn("          ref: " + base, job)
                self.assertIn('test "$(git rev-parse HEAD)" = "' + base + '"', job)
                self.assertIn("$GITHUB_SHA", job)
                self.assertNotIn("git rev-parse HEAD >", job)
                self.assertNotIn("workflows: write", job)
                self.assertLess(job.index("          ref: "), job.index("actions/download-artifact@"))
                self.assertLess(job.index('test "$(git rev-parse HEAD)"'), job.index("git switch -c"))

if __name__=="__main__":unittest.main()
