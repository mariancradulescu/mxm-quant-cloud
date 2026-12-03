"""Presence-only evidence inside the existing authorized GitHub scopes.

No secret value, length, digest, account identity or raw API error is emitted.
OAuth credentials are never interpreted as CLI passwords. No broker requests.
"""
import argparse
import json
import os
import re
import urllib.error
import urllib.request
import urllib.parse
from pathlib import Path

CLI_NAMES = ("R3_CTRADER_CLI_CTID", "R3_CTRADER_CLI_PASSWORD", "R3_CTRADER_CLI_ACCOUNT",
    "CTRADER_CLI_CTID", "CTRADER_CLI_PASSWORD", "CTRADER_CLI_ACCOUNT",
    "CTRADER_ID", "CTRADER_PASSWORD", "CTRADER_ACCOUNT_ID", "CTID", "PWD_FILE",
    "R3_CTRADER_SANDBOX_CLIENT_ID", "R3_CTRADER_SANDBOX_CLIENT_SECRET",
    "R3_CTRADER_SANDBOX_ACCESS_TOKEN", "R3_CTRADER_SANDBOX_REFRESH_TOKEN")
KNOWN_ENVIRONMENTS = ("mxm-r3-custody-v1", "mxm-r3-pepperstone-v1")
OAUTH = ("R3_CTRADER_CLIENT_ID", "R3_CTRADER_CLIENT_SECRET",
         "R3_CTRADER_ACCESS_TOKEN", "R3_CTRADER_REFRESH_TOKEN")


def presence(secret_context, variable_context, scope):
    def safe_names(context):
        if not isinstance(context, dict) or any(
                not isinstance(k, str) or not re.fullmatch(r"[A-Za-z_][A-Za-z0-9_]*", k)
                for k in context):
            raise ValueError("INVALID_CONTEXT_SHAPE")
        return {k: bool(v) for k, v in sorted(context.items()) if k != "GITHUB_TOKEN"}

    secrets = safe_names(secret_context)
    variables = safe_names(variable_context)
    return dict(Schema="MXM_AUTHORIZED_CREDENTIAL_AVAILABILITY_V1", Scope=scope,
        SecretNamesAndAvailability=secrets, VariableNamesAndAvailability=variables,
        OAuthAvailability={k: secrets.get(k, False) for k in OAUTH},
        PasswordNamedCandidates=[k for k in secrets if secrets[k] and
            re.search(r"(?:PASSWORD|PASSWD|PWD)(?:_|$)", k, re.I)],
        AuthenticationTested=False, CredentialValidityTested=False,
        OnlyExplicitCredentialReferencesTested=True,
        UnreferencedSecretAbsenceNotEstablished=True,
        OtherEnvironmentsProvenAbsent=False, SecretMetadataApiRead=False,
        ValuesLengthsHashesOrIdentitiesEmitted=False, RefreshTokenConsumed=False,
        Orders=0, BrokerRequests=0, CloudActivated=False)


def environments(repository, token):
    """Use metadata only if the existing token permits it; never widen access."""
    rows = []
    status = 200
    page = 1
    try:
        while True:
            request = urllib.request.Request(
                f"https://api.github.com/repos/{repository}/environments?per_page=100&page={page}",
                headers={"Authorization": "Bearer " + token,
                         "Accept": "application/vnd.github+json",
                         "X-GitHub-Api-Version": "2022-11-28"})
            with urllib.request.urlopen(request, timeout=30) as response:
                body = json.load(response)
            batch = body["environments"]
            for entry in batch:
                rows.append(dict(Name=entry["name"],
                    ProtectionRuleTypes=[r["type"] for r in entry.get("protection_rules", [])],
                    DeploymentBranchPolicy=entry.get("deployment_branch_policy")))
            if len(batch) < 100:
                break
            page += 1
    except urllib.error.HTTPError as error:
        status = error.code
    except (OSError, ValueError, KeyError, TypeError):
        status = 0
    complete = status == 200
    names = sorted(set(KNOWN_ENVIRONMENTS) | {r["Name"] for r in rows})
    metadata = []
    for scope, endpoint in [("repository", "actions/secrets")] + [
            (name, "environments/" + urllib.parse.quote(name, safe="") + "/secrets")
            for name in names]:
        secret_names = []
        code = 200
        try:
            secret_page = 1
            while True:
                request = urllib.request.Request(
                    f"https://api.github.com/repos/{repository}/{endpoint}?per_page=100&page={secret_page}",
                    headers={"Authorization": "Bearer " + token,
                             "Accept": "application/vnd.github+json"})
                with urllib.request.urlopen(request, timeout=30) as response:
                    body = json.load(response)
                batch = body["secrets"]
                secret_names.extend(row["name"] for row in batch)
                if len(batch) < 100:
                    break
                secret_page += 1
        except urllib.error.HTTPError as error:
            code = error.code
        except (OSError, ValueError, KeyError, TypeError):
            code = 0
        metadata.append(dict(Scope=scope, ApiHttpStatus=code,
            Complete=code == 200, Names=sorted(secret_names), ValuesReturnedByEndpoint=False))
    return dict(Schema="MXM_AUTHORIZED_ENVIRONMENT_DISCOVERY_V1",
        ApiHttpStatus=status, MetadataListingComplete=complete,
        # Discovery is not authority to enter newly created credential scopes.
        Environments=rows, SelectedEnvironments=list(KNOWN_ENVIRONMENTS), SecretMetadata=metadata,
        FallbackIsExistingWorkflowReferences=not complete,
        CredentialValuesRead=False, PermissionExpansion=False,
        Orders=0, BrokerRequests=0, CloudActivated=False)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("stage", choices=("discover", "presence"))
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    if args.stage == "discover":
        result = environments(os.environ["GITHUB_REPOSITORY"], os.environ["GH_TOKEN"])
        with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as output:
            matrix = {"include": [dict(environment=n, index=i)
                for i, n in enumerate(result["SelectedEnvironments"])]}
            output.write("matrix=" + json.dumps(matrix, separators=(",", ":")) + "\n")
    else:
        # Explicit named references only. Never serialize the secrets context.
        secrets = {k: os.environ.pop(k, "") for k in (*OAUTH, *CLI_NAMES)}
        variables = {k: os.environ.pop("MXM_VAR_" + k, "")
            for k in ("CTID", "CTRADER_CLI_CTID", "CTRADER_CLI_ACCOUNT")}
        result = presence(secrets, variables, os.environ["MXM_SCOPE"])
        secrets.clear()
        variables.clear()
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print("AUTHORIZED_INFRASTRUCTURE_METADATA_RECEIPT_WRITTEN", flush=True)


if __name__ == "__main__":
    main()
