import json,subprocess,tempfile,unittest
from pathlib import Path
from . import owner_v3_stop_support_readback as module
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .guard import CaptureContractError

class ExactStopSupport(unittest.TestCase):
    def test_native_maturity_conflicts_projection_and_public_price_exclusion(self):
        epoch=1577836800000;day=86400000;identity='a'*64
        rows=[dict(SourceIdentity=identity,Symbol='EURUSD',Side=1,OriginalCost=0,
            TriggerAt=epoch+(i//4)*day+(i%4+1)*1000,FillAt=epoch+(i//4)*day+(i%4+1)*1000+200,
            Stop=10,EntryBid=10,EntryAsk=10.1,ExitBid=9.98,ExitAsk=10.08,
            PlannedSlip=0,ActualSlip=0,CompleteCoverage=True,UnambiguousTrigger=True) for i in range(24)]
        quote=dict(Symbol='EURUSD',At=epoch+8*day,Bid=10,Ask=10.1,EurCredit=1,EurDebit=1,
            ExitFeePerUnit=0,ExitFeeFloor=0,MarginPerUnit=1,LiquidationSlippagePerSide=0)
        case=dict(Identity='fill',Source='fixture',Symbol='EURUSD',Side=1,Cost=0,At=quote['At'],
            Role='ENTRY_FILL_EXACT_PROJECTION',EntryAt=quote['At'],Units=1,EntryPrice=10.1,Stop=9,
            StoredReserve=2,FillQuote=quote)
        early=dict(case,Identity='early',Role='ENTRY_DECISION_FIT_ONLY',At=epoch+2*day,FillQuote=None)
        source=dict(Label='fixture',Identity=identity,Witnesses=rows)
        def run(sources,cases):
            with tempfile.TemporaryDirectory() as folder:
                a=Path(folder)/'input.json';b=Path(folder)/'output.json';write(a,dict(Sources=sources,Cases=cases))
                subprocess.run(['dotnet',str(module.HOST),'--stop-support-readback',str(a),str(b)],check=True)
                raw=b.read_text();self.assertFalse(any('"'+x+'":' in raw for x in ('Bid','Ask','Stop','EntryPrice','Witnesses')))
                return read(b)
        result=run([source],[case,early]);fill,prior=result['Reports']
        self.assertTrue(fill['NativeFitSupported']);self.assertTrue(fill['NativeProjectionSupported'])
        self.assertEqual(fill['RetainedTriggers'],24);self.assertEqual(fill['RetainedMaturityDays'],6)
        self.assertEqual(fill['EntryFloorAboveStoredReserveEur'],0)
        self.assertLess(fill['LatestAvailableAt'],case['At'])
        self.assertFalse(prior['NativeFitSupported']);self.assertEqual(prior['MatureWitnessRows'],8)
        self.assertEqual(prior['Status'],'INSUFFICIENT_MATURE_TRIGGERS')
        self.assertEqual(fill['FullMatureDaysBeforeCap'],6);self.assertTrue(fill['UncappedNativeFitSupported'])
        self.assertFalse(prior['UncappedNativeFitSupported']);self.assertFalse(fill['ReserveAppliedToOriginalBook'])
        # An older fifth day is present but a dense recent four-day stream
        # removes it from the operational 168-event suffix.
        dense=[dict(rows[0],TriggerAt=epoch+2*day+(i//50)*day+(i%50+1)*1000,
            FillAt=epoch+2*day+(i//50)*day+(i%50+1)*1000+200) for i in range(200)]
        dense.append(dict(rows[0],TriggerAt=epoch+1000,FillAt=epoch+1200))
        constrained=run([dict(source,Witnesses=dense)],[case])['Reports'][0]
        self.assertFalse(constrained['NativeFitSupported']);self.assertEqual(constrained['RetainedMaturityDays'],4)
        self.assertEqual(constrained['FullMatureDaysBeforeCap'],5);self.assertTrue(constrained['UncappedNativeFitSupported'])
        self.assertEqual(constrained['SupportPreservingMaximumEvents'],201)
        self.assertTrue(constrained['ExpandedNativeFitSupported']);self.assertEqual(constrained['ExpandedRetainedDays'],5)
        bad=dict(rows[0],ExitBid=9.99,ExitAsk=10.09)
        conflict=run([dict(source,Witnesses=rows+[bad])],[case])['Reports'][0]
        self.assertEqual(conflict['Status'],'CONTRADICTORY_MATURE_FILL_QUOTES');self.assertFalse(conflict['NativeFitSupported'])
    def test_residual_case_requires_the_exact_conserved_fill(self):
        segment=dict(FinalOverrunEur=1,Receipt=dict(PositionId='p',ReferenceBasis='ENTRY_LIFETIME',
            ResidualLifetimeNetAtFillEur=0,From=2,ClosedUnits=1,ReserveEur=3))
        fill=dict(Id='p',Kind='OPEN_FILL',At=2,RequestedAt=1,Quote=dict(At=2,Symbol='EURUSD'),
            Side=1,Units=1,Price=10,Stop=9)
        book=dict(ExposureSegments=[segment],Fills=[fill])
        self.assertEqual(len(module.cases(book,'fixture',0)),2)
        fill['Quote']['At']=1
        with self.assertRaises(CaptureContractError):module.cases(book,'fixture',0)

if __name__=='__main__':unittest.main()
