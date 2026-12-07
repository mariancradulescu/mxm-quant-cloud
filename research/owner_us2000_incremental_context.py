"""One observation per clock: native ETF bars, derived controls, causal index context."""
import argparse,hashlib,os,subprocess
from pathlib import Path
from .decode import need
from .owner_estate_recovery import canonical_bar
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_estate_staged_recovery import restore_artifact
from .owner_estate_incremental_context import aggregate,OVERLAY,PUBLIC
from .integrated_market_readback import normalized_bars
from . import owner_eer1_source as custody
from .owner_us_etf_context import check as context_scope,stamp

STUDY='OWNER_US2000_INCREMENTAL_CONTEXT_1'
NATIVE_ENGINE_STUDY='OWNER_ETF_NATIVE_CONTEXT_RECONCILIATION_1'
OUT=Path('us2000-incremental-context-public')
NATIVE=(15607321140,46886733688,'e23042e622281cac4c0beac5e8d8d87aba8aa0cb7de0b2933b451e43ac0caafb')
NATIVE_PUBLIC=(15607381311,46886733688,'d57eb98b293cd1076ac16780333715c4da014e41fb7700b536137126f1676eea')
NAMES=('QQQ.US','SPY.US','US500','NAS100','US2000')
FIELDS=('Open','High','Low','Close')

def reconcile(derived,native):
    def index(rows):
        normalized=[canonical_bar(x) for x in rows]
        by={(x['OpenAt'],x['CloseAt']):x for x in normalized}
        need(len(by)==len(rows),'ETF_DUPLICATE_SOURCE_CLOCK')
        return by
    a,b=index(derived),index(native);common=a.keys()&b.keys()
    bad={k for k in common if any(a[k][f]!=b[k][f] for f in FIELDS)}
    rows=[b.get(k,a.get(k)) for k in sorted(a.keys()|b.keys()) if k not in bad]
    need(len(rows)==len(a.keys()|b.keys())-len(bad),'ETF_CANONICAL_UNIQUENESS')
    return rows,dict(Derived=len(a),Native=len(b),SharedClock=len(common),OhlcConflicts=len(bad),
        VolumeOnlyDifferences=sum(a[k]['TickVolume']!=b[k]['TickVolume'] for k in common-bad),
        Canonical=len(rows),ConflictClocksExcluded=True,OneOutcomePerClock=True)

def check():
    p=context_scope()
    native=Path('src/Mxm.PathResearch/EtfNativeContext.cs').read_text()
    need(NATIVE_ENGINE_STUDY in native and 'ETF_CONTEXT_STRICT_MATURITY' in native and len(NATIVE[2])==len(NATIVE_PUBLIC[2])==64,'ETF_NATIVE_REGISTRATION')
    return p

def evaluate(work):
    p=check();work.mkdir(mode=0o700,parents=True);OUT.mkdir()
    verified_download(*NATIVE,work/'native');verified_download(*NATIVE_PUBLIC,work/'native-public')
    receipt=read(work/'native/receipt.json');facts=read(work/'native-public/summary.json')
    payload=custody.unpack(work/'native',receipt['Sealed'],os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode(),str(NATIVE[1]))
    need(payload['Study']==facts['Study']==p['Study'] and payload['RunId']==receipt['RunId']==str(NATIVE[1]) and
        payload['RegistrationSha256']==receipt['RegistrationSha256']==facts['RegistrationSha256'] and
        payload['Orders']==facts['Orders']==0 and not payload['CloudActivated'] and not facts['CloudActivated'] and
        facts['TotalClosedBars']==1518,'ETF_NATIVE_CUSTODY_SCOPE')
    expected={f"{x['Symbol']}/{x['Timeframe']}":x for x in facts['Series']}
    for key,rows in payload['Series'].items():
        need(len(rows)==expected[key]['Rows'] and hashlib.sha256(exact_json(rows).encode()).hexdigest()==expected[key]['CanonicalSha256'],'ETF_NATIVE_CANONICAL_HASH')
    verified_download(*PUBLIC,work/'overlay-public');sealed=restore_artifact(OVERLAY,work/'overlay')
    proof=read(work/'overlay-public/overlay-receipt.json');manifest=read(work/'overlay/source.json')
    need(proof==read(work/'overlay/overlay-receipt.json') and manifest==read(work/'overlay-public/reconciled-overlay-manifest.json') and
        sha(work/'overlay/source.json')==sealed['SourceSha256']==proof['OverlayManifestSha256'],'ETF_DERIVED_SOURCE_BINDING')
    from . import owner_us2000_context as extra
    extra_p=extra.check();extra_receipt=read(extra.PRIVATE/'receipt.json');extra_facts=read(extra.PUBLIC/'summary.json')
    added=custody.unpack(extra.PRIVATE,extra_receipt['Sealed'],os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode(),os.environ['GITHUB_RUN_ID'])
    need(added['Study']==extra_p['Study']==extra_facts['Study'] and added['RunId']==os.environ['GITHUB_RUN_ID'] and
        added['RegistrationSha256']==extra_facts['RegistrationSha256']==extra_receipt['RegistrationSha256'] and
        added['Orders']==0 and not added['CloudActivated'],'US2000_INCREMENTAL_CUSTODY')
    for item in extra_facts['Series']:
        key=item['Symbol']+'/'+item['Timeframe'];rows=added['Series'][key]
        need(len(rows)==item['Rows'] and hashlib.sha256(exact_json(rows).encode()).hexdigest()==item['CanonicalSha256'],'US2000_INCREMENTAL_NATIVE_HASH')
    all_native=dict(payload['Series'],**added['Series'])
    changed={(x['New']['Symbol'],x['New']['Timeframe']):x['New'] for x in proof['ChangedSeries']}
    start,end=stamp(p['From']),stamp(p['UntilExclusive']);series=[];reconciliation=[]
    for symbol in NAMES:
        item=changed[symbol,'M5'];path=work/'overlay/reconciled-estate'/item['File']
        need(path.name==item['File'] and sha(path)==item['Sha256'],'ETF_TARGET_M5_HASH')
        m5=read(path);need(m5['Symbol']==symbol and m5['Timeframe']=='M5','ETF_TARGET_M5_IDENTITY')
        for tf,width in [('H1',3600000),('M15',900000)]:
            derived,incomplete=aggregate(m5['Bars'],width)
            derived=[b for b in derived if start<=b['OpenAt'] and b['CloseAt']<=end]
            key=symbol+'/'+tf
            native=normalized_bars(all_native[key]) if key in all_native else []
            merged,report=reconcile(derived,native)
            series.append(dict(Symbol=symbol,Timeframe=tf,Bars=merged))
            reconciliation.append(dict(Symbol=symbol,Timeframe=tf,InputM5Sha256=item['Sha256'],IncompleteM5Buckets=incomplete,**report))
    source=work/'context.json';write(source,dict(Study=NATIVE_ENGINE_STUDY,From=start,End=end,Series=series))
    subprocess.run(['dotnet','src/Mxm.PathResearch/bin/Release/net10.0/Mxm.PathResearch.dll','--etf-native-context',str(source),str(OUT/'information.json')],check=True)
    result=read(OUT/'information.json')
    need(result['Study']==NATIVE_ENGINE_STUDY and result['InputSha256']==sha(source) and result['PriceInformationOnly'] and
        not result['PortfolioEvaluated'] and not result['Selection'] and result['Orders']==0 and not result['CloudActivated'],'ETF_NATIVE_INFORMATION_SCOPE')
    prior=(15614932941,46900393970,'7c1c73fc59a627c69fb1a0ddb1090c0a8ade5a986c48715c68eb75fb7d2abacb')
    verified_download(*prior,work/'prior-information');old=read(work/'prior-information/information.json')
    need([x for x in result['Results'] if x['Symbol']!='US2000']==[x for x in old['Results'] if x['Symbol']!='US2000'],
        'US2000_UNCHANGED_INFORMATION_PARITY')
    write(OUT/'source-receipt.json',dict(Study=STUDY,Native=NATIVE,NativePublic=NATIVE_PUBLIC,Overlay=OVERLAY,
        OriginalNativeEtfBars=1518,AddedNativeUs2000Bars=extra_facts['TotalClosedBars'],NewInformationalComparisons=8,
        PriorInformation=prior,UnchangedSixteenInformationRowsExact=True,AddedRun=os.environ['GITHUB_RUN_ID'],
        AddedSourceCipherSha256=extra_receipt['Sealed']['cipherSha256'],AddedSourcePlainSha256=extra_receipt['Sealed']['plainSha256'],InputSha256=sha(source),OriginalManifestSha256=proof['OverlayManifestSha256'],Reconciliation=reconciliation,
        AvailableBeforeDecision='ALL_FEATURE_BARS_CLOSED_BEFORE_DECISION; TRAIN_LABELS_MATURE_BEFORE_CURRENT_UTC_DAY',
        Selection=False,ExposedDevelopmentOnly=True,IndependentConfirmation=False,FundedPortfolioEvaluated=False,
        SourceBrokerRequests=0,CollectionRequestsRecordedSeparately=True,Orders=0,CloudActivated=False))
    print('ETF_NATIVE_RECONCILED',sum(x['SharedClock'] for x in reconciliation),sum(x['OhlcConflicts'] for x in reconciliation),flush=True)

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work)
