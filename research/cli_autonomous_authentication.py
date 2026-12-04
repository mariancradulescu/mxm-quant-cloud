"""Frozen-ref AUTHENTICATE_ONLY executor. No personal deployment approvals.

Native environment branch restrictions plus an active update/deletion ruleset
are the secret-release boundary. Mutable main only dispatches closed requests.
It cannot provide code, commands, account selection, artifacts or dependencies.
"""
import argparse
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import re
import subprocess
import time
import urllib.error
import urllib.parse
import urllib.request
from .cli_authentication import Api, ApiFailure, execute_authentication, load_json, publish, sha256
from .cli_secure_research import IMAGE, NAMES, metadata_receipt
from .cli_security_contracts import remove_and_verify

ROOT = Path(__file__).resolve().parents[1]
REPO = "mariancradulescu/mxm-quant-cloud"
BRANCH = "security/cli-authenticate-only-v4"
RULESET = "mxm-cli-authenticate-only-v4-immutable"
POLICY_ANCHOR = "research/cli-autonomous-native-policy.json"
ENVIRONMENT = "mxm-r3-ctrader-cli-v1"
WORKFLOW = ".github/workflows/owner-cli-autonomous-executor.yml"
ROUTER = ".github/workflows/owner-cli-autonomous-router.yml"
CONFIG = "ops/cli-autonomous-authentication/executor.json"
REQUESTS = "ops/cli-autonomous-authentication/requests/"
TRUSTED = ("research/__init__.py", "research/cli_authentication.py", "research/cli_secure_research.py",
           "research/cli_security_contracts.py", "research/cli_autonomous_authentication.py", WORKFLOW, POLICY_ANCHOR)
SHA = re.compile(r"[0-9a-f]{40}")
ID = re.compile(r"[a-z0-9][a-z0-9-]{0,79}")


class ControlApi(Api):
    def request(self, suffix, method="GET", body=None, absent=False):
        if not (method == "POST" and suffix == "actions/workflows/" + WORKFLOW.rsplit("/", 1)[1] + "/dispatches"):
            return super().request(suffix, method, body, absent)
        request = urllib.request.Request("https://api.github.com/repos/" + REPO + "/" + suffix,
            method=method, data=json.dumps(body).encode(),
            headers={"Authorization": "Bearer " + self.token, "Accept": "application/vnd.github+json",
                     "Content-Type": "application/json", "X-GitHub-Api-Version": "2022-11-28"})
        try:
            with urllib.request.urlopen(request, timeout=30) as response:
                if response.status != 204:
                    raise ValueError("CLI_DISPATCH_NOT_ACCEPTED")
        except urllib.error.HTTPError as error:
            raise ApiFailure(error.code) from None
        return {"DispatchAccepted": True}


def all_pages(api, path):
    rows = []
    page = 1
    while True:
        body = api.request(path + ("&" if "?" in path else "?") + f"per_page=100&page={page}")
        if not isinstance(body, list):
            raise ValueError("CLI_PUBLIC_POLICY_SCHEMA")
        rows.extend(body)
        if len(body) < 100:
            return rows
        page += 1


def code_fingerprint(root=ROOT):
    if any((root / p).is_symlink() for p in TRUSTED):
        raise ValueError("CLI_EXECUTOR_SYMLINK")
    hashes = {p: sha256((root / p).read_bytes()) for p in sorted(TRUSTED)}
    return {"Files": hashes, "Sha256": sha256(json.dumps(hashes, sort_keys=True, separators=(",", ":")).encode())}


def executor_context(env, *, require_closed_tree=True):
    revision = env.get("GITHUB_SHA", "")
    if (env.get("GITHUB_REPOSITORY") != REPO or env.get("GITHUB_EVENT_NAME") != "workflow_dispatch"
        or env.get("GITHUB_REF") != "refs/heads/" + BRANCH or not SHA.fullmatch(revision)
        or env.get("GITHUB_WORKFLOW_SHA") != revision or env.get("GITHUB_RUN_ATTEMPT") != "1"
        or env.get("GITHUB_WORKFLOW_REF") != REPO + "/" + WORKFLOW + "@refs/heads/" + BRANCH):
        raise ValueError("CLI_FROZEN_EXECUTOR_CONTEXT_REQUIRED")
    if require_closed_tree:
        head = subprocess.check_output(["git", "rev-parse", "HEAD"], text=True).strip()
        paths = subprocess.check_output(["git", "ls-tree", "-r", "--name-only", "HEAD"], text=True).splitlines()
        if head != revision or set(paths) != set(TRUSTED) or len(paths) != len(TRUSTED):
            raise ValueError("CLI_CLOSED_FROZEN_TREE_REQUIRED")
    return revision


def validate_request(row, request_id, revision):
    if (set(row) != {"Schema", "RequestId", "Operation", "ExecutorRevision"}
        or row["Schema"] != "MXM_CLI_AUTONOMOUS_REQUEST_V1"
        or not isinstance(row["RequestId"], str) or not ID.fullmatch(row["RequestId"])
        or row["RequestId"] != request_id or row["ExecutorRevision"] != revision
        or row["Operation"] not in ("AUTHENTICATE_ONLY", "DUMMY_AUTHENTICATE_ONLY")):
        raise ValueError("CLI_CLOSED_AUTONOMOUS_REQUEST_REQUIRED")


def policy_version(rule):
    # A timestamp here is GitHub's read-only resource update marker, not a
    # private history/version API certificate. Normalize equivalent UTC forms.
    keys = ("id", "name", "target", "source_type", "source", "enforcement", "conditions")
    result = {k: rule[k] for k in keys}
    result["rules"] = sorted(rule["rules"], key=lambda r: json.dumps(r, sort_keys=True))
    for key in ("created_at", "updated_at"):
        value = datetime.fromisoformat(rule[key].replace("Z", "+00:00"))
        if value.tzinfo is None:
            raise ValueError("CLI_NATIVE_POLICY_TIMEZONE_REQUIRED")
        result[key] = value.astimezone(timezone.utc).isoformat(timespec="microseconds")
    return result


def require_pinned_native_policy(rule, anchor):
    # GITHUB_TOKEN deliberately cannot read bypass_actors. The complete empty
    # list was actually read through authorized administration and is frozen in
    # this checkout. Do NOT infer an empty list from an omitted runtime field.
    try:
        version_matches = policy_version(rule) == policy_version(anchor)
    except (ValueError, KeyError, TypeError, AttributeError):
        version_matches = False
    if (anchor.get("bypass_actors") != [] or anchor.get("current_user_can_bypass") != "never"
        or anchor.get("source") != REPO or anchor.get("source_type") != "Repository"
        or rule.get("current_user_can_bypass") != "never"
        or ("bypass_actors" in rule and rule["bypass_actors"] != [])
        or not version_matches):
        raise ValueError("CLI_NATIVE_POLICY_PIN_CHANGED_OR_NOT_VERIFIED")


def require_autonomous_protection_metadata(metadata, revision, anchor=None):
    if anchor is None:
        anchor = load_json((ROOT / POLICY_ANCHOR).read_bytes())
    environment = metadata.get("EnvironmentReadback", {})
    rule = metadata.get("ExecutorRuleset", {})
    require_pinned_native_policy(rule, anchor)
    rule_id = rule.get("id")
    applied = metadata.get("ExecutorAppliedRules", [])
    required = {"update", "deletion", "non_fast_forward"}
    if not (environment.get("id") == 29442408806 and environment.get("name") == ENVIRONMENT
        and environment.get("can_admins_bypass") is False
        and environment.get("deployment_branch_policy") == {"protected_branches": False, "custom_branch_policies": True}
        and all(r.get("type") == "branch_policy" for r in environment.get("protection_rules", []))
        and metadata.get("BranchPolicies") == {"total_count": 1, "rules": [{"name": BRANCH, "type": "branch"}]}
        and metadata.get("MainReadback", {}).get("protected") is True
        and metadata.get("ExecutorRef", {}).get("object", {}).get("sha") == revision
        and rule.get("name") == RULESET and rule.get("target") == "branch" and rule.get("enforcement") == "active"
        and rule.get("conditions") == {"ref_name": {"include": ["refs/heads/" + BRANCH], "exclude": []}}
        and {r.get("type") for r in rule.get("rules", [])} == required
        and required <= {r.get("type") for r in applied if r.get("ruleset_id") == rule_id
            and r.get("ruleset_source") == REPO and r.get("ruleset_source_type") == "Repository"}):
        raise ValueError("CLI_AUTONOMOUS_NATIVE_PROTECTIONS_NOT_VERIFIED")


def protection_metadata(api, revision):
    result = metadata_receipt(REPO, api.token)
    result["Schema"] = "MXM_CLI_AUTONOMOUS_NATIVE_METADATA_V1"
    result.pop("RealAuthenticationEnabled", None)
    result["RealAuthenticationPerformedByMetadataRead"] = False
    result["ExecutorRef"] = api.request("git/ref/heads/" + BRANCH)
    rules = [r for r in all_pages(api, "rulesets?includes_parents=false") if r.get("name") == RULESET]
    result["ExecutorRuleset"] = api.request("rulesets/" + str(rules[0]["id"])) if len(rules) == 1 else {}
    result["ExecutorAppliedRules"] = all_pages(api, "rules/branches/" + urllib.parse.quote(BRANCH, safe=""))
    result["RuntimeBypassListVisible"] = "bypass_actors" in result["ExecutorRuleset"]
    anchor = load_json((ROOT / POLICY_ANCHOR).read_bytes())
    try:
        require_pinned_native_policy(result["ExecutorRuleset"], anchor)
        result["PinnedAdministrativePolicyMatched"] = True
    except (ValueError, KeyError, TypeError):
        result["PinnedAdministrativePolicyMatched"] = False
    result["AdministrativePolicyAnchorSha256"] = sha256((ROOT / POLICY_ANCHOR).read_bytes())
    result["ExecutorRevision"] = revision
    return result


def validate_origin(api, inputs, executor):
    if (set(inputs) != {"request_revision", "request_id", "router_run"}
        or not isinstance(inputs["request_revision"], str) or not SHA.fullmatch(inputs["request_revision"])
        or not isinstance(inputs["request_id"], str) or not ID.fullmatch(inputs["request_id"])
        or not isinstance(inputs["router_run"], str) or not re.fullmatch(r"[1-9][0-9]*", inputs["router_run"])):
        raise ValueError("CLI_CLOSED_DISPATCH_INPUTS_REQUIRED")
    source = inputs["request_revision"]
    path = REQUESTS + inputs["request_id"] + ".json"
    raw = api.file(path, source)
    request = load_json(raw)
    validate_request(request, inputs["request_id"], executor)
    commit = api.request("commits/" + source)
    if ([(r.get("filename"), r.get("status")) for r in commit.get("files", [])] != [(path, "added")]
        or commit.get("commit", {}).get("verification", {}).get("verified") is not True):
        raise ValueError("CLI_ONLY_SIGNED_MAIN_APPEND_REQUEST_ALLOWED")
    comparison = api.request("compare/" + source + "...main")
    if comparison.get("status") not in ("ahead", "identical") or comparison.get("behind_by") != 0:
        raise ValueError("CLI_REQUEST_NOT_ON_PROTECTED_MAIN")
    run = api.request("actions/runs/" + inputs["router_run"])
    if (run.get("head_sha") != source or run.get("head_branch") != "main" or run.get("event") != "push"
        or run.get("actor", {}).get("id") != 322088485 or run.get("path") != ROUTER
        or run.get("run_attempt") != 1 or run.get("conclusion") != "success"):
        raise ValueError("CLI_ORIGIN_ROUTER_NOT_VERIFIED")
    runs = api.request("actions/runs?head_sha=" + source + "&event=push&per_page=100")["workflow_runs"]
    if not any(r.get("path") == ".github/workflows/verify.yml" and r.get("head_sha") == source
        and r.get("head_branch") == "main" and r.get("conclusion") == "success" for r in runs):
        raise ValueError("CLI_REQUEST_NATIVE_VALIDATION_NOT_SUCCESSFUL")
    if api.file(path, "main") != raw:
        raise ValueError("CLI_REQUEST_CHANGED_OR_REVOKED")
    return request


def admit(inputs, api, env, output):
    revision = executor_context(env)
    # Dispatch starts before the router has finished its final step. Wait only
    # for the exact two GitHub validations; no broker or credential retry.
    deadline = time.monotonic() + 480
    while True:
        try:
            request = validate_origin(api, inputs, revision)
            break
        except ValueError as error:
            if str(error) not in ("CLI_ORIGIN_ROUTER_NOT_VERIFIED", "CLI_REQUEST_NATIVE_VALIDATION_NOT_SUCCESSFUL") or time.monotonic() >= deadline:
                raise
            time.sleep(10)
    metadata = protection_metadata(api, revision)
    ready = True
    try:
        require_autonomous_protection_metadata(metadata, revision)
    except ValueError:
        ready = False
        if request["Operation"] == "AUTHENTICATE_ONLY":
            raise
    # Atomic one-shot reservation. This is GitHub research state only, never
    # final-cBot state. An existing reservation cannot retry a broker command.
    claim = "refs/tags/mxm-cli-auth-request-" + inputs["request_revision"]
    api.request("git/refs", "POST", {"ref": claim, "sha": revision})
    result = {"Schema": "MXM_CLI_AUTONOMOUS_ADMISSION_V1", "Authorized": True,
        "Request": request, "RequestRevision": inputs["request_revision"], "RouterRun": inputs["router_run"],
        "ExecutorRevision": revision, "Code": code_fingerprint(), "NativeAutonomousGateVerified": ready,
        "CredentialsRead": False, "Orders": 0, "CloudActivated": False}
    output.mkdir(parents=True, exist_ok=True)
    (output / "admission.json").write_text(json.dumps(result, indent=2) + "\n")
    (output / "actual-protections.json").write_text(json.dumps(metadata, indent=2) + "\n")
    with Path(env["GITHUB_OUTPUT"]).open("a") as out:
        out.write("operation=" + request["Operation"] + "\n")


def runtime(admission, temporary, dummy=False):
    revision = executor_context(os.environ)
    request = admission["Request"]
    validate_request(request, request["RequestId"], revision)
    if (admission.get("Authorized") is not True or admission.get("ExecutorRevision") != revision
        or admission.get("Code") != code_fingerprint()
        or request["Operation"] != ("DUMMY_AUTHENTICATE_ONLY" if dummy else "AUTHENTICATE_ONLY")):
        raise ValueError("CLI_FROZEN_RUNTIME_BINDING_REQUIRED")
    if not dummy:
        if admission.get("NativeAutonomousGateVerified") is not True:
            raise ValueError("CLI_AUTONOMOUS_NATIVE_PROTECTIONS_NOT_VERIFIED")
        api = ControlApi(os.environ["GH_TOKEN"])
        # Native environment release is already branch-bound. Recheck mutable
        # request revocation before executing the frozen authentication code.
        current = load_json(api.file(REQUESTS + request["RequestId"] + ".json", "main"))
        if current != request:
            raise ValueError("CLI_REQUEST_CHANGED_OR_REVOKED")
    credentials = dict(zip(NAMES, ("dummy@example.invalid", "MXM_AUTHENTICATION_DUMMY", "123456"))) if dummy else {
        name: os.environ.pop(name, "") for name in NAMES}
    try:
        result = execute_authentication(credentials, temporary, os.environ["GITHUB_RUN_ID"], dummy)
    finally:
        credentials.clear()
    result.update({"RequestId": request["RequestId"], "SourceRevision": revision,
        "ExecutionRevision": revision, "CodeSha256": admission["Code"]["Sha256"]})
    return result


def route(output):
    env = os.environ
    output.mkdir(parents=True, exist_ok=True)
    if env.get("GITHUB_EVENT_NAME") != "push":
        return
    if (env.get("GITHUB_REPOSITORY") != REPO or env.get("GITHUB_REF") != "refs/heads/main"
        or env.get("GITHUB_ACTOR_ID") != "322088485" or env.get("GITHUB_RUN_ATTEMPT") != "1"):
        raise ValueError("CLI_OWNER_MAIN_REQUEST_REQUIRED")
    event = load_json(Path(env["GITHUB_EVENT_PATH"]).read_bytes())
    before = event.get("before", "")
    if not SHA.fullmatch(before):
        raise ValueError("CLI_MAIN_REQUEST_PARENT_REQUIRED")
    changed = subprocess.check_output(["git", "diff", "--name-status", before, env["GITHUB_SHA"]], text=True).splitlines()
    rows = [r for r in changed if "\t" + REQUESTS in r and r.endswith(".json")]
    if not rows:
        return
    if len(changed) != 1 or len(rows) != 1 or not rows[0].startswith("A\t"):
        raise ValueError("CLI_ONLY_ONE_NEW_REQUEST_ALLOWED")
    path = rows[0].split("\t", 1)[1]
    row = load_json((ROOT / path).read_bytes())
    config = load_json((ROOT / CONFIG).read_bytes())
    revision = config["ExecutorRevision"]
    if (set(config) != {"Schema", "ExecutorBranch", "ExecutorRevision", "CodeSha256", "OwnerScopeAcceptance"}
        or config["Schema"] != "MXM_CLI_AUTONOMOUS_EXECUTOR_V1" or config["ExecutorBranch"] != BRANCH
        or not SHA.fullmatch(revision) or not re.fullmatch(r"[0-9a-f]{64}", config["CodeSha256"])
        or not isinstance(config["OwnerScopeAcceptance"], str) or not config["OwnerScopeAcceptance"].strip()):
        raise ValueError("CLI_REGISTERED_EXECUTOR_REQUIRED")
    validate_request(row, Path(path).stem, revision)
    if path != REQUESTS + row["RequestId"] + ".json":
        raise ValueError("CLI_REQUEST_PATH_REQUIRED")
    api = ControlApi(env["GH_TOKEN"])
    if api.request("git/ref/heads/" + BRANCH)["object"]["sha"] != revision:
        raise ValueError("CLI_EXECUTOR_REF_CHANGED")
    response = api.request("actions/workflows/" + WORKFLOW.rsplit("/", 1)[1] + "/dispatches", "POST", {
        "ref": BRANCH, "inputs": {"request_revision": env["GITHUB_SHA"], "request_id": row["RequestId"], "router_run": env["GITHUB_RUN_ID"]}})
    (output / "dispatch.json").write_text(json.dumps({**response, "RequestId": row["RequestId"],
        "RequestRevision": env["GITHUB_SHA"], "ExecutorRevision": revision, "CredentialsRead": False}, indent=2) + "\n")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("stage", choices=("package", "route", "admit", "dummy", "authenticate", "cleanup", "publish"))
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--input", type=Path)
    args = parser.parse_args()
    try:
        args.output.mkdir(parents=True, exist_ok=True)
        if args.stage == "package":
            (args.output / "executor-code.json").write_text(json.dumps({"Code": code_fingerprint(), "Files": list(TRUSTED),
                "Branch": BRANCH, "RequiredRuleset": RULESET, "Image": IMAGE,
                "RealAuthenticationPerformed": False}, indent=2) + "\n")
        elif args.stage == "route":
            route(args.output)
        elif args.stage == "admit":
            event = load_json(Path(os.environ["GITHUB_EVENT_PATH"]).read_bytes())
            admit(event["inputs"], ControlApi(os.environ["GH_TOKEN"]), os.environ, args.output)
        elif args.stage == "cleanup":
            run = os.environ["GITHUB_RUN_ID"]
            if not run.isdigit():
                raise ValueError("CLI_RUN_REQUIRED")
            remove_and_verify("mxm-cli-auth-" + run + "-1")
        elif args.stage == "publish":
            receipt = publish(load_json((args.input / "status.json").read_bytes()), os.environ["GH_TOKEN"])
            (args.output / "custody.json").write_text(json.dumps(receipt, indent=2) + "\n")
        else:
            result = runtime(load_json((args.input / "admission.json").read_bytes()), os.environ["RUNNER_TEMP"], args.stage == "dummy")
            (args.output / "status.json").write_text(json.dumps(result, indent=2) + "\n")
            if not all(result[k] for k in ("IdentityVerified", "ContainerAbsenceVerified", "TemporaryPasswordRemoved")):
                raise ValueError("CLI_AUTHENTICATION_NOT_VERIFIED")
    except Exception:
        # A GitHub request or raw CLI response can contain protected identifiers.
        print("CLI_AUTONOMOUS_STAGE_NOT_VERIFIED_DETAILS_WITHHELD")
        raise SystemExit(1)


if __name__ == "__main__":
    main()
