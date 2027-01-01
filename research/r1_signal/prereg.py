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
PINNED = (("prereg_sha", K.PREREG_PATH), ("prereg_a1_sha", K.PREREG_A1_PATH), ("prereg_a2_sha", K.PREREG_A2_PATH),
          ("prereg_a3_sha", K.PREREG_A3_PATH), ("config_sha", K.CONFIG_PATH), ("config_a1_sha", K.CONFIG_A1_PATH),
          ("config_a2_sha", K.CONFIG_A2_PATH), ("config_a3_sha", K.CONFIG_A3_PATH), ("schema_sha", K.CONFIG_SCHEMA_NOTE_PATH),
          ("manifest_sha", K.PREREG_MANIFEST_PATH), ("prereg_a4_sha", K.PREREG_A4_PATH), ("config_a4_sha", K.CONFIG_A4_PATH))
DEFAULT_SHAS = {"prereg_sha": K.PREREG_SHA256, "prereg_a1_sha": K.PREREG_A1_SHA256, "prereg_a2_sha": K.PREREG_A2_SHA256,
                "prereg_a3_sha": K.PREREG_A3_SHA256, "config_sha": K.CONFIG_SHA256, "config_a1_sha": K.CONFIG_A1_SHA256,
                "config_a2_sha": K.CONFIG_A2_SHA256, "config_a3_sha": K.CONFIG_A3_SHA256,
                "schema_sha": K.CONFIG_SCHEMA_NOTE_SHA256, "manifest_sha": K.PREREG_MANIFEST_SHA256,
                "prereg_a4_sha": K.PREREG_A4_SHA256, "config_a4_sha": K.CONFIG_A4_SHA256}
REGISTERED = frozenset(Path(p).name for _, p in PINNED)
A2_TOP_KEYS = ("schema", "role", "amendment_id", "amendment_doc", "target_repo_path", "base", "previous_amendment", "delta",
               "data_exposure_at_writing")
A3_TOP_KEYS = ("schema", "role", "amendment_id", "amendment_doc", "target_repo_path", "decision", "base", "previous_amendments",
               "delta", "data_exposure_at_writing")
A4_TOP_KEYS = A3_TOP_KEYS                          # SCHEMA.md section 8: same top-level keys as A3
A4_DELTA_KEYS = ("expansion_rule", "catalog", "requested_families_without_additions", "n_catalog", "layering", "error_control",
                 "waves", "hard21", "net_definition", "no_final_amendments_after_a4", "family11_cap")
A2_HYPOTHESES = ("H10", "H11", "H12", "H13", "H14", "H15", "H16")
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
        ("delta.bh.m", K.A1_DECLARED_BH_M),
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


def verify_expansion(expanded: list, expected_ids=None) -> None:
    """The job computes exactly the expanded configurations: same ids, order, families and parameters as constants.py."""
    if tuple(c["configId"] for c in expanded) != (expected_ids or K.BASE_CONFIG_IDS + K.H9_CONFIG_IDS):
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


def a2_expectations(sh: dict) -> list:
    return [("schema", K.QUANT_CONFIG_SCHEMA), ("amendment_id", "A2"), ("base.repo_path", K.CONFIG_PATH),
            ("base.sha256", sh["config_sha"]), ("base.prereg_sha256", sh["prereg_sha"]), ("previous_amendment.id", "A1"),
            ("previous_amendment.sha256", sh["config_a1_sha"]), ("previous_amendment.doc_sha256", sh["prereg_a1_sha"]),
            ("delta.bh.m", K.A2_DECLARED_BH_M), ("delta.bh.q", K.BH_Q)]


def a3_expectations(sh: dict) -> list:
    prev = [{"id": "A1", "sha256": sh["config_a1_sha"], "doc_sha256": sh["prereg_a1_sha"]},
            {"id": "A2", "sha256": sh["config_a2_sha"], "doc_sha256": sh["prereg_a2_sha"]}]
    return [("schema", K.QUANT_CONFIG_SCHEMA), ("amendment_id", "A3"), ("base.sha256", sh["config_sha"]),
            ("previous_amendments", prev), ("delta.remove_configurations.ids", list(K.A3_REMOVED_IDS)),
            ("delta.waves.counts", dict(K.WAVE_COUNTS)), ("delta.bh.m", K.BH_M_FINAL), ("delta.bh.q", K.BH_Q),
            ("delta.bh.z_bh_single", round(K.POWER_Z_BH, 4))]     # R3: the power bar is derived from the final m


def a4_expectations(sh: dict) -> list:
    prev = [{"id": "A1", "sha256": sh["config_a1_sha"], "doc_sha256": sh["prereg_a1_sha"]},
            {"id": "A2", "sha256": sh["config_a2_sha"], "doc_sha256": sh["prereg_a2_sha"]},
            {"id": "A3", "sha256": sh["config_a3_sha"], "doc_sha256": sh["prereg_a3_sha"]}]
    w = K.CATALOG_WINDOW_TEXT
    return [("schema", K.QUANT_CONFIG_SCHEMA), ("amendment_id", "A4"), ("amendment_doc", K.PREREG_A4_PATH),
            ("target_repo_path", K.CONFIG_A4_PATH), ("base.repo_path", K.CONFIG_PATH), ("base.sha256", sh["config_sha"]),
            ("base.prereg_sha256", sh["prereg_sha"]), ("previous_amendments", prev), ("delta.n_catalog", K.CATALOG_N),
            ("delta.layering.r1_104.m", K.BH_M_FINAL), ("delta.layering.r1_104.q", K.BH_Q),
            ("delta.layering.r1_104.waves", dict(K.WAVE_COUNTS)), ("delta.waves.order", list(K.WAVE_ORDER)),
            ("delta.waves.counts", dict(K.CATALOG_WAVE_COUNTS)), ("delta.error_control.windows.DISC", w["DISC"]),
            ("delta.error_control.windows.CONF", w["CONF"]), ("delta.error_control.windows.DISJ", w["DISJ"]),
            ("delta.error_control.windows.embargo_hours_at_boundary", K.CATALOG_EMBARGO_HOURS),
            ("delta.error_control.stage2.bh_q", K.CATALOG_Q), ("delta.no_final_amendments_after_a4", True)]


def _iso_ms(day: str) -> int:
    from datetime import datetime, timezone
    return int(datetime.strptime(day, "%Y-%m-%d").replace(tzinfo=timezone.utc).timestamp() * 1000)


def verify_catalog_windows(a4: dict) -> None:
    """The job's DISC / CONF / DISJ millisecond bounds are exactly the pinned A4 text windows (a shifted window => exit 10)."""
    for name, win in (("DISC", K.WIN_DISC), ("CONF", K.WIN_CONF), ("DISJ", K.WIN_DISJ)):
        txt = _get(a4, "delta.error_control.windows." + name)
        if not isinstance(txt, str) or not (txt.startswith("[") and txt.endswith(")")):
            fail("MXM_R1_CONFIG_INCOHERENT", 10, "A4.window." + name)
        lo, hi = (s.strip() for s in txt[1:-1].split(","))
        if (_iso_ms(lo), _iso_ms(hi)) != tuple(win) or win[1] > K.DEV_UNTIL_MS:
            fail("MXM_R1_CONFIG_INCOHERENT", 10, "A4.window." + name)


def expand_catalog(a4: dict) -> list:
    """SCHEMA.md section 8: catalog = ids of a4.delta.catalog concatenated in the order H17..H26; 25 ids, disjoint from the
    104, wave counts A4-1 9 / A4-2 4 / A4-3 2 / A4-4 10. The catalog never enters the 104 family (BH m = 104 unchanged)."""
    delta = _get(a4, "delta")
    if not isinstance(delta, dict) or tuple(delta) != A4_DELTA_KEYS:
        fail("MXM_R1_CONFIG_UNKNOWN_KEY", 10, "A4.delta")
    cat = delta["catalog"]
    if not isinstance(cat, dict) or tuple(cat) != tuple(h for h, _, _ in K.CATALOG):
        fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "A4.catalog.order")
    id_wave = _get(a4, "delta.waves.id_wave") or {}
    out = []
    for hyp, v in cat.items():
        ids = v.get("ids") if isinstance(v, dict) else None
        if not isinstance(ids, list) or v.get("n") != len(ids):
            fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "A4." + hyp)
        for cid in ids:
            if not isinstance(cid, str) or not cid.startswith(hyp + ".") or id_wave.get(cid) != v.get("wave"):
                fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "A4.id")
            out.append({"configId": cid, "hypothesis": hyp, "family": str(v.get("family", "")).split("_")[0],
                        "contaminated": v.get("contaminated") is True, "wave": v["wave"],
                        "descriptiveOnly": str(v.get("verdict_window", "")).startswith("DESCRIPTIVE_ONLY")})
    ids = [c["configId"] for c in out]
    if len(ids) != K.CATALOG_N or len(set(ids)) != len(ids) or set(ids) != set(id_wave):
        fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "n25")
    if set(ids) & set(K.FINAL_IDS):
        fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "catalog_in_104")
    counts = {}
    for c in out:
        counts[c["wave"]] = counts.get(c["wave"], 0) + 1
    if counts != K.CATALOG_WAVE_COUNTS:
        fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "A4.waves")
    return out


def verify_catalog(cat: list) -> None:
    """The job's catalog constants are exactly the pinned A4 catalog (ids/order, family, waves, contamination, H17 only
    descriptive)."""
    if tuple(c["configId"] for c in cat) != K.CATALOG_IDS:
        fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "catalog_ids")
    fams = {h: f for h, f, _ in K.CATALOG}
    for c in cat:
        if c["wave"] != K.CATALOG_WAVE_OF[c["configId"]] or c["family"] != fams[c["hypothesis"]]:
            fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "catalog:" + c["configId"])
    if sorted({c["hypothesis"] for c in cat if c["contaminated"]}) != sorted(K.CATALOG_CONTAMINATED):
        fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "catalog_contaminated")
    if sorted({c["hypothesis"] for c in cat if c["descriptiveOnly"]}) != sorted(K.CATALOG_DESCRIPTIVE_ONLY):
        fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "catalog_descriptive")


def _a3_key(c: dict) -> str:
    """SCHEMA.md section 6: A3 id_wave keys are descriptive ids; H2 uses the alias H2.L24.{H}."""
    if c["hypothesis"] == "H2":
        return "H2.L24." + c["params"]["H"]
    return c.get("descriptiveId") or c["configId"]


def expand_final(base: dict, a1: dict, a2: dict, a3: dict) -> list:
    """SCHEMA.md sections 2, 5, 6: base (54) + A1 H9 (9) + A2 H10..H16 (43) = 106; A3 removes 2 -> 104, each with its
    wave; contaminated hypotheses from A1 (H9), A2 flags and A3 modifications."""
    configs = expand(base, a1)
    for c in configs:
        c["contaminated"] = c["hypothesis"] == "H9"           # A1: H9 direction chosen on the PROXY window
    adds = _get(a2, "delta.add_configurations")
    if not isinstance(adds, dict) or tuple(adds) != A2_HYPOTHESES:
        fail("MXM_R1_CONFIG_UNKNOWN_KEY", 10, "A2.add_configurations")
    n_a2 = 0
    for hyp in A2_HYPOTHESES:
        h = adds[hyp]
        for cid in h.get("ids") or []:
            if not isinstance(cid, str) or not cid.startswith(hyp + "."):
                fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "A2.id")
            configs.append({"configId": cid, "hypothesis": hyp, "family": str(h.get("family", "")).split("_")[0],
                            "contaminated": h.get("contaminated") is True, "window": h.get("window")})
            n_a2 += 1
    if n_a2 != 43 or len(configs) != 106 or len(configs) != _get(a2, "delta.bh.m"):
        fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "n106")
    if len({c["configId"] for c in configs}) != len(configs):
        fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "duplicate")
    removed = set(_get(a3, "delta.remove_configurations.ids") or [])
    final = [c for c in configs if _a3_key(c) not in removed]
    id_wave = _get(a3, "delta.waves.id_wave") or {}
    if len(final) != 104 or {_a3_key(c) for c in final} != set(id_wave):
        fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "n104")
    mods = _get(a3, "delta.modify_configurations") or {}
    for c in final:
        c["wave"] = id_wave[_a3_key(c)]
        m = mods.get(c["hypothesis"])
        if isinstance(m, dict) and "contaminated" in m:
            c["contaminated"] = m["contaminated"] is True
    counts = {}
    for c in final:
        counts[c["wave"]] = counts.get(c["wave"], 0) + 1
    if counts != _get(a3, "delta.waves.counts") or _get(a3, "delta.bh.m") != len(final):
        fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "waves")
    return final


def verify_final(final: list) -> None:
    """The job's constants are exactly the expanded final set: ids/order, waves, contaminated hypotheses, A2 families."""
    verify_expansion([c for c in final if c["hypothesis"] in HYPOTHESES + ("H9",)], K.BASE_CONFIG_IDS + K.H9_CONFIG_IDS)
    if tuple(c["configId"] for c in final) != K.FINAL_IDS:
        fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "final_ids")
    for c in final:
        if c["wave"] != K.WAVE_OF[c["configId"]]:
            fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "wave:" + c["configId"])
        if c["configId"] in K.A2_FAMILY and c["family"] != K.A2_FAMILY[c["configId"]]:
            fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "family:" + c["configId"])
    if sorted({c["hypothesis"] for c in final if c["contaminated"]}) != sorted(K.CONTAMINATED_HYPOTHESES):
        fail("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10, "contaminated")


def _manifest_consistent(man: dict, sh: dict) -> None:
    files = {f.get("path"): f.get("sha256") for f in (man.get("files") or []) if isinstance(f, dict)}
    for key, rel in PINNED:
        if key == "manifest_sha":                 # main (#1315 squash cc332406) also registers SCHEMA.md
            continue
        if files.get(rel) != sh[key]:
            fail("MXM_R1_CONFIG_INCOHERENT", 10, "manifest:" + Path(rel).name)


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


def check(root: Path, **pins) -> dict:
    """Pins every R1 prereg file of QUANT's #1315 by sha256 (base, A1, A2, A3 configs + docs, SCHEMA.md, manifest), checks
    exact top-level keys, the reference chain and the deterministic expansion to the final 104 ids. Any deviation => exit 10.
    Returns {preregSha256, configSha256, amendments, expansion}."""
    root = Path(root)
    unknown = set(pins) - set(DEFAULT_SHAS)
    if unknown:
        raise TypeError("unknown pin " + sorted(unknown)[0])
    sh = dict(DEFAULT_SHAS, **pins)
    raw = {}
    for key, rel in PINNED:
        if rel.endswith(".json"):
            raw[key] = _load(root, rel, sh[key], "MXM_R1_CONFIG_FILE_MISSING", "MXM_R1_CONFIG_SHA_MISMATCH",
                             "MXM_R1_CONFIG_SHA_PIN_UNSET")
        else:
            raw[key] = _load(root, rel, sh[key], "MXM_R1_PREREG_MISSING", "MXM_R1_PREREG_SHA_MISMATCH",
                             "MXM_R1_PREREG_SHA_PIN_UNSET")
    base, a1, a2, a3, a4 = (_json(raw[k]) for k in ("config_sha", "config_a1_sha", "config_a2_sha", "config_a3_sha",
                                                     "config_a4_sha"))
    _top_keys(base, BASE_TOP_KEYS, "base")
    _top_keys(a1, A1_TOP_KEYS, "A1")
    _top_keys(a2, A2_TOP_KEYS, "A2")
    _top_keys(a3, A3_TOP_KEYS, "A3")
    _top_keys(a4, A4_TOP_KEYS, "A4")
    _coherent(base, base_expectations(sh["prereg_sha"]))
    _coherent(a1, a1_expectations(sh["config_sha"], sh["prereg_sha"]))
    verify_expansion(expand(base, a1))          # base/A1 schema (unknown nested keys) before the A2/A3 chain
    _coherent(a2, a2_expectations(sh))
    _coherent(a3, a3_expectations(sh))
    _coherent(a4, a4_expectations(sh))
    _manifest_consistent(_json(raw["manifest_sha"]), sh)
    final = expand_final(base, a1, a2, a3)
    verify_final(final)
    catalog = expand_catalog(a4)
    verify_catalog(catalog)
    verify_catalog_windows(a4)
    pdir = root / K.PREREG_DIR
    for f in sorted(pdir.iterdir()) if pdir.is_dir() else []:
        if (f.name.startswith(K.AMENDMENT_PREFIX) or f.name.startswith("r1_signal_discovery_config")) and f.name not in REGISTERED:
            fail("MXM_R1_PREREG_UNREGISTERED_AMENDMENT", 10, f.name)
    amend = [{"path": Path(rel).name, "sha256": sh[key]} for key, rel in PINNED if key not in ("prereg_sha", "config_sha")]
    return {"preregSha256": sh["prereg_sha"], "configSha256": sh["config_sha"], "amendments": amend, "expansion": final,
            "catalog": catalog}
