"""Synthetic custody-format fixtures for R1 tests: CSV lines per layer (S1 symbol-column, S2-S4 collector, S5 lookback),
OOS rows carrying a SENTINEL that raises if a value is ever parsed, and a synthetic prereg/config pair with its own shas."""
from __future__ import annotations

import json
from pathlib import Path

from research.fixtures.r1_signal_synthetic import S1_SUBSET, bars
from research.r1_signal import constants as K
from research.r1_signal import prereg as PR

SENTINEL = "SENTINEL_NOT_A_NUMBER"


def _fmt(row):
    return ",".join(repr(round(x, 10)) if isinstance(x, float) else str(x) for x in row)


def custody_layers(seed=11, oos_rows=3):
    """-> list of (layer, symbol_or_None, lines)."""
    raw = bars(seed=seed)
    s1 = [",".join(("symbol", "open_ms", "bid_o", "bid_h", "bid_l", "bid_c", "ask_o", "ask_h", "ask_l", "ask_c", "bid_ticks", "ask_ticks"))]
    out = []
    for sym in sorted(raw):
        dev = [r for r in raw[sym] if r[0] >= K.DEV_FROM_MS]
        s5 = [r for r in raw[sym] if r[0] < K.DEV_FROM_MS]
        oos = [(K.DEV_UNTIL_MS + k * K.HOUR_MS,) for k in range(oos_rows)]
        if sym in S1_SUBSET:
            s1 += [sym + "," + _fmt(r) + ",10,10" for r in dev]
            s1 += [sym + ",%d," % o[0] + ",".join([SENTINEL] * 8) + ",0,0" for o in oos]
        else:
            lines = ["open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c,bid_ticks,ask_ticks"]
            lines += [_fmt(r) + ",10,10" for r in dev]
            lines += ["%d," % o[0] + ",".join([SENTINEL] * 8) + ",0,0" for o in oos]
            out.append(("S2S4", sym, lines))
        if s5:
            out.append(("S5", sym, ["open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c,bid_ticks,ask_ticks"]
                        + [_fmt(r) + ",10,10" for r in s5]))
    return [("S1", None, s1)] + out


REPO_ROOT = Path(__file__).resolve().parents[2]
REAL_FILES = ((K.PREREG_PATH, "prereg_sha", K.PREREG_SHA256), (K.PREREG_A1_PATH, "prereg_a1_sha", K.PREREG_A1_SHA256),
              (K.CONFIG_PATH, "config_sha", K.CONFIG_SHA256), (K.CONFIG_A1_PATH, "config_a1_sha", K.CONFIG_A1_SHA256))


def real_prereg_tree(tmp: Path, repo: Path = REPO_ROOT) -> tuple[Path, dict]:
    """Test tree built from QUANT's REAL committed files (#1315, research/prereg/), each verified byte-identical to its
    pinned sha before use (nothing is vendored: the bytes are read from the repository at test time). The schema note is
    copied too, so the unregistered-file scan sees the same directory listing as production. Returns (root, shas)."""
    root = Path(tmp)
    (root / K.PREREG_DIR).mkdir(parents=True, exist_ok=True)
    shas = {}
    for rel, key, pin in REAL_FILES:
        raw = (Path(repo) / rel).read_bytes()
        if PR.sha256_bytes(raw) != pin:
            raise AssertionError("real prereg file differs from its pin: " + rel)
        (root / rel).write_bytes(raw)
        shas[key] = pin
    note = Path(repo) / K.CONFIG_SCHEMA_NOTE_PATH
    if note.is_file():
        (root / K.CONFIG_SCHEMA_NOTE_PATH).write_bytes(note.read_bytes())
    return root, shas


def rewrite_json(root: Path, rel: str, mutate) -> str:
    p = Path(root) / rel
    cfg = json.loads(p.read_text())
    mutate(cfg)
    raw = json.dumps(cfg, indent=1).encode()
    p.write_bytes(raw)
    return PR.sha256_bytes(raw)
