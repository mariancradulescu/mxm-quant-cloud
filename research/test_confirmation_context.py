import unittest
from . import owner_confirmation_context as c
from .ctrader_proto import OpenApiMessages_pb2 as m,OpenApiModelMessages_pb2 as e

class ConfirmationContext(unittest.TestCase):
    def test_calendar_and_exposure_guard(self):
        p=c.check();w=c.windows()
        self.assertEqual(len(w),12);self.assertEqual(w[0][0],1727740800000)
        self.assertEqual(w[-1][1],1759276800000)
        self.assertTrue(all(a[1]==b[0] for a,b in zip(w,w[1:])))
        self.assertFalse(p['IndependentConfirmationCertified'])
        self.assertFalse(p['EconomicAccessBeforeExposureReconciled'])

    def test_exact_read_only_budget_and_empty_source_is_not_confirmation(self):
        p=c.check();requests=[]
        class Journal:
            def query(self,q):
                requests.append(q)
                if isinstance(q,m.ProtoOASymbolsListReq):
                    result=m.ProtoOASymbolsListRes(ctidTraderAccountId=1)
                    for i,name in enumerate(p['Symbols']):result.symbol.add(symbolId=i+1,symbolName=name)
                elif isinstance(q,m.ProtoOAGetTrendbarsReq):
                    result=m.ProtoOAGetTrendbarsRes(ctidTraderAccountId=1,period=e.H1,symbolId=q.symbolId,hasMore=False)
                else:
                    self_outer.assertIsInstance(q,m.ProtoOAGetTickDataReq)
                    result=m.ProtoOAGetTickDataRes(ctidTraderAccountId=1,hasMore=False)
                return result,0,'RESPONSE'
        self_outer=self;rows=c.collect(Journal(),1,p)
        self.assertEqual((len(rows),len(requests)),(156,469))
        self.assertTrue(all(r['ClosedH1Bars']==0 and r['BidRecords']==0 and r['AskRecords']==0 for r in rows))
        for q in requests[1:]:
            self.assertIn(type(q),(m.ProtoOAGetTrendbarsReq,m.ProtoOAGetTickDataReq))
            self.assertLessEqual(q.toTimestamp-q.fromTimestamp,31*86400000)

if __name__=='__main__':unittest.main()
