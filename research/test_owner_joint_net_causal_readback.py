import unittest
from decimal import Decimal as D
from .owner_joint_net_causal_readback import pair_books,economic_status
class SharedCapitalWitnessAccounting(unittest.TestCase):
    def trade(self,at,symbol,net,gross):
        return dict(PositionId="P/S2/"+str(at)+"/"+symbol+"/H2",NetEur=D(net),GrossEur=D(gross))
    def test_paired_and_crowded_origins_do_not_masquerade_as_same_trades(self):
        a=dict(Closed=[self.trade(100,"XAUUSD","10","12"),self.trade(200,"US500","-3","-2")])
        b=dict(Closed=[self.trade(100,"XAUUSD","15","17"),self.trade(300,"EURUSD","-4","-3")])
        r=pair_books(a,b)
        self.assertEqual((r["CommonFundedOrigins"],r["OnlyLeft"],r["OnlyRight"]),(1,1,1))
        self.assertEqual((r["CommonNetDifference"],r["OnlyLeftNet"],r["OnlyRightNet"],r["TotalClosedNetDifference"]),(D(5),D(-3),D(-4),D(4)))
        self.assertTrue(r["SameOriginDoesNotGuaranteeSameDirectionGeometryOrExecution"])
    def test_incomplete_terminal_funding_cannot_be_promoted_from_positive_booked_net(self):
        s=dict(OpenPositions=0,PendingIntents=0,CashEur=D(400),LiquidationEquityEur=None,MaximumSampledDrawdown=D(".1"))
        m=dict(Summary=s,FinalFundingKnown=False,ClosedNet=D(100),UnknownEquityClocks=1,CapitalTimeDenominatorComplete=False,NetPerMarginEurHour=None,MarginEurHours=D(20))
        r=economic_status(m,dict(Unresolved=[]))
        self.assertIsNone(r["ConditionalTerminalNet"])
        self.assertIsNone(r["FullCapitalProductivity"])
        self.assertFalse(r["GlobalDrawdownCertified"])
if __name__=="__main__":unittest.main()
