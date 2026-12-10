import json,subprocess,tempfile,unittest
from decimal import Decimal as D
from pathlib import Path
from . import owner_v3_stop_reserve_exact_readback as module
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .guard import CaptureContractError

class NativeSegmentMoney(unittest.TestCase):
    def test_native_precision_is_exact_and_altered_money_still_fails(self):
        value=D('3.1234567890123456789012345678');beyond=D('2.1234567890123456789012345678')
        r=dict(PositionId='p',From=1,Through=2,ClosedUnits=1,ReserveEur=D(1),
            ReferenceLifetimeNetEur=D('1.1234567890123456789012345678'),ResidualLifetimeNetAtFillEur=D(0),
            FragmentNetAtFillEur=D(-2),FundingKnownAtFill=True)
        segment=dict(Receipt=r,FinalFragmentNetEur=D(-2),FinalSegmentLossEur=value,FinalOverrunEur=beyond,
            SegmentLossAtFillEur=value,OverrunAtFillEur=beyond)
        book=dict(ExposureSegments=[segment],Closed=[dict(PositionId='p',ClosedAt=2,Units=1,NetEur=D(-2),GrossEur=D(-1))])
        with tempfile.TemporaryDirectory() as folder:
            a=Path(folder)/'input.json';b=Path(folder)/'output.json'
            write(a,[dict(Reference=r['ReferenceLifetimeNetEur'],Final=D(-2),Residual=0,Reserve=1,Fill=-2,FundingKnown=True)])
            subprocess.run(['dotnet','research/RiskDecimalOracle/bin/Release/net10.0/RiskDecimalOracle.dll',
                '--exposure-segments',str(a),str(b)],check=True)
            native=read(b)
        self.assertEqual(native[0]['FinalLoss'],value)
        self.assertEqual(module.arithmetic_classification(book)['PythonContext28Mismatch'],1)
        module.checkbook(book,dict(RiskOverruns=1,NET=D(-2),BRUT=D(-1)),native)
        segment['FinalOverrunEur']=D('2.1234567890123456789012345688')
        with self.assertRaises(CaptureContractError):module.checkbook(book,dict(RiskOverruns=1,NET=D(-2),BRUT=D(-1)),native)
    def test_public_residual_attribution_does_not_publish_source_prices(self):
        r=dict(PositionId='p',From=1,Through=2,ClosedUnits=1,ReferenceBasis='FIXTURE',ReserveEur=1,
            FundingKnownAtFill=True,FragmentNetAtFillEur=-2)
        segment=dict(Receipt=r,FinalSegmentLossEur=3,FinalOverrunEur=2,OverrunAtFillEur=2)
        fragment=dict(Symbol='EURUSD',NetEur=-2,GrossEur=-1,FinancingEur=0,Reason='MODEL')
        book=dict(Fills=[dict(Id='p',Kind='CLOSE_FILL',At=2,Side=1,Units=1,Price=99,Stop=90,Target=110,NativeStop=True,NativeTriggerAt=1)])
        public=module.detail(book,segment,{('p',2,1):fragment})
        self.assertEqual(public['Fills'][0]['At'],2)
        self.assertFalse(set(public['Fills'][0])&{'Price','Stop','Target'})
        self.assertTrue(public['Fills'][0]['NativeStop'])
        self.assertEqual(public['ExactClosingFillFacts'],1)
        self.assertEqual(public['ObservedNativeStopFillDelayMs'],1)
        self.assertTrue(public['OverrunAlreadyPresentAtFill'])
    def test_reservation_change_is_not_a_changed_modeled_fill(self):
        a=dict(Id='OLD/p',Kind='CLOSE_FILL',At=2,Side=1,Units=1,Price=D('1.23'),Stop=1,Target=2,
            RequestedAt=1,ReservedRisk=1,FundingReconciled=True,NativeStop=True,NativeTriggerAt=1,Quote={'Symbol':'EURUSD'})
        b=dict(a,Id='NEW/p',ReservedRisk=2)
        self.assertNotEqual(module.original.fill_sig(a),module.original.fill_sig(b))
        self.assertEqual(module.execution_signature(a),module.execution_signature(b))
        self.assertNotEqual(module.execution_signature(a),module.execution_signature(dict(b,Price=D('1.24'))))
    def test_same_reason_counts_do_not_prove_same_admission_identities(self):
        a=[dict(At=1,Symbol='EURUSD',H=1,ProposedUnits=1,Admitted=True,Reason='ADMITTED')]
        b=[dict(a[0],At=2)]
        result=module.decision_identity_comparison(a,b)
        self.assertEqual(result['OnlyOldGroups'],1);self.assertEqual(result['OnlyNewGroups'],1)
        self.assertFalse(result['CompleteOpportunityIdentityAvailable'])
