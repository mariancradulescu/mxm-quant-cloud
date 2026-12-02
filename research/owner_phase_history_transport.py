"""Re-use frozen exposed development information: phase diagnostics and non-overlapping historical transfer."""
import argparse,hashlib,json,statistics,subprocess,os
from pathlib import Path
from collections import defaultdict,Counter
from decimal import Decimal as D
from zipfile import ZipFile
from .decode import need
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_durable_trajectory_calibration import PINS,SOURCE
DAY=86400000
EARLIER=(45902423354,15157818327,'8916d4536d565133a0c0a42c61ac3cb54785083db5e35fcddd567367384ea28d')
METRICS=('MeanAbsoluteNetProxyError','MeanSquaredNetProxyError','PositiveBrier')
def get(z,n):return json.loads(z.read(n),parse_float=D)
def daily(rows):
    a=defaultdict(list)
    for t,y in rows:a[t//DAY].append(y)
    return [statistics.mean(v) for v in a.values()]
def phase(path,s):
    need(sha(path)==PINS[path.name][2],'PHASE_ARCHIVE')
    with ZipFile(path) as z:
        d=get(z,'information.json')
        need(d['SourceSha256']==SOURCE and d['ProtocolSha256']==hashlib.sha256(z.read('registered-plan.json')).hexdigest() and
            d['Stress']==D(s)/2 and d['FirstSampledWitnessOnly'] and not d['PortfolioEvaluated'] and d['Orders']==0,'PHASE_SCOPE')
    groups=defaultdict(dict);keys=('Phase','Minute','Horizon','Side','Mask','Day','Symbol','Family')
    for x in d['Daily']:
        k=tuple(x[n] for n in keys);need(x['Model'] not in groups[k],'PHASE_DUPLICATE');groups[k][x['Model']]=x['Metrics']
    need(all(set(v)=={'EMPIRICAL','CONDITIONAL'} and v['EMPIRICAL']['Count']==v['CONDITIONAL']['Count'] for v in groups.values()),'PHASE_PAIRED')
    need(sum(v['EMPIRICAL']['Count'] for v in groups.values())==d['PairedModelEvaluations'],'PHASE_COUNT')
    day=defaultdict(lambda:[0,D(0),D(0),D(0)]);counts=Counter()
    for (period,m,h,side,mask,date,symbol,family),v in groups.items():
        a=v['EMPIRICAL'];b=v['CONDITIONAL'];n=a['Count'];counts[period,m]+=n
        if period!='LATER' or mask!=3:continue
        row=day[m,h,date];row[0]+=n
        for i,k in enumerate(METRICS,1):row[i]+=(b[k]-a[k])*n
    by=defaultdict(list)
    for (m,h,date),v in day.items():by[m,h].append(v)
    out=[]
    for (m,h),v in sorted(by.items()):
        delta=[statistics.mean(r[i]/r[0] for r in v) for i in range(1,4)]
        loo=[[statistics.mean(r[i]/r[0] for j,r in enumerate(v) if j!=k) for k in range(len(v))] for i in range(1,4)] if len(v)>1 else []
        out.append(dict(Minute=m,Horizon=h,Days=len(v),Pairs=sum(r[0] for r in v),DayBalancedDelta=dict(zip(METRICS,delta)),
            LeaveOneDayMin=dict(zip(METRICS,map(min,loo))) if loo else None,LeaveOneDayMax=dict(zip(METRICS,map(max,loo))) if loo else None))
    return dict(Scenario=s,ArchiveSha256=sha(path),Pairs=d['PairedModelEvaluations'],OutsideHour=sum(n for (p,m),n in counts.items() if m!=0),
        PhaseCounts=[dict(Phase=p,Minute=m,Pairs=n) for (p,m),n in sorted(counts.items())],Rows=out,PortfolioEvaluated=False)
def transport(earlier,current,s):
    need(sha(earlier)==EARLIER[2] and sha(current)==PINS[current.name][2],'TRANSPORT_ARCHIVES')
    with ZipFile(earlier) as z:
        o=get(z,f'S{s}.json');op=get(z,'registered-plan.json')
        need(o['Study']=='MONETARY_EARLIER_LIFECYCLE_ESTIMATION_1' and o['Exposure']=='PROJECT_EXPOSED_CONDITIONAL_DEVELOPMENT' and
            o['ProtocolSha256']==hashlib.sha256(z.read('registered-plan.json')).hexdigest() and o['Stress']==D(s)/2 and o['Orders']==0,'TRANSPORT_OLD_SCOPE')
    with ZipFile(current) as z:
        n=get(z,'result.json');np=get(z,'registered-plan.json')
        need(n['SourceSha256']==SOURCE and n['ProtocolSha256']==hashlib.sha256(z.read('registered-plan.json')).hexdigest() and n['Stress']==D(s)/2 and n['Orders']==0,'TRANSPORT_NEW_SCOPE')
    ol=next(x['Report']['Labels'] for x in o['ObserverReceipts'] if x['Id']=='TARGET25_DIRECT_REDUCE')
    nl=n['ObserverReceipts'][0]['Report']['Labels'];key=lambda x:(x['Symbol'],x['Family'],x['Side'])
    need(all(len({x['PositionId'] for x in rs})==len(rs) and all(x['DecisionAt']<x['ClosedAt']<=x['AvailableAt'] and x['RiskEur']>0 for x in rs) for rs in (ol,nl)),'TRANSPORT_LABELS')
    older=defaultdict(list)
    for x in ol:
        if x['AvailableAt']<np['Start']:older[key(x)].append((x['AvailableAt'],D(x['NetEur'])/D(x['RiskEur'])))
    hist=defaultdict(list);pool=defaultdict(list);ordered=sorted(nl,key=lambda x:x['AvailableAt']);i=0;rows=defaultdict(list)
    for x in sorted(nl,key=lambda x:x['DecisionAt']):
        at=x['DecisionAt'];k=key(x)
        while i<len(ordered) and ordered[i]['AvailableAt']<at:
            t=ordered[i];v=t['AvailableAt'],D(t['NetEur'])/D(t['RiskEur']);hist[key(t)].append(v);pool[t['Family'],t['Side']].append(v);i+=1
        if at<np['SelectionFrom'] or k not in older:continue
        local=daily(hist[k]);p=daily(pool[x['Family'],x['Side']]);h=daily(older[k])
        if not p:continue
        base=(sum(local)+3*statistics.mean(p))/(len(local)+3)
        ext=(sum(local)+3*statistics.mean(p)+3*statistics.mean(h))/(len(local)+6)
        rows['LATER' if at>=np['EvaluationFrom'] else 'SELECTION'].append((at//DAY,D(x['NetEur'])/D(x['RiskEur']),base,ext,statistics.mean(h)))
    def score(rs):
        by=defaultdict(list)
        for r in rs:by[r[0]].append(r)
        def avg(col,fn):return statistics.mean(statistics.mean(fn(r[1],r[col]) for r in v) for v in by.values())
        return dict(Count=len(rs),Days=len(by),ActualMean=avg(1,lambda y,p:y),BaseMAE=avg(2,lambda y,p:abs(y-p)),
            TransferMAE=avg(3,lambda y,p:abs(y-p)),OldOnlyMAE=avg(4,lambda y,p:abs(y-p)),
            BaseMSE=avg(2,lambda y,p:(y-p)**2),TransferMSE=avg(3,lambda y,p:(y-p)**2))
    oldp=next(x['Profile'] for x in op['Variants'] if x['Id']=='TARGET25_DIRECT_REDUCE');newp=np['Variants'][0]['Profile']
    return dict(Scenario=s,OlderNonoverlappingLabels=sum(map(len,older.values())),OlderCohorts=len(older),
        OldSourceSha256=o['SourceSha256'],CurrentSourceSha256=n['SourceSha256'],OldCutoff=np['Start'],
        ProfileDifferences={k:[oldp.get(k),newp.get(k)] for k in sorted(oldp.keys()|newp.keys()) if oldp.get(k)!=newp.get(k)},
        Results={k:score(v) for k,v in sorted(rows.items())},DifferentPolicyDomains=True,NewFundedPortfolio=False)
def evaluate(root,prior):
    root.mkdir(parents=True,exist_ok=False);path=root/'earlier-lifecycle-economic.zip';run,aid,digest=EARLIER;repo=os.environ['GITHUB_REPOSITORY']
    need(repo=='mariancradulescu/mxm-quant-cloud','TRANSPORT_REPOSITORY')
    meta=json.loads(subprocess.check_output(['gh','api',f'repos/{repo}/actions/artifacts/{aid}']))
    need(meta['workflow_run']['id']==run and not meta['expired'] and meta['digest']=='sha256:'+digest,'TRANSPORT_META')
    with path.open('xb') as f:subprocess.run(['gh','api',f'repos/{repo}/actions/artifacts/{aid}/zip'],stdout=f,check=True)
    need(sha(path)==digest,'TRANSPORT_DOWNLOAD')
    write(root/'decision-phase-summary.json',[phase(prior/f'decision-mark-S{s}.zip',s) for s in range(3)])
    write(root/'earlier-transport-summary.json',[transport(path,prior/f'resource-S{s}.zip',s) for s in range(3)])
    write(root/'provenance.json',dict(EarlierArchive=EARLIER,PriorEvidenceCommit='8490c652e271bd7ba35b8cdc16783615df464131',
        OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False,
        Note='Same-support sampled-mark diagnostics and distinct-domain old-only prior. No selection, order, or economic promotion.'))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--root',type=Path);a.add_argument('--prior',type=Path);v=a.parse_args()
    assert daily([(1,D(1)),(2,D(3)),(DAY,D(5))])==[D(2),D(5)]
    if v.stage=='evaluate':evaluate(v.root,v.prior)
