"""Immutable delta overlay for authenticated supplemental history; exact real-source benchmark."""
import argparse,gc,hashlib,os,shutil,statistics
from collections import defaultdict
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .custody_new import derive_recipient
from . import owner_estate_staged_recovery as staged
from . import owner_estate_recovery as estate
from . import benchmark_recovered_transition_estate as benchmark
from .owner_earlier_lifecycle_digest_recovery import verified_download
REG=Path('research/authentic_estate_overlay_benchmark_1.json')
PUBLIC=Path('authentic-estate-overlay-public')
def check():
    p=read(REG)
    need(p['Study']=='OWNER_AUTHENTIC_ESTATE_OVERLAY_BENCHMARK_1' and p['Base']['Run']==46165016715
        and p['Benchmark']['Symbols']==['BTCUSD','EURUSD','US500','XAUUSD'] and p['Benchmark']['Repeats']==3
        and p['ExpectedNewSymbols']==['EUBobl-F','EUBund-F','QQQ.US','SPY.US','US2000']
        and p['Orders']==p['SourceBrokerRequests']==0 and not p['CloudActivated'] and not p['EconomicEligibilityChanged'],'AUTHENTIC_OVERLAY_REGISTRATION')
    return p
def restore(p,work,role):
    x=p[role];spec=dict(Id=x['Artifact'],RunId=x['Run'],Sha256=x['Sha256'])
    root=work/role;manifest=staged.restore_artifact(spec,root)
    verified_download(x['Public'],x['Run'],x['PublicSha256'],work/(role+'-public'))
    receipt=read(work/(role+'-public')/'source-receipt.json')
    need(manifest['SourceSha256']==receipt['SourceSha256']==x['SourceSha256']==sha(root/'source.json')
        and manifest['Complete'] and manifest['Orders']==0 and not manifest['CloudActivated'],'AUTHENTIC_OVERLAY_SOURCE_BINDING')
    return root,receipt
def make_overlay(work):
    p=check();work.mkdir(mode=0o700,parents=True);PUBLIC.mkdir()
    base,receipt=restore(p,work,'Base');root=base/'reconciled-estate'
    original=read(root/'manifest.json')
    need(sha(root/'manifest.json')==p['Base']['ManifestSha256']==receipt['Evidence']['ManifestSha256'] and
        read(work/'Base-public/recovered-estate-manifest.json')==original and len(original)==696 and
        len({x['Symbol'] for x in original})==106,'AUTHENTIC_OVERLAY_PARENT')
    by={(x['Symbol'],x['Timeframe']):x for x in original}
    need(len(by)==696,'AUTHENTIC_OVERLAY_PARENT_UNIQUENESS')
    # Benchmark uses original bytes, never an outcome-selected subset.
    sample=work/'benchmark-source';sample.mkdir()
    rows=[x for x in original if x['Symbol'] in p['Benchmark']['Symbols']]
    need({(x['Symbol'],x['Timeframe']) for x in rows}=={(s,t) for s in p['Benchmark']['Symbols'] for t in p['Benchmark']['Timeframes']},
        'AUTHENTIC_BENCHMARK_SAMPLE')
    for x in rows:
        f=root/x['File'];need(sha(f)==x['Sha256'],'AUTHENTIC_BENCHMARK_SHA');os.link(f,sample/x['File'])
    write(sample/'manifest.json',rows)
    groups=defaultdict(list)
    for role in ('Supplement','Bond'):
        folder,proof=restore(p,work,role)
        for f in sorted((folder/'estate').glob('*.json')):
            d=read(f);groups[d['Symbol'],d['Timeframe']].append((role,f,d['Origin'],len(d['Bars'])))
    need(len(groups)==9,'AUTHENTIC_OVERLAY_NEW_SERIES_SCOPE')
    delta=work/'overlay';delta.mkdir();changes=[]
    for k,parts in sorted(groups.items()):
        old=by.get(k)
        # The original affected series have zero quarantined opens. Do not
        # silently reintroduce old unresolved conflicts from a merged parent.
        if old:
            need(not any(old['Quarantine'].values()),'AUTHENTIC_OVERLAY_PARENT_QUARANTINE')
            f=root/old['File'];need(sha(f)==old['Sha256'],'AUTHENTIC_OVERLAY_PARENT_SERIES_SHA')
        def chunks():
            if old:yield read(root/old['File'])['Bars']
            for _,f,_,_ in parts:yield read(f)['Bars']
        merged,quality=estate.merge_series_parts(chunks())
        name=hashlib.sha256(('/'.join(k)+'/AUTHENTIC_OVERLAY_1').encode()).hexdigest()+'.json'
        f=delta/name;write(f,dict(Symbol=k[0],Timeframe=k[1],Bars=merged))
        new=dict(Symbol=k[0],Timeframe=k[1],File=name,Sha256=sha(f),Rows=len(merged),Quarantine=quality,
            SourceFiles=(old['SourceFiles'] if old else 0)+len(parts))
        by[k]=new
        changes.append(dict(Symbol=k[0],Timeframe=k[1],Prior=old,New=new,
            Supplemental=[dict(Role=role,File=f.name,Sha256=sha(f),Origin=origin,Rows=count) for role,f,origin,count in parts],
            DeltaRows=len(merged)-(old['Rows'] if old else 0)))
        del merged;gc.collect()
    result=[by[k] for k in sorted(by)]
    names={x['Symbol'] for x in result};prior={x['Symbol'] for x in original}
    need(len(result)==701 and sorted(names-prior)==p['ExpectedNewSymbols'],'AUTHENTIC_OVERLAY_UNION')
    write(delta/'source.json',result);digest=sha(delta/'source.json')
    report=dict(Study=p['Study'],Parent=p['Base'],Supplement=p['Supplement'],Bond=p['Bond'],
        OverlayManifestSha256=digest,Markets=len(names),Series=len(result),Bars=sum(x['Rows'] for x in result),
        PriorBars=sum(x['Rows'] for x in original),ChangedSeries=changes,UnchangedParentSeries=len(original)-sum(x['Prior'] is not None for x in changes),
        NewSymbols=sorted(names-prior),EconomicMarkets=len(receipt['Evidence']['EconomicMarkets']),EconomicEligibilityChanged=False,
        OriginalSourceBytesPreserved=True,SourceBrokerRequests=0,Orders=0,CloudActivated=False)
    write(PUBLIC/'overlay-receipt.json',report);write(delta/'overlay-receipt.json',report)
    write(PUBLIC/'reconciled-overlay-manifest.json',result)
    pub,_=derive_recipient(os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode())
    seal_files([(delta/'source.json','source.json'),(delta/'overlay-receipt.json','overlay-receipt.json')]+
        [(delta/x['New']['File'],'reconciled-estate/'+x['New']['File']) for x in changes],
        'authentic-estate-overlay-sealed',pub,os.environ['GITHUB_RUN_ID'],p['Study'],digest)
def measure(work,baseline,candidate):
    p=check();root=work/'benchmark-source';manifest=read(root/'manifest.json');runs={'Baseline':[],'Candidate':[]}
    for i in range(p['Benchmark']['Repeats']):
        order=[('Baseline',baseline),('Candidate',candidate)]
        if i%2:order.reverse()
        for name,dll in order:runs[name].append(benchmark.run(dll,root,work/f'{name}-{i}.json'))
    hashes={x['Sha256'] for v in runs.values() for x in v};need(len(hashes)==1,'AUTHENTIC_BENCHMARK_EXACT_PARITY')
    result=read(work/'Baseline-0.json');need(result['Series']==28 and result['Labels']>0,'AUTHENTIC_BENCHMARK_NATIVE_SCOPE')
    summary={k:dict(MedianSeconds=statistics.median(x['Seconds'] for x in v),MedianPeakRssKiB=statistics.median(x['PeakRssKiB'] for x in v)) for k,v in runs.items()}
    write(PUBLIC/'authentic-benchmark.json',dict(Study=p['Study'],Synthetic=False,ParentManifestSha256=p['Base']['ManifestSha256'],
        SampleManifestSha256=sha(root/'manifest.json'),Symbols=p['Benchmark']['Symbols'],Bars=sum(x['Rows'] for x in manifest),
        Series=result['Series'],Labels=result['Labels'],OutputSha256=hashes.pop(),ExactOutputParity=True,
        Runs=runs,Summary=summary,BaselineRevision=p['Benchmark']['BaselineRevision'],CandidateRevision=os.environ['GITHUB_SHA'],
        Scope='AUTHENTIC_28_SERIES_PAIRED_RESOURCE_BENCHMARK_NOT_FULL_PORTFOLIO_SPEED',Orders=0,CloudActivated=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','overlay','benchmark']);a.add_argument('--work',type=Path)
    a.add_argument('--baseline',type=Path);a.add_argument('--candidate',type=Path);args=a.parse_args();check()
    if args.stage=='overlay':make_overlay(args.work)
    elif args.stage=='benchmark':measure(args.work,args.baseline,args.candidate)
