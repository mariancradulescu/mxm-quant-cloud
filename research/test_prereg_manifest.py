"""Verifică preînregistrările R0/R0-v2/R1 (bază + A1) și configurațiile R1 comise (docs, fără date)."""
import hashlib
import itertools
import json
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PREREG = ROOT / "research" / "prereg"
MANIFEST = PREREG / "r0_r1_prereg_manifest.json"
CONFIG = PREREG / "r1_signal_discovery_config.json"
CONFIG_A1 = PREREG / "r1_signal_discovery_config.A1.json"
R1_PREREG = PREREG / "quant-r1-signal-discovery-prereg.md"
R1_A1 = PREREG / "quant-r1-signal-discovery-prereg.A1.md"
R1_SHA = "698d099ceffc68596e902fb8786c9f79ca16ebf91f6d28abb30ab55e33221e2b"
BASE_CONFIG_SHA = "21a34f3fbeefa2e3bba51ea41bbf427da4b8531099278bb15af6a33c0cbde3a2"
A1_SHA = "f97e9f61bdabcc7060306f18a7ab610509e2f91343eb5f7f411af85dcc6529a4"
A1_CONFIG_SHA = "9d0434dcdf07471e3b521db246d5abbd68cd9a6aa6fabfe077d8e4c8d85ae061"
TRUTH = ("commit date is later than creation; proof of anteriority is the sha256 reported to "
         "MXM DIRECTOR at creation time (agent messages), not the git date")


def sha(p: Path) -> str:
    return hashlib.sha256(p.read_bytes()).hexdigest()


def expand_base_ids(cfg):
    """Enumeră configurațiile de bază din descrierea pe ipoteze, în ordinea fixă din spec-ul jobului §4.2."""
    c = cfg["configurations"]
    ids = []
    h1 = c["H1"]
    for L, M, H in itertools.product(h1["L"], h1["MED"], h1["H"]):
        ids.append(("H1", L, M, H))
    for H in c["H2"]["H"]:
        ids.append(("H2", H))
    for L, H in itertools.product(c["H3"]["L"], c["H3"]["H"]):
        ids.append(("H3", L, H))
    for Wd, H in itertools.product(c["H4"]["W"], c["H4"]["H"]):
        ids.append(("H4", Wd, H))
    for L, H in itertools.product(c["H5"]["L"], c["H5"]["H"]):
        ids.append(("H5", L, H))
    for k, H in itertools.product(c["H6"]["kappa"], c["H6"]["H"]):
        ids.append(("H6", k, H))
    for H in c["H7"]["H"]:
        ids.append(("H7", H))
    for H in c["H8"]["H"]:
        ids.append(("H8", H))
    return ids


class PreregManifestTest(unittest.TestCase):
    def setUp(self):
        self.m = json.loads(MANIFEST.read_text(encoding="utf-8"))

    def test_manifest_shas_match_files(self):
        self.assertEqual(len(self.m["files"]), 10)
        for f in self.m["files"]:
            p = ROOT / f["path"]
            self.assertTrue(p.is_file(), f["path"])
            self.assertEqual(sha(p), f["sha256"], f["path"])
            self.assertEqual(f["truthMode"], TRUTH, f["path"])
            self.assertTrue(f["originalTimestampEET"].endswith(" EET"), f["path"])
        self.assertEqual(self.m["truthMode"], TRUTH)

    def test_r1_prereg_path_and_sha(self):
        self.assertEqual(sha(R1_PREREG), R1_SHA)

    def test_base_config_has_exactly_54_configurations(self):
        cfg = json.loads(CONFIG.read_text(encoding="utf-8"))
        self.assertEqual(sha(CONFIG), BASE_CONFIG_SHA)
        ids = expand_base_ids(cfg)
        self.assertEqual(len(ids), 54)
        self.assertEqual(len(set(ids)), 54)
        self.assertEqual(sum(v["n"] for v in cfg["configurations"].values()), 54)
        self.assertEqual(cfg["n_configurations"], 54)
        self.assertEqual(cfg["bh"]["m"], 54)
        self.assertEqual(set(cfg["configurations"]), {"H1", "H2", "H3", "H4", "H5", "H6", "H7", "H8"})

    def test_base_config_prereg_sha_matches_file(self):
        cfg = json.loads(CONFIG.read_text(encoding="utf-8"))
        self.assertEqual(cfg["prereg"]["sha256"], sha(R1_PREREG))
        self.assertEqual(cfg["prereg"]["sha256"], R1_SHA)
        self.assertEqual(cfg["bh"]["q"], 0.10)
        self.assertEqual(cfg["bootstrap"]["B"], 5000)
        self.assertEqual(cfg["bootstrap"]["seed"], 20261231)
        self.assertEqual(cfg["configurations"]["H8"]["status"], "PENDING_BROKER_COLLECTION")
        self.assertEqual(cfg["configurations"]["H8"]["p_if_missing"], 1)

    def test_a1_shas(self):
        self.assertEqual(sha(R1_A1), A1_SHA)
        self.assertEqual(sha(CONFIG_A1), A1_CONFIG_SHA)

    def test_a1_delta_references_base(self):
        a1 = json.loads(CONFIG_A1.read_text(encoding="utf-8"))
        self.assertEqual(a1["base"]["sha256"], sha(CONFIG))
        self.assertEqual(a1["base"]["prereg_sha256"], sha(R1_PREREG))
        self.assertEqual(a1["base"]["path"], "research/prereg/r1_signal_discovery_config.json")
        text = R1_A1.read_text(encoding="utf-8")
        self.assertIn(R1_SHA, text)
        self.assertIn(BASE_CONFIG_SHA, text)
        self.assertIn(A1_CONFIG_SHA, text)

    def test_a1_h9_nine_configs_m63(self):
        a1 = json.loads(CONFIG_A1.read_text(encoding="utf-8"))
        h9 = a1["delta"]["add_configurations"]["H9"]
        ids = [it["id"] for it in h9["items"]]
        self.assertEqual(len(ids), 9)
        self.assertEqual(len(set(ids)), 9)
        self.assertEqual(h9["n"], 9)
        self.assertEqual(a1["delta"]["bh"]["m"], 63)
        self.assertEqual(a1["delta"]["bh"]["q"], 0.10)
        self.assertEqual(54 + len(ids), 63)


if __name__ == "__main__":
    unittest.main()
