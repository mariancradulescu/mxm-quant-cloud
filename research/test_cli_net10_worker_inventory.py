import unittest
from .cli_net10_worker_inventory import primary_runtime,static_verdict,docker
class ActualWorkerFrameworkBoundary(unittest.TestCase):
    def config(self,path,version):
        return dict(Path=path,Value=dict(runtimeOptions=dict(framework=dict(name="Microsoft.NETCore.App",version=version))))
    def test_compiler_net10_does_not_certify_net6_algorithm_worker(self):
        r=static_verdict([self.config("sdk/compiler.runtimeconfig.json","10.0.9"),self.config("algohost/algohost.netcore.runtimeconfig.json","6.0.36")])
        self.assertFalse(r["AllCandidateWorkerConfigsDeclareNet10"])
        self.assertFalse(r["OperationalQualification"])
    def test_net10_declaration_still_does_not_certify_execution_or_isolation(self):
        r=static_verdict([self.config("algohost/algohost.netcore.runtimeconfig.json","10.0.9")])
        self.assertTrue(r["AllCandidateWorkerConfigsDeclareNet10"])
        self.assertFalse(r["ActualAlgorithmWorkerExecuted"])
        self.assertFalse(r["OnStartExecuted"])
        self.assertFalse(r["CredentialIsolationCertified"])
    def test_absence_or_mixed_candidate_workers_cannot_pass_framework_boundary(self):
        self.assertFalse(static_verdict([])["AllCandidateWorkerConfigsDeclareNet10"])
        self.assertFalse(static_verdict([self.config("a/algohost.runtimeconfig.json","10.0.9"),self.config("b/algorithmworker.runtimeconfig.json","8.0.1")])["AllCandidateWorkerConfigsDeclareNet10"])
    def test_execution_commands_are_unreachable(self):
        for command in ("run","start","exec","restart","attach"):
            with self.subTest(command=command),self.assertRaises(ValueError):docker([command,"synthetic"])
if __name__=="__main__":unittest.main()
