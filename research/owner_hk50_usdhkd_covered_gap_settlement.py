"""HK50 frozen rollover recovery via incremental USDHKD official tick coverage.

Only the existing two-hour valuation bound at the one residual charge clock.
Reuse verified raw tapes, positive latest prefixes and complete no-quote
receipts; collect only uncovered side intervals. Native settlement never runs
a policy, changes the original source bytes or claims executable liquidity.
"""
import argparse, hashlib, os, struct, subprocess, time
from pathlib import Path
from decimal import Decimal as D
from .decode import need
from .merge_eur_scenarios import read, exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_range_hk50_targeted_recovery as target
from . import owner_covered_pair_rollover_restatement as previous
from . import owner_eer1_source as eer
from . import source_history_universe as src
from . import owner_eur_rollover_continuity as roll
from .owner_estate_compact_observer_resume import StreamJson
from .owner_pav1_market_time import REPLAY
from .owner_eur_archive_funding_2 import plan_ids
from .custody_new import checked_public
from .owner_readonly_auth import authenticate
from .p05_safe_transport import P05ReadOnlyTransport
from .ctrader_proto import OpenApiModelMessages_pb2 as e

STUDY='OWNER_HK50_USDHKD_COVERED_GAP_SETTLEMENT_1'
AT=1795644000000
LO=AT-7200000
SYMBOL='USDHKD'
SIDES=('BID','ASK')
PRIOR=(15571782628,46811052939,'e86555d29ecf84021a9f4f01b1d543e7e058654e4161b16a77d4f0559ca450d0')
PLAN=Path('hk50-gap-plan')
CAP=Path('hk50-gap-protected')
OUT=Path('hk50-gap-public')

def paths(tape,side,lane):
    prefix=hashlib.sha256(SYMBOL.encode()).hexdigest()+'-'+side.lower()+'-'+lane
    return tape/(prefix+'.ticks'),tape/(prefix+'.coverage')

def pairs(path):
    if not path.exists():return
    with path.open('rb') as f:
        while chunk:=f.read(262144):
            need(len(chunk)%16==0,'HK50_TAPE_RECORD_LENGTH')
            yield from struct.iter_unpack('<qq',chunk)

def append(path,rows):
    if not rows:return
    with path.open('ab') as f:
        for a,b in rows:f.write(struct.pack('<qq',a,b))

def spans(tape,side):
    return [(max(a,LO),min(b,AT)) for lane in ('full-session','eer1')
        for a,b in pairs(paths(tape,side,lane)[1]) if a<=AT and b>=LO]

def check():
    need(target.subtract(1,10,[(3,4),(5,7),(9,20)])==[(1,2),(8,8)],'HK50_SUBTRACT')
    need(AT-LO==7200000,'HK50_EXISTING_VALUATION_BOUND')

def registry_restore(work):
    root,registry,prior,groups,report,window=target.original(work)
    verified_download(*previous.VERIFIED,work/'targeted-verified')
    v=read(work/'targeted-verified/verified.json')
    verified_download(*previous.PLAN,work/'targeted-plan')
    need(str(v['RunId'])==str(previous.RUN) and v['PlanSha256']==sha(work/'targeted-plan/plan.json') and
         v['PacketsReconciled']==2 and v['Orders']==0 and len(v['Rows'])==4,'HK50_TARGETED_REGISTRY_BINDING')
    merged=work/'targeted-registry.json'
    with registry.open('rb') as inp,merged.open('xb') as out:
        remaining=registry.stat().st_size-3
        while remaining:
            b=inp.read(min(1024*1024,remaining));need(bool(b),'HK50_REGISTRY_STREAM');out.write(b);remaining-=len(b)
        need(inp.read()==b']}\n','HK50_REGISTRY_ENVELOPE')
        for row in v['Rows']:out.write(b',');out.write(exact_json(row).encode())
        out.write(b']}\n')
    need(sha(merged)==previous.REGISTRY,'HK50_PREVIOUS_EXACT_REGISTRY')
    verified_download(*PRIOR,work/'previous-settlement')
    old=read(work/'previous-settlement/funding-restatement.json')
    residue=read(work/'previous-settlement/funding-restatement.json.residual.json')
    need(old['SourceSha256']==sha(root/'source.json') and old['RegistrySha256']==sha(merged) and old['Windows']==1 and
        old['ConditionallyResolved']==0 and old['Rows'][0]['OriginalReportSha256']==sha(report) and
        len(residue['Rows'])==1 and residue['Rows'][0]['Symbol']=='HK50','HK50_ORIGINAL_RESIDUAL_BINDING')
    charge=next(x for x in residue['Rows'][0]['ChargeEvidence'] if x['At']==AT)
    usd=next(x for x in charge['Components']['Symbols'] if x['Symbol']==SYMBOL)
    need(charge['HasBid'] and not charge['HasConversion'] and
        all(not x['MarketTimeSupported'] for x in usd['Sides']),'HK50_ORIGINAL_FX_GAP')
    return root,merged,report,v

def reuse(root,registry,coverage):
    tape=root/'verified-protection';data={side:dict(Ticks=[],Spans=[]) for side in SIDES}
    class Bounded(StreamJson):
        def fill(self):
            chunk=self.stream.read(16384)
            if not chunk:self.eof=True
            else:self.buffer+=chunk
    with registry.open(encoding='utf-8') as f:
        j=Bounded(f);j.consume('{');need(j.value()=='Rows','HK50_REGISTRY_ROWS');j.consume(':')
        for row in j.array():
            if row['Symbol']!=SYMBOL or row['Side'] not in SIDES:continue
            w=row['Witness'];a=w['At'];b=w['SearchThrough']
            if a>AT or b<LO:continue
            need(w['Status']=='AUTHENTIC_LATEST_PREFIX' and w['SearchFrom']<=a<=b and
                w['PrefixNewestFirst'] and w['LeadingTimestampComplete'],'HK50_REUSED_PREFIX')
            raw=D(w['Price'])*100000
            need(raw>0 and raw==raw.to_integral_value(),'HK50_REUSED_RAW_PRICE')
            data[row['Side']]['Ticks'].append((a,int(raw)))
            data[row['Side']]['Spans'].append((a,b))
        j.consume('}');need(j.peek()=='','HK50_REGISTRY_TAIL')
    for c in coverage:
        if c['Symbol']==SYMBOL and c['Side'] in SIDES and c['Complete'] and c['AuthenticAbsence'] and c['From']<=AT and c['Through']>=LO:
            data[c['Side']]['Spans'].append((c['From'],c['Through']))
    facts=[]
    for side in SIDES:
        tf,cf=paths(tape,side,'eer1');x=data[side]
        # Distinct price conflicts remain distinct raw rows; native tape checks
        # them at the latest timestamp. Never infer absence from lost records.
        before=spans(tape,side)
        append(tf,sorted(set(x['Ticks'])));append(cf,sorted(set(x['Spans'])))
        facts.append(dict(Side=side,PriorRawCoverage=[list(x) for x in before],ReusedPositiveWitnesses=len(set(x['Ticks'])),
            ReusedCoverageSpans=len(set(x['Spans'])),TickFileSha256=sha(tf) if tf.exists() else None,
            CoverageFileSha256=sha(cf) if cf.exists() else None))
    return facts

def restate(root,registry,report,work,out):
    rp=work/'funding-reports.json'
    if not rp.exists():write(rp,[str(report)])
    env=target.env();env['MXM_ECONOMIC_FROZEN_PRIOR_CLOSED_ROLLOVER']='1'
    subprocess.run(['dotnet',REPLAY,'--owner-estate-funding-restatement',str(root/'source.json'),
        str(root/'verified-protection'),str(registry),str(rp),str(out)],env=env,check=True)
    r=read(out);need(r['SourceSha256']==sha(root/'source.json') and r['RegistrySha256']==previous.REGISTRY and r['Windows']==1 and
        r['Rows'][0]['OriginalReportSha256']==sha(report) and r['Orders']==0 and not r['HistoricalTariffCertified'],'HK50_RESTATEMENT_IDENTITY')
    return r

def restore_and_plan(work,output):
    root,reg,report,v=registry_restore(work)
    coverage=read(work/'prior/coverage.json')+v['Coverage']
    facts=reuse(root,reg,coverage)
    result=restate(root,reg,report,work,output)
    groups=[]
    if result['ConditionallyResolved']==0:
        residue=read(str(output)+'.residual.json')
        charge=next(x for x in residue['Rows'][0]['ChargeEvidence'] if x['At']==AT)
        leg=next(x for x in charge['Components']['Symbols'] if x['Symbol']==SYMBOL)
        for side in SIDES:
            status=next(x for x in leg['Sides'] if x['Side']==side)
            if status['MarketTimeSupported']:continue
            # Existing verified coverage (including complete absences) is not
            # recollected. Positive prefix spans were actually added to tape.
            known=spans(root/'verified-protection',side)
            for c in coverage:
                if c['Symbol']!=SYMBOL or c['Side']!=side:continue
                if c['Mode']=='CLOSED_PREFIX':
                    # Prefix search is not full-window coverage: only its verified absence or the actual positive prefix span can be reused.
                    if c['Complete'] and c['AuthenticAbsence']:known.append((c['From'],c['Through']))
                    continue
                for a,b in target.subtract(c['From'],c['Through'],c['MissingWindows']):
                    if a<=AT and b>=LO:known.append((a,b))
            for a,b in target.subtract(LO,AT,known):
                groups.append(dict(Symbol=SYMBOL,Side=side,From=a,Through=b))
    need(len(groups)<=64 and all(LO<=g['From']<=g['Through']<=AT for g in groups),'HK50_BOUNDED_INCREMENT')
    plan=dict(Study=STUDY,RunId=os.environ['GITHUB_RUN_ID'],At=AT,From=LO,Targets=groups,
        SourceSha256=sha(root/'source.json'),RegistrySha256=sha(reg),OriginalReportSha256=sha(report),
        PriorArtifact=PRIOR[0],PreviouslyResolved=result['ConditionallyResolved'],ReusedCoverage=facts,
        Orders=0,CloudActivated=False,OriginalPoliciesReplayed=0)
    return root,reg,report,plan

def prepare(work):
    PLAN.mkdir()
    _,_,_,p=restore_and_plan(work,PLAN/'before.json')
    write(PLAN/'plan.json',p);print('HK50_NEW_UNCOVERED_INTERVALS',len(p['Targets']),flush=True)

def checked_plan():
    p=read(PLAN/'plan.json')
    need(p['Study']==STUDY and p['RunId']==os.environ['GITHUB_RUN_ID'] and p['At']==AT and p['From']==LO and p['Orders']==0 and
        len(p['Targets'])<=64 and all(g['Symbol']==SYMBOL and g['Side'] in SIDES and LO<=g['From']<=g['Through']<=AT for g in p['Targets']),
        'HK50_CAPTURE_PLAN_BINDING')
    for side in SIDES:
        ranges=sorted((g['From'],g['Through']) for g in p['Targets'] if g['Side']==side)
        need(all(ranges[i-1][1]<ranges[i][0] for i in range(1,len(ranges))),'HK50_NONOVERLAPPING_TARGETS')
    return p

def collect(journal,account,p):
    ids=plan_ids(dict(Targets=[dict(Symbol=SYMBOL)]));budget=[512];rows=[]
    for g in p['Targets']:
        ticks,leaves=roll.tick_window(journal.query,account,ids[SYMBOL],e.BID if g['Side']=='BID' else e.ASK,
            g['From'],g['Through'],budget)
        rows.append(dict(Target=g,Ticks=[list(x) for x in ticks],Leaves=leaves))
    return rows

def capture():
    p=checked_plan();rid=os.environ['GITHUB_RUN_ID'];rows=[];packets=[]
    need(os.environ['GITHUB_EVENT_NAME']=='push' and os.environ['GITHUB_REF']=='refs/heads/main' and os.environ['GITHUB_RUN_ATTEMPT']=='1','HK50_READONLY_CONTEXT')
    if p['Targets']:
        t=P05ReadOnlyTransport(response_timeout=20)
        try:
            account=authenticate(t);need(src.original_account(account),'HK50_ORIGINAL_ACCOUNT')
            src.MAX_REQUESTS=512;journal=src.Journal(t,account);journal.deadline=time.monotonic()+900
            rows=collect(journal,account,p);packets=journal.packets
        finally:t.close()
    CAP.mkdir()
    seal=eer.seal(CAP/'packets.sealed',dict(RunId=rid,PlanSha256=sha(PLAN/'plan.json'),Rows=rows,Packets=packets),
        checked_public(Path('new-recipient-output'),rid),rid)
    write(CAP/'receipt.json',dict(Seal=seal,Requests=len(packets),Orders=0,CloudActivated=False))

def verify(work):
    p=checked_plan();rid=os.environ['GITHUB_RUN_ID'];receipt=read(CAP/'receipt.json')
    raw=eer.unpack(CAP,receipt['Seal'],os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode(),rid)
    need(raw['RunId']==rid and raw['PlanSha256']==sha(PLAN/'plan.json'),'HK50_CAPTURE_RECEIPT')
    packets=raw['Packets'];rows=[]
    if packets:
        account=src.decode(packets[0]['reqType'],packets[0]['req']).ctidTraderAccountId
        need(src.original_account(account),'HK50_READBACK_ACCOUNT')
        journal=src.ReadbackJournal(packets);rows=collect(journal,account,p)
        need(journal.index==len(packets)==receipt['Requests'],'HK50_PACKET_PARITY')
    else:need(not p['Targets'] and receipt['Requests']==0,'HK50_EMPTY_CAPTURE')
    need(rows==raw['Rows'],'HK50_EXACT_READBACK')
    OUT.mkdir()
    root,reg,report,again=restore_and_plan(work,OUT/'before.json')
    need(again==p,'HK50_REPRODUCED_PLAN')
    tape=root/'verified-protection';new=[]
    for x in rows:
        g=x['Target'];tf,cf=paths(tape,g['Side'],'eer1')
        complete=[(a,b) for a,b,status,_,_ in x['Leaves'] if status in ('VERIFIED_COMPLETE_PAGE','PROVIDER_NO_QUOTES')]
        need(all(g['From']<=a<=b<=g['Through'] for a,b in complete) and
            all(any(a<=t<=b for a,b in complete) for t,_ in x['Ticks']),'HK50_TICK_PAGE_BINDING')
        append(tf,[tuple(t) for t in x['Ticks']]);append(cf,complete)
        new.append(dict(Target=g,VerifiedTicks=len(x['Ticks']),CompleteIntervals=complete,
            MissingIntervals=target.subtract(g['From'],g['Through'],complete),TickFileSha256=sha(tf) if tf.exists() else None,
            CoverageFileSha256=sha(cf) if cf.exists() else None))
    after=restate(root,reg,report,work,OUT/'after.json')
    need(after['ConditionallyResolved']>=p['PreviouslyResolved'],'HK50_NO_LOSS_OF_EXISTING_SETTLEMENT')
    write(OUT/'summary.json',dict(Study=STUDY,Plan=p,SourceBrokerRequests=len(packets),PacketsReconciled=len(packets),
        VerifiedNewEvidence=new,PreviouslyResolved=p['PreviouslyResolved'],ConditionallyResolved=after['ConditionallyResolved'],
        OriginalPoliciesReplayed=0,HistoricalTariffCertified=False,ExecutableLiquidityCertified=False,Orders=0,CloudActivated=False))
    print('HK50_CONDITIONAL_SETTLEMENT',after['ConditionallyResolved'],flush=True)

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','capture','verify']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='prepare':prepare(v.work)
    elif v.stage=='capture':capture()
    elif v.stage=='verify':verify(v.work)
