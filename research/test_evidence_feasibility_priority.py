import tempfile,subprocess,unittest
from pathlib import Path
from .owner_evidence_feasibility_priority import weekly_schedule,classify
from .test_owner_eur_checkpoint import fixture,START,FIT,END
from .merge_eur_scenarios import read,exact_json
class FeasibilityPriority(unittest.TestCase):
 def test_weekly_duration_no_overlap_double_count(self):
    s=weekly_schedule(dict(schedule=[dict(startSecond=0,endSecond=10),dict(startSecond=5,endSecond=20),dict(startSecond=604790,endSecond=604800)],scheduleTimeZone='UTC'))
    self.assertEqual(s['WeeklyOpenSeconds'],30);self.assertEqual(s['LongestSessionSeconds'],30);self.assertEqual(s['ContinuousSessions'],1)
    self.assertIsNone(weekly_schedule(dict(schedule=[dict(startSecond=10,endSecond=5)])))
 def test_revisable_classification(self):
    r=dict(CollectedHistory=False,TradingMode=0,CurrentMinimumMarginCapacityPossible=None)
    self.assertEqual(classify(r,None)['EconomicResearchClass'],'INSUFFICIENT_EVIDENCE')
    a=classify(dict(r,CurrentMinimumMarginCapacityPossible=False),None)
    self.assertEqual(a['EconomicResearchClass'],'LOW_CURRENT_DIRECT_FEASIBILITY');self.assertTrue(a['ContextResearchRetained']);self.assertFalse(a['DeepHistoryRequired'])
    self.assertEqual(classify(r,dict(Funded=2,Feasible=2,Positive=1))['EconomicResearchClass'],'DIRECT_PROMISING_EXPOSED_CONDITIONAL')
 def test_global_frontier_invariants(self):
    from .owner_global_adaptive_evidence_frontier import selftest
    selftest()
 def test_positive_proxy_does_not_override_dated_block(self):
    r=dict(CollectedHistory=False,TradingMode=0,CurrentMinimumMarginCapacityPossible=True)
    for change in (dict(TradingMode=1),dict(TradingMode=2),dict(CurrentMinimumMarginCapacityPossible=False)):
        a=classify(dict(r,**change),dict(Funded=2,Feasible=2,Positive=1))
        self.assertEqual(a['EconomicResearchClass'],'LOW_CURRENT_DIRECT_FEASIBILITY')
        self.assertTrue(a['HistoricalPositiveProxyObserved'])
        self.assertTrue(a['DatedDirectConstraintObserved'])
        self.assertTrue(a['ContextResearchRetained'])
        self.assertFalse(a['CurrentPortfolioFeasibilityCertified'])
 def test_native_source_scope(self):
    with tempfile.TemporaryDirectory() as d:
        root=Path(d);fixture(root);src=read(root/'source.json')
        plan=dict(Study='SYNTHETIC',Exposure='SYNTHETIC',Start=START,End=END,SelectionFrom=FIT,EvaluationFrom=FIT+86400000,
          SourceProtocolSha256=src['ProtocolSha256'],EvidenceManifestSha256=src['EvidenceManifestSha256'],
          OriginalInstruments=[],Stresses=[0],Variants=[])
        (root/'plan.json').write_text(exact_json(plan))
        run=subprocess.run(['dotnet','src/Mxm.Replay/bin/Release/net10.0/Mxm.Replay.dll','--owner-selection-feasibility',
          str(root/'plan.json'),str(root/'source.json'),str(root/'feasibility.json'),str(root/'verified-protection')],capture_output=True,text=True)
        self.assertEqual(run.returncode,0,run.stderr[-3000:])
        report=read(root/'feasibility.json')
        self.assertEqual(report['Orders'],0);self.assertEqual(report['ThroughExclusive'],FIT+86400000)
        self.assertEqual(len(report['Markets']),2);self.assertFalse(report['PortfolioQualification'])
