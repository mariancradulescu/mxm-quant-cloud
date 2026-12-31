"""Spec 3 + Amendment A1: preregistration and frozen configuration verification (exit 10), before any data is touched.

The job READS QUANT's files from the repository paths (single source of truth: QUANT's docs PR) and never vendors them:
  research/prereg/quant-r1-signal-discovery-prereg.md      sha256 698d099c...
  research/prereg/quant-r1-signal-discovery-prereg.A1.md   sha256 f97e9f61...
  research/prereg/r1_signal_discovery_config.json          sha256 21a34f3f...
  research/prereg/r1_signal_discovery_config.A1.json       sha256 9d0434dc...
Each sha is pinned; then the semantic content is checked against the constants the job actually uses."""
from __future__ import annotations

import hashlib
import json
from pathlib import Path

from research.r1_signal import constants as K
from research.r1_signal.errors import fail

H_LAB = {4: "H4", 8: "H8", 24: "D1"}
REGISTERED = frozenset(Path(p).name for p in (K.PREREG_PATH, K.PREREG_A1_PATH, K.CONFIG_PATH, K.CONFIG_A1_PATH,
                                              K.CONFIG_SCHEMA_NOTE_PATH))
# QUANT r1_signal_discovery_config.SCHEMA.md section 1: exact top-level keys (anything else => exit 10)
BASE_TOP_KEYS = ("schema", "role", "prereg", "target_repo_path", "window", "bars", "grid_utc_hours", "horizons_hours", "target",
                 "cross_section_min_symbols", "walk_forward", "bootstrap", "bh", "kelly_variants", "production_candidate",
                 "m_star_gate", "configurations", "n_configurations")
A1_TOP_KEYS = ("schema", "role", "amendment_id", "amendment_doc", "target_repo_path", "base", "delta", "data_exposure_at_writing")
HYPOTHESES = ("H1", "H2", "H3", "H4", "H5", "H6", "H7", "H8")
FAMILY = {"H1": "F1", "H2": "F1", "H3": "F2", "H4": "F2", "H5": "F3", "H6": "F4", "H7": "F4", "H8": "F5"}
# SCHEMA.md section 1: parameter lists per hypothesis, in product order (outer first); H is always innermost
PARAM_ORDER = {"H1": ("L", "MED", "H"), "H2": ("H",), "H3": ("L", "H"), "H4": ("W", "H"), "H5": ("L", "H"),
               "H6": ("kappa", "H"), "H7": ("H",), "H8": ("H",)}
HYP_META_KEYS = frozenset({"signal", "n", "status", "p_if_missing"})
H_NUM = {"H4": 4, "H8": 8, "D1": 24}
MED_NAME = {"U": "MED_U", "C": "MED_c"}
H7_FIXED_L = 48       # SCHEMA.md: H7 L = 48 fixed (from 'signal'), not a list in the file


def sha256_bytes(b: bytes) -> str:
    return hashlib.sha256(b).hexdigest()


def canonical(obj) -> bytes:
    return json.dumps(obj, sort_keys=True, separators=(",", ":"), ensure_ascii=True).encode("utf-8")


def _get(d, path):
    cur = d
    for k in path.split("."):
        if not isinstance(cur, dict) or k not in cur:
            return None
        cur = cur[k]
    return cur


def _grid():
    return {H_LAB[h]: list(v) for h, v in K.EVAL_GRID_UTC.items()}


def base_expectations(prereg_sha: str) -> list:
    """(key, expected) pairs the BASE config must carry; one MXM_R1_CONFIG_INCOHERENT:<key> per mismatch."""
    return [
        ("schema", K.QUANT_CONFIG_SCHEMA),
        ("prereg.sha256", prereg_sha),
        ("window.dev_start_utc", "2024-10-01T00:00:00Z"),
        ("window.dev_end_exclusive_utc", "2025-10-01T00:00:00Z"),
        ("window.warmup_only.from_utc", "2024-08-27T00:00:00Z"),
        ("window.oos_rows_allowed", 0),
        ("bars.sigma_floor", K.SIGMA_FLOOR),
        ("grid_utc_hours", _grid()),
        ("horizons_hours", {"H4": 4, "H8": 8, "D1": 24}),
        ("cross_section_min_symbols", K.MIN_SECTION),
        ("walk_forward.embargo_hours", {H_LAB[h]: v for h, v in K.EMBARGO_H.items()}),
        ("bootstrap.type", "moving_block"),
        ("bootstrap.block_timestamps", {H_LAB[h]: v for h, v in K.BLOCK_LEN.items()}),
        ("bootstrap.seed", K.SEED),
        ("bootstrap.B", K.BOOTSTRAP_B),
        ("bh.q", K.BH_Q),
        ("bh.m", K.BH_M),
        ("configurations.H1.L", [24, 72, 120]),
        ("configurations.H1.MED", ["U", "C"]),
        ("configurations.H3.L", [48, 120, 240]),
        ("configurations.H4.W", [24, 72]),
        ("configurations.H5.L", [4, 24]),
        ("configurations.H6.kappa", [0, -1]),
        ("configurations.H8.status", K.PENDING),
        ("configurations.H8.p_if_missing", 1),
        ("n_configurations", 54),
    ]


def a1_expectations(base_sha: str, prereg_sha: str) -> list:
    items = [{"id": c["configId"], "mirror_of": _mirror_label(c["mirrorOf"])} for c in K.H9_CONFIGS]
    return [
        ("schema", K.QUANT_CONFIG_SCHEMA),
        ("amendment_id", "A1"),
        ("base.sha256", base_sha),
        ("base.prereg_sha256", prereg_sha),
        ("delta.bh.m", K.BH_M_A1),
        ("delta.bh.q", K.BH_Q),
        ("delta.add_configurations.H9.n", 9),
        ("delta.add_configurations.H9.items", items),
        ("delta.windows.H9_confirmatory_DISJOINT.from_utc", "2024-10-01T00:00:00Z"),
        ("delta.windows.H9_confirmatory_DISJOINT.to_exclusive_utc", "2025-02-01T00:00:00Z"),
        ("delta.windows.H9_OVERLAP_descriptive.from_utc", "2025-02-01T00:00:00Z"),
        ("delta.windows.H9_OVERLAP_descriptive.to_exclusive_utc", "2025-10-01T00:00:00Z"),
        ("delta.min_n_disjoint.timestamps", {H_LAB[h]: v for h, v in K.MIN_N_DISJOINT.items()}),
        ("delta.min_n_disjoint.median_cross_section_symbols", K.MIN_MEDIAN_SYMBOLS_DISJOINT),
    ]


def _mirror_label(mid: str) -> str:
    c = next(x for x in K.CONFIGS if x["configId"] == mid)
    h = H_LAB[c["H"]]
    if c["hypothesis"] == "H1":
        return "H1.L%d.U.%s" % (c["L"], h)
    if c["hypothesis"] == "H3":
        return "H3.L%d.%s" % (c["L"], h)
    return "H4.W%d.%s" % (c["W"], h)


def _descriptive(hyp, p):
    """SCHEMA.md section 2 descriptive id: H1.L{L}.{MED}.{H}, H2.{H}, H3.L{L}.{H}, H4.W{W}.{H}, H5.L{L}.{H}, H6.k{kappa}.{H}, ..."""
    fmt = {"H1": "H1.L{L}.{MED}.{H}", "H2": "H2.{H}", "H3": "H3.L{L}.{H}", "H4": "H4.W{W}.{H}", "H5": "H5.L{L}.{H}",
           "H6": "H6.k{kappa}.{H}", "H7": "H7.{H}", "H8": "H8.{H}"}[hyp]
    return fmt.format(**p)


def _product(lists):
    out = [{}]
    for name, vals in lists:
        out = [dict(o, **{name: v}) for o in out for v in vals]
    return out


def expand(base: dict, a1: dict) -> list:
    """Deterministic expansion of QUANT's grouped configuration (SCHEMA.md section 2) into the 63 configIds:
    hypotheses H1..H8 in order, Cartesian product in FILE list order (outer first), numbering restarts at 01 per
    hypothesis; then the A1 H9 items in file order (explicit ids, sign -1). Unknown keys / count mismatches => exit 10."""
    cfgs = base.get("configurations")
    if not isinstance(cfgs, dict) or tuple(cfgs) != HYPOTHESES:
        fail("MXM_R1_CONFIG_UNKNOWN_KEY", 10, "configurations")
    out, by_desc = [], {}
    for hyp in HYPOTHESES:
        h = cfgs[hyp]
        if not isinstance(h, dict) or set(h) - HYP_META_KEYS != set(PARAM_ORDER[hyp]):
            fail("MXM_R1_CONFIG_UNKNOWN_KEY", 10, "configurations." + hyp)
        lists = []
        for name in PARAM_ORDER[hyp]:
            vals = h[name]
            if not isinstance(vals, list) or not vals or len(set(map(str, vals))) != len(vals):
                fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, hyp + "." + name)
            lists.append((name, vals))
        k = 0
        for p in _product(lists):
            k += 1
            rec = {"configId": "%s.%02d" % (hyp, k), "hypothesis": hyp, "family": FAMILY[hyp], "params": p,
                   "descriptiveId": _descriptive(hyp, p)}
            out.append(rec)
            by_desc[rec["descriptiveId"]] = rec["configId"]
        if k != h.get("n"):
            fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, hyp + ".n")
    if not (len(out) == 54 == base.get("n_configurations") == (base.get("bh") or {}).get("m")):
        fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "n54")
    h9 = _get(a1, "delta.add_configurations.H9") or {}
    items = h9.get("items") or []
    for it in items:
        if not isinstance(it, dict) or set(it) != {"id", "mirror_of"} or it["mirror_of"] not in by_desc:
            fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "H9.item")
        out.append({"configId": it["id"], "hypothesis": "H9", "family": "F6", "mirrorOf": by_desc[it["mirror_of"]],
                    "mirrorDescriptiveId": it["mirror_of"], "sign": -1})
    if not (len(items) == 9 == h9.get("n")) or len(out) != 63 or len(out) != _get(a1, "delta.bh.m"):
        fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "n63")
    if len({c["configId"] for c in out}) != len(out):
        fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "duplicate")
    return out


def _job_params(p, hyp):
    """Normalises an expanded parameter set to the job's constants (MED U/C -> MED_U/MED_c, H label -> hours)."""
    q = {}
    for k, v in p.items():
        if k == "MED":
            q["med"] = MED_NAME.get(v, v)
        elif k == "H":
            q["H"] = H_NUM.get(v, v)
        else:
            q[k] = v
    if hyp == "H7":
        q["L"] = H7_FIXED_L
    return q


def verify_expansion(expanded: list) -> None:
    """The job computes exactly the expanded configurations: same ids, order, families and parameters as constants.py."""
    if tuple(c["configId"] for c in expanded) != K.ALL_CONFIG_IDS:
        fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "ids")
    job = {c["configId"]: c for c in K.CONFIGS}
    for c in expanded[:54]:
        j = job[c["configId"]]
        exp = {k: v for k, v in j.items() if k not in ("configId", "family", "hypothesis")}
        if _job_params(c["params"], c["hypothesis"]) != exp or j["family"] != c["family"]:
            fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, c["configId"])
    h9 = {c["configId"]: c for c in K.H9_CONFIGS}
    for c in expanded[54:]:
        if h9[c["configId"]]["mirrorOf"] != c["mirrorOf"]:
            fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, c["configId"])


def _top_keys(cfg: dict, keys: tuple, what: str) -> None:
    if set(cfg) != set(keys):
        fail("MXM_R1_CONFIG_UNKNOWN_KEY", 10, what)


def _load(root: Path, rel: str, sha: str, missing: str, mismatch: str, unset: str) -> bytes:
    p = root / rel
    if not p.is_file():
        fail(missing, 10, Path(rel).name)
    if not sha:
        fail(unset, 10, Path(rel).name)
    raw = p.read_bytes()
    if sha256_bytes(raw) != sha:
        fail(mismatch, 10, Path(rel).name)
    return raw


def _json(raw: bytes) -> dict:
    try:
        v = json.loads(raw.decode("utf-8"))
    except ValueError:
        fail("MXM_R1_CONFIG_INVALID", 10)
    if not isinstance(v, dict):
        fail("MXM_R1_CONFIG_INVALID", 10)
    return v


def _coherent(cfg: dict, expectations: list) -> None:
    for key, exp in expectations:
        if canonical(_get(cfg, key)) != canonical(exp):
            fail("MXM_R1_CONFIG_INCOHERENT", 10, key)


def check(root: Path, prereg_sha: str = K.PREREG_SHA256, config_sha: str = K.CONFIG_SHA256,
          prereg_a1_sha: str = K.PREREG_A1_SHA256, config_a1_sha: str = K.CONFIG_A1_SHA256) -> dict:
    """Returns {preregSha256, configSha256, amendments}; any deviation raises exit 10."""
    root = Path(root)
    _load(root, K.PREREG_PATH, prereg_sha, "MXM_R1_PREREG_MISSING", "MXM_R1_PREREG_SHA_MISMATCH", "MXM_R1_PREREG_SHA_PIN_UNSET")
    _load(root, K.PREREG_A1_PATH, prereg_a1_sha, "MXM_R1_PREREG_MISSING", "MXM_R1_PREREG_SHA_MISMATCH",
          "MXM_R1_PREREG_SHA_PIN_UNSET")
    base = _json(_load(root, K.CONFIG_PATH, config_sha, "MXM_R1_CONFIG_FILE_MISSING", "MXM_R1_CONFIG_SHA_MISMATCH",
                       "MXM_R1_CONFIG_SHA_PIN_UNSET"))
    a1 = _json(_load(root, K.CONFIG_A1_PATH, config_a1_sha, "MXM_R1_CONFIG_FILE_MISSING", "MXM_R1_CONFIG_SHA_MISMATCH",
                     "MXM_R1_CONFIG_SHA_PIN_UNSET"))
    _top_keys(base, BASE_TOP_KEYS, "base")
    _top_keys(a1, A1_TOP_KEYS, "A1")
    _coherent(base, base_expectations(prereg_sha))
    _coherent(a1, a1_expectations(config_sha, prereg_sha))
    verify_expansion(expand(base, a1))
    pdir = root / K.PREREG_DIR
    for f in sorted(pdir.iterdir()) if pdir.is_dir() else []:
        if (f.name.startswith(K.AMENDMENT_PREFIX) or f.name.startswith("r1_signal_discovery_config")) and f.name not in REGISTERED:
            fail("MXM_R1_PREREG_UNREGISTERED_AMENDMENT", 10, f.name)
    return {"preregSha256": prereg_sha, "configSha256": config_sha,
            "amendments": [{"path": Path(K.PREREG_A1_PATH).name, "sha256": prereg_a1_sha},
                           {"path": Path(K.CONFIG_A1_PATH).name, "sha256": config_a1_sha}]}
