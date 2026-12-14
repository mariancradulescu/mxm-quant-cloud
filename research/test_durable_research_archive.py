import hashlib,io,json,tempfile,unittest,zipfile
from pathlib import Path
from unittest.mock import patch
from . import durable_research_archive as access
from .owner_v3_joint_economic_readback import member
from .guard import CaptureContractError
from .github_read_transport import ReadFailure

class DurableOriginalArchive(unittest.TestCase):
    def setUp(self):
        buffer=io.BytesIO()
        with zipfile.ZipFile(buffer,'w') as archive:archive.writestr('joint-books.sealed',b'encrypted-fixture')
        self.raw=buffer.getvalue();self.aid=16404622523
        self.p=dict(SealedArtifact=self.aid,Run=123,Revision='a'*40,ArchiveBytes=len(self.raw),
            ArchiveSha=hashlib.sha256(self.raw).hexdigest(),SealedSha=hashlib.sha256(b'encrypted-fixture').hexdigest())
        release,asset,tag,name=access.LOCATIONS[self.aid]
        self.release=dict(id=release,tag_name=tag,draft=True,published_at=None,
            assets=[dict(id=asset,name=name,state='uploaded',size=len(self.raw),digest='sha256:'+self.p['ArchiveSha'])])
        self.artifact=dict(workflow_run=dict(id=123,head_sha='a'*40),size_in_bytes=len(self.raw),
            digest='sha256:'+self.p['ArchiveSha'],expired=True)
    def run_restore(self,meta=None,error=None,raw=None,download_error=None):
        def api(endpoint):
            if endpoint.startswith('actions/'):
                if error:raise error
                return meta or self.artifact
            return self.release
        def download(args,out):
            if download_error and "actions/artifacts/" in args[-1]:
                out.write(b"partial")
                raise download_error
            out.write(self.raw if raw is None else raw)
        with tempfile.TemporaryDirectory() as folder,patch.object(access.remote,'api',side_effect=api),\
            patch.object(access.remote,'gh',side_effect=download) as used:
            target=Path(folder)/'archive.zip'
            result=access.restore(target,self.p,lambda f:member(f,self.p))
            receipt=json.loads(target.with_name('archive.zip.restore.json').read_text())
            self.assertFalse(target.with_name('archive.zip.partial').exists())
            return result,receipt,used.call_args_list
    def test_expired_exact_restore(self):
        value,receipt,calls=self.run_restore()
        self.assertEqual(value,b'encrypted-fixture')
        self.assertEqual(receipt['Route']['Kind'],'ACCEPTED_DRAFT_RELEASE')
        self.assertEqual(receipt['OriginalRun'],123)
        self.assertEqual(len(calls),1)
        self.assertIn('releases/assets/',calls[0].args[0][-1])
    def test_metadata_gone_still_restores_original_bytes(self):
        for status in ("HTTP_404","HTTP_410"):
            self.assertEqual(self.run_restore(error=ReadFailure(status))[0],b'encrypted-fixture')
    def test_live_original_remains_usable(self):
        self.artifact['expired']=False
        self.assertEqual(self.run_restore()[1]['Route']['Kind'],'ACTIONS_ORIGINAL')
    def test_auth_failure_is_not_expiry(self):
        for status in ("HTTP_403","HTTP_429","HTTP_403_404","HTTP_404_502","ATTEMPT_TIMEOUT","UNCLASSIFIED"):
            with self.subTest(status=status),self.assertRaises(ReadFailure):
                self.run_restore(error=ReadFailure(status))
        # Unknown legacy text is not proof of absence either.
        with self.assertRaises(RuntimeError):self.run_restore(error=RuntimeError("HTTP 404"))
    def test_exact_download_absence_cleans_partial_and_uses_verified_custody(self):
        self.artifact["expired"]=False
        value,receipt,calls=self.run_restore(download_error=ReadFailure("HTTP_404"))
        self.assertEqual(value,b"encrypted-fixture")
        self.assertEqual(receipt["Route"]["Kind"],"ACCEPTED_DRAFT_RELEASE")
        self.assertEqual(len(calls),2)
        with self.assertRaises(ReadFailure):
            self.run_restore(download_error=ReadFailure("HTTP_403_404"))
    def test_original_identity_failure_never_falls_back(self):
        self.artifact['workflow_run']['head_sha']='b'*40
        with self.assertRaisesRegex(CaptureContractError,'ORIGINAL_IDENTITY'):self.run_restore()
    def test_published_or_changed_asset_is_rejected(self):
        self.release['draft']=False
        with self.assertRaisesRegex(CaptureContractError,'RELEASE_IDENTITY'):self.run_restore()
        self.release['draft']=True;self.release['assets'][0]['digest']='sha256:'+'0'*64
        with self.assertRaisesRegex(CaptureContractError,'ASSET_IDENTITY'):self.run_restore()
    def test_corrupt_archive_never_becomes_a_usable_destination(self):
        with self.assertRaisesRegex(CaptureContractError,'EXACT_ORIGINAL_ARCHIVE'):self.run_restore(raw=self.raw[:-1])

if __name__=='__main__':unittest.main()
