import tempfile,unittest
from decimal import Decimal
from pathlib import Path
from .owner_net10_frozen_equity_supplement import append_registry
from .merge_eur_scenarios import read
from .guard import CaptureContractError

class RegistryEnvelope(unittest.TestCase):
    def test_exact_prior_bytes_and_decimal_new_quote_survive_streaming(self):
        with tempfile.TemporaryDirectory() as tmp:
            old,new=Path(tmp)/'old.json',Path(tmp)/'new.json'
            prior=b'{"Rows":[{"Price":1.000000000000000000000000001}]}\n'
            old.write_bytes(prior)
            append_registry(old,new,[{'Price':Decimal('1.116660000000000000000000001')}])
            raw=new.read_bytes()
            self.assertTrue(raw.startswith(prior[:-3]+b','))
            self.assertTrue(raw.endswith(b']}\n'))
            self.assertEqual(list(read(new)),['Rows'])
            self.assertEqual(read(new)['Rows'][0],read(old)['Rows'][0])
            self.assertEqual(read(new)['Rows'][1]['Price'],Decimal('1.116660000000000000000000001'))
            self.assertEqual(old.read_bytes(),prior)

    def test_provenance_after_rows_is_rejected(self):
        with tempfile.TemporaryDirectory() as tmp:
            old,new=Path(tmp)/'old.json',Path(tmp)/'new.json'
            old.write_bytes(b'{"Rows":[{}],"SupplementSha256":"x"}\n')
            with self.assertRaises(CaptureContractError):
                append_registry(old,new,[{}])

if __name__=='__main__':unittest.main()
