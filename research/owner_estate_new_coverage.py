"""Identify genuinely new official quote windows, not merely unfinished prior requests.
Authenticate all available held-request history and protection coverage before collection.
"""
import argparse,hashlib,struct,os,gc
from bisect import bisect_right
from collections import defaultdict,Counter
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_estate_unfinished_windows as previous
from . import owner_estate_frozen_recovery as frozen
from . import owner_estate_residual_recovery as prior
from . import owner_held_remaining_source as collector
from . import owner_estate_composed_sides as composed
OUT=Path('estate-new-coverage-public')
def merge(spans):
    result=[]
    for lo,hi in sorted(spans):
        need(lo<=hi,'NEW_COVERAGE_INVALID_INTERVAL')
        if result and lo<=result[-1][1]+1:result[-1]=(result[-1][0],max(result[-1][1],hi))
        else:result.append((lo,hi))
    return result
def subtract(lo,hi,spans):
    result=[];cursor=lo
    for a,b in spans:
        if b<cursor:continue
        if a>hi:break
        if a>cursor:result.append((cursor,min(a-1,hi)))
        cursor=max(cursor,b+1)
        if cursor>hi:break
    if cursor<=hi:result.append((cursor,hi))
    return result
def plan_targets(groups,known,attempted):
    targets=[];decisions=[]
    for g in prior.dedup(groups):
        k=g['Symbol'],g['Sides'][0];lo,hi=g['From'],g['Through']
        proven=merge(known.get(k,[]));already=merge(proven+attempted.get(k,[]))
        unproved=subtract(lo,hi,proven);new=subtract(lo,hi,already)
        if g['Mode']=='CLOSED_PREFIX':
            # A latest-prefix response must extend to the valuation clock.
            # Only the unrequested suffix can directly add such a witness.
            eligible=[(a,b) for a,b in new if b==hi]
        else:eligible=new
        status='CANDIDATE_NEW_WINDOW' if eligible else 'PROVEN_COVERAGE_NO_NEW_REQUEST' if not unproved else 'NO_UNREQUESTED_USABLE_WINDOW'
        decisions.append(dict(Symbol=k[0],Side=k[1],Mode=g['Mode'],From=lo,Through=hi,
            UnprovedWindows=unproved,NewWindows=new,Eligible=eligible,Status=status))
        targets.extend(dict(g,From=a,Through=b) for a,b in eligible)
    return prior.dedup(targets),decisions
def append_coverage(rows,known,attempted):
    for row in rows:
        k=row['Symbol'],row['Side'];lo,hi=row['From'],row['Through']
        need(k[1] in ('BID','ASK') and lo<=hi,'NEW_COVERAGE_RECORD')
        attempted[k].append((lo,hi))
        if row['Mode']=='CLOSED_PREFIX':
            if row['Complete'] and row['AuthenticAbsence']:known[k].append((lo,hi))
        else:
            need(row['Mode']=='OPEN_INTERVAL','NEW_COVERAGE_MODE')
            known[k].extend(subtract(lo,hi,merge([tuple(x) for x in row['MissingWindows']])))
def history(work,prev,root,registry,groups):
    known=defaultdict(list);attempted=defaultdict(list)
    base=work/'base';old=read(base/'registry-part-0/collection-coverage.json')
    need(old['RunId']=='45973360072' and old['Orders']==0 and not old['CloudActivated'],'NEW_COVERAGE_BASE_HISTORY')
    append_coverage(old['Rows'],known,attempted)
    delta=read(base/'registry-part-0/remaining-source-summary.json')
    need(delta['OriginalCaptureRun']==45973360072 and delta['Orders']==0 and not delta['CloudActivated'],'NEW_COVERAGE_REMAINING_HISTORY')
    append_coverage(delta['Coverage'],known,attempted)
    for i in (1,2):
        v=read(base/f'registry-part-{i}/verified.json')
        need(v['Orders']==0 and not v['CloudActivated'],'NEW_COVERAGE_DELTA_HISTORY')
        append_coverage(v['Coverage'],known,attempted)
    append_coverage(read(prev/'coverage.json'),known,attempted)
    relevant=defaultdict(list)
    for g in prior.dedup(groups):relevant[g['Symbol'],g['Sides'][0]].append((g['From'],g['Through']))
    relevant={k:merge(v) for k,v in relevant.items()}
    for symbol,side in relevant:
        prefix=hashlib.sha256(symbol.encode()).hexdigest()+'-'+side.lower()+'-'
        for lane in ('full-session','eer1'):
            path=root/'verified-protection'/(prefix+lane+'.coverage')
            if not path.is_file():continue
            need(path.stat().st_size%16==0,'NEW_COVERAGE_TAPE_LENGTH')
            with path.open('rb') as f:
                while data:=f.read(16):
                    lo,hi=struct.unpack('<qq',data);need(0<lo<=hi,'NEW_COVERAGE_TAPE_INTERVAL')
                    known[symbol,side].append((lo,hi))
    from .owner_estate_compact_observer_resume import StreamJson
    class Bounded(StreamJson):
        def fill(self):
            chunk=self.stream.read(16384)
            if not chunk:self.eof=True
            else:self.buffer+=chunk
    starts={k:[a for a,b in v] for k,v in relevant.items()}
    prefixes=0
    with registry.open(encoding='utf-8') as f:
        j=Bounded(f);j.consume('{');need(j.value()=='Rows','NEW_COVERAGE_REGISTRY');j.consume(':')
        for x in j.array():
            k=x['Symbol'],x['Side']
            if k not in relevant:continue
            w=x['Witness']
            if w['Status']!='AUTHENTIC_LATEST_PREFIX':continue
            lo,hi=w['At'],w['SearchThrough'];need(lo<=hi,'NEW_COVERAGE_PREFIX')
            i=max(0,bisect_right(starts[k],lo)-1)
            for a,b in relevant[k][i:]:
                if a>hi:break
                if b>=lo:
                    known[k].append((max(a,lo),min(b,hi)));prefixes+=1
        j.consume('}');need(j.peek()=='','NEW_COVERAGE_REGISTRY_TRAILING')
    return {k:merge(v) for k,v in known.items()},{k:merge(v) for k,v in attempted.items()},prefixes
def check():
    previous.selftest()
    g=dict(Symbol='X',Sides=['BID'],Mode='OPEN_INTERVAL',Session=0,From=10,Through=30,Clocks=[30])
    k=('X','BID')
    a,b=plan_targets([g],{k:[(10,15),(21,25)]},{k:[(14,20)]})
    assert [(x['From'],x['Through']) for x in a]==[(26,30)]
    a,b=plan_targets([dict(g,Mode='CLOSED_PREFIX')],{k:[(26,30)]},{})
    assert not a and b[0]['NewWindows']==[(10,25)]
    a,b=plan_targets([dict(g,Mode='CLOSED_PREFIX')],{k:[(10,25)]},{})
    assert [(x['From'],x['Through']) for x in a]==[(26,30)]
def prepare(work):
    check();prev,after,funding,d,root,receipt,registry=previous.restore(work)
    groups=after['Groups']+funding['Groups']
    known,attempted,prefixes=history(work,prev,root,registry,groups)
    targets,decisions=plan_targets(groups,known,attempted)
    collector.PLAN.mkdir();parts=[targets[i:i+200] for i in range(0,len(targets),200)] or [[]]
    write(collector.PLAN/'plan.json',dict(Study=collector.STUDY,RunId=os.environ['GITHUB_RUN_ID'],
        RegistrationSha256=sha(collector.REGISTRY),PriorRegistrySha256=sha(registry),PriorRun=frozen.RUN,
        PriorCoverageSha256=sha(prev/'coverage.json'),Partitions=parts,Targets=len(targets),OriginalCaptureRun=45973360072,
        Orders=0,CloudActivated=False))
    write(collector.PLAN/'new-coverage-receipt.json',dict(Study='OWNER_ESTATE_NEW_OFFICIAL_COVERAGE_1',
        SourceSha256=receipt['SourceSha256'],RegistrySha256=sha(registry),DistinctHeldClocks=10334,ResolvedBefore=8666,
        Groups=len(decisions),MatchedPrefixIntersections=prefixes,Statuses=dict(Counter(x['Status'] for x in decisions)),
        NewTargets=len(targets),TargetDecisions=decisions,ZeroTargetsIsNotUnavailable=True,
        NewOfficialRequests=0,Orders=0,CloudActivated=False))
    with open(os.environ['GITHUB_OUTPUT'],'a') as f:
        f.write('partitions='+exact_json(list(range(len(parts))))+'\n')
        f.write('has_targets='+('true' if targets else 'false')+'\n')
    print('NEW_OFFICIAL_COVERAGE_TARGETS',len(targets),flush=True)
def settle(work):
    previous.OUT=OUT;previous.settle(work)
    summary=read(OUT/'summary.json')
    with open(os.environ['GITHUB_OUTPUT'],'a') as f:
        f.write('new_rows='+('true' if summary['AdditionalPrefixRows'] else 'false')+'\n')
def revalue(work,stress):
    work.mkdir(parents=True);settled=read(Path('new-coverage-settled/summary.json'))
    _,plan=collector.plan();records=[read(f) for f in sorted(Path('remaining-verified-all').glob('*/verified.json'))]
    need(len(records)==len(plan['Partitions']) and {r['Index'] for r in records}==set(range(len(records))) and
        all(r['RunId']==os.environ['GITHUB_RUN_ID'] and r['PlanSha256']==sha(collector.PLAN/'plan.json') and
            r['Orders']==0 and not r['CloudActivated'] for r in records),'NEW_COVERAGE_REVALUE_PARTITIONS')
    original_registry=frozen.registry
    def extended(folder,old,proof):
        registry=original_registry(folder,old,proof);dest=folder/'new-registry.json';count=0
        with registry.open('rb') as inp,dest.open('wb') as out:
            remaining=registry.stat().st_size-3
            while remaining:
                b=inp.read(min(1024*1024,remaining));need(bool(b),'NEW_COVERAGE_REGISTRY_STREAM');out.write(b);remaining-=len(b)
            need(inp.read()==b']}\n','NEW_COVERAGE_REGISTRY_ENVELOPE')
            for rec in records:
                for row in rec['Rows']:out.write(b',');out.write(exact_json(row).encode());count+=1
            out.write(b']}\n')
        need(count==settled['AdditionalPrefixRows'] and sha(dest)==settled['RegistrySha256'],'NEW_COVERAGE_REVALUE_REGISTRY_PARITY')
        return dest
    aid,digest=composed.PINS[stress];verified_download(aid,composed.RUN,digest,work/'control')
    baseline=read(work/'control/summary.json');frozen.registry=extended;frozen.OUT=OUT
    frozen.evaluate(work/'native',stress)
    now=read(OUT/'summary.json');oldrows={r['Id']:r for r in baseline['Results']};rows=[]
    for r in now['Results']:
        p=oldrows[r['Id']]
        need(all(r[k]==p[k] for k in ('EventChainHash','CashEur','OriginalReportSha256','CheckpointSha256','UnknownBefore')),'NEW_COVERAGE_BOOK_IDENTITY')
        a=read(work/'control'/(r['Id']+'-equity.json'));b=read(OUT/(r['Id']+'-equity.json'))
        prior_values={x['At']:x['EquityEur'] for x in a['Changes']};current={x['At']:x['EquityEur'] for x in b['Changes']}
        need(all(current.get(t)==v for t,v in prior_values.items()),'NEW_COVERAGE_PRIOR_VALUES_PARITY')
        rows.append(dict(Id=r['Id'],PreviousRecovered=len(prior_values),Recovered=len(current),AdditionalRecovered=len(current)-len(prior_values),UnknownAfter=r['UnknownAfter']))
    write(OUT/'additional-recovery.json',dict(Stress=stress,Books=len(rows),Results=rows,AdditionalRecovered=sum(r['AdditionalRecovered'] for r in rows),
        SourceBrokerRequestsInRevaluation=0,NewOfficialRequestsInCapture=settled['NewOfficialRequests'],RegistrySha256=settled['RegistrySha256'],
        OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False,ContinuousDrawdownCertified=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','settle','revalue']);a.add_argument('--work',type=Path);a.add_argument('--stress',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='prepare':prepare(v.work)
    elif v.stage=='settle':settle(v.work)
    elif v.stage=='revalue':revalue(v.work,v.stress)
