"""Exact nested tuple regression: no float coercion or legacy byte changes."""
import unittest
from decimal import Decimal as D
from .merge_eur_scenarios import exact_json
class ExactTupleProof(unittest.TestCase):
    def test_nested_axes(self):
        a=dict(FamilyAxes=[(True,D('0')),(False,D('2')),(True,D('2'))],Target=D('2.5'))
        self.assertEqual(exact_json(a),'{"FamilyAxes":[[true,0],[false,2],[true,2]],"Target":2.5}')
        self.assertEqual(exact_json(a),exact_json(dict(a,FamilyAxes=[list(x) for x in a['FamilyAxes']])))
    def test_legacy_serializable_tuple_bytes(self):
        self.assertEqual(exact_json(('A', 1, {'b':[True, 2]})), '["A", 1, {"b": [true, 2]}]')
        self.assertEqual(exact_json({'a':('X', 1)}),'{"a":["X", 1]}')
    def test_exact_precision(self):
        self.assertEqual(exact_json((D('0.12345678901234567890123456789'),)),'[0.12345678901234567890123456789]')
        with self.assertRaises(ValueError):exact_json((D('NaN'),))
