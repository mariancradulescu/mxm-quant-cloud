"""Forward-state prediction on already exposed authenticated paired H1/M15 history.
Restore only the frozen source, not previously completed predictive evaluations.
No source requests, portfolio orders, independent confirmation or promotion.
"""
import argparse
import os
import subprocess
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_estate_incremental_context as previous

STUDY='OWNER_FORWARD_REGIME_ESTATE_1'
OUT=Path('forward-regime-estate-public')


def check():
    p=previous.check()
    source=Path('src/Mxm.PathResearch/ForwardRegimeEstate.cs').read_text()
    dispatch=Path('src/Mxm.PathResearch/Program.cs').read_text()
    need(STUDY in source and 'ADAPTIVE_PRIOR_BRIER' in source and
         '"--forward-regime-estate"' in dispatch and 'NativeForwardRegimeForecast' in source,
         'FORWARD_ESTATE_NATIVE_BINDING')
    return p


def restore_view(work):
    p=check()
    work.mkdir(mode=0o700,parents=True)
    base,_=previous.parent.restore(p,work,'Base')
    original=read(base/'reconciled-estate/manifest.json')
    need(sha(base/'reconciled-estate/manifest.json')==p['Base']['ManifestSha256'] and
         len(original)==696 and len({x['Symbol'] for x in original})==106,'FORWARD_BASE_SCOPE')
    verified_download(*previous.PUBLIC,work/'overlay-public')
    delta=work/'overlay'
    sealed=previous.staged.restore_artifact(previous.OVERLAY,delta)
    proof=read(work/'overlay-public/overlay-receipt.json')
    manifest=read(delta/'source.json')
    need(proof==read(delta/'overlay-receipt.json') and
         manifest==read(work/'overlay-public/reconciled-overlay-manifest.json') and
         sha(delta/'source.json')==sealed['SourceSha256']==proof['OverlayManifestSha256'] and
         sealed['Study']==p['Study'] and sealed['Orders']==0 and not sealed['CloudActivated'] and
         len(manifest)==701 and len({x['Symbol'] for x in manifest})==111 and
         sum(x['Rows'] for x in manifest)==15641331,'FORWARD_OVERLAY_BINDING')
    changed={x['New']['File'] for x in proof['ChangedSeries']}
    old={(x['Symbol'],x['Timeframe']):x for x in original}
    view=work/'view'
    view.mkdir()
    for x in (v for v in manifest if v['Timeframe'] in ('H1','M15')):
        f=Path(x['File'])
        need(f.name==str(f),'FORWARD_SAFE_FILE')
        if x['File'] in changed:
            src=delta/'reconciled-estate'/f
        else:
            need(old[(x['Symbol'],x['Timeframe'])]==x,'FORWARD_UNCHANGED_PARENT_SERIES')
            src=base/'reconciled-estate'/f
        need(sha(src)==x['Sha256'],'FORWARD_SERIES_HASH')
        os.link(src,view/f)
    extra,derivation=previous.derive_missing(delta,view,manifest)
    full=sorted(manifest+extra,key=lambda x:(x['Symbol'],x['Timeframe']))
    write(view/'manifest.json',full)
    digest=sha(view/'manifest.json')
    paired={x['Symbol'] for x in full if x['Timeframe']=='H1'}&{x['Symbol'] for x in full if x['Timeframe']=='M15'}
    return p,proof,derivation,view,digest,paired


def evaluate(work):
    p,proof,derivation,view,digest,paired=restore_view(work)
    OUT.mkdir()
    write(OUT/'source-receipt.json',dict(Study=STUDY,EngineRevision=os.environ['GITHUB_SHA'],
        ManifestSha256=digest,OriginalManifestSha256=proof['OverlayManifestSha256'],
        Base=p['Base'],Overlay=previous.OVERLAY,PublicArchive=previous.PUBLIC,
        Derivations=derivation,PairedMarkets=len(paired),InventoryMarkets=111,
        HorizonMinutes=60,HistoryObservations=72,AdaptiveLossDays=30,
        FixedModels=['BASE','SLOW','FAST','EXPANSION','ALL'],AdaptiveModel='ADAPTIVE_PRIOR_BRIER',
        RelativePeerFeatureUsed=False,SourceBrokerRequests=0,OriginalPoliciesReplayed=0,
        Orders=0,CloudActivated=False,IndependentConfirmation=False))
    subprocess.run(['dotnet','src/Mxm.PathResearch/bin/Release/net10.0/Mxm.PathResearch.dll',
        '--forward-regime-estate',str(view),str(OUT/'information.json')],check=True)
    result=read(OUT/'information.json')
    need(result['Study']==STUDY and result['ManifestSha256']==digest and
         result['EvaluatedMarkets']==len(paired) and result['InventoryMarkets']==111 and
         {x['Symbol'] for x in result['Results']}==paired and
         result['PriceInformationOnly'] and not result['PortfolioEvaluated'] and
         not result['IndependentConfirmationCertified'] and result['Orders']==0 and
         not result['CloudActivated'],'FORWARD_NATIVE_RESULT')
    need(sum(x['ConstructedLabels'] for x in result['Results'])>0,'FORWARD_NO_LABELS')
    write(OUT/'result-receipt.json',dict(Study=STUDY,ManifestSha256=digest,
        ResultSha256=sha(OUT/'information.json'),PairedMarkets=len(paired),
        ConstructedLabels=sum(x['ConstructedLabels'] for x in result['Results']),
        Orders=0,CloudActivated=False,IndependentConfirmation=False))
    print('FORWARD_ESTATE_COMPLETE',len(paired),flush=True)


if __name__=='__main__':
    a=argparse.ArgumentParser()
    a.add_argument('stage',choices=['check','evaluate'])
    a.add_argument('--work',type=Path)
    v=a.parse_args()
    check()
    if v.stage=='evaluate':
        evaluate(v.work)
