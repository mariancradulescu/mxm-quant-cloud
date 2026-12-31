"""Spec 2: load H1 BID/ASK bars timestamp-first. OOS rows are dropped and counted BEFORE any value is parsed;
a second independent pass must see zero OOS rows (exit 13). S5 rows are lookback only (exit 12 outside the lookback)."""
from __future__ import annotations

import math

from research.r1_signal import constants as K
from research.r1_signal import core_formulas as CF
from research.r1_signal.errors import fail

COLLECTOR_HEADER = "open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c"
SYMBOL_HEADER = "symbol,open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c"


def _values(fields, ti):
    try:
        v = [float(x) for x in fields[ti + 1: ti + 9]]
    except ValueError:
        fail("MXM_R1_INPUT_SHA_MISMATCH", 11, "parse")
    if len(v) != 8:
        fail("MXM_R1_INPUT_SHA_MISMATCH", 11, "width")
    return v


class Loader:
    def __init__(self):
        self.raw = {}           # symbol -> {open_ms: (8 floats, layer)}
        self.counters = {"oos_rows_seen": 0, "oos_rows_dropped_at_load": 0, "s5_lookback_rows_used": 0,
                         "pre_window_rows_dropped": 0, "invalid_bars_excluded": 0}
        self.per_symbol = {}

    def add_lines(self, lines, layer: str, symbol=None):
        """lines: iterable of CSV text lines (header first). symbol None => the file carries a symbol column."""
        it = iter(lines)
        header = next(it, None)
        if header is None:
            fail("MXM_R1_INPUT_SHA_MISMATCH", 11, "empty")
        h = header.strip().split(",")
        ti = 1 if symbol is None else 0
        if (symbol is None and h[:2] != ["symbol", "open_ms"]) or (symbol is not None and h[0] != "open_ms"):
            fail("MXM_R1_INPUT_SHA_MISMATCH", 11, "header")
        for line in it:
            line = line.strip()
            if not line:
                continue
            fields = line.split(",")
            sym = fields[0] if symbol is None else symbol
            try:
                ts = int(fields[ti])       # timestamp FIRST; values untouched until the boundary checks pass
            except (ValueError, IndexError):
                fail("MXM_R1_INPUT_SHA_MISMATCH", 11, "ts")
            if ts >= K.DEV_UNTIL_MS:
                self.counters["oos_rows_dropped_at_load"] += 1
                continue
            if ts % K.HOUR_MS:
                fail("MXM_R1_INPUT_SHA_MISMATCH", 11, "misaligned")
            if ts < K.S5_FROM_MS:
                self.counters["pre_window_rows_dropped"] += 1
                continue
            if layer == "S5":
                if ts + K.HOUR_MS > K.DEV_FROM_MS:
                    fail("MXM_R1_PLAN_S5_OUTSIDE_LOOKBACK", 12)
            elif ts < K.DEV_FROM_MS:
                self.counters["pre_window_rows_dropped"] += 1
                continue
            vals = _values(fields, ti)
            d = self.raw.setdefault(sym, {})
            if ts in d:
                fail("MXM_R1_INPUT_SHA_MISMATCH", 11, "duplicate")
            d[ts] = (vals, layer)
            if layer == "S5":
                self.counters["s5_lookback_rows_used"] += 1

    def second_pass(self):
        """Independent re-check of everything retained (spec 2.1): any OOS row => exit 13."""
        seen = sum(1 for d in self.raw.values() for ts in d if ts >= K.DEV_UNTIL_MS or ts + K.HOUR_MS > K.DEV_UNTIL_MS)
        self.counters["oos_rows_seen"] = seen
        if seen:
            fail("MXM_R1_OOS_ROW_SEEN", 13)

    def build(self, symbols=None):
        """-> engine bars: symbol -> [(open_ms, mid_o, mid_h, mid_l, mid_c, spread_bps)], invalid bars excluded."""
        self.second_pass()
        out = {}
        for sym in sorted(self.raw):
            if symbols is not None and sym not in symbols:
                continue
            jump = K.ASSET_CLASS.get(sym) in K.JUMP_CLASSES
            rows, prev, bad = [], None, 0
            for ts in sorted(self.raw[sym]):
                (bo, bh, bl, bc, ao, ah, al, ac), _ = self.raw[sym][ts]
                mo, mh, ml, mc = (bo + ao) / 2, (bh + ah) / 2, (bl + al) / 2, (bc + ac) / 2
                spr = 1e4 * (ac - bc) / mc if mc > 0 else float("nan")
                invalid = CF.bar_invalid(mo, mh, ml, mc, spr) or bh < bl or ah < al or ac < bc
                if not invalid and jump and prev is not None and abs(mc / prev - 1.0) > K.JUMP_LIMIT:
                    invalid = True
                if invalid or not math.isfinite(spr):
                    bad += 1
                    continue
                rows.append((ts, mo, mh, ml, mc, spr))
                prev = mc
            self.counters["invalid_bars_excluded"] += bad
            self.per_symbol[sym] = {"barsUsed": len(rows), "invalidBarsExcluded": bad}
            out[sym] = rows
        return out


def exposure_log(prereg_sha: str, stage: str, counters: dict, extra: dict | None = None) -> list[str]:
    """Prereg 10 format: metadata only (counts, codes), never values or timestamps."""
    lines = ["MXM_R1_EXPOSURE prereg=" + prereg_sha] if stage == "PRE" else []
    items = dict(counters)
    items.update(extra or {})
    lines.append(stage + " " + " ".join("%s=%s" % (k, items[k]) for k in sorted(items)))
    return lines
