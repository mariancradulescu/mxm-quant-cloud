"""Exercise archive binding before reducing an existing large public result."""
import hashlib,io,json,tempfile,unittest,zipfile
from pathlib import Path
from . import owner_original_public_readback as target

def encoded(value):return json.dumps(value,sort_keys=True).encode()
def digest(value):return hashlib.sha256(value).hexdigest()

class OriginalPublicReadbackTests(unittest.TestCase):
    def fixture(self,*,cost=1,parity=True):
        summary=encoded({'OriginalPredictions':17})
        result=encoded({'OriginalResult':'fixture'})
        forecasts=b'compressed-forecast-fixture'
        identity=dict(Study='MONETARY_ORIGINAL_STAGE_FEEDBACK_1',Cost=cost,
            SourceSha256=target.original.SOURCE,ProtocolSha256=target.original.PROTOCOL)
        files={'result.json':result,'original-decisions.jsonl.gz':forecasts,
            'original-memory-summary.json':summary,
            'comparison.json':encoded(identity),'source-receipt.json':encoded(identity),
            'scenario-receipt.json':encoded(dict(identity,ResultSha256=digest(result),
                OriginalDecisionsSha256=digest(forecasts),OriginalMemorySummarySha256=digest(summary),Orders=0,CloudActivated=False)),
            'streaming-recovery-registration.json':encoded(dict(ActualRun=str(target.RUN),ActualRevision=target.REVISION,Cost=cost)),
            'control-memory-parity.json':encoded(dict(LedgerSummaryExact=parity,EquityCurveExact=True,FinancedEpisodeMoneyExact=True)),
            'unneeded-large-detail.json':b'not extracted'}
        stream=io.BytesIO()
        with zipfile.ZipFile(stream,'w',compression=zipfile.ZIP_DEFLATED) as archive:
            for name,data in files.items():archive.writestr(name,data)
        return stream,digest(stream.getvalue())
    def test_only_verified_summaries_extracted_and_full_outputs_hashed(self):
        stream,sha=self.fixture()
        with tempfile.TemporaryDirectory() as folder:
            target.extract_public_summaries(stream,Path(folder),100,sha,1)
            receipt=json.loads((Path(folder)/'readback-receipt.json').read_text())
            self.assertTrue(receipt['FullZipAndOriginalReportAndForecastArchiveVerified'])
            self.assertEqual(receipt['MonetaryPoliciesReplayed'],0)
            self.assertIn('result.json',receipt['Files'])
            self.assertFalse((Path(folder)/'result.json').exists())
            self.assertFalse((Path(folder)/'unneeded-large-detail.json').exists())
    def test_wrong_whole_archive_hash_is_rejected(self):
        stream,_=self.fixture()
        with tempfile.TemporaryDirectory() as folder,self.assertRaises(Exception):
            target.extract_public_summaries(stream,Path(folder),100,'0'*64,1)
    def test_other_cost_cannot_be_substituted(self):
        stream,sha=self.fixture(cost=2)
        with tempfile.TemporaryDirectory() as folder,self.assertRaises(Exception):
            target.extract_public_summaries(stream,Path(folder),100,sha,1)
    def test_failed_control_memory_parity_is_not_certified(self):
        stream,sha=self.fixture(parity=False)
        with tempfile.TemporaryDirectory() as folder,self.assertRaises(Exception):
            target.extract_public_summaries(stream,Path(folder),100,sha,1)

if __name__=='__main__':unittest.main()
