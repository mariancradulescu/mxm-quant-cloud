"""Fail-closed contract for the compilation host. No vendor process or credentials."""
import unittest
from .cli_official_worker_closure import compilation_probe_failures,build_payload

class CompilationIsolationContract(unittest.TestCase):
    def passing(self):
        return dict(ProfileLoaded=True,OfficialHostExecObserved=True,CanaryOpenDeniedInTrace=True,
            ProfileRemoved=True,SyntheticPasswordRemoved=True,
            UnconfinedControlBuildSucceeded=True,ConfinedBuildDenied=True,UnconfinedControlExitCode=0,BuildExitCode=1)
    def test_complete_positive_and_negative_controls(self):
        self.assertEqual(compilation_probe_failures(dict(help=0,version=0),self.passing()),[])
    def test_every_missing_witness_fails(self):
        for key in self.passing():
            with self.subTest(key=key):
                sample=self.passing();del sample[key]
                self.assertIn(key,compilation_probe_failures(dict(help=0,version=0),sample))
    def test_every_false_boolean_fails(self):
        for key,value in self.passing().items():
            if value is not True:continue
            for invalid in (False,None,1,"true"):
                with self.subTest(key=key,invalid=invalid):
                    sample=self.passing();sample[key]=invalid
                    self.assertIn(key,compilation_probe_failures(dict(help=0,version=0),sample))
    def test_failed_controls_and_unverified_build_are_rejected(self):
        for key,bad in (("UnconfinedControlExitCode",1),("UnconfinedControlExitCode",False),
                        ("BuildExitCode",None),("BuildExitCode",True)):
            sample=self.passing();sample[key]=bad
            self.assertIn(key,compilation_probe_failures(dict(help=0,version=0),sample))
    def test_help_version_are_cumulative(self):
        for key in ("help","version"):
            for bad in (1,None,False):
                codes=dict(help=0,version=0);codes[key]=bad
                self.assertIn("CLI_"+key.upper(),compilation_probe_failures(codes,self.passing()))
            codes=dict(help=0,version=0);del codes[key]
            self.assertIn("CLI_"+key.upper(),compilation_probe_failures(codes,self.passing()))
    def test_vendor_payload_is_bound_and_unambiguous(self):
        from pathlib import Path
        project=Path("/synthetic/probe.csproj")
        good=b'header\n{"projectPath":"/synthetic/probe.csproj","success":true,"errors":[]}'
        self.assertIs(build_payload(good,project)["success"],True)
        self.assertIsNone(build_payload(good,Path("/other.csproj")))
        self.assertIsNone(build_payload(good+good,project))
        self.assertIsNone(build_payload(b"no result",project))
    def test_recorded_wrapper_zero_does_not_replace_negative_payload(self):
        sample=self.passing();sample["BuildExitCode"]=0
        self.assertEqual(compilation_probe_failures(dict(help=0,version=0),sample),[])
        sample["ConfinedBuildDenied"]=False
        self.assertIn("ConfinedBuildDenied",compilation_probe_failures(dict(help=0,version=0),sample))
    def test_probe_error_fails_even_with_all_flags_true(self):
        sample=self.passing();sample["ProbeError"]="TimeoutExpired"
        self.assertIn("ProbeError",compilation_probe_failures(dict(help=0,version=0),sample))
if __name__=="__main__":unittest.main()
