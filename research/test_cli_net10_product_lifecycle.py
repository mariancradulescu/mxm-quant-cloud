import json,tempfile,unittest
from pathlib import Path
from . import cli_net10_product_lifecycle as c

class ProductLifecycleChecks(unittest.TestCase):
    def test_compiler_report_is_not_exit(self):
        report=dict(success=True,errorCode=None,errors=[],warnings=[dict(code="CS1701")])
        self.assertEqual(c.compiler_result("prefix\n"+json.dumps(report,indent=2)),report)
        self.assertIsNone(c.compiler_result(json.dumps(report)[:-1]))
        self.assertIsNone(c.compiler_result(json.dumps(report)+"\n"+json.dumps(report)))
    def test_candidate_exact_name_and_unambiguous_bytes(self):
        with tempfile.TemporaryDirectory() as tmp:
            root=Path(tmp);p=root/"vendor-calgo/Sources/Robots/Mxm.Cloud.algo";p.parent.mkdir(parents=True)
            other=root/"unrelated.algo";other.write_bytes(b"other")
            self.assertIsNone(c.candidate(root)[0])
            p.write_bytes(b"product")
            self.assertIsNone(c.candidate(root)[0])
            other.write_bytes(b"product")
            self.assertEqual(c.candidate(root)[0],p)
            other.unlink();self.assertEqual(c.candidate(root)[0],p)
    def test_metadata_scope_and_operation_allowlist(self):
        record=dict(Type="cBot",AccessRights="None",Parameters=[dict(PropertyName=x) for x in c.REQUIRED_PARAMETERS])
        self.assertTrue(c.metadata_valid(json.dumps(record)))
        record["AccessRights"]="FullAccess";self.assertFalse(c.metadata_valid(json.dumps(record)))
        for command in ("run","backtest","optimize","accounts","auth"):
            self.assertFalse(c.allowed([command],None))
        self.assertFalse(c.allowed(["/work/other.dll","--bundle","x","y"],"dotnet"))
    def test_successful_report_with_running_container_stops_not_passes(self):
        with tempfile.TemporaryDirectory() as tmp:
            root=Path(tmp);clock=[0.0];running=[True];calls=[]
            class Fake:
                out=root
                def call(self,label,args,**kw):
                    calls.append(args[:2])
                    if args[1]=="inspect":raw=json.dumps(dict(Running=running[0],Status="running" if running[0] else "exited",ExitCode=0 if running[0] else 143))
                    elif args[1]=="logs":raw=json.dumps(dict(success=True,errorCode=None,errors=[],warnings=[]))
                    else:raw=""
                    if args[1]=="stop":running[0]=False
                    (root/(label+".stdout.txt")).write_text(raw);(root/(label+".stderr.txt")).write_text("")
                    return raw,0
            def sleep(n):clock[0]+=n
            result=c.supervise(Fake(),"build",root,["build","/work/product.csproj"],timeout=10,report_grace=4,
                watch_compiler=True,clock=lambda:clock[0],sleep=sleep,cleanup=lambda name:True)
            self.assertTrue(result["CompilerSuccess"]);self.assertFalse(result["NaturalExit"])
            self.assertIsNone(result["ExitCode"]);self.assertEqual(result["TimeoutKind"],"POST_COMPILER_REPORT")
            self.assertTrue(result["ContainerRemoved"]);self.assertIn(["docker","top"],calls);self.assertIn(["docker","stop"],calls)
    def test_final_compiler_conflict_and_cleanup_fail_closed(self):
        with tempfile.TemporaryDirectory() as tmp:
            root=Path(tmp);clock=[0.0];logs=[0]
            class Fake:
                out=root
                def call(self,label,args,**kw):
                    if args[1]=="inspect":raw=json.dumps(dict(Running=False,Status="exited",ExitCode=0))
                    elif args[1]=="logs":
                        logs[0]+=1
                        raw=json.dumps(dict(success=True,errorCode=None,errors=[],warnings=[]))
                        if logs[0]>1:raw+="\n"+json.dumps(dict(success=False,errorCode="CT0006",errors=[]))
                    else:raw=""
                    (root/(label+".stdout.txt")).write_text(raw);(root/(label+".stderr.txt")).write_text("")
                    return raw,0
            row=c.supervise(Fake(),"conflict",root,["build","/work/product.csproj"],timeout=10,report_grace=4,
                watch_compiler=True,clock=lambda:clock[0],sleep=lambda n:None,cleanup=lambda name:False)
            self.assertFalse(row["CompilerSuccess"]);self.assertFalse(row["FinalCompilerReportUnique"])
            self.assertFalse(c.qualified_stage(row))
    def test_metadata_workspace_and_local_publication_permissions(self):
        import stat
        with tempfile.TemporaryDirectory() as tmp:
            root=Path(tmp);root.chmod(0o700)
            paths=c.local_vendor_paths(root)
            self.assertEqual(stat.S_IMODE(root.stat().st_mode),0o755)
            for path,_ in paths:
                self.assertEqual(stat.S_IMODE((path/"Sources/Robots").stat().st_mode),0o777)
    def test_all_ordinary_calls_share_elapsed_budget(self):
        with tempfile.TemporaryDirectory() as tmp:
            root=Path(tmp);clock=[0.0];limits=[]
            class Fake:
                out=root
                def call(self,label,args,**kw):
                    limits.append((label,kw["timeout"]))
                    clock[0]+=2
                    if args[1]=="inspect":raw=json.dumps(dict(Running=False,Status="exited",ExitCode=0))
                    elif args[1]=="logs":raw=json.dumps(dict(success=True,errorCode=None,errors=[],warnings=[]))
                    else:raw=""
                    (root/(label+".stdout.txt")).write_text(raw);(root/(label+".stderr.txt")).write_text("")
                    return raw,0
            row=c.supervise(Fake(),"budget",root,["build","/work/product.csproj"],timeout=10,report_grace=4,
                watch_compiler=True,clock=lambda:clock[0],sleep=lambda n:None,cleanup=lambda name:True)
            self.assertEqual([x[1] for x in limits[:4]],[10,8,6,4])
            self.assertTrue(c.qualified_stage(row))
            self.assertGreaterEqual(row["TotalSupervisorSecondsIncludingCleanup"],row["ElapsedSeconds"])
    def test_bundle_requires_both_exact_native_assemblies(self):
        b=dict(Bundles=[dict(AlgoSha256="a",Framework="net10.0",Assemblies=[
            dict(Name="Mxm.Core",TargetFramework=c.EXPECTED_FRAMEWORK),dict(Name="Mxm.Cloud",TargetFramework=c.EXPECTED_FRAMEWORK)])])
        self.assertTrue(c.verified_bundle(b,"a"));self.assertFalse(c.verified_bundle(b,"b"))
        b["Bundles"][0]["Assemblies"].pop();self.assertFalse(c.verified_bundle(b,"a"))

if __name__=="__main__":unittest.main()
