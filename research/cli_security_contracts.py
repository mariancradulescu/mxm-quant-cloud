"""Fail-closed contracts for the audited batch CLI, never credential values.

Account schema: Spotware ctrader-skills/references/commands.md, batch accounts.
Number is the trading login; Id is deliberately not substituted for Number.
An authenticated response still has to demonstrate this schema on our build.
"""
import json
import os
import subprocess
import hashlib
import re
from pathlib import Path
from decimal import Decimal


def verify_audited_checkout(root, approved, repository, environment):
    # Environment access and source/operation approval are different gates.
    # These consistency checks do not replace independent code review.
    expected = repository + "/.github/workflows/owner-cli-historical-research.yml@refs/heads/main"
    if (environment.get("GITHUB_WORKFLOW_REF") != expected or environment.get("GITHUB_WORKFLOW_SHA") != approved
            or environment.get("GITHUB_REF") != "refs/heads/main" or environment.get("GITHUB_RUN_ATTEMPT") != "1"):
        raise ValueError("CLI_AUDITED_WORKFLOW_IDENTITY_REQUIRED")
    def git(*args):
        result = subprocess.run(["git", "-C", str(root), *args], env={"PATH": os.defpath},
            stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, timeout=30, check=False)
        if result.returncode:
            raise ValueError("CLI_AUDITED_CHECKOUT_NOT_VERIFIED")
        return result.stdout
    if git("rev-parse", "HEAD").decode().strip() != approved:
        raise ValueError("CLI_AUDITED_CHECKOUT_NOT_VERIFIED")
    tree = git("ls-tree", "-r", "-z", "HEAD", "research", ".github/workflows")
    tracked = set()
    for entry in tree.split(b"\0"):
        if not entry:
            continue
        header, name = entry.split(b"\t", 1)
        mode, kind, expected_sha = header.split()
        path = Path(root) / name.decode()
        if mode not in (b"100644", b"100755") or kind != b"blob" or path.is_symlink() or not path.is_file():
            raise ValueError("CLI_AUDITED_CHECKOUT_NOT_VERIFIED")
        data = path.read_bytes()
        actual = hashlib.sha1(b"blob " + str(len(data)).encode() + b"\0" + data).hexdigest()
        if actual != expected_sha.decode():
            raise ValueError("CLI_AUDITED_CHECKOUT_NOT_VERIFIED")
        tracked.add(path.resolve())
    # An untracked import is also executable code. Compiled Python caches are
    # not imported as a substitute for these verified .py sources.
    for path in (Path(root) / "research").rglob("*.py"):
        if path.resolve() not in tracked or path.is_symlink():
            raise ValueError("CLI_UNAUDITED_PYTHON_SOURCE_PRESENT")
    return True


def validate_accounts(raw, approved_number, broker="Pepperstone", currency="EUR", live=True):
    def unique(pairs):
        result = {}
        for key, value in pairs:
            if key in result:
                raise ValueError("CLI_ACCOUNT_DUPLICATE_JSON_FIELD")
            result[key] = value
        return result
    try:
        rows = json.loads(raw, object_pairs_hook=unique)
    except (ValueError, UnicodeError, TypeError):
        raise ValueError("CLI_ACCOUNT_BATCH_SCHEMA_NOT_VERIFIED") from None
    if not isinstance(rows, list) or not all(isinstance(row, dict) for row in rows):
        raise ValueError("CLI_ACCOUNT_BATCH_SCHEMA_NOT_VERIFIED")
    # Fail on ambiguous duplicate native logins, including cross-broker clashes.
    # A broker filter must be independently registered before such a case runs.
    matches = [row for row in rows if type(row.get("Number")) in (int, str)
               and str(row["Number"]) == approved_number]
    if len(matches) != 1:
        raise ValueError("CLI_APPROVED_TRADING_LOGIN_NOT_UNIQUE")
    row = matches[0]
    if (row.get("Broker") != broker or row.get("DepositCurrency") != currency
            or type(row.get("Live")) is not bool or row["Live"] != live):
        raise ValueError("CLI_APPROVED_BROKER_CURRENCY_ENVIRONMENT_MISMATCH")
    return {"Schema": "MXM_CLI_ACCOUNT_BINDING_V1", "ApprovedTradingNumberMatched": True,
            "BrokerPepperstoneVerified": broker == "Pepperstone", "DepositCurrencyEurVerified": currency == "EUR",
            "ExpectedLiveEnvironmentMatched": True, "OpenApiAccountIdSubstituted": False,
            "PrincipalEchoVerified": False, "ReadOnlyCredentialAuthority": False}


def validate_shell_accounts(raw, approved_number, broker="Pepperstone", currency="EUR", live=True):
    """Validate the documented accounts -q payload, never its connection banner.

    The batch account schema stays unchanged for historical callers. The shell
    payload uses traderLogin/brokerName/depositCurrency/environment instead.
    Accept identical repeated JSON results, refuse conflicting results, duplicate
    keys, cross-broker login collisions, absent fields and implicit conversions.
    """
    def unique(pairs):
        value = {}
        for key, item in pairs:
            if key in value:
                raise ValueError("CLI_ACCOUNT_DUPLICATE_JSON_FIELD")
            value[key] = item
        return value
    try:
        text = raw.decode("utf-8") if isinstance(raw, bytes) else raw
        if not isinstance(text, str) or len(text) > 8 * 1024 * 1024:
            raise ValueError("CLI_ACCOUNT_SHELL_SCHEMA_NOT_VERIFIED")
        # Official builds can echo the command, prefix JSON with a timestamped
        # log record, and print the same result twice. Never eval log content.
        text = re.sub(r"(?m)^\d{4}-\d{2}-\d{2} [^\r\n|]+\|[^|\r\n]+\|[^|\r\n]*\|", "", text)
        decoder = json.JSONDecoder(object_pairs_hook=unique,
            parse_constant=lambda _: (_ for _ in ()).throw(ValueError("CLI_ACCOUNT_NONFINITE_JSON")))
        payloads = []
        for match in re.finditer(r"(?m)^\{", text):
            try:
                value, _ = decoder.raw_decode(text, match.start())
            except json.JSONDecodeError:
                continue
            if isinstance(value, dict) and "accounts" in value:
                if set(value) != {"accounts"} or not isinstance(value["accounts"], list):
                    raise ValueError("CLI_ACCOUNT_SHELL_SCHEMA_NOT_VERIFIED")
                payloads.append(value["accounts"])
        if not payloads or any(rows != payloads[0] for rows in payloads[1:]):
            raise ValueError("CLI_ACCOUNT_SHELL_RESULTS_MISSING_OR_CONFLICTING")
        rows = payloads[0]
        if not all(isinstance(row, dict) for row in rows):
            raise ValueError("CLI_ACCOUNT_SHELL_SCHEMA_NOT_VERIFIED")
        matches = [row for row in rows if type(row.get("traderLogin")) in (int, str)
            and str(row["traderLogin"]) == approved_number]
        if len(matches) != 1:
            raise ValueError("CLI_APPROVED_TRADING_LOGIN_NOT_UNIQUE")
        row = matches[0]
        if (row.get("brokerName") != broker or row.get("depositCurrency") != currency
                or type(row.get("environment")) is not str
                or row["environment"] != ("live" if live else "demo")):
            raise ValueError("CLI_APPROVED_BROKER_CURRENCY_ENVIRONMENT_MISMATCH")
    except (UnicodeError, TypeError):
        raise ValueError("CLI_ACCOUNT_SHELL_SCHEMA_NOT_VERIFIED") from None
    return {"Schema": "MXM_CLI_SHELL_ACCOUNT_BINDING_V1", "ApprovedTradingNumberMatched": True,
        "BrokerPepperstoneVerified": broker == "Pepperstone", "DepositCurrencyEurVerified": currency == "EUR",
        "ExpectedLiveEnvironmentMatched": True, "OpenApiAccountIdSubstituted": False,
        "PrincipalEchoVerified": False, "ReadOnlyCredentialAuthority": False}


def remove_and_verify(name, runner=subprocess.run):
    """A successful daemon query proving absence, even after Docker-client timeout.

rm may return 1 for an already auto-removed container; that is not proof of
absence. An unavailable daemon or nonempty query is always a hard failure.
"""
    common = dict(env={"PATH": os.defpath}, stdin=subprocess.DEVNULL,
                  stderr=subprocess.DEVNULL, timeout=30, check=False)
    try:
        runner(["docker", "rm", "--force", name], stdout=subprocess.DEVNULL, **common)
        found = runner(["docker", "container", "ls", "--all", "--filter", "name=^/" + name + "$",
                        "--format", "{{.Names}}"], stdout=subprocess.PIPE, **common)
        if found.returncode != 0 or found.stdout.strip():
            raise ValueError("CLI_CONTAINER_ABSENCE_NOT_VERIFIED")
    except (OSError, subprocess.SubprocessError):
        raise ValueError("CLI_CONTAINER_ABSENCE_NOT_VERIFIED") from None
    return True


def conserve_common_book_fitness(stream, destination):
    """Keep exact receipt JSON bytes, never arbitrary CLI/cBot stdout.

    Official invocation is demonstrated only by actual runtime receipts. Build
    success, zero native trades or an optimize exit code cannot substitute.
    """
    prefix = b"MXM_COMMON_BOOK_FITNESS_V1 "
    fields = {"Score", "SearchEligible", "Rejections", "ConditionalLiquidationNetEur",
              "ConditionalClosedGrossEur", "ConditionalClosedNetEur", "MaximumSampledDrawdown",
              "UnknownEquityClocks", "CompleteIsoWeeks", "ObservedSymbols", "MonetaryDomain",
              "NativePlatformStatisticsUsed", "ContinuousDrawdownCertified", "IndependentConfirmation",
              "Promoted", "PathCoverage"}
    count = 0
    stream.seek(0)
    with Path(destination).open("wb") as target:
        for line in stream:
            if prefix not in line:
                continue
            data = line.split(prefix, 1)[1].strip()
            try:
                row = json.loads(data, parse_float=Decimal,
                                 parse_constant=lambda _: (_ for _ in ()).throw(ValueError()))
                valid = (isinstance(row, dict) and set(row) == fields
                         and row["MonetaryDomain"] == "MXM_SHARED_MODEL_BOOK"
                         and row["NativePlatformStatisticsUsed"] is False
                         and row["ContinuousDrawdownCertified"] is False
                         and row["IndependentConfirmation"] is False and row["Promoted"] is False
                         and type(row["SearchEligible"]) is bool and isinstance(row["Rejections"], list))
            except (ValueError, TypeError, UnicodeError):
                valid = False
            if not valid:
                raise ValueError("CLI_COMMON_BOOK_RECEIPT_SCHEMA_NOT_VERIFIED") from None
            target.write(data + b"\n")
            count += 1
    return count
