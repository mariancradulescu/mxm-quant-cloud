import base64
import json
import tempfile
import unittest
from pathlib import Path
from zipfile import ZipFile
from .preserve_authorized_auth_ciphertext import validate_encrypted_archive


class CiphertextArchiveChecks(unittest.TestCase):
    def pack(self, root, content, member="authentication-responses.sealed"):
        path = root / "test.zip"
        with ZipFile(path, "w") as archive:
            archive.writestr(member, json.dumps(content))
        return path

    def test_only_exact_encrypted_namespace_and_run_are_accepted(self):
        envelope = dict(version=2, namespace="MXM_NEW_PEPPERSTONE_READ_ONLY_SOURCE", workflowRunId="123",
            recipient="a" * 64, wrapped=base64.b64encode(b"x" * 256).decode(),
            nonce=base64.b64encode(b"n" * 12).decode(), ciphertext=base64.b64encode(b"c" * 32).decode())
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            self.assertTrue(validate_encrypted_archive(self.pack(root, envelope), 123))
            with self.assertRaises(ValueError):
                validate_encrypted_archive(self.pack(root, envelope), 124)
            with self.assertRaises(ValueError):
                validate_encrypted_archive(self.pack(root, dict(envelope, plaintext="PRIVATE")), 123)
            with self.assertRaises(ValueError):
                validate_encrypted_archive(self.pack(root, envelope, "unprotected-accounts.json"), 123)


if __name__ == "__main__":
    unittest.main()
