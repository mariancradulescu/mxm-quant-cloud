import contextlib
import io
import json
from pathlib import Path
import stat
import subprocess
import sys
import tempfile
from types import SimpleNamespace
import unittest
from . import cli_secure_research as cli


class SecureCliChecks(unittest.TestCase):
    def setUp(self):
        self.plan = json.loads((cli.ROOT / "research/cli-historical-plan-v1.json").read_text())
        self.credentials = dict(zip(cli.NAMES, ("dummy-ctid@example.invalid", "DUMMY-secret-$() `never execute`", "123456")))

    def test_only_historical_commands_and_common_book_custom_fitness(self):
        commands = cli.plan_commands(self.plan)
        self.assertEqual([x[0] for x in commands], ["accounts", "backtest", "optimize", "optimize", "optimize", "backtest"])
        for row in commands[1:]:
            self.assertIn("--precise-conversion", row)
            self.assertIn("--commission-auto", row)
            self.assertNotIn("-q", row)
        for row in commands[2:4]:
            self.assertIn("--fitness", row)
            self.assertFalse(any(x.startswith("--criteria") for x in row))
        self.assertIn("--criteria=NetProfit:max,MaxEquityDrawdownPercentages:min", commands[4])
        self.assertIn("--mc-method=block", commands[5])

    def test_accounts_semantic_identity_is_not_exit_code_or_openapi_id(self):
        from .cli_security_contracts import validate_accounts
        row = {"Number": 123456, "Id": 991, "Broker": "Pepperstone", "DepositCurrency": "EUR", "Live": True}
        self.assertTrue(validate_accounts(json.dumps([row]), "123456")["ApprovedTradingNumberMatched"])
        variants = [[{**row, "Number": 991, "Id": 123456}], [row, row], [], {"accounts": [row]},
                    [{**row, "Broker": "Other"}], [{**row, "Live": False}],
                    [{**row, "Live": "true"}], [{**row, "DepositCurrency": "USD"}]]
        for variant in variants:
            with self.subTest(variant=variant), self.assertRaises(ValueError):
                validate_accounts(json.dumps(variant), "123456")
        with self.assertRaises(ValueError):
            validate_accounts('[{"Number":123456,"Number":991}]', "123456")

    def test_cleanup_proves_absence_even_if_rm_fails_and_refuses_unavailable_daemon(self):
        from .cli_security_contracts import remove_and_verify
        def absent(command, **kw):
            return SimpleNamespace(returncode=1 if command[1] == "rm" else 0, stdout=b"")
        self.assertTrue(remove_and_verify("mxm-cli-fake", absent))
        for status, output in ((1, b""), (0, b"mxm-cli-fake\n")):
            def failure(command, **kw):
                return SimpleNamespace(returncode=status, stdout=output)
            with self.assertRaisesRegex(ValueError, "ABSENCE_NOT_VERIFIED"):
                remove_and_verify("mxm-cli-fake", failure)

    def test_resource_and_timeframe_space_not_artificially_capped(self):
        commands = cli.plan_commands({**self.plan, "Cores": 32, "Timeframes": ["m2", "h2", "d1"]})
        self.assertIn("--cores=32", commands[2])
        self.assertIn("--timeframe=m2,h2,d1", commands[2])

    def test_audited_checkout_rejects_modified_and_untracked_executable_sources(self):
        from .cli_security_contracts import verify_audited_checkout
        with tempfile.TemporaryDirectory() as work:
            root = Path(work)
            (root / "research").mkdir()
            (root / ".github/workflows").mkdir(parents=True)
            (root / "research/fixture.py").write_text("# synthetic audited source\n")
            (root / ".github/workflows/owner-cli-historical-research.yml").write_text("# synthetic workflow\n")
            def git(*args):
                return subprocess.check_output(["git", "-C", work, *args], stderr=subprocess.DEVNULL).decode().strip()
            git("init");git("add", ".")
            git("-c", "user.name=Synthetic", "-c", "user.email=synthetic@example.invalid", "commit", "-m", "dummy")
            approved = git("rev-parse", "HEAD")
            environment = {"GITHUB_WORKFLOW_REF": "owner/repo/.github/workflows/owner-cli-historical-research.yml@refs/heads/main",
                "GITHUB_WORKFLOW_SHA": approved, "GITHUB_REF": "refs/heads/main", "GITHUB_RUN_ATTEMPT": "1"}
            self.assertTrue(verify_audited_checkout(root, approved, "owner/repo", environment))
            (root / "research/fixture.py").write_text("# modified after checkout\n")
            with self.assertRaises(ValueError):
                verify_audited_checkout(root, approved, "owner/repo", environment)
            git("checkout", "--", "research/fixture.py")
            (root / "research/unreviewed.py").write_text("# untracked import\n")
            with self.assertRaisesRegex(ValueError, "UNAUDITED"):
                verify_audited_checkout(root, approved, "owner/repo", environment)

    def test_password_private_and_removed_after_failure(self):
        with tempfile.TemporaryDirectory() as work:
            with self.assertRaises(RuntimeError):
                with cli.password_file(self.credentials[cli.NAMES[1]], work) as path:
                    self.assertEqual(stat.S_IMODE(path.stat().st_mode), 0o600)
                    self.assertEqual(path.read_text(), self.credentials[cli.NAMES[1]])
                    raise RuntimeError("dummy")
            self.assertEqual(list(Path(work).iterdir()), [])

    def test_arbitrary_commands_and_options_rejected(self):
        for extra in ("Command", "Args", "Image", "Account", "Shell", "Environment"):
            with self.assertRaises(ValueError):
                cli.plan_commands({**self.plan, extra: "run"})

    def test_symbol_injection_rejected(self):
        for symbol in ("--run", "EURUSD;echo", "$(id)", "EURUSD\nrun"):
            with self.assertRaises(ValueError):
                cli.plan_commands({**self.plan, "Symbol": symbol})

    def test_future_and_reversed_ranges_rejected(self):
        for change in ({"To": "01/01/2999"}, {"To": "01/10/2026"}):
            with self.assertRaises(ValueError):
                cli.plan_commands({**self.plan, **change})

    def test_command_does_not_carry_password_or_identifiers(self):
        command = cli.docker_command(cli.plan_commands(self.plan)[0], "/auth/path", "/inputs", "/results")
        for value in self.credentials.values():
            self.assertNotIn(value, str(command))
        self.assertIn("--read-only", command)
        self.assertIn("--cap-drop=ALL", command)
        self.assertIn(cli.IMAGE, command)

    def exercise(self, fail=False, real=False, omit_fitness=False):
        with tempfile.TemporaryDirectory() as work:
            source = Path(work) / "input"
            source.mkdir()
            for name in ("Mxm.Cloud.algo", "optimization.json", "backtest.cbotset"):
                (source / name).write_text("dummy only")
            hashes = {p.name: cli.sha(p) for p in source.iterdir()}
            calls = []
            cleanups = []
            def fake(command, **kw):
                calls.append(command)
                authentication = command[command.index(cli.IMAGE)+1] == "accounts"
                self.assertTrue(hasattr(kw["stdout"], "fileno"))
                self.assertEqual(kw["stderr"], subprocess.DEVNULL)
                self.assertEqual(set(kw["env"]), {"PATH", "CTID", "PWD-FILE"} if authentication else {"PATH", "CTID", "PWD-FILE", "ACCOUNT"})
                auth = next(x for x in command if "dst=/auth/ctid.pwd" in x).split("src=", 1)[1].split(",dst=")[0]
                self.assertEqual(Path(auth).read_text(), self.credentials[cli.NAMES[1]])
                if fail:
                    raise subprocess.TimeoutExpired("dummy", 1, output=self.credentials[cli.NAMES[1]])
                if real:
                    # A real OS process attempts to print the fake password to
                    # both streams. Production's DEVNULL routing must absorb it.
                    script = "import os,sys;from pathlib import Path;p=Path(sys.argv[1]).read_text();assert 'GH_TOKEN' not in os.environ;print(p);print(p,file=sys.stderr)"
                    return subprocess.run([sys.executable, "-c", script, auth], **kw)
                if authentication:
                    kw["stdout"].write(json.dumps([{"Number": 123456, "Id": 999, "Broker": "Pepperstone",
                        "DepositCurrency": "EUR", "Live": True}]).encode())
                elif "--fitness" in command and not omit_fitness:
                    receipt = {"Score": -1.7976931348623157e308, "SearchEligible": False,
                        "Rejections": ["SYNTHETIC_GAP"], "ConditionalLiquidationNetEur": None,
                        "ConditionalClosedGrossEur": 0, "ConditionalClosedNetEur": 0,
                        "MaximumSampledDrawdown": None, "UnknownEquityClocks": 1,
                        "CompleteIsoWeeks": {}, "ObservedSymbols": [], "MonetaryDomain": "MXM_SHARED_MODEL_BOOK",
                        "NativePlatformStatisticsUsed": False, "ContinuousDrawdownCertified": False,
                        "IndependentConfirmation": False, "Promoted": False, "PathCoverage": None}
                    kw["stdout"].write(b"private unrelated output discarded\nMXM_COMMON_BOOK_FITNESS_V1 " + json.dumps(receipt).encode() + b"\n")
                return SimpleNamespace(returncode=0)
            def cleanup(command, **kw):
                if command[:3] == ["docker", "container", "ls"]:
                    return SimpleNamespace(returncode=0, stdout=b"")
                self.assertEqual(command[:3], ["docker", "rm", "--force"])
                self.assertTrue(command[3].startswith("mxm-cli-"))
                self.assertEqual(set(kw["env"]), {"PATH"})
                cleanups.append(command[3])
                return SimpleNamespace(returncode=0)
            if omit_fitness:
                with self.assertRaisesRegex(ValueError, "INVOCATION_NOT_DEMONSTRATED"):
                    cli.execute(self.plan, source, hashes, self.credentials, work, runner=fake, cleaner=cleanup)
                self.assertEqual(len(cleanups), 3)
                self.assertEqual([p.name for p in Path(work).iterdir()], ["input"])
                return
            if real:
                with self.assertRaisesRegex(ValueError, "BATCH_SCHEMA"):
                    cli.execute(self.plan, source, hashes, self.credentials, work, runner=fake, cleaner=cleanup)
                self.assertEqual(len(cleanups), 1)
                self.assertEqual([p.name for p in Path(work).iterdir()], ["input"])
                return
            result = cli.execute(self.plan, source, hashes, self.credentials, work, runner=fake, cleaner=cleanup)
            self.assertEqual([p.name for p in Path(work).iterdir()], ["input"])
            self.assertEqual(result["HistoricalCommandsCompleted"], 0 if fail else 5)
            self.assertEqual(result["CommandsCompleted"], 0 if fail else 6)
            self.assertEqual(len(calls), 1 if fail else 6)
            self.assertEqual(len(cleanups), len(calls))
            self.assertEqual(result["ContainerAbsenceVerifiedCount"], len(calls))
            if not fail:
                self.assertTrue(result["AccountSemanticBinding"]["ApprovedTradingNumberMatched"])
                self.assertFalse(result["AccountSemanticBinding"]["PrincipalEchoVerified"])
                self.assertEqual(result["CustomFitnessInvocationReceipts"], {"grid": 1, "genetic": 1})
            for secret in self.credentials.values():
                self.assertNotIn(secret, json.dumps(result))

    def test_exit_zero_does_not_demonstrate_official_custom_fitness_invocation(self):
        self.exercise(omit_fitness=True)

    def test_dummy_end_to_end_and_child_environment(self):
        self.exercise()

    def test_real_child_process_cannot_publish_fake_password_from_either_stream(self):
        self.exercise(real=True)

    def test_dummy_timeout_does_not_publish_exception_or_keep_password(self):
        self.exercise(fail=True)

    def test_tick_csv_is_explicit_not_synthesized(self):
        commands = cli.plan_commands({**self.plan, "DataMode": "tick-csv"})
        self.assertTrue(all("--data-file=/input/authentic-ticks.csv" in x for x in commands[1:]))

    def test_workflow_never_references_real_secret_context(self):
        text = (cli.ROOT / ".github/workflows/owner-cli-secure-preparation.yml").read_text()
        self.assertNotIn("secrets.", text)
        self.assertNotIn("toJSON(secrets)", text)

    def test_dummy_encrypted_export_roundtrip_and_password_rejection(self):
        import zipfile
        from cryptography.hazmat.primitives import serialization
        from cryptography.hazmat.primitives.asymmetric import rsa
        from .custody import unseal_new
        key = rsa.generate_private_key(public_exponent=65537, key_size=2048)
        private = key.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8, serialization.NoEncryption())
        public = key.public_key().public_bytes(serialization.Encoding.PEM, serialization.PublicFormat.SubjectPublicKeyInfo)
        with tempfile.TemporaryDirectory() as work:
            results = Path(work) / "results"
            results.mkdir()
            (results / "result.json").write_text('{"synthetic":true,"net":3}')
            sealed = Path(work) / "result.sealed"
            cli.seal_results(results, "DUMMY-PRIVATE-PASSWORD", public, "1", sealed)
            plain = unseal_new(sealed.read_bytes(), private, "1")
            with zipfile.ZipFile(io.BytesIO(plain)) as archive:
                self.assertEqual(archive.read("result.json"), (results / "result.json").read_bytes())
            self.assertNotIn(b'"net":3', sealed.read_bytes())
            (results / "account-validation.response").write_text("no credentials, still forbidden")
            with self.assertRaises(ValueError):
                cli.seal_results(results, "DUMMY-PRIVATE-PASSWORD", public, "1", sealed)
            (results / "account-validation.response").unlink()
            (results / "result.json").write_text('{"access_token":"unknown-to-scanner"}')
            with self.assertRaisesRegex(ValueError, "AUTHENTICATION_MATERIAL"):
                cli.seal_results(results, "DUMMY-PRIVATE-PASSWORD", public, "1", sealed)
            (results / "result.json").write_text('DUMMY-PRIVATE-PASSWORD')
            with self.assertRaises(ValueError):
                cli.seal_results(results, "DUMMY-PRIVATE-PASSWORD", public, "1", Path(work) / "forbidden.sealed")
            self.assertFalse((Path(work) / "forbidden.sealed").exists())

    def test_authentication_requires_independent_source_binding_before_credentials(self):
        from unittest.mock import patch
        with patch.dict("os.environ", {"MXM_CLI_AUDITED_SOURCE_SHA": "", "GITHUB_SHA": "a" * 40}):
            with self.assertRaisesRegex(ValueError, "LEGACY_REAL_EXECUTION_RETIRED"):
                cli.authenticated_main(None, None, None, None, None)
        with patch.dict("os.environ", {"MXM_CLI_AUDITED_SOURCE_SHA": "a" * 40,
                "GITHUB_SHA": "a" * 40, **self.credentials}):
            with self.assertRaisesRegex(ValueError, "LEGACY_REAL_EXECUTION_RETIRED"):
                cli.authenticated_main(None, None, None, None, None)
            with self.assertRaisesRegex(ValueError, "LEGACY_REAL_EXECUTION_RETIRED"):
                cli.execute(self.plan, None, None, self.credentials, None)

    def test_dummy_protection_readback_accepts_only_exact_owner_main_configuration(self):
        metadata = {"EnvironmentReadback": {"id": 29442408806, "name": cli.ENVIRONMENT,
            "can_admins_bypass": False,
            "deployment_branch_policy": {"protected_branches": False, "custom_branch_policies": True},
            "protection_rules": [{"type": "required_reviewers", "prevent_self_review": False,
                "reviewers": [{"type": "User", "reviewer": {"id": 322088485}}]}]},
            "BranchPolicies": {"total_count": 1, "rules": [{"name": "main", "type": "branch"}]},
            "MainReadback": {"protected": True}}
        cli.require_protection_metadata(metadata)
        for field in ("BranchPolicies", "MainReadback", "EnvironmentReadback"):
            bad = {**metadata, field: {}}
            with self.assertRaises(ValueError):
                cli.require_protection_metadata(bad)
        metadata["EnvironmentReadback"]["can_admins_bypass"] = True
        with self.assertRaises(ValueError):
            cli.require_protection_metadata(metadata)

    def test_actual_empty_environment_receipt_blocks_real_execution(self):
        metadata = json.loads((cli.ROOT / "docs/secure-cli-preparation-20261203/environment-readback.json").read_text())
        with self.assertRaises(ValueError):
            cli.require_protection_metadata(metadata)


if __name__ == "__main__":
    unittest.main()
