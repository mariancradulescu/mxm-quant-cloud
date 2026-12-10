import copy,json,os,tempfile,unittest
from pathlib import Path
from unittest.mock import patch
from . import owner_remaining_worker as module
from . import owner_remaining_incremental as host
from .guard import CaptureContractError

class VersionedWorker(unittest.TestCase):
    def test_completed_union_git_blob_preserves_native_decimal_money_and_refuses_wrong_identity(self):
        from .merge_eur_scenarios import exact_json
        from decimal import Decimal
        import base64,hashlib
        journal=dict(Run='9',Files=[{}],InputSha256='a'*64,PilotCash=Decimal('301.1234567890123456789012345'),
            FrontierReconciliation=dict(UniqueNativeStates=1,NativeBytesChanged=0,DivergentContinuationsAccepted=0))
        raw=exact_json(journal).encode();digest=hashlib.sha1(b'blob '+str(len(raw)).encode()+b'\0'+raw).hexdigest()
        spec=dict(ReadbackJournal=dict(GitBlobSha=digest,OriginalRun=9,NativeStates=1,SourceSha256='a'*64))
        blob=dict(encoding='base64',content=base64.b64encode(raw).decode(),size=len(raw),sha=digest)
        with patch.object(module.remote,'api',return_value=blob):
            self.assertEqual(module.journal_blob(spec)['PilotCash'],journal['PilotCash'])
            blob['sha']='0'*40
            with self.assertRaisesRegex(CaptureContractError,'GIT_HASH'):module.journal_blob(spec)
    def test_real_net10_build_is_staged_and_hash_bound_then_corruption_is_refused(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);selection=root/'selection.json';output=root/'bin'
            with patch.dict(os.environ,dict(GITHUB_OUTPUT=str(root/'github-output'),GH_TOKEN='',R3_CUSTODY_PRIVATE_KEY_PEM='')):
                module.select(None,selection);module.stage(Path('.'),selection,output)
            receipt=json.loads((output/module.RECEIPT).read_text())
            self.assertEqual(module.verify_installed(output,lambda:None),host.native_fingerprint())
            self.assertEqual(receipt['SourceRevision'],os.environ['GITHUB_SHA'])
            self.assertFalse(receipt['OfficialAlgorithmWorkerExecuted'])
            self.assertFalse(receipt['OnStartExecuted'])
            dll=output/'Mxm.Core.dll';dll.write_bytes(dll.read_bytes()[:-1])
            with self.assertRaisesRegex(CaptureContractError,'INSTALLED_HASH'):
                module.verify_installed(output,lambda:None)
    def test_legacy_manifest_selects_its_native_revision_without_current_source_substitution(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);spec=root/'spec.json';target=root/'selection.json';old='1'*40;digest='2'*64
            journal=dict(Study=host.STUDY,Run='9',Revision=old,RegistrationSha256=module.sha(host.REG),
                SourcePins=host.original.PINS,NativeCodeSha256=digest,Orders=0,SourceBrokerRequests=0,CloudActivated=False)
            raw=json.dumps(journal).encode();import hashlib
            receipt=dict(OriginalRun=9,ReleaseId=4,Tag='research-custody-remaining-incremental-9',
                Manifest=dict(AssetId=5,Bytes=len(raw),Sha256=hashlib.sha256(raw).hexdigest()))
            spec.write_text(json.dumps(receipt))
            def download(args,out):out.write(raw)
            with patch.object(host,'check'),patch.object(host,'authority'),\
                patch.object(module.remote,'api',return_value=dict(draft=True,published_at=None,tag_name=receipt['Tag'])),\
                patch.object(module.remote,'gh',side_effect=download),\
                patch.dict(os.environ,dict(GITHUB_OUTPUT=str(root/'github-output'))):
                module.select(spec,target)
            selected=json.loads(target.read_text());self.assertEqual(selected['SourceRevision'],old)
            self.assertEqual(selected['NativeCodeSha256'],digest)
            self.assertIn('frozen=true',(root/'github-output').read_text())
    def test_installed_binding_keeps_old_native_identity_when_current_sources_advance(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);rows=[]
            for name in ('Mxm.Replay.dll','Mxm.Core.dll','Mxm.Replay.deps.json','Mxm.Replay.runtimeconfig.json'):
                path=root/name;path.write_bytes(name.encode());rows.append(dict(Name=name,Bytes=path.stat().st_size,Sha256=module.sha(path)))
            receipt=dict(Study=module.STUDY,SourceRevision='1'*40,NativeCodeSha256='2'*64,
                TargetFramework='net10.0',Files=rows,BrokerRequests=0,Orders=0,CloudActivated=False,
                RealCredentialsUsed=False,OfficialAlgorithmWorkerExecuted=False)
            (root/module.RECEIPT).write_text(json.dumps(receipt))
            self.assertEqual(module.verify_installed(root,lambda:'3'*64),'2'*64)
            receipt['Files'][0]['Name']='../outside';(root/module.RECEIPT).write_text(json.dumps(receipt))
            with self.assertRaisesRegex(CaptureContractError,'RECEIPT|INSTALLED_HASH'):
                module.verify_installed(root,lambda:None)
    def test_absent_legacy_receipt_uses_the_current_source_hash(self):
        with tempfile.TemporaryDirectory() as folder:
            self.assertEqual(module.verify_installed(Path(folder),lambda:'4'*64),'4'*64)

if __name__=='__main__':unittest.main()
