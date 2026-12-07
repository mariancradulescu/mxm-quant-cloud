import unittest
from .cli_net10_worker_startup import failures
class OfficialWorkerStartupScope(unittest.TestCase):
    def passing(self):
        names=("OfficialImagePinned","ParentFileReadable","ParentDescriptorReadable","PositiveFileVisible","PositiveEnvironmentVisible",
            "PositiveLoopbackVisible","PositiveUnixSocketReachable","PositiveExitedBeforeOfficialMain","ConfinedMountedPrivateFileReadDenied",
            "ConfinedFileDenied","ConfinedEnvironmentDenied","ConfinedDescriptorDenied","ConfinedLoopbackDenied","ConfinedUnixSocketDenied",
            "ActualProcessRuntime10Observed","OfficialHostAssemblyLoaded","NativeHookNet10Only","ContainersRemoved","PrivateFixtureRemoved")
        return {k:True for k in names}
    def test_worker6_or_only_compiler10_cannot_pass_process_runtime_boundary(self):
        r=self.passing();r["ActualProcessRuntime10Observed"]=False
        self.assertIn("ActualProcessRuntime10Observed",failures(r))
    def test_bootstrap_without_loading_actual_host_is_incomplete(self):
        r=self.passing();r["OfficialHostAssemblyLoaded"]=False
        self.assertIn("OfficialHostAssemblyLoaded",failures(r))
    def test_positive_network_control_must_exit_before_vendor_main(self):
        r=self.passing();r["PositiveExitedBeforeOfficialMain"]=False
        self.assertIn("PositiveExitedBeforeOfficialMain",failures(r))
    def test_every_mandatory_absence_or_non_boolean_fails(self):
        self.assertEqual(failures(self.passing()),[])
        for name in self.passing():
            for value in (None,False,1,"true"):
                with self.subTest(name=name,value=value):
                    r=self.passing();r[name]=value;self.assertIn(name,failures(r))
if __name__=="__main__":unittest.main()
