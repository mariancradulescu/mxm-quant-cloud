"""Derive exact held-symbol clocks and funding-charge witnesses from archived native books."""
import argparse,subprocess,os
from collections import defaultdict
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_multifamily_archived_context as ctx
from . import owner_pav1_risk_marginal as marginal
from . import owner_risk_marginal_archive as recovered
from . import owner_estate_staged_recovery as staged
from . import owner_estate_monetary_competition as estate
from .owner_pav1_market_time import REPLAY
OUT=Path('estate-equity-targets-public')
PRIOR=dict(Id=15333254208,Run=46319747032,Sha256='9b07b27b4727b669d4e1d81441f6ea8e8b0b68a2bbc0253a6db673dd5eb51bdd')
def targets(book,tag):
    d=book['Details'];events=[];closed={};seen=set()
    for e in d['Episodes']:closed[e['PositionId']]=max(closed.get(e['PositionId'],0),e['CloseAt'])
    for a in d['Admissions']:
        if a['FillAt'] is None:continue
        pid=a['PositionId'];need(pid not in seen,'EQUITY_TARGET_DUPLICATE_FILL');seen.add(pid)
        events.append((a['FillAt'],1,pid,a['Symbol']))
        if pid in closed:events.append((closed[pid],-1,pid,a['Symbol']))
    events.sort();active={};index=0;demand=[];unattributed=[];unknown=0;parity=0;previous=-1
    for q in d['EquityPath']:
        at=q['At'];need(at>=previous,'EQUITY_TARGET_CLOCK_ORDER');previous=at
        while index<len(events) and events[index][0]<=at:
            _,direction,pid,symbol=events[index];index+=1
            if direction==1:active[pid]=symbol
            else:active.pop(pid,None)
        if len(active)!=q['Held']:
            if q['EquityEur'] is None:unattributed.append(dict(Book=tag,At=at,Held=q['Held'],Reconstructed=len(active),Reason='HELD_COUNT_MISMATCH'))
        else:parity+=1
        if q['EquityEur'] is not None:continue
        unknown+=1
        if len(active)==q['Held'] and active:
            for s in set(active.values()):demand.append((s,at))
        elif len(active)==q['Held']:unattributed.append(dict(Book=tag,At=at,Held=q['Held'],Reason='NO_HELD_SYMBOL'))
    need(unknown==book['Result']['UnknownEquityClocks'],'EQUITY_TARGET_UNKNOWN_COUNT')
    funding=[]
    for window in d.get('OutstandingFunding',[]):
        for c in window['ChargeEvidence']:
            if not c['HasRolloverBid']:funding.append((window['Symbol'],c['At'],'ROLLOVER_BID',window['QuoteAsset']))
            if not c['HasRolloverConversion']:funding.append((window['Symbol'],c['At'],'ROLLOVER_CONVERSION',window['QuoteAsset']))
    return demand,funding,unattributed,parity,unknown
def selftest():
    b=dict(Details=dict(Episodes=[dict(PositionId='p',CloseAt=30)],Admissions=[dict(PositionId='p',FillAt=10,Symbol='S')],
        EquityPath=[dict(At=10,Held=1,EquityEur=None),dict(At=20,Held=1,EquityEur=None),dict(At=30,Held=0,EquityEur=300)],
        OutstandingFunding=[dict(Symbol='S',QuoteAsset='USD',ChargeEvidence=[dict(At=20,HasRolloverBid=False,HasRolloverConversion=True)])]),
        Result=dict(UnknownEquityClocks=2))
    a,f,u,p,n=targets(b,'TEST');assert a==[('S',10),('S',20)] and f==[('S',20,'ROLLOVER_BID','USD')] and not u and p==3 and n==2
def run(work):
    work.mkdir(parents=True);OUT.mkdir();p=marginal.check()
    verified_download(PRIOR['Id'],PRIOR['Run'],PRIOR['Sha256'],work/'prior')
    report=read(work/'prior/summary.json');need(report['SourceSha256']==ctx.SOURCE and len(report['Reports'])==42 and report['Orders']==0,'EQUITY_TARGET_PRIOR')
    prior={(b['Tag'],b['Stress'],b['Id']):b for b in report['Reports']}
    verified_download(ctx.ESTATE['Id'],ctx.ESTATE['Run'],ctx.ESTATE['Sha256'],work/'estate')
    demands=defaultdict(set);funding=defaultdict(set);unattributed=[];parity=unknown=books=0
    for cost,stress in enumerate(p['Stresses']):
        for tag,run_id,spec in [('ESTATE',ctx.ESTATE['Run'],ctx.ESTATE),('NORMALIZED',p['ParentRun'],p['ParentArtifacts'][cost]),
            ('MARGINAL',recovered.RUN,recovered.ARTIFACTS[cost]),('FUNDED',46316204317,ctx.FUNDED[cost])]:
            if tag=='ESTATE':root=work/'estate';file=root/f'S{cost}-result.json'
            else:
                root=work/f'{tag}-{cost}';verified_download(spec['Id'],run_id,spec['Sha256'],root);file=root/'result.json'
            data=read(file)
            need(data['SourceSha256']==ctx.SOURCE and data['Stress']==stress and data['ProtocolSha256']==sha(root/'registered-plan.json') and
                data['Orders']==0 and not data['CloudActivated'],'EQUITY_TARGET_ORIGINAL_BINDING')
            for b in data['CommonBooks']:
                if b['Id'].startswith('CASH'):continue
                key=(tag,stress,b['Id']);old=prior[key];identity=f'{tag}/{stress}/{b["Id"]}'
                a,f,u,pairs,n=targets(b,identity)
                need(n==len(old['EquityGapClocks']),'EQUITY_TARGET_PRIOR_POINT_COUNT')
                for k in a:demands[k].add(identity)
                for k in f:funding[k].add(identity)
                unattributed.extend(u);parity+=pairs;unknown+=n;books+=1
    need(books==42,'EQUITY_TARGET_BOOK_COUNT')
    rows=[dict(Symbol=s,At=t,Studies=sorted(v)) for (s,t),v in sorted(demands.items())]
    finance=[dict(Symbol=s,At=t,Kind=k,QuoteAsset=a,Books=sorted(v)) for (s,t,k,a),v in sorted(funding.items())]
    write(OUT/'held-demands.json',rows);write(OUT/'funding-demands.json',finance);write(OUT/'unattributed.json',unattributed)
    root,receipt=staged.restore_source(work/'source');need(receipt['SourceSha256']==ctx.SOURCE,'EQUITY_TARGET_SOURCE')
    registry=estate.risk.restore_registry(work,estate.check())
    target=OUT/'native-residual-assessment.json'
    subprocess.run(['dotnet',REPLAY,'--owner-held-residual-plan',str(root/'source.json'),str(root/'verified-protection'),
        str(OUT/'held-demands.json'),str(registry),str(target)],check=True)
    native=read(target)
    need(native['RegistrySha256']==sha(registry) and native['DistinctSymbolClocks']==len(rows) and native['Orders']==0,'EQUITY_TARGET_NATIVE_BINDING')
    write(OUT/'summary.json',dict(Study='OWNER_ESTATE_EQUITY_TARGETS_1',Prior=PRIOR,Books=books,UnknownBookPoints=unknown,
        MatchedHeldCounts=parity,DistinctHeldSymbolClocks=len(rows),DistinctFundingWitnesses=len(finance),
        UnattributedOccurrences=len(unattributed),NativeResolvedBefore=native['ResolvedBefore'],NativeUnresolvedGroups=len(native['Groups']),
        SourceSha256=ctx.SOURCE,RegistrySha256=sha(registry),EquityRecovered=False,OriginalBooksModified=False,
        SourceBrokerRequests=0,Orders=0,CloudActivated=False))
    print('ESTATE_EQUITY_TARGETS '+exact_json(read(OUT/'summary.json')),flush=True)
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();selftest()
    if v.stage=='evaluate':run(v.work)
