"""Verifică integritatea preînregistrării R2 și a codului arhivat, fără să execute modelul."""
import hashlib
import json
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
MANIFEST = ROOT / "research" / "prereg" / "r2_prereg_commit_manifest.json"
MANIFEST_SHA256 = "bf8af17a6088349a2682e967df7d687fd81ad01c9b1bdb87e4766cb8947076ab"
PINNED = {
    "research/prereg/quant-r2-minimal-risk-mechanism-prereg.md": "e4db66ffe7dee93911f522a2e89b2d988b2aa45dd77487a3aab4637e62ca30eb",
    "research/prereg/quant-r2-minimal-risk-mechanism-prereg.A1.md": "3a38e07cce638fa5efcc3b22998aa913177fde65b94f12218c34771b60b33d79",
    "research/prereg/r2_manifest.json": "895fa3c486ba4f68f3d80759feda15f5b7e820bf4d280f02e34d429faee9d44c",
    "research/prereg/r2_params_exante.json": "65bd4dfde2e1735b31cf6f6f90db37d365b7f88dacbc8a3f491fdd50af06d7b3",
    "research/r2_risk/r2_model.py": "8403c6d084f3df4c90d7803eace37f26ba2f0b7c1d6d8f7866dd60d6c516f3a7",
    "research/r2_risk/rec/rec1.py": "c9a1e40c1e62849b7f6b84ba410c19d867033593a1a7853e3ebdd16d04587f8d",
    "research/r2_risk/rec/rec2.py": "590e64480ea787b212b83b862ba8b16176401ae45d4b6c7da928a8a706b79b2c",
    "research/r2_risk/rec/rec3_run.py": "2ba10e209f75ec0817cc8c9fd6db3fc83d615406afd83e6639369d2ff475babb",
    "research/r2_risk/rec/rec3_check.py": "c0a9252fdc2551febe533ff7de4bbb9e10c523fab27d3411fce698b8605f9628",
    "research/r2_risk/rec/run_rec.sh": "aa6f1ca95c48f6a4d64ee25365c19585d21aa187ced62820df04015ba91932c2",
    "research/r2_risk/run/ablate.py": "3cadb3667eb47f89a996a7b35bc634dc887712271b8935b0229c9e5d043c021c"
}


def sha256(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


class R2PreregCommitManifestTest(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.manifest = json.loads(MANIFEST.read_text(encoding="utf-8"))

    def test_manifest_and_files_sha256(self):
        self.assertEqual(sha256(MANIFEST), MANIFEST_SHA256)
        entries = self.manifest["files"]
        self.assertEqual(len(entries), len(PINNED))
        self.assertEqual({e["path"]: e["sha256"] for e in entries}, PINNED)
        for path, expected in PINNED.items():
            with self.subTest(path=path):
                self.assertEqual(sha256(ROOT / path), expected)

    def test_metadata_and_declared_deviation(self):
        m = self.manifest
        self.assertEqual(m["ablation_runs_started"], 0)
        ts = {e["path"]: e["originalTimestampEET"] for e in m["files"]}
        self.assertEqual(ts["research/prereg/quant-r2-minimal-risk-mechanism-prereg.md"], "2026-12-31 23:16:09 EET")
        self.assertEqual(ts["research/prereg/quant-r2-minimal-risk-mechanism-prereg.A1.md"], "2026-12-31 23:23:12 EET")
        self.assertIn("PROXY", m["truth_mode"])

        frozen = json.loads((ROOT / "research/prereg/r2_manifest.json").read_text(encoding="utf-8"))
        self.assertEqual(frozen["prereg"]["sha256"], PINNED["research/prereg/quant-r2-minimal-risk-mechanism-prereg.md"])
        self.assertEqual(frozen["amendments"][0]["sha256"], PINNED["research/prereg/quant-r2-minimal-risk-mechanism-prereg.A1.md"])
        self.assertEqual(frozen["exante_arithmetic"]["sha256"], PINNED["research/prereg/r2_params_exante.json"])
        for source, expected in frozen["code"].items():
            rel = source.removeprefix("r2-risk/")
            path = "research/r2_risk/" + rel.removeprefix("code/")
            if rel == "code/cost_components.json":
                continue
            with self.subTest(path=path):
                if rel == "rec/run_rec.sh":
                    self.assertEqual(len(m["deviations"]), 1)
                    d = m["deviations"][0]
                    self.assertEqual(d["path"], path)
                    self.assertEqual(d["sha256_in_r2_manifest"], expected)
                    self.assertEqual(d["sha256_committed"], PINNED[path])
                else:
                    self.assertEqual(PINNED[path], expected)

        archived = {p.relative_to(ROOT).as_posix() for p in (ROOT / "research/r2_risk").rglob("*")
                    if p.is_file() and "__pycache__" not in p.parts}
        self.assertEqual(archived, {p for p in PINNED if p.startswith("research/r2_risk/")})
        workflow = (ROOT / ".github/workflows/verify.yml").read_text(encoding="utf-8")
        self.assertIn("run: python -m unittest research.test_r2_prereg_commit_manifest -v", workflow)


if __name__ == "__main__":
    unittest.main()
