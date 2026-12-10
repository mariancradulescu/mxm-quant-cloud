import copy,hashlib,json,tempfile,unittest
from decimal import Decimal
from pathlib import Path
from . import owner_remaining_frontier as module
from .bounded_exact_json import write
from .guard import CaptureContractError

def initial():
    return dict(Study='OWNER_COMMON_BOOK_REMAINING_INCREMENTAL_1',InputSha256='a'*64,SourcePins={'original':[1]},
        RegistrationSha256='b'*64,NativeCodeSha256='c'*64,SourceBinding=dict(SourceRun='1',ProtocolSha256='d'*64,Start=1,End=100),
        RecipientFingerprint='e'*64,Orders=0,SourceBrokerRequests=0,CloudActivated=False,
        SourceCheckpoint=dict(ContextRun='9',Items=[dict(Name='part-000000.sealed',Bytes=10,Sha256='f'*64)]),
        Files=[],SeedHeads={},BranchHeads={},SeedGenerationComplete={})

def append(journal,states,stage,path,previous=None,seed=None,index=None,complete=False,variant=0):
    raw=dict(Study=journal['Study'],InputSha256=journal['InputSha256'],**journal['SourceBinding'],Stage=stage,
        CostScenario='CENTRAL',PreviousSha256=previous,SeedSha256=seed,OfferIndex=index or 0,
        Orders=0,BrokerRequests=0,CloudActivated=False,CurrentDecisionAuthorityTransferQualified=False,
        ContinuousDrawdownCertified=False,ConcurrentLimit=8,TotalLimit=512,
        Result=dict(Complete=complete,Status='COMPLETE' if complete else 'PENDING',Variant=variant))
    if stage=='seeds':raw['Result'].update(PilotBook=dict(CashEur=Decimal('300.1234567890123456789012345')),
        Offers=[dict(Offer=dict(At=10,Key='first')),dict(Offer=dict(At=20,Key='second'))])
    with tempfile.TemporaryDirectory() as folder:
        path_raw=Path(folder)/'state.json';write(path_raw,raw);blob=path_raw.read_bytes()
    digest=hashlib.sha256(blob).hexdigest();(states/digest).write_bytes(blob)
    row=dict(Path=path,Stage=stage,CostScenario='CENTRAL',RawSha256=digest,PreviousSha256=previous,
        SeedSha256=seed,OfferIndex=index,Complete=complete,Status=('OBSERVATION_COMPLETE' if complete else
        'OBSERVATION_PREFIX_CONSERVED') if stage=='seeds' else raw['Result']['Status'],
        SealedName=path+'.sealed',ContextRun='9',SealedSha256='9'*64,PlainZipSha256='8'*64,Bytes=1,
        Custody=dict(ReleaseId=1,Tag='registered',AssetId=len(journal['Files'])+1))
    if stage=='seeds':row['PilotBook']=raw['Result']['PilotBook']
    journal['Files'].append(row)
    if stage=='seeds':journal['SeedHeads']['CENTRAL']=path;journal['SeedGenerationComplete']['CENTRAL']=complete
    else:journal['BranchHeads'][seed+'/'+str(index)]=path
    return digest

class FrontierReconciliation(unittest.TestCase):
    def fixture(self,states):
        first=initial();s0=append(first,states,'seeds','seed-CENTRAL-000000.json')
        seeds=copy.deepcopy(first);s1=append(seeds,states,'seeds','seed-CENTRAL-000001.json',previous=s0,complete=True)
        branches=copy.deepcopy(first);b0=append(branches,states,'branches','branch-CENTRAL-000001.json',seed=s0,index=0)
        b1=append(branches,states,'branches','branch-CENTRAL-000002.json',previous=b0,seed=s0,index=0,complete=True)
        return seeds,branches,s0,s1,b0,b1
    def test_join_exact_prefix_tail_and_completed_branch_without_replay_or_money_rounding(self):
        with tempfile.TemporaryDirectory() as folder:
            states=Path(folder);seeds,branches,s0,s1,b0,b1=self.fixture(states)
            original={p.name:p.read_bytes() for p in states.iterdir()}
            merged=module.reconcile([seeds,branches],states,[{'Run':1},{'Run':2}])
            by={r['Path']:r for r in merged['Files']}
            self.assertEqual(len(by),4);self.assertEqual(merged['FrontierReconciliation']['ExactDuplicateReferences'],1)
            self.assertEqual(by[merged['SeedHeads']['CENTRAL']]['RawSha256'],s1)
            self.assertEqual(by[merged['BranchHeads'][s0+'/0']]['RawSha256'],b1)
            self.assertTrue(merged['SeedGenerationComplete']['CENTRAL'])
            self.assertEqual({p.name:p.read_bytes() for p in states.iterdir()},original)
            self.assertEqual(by[merged['SeedHeads']['CENTRAL']]['PilotBook']['CashEur'],
                Decimal('300.1234567890123456789012345'))
            self.assertEqual(len({r['RawSha256'] for r in merged['Files']}),4)
            self.assertFalse(merged['FrontierReconciliation']['CounterfactualProfitsSummed'])
    def test_same_filename_in_independent_workers_gets_alias_without_rewriting_native_bytes(self):
        with tempfile.TemporaryDirectory() as folder:
            states=Path(folder);first=initial();s0=append(first,states,'seeds','seed-CENTRAL-000000.json')
            left=copy.deepcopy(first);append(left,states,'branches','branch-CENTRAL-000001.json',seed=s0,index=0)
            right=copy.deepcopy(first);append(right,states,'branches','branch-CENTRAL-000001.json',seed=s0,index=1)
            merged=module.reconcile([left,right],states,[{},{}])
            self.assertEqual(len({r['Path'] for r in merged['Files']}),3)
            self.assertEqual(len(merged['BranchHeads']),2)
            self.assertEqual(sum(r['OriginalPath']=='branch-CENTRAL-000001.json' for r in merged['Files']),2)
    def test_conflicting_children_are_refused_instead_of_choosing_better_outcome(self):
        with tempfile.TemporaryDirectory() as folder:
            states=Path(folder);first=initial();s0=append(first,states,'seeds','seed-CENTRAL-000000.json')
            left=copy.deepcopy(first);append(left,states,'seeds','seed-CENTRAL-000001.json',previous=s0,variant=1)
            right=copy.deepcopy(first);append(right,states,'seeds','seed-CENTRAL-000001.json',previous=s0,variant=2)
            with self.assertRaisesRegex(CaptureContractError,'DIVERGENT'):
                module.reconcile([left,right],states,[{},{}])
    def test_foreign_source_and_corrupt_bytes_are_refused(self):
        with tempfile.TemporaryDirectory() as folder:
            states=Path(folder);seeds,branches,*_=self.fixture(states)
            changed=copy.deepcopy(branches);changed['NativeCodeSha256']='0'*64
            with self.assertRaisesRegex(CaptureContractError,'COMMON_SOURCE'):module.reconcile([seeds,changed],states,[{},{}])
            digest=branches['Files'][-1]['RawSha256'];(states/digest).write_bytes(b'corrupt')
            with self.assertRaisesRegex(CaptureContractError,'EXACT_STATE'):module.reconcile([seeds,branches],states,[{},{}])
    def test_orphan_and_cross_domain_predecessors_are_refused(self):
        with tempfile.TemporaryDirectory() as folder:
            states=Path(folder);first=initial();s0=append(first,states,'seeds','seed-CENTRAL-000000.json')
            other=copy.deepcopy(first);append(other,states,'branches','branch-CENTRAL-000001.json',previous=s0,seed=s0,index=0)
            with self.assertRaisesRegex(CaptureContractError,'ORPHAN_OR_CROSS_DOMAIN'):
                module.reconcile([first,other],states,[{},{}])
    def test_stale_declared_local_head_is_refused(self):
        with tempfile.TemporaryDirectory() as folder:
            states=Path(folder);seeds,branches,*_=self.fixture(states)
            seeds['SeedHeads']['CENTRAL']=seeds['Files'][0]['Path'];seeds['SeedGenerationComplete']['CENTRAL']=False
            with self.assertRaisesRegex(CaptureContractError,'STALE_LOCAL_SEED_HEAD'):
                module.reconcile([seeds,branches],states,[{},{}])

if __name__=='__main__':unittest.main()
