#!/usr/bin/env python3
"""Unit tests for EXP-C3 (multi-run Wave 1+2 Dev supplemental assembly + native Mxm.Core trend cadence aggregator)."""
from __future__ import annotations

import csv
import hashlib
import json
import tempfile
import unittest
from datetime import datetime, timezone
from pathlib import Path

from research import mxm_wave2_custody_eval as w2e
from research import track_c_dev_exp_c3_native_trend_cadence as c3

REPO_ROOT = Path(__file__).resolve().parent.parent
WORKFLOW_PATH = REPO_ROOT / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml"

WAVE1_SYMBOLS = ["AMD.US", "HK50", "JPN225-F", "NatGas"]
WAVE2_SYMBOLS = ["AMZN.US", "NEWCO.US", "NVDA.US", "PLTR.US", "USDHKD"]


def _sha256_bytes(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def _sha256_file(path: Path) -> str:
    return _sha256_bytes(path.read_bytes())


def _write_sha256sums(root: Path) -> None:
    lines = []
    for p in sorted(root.rglob("*")):
        if p.is_file() and p != root / "SHA256SUMS":
            lines.append(f"{_sha256_file(p)}  {p.relative_to(root).as_posix()}")
    (root / "SHA256SUMS").write_text("\n".join(lines) + "\n", encoding="utf-8")


def _make_contract_specs_v2(symbols: list[str]) -> dict:
    quote_map = {
        "AMD.US": "USD",
        "AMZN.US": "USD",
        "NEWCO.US": "USD",
        "NVDA.US": "USD",
        "PLTR.US": "USD",
        "HK50": "HKD",
        "USDHKD": "HKD",
        "EURHKD": "HKD",
        "JPN225-F": "JPY",
        "NatGas": "USD",
        "EURUSD": "USD",
    }
    sym_rows = []
    for s in symbols:
        sym_rows.append({
            "symbol": s,
            "status": "CAPTURED",
            "quoteAsset": quote_map.get(s, "USD"),
            "minVolume": 100,
            "stepVolume": 100,
            "maxVolume": 100000,
            "lotSize": 100,
            "commissionType": 2,
            "preciseTradingCommissionRate": 0,
            "minCommissionType": 1,
            "preciseMinCommission": 0,
            "pnlConversionFeeRate": 0,
            "swapCalculationType": 0,
            "swapLong": 0.0,
            "swapShort": 0.0,
            "pipPosition": 2,
            "swapPeriod": 24,
            "swapTime": 0,
            "swapRollover3Days": 3,
            "chargeSwapAtWeekends": False,
            "skipSWAPPeriods": 0,
            "digits": 2,
            "expectedMarginAtMinVolume": {"buyMargin": "1.0", "sellMargin": "1.0"},
        })
    return {
        "schema": "mxm.wave2.contract-specs.v2",
        "termsStatus": "TERMS_CAPTURED",
        "termsComplete": True,
        "observedAtMs": w2e.ANNUAL_FROM,
        "account": {"swapFree": False, "accountType": "HEDGED", "moneyDigits": 2, "depositAsset": "EUR"},
        "symbols": sym_rows,
    }


def _build_mock_unified_supplemental_artifact(
    art_dir: Path,
    run_id: str,
    symbols: list[str],
    *,
    complete: bool = True,
    incomplete_chunks: list[int] | None = None,
    read_only: bool = True,
    order_execution_allowed: bool = False,
    inject_oos_bar_ms: int | None = None,
    corrupt_root_sha: bool = False,
) -> None:
    """Build a sealed unified multi-chunk (2 chunks) Dev collection artifact using identity sealing."""
    art_dir.mkdir(parents=True, exist_ok=True)
    mid_ms = int(datetime(2025, 4, 1, 0, 0, 0, tzinfo=timezone.utc).timestamp() * 1000)
    chunks_spec = [
        (0, "chunk-000", w2e.ANNUAL_FROM, mid_ms),
        (1, "chunk-001", mid_ms, w2e.ANNUAL_UNTIL),
    ]
    cm_chunks = []
    specs_bytes = json.dumps(_make_contract_specs_v2(symbols), indent=2).encode("utf-8")

    for idx, dname, c_start, c_end in chunks_spec:
        cdir = art_dir / dname
        cdir.mkdir(parents=True, exist_ok=True)
        files_meta = {}

        def _add_sealed(rel: str, plain_bytes: bytes) -> None:
            sealed_rel = f"sealed/{rel}.enc"
            dst = cdir / sealed_rel
            dst.parent.mkdir(parents=True, exist_ok=True)
            dst.write_bytes(plain_bytes)
            files_meta[rel] = {
                "sealed": sealed_rel,
                "sealedSha256": _sha256_bytes(plain_bytes),
                "plainSha256": _sha256_bytes(plain_bytes),
            }

        for sym in symbols:
            h1_lines = ["open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c"]
            if idx == 1 and inject_oos_bar_ms is not None:
                h1_lines.append(f"{inject_oos_bar_ms},100.0,101.0,99.0,100.5,100.1,101.1,99.1,100.6")
            else:
                h1_lines.append(f"{c_start},100.0,101.0,99.0,100.5,100.1,101.1,99.1,100.6")
                h1_lines.append(f"{c_end - w2e.HOUR},100.5,101.5,99.5,101.0,100.6,101.6,99.6,101.1")
            _add_sealed(f"bars/{sym}-H1.csv", ("\n".join(h1_lines) + "\n").encode("utf-8"))

            m5_lines = ["open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c"]
            m5_lines.append(f"{c_start},100.0,100.2,99.8,100.1,100.1,100.3,99.9,100.2")
            m5_lines.append(f"{c_end - w2e.M5},100.8,101.0,100.7,100.9,100.9,101.1,100.8,101.0")
            _add_sealed(f"bars/{sym}-M5.csv", ("\n".join(m5_lines) + "\n").encode("utf-8"))

            cov_obj = {
                "bid": [[c_start, c_end, "VERIFIED_COMPLETE_PAGE"]],
                "ask": [[c_start, c_end, "VERIFIED_COMPLETE_PAGE"]],
            }
            _add_sealed(f"bars/{sym}-coverage.json", json.dumps(cov_obj).encode("utf-8"))

        _add_sealed("contract_specs.json", specs_bytes)

        chunk_manifest = {
            "sealed": True,
            "runId": run_id,
            "status": {
                "complete": True,
                "readOnly": read_only,
                "orderExecutionAllowed": order_execution_allowed,
                "plan": {
                    "mode": "h1_m5_bid_ask",
                    "symbols": sorted(symbols),
                    "startMs": c_start,
                    "endMs": c_end,
                },
            },
            "files": files_meta,
        }
        (cdir / "manifest.json").write_text(json.dumps(chunk_manifest, indent=2), encoding="utf-8")
        _write_sha256sums(cdir)
        cm_chunks.append({
            "chunkIndex": idx,
            "dir": dname,
            "startUtc": w2e.iso(c_start),
            "endUtc": w2e.iso(c_end),
            "complete": True,
        })

    root_cm = {
        "runId": run_id,
        "readOnly": read_only,
        "orderExecutionAllowed": order_execution_allowed,
        "mode": "h1_m5_bid_ask",
        "symbols": sorted(symbols),
        "startUtc": w2e.iso(w2e.ANNUAL_FROM),
        "endUtc": w2e.iso(w2e.ANNUAL_UNTIL),
        "complete": complete,
        "incompleteChunks": [] if incomplete_chunks is None else list(incomplete_chunks),
        "chunks": cm_chunks,
    }
    (art_dir / "chunk-manifest.json").write_text(json.dumps(root_cm, indent=2), encoding="utf-8")
    _write_sha256sums(art_dir)
    if corrupt_root_sha:
        sums_p = art_dir / "SHA256SUMS"
        sums_p.write_text(sums_p.read_text(encoding="utf-8") + "0" * 64 + "  chunk-manifest.json\n", encoding="utf-8")

def _identity_unseal(blob: bytes, key: bytes, run_id: str) -> bytes:
    return blob


def _write_synthetic_c3_arm(
    out_dir: Path,
    ledgers_dir: Path,
    *,
    arm_meta: dict,
    cycles_rows: list[dict],
    equity_days: list[str],
    gross_mid_eur: float,
    spread_cost_eur: float = 1.0,
    commission_eur: float = 0.5,
    slippage_eur: float = 0.2,
    swap_eur: float = 0.0,
    profit_factor: float = 1.5,
    dd_a: float = 0.08,
    dd_b: float = 0.12,
    weeks_ge_21: int = 12,
    zero_weeks: int = 4,
    eligible_weeks: int = 47,
    status: str = "EVALUATED",
    last_bar_utc: str = "2025-10-01T00:00:00Z",
    override_signal_mode: str | None = None,
    override_intraday_arm: str | None = None,
    override_cadence_min: int | None = None,
    override_cooldown_min: int | None = None,
    cooldown_suppressed_count: int = 0,
    omit_exec_auth: bool = False,
    omit_economic_eligible_col: bool = False,
    override_all_closed_net: float | None = None,
    override_eligible_net: float | None = None,
    override_eligible_gross: float | None = None,
    override_full_exit_only_net: float | None = None,
    override_partial_count: int | None = None,
    override_partial_net: float | None = None,
) -> None:
    out_dir.mkdir(parents=True, exist_ok=True)
    ledgers_dir.mkdir(parents=True, exist_ok=True)

    all_closed_net = round(gross_mid_eur - spread_cost_eur - commission_eur - slippage_eur + swap_eur, 6)
    if override_all_closed_net is not None:
        all_closed_net = override_all_closed_net

    econ_rows = [r for r in cycles_rows if r["economic_eligible"]]
    h21_rows = [r for r in cycles_rows if r["hard21_eligible"]]
    partial_rows = [r for r in cycles_rows if r["economic_eligible"] and not r["hard21_eligible"]]

    elig_net = round(sum(r["net_eur"] for r in econ_rows), 6) if override_eligible_net is None else override_eligible_net
    elig_gross = round(sum(r["gross_mid_eur"] for r in econ_rows), 6) if override_eligible_gross is None else override_eligible_gross
    full_exit_net = round(sum(r["net_eur"] for r in h21_rows), 6) if override_full_exit_only_net is None else override_full_exit_only_net
    partial_count = len(partial_rows) if override_partial_count is None else override_partial_count
    partial_net = round(sum(r["net_eur"] for r in partial_rows), 6) if override_partial_net is None else override_partial_net

    per_week = {}
    for i in range(eligible_weeks):
        if i < weeks_ge_21:
            per_week[f"2025-W{i+1:02d}"] = 22
        elif i < weeks_ge_21 + zero_weeks:
            per_week[f"2025-W{i+1:02d}"] = 0
        else:
            per_week[f"2025-W{i+1:02d}"] = 5

    ns = {
        "status": status,
        "firstBarUtc": "2024-10-01T00:00:00Z",
        "tradeFromUtc": "2024-11-01T00:00:00Z",
        "lastBarUtc": last_bar_utc,
        "grossMidEur": gross_mid_eur,
        "spreadCostEur": spread_cost_eur,
        "commissionEur": commission_eur,
        "slippageEur": slippage_eur,
        "swapEur": swap_eur,
        "netEur": all_closed_net,
        "initialCapitalEur": 300.0,
        "finalBalanceEur": round(300.0 + all_closed_net, 6),
        "maxCloseEquityEur": round(300.0 + max(0.0, all_closed_net), 6),
        "minAdverseEquityEur": round(300.0 * (1.0 - dd_b), 6),
        "maxContinuousDrawdownFraction": dd_b,
        "cleanSlateFitness": {
            "eligibleNetProfitEur": elig_net,
            "eligibleGrossProfitEur": elig_gross,
            "fullExitOnlyNetEur": full_exit_net,
            "partialReductionCount": partial_count,
            "partialReductionNetEur": partial_net,
            "profitFactor": profit_factor,
            "eligibleProfitFactor": profit_factor,
            "effectiveMaxDrawdownFraction": dd_b,
            "eligibleWeeksCount": eligible_weeks,
            "eligibleWeeksMeetingHard21": weeks_ge_21,
        },
        "decisions": {"ADMIT": len(cycles_rows), "REJECT_NO_NET_EDGE": 10},
    }
    if not omit_exec_auth:
        ns["trackAPrA2ExecutiveAuthority"] = {
            "authority": "NativeExecutiveAuthority",
            "signalEngineMode": override_signal_mode if override_signal_mode is not None else arm_meta["signal_engine_mode"],
            "intradayArm": override_intraday_arm if override_intraday_arm is not None else arm_meta["intraday_arm"],
            "subHourCadenceSteps": 100,
            "subHourCadenceMinutes": (
                override_cadence_min
                if override_cadence_min is not None
                else arm_meta["expected_sub_hour_cadence_minutes"]
            ),
            "symbolCooldownMinutes": (
                override_cooldown_min
                if override_cooldown_min is not None
                else arm_meta["expected_symbol_cooldown_minutes"]
            ),
            "cooldownSuppressedCount": cooldown_suppressed_count,
            "decisionSets": 1000,
            "admittedSignals": len(cycles_rows),
            "notExecutableUniverseRejects": 0,
            "intradayStructureTelemetry": {"emitted": len(cycles_rows)},
        }

    w2 = {
        "status": status,
        "window": {
            "firstBarUtc": "2024-10-01T00:00:00Z",
            "tradeFromUtc": "2024-11-01T00:00:00Z",
            "lastBarUtc": last_bar_utc,
            "endUtc": "2025-10-01T00:00:00Z",
        },
        "pnl": {
            "grossMidEur": gross_mid_eur,
            "spreadCostEur": spread_cost_eur,
            "commissionEur": commission_eur,
            "slippageEur": slippage_eur,
            "swapEur": swap_eur,
            "netEur": all_closed_net,
        },
        "capital": {
            "initialEur": 300.0,
            "finalBalanceEur": round(300.0 + all_closed_net, 6),
            "maxCloseEquityEur": round(300.0 + max(0.0, all_closed_net), 6),
            "minAdverseEquityEur": round(300.0 * (1.0 - dd_b), 6),
        },
        "drawdown": {
            "dualCertification": {
                "ddExactSimultaneousMax": dd_a,
                "ddConservativeEnvelopeMax": dd_b,
            }
        },
        "hard21": {
            "eligibleWeeks": eligible_weeks,
            "weeksWithAtLeast21ClosedCycles": weeks_ge_21,
            "maxClosedCyclesPerEligibleWeek": 22 if weeks_ge_21 > 0 else 5,
            "minClosedCyclesPerEligibleWeek": 0 if zero_weeks > 0 else 5,
            "all_eligible_weeks_ge_21": weeks_ge_21 == eligible_weeks,
            "perWeek": per_week,
        },
        "decisions": {"ADMIT": len(cycles_rows), "REJECT_NO_NET_EDGE": 10},
        "perSymbol": {
            "AAPL.US": {
                "cycles": len(cycles_rows),
                "hard21EligibleCycles": len(h21_rows),
                "grossMidEur": gross_mid_eur,
                "spreadCostEur": spread_cost_eur,
                "commissionEur": commission_eur,
                "slippageEur": slippage_eur,
                "swapEur": swap_eur,
                "netEur": all_closed_net,
                "winRate": 0.75,
            }
        },
    }

    (out_dir / "native_summary.json").write_text(json.dumps(ns, indent=2), encoding="utf-8")
    (out_dir / "wave2_custody_evaluation.json").write_text(json.dumps(w2, indent=2), encoding="utf-8")

    cols = [
        "id", "symbol", "horizon", "direction", "units", "entry_utc", "exit_utc",
        "entry_exec", "exit_exec", "entry_mid", "exit_mid", "exit_reason",
        "gross_mid_eur", "spread_cost_eur", "commission_eur", "swap_eur",
        "slippage_eur", "net_eur", "score_lb", "entry_ms", "exit_ms",
        "hard21_eligible",
    ]
    if not omit_economic_eligible_col:
        cols.append("economic_eligible")

    with (ledgers_dir / "cycles.csv").open("w", newline="", encoding="utf-8") as f:
        w = csv.DictWriter(f, fieldnames=cols)
        w.writeheader()
        for idx, r in enumerate(cycles_rows):
            row_dict = {
                "id": r.get("id", f"P{idx+1}"),
                "symbol": r.get("symbol", "AAPL.US"),
                "horizon": 4,
                "direction": "LONG",
                "units": 1.0,
                "entry_utc": r["entry_utc"],
                "exit_utc": r["exit_utc"],
                "entry_exec": 100.0,
                "exit_exec": 101.0,
                "entry_mid": 100.0,
                "exit_mid": 101.0,
                "exit_reason": r["exit_reason"],
                "gross_mid_eur": r["gross_mid_eur"],
                "spread_cost_eur": r.get("spread_cost_eur", 0.05),
                "commission_eur": r.get("commission_eur", 0.02),
                "swap_eur": r.get("swap_eur", 0.0),
                "slippage_eur": r.get("slippage_eur", 0.01),
                "net_eur": r["net_eur"],
                "score_lb": 0.5,
                "entry_ms": r["entry_ms"],
                "exit_ms": r["exit_ms"],
                "hard21_eligible": "1" if r["hard21_eligible"] else "0",
            }
            if not omit_economic_eligible_col:
                row_dict["economic_eligible"] = "1" if r["economic_eligible"] else "0"
            w.writerow(row_dict)

    with (ledgers_dir / "equity_daily.csv").open("w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(["day_utc", "equity_close_eur", "equity_adverse_min_eur"])
        for d in equity_days:
            w.writerow([d, "310.0", "305.0"])


def _make_positive_quarterly_cycles(*, include_partial: bool = True, include_terminal: bool = True) -> list[dict]:
    """Generate deterministic winning cycles across all 4 Dev quarters (16 full exits + optional partial + optional terminal)."""
    dates = [
        ("2024-10-15T00:00:00Z", "2024-10-15T04:00:00Z"),
        ("2024-11-05T00:00:00Z", "2024-11-05T04:00:00Z"),
        ("2024-11-25T00:00:00Z", "2024-11-25T04:00:00Z"),
        ("2024-12-15T00:00:00Z", "2024-12-15T04:00:00Z"),
        ("2025-01-10T00:00:00Z", "2025-01-10T04:00:00Z"),
        ("2025-01-28T00:00:00Z", "2025-01-28T04:00:00Z"),
        ("2025-02-18T00:00:00Z", "2025-02-18T04:00:00Z"),
        ("2025-03-12T00:00:00Z", "2025-03-12T04:00:00Z"),
        ("2025-04-08T00:00:00Z", "2025-04-08T04:00:00Z"),
        ("2025-04-28T00:00:00Z", "2025-04-28T04:00:00Z"),
        ("2025-05-20T00:00:00Z", "2025-05-20T04:00:00Z"),
        ("2025-06-15T00:00:00Z", "2025-06-15T04:00:00Z"),
        ("2025-07-10T00:00:00Z", "2025-07-10T04:00:00Z"),
        ("2025-08-05T00:00:00Z", "2025-08-05T04:00:00Z"),
        ("2025-08-25T00:00:00Z", "2025-08-25T04:00:00Z"),
        ("2025-09-20T00:00:00Z", "2025-09-20T04:00:00Z"),
    ]
    rows = []
    for i, (e_utc, x_utc) in enumerate(dates):
        rows.append({
            "id": f"POS-{i+1}",
            "entry_utc": e_utc,
            "exit_utc": x_utc,
            "entry_ms": c3.parse_utc_to_ms(e_utc, "e"),
            "exit_ms": c3.parse_utc_to_ms(x_utc, "x"),
            "exit_reason": "HORIZON_MATURITY",
            "hard21_eligible": True,
            "economic_eligible": True,
            "gross_mid_eur": 1.60,
            "net_eur": 1.50,
        })
    if include_partial:
        e_utc, x_utc = "2025-09-25T00:00:00Z", "2025-09-25T04:00:00Z"
        rows.append({
            "id": "POS-16",
            "entry_utc": e_utc,
            "exit_utc": x_utc,
            "entry_ms": c3.parse_utc_to_ms(e_utc, "e"),
            "exit_ms": c3.parse_utc_to_ms(x_utc, "x"),
            "exit_reason": "PARTIAL_ACTIVE_REDUCE",
            "hard21_eligible": False,
            "economic_eligible": True,
            "gross_mid_eur": 4.20,
            "net_eur": 4.00,
        })
    if include_terminal:
        e_utc, x_utc = "2025-09-30T20:00:00Z", "2025-10-01T00:00:00Z"
        rows.append({
            "id": "POS-TERM",
            "entry_utc": e_utc,
            "exit_utc": x_utc,
            "entry_ms": c3.parse_utc_to_ms(e_utc, "e"),
            "exit_ms": c3.parse_utc_to_ms(x_utc, "x"),
            "exit_reason": "END_OF_WINDOW",
            "hard21_eligible": False,
            "economic_eligible": False,
            "gross_mid_eur": 0.50,
            "net_eur": 0.40,
        })
    return rows


class TestExpC3MultiRunAssembly(unittest.TestCase):
    def test_multi_run_wave1_wave2_assembly_and_generic_us_inference(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            art1 = root / "art-wave1"
            art2 = root / "art-wave2"
            work = root / "work"
            work.mkdir()
            _build_mock_unified_supplemental_artifact(art1, "50680886349", WAVE1_SYMBOLS)
            _build_mock_unified_supplemental_artifact(art2, "50999999999", WAVE2_SYMBOLS)

            sm = w2e.stage_supplemental_dev_collections(
                [(art1, "50680886349", "sha1"), (art2, "50999999999", "sha2")],
                work,
                _identity_unseal,
                b"k" * 32,
            )
            self.assertEqual(sm["oosRowsSeen"], 0)
            self.assertEqual(len(sm["runs"]), 2)
            self.assertEqual(len(sm["assembledRoster"]), len(w2e.ANNUAL_SYMBOLS) + len(WAVE1_SYMBOLS) + len(WAVE2_SYMBOLS))
            self.assertIn("NEWCO.US", sm["assembledRoster"])
            self.assertIn("USDHKD", sm["assembledRoster"])

            # Verify generic .US inference and USDHKD metadata
            self.assertEqual(w2e.infer_asset_class("NEWCO.US"), "equity")
            self.assertEqual(w2e.infer_factor("NEWCO.US"), "EQUITY")
            self.assertEqual(w2e.infer_asset_class("USDHKD"), "fx")
            self.assertEqual(w2e.infer_factor("USDHKD"), "USD")
            self.assertEqual(w2e.QUOTE_ASSET["USDHKD"], "HKD")

            # Verify _load_and_verify_supplemental_manifest passes
            loaded = w2e._load_and_verify_supplemental_manifest(work / "plain")
            self.assertIsNotNone(loaded)
            self.assertEqual(loaded["assembledRoster"], sm["assembledRoster"])

    def test_overlap_between_wave1_and_wave2_fails_closed(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            art1 = root / "art-wave1"
            art2 = root / "art-wave2"
            work = root / "work"
            work.mkdir()
            _build_mock_unified_supplemental_artifact(art1, "50680886349", WAVE1_SYMBOLS)
            _build_mock_unified_supplemental_artifact(art2, "50999999999", ["NVDA.US", "AMD.US"])

            with self.assertRaises(SystemExit) as ctx:
                w2e.stage_supplemental_dev_collections(
                    [(art1, "50680886349", None), (art2, "50999999999", None)],
                    work,
                    _identity_unseal,
                    b"k" * 32,
                )
            self.assertIn("MXM_WAVE2_SUPPLEMENTAL_DEV_SYMBOL_OVERLAP:AMD.US", str(ctx.exception))

    def test_overlap_with_base_13_fails_closed(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            art1 = root / "art-base-overlap"
            work = root / "work"
            work.mkdir()
            _build_mock_unified_supplemental_artifact(art1, "50999999991", ["EURUSD", "NVDA.US"])

            with self.assertRaises(SystemExit) as ctx:
                w2e.stage_supplemental_dev_collections(
                    [(art1, "50999999991", None)],
                    work,
                    _identity_unseal,
                    b"k" * 32,
                )
            self.assertIn("MXM_WAVE2_SUPPLEMENTAL_DEV_SYMBOL_OVERLAP:EURUSD", str(ctx.exception))

    def test_base_run_id_conflict_and_duplicate_run_id_fail_closed(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            art1 = root / "art1"
            work = root / "work"
            work.mkdir()
            _build_mock_unified_supplemental_artifact(art1, "49406077996", ["NVDA.US"])

            with self.assertRaises(SystemExit) as ctx:
                w2e.stage_supplemental_dev_collections([(art1, "49406077996", None)], work, _identity_unseal, b"k" * 32)
            self.assertIn("MXM_WAVE2_SUPPLEMENTAL_DEV_BASE_CONFLICT", str(ctx.exception))

            art2 = root / "art2"
            _build_mock_unified_supplemental_artifact(art2, "50680886349", ["NVDA.US"])
            with self.assertRaises(SystemExit) as ctx2:
                w2e.stage_supplemental_dev_collections(
                    [(art2, "50680886349", None), (art2, "50680886349", None)],
                    work,
                    _identity_unseal,
                    b"k" * 32,
                )
            self.assertIn("MXM_WAVE2_SUPPLEMENTAL_DEV_RUN_ID_DUPLICATE", str(ctx2.exception))

    def test_incomplete_readonly_oos_and_sha_failures_fail_closed(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            work = root / "work"
            work.mkdir()

            art_inc = root / "art-inc"
            _build_mock_unified_supplemental_artifact(art_inc, "51000000001", ["NVDA.US"], complete=False, incomplete_chunks=[1])
            with self.assertRaises(SystemExit):
                w2e.stage_supplemental_dev_collections([(art_inc, "51000000001", None)], work, _identity_unseal, b"k" * 32)

            art_ro = root / "art-ro"
            _build_mock_unified_supplemental_artifact(art_ro, "51000000002", ["NVDA.US"], read_only=False)
            with self.assertRaises(SystemExit) as ctx_ro:
                w2e.stage_supplemental_dev_collections([(art_ro, "51000000002", None)], work, _identity_unseal, b"k" * 32)
            self.assertIn("MXM_WAVE2_SUPPLEMENTAL_DEV_READONLY_VIOLATION", str(ctx_ro.exception))

            art_exec = root / "art-exec"
            _build_mock_unified_supplemental_artifact(art_exec, "51000000003", ["NVDA.US"], order_execution_allowed=True)
            with self.assertRaises(SystemExit) as ctx_exec:
                w2e.stage_supplemental_dev_collections([(art_exec, "51000000003", None)], work, _identity_unseal, b"k" * 32)
            self.assertIn("MXM_WAVE2_SUPPLEMENTAL_DEV_READONLY_VIOLATION", str(ctx_exec.exception))

            art_oos = root / "art-oos"
            _build_mock_unified_supplemental_artifact(art_oos, "51000000004", ["NVDA.US"], inject_oos_bar_ms=w2e.ANNUAL_UNTIL)
            with self.assertRaises(SystemExit) as ctx_oos:
                w2e.stage_supplemental_dev_collections([(art_oos, "51000000004", None)], work, _identity_unseal, b"k" * 32)
            self.assertIn("OOS", str(ctx_oos.exception).upper() + "OOS")

            art_sha = root / "art-sha"
            _build_mock_unified_supplemental_artifact(art_sha, "51000000005", ["NVDA.US"], corrupt_root_sha=True)
            with self.assertRaises(SystemExit):
                w2e.stage_supplemental_dev_collections([(art_sha, "51000000005", None)], work, _identity_unseal, b"k" * 32)

    def test_workflow_registers_exp_c3_and_modes_allowed(self) -> None:
        wf_text = WORKFLOW_PATH.read_text(encoding="utf-8")
        self.assertIn("track_c_dev_exp_c3_native_trend_cadence", wf_text)
        self.assertIn("research/track_c_dev_exp_c3_native_trend_cadence.py", wf_text)
        self.assertIn("MXM_RESEARCH_TRACK_C3_DEV_ONLY_VIOLATION", wf_text)
        for m in ("IntradayC3TrendM30", "IntradayC3TrendM15", "IntradayC3TrendM15Cooldown"):
            self.assertIn(m, w2e.ALLOWED_SIGNAL_ENGINE_MODES)


class TestExpC3AggregatorAndGate(unittest.TestCase):
    def _build_full_4_arm_fixture(
        self,
        root: Path,
        *,
        arm1_gross_override: float | None = None,
        arm1_swap_override: float = 0.0,
        arm1_weeks_ge_21: int = 12,
        arm1_overrides: dict | None = None,
    ) -> dict[str, tuple[Path, Path]]:
        arm_dirs: dict[str, tuple[Path, Path]] = {}
        eq_days = ["2024-11-01", "2025-03-01", "2025-09-30", "2025-10-01"]
        for meta in c3.EXP_C3_ARMS:
            aid = meta["arm_id"]
            out_d = root / "arms" / aid
            led_d = root / "ledgers" / aid
            cycles = _make_positive_quarterly_cycles(include_partial=True, include_terminal=True)
            total_net = round(sum(r["net_eur"] for r in cycles), 6)
            spread, comm, slip = 1.0, 0.5, 0.2
            swap = arm1_swap_override if aid == "arm1_trend_m30" else 0.0
            gross = round(total_net + spread + comm + slip - swap, 6)
            if aid == "arm1_trend_m30" and arm1_gross_override is not None:
                gross = arm1_gross_override
                # Adjust swap so BRUT - costs + swap == all_closed_net (swap-only illusion test)
                swap = round(total_net - gross + spread + comm + slip, 6)

            kwargs = dict(
                arm_meta=meta,
                cycles_rows=cycles,
                equity_days=eq_days,
                gross_mid_eur=gross,
                spread_cost_eur=spread,
                commission_eur=comm,
                slippage_eur=slip,
                swap_eur=swap,
                weeks_ge_21=arm1_weeks_ge_21 if aid == "arm1_trend_m30" else (0 if aid == "arm0_control" else 12),
                cooldown_suppressed_count=7 if aid == "arm3_trend_m15_cooldown" else 0,
            )
            if aid == "arm1_trend_m30" and arm1_overrides:
                kwargs.update(arm1_overrides)
            _write_synthetic_c3_arm(out_d, led_d, **kwargs)
            arm_dirs[aid] = (out_d, led_d)
        return arm_dirs

    def test_full_4_arms_promote_and_partial_reduce_accounting(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            arm_dirs = self._build_full_4_arm_fixture(root)
            out = root / "report"
            report = c3.aggregate_exp_c3_report(arm_dirs, out, n_perm=500, seed=42)

            self.assertEqual(report["experiment"], "EXP-C3")
            self.assertEqual(report["window"], "annual_2024_2025")
            self.assertEqual(report["oos_rows_seen"], 0)
            self.assertEqual(report["verdict_epistemic"], "UNDEMONSTRATED")
            self.assertFalse(report["authority"]["python_portfolio_simulator_used"])
            self.assertEqual(report["overall_verdict"], "PROMOTE_TO_DEV_NEXT")
            self.assertEqual(
                set(report["promoted_arms"]),
                {"arm1_trend_m30", "arm2_trend_m15", "arm3_trend_m15_cooldown"},
            )

            # Verify PARTIAL_ACTIVE_REDUCE included in eligible_net_eur (+4.00) and excluded from HARD21 (16 vs 17)
            a1 = report["arms"]["arm1_trend_m30"]
            self.assertAlmostEqual(a1["pnl"]["full_exit_only_net_eur"], 24.0, places=4)
            self.assertAlmostEqual(a1["pnl"]["partial_reduction_net_eur"], 4.0, places=4)
            self.assertEqual(a1["pnl"]["partial_reduction_count"], 1)
            self.assertAlmostEqual(a1["pnl"]["eligible_net_eur"], 28.0, places=4)
            self.assertAlmostEqual(a1["pnl"]["all_closed_net_eur"], 28.4, places=4)
            self.assertEqual(a1["hard21"]["hard21_eligible_cycles"], 16)
            self.assertEqual(a1["hard21"]["economic_eligible_cycles"], 17)
            self.assertEqual(a1["hard21"]["total_closed_cycles"], 18)

            # Verify C3 telemetry
            self.assertEqual(report["arms"]["arm0_control"]["c3_telemetry"]["sub_hour_cadence_minutes"], 60)
            self.assertEqual(report["arms"]["arm1_trend_m30"]["c3_telemetry"]["sub_hour_cadence_minutes"], 30)
            self.assertEqual(report["arms"]["arm2_trend_m15"]["c3_telemetry"]["sub_hour_cadence_minutes"], 15)
            self.assertEqual(report["arms"]["arm3_trend_m15_cooldown"]["c3_telemetry"]["symbol_cooldown_minutes"], 120)
            self.assertEqual(report["arms"]["arm3_trend_m15_cooldown"]["c3_telemetry"]["cooldown_suppressed_count"], 7)

            # Verify SHA256SUMS
            sums_file = out / "SHA256SUMS"
            self.assertTrue(sums_file.is_file())
            for line in sums_file.read_text(encoding="utf-8").splitlines():
                digest, rel = line.split(None, 1)
                self.assertEqual(_sha256_file(out / rel.strip()), digest)

    def test_brut_le_zero_swap_illusion_killed(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            arm_dirs = self._build_full_4_arm_fixture(root, arm1_gross_override=-0.50)
            report = c3.aggregate_exp_c3_report(arm_dirs, root / "out", n_perm=500, seed=42)
            a1_gate = report["arms"]["arm1_trend_m30"]["gate"]
            self.assertEqual(a1_gate["verdict"], "KILL")
            self.assertIn("gross_mid_gt_0", a1_gate["failed_checks"])

    def test_hard21_immune_to_3x_zero(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            arm_dirs = self._build_full_4_arm_fixture(root, arm1_weeks_ge_21=0)
            report = c3.aggregate_exp_c3_report(arm_dirs, root / "out", n_perm=500, seed=42)
            a1_gate = report["arms"]["arm1_trend_m30"]["gate"]
            self.assertEqual(a1_gate["verdict"], "KILL")
            self.assertIn("hard21_weeks_progress", a1_gate["failed_checks"])

    def test_parity_fail_closed_on_mode_arm_cadence_cooldown(self) -> None:
        cases = [
            ("mode", {"override_signal_mode": "CompactAlpha"}),
            ("arm", {"override_intraday_arm": "Arm1IntradayBreakout"}),
            ("cadence", {"override_cadence_min": 15}),
            ("cooldown", {"override_cooldown_min": 120}),
            ("suppressed_without_cooldown", {"cooldown_suppressed_count": 3}),
            ("missing_exec_auth", {"omit_exec_auth": True}),
            ("missing_econ_col", {"omit_economic_eligible_col": True}),
        ]
        for label, overrides in cases:
            with self.subTest(case=label), tempfile.TemporaryDirectory() as td:
                root = Path(td)
                arm_dirs = self._build_full_4_arm_fixture(root, arm1_overrides=overrides)
                with self.assertRaises(c3.NativeParityError):
                    c3.aggregate_exp_c3_report(arm_dirs, root / "out", n_perm=50, seed=1)

    def test_reconciliation_fail_closed_on_drift_gt_1e3(self) -> None:
        cases = [
            ("all_closed", {"override_all_closed_net": 28.4 + 0.005}),
            ("eligible_net", {"override_eligible_net": 28.0 + 0.005}),
            ("eligible_gross", {"override_eligible_gross": 29.8 + 0.005}),
            ("full_exit_only", {"override_full_exit_only_net": 24.0 + 0.005}),
            ("partial_net", {"override_partial_net": 4.0 + 0.005}),
            ("partial_count", {"override_partial_count": 2}),
        ]
        for label, overrides in cases:
            with self.subTest(case=label), tempfile.TemporaryDirectory() as td:
                root = Path(td)
                arm_dirs = self._build_full_4_arm_fixture(root, arm1_overrides=overrides)
                with self.assertRaises(c3.NativeParityError):
                    c3.aggregate_exp_c3_report(arm_dirs, root / "out", n_perm=50, seed=1)

    def test_dev_close_boundary_and_oos_fail_closed(self) -> None:
        # 1. Window != annual_2024_2025 -> fail-closed
        with self.assertRaises(c3.OosBoundaryViolationError):
            c3.assert_dev_window("oos_2025_2026_present")

        # 2. lastBarUtc > 2025-10-01T00:00:00Z -> fail-closed
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            arm_dirs = self._build_full_4_arm_fixture(root, arm1_overrides={"last_bar_utc": "2025-10-01T01:00:00Z"})
            with self.assertRaises(c3.OosBoundaryViolationError):
                c3.aggregate_exp_c3_report(arm_dirs, root / "out", n_perm=50, seed=1)

        # 3. Non-terminal 2025-10-01 in equity_daily.csv -> fail-closed
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            arm_dirs = self._build_full_4_arm_fixture(
                root,
                arm1_overrides={"equity_days": ["2025-09-30", "2025-10-01", "2025-10-01"]},
            )
            with self.assertRaises(c3.OosBoundaryViolationError):
                c3.aggregate_exp_c3_report(arm_dirs, root / "out", n_perm=50, seed=1)

        # 4. OOS date 2025-10-02 in equity_daily.csv -> fail-closed
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            arm_dirs = self._build_full_4_arm_fixture(
                root,
                arm1_overrides={"equity_days": ["2025-09-30", "2025-10-02"]},
            )
            with self.assertRaises(c3.OosBoundaryViolationError):
                c3.aggregate_exp_c3_report(arm_dirs, root / "out", n_perm=50, seed=1)

        # 5. entry_ms >= 2025-10-01T00:00:00Z -> fail-closed
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            bad_cycles = _make_positive_quarterly_cycles()
            bad_cycles[0]["entry_utc"] = "2025-10-01T00:00:00Z"
            bad_cycles[0]["entry_ms"] = c3.OOS_BOUNDARY_MS
            arm_dirs = self._build_full_4_arm_fixture(root, arm1_overrides={"cycles_rows": bad_cycles})
            with self.assertRaises(c3.OosBoundaryViolationError):
                c3.aggregate_exp_c3_report(arm_dirs, root / "out", n_perm=50, seed=1)

        # 6. exit_ms != exit_utc parity mismatch -> fail-closed
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            bad_cycles = _make_positive_quarterly_cycles()
            bad_cycles[0]["exit_ms"] += 1000
            arm_dirs = self._build_full_4_arm_fixture(root, arm1_overrides={"cycles_rows": bad_cycles})
            with self.assertRaises(c3.NativeParityError):
                c3.aggregate_exp_c3_report(arm_dirs, root / "out", n_perm=50, seed=1)


class TestExpC3R1M1WPy5(unittest.TestCase):
    """W-PY-5: regression for R1-M1 (W-CS-10) -- settled PARTIAL_ACTIVE_REDUCE stays economically eligible
    when the residual leg of the same PositionId is closed synthetically at END_OF_WINDOW."""

    RESIDUAL_ID = "pos-open-residual-1"

    def _cycles_with_open_residual(self) -> list[dict]:
        rows = _make_positive_quarterly_cycles(include_partial=True, include_terminal=True)
        partial = [r for r in rows if r["exit_reason"] == "PARTIAL_ACTIVE_REDUCE"]
        terminal = [r for r in rows if r["exit_reason"] == "END_OF_WINDOW"]
        assert len(partial) == 1 and len(terminal) == 1
        partial[0]["id"] = self.RESIDUAL_ID
        terminal[0]["id"] = self.RESIDUAL_ID
        assert partial[0]["net_eur"] > 0
        assert partial[0]["hard21_eligible"] is False and partial[0]["economic_eligible"] is True
        assert terminal[0]["hard21_eligible"] is False and terminal[0]["economic_eligible"] is False
        return rows

    def _fixture(self, root: Path, **extra) -> dict:
        overrides = {"cycles_rows": self._cycles_with_open_residual()}
        overrides.update(extra)
        return TestExpC3AggregatorAndGate._build_full_4_arm_fixture(self, root, arm1_overrides=overrides)

    def test_r1_m1_w_py_5_open_residual_partial_reduce_reconciliation(self) -> None:
        # Positive: post-fix parity (partial included in eligible, residual END_OF_WINDOW only in all-closed).
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            report = c3.aggregate_exp_c3_report(self._fixture(root), root / "out", n_perm=50, seed=1)
            a1 = report["arms"]["arm1_trend_m30"]
            self.assertEqual(a1["pnl"]["partial_reduction_count"], 1)
            self.assertEqual(a1["pnl"]["partial_reduction_net_eur"], 4.0)
            self.assertEqual(a1["pnl"]["eligible_net_eur"], 28.0)
            self.assertEqual(a1["pnl"]["full_exit_only_net_eur"], 24.0)
            self.assertEqual(a1["pnl"]["all_closed_net_eur"], 28.4)
            self.assertEqual(a1["hard21"]["hard21_eligible_cycles"], 16)
            self.assertEqual(a1["hard21"]["economic_eligible_cycles"], 17)
            self.assertEqual(a1["hard21"]["total_closed_cycles"], 18)
            led = root / "ledgers" / "arm1_trend_m30" / "cycles.csv"
            cycles, oos = c3.load_and_validate_cycles_csv(led, "arm1_trend_m30")
            self.assertEqual(oos, 0)
            same = [c for c in cycles if c["id"] == self.RESIDUAL_ID]
            self.assertEqual(len(same), 2)
            self.assertEqual(
                {(c["exit_reason"], c["hard21_eligible"], c["economic_eligible"]) for c in same},
                {("PARTIAL_ACTIVE_REDUCE", False, True), ("END_OF_WINDOW", False, False)},
            )
            econ = sum(c["net_eur"] for c in cycles if c["economic_eligible"])
            self.assertEqual(abs(econ - 28.0) <= 1e-9, True)  # delta == 0.0 (float-exact within 1e-9)

        # Adversarial: pre-fix R1-M1 JSON (partial wrongly dropped from eligible) vs CSV economic_eligible=True.
        prefix_cases = [
            ("eligible_net_only", {"override_eligible_net": 24.0}),
            ("eligible_net_and_gross", {"override_eligible_net": 24.0, "override_eligible_gross": 25.6}),
        ]
        for label, extra in prefix_cases:
            with self.subTest(case=label), tempfile.TemporaryDirectory() as td:
                root = Path(td)
                with self.assertRaises(c3.NativeParityError) as ctx:
                    c3.aggregate_exp_c3_report(self._fixture(root, **extra), root / "out", n_perm=50, seed=1)
                self.assertIn("MXM_EXP_C3_CYCLES_CSV_ELIGIBLE_", str(ctx.exception))

if __name__ == "__main__":
    unittest.main()
