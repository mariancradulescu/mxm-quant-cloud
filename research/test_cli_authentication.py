import json
import os
from pathlib import Path
import subprocess
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch
from . import cli_authentication as cli


class CliAuthenticationChecks(unittest.TestCase):
    def setUp(self):
        self.source = "a" * 40
        self.execution = "b" * 40
        self.files = {p: (cli.ROOT / p).read_bytes() for p in cli.TRUSTED}
        self.fp = cli.fingerprint(self.files)
        self.env = {"GITHUB_REPOSITORY": cli.REPO, "GITHUB_EVENT_NAME": "push", "GITHUB_REF": "refs/heads/main",
            "GITHUB_ACTOR_ID": "322088485", "GITHUB_RUN_ATTEMPT": "1", "GITHUB_SHA": self.execution,
            "GITHUB_WORKFLOW_SHA": self.execution, "GITHUB_WORKFLOW_REF": cli.REPO + "/" + cli.WORKFLOW + "@refs/heads/main"}
        self.request = {"Schema": "MXM_CLI_AUTHENTICATION_REQUEST_V1", "RequestId": "synthetic-request-1",
            "Operation": "AUTHENTICATE_ONLY", "SourceRevision": self.source, "ApprovalId": "synthetic-audit-1"}
        self.path = "ops/cli-authentication/requests/synthetic-request-1.json"
        self.approval = {"Id": "synthetic-audit-1", "SourceRevision": self.source, "CodeSha256": self.fp["Sha256"],
            "Capability": "AUTHENTICATE_ONLY", "Decision": "OWNER_ACCEPTS_INDEPENDENT_CLI_AUDIT",
            "AuditReference": "SYNTHETIC_TEST_ONLY_NO_OWNER_APPROVAL"}
        self.registry = {"Schema": "MXM_CLI_APPROVED_VERSIONS_V1", "Approvals": [self.approval]}
        parent = self
        class FakeApi:
            def file(self, path, source):
                return parent.files[path]
            def request(self, path):
                if path.startswith("compare/"):
                    return {"status": "ahead", "behind_by": 0}
                return {"workflow_runs": [{"path": p, "head_sha": parent.source, "head_branch": "main", "conclusion": "success"}
                                         for p in (".github/workflows/verify.yml", cli.WORKFLOW)]}
        self.api = FakeApi()

    def admit(self, **kw):
        return cli.admit(kw.get("request", self.request), self.path, kw.get("registry", self.registry),
                         kw.get("env", self.env), kw.get("api", self.api), kw.get("fp", self.fp))

    def test_exact_approved_source_and_capability_are_required(self):
        result = self.admit()
        self.assertTrue(result["Authorized"])
        self.assertFalse(result["CredentialsRead"])
        self.assertEqual(result["SourceFingerprint"], self.fp)
        self.assertEqual(cli.load_json((cli.ROOT / cli.REGISTRY).read_bytes())["Approvals"], [])
        with self.assertRaisesRegex(ValueError, "ACCEPTANCE_MISSING"):
            self.admit(registry={"Schema": "MXM_CLI_APPROVED_VERSIONS_V1", "Approvals": []})

    def test_dummy_does_not_invent_owner_audit_or_touch_environment_secrets(self):
        dummy = {**self.request, "Operation": "DUMMY_AUTHENTICATE_ONLY", "ApprovalId": None}
        result = self.admit(request=dummy, registry={"Schema": "MXM_CLI_APPROVED_VERSIONS_V1", "Approvals": []})
        self.assertTrue(result["Authorized"])
        self.assertIsNone(result["ApprovalSha256"])

    def test_altered_workflow_or_authentication_code_cannot_reuse_approval(self):
        changed = dict(self.files)
        changed[cli.WORKFLOW] += b"\n# different workflow\n"
        with self.assertRaisesRegex(ValueError, "DIFFERS_FROM_AUDITED"):
            self.admit(fp=cli.fingerprint(changed))
        for field, value in (("Decision", "REVOKED"), ("Capability", "OPTIMIZE"), ("SourceRevision", "c" * 40)):
            with self.subTest(field=field), self.assertRaises(ValueError):
                self.admit(registry={**self.registry, "Approvals": [{**self.approval, field: value}]})

    def test_owner_main_attempt_workflow_and_execution_revision_are_bound(self):
        for field, value in (("GITHUB_EVENT_NAME", "pull_request"), ("GITHUB_REF", "refs/tags/main"),
            ("GITHUB_ACTOR_ID", "1"), ("GITHUB_RUN_ATTEMPT", "2"), ("GITHUB_WORKFLOW_SHA", self.source),
            ("GITHUB_WORKFLOW_REF", cli.REPO + "/other.yml@refs/heads/main")):
            with self.subTest(field=field), self.assertRaises(ValueError):
                self.admit(env={**self.env, field: value})

    def test_no_arbitrary_operation_arguments_image_or_credential_fields(self):
        for request in ({**self.request, "Operation": "run"}, {**self.request, "Command": "accounts"},
            {**self.request, "Image": "other"}, {**self.request, "Password": "forbidden"},
            {**self.request, "RequestId": "../other"}):
            with self.subTest(request=request), self.assertRaises(ValueError):
                self.admit(request=request)

    def test_successful_source_ci_is_required_not_an_unverified_sha(self):
        class FailedApi:
            def file(_, path, source):
                return self.files[path]
            def request(_, path):
                return {"status": "ahead", "behind_by": 0} if path.startswith("compare/") else {"workflow_runs": []}
        with self.assertRaisesRegex(ValueError, "SOURCE_VALIDATION"):
            self.admit(api=FailedApi())

    def test_control_json_duplicate_fields_are_rejected(self):
        with self.assertRaisesRegex(ValueError, "DUPLICATE"):
            cli.load_json('{"SourceRevision":"a","SourceRevision":"b"}')

    def test_real_docker_command_has_fixed_read_operation_and_approved_host_account(self):
        command = cli.docker_auth_command("/private/file", "mxm-cli-auth-1-1", ctid="synthetic@example.invalid", account="123456")
        self.assertEqual(command[command.index(cli.IMAGE) + 1:],
            ["accounts", "-q", "--ctid=synthetic@example.invalid", "--pwd-file=/auth/ctid.pwd", "--account=123456", "--broker=Pepperstone"])
        self.assertNotIn("--environment-variables", command)
        self.assertFalse(any(".algo" in x or "/input" in x or "/results" in x for x in command))
        self.assertNotIn("ACCOUNT", command)
        self.assertIn("--cap-drop=ALL", command)
        self.assertIn("--read-only", command)

    def exercise(self, outcome="ok"):
        secret = "SYNTHETIC_PRIVATE_PASSWORD_never_publish"
        credentials = dict(zip(cli.NAMES, ("synthetic@example.invalid", secret, "123456")))
        calls = []
        def runner(command, **kw):
            self.assertEqual(set(kw["env"]), {"PATH"})
            self.assertTrue(hasattr(kw["stderr"], "write"))
            self.assertNotIn(secret, str(command))
            self.assertEqual(kw["timeout"], 60)
            if outcome == "timeout":
                raise subprocess.TimeoutExpired(secret, 60, output=secret)
            row = {"traderLogin": 123456, "brokerName": "Other" if outcome == "mismatch" else "Pepperstone",
                   "depositCurrency": "EUR", "environment": "live"}
            if outcome == "shell-rejected":
                kw["stdout"].write(b"cTrader CLI\nConnecting as PRIVATE_ID...\nLogin failed: Invalid credentials. Please try again or reset the password.\n")
                kw["stderr"].write(b"Login failed in non-interactive mode. PRIVATE_ID SYNTHETIC_PRIVATE_PASSWORD_never_publish")
                return SimpleNamespace(returncode=1)
            kw["stdout"].write(json.dumps({"accounts": [row]}).encode())
            return SimpleNamespace(returncode=81 if outcome == "rejected" else 0)
        def cleaner(command, **kw):
            calls.append(command)
            return SimpleNamespace(returncode=0, stdout=b"survivor" if outcome == "survivor" else b"")
        with tempfile.TemporaryDirectory() as work:
            result = cli.execute_authentication(credentials, work, "123", runner=runner, cleaner=cleaner)
            self.assertEqual(list(Path(work).iterdir()), [])
        self.assertEqual(len(calls), 2)
        self.assertTrue(result["TemporaryPasswordRemoved"])
        self.assertNotIn(secret, json.dumps(result))
        self.assertNotIn(credentials[cli.NAMES[0]], json.dumps(result))
        self.assertFalse(result["CbotLoaded"])
        self.assertEqual(result["Orders"], 0)
        return result

    def test_success_means_exact_native_identity_and_effective_cleanup(self):
        result = self.exercise()
        self.assertEqual(result["Outcome"], "AUTHENTICATED_APPROVED_IDENTITY")
        self.assertTrue(result["IdentityVerified"])
        self.assertTrue(result["ContainerAbsenceVerified"])
        self.assertFalse(result["CredentialAuthorityReadOnly"])
        self.assertTrue(result["AccountCheck"]["Verified"])

    def test_demonstrated_shell_invalid_credentials_is_classified_without_raw_output(self):
        result = self.exercise("shell-rejected")
        self.assertEqual(result["Outcome"], "CREDENTIALS_REJECTED")
        self.assertEqual(result["CliDiagnostic"]["ExitCode"], 1)
        self.assertEqual(result["CliDiagnostic"]["Signals"], ["CREDENTIALS_REJECTED", "LOGIN_ATTEMPT_OBSERVED"])
        self.assertNotIn("PRIVATE_ID", json.dumps(result))

    def test_stderr_selection_and_transport_diagnostics_publish_only_fixed_codes(self):
        for raw, code, outcome in ((b"Multiple accounts: specify --account PRIVATE_VALUE", "ACCOUNT_SELECTION_REQUIRED", "CLI_ACCOUNT_SELECTION_REQUIRED"),
                (b"Account cannot be found PRIVATE_VALUE", "ACCOUNT_NOT_FOUND", "CLI_APPROVED_ACCOUNT_NOT_FOUND"),
                (b"Failed to connect to the server PRIVATE_VALUE", "TRANSPORT_FAILURE", "CLI_CONNECTION_FAILED")):
            with self.subTest(code=code):
                diagnostic = cli.authentication_diagnostic(b"", raw, 1)
                self.assertIn(code, diagnostic["Signals"])
                self.assertNotIn("PRIVATE_VALUE", json.dumps(diagnostic))
                self.assertEqual(cli.diagnostic_outcome(diagnostic), outcome)

    def test_rejection_mismatch_timeout_and_surviving_container_remain_unqualified(self):
        for variant, expected in (("rejected", "CREDENTIALS_REJECTED"), ("mismatch", "ACCOUNT_SCHEMA_OR_IDENTITY_NOT_VERIFIED"),
            ("timeout", "CLI_AUTHENTICATION_TIMEOUT"), ("survivor", "CONTAINER_ABSENCE_NOT_VERIFIED")):
            with self.subTest(variant=variant):
                self.assertEqual(self.exercise(variant)["Outcome"], expected)

    def test_public_result_cannot_contain_arbitrary_fields_or_secret_shaped_booleans(self):
        result = self.exercise()
        result.update({"RequestId": "synthetic-request-1", "SourceRevision": self.source,
            "ExecutionRevision": self.execution, "CodeSha256": self.fp["Sha256"]})
        for bad in ({**result, "Password": "never"}, {**result, "CliExitSuccess": "secret"},
                    {**result, "Outcome": "arbitrary text"}, {**result, "Orders": 1},
                    {**result, "CliDiagnostic": {"ExitCode": "PRIVATE", "Signals": []}},
                    {**result, "CliDiagnostic": {"ExitCode": 1, "Signals": ["PRIVATE"]}},
                    {**result, "AccountCheck": {**result["AccountCheck"], "KnownKeysPresent": ["PRIVATE"]}}):
            with self.assertRaises(ValueError):
                cli.publish(bad, "not-used-because-validation-must-fail")

    def test_only_real_authentication_job_has_cli_secret_references(self):
        text = (cli.ROOT / cli.WORKFLOW).read_text()
        real = text.split("  authenticate:\n", 1)[1].split("  conserve-result:\n", 1)[0]
        self.assertEqual(text.count("secrets.R3_CTRADER_CLI_"), 3)
        self.assertEqual(real.count("secrets.R3_CTRADER_CLI_"), 3)
        self.assertIn("name: mxm-r3-ctrader-cli-v1", real)
        self.assertNotIn("vars.MXM_CLI_AUDITED_SOURCE_SHA", text)
        self.assertNotIn("workflow_dispatch", text)


if __name__ == "__main__":
    unittest.main()
