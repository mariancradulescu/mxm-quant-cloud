"""Target only uncovered official intervals; preserve frozen policies and recovered marks."""
import argparse, os, gc, struct, hashlib, subprocess
from collections import defaultdict
from pathlib import Path
from decimal import Decimal
from .decode import need
from .merge_eur_scenarios import read, exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_range_frozen_equity_funding as parent
from . import owner_estate_frozen_recovery as frozen
from . import owner_estate_residual_recovery as residual
from . import owner_held_remaining_source as collector
from .owner_estate_compact_observer_resume import StreamJson
from .owner_pav1_market_time import REPLAY
REG=Path('research/range_hk50_targeted_recovery_1.json')
OUT=Path('range-hk50-targeted-recovery-public')
PIN=(15535044076,46736302583,'aaafba04ed3af1aed2aa30d074d0da2ae911ff90fc2dc7490530113d9102625d')
STUDY='OWNER_RANGE_HK50_TARGETED_RECOVERY_1'
def check():
    p=read(REG);parent.check()
    need(p['Study']==STUDY and p['ParentArtifact']==PIN[0] and p['ParentRun']==PIN[1] and p['ParentSha256']==PIN[2] and
        p['PreviousRecovered']==337 and p['PreviousUnknown']==258 and p['RangeGroups']==81 and
        p['FundingSymbol']=='HK50' and p['Orders']==p['OriginalPoliciesReplayed']==0 and not p['CloudActivated'],'TARGETED_RECOVERY_REGISTRATION')
    return p
def subtract(lo,hi,spans):
    out=[];cursor=lo
    for a,b in sorted(spans):
        if b<cursor:continue
        if a>hi:break
        if a>cursor:out.append((cursor,min(hi,a-1)))
        cursor=max(cursor,b+1)
        if cursor>hi:break
    if cursor<=hi:out.append((cursor,hi))
    return out
def targets(groups,known):
    result=[]
    for g in groups:
        for side in g.get('Sides',['BID','ASK']):
            need(side in ('BID','ASK'),'TARGETED_SIDE')
            missing=subtract(g['From'],g['Through'],known[g['Symbol'],side])
            if g['Mode']=='CLOSED_PREFIX':
                # Only a missing tail needs a new newest-prefix request.
                missing=[(lo,hi) for lo,hi in missing if hi==g['Through']]
            else:need(g['Mode']=='OPEN_INTERVAL','TARGETED_MODE')
            for lo,hi in missing:
                result.append(dict(g,Sides=[side],From=lo,Through=hi))
    return residual.dedup(result)
def selftest():
    assert subtract(1,10,[(3,4),(5,7),(9,20)])==[(1,2),(8,8)]
    g=dict(Symbol='X',Mode='OPEN_INTERVAL',Session=1,From=1,Through=10,Clocks=[10])
    k=defaultdict(list,{('X','BID'):[(1,10)],('X','ASK'):[(1,5)]})
    assert [(x['Sides'],x['From'],x['Through']) for x in targets([g],k)]==[(['ASK'],6,10)]
    assert not targets([dict(g,Mode='CLOSED_PREFIX',Sides=['BID'])],k)
def original(work):
    root,registry=parent.restore(work);verified_download(*PIN,work/'previous-recovery')
    prior=work/'previous-recovery';s=read(prior/'summary.json');d=read(prior/'range-unresolved-demand.json')
    need(s['RegistrySha256']==sha(registry)==parent.EXTENDED and s['RecoveredEquityPoints']==337 and s['UnknownAfter']==258 and
        len(d['Groups'])==81 and d['DistinctSymbolClocks']-d['ResolvedBefore']==117 and s['Orders']==0,'TARGETED_PARENT_BINDING')
    run,aid,digest=parent.PINS['resource-S2.zip']
    report,r=parent.download_report(work/'hk50-report',aid,run,digest,'MONETARY_RESOURCE_FRONTIER_1',2)
    windows=[w for b in r['CommonBooks'] for w in b['Details']['OutstandingFunding']]
    need(len(windows)==1 and windows[0]['Symbol']=='HK50','TARGETED_HK50_BINDING')
    return root,registry,prior,d['Groups'],report,windows[0]
def env():
    return dict(os.environ,MXM_ECONOMIC_COMPOSE_HELD_SIDES='1',MXM_ECONOMIC_COVERED_SIDE_MARKS='1',
        MXM_ECONOMIC_ALTERNATE_HELD_FX='1',MXM_ECONOMIC_COMPACT_REGISTRY='1',MXM_ECONOMIC_STREAM_REGISTRY='1',
        MXM_ECONOMIC_MAPPED_PROTECTION='1',MXM_ECONOMIC_COMPACT_CLOCK_INDEX='1')
def known_spans(root,registry,coverage,groups):
    bounds=defaultdict(list)
    for g in groups:
        for side in g.get('Sides',['BID','ASK']):bounds[g['Symbol'],side].append((g['From'],g['Through']))
    known=defaultdict(list)
    def add(n,s,a,b):
        for lo,hi in bounds.get((n,s),[]):
            if a<=hi and b>=lo:known[n,s].append((max(a,lo),min(b,hi)))
    for n,s in bounds:
        prefix=hashlib.sha256(n.encode()).hexdigest()+'-'+s.lower()+'-'
        for lane in ('full-session','eer1'):
            path=root/'verified-protection'/(prefix+lane+'.coverage')
            if path.exists():
                raw=path.read_bytes();need(len(raw)%16==0,'TARGETED_TAPE_SPAN')
                for a,b in struct.iter_unpack('<qq',raw):add(n,s,a,b)
    for c in coverage:
        if c['Mode']=='CLOSED_PREFIX':
            if c['Complete'] and c['AuthenticAbsence']:add(c['Symbol'],c['Side'],c['From'],c['Through'])
            continue
        cursor=c['From']
        for lo,hi in sorted(c['MissingWindows']):
            add(c['Symbol'],c['Side'],cursor,lo-1);cursor=max(cursor,hi+1)
        add(c['Symbol'],c['Side'],cursor,c['Through'])
    # Authenticated latest-prefix coverage, bounded to current target windows.
    class Bounded(StreamJson):
        def fill(self):
            chunk=self.stream.read(16384)
            if not chunk:self.eof=True
            else:self.buffer+=chunk
    with registry.open(encoding='utf-8') as f:
        j=Bounded(f);j.consume('{');need(j.value()=='Rows','TARGETED_REGISTRY_ENVELOPE');j.consume(':')
        for x in j.array():
            if (x['Symbol'],x['Side']) in bounds:
                w=x['Witness'];add(x['Symbol'],x['Side'],w['At'],w['SearchThrough'])
        j.consume('}');need(j.peek()=='','TARGETED_REGISTRY_TAIL')
    return known
def prepare(work):
    check();root,registry,prior,groups,report,w=original(work)
    demands=[]
    for x in w['ChargeEvidence']:
        if not x['HasRolloverBid']:demands.append(dict(Symbol='HK50',At=x['At'],Kind='ROLLOVER_BID',QuoteAsset=w['QuoteAsset'],Books=['RESOURCE_FRONTIER_DISTRIBUTION']))
        if not x['HasRolloverConversion']:demands.append(dict(Symbol='HK50',At=x['At'],Kind='ROLLOVER_CONVERSION',QuoteAsset=w['QuoteAsset'],Books=['RESOURCE_FRONTIER_DISTRIBUTION']))
    dp=work/'funding-demands.json';fp=work/'funding-plan.json';write(dp,demands)
    subprocess.run(['dotnet',REPLAY,'--owner-estate-funding-plan',str(root/'source.json'),str(root/'verified-protection'),str(registry),str(dp),str(fp)],env=env(),check=True)
    f=read(fp);need(f['RegistrySha256']==parent.EXTENDED and f['Demands']==len(demands),'TARGETED_FUNDING_PLAN')
    allgroups=groups+f['Groups'];known=known_spans(root,registry,read(work/'prior/coverage.json'),allgroups)
    requests=targets(allgroups,known);need(len(requests)<=500,'TARGETED_REQUEST_SCOPE')
    collector.PLAN.mkdir();parts=[requests[i:i+100] for i in range(0,len(requests),100)] or [[]]
    write(collector.PLAN/'plan.json',dict(Study=collector.STUDY,RunId=os.environ['GITHUB_RUN_ID'],RegistrationSha256=sha(collector.REGISTRY),
        PriorRegistrySha256=sha(registry),ParentArtifact=PIN[0],ParentDemandSha256=read(prior/'range-unresolved-demand.json')['DemandSha256'],
        Partitions=parts,Targets=len(requests),OriginalCaptureRun=45973360072,Orders=0,CloudActivated=False))
    write(collector.PLAN/'targeted-receipt.json',dict(Study=STUDY,OriginalRangeGroups=len(groups),FundingGroups=len(f['Groups']),
        SideWindowsBefore=sum(len(g.get('Sides',['BID','ASK'])) for g in allgroups),UncoveredSideWindows=len(requests),
        FundingDemands=demands,OriginalRegistrySha256=sha(registry),ParentArtifact=PIN[0],Orders=0,CloudActivated=False))
    with open(os.environ['GITHUB_OUTPUT'],'a') as out:out.write('partitions='+exact_json(list(range(len(parts))))+'\n')
    print('TARGETED_UNCOVERED_SIDE_WINDOWS',len(requests),flush=True)
def settle(work):
    check();root,registry,prior,groups,report,w=original(work);OUT.mkdir()
    _,plan=collector.plan();need(plan['ParentArtifact']==PIN[0] and plan['PriorRegistrySha256']==sha(registry) and
        plan['ParentDemandSha256']==read(prior/'range-unresolved-demand.json')['DemandSha256'],'TARGETED_SETTLE_PLAN')
    records=[read(p) for p in sorted(Path('remaining-verified-all').glob('*/verified.json'))]
    need(len(records)==len(plan['Partitions']) and {r['Index'] for r in records}==set(range(len(records))) and
        all(r['RunId']==os.environ['GITHUB_RUN_ID'] and r['PlanSha256']==sha(collector.PLAN/'plan.json') and
            r['Orders']==0 and not r['CloudActivated'] for r in records),'TARGETED_VERIFIED_PACKETS')
    merged=work/'targeted-registry.json';count=0
    with registry.open('rb') as inp,merged.open('wb') as out:
        remaining=registry.stat().st_size-3
        while remaining:
            b=inp.read(min(1024*1024,remaining));need(bool(b),'TARGETED_REGISTRY_STREAM');out.write(b);remaining-=len(b)
        need(inp.read()==b']}\n','TARGETED_REGISTRY_END')
        for rec in records:
            for row in rec['Rows']:out.write(b',');out.write(exact_json(row).encode());count+=1
        out.write(b']}\n')
    requests=sum(r['PacketsReconciled'] for r in records)
    coverage=[c for r in records for c in r['Coverage']]
    write(OUT/'collection-coverage.json',coverage);del records;gc.collect()
    h=sha(merged);key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode();results=[]
    for s,(aid,digest) in enumerate(parent.RANGE_PUBLIC):
        folder=work/f'range-{s}';rp,raw=parent.download_report(folder,aid,parent.RANGE_RUN,digest,'MONETARY_RANGE_SOURCE_GEOMETRY_1',s)
        pa,ph=parent.RANGE_PROTECTED[s];cipher=work/f'range-cipher-{s}';verified_download(pa,parent.RANGE_RUN,ph,cipher)
        for path,checkpoint in parent.terminal_paths(cipher,read(cipher/'checkpoint-receipt.json'),key,parent.SOURCE,raw['ProtocolSha256'],work/f'range-books-{s}'):
            name=f'S{s}-{path.stem}-equity.json';out=OUT/name
            subprocess.run(['dotnet',REPLAY,'--owner-frozen-held-equity',str(root/'source.json'),str(root/'verified-protection'),str(merged),str(path),str(rp),path.stem,str(out)],env=env(),check=True)
            v=read(out);old=read(prior/name);a={x['At']:x['EquityEur'] for x in old['Changes']};b={x['At']:x['EquityEur'] for x in v['Changes']}
            need(all(v[k]==old[k] for k in ('OriginalReportSha256','CheckpointSha256','EventChainHash','CashEur','UnknownBefore')) and
                v['CheckpointSha256']==checkpoint and v['RegistrySha256']==h and all(b.get(t)==value for t,value in a.items()) and
                v['OriginalPoliciesReplayed']==v['Orders']==0,'TARGETED_ORIGINAL_EQUITY_PARITY')
            results.append(dict(Id=path.stem,Scenario=s,PreviouslyRecovered=len(a),AdditionalRecovered=len(b)-len(a),Remaining=v['UnknownAfter']))
            path.unlink();gc.collect()
    need(len(results)==9,'TARGETED_NINE_BOOKS')
    rp=work/'funding-reports.json';write(rp,[str(report)])
    subprocess.run(['dotnet',REPLAY,'--owner-estate-funding-restatement',str(root/'source.json'),str(root/'verified-protection'),str(merged),str(rp),str(OUT/'funding-restatement.json')],env=env(),check=True)
    f=read(OUT/'funding-restatement.json');need(f['Windows']==1 and f['RegistrySha256']==h and f['Orders']==0,'TARGETED_FUNDING_RESULT')
    write(OUT/'summary.json',dict(Study=STUDY,RegistrySha256=h,OfficialRequests=requests,NewVerifiedPrefixes=count,
        IncompleteSideWindows=sum(not c['Complete'] for c in coverage),Results=results,AdditionalEquityRecovered=sum(x['AdditionalRecovered'] for x in results),
        RemainingEquity=sum(x['Remaining'] for x in results),HK50ConditionallyResolved=f['ConditionallyResolved'],
        OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False,IndependentConfirmation=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','settle']);a.add_argument('--work',type=Path);v=a.parse_args();check();selftest()
    if v.stage=='prepare':prepare(v.work)
    elif v.stage=='settle':settle(v.work)
