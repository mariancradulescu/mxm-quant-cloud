import copy,unittest
from .owner_v3_selective_held_source import remaining_rows
from .owner_v3_held_prefix_continuation import held_demands

class SelectiveCoverage(unittest.TestCase):
    def fixture(self):
        receipt=dict(IsOriginalGap=True,RecoveredBothCostSettings=False,Source='S',Symbol='A',At=100,Costs=[0,2])
        evidence=[dict(Source='S',Symbol='A',Side=s,At=100,ObservedAt=50,Missing=[[60,75],[76,100]],
            AlternativePrefix=False,AlternativeConflict=False) for s in ('BID','ASK')]
        policy=dict(ExpectedRemainingClocks=1,ExpectedRemainingAppearances=2,ExpectedSideDays=2,AffectedBooks={'S':[0,2]})
        return dict(Receipts=[receipt]),dict(CoverageEvidence=evidence),policy
    def test_exact_missing_union_and_recovered_exclusion(self):
        r,c,p=self.fixture();r['Receipts'].append(dict(r['Receipts'][0],At=200,RecoveredBothCostSettings=True))
        rows=remaining_rows(r,c,p)
        self.assertEqual([x['Windows'] for x in rows],[[[60,100]],[[60,100]]])
        self.assertEqual([x['AffectedSources'] for x in rows],[['S'],['S']])
    def test_missing_side_conflict_and_scope_are_refused(self):
        for mode in ('missing','conflict','overrun','registered'):
            r,c,p=self.fixture()
            if mode=='missing':c['CoverageEvidence'].pop()
            if mode=='conflict':c['CoverageEvidence'][0]['AlternativeConflict']=True
            if mode=='overrun':c['CoverageEvidence'][0]['Missing']=[[60,101]]
            if mode=='registered':p['ExpectedRows']=[]
            with self.assertRaises(Exception):remaining_rows(r,c,p)
    def test_cost_identity_is_not_silently_substituted(self):
        b=dict(Cost=2,Fills=[],Curve=[])
        with self.assertRaises(Exception):held_demands(b)
        self.assertEqual(held_demands(b,2),[])

if __name__=='__main__':unittest.main()
