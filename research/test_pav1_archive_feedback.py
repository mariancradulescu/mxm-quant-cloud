"""No fabricated outcomes in the standalone 25/61 native registration."""
import datetime,json,subprocess,tempfile,unittest
from pathlib import Path
from .owner_pav1_archive_feedback import variants,check,labels
from .merge_eur_scenarios import exact_json
class FocusedPav1Estate(unittest.TestCase):
 def test_standalone_25_61_cash_without_fabricated_prices(self):
  check();day=86400000;start=int(datetime.datetime(2026,1,1,tzinfo=datetime.timezone.utc).timestamp())*1000
  for count in (61,):
   with self.subTest(markets=count),tempfile.TemporaryDirectory() as root:
    root=Path(root);(root/'tapes').mkdir();names=['SYNTHETIC_'+str(i) for i in range(count)]
    source=dict(Start=start,FitEnd=start+day,End=start+3*day,ProtocolSha256='a'*64,EngineRevision='0'*40,
     EvidenceManifestSha256='b'*64,SourceAcquiredAt=start-1,Routes={'EUR':[]},
     Markets=[dict(Market=dict(Name=n,Class='SYNTHETIC',Contract=None,TickSize=0,ShortAllowed=False,TradingMode=0,CostTermsComplete=False,
      Margin=[],M5=[],M15=[],H1=[],Quotes=[],ActiveHours=0,RequestedTickHours=0,Schedule=[],ScheduleTimeZone='UTC'),
      TermsAcquiredAt=start-1,ScheduledClocks=[],AmbiguousCalendarClocks=[],CalendarStatus='SYNTHETIC_COMPLETE_CALENDAR') for n in names],
     Tapes=[dict(Name=n,Quotes=[],FundingQuotes=[]) for n in names],ExtendedEconomicContext=True)
    plan=dict(Study='MONETARY_PAV1_ARCHIVE_FEEDBACK_1',Exposure='PROJECT_EXPOSED_CONDITIONAL_DEVELOPMENT',
     SourceProtocolSha256='a'*64,EvidenceManifestSha256='b'*64,Start=start,SelectionFrom=start+day,EvaluationFrom=start+2*day,
     End=start+3*day,Stresses=[0,.5,1],OriginalInstruments=names[:25],Variants=variants())
    (root/'source.json').write_text(exact_json(source));(root/'plan.json').write_text(exact_json(plan))
    (root/'empty-registry.json').write_text('{"Rows":[]}')
    process=subprocess.run(['dotnet','src/Mxm.Replay/bin/Release/net10.0/Mxm.Replay.dll','--owner-standalone-estate-controls',
     str(root/'plan.json'),str(root/'source.json'),str(root/'report'),str(root/'tapes'),'0',str(root/'empty-registry.json')],capture_output=True,text=True)
    self.assertEqual(process.returncode,0,process.stderr[-2500:])
    report=json.loads((root/'report/result.json').read_bytes());self.assertEqual(report['SharedPortfolioEvaluations'],5)
    self.assertEqual(report['Orders'],0);self.assertFalse(report['IndependentConfirmationCertified'])
    self.assertTrue(all(b['Result']['CashEur']==300 and b['Result']['Closed']==0 for b in report['CommonBooks']))

 def test_archive_labels_require_reconciled_and_known_path(self):
  e=dict(PositionId='p',Symbol='S',Family='F',Side=1,OpenAt=10,CloseAt=20,ReconciledAt=21,
   NetEur=1,GrossEur=2,ReservedRiskAtFillEur=3,CrossedUnknownHistory=False)
  def book(row):return {'Details':{'Episodes':[row],'Admissions':[{'PositionId':'p','DecisionAt':9}]}}
  self.assertEqual(labels(book(e),0,30)[0]['AvailableAt'],21)
  self.assertEqual(labels(book(dict(e,CrossedUnknownHistory=True)),0,30),[])
  self.assertEqual(labels(book(dict(e,ReconciledAt=None)),0,30),[])
  self.assertEqual(labels(book(e),0,21),[])

if __name__=='__main__':unittest.main()
