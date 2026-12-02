import unittest
from .owner_estate_incremental_context import aggregate,M5
class CompleteAggregation(unittest.TestCase):
    def bars(self,n):
        return [dict(OpenAt=i*M5,CloseAt=(i+1)*M5,Open=100+i,High=102+i,Low=99+i,Close=101+i,TickVolume=2) for i in range(n)]
    def test_complete(self):
        rows,missing=aggregate(self.bars(7),3*M5)
        self.assertEqual((len(rows),missing),(2,1))
        self.assertEqual(rows[0],dict(OpenAt=0,CloseAt=3*M5,Open=100,High=104,Low=99,Close=103,TickVolume=6))
    def test_gap(self):
        rows,missing=aggregate(self.bars(12)[:2]+self.bars(12)[3:],12*M5)
        self.assertEqual((rows,missing),([],1))
    def test_no_unaligned_bucket(self):
        rows,missing=aggregate(self.bars(13)[1:],12*M5)
        self.assertEqual((rows,missing),([],2))
