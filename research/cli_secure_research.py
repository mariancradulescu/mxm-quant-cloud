"""Auditable historical-only CLI launcher. No real credentials used by preparation.

No arbitrary CLI options, shell, account selection input, broker write commands,
raw output publication, persistent caches or OAuth material. This module is not
a credential scope: a cTID password retains its official account authority.
"""
import argparse
import contextlib
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import uuid
from .cli_security_contracts import validate_accounts, remove_and_verify, verify_audited_checkout, conserve_common_book_fitness

IMAGE = "ghcr.io/spotware/ctrader-console@sha256:6a339e15ee895de270be4a4e293fdb3f2fcdbecfbbace460105703125742e5ad"
ENVIRONMENT = "mxm-r3-ctrader-cli-v1"
NAMES = ("R3_CTRADER_CLI_CTID", "R3_CTRADER_CLI_PASSWORD", "R3_CTRADER_CLI_ACCOUNT")
ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    with Path(path).open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def plan_commands(plan):
    """Closed schema: paths and all commands originate here, never from a secret."""
    if set(plan) != {"Schema", "Symbol", "From", "To", "Timeframes", "Cores", "DataMode", "Objective"}:
        raise ValueError("CLI_PLAN_FIELDS")
    if plan["Schema"] != "MXM_CLI_HISTORICAL_PLAN_V1" or plan["Objective"] != "COMMON_BOOK_NET":
        raise ValueError("CLI_PLAN_DOMAIN")
    if not isinstance(plan["Symbol"], str) or not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9._-]*", plan["Symbol"]):
        raise ValueError("CLI_PLAN_SYMBOL")
    from datetime import datetime, timezone
    begin, end = [datetime.strptime(plan[k], "%d/%m/%Y") for k in ("From", "To")]
    if end <= begin or end > datetime.now(timezone.utc).replace(tzinfo=None):
        raise ValueError("CLI_PLAN_HISTORICAL_RANGE")
    frames = plan["Timeframes"]
    if not isinstance(frames, list) or not frames or any(not isinstance(t, str) or not re.fullmatch(r"[A-Za-z][A-Za-z0-9]*", t) for t in frames):
        raise ValueError("CLI_PLAN_TIMEFRAME")
    if type(plan["Cores"]) is not int or plan["Cores"] < 1:
        raise ValueError("CLI_PLAN_CORES")
    if plan["DataMode"] not in ("m1", "ticks", "tick-csv"):
        raise ValueError("CLI_PLAN_DATA_MODE")
    common = ["--environment-variables", "--symbol=" + plan["Symbol"],
        "--start=" + plan["From"], "--end=" + plan["To"], "--balance=300",
        "--data-mode=" + plan["DataMode"], "--commission-auto", "--precise-conversion"]
    if plan["DataMode"] == "tick-csv":
        common += ["--data-file=/input/authentic-ticks.csv"]
    commands = [["backtest", "/input/Mxm.Cloud.algo", "/input/backtest.cbotset", *common, "--period=" + frames[0],
            "--report-json=/results/backtest.json"],
        *[["optimize", "/input/Mxm.Cloud.algo", *common,
            "--params=/input/optimization.json", "--timeframe=" + ",".join(frames),
            "--cores=" + str(plan["Cores"]), "--method=" + method, "--fitness",
            "--optres=/results/" + method + ".optres", "--passes-dir=/results/" + method]
            for method in ("grid", "genetic")]]
    # Explicit native-statistics diagnostics. They NEVER substitute for the
    # internal-book --fitness score. This cBot has no native order side effects;
    # an empty native Monte Carlo population is not common-book robustness.
    commands.append(["optimize", "/input/Mxm.Cloud.algo", *common,
        "--params=/input/optimization.json", "--timeframe=" + frames[0], "--cores=" + str(plan["Cores"]),
        "--method=grid", "--criteria=NetProfit:max,MaxEquityDrawdownPercentages:min",
        "--optres=/results/native-statistics-only.optres", "--passes-dir=/results/native-statistics-only"])
    commands.append(["backtest", "/input/Mxm.Cloud.algo", "/input/backtest.cbotset", *common,
        "--period=" + frames[0], "--mc-method=block", "--mc-iterations=1000", "--mc-seed=1",
        "--mc-starting-equity=300", "--mc-ruin-floor=210", "--mc-block-size=5",
        "--mc-output=/results/native-statistics-only-monte-carlo.json"])
    return [["accounts", "--environment-variables"], *commands]


@contextlib.contextmanager
def password_file(password, parent):
    # Outside the checkout, no backups, restrictive mode before the first byte.
    directory = Path(tempfile.mkdtemp(prefix="mxm-cli-auth-", dir=parent))
    path = directory / "ctid.pwd"
    try:
        fd = os.open(path, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600)
        with os.fdopen(fd, "w", encoding="utf-8", newline="") as stream:
            stream.write(password)
        yield path
    finally:
        shutil.rmtree(directory, ignore_errors=False)


def docker_command(command, auth, inputs, outputs, name="mxm-cli-dummy-inspection"):
    # Match the owner of the mode-0600 host file. Root with all capabilities
    # dropped cannot be assumed to read another UID's mounted private file.
    uid, gid = os.getuid(), os.getgid()
    return ["docker", "run", "--rm", "--name", name, "--user", f"{uid}:{gid}", "--read-only", "--cap-drop=ALL",
        "--security-opt=no-new-privileges", "--pids-limit=512",
        "--tmpfs=/tmp:rw,noexec,nosuid,size=1g",
        f"--tmpfs=/root:rw,nosuid,size=2g,uid={uid},gid={gid},mode=0700",
        "--mount", f"type=bind,src={auth},dst=/auth/ctid.pwd,readonly",
        "--mount", f"type=bind,src={inputs},dst=/input,readonly",
        "--mount", f"type=bind,src={outputs},dst=/results",
        "-e", "CTID", "-e", "PWD-FILE", "-e", "ACCOUNT", IMAGE, *command]


def dummy_container(output):
    """Real official container, fake file, disabled network, never CLI login."""
    parent = os.environ.get("RUNNER_TEMP", tempfile.gettempdir())
    receipt = {"Schema": "MXM_CLI_REAL_CONTAINER_DUMMY_SECURITY_V1", "Image": IMAGE,
        "AuthenticationAttempted": False, "BrokerRequests": 0, "RealCredentialsUsed": False,
        "Mode0600MountedPasswordReadable": False, "NonRootVersionCommandSucceeded": False,
        "ReadonlyInputAndAuthMounts": False, "WritablePrivateResults": False,
        "Orders": 0, "CloudActivated": False, "ContainerAbsenceVerifiedCount": 0,
        "ErrorExitCleanupVerified": False, "RunningContainerClientTimeoutCleanupVerified": False}
    environment = {"PATH": os.defpath, "CTID": "dummy-ctid@example.invalid",
        "PWD-FILE": "/auth/ctid.pwd", "ACCOUNT": "123456"}
    try:
        with tempfile.TemporaryDirectory(prefix="mxm-cli-real-dummy-", dir=parent) as work:
            inputs, results = Path(work) / "input", Path(work) / "results"
            inputs.mkdir(mode=0o700);results.mkdir(mode=0o700)
            with password_file("MXM_DUMMY_V1", parent) as pwd:
                # First verify actual UID/file/mount semantics with a fixed
                # credential-free shell in the official image. No secret output.
                script = 'test "$(id -u)" -ne 0 && test -r /auth/ctid.pwd && test "$(stat -c %a /auth/ctid.pwd)" = 600 && test "$(cat /auth/ctid.pwd)" = MXM_DUMMY_V1 && ! test -w /auth/ctid.pwd && ! test -w /input && test -w /results'
                for stage in ("file-and-mount-check", "official-version"):
                    name = "mxm-cli-dummy-" + uuid.uuid4().hex
                    command = docker_command(["--version"], pwd, inputs, results, name)
                    command.insert(2, "--network=none")
                    if stage == "file-and-mount-check":
                        index = command.index(IMAGE)
                        command[index:index] = ["--entrypoint", "/bin/sh"]
                        command[command.index(IMAGE)+1:] = ["-c", script]
                    try:
                        result = subprocess.run(command, env=environment, stdin=subprocess.DEVNULL,
                            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=60, check=False)
                        if result.returncode:
                            raise ValueError("CLI_DUMMY_CONTAINER_STAGE_FAILED")
                        if stage == "official-version":
                            receipt["NonRootVersionCommandSucceeded"] = True
                        else:
                            for key in ("Mode0600MountedPasswordReadable", "ReadonlyInputAndAuthMounts", "WritablePrivateResults"):
                                receipt[key] = True
                    finally:
                        remove_and_verify(name)
                        receipt["ContainerAbsenceVerifiedCount"] += 1
                # Exercise a running process and an error in the actual official
                # image, with fake credentials and network disabled throughout.
                import time
                for stage in ("error", "client-timeout"):
                    name = "mxm-cli-dummy-" + uuid.uuid4().hex
                    command = docker_command([], pwd, inputs, results, name)
                    command.insert(2, "--network=none")
                    index = command.index(IMAGE)
                    command[index:index] = ["--entrypoint", "/bin/sh"]
                    command += ["-c", "exit 37" if stage == "error" else "sleep 60"]
                    process = subprocess.Popen(command, env=environment, stdin=subprocess.DEVNULL,
                        stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
                    try:
                        if stage == "error":
                            if process.wait(timeout=30) != 37:
                                raise ValueError("CLI_DUMMY_ERROR_NOT_OBSERVED")
                        else:
                            running = False
                            deadline = time.monotonic() + 15
                            while time.monotonic() < deadline and process.poll() is None:
                                state = subprocess.run(["docker", "inspect", "--format", "{{.State.Running}}", name],
                                    env={"PATH": os.defpath}, stdin=subprocess.DEVNULL, stdout=subprocess.PIPE,
                                    stderr=subprocess.DEVNULL, timeout=5, check=False)
                                if state.returncode == 0 and state.stdout.strip() == b"true":
                                    running = True
                                    break
                                time.sleep(.1)
                            if not running:
                                raise ValueError("CLI_DUMMY_RUNNING_PROCESS_NOT_OBSERVED")
                            try:
                                process.wait(timeout=.2)
                                raise ValueError("CLI_DUMMY_TIMEOUT_NOT_OBSERVED")
                            except subprocess.TimeoutExpired:
                                process.kill() # Docker client, not the container
                                process.wait(timeout=5)
                    finally:
                        if process.poll() is None:
                            process.kill()
                            process.wait(timeout=5)
                        remove_and_verify(name)
                        receipt["ContainerAbsenceVerifiedCount"] += 1
                    receipt["ErrorExitCleanupVerified" if stage == "error" else
                        "RunningContainerClientTimeoutCleanupVerified"] = True
        receipt["TemporaryFilesRemoved"] = not pwd.exists()
    finally:
        Path(output).parent.mkdir(parents=True, exist_ok=True)
        Path(output).write_text(json.dumps(receipt, indent=2) + "\n")
    return receipt


def execute(plan, inputs, expected_hashes, credentials, temporary, runner=subprocess.run, exporter=None, cleaner=subprocess.run):
    """Only called from a future independently audited, immutable workflow.

    No exception, child output or raw result can be returned publicly. A future
    export must encrypt raw outputs and validate/sanitize derived metrics first.
    """
    commands = plan_commands(plan)
    if Path(temporary).resolve().is_relative_to(ROOT):
        raise ValueError("CLI_AUTH_DIRECTORY_MUST_BE_OUTSIDE_CHECKOUT")
    inputs = Path(inputs).resolve(strict=True)
    required = {"Mxm.Cloud.algo", "optimization.json", "backtest.cbotset"}
    if plan["DataMode"] == "tick-csv":
        required.add("authentic-ticks.csv")
    if set(expected_hashes) != required or {p.name for p in inputs.iterdir()} != required:
        raise ValueError("CLI_INPUT_ALLOWLIST")
    for name in sorted(required):
        p = inputs / name
        if p.is_symlink() or not p.is_file() or sha(p) != expected_hashes[name]:
            raise ValueError("CLI_INPUT_BINDING")
    if set(credentials) != set(NAMES) or any(not isinstance(credentials[n], str) or
            not credentials[n] or any(c in credentials[n] for c in "\r\n\0") for n in NAMES):
        raise ValueError("CLI_CREDENTIAL_SHAPE")
    if not credentials[NAMES[2]].isdigit():
        raise ValueError("CLI_ACCOUNT_SHAPE")
    # Official batch schema must bind the approved login, broker, currency and
    # environment before ANY historical command. cTID identity is supplied by
    # this job; accounts does not echo the principal, and no claim says it does.
    # Never inherit OAuth, GITHUB_TOKEN, GH_TOKEN or arbitrary Docker settings.
    child_env = {"PATH": os.defpath, "CTID": credentials[NAMES[0]],
        "PWD-FILE": "/auth/ctid.pwd", "ACCOUNT": credentials[NAMES[2]]}
    passed = 0
    exported = False
    identity = None
    removed = 0
    fitness_invocations = {}
    with tempfile.TemporaryDirectory(prefix="mxm-cli-private-", dir=temporary) as work:
        output = Path(work) / "results"
        output.mkdir(mode=0o700)
        with password_file(credentials[NAMES[1]], temporary) as pwd:
            for command in commands:
                name = "mxm-cli-" + uuid.uuid4().hex
                # Discard both streams: no unbounded buffering or accidental
                # parser-error/log leakage. Raw files remain private+ephemeral.
                try:
                    environment = dict(child_env)
                    authentication = command[0] == "accounts"
                    if authentication:
                        environment.pop("ACCOUNT") # listing needs cTID/password, not account selection
                    destination = (output / "account-validation.response").open("wb") if authentication else tempfile.TemporaryFile(mode="w+b")
                    with destination as stdout:
                        result = runner(docker_command(command, pwd, inputs, output, name),
                            env=environment, stdin=subprocess.DEVNULL, stdout=stdout,
                            stderr=subprocess.DEVNULL, timeout=3600, check=False)
                        if result.returncode == 0 and "--fitness" in command:
                            method = next(x.split("=", 1)[1] for x in command if x.startswith("--method="))
                            count = conserve_common_book_fitness(stdout, output / (method + "-common-book-fitness.jsonl"))
                            if not count:
                                raise ValueError("CLI_OFFICIAL_CUSTOM_FITNESS_INVOCATION_NOT_DEMONSTRATED")
                            fitness_invocations[method] = count
                    if result.returncode != 0:
                        break
                    if authentication:
                        identity = validate_accounts((output / "account-validation.response").read_bytes(), credentials[NAMES[2]])
                    passed += 1
                except (OSError, subprocess.SubprocessError):
                    break
                finally:
                    # Never archive the authentication response, including on
                    # error; only the semantic booleans may leave this scope.
                    (output / "account-validation.response").unlink(missing_ok=True)
                    remove_and_verify(name, cleaner)
                    removed += 1
            if exporter is not None:
                # Exporter receives private results only while the temporary
                # area exists. No raw file can escape through the public result.
                exporter(output, credentials[NAMES[1]])
                exported = True
    return {"Schema": "MXM_CLI_EXECUTION_STATUS_V1", "CommandsCompleted": passed,
        "HistoricalCommandsCompleted": max(0, passed-1), "ExpectedHistoricalCommands": len(commands)-1,
        "ReadOnlyAuthenticationCommandCompleted": passed>0,
        "AccountSemanticBinding": identity, "ContainerAbsenceVerifiedCount": removed,
        "CredentialAuthorityReadOnly": False, "AuthenticationResponseArchived": False,
        "CustomFitnessInvocationReceipts": fitness_invocations,
        "ExpectedCommands": len(commands), "RawOutputPublished": False,
        "EncryptedResultsExported": exported,
        "NativeCriteriaAndMonteCarloRepresentInternalBook": False,
        "OrdersRequested": 0, "CloudActivated": False, "EconomicQualification": False}


def seal_results(results, password, public_key, run_id, destination, extra_secrets=()):
    import base64
    import io
    import urllib.parse
    import zipfile
    from .custody import seal_new
    forbidden = []
    for secret in (password, *extra_secrets):
        raw = secret.encode("utf-8")
        forbidden.extend((raw, base64.b64encode(raw), urllib.parse.quote(secret, safe="").encode(),
                          json.dumps(secret, ensure_ascii=True)[1:-1].encode(), raw.hex().encode()))
    def inspect(data, name):
        if "account-validation" in name or any(value in data for value in forbidden):
            raise ValueError("CLI_PASSWORD_FOUND_IN_PRIVATE_RESULT_EXPORT_ABORTED")
        # Authentication material is forbidden even in encrypted research.
        # Inspect structured result keys; keep original monetary bytes intact.
        blocked = re.compile(rb'"(?:password|access_token|refresh_token|client_secret|authorization|accessToken|refreshToken|clientSecret)"\s*:', re.I)
        if blocked.search(data):
            raise ValueError("CLI_AUTHENTICATION_MATERIAL_EXPORT_FORBIDDEN")
        if zipfile.is_zipfile(io.BytesIO(data)):
            with zipfile.ZipFile(io.BytesIO(data)) as inner:
                for member in inner.infolist():
                    if not member.is_dir():
                        inspect(inner.read(member), member.filename)

    archive = io.BytesIO()
    with zipfile.ZipFile(archive, "w", compression=zipfile.ZIP_DEFLATED) as zipped:
        for path in sorted(Path(results).rglob("*")):
            if path.is_symlink():
                raise ValueError("CLI_RESULT_SYMLINK")
            if not path.is_file():
                continue
            data = path.read_bytes()
            inspect(data, path.name)
            zipped.writestr(path.relative_to(results).as_posix(), data)
    envelope = seal_new(archive.getvalue(), public_key, run_id)
    destination = Path(destination)
    destination.parent.mkdir(parents=True, exist_ok=True)
    destination.write_bytes(envelope)


def authenticated_main(inputs, binding, recipient, output, temporary):
    """Not invoked by any active workflow. Protected activation requires audit."""
    from .custody_new import checked_public
    approved = os.environ.get("MXM_CLI_AUDITED_SOURCE_SHA", "")
    if not re.fullmatch(r"[0-9a-f]{40}", approved) or approved != os.environ.get("GITHUB_SHA"):
        raise ValueError("CLI_INDEPENDENTLY_AUDITED_SOURCE_BINDING_REQUIRED")
    verify_audited_checkout(ROOT, approved, os.environ["GITHUB_REPOSITORY"], os.environ)
    metadata = metadata_receipt(os.environ["GITHUB_REPOSITORY"], os.environ["GH_TOKEN"])
    require_protection_metadata(metadata)
    plan = json.loads((ROOT / "research/cli-historical-plan-v1.json").read_text())
    manifest = json.loads(Path(binding).read_text())
    if (set(manifest) != {"SourceRevision", "InputsSha256", "PlanSha256"} or manifest["SourceRevision"] != approved
            or manifest["PlanSha256"] != sha(ROOT / "research/cli-historical-plan-v1.json")):
        raise ValueError("CLI_BUILD_SOURCE_BINDING")
    run = os.environ["GITHUB_RUN_ID"]
    public = checked_public(Path(recipient), run)
    credentials = {name: os.environ.pop(name, "") for name in NAMES}
    receipt = execute(plan, inputs, manifest["InputsSha256"], credentials, temporary,
        exporter=lambda results, password: seal_results(results, password, public, run,
            Path(output) / "cli-results.sealed", extra_secrets=(credentials[NAMES[0]], credentials[NAMES[2]])))
    credentials.clear()
    (Path(output) / "execution-status.json").write_text(json.dumps(receipt, indent=2) + "\n")
    if receipt["CommandsCompleted"] != receipt["ExpectedCommands"]:
        raise ValueError("CLI_HISTORICAL_CAPABILITIES_NOT_COMPLETED")
    return receipt


def conserve_results(directory, output):
    import zipfile
    from . import owner_terminal_ciphertext_custody as custody
    run = os.environ["GITHUB_RUN_ID"]
    source = Path(directory) / "cli-results.sealed"
    envelope = json.loads(source.read_text())
    if set(envelope) != {"version", "namespace", "workflowRunId", "recipient", "wrapped", "nonce", "ciphertext"} or (
            envelope["version"] != 2 or envelope["namespace"] != "MXM_NEW_PEPPERSTONE_READ_ONLY_SOURCE" or
            envelope["workflowRunId"] != run):
        raise ValueError("CLI_CUSTODY_RUN_BOUND_ENVELOPE_REQUIRED")
    release = custody.validate_release(custody.api("releases/467685775"))
    with tempfile.TemporaryDirectory(prefix="mxm-cli-ciphertext-") as work:
        archive = Path(work) / f"cli-{run}-historical-results-encrypted.zip"
        with zipfile.ZipFile(archive, "w", compression=zipfile.ZIP_STORED) as zipped:
            zipped.writestr(zipfile.ZipInfo("cli-results.sealed", date_time=(1980, 1, 1, 0, 0, 0)), source.read_bytes())
        asset = custody.upload(archive, release["id"])
        digest = hashlib.sha256()
        count = custody.remote_readback(asset, digest)
        if count != archive.stat().st_size or digest.hexdigest() != sha(archive):
            raise ValueError("CLI_CUSTODY_REMOTE_READBACK_MISMATCH")
    custody.validate_release(custody.api("releases/467685775"))
    receipt = {"Schema": "MXM_CLI_ENCRYPTED_RESULT_CUSTODY_V1", "Run": run, "Asset": asset,
        "OriginalCiphertextZipReadback": True, "PrivateKeyRead": False, "Decrypted": False,
        "SemanticRestorationPerformed": False, "ExistingReleaseRemainsDraft": True}
    Path(output).parent.mkdir(parents=True, exist_ok=True)
    Path(output).write_text(json.dumps(receipt, indent=2) + "\n")


def metadata_receipt(repository, token):
    """Metadata-only proof; no secrets endpoint, values or authentication."""
    import urllib.error
    import urllib.request
    result = {"Schema": "MXM_CLI_PREPARATION_METADATA_V1", "Repository": repository,
        "Environment": ENVIRONMENT, "SecretNames": list(NAMES), "RealAuthenticationEnabled": False}
    for name, suffix in (("EnvironmentReadback", "environments/" + ENVIRONMENT),
                         ("BranchPolicies", "environments/" + ENVIRONMENT + "/deployment-branch-policies"),
                         ("MainReadback", "branches/main")):
        request = urllib.request.Request(f"https://api.github.com/repos/{repository}/{suffix}",
            headers={"Authorization": "Bearer " + token, "Accept": "application/vnd.github+json"})
        try:
            with urllib.request.urlopen(request, timeout=30) as response:
                body = json.load(response)
            if name == "EnvironmentReadback":
                result[name] = {k: body.get(k) for k in
                    ("id", "name", "protection_rules", "deployment_branch_policy", "can_admins_bypass")}
            elif name == "BranchPolicies":
                result[name] = {"total_count": body["total_count"], "rules": [
                    {k: row[k] for k in ("name", "type")} for row in body["branch_policies"]]}
            else:
                result[name] = {"sha": body["commit"]["sha"], "protected": body["protected"]}
        except urllib.error.HTTPError as error:
            result[name] = {"HttpStatus": error.code}
    return result


def require_protection_metadata(metadata):
    environment = metadata.get("EnvironmentReadback", {})
    reviewers = [r for r in environment.get("protection_rules", []) if r.get("type") == "required_reviewers"]
    if not (environment.get("id") == 29442408806 and environment.get("name") == ENVIRONMENT and
            environment.get("can_admins_bypass") is False and
            environment.get("deployment_branch_policy") == {"protected_branches": False, "custom_branch_policies": True} and
            len(reviewers) == 1 and reviewers[0].get("prevent_self_review") is False and
            [(r.get("type"), r.get("reviewer", {}).get("id")) for r in reviewers[0].get("reviewers", [])] == [("User", 322088485)] and
            metadata.get("BranchPolicies") == {"total_count": 1, "rules": [{"name": "main", "type": "branch"}]} and
            metadata.get("MainReadback", {}).get("protected") is True):
        raise ValueError("CLI_ACTUAL_ENVIRONMENT_PROTECTIONS_NOT_VERIFIED")
    # Exact required-status/PR/admin rules still receive independent admin audit;
    # the non-admin Actions token does not falsely certify those hidden details.


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("stage", choices=("plan", "metadata", "dummy-container", "execute", "conserve"))
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--inputs", type=Path)
    parser.add_argument("--binding", type=Path)
    parser.add_argument("--recipient", type=Path)
    parser.add_argument("--temporary", type=Path)
    args = parser.parse_args()
    if args.stage == "dummy-container":
        try:
            dummy_container(args.output)
        except Exception:
            print("CLI_REAL_CONTAINER_DUMMY_VALIDATION_FAILED_DETAILS_WITHHELD")
            raise SystemExit(1)
        print("CLI_REAL_CONTAINER_DUMMY_VALIDATION_COMPLETE_NO_AUTHENTICATION")
        return
    if args.stage in ("execute", "conserve"):
        try:
            if args.stage == "execute":
                authenticated_main(args.inputs, args.binding, args.recipient, args.output, args.temporary)
            else:
                conserve_results(args.inputs, args.output)
        except Exception:
            print("CLI_PROTECTED_OPERATION_FAILED_DETAILS_WITHHELD")
            raise SystemExit(1)
        print("CLI_PROTECTED_OPERATION_COMPLETE")
        return
    if args.stage == "metadata":
        result = metadata_receipt(os.environ["GITHUB_REPOSITORY"], os.environ["GH_TOKEN"])
    else:
        plan = json.loads((ROOT / "research/cli-historical-plan-v1.json").read_text())
        result = {"Schema": "MXM_CLI_DUMMY_PREPARATION_V1", "Image": IMAGE,
            "Commands": plan_commands(plan), "CredentialsRead": False, "BrokerRequests": 0,
            "AuthenticationAttempted": False, "Orders": 0, "CloudActivated": False}
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, indent=2) + "\n")


if __name__ == "__main__":
    main()
