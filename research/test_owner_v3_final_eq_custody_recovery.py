import hashlib,io,json,os,tempfile,unittest,zipfile
from pathlib import Path
from unittest.mock import patch
from . import owner_v3_final_current_eq_source as final
from . import owner_v3_selective_held_source as selective
from . import owner_v3_final_eq_custody_recovery as recovery

class FinalEqCustody(unittest.TestCase):
    def test_registered_original_path_does_not_replace_selective_check(self):
        # Reproduce the original recursion path: final.check invokes dependent
        # registrations that may invoke selective.check. Keep it unmodified.
        check=selective.check
        p=final.check()
        with patch.object(selective,'preserve_registered_source') as run, patch.dict(os.environ,
                {'CAPTURE_ARTIFACT_ID':'123','CAPTURE_ARTIFACT_DIGEST':'sha256:'+'1'*64,
                 'GITHUB_RUN_ID':'456','GITHUB_SHA':'revision'},clear=True):
            final.preserve()
            run.assert_called_once_with(p,final.OUT,final.TAG,final.TITLE,final.BODY,123,'sha256:'+'1'*64,456,'revision')
        self.assertIs(selective.check,check)
        recovery.check()

    def test_registered_source_cross_run_and_remote_readback(self):
        buf=io.BytesIO()
        with zipfile.ZipFile(buf,'w') as z:
            z.writestr('receipt.json','{}');z.writestr('day-123.sealed','ciphertext fixture')
        raw=buf.getvalue();digest=hashlib.sha256(raw).hexdigest()
        meta=dict(workflow_run=dict(id=456,head_sha='original'),size_in_bytes=len(raw),digest='sha256:'+digest,expired=False)
        release=dict(id=9,draft=True,published_at=None,tag_name='tag',name='title',body='body')
        asset=dict(Name='eq-selective-456-original.zip',AssetId=10,Bytes=len(raw),Sha256=digest)
        def api(endpoint):
            if endpoint=='actions/artifacts/123':return meta
            if endpoint=='releases/9':return release
            raise AssertionError(endpoint)
        def gh(args,output=None):
            if output is not None:output.write(raw);return
            return json.dumps([[release]]).encode()
        def upload(path,rid,tag):
            self.assertEqual(path.read_bytes(),raw);self.assertEqual((rid,tag),(9,'tag'));return asset
        def readback(part,whole):
            whole.update(raw);return len(raw)
        env={'GITHUB_EVENT_NAME':'push','GITHUB_REF':'refs/heads/main','GITHUB_ACTOR_ID':'322088485',
             'GITHUB_RUN_ID':'999','GITHUB_SHA':'recovery'}
        with tempfile.TemporaryDirectory() as d,patch.dict(os.environ,env,clear=True),patch.multiple(selective.remote,
                api=api,gh=gh,upload=upload,remote_readback=readback):
            out=Path(d)
            selective.preserve_registered_source({'Study':'fixture'},out,'tag','title','body',123,digest,456,'original',len(raw))
            receipt=json.loads((out/'source-custody.json').read_text())
            self.assertEqual((receipt['OriginalRun'],receipt['OriginalRevision'],receipt['Run']),(456,'original','999'))
            self.assertTrue(receipt['CompleteRemoteReadbackVerified'])
            self.assertFalse(receipt['Published'])
            with self.assertRaises(RuntimeError):
                selective.preserve_registered_source({'Study':'fixture'},out,'tag','title','body',123,digest,999,'recovery',len(raw))
            with patch.object(selective.remote,'remote_readback',return_value=len(raw)):
                with self.assertRaises(RuntimeError):
                    selective.preserve_registered_source({'Study':'fixture'},out,'tag','title','body',123,digest,456,'original',len(raw))
