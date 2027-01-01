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



class RosterSurvivorTests(RosterCompareTests):
    """Kill roster mutants that earlier tests missed because another guard failed first,
    or because only the exit code was asserted."""

    def _pins(self, ref, d0, **over):
        pins = {
            "reference": {"pin_zip": _sha(Path(ref).read_bytes()), "pin_cipher": ""},
            "d0": {"pin_zip": _sha(Path(d0).read_bytes()), "pin_plain": ""},
        }
        for side, key, val in over.get("items", []):
            pins[side][key] = val
        return pins

    def _run(self, ref, d0, out, key=None, pins=None):
        import io
        from contextlib import redirect_stderr
        err = io.StringIO()
        with redirect_stderr(err):
            code = rc.compare(ref, d0, out, self.pem if key is None else key, pins=pins)
        return code, err.getvalue()

    def _rewrite_reference(self, mutate_receipt=None, mutate_envelope=None, ids=None, dup_keep_count=False):
        src = self._reference_zip(ids=ids)
        dst = self.d / ("ref-rw-%d.zip" % len(list(self.d.glob("ref-rw-*.zip"))))
        with zipfile.ZipFile(src) as z:
            receipt = json.loads(z.read("receipt.public.json"))
            blob = z.read("source.envelope.json")
        if dup_keep_count:
            from research.custody import unseal_new, seal_new
            bundle = json.loads(unseal_new(blob, self.pem, rc.REFERENCE_RUN_ID))
            bundle["rows"][-1] = dict(bundle["rows"][0])
            blob = seal_new(json.dumps(bundle, sort_keys=True).encode(), self.pub, rc.REFERENCE_RUN_ID)
            receipt["sha256"] = _sha(blob)
        if mutate_receipt:
            mutate_receipt(receipt)
        if mutate_envelope:
            blob = mutate_envelope(blob)
            receipt["sha256"] = _sha(blob)
        with zipfile.ZipFile(dst, "w") as z:
            z.writestr("receipt.public.json", json.dumps(receipt))
            z.writestr("source.envelope.json", blob)
        return dst

    def test_R01_reference_zip_pin_is_checked_when_cipher_pin_matches(self):
        ref, d0 = self._reference_zip(), self._d0_zip()
        with zipfile.ZipFile(ref) as z:
            cipher = _sha(z.read("source.envelope.json"))
        pins = {"reference": {"pin_zip": "0" * 64, "pin_cipher": cipher},
                "d0": {"pin_zip": "", "pin_plain": ""}}
        out = self.d / "r01"
        code, err = self._run(ref, d0, out, pins=pins)
        self.assertEqual(code, 1)
        self.assertIn("REFERENCE_ZIP_DIGEST_MISMATCH", err)

    def test_R02_reference_cipher_pin_is_checked_when_zip_pin_matches(self):
        ref, d0 = self._reference_zip(), self._d0_zip()
        pins = {"reference": {"pin_zip": _sha(ref.read_bytes()), "pin_cipher": "0" * 64},
                "d0": {"pin_zip": "", "pin_plain": ""}}
        code, err = self._run(ref, d0, self.d / "r02", pins=pins)
        self.assertEqual(code, 1)
        self.assertIn("REFERENCE_CIPHERTEXT_DIGEST_MISMATCH", err)

    def test_R03_reference_receipt_count_checked_with_full_rows(self):
        ref = self._rewrite_reference(mutate_receipt=lambda r: r.__setitem__("fullAccountInstrumentCount", 1))
        d0 = self._d0_zip()
        pins = {"reference": {"pin_zip": "", "pin_cipher": ""}, "d0": {"pin_zip": "", "pin_plain": ""}}
        code, err = self._run(ref, d0, self.d / "r03", pins=pins)
        self.assertEqual(code, 1)
        self.assertIn("REFERENCE_RECEIPT_INVALID", err)

    def test_R05_duplicate_id_rejected_when_row_count_stays_5339(self):
        ref = self._rewrite_reference(dup_keep_count=True)
        d0 = self._d0_zip()
        pins = {"reference": {"pin_zip": "", "pin_cipher": ""}, "d0": {"pin_zip": "", "pin_plain": ""}}
        code, err = self._run(ref, d0, self.d / "r05", pins=pins)
        self.assertEqual(code, 1)
        self.assertIn("REFERENCE_DUPLICATE_SYMBOL_ID", err)

    def test_R06_envelope_run_binding_has_distinct_code(self):
        def mut(blob):
            env = json.loads(blob)
            env["workflowRunId"] = "1"
            return json.dumps(env, sort_keys=True).encode()
        ref = self._rewrite_reference(mutate_envelope=mut)
        d0 = self._d0_zip()
        pins = {"reference": {"pin_zip": "", "pin_cipher": ""}, "d0": {"pin_zip": "", "pin_plain": ""}}
        code, err = self._run(ref, d0, self.d / "r06", pins=pins)
        self.assertEqual(code, 1)
        self.assertIn("ENVELOPE_RUN_BINDING_INVALID", err)

    def test_R07_d0_plaintext_pin_checked_when_manifest_digest_matches(self):
        ref, d0 = self._reference_zip(), self._d0_zip()
        pins = {"reference": {"pin_zip": "", "pin_cipher": ""},
                "d0": {"pin_zip": "", "pin_plain": "0" * 64}}
        code, err = self._run(ref, d0, self.d / "r07", pins=pins)
        self.assertEqual(code, 1)
        self.assertIn("D0_PLAIN_SHA256_MISMATCH", err)

    def test_R08_missing_key_has_distinct_code(self):
        ref, d0 = self._reference_zip(), self._d0_zip()
        pins = {"reference": {"pin_zip": "", "pin_cipher": ""}, "d0": {"pin_zip": "", "pin_plain": ""}}
        code, err = self._run(ref, d0, self.d / "r08", key=b"", pins=pins)
        self.assertEqual(code, 1)
        self.assertIn("CUSTODY_KEY_MISSING", err)

    def test_R09_wrong_installed_key_has_distinct_code(self):
        from cryptography.hazmat.primitives import serialization
        from cryptography.hazmat.primitives.asymmetric import rsa
        other = rsa.generate_private_key(public_exponent=65537, key_size=2048)
        pem = other.private_bytes(serialization.Encoding.PEM, serialization.PrivateFormat.PKCS8,
                                  serialization.NoEncryption())
        ref, d0 = self._reference_zip(), self._d0_zip()
        pins = {"reference": {"pin_zip": "", "pin_cipher": ""}, "d0": {"pin_zip": "", "pin_plain": ""}}
        code, err = self._run(ref, d0, self.d / "r09", key=pem, pins=pins)
        self.assertEqual(code, 1)
        self.assertIn("INSTALLED_KEY_RECIPIENT_MISMATCH", err)

    def test_R18_compare_failure_deletes_previous_clear_files(self):
        code, out = self._compare()
        self.assertEqual(code, 0)
        self.assertTrue((out / rc.PUBLIC_REFERENCE_FILE).is_file())
        pins = {"reference": {"pin_zip": "", "pin_cipher": ""}, "d0": {"pin_zip": "", "pin_plain": ""}}
        code, err = self._run(self._reference_zip(), self._d0_zip(), out, key=b"", pins=pins)
        self.assertEqual(code, 1)
        self.assertFalse((out / rc.PUBLIC_REFERENCE_FILE).exists())
        self.assertFalse((out / rc.PUBLIC_DELTA_FILE).exists())

    def test_R20_delta_bound_flag_false_above_53(self):
        d0 = self._d0_zip(ids=list(range(1, 5340 - 0)) + list(range(7000, 7060)))
        # observed = 5339 + 60 added, removed 0 -> above 53
        code, out = self._compare(d0=d0)
        self.assertEqual(code, 0)
        delta = json.loads((out / rc.PUBLIC_DELTA_FILE).read_text())
        self.assertGreater(delta["addedCount"], 53)
        self.assertFalse(delta["withinRosterDeltaBound"])

    def test_R14_R15_check_tree_rejects_forged_published_counts_and_overlap(self):
        code, out = self._compare()
        self.assertEqual(code, 0)
        refp = out / rc.PUBLIC_REFERENCE_FILE
        delp = out / rc.PUBLIC_DELTA_FILE
        ref = json.loads(refp.read_text())
        delta = json.loads(delp.read_text())
        # R15: an added id that is already in the reference
        forged = json.loads(json.dumps(delta))
        forged["added"][0]["symbolId"] = ref["symbolIds"][10]
        delp.write_text(json.dumps(forged))
        self.assertEqual(rc.check_tree(out), 1)
        code, out = self._compare()
        self.assertEqual(code, 0)
        refp = out / rc.PUBLIC_REFERENCE_FILE
        delp = out / rc.PUBLIC_DELTA_FILE
        ref = json.loads(refp.read_text())
        delta = json.loads(delp.read_text())
        # R14: published reference shortened below 5339, with delta counts kept consistent
        # drop removed id 1 from the published reference AND from delta.removed so only the 5339 count can reject
        short_ref = json.loads(json.dumps(ref))
        short_ref["symbolIds"] = [i for i in short_ref["symbolIds"] if i != 1]
        short_ref["symbols"] = [x for x in short_ref["symbols"] if x["symbolId"] != 1]
        short_delta = json.loads(json.dumps(delta))
        short_delta["removed"] = [x for x in short_delta["removed"] if x["symbolId"] != 1]
        short_delta["removedCount"] = len(short_delta["removed"])
        short_delta["referenceCount"] = len(short_ref["symbolIds"])
        short_delta["observedDeltaVsReference"] = short_delta["observedCount"] - short_delta["referenceCount"]
        refp.write_text(json.dumps(short_ref))
        delp.write_text(json.dumps(short_delta))
        self.assertEqual(rc.check_tree(out), 1)

    def test_W05_reference_artifact_id_pin_present(self):
        t = WF.read_text()
        self.assertIn('[ "$IN_REF_ID" = "13375915680" ]', t)
        self.assertIn("MXM_REFERENCE_ARTIFACT_NOT_PINNED", t)

if __name__ == "__main__":
    unittest.main()
