"""Synthetic valuation-only FX contract; no source or profit claim."""
import hashlib,json,os,struct,subprocess,tempfile,unittest
from pathlib import Path
from .test_owner_eur_checkpoint import fixture,START,END
from .owner_pav1_market_time import REPLAY

class FrozenWallTimeFx(unittest.TestCase):
    def run_case(self,root,enabled=True,hole=False,old=False,crossed=False,conflict=False,future=False):
        fixture(root);at=START+315_000;name='FX_EURUSD'
        raw=json.loads((root/'source.json').read_text())
        raw['Markets'][0]['Market']['Contract']['QuoteAsset']='USD'
        raw['Markets'][0]['Market']['DatedDevelopment']['Contract']['QuoteAsset']='USD'
        raw['Routes']['USD']=[dict(Symbol=name,BaseAsset='EUR',QuoteAsset='USD')]
        stamp=at-(7_200_001 if old else 56_000)
        raw['Tapes'].append(dict(Name=name,Quotes=[dict(At=at,BidAt=stamp,AskAt=stamp,Bid=1.10,Ask=1.09 if crossed else 1.1002,Path=None)],FundingQuotes=[]))
        (root/'source.json').write_text(json.dumps(raw));tape=root/'verified-protection'
        prefix=hashlib.sha256(name.encode()).hexdigest()
        for side,price in [('bid',110000),('ask',109000 if crossed else 110020)]:
            base=tape/(prefix+'-'+side+'-eer1')
            ticks=[(stamp,price)]+([(at+1,200000)] if future else [])
            base.with_suffix('.ticks').write_bytes(b''.join(struct.pack('<qq',*x) for x in ticks))
            base.with_suffix('.coverage').write_bytes(struct.pack('<qq',stamp-1,at-1 if hole else END+300_000))
        rows=[]
        if conflict:rows=[dict(Symbol=name,Side='ASK',EvidenceSha256='a'*64,
            Witness=dict(Status='AUTHENTIC_LATEST_PREFIX',SearchFrom=stamp-1,SearchThrough=at,At=stamp,Price=1.1003,
                PrefixNewestFirst=True,LeadingTimestampComplete=True))]
        (root/'registry.json').write_text(json.dumps(dict(Rows=rows)))
        (root/'demands.json').write_text(json.dumps([dict(Symbol='SYNTH_A',At=at,Studies=['SYNTHETIC'])]))
        env=dict(os.environ)
        for key in ('MXM_ECONOMIC_ALTERNATE_HELD_FX','MXM_ECONOMIC_COVERED_SIDE_MARKS'):env.pop(key,None)
        command='--owner-frozen-fx-walltime-diagnostic' if enabled else '--owner-valuation-cause-recovery'
        subprocess.run(['dotnet',REPLAY,command,str(root/'source.json'),str(tape),str(root/'registry.json'),
            str(root/'demands.json'),str(root/'out.json')],env=env,check=True,stdout=subprocess.DEVNULL)
        return json.loads((root/'out.json').read_text())
    def test_calendar_missing_bounded_prefix_is_only_an_explicit_frozen_fx_convention(self):
        for enabled in (False,True):
            with self.subTest(enabled=enabled),tempfile.TemporaryDirectory() as d:
                r=self.run_case(Path(d),enabled=enabled)
                self.assertEqual((r['ResolvedBefore'],r['ResolvedAfter']),(0,int(enabled)))
                self.assertEqual((r['Orders'],r['SourceBrokerRequests'],r['OriginalPoliciesReplayed']),(0,0,0))
    def test_coverage_age_crossing_and_conflict_reject(self):
        for option in ('hole','old','crossed','conflict'):
            with self.subTest(option=option),tempfile.TemporaryDirectory() as d:
                self.assertEqual(self.run_case(Path(d),**{option:True})['ResolvedAfter'],0)
    def test_future_tick_cannot_replace_the_latest_observed_fx_side(self):
        with tempfile.TemporaryDirectory() as d:
            self.assertEqual(self.run_case(Path(d),future=True)['ResolvedAfter'],1)

if __name__=='__main__':unittest.main()
