"""Verifică integritatea preînregistrării R2 și a codului arhivat, fără să execute modelul."""
import hashlib
import json
import shutil
import sys
import tempfile
import unittest
from pathlib import Path, PurePosixPath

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


# m-5 (audit intern #1315): inventarul exact al directorului research/prereg.
REQUIRED_INVENTORY_MANIFESTS = {
    "research/prereg/r0_r1_prereg_manifest.json",
    "research/prereg/val1_ab_prereg_manifest.json",
    "research/prereg/r2_prereg_commit_manifest.json",
    "research/prereg/prereg_documentation_manifest.json",
}
# Manifestul original R2 descrie sursele locale inițiale; este el însuși un fișier
# înregistrat în r2_prereg_commit_manifest.json, nu un inventar al directorului.
ARCHIVED_SOURCE_MANIFESTS = {"research/prereg/r2_manifest.json"}


def _unique_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise AssertionError("cheie JSON duplicată: %s" % key)
        result[key] = value
    return result


def check_prereg_directory(root):
    directory = root / "research" / "prereg"
    if not directory.is_dir():
        raise AssertionError("lipsește research/prereg/")
    actual = set()
    for p in directory.rglob("*"):
        rel = p.relative_to(root).as_posix()
        if p.is_symlink():
            raise AssertionError("symlink nepermis: %s" % rel)
        if not p.is_dir():
            actual.add(rel)

    loaded = {}
    manifests = set(REQUIRED_INVENTORY_MANIFESTS)
    for rel in sorted(actual):
        name = PurePosixPath(rel).name.lower()
        is_named_manifest = "manifest" in name and name.endswith(".json")
        if not rel.lower().endswith(".json"):
            continue
        try:
            data = json.loads((root / rel).read_text(encoding="utf-8"), object_pairs_hook=_unique_object)
        except (ValueError, UnicodeError) as exc:
            if is_named_manifest or rel in manifests:
                raise AssertionError("manifest invalid: %s (%s)" % (rel, exc))
            continue
        loaded[rel] = data
        if rel in ARCHIVED_SOURCE_MANIFESTS:
            continue
        if is_named_manifest or (isinstance(data, dict) and "files" in data and (
            data.get("schema") == "mxm.prereg.manifest.v1"
            or (isinstance(data["files"], list) and any(
                isinstance(e, dict) and isinstance(e.get("path"), str)
                and e["path"].startswith("research/prereg/") for e in data["files"]))
        )):
            manifests.add(rel)

    errors = []
    declared = set()
    for rel in sorted(manifests):
        path = root / rel
        if not path.is_file():
            errors.append("manifest lipsă: %s" % rel)
            continue
        data = loaded.get(rel)
        if not isinstance(data, dict) or not isinstance(data.get("files"), list) or not data["files"]:
            errors.append("manifest fără lista files: %s" % rel)
            continue
        seen = set()
        for entry in data["files"]:
            target = entry.get("path") if isinstance(entry, dict) else None
            if not isinstance(target, str) or not target:
                errors.append("intrare invalidă în %s: %r" % (rel, entry))
                continue
            pure = PurePosixPath(target)
            if pure.is_absolute() or ".." in pure.parts or pure.as_posix() != target or "\\" in target:
                errors.append("cale invalidă în %s: %s" % (rel, target))
                continue
            if target in seen:
                errors.append("intrare duplicată în %s: %s" % (rel, target))
            seen.add(target)
            if not (root / target).is_file():
                errors.append("intrare de manifest fără fișier: %s (%s)" % (target, rel))
            if target.startswith("research/prereg/"):
                declared.add(target)

    # Manifestele-rădăcină fac parte din inventar; nu își pot conține propriul hash.
    expected = declared | manifests
    unmanifested = sorted(actual - expected)
    missing = sorted(expected - actual)
    if unmanifested:
        errors.append("fișiere nemanifestate: %s" % ", ".join(unmanifested))
    if missing:
        errors.append("fișiere așteptate lipsă: %s" % ", ".join(missing))
    if errors:
        raise AssertionError("; ".join(errors))
    return actual


class PreregDirectoryInventoryTest(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.root = Path(tmp.name)
        shutil.copytree(ROOT / "research" / "prereg", self.root / "research" / "prereg")
        # Intrările externe directorului (codul R2) sunt copiate pentru a verifica existența lor.
        for manifest in (self.root / "research" / "prereg").glob("*manifest*.json"):
            data = json.loads(manifest.read_text(encoding="utf-8"))
            for entry in data.get("files", []) if isinstance(data, dict) else []:
                target = entry["path"]
                dest = self.root / target
                if not dest.exists():
                    dest.parent.mkdir(parents=True, exist_ok=True)
                    shutil.copy2(ROOT / target, dest)

    def run_inventory_on_copy(self):
        # Execută aceeași metodă de test pe copia temporară.
        global ROOT
        case = PreregDirectoryInventoryTest("test_repository_directory_matches_manifest_union")
        result = unittest.TestResult()
        case.setUp = lambda: None
        original = ROOT
        ROOT = self.root
        try:
            case.run(result)
        finally:
            ROOT = original
        return result

    def test_repository_directory_matches_manifest_union(self):
        check_prereg_directory(ROOT)

    def test_control_copy_passes(self):
        result = self.run_inventory_on_copy()
        self.assertTrue(result.wasSuccessful(), result.failures + result.errors)

    def test_mutant_unmanifested_amendment_is_killed(self):
        mutant = self.root / "research" / "prereg" / "quant-r2-minimal-risk-mechanism-prereg.A2.md"
        mutant.write_text("# Amendament A2 nemanifestat\n", encoding="utf-8")
        result = self.run_inventory_on_copy()
        self.assertEqual(result.errors, [])
        self.assertEqual(len(result.failures), 1, "mutantul m-5 a supraviețuit")
        self.assertIn("fișiere nemanifestate: research/prereg/" + mutant.name, result.failures[0][1])
        print("m-5 mutant (amendament nemanifestat): KILLED", file=sys.stderr)

    def test_mutant_manifest_entry_without_file_is_killed(self):
        (self.root / "research" / "prereg" / "quant-r2-minimal-risk-mechanism-prereg.A1.md").unlink()
        result = self.run_inventory_on_copy()
        self.assertEqual(result.errors, [])
        self.assertEqual(len(result.failures), 1)
        self.assertIn("intrare de manifest fără fișier", result.failures[0][1])

    def test_documentation_manifest_hashes(self):
        data = json.loads((ROOT / "research/prereg/prereg_documentation_manifest.json").read_text(encoding="utf-8"))
        self.assertEqual({e["path"] for e in data["files"]}, {"research/prereg/README_r0_r1.md"})
        for entry in data["files"]:
            self.assertEqual(sha256(ROOT / entry["path"]), entry["sha256"])


if __name__ == "__main__":
    unittest.main()
