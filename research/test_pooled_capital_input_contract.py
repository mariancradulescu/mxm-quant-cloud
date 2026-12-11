import hashlib, tempfile, unittest
from pathlib import Path
from . import pooled_capital_input_contract as c
from .decode import CaptureContractError
from .bounded_exact_json import write

class PooledCapitalInputContract(unittest.TestCase):
    def test_population_summary_is_required_before_restore(self):
        base="evidence/native-pooled-action-capital"
        names=[base+"/"+x for x in c.required("native-pooled-action-capital")|{"SHA256SUMS"}]
        c.require_roster(names,base,"native-pooled-action-capital")
        with self.assertRaises(CaptureContractError):
            c.require_roster([x for x in names if x!=base+"/"+c.POP+"/summary.json"],base,"native-pooled-action-capital")
    def test_all_comparison_books_are_required(self):
        required=c.required("native-execution-utility")
        self.assertEqual(len([x for x in required if "/book-" in x]),6)
        for missing in required:
            with self.assertRaises(CaptureContractError):
                c.require_roster(["e/"+x for x in required|{"SHA256SUMS"} if x!=missing],"e","native-execution-utility")
    def test_population_scope_and_duplicate_paths_rejected(self):
        with self.assertRaises(CaptureContractError):c.required("native-pooled-action-capital","EARLIER_13W_EXPOSED")
        with self.assertRaises(CaptureContractError):c.require_roster(["e/x","e/x"],"e","native-pooled-action-capital")
    def test_original_manifest_rejects_duplicate_and_unsafe_names(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);digest="a"*64
            for content in (digest+"  x\n"+digest+"  x\n",digest+"  ../x\n","bad  x\n"):
                (root/"SHA256SUMS").write_text(content)
                with self.assertRaises(CaptureContractError):c.manifest(root)
    def test_indexed_shard_rows_hash_and_completeness(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);(root/c.POP).mkdir();files={}
            def put(name,value):
                path=root/name;write(path,value);files[name]=hashlib.sha256(path.read_bytes()).hexdigest()
            for prefix in ("targets","forecasts"):
                name=c.POP+"/"+prefix+"-0000.json";put(name,[{"Witness":1}])
                put(c.POP+"/"+prefix+"-index.json",[dict(File=prefix+"-0000.json",Rows=1,Sha256=files[name])])
            def sums():(root/"SHA256SUMS").write_text("".join(v+"  "+k+"\n" for k,v in sorted(files.items())))
            sums();report=c.verify_selected(root,"executable-action-native-maturity")
            self.assertEqual(report["Counts"],{"targets":1,"forecasts":1})
            (root/c.POP/"targets-0000.json").write_text("[]")
            with self.assertRaises(CaptureContractError):c.verify_selected(root,"executable-action-native-maturity")
    def test_native_consumer_and_dispatcher_are_exact(self):c.code_binding()

if __name__=="__main__":unittest.main()
