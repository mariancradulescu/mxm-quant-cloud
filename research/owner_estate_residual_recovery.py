"""Collect deduplicated residual official ticks, verify packets, restate frozen books."""
import argparse,os,subprocess,shutil,gc
from pathlib import Path
from collections import defaultdict
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_held_remaining_source as collector
from . import owner_held_equity_recovery as held
from . import owner_estate_staged_recovery as staged
from . import owner_estate_monetary_competition as estate
from . import owner_multifamily_archived_context as ctx
from .owner_pav1_market_time import REPLAY
OUT=Path('estate-residual-recovery-public')
PIN=dict(Id=15334881170,Run=46321900235,Sha256='2455562208ac5826f29ec998703025290d665c7b1c6fbc1fe73deb6a2f000b06')
BOOKS=[(15284026157,46191491520,'fa9626562c999867eff6b73ee015493a34ed405967ca3dbdf9ecbce46363160b'),
       (15283247872,46191491520,'65b7616c2d91b4e4572c498bf555482edde311928789f1a7d1f57343e4171796'),
       (15278320012,46178741976,'8b6254b813cce0aff425d02e283b68bc1c2f0ddf956ae0d785ec43f4171023a0')]
def dedup(groups):
    by=defaultdict(list);closed={}
    for g in groups:
        need(g['From']<=g['Through'] and g['Mode'] in ('OPEN_INTERVAL','CLOSED_PREFIX'),'ESTATE_RESIDUAL_WINDOW')
        for side in g.get('Sides',['BID','ASK']):
            need(side in ('BID','ASK'),'ESTATE_RESIDUAL_SIDE')
            row=dict(g,Sides=[side])
            if g['Mode']=='CLOSED_PREFIX':
                k=g['Symbol'],side,g['Through']
                if k not in closed or row['From']<closed[k]['From']:closed[k]=row
            else:by[g['Symbol'],side].append(row)
    result=list(closed.values())
    for key,rows in sorted(by.items()):
        merged=[]
        for row in sorted(rows,key=lambda x:(x['From'],x['Through'])):
            if merged and row['From']<=merged[-1]['Through']+1:
                last=merged[-1];last['Through']=max(last['Through'],row['Through'])
                last['Clocks']=sorted(set(last.get('Clocks',[]))|set(row.get('Clocks',[])))
            else:merged.append(dict(row))
        result.extend(merged)
    return sorted(result,key=lambda x:(x['Symbol'],x['Sides'][0],x['Mode'],x['From'],x['Through']))
def selftest():
    g=dict(Symbol='S',Mode='OPEN_INTERVAL',Session=0,From=10,Through=20,Clocks=[20])
    a=dedup([g,dict(g,From=15,Through=30,Clocks=[30])])
    assert len(a)==2 and all(x['From']==10 and x['Through']==30 for x in a)
    b=dedup([dict(g,Mode='CLOSED_PREFIX'),dict(g,Mode='CLOSED_PREFIX',Through=21)])
    assert len(b)==4
def restore(work):
    verified_download(PIN['Id'],PIN['Run'],PIN['Sha256'],work/'demand')
    d=work/'demand';p=read(d/'summary.json');a=read(d/'native-residual-assessment.json')
    need(p['SourceSha256']==ctx.SOURCE and p['Books']==42 and p['DistinctHeldSymbolClocks']==10334 and
         p['NativeResolvedBefore']==7810 and p['NativeUnresolvedGroups']==1167 and p['DistinctFundingWitnesses']==3 and
         a['SourceSha256']==ctx.SOURCE and a['DemandSha256']==sha(d/'held-demands.json') and len(a['Groups'])==1167 and
         p['RegistrySha256']==a['RegistrySha256'] and p['Orders']==a['Orders']==0,'ESTATE_RESIDUAL_PARENT')
    root,receipt=staged.restore_source(work/'source')
    need(receipt['SourceSha256']==ctx.SOURCE,'ESTATE_RESIDUAL_SOURCE')
    registry=estate.risk.restore_registry(work,estate.check())
    need(sha(registry)==p['RegistrySha256'],'ESTATE_RESIDUAL_REGISTRY')
    return d,p,a,root,receipt,registry
def prepare(work):
    work.mkdir(parents=True);d,p,a,root,receipt,registry=restore(work)
    # The native assessment already excludes usable quote pairs. Further
    # subtract positive prefixes from the authentic registry, side by side.
    funding=work/'funding-plan.json'
    env=dict(os.environ,MXM_ECONOMIC_COMPACT_REGISTRY='1',MXM_ECONOMIC_STREAM_REGISTRY='1')
    subprocess.run(['dotnet',REPLAY,'--owner-estate-funding-plan',str(root/'source.json'),str(root/'verified-protection'),
        str(registry),str(d/'funding-demands.json'),str(funding)],env=env,check=True)
    finance=read(funding);need(finance['Demands']==3 and finance['RegistrySha256']==sha(registry),'ESTATE_FUNDING_PLAN')
    groups=a['Groups']+finance['Groups']
    coverage={'Rows':[dict(Group=str(i),Symbol=g['Symbol'],Side=side,Mode=g['Mode'],From=g['From'],Through=g['Through'],
        Complete=False,AuthenticAbsence=False,MissingWindows=[[g['From'],g['Through']]])
        for i,g in enumerate(groups) for side in g.get('Sides',('BID','ASK'))]}
    from .owner_estate_compact_observer_resume import StreamJson
    relevant={g['Symbol'] for g in groups}
    class BoundedStreamJson(StreamJson):
        def fill(self):
            chunk=self.stream.read(16384)
            if not chunk:self.eof=True
            else:self.buffer+=chunk
    with registry.open(encoding='utf-8') as f:
        j=BoundedStreamJson(f);j.consume('{');need(j.value()=='Rows','ESTATE_REGISTRY_ROWS');j.consume(':')
        prefixes=[x for x in j.array() if x['Symbol'] in relevant];j.consume('}');need(j.peek()=='','ESTATE_REGISTRY_TAIL')
    targets=dedup(collector.pending_targets(coverage,prefixes));del prefixes;gc.collect()
    collector.PLAN.mkdir();parts=[targets[i:i+200] for i in range(0,len(targets),200)] or [[]]
    write(collector.PLAN/'plan.json',dict(Study=collector.STUDY,RunId=os.environ['GITHUB_RUN_ID'],
        RegistrationSha256=sha(collector.REGISTRY),PriorRegistrySha256=sha(registry),Prior=PIN,
        Partitions=parts,Targets=len(targets),OriginalCaptureRun=45973360072,Orders=0,CloudActivated=False))
    write(collector.PLAN/'funding-demands.json',read(d/'funding-demands.json'))
    write(collector.PLAN/'funding-plan.json',finance)
    with open(os.environ['GITHUB_OUTPUT'],'a') as f:f.write('partitions='+exact_json(list(range(len(parts))))+'\n')
    print('ESTATE_RESIDUAL_SIDE_WINDOWS',len(targets),'PARTITIONS',len(parts),flush=True)
def settle(work):
    work.mkdir(parents=True);OUT.mkdir();d,p,a,root,receipt,registry=restore(work)
    _,plan=collector.plan();need(plan['Prior']==PIN and plan['PriorRegistrySha256']==sha(registry),'ESTATE_RESIDUAL_PLAN')
    records=[read(f) for f in sorted(Path('remaining-verified-all').glob('*/verified.json'))]
    need({x['Index'] for x in records}==set(range(len(plan['Partitions']))) and len(records)==len(plan['Partitions']) and
        all(x['PlanSha256']==sha(collector.PLAN/'plan.json') and x['RunId']==os.environ['GITHUB_RUN_ID'] and
            x['Orders']==0 and not x['CloudActivated'] for x in records),'ESTATE_RESIDUAL_PACKETS')
    # Extend the canonical stream envelope without reserializing 3M old rows.
    merged=work/'extended-registry.json';count=0
    with registry.open('rb') as inp,merged.open('wb') as out:
        remaining=registry.stat().st_size-3
        while remaining:
            b=inp.read(min(1024*1024,remaining));need(bool(b),'ESTATE_REGISTRY_STREAM');out.write(b);remaining-=len(b)
        need(inp.read()==b']}\n','ESTATE_REGISTRY_ENVELOPE')
        for row in (row for rec in records for row in rec['Rows']):
            out.write(b',');out.write(exact_json(row).encode());count+=1
        out.write(b']}\n')
    requests=sum(x['PacketsReconciled'] for x in records)
    coverage=[g for x in records for g in x['Coverage']]
    write(OUT/'coverage.json',coverage);write(OUT/'registry-receipt.json',dict(OriginalSha256=sha(registry),
        ExtendedSha256=sha(merged),AdditionalPrefixRows=count,SourceBrokerRequests=requests,Orders=0,CloudActivated=False))
    del records;gc.collect()
    env=dict(os.environ,MXM_ECONOMIC_COMPACT_REGISTRY='1',MXM_ECONOMIC_STREAM_REGISTRY='1')
    subprocess.run(['dotnet',REPLAY,'--owner-held-residual-plan',str(root/'source.json'),str(root/'verified-protection'),
        str(d/'held-demands.json'),str(merged),str(OUT/'native-after.json')],env=env,check=True)
    after=read(OUT/'native-after.json')
    need(after['DistinctSymbolClocks']==10334 and after['RegistrySha256']==sha(merged),'ESTATE_RESIDUAL_REASSESS')
    write(OUT/'summary.json',dict(Study='OWNER_ESTATE_RESIDUAL_RECOVERY_1',SourceSha256=ctx.SOURCE,Before=7810,
        After=after['ResolvedBefore'],AdditionalResolved=after['ResolvedBefore']-7810,RemainingGroups=len(after['Groups']),
        Requests=requests,AdditionalPrefixRows=count,IncompleteSides=sum(not g['Complete'] for g in coverage),
        FundingDemands=read(d/'funding-demands.json'),FundingReconciled=False,OriginalPoliciesReplayed=0,
        EquityRestatementPending=True,Orders=0,CloudActivated=False))
    subprocess.run(['dotnet',REPLAY,'--owner-estate-funding-plan',str(root/'source.json'),str(root/'verified-protection'),
        str(merged),str(d/'funding-demands.json'),str(OUT/'funding-after.json')],env=env,check=True)
    # Frozen original common books: authenticated final checkpoints only.
    verified_download(ctx.ESTATE['Id'],ctx.ESTATE['Run'],ctx.ESTATE['Sha256'],work/'original')
    from . import owner_pav1_risk_marginal as marginal
    from . import owner_risk_marginal_archive as recovered
    mp=marginal.check();reports=[str(work/'original'/f'S{i}-result.json') for i in range(3)]
    for i in range(3):
        for tag,run,spec in [('normalized',mp['ParentRun'],mp['ParentArtifacts'][i]),('marginal',recovered.RUN,recovered.ARTIFACTS[i]),('funded',46316204317,ctx.FUNDED[i])]:
            folder=work/f'{tag}-{i}';verified_download(spec['Id'],run,spec['Sha256'],folder)
            original=read(folder/'result.json');need(original['ProtocolSha256']==sha(folder/'registered-plan.json') and
                original['SourceSha256']==ctx.SOURCE,'ESTATE_FUNDING_ARCHIVE_BINDING')
            reports.append(str(folder/'result.json'));del original
    write(work/'funding-reports.json',reports)
    subprocess.run(['dotnet',REPLAY,'--owner-estate-funding-restatement',str(root/'source.json'),str(root/'verified-protection'),
        str(merged),str(work/'funding-reports.json'),str(OUT/'funding-restatement.json')],env=env,check=True)
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode();results=[]
    for i,spec in enumerate(BOOKS):
        report=work/'original'/f'S{i}-result.json';raw=read(report)
        need(raw['SourceSha256']==ctx.SOURCE and raw['ProtocolSha256']==receipt['ProtocolSha256'],'ESTATE_FROZEN_SOURCE')
        wanted={(f'S{i}',b['Id']) for b in raw['CommonBooks'] if not b['Id'].startswith('CASH')}
        del raw;gc.collect()
        cipher=work/f'books-cipher-{i}';dest=work/f'books-{i}'
        for path in held.restore_final_books(spec,cipher,dest,key,ctx.SOURCE,wanted,receipt['ProtocolSha256']):
            output=OUT/f'S{i}-{path.stem}-equity.json'
            subprocess.run(['dotnet',REPLAY,'--owner-frozen-held-equity',str(root/'source.json'),str(root/'verified-protection'),
                str(merged),str(path),str(report),path.stem,str(output)],env=env,check=True)
            v=read(output);need(v['Orders']==0 and v['OriginalPoliciesReplayed']==0,'ESTATE_FROZEN_RESULT')
            results.append({k:x for k,x in v.items() if k!='Changes'});path.unlink()
        shutil.rmtree(cipher);shutil.rmtree(dest)
    write(OUT/'frozen-equity-summary.json',dict(Books=len(results),Results=results,
        Recovered=sum(x['RecoveredEquityPoints'] for x in results),UnknownAfter=sum(x['UnknownAfter'] for x in results),
        FundingReconciled=False,OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','settle']);a.add_argument('--work',type=Path);v=a.parse_args();selftest()
    if v.stage=='prepare':prepare(v.work)
    elif v.stage=='settle':settle(v.work)
