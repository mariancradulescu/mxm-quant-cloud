"""Verifică preînregistrările R0/R0-v2/R1 (bază + A1 + A2 + A3) și configurațiile R1 comise (docs, fără date)."""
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
CONFIG_A3 = PREREG / "r1_signal_discovery_config.A3.json"
R1_PREREG = PREREG / "quant-r1-signal-discovery-prereg.md"
R1_A1 = PREREG / "quant-r1-signal-discovery-prereg.A1.md"
R1_A2 = PREREG / "quant-r1-signal-discovery-prereg.A2.md"
R1_A3 = PREREG / "quant-r1-signal-discovery-prereg.A3.md"
R1_SHA = "698d099ceffc68596e902fb8786c9f79ca16ebf91f6d28abb30ab55e33221e2b"
BASE_CONFIG_SHA = "21a34f3fbeefa2e3bba51ea41bbf427da4b8531099278bb15af6a33c0cbde3a2"
A1_SHA = "f97e9f61bdabcc7060306f18a7ab610509e2f91343eb5f7f411af85dcc6529a4"
A1_CONFIG_SHA = "9d0434dcdf07471e3b521db246d5abbd68cd9a6aa6fabfe077d8e4c8d85ae061"
A2_SHA = "66d9fcc87e1b8a4aebc78674149b521a0ae7101d8ea6da6875517ac3496da055"
A2_CONFIG_SHA = "8b74ee13cac0a2919f68bd00738767cfb689ce5d709d52a19fdd1d43ae71f67d"
SCHEMA = "mxm.r1.signal-discovery-config.v1"
A3_SHA = "0f0c3496ac691b54203dd4236abf4647f76e4c268d4da0fefbc8f0b5799f0f1f"
A3_CONFIG_SHA = "e3b026cc4e0ee643b792c7b892b2ace792ec73398e7cea8c342eb6853b820128"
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
        self.assertEqual(len(self.m["files"]), 14)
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

    def test_a3_shas(self):
        self.assertEqual(sha(R1_A3), A3_SHA)
        self.assertEqual(sha(CONFIG_A3), A3_CONFIG_SHA)

    def test_a3_references_chain(self):
        a3 = load(CONFIG_A3)
        self.assertEqual(a3["schema"], SCHEMA)
        self.assertEqual(a3["base"]["sha256"], sha(CONFIG))
        prev = {a["id"]: a for a in a3["previous_amendments"]}
        self.assertEqual(set(prev), {"A1", "A2"})
        self.assertEqual(prev["A1"]["sha256"], sha(CONFIG_A1))
        self.assertEqual(prev["A1"]["doc_sha256"], sha(R1_A1))
        self.assertEqual(prev["A2"]["sha256"], sha(CONFIG_A2))
        self.assertEqual(prev["A2"]["doc_sha256"], sha(R1_A2))
        self.assertIn(A3_CONFIG_SHA, R1_A3.read_text(encoding="utf-8"))

    def test_final_expansion_after_a3_is_104_with_waves(self):
        base = expand_base(load(CONFIG))
        # A3 id_wave folosește id-uri descriptive; pentru H2 forma este H2.L24.{H}.
        desc = [("H2.L24." + d.split(".")[1]) if d.startswith("H2.") else d for _, d in base]
        a1 = [it["id"] for it in load(CONFIG_A1)["delta"]["add_configurations"]["H9"]["items"]]
        a2 = [c for v in load(CONFIG_A2)["delta"]["add_configurations"].values() for c in v["ids"]]
        a3 = load(CONFIG_A3)["delta"]
        removed = a3["remove_configurations"]["ids"]
        self.assertEqual(sorted(removed), ["H13.DOW.FRI.D1", "H13.TOM.D1"])
        before = desc + a1 + a2
        self.assertEqual(len(before), 106)
        for r in removed:
            self.assertIn(r, before)
        final = [x for x in before if x not in removed]
        self.assertEqual(len(final), 104)
        self.assertEqual(len(set(final)), 104)
        iw = a3["waves"]["id_wave"]
        self.assertEqual(set(iw), set(final))
        counts = {}
        for v in iw.values():
            counts[v] = counts.get(v, 0) + 1
        self.assertEqual(counts, {"W0": 60, "A2-1": 16, "A2-2": 22, "A2-3": 6})
        self.assertEqual(a3["waves"]["counts"], {"W0": 60, "A2-1": 16, "A2-2": 22, "A2-3": 6})
        self.assertEqual(a3["bh"]["m"], 104)
        self.assertEqual(a3["bh"]["q"], 0.10)
        self.assertTrue(a3["modify_configurations"]["H14"]["contaminated"])


if __name__ == "__main__":
    unittest.main()
