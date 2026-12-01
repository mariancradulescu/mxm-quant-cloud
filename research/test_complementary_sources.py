import copy,json,subprocess,tempfile,unittest
from decimal import Decimal as D
from pathlib import Path
from .owner_complementary_sources import check,metrics,variants,REPLAY
from .merge_eur_scenarios import exact_json
from .test_owner_eur_checkpoint import fixture,START,DAY

class ComplementarySources(unittest.TestCase):
    def test_registered_ablation_and_actual_profiles(self):
        p=check();self.assertEqual(len(p['Masks']),8)
        self.assertEqual(len(variants()),5)
        self.assertEqual([x['Profile']['EconomicMechanism'] for x in variants()].count('INTERMARKET_DISLOCATION'),3)

    def test_monetary_quality_retains_unknown_and_counts_closed_trades(self):
        e=dict(OpenAt=10,ReservedRiskAtAdmissionEur=D(2),NetEur=D(1),GrossEur=D('1.2'),ExplicitExecutionCostsEur=D('.2'))
        b=dict(Details=dict(Episodes=[e,dict(e,OpenAt=20,NetEur=D(-1))]))
        m=metrics(b);self.assertEqual((m['Closed'],m['NetPerClosedEur'],m['NetPerSumReservedRisk']),(2,0,0))
        self.assertEqual(metrics(b,20)['NetPerClosedEur'],-1)
        b['Details']['Episodes'].append(dict(e,NetEur=None))
        self.assertIsNone(metrics(b)['NetEur']);self.assertIsNone(metrics(b)['MeanEpisodeNetOverReservedRisk'])

    def test_native_binding_and_unsupported_source_keep_cash(self):
        with tempfile.TemporaryDirectory() as d:
            root=Path(d);fixture(root);source=json.loads((root/'source.json').read_bytes())
            market=source['Markets'][0];tape=source['Tapes'][0];names=[f'SYNTH_{i:02}' for i in range(61)]
            source.update(End=START+3*DAY,ExtendedEconomicContext=True,Markets=[],Tapes=[])
            for name in names:
                row=copy.deepcopy(market);row['Market']['Name']=name
                row['Market']['Contract']['Symbol']=name;row['Market']['DatedDevelopment']['Contract']['Symbol']=name
                row['ScheduledClocks']=[x for x in row['ScheduledClocks'] if x<source['End']+7*DAY]
                # Missing official class is genuine missing support, not zero.
                row['Market']['OfficialAssetClass']=None
                source['Markets'].append(row);source['Tapes'].append(dict(tape,Name=name))
            path=root/'source.json';path.write_text(json.dumps(source))
            plan=dict(Study=check()['Study'],Exposure='PROJECT_EXPOSED_CONDITIONAL_DEVELOPMENT',
                SourceProtocolSha256=source['ProtocolSha256'],EvidenceManifestSha256=source['EvidenceManifestSha256'],
                Start=START,SelectionFrom=START+DAY,EvaluationFrom=START+2*DAY,End=START+3*DAY,
                Stresses=[0,.5,1],OriginalInstruments=names[:25],Variants=variants())
            pp=root/'plan.json';pp.write_text(exact_json(plan));registry=root/'registry.json';registry.write_text('{"Rows":[]}\n')
            subprocess.run(['dotnet',REPLAY,'--owner-standalone-estate-controls',str(pp),str(path),str(root/'out'),
                str(root/'verified-protection'),'0',str(registry)],check=True,stdout=subprocess.DEVNULL)
            result=json.loads((root/'out/result.json').read_bytes())
            self.assertEqual((result['SharedPortfolioEvaluations'],result['Orders'],result['CloudActivated']),(6,0,False))
            self.assertTrue(all(b['Result']['Closed']==0 and b['Result']['CashEur']==300 for b in result['CommonBooks']))
            out=root/'information.json'
            subprocess.run(['dotnet',REPLAY,'--owner-complementary-information',str(pp),str(path),str(out)],check=True,stdout=subprocess.DEVNULL)
            info=json.loads(out.read_bytes());self.assertEqual(info['CommonSymbolHorizonClocks'],0)
            self.assertTrue(info['Missing']);self.assertFalse(info['PortfolioEvaluated'])
            adaptive=info['AdaptiveSourceSelection']
            self.assertEqual(adaptive['CommonSupport'],0)
            self.assertEqual((adaptive['Daily'],adaptive['Summaries']),([],[]))
            self.assertFalse(adaptive['EconomicPolicyChanged'])

if __name__=='__main__':unittest.main()
