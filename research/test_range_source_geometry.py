import json,subprocess,tempfile,unittest
from pathlib import Path
from . import owner_range_source_geometry as study
from .owner_complementary_sources import variants as parent_variants
from .test_owner_eur_checkpoint import fixture,START,DAY
from .merge_eur_scenarios import exact_json

class RangeSourceGeometry(unittest.TestCase):
    def test_only_source_and_destination_axis_changes(self):
        p=study.check();self.assertEqual(p['ActiveEvaluations'],9)
        base=next(v for v in parent_variants() if v['Id']=='RANGE_ORTHOGONAL_AMPLITUDE_61')['Profile']
        for variant in study.variants():
            differences={k for k in set(base)|set(variant['Profile']) if base.get(k)!=variant['Profile'].get(k)}
            self.assertEqual(differences,{'PredictiveSignalSource'})

    def test_native_registered_four_books_on_missing_peer_context(self):
        import copy
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);fixture(root);source=json.loads((root/'source.json').read_bytes())
            market=source['Markets'][0];tape=source['Tapes'][0];names=[f'SYNTH_{i:02}' for i in range(61)]
            source.update(End=START+3*DAY,ExtendedEconomicContext=True,Markets=[],Tapes=[])
            for name in names:
                row=copy.deepcopy(market);row['Market']['Name']=name;row['Market']['OfficialAssetClass']=None
                row['Market']['Contract']['Symbol']=name;row['Market']['DatedDevelopment']['Contract']['Symbol']=name
                row['ScheduledClocks']=[x for x in row['ScheduledClocks'] if x<source['End']+7*DAY]
                source['Markets'].append(row);source['Tapes'].append(dict(tape,Name=name))
            path=root/'source.json';path.write_text(json.dumps(source));registry=root/'registry.json';registry.write_text('{"Rows":[]}\n')
            plan=dict(Study=study.check()['Study'],Exposure='PROJECT_EXPOSED_CONDITIONAL_DEVELOPMENT',
                SourceProtocolSha256=source['ProtocolSha256'],EvidenceManifestSha256=source['EvidenceManifestSha256'],
                Start=START,SelectionFrom=START+DAY,EvaluationFrom=START+2*DAY,End=START+3*DAY,Stresses=[0,.5,1],
                OriginalInstruments=names[:25],Variants=study.variants())
            pp=root/'plan.json';pp.write_text(exact_json(plan))
            subprocess.run(['dotnet',study.parent.REPLAY,'--owner-standalone-estate-controls',str(pp),str(path),str(root/'out'),
                str(root/'verified-protection'),'0',str(registry)],check=True,stdout=subprocess.DEVNULL)
            result=json.loads((root/'out/result.json').read_bytes())
            self.assertEqual(result['SharedPortfolioEvaluations'],4)
            self.assertTrue(all(b['Result']['Closed']==0 and b['Result']['CashEur']==300 for b in result['CommonBooks']))

if __name__=='__main__':unittest.main()
