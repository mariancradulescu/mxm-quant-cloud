"""Credential-free V2 plan compiler. This is intentionally NOT an executor.

No subprocess, credentials, Docker mount, shell, network, authorization
registration, or runtime substitution exists here. The exact frozen V7
authentication remains separately certified for AUTHENTICATE_ONLY.
"""
import argparse
from datetime import datetime, timezone
from decimal import Decimal
import hashlib
import json
from pathlib import Path
import re

IMAGE = "ghcr.io/spotware/ctrader-console@sha256:6a339e15ee895de270be4a4e293fdb3f2fcdbecfbbace460105703125742e5ad"
AUTH_V7_REVISION = "6cf2b26992ffbea512a3120ae4cff3f89a194a99"
AUTH_V7_CODE = "c2a3e51b7556f5c7bb26065c1047b55c2a479c6bc5c2d887d3fe6a9ae37b93d6"
AUTH_V7_ACCOUNT_VALIDATOR_BLOB = "0206ce496c6f2e4150401051412759de160a1973"
AUTH_V7_RUN = 47316529023
OPS = frozenset(("BACKTEST", "GRID_COMMON_BOOK", "GENETIC_COMMON_BOOK",
                 "GRID_NATIVE_CRITERIA", "GENETIC_NATIVE_CRITERIA", "BACKTEST_NATIVE_MC"))
MODES = frozenset(("open", "m1", "m1-csv", "ticks", "tick-csv"))
COMMISSION_TYPES = frozenset(("UsdPerMillionUsdVolume", "UsdPerOneLot",
                              "PercentageOfTradingVolume", "QuoteCurrencyPerOneLot"))
CRITERIA = frozenset(("NetProfit", "ProfitFactor", "MaxEquityDrawdownPercentages",
    "MaxBalanceDrawdownPercentages", "MaxEquityDrawdown", "MaxBalanceDrawdown",
    "WinningTrades", "LosingTrades", "TotalTrades", "AverageTrade"))


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def fields(value, expected, reason):
    require(type(value) is dict and set(value) == set(expected), reason)


def hex_value(value, length):
    return isinstance(value, str) and re.fullmatch("[0-9a-f]{%d}" % length, value) is not None


def decimal_value(value, reason):
    require(isinstance(value, str) and re.fullmatch(r"[0-9]+(?:\.[0-9]+)?", value) is not None, reason)
    require(Decimal(value).is_finite(), reason)
    return value


def utc_minute(value):
    require(isinstance(value, str) and re.fullmatch(r"\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:00Z", value) is not None,
            "CLI_V2_UTC_MINUTE")
    return datetime.strptime(value, "%Y-%m-%dT%H:%M:00Z").replace(tzinfo=timezone.utc)


def compile_plan(plan, now=None):
    fields(plan, ("Schema", "Operation", "SourceRevision", "InputsSha256", "Symbol",
        "FromUtc", "ToUtc", "Timeframes", "Cores", "DataMode", "Cost", "Criteria", "MonteCarlo"),
        "CLI_V2_PLAN_FIELDS")
    require(plan["Schema"] == "MXM_CLI_HISTORICAL_PLAN_V2", "CLI_V2_SCHEMA")
    op = plan["Operation"]
    require(isinstance(op, str) and op in OPS, "CLI_V2_OPERATION")
    require(hex_value(plan["SourceRevision"], 40), "CLI_V2_SOURCE_REVISION")
    symbol = plan["Symbol"]
    require(isinstance(symbol, str) and re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9._-]*", symbol) is not None,
            "CLI_V2_SYMBOL")
    start, end = utc_minute(plan["FromUtc"]), utc_minute(plan["ToUtc"])
    require(start < end <= (now or datetime.now(timezone.utc)), "CLI_V2_HISTORICAL_INTERVAL")
    frames = plan["Timeframes"]
    require(isinstance(frames, list) and bool(frames) and all(isinstance(t, str) and
        re.fullmatch(r"[A-Za-z][A-Za-z0-9]*", t) for t in frames) and len(frames) == len(set(frames)),
        "CLI_V2_TIMEFRAMES")
    optimize = op.startswith(("GRID_", "GENETIC_"))
    cores = plan["Cores"]
    require((type(cores) is int and cores >= 1) if optimize else (cores is None and len(frames) == 1),
            "CLI_V2_CORES_OR_BACKTEST_TIMEFRAME")
    mode = plan["DataMode"]
    require(isinstance(mode, str) and mode in MODES, "CLI_V2_DATA_MODE")
    expected = {"Mxm.Cloud.algo", "optimization.json" if optimize else "backtest.cbotset"}
    if mode.endswith("-csv"):
        expected.add("authentic-data.csv")
    hashes = plan["InputsSha256"]
    fields(hashes, expected, "CLI_V2_INPUT_ALLOWLIST")
    require(all(hex_value(h, 64) for h in hashes.values()), "CLI_V2_INPUT_HASH_SHAPE")

    # Exact placeholders are not values or a credential-binding facility.
    # The research request never supplies account, password or arbitrary flags.
    common = ["--ctid=<PRIVATE_CTID>", "--pwd-file=/auth/ctid.pwd", "--account=<APPROVED_NATIVE_LOGIN>",
        "--broker=Pepperstone", "--symbol=" + symbol,
        "--start=" + start.strftime("%d/%m/%Y %H:%M"), "--end=" + end.strftime("%d/%m/%Y %H:%M"),
        "--balance=300", "--data-mode=" + mode, "--precise-conversion"]
    if mode.endswith("-csv"):
        common.append("--data-file=/input/authentic-data.csv")
    cost = plan["Cost"]
    fields(cost, ("CommissionMode", "CommissionAmount", "CommissionType", "SpreadPips"), "CLI_V2_COST_FIELDS")
    if cost["CommissionMode"] == "AUTO":
        require(cost["CommissionAmount"] is None and cost["CommissionType"] is None, "CLI_V2_AUTO_COST")
        common.append("--commission-auto")
    else:
        require(cost["CommissionMode"] == "FIXED" and isinstance(cost["CommissionType"], str) and
            cost["CommissionType"] in COMMISSION_TYPES, "CLI_V2_FIXED_COST")
        common += ["--commission=" + decimal_value(cost["CommissionAmount"], "CLI_V2_COMMISSION"),
                   "--commission-type=" + cost["CommissionType"]]
    if cost["SpreadPips"] is not None:
        require(mode not in ("ticks","tick-csv"), "CLI_V2_TICK_DATA_PROVIDES_SPREAD")
        common.append("--spread=" + decimal_value(cost["SpreadPips"], "CLI_V2_SPREAD"))
    criteria = plan["Criteria"]
    mc = plan["MonteCarlo"]
    if optimize:
        require(mc is None, "CLI_V2_MC_NOT_OPTIMIZER")
        args = ["optimize", "/input/Mxm.Cloud.algo", *common, "--params=/input/optimization.json",
                "--timeframe=" + ",".join(frames), "--cores=" + str(cores),
                "--method=" + ("grid" if op.startswith("GRID_") else "genetic"),
                "--optres=/results/result.optres", "--passes-dir=/results/passes"]
        if op.endswith("COMMON_BOOK"):
            require(criteria is None, "CLI_V2_FITNESS_CRITERIA_EXCLUSIVE")
            args.append("--fitness")
        else:
            require(type(criteria) is dict and bool(criteria) and all(
                k in CRITERIA and v in ("max", "min") for k, v in criteria.items()), "CLI_V2_NATIVE_CRITERIA")
            args.append("--criteria=" + ",".join(k + ":" + criteria[k] for k in sorted(criteria)))
    else:
        require(criteria is None, "CLI_V2_BACKTEST_NOT_OPTIMIZER")
        args = ["backtest", "/input/Mxm.Cloud.algo", "/input/backtest.cbotset", *common,
                "--period=" + frames[0], "--report-json=/results/backtest.json"]
        if op == "BACKTEST_NATIVE_MC":
            fields(mc, ("Method", "Iterations", "Seed", "BlockSize"), "CLI_V2_MC_FIELDS")
            method, iterations, seed, block = (mc[k] for k in ("Method", "Iterations", "Seed", "BlockSize"))
            require(method in ("reshuffle", "bootstrap", "block", "stationary", "synthetic") and
                type(iterations) is int and 100 <= iterations <= (1000 if method == "synthetic" else 100000) and
                type(seed) is int and ((type(block) is int and block > 0) if method in ("block", "stationary")
                else block is None), "CLI_V2_MC_VALUES")
            args += ["--mc-method=" + method, "--mc-iterations=" + str(iterations),
                     "--mc-seed=" + str(seed), "--mc-starting-equity=300", "--mc-output=/results/native-monte-carlo.json"]
            if block is not None:
                args.append("--mc-block-size=" + str(block))
        else:
            require(mc is None, "CLI_V2_MC_NOT_REQUESTED")
    canonical = json.dumps(plan, sort_keys=True, separators=(",", ":"), ensure_ascii=True).encode()
    return {
        "Schema": "MXM_CLI_HISTORICAL_CONTRACT_V2",
        "PlanSha256": hashlib.sha256(canonical).hexdigest(),
        "SourceRevision": plan["SourceRevision"], "InputsSha256": hashes, "Operation": op, "Image": IMAGE,
        "CommandTemplate": args,
        "PriorAuthEvidence": {"Revision": AUTH_V7_REVISION, "CodeSha256": AUTH_V7_CODE,
            "AccountValidatorBlob": AUTH_V7_ACCOUNT_VALIDATOR_BLOB, "Run": AUTH_V7_RUN,
            "Scope": "AUTHENTICATE_ONLY", "RuntimeBypassListVisible": False, "CredentialAuthorityReadOnly": False},
        "AuthenticationTemplateReference": ["accounts", "-q", "--ctid=<PRIVATE_CTID>", "--pwd-file=/auth/ctid.pwd",
            "--account=<APPROVED_NATIVE_LOGIN>", "--broker=Pepperstone"],
        "AuthenticationMountsAlgo": False, "RealCredentialsRead": False, "RealAuthenticationAttempted": False,
        "ExecutionAuthorized": False, "InputBytesAndDependencyClosureVerified": False,
        "LinuxCliInternalSandboxCertified": False, "CBotCredentialIsolationCertified": False,
        "NativeStatisticsRepresentCommonBook": False, "NativeMonteCarloRepresentsCommonBook": False,
        "Orders": 0, "CloudActivated": False, "Promoted": False
    }


def main():
    parser = argparse.ArgumentParser(description="Compile an inert historical CLI contract; no executor")
    parser.add_argument("--plan", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    # Refuse duplicate JSON keys rather than silently accepting a different
    # plan than the one a reviewer inspected.
    def unique(pairs):
        row = {}
        for key, value in pairs:
            require(key not in row, "CLI_V2_DUPLICATE_JSON_KEY")
            row[key] = value
        return row
    plan = json.loads(args.plan.read_text(), object_pairs_hook=unique)
    receipt = compile_plan(plan)
    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(json.dumps(receipt, sort_keys=True, indent=2) + "\n")


if __name__ == "__main__":
    main()
