import unittest
from .owner_predictive_support_preflight import stats,HOUR,probe
class SupportPreflight(unittest.TestCase):
    def bars(self,n):
        return [dict(OpenAt=i*HOUR,CloseAt=(i+1)*HOUR,Open=100+i,Close=101+i,High=102+i,Low=99+i) for i in range(n)]
    def test_support(self):
        b=self.bars(72)
        # Avoid midnight: the completed label at midnight legitimately belongs to the next UTC day.
        self.assertEqual(stats(b[:-1],2,6,71*HOUR+1)[0],'INSUFFICIENT_DAYS')
        self.assertEqual(stats(b,2,6,72*HOUR+1)[0],'SUPPORTED')
        self.assertEqual(stats(b,2,72,72*HOUR+1)[0],'SUPPORTED')
        self.assertEqual(stats(b[:6],1,24,72*HOUR+1)[0],'WINDOW_UNAVAILABLE')
    def test_authentic_decimal_strings(self):
        bars=self.bars(72)
        plan=dict(SelectionFrom=HOUR,EvaluationFrom=36*HOUR,End=73*HOUR,OriginalInstruments=['X'])
        def run(rows):
            return probe(dict(ExtendedEconomicContext=True,Markets=[dict(Market=dict(Name='X',H1=rows))]),plan)
        strings=[dict(b,**{k:str(b[k]) for k in ('Open','High','Low','Close')}) for b in bars]
        self.assertEqual(run(bars),run(strings))
    def test_strict_clock(self):
        with self.assertRaises(ValueError):stats(self.bars(72),1,72,72*HOUR)
