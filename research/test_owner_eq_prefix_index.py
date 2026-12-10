import json,random,unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from decimal import Decimal
from .bounded_exact_json import write
from .owner_eq_source_provenance import scan_alternative
from .owner_eq_prefix_index import PrefixIndex,AdaptivePrefixQuery

def row(symbol,side,at,end,price,identity):
    return dict(Symbol=symbol,Side=side,EvidenceSha256=f'{identity:064x}',
        Witness=dict(Status='AUTHENTIC_LATEST_PREFIX',PrefixNewestFirst=True,LeadingTimestampComplete=True,
            SearchFrom=0,At=at,SearchThrough=end,Price=price))

class PrefixIndexParity(unittest.TestCase):
    def test_exact_order_conflict_preference_and_repeated_queries(self):
        rows=[row('X','BID',10,20,'1.20',1),row('X','BID',10,21,Decimal('1.200'),2),
              row('Y','ASK',5,24,'4.0',3),row('X','BID',19,21,'1.30',4),
              row('X','ASK',10,20,'1.21',5),row('X','ASK',10,18,'1.210',6)]
        with TemporaryDirectory() as d:
            root=Path(d);source=root/'r.json';write(source,dict(Meta='test',Rows=rows))
            with PrefixIndex(source,root/'i.db',len(rows)) as index:
                for demands in ({('X','BID'):{9,10,18,19,21,22},('Y','ASK'):{5,24}},
                                {('X','ASK'):{10,18,19,20},('X','BID'):{10,20}},{}):
                    old=scan_alternative(source,demands,len(rows));new=index.query(demands)
                    self.assertEqual(old,new);self.assertEqual(list(old[0].items()),list(new[0].items()))
                self.assertEqual(index.count,len(rows))
    def test_randomized_overlapping_intervals(self):
        rng=random.Random(20261210)
        rows=[row(rng.choice('XYZ'),rng.choice(('BID','ASK')),t:=rng.randrange(100),
                  t+rng.randrange(20),str(rng.randrange(1,5)),i) for i in range(250)]
        with TemporaryDirectory() as d:
            root=Path(d);source=root/'r.json';write(source,dict(Rows=rows))
            with PrefixIndex(source,root/'i.db',len(rows)) as index:
                for _ in range(24):
                    demands={(s,b):set(rng.sample(range(125),12)) for s in 'XYZ' for b in ('BID','ASK')}
                    old=scan_alternative(source,demands,len(rows));new=index.query(demands)
                    self.assertEqual(old,new);self.assertEqual(list(old[0].items()),list(new[0].items()))
    def test_reject_incomplete_and_invalid_source(self):
        with TemporaryDirectory() as d:
            root=Path(d);source=root/'r.json';r=row('X','BID',10,20,'1',1);write(source,dict(Rows=[r]))
            with self.assertRaises(Exception):PrefixIndex(source,root/'a.db',2)
            r['Witness']['LeadingTimestampComplete']=False;write(source,dict(Rows=[r]))
            with self.assertRaises(Exception):PrefixIndex(source,root/'b.db',1)
    def test_adaptive_cost_and_parity(self):
        with TemporaryDirectory() as d:
            root=Path(d);source=root/'r.json';write(source,dict(Rows=[row('X','BID',10,20,'1',1)]))
            demand={('X','BID'):{10,15}}
            expected=scan_alternative(source,demand,1)
            with AdaptivePrefixQuery(source,root/'a.db',1,3) as q:
                self.assertEqual(q.query(demand),expected);self.assertEqual(q.mode,'STREAM_ORACLE')
                self.assertEqual(q.receipt()['RegistryRowsIndexed'],0)
                self.assertEqual(q.receipt()['FullScanRowsCumulative'],1)
            self.assertFalse((root/'a.db').exists())
            with AdaptivePrefixQuery(source,root/'b.db',1,20,index_query_seconds=.01) as q:
                self.assertEqual(q.query(demand),expected);self.assertEqual(q.mode,'PRIVATE_INTERVAL_INDEX')
                self.assertEqual(q.receipt()['RegistryRowsIndexed'],1)
                self.assertEqual(q.receipt()['FullScanRowsCumulative'],0)
if __name__=='__main__':unittest.main()
