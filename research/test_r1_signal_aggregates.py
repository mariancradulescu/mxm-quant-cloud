"""R1 custody signal-aggregates job: synthetic tests (spec quant-r1-custody-aggregates-job-spec.md section 8).

Every test runs on synthetic data only. Named tests map 1:1 to mutants M1..M32 (research/mutation/r1_signal)."""
from __future__ import annotations

import copy
import hashlib
import json
import math
import re
import shutil
import statistics
import tempfile
import unittest
from pathlib import Path
from unittest import mock

from research import r1_signal_aggregates as CLI
from research.fixtures import r1_signal_custody as FX
from research.fixtures.r1_signal_synthetic import bars as syn_bars, to_mid_rows
from research.r1_signal import acceptance as AC
from research.r1_signal import constants as K
from research.r1_signal import core_formulas as CF
from research.r1_signal import engine as E
from research.r1_signal import leak_guard as LG
from research.r1_signal import pins as PN
from research.r1_signal import pipeline as PL
from research.r1_signal import stats as ST
from research.r1_signal import h9 as H9M
from research.r1_signal import catalog as CAT
from research.r1_signal import a2_disjoint as A2D
from research.r1_signal import a2_walkforward as A2W
from research.r1_signal import catalog_signals as CS
from research.r1_signal import prereg as PR
from research.r1_signal.errors import R1Error
from research.r1_signal.loader import Loader
from research.r1_signal.rng import generator

ROOT = Path(__file__).resolve().parent.parent
WORKFLOW = ROOT / ".github" / "workflows" / "mxm-custody-evaluation-and-research.yml"
# Codes containing MISSING are allowed ONLY where the verdict cites the source itself (repo file check, our own output
# document), never for a failure of our job (that is MXM_R1_INTERNAL_ERROR, exit 20).
EVIDENCE_BASED_MISSING_CODES = frozenset({"MXM_R1_PREREG_MISSING", "MXM_R1_CONFIG_FILE_MISSING", "MXM_R1_VALIDATION_TREE_MISSING",
                                          "MXM_R1_CONFIG_MISSING_IN_OUTPUT"})
# QUANT's REAL committed prereg/config (#1315); the evaluation tests carry exactly the production pins
_SYN = dict(PR.DEFAULT_SHAS)                 # every pinned #1315 file (base, A1, A2, A3, docs, SCHEMA.md, manifest)
SYN_PREREG_SHA, SYN_CONFIG_SHA = _SYN["prereg_sha"], _SYN["config_sha"]
# SCHEMA.md section 3/4 (QUANT #1315): the expected expansion, written out literally
EXPECTED_BASE = (
    ("H1.01", "H1.L24.U.H4"), ("H1.02", "H1.L24.U.H8"), ("H1.03", "H1.L24.U.D1"), ("H1.04", "H1.L24.C.H4"),
    ("H1.05", "H1.L24.C.H8"), ("H1.06", "H1.L24.C.D1"), ("H1.07", "H1.L72.U.H4"), ("H1.08", "H1.L72.U.H8"),
    ("H1.09", "H1.L72.U.D1"), ("H1.10", "H1.L72.C.H4"), ("H1.11", "H1.L72.C.H8"), ("H1.12", "H1.L72.C.D1"),
    ("H1.13", "H1.L120.U.H4"), ("H1.14", "H1.L120.U.H8"), ("H1.15", "H1.L120.U.D1"), ("H1.16", "H1.L120.C.H4"),
    ("H1.17", "H1.L120.C.H8"), ("H1.18", "H1.L120.C.D1"), ("H2.01", "H2.H4"), ("H2.02", "H2.H8"),
    ("H2.03", "H2.D1"), ("H3.01", "H3.L48.H4"), ("H3.02", "H3.L48.H8"), ("H3.03", "H3.L48.D1"),
    ("H3.04", "H3.L120.H4"), ("H3.05", "H3.L120.H8"), ("H3.06", "H3.L120.D1"), ("H3.07", "H3.L240.H4"),
    ("H3.08", "H3.L240.H8"), ("H3.09", "H3.L240.D1"), ("H4.01", "H4.W24.H4"), ("H4.02", "H4.W24.H8"),
    ("H4.03", "H4.W24.D1"), ("H4.04", "H4.W72.H4"), ("H4.05", "H4.W72.H8"), ("H4.06", "H4.W72.D1"),
    ("H5.01", "H5.L4.H4"), ("H5.02", "H5.L4.H8"), ("H5.03", "H5.L4.D1"), ("H5.04", "H5.L24.H4"),
    ("H5.05", "H5.L24.H8"), ("H5.06", "H5.L24.D1"), ("H6.01", "H6.k0.H4"), ("H6.02", "H6.k0.H8"),
    ("H6.03", "H6.k0.D1"), ("H6.04", "H6.k-1.H4"), ("H6.05", "H6.k-1.H8"), ("H6.06", "H6.k-1.D1"),
    ("H7.01", "H7.H4"), ("H7.02", "H7.H8"), ("H7.03", "H7.D1"), ("H8.01", "H8.H4"),
    ("H8.02", "H8.H8"), ("H8.03", "H8.D1"),
)
EXPECTED_WAVES = {        # SCHEMA.md section 6 "Id-uri pe val" (QUANT #1315, head 64ff2062), written out literally
    "W0": (
        "H1.01", "H1.02", "H1.03", "H1.04", "H1.05", "H1.06",
        "H1.07", "H1.08", "H1.09", "H1.10", "H1.11", "H1.12",
        "H1.13", "H1.14", "H1.15", "H1.16", "H1.17", "H1.18",
        "H2.01", "H2.02", "H2.03", "H3.01", "H3.02", "H3.03",
        "H3.04", "H3.05", "H3.06", "H3.07", "H3.08", "H3.09",
        "H4.01", "H4.02", "H4.03", "H4.04", "H4.05", "H4.06",
        "H5.01", "H5.02", "H5.03", "H5.04", "H5.05", "H5.06",
        "H6.01", "H6.02", "H6.03", "H6.04", "H6.05", "H6.06",
        "H7.01", "H7.02", "H7.03", "H9.XS24.H4", "H9.XS24.H8", "H9.XS24.D1",
        "H9.TS48.H4", "H9.TS48.H8", "H9.TS48.D1", "H9.DON24.H4", "H9.DON24.H8", "H9.DON24.D1",
    ),
    "A2-1": (
        "H11.XS24HV.H4", "H11.XS24HV.H8", "H11.XS24HV.D1", "H12.TS48ER.H4", "H12.TS48ER.H8", "H12.TS48ER.D1",
        "H14.C1.H4", "H14.C1.H8", "H14.C2.H4", "H14.C2.H8", "H14.C3.H4", "H14.C3.H8",
        "H14.C4.H4", "H14.C4.H8", "H14.C5.H4", "H14.C5.H8",
    ),
    "A2-2": (
        "H10.EWMA.H4", "H10.EWMA.H8", "H10.EWMA.D1", "H10.HAR.H4", "H10.HAR.H8", "H10.HAR.D1",
        "H13.RAN.EU.H4", "H13.RAN.US.H4", "H13.RAN.ASIA.H4", "H13.OPEN.LON.H4", "H13.OPEN.NY.H4", "H13.OPEN.ASIA.H4",
        "H13.ROLL.H4", "H16.XS24.H4", "H16.XS24.H8", "H16.XS24.D1", "H16.TS48.H4", "H16.TS48.H8",
        "H16.TS48.D1", "H16.DON24.H4", "H16.DON24.H8", "H16.DON24.D1",
    ),
    "A2-3": (
        "H8.01", "H8.02", "H8.03", "H15.CDS.H8", "H15.CDS.D1", "H15.CARRYxTS.D1",
    ),
}
EXPECTED_H9 = (
    ("H9.XS24.H4", "H1.L24.U.H4", "H1.01"), ("H9.XS24.H8", "H1.L24.U.H8", "H1.02"), ("H9.XS24.D1", "H1.L24.U.D1", "H1.03"),
    ("H9.TS48.H4", "H3.L48.H4", "H3.01"), ("H9.TS48.H8", "H3.L48.H8", "H3.02"), ("H9.TS48.D1", "H3.L48.D1", "H3.03"),
    ("H9.DON24.H4", "H4.W24.H4", "H4.01"), ("H9.DON24.H8", "H4.W24.H8", "H4.02"), ("H9.DON24.D1", "H4.W24.D1", "H4.03"),
)
Z_BH_M104 = 3.101861833740096      # Phi^-1(1 - 0.10/104), A3 delta.bh.z_bh_single = 3.1019
FAST = E.Params(B=40, perms=300)     # perms 300: C1 placebo |mean| < 0.005 holds on the synthetic panel (seed 20261231)
META = {"preregSha256": SYN_PREREG_SHA, "configSha256": SYN_CONFIG_SHA, "gitHeadCommit": "c" * 40,
        "codeFilesDigest": "d" * 64, "inputsDigest": "e" * 64, "barParityStatus": "IDENTICAL",
        "pinNegativeControl": "PASSED", "inputsVerified": True,
        "inputRunIds": ["49406077996"] + list(K.SUPPLEMENTAL_RUN_IDS) + list(K.S5_RUN_IDS),
        "amendments": [{"path": Path(rel).name, "sha256": _SYN[key]} for key, rel in PR.PINNED
                       if key not in ("prereg_sha", "config_sha")]}


def load_synthetic():
    ld = Loader()
    for layer, sym, lines in FX.custody_layers():
        ld.add_lines(lines, layer, sym)
    return ld, ld.build()


def code_of(fn):
    try:
        fn()
    except R1Error as e:
        return e.r1_code, e.exit_code
    return None, 0


def detail_of(fn):
    try:
        fn()
    except R1Error as e:
        return e.message
    return ""


_SHARED = {}


def shared_panel():
    if "panel" not in _SHARED:
        ld, bars = load_synthetic()
        _SHARED["bars"], _SHARED["loader"] = bars, ld
        _SHARED["panel"] = E.Panel(bars)
    return _SHARED["panel"]


def shared_full():
    """One full synthetic pipeline run shared by the pipeline and A1 tests -> (err, doc, code)."""
    if "full" not in _SHARED:
        shared_panel()
        ld = _SHARED["loader"]
        err, doc, code = None, None, None
        try:
            code, _, doc = PL.evaluate_bars(_SHARED["bars"], ld.counters, ld.per_symbol, META, FAST,
                                            prereg_sha=SYN_PREREG_SHA, config_sha=SYN_CONFIG_SHA)
        except R1Error as e:
            err = (e.r1_code, e.exit_code)
        _SHARED["full"] = (err, doc, code)
    return _SHARED["full"]


# ------------------------------------------------------------------------------------------------ prereg / config (exit 10)
class PreregTests(unittest.TestCase):
    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp())
        self.root, self.shas = FX.real_prereg_tree(self.tmp)
        self.pp = self.root / K.PREREG_PATH
        self.cp = self.root / K.CONFIG_PATH

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def kw(self, **over):
        kw = dict(self.shas)
        kw.update(over)
        return kw

    def check(self, **over):
        return code_of(lambda: PR.check(self.root, **self.kw(**over)))

    def detail(self, **over):
        return detail_of(lambda: PR.check(self.root, **self.kw(**over)))

    def rewrite_base(self, mutate):
        """Mutates the base config; re-chains the A1 config to the new base sha (so only the mutated key is incoherent)."""
        new = FX.rewrite_json(self.root, K.CONFIG_PATH, mutate)
        a1 = FX.rewrite_json(self.root, K.CONFIG_A1_PATH, lambda c: c["base"].__setitem__("sha256", new))
        return new, a1

    def test_fixture_shas_pinned(self):
        self.assertEqual(self.shas, _SYN)                      # the REAL committed files, byte-identical to the pins
        self.assertEqual(self.check(), (None, 0))
        out = PR.check(self.root, **self.shas)
        self.assertEqual(out["amendments"], META["amendments"])

    def test_production_pins_are_quant_shas(self):
        self.assertEqual(K.PREREG_SHA256, "698d099ceffc68596e902fb8786c9f79ca16ebf91f6d28abb30ab55e33221e2b")
        self.assertEqual(K.CONFIG_SHA256, "21a34f3fbeefa2e3bba51ea41bbf427da4b8531099278bb15af6a33c0cbde3a2")
        self.assertEqual(K.CONFIG_A1_SHA256, "9d0434dcdf07471e3b521db246d5abbd68cd9a6aa6fabfe077d8e4c8d85ae061")
        self.assertEqual(K.PREREG_A1_SHA256, "f97e9f61bdabcc7060306f18a7ab610509e2f91343eb5f7f411af85dcc6529a4")

    def test_prereg_sha_mismatch_exits_10(self):
        self.assertEqual(self.check(), (None, 0))
        for path in (self.pp, self.root / K.PREREG_A1_PATH):
            orig = path.read_bytes()
            b = bytearray(orig)
            b[5] ^= 0x01
            path.write_bytes(bytes(b))
            self.assertEqual(self.check(), ("MXM_R1_PREREG_SHA_MISMATCH", 10))
            path.write_bytes(orig)
        self.assertEqual(self.check(), (None, 0))
        self.pp.unlink()
        self.assertEqual(self.check(), ("MXM_R1_PREREG_MISSING", 10))

    def test_config_seed_change_detected(self):
        new, a1 = self.rewrite_base(lambda c: c["bootstrap"].__setitem__("seed", 20261230))
        self.assertEqual(self.check(), ("MXM_R1_CONFIG_SHA_MISMATCH", 10))                     # sha pin
        self.assertEqual(self.check(config_sha=new, config_a1_sha=a1), ("MXM_R1_CONFIG_INCOHERENT", 10))
        self.assertEqual(self.detail(config_sha=new, config_a1_sha=a1), "MXM_R1_CONFIG_INCOHERENT:bootstrap.seed")

    def test_config_params_coherence(self):
        cases = ((lambda c: c["bootstrap"].__setitem__("B", 1000), "bootstrap.B"),
                 (lambda c: c["bh"].__setitem__("q", 0.20), "bh.q"),
                 (lambda c: c["bh"].__setitem__("m", 51), "bh.m"),
                 (lambda c: c["prereg"].__setitem__("sha256", "0" * 64), "prereg.sha256"))
        for mutate, key in cases:
            shutil.rmtree(self.tmp, ignore_errors=True)
            self.root, self.shas = FX.real_prereg_tree(self.tmp)
            new, a1 = self.rewrite_base(mutate)
            self.assertEqual(self.detail(config_sha=new, config_a1_sha=a1), "MXM_R1_CONFIG_INCOHERENT:" + key)
        shutil.rmtree(self.tmp, ignore_errors=True)
        self.root, self.shas = FX.real_prereg_tree(self.tmp)
        self.assertEqual(self.check(config_sha=""), ("MXM_R1_CONFIG_SHA_PIN_UNSET", 10))
        self.assertEqual(self.check(config_a1_sha=""), ("MXM_R1_CONFIG_SHA_PIN_UNSET", 10))
        (self.root / K.PREREG_DIR / "quant-r1-unregistered-amendment.md").write_text("x")
        self.assertEqual(self.check(), ("MXM_R1_PREREG_UNREGISTERED_AMENDMENT", 10))

    def test_config_a1_coherence(self):
        """A1: wrong m (54 instead of 63), wrong H9 mirror list, shifted disjoint window, wrong base chain -> exit 10."""
        def h9_items(c):
            c["delta"]["add_configurations"]["H9"]["items"][0]["mirror_of"] = "H1.L72.U.H4"
        cases = ((lambda c: c["delta"]["bh"].__setitem__("m", 54), "delta.bh.m"),
                 (h9_items, "delta.add_configurations.H9.items"),
                 (lambda c: c["delta"]["windows"]["H9_confirmatory_DISJOINT"].__setitem__("to_exclusive_utc",
                                                                                         "2025-03-01T00:00:00Z"),
                  "delta.windows.H9_confirmatory_DISJOINT.to_exclusive_utc"),
                 (lambda c: c["base"].__setitem__("sha256", "0" * 64), "base.sha256"))
        for mutate, key in cases:
            shutil.rmtree(self.tmp, ignore_errors=True)
            self.root, self.shas = FX.real_prereg_tree(self.tmp)
            a1 = FX.rewrite_json(self.root, K.CONFIG_A1_PATH, mutate)
            self.assertEqual(self.check(config_a1_sha=a1), ("MXM_R1_CONFIG_INCOHERENT", 10))
            self.assertEqual(self.detail(config_a1_sha=a1), "MXM_R1_CONFIG_INCOHERENT:" + key)

    def _real(self):
        return (json.loads((self.root / K.CONFIG_PATH).read_text()), json.loads((self.root / K.CONFIG_A1_PATH).read_text()))

    def test_expansion_104_ids(self):
        """SCHEMA.md sections 2/5/6: base (54) + A1 H9 (9) + A2 (43) - A3 removals (2) = exactly 104 ids, SCHEMA order,
        waves W0 60 / A2-1 16 / A2-2 22 / A2-3 6 (A3 id_wave, H2.L24.{H} alias)."""
        base, a1 = self._real()
        a2 = json.loads((self.root / K.CONFIG_A2_PATH).read_text())
        a3 = json.loads((self.root / K.CONFIG_A3_PATH).read_text())
        try:
            fin = PR.expand_final(base, a1, a2, a3)
            PR.verify_final(fin)
        except R1Error as e:
            self.fail(e.message)
        ids = [c["configId"] for c in fin]
        self.assertEqual(len(ids), 104)
        self.assertEqual(len(set(ids)), 104)
        self.assertEqual(tuple(ids), K.FINAL_IDS)
        self.assertEqual(ids[:63], [x[0] for x in EXPECTED_BASE] + [x[0] for x in EXPECTED_H9])
        self.assertEqual([c["descriptiveId"] for c in fin[:54]], [x[1] for x in EXPECTED_BASE])
        self.assertEqual([(c["mirrorDescriptiveId"], c["mirrorOf"], c["sign"]) for c in fin[54:63]],
                         [(x[1], x[2], -1) for x in EXPECTED_H9])
        self.assertNotIn("H13.TOM.D1", ids)
        self.assertNotIn("H13.DOW.FRI.D1", ids)
        by_wave = {}
        for c in fin:
            by_wave.setdefault(c["wave"], []).append(c["configId"])
        self.assertEqual({w: len(v) for w, v in by_wave.items()}, {"W0": 60, "A2-1": 16, "A2-2": 22, "A2-3": 6})
        self.assertEqual(set(by_wave), set(EXPECTED_WAVES))
        for w, v in EXPECTED_WAVES.items():
            self.assertEqual(sorted(by_wave[w]), sorted(v), w)
            self.assertEqual(sorted(K.wave_ids(w)), sorted(v), w)          # the job's own wave table
        self.assertEqual(set(ids), set().union(*[set(v) for v in EXPECTED_WAVES.values()]))
        self.assertEqual(sorted({c["hypothesis"] for c in fin if c["contaminated"]}), ["H11", "H12", "H14", "H9"])
        job = {c["configId"]: c for c in K.CONFIGS}
        self.assertEqual((job["H1.10"]["L"], job["H1.10"]["med"], job["H1.10"]["H"]), (72, "MED_c", 4))
        self.assertEqual((job["H6.04"]["kappa"], job["H6.04"]["H"]), (-1, 4))
        exp = PR.expand(base, a1)
        # a changed parameter list in the grouped config => exit 10 (expansion no longer matches what the job computes)
        b2 = copy.deepcopy(base)
        b2["configurations"]["H1"]["L"] = [24, 120, 72]
        self.assertEqual(code_of(lambda: PR.verify_expansion(PR.expand(b2, a1))), ("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10))
        b3 = copy.deepcopy(base)
        b3["configurations"]["H3"]["n"] = 8
        self.assertEqual(code_of(lambda: PR.expand(b3, a1)), ("MXM_R1_CONFIG_EXPANSION_MISMATCH", 10))

    def test_config_unknown_key_exits_10(self):
        cases = ((K.CONFIG_PATH, lambda c: c.__setitem__("configs", [])),
                 (K.CONFIG_PATH, lambda c: c.__setitem__("preregSha256", K.PREREG_SHA256)),
                 (K.CONFIG_PATH, lambda c: c["configurations"]["H2"].__setitem__("L", [24])),
                 (K.CONFIG_PATH, lambda c: c["configurations"].__setitem__("H10", {"H": ["H4"], "n": 1})),
                 (K.CONFIG_A1_PATH, lambda c: c.__setitem__("extra", 1)))
        for rel, mutate in cases:
            shutil.rmtree(self.tmp, ignore_errors=True)
            self.root, self.shas = FX.real_prereg_tree(self.tmp)
            if rel == K.CONFIG_PATH:
                new, a1 = self.rewrite_base(mutate)
                res = self.check(config_sha=new, config_a1_sha=a1)
            else:
                res = self.check(config_a1_sha=FX.rewrite_json(self.root, rel, mutate))
            self.assertEqual(res, ("MXM_R1_CONFIG_UNKNOWN_KEY", 10))

    def test_real_config_fail_closed_until_quant_files_land(self):
        # The job READS QUANT's files from the repo (never vendored): absent => exit 10, present => must match the pins.
        res = code_of(lambda: PR.check(ROOT))
        if not (ROOT / K.PREREG_PATH).is_file():
            self.assertEqual(res, ("MXM_R1_PREREG_MISSING", 10))
        else:
            self.assertEqual(res, (None, 0))                  # QUANT's committed files (#1315) pass exactly as pinned


# ------------------------------------------------------------------------------------------------ loader / OOS (exit 13, 12)
def _s1_lines(extra):
    head = "symbol,open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c,bid_ticks,ask_ticks"
    rows = []
    t = K.DEV_UNTIL_MS - 5 * K.HOUR_MS
    while t < K.DEV_UNTIL_MS:
        rows.append("EURUSD,%d,1.1,1.2,1.0,1.1,1.1002,1.2002,1.0002,1.1002,5,5" % t)
        t += K.HOUR_MS
    return [head] + rows + extra


class LoaderTests(unittest.TestCase):
    def loaded(self, ld, lines):
        """Loads + builds; any R1 exit here (an OOS row reaching parsing or the second pass) is a test FAILURE, not an error."""
        try:
            ld.add_lines(lines, "S1")
            return ld.build()
        except R1Error as e:
            self.fail("loader raised %s (exit %d) on an OOS-only input" % (e.message, e.exit_code))

    def test_oos_row_after_filter_exits_13(self):
        ld = Loader()
        bars = self.loaded(ld, _s1_lines(["EURUSD,%d,1.1,1.2,1.0,1.1,1.1002,1.2002,1.0002,1.1002,5,5"
                                          % (K.DEV_UNTIL_MS + k * K.HOUR_MS) for k in range(4)]))
        self.assertEqual(ld.counters["oos_rows_dropped_at_load"], 4)
        self.assertEqual(ld.counters["oos_rows_seen"], 0)
        self.assertTrue(all(r[0] < K.DEV_UNTIL_MS for r in bars["EURUSD"]))
        ld.raw["EURUSD"][K.DEV_UNTIL_MS] = ([1.0] * 8, "S1")     # a row that slipped past the filter
        self.assertEqual(code_of(ld.second_pass), ("MXM_R1_OOS_ROW_SEEN", 13))

    def test_oos_values_never_parsed(self):
        ld = Loader()
        sentinel = ",".join([FX.SENTINEL] * 8)
        self.loaded(ld, _s1_lines(["EURUSD,%d,%s,0,0" % (K.DEV_UNTIL_MS + k * K.HOUR_MS, sentinel) for k in range(3)]))
        self.assertEqual(ld.counters["oos_rows_dropped_at_load"], 3)
        ld2 = Loader()   # the same SENTINEL inside the window must fail loudly (proves the sentinel would be detected)
        self.assertEqual(code_of(lambda: ld2.add_lines(_s1_lines(["EURUSD,%d,%s,0,0" % (K.DEV_UNTIL_MS - 6 * K.HOUR_MS, sentinel)]), "S1"))[1], 20)   # decode error = internal

    def test_oos_boundary_exact(self):
        ld = Loader()
        bars = self.loaded(ld, _s1_lines(["EURUSD,%d,1.1,1.2,1.0,1.1,1.1002,1.2002,1.0002,1.1002,5,5" % K.DEV_UNTIL_MS]))
        self.assertEqual(ld.counters["oos_rows_dropped_at_load"], 1)
        self.assertEqual(bars["EURUSD"][-1][0], K.DEV_UNTIL_MS - K.HOUR_MS)   # last Dev bar kept

    def test_s5_lookback_used_for_first_dev_day(self):
        p = shared_panel()
        raw = to_mid_rows(syn_bars())
        t = K.DEV_FROM_MS + 4 * K.HOUR_MS
        for sym in ("EURUSD", "AUDUSD"):
            rows = raw[sym]
            closes = [r[4] for r in rows]
            n = [r[0] + K.HOUR_MS for r in rows].index(t) + 1
            ref = CF.norm_return(closes, n, 240)
            self.assertIsNotNone(ref)
            self.assertIsNotNone(p.base(sym, t)["z240"])
            self.assertAlmostEqual(p.base(sym, t)["z240"], ref, delta=1e-7)    # custody quotes carry 5-6 decimals
        self.assertGreater(_SHARED["loader"].counters["s5_lookback_rows_used"], 0)
        ld = Loader()   # an S5 row inside Dev is a plan violation (exit 12)
        bad = ["open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c", "%d,1,1,1,1,1,1,1,1" % K.DEV_FROM_MS]
        self.assertEqual(code_of(lambda: ld.add_lines(bad, "S5", "EURUSD")), ("MXM_R1_PLAN_S5_OUTSIDE_LOOKBACK", 12))


# ------------------------------------------------------------------------------------------------ pins / plan (exit 11, 12)
def _good_metadata():
    heads = dict(PN.BRANCH_PINS)
    arts = {}
    for pins in (PN.SUPPLEMENTAL_PINS, PN.S5_PINS):
        for rid, (aid, dg) in pins.items():
            arts[rid] = [{"id": aid, "name": K.COLLECTION_ARTIFACT_NAME, "digest": "sha256:" + dg, "expired": False}]
    return heads, arts


class PinsTests(unittest.TestCase):
    def test_oos_run_forbidden_exits_12(self):
        PN.check_plan(PN.expected_plan())
        plan = PN.expected_plan()
        plan["supplementalDevCollectionRunIds"] = plan["supplementalDevCollectionRunIds"] + [K.OOS_RUN_ID]
        self.assertEqual(code_of(lambda: PN.check_plan(plan)), ("MXM_R1_OOS_RUN_FORBIDDEN", 12))
        plan2 = dict(PN.expected_plan(), source={"collectionRunIds": [K.OOS_RUN_ID]})
        self.assertEqual(code_of(lambda: PN.check_plan(plan2)), ("MXM_R1_OOS_RUN_FORBIDDEN", 12))
        plan3 = dict(PN.expected_plan(), warmupPrefixDevCollectionRunIds=["51980672310"])
        self.assertEqual(code_of(lambda: PN.check_plan(plan3))[1], 12)

    def test_pin_mismatch_before_decrypt(self):
        tmp = Path(tempfile.mkdtemp())
        try:
            root, kw = FX.real_prereg_tree(tmp / "repo")
            calls = []

            def run(heads, arts):
                return code_of(lambda: CLI.prepare(tmp / "work", PN.expected_plan(), fetch=lambda: (heads, arts),
                                                   decrypt=lambda w, p: calls.append(1), prereg_kw=kw, root=root))
            heads, arts = _good_metadata()
            moved = dict(heads)
            moved[next(iter(moved))] = "f" * 40
            self.assertEqual(run(moved, arts), ("MXM_R1_PIN_MISMATCH", 11))
            bad = copy.deepcopy(arts)
            bad["52003401235"][0]["digest"] = "sha256:" + "0" * 64
            self.assertEqual(run(heads, bad), ("MXM_R1_PIN_MISMATCH", 11))
            self.assertEqual(calls, [])                       # nothing decrypted
            self.assertEqual(run(heads, arts), (None, 0))
            self.assertEqual(calls, [1])
            self.assertEqual(json.loads((tmp / "work" / "r1-pins.json").read_text())["negativeControl"], "PASSED")
        finally:
            shutil.rmtree(tmp, ignore_errors=True)


# ------------------------------------------------------------------------------------------------ engine (Core ports, causality)
class EngineTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.p = shared_panel()

    def test_target_crossing_oos_is_missing(self):
        rows = []
        t = K.DEV_UNTIL_MS - 60 * K.HOUR_MS
        px = 1.0
        while t < K.DEV_UNTIL_MS + 8 * K.HOUR_MS:      # engine-level panel deliberately holding bars past the boundary
            px *= 1.0005
            rows.append((t, px, px * 1.001, px * 0.999, px, 1.0))
            t += K.HOUR_MS
        p = E.Panel({"EURUSD": rows})
        self.assertEqual(p.target("EURUSD", K.DEV_UNTIL_MS - 2 * K.HOUR_MS, 4)[4], "MISSING_OOS_BOUNDARY")
        self.assertEqual(p.target("EURUSD", K.DEV_UNTIL_MS - 4 * K.HOUR_MS, 4)[4], "MISSING_OOS_BOUNDARY")
        self.assertEqual(p.target("EURUSD", K.DEV_UNTIL_MS - 6 * K.HOUR_MS, 4)[4], "OK")

    def test_s5_target_exits_14(self):
        res = E.run(self.p, FAST, config_ids=["H1.03"], with_core_equivalent=False, with_costs=False)
        self.assertEqual(res["counters"]["s5_targets_evaluated"], 0)
        self.assertTrue(all(min(E.grid_times(h)) >= K.DEV_FROM_MS for h in K.HORIZONS))
        fake = dict(res, counters=dict(res["counters"], s5_targets_evaluated=3))
        with mock.patch.object(E, "run", return_value=fake):
            self.assertEqual(code_of(lambda: PL.evaluate_bars({}, {}, {}, META, FAST))[1], 14)

    def test_purge_embargo_boundaries(self):
        for H in K.HORIZONS:
            times = E.grid_times(H)
            emb = K.EMBARGO_H[H] * K.HOUR_MS
            for f in E.build_folds(H, times):
                self.assertTrue(f.train)
                self.assertLessEqual(max(f.train) + H * K.HOUR_MS, f.start - emb)
                purged = [t for t in times if K.DEV_FROM_MS <= t < f.start and t not in f.train]
                self.assertTrue(purged)
                self.assertTrue(all(t + H * K.HOUR_MS > f.start - emb for t in purged))

    def test_train_excludes_test_month(self):
        for H in K.HORIZONS:
            for f in E.build_folds(H, E.grid_times(H)):
                self.assertFalse(set(f.train) & set(f.test))
                self.assertTrue(all(t < f.start for t in f.train))
                self.assertTrue(all(f.start <= t < f.end for t in f.test))
                self.assertGreaterEqual(min(f.train), K.DEV_FROM_MS)

    def test_spearman_ties_average_ranks(self):
        xs = [1.0, 1.0, 2.0, 3.0, 3.0, 3.0, 0.5]
        ys = [0.2, 0.1, 0.4, 0.3, 0.9, 0.5, 0.0]
        self.assertEqual(CF.average_ranks(xs), [2.5, 2.5, 4.0, 6.0, 6.0, 6.0, 1.0])
        ref = statistics.correlation([2.5, 2.5, 4.0, 6.0, 6.0, 6.0, 1.0], [3.0, 2.0, 5.0, 4.0, 7.0, 6.0, 1.0])
        self.assertAlmostEqual(CF.spearman(xs, ys), ref, delta=1e-12)

    def test_sigma_matches_core_reference(self):
        closes = [100.0, 101.0, 100.5, 102.0, 101.0, 101.7, 99.9]
        rets = [closes[i] / closes[i - 1] - 1.0 for i in range(1, len(closes))]
        self.assertAlmostEqual(CF.return_std(closes, len(closes), 24), statistics.stdev(rets), delta=1e-12)
        self.assertAlmostEqual(CF.return_std(closes, len(closes), 3), statistics.stdev(rets[-3:]), delta=1e-12)
        self.assertEqual(CF.return_std([5.0] * 30, 30, 24), 1e-5)       # floor
        self.assertEqual(CF.return_std([5.0, 5.1], 2, 24), 1e-4)        # count < 2

    def test_donchian_matches_core_reference(self):
        h = [10.0, 11.0, 12.0, 11.5]
        lo = [9.0, 9.5, 10.0, 10.5]
        c = [9.5, 10.5, 11.0, 11.0]
        self.assertAlmostEqual(CF.donchian(h, lo, c, 4, 4), 2.0 * (11.0 - 9.0) / 3.0 - 1.0, delta=1e-12)
        self.assertEqual(CF.donchian(h, lo, c[:3] + [20.0], 4, 4), 1.0)      # clamp
        self.assertEqual(CF.donchian(h, lo, c[:3] + [1.0], 4, 4), -1.0)
        self.assertEqual(CF.donchian([1.0] * 4, [1.0] * 4, [1.0] * 4, 4, 4), 0.0)   # span <= 1e-8
        self.assertIsNone(CF.donchian(h, lo, c, 3, 4))

    def test_xs_median_fresh_only(self):
        raw = to_mid_rows(syn_bars())
        t = K.DEV_FROM_MS + 30 * K.DAY_MS + 8 * K.HOUR_MS
        raw["AUDUSD"] = [r for r in raw["AUDUSD"] if r[0] + K.HOUR_MS != t]     # AUDUSD stale at t
        p = E.Panel(raw)
        cfg = next(c for c in K.CONFIGS if c["configId"] == "H1.01")
        sig = E.signals_at(p, cfg, t)
        self.assertNotIn("AUDUSD", sig)
        z = {s: p.base(s, t)["z24"] for s in p.symbols if p.base(s, t) is not None and p.base(s, t)["z24"] is not None}
        self.assertNotIn("AUDUSD", z)
        med = CF.median(list(z.values()))
        for s, v in sig.items():
            self.assertAlmostEqual(v, z[s] - med, delta=1e-12)

    def test_c2_lookahead_perturbation_future(self):
        ctx = E.Ctx(self.p, FAST)
        for cid in ("H1.01", "H3.03", "H4.02", "H6.02"):
            cfg = next(c for c in K.CONFIGS if c["configId"] == cid)
            folds = E.build_folds(cfg["H"], ctx.times[cfg["H"]])
            self.assertTrue(E.c2_check(ctx, cfg, folds, [{} for _ in folds]), cid)
        orig = E.Panel.base          # the detector itself must catch a signal reading bar t+1

        def peek(self_, s, t):
            return orig(self_, s, t + K.HOUR_MS)
        cfg = next(c for c in K.CONFIGS if c["configId"] == "H3.01")
        folds = E.build_folds(4, ctx.times[4])
        with mock.patch.object(E.Panel, "base", peek):
            ctx2 = E.Ctx(E.Panel(_SHARED["bars"]), FAST)
            self.assertFalse(E.c2_check(ctx2, cfg, folds, [{} for _ in folds]))

    def test_h8_pending_not_computed(self):
        terms = {s: {"LongSwap": -5.0, "ShortSwap": 2.0} for s in self.p.symbols}
        res = E.run(self.p, FAST, config_ids=["H8.01", "H8.02", "H8.03"], terms_current=terms,
                    with_core_equivalent=False, with_costs=False)
        for r in res["configRecords"]:
            self.assertEqual(r["status"], K.PENDING)
            self.assertEqual(r["pOneSided"], 1.0)
            self.assertIsNone(r["icRealized"])
        self.assertTrue(all(f["status"] == K.PENDING and f["icRealized"] is None for f in res["foldRecords"]))
        self.assertTrue(all(c["status"] == K.PENDING and c["n"] == 0 for c in res["cellRecords"]))

    def test_swap_pending_without_d13(self):
        terms = {s: {"LongSwap": -5.0, "ShortSwap": 2.0} for s in self.p.symbols}
        cells = E.cost_cells(E.Ctx(self.p, FAST, terms_current=terms))
        self.assertTrue(cells)
        for c in cells:
            for side in ("long", "short"):
                self.assertEqual(c["swapSignedBps"][side]["status"], K.PENDING)
                self.assertIsNone(c["swapSignedBps"][side]["p50"])
            self.assertEqual(c["commissionBps"]["status"], K.PENDING)

    def test_pending_never_unknown(self):
        res = E.run(self.p, FAST, config_ids=["H1.03", "H8.03"], with_core_equivalent=False)
        doc = {k: res[k] for k in ("configRecords", "foldRecords", "cellRecords", "costCells")}
        self.assertTrue(AC._pending_never_unknown(doc))
        bad = copy.deepcopy(doc)
        bad["configRecords"][0]["monetizable"]["swapStatus"] = "UNKNOWN"
        self.assertFalse(AC._pending_never_unknown(bad))
        checks = {k: True for k in LG.ACCEPTANCE_CHECKS}
        checks["pendingNeverUnknown"] = False
        self.assertEqual(AC.exit_for({"checks": checks, "pass": False}), (5, "MXM_R1_ACCEPTANCE_FAILED"))

    def test_determinism_rerun_identical(self):
        ids = ("H1.03", "H3.01")
        a = E.run(E.Panel(_SHARED["bars"]), FAST, config_ids=ids, with_core_equivalent=False, with_costs=False)
        b = E.run(E.Panel(_SHARED["bars"]), FAST, config_ids=ids, with_core_equivalent=False, with_costs=False)
        self.assertEqual(PL.subset_sha(a, ids), PL.subset_sha(b, ids))
        checks = {k: True for k in LG.ACCEPTANCE_CHECKS}
        checks["determinismPass"] = False
        self.assertEqual(AC.exit_for({"checks": checks, "pass": False}), (18, "MXM_R1_DETERMINISM_FAILED"))

    def test_pcg64_frozen_vectors(self):
        g = generator(20261231, 0)
        self.assertEqual([g.next_uint64() for _ in range(3)], [7584072395078692958, 3175191020792018829, 16972028595927706776])
        g = generator(20261231, 53)
        self.assertEqual([g.next_uint64() for _ in range(2)], [11972485918280754547, 309517806603875262])
        self.assertEqual(generator(20261231, 7).integer(1000), 230)


# ------------------------------------------------------------------------------------------------ full pipeline + leak guard
class FullPipelineTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.err, cls.doc, cls.code = shared_full()

    def ok_doc(self):
        self.assertIsNone(self.err)
        self.assertEqual(self.code, 0)
        return copy.deepcopy(self.doc)

    def leak(self, doc):
        return code_of(lambda: LG.guard_document(doc))

    def test_full_pipeline_accepts(self):
        doc = self.ok_doc()
        self.assertTrue(doc["acceptance"]["pass"])
        self.assertEqual(AC.compute(doc, SYN_PREREG_SHA, SYN_CONFIG_SHA), doc["acceptance"])
        self.assertEqual(doc["counters"]["oos_rows_seen"], 0)
        self.assertGreater(doc["counters"]["oos_rows_dropped_at_load"], 0)

    def test_leak_unknown_key(self):
        doc = self.ok_doc()
        d1 = copy.deepcopy(doc)
        d1["configRecords"][0]["icDaily"] = 0.1
        self.assertEqual(self.leak(d1), ("MXM_R1_LEAK_UNKNOWN_KEY", 16))
        d2 = copy.deepcopy(doc)
        d2["configRecords"][0]["icSeries"] = [0.1, 0.2]
        self.assertEqual(self.leak(d2)[1], 16)
        d3 = copy.deepcopy(doc)
        d3["extra"] = 1
        self.assertEqual(self.leak(d3)[1], 16)

    def test_leak_array_too_long(self):
        doc = self.ok_doc()
        d1 = copy.deepcopy(doc)
        d1["amendments"] = [{"path": "quant-r1-a.md", "sha256": "0" * 64}] * 2053
        self.assertEqual(self.leak(d1), ("MXM_R1_LEAK_ARRAY_TOO_LONG", 16))
        d2 = copy.deepcopy(doc)
        d2["foldRecords"][0]["icSeries"] = [0.01] * 20
        self.assertEqual(self.leak(d2), ("MXM_R1_LEAK_FORBIDDEN_KEY", 16))
        d3 = copy.deepcopy(doc)
        d3["foldRecords"] = d3["foldRecords"] + d3["foldRecords"][:1]
        self.assertEqual(self.leak(d3), ("MXM_R1_LEAK_RECORD_COUNT", 16))

    def test_cell_low_n_suppressed(self):
        doc = self.ok_doc()
        low = [i for i, c in enumerate(doc["cellRecords"]) if c["status"] == K.SUPPRESSED]
        self.assertTrue(low)
        for i in low:
            self.assertLess(doc["cellRecords"][i]["n"], K.MIN_N_CELL_IC)
            self.assertIsNone(doc["cellRecords"][i]["icPooledSymbol"])
        d1 = copy.deepcopy(doc)
        d1["cellRecords"][low[0]]["status"] = K.OK
        d1["cellRecords"][low[0]]["icPooledSymbol"] = 0.05
        self.assertEqual(self.leak(d1), ("MXM_R1_LEAK_SUPPRESSION", 16))
        d2 = copy.deepcopy(doc)
        d2["cellRecords"][low[0]]["icPooledSymbol"] = 0.05
        self.assertEqual(self.leak(d2), ("MXM_R1_LEAK_SUPPRESSION", 16))

    def test_cost_quantiles_only_p10_p50_p90(self):
        doc = self.ok_doc()
        for c in doc["costCells"]:
            for comp in ("spreadBps", "commissionBps", "slippageBps"):
                self.assertEqual(set(c[comp]), {"p10", "p50", "p90", "n", "status"})
        d1 = copy.deepcopy(doc)
        d1["costCells"][0]["spreadBps"]["p01"] = 0.1
        self.assertEqual(self.leak(d1), ("MXM_R1_LEAK_FORBIDDEN_KEY", 16))
        d2 = copy.deepcopy(doc)
        d2["costCells"][0]["spreadBps"]["p75"] = 0.1
        self.assertEqual(self.leak(d2), ("MXM_R1_LEAK_UNKNOWN_KEY", 16))

    def test_fold_enum_monthly_only(self):
        doc = self.ok_doc()
        self.assertEqual({f["fold"] for f in doc["foldRecords"]}, set(K.FOLD_LABELS))
        d1 = copy.deepcopy(doc)
        d1["foldRecords"][0]["fold"] = "2024-12-03"
        self.assertEqual(self.leak(d1)[1], 16)

    def test_missing_config_exits_17(self):
        doc = self.ok_doc()
        self.assertEqual([r["configId"] for r in doc["configRecords"]], list(K.ALL_CONFIG_IDS))
        d1 = copy.deepcopy(doc)
        d1["configRecords"] = [r for r in d1["configRecords"] if r["configId"] != "H7.03"]
        self.assertEqual(code_of(lambda: LG.validate(d1)), ("MXM_R1_CONFIG_MISSING_IN_OUTPUT", 17))

    def test_bh_family_54(self):
        """Spec M19 (updated to A2/A3): the 3 H8 ids stay INSIDE the single final family (p = 1 while pending)."""
        configs = [E.placeholder_record(c) for c in K.FINAL_IDS]
        for r in configs:
            if r["configId"] in K.PENDING_CONFIG_IDS:
                r["status"] = K.PENDING
        pvals = {c: 0.001 * (i + 1) for i, c in enumerate(K.FINAL_IDS) if c not in K.PENDING_CONFIG_IDS}
        for r in configs:
            if r["configId"] in pvals:
                r["status"], r["pOneSided"] = K.OK, pvals[r["configId"]]
        bh = E.bh_block(configs, dict(pvals), set(K.WAVES), 0.10)
        self.assertEqual((bh["m"], bh["final"]), (104, True))
        want = ST.bh_qvalues([pvals.get(c, 1.0) for c in K.FINAL_IDS])
        got = {r["configId"]: r["qBh"] for r in configs}
        for c, q in zip(K.FINAL_IDS, want):
            if c in pvals:
                self.assertAlmostEqual(got[c], q, places=6)
        for c in K.PENDING_CONFIG_IDS:
            r = next(x for x in configs if x["configId"] == c)
            self.assertEqual((r["pOneSided"], r["qBh"], r["bhPass"]), (1.0, None, False))

    def _write_tree(self, doc, tree: Path):
        (tree / "public").mkdir(parents=True)
        CLI.write_json(tree / CLI.AGG_REL, doc)
        info = LG.guard_document(doc)
        rc = PL.receipt(doc, CLI.sha256_file(tree / CLI.AGG_REL), {"S1": {"files": 1}}, {"gitHeadCommit": "c" * 40},
                        "f" * 64, info)
        CLI.write_json(tree / CLI.RECEIPT_REL, rc)
        (tree / "revision.txt").write_text("c" * 40 + "\n")
        lines = ["%s  ./%s" % (CLI.sha256_file(tree / rel), rel) for rel in sorted(["public/r1_receipt.json",
                                                                                   "public/r1_signal_aggregates.json",
                                                                                   "revision.txt"])]
        (tree / "SHA256SUMS").write_text("\n".join(lines) + "\n")

    def test_check_tree_rejects_acceptance_false(self):
        doc = self.ok_doc()
        tmp = Path(tempfile.mkdtemp())
        try:
            good = tmp / "good"
            self._write_tree(doc, good)
            self.assertEqual(CLI.check_tree(good, SYN_PREREG_SHA, SYN_CONFIG_SHA), 0)
            bad_doc = copy.deepcopy(doc)
            bad_doc["provenance"]["gitHeadCommit"] = ""
            bad_doc["acceptance"] = AC.compute(bad_doc, SYN_PREREG_SHA, SYN_CONFIG_SHA)
            self.assertFalse(bad_doc["acceptance"]["pass"])
            bad = tmp / "bad"
            self._write_tree(bad_doc, bad)
            # AUDITOR m-7: the empty provenance commit no longer matches revision.txt -> caught first (exit 15)
            self.assertEqual(code_of(lambda: CLI.check_tree(bad, SYN_PREREG_SHA, SYN_CONFIG_SHA)), ("MXM_R1_VALIDATION_REVISION", 15))
            self.assertFalse(bad.exists())                  # tree deleted
            bad2_doc = copy.deepcopy(doc)                   # acceptance false with an intact revision binding -> exit 5
            bad2_doc["acceptance"] = dict(doc["acceptance"], **{"pass": False})
            bad2 = tmp / "bad2"
            self._write_tree(bad2_doc, bad2)
            with mock.patch.object(AC, "compute", lambda *a, **k: bad2_doc["acceptance"]):
                self.assertEqual(code_of(lambda: CLI.check_tree(bad2, SYN_PREREG_SHA, SYN_CONFIG_SHA)), ("MXM_R1_ACCEPTANCE_FAILED", 5))
            self.assertFalse(bad2.exists())
            extra = tmp / "extra"
            self._write_tree(doc, extra)
            (extra / "public" / "bars.csv").write_text("x")
            self.assertEqual(code_of(lambda: CLI.check_tree(extra, SYN_PREREG_SHA, SYN_CONFIG_SHA))[1], 16)
            self.assertFalse(extra.exists())
        finally:
            shutil.rmtree(tmp, ignore_errors=True)


# ------------------------------------------------------------------------------------------------ Amendment A1 (H9, disjoint window, SE/power)
class A1Tests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.err, cls.doc, cls.code = shared_full()

    def ok_doc(self):
        self.assertIsNone(self.err)
        self.assertEqual(self.code, 0)
        return copy.deepcopy(self.doc)

    def h9(self, doc):
        return [r for r in doc["configRecords"] if r["configId"] in K.H9_CONFIG_IDS]

    def test_bh_family_104(self):
        doc = self.ok_doc()
        self.assertEqual(doc["bh"], {"m": 104, "q": 0.10, "runKind": "INTERIM", "final": False, "wavesEvaluated": ["W0"]})
        self.assertEqual(K.BH_M_FINAL, 104)
        self.assertTrue(doc["acceptance"]["checks"]["bhInterimNoVerdict"])
        self.assertEqual(len(doc["configRecords"]), 104)
        configs = [E.placeholder_record(c) for c in K.FINAL_IDS]
        pv = {c: 0.0005 * (i + 1) for i, c in enumerate(K.FINAL_IDS)}
        for r in configs:
            r["status"], r["pOneSided"] = K.OK, pv[r["configId"]]
        E.bh_block(configs, pv, set(K.WAVES), 0.10)
        want = ST.bh_qvalues([pv[c] for c in K.FINAL_IDS])           # ONE family over all 104
        self.assertEqual([r["qBh"] for r in configs], [round(q, 6) for q in want])
        d1 = copy.deepcopy(doc)
        d1["bh"]["m"] = 63
        acc = AC.compute(d1, SYN_PREREG_SHA, SYN_CONFIG_SHA)
        self.assertFalse(acc["checks"]["bhInterimNoVerdict"])
        self.assertEqual(AC.exit_for(acc)[0], 5)

    def test_w0_run_interim_only_its_60_ids(self):
        doc = self.ok_doc()
        ev = [r["configId"] for r in doc["configRecords"] if r["status"] != K.NOT_EVALUATED]
        self.assertEqual(sorted(ev), sorted(EXPECTED_WAVES["W0"]))
        self.assertEqual(len(ev), 60)
        for r in doc["configRecords"]:
            self.assertEqual(r["wave"], K.WAVE_OF[r["configId"]])
            self.assertIsNone(r["qBh"])                           # INTERIM: never a q-value / verdict
            self.assertFalse(r["bhPass"])
            if r["status"] == K.NOT_EVALUATED:
                self.assertEqual(r["pOneSided"], 1.0)
                self.assertEqual(set(r), set(LG.PLACEHOLDER_KEYS))
        self.assertEqual((doc["bh"]["runKind"], doc["bh"]["final"]), ("INTERIM", False))
        self.assertTrue(doc["acceptance"]["checks"]["configsAll"])
        d1 = copy.deepcopy(doc)
        r = next(x for x in d1["configRecords"] if x["status"] == K.NOT_EVALUATED)
        r["pOneSided"] = 0.01
        self.assertFalse(AC.compute(d1, SYN_PREREG_SHA, SYN_CONFIG_SHA)["checks"]["configsAll"])
        self.assertEqual(code_of(lambda: LG.validate(d1)), ("MXM_R1_VALIDATION_PLACEHOLDER", 15))
        for w in ("A4-9",):                                          # unknown wave: internal status, never a data claim
            self.assertEqual(code_of(lambda: E.run(shared_panel(), FAST, wave=w)), ("MXM_R1_INTERNAL_ERROR", 20))

    def test_final_bh_requires_all_waves(self):
        doc = self.ok_doc()
        self.assertFalse(AC.final_bh_allowed(["W0"]))
        self.assertFalse(AC.final_bh_allowed(["W0", "A2-1", "A2-2"]))
        self.assertTrue(AC.final_bh_allowed(K.WAVES))
        configs = [dict(r) for r in doc["configRecords"]]
        bh = E.bh_block(configs, {r["configId"]: r["pOneSided"] for r in configs}, {"W0", "A2-1", "A2-2"}, 0.10)
        self.assertEqual((bh["final"], bh["runKind"]), (False, "INTERIM"))
        self.assertTrue(all(r["qBh"] is None and r["bhPass"] is False for r in configs))
        d1 = copy.deepcopy(doc)                                      # a final BH claimed by a W0-only run
        d1["bh"].update(final=True, runKind="FINAL")
        ok = next(x for x in d1["configRecords"] if x["status"] == K.OK)
        ok["qBh"], ok["bhPass"] = 0.01, True
        self.assertFalse(AC.compute(d1, SYN_PREREG_SHA, SYN_CONFIG_SHA)["checks"]["bhInterimNoVerdict"])
        d2 = copy.deepcopy(doc)                                      # an interim run publishing a q-value
        next(x for x in d2["configRecords"] if x["status"] == K.OK)["qBh"] = 0.01
        self.assertEqual(code_of(lambda: LG.validate(d2)), ("MXM_R1_VALIDATION_INTERIM_VERDICT", 15))

    def test_contaminated_verdict_window(self):
        """H9, H11, H12, H14 are contaminated: verdict ONLY on [2024-10-01, 2025-02-01); the rest is descriptive."""
        self.assertEqual(K.CONTAMINATED_HYPOTHESES, ("H9", "H11", "H12", "H14"))
        for c in K.FINAL_IDS:
            want = "DISJOINT_WINDOW_ONLY" if c.split(".")[0] in ("H9", "H11", "H12", "H14") else "FULL_WALK_FORWARD"
            self.assertEqual(K.verdict_window(c), want, c)
        doc = self.ok_doc()
        self.assertTrue(doc["acceptance"]["checks"]["contaminatedDisjointOnly"])
        for r in doc["configRecords"]:
            self.assertEqual(r["verdictWindow"], K.verdict_window(r["configId"]))
            if r["configId"].startswith("H9.") and r["status"] != K.NOT_EVALUATED:
                self.assertEqual(r["pSource"], "DISJOINT")
                self.assertEqual(r["disjoint"]["role"], "CONFIRMATORY")
                self.assertEqual(r["overlap"]["role"], "DESCRIPTIVE")
        self.assertEqual((K.DISJOINT_FROM_MS, K.DISJOINT_TO_MS), (1_727_740_800_000, 1_738_368_000_000))
        d1 = copy.deepcopy(doc)
        next(x for x in d1["configRecords"] if x["configId"] == "H14.C1.H4")["verdictWindow"] = "FULL_WALK_FORWARD"
        self.assertFalse(AC.compute(d1, SYN_PREREG_SHA, SYN_CONFIG_SHA)["checks"]["contaminatedDisjointOnly"])

    def test_h9_is_negation_of_mirror(self):
        from research.r1_signal import h9 as H9
        p = shared_panel()
        ctx = E.Ctx(p, FAST, None)
        checked = 0
        for cfg in K.H9_CONFIGS:
            mirror = H9.BASE_BY_ID[cfg["mirrorOf"]]
            for t in [x for x in ctx.times[cfg["H"]] if K.DISJOINT_FROM_MS <= x < K.DISJOINT_TO_MS][:3]:
                base = E.signals_at(p, mirror, t)
                neg = H9.h9_signals(p, cfg, t)
                self.assertEqual(set(base), set(neg))
                for s, v in base.items():
                    self.assertEqual(neg[s], -v)
                    checked += 1 if v != 0 else 0
        self.assertGreater(checked, 0)
        doc = self.ok_doc()
        self.assertTrue(doc["acceptance"]["checks"]["a1H9MirrorNegation"])
        by = {r["configId"]: r for r in doc["configRecords"]}
        for cfg in K.H9_CONFIGS:
            h, m = by[cfg["configId"]], by[cfg["mirrorOf"]]
            if h["disjoint"]["status"] == K.OK:
                self.assertAlmostEqual(h["disjoint"]["icMean"], -m["windowSplit"]["disjoint"]["icMean"], delta=2e-6)
        d1 = copy.deepcopy(doc)
        r = next(x for x in self.h9(d1) if x["disjoint"]["status"] == K.OK)
        r["disjoint"]["icMean"] = -r["disjoint"]["icMean"] + 0.01
        self.assertFalse(AC.compute(d1, SYN_PREREG_SHA, SYN_CONFIG_SHA)["checks"]["a1H9MirrorNegation"])

    def test_h9_target_inside_window(self):
        from research.r1_signal import h9 as H9
        a, b, h = K.DISJOINT_FROM_MS, K.DISJOINT_TO_MS, K.HOUR_MS
        self.assertTrue(H9.target_inside(a, a + 4 * h, 4, a, b))
        self.assertTrue(H9.target_inside(b - 4 * h, b, 4, a, b))
        self.assertFalse(H9.target_inside(b - 3 * h, b + h, 4, a, b))        # target spills into Feb 2025
        self.assertFalse(H9.target_inside(b - 24 * h + h, b + h, 24, a, b))
        self.assertFalse(H9.target_inside(b - 4 * h, b + h, 4, a, b))        # matured bar closes after the window
        self.assertFalse(H9.target_inside(a - h, a + 3 * h, 4, a, b))
        ctx = E.Ctx(shared_panel(), FAST, None)
        cfg = K.H9_CONFIGS[0]
        rows = H9.window_rows(ctx, lambda t: H9.h9_signals(ctx.panel, cfg, t), cfg["H"], a, b)
        self.assertTrue(rows)
        for t, rr in rows:
            self.assertLessEqual(t + cfg["H"] * h, b)
            for r in rr:
                self.assertLessEqual(r[2][3], b)

    def test_h9_verdict_only_disjoint(self):
        doc = self.ok_doc()
        self.assertTrue(doc["acceptance"]["checks"]["a1VerdictInputsDisjoint"])
        for r in self.h9(doc):
            self.assertEqual(r["pSource"], "DISJOINT")
            self.assertEqual(r["disjoint"]["role"], "CONFIRMATORY")
            self.assertEqual(r["overlap"]["role"], "DESCRIPTIVE")
            self.assertNotIn("power", r["overlap"])
            self.assertNotIn("minNMet", r["overlap"])
            exp = r["disjoint"]["pOneSided"] if r["disjoint"]["status"] == K.OK else 1.0
            self.assertEqual(r["pOneSided"], exp)
            self.assertEqual([m["month"] for m in r["disjoint"]["months"]], list(K.DISJOINT_MONTHS))
            self.assertEqual([m["month"] for m in r["overlap"]["months"]], list(K.OVERLAP_MONTHS))
        ok = [r for r in self.h9(doc) if r["disjoint"]["status"] == K.OK and r["overlap"]["status"] == K.OK
              and r["overlap"]["pOneSided"] != r["disjoint"]["pOneSided"]]
        self.assertTrue(ok)
        d1 = copy.deepcopy(doc)
        r = next(x for x in self.h9(d1) if x["configId"] == ok[0]["configId"])
        r["pOneSided"] = r["overlap"]["pOneSided"]                          # verdict taken from the descriptive window
        acc = AC.compute(d1, SYN_PREREG_SHA, SYN_CONFIG_SHA)
        self.assertFalse(acc["checks"]["a1VerdictInputsDisjoint"])
        self.assertEqual(AC.exit_for(acc)[0], 5)
        d2 = copy.deepcopy(doc)
        self.h9(d2)[0]["overlap"]["power"] = 0.5
        self.assertEqual(code_of(lambda: LG.guard_document(d2))[1], 16)

    def test_h9_se_and_power_published(self):
        from research.r1_signal import h9 as H9
        doc = self.ok_doc()
        self.assertTrue(doc["acceptance"]["checks"]["a1SePowerPublished"])
        n_ok = 0
        for r in self.h9(doc):
            d = r["disjoint"]
            for k in ("seBootstrap", "power", "thresholdIc", "minNMet"):
                self.assertIn(k, d)
            if d["status"] == K.OK:
                n_ok += 1
                se = d["seBootstrap"]
                self.assertGreater(se, 0)
                thr = max(Z_BH_M104 * se, 0.03 + 1.96 * se)   # R3: final bar m = 104
                self.assertAlmostEqual(d["thresholdIc"], thr, delta=2e-6)        # se is published rounded to 1e-6
                self.assertAlmostEqual(d["power"], 1 - statistics.NormalDist().cdf((thr - 0.05) / se), delta=1e-3)
        self.assertGreater(n_ok, 0)
        pw, thr = H9.power_t3(0.01)
        self.assertAlmostEqual(thr, 0.0496, places=9)
        self.assertAlmostEqual(pw, 1 - statistics.NormalDist().cdf(-0.04), places=9)
        for k in ("power", "seBootstrap"):
            d1 = copy.deepcopy(doc)
            del self.h9(d1)[0]["disjoint"][k]
            self.assertEqual(code_of(lambda: LG.validate(d1)), ("MXM_R1_VALIDATION_H9_KEYS", 15))


# ------------------------------------------------------------------------------------------------ workflow + diagnostic
def _step(text: str, name: str) -> str:
    i = text.index("- name: " + name)
    j = text.find("\n      - ", i + 1)
    return text[i: j if j > 0 else len(text)]


class WorkflowTests(unittest.TestCase):
    def test_workflow_valid_upload_success_only(self):
        wf = WORKFLOW.read_text(encoding="utf-8")
        valid = _step(wf, "Upload R1 VALID aggregates (job success only)")
        cond = re.search(r"if: (.+)", valid).group(1)
        self.assertTrue(cond.startswith("success() && "))
        self.assertIn("== 'r1_signal_aggregates'", cond)
        self.assertNotIn("always()", valid)
        self.assertIn("name: mxm-r1-signal-aggregates\n", valid)
        diag = _step(wf, "Upload R1 FAILED diagnostic (codes only, never a result)")
        self.assertIn("if: failure() && ", diag)
        self.assertIn("name: mxm-r1-signal-aggregates-FAILED-DIAGNOSTIC", diag)
        for m in re.finditer(r"- if: always\(\) && hashFiles\('evidence/unified-custody-evaluation/SHA256SUMS'\)[^\n]*", wf):
            self.assertIn("!= 'r1_signal_aggregates'", m.group(0))
        self.assertIn("check-tree --dir evidence/r1-signal-aggregates", wf)
        self.assertLess(wf.index("check-tree --dir evidence/r1-signal-aggregates"), wf.index("- name: Upload R1 VALID aggregates"))
        self.assertIn('"r1_signal_aggregates",', wf)

    def test_failed_diagnostic_codes_only(self):
        tmp = Path(tempfile.mkdtemp())
        try:
            (tmp / "codes").mkdir()
            (tmp / "codes" / "codes.txt").write_text("MXM_R1_LEAK_SIZE:aggregate\nEURUSD,1727740800000,1.0832\n"
                                                     "digest 9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08\n"
                                                     "MXM_R1_LEAK_SIZE\n")
            CLI.diagnostic(tmp / "codes", 16, tmp / "out")
            lines = (tmp / "out" / "codes.txt").read_text().splitlines()
            self.assertEqual(lines, ["MXM_R1_LEAK_SIZE", "evaluateStatus=16"])
            self.assertEqual(sorted(p.name for p in (tmp / "out").iterdir()), ["codes.txt"])
        finally:
            shutil.rmtree(tmp, ignore_errors=True)

    def test_loader_exception_is_internal_error_not_missing(self):
        """Permanent rule: a failure of OUR job (exception, timeout, download/decode error, upstream exit) maps to the
        explicit internal error (exit 20), never to a 'missing / absent / not provided' data label."""
        forbidden = re.compile(r"MISSING|ABSENT|NOT_PROVIDED|UNAVAILABLE|NO_DATA", re.I)
        tmp = Path(tempfile.mkdtemp())
        try:
            # (a) loader exception inside evaluate (e.g. I/O error / timeout while reading restored bars)
            for exc in (OSError("read failed"), TimeoutError(), RuntimeError("boom"), SystemExit("MXM_WAVE2_DOWNLOAD_FAILED")):
                cdir = tmp / ("c-" + type(exc).__name__)
                with mock.patch.object(CLI, "evaluate", side_effect=exc):
                    rc = CLI.main(["--codes-dir", str(cdir), "evaluate", "--work", str(tmp), "--out", str(tmp / "o")])
                self.assertEqual(rc, 20, type(exc).__name__)
                codes = (cdir / "codes.txt").read_text().split()
                self.assertEqual(codes, ["MXM_R1_INTERNAL_ERROR"])
                CLI.diagnostic(cdir, rc, tmp / ("d-" + type(exc).__name__))
                diag = (tmp / ("d-" + type(exc).__name__) / "codes.txt").read_text()
                self.assertEqual(diag.split(), ["MXM_R1_INTERNAL_ERROR", "evaluateStatus=20"])
                self.assertIsNone(forbidden.search(diag))
            # (b) decode errors in the loader itself
            for lines in ([], ["garbage"], ["open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c", "x,1,1,1,1,1,1,1,1"],
                          ["open_ms,bid_o,bid_h,bid_l,bid_c,ask_o,ask_h,ask_l,ask_c", "%d,1,1,1,1,a,1,1,1" % K.DEV_FROM_MS]):
                res = code_of(lambda: Loader().add_lines(lines, "S1", "EURUSD"))
                self.assertEqual(res, ("MXM_R1_INTERNAL_ERROR", 20), lines)
            # (c) the wave2 download/decrypt path failing, and our restore output absent
            with mock.patch.object(CLI.subprocess, "run", return_value=mock.Mock(returncode=1)):
                self.assertEqual(code_of(lambda: CLI._wave2_prepare(tmp, {})), ("MXM_R1_INTERNAL_ERROR", 20))
            self.assertEqual(code_of(lambda: PN.verify_restored_inputs(tmp / "nowork")), ("MXM_R1_INTERNAL_ERROR", 20))
            # (d) no source line maps an internal failure to a data-absence label
            for f in [ROOT / p for p in CLI.CODE_FILES]:
                for code in set(re.findall(r"MXM_R1_[A-Z0-9_]+", f.read_text())):
                    if forbidden.search(code):
                        self.assertIn(code, EVIDENCE_BASED_MISSING_CODES, f.name)
        finally:
            shutil.rmtree(tmp, ignore_errors=True)

    def test_wave2_source_untouched_r1_profile_runtime_only(self):
        from research.r1_signal import wave2_bridge as WB
        src = (ROOT / "research" / "mxm_wave2_custody_eval.py").read_text()
        self.assertNotIn("r1_signal_aggregates", src)          # pinned source (warm-up-prefix OFF pin) unchanged
        self.assertIn("r1_signal_aggregates", WB.allow_r1_profile())

    def test_main_prints_codes_only(self):
        tmp = Path(tempfile.mkdtemp())
        try:
            rc = CLI.main(["--codes-dir", str(tmp / "c"), "diagnostic", "--status", "10", "--out", str(tmp / "o")])
            self.assertEqual(rc, 0)
            with mock.patch.object(CLI, "check_tree", side_effect=R1Error("MXM_R1_LEAK_TREE", 16)):
                self.assertEqual(CLI.main(["--codes-dir", str(tmp / "c"), "check-tree", "--dir", str(tmp)]), 16)
            self.assertEqual((tmp / "c" / "codes.txt").read_text().split(), ["MXM_R1_LEAK_TREE"])
        finally:
            shutil.rmtree(tmp, ignore_errors=True)


class ReservesA4Tests(unittest.TestCase):
    """QUANT review reserves R2/R3 and Amendment A4 (catalog registered, separate layer, pins)."""

    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp())
        self.root, self.shas = FX.real_prereg_tree(self.tmp)

    def tearDown(self):
        shutil.rmtree(self.tmp, ignore_errors=True)

    def test_a4_registered_catalog_separate(self):
        try:
            out = PR.check(self.root, **self.shas)
        except R1Error as e:
            self.fail(e.message)
        self.assertEqual((PR.DEFAULT_SHAS["prereg_a4_sha"][:8], PR.DEFAULT_SHAS["config_a4_sha"][:8],
                          PR.DEFAULT_SHAS["schema_sha"][:8], PR.DEFAULT_SHAS["manifest_sha"][:8]),
                         ("aa661a91", "7fc8f2ae", "de01b30d", "711e9ad4"))
        self.assertEqual(len(out["expansion"]), 104)
        cat = [c["configId"] for c in out["catalog"]]
        self.assertEqual(len(cat), 25)
        self.assertFalse(set(cat) & set(K.FINAL_IDS))
        self.assertEqual(tuple(cat), K.CATALOG_IDS)
        waves = {}
        for c in out["catalog"]:
            waves[c["wave"]] = waves.get(c["wave"], 0) + 1
        self.assertEqual(waves, {"A4-1": 9, "A4-2": 4, "A4-3": 2, "A4-4": 10})
        self.assertEqual(K.WAVE_ORDER, ("W0", "A2-1", "A2-2", "A2-3", "A4-1", "A4-2", "A4-3", "A4-4"))
        self.assertEqual(K.BH_M_FINAL, 104)
        self.assertIn({"path": "r1_signal_discovery_config.A4.json", "sha256": PR.DEFAULT_SHAS["config_a4_sha"]},
                      out["amendments"])
        a4 = self.root / K.CONFIG_A4_PATH                     # A4 content changed -> exit 10
        a4.write_bytes(a4.read_bytes() + b" ")
        self.assertEqual(code_of(lambda: PR.check(self.root, **self.shas)), ("MXM_R1_CONFIG_SHA_MISMATCH", 10))

    def test_unregistered_amendment_rejected(self):
        extra = self.root / K.PREREG_DIR / "quant-r1-signal-discovery-prereg.A5.md"
        extra.write_text("x")
        self.assertEqual(code_of(lambda: PR.check(self.root, **self.shas)), ("MXM_R1_PREREG_UNREGISTERED_AMENDMENT", 10))
        extra.unlink()
        extra = self.root / K.PREREG_DIR / "r1_signal_discovery_config.A5.json"
        extra.write_text("{}")
        self.assertEqual(code_of(lambda: PR.check(self.root, **self.shas)), ("MXM_R1_PREREG_UNREGISTERED_AMENDMENT", 10))

    def test_catalog_never_in_104(self):
        configs = [E.placeholder_record(c) for c in K.FINAL_IDS]
        pv = {c: 0.002 * (i + 1) for i, c in enumerate(K.FINAL_IDS)}
        for r in configs:
            r["status"], r["pOneSided"] = K.OK, pv[r["configId"]]
        pv_all = dict(pv, **{c: 1e-9 for c in K.CATALOG_IDS})   # catalog p-values present must not change the 104 family
        bh = E.bh_block(configs, pv_all, set(K.WAVES), 0.10)
        self.assertEqual(bh["m"], 104)
        want = ST.bh_qvalues([pv[c] for c in K.FINAL_IDS])
        self.assertEqual([r["qBh"] for r in configs], [round(q, 6) for q in want])

    def test_h9_power_uses_final_bar_m104(self):
        self.assertAlmostEqual(K.POWER_Z_BH, Z_BH_M104, places=9)
        self.assertEqual(K.POWER_BAR_M, 104)
        a3 = json.loads((self.root / K.CONFIG_A3_PATH).read_text())
        self.assertEqual(round(K.POWER_Z_BH, 4), a3["delta"]["bh"]["z_bh_single"])
        for cid, v in a3["delta"]["modify_configurations"]["H14"]["power_disjoint"].items():   # QUANT's own table
            power, thr = H9M.power_t3(v["se"])
            self.assertAlmostEqual(thr, v["thr"], delta=2e-4, msg=cid)       # QUANT table: se rounded to 4 decimals
            self.assertAlmostEqual(power, v["power"]["0.05"], delta=5e-3, msg=cid)

    def test_a2_3_wave_h8_h15_pending_p1(self):
        res = E.run(shared_panel(), FAST, wave="A2-3", with_core_equivalent=False, with_costs=False)
        recs = {r["configId"]: r for r in res["configRecords"]}
        self.assertEqual(len(recs), 104)
        ev = sorted(c for c, r in recs.items() if r["status"] != K.NOT_EVALUATED)
        self.assertEqual(ev, sorted(K.wave_ids("A2-3")))
        for c in K.PENDING_A2_IDS + tuple(sorted(K.PENDING_CONFIG_IDS)):
            self.assertEqual((recs[c]["status"], recs[c]["pOneSided"], recs[c]["qBh"]), (K.PENDING, 1.0, None), c)
            self.assertEqual(recs[c]["monetizable"]["swapStatus"], K.PENDING)
        self.assertEqual((res["bh"]["runKind"], res["bh"]["final"]), ("INTERIM", False))

    def test_a2_3_pipeline_accepts(self):
        err, doc, code = shared_wave("A2-3")
        self.assertIsNone(err)
        self.assertEqual(code, 0, {k: v for k, v in doc["acceptance"]["checks"].items() if v is not True})
        ev = {r["configId"]: r for r in doc["configRecords"] if r["status"] != K.NOT_EVALUATED}
        self.assertEqual(sorted(ev), sorted(K.wave_ids("A2-3")))
        self.assertTrue(all(r["status"] == K.PENDING and r["pOneSided"] == 1.0 for r in ev.values()))


def _ms(day):
    from datetime import datetime, timezone
    return int(datetime.strptime(day, "%Y-%m-%d").replace(tzinfo=timezone.utc).timestamp() * 1000)


class CatalogTests(unittest.TestCase):
    """A4 section 4 / SCHEMA.md section 8: Simes per family -> BH between the 10 families -> BH within, q = 0.10; stage 2
    on CONF only for uncontaminated survivors; H17 descriptive only; nothing before all catalog waves are present."""

    def stage1(self):
        s = {c: 0.9 for c in K.CATALOG_IDS}
        s.update({"H18.VCB.H4": 0.001, "H18.VCB.H8": 0.002,                       # Simes 0.002 -> between q 0.02
                  "H20.INSIDE.H4": 0.004,                                          # Simes 0.012 -> between q 0.06
                  "H21.SPR.H4": 0.05, "H21.SPR.H8": 0.05,                          # Simes 0.05 -> between q 0.1667: NOT admitted
                  "H17.VCOMP.DX": 1e-9, "H17.VEXP.DX": 1e-9})                      # H17: tiny p, still descriptive only
        return s

    def test_catalog_hierarchy(self):
        s2 = {"H20.INSIDE.H4": {"p": 0.01, "sameSign": True, "lb95": 0.01, "lb95NetMonetizable": 0.5},
              "H18.VCB.H4": {"p": 1e-6, "sameSign": True, "lb95": 0.2, "lb95NetMonetizable": 9.0}}
        out = CAT.catalog_block(self.stage1(), s2, set(K.CATALOG_WAVES))
        self.assertTrue(out["final"])
        self.assertEqual(out["q"], 0.10)
        self.assertEqual(out["familyP"]["H18"], 0.002)
        self.assertEqual(out["familyP"]["H20"], 0.012)
        self.assertEqual(out["familyP"]["H21"], 0.05)
        self.assertEqual(out["familyP"]["H17"], 1.0)                 # descriptive-only family: p_F = 1 in the gate
        self.assertEqual(out["familyQ"]["H21"], 0.166667)            # rank 3 of 10 (H17's tiny p no longer ranks first)
        self.assertEqual(out["admitted"], ["H18", "H20"])
        o = out["outcome"]
        self.assertEqual(set(o), set(K.CATALOG_IDS))
        for c in ("H17.VCOMP.DX", "H17.VEXP.DX", "H17.DON.DX", "H17.SES.DX"):
            self.assertEqual(o[c], CAT.DESCRIPTIVE)
        self.assertEqual((o["H21.SPR.H4"], o["H21.SPR.H8"]), (CAT.NOT_ADMITTED, CAT.NOT_ADMITTED))
        self.assertEqual((o["H18.VCB.H4"], o["H18.VCB.H8"]), (CAT.SURVIVOR_CONTAMINATED,) * 2)   # no stage 2 in Dev
        self.assertEqual(o["H20.INSIDE.H4"], CAT.STAGE2_PASS)
        self.assertEqual((o["H20.NR4.H4"], o["H20.GAPFILL.D1"]), (CAT.NOT_SURVIVOR, CAT.NOT_SURVIVOR))
        s2["H20.INSIDE.H4"]["sameSign"] = False
        self.assertEqual(CAT.catalog_block(self.stage1(), s2, set(K.CATALOG_WAVES))["outcome"]["H20.INSIDE.H4"],
                         CAT.STAGE2_IC_FAIL)                  # the statistical IC verdict is separate from monetization
        self.assertEqual(CAT.simes([0.01, 0.04, 0.5]), 0.03)
        interim = CAT.catalog_block(self.stage1(), s2, {"A4-1", "A4-2", "A4-3"})
        self.assertEqual((interim["final"], interim["outcome"], interim["admitted"]), (False, {}, []))
        self.assertEqual(code_of(lambda: E.run(shared_panel(), FAST, wave="A4-9")), ("MXM_R1_INTERNAL_ERROR", 20))

    def test_catalog_windows(self):
        self.assertEqual(K.WIN_DISC, (_ms("2024-10-01"), _ms("2025-04-01")))
        self.assertEqual(K.WIN_CONF, (_ms("2025-04-01"), _ms("2025-10-01")))
        self.assertEqual(K.WIN_DISJ, (_ms("2024-10-01"), _ms("2025-02-01")))
        self.assertEqual(CAT.stage1_window("H18"), K.WIN_DISJ)
        self.assertEqual(CAT.stage1_window("H23"), K.WIN_DISJ)
        self.assertEqual(CAT.stage1_window("H20"), K.WIN_DISC)
        h = 3_600_000
        b = _ms("2025-04-01")
        self.assertTrue(CAT.in_window(b - 60 * h, b - 48 * h, K.WIN_DISC))        # 48 h embargo at the DISC/CONF boundary
        self.assertFalse(CAT.in_window(b - 60 * h, b - 47 * h, K.WIN_DISC))
        self.assertTrue(CAT.in_window(b + 48 * h, b + 52 * h, K.WIN_CONF))
        self.assertFalse(CAT.in_window(b + 47 * h, b + 52 * h, K.WIN_CONF))
        j = _ms("2025-02-01")
        self.assertFalse(CAT.in_window(j - 50 * h, j - 46 * h, K.WIN_DISJ))
        self.assertTrue(CAT.in_window(_ms("2024-10-01"), _ms("2024-10-01") + 4 * h, K.WIN_DISJ))
        self.assertFalse(CAT.in_window(_ms("2025-09-30"), _ms("2025-10-01") + h, K.WIN_CONF))   # OOS never
        self.assertTrue(CAT.in_window(_ms("2025-09-30"), _ms("2025-10-01"), K.WIN_CONF))


def shared_wave(wave):
    """Full synthetic pipeline for one wave (A2-1 / A2-3) -> (err, doc, code); shared across tests."""
    key = "wave:" + wave
    if key not in _SHARED:
        shared_panel()
        ld = _SHARED["loader"]
        err, doc, code = None, None, None
        try:
            code, _, doc = PL.evaluate_bars(_SHARED["bars"], ld.counters, ld.per_symbol, META, FAST,
                                            prereg_sha=SYN_PREREG_SHA, config_sha=SYN_CONFIG_SHA, wave=wave)
        except R1Error as e:
            err = (e.r1_code, e.exit_code)
        _SHARED[key] = (err, doc, code)
    return _SHARED[key]


class A2DisjointTests(unittest.TestCase):
    """Reserve R1: wave A2-1 = H11, H12, H14 COMPUTED on the disjoint window (not just a label)."""

    @classmethod
    def setUpClass(cls):
        cls.res = E.run(shared_panel(), FAST, wave="A2-1", with_core_equivalent=False, with_costs=False)

    def recs(self, res=None):
        return {r["configId"]: r for r in (res or self.res)["configRecords"] if r["status"] != K.NOT_EVALUATED}

    def test_a2_1_disjoint_computed(self):
        recs = self.recs()
        self.assertEqual(sorted(recs), sorted(K.wave_ids("A2-1")))
        self.assertEqual(len(recs), 16)
        self.assertEqual(sorted({K.hypothesis_of(c) for c in recs}), ["H11", "H12", "H14"])
        n_ok = 0
        for c, r in recs.items():
            self.assertEqual((r["pSource"], r["verdictWindow"]), ("DISJOINT", "DISJOINT_WINDOW_ONLY"), c)
            self.assertEqual((r["disjoint"]["role"], r["overlap"]["role"]), ("CONFIRMATORY", "DESCRIPTIVE"))
            self.assertNotIn("power", r["overlap"])
            self.assertIsNone(r["qBh"])
            if r["status"] == K.OK:
                n_ok += 1
                self.assertEqual(r["pOneSided"], r["disjoint"]["pOneSided"])
                se = r["disjoint"]["seBootstrap"]
                pw, thr = H9M.power_t3(se)
                self.assertAlmostEqual(r["disjoint"]["thresholdIc"], thr, places=5)
                self.assertGreaterEqual(thr, Z_BH_M104 * se - 1e-6)
            else:
                self.assertEqual(r["pOneSided"], 1.0)
        self.assertGreaterEqual(n_ok, 8)

    def test_a2_1_verdict_input_ignores_data_after_disjoint(self):
        """Perturbing every bar after 2025-02-01 must not change any disjoint block / p; the overlap block must move."""
        q = shared_panel().perturbed_after(K.DISJOINT_TO_MS)
        res2 = E.run(q, FAST, wave="A2-1", with_core_equivalent=False, with_costs=False)
        a, b = self.recs(), self.recs(res2)
        moved = 0
        for c in a:
            self.assertEqual(a[c]["disjoint"], b[c]["disjoint"], c)
            self.assertEqual(a[c]["pOneSided"], b[c]["pOneSided"], c)
            moved += a[c]["overlap"] != b[c]["overlap"]
        self.assertGreater(moved, 0)

    def test_a2_1_signal_definitions(self):
        p = shared_panel()
        ts = [t for t in E.grid_times(4) if K.DISJOINT_FROM_MS <= t < K.DISJOINT_TO_MS][::7]
        gated = flipped = 0
        h9cfg = H9M.H9_BY_ID["H9.XS24.H4"]
        for t in ts:
            base = H9M.h9_signals(p, h9cfg, t)
            s11 = A2D.h11_signals(p, 4, t)
            for s, v in base.items():
                vr = p.vol_ratio(s, t)
                if vr is not None and vr >= 1.0:
                    self.assertEqual(s11[s], v)                 # H11 = s_H9.XS24 when vreg >= 1
                else:
                    self.assertNotIn(s, s11)                    # ... and excluded otherwise
                    gated += 1
            qc = {c: 0.3 for c in K.CLASSES}
            s12 = A2D.h12_signals(p, t, qc)
            z = E._xs(p, t, "z48")
            for s, v in s12.items():
                er = p.base(s, t)["er72"]
                self.assertEqual(v, z[s] * (1.0 if er >= 0.3 else -1.0))   # H12: follow if efficient, REVERT otherwise
                flipped += er < 0.3 and z[s] != 0
        self.assertGreater(gated, 0)
        self.assertGreater(flipped, 0)
        ctx = E.Ctx(p, FAST)
        pairs = A2D.h14_pairs(ctx, "C1", 4, K.DISJOINT_FROM_MS, K.DISJOINT_TO_MS)
        self.assertTrue(pairs)
        for t, rows in pairs[:50]:
            x = A2D.leader_x(p, "US500", t)
            for f, d, tg in rows:
                self.assertEqual(d, (-1 if f == "USDCAD" else 1) * x)       # A2: USDCAD follows US500 with sign -1
                self.assertTrue(H9M.target_inside(t, tg[3], 4, K.DISJOINT_FROM_MS, K.DISJOINT_TO_MS))
        self.assertEqual(A2D.H14_CLUSTERS["C1"][1][-1], ("USDCAD", -1))
        a2 = json.loads((FX.REPO_ROOT / K.CONFIG_A2_PATH).read_text())["delta"]["add_configurations"]["H14"]["clusters"]
        self.assertEqual({k: (v["leader"], tuple(v["followers"].items())) for k, v in a2.items()}, A2D.H14_CLUSTERS)

    def test_a2_1_pipeline_accepts(self):
        err, doc, code = shared_wave("A2-1")
        self.assertIsNone(err)
        self.assertEqual(code, 0, {k: v for k, v in doc["acceptance"]["checks"].items() if v is not True})
        self.assertTrue(doc["acceptance"]["checks"]["contaminatedDisjointOnly"])
        self.assertEqual((doc["bh"]["runKind"], doc["bh"]["wavesEvaluated"]), ("INTERIM", ["A2-1"]))
        d1 = copy.deepcopy(doc)
        r = next(x for x in d1["configRecords"] if x["configId"].startswith("H12.") and x["status"] == K.OK)
        r["pOneSided"] = r["overlap"]["pOneSided"] if r["overlap"]["pOneSided"] != r["pOneSided"] else 0.0001
        self.assertFalse(AC.compute(d1, SYN_PREREG_SHA, SYN_CONFIG_SHA)["checks"]["contaminatedDisjointOnly"])
        self.assertEqual(code_of(lambda: LG.validate(d1)), ("MXM_R1_VALIDATION_DISJOINT_P", 15))


class A2WalkForwardTests(unittest.TestCase):
    """Wave A2-2 = H10 + H13 COMPUTED on the full walk-forward test months; H16 held at p = 1 (c_auth not an input)."""

    def recs(self, doc):
        return {r["configId"]: r for r in doc["configRecords"] if r["status"] != K.NOT_EVALUATED}

    def test_a2_2_pipeline_accepts(self):
        err, doc, code = shared_wave("A2-2")
        self.assertIsNone(err)
        self.assertEqual(code, 0, {k: v for k, v in doc["acceptance"]["checks"].items() if v is not True})
        recs = self.recs(doc)
        self.assertEqual(sorted(recs), sorted(K.wave_ids("A2-2")))
        self.assertEqual(len(recs), 22)
        n_ok = 0
        for c, r in recs.items():
            h = K.hypothesis_of(c)
            self.assertIsNone(r["qBh"])
            self.assertEqual(r["verdictWindow"], K.VERDICT_FULL, c)
            if h == "H16":
                self.assertEqual((r["status"], r["pOneSided"]), (K.PENDING_COST, 1.0), c)
                continue
            self.assertEqual((r["pSource"], r["walkForward"]["role"]), ("WALKFORWARD", "CONFIRMATORY"), c)
            self.assertEqual([m["month"] for m in r["walkForward"]["months"]], list(K.FOLD_LABELS))
            if r["status"] == K.OK:
                n_ok += 1
                self.assertEqual(r["pOneSided"], r["walkForward"]["pOneSided"], c)
                self.assertTrue(r["controls"]["c2LookaheadPass"], c)
            else:
                self.assertEqual(r["pOneSided"], 1.0, c)
        self.assertEqual(recs["H13.RAN.EU.H4"]["status"], K.NOT_TESTABLE)     # EURJPY/EURUSD/GBPUSD: d is always -1
        self.assertGreaterEqual(n_ok, 8)
        self.assertTrue(all(recs[c]["status"] == K.OK for c in K.A2_WALKFORWARD_IDS if c.startswith("H10.")))
        d1 = copy.deepcopy(doc)
        r = next(x for x in d1["configRecords"] if x["configId"] == "H10.EWMA.H4")
        r["pOneSided"] = 0.0001 if r["pOneSided"] != 0.0001 else 0.5
        self.assertEqual(code_of(lambda: LG.validate(d1)), ("MXM_R1_VALIDATION_WF_P", 15))
        d2 = copy.deepcopy(doc)
        next(x for x in d2["configRecords"] if x["configId"] == "H16.TS48.H8")["pOneSided"] = 0.001
        self.assertFalse(AC.compute(d2, SYN_PREREG_SHA, SYN_CONFIG_SHA)["pass"])
        d3 = copy.deepcopy(doc)
        next(x for x in d3["configRecords"] if x["configId"] == "H13.RAN.US.H4")["signalBasis"] = "HAR_VOL_DIC"
        self.assertEqual(code_of(lambda: LG.guard_document(d3))[1], 16)

    def test_h10_definitions(self):
        p = shared_panel()
        s = p.symbols[0]
        c = p.c[s]
        v = A2W.ewma_var(p, s)
        init = [c[k] / c[k - 1] - 1 for k in range(1, 25)]
        self.assertAlmostEqual(v[24], statistics.pvariance(init), places=15)
        r = c[30] / c[29] - 1
        self.assertAlmostEqual(v[30], 0.94 * v[29] + 0.06 * r * r, places=15)
        ctx = E.Ctx(p, FAST)
        t = next(t for t in ctx.times[4] if A2W.v_fwd(ctx, s, t, 4) is not None)
        i = p.fresh_index(s, t)
        rs = [c[k] / c[k - 1] - 1 for k in range(i + 1, i + 5)]
        sl = CF.return_std(c, i + 1, 480)
        self.assertAlmostEqual(A2W.v_fwd(ctx, s, t, 4)[1], math.log(math.sqrt(sum(x * x for x in rs) / 4) / sl), places=12)
        f = A2W.h10_signals(p, "EWMA", t)[s]
        self.assertAlmostEqual(f, math.log(math.sqrt(v[i]) / sl), places=12)
        nv = A2W.naive_signals(p, t)[s]
        self.assertAlmostEqual(nv, math.log(CF.return_std(c, i + 1, 24) / sl), places=12)
        rows = [("S%d" % k, float(k), float(-k), float(k) * 2) for k in range(10)]
        self.assertAlmostEqual(A2W.dic(rows), 2.0, places=12)                     # +1 - (-1): improvement over naive
        pw, thr = A2W.power_h10(0.01)
        self.assertAlmostEqual(thr, Z_BH_M104 * 0.01, places=9)      # H10: no tier, bar of the FINAL family m = 104

    def test_har_trained_on_train_only(self):
        p = shared_panel()
        ctx = E.Ctx(p, FAST)
        f = E.build_folds(4, ctx.times[4])[2]
        beta = A2W.har_learn(ctx, 4, f)
        self.assertTrue(beta)
        q = p.perturbed_after(f.start)
        self.assertEqual(A2W.har_learn(E.Ctx(q, FAST), 4, f), beta)      # nothing at / after the test start is used

    def test_h13_sets_and_signals(self):
        class Full:
            symbols, cls = K.SYMBOLS, K.ASSET_CLASS
        f = Full()
        self.assertEqual(A2W.h13_set(f, "H13.RAN.US.H4"), {"AUDUSD": 1.0, "EURUSD": 1.0, "GBPUSD": 1.0, "NZDUSD": 1.0,
                                                           "USDCAD": -1.0, "USDJPY": -1.0})
        self.assertEqual(A2W.h13_set(f, "H13.RAN.EU.H4"), {"EURJPY": -1.0, "EURUSD": -1.0, "GBPUSD": -1.0})
        self.assertEqual(A2W.h13_set(f, "H13.RAN.ASIA.H4"), {"AUDUSD": -1.0, "EURJPY": 1.0, "NZDUSD": -1.0, "USDJPY": 1.0})
        ny = A2W.h13_set(f, "H13.OPEN.NY.H4")
        self.assertEqual(sorted(ny), sorted(["US500", "NAS100", "US30"] + [s for s in K.SYMBOLS if s.endswith(".US")]))
        self.assertEqual(sorted(A2W.h13_set(f, "H13.ROLL.H4")), sorted(s for s in K.SYMBOLS if K.ASSET_CLASS[s] in
                                                                       ("FxMajor", "FxMinorOrCross", "MetalCfd")))
        self.assertEqual(A2W.H13_HOUR, {"RAN.EU": 8, "RAN.US": 16, "RAN.ASIA": 0, "OPEN.LON": 8, "OPEN.NY": 15,
                                        "OPEN.ASIA": 1, "ROLL": 22})
        a2 = json.loads((FX.REPO_ROOT / K.CONFIG_A2_PATH).read_text())["delta"]["add_configurations"]["H13"]["items"]
        for cid in K.A2_WALKFORWARD_IDS:
            if cid.startswith("H13."):
                self.assertEqual(a2[cid]["t_utc"], "%02d:00" % A2W.H13_HOUR[A2W._h13_key(cid)], cid)
                self.assertTrue(all(t % K.DAY_MS == A2W.H13_HOUR[A2W._h13_key(cid)] * K.HOUR_MS for t in A2W.h13_times(cid)))
                self.assertTrue(all(K.FOLD_STARTS_MS[0] <= t < K.DEV_UNTIL_MS for t in A2W.h13_times(cid)))
        p = shared_panel()
        t = next(t for t in A2W.h13_times("H13.ROLL.H4") if A2W.h13_signals(p, "H13.ROLL.H4", t))
        for s, v in A2W.h13_signals(p, "H13.ROLL.H4", t).items():
            self.assertAlmostEqual(v, -A2W.z_ret(p, s, t, 1), places=15)        # rollover: REVERSAL of the 21->22 move
        t = next(t for t in A2W.h13_times("H13.OPEN.NY.H4") if A2W.h13_signals(p, "H13.OPEN.NY.H4", t))
        for s, v in A2W.h13_signals(p, "H13.OPEN.NY.H4", t).items():
            i = p.fresh_index(s, t)
            z = (p.c[s][i] / p.c[s][i - 2] - 1) / (max(CF.return_std(p.c[s], i + 1, 24), 1e-5) * math.sqrt(2.0))
            self.assertAlmostEqual(v, z, places=12)                              # NY: 13:00 -> 15:00, momentum (+)

    def test_final_run_one_bh_m104(self):
        err, doc, code = shared_wave("FINAL")
        self.assertIsNone(err)
        self.assertEqual(code, 0, {k: v for k, v in doc["acceptance"]["checks"].items() if v is not True})
        bh = doc["bh"]
        self.assertEqual((bh["final"], bh["runKind"], bh["m"], bh["q"]), (True, "FINAL", 104, 0.10))
        self.assertEqual(bh["wavesEvaluated"], list(K.WAVES))
        recs = [r for r in doc["configRecords"]]
        self.assertEqual(tuple(r["configId"] for r in recs), K.FINAL_IDS)
        self.assertTrue(all(r["status"] != K.NOT_EVALUATED for r in recs))
        qv = ST.bh_qvalues([r["pOneSided"] if r["status"] == K.OK else 1.0 for r in recs])
        for r, q_ in zip(recs, qv):
            if r["status"] == K.OK:
                self.assertAlmostEqual(r["qBh"], q_, places=6)
                self.assertEqual(r["bhPass"], q_ <= 0.10)
            else:
                self.assertEqual((r["qBh"], r["bhPass"], r["pOneSided"]), (None, False, 1.0))
        self.assertFalse(any(c in {r["configId"] for r in recs} for c in K.CATALOG_IDS))


class CatalogWaveTests(unittest.TestCase):
    """A4 waves A4-1 / A4-4: catalog signals COMPUTED on the A4 section 4 windows, a separate layer (never in the 104)."""

    def cat(self, doc):
        return {r["configId"]: r for r in doc["catalog"]["records"] if r["status"] != K.NOT_EVALUATED}

    def check_wave(self, wave):
        err, doc, code = shared_wave(wave)
        self.assertIsNone(err)
        self.assertEqual(code, 0, {k: v for k, v in doc["acceptance"]["checks"].items() if v is not True})
        self.assertTrue(doc["acceptance"]["checks"]["catalogSeparate"])
        self.assertTrue(all(r["status"] == K.NOT_EVALUATED for r in doc["configRecords"]))     # the 104 untouched
        self.assertEqual((doc["bh"]["m"], doc["bh"]["runKind"], doc["bh"]["wavesEvaluated"]), (104, "INTERIM", []))
        cat = self.cat(doc)
        self.assertEqual(sorted(c for c, r in cat.items() if r["status"] != K.NOT_IMPLEMENTED), sorted(K.wave_ids(wave)))
        self.assertEqual(sorted(c for c, r in cat.items() if r["status"] == K.NOT_IMPLEMENTED),
                         sorted(c for c in K.CATALOG_IDS if K.CATALOG_FAMILY_OF[c] in K.CATALOG_NOT_IMPLEMENTED))
        self.assertEqual((doc["catalog"]["final"], doc["catalog"]["wavesEvaluated"], doc["catalog"]["q"]), (False, [wave], 0.10))
        for c, r in cat.items():
            h = K.CATALOG_FAMILY_OF[c]
            self.assertEqual(r["stage1Window"], "DISJ" if h in K.CATALOG_CONTAMINATED else "DISC", c)
            self.assertIsNone(r["stage2"], c)                 # CONF never published by an interim wave run
            self.assertIsNone(r["outcome"], c)
        self.assertEqual(tuple(doc["determinism"]["subset"]), K.DETERMINISM_SUBSET_BY_WAVE[wave])
        return doc, cat

    def test_a4_1_pipeline(self):
        doc, cat = self.check_wave("A4-1")
        self.assertEqual(sum(r["status"] == K.OK for r in cat.values()), 8)
        self.assertEqual(cat["H20.GAPFILL.D1"]["status"], K.NOT_TESTABLE)     # synthetic: no qualifying gap -> s == 0
        for mut, key in ((lambda d: d["catalog"]["records"][4].update(outcome="SURVIVOR_STAGE2_PASS"), "outcome"),
                         (lambda d: d["catalog"]["records"][4].update(stage1Window="DISC"), "window"),
                         (lambda d: d["catalog"].update(final=True), "final"),
                         (lambda d: d["catalog"].update(q=0.05), "q")):
            d1 = copy.deepcopy(doc)
            mut(d1)
            self.assertFalse(AC.catalog_separate(d1), key)
        d2 = copy.deepcopy(doc)
        d2["configRecords"][0]["configId"] = "H18.VCB.H4"                  # a catalog id leaking into the 104
        self.assertFalse(AC.catalog_separate(d2))
        d3 = copy.deepcopy(doc)
        r = next(x for x in d3["catalog"]["records"] if x["configId"] == "H18.VCB.H4")
        r["stage2"] = dict(r["stage1"], window="CONF")                      # CONF for a contaminated family
        self.assertFalse(AC.catalog_separate(d3))

    def test_a4_4_pipeline(self):
        doc, cat = self.check_wave("A4-4")
        self.assertEqual(sum(r["status"] == K.OK for r in cat.values()), 10)

    def test_a4_2_pipeline(self):
        """M-1: H17 implemented, descriptive only (no placebo claim, no stage 2, no DISC / CONF block in an interim run)."""
        doc, cat = self.check_wave("A4-2")
        self.assertEqual(sorted(cat), sorted(K.wave_ids("A4-2")))
        for c, r in cat.items():
            self.assertIn(r["status"], (K.OK, K.SUPPRESSED), c)
            self.assertIsNone(r["descriptive"], c)
            self.assertEqual((r["controls"]["c1Pass"], r["controls"]["c1PlaceboMean"]), (None, None), c)
            self.assertEqual((r["stage1"]["commissionStatus"], r["stage1"]["swapStatus"], r["stage1"]["netScope"]),
                             (K.PENDING, K.PENDING, K.NET_SCOPE), c)
        self.assertGreaterEqual(sum(r["status"] == K.OK for r in cat.values()), 2)
        self.assertTrue(all(r["controls"]["c2LookaheadPass"] is True for r in cat.values() if r["status"] == K.OK))
        d1 = copy.deepcopy(doc)
        r = next(x for x in d1["catalog"]["records"] if x["configId"] in cat and x["status"] == K.OK)
        r["controls"]["c1Pass"] = True                                    # a placebo claim on theta is not allowed
        self.assertFalse(AC.catalog_separate(d1))

    def test_a4_3_pipeline(self):
        """M-1: H22 implemented (nested walk-forward on DISJ), IC stage-1 block + nested report."""
        doc, cat = self.check_wave("A4-3")
        self.assertEqual(sorted(cat), ["H22.RIDGE.H4", "H22.RIDGE.H8"])
        for c, r in cat.items():
            self.assertEqual((r["status"], r["stage1Window"]), (K.OK, "DISJ"), c)
            self.assertEqual(len(r["nested"]["lambdaMultByFold"]), 3, c)
            self.assertTrue(set(r["nested"]["lambdaMultByFold"]) <= {0.01, 0.1, 1.0, 10.0}, c)
        d1 = copy.deepcopy(doc)
        next(x for x in d1["catalog"]["records"] if x["configId"] == "H22.RIDGE.H4").pop("nested")
        self.assertFalse(AC.catalog_separate(d1))

    def test_catalog_signal_definitions(self):
        p = shared_panel()
        s = next(x for x in p.symbols if K.ASSET_CLASS[x] != "EquityCfd")
        c, h, l, o = p.c[s], p.h[s], p.l[s], p.o[s]
        ts = [t for t in E.grid_times(4) if K.WIN_DISJ[0] <= t < K.WIN_DISJ[1] and p.fresh_index(s, t)][::37]
        self.assertTrue(ts)
        for t in ts:
            i = p.fresh_index(s, t)
            n = i + 1
            sig24 = CF.return_std(c, n, 24)
            self.assertAlmostEqual(CS.signal(p, "H19.MR4.H4", s, t), -(c[i] / c[i - 4] - 1) / max(2 * sig24, 1e-5), places=12)
            s12, s120 = CF.return_std(c, n, 12), CF.return_std(c, n, 120)
            want = (1.0 if s12 / s120 < 0.70 else 0.0) * math.tanh((c[i] / c[i - 4] - 1) / max(2 * s12, 1e-5))
            self.assertAlmostEqual(CS.signal(p, "H18.VCB.H4", s, t), want, places=12)
            sp = p.spr[s]
            med = statistics.median(sp[i - 120:i])
            r4 = c[i] / c[i - 4] - 1
            self.assertAlmostEqual(CS.signal(p, "H21.SPR.H4", s, t), -((r4 > 0) - (r4 < 0)) * max(sp[i] / med - 1, 0), places=12)
            ins = h[i - 1] < h[i - 2] and l[i - 1] > l[i - 2]
            want = (1.0 if c[i] > h[i - 1] else -1.0 if c[i] < l[i - 1] else 0.0) if ins else 0.0
            self.assertEqual(CS.signal(p, "H20.INSIDE.H4", s, t), want)
            j = i - 26
            ten = (max(h[j - 8:j + 1]) + min(l[j - 8:j + 1])) / 2
            kij = (max(h[j - 25:j + 1]) + min(l[j - 25:j + 1])) / 2
            sa, sb = (ten + kij) / 2, (max(h[j - 51:j + 1]) + min(l[j - 51:j + 1])) / 2
            want = 1.0 if c[i] > max(sa, sb) else (-1.0 if c[i] < min(sa, sb) else 0.0)
            self.assertEqual(CS.signal(p, "H26.ICHI.H8", s, t), want)    # cloud displaced 26 bars
            d0 = (t // K.DAY_MS - 1) * K.DAY_MS
            ks = [k for k in range(i + 1) if d0 <= p.open[s][k] < d0 + K.DAY_MS]
            P = (max(h[k] for k in ks) + min(l[k] for k in ks) + c[ks[-1]]) / 3
            self.assertEqual(CS.signal(p, "H25.PIVD.H4", s, t), float((c[i] > P) - (c[i] < P)))
        ha = CS.heikin_ashi(p, s)
        self.assertAlmostEqual(ha[10][1], (ha[9][1] + ha[9][0]) / 2, places=15)
        self.assertAlmostEqual(ha[10][0], (o[10] + h[10] + l[10] + c[10]) / 4, places=15)
        r = CS.rsi(p, s)
        g = [max(c[k] - c[k - 1], 0) for k in range(1, 15)]
        d = [max(c[k - 1] - c[k], 0) for k in range(1, 15)]
        self.assertAlmostEqual(r[14], 100 - 100 / (1 + (sum(g) / 14) / (sum(d) / 14)), places=9)

    def test_catalog_signals_causal_and_windows(self):
        p = shared_panel()
        ctx = E.Ctx(p, FAST)
        t = next(t for t in E.grid_times(4) if t >= K.WIN_DISJ[0] + 30 * K.DAY_MS)
        q = p.perturbed_after(t)
        for cid in K.CATALOG_IDS:
            if K.CATALOG_WAVE_OF[cid] in CS.CAT_IMPLEMENTED_WAVES and K.CATALOG_FAMILY_OF[cid] not in ("H17", "H22"):
                H = CS.h_of(cid)
                tt = next(x for x in E.grid_times(H) if x >= t)
                self.assertEqual(CS.signals(p, cid, tt), CS.signals(p.perturbed_after(tt), cid, tt), cid)
        for cid in ("H19.MR4.H4", "H21.SPR.H4"):
            lab = CS.stage1_label(cid)
            win = CS.WINDOW_MS[lab]
            for tt, rows in CS.window_rows(ctx, cid, lab):
                for s_, v, tg in rows:
                    self.assertTrue(CAT.in_window(tt, tg[3], win))
                    self.assertLess(tg[3], K.DEV_UNTIL_MS)
        self.assertEqual(CS.stage2_for_survivors(ctx, ["H18.VCB.H4", "H19.MR4.H4"], {}), {})   # contaminated: no CONF
        s2 = CS.stage2_for_survivors(ctx, ["H21.SPR.H4"], {"H21.SPR.H4": {"stage1": {"icMean": 0.01}}})
        self.assertEqual(s2["H21.SPR.H4"]["block"]["window"], "CONF")
        self.assertIsNone(s2["H21.SPR.H4"]["lb95NetMonetizable"])       # commission PENDING -> stage 2 cannot pass
        for tt, rows in CS.window_rows(ctx, "H21.SPR.H4", "CONF"):
            self.assertGreaterEqual(tt, K.WIN_CONF[0] + 48 * K.HOUR_MS)   # 48 h embargo at the DISC/CONF boundary


if __name__ == "__main__":
    unittest.main()
