"""Exercise the candidate's exact accounts command without broker networking.

No environment is attached by the workflow. Only static synthetic credentials
are used. The existing private-file/nonroot/container cleanup is also exercised.
No broker response, password or identifier is published.
"""
import json
import os
from pathlib import Path
import subprocess
from .cli_authentication import docker_auth_command, execute_authentication
from .cli_secure_research import NAMES, password_file
from .cli_security_contracts import remove_and_verify


def main():
    output = Path("cli-candidate-route-public")
    output.mkdir(exist_ok=True)
    run = os.environ["GITHUB_RUN_ID"]
    if not run.isdigit() or any(os.environ.get(name) for name in NAMES):
        raise ValueError("CREDENTIAL_FREE_PROBE_CONTEXT_REQUIRED")
    ctid = "mxm-route-proof@example.invalid"
    name = "mxm-cli-route-" + run
    result = {"Schema": "MXM_CLI_CANDIDATE_OFFLINE_ROUTE_V1", "Run": run,
        "Network": "none", "EnvironmentAttached": False, "RealCredentialsUsed": False,
        "Orders": 0, "CloudActivated": False, "CbotLoaded": False, "BrokerRequests": 0}
    with password_file("MXM_SYNTHETIC_OFFLINE_ROUTE", os.environ["RUNNER_TEMP"]) as pwd:
        try:
            command = docker_auth_command(pwd, name, ctid=ctid, account="123456")
            command.insert(2, "--network=none")
            completed = subprocess.run(command, env={"PATH": os.defpath}, stdin=subprocess.DEVNULL,
                stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=60, check=False)
            result["ExitCode"] = completed.returncode
            result["ExplicitPasswordFileAccepted"] = b"Connecting as " + ctid.encode() in completed.stdout
            result["UsageRejected"] = b"Usage:" in completed.stdout or b"Algo file is not specified" in completed.stdout
            result["NetworkIsolationObserved"] = b"Failed to connect to the server" in completed.stdout
        finally:
            result["ContainerAbsenceVerified"] = remove_and_verify(name)
    result["TemporaryPasswordRemoved"] = not pwd.exists()
    credentials = dict(zip(NAMES, ("dummy@example.invalid", "MXM_AUTHENTICATION_DUMMY", "123456")))
    dummy = execute_authentication(credentials, os.environ["RUNNER_TEMP"], run, dummy=True)
    result["DummyIdentityVerified"] = dummy["IdentityVerified"]
    result["DummyContainerAbsenceVerified"] = dummy["ContainerAbsenceVerified"]
    result["DummyPasswordRemoved"] = dummy["TemporaryPasswordRemoved"]
    (output / "offline-route.json").write_text(json.dumps(result, indent=2) + "\n")
    print(json.dumps(result))
    if (result["UsageRejected"] or result["ExitCode"] != 1 or not all(result[key] for key in (
            "ExplicitPasswordFileAccepted", "NetworkIsolationObserved", "ContainerAbsenceVerified",
            "TemporaryPasswordRemoved", "DummyIdentityVerified", "DummyContainerAbsenceVerified", "DummyPasswordRemoved"))):
        raise SystemExit(1)


if __name__ == "__main__":
    main()
