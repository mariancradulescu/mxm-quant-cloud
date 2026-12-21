#!/usr/bin/env python3
"""Unit tests for EXP-C2 (13->17 Dev supplemental assembly + native Mxm.Core intraday aggregator)."""
from __future__ import annotations

import csv
import hashlib
import json
import os
import subprocess
import sys
import tempfile
import unittest
from datetime import datetime, timezone
from pathlib import Path

from research import mxm_wave2_custody_eval as w2e
from research import track_c_dev_exp_c2_native_intraday as c2

REPO_ROOT = Path(__file__).resolve().parent.parent
WORKFLOW_PATH = REPO_ROOT / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml"

SUPP_SYMBOLS = ["AMD.US", "HK50", "JPN225-F", "NatGas"]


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
        "HK50": "HKD",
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
    inject_oos_bar_ms: int | None = None,
    corrupt_root_sha: bool = False,
) -> None:
    """Build a sealed unified multi-chunk (2 chunks) Dev collection artifact using identity sealing for unit tests."""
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
            dst.write_bytes(plain_bytes)  # identity seal in unit test
            files_meta[rel] = {
                "sealed": sealed_rel,
                "sealedSha256": _sha256_bytes(plain_bytes),
                "plainSha256": _sha256_bytes(plain_bytes),
            }

        for sym in symbols:
            h1_lines = ["open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c"]
            bar_t = c_start
            if idx == 1 and inject_oos_bar_ms is not None:
                h1_lines.append(f"{inject_oos_bar_ms},100.0,101.0,99.0,100.5,100.1,101.1,99.1,100.6")
            else:
                h1_lines.append(f"{bar_t},100.0,101.0,99.0,100.5,100.1,101.1,99.1,100.6")
                h1_lines.append(f"{c_end - w2e.HOUR},100.5,101.5,99.5,101.0,100.6,101.6,99.6,101.1")
            _add_sealed(f"bars/{sym}-H1.csv", ("\n".join(h1_lines) + "\n").encode("utf-8"))

            m5_lines = ["open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c"]
            m5_lines.append(f"{bar_t},100.0,100.2,99.8,100.1,100.1,100.3,99.9,100.2")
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
                "plan": {
                    "mode": "h1_m5_bid_ask",
                    "symbols": list(symbols),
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
        "readOnly": True,
        "orderExecutionAllowed": False,
        "mode": "h1_m5_bid_ask",
        "symbols": list(symbols),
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
        sums_p.write_text(sums_p.read_text(encoding="utf-8").replace("chunk-manifest.json", "chunk-manifest.json") + "0" * 64 + "  chunk-manifest.json\n", encoding="utf-8")


def _iso(ms: int) -> str:
    return datetime.fromtimestamp(ms / 1000, timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def _make_arm_fixture(
    out_dir: Path,
    ledgers_dir: Path,
    *,
    signal_mode: str,
    intraday_arm: str,
    cycles_spec: list[tuple[int, float, bool]],
    gross_override: float | None = None,
    swap_override: float | None = None,
    dd_a: float = 0.04,
    dd_b: float = 0.06,
    profit_factor: float = 1.45,
    weeks_ge_21: int = 12,
    zero_cycle_weeks: int = 4,
    last_bar_utc: str = "2025-10-01T00:00:00Z",
    equity_days: list[str] | None = None,
    omit_exec_auth: bool = False,
    override_reported_mode: object = ...,
    override_reported_intraday_arm: object = ...,
    csv_net_override: float | None = None,
    per_symbol_keys: list[str] | None = None,
) -> None:
    out_dir.mkdir(parents=True, exist_ok=True)
    ledgers_dir.mkdir(parents=True, exist_ok=True)

    spread_per = 0.10
    comm_per = 0.02
    slip_per = 0.03
    total_spread = round(spread_per * len(cycles_spec), 6)
    total_comm = round(comm_per * len(cycles_spec), 6)
    total_slip = round(slip_per * len(cycles_spec), 6)
    total_net = round(sum(net for _, net, _ in cycles_spec), 6)
    elig_net = round(sum(net for _, net, elig in cycles_spec if elig), 6)

    if gross_override is not None and swap_override is not None:
        total_gross = gross_override
        total_swap = swap_override
        # Keep exact PnL identity: gross - spread - comm - slip + swap == net
        total_net = round(total_gross - total_spread - total_comm - total_slip + total_swap, 6)
    else:
        total_swap = 0.0
        total_gross = round(total_net + total_spread + total_comm + total_slip - total_swap, 6)

    with (ledgers_dir / "cycles.csv").open("w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow([
            "symbol", "direction", "entry_ms", "entry_utc", "exit_ms", "exit_utc",
            "exit_reason", "hard21_eligible", "gross_mid_eur", "spread_eur",
            "commission_eur", "swap_eur", "slippage_eur", "net_eur",
        ])
        for idx, (exit_ms, net_val, elig) in enumerate(cycles_spec):
            entry_ms = exit_ms - 3_600_000
            row_net = net_val
            if csv_net_override is not None and idx == 0:
                row_net = csv_net_override
            elif gross_override is not None and swap_override is not None and len(cycles_spec) > 0:
                row_net = round(total_net / len(cycles_spec), 6)
            w.writerow([
                "SpotCrude", "LONG", entry_ms, _iso(entry_ms), exit_ms, _iso(exit_ms),
                "TP_HIT" if elig else "END_OF_WINDOW",
                "true" if elig else "false",
                round(row_net + spread_per + comm_per + slip_per, 6),
                spread_per, comm_per, 0.0, slip_per, row_net,
            ])

    if gross_override is not None and swap_override is not None and cycles_spec:
        # Recompute exact CSV sum so cross-reconciliation passes when testing BRUT <= 0 gate
        with (ledgers_dir / "cycles.csv").open("r", newline="", encoding="utf-8") as f:
            r = list(csv.DictReader(f))
        total_net = round(sum(float(x["net_eur"]) for x in r), 6)
        elig_net = round(sum(float(x["net_eur"]) for x in r if x["hard21_eligible"] == "true"), 6)
        total_swap = round(total_net - total_gross + total_spread + total_comm + total_slip, 6)

    eq_list = equity_days if equity_days is not None else ["2024-11-01", "2025-05-01", "2025-10-01"]
    with (ledgers_dir / "equity_daily.csv").open("w", newline="", encoding="utf-8") as f:
        w = csv.writer(f)
        w.writerow(["day_utc", "equity_eur"])
        for d in eq_list:
            w.writerow([d, "305.0"])

    per_week = {}
    for wk in range(47):
        if wk < weeks_ge_21:
            per_week[f"2025-W{wk+1:02d}"] = 22
        elif wk < weeks_ge_21 + zero_cycle_weeks:
            per_week[f"2025-W{wk+1:02d}"] = 0
        else:
            per_week[f"2025-W{wk+1:02d}"] = 5

    exec_auth = {
        "authority": "NativeExecutiveAuthority",
        "signalEngineMode": signal_mode if override_reported_mode is ... else override_reported_mode,
        "macroMicroArm": "Arm0ControlCompactAlpha",
        "intradayArm": intraday_arm if override_reported_intraday_arm is ... else override_reported_intraday_arm,
        "subHourCadenceSteps": 100 if "M5Cadence" in signal_mode else 0,
        "intradayStructureTelemetry": {"snapshots": 10},
        "decisionSets": 1000,
        "admittedSignals": len(cycles_spec),
        "notExecutableUniverseRejects": 0,
    }

    ns = {
        "status": "EVALUATED",
        "firstBarUtc": "2024-10-01T00:00:00Z",
        "tradeFromUtc": "2024-10-31T00:00:00Z",
        "lastBarUtc": last_bar_utc,
        "endUtc": "2025-10-01T00:00:00Z",
        "initialCapitalEur": 300.0,
        "finalBalanceEur": round(300.0 + total_net, 6),
        "grossMidEur": total_gross,
        "spreadCostEur": total_spread,
        "commissionEur": total_comm,
        "slippageEur": total_slip,
        "swapEur": total_swap,
        "netEur": total_net,
        "maxContinuousDrawdownFraction": dd_b,
        "cleanSlateFitness": {
            "eligibleNetProfitEur": elig_net,
            "profitFactor": profit_factor,
            "effectiveMaxDrawdownFraction": dd_b,
            "eligibleWeeksCount": 47,
            "eligibleWeeksMeetingHard21": weeks_ge_21,
        },
        "decisions": {"ADMIT": len(cycles_spec), "REJECT_NO_NET_EDGE": 10},
    }
    if not omit_exec_auth:
        ns["trackAPrA2ExecutiveAuthority"] = exec_auth

    syms = per_symbol_keys if per_symbol_keys is not None else sorted(list(w2e.ANNUAL_SYMBOLS) + SUPP_SYMBOLS)
    per_symbol = {
        s: {
            "cycles": 1,
            "hard21EligibleCycles": 1,
            "grossMidEur": 1.0,
            "spreadCostEur": 0.1,
            "commissionEur": 0.01,
            "slippageEur": 0.01,
            "swapEur": 0.0,
            "netEur": 0.88,
            "winRate": 0.6,
        }
        for s in syms
    }

    w2 = {
        "status": "EVALUATED",
        "window": {
            "firstBarUtc": "2024-10-01T00:00:00Z",
            "tradeFromUtc": "2024-10-31T00:00:00Z",
            "lastBarUtc": last_bar_utc,
            "endUtc": "2025-10-01T00:00:00Z",
        },
        "capital": {
            "initialEur": 300.0,
            "finalBalanceEur": round(300.0 + total_net, 6),
            "maxCloseEquityEur": round(300.0 + max(0.0, total_net), 6),
            "minAdverseEquityEur": round(300.0 * (1.0 - dd_b), 6),
        },
        "pnl": {
            "grossMidEur": total_gross,
            "spreadCostEur": total_spread,
            "commissionEur": total_comm,
            "slippageEur": total_slip,
            "swapEur": total_swap,
            "netEur": total_net,
        },
        "drawdown": {
            "dualCertification": {
                "ddExactSimultaneousMax": dd_a,
                "ddConservativeEnvelopeMax": dd_b,
            }
        },
        "hard21": {
            "eligibleWeeks": 47,
            "weeksWithAtLeast21ClosedCycles": weeks_ge_21,
            "perWeek": per_week,
            "maxClosedCyclesPerEligibleWeek": max(per_week.values()),
            "minClosedCyclesPerEligibleWeek": min(per_week.values()),
            "all_eligible_weeks_ge_21": weeks_ge_21 == 47,
        },
        "decisions": ns["decisions"],
        "perSymbol": per_symbol,
    }

    (out_dir / "native_summary.json").write_text(json.dumps(ns, indent=2), encoding="utf-8")
    (out_dir / "wave2_custody_evaluation.json").write_text(json.dumps(w2, indent=2), encoding="utf-8")


def _strong_quarterly_cycles() -> list[tuple[int, float, bool]]:
    """Generate 32 positive cycles across all 4 Dev quarters (8 blocks per quarter -> p_emp < 0.005)."""
    out: list[tuple[int, float, bool]] = []
    q_starts = [
        int(datetime(2024, 11, 5, 12, 0, tzinfo=timezone.utc).timestamp() * 1000),
        int(datetime(2025, 1, 10, 12, 0, tzinfo=timezone.utc).timestamp() * 1000),
        int(datetime(2025, 4, 10, 12, 0, tzinfo=timezone.utc).timestamp() * 1000),
        int(datetime(2025, 7, 10, 12, 0, tzinfo=timezone.utc).timestamp() * 1000),
    ]
    for qs in q_starts:
        for i in range(8):
            exit_ms = qs + i * 3 * 86_400_000  # distinct 48h blocks
            out.append((exit_ms, 1.5, True))
    return out


class TestExpC2SupplementalAssembly(unittest.TestCase):
    def test_01_supplemental_13_to_17_assembly_success_and_bar_merge(self):
        with tempfile.TemporaryDirectory() as td:
            work = Path(td) / "work"
            art = Path(td) / "art-50680886349"
            _build_mock_unified_supplemental_artifact(art, "50680886349", SUPP_SYMBOLS)
            (work / "plain").mkdir(parents=True, exist_ok=True)
            base_ticks = work / "plain" / "annual-ticks.bin.gz"
            base_ticks.write_bytes(b"base-ticks-unchanged")
            base_sha = _sha256_file(base_ticks)
            w2e.write_json(work / "prepare-provenance.json", {
                "kind": "EXISTING_CUSTODY",
                "files": {"annual-ticks.bin.gz": base_sha},
                "roster": list(w2e.ANNUAL_SYMBOLS),
                "verified": True,
            })

            identity_unseal = lambda data, key, rid: data
            manifest = w2e.stage_supplemental_dev_collections(
                [(art, "50680886349", "deadbeef")],
                work,
                identity_unseal,
                b"test-key",
            )
            self.assertEqual(len(manifest["assembledRoster"]), 17)
            self.assertEqual(manifest["supplementalSymbols"], sorted(SUPP_SYMBOLS))
            self.assertEqual(manifest["oosRowsSeen"], 0)
            self.assertEqual(_sha256_file(base_ticks), base_sha)  # base cache untouched

            # Verify prepare-provenance updated with 17-symbol roster and supplemental hashes
            prov = json.loads((work / "prepare-provenance.json").read_text(encoding="utf-8"))
            self.assertEqual(len(prov["roster"]), 17)
            self.assertIn("supplemental-manifest.json", prov["files"])

            # Verify defense-in-depth manifest loader and deterministic bar merge
            loaded = w2e._load_and_verify_supplemental_manifest(work / "plain")
            self.assertIsNotNone(loaded)
            self.assertEqual(len(loaded["assembledRoster"]), 17)

            base_h1 = Path(td) / "base_h1.csv"
            base_h1.write_text(
                "symbol,open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c,bid_ticks,ask_ticks\n"
                f"EURUSD,{w2e.ANNUAL_FROM},1.1,1.11,1.09,1.105,1.101,1.111,1.091,1.106,5,5\n",
                encoding="utf-8",
            )
            run_plain = work / "plain" / loaded["runs"][0]["relDir"]
            s_syms, s_rows = w2e.load_d1_bars(run_plain, "H1")
            self.assertEqual(s_syms, sorted(SUPP_SYMBOLS))
            merged_h1 = Path(td) / "merged_h1.csv"
            total_rows = w2e._merge_base_and_supplemental_bars(base_h1, s_rows, w2e.HOUR, merged_h1)
            self.assertEqual(total_rows, 1 + len(s_rows))

    def test_02_supplemental_rejects_overlapping_symbols_fail_closed(self):
        with tempfile.TemporaryDirectory() as td:
            work = Path(td) / "work"
            art = Path(td) / "art-dup"
            _build_mock_unified_supplemental_artifact(art, "50680886350", ["AMD.US", "EURUSD"])
            with self.assertRaises(SystemExit) as ctx:
                w2e.stage_supplemental_dev_collections([(art, "50680886350", None)], work, lambda d, k, r: d, b"k")
            self.assertIn("SYMBOL_OVERLAP", str(ctx.exception))

    def test_03_supplemental_rejects_incomplete_or_incomplete_chunks_fail_closed(self):
        with tempfile.TemporaryDirectory() as td:
            work = Path(td) / "work"
            art1 = Path(td) / "art-inc1"
            _build_mock_unified_supplemental_artifact(art1, "50680886351", SUPP_SYMBOLS, complete=False)
            with self.assertRaises(SystemExit) as ctx1:
                w2e.stage_supplemental_dev_collections([(art1, "50680886351", None)], work, lambda d, k, r: d, b"k")
            self.assertIn("INCOMPLETE", str(ctx1.exception))

            art2 = Path(td) / "art-inc2"
            _build_mock_unified_supplemental_artifact(art2, "50680886352", SUPP_SYMBOLS, complete=True, incomplete_chunks=[1])
            with self.assertRaises(SystemExit) as ctx2:
                w2e.stage_supplemental_dev_collections([(art2, "50680886352", None)], work, lambda d, k, r: d, b"k")
            self.assertIn("INCOMPLETE_CHUNKS", str(ctx2.exception))

    def test_04_supplemental_rejects_corrupt_sha256sums_fail_closed(self):
        with tempfile.TemporaryDirectory() as td:
            work = Path(td) / "work"
            art = Path(td) / "art-badsha"
            _build_mock_unified_supplemental_artifact(art, "50680886353", SUPP_SYMBOLS, corrupt_root_sha=True)
            with self.assertRaises(SystemExit) as ctx:
                w2e.stage_supplemental_dev_collections([(art, "50680886353", None)], work, lambda d, k, r: d, b"k")
            self.assertIn("SHA256SUMS_MISMATCH", str(ctx.exception))

    def test_05_supplemental_rejects_oos_bar_timestamp_fail_closed(self):
        with tempfile.TemporaryDirectory() as td:
            work = Path(td) / "work"
            art = Path(td) / "art-oos"
            _build_mock_unified_supplemental_artifact(
                art, "50680886354", SUPP_SYMBOLS, inject_oos_bar_ms=w2e.ANNUAL_UNTIL
            )
            with self.assertRaises(SystemExit) as ctx:
                w2e.stage_supplemental_dev_collections([(art, "50680886354", None)], work, lambda d, k, r: d, b"k")
            self.assertIn("OOS", str(ctx.exception))


class TestExpC2NativeIntradayAggregator(unittest.TestCase):
    def test_06_parity_rejects_missing_or_mismatched_signal_mode_and_intraday_arm(self):
        arm1 = c2.EXP_C2_ARMS[1]
        cyc = _strong_quarterly_cycles()[:4]
        for label, kwargs in (
            ("missing_exec_auth", {"omit_exec_auth": True}),
            ("mode_none", {"override_reported_mode": None}),
            ("mode_empty", {"override_reported_mode": "  "}),
            ("mode_wrong", {"override_reported_mode": "CompactAlpha"}),
            ("intraday_arm_none", {"override_reported_intraday_arm": None}),
            ("intraday_arm_empty", {"override_reported_intraday_arm": ""}),
            ("intraday_arm_wrong", {"override_reported_intraday_arm": "Arm2IntradayRegimeSwitch"}),
        ):
            with self.subTest(case=label), tempfile.TemporaryDirectory() as td:
                od, ld = Path(td) / "out", Path(td) / "ledgers"
                _make_arm_fixture(
                    od, ld,
                    signal_mode=arm1["signal_engine_mode"],
                    intraday_arm=arm1["intraday_arm"],
                    cycles_spec=cyc,
                    **kwargs,
                )
                with self.assertRaises(c2.NativeParityError):
                    c2.extract_arm_metrics(arm1, od, ld)

    def test_07_dev_close_boundary_semantics(self):
        arm0 = c2.EXP_C2_ARMS[0]
        # lastBarUtc == 2025-10-01T00:00:00Z + exit_utc == 2025-10-01T00:00:00Z + terminal equity day 2025-10-01 -> PASS
        with tempfile.TemporaryDirectory() as td:
            od, ld = Path(td) / "out", Path(td) / "ledgers"
            _make_arm_fixture(
                od, ld,
                signal_mode=arm0["signal_engine_mode"],
                intraday_arm=arm0["intraday_arm"],
                cycles_spec=[(c2.OOS_BOUNDARY_MS, 2.0, False)],
                last_bar_utc="2025-10-01T00:00:00Z",
                equity_days=["2024-11-01", "2025-09-30", "2025-10-01"],
            )
            m = c2.extract_arm_metrics(arm0, od, ld)
            self.assertEqual(m["oos_rows_seen"], 0)

        # lastBarUtc == 2025-10-01T01:00:00Z -> FAIL
        with tempfile.TemporaryDirectory() as td:
            od, ld = Path(td) / "out", Path(td) / "ledgers"
            _make_arm_fixture(
                od, ld,
                signal_mode=arm0["signal_engine_mode"],
                intraday_arm=arm0["intraday_arm"],
                cycles_spec=[(c2.OOS_BOUNDARY_MS - 3_600_000, 2.0, True)],
                last_bar_utc="2025-10-01T01:00:00Z",
            )
            with self.assertRaises(c2.OosBoundaryViolationError):
                c2.extract_arm_metrics(arm0, od, ld)

        # exit_utc == 2025-10-01T00:05:00Z -> FAIL
        with tempfile.TemporaryDirectory() as td:
            od, ld = Path(td) / "out", Path(td) / "ledgers"
            _make_arm_fixture(
                od, ld,
                signal_mode=arm0["signal_engine_mode"],
                intraday_arm=arm0["intraday_arm"],
                cycles_spec=[(c2.OOS_BOUNDARY_MS + 300_000, 2.0, True)],
            )
            with self.assertRaises(c2.OosBoundaryViolationError):
                c2.extract_arm_metrics(arm0, od, ld)

        # entry_utc == 2025-10-01T00:00:00Z -> FAIL
        with tempfile.TemporaryDirectory() as td:
            od, ld = Path(td) / "out", Path(td) / "ledgers"
            _make_arm_fixture(
                od, ld,
                signal_mode=arm0["signal_engine_mode"],
                intraday_arm=arm0["intraday_arm"],
                cycles_spec=[(c2.OOS_BOUNDARY_MS + 3_600_000, 2.0, True)],
            )
            with self.assertRaises(c2.OosBoundaryViolationError):
                c2.extract_arm_metrics(arm0, od, ld)

        # Non-terminal day_utc == 2025-10-01 -> FAIL
        with tempfile.TemporaryDirectory() as td:
            od, ld = Path(td) / "out", Path(td) / "ledgers"
            _make_arm_fixture(
                od, ld,
                signal_mode=arm0["signal_engine_mode"],
                intraday_arm=arm0["intraday_arm"],
                cycles_spec=[(c2.OOS_BOUNDARY_MS - 3_600_000, 2.0, True)],
                equity_days=["2025-10-01", "2025-10-01"],
            )
            with self.assertRaises(c2.OosBoundaryViolationError):
                c2.extract_arm_metrics(arm0, od, ld)

    def test_08_cycles_csv_vs_json_cross_reconciliation_fail_closed(self):
        arm1 = c2.EXP_C2_ARMS[1]
        with tempfile.TemporaryDirectory() as td:
            od, ld = Path(td) / "out", Path(td) / "ledgers"
            _make_arm_fixture(
                od, ld,
                signal_mode=arm1["signal_engine_mode"],
                intraday_arm=arm1["intraday_arm"],
                cycles_spec=[(c2.OOS_BOUNDARY_MS - 7_200_000, 25.0, True)],
                csv_net_override=-50.0,
            )
            with self.assertRaises(c2.NativeParityError) as ctx:
                c2.extract_arm_metrics(arm1, od, ld)
            self.assertIn("CYCLES_CSV_ALL_CLOSED_NET_MISMATCH", str(ctx.exception))

    def test_09_binary_gate_brut_gt_0_and_hard21_no_3x0_bug(self):
        strong = _strong_quarterly_cycles()
        with tempfile.TemporaryDirectory() as td:
            arms_root, ledgers_root, out_dir = Path(td) / "arms", Path(td) / "ledgers", Path(td) / "report"
            arm_dirs = {}

            # Arm 0 Control: 0 weeks >= 21
            a0 = c2.EXP_C2_ARMS[0]
            _make_arm_fixture(
                arms_root / a0["arm_id"], ledgers_root / a0["arm_id"],
                signal_mode=a0["signal_engine_mode"], intraday_arm=a0["intraday_arm"],
                cycles_spec=strong[:4], weeks_ge_21=0, zero_cycle_weeks=20,
            )
            arm_dirs[a0["arm_id"]] = (arms_root / a0["arm_id"], ledgers_root / a0["arm_id"])

            # Arm 1: BRUT <= 0 (-5.0 EUR) but NET > +15 from swap (+55.0 EUR) -> MUST BE KILL!
            a1 = c2.EXP_C2_ARMS[1]
            _make_arm_fixture(
                arms_root / a1["arm_id"], ledgers_root / a1["arm_id"],
                signal_mode=a1["signal_engine_mode"], intraday_arm=a1["intraday_arm"],
                cycles_spec=strong, gross_override=-5.0, swap_override=55.0,
                weeks_ge_21=15, zero_cycle_weeks=2,
            )
            arm_dirs[a1["arm_id"]] = (arms_root / a1["arm_id"], ledgers_root / a1["arm_id"])

            # Arm 2: weeks_ge_21 == 0 while Control has 0 -> MUST BE KILL (no 3 * 0 = 0 bug!)
            a2 = c2.EXP_C2_ARMS[2]
            _make_arm_fixture(
                arms_root / a2["arm_id"], ledgers_root / a2["arm_id"],
                signal_mode=a2["signal_engine_mode"], intraday_arm=a2["intraday_arm"],
                cycles_spec=strong, weeks_ge_21=0, zero_cycle_weeks=2,
            )
            arm_dirs[a2["arm_id"]] = (arms_root / a2["arm_id"], ledgers_root / a2["arm_id"])

            # Arm 3: genuinely strong BRUT > 0, NET > +15, PF >= 1.15, Q+ 4/4, DD < 25%, weeks >= 10, zero <= 10 -> PROMOTE_TO_DEV_NEXT!
            a3 = c2.EXP_C2_ARMS[3]
            _make_arm_fixture(
                arms_root / a3["arm_id"], ledgers_root / a3["arm_id"],
                signal_mode=a3["signal_engine_mode"], intraday_arm=a3["intraday_arm"],
                cycles_spec=strong, weeks_ge_21=12, zero_cycle_weeks=4,
            )
            arm_dirs[a3["arm_id"]] = (arms_root / a3["arm_id"], ledgers_root / a3["arm_id"])

            report = c2.aggregate_exp_c2_report(arm_dirs, out_dir, n_perm=500, seed=20261221)
            self.assertEqual(report["overall_verdict"], "PROMOTE_TO_DEV_NEXT")
            self.assertEqual(report["promoted_arms"], ["arm3_m5_cadence"])
            self.assertEqual(report["verdict_epistemic"], "UNDEMONSTRATED")
            self.assertEqual(report["oos_rows_seen"], 0)
            self.assertFalse(report["authority"]["python_portfolio_simulator_used"])
            self.assertEqual(report["universe"]["symbol_count"], 17)

            # Verify Arm 1 killed specifically for BRUT <= 0
            self.assertEqual(report["arms"]["arm1_breakout"]["gate"]["verdict"], "KILL")
            self.assertIn("gross_mid_gt_0", report["arms"]["arm1_breakout"]["gate"]["failed_checks"])

            # Verify Arm 2 killed specifically for HARD21 weeks_ge_21 == 0 (no 3 * 0 = 0!)
            self.assertEqual(report["arms"]["arm2_regime_switch"]["gate"]["verdict"], "KILL")
            self.assertIn("hard21_weeks_progress", report["arms"]["arm2_regime_switch"]["gate"]["failed_checks"])

            # Verify SHA256SUMS covers report JSON & MD
            sums_text = (out_dir / "SHA256SUMS").read_text(encoding="utf-8")
            self.assertIn("exp_c2_native_intraday_report.json", sums_text)
            self.assertIn("exp_c2_native_intraday_report.md", sums_text)
            for line in sums_text.strip().splitlines():
                digest, rel = line.split(None, 1)
                self.assertEqual(_sha256_file(out_dir / rel.strip()), digest)

    def test_10_workflow_plan_guardrails_for_c2_and_supplemental_ids(self):
        wf_text = WORKFLOW_PATH.read_text(encoding="utf-8")
        self.assertIn("track_c_dev_exp_c2_native_intraday", wf_text)
        self.assertIn("supplemental_dev_collection_run_ids", wf_text)
        self.assertIn("MXM_RESEARCH_TRACK_C2_DEV_ONLY_VIOLATION", wf_text)

        # Extract embedded plan python block and test valid + invalid inputs
        marker = "python - <<'PY'\n"
        start = wf_text.index(marker) + len(marker)
        end = wf_text.index("\n          PY\n", start)
        raw_block = wf_text[start:end]
        script = "\n".join(line[10:] if line.startswith(" " * 10) else line for line in raw_block.splitlines())

        def _run_plan(env_overrides: dict[str, str]):
            with tempfile.TemporaryDirectory() as td:
                gh_out = Path(td) / "out.txt"
                gh_sum = Path(td) / "sum.md"
                env = dict(os.environ)
                env.update({
                    "GITHUB_OUTPUT": str(gh_out),
                    "GITHUB_STEP_SUMMARY": str(gh_sum),
                    "IN_PROFILE": "track_c_dev_exp_c2_native_intraday",
                    "IN_ENGINE": "clean_slate_mhtsr",
                    "IN_WINDOW": "annual_2024_2025",
                    "IN_RUN_IDS": "",
                    "IN_OOS_END": "",
                    "IN_STUDY_SCRIPT": "",
                    "IN_SUPP_RUN_IDS": "",
                })
                env.update(env_overrides)
                proc = subprocess.run([sys.executable, "-c", script], cwd=REPO_ROOT, env=env, capture_output=True, text=True)
                out_text = gh_out.read_text(encoding="utf-8") if gh_out.is_file() else ""
                return proc, out_text

        # Valid C2 with supplemental 50680886349
        proc, out = _run_plan({"IN_SUPP_RUN_IDS": "50680886349"})
        self.assertEqual(proc.returncode, 0, proc.stderr)
        plan = json.loads(out.split("plan=", 1)[1].strip())
        self.assertEqual(plan["profile"], "track_c_dev_exp_c2_native_intraday")
        self.assertEqual(plan["supplementalDevCollectionRunIds"], ["50680886349"])
        self.assertFalse(plan["economicQualification"])

        # Reject OOS window on C2
        proc, _ = _run_plan({"IN_WINDOW": "oos_2025_2026_present", "IN_RUN_IDS": "50680886349"})
        self.assertNotEqual(proc.returncode, 0)
        self.assertIn("MXM_RESEARCH_TRACK_C2_DEV_ONLY_VIOLATION", proc.stderr)

        # Reject supplemental on OOS wave2_custody_eval
        proc, _ = _run_plan({
            "IN_PROFILE": "wave2_custody_eval",
            "IN_WINDOW": "oos_2025_2026_present",
            "IN_RUN_IDS": "50680886349",
            "IN_SUPP_RUN_IDS": "50680886349",
        })
        self.assertNotEqual(proc.returncode, 0)
        self.assertIn("MXM_RESEARCH_SUPPLEMENTAL_DEV_RUN_IDS_NOT_ALLOWED", proc.stderr)

        # Reject malformed / duplicate / base-conflict supplemental IDs
        for bad_val, expected_err in (
            ("50680886349,abc", "MXM_RESEARCH_SUPPLEMENTAL_DEV_RUN_IDS_INVALID"),
            ("50680886349,50680886349", "MXM_RESEARCH_SUPPLEMENTAL_DEV_RUN_IDS_DUPLICATE"),
            ("49406077996", "MXM_RESEARCH_SUPPLEMENTAL_DEV_RUN_IDS_BASE_CONFLICT"),
        ):
            proc, _ = _run_plan({"IN_SUPP_RUN_IDS": bad_val})
            self.assertNotEqual(proc.returncode, 0)
            self.assertIn(expected_err, proc.stderr)



class TestDeclaredExchangeHolidayCoverage(unittest.TestCase):
    """Positive and adversarial tests for symbol-scoped official exchange holiday silence windows."""

    @staticmethod
    def _utc_ms(iso_utc: str) -> int:
        return int(datetime.strptime(iso_utc, "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc).timestamp() * 1000)

    def _write_bars(
        self,
        root: Path,
        symbol: str,
        start_iso: str,
        end_iso: str,
        skip_ranges: list[tuple[str, str]],
    ) -> tuple[Path, Path, int, int]:
        from_ms = self._utc_ms(start_iso)
        end_ms = self._utc_ms(end_iso)
        skips = [(self._utc_ms(a), self._utc_ms(b)) for a, b in skip_ranges]
        h1 = root / "h1.csv"
        m5 = root / "m5.csv"
        with open(h1, "w", newline="") as fh1, open(m5, "w", newline="") as fm5:
            w1 = csv.writer(fh1)
            w5 = csv.writer(fm5)
            w1.writerow(["symbol", "open_ms"])
            w5.writerow(["symbol", "open_ms"])
            # Emit one H1 bar every 24h (well within 5d limit) except inside skip_ranges
            # plus explicit boundary bars at skip start and skip end so gap = end - start.
            ts_set: set[int] = set()
            t = from_ms
            while t < end_ms:
                if not any(a < t < b for a, b in skips):
                    ts_set.add(t)
                t += w2e.DAY
            for a, b in skips:
                ts_set.add(a)
                ts_set.add(b)
            for ts in sorted(ts_set):
                if from_ms <= ts < end_ms:
                    w1.writerow([symbol, ts])
                    w5.writerow([symbol, ts])
                    w5.writerow([symbol, ts + w2e.M5])
        return h1, m5, from_ms, end_ms

    def test_hk50_official_hkex_lny_2025_passes_and_logs_declared_gap(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            h1, m5, lo, hi = self._write_bars(
                Path(td),
                "HK50",
                "2025-01-20T00:00:00Z",
                "2025-02-10T00:00:00Z",
                [("2025-01-28T03:00:00Z", "2025-02-03T01:00:00Z")],
            )
            cov = w2e.coverage_check(h1, m5, ["HK50"], lo, hi)
            self.assertTrue(cov["complete"], cov["problems"])
            self.assertEqual(cov["problems"], [])
            hk = cov["perSymbol"]["HK50"]
            self.assertAlmostEqual(hk["maxSilenceHours"], 142.0, places=3)
            self.assertLessEqual(hk["maxUnexcusedSilenceHours"], 120.0)
            self.assertEqual(len(hk["declaredHolidayGaps"]), 1)
            gap = hk["declaredHolidayGaps"][0]
            self.assertEqual(gap["name"], "HKEX_LUNAR_NEW_YEAR_2025")
            self.assertEqual(gap["startUtc"], "2025-01-28T03:00:00Z")
            self.assertEqual(gap["endUtc"], "2025-02-03T01:00:00Z")
            self.assertAlmostEqual(gap["durationHours"], 142.0, places=3)

    def test_hk50_gap_outside_lny_window_fails_closed(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            h1, m5, lo, hi = self._write_bars(
                Path(td),
                "HK50",
                "2025-03-01T00:00:00Z",
                "2025-03-25T00:00:00Z",
                [("2025-03-05T03:00:00Z", "2025-03-11T01:00:00Z")],
            )
            cov = w2e.coverage_check(h1, m5, ["HK50"], lo, hi)
            self.assertFalse(cov["complete"])
            self.assertIn("HK50:SILENCE_GT_5D", cov["problems"])
            self.assertEqual(cov["perSymbol"]["HK50"]["declaredHolidayGaps"], [])

    def test_hk50_gap_extending_past_lny_end_fails_closed(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            h1, m5, lo, hi = self._write_bars(
                Path(td),
                "HK50",
                "2025-01-20T00:00:00Z",
                "2025-02-15T00:00:00Z",
                [("2025-01-28T03:00:00Z", "2025-02-05T01:00:00Z")],
            )
            cov = w2e.coverage_check(h1, m5, ["HK50"], lo, hi)
            self.assertFalse(cov["complete"])
            self.assertIn("HK50:SILENCE_GT_5D", cov["problems"])
            self.assertEqual(cov["perSymbol"]["HK50"]["declaredHolidayGaps"], [])

    def test_other_symbols_same_lny_gap_fail_closed(self) -> None:
        for sym in ("EURUSD", "JPN225-F", "AMD.US"):
            with tempfile.TemporaryDirectory() as td:
                h1, m5, lo, hi = self._write_bars(
                    Path(td),
                    sym,
                    "2025-01-20T00:00:00Z",
                    "2025-02-10T00:00:00Z",
                    [("2025-01-28T03:00:00Z", "2025-02-03T01:00:00Z")],
                )
                cov = w2e.coverage_check(h1, m5, [sym], lo, hi)
                self.assertFalse(cov["complete"], sym)
                self.assertIn(f"{sym}:SILENCE_GT_5D", cov["problems"])
                self.assertEqual(cov["perSymbol"][sym]["declaredHolidayGaps"], [])

    def test_hk50_lny_plus_second_unexcused_gap_fails_closed(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            h1, m5, lo, hi = self._write_bars(
                Path(td),
                "HK50",
                "2025-01-20T00:00:00Z",
                "2025-03-25T00:00:00Z",
                [
                    ("2025-01-28T03:00:00Z", "2025-02-03T01:00:00Z"),
                    ("2025-03-05T03:00:00Z", "2025-03-11T01:00:00Z"),
                ],
            )
            cov = w2e.coverage_check(h1, m5, ["HK50"], lo, hi)
            self.assertFalse(cov["complete"])
            self.assertIn("HK50:SILENCE_GT_5D", cov["problems"])
            self.assertEqual(len(cov["perSymbol"]["HK50"]["declaredHolidayGaps"]), 1)


if __name__ == "__main__":
    unittest.main()
