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
    if not isinstance(plan["Symbol"], str) or not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9._-]{0,31}", plan["Symbol"]):
        raise ValueError("CLI_PLAN_SYMBOL")
    from datetime import datetime
    begin, end = [datetime.strptime(plan[k], "%d/%m/%Y") for k in ("From", "To")]
    if end <= begin or end > datetime(2026, 12, 3):
        raise ValueError("CLI_PLAN_HISTORICAL_RANGE")
    frames = plan["Timeframes"]
    if not isinstance(frames, list) or not frames or any(t not in ("m5", "m15", "h1", "h4") for t in frames):
        raise ValueError("CLI_PLAN_TIMEFRAME")
    if type(plan["Cores"]) is not int or not 1 <= plan["Cores"] <= 16:
        raise ValueError("CLI_PLAN_CORES")
    if plan["DataMode"] not in ("m1", "ticks", "tick-csv"):
        raise ValueError("CLI_PLAN_DATA_MODE")
    common = ["--environment-variables", "--symbol=" + plan["Symbol"],
        "--start=" + plan["From"], "--end=" + plan["To"], "--balance=300",
        "--data-mode=" + plan["DataMode"], "--commission-auto", "--precise-conversion"]
    if plan["DataMode"] == "tick-csv":
        common += ["--data-file=/input/authentic-ticks.csv"]
    return [["backtest", "/input/Mxm.Cloud.algo", *common, "--period=" + frames[0],
            "--report-json=/results/backtest.json"],
        *[["optimize", "/input/Mxm.Cloud.algo", *common,
            "--params=/input/optimization.json", "--timeframe=" + ",".join(frames),
            "--cores=" + str(plan["Cores"]), "--method=" + method, "--fitness",
            "--optres=/results/" + method + ".optres", "--passes-dir=/results/" + method]
            for method in ("grid", "genetic")]]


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


def docker_command(command, auth, inputs, outputs):
    # Root is currently the official image default. Its authority is bounded by
    # the isolated runner/container, not claimed to be a read-only broker login.
    return ["docker", "run", "--rm", "--read-only", "--cap-drop=ALL",
        "--security-opt=no-new-privileges", "--pids-limit=512",
        "--tmpfs=/tmp:rw,noexec,nosuid,size=1g", "--tmpfs=/root:rw,nosuid,size=2g",
        "--mount", f"type=bind,src={auth},dst=/auth/ctid.pwd,readonly",
        "--mount", f"type=bind,src={inputs},dst=/input,readonly",
        "--mount", f"type=bind,src={outputs},dst=/results",
        "-e", "CTID", "-e", "PWD-FILE", "-e", "ACCOUNT", IMAGE, *command]


def execute(plan, inputs, expected_hashes, credentials, temporary, runner=subprocess.run):
    """Only called from a future independently audited, immutable workflow.

    No exception, child output or raw result can be returned publicly. A future
    export must encrypt raw outputs and validate/sanitize derived metrics first.
    """
    commands = plan_commands(plan)
    if Path(temporary).resolve().is_relative_to(ROOT):
        raise ValueError("CLI_AUTH_DIRECTORY_MUST_BE_OUTSIDE_CHECKOUT")
    inputs = Path(inputs).resolve(strict=True)
    required = {"Mxm.Cloud.algo", "optimization.json"}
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
    # Never inherit OAuth, GITHUB_TOKEN, GH_TOKEN or arbitrary Docker settings.
    child_env = {"PATH": os.defpath, "CTID": credentials[NAMES[0]],
        "PWD-FILE": "/auth/ctid.pwd", "ACCOUNT": credentials[NAMES[2]]}
    passed = 0
    with tempfile.TemporaryDirectory(prefix="mxm-cli-private-", dir=temporary) as work:
        output = Path(work) / "results"
        output.mkdir(mode=0o700)
        with password_file(credentials[NAMES[1]], temporary) as pwd:
            for command in commands:
                # Discard both streams: no unbounded buffering or accidental
                # parser-error/log leakage. Raw files remain private+ephemeral.
                try:
                    result = runner(docker_command(command, pwd, inputs, output),
                        env=child_env, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                        stderr=subprocess.DEVNULL, timeout=3600, check=False)
                    if result.returncode != 0:
                        break
                    passed += 1
                except (OSError, subprocess.SubprocessError):
                    break
    return {"Schema": "MXM_CLI_EXECUTION_STATUS_V1", "HistoricalCommandsCompleted": passed,
        "ExpectedCommands": len(commands), "RawOutputPublished": False,
        "OrdersRequested": 0, "CloudActivated": False, "EconomicQualification": False}


def metadata_receipt(repository, token):
    """Metadata-only proof; no secrets endpoint, values or authentication."""
    import urllib.error
    import urllib.request
    result = {"Schema": "MXM_CLI_PREPARATION_METADATA_V1", "Repository": repository,
        "Environment": ENVIRONMENT, "SecretNames": list(NAMES), "RealAuthenticationEnabled": False}
    for name, suffix in (("EnvironmentReadback", "environments/" + ENVIRONMENT),
                         ("MainReadback", "branches/main")):
        request = urllib.request.Request(f"https://api.github.com/repos/{repository}/{suffix}",
            headers={"Authorization": "Bearer " + token, "Accept": "application/vnd.github+json"})
        try:
            with urllib.request.urlopen(request, timeout=30) as response:
                body = json.load(response)
            if name == "EnvironmentReadback":
                result[name] = {k: body.get(k) for k in
                    ("id", "name", "protection_rules", "deployment_branch_policy", "can_admins_bypass")}
            else:
                result[name] = {"sha": body["commit"]["sha"], "protected": body["protected"]}
        except urllib.error.HTTPError as error:
            result[name] = {"HttpStatus": error.code}
    return result


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("stage", choices=("plan", "metadata"))
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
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
