"""e513_extract: in-custody extractor of e513-replay-input.json (schema mxm.e513.replay-input.v1).

Runs ONLY inside the isolated evaluate step of profile annual_e513_replay (unshare --net, env -i, no key, no token).
Reads: the 8 verified annual inputs (binding 4f82585d) and the public conserved evidence of run 49748176630
(feedback, closed fragments, admissions), pinned by git blob id + sha256 in ops/annual-e513-replay/evidence-blobs.json.
Writes: <work>/e513-replay-input.json (private, never uploaded) and an aggregate-only status JSON
(counts, hashes, reason codes; no ticks, no prices, no quotes).

Exit codes: 0 input written; 3 STOP (any hash/binding/cohort/group/reconciliation mismatch);
4 INVALID (declared rule cannot be applied, e.g. non-uniform swap time); 5 BLOCKED (called without the in-custody rerun);
6 RERUN_NOT_REPRODUCED / FILL mismatch; 7 HOOK_NOT_NEUTRAL; 8 QUOTE_PARITY_FAILED; 9 CAPTURE_INCOMPLETE (research/e513_rerun.py).

Declared rules (TRUTH MODE, mapped in the PR body):
- Cohort: feedback rows of ANNUAL_PATH_CALIBRATED with OpenedAt < 2024-10-16T00:00:00Z => exactly 41 IDs.
- TerminalReason = Reason of the CompletesRoundTrip fragment (last one). MODEL_UNTRANSMITTED_INTEGRATED_REMAINING_ECONOMIC_CLOSE
  is mapped to ECONOMIC_CONTINUATION (README of the harness); the mapping is reported.
- Groups: G_UNK=CURRENT_MONETARY_SOURCE_UNKNOWN (18, of which the 4 prereg FX IDs), G_ECO (6), G_TGT=FORECAST_MONETARY_TARGET_REACHED (16),
  G_PROT=PROJECTED_GLOBAL_HELD_PENDING_PROTECTION (1, P20507). Any other count => STOP 3.
- Managed reconciliation (fail-closed, 1e-6 EUR): sum over all fragments of the 41 IDs: BRUT 17.025785, costs 9.758737, swap 0,
  NET 7.267048; per fragment NET = BRUT - spread - commission - slippage - conversion + financing.
- RequestedAt / AuthorityEnd / ForecastRevalEur (MeanEur) from ROBUST_FILL_DISTRIBUTION_REVALIDATION (Admitted=true) of each ID.
- Ticks: annual-ticks.bin.gz = concatenated gzip members of little-endian 21-byte records struct '<qiBq'
  (At ms int64, symbol ordinal int32 into ANNUAL_SYMBOLS, side byte 0=BID 1=ASK, value int64 = price*1e5; value 0 = no quote).
  NOTE: the DIRECTOR brief said 22 bytes; the code (AnnualMonetaryBook Program.cs L817-821, mxm_wave2_custody_eval TICK) reads 21.
- Bars: M15 and H1 per side, bar open T = floor(At/P)*P, contains ticks T <= t < T+P, OHLC of the side's prices/1e5,
  known only at T+P (closed bars only). A bar is emitted only when both sides have >=1 tick in it.
- SwapTimeUtcMinute from terms.json (Captured[].Terms.Contract.SwapTimeUtcMinute) of the cohort symbols; must be uniform.
- All timestamps must be < 2025-10-01T00:00:00Z (zero OOS) else STOP 3.

GATES G1-G3 (bound in custody, see research/e513_rerun.py and gates()):
- G1 Stop / MonetaryRiskStop / Target / TargetAllowed: captured by the READ-ONLY hook at the real OPEN_FILL of the rerun of
  AnnualMonetaryBook@970d6477 (TargetAllowed = PathDistribution value at the same clock and units).
- G2 EntryQuote / EntryPrice: OPEN_FILL LedgerEvent of the sealed events.json (run 49748176630), cross-checked with the capture.
- G3 Quotes[] (EUR operands, fee, slippage, FxValid): env.DiagnoseQuote at every clock of each position (capture), parity-checked
  against LedgerEvent.Quotes. Mapping in to_q().
- TICK NOTE for QUANT: the source reads 21-byte records; the brief's "22 bytes" is not used.
"""
from __future__ import annotations

import argparse
import base64
import gzip
import hashlib
import json
import struct
import sys
from decimal import Decimal
from pathlib import Path

SCHEMA = "mxm.e513.replay-input.v1"
# True while any of G1-G3 has no conserved custody source. plan-check refuses the profile while True, so no
# decryption is spent on a run that must fail closed. Flip only together with the code that binds G1-G3.
EXTRACTOR_GATES_OPEN = False  # G1-G3 bound to the in-custody rerun (research/e513_rerun.py)
EVIDENCE_PIN = Path("ops/annual-e513-replay/evidence-blobs.json")
EVIDENCE_PIN_SHA256 = "806bbc8d7e33819a7ef995e1ac0ef1a668f741224f576f45c2e8c8ca1727ed04"
FEEDBACK = "ANNUAL_PATH_CALIBRATED-complete-cycle-feedback.json"
CLOSED = "ANNUAL_PATH_CALIBRATED-closed.json"
ADM_INDEX = "ANNUAL_PATH_CALIBRATED-admissions-index.json"
COHORT_CUT_MS = 1_729_036_800_000      # 2024-10-16T00:00:00Z
OOS_CUT_MS = 1_759_276_800_000         # 2025-10-01T00:00:00Z
M15 = 900_000
H1 = 3_600_000
TICK = struct.Struct("<qiBq")          # 21 bytes
PRICE_SCALE = Decimal(100_000)
TOL = Decimal("0.000001")
REF = {"gross": Decimal("17.025785"), "costs": Decimal("9.758737"), "swap": Decimal("0"), "net": Decimal("7.267048")}
GROUP_OF = {
    "CURRENT_MONETARY_SOURCE_UNKNOWN": "G_UNK",
    "MODEL_UNTRANSMITTED_INTEGRATED_REMAINING_ECONOMIC_CLOSE": "G_ECO",
    "FORECAST_MONETARY_TARGET_REACHED": "G_TGT",
    "PROJECTED_GLOBAL_HELD_PENDING_PROTECTION": "G_PROT",
}
GROUP_COUNTS = {"G_UNK": 18, "G_ECO": 6, "G_TGT": 16, "G_PROT": 1}
FX_IDS = ("P19951", "P20296", "P20365", "P22188")
PROT_IDS = ("P20507",)
REASON_MAP = {"MODEL_UNTRANSMITTED_INTEGRATED_REMAINING_ECONOMIC_CLOSE": "ECONOMIC_CONTINUATION"}
BAR_LOOKBACK_MS = H1                    # bars from OpenedAt - 1h
BAR_LOOKAHEAD_MS = 6 * H1               # through max(AuthorityEnd, ClosedAt) + 6h (PRODUCTION_LIKE horizon slack)


class Stop(Exception):
    def __init__(self, code: int, reason: str):
        super().__init__(reason)
        self.code = code
        self.reason = reason


def need(cond: bool, reason: str, code: int = 3) -> None:
    if not cond:
        raise Stop(code, reason)


def sha256_bytes(b: bytes) -> str:
    return hashlib.sha256(b).hexdigest()


def git_blob_id(b: bytes) -> str:
    return hashlib.sha1(b"blob %d\0" % len(b) + b).hexdigest()


def dec(x) -> Decimal:
    return x if isinstance(x, Decimal) else Decimal(str(x))


def load_pin(repo: Path) -> dict:
    p = repo / EVIDENCE_PIN
    need(p.is_file() and sha256_bytes(p.read_bytes()) == EVIDENCE_PIN_SHA256, "EVIDENCE_PIN_SHA_MISMATCH")
    return json.loads(p.read_bytes())


# ---------------------------------------------------------------- protected/network stage helper (prepare)
def fetch_evidence(repo: Path, dest: Path, gh_api) -> dict:
    """Download the pinned public evidence blobs by git blob id (GitHub git/blobs API); verify blob id + sha256."""
    pin = load_pin(repo)
    dest.mkdir(parents=True, exist_ok=True)
    got = {}
    for name, rec in sorted(pin["files"].items()):
        obj = gh_api("/repos/mariancradulescu/mxm-quant-cloud/git/blobs/" + rec["blob"])
        need(obj.get("encoding") == "base64", "EVIDENCE_BLOB_ENCODING:" + name)
        data = base64.b64decode(obj["content"])
        need(git_blob_id(data) == rec["blob"] and sha256_bytes(data) == rec["sha256"] and len(data) == rec["bytes"],
             "EVIDENCE_BLOB_MISMATCH:" + name)
        (dest / name).write_bytes(data)
        got[name] = rec["sha256"]
    return got


# ---------------------------------------------------------------- offline extraction
def read_evidence(repo: Path, evdir: Path) -> dict:
    pin = load_pin(repo)
    out = {}
    for name, rec in pin["files"].items():
        p = evdir / name
        need(p.is_file(), "EVIDENCE_MISSING:" + name)
        b = p.read_bytes()
        need(sha256_bytes(b) == rec["sha256"], "EVIDENCE_SHA_MISMATCH:" + name)
        out[name] = json.loads(b, parse_float=Decimal)
    idx = {e["File"]: e["Sha256"] for e in out[ADM_INDEX]}
    for name, rec in pin["files"].items():
        if name.startswith("ANNUAL_PATH_CALIBRATED-admissions-0"):
            need(idx.get(name) == rec["sha256"], "ADMISSIONS_INDEX_MISMATCH:" + name)
    return out


def short(pid: str) -> str:
    return pid.rsplit("-", 1)[-1]


def build_cohort(ev: dict) -> tuple[list[dict], dict]:
    fb = [r for r in ev[FEEDBACK] if r["OpenedAt"] < COHORT_CUT_MS]
    need(len(fb) == 41 and len({r["Id"] for r in fb}) == 41, "COHORT_NOT_41:%d" % len(fb))
    ids = {r["Id"] for r in fb}
    frags = {i: [] for i in ids}
    for c in ev[CLOSED]:
        if c["PositionId"] in ids:
            frags[c["PositionId"]].append(c)
    rfdr = {}
    for name, rows in ev.items():
        if not name.startswith("ANNUAL_PATH_CALIBRATED-admissions-0"):
            continue
        for r in rows:
            if r.get("Decision") == "ROBUST_FILL_DISTRIBUTION_REVALIDATION" and r.get("Id") in ids and r.get("Admitted") is True:
                need(r["Id"] not in rfdr, "RFDR_DUPLICATE:" + r["Id"])
                rfdr[r["Id"]] = r
    need(len(rfdr) == 41, "RFDR_NOT_41:%d" % len(rfdr))
    groups = {g: [] for g in GROUP_COUNTS}
    cycles = []
    for r in sorted(fb, key=lambda x: (x["OpenedAt"], x["Id"])):
        pid = r["Id"]
        fr = sorted(frags[pid], key=lambda x: x["ClosedAt"])
        need(fr and fr[-1]["CompletesRoundTrip"] is True and sum(1 for f in fr if f["CompletesRoundTrip"]) == 1,
             "TERMINAL_FRAGMENT:" + pid)
        reason = fr[-1]["Reason"]
        g = GROUP_OF.get(reason)
        need(g is not None, "UNKNOWN_TERMINAL_REASON:" + pid)
        groups[g].append(short(pid))
        a = rfdr[pid]
        need(a["Symbol"] == r["Symbol"] and int(a["Side"]) == int(r["Side"]) and dec(a["Units"]) == dec(r["Units"]),
             "RFDR_IDENTITY:" + pid)
        need(dec(sum(dec(f["Units"]) for f in fr)) == dec(r["Units"]), "FRAGMENT_UNITS:" + pid)
        for t in (r["OpenedAt"], r["ClosedAt"], a["RequestedAt"], a["AuthorityEnd"]):
            need(int(t) < OOS_CUT_MS, "OOS_TIMESTAMP:" + pid)
        cycles.append({
            "Id": pid, "Symbol": r["Symbol"], "Side": int(r["Side"]), "Units": dec(r["Units"]),
            "RequestedAt": int(a["RequestedAt"]), "OpenedAt": int(r["OpenedAt"]), "ClosedAt": int(r["ClosedAt"]),
            "AuthorityEnd": int(a["AuthorityEnd"]), "ForecastRevalEur": dec(a["MeanEur"]),
            "TerminalReason": REASON_MAP.get(reason, reason),
            "ManagedFragments": [{
                "Units": dec(f["Units"]), "ClosedAt": int(f["ClosedAt"]), "GrossEur": dec(f["GrossEur"]),
                "SpreadEur": dec(f["SpreadEur"]), "SlippageEur": dec(f["SlippageEur"]), "ConversionEur": dec(f["ConversionEur"]),
                "CommissionsEur": dec(f["CommissionsEur"]), "FinancingEur": dec(f["FinancingEur"]), "NetEur": dec(f["NetEur"]),
                "CompletesRoundTrip": bool(f["CompletesRoundTrip"]), "Reason": f["Reason"]} for f in fr],
            "GlobalProtectionAt": int(fr[-1]["ClosedAt"]) if g == "G_PROT" else None,
            "_group": g,
        })
    need({g: len(v) for g, v in groups.items()} == GROUP_COUNTS, "GROUP_COUNTS:" + json.dumps({g: len(v) for g, v in groups.items()}))
    need(all(x in groups["G_UNK"] for x in FX_IDS), "FX_IDS_NOT_IN_G_UNK")
    need(tuple(groups["G_PROT"]) == PROT_IDS, "G_PROT_ID")
    return cycles, groups


def reconcile_managed(cycles: list[dict]) -> dict:
    gross = costs = swap = net = Decimal(0)
    for c in cycles:
        for f in c["ManagedFragments"]:
            fc = f["SpreadEur"] + f["CommissionsEur"] + f["SlippageEur"] + f["ConversionEur"]
            need(abs(f["GrossEur"] - fc + f["FinancingEur"] - f["NetEur"]) <= TOL, "FRAGMENT_IDENTITY:" + c["Id"])
            gross += f["GrossEur"]; costs += fc; swap += f["FinancingEur"]; net += f["NetEur"]
    got = {"gross": gross, "costs": costs, "swap": swap, "net": net}
    for k, ref in REF.items():
        need(abs(got[k] - ref) <= TOL, "MANAGED_RECONCILIATION:%s=%s ref %s" % (k, got[k], ref))
    return {k: str(v) for k, v in got.items()}


def volume_terms(terms_path: Path, symbols: set[str]) -> dict:
    """MinVolumeUnits / VolumeStepUnits per symbol from terms.json (Captured[].Terms.Contract); missing => INVALID 4."""
    terms = json.loads(terms_path.read_bytes(), parse_float=Decimal)
    by = {t.get("Symbol"): t for t in terms if isinstance(t, dict)}
    out = {}
    for s in symbols:
        c = ((by.get(s) or {}).get("Terms") or {}).get("Contract") or {}
        need(c.get("MinimumUnits") is not None and c.get("VolumeStepUnits") is not None, "VOLUME_TERMS_UNKNOWN:" + s, 4)
        out[s] = (dec(c["MinimumUnits"]), dec(c["VolumeStepUnits"]))
    return out


def swap_time(terms_path: Path, symbols: set[str]) -> int:
    terms = json.loads(terms_path.read_bytes())
    by = {t.get("Symbol"): t for t in terms if isinstance(t, dict)}
    vals = set()
    for s in symbols:
        need(s in by, "TERMS_SYMBOL_MISSING:" + s, 4)
        v = ((by[s].get("Terms") or {}).get("Contract") or {}).get("SwapTimeUtcMinute")
        need(isinstance(v, int), "SWAP_TIME_UNKNOWN:" + s, 4)
        vals.add(v)
    need(len(vals) == 1, "SWAP_TIME_NON_UNIFORM:" + ",".join(map(str, sorted(vals))), 4)
    return vals.pop()


def build_bars(ticks_path: Path, symbols: list[str], windows: dict, watch: list | None = None) -> tuple[dict, dict]:
    """Closed bid/ask bars for (symbol, [lo, hi)) windows from the 21-byte tick stream. Stops after the last window.
    m3 (PRODUCTION_LIKE stop on ticks): each watcher {sid, symbol, side, stop, lo, hi} records the FIRST tick in [lo, hi] at
    which the executable side crosses the stop (long: bid <= stop; short: ask >= stop) while both sides are known and
    ask >= bid (the harness's own direct-quote condition), with the then-current bid/ask. Result in stats["stopTicks"]."""
    ordinal = {s: i for i, s in enumerate(symbols)}
    want = {ordinal[s]: w for s, w in windows.items()}
    stop_at = max(hi for _, hi in windows.values())
    watchers = {}
    for w in watch or ():
        need(w["symbol"] in ordinal, "WATCH_SYMBOL_NOT_IN_ROSTER")
        watchers.setdefault(ordinal[w["symbol"]], []).append(
            {**w, "scaled": Decimal(w["stop"]) * PRICE_SCALE, "execSide": 0 if w["side"] > 0 else 1, "hit": None})
        stop_at = max(stop_at, int(w["hi"]) + 1)
    lastq = {o: [None, None] for o in watchers}
    skipped = 0
    bars = {s: {M15: {}, H1: {}} for s in windows}
    stats = {"records": 0, "used": 0, "zeroValue": 0, "nonMonotoneBlocks": 0, "recordBytes": TICK.size}
    last = None
    with gzip.open(ticks_path, "rb") as g:
        buf = b""
        done = False
        while not done:
            chunk = g.read(TICK.size * 65536)
            if not chunk:
                break
            buf += chunk
            n = len(buf) // TICK.size
            block, buf = buf[:n * TICK.size], buf[n * TICK.size:]
            for at, sym, side, val in TICK.iter_unpack(block):
                stats["records"] += 1
                need(side in (0, 1) and 0 <= sym < len(symbols), "TICK_RECORD_INVALID")
                if last is not None and at < last:
                    stats["nonMonotoneBlocks"] += 1
                last = at
                if at >= stop_at and stats["nonMonotoneBlocks"] == 0:
                    done = True
                    break
                ws = watchers.get(sym)
                if ws is not None and val != 0:
                    lq = lastq[sym]
                    lq[side] = val
                    for wt in ws:
                        if wt["hit"] is not None or side != wt["execSide"] or not (wt["lo"] <= at <= wt["hi"]):
                            continue
                        crossed = Decimal(val) <= wt["scaled"] if side == 0 else Decimal(val) >= wt["scaled"]
                        if not crossed:
                            continue
                        if lq[0] is None or lq[1] is None or lq[1] < lq[0]:
                            skipped += 1
                            continue
                        wt["hit"] = (at, lq[0], lq[1])
                w = want.get(sym)
                if w is None or not (w[0] <= at < w[1]):
                    continue
                if val == 0:
                    stats["zeroValue"] += 1
                    continue
                stats["used"] += 1
                s = symbols[sym]
                for p in (M15, H1):
                    t0 = at - at % p
                    slot = bars[s][p].setdefault(t0, [None, None])
                    a = slot[side]
                    if a is None:
                        slot[side] = [val, val, val, val]
                    else:
                        a[1] = max(a[1], val); a[2] = min(a[2], val); a[3] = val
        if not done:
            need(len(buf) == 0, "TICK_TRAILING_PARTIAL_RECORD")
    need(stats["nonMonotoneBlocks"] == 0, "TICK_STREAM_NOT_MONOTONE", 4)
    out = {}
    for s, per in bars.items():
        out[s] = {}
        for p, d in per.items():
            rows = []
            for t0 in sorted(d):
                b, a = d[t0]
                if b is None or a is None:
                    continue
                f = lambda v: Decimal(v) / PRICE_SCALE
                rows.append({"OpenAt": t0, "CloseAt": t0 + p, "BidOpen": f(b[0]), "BidHigh": f(b[1]), "BidLow": f(b[2]),
                             "BidClose": f(b[3]), "AskOpen": f(a[0]), "AskHigh": f(a[1]), "AskLow": f(a[2]), "AskClose": f(a[3])})
            out[s][p] = rows
    stats["stopTicks"] = {wt["sid"]: {"At": wt["hit"][0], "Bid": Decimal(wt["hit"][1]) / PRICE_SCALE,
                                      "Ask": Decimal(wt["hit"][2]) / PRICE_SCALE}
                          for ws in watchers.values() for wt in ws if wt["hit"] is not None}
    stats["stopTickCrossingsSkippedOneSidedOrCrossed"] = skipped
    return out, stats


def add_stop_tick_rows(cycles: list[dict], stop_ticks: dict) -> dict:
    """m3: insert one direct (FxValid=false, EUR operands 0) quote row per cycle at its first tick stop crossing.
    Such a row can only trigger the PRODUCTION_LIKE stop check (Engine.ProductionLike 'direct' test); it is never valued
    (Engine.Valid is false), so SCENARIO / valuation keep using env.Quote rows only. Settlement stays at the first valid
    env.Quote row at or after the tick, exactly as the harness already does for HOLD rows.
    Telemetry note (QUANT i2): these rows are counted in the harness output sellFeeInput.quotesTotal (they carry no
    SellFeePerUnit); that count is descriptive input telemetry only and changes no NET, verdict or H0 quantity."""
    import bisect
    ids = []
    for c in cycles:
        t = stop_ticks.get(short(c["Id"]))
        if t is None:
            continue
        row = to_q(None, int(t["At"]), (t["Bid"], t["Ask"]))
        keys = [q["At"] for q in c["Quotes"]]
        c["Quotes"].insert(bisect.bisect_right(keys, row["At"]), row)
        ids.append(short(c["Id"]))
    return {"mode": "PER_TICK_FIRST_STOP_CROSSING", "rowsAdded": len(ids), "ids": sorted(ids),
            "rowKind": "direct bid/ask from annual-ticks.bin.gz, FxValid=false, never valued",
            "sideEffect": "the harness logs HOLD_SOURCE_UNKNOWN@At for each added row in productionLikeEvents"}


def global_protection_events(cap: dict, cycles: list[dict]) -> tuple[list | None, dict]:
    """A5 GlobalProtectionEvents from the read-only capture (book ANNUAL_PATH_CALIBRATED, Clock global protection).
    Returns (None, info) when the source cannot establish the list (field then OMITTED => harness
    GLOBAL_PROTECTION_MARK_UNAVAILABLE); [] only when zero events is positively established for the whole window."""
    gp = cap.get("GlobalProtection")
    if not isinstance(gp, dict) or gp.get("Recorded") is not True or not isinstance(gp.get("Events"), list):
        return None, {"status": "UNAVAILABLE_NOT_RECORDED"}
    lo = min(c["OpenedAt"] for c in cycles)
    hi = max(c["Quotes"][-1]["At"] for c in cycles)      # last possible counterfactual exit (no quote after it)
    first, last = int(gp.get("ClockFirst", -1)), int(gp.get("ClockLast", -1))
    if first < 0 or first > lo or last < hi:
        return None, {"status": "UNAVAILABLE_WINDOW_NOT_COVERED", "windowFrom": lo, "windowTo": hi, "clockFirst": first,
                      "clockLast": last}
    events = []
    for e in sorted(gp["Events"], key=lambda x: int(x["At"])):
        at = int(e["At"])
        if lo <= at <= hi:
            th, dd = e.get("ThresholdPct"), e.get("DrawdownPct")
            events.append({"At": at, "Reason": str(e["Reason"]), "ThresholdPct": None if th is None else dec(th),
                           "DrawdownPct": None if dd is None else dec(dd)})
    at_set = {e["At"] for e in events}
    for c in cycles:
        for f in c["ManagedFragments"]:
            if f["Reason"] == "PROJECTED_GLOBAL_HELD_PENDING_PROTECTION":
                need(f["ClosedAt"] in at_set, "GLOBAL_PROTECTION_CLOSE_WITHOUT_EVENT:" + short(c["Id"]), 9)
    triggers = {}
    for e in gp["Events"]:
        if lo <= int(e["At"]) <= hi:
            triggers[str(e.get("Trigger"))] = triggers.get(str(e.get("Trigger")), 0) + 1
    return events, {"status": "ESTABLISHED", "events": len(events), "windowFrom": lo, "windowTo": hi, "triggers": triggers,
                    "source": "E513Capture.Global at AnnualMonetaryBook Book.Clock global protection (book ANNUAL_PATH_CALIBRATED)"}


def harness_accepts_sell_fee(repo: Path) -> bool:
    """m5 / A6: True iff the vendored harness input class Q declares SellFeePerUnit (it does from manifest 2e045acc; 4e6d4193 did not)."""
    import re
    src = (repo / "research" / "E513Replay" / "Program.cs").read_text(encoding="utf-8")
    m = re.search(r"public sealed class Q\s*\{(.*?)\n\}", src, re.S)
    return bool(m and re.search(r"public\s+decimal\??\s+SellFeePerUnit\s*\{\s*get;\s*set;\s*\}", m.group(1)))


def gates() -> list[dict]:
    return [
        {"gate": "G1_EX_ANTE_OPERANDS", "fields": ["Stop", "MonetaryRiskStop", "Target", "TargetAllowed"],
         "status": "IN_CUSTODY_RERUN_CAPTURE",
         "source": "research/E513Capture hook in a temporary AnnualMonetaryBook@970d6477 build; offer operands at the real OPEN_FILL, "
                   "TargetAllowed from PathDistribution at the same clock/units (research/e513_rerun.py)"},
        {"gate": "G2_REAL_FILL_ENTRY", "fields": ["EntryPrice", "EntryQuote"], "status": "IN_CUSTODY_SEALED_RESTORE",
         "source": "OPEN_FILL LedgerEvent of the sealed ANNUAL_PATH_CALIBRATED-events.json, run 49748176630 (sha 786e3fe0...)"},
        {"gate": "G3_EUR_QUOTE_OPERANDS", "fields": ["Quotes[].EurCredit/EurDebit/Fee*/Slippage", "Quotes[].FxValid"],
         "status": "IN_CUSTODY_RERUN_CAPTURE",
         "source": "env.DiagnoseQuote at every clock of each cohort position (capture), parity-checked against LedgerEvent.Quotes"},
    ]


def to_q(q: dict | None, at: int | None = None, direct: tuple | None = None, sell_fee: bool = False) -> dict | None:
    """LedgerQuote (as captured/persisted) -> harness Q. Declared mapping: FeePerUnit=ExitFeePerUnit, FeeFloor=ExitFeeFloor,
    SlippagePerSide=LiquidationSlippagePerSide or 0; FxValid = quote known and EurCredit>0 and EurDebit>=EurCredit.
    Unknown monetary quote with a direct bid/ask => same prices, EUR operands 0, FxValid=false. Neither => no row."""
    if q is not None:
        cr, db = dec(q["EurCredit"]), dec(q["EurDebit"])
        return {"At": int(q["At"]), "Bid": dec(q["Bid"]), "Ask": dec(q["Ask"]), "EurCredit": cr, "EurDebit": db,
                "FeePerUnit": dec(q["ExitFeePerUnit"]), "FeeFloor": dec(q["ExitFeeFloor"]),
                "SlippagePerSide": dec(q.get("LiquidationSlippagePerSide") or 0), "FxValid": bool(cr > 0 and db >= cr),
                **({"SellFeePerUnit": dec(q["SellFeePerUnit"])} if sell_fee and q.get("SellFeePerUnit") is not None else {})}
    if direct is not None and direct[0] is not None and direct[1] is not None:
        return {"At": int(at), "Bid": dec(direct[0]), "Ask": dec(direct[1]), "EurCredit": Decimal(0), "EurDebit": Decimal(0),
                "FeePerUnit": Decimal(0), "FeeFloor": Decimal(0), "SlippagePerSide": Decimal(0), "FxValid": False}
    return None


def attach_rerun(cycles: list[dict], rerun: dict, status: dict, sell_fee: bool = False) -> None:
    """G1/G2/G3 fields from the in-custody rerun capture + sealed fills. Exit 9 on any missing operand, 6 on a fill mismatch."""
    cap, sealed = rerun["capture"], rerun["sealed"]
    opens = {}
    for o in cap["Opens"]:
        need(short(o["Id"]) not in opens, "CAPTURE_DUPLICATE_OPEN:" + short(o["Id"]), 9)
        opens[short(o["Id"])] = o
    qrows = {}
    for row in cap["Quotes"]:
        qrows.setdefault(short(row["Id"]), []).append(row)
    sell_fee_diff = fx_invalid = 0
    for c in cycles:
        sid = short(c["Id"])
        o, f = opens.get(sid), sealed["fills"].get(sid)
        need(o is not None, "CAPTURE_OPEN_MISSING:" + sid, 9)
        need(o.get("TargetAllowed") is not None, "CAPTURE_TARGET_ALLOWED_MISSING:" + sid, 9)
        need(f is not None, "SEALED_FILL_MISSING:" + sid, 9)
        need(int(o["At"]) == c["OpenedAt"] == int(f["At"]) and dec(o["Units"]) == c["Units"] == dec(f["Units"])
             and int(o["Side"]) == c["Side"] == int(f["Side"]) and o["Symbol"] == c["Symbol"] == f["Symbol"],
             "FILL_IDENTITY:" + sid, 6)
        need(dec(o["EntryPrice"]) == dec(f["ExecutionPrice"]), "FILL_PRICE_CAPTURE_VS_SEALED:" + sid, 6)
        need(int(o["AuthorityEnd"]) == c["AuthorityEnd"], "AUTHORITY_END_CAPTURE_VS_ADMISSION:" + sid, 6)
        c["Stop"] = dec(o["Stop"])
        c["MonetaryRiskStop"] = dec(o["MonetaryRiskStop"])
        c["Target"] = dec(o["Target"])
        c["TargetAllowed"] = bool(o["TargetAllowed"])
        eq = to_q(f["Quote"], sell_fee=sell_fee)
        sell_ids = status.setdefault("_sellFeeIds", set())
        if c["Side"] < 0 and f["Quote"] and f["Quote"].get("SellFeePerUnit") is not None and \
                dec(f["Quote"]["SellFeePerUnit"]) != dec(f["Quote"]["ExitFeePerUnit"]):
            sell_ids.add(sid)                      # short entry = sell execution
        need(eq is not None, "ENTRY_QUOTE_MISSING:" + sid, 9)
        c["EntryQuote"] = eq
        nominal = eq["Ask"] if c["Side"] > 0 else eq["Bid"]
        price = dec(f["ExecutionPrice"])
        c["EntryPrice"] = None if price == nominal else price
        rows = []
        for row in sorted(qrows.get(sid, []), key=lambda r: int(r["At"])):
            q = to_q(row.get("Quote") if row.get("Known") else None, int(row["At"]), (row.get("DirectBid"), row.get("DirectAsk")),
                     sell_fee=sell_fee)
            if q is None:
                continue
            if row.get("Known") and row["Quote"].get("SellFeePerUnit") is not None and \
                    dec(row["Quote"]["SellFeePerUnit"]) != dec(row["Quote"]["ExitFeePerUnit"]):
                sell_fee_diff += 1
                if c["Side"] > 0:
                    sell_ids.add(sid)              # long exit = sell execution
            if not q["FxValid"]:
                fx_invalid += 1
            need(int(row["At"]) < OOS_CUT_MS, "OOS_QUOTE:" + sid)
            rows.append(q)
        need(rows and rows[0]["At"] >= c["OpenedAt"], "CAPTURE_QUOTES_MISSING:" + sid, 9)
        last_needed = max(c["AuthorityEnd"], c["ClosedAt"])
        need(rows[-1]["At"] >= last_needed, "CAPTURE_QUOTES_SHORT:" + sid, 9)
        c["Quotes"] = rows
    status["captureMapping"] = {"sellFeeDiffersFromExitFee": sell_fee_diff, "fxInvalidRows": fx_invalid,
                                "quoteRows": sum(len(c["Quotes"]) for c in cycles),
                                "entryPriceDiffersFromQuote": sum(1 for c in cycles if c["EntryPrice"] is not None),
                                "targetAllowedFalse": sum(1 for c in cycles if not c["TargetAllowed"])}


def write_replay_input(path: Path, cycles: list[dict], bars: dict, swap_minute: int,
                       global_events: list | None = None) -> None:
    out = []
    for c in cycles:
        b = bars.get(c["Symbol"], {M15: [], H1: []})
        lo, hi = c["OpenedAt"] - BAR_LOOKBACK_MS, max(c["AuthorityEnd"], c["ClosedAt"]) + BAR_LOOKAHEAD_MS
        sel = lambda rows: [r for r in rows if lo <= r["OpenAt"] and r["CloseAt"] <= hi]
        row = {k: v for k, v in c.items() if not k.startswith("_")}
        row.update(M15=sel(b[M15]), H1=sel(b[H1]), UnknownSourceEvents=[], EconomicCloseEvents=[])
        out.append(row)
    doc = {"Schema": SCHEMA, "SwapTimeUtcMinute": swap_minute, "SwapTimeSource": "terms.json Captured[].Terms.Contract.SwapTimeUtcMinute",
           "Cycles": out}
    if global_events is not None:             # omitted (not []) when the source cannot establish it (A5 §14.1)
        doc["GlobalProtectionEvents"] = global_events
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(exact_dumps(doc), encoding="utf-8")


_DEC = "@@E513DEC@@"


def exact_dumps(doc) -> str:
    """json.dumps where every Decimal is emitted as its exact decimal text as a JSON number (no float round-trip)."""
    import re
    text = json.dumps(doc, default=lambda v: _DEC + format(v, "f") if isinstance(v, Decimal) else str(v), sort_keys=True)
    return re.sub('"' + _DEC + r'(-?[0-9]+(?:\.[0-9]+)?)"', r"\1", text)


def extract(repo: Path, inputs: Path, evdir: Path, out_json: Path, status_path: Path, rerun: dict | None = None) -> int:
    status = {"schema": "mxm.e513.extractor-status.v1", "replayInputSchema": SCHEMA, "tickRecordBytes": TICK.size,
              "reasonMap": REASON_MAP, "barRule": "closed bars [T,T+P), per-side OHLC of price/1e5, both sides required",
              "EconomicQualification": False, "Orders": 0}
    try:
        from research import annual_e513_replay as e513
        try:
            e513.verify_binding_copy(repo)
            status["inputs"] = e513.verify_inputs(inputs)
        except SystemExit as exc:
            raise Stop(3, "INPUT_OR_BINDING_MISMATCH:" + str(exc))
        ev = read_evidence(repo, evdir)
        cycles, groups = build_cohort(ev)
        status["groups"] = {g: sorted(v) for g, v in groups.items()}
        status["gUnkFx"] = list(FX_IDS)
        status["managed"] = reconcile_managed(cycles)
        symbols = sorted({c["Symbol"] for c in cycles})
        status["swapTimeUtcMinute"] = minute = swap_time(inputs / "terms.json", set(symbols))
        status["swapTimeDiffFrom1320"] = minute - 1320
        from research import mxm_wave2_custody_eval as w2
        roster = list(w2.ANNUAL_SYMBOLS)
        need(set(symbols) <= set(roster), "COHORT_SYMBOL_NOT_IN_ROSTER")
        windows = {}
        for c in cycles:
            lo = c["OpenedAt"] - BAR_LOOKBACK_MS
            hi = max(c["AuthorityEnd"], c["ClosedAt"]) + BAR_LOOKAHEAD_MS
            need(hi < OOS_CUT_MS, "OOS_WINDOW:" + c["Id"])
            w = windows.get(c["Symbol"])
            windows[c["Symbol"]] = (min(lo, w[0]), max(hi, w[1])) if w else (lo, hi)
        status["gates"] = gates()
        if rerun is None:
            raise Stop(5, "RERUN_CAPTURE_REQUIRED:G1,G2,G3")
        sell_fee = harness_accepts_sell_fee(repo)
        attach_rerun(cycles, rerun, status, sell_fee=sell_fee)
        sell_ids = sorted(status.pop("_sellFeeIds", set()))
        status["sellFee"] = {"harnessAcceptsSellFeePerUnit": sell_fee, "passedToHarness": sell_fee,
                             "idsWhereSellSideFeeDiffersFromExitFee": sell_ids, "count": len(sell_ids),
                             "quoteRowsWithSellFee": sum(1 for c in cycles for q in [c["EntryQuote"]] + c["Quotes"]
                                                         if q.get("SellFeePerUnit") is not None),
                             "note": "A6: SellFeePerUnit is copied unchanged from the captured env.Quote / sealed OPEN_FILL "
                                     "LedgerQuote into Q.SellFeePerUnit; where the source field is absent it stays null and the "
                                     "harness falls back to ExitFeePerUnit (SELL_FEE_INPUT_ABSENT), identical to Core. Nothing is "
                                     "invented." if sell_fee else
                                     "the vendored harness Q has no SellFeePerUnit: sell-side commissions use ExitFeePerUnit "
                                     "(fidelity limitation)"}
        vol = volume_terms(inputs / "terms.json", set(symbols))
        for c in cycles:
            c["MinVolumeUnits"], c["VolumeStepUnits"] = vol[c["Symbol"]]
        watch = [{"sid": short(c["Id"]), "symbol": c["Symbol"], "side": c["Side"], "stop": c["Stop"],
                  "lo": c["OpenedAt"], "hi": c["Quotes"][-1]["At"]} for c in cycles]
        bars, tstats = build_bars(inputs / "annual-ticks.bin.gz", roster, windows, watch=watch)
        stop_ticks = tstats.pop("stopTicks")
        status["ticks"] = tstats
        status["productionLikeStopTicks"] = add_stop_tick_rows(cycles, stop_ticks)
        status["barsPerSymbol"] = {s: {"M15": len(b[M15]), "H1": len(b[H1])} for s, b in bars.items()}
        gevents, ginfo = global_protection_events(rerun["capture"], cycles)
        status["globalProtectionEvents"] = ginfo
        write_replay_input(out_json, cycles, bars, minute, gevents)
        status["replayInputSha256"] = sha256_bytes(out_json.read_bytes())
        status.update(status="OK", code=0)
        status_path.parent.mkdir(parents=True, exist_ok=True)
        status_path.write_text(json.dumps(status, indent=1, sort_keys=True, default=str) + "\n", encoding="utf-8")
        return 0
    except Stop as s:
        status.update(status={3: "STOP", 4: "INVALID", 5: "BLOCKED"}.get(s.code, "FAILED_CLOSED"), code=s.code, reason=s.reason)
        status_path.parent.mkdir(parents=True, exist_ok=True)
        status_path.write_text(json.dumps(status, indent=1, sort_keys=True, default=str) + "\n", encoding="utf-8")
        print("MXM_E513_EXTRACT %s %d" % (status["status"], s.code), file=sys.stderr, flush=True)
        return s.code


def main(argv=None) -> int:
    ap = argparse.ArgumentParser(prog="research.e513_extract")
    ap.add_argument("--repo", type=Path, default=Path.cwd())
    ap.add_argument("--inputs", type=Path, required=True)
    ap.add_argument("--evidence", type=Path, required=True)
    ap.add_argument("--out-json", type=Path, required=True)
    ap.add_argument("--status", type=Path, required=True)
    a = ap.parse_args(argv)
    return extract(a.repo.resolve(), a.inputs, a.evidence, a.out_json, a.status)


if __name__ == "__main__":
    sys.exit(main())
