import hashlib,json,os,subprocess,tempfile,unittest
from unittest.mock import patch
from types import SimpleNamespace
from cryptography.hazmat.primitives import serialization
from cryptography.hazmat.primitives.asymmetric import rsa
from decimal import Decimal
from pathlib import Path
from . import owner_remaining_incremental as module
from .guard import CaptureContractError

def key_pair():
    key=rsa.generate_private_key(public_exponent=65537,key_size=2048)
    return (key.private_bytes(serialization.Encoding.PEM,serialization.PrivateFormat.PKCS8,serialization.NoEncryption()),
        key.public_key().public_bytes(serialization.Encoding.PEM,serialization.PublicFormat.SubjectPublicKeyInfo))

def synthetic_source(path):
    start=1577836800000
    path.write_text(json.dumps(dict(Start=start,End=start+60000,SourceRun='1',ProtocolSha256='a'*64,
        Markets=[dict(Name='EURUSD',Class='FX',Contract={},TickSize=.00001,ShortAllowed=True,
            TradingMode=0,CostTermsComplete=False,Margin=[],M5=[],M15=[],H1=[],Quotes=[],
            ActiveHours=0,RequestedTickHours=0,Schedule=[],ScheduleTimeZone='UTC',Protection=None)])))
    return dict(Start=start,End=start+60000,SourceRun='1',ProtocolSha256='a'*64)

class IncrementalConservation(unittest.TestCase):
    def test_wall_budget_pauses_only_after_a_conserved_native_slice_and_resumes(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);work=root/'work';work.mkdir();public=root/'public';sealed=root/'sealed'
            binding=synthetic_source(work/'source.json');_,recipient=key_pair();(work/'recipient.pem').write_bytes(recipient)
            journal=dict(Study=module.STUDY,Run='9',Revision='b'*40,InputSha256=module.sha(work/'source.json'),
                SourceBinding=binding,SourcePins=module.original.PINS,NativeCodeSha256=module.native_fingerprint(),
                RegistrationSha256=module.sha(module.REG),Files=[],SeedHeads={},BranchHeads={},SeedGenerationComplete={},
                Orders=0,SourceBrokerRequests=0,CloudActivated=False)
            module.write(work/'journal.json',journal)
            parameters=dict(SeedFrameBudget=8192,BranchFrameBudget=64,ConcurrentLimit=2,TotalDomainLimit=12)
            elapsed=SimpleNamespace(value=0);conserve=module.conserve_result
            def conserve_then_pause(*args):
                value=conserve(*args);elapsed.value=2;return value
            with patch.object(module,'authority'),patch.object(module,'check',return_value=parameters),\
                patch.object(module,'PUBLIC',public),patch.object(module,'SEALED',sealed),\
                patch.dict(os.environ,dict(GITHUB_RUN_ID='9',GH_TOKEN='',R3_CUSTODY_PRIVATE_KEY_PEM='')):
                with patch.object(module,'time',SimpleNamespace(monotonic=lambda:elapsed.value)),\
                    patch.object(module,'conserve_result',side_effect=conserve_then_pause):
                    module.step(work,'CENTRAL','seeds',16,seconds=1,frame_budget=1)
                first=json.loads((public/'manifest.json').read_text(),parse_float=Decimal)
                self.assertEqual(len(first['Files']),1);self.assertFalse(first['SeedGenerationComplete']['CENTRAL'])
                prior=first['Files'][0]['RawSha256'];self.assertEqual(first['Files'][0]['RequestedFrameBudget'],1)
                module.step(work,'CENTRAL','seeds',16,seconds=30,frame_budget=1)
            final=json.loads((public/'manifest.json').read_text(),parse_float=Decimal)
            self.assertEqual(len(final['Files']),2);self.assertTrue(final['SeedGenerationComplete']['CENTRAL'])
            self.assertEqual(final['Files'][1]['PreviousSha256'],prior)
            self.assertEqual(final['Files'][1]['PilotBook']['CashEur'],300)
    def test_real_native_worker_emits_one_json_line_and_resumes_exactly(self):
        # A real cross-process regression for the authentic JSON framing fault.
        # Empty synthetic quotes cannot create a funded economic opportunity.
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);source=root/'source.json';synthetic_source(source)
            worker=subprocess.Popen(['dotnet','src/Mxm.Replay/bin/Release/net10.0/Mxm.Replay.dll',
                '--common-book-remaining-work-server',str(source),str(root)],stdin=subprocess.PIPE,stdout=subprocess.PIPE,
                stderr=subprocess.PIPE,text=True)
            try:
                self.assertEqual(module.read_line(worker,30),'REMAINING_WORK_SERVER_READY')
                first=dict(Stage='seeds',CostScenario='CENTRAL',FrameBudget=1,Output='seed-CENTRAL-000000.json',ConcurrentLimit=2,TotalLimit=12)
                worker.stdin.write(json.dumps(first)+'\n');worker.stdin.flush()
                ack=json.loads(module.read_line(worker,30),parse_float=Decimal)
                self.assertFalse(ack['Complete']);self.assertEqual(ack['PilotBook']['CashEur'],300)
                self.assertEqual(ack['Sha256'],module.sha(root/ack['Path']))
                second=dict(first,Output='seed-CENTRAL-000001.json',Previous=ack['Path'],PreviousSha256=ack['Sha256'])
                worker.stdin.write(json.dumps(second)+'\n');worker.stdin.flush()
                resumed=json.loads(module.read_line(worker,30),parse_float=Decimal)
                self.assertTrue(resumed['Complete']);self.assertEqual(resumed['PilotBook']['CashEur'],300)
                worker.stdin.close();self.assertEqual(worker.wait(timeout=30),0)
            finally:
                if worker.poll() is None:worker.kill();worker.wait()
                worker.stdout.close();worker.stderr.close()
    def test_bad_ack_still_conserves_atomic_native_result_in_same_failed_invocation(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);work=root/'work';work.mkdir();public=root/'public';sealed=root/'sealed'
            binding=synthetic_source(work/'source.json');private,recipient=key_pair();(work/'recipient.pem').write_bytes(recipient)
            journal=dict(Study=module.STUDY,Run='9',Revision='b'*40,InputSha256=module.sha(work/'source.json'),
                SourceBinding=binding,SourcePins=module.original.PINS,NativeCodeSha256=module.native_fingerprint(),
                RegistrationSha256=module.sha(module.REG),Files=[],SeedHeads={},BranchHeads={},SeedGenerationComplete={},
                Orders=0,SourceBrokerRequests=0,CloudActivated=False)
            module.write(work/'journal.json',journal)
            params=dict(SeedFrameBudget=1,BranchFrameBudget=1,ConcurrentLimit=2,TotalDomainLimit=12)
            read_line=module.read_line
            def corrupt_ack(worker,seconds):
                line=read_line(worker,seconds)
                return line if line=='REMAINING_WORK_SERVER_READY' else '{'
            with patch.object(module,'authority'),patch.object(module,'check',return_value=params),\
                patch.object(module,'PUBLIC',public),patch.object(module,'SEALED',sealed),\
                patch.object(module,'read_line',side_effect=corrupt_ack),\
                patch.dict(os.environ,dict(GITHUB_RUN_ID='9',GH_TOKEN='',R3_CUSTODY_PRIVATE_KEY_PEM='')):
                with self.assertRaises(json.JSONDecodeError):module.step(work,'CENTRAL','seeds',1)
            manifest=json.loads((public/'manifest.json').read_text(),parse_float=Decimal)
            self.assertEqual(len(manifest['Files']),1);row=manifest['Files'][0]
            self.assertTrue(json.loads((public/'compute-failure.json').read_text())['AtomicNativeOutputConserved'])
            archive=module.unseal_new((sealed/row['SealedName']).read_bytes(),private,'9')
            self.assertEqual(module.unpacked(archive,row['PlainZipSha256'],row['RawSha256']),
                (work/row['Path']).read_bytes())
            # A different request cannot acquire the existing native output.
            request=json.loads((work/(row['Path']+'.request')).read_text());request['TotalLimit']+=1
            with self.assertRaises(CaptureContractError):module.bound_native_ack(work/row['Path'],request,manifest)
    def test_existing_chunked_source_format_restores_exactly_and_rejects_tampering(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);source=root/'source.json';synthetic_source(source);private,recipient=key_pair()
            _,fingerprint=module.derive_recipient(private)
            provenance=root/'provenance.json';module.write(provenance,dict(Study=module.original.check()['Study'],
                Sources=module.original.PINS,InputSha256=module.sha(source),RecipientFingerprint=fingerprint,
                Orders=0,BrokerRequests=0,CloudActivated=False))
            cache_folder=root/'cache';module.seal_files([(source,'source.json'),(provenance,'provenance.json')],
                cache_folder,recipient,'9',module.STUDY,module.sha(source))
            cache=dict(ContextRun='9',Items=[dict(Name=p.name,Bytes=p.stat().st_size,Sha256=module.sha(p))
                for p in cache_folder.iterdir()])
            restored=root/'restored';module.restore_source_checkpoint(cache,restored,cache_folder,private,module.sha(source))
            self.assertEqual((restored/'source.json').read_bytes(),source.read_bytes())
            self.assertEqual((restored/'provenance.json').read_bytes(),provenance.read_bytes())
            part=next(cache_folder.glob('part-*.sealed'));part.write_bytes(part.read_bytes()[:-1])
            with self.assertRaises(CaptureContractError):
                module.restore_source_checkpoint(cache,root/'corrupt',cache_folder,private,module.sha(source))
    def test_public_manifest_does_not_round_native_decimal_money(self):
        with tempfile.TemporaryDirectory() as folder:
            path=Path(folder)/'manifest.json';amount=Decimal('300.1234567890123456789012345')
            module.write(path,dict(PilotBook=dict(CashEur=amount)))
            self.assertEqual(json.loads(path.read_text(),parse_float=Decimal)['PilotBook']['CashEur'],amount)
    def test_exact_zip_roundtrip_and_corrupt_state_refusal(self):
        raw=b'{"CashEur":300.1234567890123456789012345,"Held":[1],"Pending":[2]}'
        archive=module.packed(raw);zh=hashlib.sha256(archive).hexdigest();rh=hashlib.sha256(raw).hexdigest()
        self.assertEqual(module.unpacked(archive,zh,rh),raw)
        with self.assertRaises(CaptureContractError):module.unpacked(archive[:-1],zh,rh)
        with self.assertRaises(CaptureContractError):module.unpacked(archive,zh,'0'*64)
    def test_chronological_offers_and_exact_incomplete_domain_resume(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);name='seed-CENTRAL-000000.json';seedhash='a'*64
            (root/name).write_text(json.dumps(dict(Result=dict(Offers=[
                dict(Offer=dict(At=20,Key='late')),dict(Offer=dict(At=10,Key='early'))]))))
            journal=dict(Files=[dict(Stage='seeds',CostScenario='CENTRAL',Path=name,RawSha256=seedhash)],BranchHeads={},
                SeedHeads={},SeedGenerationComplete={})
            parameters=dict(SeedFrameBudget=100,BranchFrameBudget=4,ConcurrentLimit=2,TotalDomainLimit=12)
            request,key=module.next_request(journal,root,'CENTRAL','branches',{},parameters)
            self.assertEqual(request['OfferIndex'],1)
            pending='branch-CENTRAL-000001.json';journal['BranchHeads'][key]=pending
            bound={pending:dict(Complete=False,RawSha256='b'*64)}
            request,again=module.next_request(journal,root,'CENTRAL','branches',bound,parameters)
            self.assertEqual(again,key);self.assertEqual(request['Previous'],pending)
            self.assertEqual(request['PreviousSha256'],'b'*64)
            bound[pending]['Complete']=True
            request,_=module.next_request(journal,root,'CENTRAL','branches',bound,parameters)
            self.assertEqual(request['OfferIndex'],0)
    def test_completed_pilot_is_not_replayed(self):
        journal=dict(Files=[],SeedGenerationComplete=dict(CENTRAL=True),SeedHeads={})
        params=dict(SeedFrameBudget=100,BranchFrameBudget=4,ConcurrentLimit=2,TotalDomainLimit=12)
        self.assertEqual(module.next_request(journal,Path('.'),'CENTRAL','seeds',{},params),(None,None))

if __name__=='__main__':unittest.main()
