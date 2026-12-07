"""Reuse the protected 111-market overlay for strictly causal price-information evaluation.
No source requests, portfolio orders, independent confirmation or economic promotion.
"""
import argparse,os,subprocess,hashlib
from collections import defaultdict
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_authentic_estate_overlay_benchmark as parent
from . import owner_estate_staged_recovery as staged

STUDY='OWNER_ESTATE_INCREMENTAL_CONTEXT_1'
OUT=Path('estate-incremental-context-public')
RUN=46179900817
OVERLAY=dict(Id=15276973849,RunId=RUN,Sha256='57d04b0995004f1870504ddc1d46e0f9283523c2727ddbd1d7d70d985e7282eb')
PUBLIC=(15276929133,RUN,'b94ee2640a9d4d49d9c424d2a96647aa20bd8874798a3da9dc4acb393d027295')
ROSTER=(14922310335,45396314675,'d978b97e08d75a9ca92638c570d1ff77f9ceb300733244b0c9da2346a3c6faba')
PRIOR=(15591631101,46854764016,'0762c64bd46c6e5c65456b3e2c74a3d9ac669ac5c97473e49a1e5e4e178e9749')
MISSING_NAMES={'QQQ.US','SPY.US','US2000'}
M5=300000

def aggregate(rows,width):
    need(width in (3*M5,12*M5),'CONTEXT_AGGREGATE_WIDTH')
    need(all(x['CloseAt']-x['OpenAt']==M5 and x['OpenAt']%M5==0 and x['Low']>0 and
        x['Low']<=min(x['Open'],x['Close'])<=max(x['Open'],x['Close'])<=x['High'] and x['TickVolume']>=0 for x in rows)
        and all(a['CloseAt']<=b['OpenAt'] for a,b in zip(rows,rows[1:])),'CONTEXT_AGGREGATE_INPUT')
    groups=defaultdict(list)
    for x in rows:groups[x['OpenAt']//width*width].append(x)
    result=[];incomplete=0
    for at,v in sorted(groups.items()):
        if [x['OpenAt'] for x in v]!=list(range(at,at+width,M5)):
            incomplete+=1;continue
        result.append(dict(OpenAt=at,CloseAt=at+width,Open=v[0]['Open'],High=max(x['High'] for x in v),
            Low=min(x['Low'] for x in v),Close=v[-1]['Close'],TickVolume=sum(x['TickVolume'] for x in v)))
    return result,incomplete

def derive_missing(delta,view,manifest):
    by={(x['Symbol'],x['Timeframe']):x for x in manifest}
    need({s for s,_ in by}-{s for s,t in by if t in ('H1','M15')}==MISSING_NAMES,'CONTEXT_MISSING_NAMES')
    extra=[];proof=[]
    for s in sorted(MISSING_NAMES):
        item=by[s,'M5'];path=delta/'reconciled-estate'/item['File'];need(sha(path)==item['Sha256'],'CONTEXT_M5_SHA')
        raw=read(path);rows=raw['Bars'];need(raw['Symbol']==s and raw['Timeframe']=='M5' and len(rows)==item['Rows'],'CONTEXT_M5_IDENTITY')
        for tf,width in [('M15',3*M5),('H1',12*M5)]:
            bars,incomplete=aggregate(rows,width)
            row=dict(Symbol=s,Timeframe=tf,InputM5Rows=len(rows),InputM5Sha256=item['Sha256'],CompleteBars=len(bars),IncompleteBuckets=incomplete,
                DerivedNotBrokerNative=True,NoImputation=True)
            if bars:
                name=hashlib.sha256((s+'/'+tf+'/COMPLETE_M5_AGGREGATION_1').encode()).hexdigest()+'.json'
                f=view/name;write(f,dict(Symbol=s,Timeframe=tf,Bars=bars));extra.append(dict(Symbol=s,Timeframe=tf,File=name,Sha256=sha(f),Rows=len(bars)))
                row['DerivedSha256']=sha(f)
            proof.append(row)
    return extra,proof
def check():
    p=parent.check()
    source=Path('src/Mxm.PathResearch/RecoveredTransitionEstate.cs').read_text()
    dispatch=Path('src/Mxm.PathResearch/Program.cs').read_text()
    need(STUDY in source and 'RunPersistence' in source and '"--estate-context-blend"' in dispatch and
        len(OVERLAY['Sha256'])==len(PUBLIC[2])==len(ROSTER[2])==64,'ESTATE_PERSISTENCE_REGISTRATION')
    return p

def evaluate(work):
    p=check();work.mkdir(mode=0o700,parents=True);OUT.mkdir()
    base,receipt=parent.restore(p,work,'Base')
    original=read(base/'reconciled-estate/manifest.json')
    need(sha(base/'reconciled-estate/manifest.json')==p['Base']['ManifestSha256'] and
        len(original)==696 and len({x['Symbol'] for x in original})==106,'PERSISTENCE_BASE_SCOPE')
    verified_download(*PUBLIC,work/'overlay-public')
    delta=work/'overlay';sealed=staged.restore_artifact(OVERLAY,delta)
    proof=read(work/'overlay-public/overlay-receipt.json')
    manifest=read(delta/'source.json')
    need(proof==read(delta/'overlay-receipt.json') and
        manifest==read(work/'overlay-public/reconciled-overlay-manifest.json') and
        sha(delta/'source.json')==sealed['SourceSha256']==proof['OverlayManifestSha256'] and
        sealed['Study']==p['Study'] and sealed['Orders']==0 and not sealed['CloudActivated'] and
        len(manifest)==701 and len({x['Symbol'] for x in manifest})==111 and sum(x['Rows'] for x in manifest)==15641331,
        'PERSISTENCE_OVERLAY_BINDING')
    changed={x['New']['File'] for x in proof['ChangedSeries']}
    old={(x['Symbol'],x['Timeframe']):x for x in original}
    view=work/'view';view.mkdir()
    selected=[x for x in manifest if x['Timeframe'] in ('H1','M15')]
    for x in selected:
        f=Path(x['File']);need(f.name==str(f),'PERSISTENCE_SAFE_FILE')
        if x['File'] in changed:src=delta/'reconciled-estate'/f
        else:
            need(old[(x['Symbol'],x['Timeframe'])]==x,'PERSISTENCE_UNCHANGED_PARENT_SERIES')
            src=base/'reconciled-estate'/f
        need(sha(src)==x['Sha256'],'PERSISTENCE_SERIES_HASH')
        os.link(src,view/f)
    extra,derivation=derive_missing(delta,view,manifest)
    selected+=extra
    full=sorted(manifest+extra,key=lambda x:(x['Symbol'],x['Timeframe']))
    write(view/'manifest.json',full)
    derived_digest=sha(view/'manifest.json')
    write(OUT/'derived-series-receipt.json',dict(OriginalManifestSha256=proof['OverlayManifestSha256'],DerivedManifestSha256=derived_digest,
        Rows=derivation,OriginalSeriesPreserved=True,SourceBrokerRequests=0))
    subprocess.run(['dotnet','src/Mxm.PathResearch/bin/Release/net10.0/Mxm.PathResearch.dll','--estate-context-blend',
        str(view),str(OUT/'information.json')],check=True)
    result=read(OUT/'information.json')
    need(result['Study']==STUDY and result['ManifestSha256']==derived_digest and
        result['EvaluatedSeries']==len(selected) and result['EvaluatedMarkets']==len({x['Symbol'] for x in selected}) and
        result['InventoryMarkets']==111 and result['MaturedLabelClocksAcrossSeries']>0 and result['PriceInformationOnly'] and
        not result['PortfolioEvaluated'] and not result['IndependentConfirmationCertified'] and
        result['Orders']==0 and not result['CloudActivated'],'PERSISTENCE_NATIVE_RESULT')
    # Exact legacy control parity on original series, not an outcome-selected subset.
    verified_download(*PRIOR,work/'prior-information')
    old_info=read(work/'prior-information/information.json')
    need(old_info['Study']=='OWNER_ESTATE_PERSISTENCE_BREADTH_1' and old_info['ManifestSha256']==proof['OverlayManifestSha256'] and
        old_info['EvaluatedSeries']==214 and old_info['EvaluatedMarkets']==108 and old_info['Orders']==0 and not old_info['CloudActivated'],'CONTEXT_PRIOR_SCOPE')
    current={(x['Symbol'],x['Timeframe']):x for x in result['Results']}
    for oldrow in old_info['Results']:
        row=current[oldrow['Symbol'],oldrow['Timeframe']]
        baseline=[x for x in row['Results'] if x['Model'] in ('SINGLE','PERSISTENCE','MATCHED_SINGLE','MATCHED_PERSISTENCE')]
        need(baseline==oldrow['Results'],'CONTEXT_ORIGINAL_CONTROL_PARITY')
    # Join official inventory only after scoring: present observed contract
    # feasibility and information separately. No current margin is backdated.
    verified_download(*ROSTER,work/'roster')
    from . import owner_official_eur_source as wire
    raw=work/'roster/receipt.json'
    need(sha(raw)==wire.history.RECEIPT_SHA,'PERSISTENCE_ROSTER_RECEIPT')
    roster={r['name']:r for r in read(raw)['contractRoster']}
    economic=set(receipt['Evidence']['EconomicMarkets']);rows=[]
    for symbol in sorted({x['Symbol'] for x in manifest}):
        rr=roster.get(symbol);info=[x for x in result['Results'] if x['Symbol']==symbol]
        rows.append(dict(Symbol=symbol,OfficialRosterPresent=rr is not None,Category=rr.get('category') if rr else None,
            MarginObservedAt=rr.get('marginAvailableAt') if rr else None,
            MinimumBuyMarginRaw=rr.get('buyMarginRaw') if rr else None,
            MinimumSellMarginRaw=rr.get('sellMarginRaw') if rr else None,
            MarginMoneyDigits=rr.get('marginMoneyDigits') if rr else None,
            MinimumVolumeProtocolCents=rr.get('minVolume') if rr else None,
            MonetarySourcePreviouslyAvailable=symbol in economic,InformationSeries=len(info),
            SelectionOnly=[dict(Timeframe=x['Timeframe'],Results=[q for q in x['Results'] if q['Phase']=='SELECTION']) for x in info],
            HistoricalTermsCertified=False,PortfolioEligibleCertified=False))
    write(OUT/'information-priority.json',dict(Study=STUDY,Rows=rows,PriceAndMonetaryEvidenceSeparated=True,
        MissingHistoryNotUnavailable=True,NoPermanentExclusions=True,Orders=0,CloudActivated=False))
    write(OUT/'source-receipt.json',dict(Study=STUDY,ManifestSha256=derived_digest,OriginalManifestSha256=proof['OverlayManifestSha256'],Base=p['Base'],
        PriorInformation=PRIOR,OriginalInformationControlsExactParity=True,DerivedSeries=len(extra),
        Overlay=OVERLAY,PublicArchive=PUBLIC,Roster=ROSTER,InventoryMarkets=111,EvaluatedMarkets=result['EvaluatedMarkets'],
        EvaluatedSeries=result['EvaluatedSeries'],Labels=result['MaturedLabelClocksAcrossSeries'],
        SourceBrokerRequests=0,OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False,IndependentConfirmation=False))
    print('ESTATE_PERSISTENCE_COMPLETE',result['EvaluatedSeries'],result['EvaluatedMarkets'],result['MaturedLabelClocksAcrossSeries'],flush=True)

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work)
