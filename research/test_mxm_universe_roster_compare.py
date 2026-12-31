"""Roster comparison job (DIRECTOR ask-easj6u): pinned sources, in-memory decryption, allowlisted clear output,
fail-closed guard and workflow wiring. Synthetic sealed fixtures with an ephemeral test key only."""
from __future__ import annotations

import hashlib
import io
import json
import tempfile
import unittest
import zipfile
from pathlib import Path
from unittest import mock

from research import mxm_universe_collect as u
from research import mxm_universe_roster_compare as rc

ROOT = Path(__file__).resolve().parents[1]
WF = ROOT / ".github" / "workflows" / "mxm-universe-roster-compare.yml"


def _sha(b):
    return hashlib.sha256(b).hexdigest()


class RosterCompareTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        from cryptography.hazmat.primitives import serialization
        from cryptography.hazmat.primitives.asymmetric import rsa
        from research.custody_new import derive_recipient
        k = rsa.generate_private_key(public_exponent=65537, key_size=2048)
        cls.pem = k.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8,
                                  serialization.NoEncryption())
        cls.pub, cls.fp = derive_recipient(cls.pem)

    def setUp(self):
        self.d = Path(tempfile.mkdtemp(prefix="mxm-roster-"))
        self.addCleanup(__import__("shutil").rmtree, self.d, True)
        for target in (rc,):
            p = mock.patch.object(target, "EXPECTED_RECIPIENT", self.fp)
            p.start()
            self.addCleanup(p.stop)

    def _seal(self, obj, run_id):
        from research.custody import seal_new
        return seal_new(json.dumps(obj, sort_keys=True).encode(), self.pub, run_id)

    def _reference_zip(self, ids=None, path=None, dup=False):
        ids = list(ids if ids is not None else range(1, 5340))
        rows = [{"symbolId": i, "symbolName": "SYM%d" % i, "symbolCategoryId": 10 + i % 3,
                 "currentMinMarginEur": 12.34, "visible": True} for i in ids]
        if dup:
            rows.append(dict(rows[0]))
        bundle = {"schema": rc.REFERENCE_SCHEMA_SRC, "runId": rc.REFERENCE_RUN_ID, "rows": rows,
                  "account": {"balance": 300, "accountId": 44556677}}
        blob = self._seal(bundle, rc.REFERENCE_RUN_ID)
        receipt = {"schema": rc.REFERENCE_SCHEMA_SRC, "runId": rc.REFERENCE_RUN_ID, "complete": True,
                   "sha256": _sha(blob), "fullAccountInstrumentCount": 5339}
        p = path or self.d / "reference.zip"
        with zipfile.ZipFile(p, "w") as z:
            z.writestr("receipt.public.json", json.dumps(receipt))
            z.writestr("source.envelope.json", blob)
        return p

    def _d0_zip(self, ids=None, path=None):
        ids = list(ids if ids is not None else list(range(3, 5340)) + [6001, 6002, 6003, 6004, 6005, 6006, 6007, 6008])
        syms = [{"symbolId": i, "symbolName": "SYM%d" % i, "categoryName": "Forex", "assetClassName": "Forex",
                 "enabled": True} for i in ids]
        doc = {"schema": "mxm.broker.symbol-universe.sealed.v1", "lane": u.LANE_DISCOVERY, "symbols": syms}
        blob = self._seal(doc, rc.D0_RUN_ID)
        plain = json.dumps(doc, sort_keys=True).encode()
        manifest = {"lane": u.LANE_DISCOVERY, "runId": rc.D0_RUN_ID, "complete": False,
                    "files": {"symbol_universe.json": {"sealed": "sealed/symbol_universe.json.sealed",
                                                      "sealedSha256": _sha(blob), "plainSha256": _sha(plain)}}}
        p = path or self.d / "d0.zip"
        with zipfile.ZipFile(p, "w") as z:
            z.writestr("manifest.json", json.dumps(manifest))
            z.writestr("sealed/symbol_universe.json.sealed", blob)
        return p

    def _compare(self, ref=None, d0=None, key=None):
        out = self.d / "out"
        out.mkdir(exist_ok=True)
        rcrc = rc.compare(ref or self._reference_zip(), d0 or self._d0_zip(), out, self.pem if key is None else key,
                          pins={"reference": {"pin_zip": "", "pin_cipher": ""}, "d0": {"pin_zip": "", "pin_plain": ""}})
        return rcrc, out

    def test_compare_publishes_reference_roster_and_delta_only(self):
        code, out = self._compare()
        self.assertEqual(code, 0)
        self.assertEqual(sorted(p.relative_to(out).as_posix() for p in out.rglob("*") if p.is_file()),
                         sorted([rc.PUBLIC_DELTA_FILE, rc.PUBLIC_REFERENCE_FILE]))
        ref = json.loads((out / rc.PUBLIC_REFERENCE_FILE).read_text())
        delta = json.loads((out / rc.PUBLIC_DELTA_FILE).read_text())
        self.assertEqual(ref["schema"], u.REFERENCE_ROSTER_SCHEMA)
        self.assertEqual(ref["symbolIds"], list(range(1, 5340)))
        self.assertEqual(set(ref["symbols"][0]), {"symbolId", "symbolName", "category"})
        self.assertEqual((delta["addedCount"], delta["removedCount"]), (8, 2))
        self.assertEqual([x["symbolId"] for x in delta["removed"]], [1, 2])
        self.assertEqual(delta["added"][0]["code"], "ADDED_SINCE_REFERENCE")
        self.assertTrue(delta["withinRosterDeltaBound"])
        txt = (out / rc.PUBLIC_REFERENCE_FILE).read_text() + (out / rc.PUBLIC_DELTA_FILE).read_text()
        for bad in ("balance", "accountId", "44556677", "currentMinMarginEur", "12.34"):
            self.assertNotIn(bad, txt)
        self.assertEqual(rc.check_tree(out), 0)
        # the published reference is consumable by the collector loader
        loaded = u.load_reference_roster(out / rc.PUBLIC_REFERENCE_FILE)
        self.assertEqual(len(loaded), 5339)

    def test_consumer_applies_53_caps_to_committed_reference(self):
        code, out = self._compare()
        ref = u.load_reference_roster(out / rc.PUBLIC_REFERENCE_FILE)
        ids = list(range(3, 5340)) + list(range(6001, 6009))  # +8 / -2
        cov = u.roster_coverage(ids, ref)
        self.assertTrue(cov["explained"])
        self.assertEqual(u.discovery_reasons([{"symbolId": i} for i in ids], cov), [])
        ids_far = list(range(1, 5280))
        cov = u.roster_coverage(ids_far, ref)
        self.assertIn("ROSTER_DELTA_ABOVE_THRESHOLD", u.discovery_reasons([{"symbolId": i} for i in ids_far], cov))

    def test_fail_closed_on_wrong_key_tamper_and_duplicates(self):
        code, out = self._compare(key=b"")
        self.assertEqual(code, 1)
        self.assertFalse((out / "public").exists() and any((out / "public").iterdir()))
        code, out = self._compare(ref=self._reference_zip(dup=True))
        self.assertEqual(code, 1)
        code, out = self._compare(ref=self._reference_zip(ids=range(1, 5339)))
        self.assertEqual(code, 1)
        # pinned digests: the synthetic zips are not the pinned artifacts
        out2 = self.d / "out2"
        out2.mkdir()
        self.assertEqual(rc.compare(self._reference_zip(), self._d0_zip(), out2, self.pem), 1)

    def test_check_tree_rejects_extra_files_and_leaks(self):
        code, out = self._compare()
        (out / "public" / "leak.json").write_text("{}")
        self.assertEqual(rc.check_tree(out), 1)
        self.assertFalse((out / rc.PUBLIC_REFERENCE_FILE).exists())
        code, out = self._compare()
        d = json.loads((out / rc.PUBLIC_DELTA_FILE).read_text())
        d["balance"] = 1
        (out / rc.PUBLIC_DELTA_FILE).write_text(json.dumps(d))
        self.assertEqual(rc.check_tree(out), 1)
        code, out = self._compare()
        d = json.loads((out / rc.PUBLIC_DELTA_FILE).read_text())
        d["added"][0]["swapLong"] = 1
        (out / rc.PUBLIC_DELTA_FILE).write_text(json.dumps(d))
        self.assertEqual(rc.check_tree(out), 1)

    def test_workflow_is_main_only_custody_success_only_upload(self):
        t = WF.read_text()
        self.assertIn("environment: mxm-r3-custody-v1", t)
        self.assertIn("github.ref == 'refs/heads/main'", t)
        self.assertIn("github.run_attempt == 1", t)
        self.assertIn("R3_CUSTODY_PRIVATE_KEY_PEM: ${{ secrets.R3_CUSTODY_PRIVATE_KEY_PEM }}", t)
        self.assertNotIn("schedule:", t)
        self.assertNotIn("always()\n        uses: actions/upload-artifact", t)
        self.assertIn("if: success()\n        uses: actions/upload-artifact", t)
        self.assertIn("reference_source", t)
        self.assertNotIn("pepperstone", t.lower().replace("mxm-r3-pepperstone", ""))


if __name__ == "__main__":
    unittest.main()
