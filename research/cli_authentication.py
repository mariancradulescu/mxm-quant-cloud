"""GitHub-native CLI authentication control plane, no broker write operation.

No repository variable, browser runtime, Work API, cBot or external package.
Only existing GitHub code/PR operations are needed to register/submit requests;
the actual environment retains its indispensable personal OWNER approval.
"""
import argparse
import base64
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
import urllib.error
import urllib.parse
import urllib.request
from .cli_secure_research import IMAGE, NAMES, password_file, metadata_receipt, require_protection_metadata
from .cli_security_contracts import inspect_cli_account_response, empty_account_evidence, require_safe_account_evidence, remove_and_verify

ROOT = Path(__file__).resolve().parents[1]
REPO = "mariancradulescu/mxm-quant-cloud"
WORKFLOW = ".github/workflows/owner-cli-authentication.yml"
PROFILE = "research/cli-authentication-v1.json"
REGISTRY = "ops/cli-authentication/approved-versions.json"
TRUSTED = ("research/__init__.py", "research/cli_authentication.py", "research/cli_secure_research.py",
           "research/cli_security_contracts.py", PROFILE, WORKFLOW)
SHA = re.compile(r"[0-9a-f]{40}")
IDENTIFIER = re.compile(r"[a-z0-9][a-z0-9-]{0,79}")
DIAGNOSTIC_SIGNALS = frozenset(("USAGE_REJECTED", "CREDENTIALS_REJECTED", "ACCOUNT_SELECTION_REQUIRED",
    "ACCOUNT_NOT_FOUND", "PASSWORD_FILE_MISSING", "MISSING_AUTH_OPTION", "TRANSPORT_FAILURE",
    "SECOND_FACTOR_REQUIRED", "SIGNED_IN_OBSERVED", "LOGIN_ATTEMPT_OBSERVED", "NATIVE_EXCEPTION_OBSERVED"))


def load_json(data):
    def unique(pairs):
        result = {}
        for key, value in pairs:
            if key in result:
                raise ValueError("CLI_CONTROL_DUPLICATE_FIELD")
            result[key] = value
        return result
    return json.loads(data, object_pairs_hook=unique)


def sha256(data):
    return hashlib.sha256(data).hexdigest()


def fingerprint(files):
    if set(files) != set(TRUSTED):
        raise ValueError("CLI_TRUSTED_CODE_CLOSURE")
    hashes = {path: sha256(files[path]) for path in sorted(files)}
    return {"Files": hashes, "Sha256": sha256(json.dumps(hashes, sort_keys=True, separators=(",", ":")).encode())}


def local_fingerprint(root=ROOT):
    if any((root / p).is_symlink() for p in TRUSTED):
        raise ValueError("CLI_TRUSTED_SOURCE_SYMLINK")
    return fingerprint({p: (root / p).read_bytes() for p in TRUSTED})


class ApiFailure(ValueError):
    def __init__(self, status):
        super().__init__("CLI_GITHUB_OPERATION_REFUSED")
        self.status = status


class Api:
    def __init__(self, token):
        self.token = token

    def request(self, suffix, method="GET", body=None, absent=False):
        request = urllib.request.Request("https://api.github.com/repos/" + REPO + "/" + suffix,
            method=method, data=None if body is None else json.dumps(body).encode(),
            headers={"Authorization": "Bearer " + self.token, "Accept": "application/vnd.github+json",
                     "Content-Type": "application/json", "X-GitHub-Api-Version": "2022-11-28"})
        try:
            with urllib.request.urlopen(request, timeout=30) as response:
                return json.load(response)
        except urllib.error.HTTPError as error:
            if absent and error.code == 404:
                return None
            raise ApiFailure(error.code) from None

    def file(self, path, revision):
        body = self.request("contents/" + urllib.parse.quote(path, safe="/") + "?ref=" + revision)
        if body.get("encoding") != "base64":
            raise ValueError("CLI_SOURCE_ENCODING")
        return base64.b64decode(body["content"])


def event_guard(env):
    if (env.get("GITHUB_REPOSITORY") != REPO or env.get("GITHUB_EVENT_NAME") != "push"
        or env.get("GITHUB_REF") != "refs/heads/main" or env.get("GITHUB_ACTOR_ID") != "322088485"
        or env.get("GITHUB_RUN_ATTEMPT") != "1" or not SHA.fullmatch(env.get("GITHUB_SHA", ""))
        or env.get("GITHUB_WORKFLOW_REF") != REPO + "/" + WORKFLOW + "@refs/heads/main"
        or env.get("GITHUB_WORKFLOW_SHA") != env["GITHUB_SHA"]):
        raise ValueError("CLI_OWNER_MAIN_FIRST_ATTEMPT_REQUIRED")


def registry_approval(registry, request, digest):
    if set(registry) != {"Schema", "Approvals"} or registry["Schema"] != "MXM_CLI_APPROVED_VERSIONS_V1":
        raise ValueError("CLI_APPROVAL_REGISTRY_SCHEMA")
    matches = [r for r in registry["Approvals"] if r.get("Id") == request["ApprovalId"]]
    if len(matches) != 1:
        raise ValueError("CLI_EXPLICIT_OWNER_AUDIT_ACCEPTANCE_MISSING")
    row = matches[0]
    if (set(row) != {"Id", "SourceRevision", "CodeSha256", "Capability", "Decision", "AuditReference"}
        or row["SourceRevision"] != request["SourceRevision"] or row["CodeSha256"] != digest
        or row["Capability"] != "AUTHENTICATE_ONLY"
        or row["Decision"] != "OWNER_ACCEPTS_INDEPENDENT_CLI_AUDIT"
        or not isinstance(row["AuditReference"], str) or not row["AuditReference"].strip()):
        raise ValueError("CLI_APPROVED_CODE_OR_CAPABILITY_MISMATCH")
    return sha256(json.dumps(row, sort_keys=True, separators=(",", ":")).encode())


def validate_request(request, path):
    if (set(request) != {"Schema", "RequestId", "Operation", "SourceRevision", "ApprovalId"}
        or request["Schema"] != "MXM_CLI_AUTHENTICATION_REQUEST_V1"
        or not isinstance(request["RequestId"], str) or not IDENTIFIER.fullmatch(request["RequestId"])
        or path != "ops/cli-authentication/requests/" + request["RequestId"] + ".json"
        or not SHA.fullmatch(request["SourceRevision"])
        or request["Operation"] not in ("AUTHENTICATE_ONLY", "DUMMY_AUTHENTICATE_ONLY")
        or (request["Operation"] == "DUMMY_AUTHENTICATE_ONLY" and request["ApprovalId"] is not None)
        or (request["Operation"] == "AUTHENTICATE_ONLY" and
            (not isinstance(request["ApprovalId"], str) or not IDENTIFIER.fullmatch(request["ApprovalId"])))):
        raise ValueError("CLI_CLOSED_AUTHENTICATION_REQUEST_REQUIRED")


def admit(request, path, registry, env, api, current_fingerprint):
    event_guard(env)
    validate_request(request, path)
    source = request["SourceRevision"]
    source_fingerprint = fingerprint({p: api.file(p, source) for p in TRUSTED})
    if source_fingerprint != current_fingerprint:
        raise ValueError("CLI_EXECUTED_WORKFLOW_OR_SOURCE_DIFFERS_FROM_AUDITED_VERSION")
    comparison = api.request("compare/" + source + "..." + env["GITHUB_SHA"])
    if comparison.get("status") not in ("ahead", "identical") or comparison.get("behind_by") != 0:
        raise ValueError("CLI_APPROVED_SOURCE_NOT_ANCESTOR")
    runs = api.request("actions/runs?head_sha=" + source + "&event=push&per_page=100")["workflow_runs"]
    for required in (".github/workflows/verify.yml", WORKFLOW):
        if not any(r.get("path") == required and r.get("head_sha") == source and r.get("head_branch") == "main" and r.get("conclusion") == "success" for r in runs):
            raise ValueError("CLI_SOURCE_VALIDATION_NOT_SUCCESSFUL")
    approval = None
    if request["Operation"] == "AUTHENTICATE_ONLY":
        approval = registry_approval(registry, request, source_fingerprint["Sha256"])
    return {"Schema": "MXM_CLI_AUTHENTICATION_ADMISSION_V1", "Authorized": True,
        "Request": request, "RequestSha256": sha256(json.dumps(request, sort_keys=True).encode()),
        "ExecutionRevision": env["GITHUB_SHA"], "SourceFingerprint": source_fingerprint,
        "ApprovalSha256": approval, "BrokerRequests": 0, "CredentialsRead": False}


def prepare(output):
    output.mkdir(parents=True, exist_ok=True)
    profile = load_json((ROOT / PROFILE).read_bytes())
    if profile["Image"] != IMAGE or profile["Workflow"] != WORKFLOW or profile["Capability"] != "AUTHENTICATE_ONLY":
        raise ValueError("CLI_AUTHENTICATION_PROFILE_DRIFT")
    manifest = {"Schema": "MXM_CLI_AUTHENTICATION_AUDIT_PACKAGE_V1", "SourceRevision": os.environ["GITHUB_SHA"],
        "Code": local_fingerprint(), "Profile": profile,
        "ApprovalRegistry": load_json((ROOT / REGISTRY).read_bytes()), "ActualAuthenticationPerformed": False}
    (output / "audit-package.json").write_text(json.dumps(manifest, indent=2) + "\n")


def preflight(output):
    output.mkdir(parents=True, exist_ok=True)
    event = load_json(Path(os.environ["GITHUB_EVENT_PATH"]).read_bytes())
    if os.environ.get("GITHUB_EVENT_NAME") != "push":
        return {"Authorized": False, "Reason": "CREDENTIAL_FREE_PREPARATION_ONLY"}
    before = event.get("before", "")
    if not SHA.fullmatch(before):
        raise ValueError("CLI_EVENT_PARENT_REQUIRED")
    changed = subprocess.check_output(["git", "diff", "--name-status", before, os.environ["GITHUB_SHA"]], text=True).splitlines()
    requests = [r for r in changed if "\tops/cli-authentication/requests/" in r and r.endswith(".json")]
    if not requests:
        return {"Authorized": False, "Reason": "NO_AUTHENTICATION_REQUEST_ADDED"}
    if len(changed) != 1 or len(requests) != 1 or not requests[0].startswith("A\t"):
        raise ValueError("CLI_SINGLE_APPEND_ONLY_REQUEST_COMMIT_REQUIRED")
    path = requests[0].split("\t", 1)[1]
    request = load_json((ROOT / path).read_bytes())
    token = os.environ["GH_TOKEN"]
    result = admit(request, path, load_json((ROOT / REGISTRY).read_bytes()), os.environ, Api(token), local_fingerprint())
    metadata = metadata_receipt(REPO, token)
    require_protection_metadata(metadata)
    (output / "actual-protections.json").write_text(json.dumps(metadata, indent=2) + "\n")
    return result


def docker_auth_command(password, name, dummy=False, ctid=None, account=None):
    uid, gid = os.getuid(), os.getgid()
    command = ["docker", "run", "--rm", "--name", name, "--user", f"{uid}:{gid}", "--read-only",
        "--cap-drop=ALL", "--security-opt=no-new-privileges", "--pids-limit=512",
        "--tmpfs=/tmp:rw,noexec,nosuid,size=1g", f"--tmpfs=/root:rw,nosuid,size=2g,uid={uid},gid={gid},mode=0700",
        "--mount", f"type=bind,src={password},dst=/auth/ctid.pwd,readonly"]
    if dummy:
        # New mount-only authentication plumbing proof; no network or CLI login.
        command += ["--network=none", "--entrypoint", "/bin/sh", IMAGE, "-c",
            'test -r /auth/ctid.pwd && test "$(stat -c %a /auth/ctid.pwd)" = 600 && '
            'test -z "${ACCOUNT-}" && printf \'{"accounts":[{"traderLogin":123456,"brokerName":"Pepperstone","depositCurrency":"EUR","environment":"live"}]}\'']
    else:
        if not isinstance(ctid, str) or not ctid or any(c in ctid for c in "\r\n\0"):
            raise ValueError("CLI_EXPLICIT_IDENTITY_REQUIRED")
        if not isinstance(account, str) or not account.isascii() or not account.isdigit():
            raise ValueError("CLI_APPROVED_TRADING_LOGIN_REQUIRED")
        # Documented shell route; batch accounts fails before authentication on
        # the pinned official Docker and native Linux builds. No arbitrary verb,
        # command, environment option, input mount or cBot is accepted. Shell
        # startup selects only the approved host-side login and fixed broker.
        command += [IMAGE, "accounts", "-q", "--ctid=" + ctid, "--pwd-file=/auth/ctid.pwd",
            "--account=" + account, "--broker=Pepperstone"]
    return command


def authentication_diagnostic(stdout, stderr, exit_code):
    """Publish only fixed signal names and a numeric exit, never error text.

    On the demonstrated shell build invalid credentials use exit 1 and a
    different message than batch exit 81. Capture both streams privately.
    """
    raw = (stdout + b"\n" + stderr).lower()
    signals = set()
    patterns = {
        "USAGE_REJECTED": (b"usage:", b"algo file is not specified"),
        "CREDENTIALS_REJECTED": (b"invalid credentials", b"invalid ctid or password", b"invalid username or password"),
        "ACCOUNT_SELECTION_REQUIRED": (b"specify --account", b"specify an account", b"multiple accounts", b"select an account", b"no account selected"),
        "ACCOUNT_NOT_FOUND": (b"account cannot be found", b"account not found", b"account is not found"),
        "PASSWORD_FILE_MISSING": (b"password file not found",),
        "MISSING_AUTH_OPTION": (b"missing --ctid", b"missing --password or --pwd-file"),
        "TRANSPORT_FAILURE": (b"failed to connect", b"socketexception", b"connection refused", b"ssl connection could not be established"),
        "SECOND_FACTOR_REQUIRED": (b"two-factor", b"two factor", b"2fa required", b"verification required"),
        "SIGNED_IN_OBSERVED": (b"logged in.", b"logged in successfully", b"connected as "),
        "LOGIN_ATTEMPT_OBSERVED": (b"connecting as ",),
        "NATIVE_EXCEPTION_OBSERVED": (b"unhandled exception", b"system.formatexception"),
    }
    for code, values in patterns.items():
        if any(value in raw for value in values):
            signals.add(code)
    if exit_code == 81:
        signals.add("CREDENTIALS_REJECTED")
    if exit_code == 82:
        signals.add("ACCOUNT_NOT_FOUND")
    return {"ExitCode": exit_code, "Signals": sorted(signals)}


def diagnostic_outcome(diagnostic):
    signals = set(diagnostic["Signals"])
    for code, outcome in (("USAGE_REJECTED", "CLI_USAGE_REJECTED"),
            ("CREDENTIALS_REJECTED", "CREDENTIALS_REJECTED"),
            ("ACCOUNT_SELECTION_REQUIRED", "CLI_ACCOUNT_SELECTION_REQUIRED"),
            ("ACCOUNT_NOT_FOUND", "CLI_APPROVED_ACCOUNT_NOT_FOUND"),
            ("PASSWORD_FILE_MISSING", "CLI_PASSWORD_FILE_ERROR"),
            ("MISSING_AUTH_OPTION", "CLI_MISSING_AUTH_OPTION"),
            ("TRANSPORT_FAILURE", "CLI_CONNECTION_FAILED"),
            ("SECOND_FACTOR_REQUIRED", "CLI_SECOND_FACTOR_REQUIRED")):
        if code in signals:
            return outcome
    return "CLI_AUTHENTICATION_FAILED"


def execute_authentication(credentials, temporary, run, dummy=False, runner=subprocess.run, cleaner=subprocess.run):
    if not run.isdigit() or int(run) <= 0 or Path(temporary).resolve().is_relative_to(ROOT):
        raise ValueError("CLI_AUTHENTICATION_PRIVATE_CONTEXT_REQUIRED")
    if set(credentials) != set(NAMES) or any(not isinstance(credentials[n], str) or not credentials[n]
        or any(c in credentials[n] for c in "\r\n\0") for n in NAMES) or not credentials[NAMES[2]].isdigit():
        raise ValueError("CLI_AUTHENTICATION_CREDENTIALS_MISSING_OR_INVALID")
    receipt = {"Schema": "MXM_CLI_AUTHENTICATION_RESULT_V4", "Outcome": "NOT_STARTED", "Run": run,
        "Dummy": dummy, "RealCredentialsUsed": not dummy, "CliExitSuccess": False,
        "IdentityVerified": False, "ContainerAbsenceVerified": False, "TemporaryPasswordRemoved": False,
        "BrokerRequests": 0 if dummy else None, "AccountListingCommands": 0 if dummy else 1, "CbotLoaded": False, "Orders": 0, "CloudActivated": False,
        "CredentialAuthorityReadOnly": False, "RawResponsePublished": False, "PrincipalEchoVerified": False,
        "CliDiagnostic": {"ExitCode": None, "Signals": []}, "AccountCheck": empty_account_evidence()}
    name = "mxm-cli-auth-" + run + "-1"
    child_env = {"PATH": os.defpath}
    with password_file(credentials[NAMES[1]], temporary) as pwd:
        try:
            with tempfile.TemporaryFile(mode="w+b", dir=temporary) as stream, tempfile.TemporaryFile(mode="w+b", dir=temporary) as errors:
                result = runner(docker_auth_command(pwd, name, dummy, credentials[NAMES[0]], credentials[NAMES[2]]), env=child_env,
                    stdin=subprocess.DEVNULL, stdout=stream, stderr=errors, timeout=60, check=False)
                stream.seek(0); errors.seek(0)
                stdout, stderr = stream.read(8 * 1024 * 1024), errors.read(8 * 1024 * 1024)
                receipt["CliDiagnostic"] = authentication_diagnostic(stdout, stderr, result.returncode)
                receipt["CliExitSuccess"] = result.returncode == 0
                if result.returncode == 0:
                    receipt["AccountCheck"] = inspect_cli_account_response(stdout, credentials[NAMES[2]])
                    if not receipt["AccountCheck"]["Verified"]:
                        raise ValueError("CLI_ACCOUNT_NOT_VERIFIED")
                    receipt["IdentityVerified"] = True
                    receipt["Outcome"] = "DUMMY_IDENTITY_VERIFIED" if dummy else "AUTHENTICATED_APPROVED_IDENTITY"
                else:
                    receipt["Outcome"] = diagnostic_outcome(receipt["CliDiagnostic"])
        except ValueError:
            receipt["Outcome"] = "ACCOUNT_SCHEMA_OR_IDENTITY_NOT_VERIFIED"
        except subprocess.TimeoutExpired:
            receipt["Outcome"] = "CLI_AUTHENTICATION_TIMEOUT"
        except (OSError, subprocess.SubprocessError):
            receipt["Outcome"] = "CLI_PROCESS_FAILED_DETAILS_WITHHELD"
        finally:
            try:
                receipt["ContainerAbsenceVerified"] = remove_and_verify(name, cleaner)
            except Exception:
                receipt["Outcome"] = "CONTAINER_ABSENCE_NOT_VERIFIED"
    receipt["TemporaryPasswordRemoved"] = not pwd.exists()
    return receipt


def runtime(admission, temporary, dummy=False):
    event_guard(os.environ)
    if (admission.get("Authorized") is not True or admission["ExecutionRevision"] != os.environ["GITHUB_SHA"]
        or local_fingerprint() != admission["SourceFingerprint"]
        or subprocess.check_output(["git", "rev-parse", "HEAD"], text=True).strip() != admission["Request"]["SourceRevision"]
        or admission["Request"]["Operation"] != ("DUMMY_AUTHENTICATE_ONLY" if dummy else "AUTHENTICATE_ONLY")):
        raise ValueError("CLI_AUTHENTICATION_RUNTIME_BINDING_REQUIRED")
    if not dummy:
        token = os.environ["GH_TOKEN"]
        require_protection_metadata(metadata_receipt(REPO, token))
        # A revocation after admission, including while waiting for OWNER,
        # prevents execution; the frozen code itself is unchanged.
        latest = load_json(Api(token).file(REGISTRY, "main"))
        if registry_approval(latest, admission["Request"], admission["SourceFingerprint"]["Sha256"]) != admission["ApprovalSha256"]:
            raise ValueError("CLI_CODE_APPROVAL_CHANGED_OR_REVOKED")
    credentials = dict(zip(NAMES, ("dummy@example.invalid", "MXM_AUTHENTICATION_DUMMY", "123456"))) if dummy else {
        name: os.environ.pop(name, "") for name in NAMES}
    try:
        result = execute_authentication(credentials, temporary, os.environ["GITHUB_RUN_ID"], dummy)
    finally:
        credentials.clear()
    result.update({"RequestId": admission["Request"]["RequestId"], "SourceRevision": admission["Request"]["SourceRevision"],
        "ExecutionRevision": admission["ExecutionRevision"], "CodeSha256": admission["SourceFingerprint"]["Sha256"]})
    return result


def publish(result, token):
    # Only this closed, safe receipt crosses into a contents-write job.
    expected = {"Schema", "Outcome", "Run", "Dummy", "RealCredentialsUsed", "CliExitSuccess", "IdentityVerified",
        "ContainerAbsenceVerified", "TemporaryPasswordRemoved", "BrokerRequests", "AccountListingCommands", "CbotLoaded", "Orders", "CloudActivated",
        "CredentialAuthorityReadOnly", "RawResponsePublished", "PrincipalEchoVerified", "CliDiagnostic", "AccountCheck", "RequestId", "SourceRevision", "ExecutionRevision", "CodeSha256"}
    outcomes = {"DUMMY_IDENTITY_VERIFIED", "AUTHENTICATED_APPROVED_IDENTITY", "CREDENTIALS_REJECTED", "CLI_AUTHENTICATION_FAILED",
        "ACCOUNT_SCHEMA_OR_IDENTITY_NOT_VERIFIED", "CLI_AUTHENTICATION_TIMEOUT", "CLI_PROCESS_FAILED_DETAILS_WITHHELD",
        "CONTAINER_ABSENCE_NOT_VERIFIED", "CLI_USAGE_REJECTED", "CLI_CONNECTION_FAILED",
        "CLI_ACCOUNT_SELECTION_REQUIRED", "CLI_APPROVED_ACCOUNT_NOT_FOUND", "CLI_PASSWORD_FILE_ERROR",
        "CLI_MISSING_AUTH_OPTION", "CLI_SECOND_FACTOR_REQUIRED"}
    diagnostic = result.get("CliDiagnostic", {})
    require_safe_account_evidence(result.get("AccountCheck"))
    if result.get("IdentityVerified") is True and (result["AccountCheck"]["Verified"] is not True or result.get("CliExitSuccess") is not True):
        raise ValueError("CLI_SAFE_ACCOUNT_EVIDENCE_REQUIRED")
    if (not isinstance(diagnostic, dict) or set(diagnostic) != {"ExitCode", "Signals"}
        or not (diagnostic["ExitCode"] is None or (type(diagnostic["ExitCode"]) is int and -255 <= diagnostic["ExitCode"] <= 65535))
        or not isinstance(diagnostic["Signals"], list) or not all(type(v) is str and v in DIAGNOSTIC_SIGNALS for v in diagnostic["Signals"])
        or diagnostic["Signals"] != sorted(set(diagnostic["Signals"]))):
        raise ValueError("CLI_SAFE_DIAGNOSTIC_REQUIRED")
    if (set(result) != expected or result["Schema"] != "MXM_CLI_AUTHENTICATION_RESULT_V4" or result["Outcome"] not in outcomes
        or not IDENTIFIER.fullmatch(result["RequestId"]) or not result["Run"].isdigit()
        or any(not SHA.fullmatch(result[k]) for k in ("SourceRevision", "ExecutionRevision"))
        or not re.fullmatch(r"[0-9a-f]{64}", result["CodeSha256"])
        or any(result[k] is not False for k in ("CbotLoaded", "CloudActivated", "CredentialAuthorityReadOnly", "RawResponsePublished", "PrincipalEchoVerified"))
        or type(result["Orders"]) is not int or result["Orders"] != 0
        or any(type(result[k]) is not bool for k in ("Dummy", "RealCredentialsUsed", "CliExitSuccess", "IdentityVerified",
            "ContainerAbsenceVerified", "TemporaryPasswordRemoved", "CbotLoaded", "CloudActivated", "CredentialAuthorityReadOnly", "RawResponsePublished", "PrincipalEchoVerified"))
        or result["RealCredentialsUsed"] != (not result["Dummy"])
        or result["BrokerRequests"] != (0 if result["Dummy"] else None)
        or type(result["AccountListingCommands"]) is not int or result["AccountListingCommands"] != (0 if result["Dummy"] else 1)):
        raise ValueError("CLI_SAFE_RESULT_RECEIPT_REQUIRED")
    api = Api(token)
    branch = "evidence/cli-authentication-results"
    path = "evidence/cli-authentication/" + result["RequestId"] + "/" + result["Run"] + "/status.json"
    text = json.dumps(result, indent=2) + "\n"
    for attempt in range(3):
        ref = api.request("git/ref/heads/" + branch, absent=True)
        parent = ref["object"]["sha"] if ref else result["ExecutionRevision"]
        commit = api.request("git/commits/" + parent)
        if ref and api.request("contents/" + path + "?ref=" + branch, absent=True) is not None:
            if api.file(path, parent) != text.encode():
                raise ValueError("CLI_EXISTING_RESULT_BYTES_DIFFER")
            return {"Commit": parent, "Path": path, "Sha256": sha256(text.encode()),
                    "RemoteBytesVerified": True, "AlreadyConserved": True}
        blob = api.request("git/blobs", "POST", {"content": text, "encoding": "utf-8"})
        tree = api.request("git/trees", "POST", {"base_tree": commit["tree"]["sha"],
            "tree": [{"path": path, "mode": "100644", "type": "blob", "sha": blob["sha"]}]})
        saved = api.request("git/commits", "POST", {"message": "Conserve sanitized CLI authentication result", "tree": tree["sha"], "parents": [parent]})
        try:
            if ref:
                api.request("git/refs/heads/" + branch, "PATCH", {"sha": saved["sha"], "force": False})
            else:
                api.request("git/refs", "POST", {"ref": "refs/heads/" + branch, "sha": saved["sha"]})
        except ApiFailure as error:
            if error.status in (409, 422) and attempt < 2:
                continue # Result publication only; never retry broker login.
            raise
        if api.file(path, saved["sha"]) != text.encode():
            raise ValueError("CLI_RESULT_REMOTE_READBACK_MISMATCH")
        return {"Commit": saved["sha"], "Path": path, "Sha256": sha256(text.encode()), "RemoteBytesVerified": True}
    raise ValueError("CLI_RESULT_PUBLICATION_CONTENTION")



def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("stage", choices=("prepare", "admit", "authenticate", "dummy", "cleanup", "publish"))
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--admission", type=Path)
    parser.add_argument("--temporary", type=Path)
    args = parser.parse_args()
    try:
        if args.stage == "prepare":
            prepare(args.output)
            return
        if args.stage == "admit":
            result = preflight(args.output)
            args.output.mkdir(parents=True, exist_ok=True)
            (args.output / "admission.json").write_text(json.dumps(result, indent=2) + "\n")
            with Path(os.environ["GITHUB_OUTPUT"]).open("a") as out:
                out.write("authorized=" + str(result["Authorized"]).lower() + "\n")
                if result["Authorized"]:
                    out.write("source=" + result["Request"]["SourceRevision"] + "\noperation=" + result["Request"]["Operation"] + "\n")
            return
        if args.stage == "cleanup":
            run = os.environ["GITHUB_RUN_ID"]
            if not run.isdigit():
                raise ValueError("CLI_RUN_REQUIRED")
            remove_and_verify("mxm-cli-auth-" + run + "-1")
            return
        if args.stage == "publish":
            result = publish(load_json((args.admission / "status.json").read_bytes()), os.environ["GH_TOKEN"])
            args.output.mkdir(parents=True, exist_ok=True)
            (args.output / "custody.json").write_text(json.dumps(result, indent=2) + "\n")
            return
        result = runtime(load_json((args.admission / "admission.json").read_bytes()), args.temporary, args.stage == "dummy")
        args.output.mkdir(parents=True, exist_ok=True)
        (args.output / "status.json").write_text(json.dumps(result, indent=2) + "\n")
        if not result["IdentityVerified"] or not result["ContainerAbsenceVerified"] or not result["TemporaryPasswordRemoved"]:
            raise ValueError("CLI_AUTHENTICATION_NOT_VERIFIED")
    except Exception as error:
        public_codes = {"CLI_SOURCE_VALIDATION_NOT_SUCCESSFUL", "CLI_SINGLE_APPEND_ONLY_REQUEST_COMMIT_REQUIRED",
            "CLI_EXPLICIT_OWNER_AUDIT_ACCEPTANCE_MISSING", "CLI_EXECUTED_WORKFLOW_OR_SOURCE_DIFFERS_FROM_AUDITED_VERSION",
            "CLI_APPROVED_CODE_OR_CAPABILITY_MISMATCH", "CLI_CODE_APPROVAL_CHANGED_OR_REVOKED",
            "CLI_AUTHENTICATION_CREDENTIALS_MISSING_OR_INVALID", "CLI_AUTHENTICATION_NOT_VERIFIED",
            "CLI_ACTUAL_ENVIRONMENT_PROTECTIONS_NOT_VERIFIED", "CLI_GITHUB_OPERATION_REFUSED"}
        print(str(error) if isinstance(error, ValueError) and str(error) in public_codes else
              "CLI_AUTHENTICATION_CONTROL_FAILED_DETAILS_WITHHELD")
        raise SystemExit(1)


if __name__ == "__main__":
    main()
