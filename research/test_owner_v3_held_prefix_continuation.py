import unittest
from .owner_v3_held_prefix_continuation import held_demands

def fill(kind,at,units=2,symbol='A'):
    return dict(Id='position',Kind=kind,At=at,Units=units,Quote=dict(Symbol=symbol,At=at))
def clock(at,held,known=False):
    return dict(At=at,Held=held,ConditionalEquityEur=300 if known else None)

class HeldDemands(unittest.TestCase):
    def test_confirmed_fragments_and_future_fills(self):
        book=dict(Cost=0,Fills=[fill('OPEN_FILL',1),fill('CLOSE_FILL',3,1),fill('CLOSE_FILL',5,1)],
            Curve=[clock(2,1),clock(4,1),clock(5,0,True)])
        self.assertEqual(held_demands(book),[dict(Symbol='A',At=2,Position='position'),dict(Symbol='A',At=4,Position='position')])
    def test_roster_and_identity_refused(self):
        for f,c in [([fill('OPEN_FILL',1)],[clock(2,0)]),
            ([fill('OPEN_FILL',1),fill('CLOSE_FILL',2,3)],[clock(2,0)]),
            ([fill('OPEN_FILL',1),fill('CLOSE_FILL',2,2,'OTHER')],[clock(2,0)])]:
            with self.assertRaises(Exception):held_demands(dict(Cost=0,Fills=f,Curve=c))
    def test_known_mark_is_not_new_demand(self):
        self.assertEqual(held_demands(dict(Cost=0,Fills=[fill('OPEN_FILL',1)],Curve=[clock(2,1,True)])),[])

if __name__=='__main__':unittest.main()
