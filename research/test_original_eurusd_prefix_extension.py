import unittest
from . import owner_eurusd_original_prefix_extension as extension

class PrefixExtensionTests(unittest.TestCase):
    def test_requests_only_preceding_information_below_official_week_window(self):
        row=extension.targets()[0];self.assertEqual(row['Through']+1,extension.prior()['Coverage'][0]['From'])
        self.assertLess(row['Through']-row['From'],604800000)
    def test_composes_exact_adjacency_without_future_quotes_or_calendar_imputation(self):
        row=extension.targets()[0];at=row['Through']-100
        values=[dict(Symbol='EURUSD',Side=side,Witness=dict(Status='AUTHENTIC_LATEST_PREFIX',At=at,
            SearchFrom=row['From'],SearchThrough=row['Through'],Price='1',PrefixNewestFirst=True,LeadingTimestampComplete=True)) for side in ['BID','ASK']]
        rows,outcomes=extension.joined_prefixes(values,[],'f'*64)
        self.assertEqual(len(rows),2);self.assertTrue(all(x['AuthenticPrefixVerified'] for x in outcomes))
        self.assertEqual(values[0]['Witness']['SearchThrough'],row['Through'])
        values[0]['Witness']['SearchThrough']-=1
        with self.assertRaises(ValueError):extension.joined_prefixes(values,[],'f'*64)

if __name__=='__main__':unittest.main()
