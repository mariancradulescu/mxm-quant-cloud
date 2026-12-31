"""Verifică preînregistrările R0/R0-v2/R1 (bază + A1 + A2) și configurațiile R1 comise (docs, fără date)."""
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
CONFIG_A2 = PREREG / "r1_signal_discovery_config.A2.json"
R1_PREREG = PREREG / "quant-r1-signal-discovery-prereg.md"
R1_A1 = PREREG / "quant-r1-signal-discovery-prereg.A1.md"
R1_A2 = PREREG / "quant-r1-signal-discovery-prereg.A2.md"
R1_SHA = "698d099ceffc68596e902fb8786c9f79ca16ebf91f6d28abb30ab55e33221e2b"
BASE_CONFIG_SHA = "21a34f3fbeefa2e3bba51ea41bbf427da4b8531099278bb15af6a33c0cbde3a2"
A1_SHA = "f97e9f61bdabcc7060306f18a7ab610509e2f91343eb5f7f411af85dcc6529a4"
A1_CONFIG_SHA = "9d0434dcdf07471e3b521db246d5abbd68cd9a6aa6fabfe077d8e4c8d85ae061"
A2_SHA = "66d9fcc87e1b8a4aebc78674149b521a0ae7101d8ea6da6875517ac3496da055"
A2_CONFIG_SHA = "8b74ee13cac0a2919f68bd00738767cfb689ce5d709d52a19fdd1d43ae71f67d"
SCHEMA = "mxm.r1.signal-discovery-config.v1"
TRUTH = ("commit date is later than creation; proof of anteriority is the sha256 reported to "
         "MXM DIRECTOR at creation time (agent messages), not the git date")


def sha(p: Path) -> str:
    return hashlib.sha256(p.read_bytes()).hexdigest()


def load(p: Path):
    return json.loads(p.read_text(encoding="utf-8"))


def expand_base(cfg):
    """Expandare deterministă a bazei (SCHEMA.md §2): (configId, descriptiveId)."""
    c = cfg["configurations"]
    rows = []
    h1 = c["H1"]
    for L, M, H in itertools.product(h1["L"], h1["MED"], h1["H"]):
        rows.append(("H1", "H1.L%d.%s.%s" % (L, M, H)))
    for H in c["H2"]["H"]:
        rows.append(("H2", "H2.%s" % H))
    for L, H in itertools.product(c["H3"]["L"], c["H3"]["H"]):
        rows.append(("H3", "H3.L%d.%s" % (L, H)))
    for Wd, H in itertools.product(c["H4"]["W"], c["H4"]["H"]):
        rows.append(("H4", "H4.W%d.%s" % (Wd, H)))
    for L, H in itertools.product(c["H5"]["L"], c["H5"]["H"]):
        rows.append(("H5", "H5.L%d.%s" % (L, H)))
    for k, H in itertools.product(c["H6"]["kappa"], c["H6"]["H"]):
        rows.append(("H6", "H6.k%d.%s" % (k, H)))
    for H in c["H7"]["H"]:
        rows.append(("H7", "H7.%s" % H))
    for H in c["H8"]["H"]:
        rows.append(("H8", "H8.%s" % H))
    out, cnt = [], {}
    for hyp, desc in rows:
        cnt[hyp] = cnt.get(hyp, 0) + 1
        out.append(("%s.%02d" % (hyp, cnt[hyp]), desc))
    return out


class PreregManifestTest(unittest.TestCase):
    def setUp(self):
        self.m = load(MANIFEST)

    def test_manifest_shas_match_files(self):
        self.assertEqual(len(self.m["files"]), 12)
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
        cfg = load(CONFIG)
        self.assertEqual(sha(CONFIG), BASE_CONFIG_SHA)
        self.assertEqual(cfg["schema"], SCHEMA)
        ids = expand_base(cfg)
        self.assertEqual(len(ids), 54)
        self.assertEqual(len(set(ids)), 54)
        self.assertEqual(sum(v["n"] for v in cfg["configurations"].values()), 54)
        self.assertEqual(cfg["n_configurations"], 54)
        self.assertEqual(cfg["bh"]["m"], 54)
        self.assertEqual(list(cfg["configurations"]), ["H1", "H2", "H3", "H4", "H5", "H6", "H7", "H8"])
        self.assertEqual(ids[0][0], "H1.01")
        self.assertEqual(ids[2], ("H1.03", "H1.L24.U.D1"))
        self.assertEqual(ids[-1][0], "H8.03")

    def test_base_config_prereg_sha_matches_file(self):
        cfg = load(CONFIG)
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
        a1 = load(CONFIG_A1)
        self.assertEqual(a1["base"]["sha256"], sha(CONFIG))
        self.assertEqual(a1["base"]["prereg_sha256"], sha(R1_PREREG))
        self.assertEqual(a1["base"]["path"], "research/prereg/r1_signal_discovery_config.json")
        text = R1_A1.read_text(encoding="utf-8")
        self.assertIn(R1_SHA, text)
        self.assertIn(BASE_CONFIG_SHA, text)
        self.assertIn(A1_CONFIG_SHA, text)

    def test_a1_h9_nine_configs_m63(self):
        a1 = load(CONFIG_A1)
        h9 = a1["delta"]["add_configurations"]["H9"]
        ids = [it["id"] for it in h9["items"]]
        self.assertEqual(len(ids), 9)
        self.assertEqual(len(set(ids)), 9)
        self.assertEqual(h9["n"], 9)
        self.assertEqual(a1["delta"]["bh"]["m"], 63)
        self.assertEqual(a1["delta"]["bh"]["q"], 0.10)
        desc = {d for _, d in expand_base(load(CONFIG))}
        for it in h9["items"]:
            self.assertIn(it["mirror_of"], desc, it["id"])
        self.assertEqual(54 + len(ids), 63)

    def test_a2_shas(self):
        self.assertEqual(sha(R1_A2), A2_SHA)
        self.assertEqual(sha(CONFIG_A2), A2_CONFIG_SHA)

    def test_a2_delta_references_base_and_a1(self):
        a2 = load(CONFIG_A2)
        self.assertEqual(a2["schema"], SCHEMA)
        self.assertEqual(a2["base"]["sha256"], sha(CONFIG))
        self.assertEqual(a2["base"]["prereg_sha256"], sha(R1_PREREG))
        self.assertEqual(a2["base"]["repo_path"], "research/prereg/r1_signal_discovery_config.json")
        self.assertEqual(a2["previous_amendment"]["id"], "A1")
        self.assertEqual(a2["previous_amendment"]["sha256"], sha(CONFIG_A1))
        self.assertEqual(a2["previous_amendment"]["doc_sha256"], sha(R1_A1))
        text = R1_A2.read_text(encoding="utf-8")
        self.assertIn(A2_CONFIG_SHA, text)

    def test_expansion_base_a1_a2_is_106(self):
        base = [cid for cid, _ in expand_base(load(CONFIG))]
        a1 = [it["id"] for it in load(CONFIG_A1)["delta"]["add_configurations"]["H9"]["items"]]
        a2cfg = load(CONFIG_A2)["delta"]
        ac = a2cfg["add_configurations"]
        self.assertEqual(list(ac), ["H10", "H11", "H12", "H13", "H14", "H15", "H16"])
        a2 = []
        for hyp, v in ac.items():
            self.assertEqual(len(v["ids"]), {"H10": 6, "H11": 3, "H12": 3, "H13": 9, "H14": 10, "H15": 3, "H16": 9}[hyp])
            for cid in v["ids"]:
                self.assertTrue(cid.startswith(hyp + "."), cid)
            a2 += v["ids"]
        self.assertEqual(len(a2), 43)
        allids = base + a1 + a2
        self.assertEqual(len(allids), 106)
        self.assertEqual(len(set(allids)), 106)
        self.assertEqual(a2cfg["bh"]["m"], 106)
        self.assertEqual(a2cfg["bh"]["q"], 0.10)
        self.assertTrue(ac["H15"]["status"].startswith("PENDING_BROKER_COLLECTION"))
        self.assertEqual(ac["H15"]["p_if_missing"], 1)
        self.assertTrue(ac["H11"]["contaminated"])
        self.assertTrue(ac["H12"]["contaminated"])


if __name__ == "__main__":
    unittest.main()
