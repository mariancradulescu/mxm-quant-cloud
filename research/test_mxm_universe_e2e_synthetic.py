"""E2E synthetic acceptance for D3c (complete + INCOMPLETE_ROSTER_REFERENCE_ABSENT) and roster-compare.

Each case runs the same module entrypoint the workflow runs:
  python -m research.mxm_universe_collect collect / check-tree
  python -m research.mxm_universe_roster_compare compare / check-tree
The broker and the custody key are synthetic. Roster pins are replaced in-process with the synthetic
fixture digests so the pin checks execute; production pin constants are not changed on disk.
No network, no dispatch.
"""
from __future__ import annotations

import hashlib
import json
import os
import subprocess
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

from research import mxm_universe_collect as u
from research import mxm_universe_roster_compare as rc

ROOT = Path(__file__).resolve().parents[1]


def _sha(b: bytes) -> str:
    return hashlib.sha256(b).hexdigest()


class SyntheticE2E(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        from cryptography.hazmat.primitives import serialization
        from cryptography.hazmat.primitives.asymmetric import rsa
        from research.custody_new import emit_public
        cls.key = rsa.generate_private_key(public_exponent=65537, key_size=2048)
        cls.pem = cls.key.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8,
                                        serialization.NoEncryption())
        cls.run_id = "424242"

    def setUp(self):
        self.tmp = Path(tempfile.mkdtemp(prefix="mxm-e2e-"))
        self.addCleanup(__import__("shutil").rmtree, self.tmp, True)

    def _recipient(self) -> Path:
        from research.custody_new import emit_public
        dest = self.tmp / "wave2-recipient"
        emit_public(self.pem, dest, self.run_id)
        return dest

    def _env(self):
        env = dict(os.environ)
        env["PYTHONPATH"] = str(ROOT)
        env["GITHUB_RUN_ID"] = self.run_id
        env["RUNNER_TEMP"] = str(self.tmp)
        env.pop("MXM_UNIFIED_PLAN", None)
        return env

    def _collect_cli(self, n: int, margin: bool, tag: str):
        out = self.tmp / ("broker-collection-" + tag)
        out.mkdir()
        (out / "revision.txt").write_text("a" * 40 + "\n")
        driver = self.tmp / ("driver-" + tag + ".py")
        driver.write_text(
            "import sys\n"
            "from research import mxm_universe_collect as u\n"
            "from research.test_mxm_universe_collect import FakeBroker\n"
            "n = int(sys.argv[1])\n"
            "u.UniverseBroker = lambda: FakeBroker(n=n)\n"
            "sys.argv = ['mxm_universe_collect'] + sys.argv[2:]\n"
            "raise SystemExit(u.main())\n"
        )
        cmd = [sys.executable, str(driver), str(n), "collect", "--lane", u.LANE_TERMS,
               "--recipient", str(self._recipient()), "--out", str(out)]
        if margin:
            cmd.append("--capture-expected-margin")
        proc = subprocess.run(cmd, cwd=ROOT, env=self._env(), capture_output=True, text=True)
        return proc, out

    def _check_tree_cli(self, out: Path):
        from research.custody_new import derive_recipient
        fp = derive_recipient(self.pem)[1]
        fh = self.tmp / "mxm-forbidden-public-hashes.txt"
        driver = self.tmp / "check-driver.py"
        driver.write_text(
            "import sys\n"
            "from research import mxm_public_contract_terms as pct\n"
            "from research import mxm_universe_collect as u\n"
            "pct.EXPECTED_RECIPIENT = sys.argv[1]\n"
            "sys.argv = ['mxm_universe_collect', 'check-tree'] + sys.argv[2:]\n"
            "raise SystemExit(u.main())\n"
        )
        cmd = [sys.executable, str(driver), fp, str(out)]
        if fh.exists():
            cmd += ["--forbidden-hashes", str(fh)]
        return subprocess.run(cmd, cwd=ROOT, env=self._env(), capture_output=True, text=True)

    def test_d3c_complete_mode_e2e_synthetic(self):
        ref = ROOT / "research" / "universe_reference_roster.json"
        self.assertFalse(ref.exists(), "reference roster must stay uncommitted")
        ref.write_text(json.dumps({"schema": u.REFERENCE_ROSTER_SCHEMA,
                                   "symbolIds": list(range(1, 5340))}) + "\n")
        self.addCleanup(lambda: ref.unlink(missing_ok=True))
        proc, out = self._collect_cli(5339, margin=True, tag="complete")
        checks = {}
        checks["collect_exit_0"] = proc.returncode == 0
        checks["valid_public_terms_present"] = (out / u.PUBLIC_TERMS_FILE).is_file()
        checks["labelled_table_absent"] = not (out / u.PUBLIC_ROSTER_INCOMPLETE_FILE).exists()
        man = json.loads((out / "manifest.json").read_text()) if (out / "manifest.json").exists() else {}
        checks["manifest_complete"] = man.get("complete") is True
        doc = json.loads((out / u.PUBLIC_TERMS_FILE).read_text()) if checks["valid_public_terms_present"] else {}
        checks["roster_5339"] = doc.get("rosterCount") == 5339
        row = (doc.get("symbols") or [{}])[0]
        checks["lot_fields_public"] = all(k in row for k in (
            "minVolumeUnits", "stepVolumeUnits", "maxVolume", "lotSize", "microContract", "minLotUnitsClass"))
        blob = b"".join(p.read_bytes() for p in out.rglob("*") if p.is_file() and "sealed" not in p.parts)
        checks["commission_not_public"] = b"preciseTradingCommissionRate" not in blob and b"\"commission\"" not in blob
        guard = self._check_tree_cli(out)
        checks["check_tree_exit_0"] = guard.returncode == 0
        checks["check_tree_guard_ok"] = "MXM_UNIVERSE_GUARD_OK" in (guard.stdout + guard.stderr)
        self.assertTrue(all(checks.values()), checks)
        self.complete_checks = checks

    def test_d3c_incomplete_roster_reference_absent_e2e_synthetic(self):
        ref = ROOT / "research" / "universe_reference_roster.json"
        self.assertFalse(ref.exists())
        proc, out = self._collect_cli(5345, margin=True, tag="absent")
        checks = {}
        checks["collect_exit_nonzero_not_valid"] = proc.returncode != 0
        labelled = out / u.PUBLIC_ROSTER_INCOMPLETE_FILE
        checks["labelled_table_present"] = labelled.is_file()
        checks["valid_public_terms_absent"] = not (out / u.PUBLIC_TERMS_FILE).exists()
        doc = json.loads(labelled.read_text()) if labelled.is_file() else {}
        checks["label"] = doc.get("rosterStatus") == "INCOMPLETE_ROSTER_REFERENCE_ABSENT"
        checks["single_reason"] = doc.get("incompleteReasons") == ["ROSTER_DRIFT_UNEXPLAINED"]
        checks["complete_false"] = doc.get("complete") is False
        row = (doc.get("symbols") or [{}])[0]
        checks["lot_fields_public"] = all(k in row for k in (
            "minVolumeUnits", "stepVolumeUnits", "maxVolume", "lotSize", "microContract", "minLotUnitsClass"))
        guard = self._check_tree_cli(out)
        checks["check_tree_accepts_labelled_tree"] = guard.returncode == 0
        self.assertTrue(all(checks.values()), {"checks": checks, "collect": proc.stderr[-500:], "guard": guard.stderr[-500:]})

    def test_roster_compare_e2e_synthetic(self):
        import research.test_mxm_universe_roster_compare as rct
        helper = rct.RosterCompareTests("test_compare_publishes_reference_roster_and_delta_only")
        helper.pem = self.pem
        from research.custody_new import derive_recipient
        helper.pub, helper.fp = derive_recipient(self.pem)
        helper.d = self.tmp
        ref = helper._reference_zip()
        d0 = helper._d0_zip()
        with zipfile.ZipFile(ref) as z:
            cipher = _sha(z.read("source.envelope.json"))
        out = self.tmp / "roster-compare"
        out.mkdir()
        driver = self.tmp / "roster-driver.py"
        driver.write_text(
            "import sys\n"
            "from research import mxm_universe_roster_compare as rc\n"
            "from research.custody_new import derive_recipient\n"
            "pins = sys.argv[1:5]\n"
            "fp = sys.argv[5]\n"
            "rc.EXPECTED_RECIPIENT = fp\n"
            "rc.read_reference.__kwdefaults__['pin_zip'] = pins[0]\n"
            "rc.read_reference.__kwdefaults__['pin_cipher'] = pins[1]\n"
            "rc.read_d0.__kwdefaults__['pin_zip'] = pins[2]\n"
            "rc.read_d0.__kwdefaults__['pin_plain'] = pins[3]\n"
            "sys.argv = ['mxm_universe_roster_compare'] + sys.argv[6:]\n"
            "raise SystemExit(rc.main())\n"
        )
        env = self._env()
        env["R3_CUSTODY_PRIVATE_KEY_PEM"] = self.pem.decode()
        # D0 plain pin is of decrypted plaintext; compute by reading through the library with empty pins.
        from research.custody import unseal_new
        with zipfile.ZipFile(d0) as z:
            plain_pin = _sha(unseal_new(z.read("sealed/symbol_universe.json.sealed"), self.pem, rc.D0_RUN_ID))
        proc = subprocess.run(
            [sys.executable, str(driver), _sha(ref.read_bytes()), cipher, _sha(d0.read_bytes()), plain_pin, helper.fp,
             "compare", "--reference-zip", str(ref), "--d0-zip", str(d0), "--out", str(out)],
            cwd=ROOT, env=env, capture_output=True, text=True)
        checks = {"compare_exit_0": proc.returncode == 0}
        if proc.returncode != 0:
            self.fail(proc.stderr[-800:] + proc.stdout[-400:])
        (out / "revision.txt").write_text("b" * 40 + "\n")
        lines = []
        for p in sorted(out.rglob("*")):
            if p.is_file() and p.name != "SHA256SUMS":
                lines.append("%s  %s" % (_sha(p.read_bytes()), p.relative_to(out).as_posix()))
        (out / "SHA256SUMS").write_text("\n".join(lines) + "\n")
        guard = subprocess.run([sys.executable, "-m", "research.mxm_universe_roster_compare", "check-tree", str(out)],
                               cwd=ROOT, env=env, capture_output=True, text=True)
        checks["check_tree_exit_0"] = guard.returncode == 0
        checks["guard_ok"] = "MXM_ROSTER_COMPARE_GUARD_OK" in (guard.stdout + guard.stderr)
        ref_doc = json.loads((out / rc.PUBLIC_REFERENCE_FILE).read_text())
        delta = json.loads((out / rc.PUBLIC_DELTA_FILE).read_text())
        checks["reference_count_5339"] = len(ref_doc["symbolIds"]) == 5339
        checks["published_fields_only"] = set(ref_doc["symbols"][0]) == {"symbolId", "symbolName", "category"}
        checks["delta_added_removed"] = delta["addedCount"] == 8 and delta["removedCount"] == 2
        text = (out / rc.PUBLIC_REFERENCE_FILE).read_text() + (out / rc.PUBLIC_DELTA_FILE).read_text()
        checks["no_margin_or_account_leak"] = all(x not in text for x in ("balance", "accountId", "currentMinMarginEur"))
        self.assertTrue(all(checks.values()), checks)


if __name__ == "__main__":
    unittest.main()
