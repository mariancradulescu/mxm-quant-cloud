"""Resume only unfinished official capture windows; never repeat complete/absent coverage."""
import argparse,os,gc,subprocess
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_estate_frozen_recovery as frozen
from . import owner_estate_residual_recovery as prior
from . import owner_held_remaining_source as collector
from .owner_pav1_market_time import REPLAY
OUT=Path('estate-unfinished-windows-public')
def eligible_targets(coverage,groups):
    # Reuse completed coverage (including proven absence) to subtract already
    # queried windows. Only retry overlap with still unresolved native demand.
    pending=collector.pending_targets({'Rows':coverage})
    result=[]
    for p in pending:
        for g in groups:
            if p['Symbol']!=g['Symbol'] or p['Mode']!=g['Mode'] or p['Sides'][0] not in g.get('Sides',['BID','ASK']):continue
            if p['Mode']=='CLOSED_PREFIX':
                if p['Through']==g['Through'] and p['From']>=g['From']:result.append(p)
            else:
                lo=max(p['From'],g['From']);hi=min(p['Through'],g['Through'])
                if lo<=hi:result.append(dict(p,From=lo,Through=hi))
    return prior.dedup(result)
def selftest():
    row=dict(Group=0,Symbol='X',Side='BID',Mode='OPEN_INTERVAL',From=1,Through=10,Complete=False,AuthenticAbsence=False,MissingWindows=[[7,10]])
    group=dict(Symbol='X',Mode='OPEN_INTERVAL',From=3,Through=9,Sides=['BID'])
    a=eligible_targets([row],[group]);assert len(a)==1 and (a[0]['From'],a[0]['Through'])==(7,9)
    assert not eligible_targets([dict(row,Complete=True,MissingWindows=[])],[group])
def restore(work):
    work.mkdir(parents=True)
    verified_download(*frozen.REPORT,work/'previous');prev=work/'previous'
    proof=read(prev/'registry-receipt.json');after=read(prev/'native-after.json');funding=read(prev/'funding-after.json')
    need(after['DistinctSymbolClocks']==10334 and after['ResolvedBefore']==8666 and after['RegistrySha256']==proof['ExtendedSha256'] and
        funding['RegistrySha256']==proof['ExtendedSha256'] and funding['Supported']==2 and funding['Demands']==3,'UNFINISHED_PARENT_BINDING')
    (work/'base').mkdir();d,p,a,root,receipt,old=prior.restore(work/'base')
    registry=frozen.registry(work,old,proof)
    return prev,after,funding,d,root,receipt,registry
def prepare(work):
    prev,after,funding,d,root,receipt,registry=restore(work)
    targets=eligible_targets(read(prev/'coverage.json'),after['Groups']+funding['Groups'])
    collector.PLAN.mkdir();parts=[targets[i:i+200] for i in range(0,len(targets),200)] or [[]]
    write(collector.PLAN/'plan.json',dict(Study=collector.STUDY,RunId=os.environ['GITHUB_RUN_ID'],
        RegistrationSha256=sha(collector.REGISTRY),PriorRegistrySha256=sha(registry),PriorRun=frozen.RUN,
        PriorCoverageSha256=sha(prev/'coverage.json'),Partitions=parts,Targets=len(targets),OriginalCaptureRun=45973360072,
        Orders=0,CloudActivated=False))
    with open(os.environ['GITHUB_OUTPUT'],'a') as f:f.write('partitions='+exact_json(list(range(len(parts))))+'\n')
    print('UNFINISHED_OFFICIAL_TARGETS',len(targets),flush=True)
def settle(work):
    prev,after,funding,d,root,receipt,registry=restore(work);OUT.mkdir()
    _,plan=collector.plan();need(plan['PriorRun']==frozen.RUN and plan['PriorRegistrySha256']==sha(registry) and
        plan['PriorCoverageSha256']==sha(prev/'coverage.json'),'UNFINISHED_PLAN_BINDING')
    records=[read(f) for f in sorted(Path('remaining-verified-all').glob('*/verified.json'))]
    need(len(records)==len(plan['Partitions']) and {r['Index'] for r in records}==set(range(len(records))) and
        all(r['RunId']==os.environ['GITHUB_RUN_ID'] and r['PlanSha256']==sha(collector.PLAN/'plan.json') and
            r['Orders']==0 and not r['CloudActivated'] for r in records),'UNFINISHED_PARTITION_BINDING')
    merged=work/'completed-registry.json';count=0;requests=sum(r['PacketsReconciled'] for r in records)
    with registry.open('rb') as inp,merged.open('wb') as out:
        remaining=registry.stat().st_size-3
        while remaining:
            b=inp.read(min(1024*1024,remaining));need(bool(b),'UNFINISHED_REGISTRY_STREAM');out.write(b);remaining-=len(b)
        need(inp.read()==b']}\n','UNFINISHED_REGISTRY_ENVELOPE')
        for rec in records:
            for row in rec['Rows']:
                out.write(b',');out.write(exact_json(row).encode());count+=1
        out.write(b']}\n')
    write(OUT/'coverage.json',[c for r in records for c in r['Coverage']]);del records;gc.collect()
    env=dict(os.environ,MXM_ECONOMIC_COMPACT_REGISTRY='1',MXM_ECONOMIC_STREAM_REGISTRY='1',
        MXM_ECONOMIC_MAPPED_PROTECTION='1',MXM_ECONOMIC_COMPACT_CLOCK_INDEX='1')
    args=['dotnet',REPLAY]
    base=[str(root/'source.json'),str(root/'verified-protection')]
    subprocess.run(args+['--owner-held-residual-plan']+base+[str(d/'held-demands.json'),str(merged),str(OUT/'native-after.json')],env=env,check=True)
    subprocess.run(args+['--owner-estate-funding-plan']+base+[str(merged),str(d/'funding-demands.json'),str(OUT/'funding-after.json')],env=env,check=True)
    after2=read(OUT/'native-after.json');funding2=read(OUT/'funding-after.json')
    need(after2['RegistrySha256']==funding2['RegistrySha256']==sha(merged) and after2['DistinctSymbolClocks']==10334,'UNFINISHED_NATIVE_BINDING')
    from . import owner_pav1_risk_marginal as marginal
    from . import owner_risk_marginal_archive as recovered
    p=marginal.check();ctx=prior.ctx
    verified_download(ctx.ESTATE['Id'],ctx.ESTATE['Run'],ctx.ESTATE['Sha256'],work/'estate')
    reports=[str(work/'estate'/f'S{i}-result.json') for i in range(3)]
    for i in range(3):
        for tag,run,spec in [('normalized',p['ParentRun'],p['ParentArtifacts'][i]),('marginal',recovered.RUN,recovered.ARTIFACTS[i]),('funded',46316204317,ctx.FUNDED[i])]:
            folder=work/f'{tag}-{i}';verified_download(spec['Id'],run,spec['Sha256'],folder)
            v=read(folder/'result.json');need(v['ProtocolSha256']==sha(folder/'registered-plan.json') and v['SourceSha256']==ctx.SOURCE,'UNFINISHED_FUNDING_REPORT')
            reports.append(str(folder/'result.json'));del v
    write(work/'funding-reports.json',reports)
    subprocess.run(args+['--owner-estate-funding-restatement']+base+[str(merged),str(work/'funding-reports.json'),str(OUT/'funding-restatement.json')],env=env,check=True)
    finance=read(OUT/'funding-restatement.json')
    write(OUT/'summary.json',dict(Study='OWNER_ESTATE_UNFINISHED_WINDOWS_1',PreviousResolved=8666,Resolved=after2['ResolvedBefore'],
        AdditionalResolved=after2['ResolvedBefore']-8666,PreviousFundingSupported=2,FundingSupported=funding2['Supported'],
        FundingWindows=finance['Windows'],ConditionallyResolved=finance['ConditionallyResolved'],NewOfficialRequests=requests,
        AdditionalPrefixRows=count,RegistrySha256=sha(merged),OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','settle']);a.add_argument('--work',type=Path);v=a.parse_args();selftest()
    if v.stage=='prepare':prepare(v.work)
    elif v.stage=='settle':settle(v.work)
