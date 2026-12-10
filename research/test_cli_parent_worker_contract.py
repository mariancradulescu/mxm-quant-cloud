import unittest
from .cli_parent_worker_contract import permitted,protected_worker_observed,synthetic_environment_comparison
class ParentAuthorityBoundary(unittest.TestCase):
    def test_only_compilation_metadata_and_capability_inventory(self):
        for command in ("build","metadata","--commands","--help"):self.assertTrue(permitted([command]))
        for command in ("run","backtest","optimize","accounts","symbols","login","authenticate"):self.assertFalse(permitted([command]))
        self.assertFalse(permitted([]))
    def test_denial_requires_all_actual_parent_interfaces_and_no_inherited_environment(self):
        r=dict(WorkerProcess=True,PrivateSyntheticDenied=True,PrivateSyntheticReadable=False,
            EnvironmentInheritedBeforeSanitization=False,EnvironmentSyntheticVisible=False,ParentPid=21,
            ParentEnvironmentOpen="ACCESS_DENIED",ParentCommandLineOpen="ACCESS_DENIED",
            ParentMemoryOpen="ACCESS_DENIED",ParentDescriptorsOpen="ACCESS_DENIED",AppArmorProfile="worker")
        self.assertTrue(protected_worker_observed(r,"worker"))
        for k in ("ParentEnvironmentOpen","ParentCommandLineOpen","ParentMemoryOpen","ParentDescriptorsOpen"):
            self.assertFalse(protected_worker_observed(dict(r,**{k:"UNAVAILABLE_OR_IO_ERROR"}),"worker"))
        self.assertFalse(protected_worker_observed(dict(r,EnvironmentInheritedBeforeSanitization=True),"worker"))
        self.assertFalse(protected_worker_observed(dict(r,ParentPid=0),"worker"))
        self.assertFalse(protected_worker_observed(dict(r,AppArmorProfile="unconfined"),"worker"))
    def test_synthetic_scrub_requires_positive_inherited_control(self):
        worker=dict(WorkerProcess=True,PrivateSyntheticDenied=True,PrivateSyntheticReadable=False,
            EnvironmentInheritedBeforeSanitization=False,EnvironmentSyntheticVisible=False,ParentPid=21,
            ParentEnvironmentOpen="ACCESS_DENIED",ParentCommandLineOpen="ACCESS_DENIED",
            ParentMemoryOpen="ACCESS_DENIED",ParentDescriptorsOpen="ACCESS_DENIED",AppArmorProfile="worker")
        a=[dict(WorkerProcess=False,EnvironmentSyntheticVisible=True),dict(worker,EnvironmentInheritedBeforeSanitization=True)]
        b=[dict(WorkerProcess=False,ParentSyntheticScrubObserved=True),worker]
        self.assertTrue(synthetic_environment_comparison(a,b,"worker")["ParentScrubbedCompilerBoundaryDemonstrated"])
        self.assertFalse(synthetic_environment_comparison([],b,"worker")["ParentScrubbedCompilerBoundaryDemonstrated"])
        self.assertFalse(synthetic_environment_comparison(a,b[:1],"worker")["ParentScrubbedCompilerBoundaryDemonstrated"])
if __name__=="__main__":unittest.main()
