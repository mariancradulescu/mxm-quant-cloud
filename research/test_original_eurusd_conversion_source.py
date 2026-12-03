import unittest
from .owner_eurusd_original_conversion_source import CLOCKS,targets,clock_prefixes

class OriginalConversionSourceTests(unittest.TestCase):
    def test_exact_owner_clocks_and_only_eurusd_shared_interval(self):
        rows=targets();self.assertEqual(len(rows),1);r=rows[0]
        self.assertEqual((r['Symbol'],r['Clocks'],r['Sides']),('EURUSD',CLOCKS,['BID','ASK']))
        self.assertLess(r['From'],CLOCKS[0]);self.assertEqual(r['Through'],CLOCKS[-1])

    def test_future_quotes_gaps_and_conflicting_prefixes_never_fill_missing_original_evidence(self):
        def row(at,through,side='BID'):
            return dict(Symbol='EURUSD',Side=side,Witness=dict(Status='AUTHENTIC_LATEST_PREFIX',At=at,SearchThrough=through,Price='1'))
        a,b=CLOCKS
        data=[row(a-1,a-1),row(a+1,b),row(a-5,a),row(a-6,a)]
        selected,outcomes=clock_prefixes(data,[],'e'*64)
        self.assertFalse(outcomes[0]['AuthenticPrefixVerified'])
        self.assertFalse(outcomes[1]['AuthenticPrefixVerified'])
        self.assertTrue(outcomes[2]['AuthenticPrefixVerified'])
        self.assertFalse(outcomes[3]['AuthenticPrefixVerified'])
        self.assertEqual(len(selected),1)

if __name__=='__main__':unittest.main()
