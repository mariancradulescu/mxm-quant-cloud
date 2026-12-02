"""Recover original quote page evidence for PAV1 mark demands, not original equity.
Original PR679 retained public reports but no protected event-chain checkpoints.
Use exact admitted/closed position inventories to identify demand; never invent
entry price, booked funding or a terminal fill. No new broker requests.
"""
import argparse, os, hashlib, subprocess
from collections import defaultdict, Counter
from pathlib import Path
from unittest.mock import patch
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_range_frozen_equity_funding as base
from . import owner_range_hk50_targeted_recovery as target
from . import owner_hk50_usdhkd_covered_gap_settlement as tape
from . import owner_estate_frozen_recovery as frozen
from . import owner_held_equity_recovery as held
from . import owner_held_remaining_source as remaining
from . import owner_eur_rollover_continuity as roll
from . import owner_eer1_source as eer
from . import source_history_universe as src
from .owner_eur_archive_funding_2 import plan_ids
from .ctrader_proto import OpenApiModelMessages_pb2 as e
from .owner_pav1_market_time import REPLAY

STUDY='OWNER_PAV1_ARCHIVED_MARK_PREFLIGHT_1'
OUT=Path('pav1-archived-mark-public')
RUN=46829881758
PINS=((15580715086,'febcfddf73f51cc990ef0787ae70dacbb7dbe90ae562e7ca90bf5824e4cb5d94'),
      (15579153100,'a9ee4b4c77572af03f0bc75390a223592d3d608653c73bd40244ea9c0b89cdfd'),
      (15580660141,'c9beb8ca5b3d9b13cc49777efd066100369f8ca11eec1cb86ed635a933fefe90'))
RAW={
 0:(15373704125,'275e972e888f2b4617735ab8cc873c259ab24a45403dd0d873c08c41a27d3c59'),
 1:(15373349006,'3e17bed9a202ab551789f22eab6cccc0aebbeed773f5ac2ea1bda1a4a61bd7fe'),
 2:(15372749675,'31d02ea7bffd346cf0e0b3172d7a586999bc4d3fb11b8260a5bf7776cc2c9ad1'),
 3:(15374575655,'42e3c3c93e1dea57e55680832ee3ed677367fb692248a85a4414c3dea72c27ab'),
 4:(15373779684,'53202c99b525c70aa490a701d000aeffa0760133ceb11bb78fee7572fe2f4fd9'),
 5:(15374019688,'aa4076b2c541c8067ec6c2041170c1c4bae67850ae7be6f3e0dcf36de73778b6'),
 6:(15374084646,'bd9e1f32587af48b15ef074daa39c7d88c4a90cf46badc192fad9c5f4ec234f9'),
 7:(15376160116,'9e1e526a7fe364ad7f340f118b20c3effc4fc291be497a99f7e2e3625d0180d1'),
 8:(15374687071,'14cdc19f43db95d06627aaa0c4fde16bd332a19d14b52d75b7ab772e34a579da'),
 9:(15375062089,'6884ac403f71429e77e076957305462086dbaef860348cab5e0db6d741af29cd'),
 10:(15374747632,'3eee745605ee72e238f4f336e30e0330e60521ce76c1875270dea5680756acdc'),
 11:(15375801691,'d0d78f09bb724af60620a5179004f0536540d5ff27724567e4b11b38fefe55e8')}

def inventory(book):
    details=book['Details'];r=book['Result'];episodes={x['PositionId']:x for x in details['Episodes']}
    admissions={x['PositionId']:x for x in details['Admissions']}
    need(len(episodes)==len(details['Episodes'])==r['Closed'] and len(admissions)==len(details['Admissions']) and
        set(episodes)<=set(admissions) and r['Reductions']==0,'PAV_MARK_ORIGINAL_INVENTORY')
    for pid,ep in episodes.items():
        a=admissions[pid]
        need(a['Symbol']==ep['Symbol'] and a['Side']==ep['Side'] and a['Units']==ep['Units'] and
            a['DecisionAt']<=a['FillAt']==ep['OpenAt']<=ep['CloseAt'],'PAV_MARK_ORIGINAL_EPISODE')
    filled=[x for x in admissions.values() if x['FillAt'] is not None]
    points=[]
    for p in details['EquityPath']:
        if p['EquityEur'] is not None:continue
        at=p['At'];active=[a for a in filled if a['FillAt']<=at and
            (a['PositionId'] not in episodes or episodes[a['PositionId']]['CloseAt']>at)]
        need(len(active)==p['Held'] and len({a['Symbol'] for a in active})==len(active),'PAV_MARK_HELD_COUNT')
        points.append(dict(At=at,Held=[a['Symbol'] for a in active]))
    need(len(points)==r['UnknownEquityClocks'],'PAV_MARK_ORIGINAL_UNKNOWN_COUNT')
    return points

def load_demands(work):
    from decimal import Decimal
    by=defaultdict(set);points=[];proof=[];explicit=set();terminal=[]
    for i,(aid,digest) in enumerate(PINS):
        folder=work/f'report-{i}';verified_download(aid,RUN,digest,folder)
        d=read(folder/'result.json');s=read(folder/'summary.json')
        need(d['Study']=='MONETARY_EXPLICIT_HORIZON_ROBUST_REPAIR_1' and d['SourceSha256']==base.SOURCE and
            d['ProtocolSha256']==sha(folder/'registered-plan.json') and s['RegistrySha256']==base.BASE_REGISTRY and
            d['Stress']==Decimal(i)/2 and d['Orders']==0 and not d['CloudActivated'],'PAV_MARK_REPORT_BINDING')
        book=next(b for b in d['CommonBooks'] if b['Id']=='PAV1_NORM_DUAL_FILL_61')
        q=inventory(book);need(len(q)==(117,49,34)[i],'PAV_MARK_EXPECTED_POINTS')
        gaps={(x['Symbol'],at) for x in read(folder/'holding-valuation-gaps.json') for at in x['Clocks']}
        for p in q:
            points.append(dict(Stress=i,**p))
            for symbol in p['Held']:
                k=symbol,p['At'];by[k].add('NORM_DUAL_FILL_61_S'+str(i))
                if k in gaps:explicit.add(k)
        r=book['Result'];last=book['Details']['EquityPath'][-1]
        need(last['EquityEur'] is not None and r['UnknownFundingWindows']==0 and r['PendingIntents']==1 and
            r['OpenPositions']==(1 if i==0 else 0) and r['AllTerminalNetEur'] is None,'PAV_MARK_TERMINAL_FACTS')
        terminal.append(dict(Stress=i,At=last['At'],EquityEur=last['EquityEur'],CashEur=last['CashEur'],
            Open=r['OpenPositions'],Pending=r['PendingIntents'],TerminalNet=None,Reason='BOOK_NOT_FLAT_PENDING_INTENT'))
        proof.append(dict(Artifact=aid,ArchiveSha256=digest,ResultSha256=sha(folder/'result.json'),EventChainHash=r['EventChainHash']))
    need(len(points)==200 and len(by)==380 and len(explicit)==139,'PAV_MARK_DEDUP_SCOPE')
    return [dict(Symbol=s,At=at,Studies=sorted(names)) for (s,at),names in sorted(by.items())],points,proof,terminal

def clip_complete(ticks,leaves,bounds):
    spans=set()
    for a,b,status,_,_ in leaves:
        if status not in ('VERIFIED_COMPLETE_PAGE','PROVIDER_NO_QUOTES'):continue
        for lo,hi in bounds:
            if a<=hi and b>=lo:spans.add((max(a,lo),min(b,hi)))
    # Include every distinct price at the same timestamp; never collapse a
    # conflict into a favorable chosen quote. No incomplete page is coverage.
    selected={(at,raw) for at,raw in ticks if any(lo<=at<=hi for lo,hi in spans)}
    return selected,spans

def check():
    ticks,spans=clip_complete([(4,10),(4,11),(7,12),(9,13)],
        [(0,6,'VERIFIED_COMPLETE_PAGE',None,2),(7,10,'TRUNCATED',None,2)],[(3,8)])
    need(ticks=={(4,10),(4,11)} and spans=={(3,6)},'PAV_MARK_RAW_CLIP')

def assessment(root,reg,dp,dest,demands):
    env=target.env()
    subprocess.run(['dotnet',REPLAY,'--owner-held-residual-plan',str(root/'source.json'),str(root/'verified-protection'),
        str(dp),str(reg),str(dest)],env=env,check=True)
    a=read(dest)
    need(a['SourceSha256']==base.SOURCE and a['RegistrySha256']==sha(reg) and a['DemandSha256']==sha(dp) and
        a['DistinctSymbolClocks']==len(demands) and a['Orders']==0 and not a['CloudActivated'] and
        len(a['Assessments'])==len(demands),'PAV_MARK_NATIVE_ASSESSMENT')
    return a

def materialize(work,root,groups):
    bounds=defaultdict(list)
    for g in groups:
        for side in g.get('Sides',['BID','ASK']):
            bounds[g['Symbol'],side].append((g['From'],g['Through']))
    if not bounds:return []
    verified_download(*frozen.PLAN,work/'archive-plan')
    pp=work/'archive-plan/plan.json';plan=read(pp)
    need(plan['RunId']==str(frozen.RUN) and len(plan['Partitions'])==len(RAW),'PAV_MARK_PRIOR_PLAN')
    def overlaps(g):
        return g['Mode']=='OPEN_INTERVAL' and any(a<=g['Through'] and b>=g['From']
            for side in g.get('Sides',['BID','ASK']) for a,b in bounds.get((g['Symbol'],side),[]))
    selected=[i for i,gs in enumerate(plan['Partitions']) if any(overlaps(g) for g in gs)]
    if not selected:return []
    ids=plan_ids(dict(Targets=[dict(Symbol=n) for n,_ in bounds]));names={v:k for k,v in ids.items()}
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    records=[]
    for i in selected:
        aid,digest=RAW[i];folder=work/f'raw-{i}';verified_download(aid,frozen.RUN,digest,folder)
        receipt=read(folder/'receipt.json')
        raw=eer.unpack(folder,receipt['sealed'],key,str(frozen.RUN))
        need(raw['RunId']==str(frozen.RUN) and raw['Study']==remaining.STUDY and raw['Index']==i and
            raw['PlanSha256']==sha(pp) and raw['Targets']==plan['Partitions'][i],'PAV_MARK_RAW_IDENTITY')
        packets=raw['Packets'];account=src.decode(packets[0]['reqType'],packets[0]['req']).ctidTraderAccountId
        need(src.original_account(account),'PAV_MARK_RAW_ACCOUNT')
        journal=src.ReadbackJournal(packets);coverage=[];data=defaultdict(lambda:(set(),set()));orig=roll.tick_window
        def observed(request,acct,symbol,side,lo,hi,budget):
            rows,leaves=orig(request,acct,symbol,side,lo,hi,budget)
            k=names.get(symbol),'BID' if side==e.BID else 'ASK'
            if k in bounds:
                ticks,spans=clip_complete(rows,leaves,bounds[k]);data[k][0].update(ticks);data[k][1].update(spans)
            return rows,leaves
        with patch.object(roll,'tick_window',observed):
            rows=held.collect(journal,account,raw['Targets'],coverage,page_budget=4000)
        need(rows==raw['Rows'] and coverage==raw['Coverage'] and journal.index==len(packets)==receipt['Requests'],'PAV_MARK_EXACT_READBACK')
        facts=[]
        for (symbol,side),(ticks,spans) in sorted(data.items()):
            if not spans:continue
            prefix=hashlib.sha256(symbol.encode()).hexdigest()+'-'+side.lower()+'-eer1'
            tf=root/'verified-protection'/(prefix+'.ticks');cf=root/'verified-protection'/(prefix+'.coverage')
            tape.append(tf,sorted(ticks));tape.append(cf,sorted(spans))
            facts.append(dict(Symbol=symbol,Side=side,DistinctTicks=len(ticks),CompleteSpans=len(spans),TickSha256=sha(tf) if tf.exists() else None,CoverageSha256=sha(cf)))
        records.append(dict(Index=i,Artifact=aid,ArchiveSha256=digest,PlainSha256=receipt['sealed']['plainSha256'],
            PacketsReconciled=len(packets),Materialized=facts))
    return records

def evaluate(work):
    check();work.mkdir(parents=True);OUT.mkdir()
    demands,points,proof,terminal=load_demands(work)
    root,registry=base.restore(work/'restore')
    need(sha(registry)==base.EXTENDED,'PAV_MARK_EXTENDED_REGISTRY')
    dp=work/'demands.json';write(dp,demands)
    before=assessment(root,registry,dp,work/'before.json',demands)
    records=materialize(work,root,before['Groups'])
    after=assessment(root,registry,dp,work/'after.json',demands) if records else before
    def markset(a):
        return {(r['Symbol'],r['At']) for r in a['Assessments'] if r['EvidenceSha256'] is not None}
    old,new=markset(before),markset(after)
    def full(p,marks):return all((n,p['At']) in marks for n in p['Held'])
    write(OUT/'demands.json',demands)
    write(OUT/'summary.json',dict(Study=STUDY,SourceSha256=base.SOURCE,RegistrySha256=sha(registry),OriginalReports=proof,
        UnknownEquityPoints=200,DistinctSymbolClocks=380,BeforeMarks=len(old),AfterMarks=len(new),NewMarks=len(new-old),
        LostMarks=len(old-new),FullyMarkedPointInventoriesBefore=sum(full(p,old) for p in points),
        FullyMarkedPointInventoriesAfter=sum(full(p,new) for p in points),OriginalEquityRecovered=0,
        ResidualStatuses=dict(Counter(r['Status'] for r in after['Assessments'] if r['EvidenceSha256'] is None)),
        ResidualGroups=after['Groups'],RawReadbacks=records,OriginalTerminal=terminal,
        OriginalCheckpointPublished=False,OriginalLedgerReconstructed=False,SourceBrokerRequests=0,
        OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False,IndependentConfirmation=False))
    print('PAV_MARK_PREFLIGHT',len(old),len(new),len(new-old),len(records),flush=True)

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work)
