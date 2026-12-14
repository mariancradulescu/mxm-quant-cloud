import hashlib,io,json,os,tempfile,unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch
from .owner_earlier_lifecycle_digest_recovery import _gh_read,verified_download
from . import github_read_transport as transport
from .guard import CaptureContractError

class VerifiedArtifactRetry(unittest.TestCase):
    def setUp(self):
        self.repo=patch.dict(os.environ,GITHUB_REPOSITORY="SYNTHETIC/ONLY")
        self.repo.start();self.addCleanup(self.repo.stop)
        self.command=["gh","api","repos/SYNTHETIC/ONLY/actions/artifacts/11/zip"]
    def test_partial_download_is_truncated_before_a_successful_retry(self):
        stream=io.BytesIO();calls=0
        def run(command,stdout,stderr,check):
            nonlocal calls
            calls+=1;stdout.write(b"partial-long-response" if calls==1 else b"complete")
            return SimpleNamespace(returncode=1 if calls==1 else 0,stdout=None,stderr=b"gh: Bad Gateway (HTTP 502)" if calls==1 else b"")
        with patch("subprocess.run",side_effect=run),patch("time.sleep") as wait:
            _gh_read(self.command,stream)
        self.assertEqual(stream.getvalue(),b"complete");self.assertEqual(calls,2);wait.assert_called_once_with(1)
    def test_denial_and_unknown_failure_are_not_retried_and_leave_no_bytes(self):
        for error,reason in ((b"gh: Resource not accessible by integration (HTTP 403)","HTTP_403"),
                             (b"gh: Not Found (HTTP 404)","HTTP_404"),
                             (b"unclassified fatal","UNCLASSIFIED")):
            with self.subTest(error=error):
                stream=io.BytesIO()
                def run(command,stdout,stderr,check):
                    stdout.write(b"partial")
                    return SimpleNamespace(returncode=1,stdout=None,stderr=error)
                with patch("subprocess.run",side_effect=run) as call,patch("time.sleep") as wait:
                    with self.assertRaisesRegex(CaptureContractError,reason):_gh_read(self.command,stream)
                    self.assertEqual(stream.getvalue(),b"");call.assert_called_once();wait.assert_not_called()
    def test_read_scope_rejects_writes_and_wrong_repository_before_transport(self):
        for command in (["gh","api","--method","POST","repos/SYNTHETIC/ONLY/releases"],
                        ["gh","api","repos/OTHER/REPO/releases"],["gh","release","upload","tag","file"],
                        ["gh","api","-f","name=value","repos/SYNTHETIC/ONLY/releases"]):
            with patch("subprocess.run") as call:
                with self.assertRaises(CaptureContractError):_gh_read(command)
                call.assert_not_called()
    def test_integrity_failure_is_never_retried_or_extracted(self):
        digest=hashlib.sha256(b"EXPECTED").hexdigest()
        pages=[dict(artifacts=[dict(id=11,workflow_run=dict(id=7),expired=False,digest="sha256:"+digest)])]
        def run(command,stdout,stderr,check):
            if "--paginate" in command:return SimpleNamespace(returncode=0,stdout=json.dumps(pages).encode(),stderr=b"")
            stdout.write(b"CONTRADICTORY")
            return SimpleNamespace(returncode=0,stdout=None,stderr=b"")
        with tempfile.TemporaryDirectory() as d,patch("subprocess.run",side_effect=run) as call,patch("time.sleep") as wait:
            dest=Path(d)/"result"
            with self.assertRaises(CaptureContractError):verified_download(11,7,digest,dest)
            self.assertFalse(dest.exists());self.assertEqual(call.call_count,2);wait.assert_not_called()
    def test_status_classification_absolute(self):
        self.assertEqual(transport.classify(b"gh: Internal Server Error (HTTP 500)"),("HTTP_500",True))
        self.assertEqual(transport.classify(b"connection reset by peer (HTTP 403)"),("HTTP_403",False))

if __name__=="__main__":unittest.main()
