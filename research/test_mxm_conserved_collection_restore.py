"""Synthetic and authentic-ciphertext tests for conserved collection restore."""
from __future__ import annotations

import hashlib
import json
import tempfile
import unittest
from pathlib import Path

from cryptography.hazmat.primitives import serialization
from cryptography.hazmat.primitives.asymmetric import rsa

from research.custody import seal_new
from research import mxm_conserved_collection_restore as restore

ROOT = Path(__file__).resolve().parent.parent
WORKFLOW = ROOT / ".github" / "workflows" / "mxm-conserved-collection-restore.yml"


def _keypair():
    key = rsa.generate_private_key(public_exponent=65537, key_size=2048)
    priv = key.private_bytes(
        encoding=serialization.Encoding.PEM,
        format=serialization.PrivateFormat.PKCS8,
        encryption_algorithm=serialization.NoEncryption(),
    )
    pub = key.public_key().public_bytes(
        encoding=serialization.Encoding.PEM,
        format=serialization.PublicFormat.SubjectPublicKeyInfo,
    )
    return priv, pub


class ConservedCollectionRestoreTests(unittest.TestCase):
    def test_pins_are_the_five_priority_collections(self):
        self.assertEqual(len(restore.PINS), 5)
        runs = [pin["originalRun"] for pin in restore.PINS]
        self.assertEqual(runs, [
            "50521069681",
            "50680886349",
            "50712200021",
            "50712703160",
            "50712722422",
        ])
        self.assertEqual(len(set(runs)), 5)

    def test_workflow_is_one_shot_owner_gated_and_main_only_for_decrypt(self):
        text = WORKFLOW.read_text(encoding="utf-8")
        self.assertIn("workflow_dispatch:", text)
        self.assertIn("restore_and_decrypt_five_conserved_collections", text)
        self.assertIn("github.actor == 'mariancradulescu'", text)
        self.assertIn("github.actor_id == '322088485'", text)
        self.assertIn("github.triggering_actor == 'mariancradulescu'", text)
        self.assertIn("github.run_attempt == 1", text)
        self.assertIn("environment: mxm-r3-custody-v1", text)
        self.assertIn("github.ref == 'refs/heads/main'", text)
        self.assertIn("secrets.R3_CUSTODY_PRIVATE_KEY_PEM", text)
        self.assertNotIn("mxm-r3-pepperstone-v1", text)
        self.assertNotIn("actions/download-artifact", text)
        self.assertEqual(text.count("workflow_dispatch:"), 1)
        self.assertNotIn("collection_run_id", text)

    def test_safe_rel_rejects_traversal(self):
        with self.assertRaises(SystemExit):
            restore.safe_rel("../secret")
        with self.assertRaises(SystemExit):
            restore.safe_rel("/abs")
        self.assertEqual(restore.safe_rel("./chunk-000/manifest.json"), "chunk-000/manifest.json")

    def test_reuse_plaintext_csv_and_status(self):
        csv_proof = restore.reuse_plaintext(
            "bars/JPN225-F-H1.csv",
            b"open_ms,bid,ask\n1,1,2\n2,1,2\n",
            "h1_m5_bid_ask",
        )
        self.assertEqual(csv_proof["rows"], 2)
        status = {
            "complete": True,
            "orders": 0,
            "readOnly": True,
            "plan": {"mode": "h1_m5_bid_ask"},
        }
        json_proof = restore.reuse_plaintext(
            "collection-status.json",
            json.dumps(status).encode("utf-8"),
            "h1_m5_bid_ask",
        )
        self.assertTrue(json_proof["complete"])

    def test_synthetic_decrypt_reuse_roundtrip(self):
        priv, pub = _keypair()
        run_id = "50521069681"
        status = json.dumps({
            "complete": True,
            "orders": 0,
            "readOnly": True,
            "plan": {"mode": "h1_m5_bid_ask"},
        }).encode("utf-8")
        bars = b"open_ms,bid,ask\n10,1,2\n20,1,2\n"
        files = {
            "collection-status.json": status,
            "bars/JPN225-F-H1.csv": bars,
        }
        with tempfile.TemporaryDirectory() as tmp:
            tmp_path = Path(tmp)
            extracted = tmp_path / "cipher"
            chunk = extracted / "chunk-000"
            sealed_dir = chunk / "sealed"
            sealed_dir.mkdir(parents=True)
            manifest_files = {}
            sums_lines = []
            for rel, plain in files.items():
                sealed_name = "sealed/" + rel.replace("/", "__") + ".sealed"
                sealed = seal_new(plain, pub, run_id)
                (chunk / sealed_name).write_bytes(sealed)
                digest = hashlib.sha256(sealed).hexdigest()
                sums_lines.append("%s  %s" % (digest, sealed_name))
                manifest_files[rel] = {
                    "plainBytes": len(plain),
                    "plainSha256": hashlib.sha256(plain).hexdigest(),
                    "sealed": sealed_name,
                    "sealedSha256": digest,
                }
            inner = {"files": manifest_files, "runId": run_id, "sealed": True}
            (chunk / "manifest.json").write_text(json.dumps(inner), encoding="utf-8")
            sums_lines.append("%s  manifest.json" % hashlib.sha256((chunk / "manifest.json").read_bytes()).hexdigest())
            (chunk / "SHA256SUMS").write_text("\n".join(sums_lines) + "\n", encoding="utf-8")
            (extracted / "chunk-manifest.json").write_text(json.dumps({
                "mode": "h1_m5_bid_ask",
                "symbols": ["JPN225-F"],
                "readOnly": True,
                "orderExecutionAllowed": False,
                "complete": True,
                "chunks": [{"chunkIndex": 0, "dir": "chunk-000"}],
            }), encoding="utf-8")
            pin = dict(restore.PINS[0])
            pin["sealedMembers"] = 2
            restored = {
                "originalRun": run_id,
                "extractedDir": str(extracted),
                "ExactOriginalArchiveVerified": True,
            }
            result = restore.decrypt_pin(pin, restored, tmp_path, priv)
            self.assertTrue(result["SourceDecrypted"])
            self.assertTrue(result["ReuseDemonstrated"])
            self.assertEqual(result["decryptedFiles"], 2)
            self.assertEqual(result["csvRowsParsed"], 2)
            self.assertFalse((tmp_path / ("plain-" + run_id)).exists())

    def test_authentic_git_restore_verifies_five_ciphertext_archives(self):
        with tempfile.TemporaryDirectory() as tmp:
            work = Path(tmp) / "work"
            restored = restore.restore_all(ROOT, work)
            self.assertEqual(len(restored), 5)
            for pin, item in zip(restore.PINS, restored):
                self.assertEqual(item["archiveSha256"], pin["archiveSha256"])
                self.assertEqual(item["commit"], pin["commit"])
                self.assertFalse(item["ActionsArchiveUsed"])
                self.assertFalse(item["SourceDecrypted"])
                extracted = Path(item["extractedDir"])
                self.assertTrue((extracted / "chunk-manifest.json").is_file())
                sealed = list(extracted.rglob("*.sealed"))
                self.assertEqual(len(sealed), pin["sealedMembers"])
                self.assertFalse(list(extracted.rglob("*.csv")))


if __name__ == "__main__":
    unittest.main()
