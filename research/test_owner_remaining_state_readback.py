import copy,hashlib,tempfile,unittest
from decimal import Decimal
from pathlib import Path
from . import owner_remaining_state_readback as module
from .bounded_exact_json import write
from .merge_eur_scenarios import exact_json
from .guard import CaptureContractError

def envelope(value):
    payload=exact_json(value)
    return exact_json(dict(Payload=payload,Sha256=hashlib.sha256(payload.encode()).hexdigest()))

def checkpoint(at,cash,unknown=False):
    ledger=dict(InitialCashEur=300,MonetaryDomain='MODEL_REPLAY',CashEur=cash,Clock=at,
        Positions={'P':{}},Pending={},HistoryEvidenceIncomplete=unknown,MaximumSampledDrawdown=Decimal('.02'))
    return exact_json(dict(LastAt=at,Session=envelope(dict(Ledger=envelope(ledger))),
        SourceUnknownClocks=2 if unknown else 0,GapExposures=1 if unknown else 0,
        Trips=[dict(CrossedUnknownHistory=True)] if unknown else [],
        Curve=[dict(At=at,Held=1,EquityEur=None)] if unknown else []))

def fixture(work,identity_hash,settled=False):
    initial=checkpoint(9,Decimal('301.1234567890123456789012345'))
    identity=identity_hash(initial);offer=dict(At=10,Key='P')
    seed=dict(Offers=[dict(Offer=offer,InitialBookIdentity=identity,
        InitialCashEur=Decimal('301.1234567890123456789012345'),HeldBefore=1,PendingBefore=0)],Seeds={identity:initial})
    seedpath=work/'seed-CENTRAL-000000.json';write(seedpath,dict(Result=seed));seedhash=module.sha(seedpath)
    status='SETTLED_MATCHED_COMMON_BOOK' if settled else 'REMAINING_FORK_PATH_OR_FUNDING_UNSUPPORTED'
    native=dict(InitialBookIdentity=identity,Offer=offer,OldTrips=0,ContractAlternatives=2,
        Status=status,AvailableAt=20 if settled else None,
        Chunks=[dict(Gap=not settled,Risk=False,Failure=None,
            Checkpoints=[checkpoint(20,Decimal('302.5'),unknown=not settled)])],Branches=[])
    if settled:native['Branches']=[dict(ResidualUnits=0,FinalCashEur=Decimal('302.5'),ManagedNetEur=1,
        OtherPortfolioNetEur=Decimal('.5'),MaximumSampledDrawdown=Decimal('.02')),
        dict(ResidualUnits=1,FinalCashEur=Decimal('303.5'),ManagedNetEur=Decimal('1.5'),
        OtherPortfolioNetEur=1,MaximumSampledDrawdown=Decimal('.03'))]
    branchpath=work/'branch-CENTRAL-000001.json';write(branchpath,dict(Result=native))
    rows=[dict(Path=seedpath.name,RawSha256=seedhash,Complete=True,PilotBook={},CostScenario='CENTRAL'),
        dict(Path=branchpath.name,RawSha256=module.sha(branchpath),SeedSha256=seedhash,OfferIndex=0,
            Complete=True,CostScenario='CENTRAL')]
    return dict(Run='1',InputSha256='a'*64,NativeCodeSha256='b'*64,Files=rows,
        SeedHeads=dict(CENTRAL=seedpath.name),BranchHeads={seedhash+'/0':branchpath.name}),native

class ConservedStateReadback(unittest.TestCase):
    def setUp(self):self.oracle=module.NativeIdentityOracle().__enter__()
    def tearDown(self):self.oracle.__exit__()
    def test_real_native_identity_hashes_the_json_string_object_not_raw_text(self):
        text='{"quoted":"+ < Șelimbăr >","cash":300.1234567890123456789}'
        value=self.oracle.hash(text)
        self.assertNotEqual(value,hashlib.sha256(text.encode()).hexdigest())
        self.assertEqual(value,self.oracle.hash(text))
    def test_native_unsupported_causes_preserve_initial_money_and_do_not_invent_quote_causes(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);journal,_=fixture(root,self.oracle.hash);r=module.readback(journal,root,self.oracle.hash);d=r['Domains'][0]
            self.assertEqual(d['InitialCashEur'],Decimal('301.1234567890123456789012345'))
            self.assertEqual(d['NativeCauseFlags']['GapChunks'],1)
            self.assertEqual(d['EndpointWitnesses'][0]['NewSourceUnknownClocks'],2)
            self.assertEqual(d['FirstSampledUnknownHeldAt'],20)
            self.assertEqual(d['CommonMoneyBridge'],[])
            self.assertFalse(r['LearningPromotionPerformed']);self.assertFalse(r['PerClockQuoteFailureCausesRecovered'])
    def test_common_cash_delta_is_one_domain_comparison_not_additive_portfolio_profit(self):
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder);journal,_=fixture(root,self.oracle.hash,True);r=module.readback(journal,root,self.oracle.hash)
            self.assertEqual(r['Domains'][0]['CommonMoneyBridge'][1]['DeltaCommonCashVersusClose'],1)
            self.assertEqual(r['Domains'][0]['CommonMoneyBridge'][1]['DeltaManaged'],Decimal('.5'))
            self.assertFalse(r['CounterfactualCashOrProfitSummed'])
    def test_unreconciled_money_and_false_maturity_are_rejected(self):
        for change in ('money','maturity'):
            with self.subTest(change=change),tempfile.TemporaryDirectory() as folder:
                root=Path(folder);journal,native=fixture(root,self.oracle.hash,True)
                if change=='money':native['Branches'][1]['FinalCashEur']+=1
                else:native['AvailableAt']=native['Offer']['At']
                path=root/journal['Files'][1]['Path'];write(path,dict(Result=native))
                journal['Files'][1]['RawSha256']=module.sha(path)
                with self.assertRaises(CaptureContractError):module.readback(journal,root,self.oracle.hash)
    def test_nested_ledger_envelope_tampering_is_rejected(self):
        text=checkpoint(9,300);outer=module.document(text);session=module.document(outer['Session'])
        session['Payload']+=' ';outer['Session']=exact_json(session)
        with self.assertRaisesRegex(CaptureContractError,'ENVELOPE_HASH'):module.book(exact_json(outer))

if __name__=='__main__':unittest.main()
