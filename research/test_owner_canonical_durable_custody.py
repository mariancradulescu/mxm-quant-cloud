import hashlib,json,tempfile,unittest,zipfile
from pathlib import Path
from . import owner_canonical_durable_custody as custody

class CanonicalEncryptedArchiveBoundary(unittest.TestCase):
    def archive(self,root,*,extra=False,run="123"):
        path=root/"fixture.zip";sealed=b'{"ciphertext":"synthetic encrypted-envelope fixture"}'
        receipt=dict(Schema="MXM_CANONICAL_PARTITION_CHECKPOINT_V1",Stage="A",RunId=run,
            SealedOnly=True,PublicContainsRawRecords=False,Parts=1,
            ManifestCipherSHA256=hashlib.sha256(sealed).hexdigest())
        with zipfile.ZipFile(path,"w") as z:
            z.writestr("receipt.json",json.dumps(receipt));z.writestr("manifest.sealed",sealed)
            z.writestr("part-0000000.sealed",sealed)
            if extra:z.writestr("plaintext.sqlite3",b"must never be published")
        row=["A",1,123,path.stat().st_size,hashlib.sha256(path.read_bytes()).hexdigest()]
        return path,row

    def test_exact_pinned_sealed_archive_and_crc(self):
        with tempfile.TemporaryDirectory() as d:
            p,row=self.archive(Path(d))
            self.assertTrue(custody.validate_archive(p,row)["SealedOnly"])

    def test_plaintext_member_is_refused_even_when_whole_zip_hash_matches(self):
        with tempfile.TemporaryDirectory() as d:
            p,row=self.archive(Path(d),extra=True)
            with self.assertRaises(RuntimeError):custody.validate_archive(p,row)

    def test_wrong_run_or_archive_digest_is_refused(self):
        with tempfile.TemporaryDirectory() as d:
            p,row=self.archive(Path(d),run="124")
            with self.assertRaises(RuntimeError):custody.validate_archive(p,row)
            row[2]=124;row[4]="0"*64
            with self.assertRaises(RuntimeError):custody.validate_archive(p,row)

if __name__=="__main__":unittest.main()
