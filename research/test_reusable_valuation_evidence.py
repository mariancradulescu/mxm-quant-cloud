import unittest
from .reusable_valuation_evidence import catalog
SOURCE="a"*64
def report(chain="b"*64,unknown=2):
    return dict(SourceSha256=SOURCE,Stress=0,CommonBooks=[dict(Id="CONTROL",Profile=dict(P=1),
        Result=dict(EventChainHash=chain,UnknownEquityClocks=unknown,CashEur=301,ClosedGrossEur=2,ClosedNetEur=1))])
def quote(price="1.1"):
    return dict(Symbol="EURUSD",Side="BID",EvidenceSha256="c"*64,Witness=dict(Status="AUTHENTIC_LATEST_PREFIX",
        At=95,SearchFrom=1,SearchThrough=100,Price=price,LeadingTimestampComplete=True,PrefixNewestFirst=True))
class ReusableValuationChecks(unittest.TestCase):
    def test_exact_facts_deduplicate_but_preserve_origins(self):
        r,raw=catalog([report()],[[]],[("ONE",[quote()]),("TWO",[quote()])],SOURCE)
        self.assertEqual(len(raw),1);self.assertEqual(r["Facts"][0]["Origins"],["ONE","TWO"])
        self.assertEqual(r["RecoveredEquityPoints"],0)
    def test_same_money_different_event_chains_are_distinct(self):
        second=report(chain="d"*64);second["Stress"]=1
        r,_=catalog([report(),second],[[],[]],[],SOURCE)
        self.assertEqual(len(r["Books"]),2);self.assertFalse(r["EqualMonetaryResults"][0]["EventChainsIdentical"])
        self.assertEqual(r["UnknownEquityObservations"],4)
    def test_source_mismatch_fails(self):
        r=report();r["SourceSha256"]="e"*64
        with self.assertRaises(Exception):catalog([r],[[]],[],SOURCE)
    def test_conflicting_native_price_fails(self):
        with self.assertRaises(Exception):catalog([report()],[[]],[("ONE",[quote()]),("TWO",[quote("1.2")])],SOURCE)
    def test_requirement_reuse_keeps_reason_and_exact_query_clock(self):
        gap=[dict(Symbol="EURUSD",Reason="FX",Clocks=[100,101]),dict(Symbol="EURUSD",Reason="MARK",Clocks=[100])]
        r,_=catalog([report()],[gap],[("ONE",[quote()])],SOURCE)
        self.assertEqual(r["DistinctRequirementFacts"],3)
        self.assertEqual(r["ExactQueryCandidateRequirements"],2)
        self.assertFalse(r["AllEquityPopulationsReconciled"])
    def test_missing_completeness_is_not_authentic(self):
        q=quote();del q["Witness"]["LeadingTimestampComplete"]
        with self.assertRaises(Exception):catalog([report()],[[]],[("ONE",[q])],SOURCE)
if __name__=="__main__":unittest.main()
