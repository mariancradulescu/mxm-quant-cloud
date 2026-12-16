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

class OneShotRegistration(unittest.TestCase):
    def test_exact_annual_workflow_and_consumer_registration(self):
        root=Path(__file__).resolve().parents[1]
        script=(root/"research/owner_annual_donor_consolidation.py").read_text()
        import ast
        tree=ast.parse(script)
        reg=next(x.value.args[0].value for x in tree.body if isinstance(x,ast.Assign)
            and any(isinstance(t,ast.Name) and t.id=="REG" for t in x.targets))
        self.assertTrue((root/reg).is_file())
        workflow=(root/".github/workflows/owner-annual-donor-consolidation.yml").read_text()
        self.assertEqual(source.registered_one_shot(workflow,reg),reg)
        for mutation in (workflow.replace(reg,"ops/annual-donor-consolidation-20261215.json",1),
            workflow.replace("grep -Fxq '"+reg+"'","grep -Fxq 'ops/annual-donor-consolidation-20261215.json'"),
            workflow.replace("git diff --diff-filter=A","git diff --diff-filter=M"),
            workflow.replace("steps.scope.outputs.new_study","steps.other.outputs.new_study"),
            workflow.replace("      - id: scope","      - id: other"),
            workflow.replace("    needs: technical","    needs: other"),
            workflow.replace("needs.technical.outputs.new_study == 'true'","needs.technical.outputs.new_study == 'true' || true"),
            workflow.replace("github.run_attempt == 1","github.run_attempt == 2"),
            workflow.replace("github.actor_id == '322088485'","github.actor_id == '1'"),
            workflow.replace("github.event_name == 'push'","github.event_name == 'pull_request'"),
            workflow.replace("environment: mxm-r3-custody-v1","environment: wrong")):
            # First reference may be the PR path list; mutate the actual push filter too.
            if mutation==workflow.replace(reg,"ops/annual-donor-consolidation-20261215.json",1):
                mutation=workflow.replace("paths: ['"+reg+"']","paths: ['ops/annual-donor-consolidation-20261215.json']")
            with self.assertRaises(ValueError):source.registered_one_shot(mutation,reg)
    def test_synthetic_event_and_added_file_boundary(self):
        reg="ops/annual-donor-consolidation-20261216.json"
        valid=[reg,"push","refs/heads/main","mariancradulescu",322088485,1,{reg}]
        self.assertTrue(source.one_shot_event(*valid))
        for index,value in ((1,"pull_request"),(2,"refs/heads/other"),(3,"other"),(4,1),(5,2),
            (6,set()),(6,{"ops/annual-donor-consolidation-20261215.json"})):
            bad=valid.copy();bad[index]=value
            self.assertFalse(source.one_shot_event(*bad))

if __name__=="__main__":unittest.main()
