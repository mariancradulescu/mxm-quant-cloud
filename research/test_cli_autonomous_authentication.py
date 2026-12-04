import copy
import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch
from . import cli_autonomous_authentication as cli


class AutonomousCliSecurityChecks(unittest.TestCase):
    def setUp(self):
        self.source = "a" * 40
        self.request_revision = "b" * 40
        self.env = {"GITHUB_REPOSITORY": cli.REPO, "GITHUB_EVENT_NAME": "workflow_dispatch",
            "GITHUB_REF": "refs/heads/" + cli.BRANCH, "GITHUB_SHA": self.source,
            "GITHUB_WORKFLOW_SHA": self.source, "GITHUB_RUN_ATTEMPT": "1",
            "GITHUB_WORKFLOW_REF": cli.REPO + "/" + cli.WORKFLOW + "@refs/heads/" + cli.BRANCH}
        self.row = {"Schema": "MXM_CLI_AUTONOMOUS_REQUEST_V1", "RequestId": "synthetic-request-1",
            "Operation": "AUTHENTICATE_ONLY", "ExecutorRevision": self.source}
        self.inputs = {"request_revision": self.request_revision, "request_id": self.row["RequestId"], "router_run": "123"}
        self.anchor = json.loads((cli.ROOT / cli.POLICY_ANCHOR).read_bytes())
        rule_id = self.anchor["id"]
        self.metadata = {"EnvironmentReadback": {"id": 29442408806, "name": cli.ENVIRONMENT,
            "can_admins_bypass": False, "deployment_branch_policy": {"protected_branches": False, "custom_branch_policies": True},
            "protection_rules": [{"type": "branch_policy"}]},
            "BranchPolicies": {"total_count": 1, "rules": [{"name": cli.BRANCH, "type": "branch"}]},
            "MainReadback": {"protected": True}, "ExecutorRef": {"object": {"sha": self.source}},
            "ExecutorRuleset": copy.deepcopy(self.anchor),
            "ExecutorAppliedRules": [{"type": t, "ruleset_id": rule_id, "ruleset_source": cli.REPO,
                "ruleset_source_type": "Repository"} for t in ("update", "deletion", "non_fast_forward")]}

    def test_native_immutable_ref_gate_replaces_reviewer_instead_of_ignoring_it(self):
        cli.require_autonomous_protection_metadata(self.metadata, self.source)
        changed = copy.deepcopy(self.metadata)
        changed["EnvironmentReadback"]["protection_rules"].append({"type": "required_reviewers"})
        with self.assertRaises(ValueError):
            cli.require_autonomous_protection_metadata(changed, self.source)

    def test_main_wildcard_tags_or_extra_branch_cannot_receive_environment(self):
        for rule in ({"name": "main", "type": "branch"}, {"name": "security/*", "type": "branch"},
                     {"name": cli.BRANCH, "type": "tag"}):
            changed = copy.deepcopy(self.metadata)
            changed["BranchPolicies"]["rules"] = [rule]
            with self.subTest(rule=rule), self.assertRaises(ValueError):
                cli.require_autonomous_protection_metadata(changed, self.source)
        changed["BranchPolicies"]["rules"] = self.metadata["BranchPolicies"]["rules"] + [{"name": "main", "type": "branch"}]
        changed["BranchPolicies"]["total_count"] = 2
        with self.assertRaises(ValueError):
            cli.require_autonomous_protection_metadata(changed, self.source)

    def test_disabled_ruleset_bypass_or_missing_active_update_rule_is_rejected(self):
        for key, value in (("enforcement", "disabled"), ("target", "tag"), ("bypass_actors", [{"actor_type": "RepositoryRole", "actor_id": 5}]),
                           ("rules", [{"type": "deletion"}]), ("conditions", {"ref_name": {"include": ["refs/heads/*"], "exclude": []}})):
            changed = copy.deepcopy(self.metadata)
            changed["ExecutorRuleset"][key] = value
            with self.subTest(key=key), self.assertRaises(ValueError):
                cli.require_autonomous_protection_metadata(changed, self.source)
        for key in ("conditions", "updated_at"):
            changed = copy.deepcopy(self.metadata)
            del changed["ExecutorRuleset"][key]
            with self.subTest(missing=key), self.assertRaises(ValueError):
                cli.require_autonomous_protection_metadata(changed, self.source)

    def test_hidden_runtime_bypass_list_needs_exact_immutable_administrative_pin(self):
        current = copy.deepcopy(self.anchor)
        del current["bypass_actors"]
        cli.require_pinned_native_policy(current, self.anchor)
        cli.require_autonomous_protection_metadata({**self.metadata, "ExecutorRuleset": current}, self.source)
        for key, value in (("updated_at", "2026-12-05T00:00:00Z"), ("id", 1),
                           ("current_user_can_bypass", "always"), ("current_user_can_bypass", None)):
            with self.subTest(key=key), self.assertRaises(ValueError):
                cli.require_pinned_native_policy({**current, key: value}, self.anchor)
        for baseline in ({k:v for k,v in self.anchor.items() if k != "bypass_actors"},
                         {**self.anchor, "bypass_actors": [{"actor_type": "User", "actor_id": 1}]}):
            with self.assertRaises(ValueError):
                cli.require_pinned_native_policy(current, baseline)

    def test_policy_update_marker_is_timezone_normalized_and_missing_marker_is_rejected(self):
        current = copy.deepcopy(self.anchor)
        for key in ("created_at", "updated_at"):
            current[key] = cli.datetime.fromisoformat(current[key]).astimezone(cli.timezone.utc).isoformat().replace("+00:00", "Z")
        cli.require_pinned_native_policy(current, self.anchor)
        for key in ("created_at", "updated_at"):
            changed = copy.deepcopy(current)
            del changed[key]
            with self.subTest(key=key), self.assertRaises(ValueError):
                cli.require_pinned_native_policy(changed, self.anchor)

    def test_evaluate_rules_and_rules_from_another_source_do_not_certify_lock(self):
        for applied in ([], [{**r, "ruleset_source": "another/repository"} for r in self.metadata["ExecutorAppliedRules"]],
                        [{**r, "ruleset_id": 10} for r in self.metadata["ExecutorAppliedRules"]]):
            with self.subTest(applied=applied), self.assertRaises(ValueError):
                cli.require_autonomous_protection_metadata({**self.metadata, "ExecutorAppliedRules": applied}, self.source)

    def test_admin_bypass_ref_change_or_unprotected_main_is_rejected(self):
        for key, value in (("can_admins_bypass", True), ("id", 1), ("deployment_branch_policy", {"protected_branches": True, "custom_branch_policies": False})):
            changed = copy.deepcopy(self.metadata)
            changed["EnvironmentReadback"][key] = value
            with self.subTest(key=key), self.assertRaises(ValueError):
                cli.require_autonomous_protection_metadata(changed, self.source)
        for key, value in (("ExecutorRef", {"object": {"sha": "c" * 40}}), ("MainReadback", {"protected": False})):
            with self.subTest(key=key), self.assertRaises(ValueError):
                cli.require_autonomous_protection_metadata({**self.metadata, key: value}, self.source)

    def test_workflow_ref_revision_attempt_and_event_are_not_inputs(self):
        cli.executor_context(self.env, require_closed_tree=False)
        for key, value in (("GITHUB_REF", "refs/heads/main"), ("GITHUB_REF", "refs/tags/" + cli.BRANCH),
                           ("GITHUB_EVENT_NAME", "pull_request_target"), ("GITHUB_WORKFLOW_SHA", "c" * 40),
                           ("GITHUB_RUN_ATTEMPT", "2"), ("GITHUB_WORKFLOW_REF", cli.REPO + "/other.yml@refs/heads/" + cli.BRANCH)):
            with self.subTest(key=key, value=value), self.assertRaises(ValueError):
                cli.executor_context({**self.env, key: value}, require_closed_tree=False)

    def test_frozen_checkout_cannot_contain_other_workflows_or_python_shadow_modules(self):
        valid = [self.source + "\n", "\n".join(cli.TRUSTED)]
        with patch.object(subprocess, "check_output", side_effect=valid):
            cli.executor_context(self.env)
        for extra in ("json.py", ".github/workflows/other.yml", "research/custody.py"):
            with self.subTest(extra=extra), patch.object(subprocess, "check_output", side_effect=[valid[0], valid[1] + "\n" + extra]), self.assertRaises(ValueError):
                cli.executor_context(self.env)

    def test_request_cannot_supply_account_command_code_image_or_other_capability(self):
        cli.validate_request(self.row, self.row["RequestId"], self.source)
        for row in ({**self.row, "Operation": "run"}, {**self.row, "Command": "accounts"},
                    {**self.row, "Account": "123"}, {**self.row, "Image": "other"}, {**self.row, "Code": "print(1)"},
                    {**self.row, "ExecutorRevision": "c" * 40}, {**self.row, "RequestId": "../other"}):
            with self.subTest(row=row), self.assertRaises(ValueError):
                cli.validate_request(row, self.row["RequestId"], self.source)

    def origin_api(self, changes=None):
        case = self
        path = cli.REQUESTS + self.row["RequestId"] + ".json"
        responses = {"commits/" + self.request_revision: {"files": [{"filename": path, "status": "added"}], "commit": {"verification": {"verified": True}}},
            "compare/" + self.request_revision + "...main": {"status": "ahead", "behind_by": 0},
            "actions/runs/123": {"head_sha": self.request_revision, "head_branch": "main", "event": "push",
                "actor": {"id": 322088485}, "path": cli.ROUTER, "run_attempt": 1, "conclusion": "success"},
            "actions/runs?head_sha=" + self.request_revision + "&event=push&per_page=100": {"workflow_runs": [{"path": ".github/workflows/verify.yml",
                "head_sha": self.request_revision, "head_branch": "main", "conclusion": "success"}]}}
        responses.update(changes or {})
        class Fake:
            def file(self, file, revision):
                if file != path:
                    raise ValueError("unexpected path")
                return json.dumps(case.row).encode()
            def request(self, suffix):
                return responses[suffix]
        return Fake()

    def test_origin_requires_owner_router_success_native_ci_and_signed_one_file_append(self):
        api = self.origin_api()
        self.assertEqual(cli.validate_origin(api, self.inputs, self.source), self.row)
        base = api.request("actions/runs/123")
        for key, value in (("actor", {"id": 1}), ("head_branch", "other"), ("path", "other.yml"), ("run_attempt", 2), ("conclusion", "failure")):
            with self.subTest(key=key), self.assertRaises(ValueError):
                cli.validate_origin(self.origin_api({"actions/runs/123": {**base, key: value}}), self.inputs, self.source)
        for changes in ({"commits/" + self.request_revision: {"files": []}},
                        {"compare/" + self.request_revision + "...main": {"status": "diverged", "behind_by": 1}},
                        {"actions/runs?head_sha=" + self.request_revision + "&event=push&per_page=100": {"workflow_runs": []}}):
            with self.subTest(changes=changes), self.assertRaises(ValueError):
                cli.validate_origin(self.origin_api(changes), self.inputs, self.source)

    def test_untrusted_dispatch_fields_or_paths_cannot_enter_source_reader(self):
        for inputs in ({**self.inputs, "command": "accounts"}, {**self.inputs, "request_id": "../secret"},
                       {**self.inputs, "request_revision": "main"}, {**self.inputs, "router_run": "1/other"}):
            with self.subTest(inputs=inputs), self.assertRaises(ValueError):
                cli.validate_origin(self.origin_api(), inputs, self.source)

    def test_secret_job_is_separate_from_mutable_router_and_writer_jobs(self):
        router = (cli.ROOT / cli.ROUTER).read_text()
        self.assertNotIn("secrets.", router)
        self.assertNotIn("environment:", router)
        runner = (cli.ROOT / cli.WORKFLOW).read_text()
        self.assertEqual(runner.count("secrets.R3_CTRADER_CLI_"), 3)
        before, secret_job = runner.split("  authenticate:\n", 1)
        secret_job, after = secret_job.split("  conserve:\n", 1)
        self.assertNotIn("secrets.", before + after)
        self.assertIn("contents: read", secret_job)
        self.assertNotIn("contents: write", secret_job)


if __name__ == "__main__":
    unittest.main()
