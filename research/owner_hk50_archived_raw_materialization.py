"""Materialize previously authenticated USDHKD raw tick pages, including conflicts.
No new broker queries. Restore both the prior residual packet partitions and the
16 incremental queries; exact readback precedes native frozen reconciliation.
"""
import argparse, os, json
from pathlib import Path
from unittest.mock import patch
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_hk50_usdhkd_covered_gap_settlement as h
from . import owner_estate_frozen_recovery as f
from . import owner_held_equity_recovery as held
from . import owner_held_remaining_source as remaining
from . import owner_eur_rollover_continuity as roll
from . import owner_eer1_source as eer
from . import source_history_universe as src
from .owner_eur_archive_funding_2 import plan_ids
from .ctrader_proto import OpenApiModelMessages_pb2 as e

STUDY='OWNER_HK50_ARCHIVED_RAW_MATERIALIZATION_1'
RUN=46818118655
PLAN=(15574223864,RUN,'b916d098fbb998ce88dde155a226571c29187304b499016c750e5e7f22a55226')
CAP=(15573054647,RUN,'048eeadba4e66c4f9139b66bedfe20bb00538381159b4d746c35919c75211d76')
PUBLIC=(15574976486,RUN,'9125237636a297cdd75d982da7d89af12b3ce9fb30f6fec50726dff32d908481')
PRIOR={9:(15375062089,f.RUN,'6884ac403f71429e77e076957305462086dbaef860348cab5e0db6d741af29cd'),
       10:(15374747632,f.RUN,'3eee745605ee72e238f4f336e30e0330e60521ce76c1875270dea5680756acdc')}
OUT=Path('hk50-archived-raw-public')

def add_page(data,side,ticks,leaves):
    complete=[(max(a,h.LO),min(b,h.AT)) for a,b,status,_,_ in leaves
        if status in ('VERIFIED_COMPLETE_PAGE','PROVIDER_NO_QUOTES') and a<=h.AT and b>=h.LO]
    need(all(a<=b for a,b in complete),'RAW_CLIPPED_INTERVAL')
    selected=[(a,b) for a,b in ticks if h.LO<=a<=h.AT]
    need(all(any(lo<=a<=hi for lo,hi in complete) for a,_ in selected),'RAW_TICK_COVERAGE')
    data[side]['Ticks'].extend(selected);data[side]['Spans'].extend(complete)
    return dict(Side=side,RawRows=len(selected),DistinctTicks=len(set(selected)),CompleteSpans=[list(x) for x in complete])

def check():
    d={s:dict(Ticks=[],Spans=[]) for s in h.SIDES}
    a=h.AT
    v=add_page(d,'BID',[(a-5,100),(a-5,101),(a+1,102)],[(a-10,a+10,'VERIFIED_COMPLETE_PAGE',None,3)])
    need(v['RawRows']==2 and d['BID']['Ticks']==[(a-5,100),(a-5,101)] and d['BID']['Spans']==[(a-10,a)],'RAW_PRESERVE_CONFLICT_AND_CAUSAL_CUTOFF')

def earlier(work,key,data):
    verified_download(*f.PLAN,work/'old-plan')
    planpath=work/'old-plan/plan.json';plan=read(planpath);need(plan['RunId']==str(f.RUN),'RAW_OLD_PLAN_RUN')
    relevant={i for i,gs in enumerate(plan['Partitions']) if any(g['Symbol']==h.SYMBOL and g['From']<=h.AT and g['Through']>=h.LO for g in gs)}
    need(relevant==set(PRIOR),'RAW_PARTITION_SCOPE')
    sid=plan_ids(dict(Targets=[dict(Symbol=h.SYMBOL)]))[h.SYMBOL]
    receipts=[]
    for i,pin in PRIOR.items():
        folder=work/f'old-raw-{i}';verified_download(*pin,folder)
        receipt=read(folder/'receipt.json')
        raw=eer.unpack(folder,receipt['sealed'],key,str(f.RUN))
        need(raw['RunId']==str(f.RUN) and raw['Study']==remaining.STUDY and raw['Index']==i and
            raw['PlanSha256']==sha(planpath) and raw['Targets']==plan['Partitions'][i],'RAW_OLD_CAPTURE_BINDING')
        packets=raw['Packets'];account=src.decode(packets[0]['reqType'],packets[0]['req']).ctidTraderAccountId
        need(src.original_account(account),'RAW_OLD_ACCOUNT')
        journal=src.ReadbackJournal(packets);coverage=[];facts=[]
        orig=roll.tick_window
        def observed(request,acct,symbol,side,lo,hi,budget):
            rows,leaves=orig(request,acct,symbol,side,lo,hi,budget)
            if symbol==sid and lo<=h.AT and hi>=h.LO:
                facts.append(dict(From=lo,Through=hi,**add_page(data,'BID' if side==e.BID else 'ASK',rows,leaves)))
            return rows,leaves
        with patch.object(roll,'tick_window',observed):
            rows=held.collect(journal,account,raw['Targets'],coverage,page_budget=4000)
        need(rows==raw['Rows'] and coverage==raw['Coverage'] and journal.index==len(packets)==receipt['Requests'] and len(facts)==9,'RAW_OLD_EXACT_READBACK')
        receipts.append(dict(Artifact=pin[0],Run=f.RUN,Index=i,PacketsReconciled=len(packets),RelevantPages=facts,
            PlainSha256=receipt['sealed']['plainSha256']))
    return receipts

def incremental(work,key,data):
    verified_download(*PLAN,work/'new-plan');verified_download(*CAP,work/'new-raw');verified_download(*PUBLIC,work/'new-public')
    pp=work/'new-plan/plan.json';p=read(pp);receipt=read(work/'new-raw/receipt.json')
    old=read(work/'new-public/summary.json')
    raw=eer.unpack(work/'new-raw',receipt['Seal'],key,str(RUN))
    need(raw['RunId']==p['RunId']==str(RUN) and raw['PlanSha256']==sha(pp) and p==old['Plan'] and old['PacketsReconciled']==16,'RAW_INCREMENTAL_BINDING')
    packets=raw['Packets'];account=src.decode(packets[0]['reqType'],packets[0]['req']).ctidTraderAccountId
    need(src.original_account(account),'RAW_INCREMENTAL_ACCOUNT');journal=src.ReadbackJournal(packets)
    rows=h.collect(journal,account,p)
    need(rows==raw['Rows'] and journal.index==len(packets)==receipt['Requests']==16 and sum(len(x['Ticks']) for x in rows)==373,'RAW_INCREMENTAL_EXACT_READBACK')
    facts=[dict(Target=x['Target'],**add_page(data,x['Target']['Side'],x['Ticks'],x['Leaves'])) for x in rows]
    return p,dict(Artifact=CAP[0],Run=RUN,PacketsReconciled=16,RelevantPages=facts,PlainSha256=receipt['Seal']['plainSha256'])

def evaluate(work):
    check();OUT.mkdir();key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    root,reg,report,v=h.registry_restore(work)
    coverage=read(work/'prior/coverage.json')+v['Coverage']
    h.reuse(root,reg,coverage)
    data={s:dict(Ticks=[],Spans=[]) for s in h.SIDES}
    p,inc=incremental(work,key,data)
    old=earlier(work,key,data)
    tape=root/'verified-protection';facts=[]
    for side in h.SIDES:
        tf,cf=h.paths(tape,side,'eer1');x=data[side]
        # Include the exact complete raw pages, including zero-tick page
        # prefixes and distinct conflicting prices. No future ticks are added.
        h.append(tf,sorted(set(x['Ticks'])));h.append(cf,sorted(set(x['Spans'])))
        ticks=[(a,b) for lane in ('eer1','full-session') for a,b in h.pairs(h.paths(tape,side,lane)[0]) if h.LO<=a<=h.AT]
        latest=max((a for a,_ in ticks),default=None)
        latest_prices={b for a,b in ticks if a==latest}
        missing=h.target.subtract(h.LO,h.AT,h.spans(tape,side))
        tail=h.target.subtract(latest,h.AT,h.spans(tape,side)) if latest is not None else None
        facts.append(dict(Side=side,RawDistinctTicks=len(set(x['Ticks'])),RawCompleteSpans=len(set(x['Spans'])),
            LatestAt=latest,LatestPriceMultiplicity=len(latest_prices),MissingIntervals=[list(x) for x in missing],
            MissingLatestToCharge=None if tail is None else [list(x) for x in tail],
            TickSha256=sha(tf),CoverageSha256=sha(cf)))
    write(OUT/'raw-materialization-receipt.json',dict(Study=STUDY,Earlier=old,Incremental=inc,Sides=facts,
        SourceBrokerRequests=0,Orders=0,CloudActivated=False,OriginalPoliciesReplayed=0))
    result=h.restate(root,reg,report,work,OUT/'after.json')
    before=read(work/'new-public/after.json')
    need(result['SourceSha256']==before['SourceSha256'] and result['RegistrySha256']==before['RegistrySha256'] and
        result['Rows'][0]['OriginalReportSha256']==before['Rows'][0]['OriginalReportSha256'] and
        result['ConditionallyResolved']>=before['ConditionallyResolved'],'RAW_FROZEN_REPORT_PARITY')
    write(OUT/'summary.json',dict(Study=STUDY,ConditionallyResolved=result['ConditionallyResolved'],
        Before=before['ConditionallyResolved'],After=result['Rows'],Sides=facts,
        ReusedPackets=sum(x['PacketsReconciled'] for x in old)+inc['PacketsReconciled'],
        SourceBrokerRequests=0,Orders=0,CloudActivated=False,OriginalPoliciesReplayed=0,
        HistoricalTariffCertified=False,IndependentConfirmation=False))
    print('RAW_HK50_CONDITIONAL_SETTLEMENT',result['ConditionallyResolved'],flush=True)

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work)
