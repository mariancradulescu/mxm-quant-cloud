import hashlib,json,tempfile,unittest
from pathlib import Path
from unittest.mock import patch
from . import funded_history_economic_development as source

class ReusedAuthenticProjectionParity(unittest.TestCase):
    def test_exact_prior_serialization_and_active_hour_filter(self):
        # Source authentication/coverage are independently checked by the reused
        # routines; this oracle checks only the refactor's exact projection bytes.
        hour=3_600_000
        active=dict(At=hour+15_000,Path=dict(Complete=True))
        inactive=dict(At=2*hour+15_000,Path=dict(Complete=True))
        market=dict(Name="EURUSD",Quotes=[active,inactive],RequestedTickHours=1,ActiveHours=1)
        manifest=dict(Markets={"EURUSD":dict(ActiveHours=1,ReplayUsableCompletePathMarks=1)},
            ActiveHourCoverage=[dict(Market="EURUSD",HourUtcMs=hour,ResponseCoverage="COMPLETE")])
        original=dict(ProtocolSha256="a"*64)
        expected=json.dumps({"Start":source.FUNDED_HISTORY.start,"End":source.FUNDED_HISTORY.end,
            "SourceRun":source.ORIGINAL_RUN,"ProtocolSha256":"a"*64,"ManagementIntervalMs":30_000,
            "Markets":[dict(Name="EURUSD",Quotes=[active],RequestedTickHours=1,ActiveHours=1)]},separators=(",",":")).encode()
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);(root/"gap-requests.json").write_text("{}")
            with patch.object(source,"RECOVERY_DIR",root),patch.object(source,"scan",return_value={}),\
                patch.object(source,"verify_original_against_manifest") as verified,\
                patch.object(source,"readback",return_value=[market]):
                digest=source.materialize_replay(original,manifest,["EURUSD"],b"synthetic",root/"input.json")
            verified.assert_called_once()
            self.assertEqual((root/"input.json").read_bytes(),expected)
            self.assertEqual(digest,hashlib.sha256(expected).hexdigest())

if __name__=="__main__":unittest.main()
