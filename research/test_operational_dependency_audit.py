import json,os,tempfile,unittest
from pathlib import Path
from .operational_dependency_audit import run

class DependencySurfaces(unittest.TestCase):
    def test_actual_compile_membership_and_filesystem_patterns(self):
        previous=os.getcwd()
        with tempfile.TemporaryDirectory() as temp:
            try:
                os.chdir(temp);root=Path('src/Mxm.Cloud');root.mkdir(parents=True)
                (root/'MxmCloud.OperationalEconomic.cs').write_text('System.IO.File.ReadAllText("input");\nDirectory.GetFiles("input");\n')
                (root/'MxmCloud.EurResearch.cs').write_text('LocalStorage.GetString("research");\n')
                Path('compile.json').write_text(json.dumps({'Items':{'Compile':[{'Identity':'MxmCloud.OperationalEconomic.cs'}]}}))
                run('report.json','compile.json');r=json.loads(Path('report.json').read_text())
                self.assertTrue(r['ActualCompileMembershipRead'])
                self.assertEqual([x['Status'] for x in r['Findings'] if x['Path'].endswith('OperationalEconomic.cs')],['COMPILED_OPERATIONAL']*2)
                self.assertEqual([x['Status'] for x in r['Findings'] if x['Path'].endswith('EurResearch.cs')],['EXCLUDED_FROM_OPERATIONAL'])
                run('unverified.json')
                self.assertEqual({x['Status'] for x in json.loads(Path('unverified.json').read_text())['Findings']},{'COMPILE_MEMBERSHIP_UNVERIFIED'})
            finally:os.chdir(previous)

if __name__=='__main__':unittest.main()
