#!/usr/bin/env python3
"""MXM Wave 2 - strictly READ-ONLY historical broker data collection hook (MC-12).

Contract (from .github/workflows/mxm-wave2-readonly-data-collection.yml):

    python -m research.mxm_wave2_readonly_collect --recipient wave2-recipient --out wave2-collection
    env: MXM_WAVE2_PLAN = {"mode": ..., "symbols": [...], "startMs": ..., "endMs": ...,
                           "readOnly": true, "lane": "D1(+D4 derived)" | "D2" | "D3"}
         R3_CTRADER_CLIENT_ID, R3_CTRADER_CLIENT_SECRET, R3_CTRADER_ACCESS_TOKEN
         (protected environment mxm-r3-pepperstone-v1; never logged)

Modes (lanes of clean_slate_alpha_architecture.md section 6):
  contract_specs      D3: ProtoOASymbolByIdReq + ProtoOAExpectedMarginReq(minVolume)
  h1_m5_bid_ask       D1: H1 and M5 BID/ASK bars aggregated causally from BID and ASK
                          historical ticks (Open API trendbars carry no quote side, so
                          both sides are rebuilt from ProtoOAGetTickDataReq BID/ASK);
                          D4: close/weekend gaps derived offline from the D1 H1 bars.
  full_session_ticks  D2: raw BID/ASK ticks, '<qq' (unix_ms, price*1e5) records, plus
                          coverage intervals, including JPN225-F full session.

Safety:
  * every outbound request passes research.guard.require_read_only_request (allowlist:
    auth, roster, symbol details, expected margin, trendbars, tick data). No order,
    position, or account mutation message can be sent;
  * authentication reuses research.owner_readonly_auth.authenticate (frozen original
    LIVE account binding, read-only traffic);
  * output is sealed with the run-bound recipient public key (research.custody.seal_new)
    and accompanied by a SHA-256 manifest; plaintext is removed unless --keep-plain;
  * refuses windows ending in the future and plans not marked readOnly;
  * MC-18 R2: the plaintext directory <out>/plain is ALWAYS wiped on any failure
    (try/except BaseException + finally), so the workflow's 'if: always()' upload can
    never publish partial plaintext (B6);
  * MC-18 R3 (N3): plaintext lane files are NEVER written inside --out. They live in a
    private 0700 mkdtemp directory OUTSIDE --out (under $RUNNER_TEMP when set), and
    SIGTERM/SIGINT/SIGHUP handlers wipe it and exit non-zero. Even SIGKILL (which no
    handler can catch) can therefore never leave plaintext in the uploaded --out; incomplete pages, budget exhaustion or a
    symbol missing from the broker roster abort non-zero (M3); exception details are
    redacted through research.guard.redact_text (m15); --keep-plain is refused in CI;
  * every D1/D2 run also captures the D3 contract terms + account fields
    (ProtoOATraderReq / ProtoOAAssetListReq, both in the read-only allowlist) so one
    collection run is self-contained for the offline evaluation;
  * known limits: see research/WAVE2_HOOKS_DISCLOSURES.md (300-minute workflow timeout,
    <= 400-day tick chunks, D1-only OOS evaluation, BTC/ETH swap exclusion).
"""
from __future__ import annotations

import argparse
import csv
import hashlib
import json
import os
import shutil
import signal
import tempfile
import struct
import sys
import time
from collections import deque
from datetime import datetime, timezone
from decimal import Decimal
from pathlib import Path

HOUR = 3_600_000
M5 = 300_000
DAY = 86_400_000
PRICE_SCALE = Decimal(100_000)
QQ = struct.Struct("<qq")
MAX_TICK_PAGES_DEFAULT = 200_000
REQUEST_SPACING_S = 0.25  # historical requests are rate limited by the server
# A leaf is acceptable only when the provider verified it complete or explicitly had no quotes.
ACCEPTED_LEAVES = ("VERIFIED_COMPLETE_PAGE", "PROVIDER_NO_QUOTES")


class CollectionFailure(Exception):
    """Fail-closed collection error carrying a public, non-sensitive code."""


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def write_json(path: Path, value) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, indent=2, sort_keys=True, default=str) + "\n")


def iso(ms) -> str | None:
    if ms is None:
        return None
    return datetime.fromtimestamp(ms / 1000, timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def load_plan(args) -> dict:
    raw = os.environ.get("MXM_WAVE2_PLAN", "").strip()
    if raw:
        plan = json.loads(raw)
    else:
        if not (args.mode and args.symbols and args.start_utc and args.end_utc):
            raise SystemExit("MXM_WAVE2_PLAN_MISSING")
        def ts(v):
            return int(datetime.strptime(v, "%Y-%m-%dT%H:%M:%SZ").replace(tzinfo=timezone.utc).timestamp() * 1000)
        plan = {"mode": args.mode, "symbols": [s.strip() for s in args.symbols.split(",") if s.strip()],
                "startMs": ts(args.start_utc), "endMs": ts(args.end_utc), "readOnly": True}
    if plan.get("readOnly") is not True:
        raise SystemExit("MXM_WAVE2_PLAN_NOT_READ_ONLY")
    if plan.get("mode") not in ("contract_specs", "h1_m5_bid_ask", "full_session_ticks"):
        raise SystemExit("MXM_WAVE2_PLAN_MODE_INVALID")
    syms = plan.get("symbols") or []
    if not (1 <= len(syms) <= 25) or len(set(syms)) != len(syms):
        raise SystemExit("MXM_WAVE2_PLAN_SYMBOLS_INVALID")
    now = int(time.time() * 1000)
    if not (1_546_300_800_000 <= int(plan["startMs"]) < int(plan["endMs"]) <= now):
        raise SystemExit("MXM_WAVE2_PLAN_WINDOW_INVALID")
    if plan["mode"] == "full_session_ticks" and plan["endMs"] - plan["startMs"] > 400 * DAY:
        raise SystemExit("MXM_WAVE2_PLAN_TICK_WINDOW_TOO_LONG")
    return plan


# --------------------------------------------------------------------------- broker access
class ReadOnlyBroker:
    """Thin wrapper around the existing read-only transport and auth primitives."""

    def __init__(self):
        from research.ctrader_proto import OpenApiMessages_pb2 as m, OpenApiModelMessages_pb2 as e  # type: ignore
        from research.decode import decode_side, need  # type: ignore
        from research.guard import require_read_only_request  # type: ignore
        from research.owner_official_eur_source import OfficialEvidenceTransport  # type: ignore
        from research.owner_readonly_auth import authenticate  # type: ignore
        self.m, self.e = m, e
        self.decode_side, self.need = decode_side, need
        self.guard = require_read_only_request
        self.t = OfficialEvidenceTransport()
        self.authenticate = authenticate
        self.requests = 0
        self.account = None
        self.quote_asset_ids = {}

    def connect(self):
        self.t.connect() if hasattr(self.t, "connect") and not getattr(self.t, "connected", False) else None
        self.account = self.authenticate(self.t)
        self.t.bind(self.account)
        return self.account

    def close(self):
        try:
            self.t.close()
        except Exception:
            pass

    def request(self, q):
        self.guard(q)
        for attempt in range(6):
            time.sleep(REQUEST_SPACING_S)
            self.requests += 1
            res = self.t.request(q)
            if type(res) is self.m.ProtoOAErrorRes and getattr(res, "errorCode", "") in (
                    "REQUEST_FREQUENCY_EXCEEDED", "SERVER_IS_UNDER_MAINTENANCE"):
                time.sleep(2.0 * (attempt + 1))
                continue
            return res
        return res

    def roster(self) -> dict:
        res = self.request(self.m.ProtoOASymbolsListReq(ctidTraderAccountId=self.account, includeArchivedSymbols=False))
        self.need(type(res) is self.m.ProtoOASymbolsListRes, "ROSTER_UNAVAILABLE")
        self.quote_asset_ids = {s.symbolName: s.quoteAssetId for s in res.symbol if s.HasField("quoteAssetId")}
        return {s.symbolName: s.symbolId for s in res.symbol}

    def assets(self) -> dict:
        res = self.request(self.m.ProtoOAAssetListReq(ctidTraderAccountId=self.account))
        self.need(type(res) is self.m.ProtoOAAssetListRes, "ASSET_LIST_UNAVAILABLE")
        return {a.assetId: a.name for a in res.asset}

    def trader(self) -> dict:
        res = self.request(self.m.ProtoOATraderReq(ctidTraderAccountId=self.account))
        self.need(type(res) is self.m.ProtoOATraderRes, "TRADER_UNAVAILABLE")
        tr = res.trader
        return {"accountType": tr.accountType if tr.HasField("accountType") else None,
                "moneyDigits": tr.moneyDigits if tr.HasField("moneyDigits") else None,
                "swapFree": tr.swapFree if tr.HasField("swapFree") else None,
                "depositAssetId": tr.depositAssetId}

    def symbol_details(self, ids):
        res = self.request(self.m.ProtoOASymbolByIdReq(ctidTraderAccountId=self.account, symbolId=list(ids)))
        self.need(type(res) is self.m.ProtoOASymbolByIdRes, "SYMBOL_DETAILS_UNAVAILABLE")
        return list(res.symbol)

    def expected_margin(self, sid, volume):
        res = self.request(self.m.ProtoOAExpectedMarginReq(ctidTraderAccountId=self.account, symbolId=sid, volume=[volume]))
        if type(res) is not self.m.ProtoOAExpectedMarginRes or not res.HasField("moneyDigits") or len(res.margin) != 1:
            return None
        digits = res.moneyDigits
        return {"buyMargin": str(Decimal(res.margin[0].buyMargin).scaleb(-digits)),
                "sellMargin": str(Decimal(res.margin[0].sellMargin).scaleb(-digits))}

    def tick_window(self, sid, side, lo, hi, budget):
        """BID/ASK ticks in [lo, hi]; verified-complete paging by bisection on hasMore
        (same contract as research/owner_eur_rollover_continuity.tick_window)."""
        pending = deque([(lo, hi)])
        accepted, leaves = [], []
        while pending:
            a, b = pending.popleft()
            if budget[0] <= 0:
                leaves.append([a, b, "PENDING_BUDGET", 0])
                continue
            budget[0] -= 1
            res = self.request(self.m.ProtoOAGetTickDataReq(ctidTraderAccountId=self.account, symbolId=sid,
                                                            type=side, fromTimestamp=a, toTimestamp=b))
            if res is None:
                leaves.append([a, b, "NO_RESPONSE", 0])
                continue
            if type(res) is not self.m.ProtoOAGetTickDataRes or not res.IsInitialized() or not res.HasField("hasMore"):
                reason = ("PROVIDER_NO_QUOTES" if isinstance(res, self.m.ProtoOAErrorRes)
                          and res.errorCode == "NO_QUOTES" else "UNVERIFIED_RESPONSE")
                leaves.append([a, b, reason, 0])
                continue
            if res.hasMore:
                if a == b:
                    leaves.append([a, b, "TRUNCATED_SINGLE_MILLISECOND", 0])
                else:
                    mid = (a + b) // 2
                    pending.appendleft((mid + 1, b))
                    pending.appendleft((a, mid))
                continue
            rows = self.decode_side(res.tickData, a, b)
            accepted.extend(rows)
            leaves.append([a, b, "VERIFIED_COMPLETE_PAGE", len(rows)])
        accepted.sort(key=lambda r: r[0])
        return accepted, leaves


# --------------------------------------------------------------------------- aggregation
class Agg:
    __slots__ = ("o", "h", "l", "c", "n")

    def __init__(self, px):
        self.o = self.h = self.l = self.c = px
        self.n = 1

    def add(self, px):
        self.h = max(self.h, px)
        self.l = min(self.l, px)
        self.c = px
        self.n += 1


def add_ticks_to_bars(store, rows, side_idx, period):
    for at, price in rows:
        if price <= 0:
            continue
        key = at // period
        slot = store.setdefault(key, [None, None])
        px = Decimal(price) / PRICE_SCALE
        if slot[side_idx] is None:
            slot[side_idx] = Agg(px)
        else:
            slot[side_idx].add(px)


def write_bars(path: Path, store: dict, period: int) -> dict:
    rows = one_sided = 0
    with open(path, "w", newline="") as f:
        w = csv.writer(f)
        w.writerow(["open_ms", "bid_o", "bid_h", "bid_l", "bid_c", "ask_o", "ask_h", "ask_l", "ask_c",
                    "bid_ticks", "ask_ticks"])
        for key in sorted(store):
            bid, ask = store[key]
            if bid is None or ask is None:
                one_sided += 1
                continue
            w.writerow([key * period, bid.o, bid.h, bid.l, bid.c, ask.o, ask.h, ask.l, ask.c, bid.n, ask.n])
            rows += 1
    return {"barsBothSides": rows, "bucketsOneSided": one_sided}


def derive_gaps(h1_path: Path, out_path: Path) -> dict:
    """D4: gaps between consecutive H1 bars separated by more than 1h (session/weekend close)."""
    rows = list(csv.DictReader(open(h1_path)))
    gaps = []
    for prev, cur in zip(rows, rows[1:]):
        prev_close = int(prev["open_ms"]) + HOUR
        cur_open = int(cur["open_ms"])
        if cur_open - int(prev["open_ms"]) > HOUR:
            bid_gap = Decimal(cur["bid_o"]) / Decimal(prev["bid_c"]) - 1
            ask_gap = Decimal(cur["ask_o"]) / Decimal(prev["ask_c"]) - 1
            gaps.append({"prevBarOpenMs": int(prev["open_ms"]), "nextBarOpenMs": cur_open,
                         "closedMs": cur_open - prev_close,
                         "bidGapFraction": str(bid_gap), "askGapFraction": str(ask_gap)})
    abs_gaps = sorted(abs(Decimal(g["bidGapFraction"])) for g in gaps)
    q99 = abs_gaps[min(len(abs_gaps) - 1, int(0.99 * len(abs_gaps)))] if abs_gaps else None
    write_json(out_path, {"gaps": gaps, "count": len(gaps), "bidAbsGapQ99": str(q99) if q99 is not None else None})
    return {"gaps": len(gaps), "bidAbsGapQ99": str(q99) if q99 is not None else None}


# --------------------------------------------------------------------------- collection modes
def collect_contract_specs(b: ReadOnlyBroker, plan, ids, out: Path) -> dict:
    details = {d.symbolId: d for d in b.symbol_details(list(ids.values()))}
    assets = b.assets()
    account = b.trader()
    account["depositAsset"] = assets.get(account.get("depositAssetId"))
    now = int(time.time() * 1000)
    specs = {"schema": "mxm.wave2.contract-specs.v2", "observedAtUtc": iso(now), "observedAtMs": now,
             "historicalApplicability": "CURRENT_CAPTURE_CONDITIONAL_NOT_HISTORICAL", "account": account, "symbols": []}
    fields = ["digits", "pipPosition", "minVolume", "stepVolume", "maxVolume", "lotSize", "commission",
              "commissionType", "preciseTradingCommissionRate", "minCommission", "minCommissionType",
              "swapLong", "swapShort", "swapCalculationType", "swapRollover3Days", "swapPeriod", "swapTime",
              "chargeSwapAtWeekends", "scheduleTimeZone", "tradingMode", "leverageId", "measurementUnits",
              "enableShortSelling", "pnlConversionFeeRate", "preciseMinCommission", "minCommissionAsset",
              "skipSWAPPeriods"]
    for name, sid in ids.items():
        d = details.get(sid)
        row = {"symbol": name, "symbolId": sid, "quoteAsset": assets.get(b.quote_asset_ids.get(name))}
        if d is None:
            row["status"] = "DETAILS_MISSING"
        else:
            for f in fields:
                row[f] = getattr(d, f) if d.HasField(f) or f in ("digits",) else None
            row["schedule"] = [{"startSecond": s.startSecond, "endSecond": s.endSecond} for s in d.schedule]
            row["holidays"] = [{"holidayId": h.holidayId, "name": h.name, "scheduleTimeZone": h.scheduleTimeZone,
                                "holidayDate": h.holidayDate, "isRecurring": h.isRecurring} for h in d.holiday]
            # cTrader volumes are in cents of units
            if row.get("minVolume"):
                row["minVolumeUnits"] = str(Decimal(row["minVolume"]) / 100)
                row["stepVolumeUnits"] = str(Decimal(row["stepVolume"]) / 100) if row.get("stepVolume") else None
                row["maxVolumeUnits"] = str(Decimal(row["maxVolume"]) / 100) if row.get("maxVolume") else None
                row["lotUnits"] = str(Decimal(row["lotSize"]) / 100) if row.get("lotSize") else None
                row["expectedMarginAtMinVolume"] = b.expected_margin(sid, d.minVolume)
            row["status"] = "CAPTURED" if row.get("expectedMarginAtMinVolume") and row["quoteAsset"] else "INCOMPLETE"
        specs["symbols"].append(row)
    bad = [r["symbol"] for r in specs["symbols"] if r["status"] != "CAPTURED"]
    if bad:
        raise CollectionFailure("MXM_WAVE2_CONTRACT_SPECS_INCOMPLETE")
    write_json(out / "contract_specs.json", specs)
    return {"symbols": len(specs["symbols"])}


def split_collection_chunks(start_ms: int, end_ms: int, max_days: int = 60) -> list[tuple[int, int]]:
    """MAI-22: split a long OOS window into exact contiguous [lo, hi) chunks fitting the 300-min single-run budget."""
    if start_ms >= end_ms or max_days < 1:
        raise ValueError("INVALID_CHUNK_WINDOW")
    return list(day_chunks(start_ms, end_ms, max_days))


def day_chunks(start, end, days=1):
    t = start
    while t < end:
        nxt = min(end, (t // DAY + days) * DAY)
        yield t, nxt
        t = nxt


def collect_bars_from_ticks(b: ReadOnlyBroker, plan, ids, out: Path, budget) -> dict:
    (out / "bars").mkdir(parents=True, exist_ok=True)
    (out / "gaps").mkdir(parents=True, exist_ok=True)
    summary = {}
    for name, sid in ids.items():
        h1, m5 = {}, {}
        coverage = {"BID": [], "ASK": []}
        for lo, hi in day_chunks(plan["startMs"], plan["endMs"], 1):
            for side, label, idx in ((b.e.BID, "BID", 0), (b.e.ASK, "ASK", 1)):
                rows, leaves = b.tick_window(sid, side, lo, hi - 1, budget)
                coverage[label].extend(leaves)
                add_ticks_to_bars(h1, rows, idx, HOUR)
                add_ticks_to_bars(m5, rows, idx, M5)
        s1 = write_bars(out / "bars" / (name + "-H1.csv"), h1, HOUR)
        s5 = write_bars(out / "bars" / (name + "-M5.csv"), m5, M5)
        g = derive_gaps(out / "bars" / (name + "-H1.csv"), out / "gaps" / (name + "-D4.json"))
        incomplete = {lab: sum(1 for l in coverage[lab] if l[2] not in ACCEPTED_LEAVES) for lab in coverage}
        if any(incomplete.values()):
            raise CollectionFailure("MXM_WAVE2_COLLECTION_INCOMPLETE_LEAVES")  # M3: never emit partial bars
        write_json(out / "bars" / (name + "-coverage.json"), coverage)
        summary[name] = {"H1": s1, "M5": s5, "D4": g, "incompleteLeaves": incomplete}
        print("WAVE2_D1_SYMBOL_DONE", name, json.dumps(s1), flush=True)
    return summary


def collect_full_session_ticks(b: ReadOnlyBroker, plan, ids, out: Path, budget) -> dict:
    (out / "ticks").mkdir(parents=True, exist_ok=True)
    summary = {}
    for name, sid in ids.items():
        digest = hashlib.sha256(name.encode()).hexdigest()
        summary[name] = {}
        for side, label in ((b.e.BID, "bid"), (b.e.ASK, "ask")):
            base = out / "ticks" / (digest + "-" + label + "-full-session")
            count = 0
            leaves_all = []
            with open(base.with_suffix(".ticks"), "wb") as ft:
                for lo, hi in day_chunks(plan["startMs"], plan["endMs"], 1):
                    rows, leaves = b.tick_window(sid, side, lo, hi - 1, budget)
                    leaves_all.extend(leaves)
                    for at, price in rows:
                        ft.write(QQ.pack(int(at), int(price)))
                    count += len(rows)
            with open(base.with_suffix(".coverage"), "w") as fc:
                json.dump(leaves_all, fc)
            if any(l[2] not in ACCEPTED_LEAVES for l in leaves_all):
                raise CollectionFailure("MXM_WAVE2_COLLECTION_INCOMPLETE_LEAVES")
            summary[name][label] = {"ticks": count,
                                    "incompleteLeaves": sum(1 for l in leaves_all if l[2] != "VERIFIED_COMPLETE_PAGE"),
                                    "providerNoQuotesLeaves": sum(1 for l in leaves_all if l[2] == "PROVIDER_NO_QUOTES")}
        print("WAVE2_D2_SYMBOL_DONE", name, json.dumps(summary[name]), flush=True)
    return summary


def seal_outputs(plain: Path, out: Path, recipient: Path, keep_plain: bool) -> dict:
    plain = plain.resolve()
    out_r = out.resolve()
    if plain == out_r or out_r in plain.parents:
        raise CollectionFailure("MXM_WAVE2_PLAINTEXT_INSIDE_OUT_REFUSED")
    from research.custody import seal_new  # type: ignore
    from research.custody_new import checked_public  # type: ignore
    run = os.environ.get("GITHUB_RUN_ID", "")
    public = checked_public(recipient, run)
    sealed_dir = out / "sealed"
    sealed_dir.mkdir(parents=True, exist_ok=True)
    files = {}
    for p in sorted(plain.rglob("*")):
        if p.is_file():
            rel = p.relative_to(plain).as_posix()
            blob = seal_new(p.read_bytes(), public, run)
            dst = sealed_dir / (rel.replace("/", "__") + ".sealed")
            dst.write_bytes(blob)
            files[rel] = {"plainSha256": sha256_file(p), "plainBytes": p.stat().st_size,
                          "sealed": "sealed/" + dst.name, "sealedSha256": sha256_file(dst)}
    if not keep_plain:
        shutil.rmtree(plain)
    return files


def wipe(path: Path) -> None:
    if path.exists():
        shutil.rmtree(path, ignore_errors=True)


def public_code(exc: BaseException) -> str:
    if isinstance(exc, CollectionFailure):
        return str(exc)
    if isinstance(exc, SystemExit) and isinstance(exc.code, str) and exc.code.startswith("MXM_WAVE2_"):
        return exc.code
    try:
        from research.guard import redact_text  # type: ignore
        detail = redact_text(str(exc))
    except Exception:
        detail = "DETAIL_WITHHELD"
    return "MXM_WAVE2_COLLECTION_FAILED_" + type(exc).__name__ + ":" + detail


def run_collection(args, plan, out: Path, plain: Path) -> dict:
    budget = [args.max_tick_pages]
    status = {"schema": "mxm.wave2.readonly-collection.v2", "plan": plan, "readOnly": True, "orders": 0,
              "windowUtc": [iso(plan["startMs"]), iso(plan["endMs"])], "startedUtc": iso(int(time.time() * 1000)),
              "complete": False}
    broker = ReadOnlyBroker()
    try:
        broker.connect()
        roster = broker.roster()
        missing = [s for s in plan["symbols"] if s not in roster]
        status["symbolsNotInBrokerRoster"] = missing
        if missing:
            raise CollectionFailure("MXM_WAVE2_SYMBOLS_NOT_IN_BROKER_ROSTER:" + ",".join(missing))
        ids = {s: roster[s] for s in plan["symbols"]}
        status["symbolIds"] = ids
        status["contractSpecs"] = collect_contract_specs(broker, plan, ids, plain)
        if plan["mode"] == "h1_m5_bid_ask":
            status["result"] = collect_bars_from_ticks(broker, plan, ids, plain, budget)
        elif plan["mode"] == "full_session_ticks":
            status["result"] = collect_full_session_ticks(broker, plan, ids, plain, budget)
        if budget[0] <= 0:
            raise CollectionFailure("MXM_WAVE2_TICK_PAGE_BUDGET_EXHAUSTED")
    finally:
        broker.close()
    status["brokerRequests"] = broker.requests
    status["tickPageBudgetRemaining"] = budget[0]
    status["finishedUtc"] = iso(int(time.time() * 1000))
    status["complete"] = True
    write_json(plain / "collection-status.json", status)
    return status


def make_plain_dir(out: Path) -> Path:
    """N3: private 0700 temporary plaintext directory strictly outside --out."""
    base = os.environ.get("RUNNER_TEMP") or None
    if base is not None and not Path(base).is_dir():
        base = None
    d = Path(tempfile.mkdtemp(prefix="mxm-wave2-plain-", dir=base)).resolve()
    os.chmod(d, 0o700)
    out_r = out.resolve()
    if d == out_r or out_r in d.parents:
        shutil.rmtree(d, ignore_errors=True)
        raise SystemExit("MXM_WAVE2_PLAINTEXT_TEMP_INSIDE_OUT_REFUSED")
    return d


_ACTIVE_PLAIN: list = []


def _signal_cleanup(signum, _frame):
    """N3: cancellation / timeout signals wipe the external plaintext temp dir."""
    for d in list(_ACTIVE_PLAIN):
        shutil.rmtree(d, ignore_errors=True)
    os._exit(128 + int(signum))


def install_signal_handlers() -> None:
    for name in ("SIGTERM", "SIGINT", "SIGHUP"):
        if hasattr(signal, name):
            signal.signal(getattr(signal, name), _signal_cleanup)


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--recipient", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--keep-plain", action="store_true", help="keep plaintext lane files (local only; refused in CI)")
    ap.add_argument("--no-seal", action="store_true", help="local dry run only; refused when GITHUB_ACTIONS=true")
    ap.add_argument("--max-tick-pages", type=int, default=MAX_TICK_PAGES_DEFAULT)
    ap.add_argument("--mode")
    ap.add_argument("--symbols")
    ap.add_argument("--start-utc")
    ap.add_argument("--end-utc")
    ap.add_argument("--validate-plan-only", action="store_true")
    args = ap.parse_args(argv)
    plan = load_plan(args)
    if args.validate_plan_only:
        print(json.dumps({"planValid": True, "plan": plan}, indent=1))
        return 0
    if os.environ.get("GITHUB_ACTIONS") == "true" and (args.no_seal or args.keep_plain):
        raise SystemExit("MXM_WAVE2_PLAINTEXT_OPTIONS_REFUSED_IN_CI")
    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=False)
    if (out / "plain").exists():  # legacy location must never be part of an upload
        shutil.rmtree(out / "plain", ignore_errors=True)
    plain = make_plain_dir(out)
    _ACTIVE_PLAIN.append(plain)
    install_signal_handlers()
    keep = args.keep_plain or args.no_seal
    try:
        status = run_collection(args, plan, out, plain)
        if args.no_seal:
            manifest = {p.relative_to(plain).as_posix(): sha256_file(p) for p in sorted(plain.rglob("*")) if p.is_file()}
            write_json(out / "manifest.json", {"sealed": False, "files": manifest})
        else:
            files = seal_outputs(plain, out, Path(args.recipient), args.keep_plain)
            write_json(out / "manifest.json", {"sealed": True, "runId": os.environ.get("GITHUB_RUN_ID"), "files": files,
                                               "status": status})
    except BaseException as exc:  # B6: wipe plaintext on ANY failure, then fail non-zero
        wipe(plain)
        wipe(out / "sealed")  # partial sealed sets are never published as if complete
        code = public_code(exc)
        write_json(out / "collection-failed.json", {"status": "FAILED_CLOSED", "code": code, "plaintextWiped": True,
                                                    "readOnly": True, "orders": 0})
        print("WAVE2_READONLY_COLLECTION_FAILED_CLOSED " + code, file=sys.stderr, flush=True)
        if isinstance(exc, KeyboardInterrupt):
            raise
        return 1
    finally:
        if not keep:
            wipe(plain)
        if plain in _ACTIVE_PLAIN:
            _ACTIVE_PLAIN.remove(plain)
    with open(out / "SHA256SUMS", "w") as f:
        for p in sorted(out.rglob("*")):
            if p.is_file() and p.name != "SHA256SUMS" and "plain" not in p.relative_to(out).parts:
                f.write("%s  %s\n" % (sha256_file(p), p.relative_to(out).as_posix()))
    print("WAVE2_READONLY_COLLECTION_DONE", plan["mode"], len(plan["symbols"]), flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
