import hashlib,json,os,struct,subprocess,tempfile,unittest
from pathlib import Path
from .test_owner_eur_checkpoint import fixture,START,END
from .owner_pav1_market_time import REPLAY

class CoveredSideMarks(unittest.TestCase):
    def run_case(self,root,enabled=True,hole=False,both_old=False,ambiguous=False,crossed=False,conflict=False,future=False,session_break=False):
        fixture(root);at=START+315_000;ask_at=at-56_000;bid_at=at-40_000 if both_old else at-1
        raw=json.loads((root/'source.json').read_bytes())
        for q in raw['Tapes'][0]['Quotes']:
            if q['At']==at:q.update(BidAt=bid_at,AskAt=ask_at,Bid=100,Ask=99.99 if crossed else 100.02)
        if ambiguous:raw['Markets'][0]['AmbiguousCalendarClocks']=[at]
        if session_break:raw['Markets'][0]['ScheduledClocks'].remove(START+15_000)
        (root/'source.json').write_text(json.dumps(raw));tape=root/'verified-protection'
        prefix=hashlib.sha256(b'SYNTH_A').hexdigest()
        for side,stamp,price in [('bid',bid_at,10000000),('ask',ask_at,9999000 if crossed else 10002000)]:
            base=tape/(prefix+'-'+side+'-eer1')
            ticks=[(stamp,price)]+([(at+1,20000000)] if future and side=='ask' else [])
            base.with_suffix('.ticks').write_bytes(b''.join(struct.pack('<qq',*x) for x in ticks))
            base.with_suffix('.coverage').write_bytes(struct.pack('<qq',at-60_000,at-1 if hole and side=='ask' else END+300_000))
        records=[]
        if conflict:records=[dict(Symbol='SYNTH_A',Side='ASK',EvidenceSha256='a'*64,
            Witness=dict(Status='AUTHENTIC_LATEST_PREFIX',SearchFrom=at-60_000,SearchThrough=at,At=ask_at,Price=100.03,
                PrefixNewestFirst=True,LeadingTimestampComplete=True))]
        (root/'registry.json').write_text(json.dumps(dict(Rows=records)))
        (root/'demands.json').write_text(json.dumps([dict(Symbol='SYNTH_A',At=at,Studies=['SYNTHETIC'])]))
        env=dict(os.environ);env.pop('MXM_ECONOMIC_ALTERNATE_HELD_FX',None);env.pop('MXM_ECONOMIC_COVERED_SIDE_MARKS',None)
        if enabled:env['MXM_ECONOMIC_COVERED_SIDE_MARKS']='1'
        subprocess.run(['dotnet',REPLAY,'--owner-valuation-cause-recovery',str(root/'source.json'),str(tape),
            str(root/'registry.json'),str(root/'demands.json'),str(root/'out.json')],env=env,check=True,stdout=subprocess.DEVNULL)
        return json.loads((root/'out.json').read_bytes())
    def test_complete_latest_prefix_and_fresh_opposite_are_valuation_only(self):
        for enabled in (False,True):
            with tempfile.TemporaryDirectory() as d:
                r=self.run_case(Path(d),enabled=enabled)
                self.assertEqual(r['ResolvedBefore'],int(enabled))
                if enabled:self.assertIn('AUTHENTIC_LATEST_COVERED_SIDE_WITH_FRESH_OPPOSITE -> AUTHENTIC_LATEST_COVERED_SIDE_WITH_FRESH_OPPOSITE',r['Statuses'])
                self.assertEqual((r['Orders'],r['SourceBrokerRequests']),(0,0))
    def test_missing_coverage_inactivity_ambiguity_crossing_and_conflict_reject(self):
        for option in ('hole','both_old','ambiguous','crossed','conflict','session_break'):
            with self.subTest(option=option),tempfile.TemporaryDirectory() as d:
                self.assertEqual(self.run_case(Path(d),**{option:True})['ResolvedBefore'],0)
    def test_future_tick_cannot_replace_the_latest_observed_side(self):
        with tempfile.TemporaryDirectory() as d:
            self.assertEqual(self.run_case(Path(d),future=True)['ResolvedBefore'],1)

if __name__=='__main__':unittest.main()
