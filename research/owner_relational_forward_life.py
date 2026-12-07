"""A new relational reward/lifetime and entry-wait hypothesis, not prior context reruns.
Canonical native ETF/US2000 plus already verified derived controls; no broker calls.
"""
import argparse,hashlib,os,subprocess
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_estate_staged_recovery import restore_artifact
from . import owner_eer1_source as custody
from . import owner_us2000_incremental_context as prior
STUDY='OWNER_RELATIONAL_FORWARD_LIFETIME_1'
OUT=Path('relational-forward-public')
EXTRA=(15617190178,46902347557,'b775973ae27c99c911d554018c2b2d80c3fff0cebd7ff9fd4fd9c1dd6fd462ca')
EXTRA_PUBLIC=(15615289497,46902347557,'7ed81b3c94236f907447dd65367f6268b46aa81c7cda5e9ec946dffb51569fb1')

def check():
    prior.check()
    need(STUDY in Path('src/Mxm.PathResearch/RelationalForwardLife.cs').read_text() and
        '--relational-forward-life' in Path('src/Mxm.PathResearch/Program.cs').read_text(),
        'RELATIONAL_FORWARD_NATIVE_BINDING')

def unpack_native(spec,public_spec,work,name,expected_bars):
    verified_download(*spec,work/name);verified_download(*public_spec,work/(name+'-public'))
    receipt=read(work/name/'receipt.json');facts=read(work/(name+'-public')/'summary.json')
    payload=custody.unpack(work/name,receipt['Sealed'],os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode(),str(spec[1]))
    need(payload['RunId']==receipt['RunId']==str(spec[1]) and payload['Study']==facts['Study'] and
        payload['RegistrationSha256']==receipt['RegistrationSha256']==facts['RegistrationSha256'] and
        payload['Orders']==facts['Orders']==0 and not payload['CloudActivated'] and not facts['CloudActivated'] and
        facts['TotalClosedBars']==expected_bars,'RELATIONAL_NATIVE_SOURCE_CUSTODY')
    expected={f"{r['Symbol']}/{r['Timeframe']}":r for r in facts['Series']}
    for key,rows in payload['Series'].items():
        need(len(rows)==expected[key]['Rows'] and hashlib.sha256(exact_json(rows).encode()).hexdigest()==expected[key]['CanonicalSha256'],
            'RELATIONAL_NATIVE_SOURCE_CANONICAL_SHA')
    return payload['Series']

def evaluate(work):
    check();work.mkdir(mode=0o700,parents=True);OUT.mkdir()
    etf=unpack_native(prior.NATIVE,prior.NATIVE_PUBLIC,work,'etf',1518)
    extra=unpack_native(EXTRA,EXTRA_PUBLIC,work,'us2000',2640)
    native=dict(etf,**extra)
    verified_download(*prior.PUBLIC,work/'overlay-public');sealed=restore_artifact(prior.OVERLAY,work/'overlay')
    proof=read(work/'overlay-public/overlay-receipt.json');manifest=read(work/'overlay/source.json')
    need(proof==read(work/'overlay/overlay-receipt.json') and manifest==read(work/'overlay-public/reconciled-overlay-manifest.json') and
        sha(work/'overlay/source.json')==sealed['SourceSha256']==proof['OverlayManifestSha256'],'RELATIONAL_DERIVED_SOURCE_BINDING')
    changed={(x['New']['Symbol'],x['New']['Timeframe']):x['New'] for x in proof['ChangedSeries']}
    scope=prior.context_scope();start,end=prior.stamp(scope['From']),prior.stamp(scope['UntilExclusive'])
    series=[];reconciliation=[]
    for symbol in prior.NAMES:
        item=changed[symbol,'M5'];path=work/'overlay/reconciled-estate'/item['File']
        need(path.name==item['File'] and sha(path)==item['Sha256'],'RELATIONAL_TARGET_M5_HASH')
        m5=read(path);need(m5['Symbol']==symbol and m5['Timeframe']=='M5','RELATIONAL_TARGET_M5_IDENTITY')
        for tf,width in [('M15',900000),('H1',3600000)]:
            derived,incomplete=prior.aggregate(m5['Bars'],width)
            derived=[b for b in derived if start<=b['OpenAt'] and b['CloseAt']<=end]
            key=symbol+'/'+tf;observed_all=prior.normalized_bars(native[key]) if key in native else []
            observed=[b for b in observed_all if start<=b['OpenAt'] and b['CloseAt']<=end]
            bars,report=prior.reconcile(derived,observed)
            series.append(dict(Symbol=symbol,Timeframe=tf,Bars=bars))
            reconciliation.append(dict(Symbol=symbol,Timeframe=tf,InputM5Sha256=item['Sha256'],IncompleteBuckets=incomplete,
                NativeOutsideRegisteredScope=len(observed_all)-len(observed),**report))
    source=work/'source.json';write(source,dict(Study=STUDY,From=start,End=end,Series=series))
    write(OUT/'registration.json',dict(Study=STUDY,ActualRunId=os.environ['GITHUB_RUN_ID'],
        ActualRevision=os.environ['GITHUB_SHA'],From=start,End=end,NativeEtf=prior.NATIVE,NativeUs2000=EXTRA,
        PublicNativeEtf=prior.NATIVE_PUBLIC,PublicNativeUs2000=EXTRA_PUBLIC,Overlay=prior.OVERLAY,
        SourceSha256=sha(source),Reconciliation=reconciliation,Targets=['US500','NAS100','US2000'],
        Leaders=['QQQ.US','SPY.US'],Timeframes=['M15','H1'],HorizonsBars=[1,2,4,8],EntryDelaysBars=[0,1],
        Models=['MATCHED_LOCAL','LOCAL_AND_LEADER'],RegisteredInformationRows=168,MinimumTrainingDays=3,
        MinimumTrainingLabels=12,Ridge='.01',ClosedBarTargetsNotExecutedFills=True,OriginalPoliciesReplayed=0,
        SourceBrokerRequests=0,ExposedDevelopmentOnly=True,IndependentConfirmation=False,Orders=0,CloudActivated=False))
    subprocess.run(['dotnet','src/Mxm.PathResearch/bin/Release/net10.0/Mxm.PathResearch.dll',
        '--relational-forward-life',str(source),str(OUT/'information.json')],check=True)
    result=read(OUT/'information.json')
    need(result['Study']==STUDY and result['SourceSha256']==sha(source) and len(result['Results'])==168 and
        result['PriceInformationOnly'] and not result['PortfolioEvaluated'] and not result['Selection'] and
        result['Orders']==0 and not result['CloudActivated'],'RELATIONAL_FORWARD_ACTUAL_RESULT')
    write(OUT/'receipt.json',dict(Study=STUDY,InputSha256=sha(source),ResultSha256=sha(OUT/'information.json'),
        NativeEtfBars=1518,NativeUs2000Bars=2640,InformationRows=168,OneObservationPerCanonicalClock=True,
        FundedPortfolioEvaluated=False,IndependentConfirmation=False,SourceBrokerRequests=0,Orders=0,CloudActivated=False))

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('stage',choices=['check','evaluate']);p.add_argument('--work',type=Path);a=p.parse_args();check()
    if a.stage=='evaluate':evaluate(a.work)
