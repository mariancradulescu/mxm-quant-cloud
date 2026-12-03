import copy,gzip,hashlib,json,tempfile,unittest
from pathlib import Path
from cryptography.hazmat.primitives import serialization
from cryptography.hazmat.primitives.asymmetric import rsa
from . import owner_streaming_frontier_recovery as recovery
from . import owner_original_stage_feedback as original
from .custody import seal_new
from .guard import CaptureContractError
from .verified_research_cache import seal_files

class StreamingFrontierRecovery(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        # Ephemeral test identity only; no installed custody key is accessed.
        key=rsa.generate_private_key(public_exponent=65537,key_size=2048)
        cls.private=key.private_bytes(serialization.Encoding.PEM,serialization.PrivateFormat.PKCS8,serialization.NoEncryption())
        cls.public=key.public_key().public_bytes(serialization.Encoding.PEM,serialization.PublicFormat.SubjectPublicKeyInfo)

    def fixture(self,root):
        source=root/'synthetic.json';source.write_bytes(b'{"Synthetic":true,"Decimal":"1.0000000000000000001"}\n')
        folder=root/'sealed'
        seal_files([(source,Path('checkpoints/20/CONTROL.json'))],folder,self.public,'123',original.STUDY,
            recovery.old.SOURCE,protocol_sha=recovery.old.PROTOCOL)
        manifest=recovery.authenticated_manifest(folder,123,self.private)
        return folder,source,manifest

    def test_exact_authenticated_bytes_and_cross_run_rejection(self):
        with tempfile.TemporaryDirectory() as path:
            root=Path(path);folder,source,manifest=self.fixture(root)
            recovery.restore_rows(folder,123,self.private,{'CONTROL.json':manifest['Files'][0]},root/'restored')
            self.assertEqual(source.read_bytes(),(root/'restored/CONTROL.json').read_bytes())
            with self.assertRaises(ValueError):recovery.authenticated_manifest(folder,124,self.private)

    def test_cipher_hash_offset_and_full_file_hash_are_independent(self):
        for defect in ('cipher','offset','whole'):
            with self.subTest(defect=defect),tempfile.TemporaryDirectory() as path:
                root=Path(path);folder,_,manifest=self.fixture(root);row=copy.deepcopy(manifest['Files'][0])
                if defect=='cipher':
                    part=folder/row['Parts'][0]['File'];part.write_bytes(part.read_bytes()+b' ')
                if defect=='offset':row['Parts'][0]['Offset']=1
                if defect=='whole':row['Sha256']='f'*64
                with self.assertRaises(CaptureContractError):
                    recovery.restore_rows(folder,123,self.private,{'CONTROL.json':row},root/'restored')

    def test_authentic_wrong_source_is_rejected_without_using_its_files(self):
        with tempfile.TemporaryDirectory() as path:
            root=Path(path);folder,_,manifest=self.fixture(root);manifest['SourceSha256']='f'*64
            cipher=seal_new(gzip.compress(json.dumps(manifest).encode()),self.public,'123')
            (folder/'manifest.sealed').write_bytes(cipher)
            public=json.loads((folder/'checkpoint-receipt.json').read_text());public['ManifestCipherSha256']=hashlib.sha256(cipher).hexdigest()
            (folder/'checkpoint-receipt.json').write_text(json.dumps(public))
            with self.assertRaises(CaptureContractError):recovery.authenticated_manifest(folder,123,self.private)

    def test_safe_paths_and_original_selection_date(self):
        with tempfile.TemporaryDirectory() as path:
            root=Path(path);folder,_,manifest=self.fixture(root)
            with self.assertRaises(CaptureContractError):
                recovery.restore_rows(folder,123,self.private,{'../escaped.json':manifest['Files'][0]},root/'restored')
            self.assertFalse((root/'escaped.json').exists())
        rows=[dict(Path='checkpoints/20/'+name,Bytes=1) for name in recovery.old.REQUIRED]
        rows.append(dict(Path='checkpoints/25/CONTROL.json',Bytes=2))
        at,_,_=recovery.inventory(dict(Files=rows),dict(SelectionFrom=10,End=30))
        self.assertEqual(at,20)
        self.assertEqual(len(recovery.selection_rows(dict(Files=rows),20)),11)
        self.assertEqual(recovery.selection_rows(dict(Files=rows),10),{})

if __name__=='__main__':unittest.main()
