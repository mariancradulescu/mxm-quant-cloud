"""Matched state benchmarks and future-only price-path targets on exposed history."""
import argparse,os,subprocess
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from . import owner_forward_regime_estate as previous

STUDY='OWNER_STRICT_FORWARD_PATH_1'
OUT=Path('strict-forward-path-public')

def check():
    previous.check()
    native=Path('src/Mxm.PathResearch/ForwardPathEstate.cs').read_text()
    need(STUDY in native and 'EXACT_TRANSITION' in native and 'ADAPTIVE_MIXTURE' in native and
         '--strict-forward-path' in Path('src/Mxm.PathResearch/Program.cs').read_text(),'STRICT_PATH_BINDING')

def evaluate(work):
    check();p,proof,derivation,view,digest,paired=previous.restore_view(work);OUT.mkdir()
    write(OUT/'source-receipt.json',dict(Study=STUDY,EngineRevision=os.environ['GITHUB_SHA'],
        ManifestSha256=digest,OriginalManifestSha256=proof['OverlayManifestSha256'],
        Base=p['Base'],Overlay=previous.previous.OVERLAY,Derivations=derivation,
        PathHorizonsMinutes=[15,60,180],HistoryObservations=72,AdaptiveLossDays=30,
        EntryProxy='FIRST_BAR_OPEN_STRICTLY_AFTER_DECISION',TargetIsActualFill=False,
        RelativePeerFeatureUsed=False,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False))
    subprocess.run(['dotnet','src/Mxm.PathResearch/bin/Release/net10.0/Mxm.PathResearch.dll',
        '--strict-forward-path',str(view),str(OUT/'information.json')],check=True)
    d=read(OUT/'information.json')
    need(d['Study']==STUDY and d['ManifestSha256']==digest and d['EvaluatedMarkets']==len(paired) and
         {x['Symbol'] for x in d['Results']}==paired and d['PathHorizonsMinutes']==[15,60,180] and
         d['PriceInformationOnly'] and not d['PortfolioEvaluated'] and not d['IndependentConfirmationCertified'] and
         d['Orders']==0 and not d['CloudActivated'],'STRICT_PATH_RESULT')
    labels=sum(h['ConstructedLabels'] for x in d['Results'] for h in x['StrictPaths'])
    need(labels>0 and all([h['HorizonMinutes'] for h in x['StrictPaths']]==[15,60,180] for x in d['Results']),
         'STRICT_PATH_HORIZONS')
    for x in d['Results']:
        for block in [x['StateBenchmarks'],*x['StrictPaths']]:
            for phase in {s['Phase'] for s in block['Scores']}:
                rows=[s['Metrics'] for s in block['Scores'] if s['Phase']==phase]
                need(len({r['Scored'] for r in rows})==1,'STRICT_PATH_MATCHED_SCORE_SUPPORT')
    write(OUT/'result-receipt.json',dict(Study=STUDY,ResultSha256=sha(OUT/'information.json'),
        ManifestSha256=digest,EvaluatedMarkets=len(paired),ConstructedPathLabels=labels,
        OverlappingHorizonsNotIndependent=True,Orders=0,CloudActivated=False,IndependentConfirmation=False))
    print('STRICT_PATH_COMPLETE',len(paired),labels,flush=True)

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path)
    v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work)
