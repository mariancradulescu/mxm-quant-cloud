"""Target only the unresolved held-mark evidence after the 606-point recovery.
Preserve the original event chains and every previously recovered value.
No old admission policy replay, no orders, no Cloud activation.
"""
import argparse,os,gc,hashlib,subprocess
from pathlib import Path
from collections import defaultdict,Counter
from unittest.mock import patch
from decimal import Decimal as D
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_common_stage_frozen_equity as parent
from . import owner_range_frozen_equity_funding as base
from . import owner_pav1_archived_mark_preflight as pav
from . import owner_range_hk50_targeted_recovery as target
from . import owner_held_remaining_source as collector
from . import owner_held_equity_recovery as held
from . import owner_estate_frozen_recovery as frozen
from . import owner_eur_rollover_continuity as roll
from . import owner_hk50_usdhkd_covered_gap_settlement as tape
from . import owner_eer1_source as eer
from . import source_history_universe as src
from .owner_eur_archive_funding_2 import plan_ids
from .ctrader_proto import OpenApiModelMessages_pb2 as e
from .owner_pav1_market_time import REPLAY

STUDY='OWNER_COMMON_STAGE_RESIDUAL_TARGETS_1'
REG=Path('research/common_stage_residual_targets_1.json')
OUT=Path('common-stage-residual-public')
RUN=46849831519
PINS=((15589173817,'e53dabac154362afdd7f430a6b0ece868c58f0dc64dff0777193b88bce42c035'),
      (15588742906,'7d17139590008a2277dc72d9a44856d2fccc6450e272111eac2e0f0c1a8864fe'),
      (15589318635,'3297e5aa1ea9cbf29d19d53e6237016eef2072b70e4eb557df40ddf1df021f51'))
BEFORE=(956,362,241);RECOVERED=(450,101,55);AFTER=(506,261,186)

def check():
    p=read(REG);parent.check();target.selftest()
    need(p['Study']==STUDY and p['ParentRun']==RUN and p['PriorArtifacts']==[list(x) for x in PINS] and
        p['UnknownBefore']==1559 and p['Recovered']==606 and p['Remaining']==953 and p['ResidualDistinctSymbolClocks']==328 and
        p['ResidualSymbols']==18 and p['Orders']==p['OriginalPoliciesReplayed']==0 and not p['CloudActivated'],'COMMON_RESIDUAL_REGISTRATION')

def demand_rows(by):
    return [dict(Symbol=s,At=at,Studies=sorted(names)) for (s,at),names in sorted(by.items())]

def reports(work):
    all_marks=defaultdict(set);residual=defaultdict(set);prepared=[]
    for stress,(aid,digest) in enumerate(PINS):
        prior=work/f'previous-S{stress}';verified_download(aid,RUN,digest,prior)
        summary=read(prior/'summary.json')
        need(summary['Study']==parent.STUDY and summary['Stress']==stress and summary['SourceSha256']==base.SOURCE and
            summary['RegistrySha256']==base.EXTENDED and summary['Books']==10 and summary['UnknownBefore']==BEFORE[stress] and
            summary['RecoveredEquityPoints']==RECOVERED[stress] and summary['UnknownAfter']==AFTER[stress] and
            summary['OriginalPoliciesReplayed']==summary['Orders']==0 and not summary['CloudActivated'],'COMMON_RESIDUAL_PRIOR')
        for i,(study,run,count,pins) in enumerate(parent.SOURCES):
            aid,digest,pa,ph=pins[stress]
            folder=work/f'original-S{stress}-{i}';path,raw=base.download_report(folder,aid,run,digest,study,stress)
            need(read(folder/'summary.json')['RegistrySha256']==base.BASE_REGISTRY,'COMMON_RESIDUAL_ORIGINAL_REGISTRY')
            books={b['Id']:b for b in raw['CommonBooks'] if not b['Id'].startswith('CASH')}
            need(len(books)==count,'COMMON_RESIDUAL_BOOKS')
            for name,b in books.items():
                points=pav.inventory(b);result=b['Result'];receipt=next(x for x in summary['Results'] if x['SourceStudy']==study and x['Id']==name)
                need(receipt['UnknownBefore']==len(points) and receipt['OriginalClosedNetEur']==result['ClosedNetEur'],'COMMON_RESIDUAL_BOOK_IDENTITY')
                changed=set()
                if points:
                    old=read(prior/f'{i}-{name}-equity.json')
                    need(old['OriginalReportSha256']==sha(path) and old['EventChainHash']==result['EventChainHash'] and
                        old['UnknownBefore']==len(points) and old['UnknownAfter']==receipt['UnknownAfter'] and
                        old['RecoveredEquityPoints']==receipt['RecoveredEquityPoints'] and old['Orders']==old['OriginalPoliciesReplayed']==0,
                        'COMMON_RESIDUAL_FROZEN_RESULT')
                    changed={x['At'] for x in old['Changes']}
                    need(len(changed)==old['RecoveredEquityPoints'] and changed<={x['At'] for x in points},'COMMON_RESIDUAL_RECOVERED_CLOCKS')
                label=f'S{stress}/{study}/{name}'
                for row in points:
                    for symbol in row['Held']:
                        k=(symbol,row['At']);all_marks[k].add(label)
                        if row['At'] not in changed:residual[k].add(label)
            prepared.append(dict(Stress=stress,Index=i,Study=study,Run=run,Count=count,Protected=pa,ProtectedSha=ph,
                Report=path,Raw=raw,Books=books,Prior=prior))
    need(len(prepared)==6 and len(residual)==328 and len({s for s,_ in residual})==18,'COMMON_RESIDUAL_DEDUP')
    return prepared,demand_rows(all_marks),demand_rows(residual)

def restore(work):
    check();work.mkdir(mode=0o700,parents=True)
    roster=parent.restore_original_roster()
    prepared,all_demands,remaining=reports(work)
    root,registry=base.restore(work/'restore')
    need(sha(registry)==base.EXTENDED,'COMMON_RESIDUAL_REGISTRY')
    old_dp=work/'all-demands.json';dp=work/'residual-demands.json';write(old_dp,all_demands);write(dp,remaining)
    before=pav.assessment(root,registry,old_dp,work/'before.json',all_demands)
    material=work/'raw-readback';material.mkdir()
    original_records=pav.materialize(material,root,before['Groups'])
    after=pav.assessment(root,registry,dp,work/'residual-before.json',remaining)
    known=target.known_spans(root,registry,read(work/'restore/prior/coverage.json'),after['Groups'])
    requests=target.targets(after['Groups'],known)
    return prepared,root,registry,old_dp,dp,after,requests,roster,original_records

def prepare(work):
    prepared,root,registry,old_dp,dp,after,requests,roster,records=restore(work)
    collector.PLAN.mkdir();parts=[requests[i:i+100] for i in range(0,len(requests),100)] or [[]]
    write(collector.PLAN/'plan.json',dict(Study=collector.STUDY,RunId=os.environ['GITHUB_RUN_ID'],RegistrationSha256=sha(collector.REGISTRY),
        ParentStudy=STUDY,PriorRun=RUN,PriorRegistrySha256=sha(registry),OriginalDemandSha256=sha(old_dp),ResidualDemandSha256=sha(dp),
        Partitions=parts,Targets=len(requests),OriginalCaptureRun=45973360072,Orders=0,CloudActivated=False))
    write(collector.PLAN/'targeted-receipt.json',dict(Study=STUDY,RemainingEquity=953,DistinctSymbolClocks=328,
        NativeMarksAlreadyResolved=after['ResolvedBefore'],NativeResidualGroups=len(after['Groups']),
        UncoveredSideWindows=len(requests),OriginalReadbacks=records,OriginalRoster=roster,Orders=0,CloudActivated=False))
    with open(os.environ['GITHUB_OUTPUT'],'a') as f:f.write('partitions='+exact_json(list(range(len(parts))))+'\n')
    print('COMMON_RESIDUAL_TARGETS',len(requests),'PARTITIONS',len(parts),flush=True)

def new_raw_readback(root,plan,verified):
    # Reconcile the original response bytes before adding complete spans.
    rid=os.environ['GITHUB_RUN_ID'];key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    records=[]
    for rec in sorted(verified,key=lambda x:x['Index']):
        index=rec['Index'];folder=Path('remaining-protected-all')/f'remaining-held-protected-{index}'
        receipt=read(folder/'receipt.json')
        need(receipt==rec['PacketReceipt'],'COMMON_RESIDUAL_NEW_RECEIPT')
        raw=eer.unpack(folder,receipt['sealed'],key,rid)
        targets=plan['Partitions'][index];packets=raw['Packets']
        need(raw['RunId']==rid and raw['Study']==collector.STUDY and raw['Index']==index and
            raw['PlanSha256']==sha(collector.PLAN/'plan.json') and raw['Targets']==targets,'COMMON_RESIDUAL_NEW_RAW_IDENTITY')
        if not packets:
            need(not targets and not raw['Rows'] and not raw['Coverage'] and receipt['Requests']==0,'COMMON_RESIDUAL_EMPTY')
            continue
        account=src.decode(packets[0]['reqType'],packets[0]['req']).ctidTraderAccountId
        need(src.original_account(account),'COMMON_RESIDUAL_NEW_ACCOUNT')
        bounds=defaultdict(list)
        for g in targets:
            for side in g['Sides']:bounds[g['Symbol'],side].append((g['From'],g['Through']))
        ids=plan_ids(dict(Targets=[dict(Symbol=n) for n,_ in bounds]));names={v:k for k,v in ids.items()}
        journal=src.ReadbackJournal(packets);coverage=[];data=defaultdict(lambda:(set(),set()));orig=roll.tick_window
        def observed(request,acct,symbol,side,lo,hi,budget):
            rows,leaves=orig(request,acct,symbol,side,lo,hi,budget)
            k=names.get(symbol),'BID' if side==e.BID else 'ASK'
            if k in bounds:
                ticks,spans=pav.clip_complete(rows,leaves,bounds[k]);data[k][0].update(ticks);data[k][1].update(spans)
            return rows,leaves
        with patch.object(roll,'tick_window',observed):
            rows=held.collect(journal,account,targets,coverage,page_budget=4000)
        need(rows==raw['Rows'] and coverage==raw['Coverage']==rec['Coverage'] and journal.index==len(packets)==receipt['Requests']==rec['PacketsReconciled'],
            'COMMON_RESIDUAL_NEW_EXACT_READBACK')
        facts=[]
        for (symbol,side),(ticks,spans) in sorted(data.items()):
            if not spans:continue
            prefix=hashlib.sha256(symbol.encode()).hexdigest()+'-'+side.lower()+'-eer1'
            tf=root/'verified-protection'/(prefix+'.ticks');cf=root/'verified-protection'/(prefix+'.coverage')
            tape.append(tf,sorted(ticks));tape.append(cf,sorted(spans))
            facts.append(dict(Symbol=symbol,Side=side,CompleteSpans=len(spans),DistinctTicks=len(ticks)))
        records.append(dict(Index=index,PacketsReconciled=len(packets),PlainSha256=receipt['sealed']['plainSha256'],Materialized=facts))
    return records

def settle(work):
    prepared,root,registry,old_dp,dp,after,requests,roster,original_records=restore(work);OUT.mkdir()
    _,plan=collector.plan()
    need(plan['ParentStudy']==STUDY and plan['PriorRun']==RUN and plan['PriorRegistrySha256']==sha(registry) and
        plan['OriginalDemandSha256']==sha(old_dp) and plan['ResidualDemandSha256']==sha(dp) and
        [g for part in plan['Partitions'] for g in part]==requests,'COMMON_RESIDUAL_PLAN_BINDING')
    verified=[read(p) for p in sorted(Path('remaining-verified-all').glob('*/verified.json'))]
    need(len(verified)==len(plan['Partitions']) and {r['Index'] for r in verified}==set(range(len(plan['Partitions']))) and
        all(r['RunId']==os.environ['GITHUB_RUN_ID'] and r['PlanSha256']==sha(collector.PLAN/'plan.json') and
            r['Orders']==0 and not r['CloudActivated'] for r in verified),'COMMON_RESIDUAL_VERIFIED_PARTITIONS')
    raw=new_raw_readback(root,plan,verified)
    merged=work/'extended-registry.json';count=0
    with registry.open('rb') as inp,merged.open('wb') as out:
        remaining=registry.stat().st_size-3
        while remaining:
            chunk=inp.read(min(1024*1024,remaining));need(bool(chunk),'COMMON_RESIDUAL_REGISTRY_STREAM');out.write(chunk);remaining-=len(chunk)
        need(inp.read()==b']}\n','COMMON_RESIDUAL_REGISTRY_ENVELOPE')
        for rec in sorted(verified,key=lambda x:x['Index']):
            for row in rec['Rows']:out.write(b',');out.write(exact_json(row).encode());count+=1
        out.write(b']}\n')
    official=sum(r['PacketsReconciled'] for r in verified)
    write(OUT/'raw-readback-receipt.json',dict(Study=STUDY,OriginalReadbacks=original_records,NewReadbacks=raw,OriginalRoster=roster,
        OriginalRegistrySha256=sha(registry),ExtendedRegistrySha256=sha(merged),AdditionalPrefixes=count,OfficialRequests=official,Orders=0,CloudActivated=False))
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode();results=[];env=target.env()
    for item in prepared:
        stress,i,study,run=item['Stress'],item['Index'],item['Study'],item['Run'];report=item['Report'];raw=item['Raw'];prior=item['Prior']
        wanted=[n for n,b in item['Books'].items() if b['Result']['UnknownEquityClocks']>0]
        if wanted:
            cipher=work/f'cipher-S{stress}-{i}';verified_download(item['Protected'],run,item['ProtectedSha'],cipher)
            files=parent.manifest(cipher,key,run,study,raw)
            need(files['result.json']['Sha256']==sha(report) and files['registered-plan.json']['Sha256']==raw['ProtocolSha256'],'COMMON_RESIDUAL_ORIGINAL_PARITY')
        for name,b in item['Books'].items():
            if name not in wanted:
                results.append(dict(Scenario=stress,SourceStudy=study,Id=name,PreviouslyRecovered=0,AdditionalRecovered=0,Remaining=0));continue
            relative='checkpoints/TERMINAL/'+name+'.json'
            cp=work/f'checkpoint-S{stress}-{i}-{name}.json';frozen.decrypt_file(files[relative],cipher,cp,key,str(run))
            out=OUT/f'S{stress}-{i}-{name}-equity.json'
            subprocess.run(['dotnet',REPLAY,'--owner-frozen-held-equity',str(root/'source.json'),str(root/'verified-protection'),
                str(merged),str(cp),str(report),name,str(out)],env=env,check=True)
            v=read(out);old=read(prior/f'{i}-{name}-equity.json')
            a={x['At']:(x['EquityEur'],x['UsedMarginEur']) for x in old['Changes']}
            c={x['At']:(x['EquityEur'],x['UsedMarginEur']) for x in v['Changes']}
            need(all(v[k]==old[k] for k in ('OriginalReportSha256','CheckpointSha256','EventChainHash','CashEur','UnknownBefore')) and
                v['CheckpointSha256']==files[relative]['Sha256']==sha(cp) and v['RegistrySha256']==sha(merged) and
                all(c.get(t)==value for t,value in a.items()) and v['NewAdmissions']==v['OriginalPoliciesReplayed']==v['Orders']==0 and
                not v['CloudActivated'] and v['RecoveredEquityPoints']+v['UnknownAfter']==v['UnknownBefore'],'COMMON_RESIDUAL_NO_LOST_RECOVERY')
            results.append(dict(Scenario=stress,SourceStudy=study,Id=name,PreviouslyRecovered=len(a),
                AdditionalRecovered=len(c)-len(a),Remaining=v['UnknownAfter']))
            cp.unlink();gc.collect()
            print('COMMON_RESIDUAL_ADDITIONAL',stress,name,len(c)-len(a),flush=True)
    need(len(results)==30 and sum(x['PreviouslyRecovered'] for x in results)==606 and
        sum(x['AdditionalRecovered']+x['Remaining'] for x in results)==953,'COMMON_RESIDUAL_FINAL_SCOPE')
    write(OUT/'summary.json',dict(Study=STUDY,ParentRun=RUN,Books=30,PreviousRecovered=606,PreviousRemaining=953,
        AdditionalEquityRecovered=sum(x['AdditionalRecovered'] for x in results),RemainingEquity=sum(x['Remaining'] for x in results),
        PriorRegistrySha256=sha(registry),ExtendedRegistrySha256=sha(merged),DistinctSymbolClocks=328,
        OfficialRequests=official,NewVerifiedPrefixes=count,IncompleteSideWindows=sum(not g['Complete'] for rec in verified for g in rec['Coverage']),
        Results=results,OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False,ContinuousDrawdownCertified=False,IndependentConfirmation=False))

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','settle']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='prepare':prepare(v.work)
    elif v.stage=='settle':settle(v.work)
