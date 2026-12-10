import hashlib,json,tempfile,unittest
from decimal import Decimal
from pathlib import Path
from . import owner_remaining_incremental as module
from .guard import CaptureContractError

class IncrementalConservation(unittest.TestCase):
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
