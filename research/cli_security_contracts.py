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


ACCOUNT_KEYS = frozenset(("accounts", "traderLogin", "brokerName", "depositCurrency", "environment",
    "Number", "Broker", "DepositCurrency", "Live", "Id", "traderId"))
ACCOUNT_FIELDS = frozenset(("LOGIN", "BROKER", "CURRENCY", "ENVIRONMENT"))
ACCOUNT_STATUSES = frozenset(("NOT_CHECKED", "VERIFIED", "NO_PAYLOAD", "INVALID_JSON", "INVALID_SCHEMA",
    "CONFLICTING_PAYLOADS", "LOGIN_NOT_UNIQUE", "BROKER_CURRENCY_ENVIRONMENT_MISMATCH"))
ACCOUNT_TYPES = frozenset(("ABSENT", "STRING", "INTEGER", "BOOLEAN", "NUMBER", "ARRAY", "OBJECT", "NULL", "OTHER"))

# Closed public identity catalogue, verified against Pepperstone's own current
# regulated-offices page. Exact case/outer-whitespace normalization only; no
# substring, prefix, wildcard, guessed server alias or arbitrary company suffix.
# https://pepperstonegroup.com/en/regulated-offices (4 December 2026)
# Pepperstone's cTrader support also names "Pepperstone Group Limited cTrader":
# https://pepperstone.com/en-ae/support/platforms-and-tools
PEPPERSTONE_BROKER_NAMES = frozenset(name.casefold() for name in (
    "Pepperstone", "Pepperstone Group Limited", "Pepperstone Markets Limited",
    "Pepperstone EU Limited", "Pepperstone Financial Services (DIFC) Limited",
    "Pepperstone Financial Services LLC", "Pepperstone GmbH",
    "Pepperstone Markets Kenya Limited", "Pepperstone Limited"))
# The Android download linked by Pepperstone's own EU cTrader page resolves to
# this publisher-owned listing. Platform branding differs from legal names.
# https://pepperstone.com/en-eu/platforms/trading-platforms/ctrader/
# https://play.google.com/store/apps/details?hl=en&id=com.pepperstoneuk.ct
PEPPERSTONE_PLATFORM_NAMES = frozenset(name.casefold() for name in (
    "Pepperstone - Europe", "Pepperstone Europe", "Pepperstone - Europe cTrader"))
BROKER_IDENTITY_CLASSES = frozenset(("NOT_CHECKED", "INVALID_TYPE", "EMPTY",
    "BRAND", "LEGAL_ENTITY", "PLATFORM_LABEL", "UNKNOWN"))
MATCHED_BROKER_CLASSES = frozenset(("BRAND", "LEGAL_ENTITY", "PLATFORM_LABEL"))


def broker_identity_class(value):
    if type(value) is not str:
        return "INVALID_TYPE"
    name = value.strip().casefold()
    if not name:
        return "EMPTY"
    if name == "pepperstone":
        return "BRAND"
    if name in PEPPERSTONE_BROKER_NAMES:
        return "LEGAL_ENTITY"
    if name in PEPPERSTONE_PLATFORM_NAMES:
        return "PLATFORM_LABEL"
    return "UNKNOWN"


def empty_account_evidence():
    return {"Schema": "MXM_CLI_SAFE_ACCOUNT_EVIDENCE_V2", "Verified": False, "Status": "NOT_CHECKED",
        "Shape": "NONE", "LoginMatch": "NOT_CHECKED", "BrokerMatch": False, "CurrencyMatch": False,
        "LiveMatch": False, "BrokerIdentityClass": "NOT_CHECKED", "NormalizedFields": [], "MissingFields": [], "KnownKeysPresent": [],
        "FieldTypes": {key: "ABSENT" for key in sorted(ACCOUNT_FIELDS)}, "RawAccountDataPublished": False}


def require_safe_account_evidence(value):
    template = empty_account_evidence()
    if (not isinstance(value, dict) or set(value) != set(template) or value["Schema"] != template["Schema"]
        or value["Status"] not in ACCOUNT_STATUSES or value["Shape"] not in ("NONE", "SHELL", "BATCH", "MIXED")
        or value["LoginMatch"] not in ("NOT_CHECKED", "NONE", "UNIQUE", "AMBIGUOUS")
        or type(value["BrokerIdentityClass"]) is not str or value["BrokerIdentityClass"] not in BROKER_IDENTITY_CLASSES
        or value["BrokerMatch"] != (value["BrokerIdentityClass"] in MATCHED_BROKER_CLASSES)
        or any(type(value[key]) is not bool for key in ("Verified", "BrokerMatch", "CurrencyMatch", "LiveMatch", "RawAccountDataPublished"))
        or value["RawAccountDataPublished"] is not False
        or not isinstance(value["FieldTypes"], dict) or set(value["FieldTypes"]) != ACCOUNT_FIELDS
        or any(type(item) is not str or item not in ACCOUNT_TYPES for item in value["FieldTypes"].values())):
        raise ValueError("CLI_SAFE_ACCOUNT_EVIDENCE_REQUIRED")
    for key, allowed in (("NormalizedFields", ACCOUNT_FIELDS), ("MissingFields", ACCOUNT_FIELDS), ("KnownKeysPresent", ACCOUNT_KEYS)):
        rows = value[key]
        if not isinstance(rows, list) or not all(type(item) is str and item in allowed for item in rows) or rows != sorted(set(rows)):
            raise ValueError("CLI_SAFE_ACCOUNT_EVIDENCE_REQUIRED")
    if value["Verified"] != (value["Status"] == "VERIFIED") or (value["Verified"] and (
            value["LoginMatch"] != "UNIQUE" or value["Shape"] == "NONE" or value["MissingFields"]
            or not all(value[key] for key in ("BrokerMatch", "CurrencyMatch", "LiveMatch"))
            or value["FieldTypes"]["LOGIN"] not in ("INTEGER", "STRING")
            or any(value["FieldTypes"][key] != "STRING" for key in ("BROKER", "CURRENCY"))
            or value["FieldTypes"]["ENVIRONMENT"] not in (("STRING",) if value["Shape"] == "SHELL" else
                ("BOOLEAN",) if value["Shape"] == "BATCH" else ("STRING", "BOOLEAN")))):
        raise ValueError("CLI_SAFE_ACCOUNT_EVIDENCE_REQUIRED")
    return True


def inspect_cli_account_response(raw, approved_number):
    """Strict identities in the two documented schemas; no values in evidence.

    Accept insignificant log/ANSI prefixes, JSON indentation, enum/name casing
    and numeric-login formatting. Never substitute Id/traderId for a native
    login, accept demo, select an arbitrary linked account or expose values.
    All repeated account payloads must independently verify the approved tuple.
    """
    evidence = empty_account_evidence()
    def unique(pairs):
        value = {}
        for key, item in pairs:
            if key in value:
                raise ValueError("DUPLICATE")
            value[key] = item
        return value
    def number(value):
        if type(value) is int and value >= 0:
            return value
        if type(value) is str and value and value.isascii() and value.isdigit():
            return int(value)
        return None
    def kind(value, present):
        if not present:
            return "ABSENT"
        return {str: "STRING", int: "INTEGER", bool: "BOOLEAN", float: "NUMBER", list: "ARRAY", dict: "OBJECT", type(None): "NULL"}.get(type(value), "OTHER")
    try:
        text = raw.decode("utf-8-sig") if isinstance(raw, bytes) else raw
        if not isinstance(text, str) or len(text) > 8 * 1024 * 1024 or number(approved_number) is None:
            evidence["Status"] = "INVALID_SCHEMA"
            return evidence
        evidence["KnownKeysPresent"] = sorted(key for key in ACCOUNT_KEYS if re.search('"' + re.escape(key) + '"\\s*:', text))
        text = re.sub(r"\x1b\[[0-9;]*m", "", text)
        text = re.sub(r"(?m)^\d{4}-\d{2}-\d{2}[ T][^\r\n|]+\|[^|\r\n]+\|[^|\r\n]*\|", "", text)
        decoder = json.JSONDecoder(object_pairs_hook=unique,
            parse_constant=lambda _: (_ for _ in ()).throw(ValueError("NONFINITE")))
        payloads, consumed = [], 0
        for match in re.finditer(r"(?m)^[ \t]*([\[{])", text):
            start = match.start(1)
            if start < consumed:
                continue  # never extract a nested accounts object as a root result
            try:
                value, consumed = decoder.raw_decode(text, start)
            except json.JSONDecodeError:
                continue  # a timestamped command header is not a JSON result
            if isinstance(value, dict) and "accounts" in value:
                if value.get("error") not in (None, "", False) or ("success" in value and value["success"] is not True):
                    evidence["Status"] = "INVALID_SCHEMA"
                    return evidence
                payloads.append(("SHELL", value["accounts"]))
            elif isinstance(value, list) and (not value or any(isinstance(row, dict) and ("Number" in row or "Live" in row) for row in value)):
                payloads.append(("BATCH", value))
        if not payloads:
            evidence["Status"] = "NO_PAYLOAD"
            return evidence
        shapes = {shape for shape, _ in payloads}
        evidence["Shape"] = next(iter(shapes)) if len(shapes) == 1 else "MIXED"
        checks = []
        private_identities = []  # never included in the public evidence
        for shape, rows in payloads:
            check = empty_account_evidence()
            check["Shape"] = shape
            if not isinstance(rows, list) or not all(isinstance(row, dict) for row in rows):
                check["Status"] = "INVALID_SCHEMA"
                checks.append(check)
                continue
            names = dict(zip(("LOGIN", "BROKER", "CURRENCY", "ENVIRONMENT"),
                ("traderLogin", "brokerName", "depositCurrency", "environment") if shape == "SHELL" else
                ("Number", "Broker", "DepositCurrency", "Live")))
            matches = [row for row in rows if number(row.get(names["LOGIN"])) == number(approved_number)]
            check["LoginMatch"] = "UNIQUE" if len(matches) == 1 else "NONE" if not matches else "AMBIGUOUS"
            if len(matches) != 1:
                check["Status"] = "LOGIN_NOT_UNIQUE"
                checks.append(check)
                continue
            row = matches[0]
            check["BrokerIdentityClass"] = broker_identity_class(row.get(names["BROKER"]))
            private_broker = row.get(names["BROKER"])
            private_identities.append((number(row[names["LOGIN"]]),
                private_broker.strip().casefold() if type(private_broker) is str else None))
            check["FieldTypes"] = {key: kind(row.get(name), name in row) for key, name in names.items()}
            check["MissingFields"] = sorted(key for key, name in names.items() if name not in row)
            for key, expected, target in (("BROKER", "pepperstone", "BrokerMatch"), ("CURRENCY", "eur", "CurrencyMatch")):
                value = row.get(names[key])
                accepted = (PEPPERSTONE_BROKER_NAMES | PEPPERSTONE_PLATFORM_NAMES) if key == "BROKER" else frozenset((expected,))
                check[target] = type(value) is str and value.strip().casefold() in accepted
                exact = "Pepperstone" if key == "BROKER" else "EUR"
                if check[target] and value != exact:
                    check["NormalizedFields"].append(key)
            environment = row.get(names["ENVIRONMENT"])
            check["LiveMatch"] = (type(environment) is str and environment.strip().casefold() == "live") if shape == "SHELL" else (type(environment) is bool and environment is True)
            if shape == "SHELL" and check["LiveMatch"] and environment != "live":
                check["NormalizedFields"].append("ENVIRONMENT")
            login = row[names["LOGIN"]]
            if type(login) is str and login != str(number(approved_number)):
                check["NormalizedFields"].append("LOGIN")
            check["NormalizedFields"].sort()
            check["Verified"] = not check["MissingFields"] and all(check[key] for key in ("BrokerMatch", "CurrencyMatch", "LiveMatch"))
            check["Status"] = "VERIFIED" if check["Verified"] else "BROKER_CURRENCY_ENVIRONMENT_MISMATCH"
            checks.append(check)
        first = checks[0]
        evidence.update({key: first[key] for key in ("Verified", "Status", "LoginMatch", "BrokerMatch", "CurrencyMatch", "LiveMatch", "BrokerIdentityClass", "NormalizedFields", "MissingFields", "FieldTypes")})
        if all(check["Verified"] for check in checks):
            if len(set(private_identities)) != 1:
                evidence["Verified"] = False
                evidence["Status"] = "CONFLICTING_PAYLOADS"
            else:
                evidence["NormalizedFields"] = sorted({key for check in checks for key in check["NormalizedFields"]})
        elif any(check["Verified"] for check in checks) or any(check["Status"] != first["Status"] for check in checks):
            evidence["Verified"] = False
            evidence["Status"] = "CONFLICTING_PAYLOADS"
        require_safe_account_evidence(evidence)
        return evidence
    except (ValueError, UnicodeError, TypeError, OverflowError):
        evidence["Verified"] = False
        evidence["Status"] = "INVALID_JSON"
        return evidence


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
