import json,os,subprocess,tempfile,unittest
from pathlib import Path
from .test_owner_eur_checkpoint import fixture,START
from .owner_pav1_market_time import REPLAY

class ValuationCauses(unittest.TestCase):
    def test_covered_old_quote_is_distinct_from_a_fresh_open_session_mark(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);fixture(root);fresh=START+15_000;stale=START+3*3_600_000+15_000
            demands=root/'demands.json';demands.write_text(json.dumps([
                dict(Symbol='SYNTH_A',At=fresh,Studies=['SYNTHETIC']),dict(Symbol='SYNTH_A',At=stale,Studies=['SYNTHETIC'])]))
            rows=[dict(Symbol='SYNTH_A',Side=s,EvidenceSha256='a'*64,
                Witness=dict(Status='AUTHENTIC_LATEST_PREFIX',SearchFrom=START,SearchThrough=stale,At=fresh-1,
                    Price=p,PrefixNewestFirst=True,LeadingTimestampComplete=True)) for s,p in [('BID',100),('ASK',100.02)]]
            registry=root/'registry.json';registry.write_text(json.dumps(dict(Rows=rows)));out=root/'result.json'
            env=dict(os.environ);env.pop('MXM_ECONOMIC_ALTERNATE_HELD_FX',None)
            subprocess.run(['dotnet',REPLAY,'--owner-valuation-cause-recovery',str(root/'source.json'),
                str(root/'verified-protection'),str(registry),str(demands),str(out)],env=env,check=True,stdout=subprocess.DEVNULL)
            result=json.loads(out.read_bytes());self.assertEqual((result['ResolvedBefore'],result['ResolvedAfter']),(1,1))
            self.assertTrue(result['OriginalUsableMarksPreserved']);self.assertEqual(result['AdditionalResolved'],0)
            cause=result['Rows'][0];self.assertEqual(cause['Before'],'NO_FRESH_PAIR_AT_OPEN_OR_AMBIGUOUS_CLOCK')
            symbol=cause['Components']['Symbols'][0]
            self.assertFalse(symbol['VerifiedClosed'])
            self.assertTrue(all(x['RegistryCoveredPrefix'] and not x['RegistryFresh'] for x in symbol['Sides']))

if __name__=='__main__':unittest.main()
