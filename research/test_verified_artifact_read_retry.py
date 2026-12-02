import hashlib,io,json,os,subprocess,tempfile,unittest
from pathlib import Path
from unittest.mock import patch
from .owner_earlier_lifecycle_digest_recovery import _gh_read,verified_download
from .guard import CaptureContractError
class VerifiedArtifactRetry(unittest.TestCase):
    def test_partial_download_is_truncated_before_a_successful_retry(self):
        stream=io.BytesIO();calls=0
        def run(command,stdout,check):
            nonlocal calls
            calls+=1;stdout.write(b'partial-long-response' if calls==1 else b'complete')
            if calls==1:raise subprocess.CalledProcessError(1,command)
        with patch('subprocess.run',side_effect=run),patch('time.sleep') as wait:
            _gh_read(['gh','api','READ_ONLY'],stream)
        self.assertEqual(stream.getvalue(),b'complete');self.assertEqual(calls,2);wait.assert_called_once_with(1)
    def test_integrity_failure_is_never_retried_or_extracted(self):
        digest=hashlib.sha256(b'EXPECTED').hexdigest()
        pages=[dict(artifacts=[dict(id=11,workflow_run=dict(id=7),expired=False,digest='sha256:'+digest)])]
        def run(command,stdout,check):stdout.write(b'CONTRADICTORY')
        with tempfile.TemporaryDirectory() as d,patch.dict(os.environ,GITHUB_REPOSITORY='SYNTHETIC/ONLY'),\
            patch('subprocess.check_output',return_value=json.dumps(pages).encode()),patch('subprocess.run',side_effect=run) as call,patch('time.sleep') as wait:
            dest=Path(d)/'result'
            with self.assertRaises(CaptureContractError):verified_download(11,7,digest,dest)
            self.assertFalse(dest.exists());self.assertEqual(call.call_count,1);wait.assert_not_called()
if __name__=='__main__':unittest.main()
