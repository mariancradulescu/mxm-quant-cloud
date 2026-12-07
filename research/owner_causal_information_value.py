"""Causal matched information/mechanism selection and frozen-origin waiting.
Rebuild the authenticated closed-source input; never call the old evaluator.
"""
import argparse,hashlib,os,subprocess
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_estate_staged_recovery import restore_artifact
from . import owner_relational_forward_life as source
from . import owner_us2000_incremental_context as prior

STUDY='OWNER_CAUSAL_INFORMATION_VALUE_1'
OUT=Path('causal-information-public')
PROTOCOL=Path('research/causal_information_value_1.json')

def check():
    p=read(PROTOCOL)
    need(p['Study']==STUDY and p['PriceInformationOnly'] and not p['PortfolioEvaluated'] and
        p['Orders']==0 and not p['CloudActivated'],'CAUSAL_INFORMATION_PROTOCOL')
    need(STUDY in Path('src/Mxm.PathResearch/RelationalAdaptiveValue.cs').read_text() and
        '--causal-information-value' in Path('src/Mxm.PathResearch/Program.cs').read_text(),'CAUSAL_INFORMATION_NATIVE_BINDING')
    return p

def prepare(work):
    work.mkdir(mode=0o700,parents=True);OUT.mkdir()
    etf=source.unpack_native(prior.NATIVE,prior.NATIVE_PUBLIC,work,'etf',1518)
    extra=source.unpack_native(source.EXTRA,source.EXTRA_PUBLIC,work,'us2000',2640);native=dict(etf,**extra)
    verified_download(*prior.PUBLIC,work/'overlay-public');sealed=restore_artifact(prior.OVERLAY,work/'overlay')
    proof=read(work/'overlay-public/overlay-receipt.json');manifest=read(work/'overlay/source.json')
    need(proof==read(work/'overlay/overlay-receipt.json') and manifest==read(work/'overlay-public/reconciled-overlay-manifest.json') and
        sha(work/'overlay/source.json')==sealed['SourceSha256']==proof['OverlayManifestSha256'],'CAUSAL_INFORMATION_SOURCE_CUSTODY')
    changed={(x['New']['Symbol'],x['New']['Timeframe']):x['New'] for x in proof['ChangedSeries']}
    scope=prior.context_scope();start,end=prior.stamp(scope['From']),prior.stamp(scope['UntilExclusive'])
    series=[];reconciliation=[]
    for symbol in prior.NAMES:
        item=changed[symbol,'M5'];path=work/'overlay/reconciled-estate'/item['File']
        need(path.name==item['File'] and sha(path)==item['Sha256'],'CAUSAL_INFORMATION_TARGET_SOURCE_SHA')
        m5=read(path);need(m5['Symbol']==symbol and m5['Timeframe']=='M5','CAUSAL_INFORMATION_TARGET_IDENTITY')
        for tf,width in [('M15',900000),('H1',3600000)]:
            derived,incomplete=prior.aggregate(m5['Bars'],width)
            derived=[b for b in derived if start<=b['OpenAt'] and b['CloseAt']<=end]
            key=symbol+'/'+tf;observed_all=prior.normalized_bars(native[key]) if key in native else []
            observed=[b for b in observed_all if start<=b['OpenAt'] and b['CloseAt']<=end]
            bars,report=prior.reconcile(derived,observed)
            series.append(dict(Symbol=symbol,Timeframe=tf,Bars=bars))
            reconciliation.append(dict(Symbol=symbol,Timeframe=tf,InputM5Sha256=item['Sha256'],IncompleteBuckets=incomplete,
                NativeOutsideRegisteredScope=len(observed_all)-len(observed),**report))
    path=work/'source.json';write(path,dict(Study=source.STUDY,From=start,End=end,Series=series))
    write(OUT/'registration.json',dict(Study=STUDY,ProtocolSha256=sha(PROTOCOL),SourceSha256=sha(path),
        ActualRunId=os.environ['GITHUB_RUN_ID'],ActualRevision=os.environ['GITHUB_SHA'],From=start,End=end,
        NativeEtf=prior.NATIVE,NativeUs2000=source.EXTRA,Overlay=prior.OVERLAY,Reconciliation=reconciliation,
        SameAuthenticInputConstructionAsOriginal=True,OriginalEvaluatorCalled=False,
        SourceBrokerRequests=0,ExposedDevelopmentOnly=True,IndependentConfirmation=False,Orders=0,CloudActivated=False))
    return path

def evaluate(work):
    check();path=prepare(work)
    subprocess.run(['dotnet','src/Mxm.PathResearch/bin/Release/net10.0/Mxm.PathResearch.dll',
        '--causal-information-value',str(path),str(OUT/'information.json')],check=True)
    result=read(OUT/'information.json');rows=result['Results'];waiting=result['WaitingPairs']
    need(result['Study']==STUDY and result['SourceSha256']==sha(path) and len(rows)==384 and len(waiting)==72 and
        result['PriceInformationOnly'] and not result['PortfolioEvaluated'] and not result['GeneralEtfAdmission'] and
        result['Orders']==0 and not result['CloudActivated'],'CAUSAL_INFORMATION_RESULT')
    supported=[r for r in rows if r['Supported']>0]
    summary=dict(Study=STUDY,Rows=len(rows),Supported=len(supported),
        PriceRewardImproved=sum(r['MeanSignedPriceReward']>r['MatchedLocalPriceReward'] for r in supported),
        PriceRewardWorse=sum(r['MeanSignedPriceReward']<r['MatchedLocalPriceReward'] for r in supported),
        PriceRewardEqual=sum(r['MeanSignedPriceReward']==r['MatchedLocalPriceReward'] for r in supported),
        WaitingPairs=len(waiting),WaitingPriceBetter=sum(r['WaitingPriceDifference'] is not None and r['WaitingPriceDifference']>0 for r in waiting),
        WaitingPriceWorse=sum(r['WaitingPriceDifference'] is not None and r['WaitingPriceDifference']<0 for r in waiting),
        PriceInformationOnly=True,MonetaryFeasibilityVerified=False,FundedNetCertified=False,
        ResultSha256=sha(OUT/'information.json'),OriginObservationsSha256=sha(OUT/'information-origin-observations.jsonl.gz'),
        ProtocolSha256=sha(PROTOCOL),InputSha256=sha(path),SourceBrokerRequests=0,
        IndependentConfirmation=False,Orders=0,CloudActivated=False)
    write(OUT/'receipt.json',summary)

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('stage',choices=['check','evaluate']);p.add_argument('--work',type=Path);a=p.parse_args()
    if a.stage=='check':check()
    if a.stage=='evaluate':evaluate(a.work)
