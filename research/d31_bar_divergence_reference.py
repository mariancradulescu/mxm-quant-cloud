#!/usr/bin/env python3
"""MXM D31 bar-divergence Level 1 — REFERENCE implementation (pure Python 3, stdlib only).

Builds, per symbol x timeframe, the three feature-bar constructions that feed NativeExecutiveAuthority.Decide
(code reference: mariancradulescu/mxm-quant-cloud @ 51247c3b2f22c8aa805196cf955be2664d6b0565):
  V0 = Wave2Eval mid OHLC              (research/wave2eval/Program.cs:2525-2527 + 2571-2573; sub-hour M5: 2213-2215 + 2223-2225)
  V1 = Replay ExecutiveBarAdapter.FromQuote on a Replay bar (High/Low/Open = Bid)  (NativeExecutiveAuthority.cs:411-433;
       CleanSlateReplayRunner.cs:448, 640-643)
  V2 = Cloud BuildSynchronizedClosedQuote -> FromQuote  (MxmCloud.CleanSlate.cs:660-711; CleanSlateCloudStatelessAdapter.cs:590-599, 636-646)
and emits ONLY aggregates (see SPEC.md). Every number is computed in decimal.Decimal; output floats are rounded to 12 dp.

Usage:
  python3 reference_bar_divergence.py --bars H1=h1.csv --bars M5=m5.csv [--derive-m15-from-m5] --terms terms.json \
      [--terms-format wave2|ref] [--fx fx.csv] [--tick-symbols S1,S2,...] [--slippage-bps 0.5] [--min-n 30] \
      --out level1.json [--selftest-shuffle 3]
"""
import argparse, csv, hashlib, json, math, random, sys
from decimal import Decimal, getcontext, ROUND_HALF_EVEN

getcontext().prec = 34
SCHEMA = "mxm.d31.barDivergence.level1.v1"
CODE_REF = "51247c3b2f22c8aa805196cf955be2664d6b0565"
OOS_CUTOFF_MS = 1_759_276_800_000          # 2025-10-01T00:00:00Z — any row at/after it is a HARD error
TF_MS = {"M5": 300_000, "M15": 900_000, "H1": 3_600_000, "H4": 14_400_000, "H8": 28_800_000, "D1": 86_400_000}
TICK_SYMBOLS_DEFAULT = ("AAPL.US", "BTCUSD", "ETHUSD", "EURJPY", "EURUSD", "GBPUSD", "GER40-F", "SpotBrent", "SpotCrude",
                        "US500", "USDJPY", "XAGUSD", "XAUUSD")
PAIRS = (("V0", "V1"), ("V1", "V2"), ("V0", "V2"))
SUPPRESSED = "SUPPRESSED_LOW_N"
WIRE = Decimal(100_000_000)
MILLION = Decimal(1_000_000)
BPS = Decimal(10_000)
ZERO = Decimal(0)
COLS = ("bid_o", "bid_h", "bid_l", "bid_c", "ask_o", "ask_h", "ask_l", "ask_c")


class InputError(Exception):
    pass


# ----------------------------------------------------------------------------------------------- bar constructions
def dec(s):
    if s is None:
        return None
    s = str(s).strip()
    if s == "":
        return None
    d = Decimal(s)
    if not d.is_finite():
        raise InputError("NON_FINITE_PRICE")
    return d


def side_ok(r, side):
    v = [r[side + "_" + k] for k in ("o", "h", "l", "c")]
    return all(x is not None for x in v) and all(x > 0 for x in v) and r[side + "_h"] >= r[side + "_l"]


def build_v0(r):
    """Wave2Eval: mid O/H/L/C; inclusion gate openMid>0, highMid>=lowMid, lowMid>0 (Program.cs:2528 / 2216)."""
    mid = (r["bid_c"] + r["ask_c"]) / 2
    o = (r["bid_o"] + r["ask_o"]) / 2
    h = (r["bid_h"] + r["ask_h"]) / 2
    l = (r["bid_l"] + r["ask_l"]) / 2
    if not (mid > 0 and o > 0 and l > 0 and h >= l):
        return None
    return (o, h, l, mid)


def from_quote(bid, ask, high, low, open_):
    """ExecutiveBarAdapter.FromQuote O/H/L/C (NativeExecutiveAuthority.cs:417-422). None = fail-closed."""
    if bid is None or ask is None or bid <= 0 or ask < bid:
        return None
    mid = (bid + ask) / 2
    o = open_ if (open_ is not None and open_ > 0) else mid
    h = max(high, o, mid)
    l = min(low, o, mid) if low > 0 else min(o, mid)
    return (o, h, l, mid)


def build_v1(r):
    """Replay bar: Bid/Ask close, High/Low = Bid range, Open = Bid open (CleanSlateReplayRunner.cs:640-643)."""
    return from_quote(r["bid_c"], r["ask_c"], r["bid_h"], r["bid_l"], r["bid_o"])


def build_v2(r, spread):
    """Cloud: Bid = Bid close, Ask = Bid + CURRENT spread (proxy: spread argument), High = max(Ask, High_bid),
    Low = min(Bid, Low_bid), Open = Open_bid (MxmCloud.CleanSlate.cs:675-711), then FromQuote."""
    bid = r["bid_c"]
    ask = bid + spread
    return from_quote(bid, ask, max(ask, r["bid_h"]), min(bid, r["bid_l"]), r["bid_o"])


# ----------------------------------------------------------------------------------------------- costs
def commission_per_unit_eur(t, price, quote_to_eur, usd_to_eur):
    """NativeBrokerContractCosts.CommissionPerUnit (NativeBrokerContractCosts.cs:151-163)."""
    ctype, wire, lot = t["commissionType"], t["preciseRateWire"], t["lotUnits"]
    rate = wire / WIRE
    if ctype == 1:
        return rate / MILLION * price * quote_to_eur
    if ctype == 2:
        if usd_to_eur is None:
            raise InputError("COMMISSION_USD_FX_UNAVAILABLE")
        return rate / lot * usd_to_eur
    if ctype == 3:
        return wire / Decimal(100000) / Decimal(100) * price * quote_to_eur
    if ctype == 4:
        return rate / lot * quote_to_eur
    raise InputError("COMMISSION_TYPE_UNSUPPORTED")


def min_fee_eur(t, quote_to_eur, usd_to_eur, fee_asset_to_eur):
    if t["preciseMinimumWire"] == 0:
        return ZERO
    if t["minimumCommissionType"] == 2 or t["minimumCommissionAsset"] == t["quoteAsset"]:
        f = quote_to_eur
    elif t["minimumCommissionAsset"] == "USD":
        f = usd_to_eur
    else:
        f = fee_asset_to_eur
    if f is None:
        raise InputError("COMMISSION_MINIMUM_FX_UNAVAILABLE")
    return t["preciseMinimumWire"] / WIRE * f


def side_fee_eur(t, units, price, fx):
    per_unit = commission_per_unit_eur(t, price, fx["quote"], fx.get("usd"))
    floor = min_fee_eur(t, fx["quote"], fx.get("usd"), fx.get("minAsset"))
    return max(per_unit * units, floor)          # TrackACostAccounting.EffectiveSideCommissionEur


def needs_fx(t):
    """True when the commission in bps is NOT FX-free (per-lot types or a minimum fee in another asset)."""
    return t["commissionType"] in (2, 4) or t["preciseMinimumWire"] > 0


def wave2_cost_bps(t, r, slip_bps, fx, rule):
    """Wave2Eval cost bps. rule 'H1'  : Program.cs:2439-2452 + 2519 (ref units 10xMin when a minimum fee exists, else Min);
                                rule 'SUB' : Program.cs:2217-2221 (commission at MinimumUnits).
    Commission priced at ASK (isBuy=true) as in Program.cs Commission(...).  Returns (spread_bps, comm_bps, cost_bps)."""
    mid = (r["bid_c"] + r["ask_c"]) / 2
    spread_bps = (r["ask_c"] - r["bid_c"]) / mid * BPS
    min_u, max_u = t["minimumUnits"], t["maximumUnits"]
    if rule == "H1":
        units = min(max_u, max(min_u, min_u * 10)) if t["preciseMinimumWire"] > 0 else min_u
    else:
        units = min_u
    fee = side_fee_eur(t, units, r["ask_c"], fx)
    notional = units * mid * fx["quote"]
    comm_bps = 2 * fee / notional * BPS
    return spread_bps, comm_bps, max(ZERO, spread_bps) + max(ZERO, comm_bps) + 2 * slip_bps


def core_cost_bps(t, r, fx, spread):
    """Cloud/Core CloudResolvedContractTerms.CostBps (ContractTermsAuthority.cs:177-205): (spread + 2 x LINEAR commission per
    side per unit, priced at MID as in CloudContractTermsResolver.cs:113) / mid notional; no minimum fee, no slippage."""
    bid = r["bid_c"]
    ask = bid + spread
    mid = (bid + ask) / 2
    per_unit = commission_per_unit_eur(t, mid, fx["quote"], fx.get("usd"))
    return (spread * fx["quote"] + 2 * per_unit) / (mid * fx["quote"]) * BPS


def duee_rt_comm_bps(t, r, fx):
    """Informative only: DynamicUniverseEligibilityEngine.cs:553-559 round-trip commission at MinVolumeUnits incl. the per-side
    minimum — an eligibility-GATE component, NOT b.CostBps."""
    mid = (r["bid_c"] + r["ask_c"]) / 2
    fee = side_fee_eur(t, t["minimumUnits"], mid, fx)
    return 2 * fee / (t["minimumUnits"] * mid * fx["quote"]) * BPS


# ----------------------------------------------------------------------------------------------- aggregation helpers
def q_nearest_rank(sorted_vals, q):
    n = len(sorted_vals)
    k = max(0, math.ceil(q * n) - 1)
    return sorted_vals[min(k, n - 1)]


def f12(d):
    return float(Decimal(d).quantize(Decimal("1e-12"), rounding=ROUND_HALF_EVEN))


def stats(vals, min_n, qs=(0.5, 0.9, 0.99), signed=False):
    """n, mean (Decimal sum of ascending values / n: order-invariant), nearest-rank quantiles, max (or max|x| when signed),
    nonZero. max is SUPPRESSED_LOW_N when n < min_n."""
    n = len(vals)
    if n == 0:
        return {"n": 0}
    s = sorted(vals)
    out = {"n": n, "mean": f12(sum(s, ZERO) / n)}
    for q in qs:
        out["p%g" % (q * 100)] = f12(q_nearest_rank(s, q))
    mx = max(abs(s[0]), abs(s[-1])) if signed else s[-1]
    out["maxAbs" if signed else "max"] = f12(mx) if n >= min_n else SUPPRESSED
    out["nonZero"] = sum(1 for v in s if v != 0)
    return out


# ----------------------------------------------------------------------------------------------- inputs
def read_bars(path, tf):
    rows = []
    with open(path, newline="") as f:
        rd = csv.DictReader(f)
        need = {"symbol", "open_ms", *COLS}
        if not need.issubset(rd.fieldnames or []):
            raise InputError("BARS_HEADER_INCOMPLETE:%s" % tf)
        for raw in rd:
            r = {"symbol": raw["symbol"].strip(), "open_ms": int(raw["open_ms"])}
            for c in COLS:
                r[c] = dec(raw.get(c))
            for c in ("spread_mean_bps", "spread_max_bps"):
                r[c] = dec(raw.get(c)) if c in raw else None
            rows.append(r)
    return rows


def derive_tf(rows, src_ms, dst_ms):
    """Bid/Ask OHLC aggregation of complete source bars into dst buckets floor(t/dst)*dst (first O, max H, min L, last C per side).
    A destination bar exists only if >=1 source bar has that side (same rule as the tick aggregator: no invented side)."""
    acc = {}
    for r in sorted(rows, key=lambda x: (x["symbol"], x["open_ms"])):
        k = (r["symbol"], r["open_ms"] // dst_ms * dst_ms)
        a = acc.setdefault(k, {"symbol": k[0], "open_ms": k[1], **{c: None for c in COLS}, "spread_mean_bps": None, "spread_max_bps": None})
        for side in ("bid", "ask"):
            if r[side + "_c"] is None:
                continue
            if a[side + "_o"] is None:
                a[side + "_o"] = r[side + "_o"]
            a[side + "_h"] = r[side + "_h"] if a[side + "_h"] is None else max(a[side + "_h"], r[side + "_h"])
            a[side + "_l"] = r[side + "_l"] if a[side + "_l"] is None else min(a[side + "_l"], r[side + "_l"])
            a[side + "_c"] = r[side + "_c"]
    return list(acc.values())


def load_terms(path, fmt):
    d = json.load(open(path))
    out = {}
    if fmt == "wave2":            # mxm.wave2.terms.normalized.v2 (research/mxm_wave2_custody_eval.py)
        for s in d["symbols"]:
            c = s["contract"]
            digits = s.get("priceDigits")
            out[s["symbol"]] = {
                "quoteAsset": c["QuoteAsset"], "commissionType": int(c["CommissionType"]), "preciseRateWire": Decimal(c["PreciseRateWire"]),
                "minimumCommissionType": int(c["MinimumCommissionType"]), "preciseMinimumWire": Decimal(c["PreciseMinimumWire"]),
                "minimumCommissionAsset": c.get("MinimumCommissionAsset"), "lotUnits": Decimal(c["LotUnits"]),
                "minimumUnits": Decimal(c["MinimumUnits"]), "maximumUnits": Decimal(c["MaximumUnits"]),
                "tickSize": (Decimal(1).scaleb(-int(digits)) if digits is not None else None)}
    else:                         # ref: {"symbols": {SYM: {quoteAsset, commissionType, preciseRateWire, ..., tickSize}}}
        for sym, t in d["symbols"].items():
            out[sym] = {k: (Decimal(str(v)) if k in ("preciseRateWire", "preciseMinimumWire", "lotUnits", "minimumUnits",
                                                      "maximumUnits", "tickSize") and v is not None else v) for k, v in t.items()}
            out[sym]["commissionType"] = int(out[sym]["commissionType"])
            out[sym]["minimumCommissionType"] = int(out[sym]["minimumCommissionType"])
    return out


def load_fx(path):
    """fx.csv: open_ms,asset,to_eur (causal: the latest open_ms <= bar open_ms is used)."""
    fx = {}
    if not path:
        return fx
    with open(path, newline="") as f:
        for r in csv.DictReader(f):
            fx.setdefault(r["asset"], []).append((int(r["open_ms"]), Decimal(r["to_eur"])))
    for v in fx.values():
        v.sort()
    return fx


def fx_at(fx, asset, t):
    if asset == "EUR":
        return Decimal(1)
    series = fx.get(asset)
    if not series:
        return None
    lo, hi = 0, len(series)
    while lo < hi:
        m = (lo + hi) // 2
        if series[m][0] <= t:
            lo = m + 1
        else:
            hi = m
    return series[lo - 1][1] if lo > 0 else None


# ----------------------------------------------------------------------------------------------- core
def analyse(bars_by_tf, terms, fx, tick_symbols, slip_bps, min_n):
    errors = []
    inputs = {}
    symbols = {}
    for tf in sorted(bars_by_tf):
        rows = bars_by_tf[tf]
        dms = TF_MS[tf]
        oos = [r for r in rows if r["open_ms"] >= OOS_CUTOFF_MS]
        if oos:
            raise InputError("OOS_ROWS_PRESENT:%s:%d" % (tf, len(oos)))
        seen = set()
        for r in rows:
            k = (r["symbol"], r["open_ms"])
            if k in seen:
                raise InputError("DUPLICATE_BAR:%s:%s" % (tf, r["symbol"]))
            seen.add(k)
        inputs[tf] = {"rows": len(rows), "symbols": len({r["symbol"] for r in rows}),
                      "minOpenMs": min((r["open_ms"] for r in rows), default=None),
                      "maxOpenMs": max((r["open_ms"] for r in rows), default=None)}
        by_sym = {}
        for r in rows:
            by_sym.setdefault(r["symbol"], []).append(r)
        for sym in sorted(by_sym):
            srows = sorted(by_sym[sym], key=lambda x: x["open_ms"])
            has_ticks = sym in tick_symbols
            t = terms.get(sym)
            tick = t.get("tickSize") if t else None
            cell = {"counts": {"rows": len(srows), "bothSided": 0, "bidOnly": 0, "askOnly": 0, "invalidQuote": 0, "misaligned": 0,
                               "presentV0": 0, "presentV1": 0, "presentV2": 0, "v2SpreadFromPreviousBar": 0, "v2NoSpreadKnown": 0}}
            pres = {"V0": {}, "V1": {}, "V2": {}}
            mids = {}
            spreads, spread_mean, spread_max = [], [], []
            cost = {"w2H1RuleMinusCore": [], "w2SubRuleMinusCore": [], "w2H1Rule": [], "w2SubRule": [], "core": [], "dueeRtCommMinLot": []}
            cost_err = {}
            last_spread = None
            for r in srows:
                if r["open_ms"] % dms != 0:
                    cell["counts"]["misaligned"] += 1
                    continue
                b_ok, a_ok = side_ok(r, "bid"), side_ok(r, "ask")
                if b_ok and a_ok and r["ask_c"] < r["bid_c"]:
                    cell["counts"]["invalidQuote"] += 1
                    continue
                if b_ok and a_ok:
                    cell["counts"]["bothSided"] += 1
                elif b_ok:
                    cell["counts"]["bidOnly"] += 1
                elif a_ok:
                    cell["counts"]["askOnly"] += 1
                if b_ok and a_ok:
                    mid = (r["bid_c"] + r["ask_c"]) / 2
                    mids[r["open_ms"]] = mid
                    v0, v1 = build_v0(r), build_v1(r)
                    if v0: pres["V0"][r["open_ms"]] = v0
                    if v1: pres["V1"][r["open_ms"]] = v1
                    spread = r["ask_c"] - r["bid_c"]
                    last_spread = spread
                    v2 = build_v2(r, spread)
                    if v2: pres["V2"][r["open_ms"]] = v2
                    if has_ticks:
                        spreads.append(spread / mid * BPS)
                        if r["spread_mean_bps"] is not None: spread_mean.append(r["spread_mean_bps"])
                        if r["spread_max_bps"] is not None: spread_max.append(r["spread_max_bps"])
                        if t is None:
                            cost_err["TERMS_MISSING"] = cost_err.get("TERMS_MISSING", 0) + 1
                        else:
                            try:
                                fxq = {"quote": Decimal(1)}
                                if needs_fx(t) or t["quoteAsset"] != "EUR":
                                    q = fx_at(fx, t["quoteAsset"], r["open_ms"])
                                    if q is None:
                                        if needs_fx(t):
                                            raise InputError("COMMISSION_QUOTE_FX_UNAVAILABLE")
                                        q = Decimal(1)   # FX-free in bps (type 1/3 without minimum): quoteToEur cancels exactly
                                    fxq["quote"] = q
                                fxq["usd"] = fx_at(fx, "USD", r["open_ms"]) if t["commissionType"] == 2 or t.get("minimumCommissionAsset") == "USD" else None
                                ma = t.get("minimumCommissionAsset")
                                fxq["minAsset"] = fx_at(fx, ma, r["open_ms"]) if ma else None
                                _, _, w_h1 = wave2_cost_bps(t, r, slip_bps, fxq, "H1")
                                _, _, w_sub = wave2_cost_bps(t, r, slip_bps, fxq, "SUB")
                                core = core_cost_bps(t, r, fxq, spread)
                                cost["w2H1Rule"].append(w_h1); cost["w2SubRule"].append(w_sub); cost["core"].append(core)
                                cost["w2H1RuleMinusCore"].append(w_h1 - core); cost["w2SubRuleMinusCore"].append(w_sub - core)
                                cost["dueeRtCommMinLot"].append(duee_rt_comm_bps(t, r, fxq))
                            except InputError as e:          # flagged, never coerced to 0 (Wave2 would zero it: Program.cs:2452)
                                cost_err[str(e)] = cost_err.get(str(e), 0) + 1
                elif b_ok:
                    if last_spread is not None:      # Cloud needs no Ask bar: Ask = Bid + current spread (causal: last known)
                        v2 = build_v2(r, last_spread)
                        if v2:
                            pres["V2"][r["open_ms"]] = v2
                            cell["counts"]["v2SpreadFromPreviousBar"] += 1
                    else:
                        cell["counts"]["v2NoSpreadKnown"] += 1
            for v in ("V0", "V1", "V2"):
                cell["counts"]["present" + v] = len(pres[v])
            pairs = {}
            for a, b in PAIRS:
                common = sorted(set(pres[a]) & set(pres[b]))
                union = set(pres[a]) | set(pres[b])
                only_a = sorted(set(pres[a]) - set(pres[b]))
                only_b = sorted(set(pres[b]) - set(pres[a]))
                lown = len(union) < min_n
                pr = {"n": len(union), "onlyFirst": len(only_a), "onlySecond": len(only_b),
                      "firstOpenMsOnlyFirst": (SUPPRESSED if lown else only_a[0]) if only_a else None,
                      "firstOpenMsOnlySecond": (SUPPRESSED if lown else only_b[0]) if only_b else None}
                absd = {}
                for i, k in enumerate("OHLC"):
                    bps = [abs(pres[a][m][i] - pres[b][m][i]) / mids[m] * BPS for m in common]
                    ent = {"bps": stats(bps, min_n)}
                    if tick is not None and tick > 0:
                        ent["ticks"] = stats([abs(pres[a][m][i] - pres[b][m][i]) / tick for m in common], min_n)
                    else:
                        ent["ticks"] = None
                        ent["ticksReason"] = "TICK_SIZE_MISSING_OR_ZERO"
                    absd[k] = ent
                rng = [((pres[a][m][1] - pres[a][m][2]) - (pres[b][m][1] - pres[b][m][2])) / mids[m] * BPS for m in common]
                pairs[a + "_" + b] = {"absDelta": absd, "presence": pr,
                                      "rangeDeltaBps": stats(rng, min_n, qs=(0.01, 0.1, 0.5, 0.9, 0.99), signed=True)}
            cell["pairs"] = pairs
            if has_ticks:
                cell["spreadCloseBps"] = stats(spreads, min_n, qs=(0.1, 0.5, 0.9, 0.99))
                cell["intrabarSpreadMeanBps"] = stats(spread_mean, min_n, qs=(0.1, 0.5, 0.9, 0.99)) if spread_mean else None
                cell["intrabarSpreadMaxBps"] = stats(spread_max, min_n, qs=(0.1, 0.5, 0.9, 0.99)) if spread_max else None
                if not spread_mean and not spread_max:
                    cell["intrabarSpreadReason"] = "INTRABAR_SPREAD_NOT_PROVIDED"
                c = {}
                for k, vals in cost.items():
                    signed = k.endswith("MinusCore")
                    st = stats(vals, min_n, qs=(0.01, 0.1, 0.5, 0.9, 0.99), signed=signed)
                    if signed:
                        st["countAbsGt0_5"] = sum(1 for v in vals if abs(v) > Decimal("0.5"))
                        st["countAbsGt1_0"] = sum(1 for v in vals if abs(v) > Decimal("1.0"))
                    c[k] = st
                c["errors"] = dict(sorted(cost_err.items()))
                c["wave2WouldZeroCommissionCount"] = sum(cost_err.values()) - cost_err.get("TERMS_MISSING", 0)
                cell["cost"] = c
            symbols.setdefault(sym, {"class": "TICKS" if has_ticks else "BARS_ONLY",
                                     "tickSize": (str(tick) if tick is not None else None), "tf": {}})["tf"][tf] = cell
    return {"inputs": inputs, "symbols": symbols, "errors": errors}


def run(args, shuffle_seed=None):
    bars = {}
    for spec in args.bars:
        tf, path = spec.split("=", 1)
        if tf not in TF_MS:
            raise InputError("UNKNOWN_TF:%s" % tf)
        bars[tf] = read_bars(path, tf)
    if args.derive_m15_from_m5:
        if "M5" not in bars:
            raise InputError("M15_DERIVATION_NEEDS_M5")
        bars["M15"] = derive_tf(bars["M5"], TF_MS["M5"], TF_MS["M15"])
    if shuffle_seed is not None:
        rnd = random.Random(shuffle_seed)
        for v in bars.values():
            rnd.shuffle(v)
    terms = load_terms(args.terms, args.terms_format)
    fx = load_fx(args.fx)
    tick_symbols = set(args.tick_symbols.split(",")) if args.tick_symbols else set(TICK_SYMBOLS_DEFAULT)
    slip = Decimal(str(args.slippage_bps))
    res = analyse(bars, terms, fx, tick_symbols, slip, args.min_n)
    return {"schema": SCHEMA, "codeRef": CODE_REF,
            "config": {"slippageBpsPerSide": str(slip), "minN": args.min_n, "oosCutoffMs": OOS_CUTOFF_MS,
                       "quantile": "nearest-rank: sorted[ceil(q*n)-1]", "mean": "Decimal sum of ascending values / n",
                       "rounding": "12 dp half-even", "pairs": ["V0_V1", "V1_V2", "V0_V2"],
                       "derivedM15FromM5": bool(args.derive_m15_from_m5),
                       "tickSymbols": sorted(tick_symbols)}, **res}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--bars", action="append", required=True, help="TF=path.csv (repeatable)")
    ap.add_argument("--derive-m15-from-m5", action="store_true")
    ap.add_argument("--terms", required=True)
    ap.add_argument("--terms-format", default="wave2", choices=("wave2", "ref"))
    ap.add_argument("--fx")
    ap.add_argument("--tick-symbols")
    ap.add_argument("--slippage-bps", default="0.5")
    ap.add_argument("--min-n", type=int, default=30)
    ap.add_argument("--out", required=True)
    ap.add_argument("--selftest-shuffle", type=int, default=0)
    a = ap.parse_args()
    try:
        out = run(a)
        text = json.dumps(out, sort_keys=True, indent=1)
        for s in range(1, a.selftest_shuffle + 1):
            t2 = json.dumps(run(a, shuffle_seed=s), sort_keys=True, indent=1)
            if t2 != text:
                print("SHUFFLE_INVARIANCE_FAILED seed=%d" % s, file=sys.stderr)
                return 3
        open(a.out, "w").write(text + "\n")
        print("OK", a.out, hashlib.sha256((text + "\n").encode()).hexdigest(),
              "shuffle_checks=%d" % a.selftest_shuffle)
        return 0
    except InputError as e:
        print("MXM_D31_LEVEL1_INPUT_ERROR: %s" % e, file=sys.stderr)
        return 2


if __name__ == "__main__":
    sys.exit(main())
