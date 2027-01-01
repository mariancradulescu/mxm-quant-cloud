"""Deterministic synthetic H1 BID/ASK generator for R1 tests (no real data, stdlib random only)."""
from __future__ import annotations

import math
import random

from research.r1_signal import constants as K

SYMS = ("AAPL.US", "AUDUSD", "BTCUSD", "EURUSD", "GBPUSD", "GER40", "NZDUSD", "SpotCrude", "US500", "USDCAD", "USDJPY", "XAUUSD")
S1_SUBSET = ("AAPL.US", "BTCUSD", "EURUSD", "GBPUSD", "SpotCrude", "US500", "USDJPY", "XAUUSD")
S3_SUBSET = ("AUDUSD", "GER40", "NZDUSD", "USDCAD")
LATE_START = {"GER40": 1_748_736_000_000}   # 2025-06-01: low-n cells (n < 200) on purpose
BASE_PX = {"AAPL.US": 200.0, "AUDUSD": 0.65, "BTCUSD": 60000.0, "EURUSD": 1.08, "GBPUSD": 1.27, "GER40": 19000.0,
           "NZDUSD": 0.60, "SpotCrude": 75.0, "US500": 5500.0, "USDCAD": 1.36, "USDJPY": 150.0, "XAUUSD": 2600.0}


def bars(seed=11, start=K.S5_FROM_MS, end=K.DEV_UNTIL_MS, syms=SYMS, drift_signal=0.0):
    """symbol -> list of (open_ms, bid_o, bid_h, bid_l, bid_c, ask_o, ask_h, ask_l, ask_c); 24/7 hourly except equities
    (14..20 UTC, weekdays) and late-start symbols."""
    rng = random.Random(seed)
    out = {}
    for s in syms:
        px = BASE_PX[s]
        rows = []
        t = start
        mom = 0.0
        while t + K.HOUR_MS <= end:
            hour = (t // K.HOUR_MS) % 24
            dow = ((t // K.DAY_MS) + 4) % 7   # 0 = Monday
            trade = True
            if s.endswith(".US"):
                trade = dow < 5 and 14 <= hour <= 20
            if t < LATE_START.get(s, 0):
                trade = False
            if trade:
                shock = rng.gauss(0.0, 0.002)
                mom = 0.97 * mom + shock
                r = shock + drift_signal * mom
                o = px
                c = px * (1.0 + r)
                h = max(o, c) * (1.0 + abs(rng.gauss(0.0, 0.0007)))
                lo = min(o, c) * (1.0 - abs(rng.gauss(0.0, 0.0007)))
                half = px * (0.00004 + 0.00002 * rng.random())
                rows.append((t, o - half, h - half, lo - half, c - half, o + half, h + half, lo + half, c + half))
                px = c
            t += K.HOUR_MS
        out[s] = rows
    return out


def to_mid_rows(raw):
    """-> engine rows (open_ms, mid_o, mid_h, mid_l, mid_c, spread_bps)."""
    out = {}
    for s, rows in raw.items():
        lst = []
        for (t, bo, bh, bl, bc, ao, ah, al, ac) in rows:
            mc = (bc + ac) / 2.0
            lst.append((t, (bo + ao) / 2, (bh + ah) / 2, (bl + al) / 2, mc, 1e4 * (ac - bc) / mc))
        out[s] = lst
    return out
