"""Native registration smoke test on explicitly empty synthetic evidence.
Zero bars/quotes cannot produce fills, returns or economic qualification.
"""
import datetime,json,subprocess,tempfile,unittest
from pathlib import Path
from .owner_estate_monetary_competition import variants,check
from .merge_eur_scenarios import exact_json
class FullEstateMonetaryDriver(unittest.TestCase):
 def test_registered_progressive_universe_is_contained_in_original_history(self):
  p=check()
  self.assertEqual(len(p['HistoricalUniverse106']),106)
  self.assertTrue(set(p['Universe']).issubset(p['HistoricalUniverse106']))
 def test_original_p05_period_and_prices_are_exact(self):
  from decimal import Decimal
  from .owner_estate_complete_sources import declared_period_rows
  row=[0,0,100000,200000,50000,110000,5]
  b=declared_period_rows([row],'H1',zero_close=True)[0]
  self.assertEqual(b['CloseAt'],3600000)
  self.assertEqual(b['Close'],Decimal('1.10000'))
  with self.assertRaises(Exception):declared_period_rows([row],'H1')
 def test_both_registered_universes_reach_native_cash_without_fabricated_prices(self):
  check();day=86400000;start=int(datetime.datetime(2026,1,1,tzinfo=datetime.timezone.utc).timestamp())*1000
  for count in (3,61):
   with self.subTest(markets=count),tempfile.TemporaryDirectory() as root:
    root=Path(root);(root/'tapes').mkdir();names=['SYNTHETIC_'+str(i) for i in range(count)]
    source=dict(Start=start,FitEnd=start+day,End=start+3*day,ProtocolSha256='a'*64,EngineRevision='0'*40,
     EvidenceManifestSha256='b'*64,SourceAcquiredAt=start-1,Routes={'EUR':[]},
     Markets=[dict(Market=dict(Name=n,Class='SYNTHETIC',Contract=None,TickSize=0,ShortAllowed=False,TradingMode=0,CostTermsComplete=False,
      Margin=[],M5=[],M15=[],H1=[],Quotes=[],ActiveHours=0,RequestedTickHours=0,Schedule=[],ScheduleTimeZone='UTC'),
      TermsAcquiredAt=start-1,ScheduledClocks=[],AmbiguousCalendarClocks=[],CalendarStatus='SYNTHETIC_COMPLETE_CALENDAR') for n in names],
     Tapes=[dict(Name=n,Quotes=[],FundingQuotes=[]) for n in names],ExtendedEconomicContext=True)
    plan=dict(Study='MONETARY_FULL_ESTATE_COMPETITION_1',Exposure='PROJECT_EXPOSED_CONDITIONAL_DEVELOPMENT',
     SourceProtocolSha256='a'*64,EvidenceManifestSha256='b'*64,Start=start,SelectionFrom=start+day,EvaluationFrom=start+2*day,
     End=start+3*day,Stresses=[0,.5,1],OriginalInstruments=names,Variants=variants(count))
    (root/'source.json').write_text(exact_json(source));(root/'plan.json').write_text(exact_json(plan))
    (root/'empty-registry.json').write_text('{"Rows":[]}')
    process=subprocess.run(['dotnet','src/Mxm.Replay/bin/Release/net10.0/Mxm.Replay.dll','--owner-path-distribution',
     str(root/'plan.json'),str(root/'source.json'),str(root/'report'),str(root/'tapes'),'0',str(root/'empty-registry.json')],capture_output=True,text=True)
    self.assertEqual(process.returncode,0,process.stderr[-2500:])
    report=json.loads((root/'report/result.json').read_bytes());self.assertEqual(report['SharedPortfolioEvaluations'],5)
    self.assertTrue((root/'report/persistent-risk-audit.json').exists())
    self.assertEqual(report['Orders'],0);self.assertFalse(report['IndependentConfirmationCertified'])
    self.assertTrue(all(b['Result']['CashEur']==300 and b['Result']['Closed']==0 for b in report['CommonBooks']))
    (root/'demand.json').write_text(exact_json([dict(Symbol=names[0],At=start+3600000,Studies=['NET_HORIZON'])]))
    residual=root/'residual.json'
    result=subprocess.run(['dotnet','src/Mxm.Replay/bin/Release/net10.0/Mxm.Replay.dll','--owner-held-residual-plan',
     str(root/'source.json'),str(root/'tapes'),str(root/'demand.json'),str(root/'empty-registry.json'),str(residual)],capture_output=True,text=True)
    self.assertEqual(result.returncode,0,result.stderr[-2500:])
    assessment=json.loads(residual.read_bytes());self.assertEqual(assessment['ResolvedBefore'],0)
    self.assertEqual(assessment['Assessments'][0]['Status'],'MISSING_DATED_TERMS')
    self.assertEqual(assessment['Groups'],[]);self.assertEqual(assessment['Orders'],0)

if __name__=='__main__':unittest.main()
