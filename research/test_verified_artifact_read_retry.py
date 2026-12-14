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
        def run(command,stdout,stderr,check,timeout):
            nonlocal calls
            calls+=1;stdout.write(b"partial-long-response" if calls==1 else b"complete")
            return SimpleNamespace(returncode=1 if calls==1 else 0,stdout=None,stderr=b"gh: Bad Gateway (HTTP 502)" if calls==1 else b"")
        with patch("subprocess.run",side_effect=run),patch("time.sleep") as wait:
            _gh_read(self.command,stream)
        self.assertEqual(stream.getvalue(),b"complete");self.assertEqual(calls,2);wait.assert_called_once_with(1)
    def test_denial_and_unknown_failure_are_not_retried_and_leave_no_bytes(self):
        for error,reason in ((b"gh: Resource not accessible by integration (HTTP 403)","HTTP_403"),
                             (b"gh: Not Found (HTTP 404)","HTTP_404"),
                             (b"unclassified fatal","UNCLASSIFIED"),
                             (b"gh: rate limit (HTTP 429)","HTTP_429"),
                             (b"HTTP 502 followed by HTTP 403","HTTP_403_502")):
            with self.subTest(error=error):
                stream=io.BytesIO()
                def run(command,stdout,stderr,check,timeout):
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
        def run(command,stdout,stderr,check,timeout):
            if "--paginate" in command:return SimpleNamespace(returncode=0,stdout=json.dumps(pages).encode(),stderr=b"")
            stdout.write(b"CONTRADICTORY")
            return SimpleNamespace(returncode=0,stdout=None,stderr=b"")
        with tempfile.TemporaryDirectory() as d,patch("subprocess.run",side_effect=run) as call,patch("time.sleep") as wait:
            dest=Path(d)/"result"
            with self.assertRaises(CaptureContractError):verified_download(11,7,digest,dest)
            self.assertFalse(dest.exists());self.assertEqual(call.call_count,2);wait.assert_not_called()
    def test_exact_verified_archive_copy_is_preserved_without_repacking(self):
        import subprocess,zipfile
        data=io.BytesIO()
        with zipfile.ZipFile(data,"w") as archive:archive.writestr("receipt.json","{}")
        payload=data.getvalue();digest=hashlib.sha256(payload).hexdigest()
        pages=[dict(artifacts=[dict(id=11,workflow_run=dict(id=7),expired=False,digest="sha256:"+digest)])]
        def run(command,stdout,stderr,check,timeout):
            if "--paginate" in command:return subprocess.CompletedProcess(command,0,json.dumps(pages).encode(),b"")
            stdout.write(payload);return subprocess.CompletedProcess(command,0,None,b"")
        with tempfile.TemporaryDirectory() as d,patch("subprocess.run",side_effect=run) as call:
            root=Path(d);target=root/"original.zip"
            verified_download(11,7,digest,root/"members",archive_copy=target)
            self.assertEqual(target.read_bytes(),payload);self.assertEqual((root/"members"/"receipt.json").read_text(),"{}")
            self.assertEqual(call.call_count,2)
            with self.assertRaises(FileExistsError):verified_download(11,7,digest,root/"other",archive_copy=target)
            self.assertEqual(target.read_bytes(),payload)
    def test_timeout_cleans_partial_data_and_has_explicit_bound(self):
        import subprocess
        stream=io.BytesIO();calls=0
        def run(command,stdout,stderr,check,timeout):
            nonlocal calls
            calls+=1
            self.assertEqual(command[:6],["gh","api","--hostname","github.com","--method","GET"])
            self.assertEqual(timeout,transport.BINARY_TIMEOUT_SECONDS)
            self.assertEqual(stderr,subprocess.PIPE);self.assertFalse(check)
            stdout.write(b"partial-long" if calls==1 else b"ok")
            if calls==1:raise subprocess.TimeoutExpired(command,timeout)
            return subprocess.CompletedProcess(command,0,None,b"")
        with patch("subprocess.run",side_effect=run),patch("time.sleep") as wait:
            _gh_read(self.command,stream)
        self.assertEqual(stream.getvalue(),b"ok");self.assertEqual(calls,2);wait.assert_called_once_with(1)
    def test_exhausted_metadata_timeouts_and_mixed_permanent_failure(self):
        import subprocess
        def run(command,stdout,stderr,check,timeout):
            self.assertEqual(timeout,transport.METADATA_TIMEOUT_SECONDS)
            raise subprocess.TimeoutExpired(command,timeout)
        with patch("subprocess.run",side_effect=run) as call,patch("time.sleep") as wait:
            with self.assertRaisesRegex(CaptureContractError,"ATTEMPT_TIMEOUT"):_gh_read(self.command)
            self.assertEqual(call.call_count,transport.MAX_ATTEMPTS)
            self.assertEqual([x.args[0] for x in wait.call_args_list],[1,2,4])
        with patch("subprocess.run",side_effect=subprocess.TimeoutExpired(self.command,1,stderr=b"HTTP 403")) as call,patch("time.sleep") as wait:
            with self.assertRaisesRegex(CaptureContractError,"HTTP_403"):_gh_read(self.command)
            call.assert_called_once();wait.assert_not_called()
    def test_stage_budget_is_shared_across_calls_and_reserves_tail(self):
        clock=[100.0];timeouts=[]
        def run(command,stdout,stderr,check,timeout):
            timeouts.append(timeout);clock[0]+=20
            if stdout is not None and hasattr(stdout,"write"):stdout.write(b"ok")
            return SimpleNamespace(returncode=0,stdout=b"ok",stderr=b"")
        with patch.object(transport.time,"monotonic",side_effect=lambda:clock[0]),patch("subprocess.run",side_effect=run) as call:
            with transport.operation_budget(100,30):
                self.assertEqual(_gh_read(self.command),b"ok")
                with transport.operation_budget(200,20):
                    _gh_read(self.command,io.BytesIO())
                clock[0]=170
                stream=io.BytesIO(b"partial")
                with self.assertRaisesRegex(CaptureContractError,"OPERATION_DEADLINE"):_gh_read(self.command,stream)
                self.assertEqual(stream.getvalue(),b"")
            self.assertEqual(call.call_count,2);self.assertEqual(timeouts,[69,49])
    def test_budget_refuses_retry_that_consumes_reserved_tail(self):
        clock=[100.0]
        def run(command,stdout,stderr,check,timeout):
            clock[0]=108.5;stdout.write(b"partial")
            return SimpleNamespace(returncode=1,stderr=b"HTTP 502")
        with patch.object(transport.time,"monotonic",side_effect=lambda:clock[0]),patch("subprocess.run",side_effect=run) as call,patch("time.sleep") as wait:
            with transport.operation_budget(20,10):
                stream=io.BytesIO()
                with self.assertRaisesRegex(CaptureContractError,"OPERATION_DEADLINE"):_gh_read(self.command,stream)
                self.assertEqual(stream.getvalue(),b"")
            call.assert_called_once();wait.assert_not_called()
    def test_release_route_retries_only_transient_and_preserves_no_partial(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);target=root/"part.001";calls=[]
            def run(command,stdout,stderr,check,timeout):
                self.assertEqual(command[0:6],["gh","release","download","tag","--repo","github.com/SYNTHETIC/ONLY"])
                self.assertFalse(target.exists());calls.append(timeout)
                target.write_bytes(b"partial" if len(calls)==1 else b"complete")
                return SimpleNamespace(returncode=1 if len(calls)==1 else 0,stdout=b"",stderr=b"HTTP 502" if len(calls)==1 else b"")
            with patch("subprocess.run",side_effect=run),patch("time.sleep"):
                self.assertEqual(transport.release_download("tag","part.001",root).read_bytes(),b"complete")
            self.assertEqual(len(calls),2);target.unlink()
            def denied(command,stdout,stderr,check,timeout):
                target.write_bytes(b"partial");return SimpleNamespace(returncode=1,stdout=b"",stderr=b"HTTP 403")
            with patch("subprocess.run",side_effect=denied) as call,patch("time.sleep") as wait:
                with self.assertRaisesRegex(CaptureContractError,"HTTP_403"):transport.release_download("tag","part.001",root)
                call.assert_called_once();wait.assert_not_called();self.assertFalse(target.exists())
                with self.assertRaisesRegex(CaptureContractError,"EXACT_NAME"):transport.release_download("tag","*",root)
    def test_failed_remote_part_does_not_change_whole_hash(self):
        from . import owner_terminal_ciphertext_custody as custody
        whole=hashlib.sha256(b"prefix")
        part=dict(Name="x",AssetId=1,Bytes=3,Sha256=hashlib.sha256(b"abc").hexdigest())
        def transfer(endpoint,output,binary):
            self.assertTrue(binary);output.write(b"bad")
        with patch.object(custody,"read_api",side_effect=transfer) as call:
            with self.assertRaisesRegex(RuntimeError,"CUSTODY_COMPLETE_REMOTE_PART_READBACK"):custody.remote_readback(part,whole)
            call.assert_called_once()
        self.assertEqual(whole.hexdigest(),hashlib.sha256(b"prefix").hexdigest())
        with patch.object(custody,"read_api",side_effect=lambda endpoint,output,binary:output.write(b"abc")):
            self.assertEqual(custody.remote_readback(part,whole),3)
        self.assertEqual(whole.hexdigest(),hashlib.sha256(b"prefixabc").hexdigest())
    def test_legacy_custody_get_adapter_consumes_bounded_transport(self):
        from . import owner_terminal_ciphertext_custody as custody
        from . import durable_research_archive as durable
        import subprocess
        stream=io.BytesIO()
        with patch.object(custody,"REPO","SYNTHETIC/ONLY"),patch("subprocess.run") as run,patch("time.sleep") as wait:
            def failed(command,stdout,stderr,check,timeout):
                if hasattr(stdout,"write"):stdout.write(b"partial")
                self.assertEqual(command[:6],["gh","api","--hostname","github.com","--method","GET"])
                return subprocess.CompletedProcess(command,1,b"",b"HTTP 404")
            run.side_effect=failed
            with self.assertRaises(transport.ReadFailure) as error:
                custody.gh(self.command[1:],stream)
            self.assertTrue(durable.absent(error.exception))
            self.assertEqual(stream.getvalue(),b"")
            run.assert_called_once();wait.assert_not_called()
            run.reset_mock()
            with self.assertRaises(CaptureContractError):
                custody.gh(["api","-f","name=value","repos/SYNTHETIC/ONLY/releases"])
            run.assert_not_called()
    def test_ciphertext_consumers_import_with_existing_frozen_guard(self):
        import subprocess,sys,hashlib,json
        from pathlib import Path
        registry=json.loads(Path("research/evidence_registry.json").read_text())
        self.assertEqual(hashlib.sha256(Path("research/guard.py").read_bytes()).hexdigest(),
            registry["frozenFileSha256"]["research/guard.py"])
        # Import with the project's pinned runtime dependencies. No broker or
        # network calls and no credentials required for this import check.
        p=subprocess.run([sys.executable,"-c",
            "import research.github_read_transport; import research.owner_canonical_durable_custody; import research.owner_canonical_later_custody"],
            capture_output=True,text=True,check=False,timeout=30)
        self.assertEqual(p.returncode,0,p.stderr)
    def test_status_classification_absolute(self):
        self.assertEqual(transport.classify(b"gh: Internal Server Error (HTTP 500)"),("HTTP_500",True))
        self.assertEqual(transport.classify(b"connection reset by peer (HTTP 403)"),("HTTP_403",False))

if __name__=="__main__":unittest.main()
