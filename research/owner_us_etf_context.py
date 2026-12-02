"""Official read-only ETF price context, exactly bounded to exposed development.
Preserve partial/uncollected status. No order, tick or margin request.
"""
import argparse,os,time
from datetime import datetime,timezone
from pathlib import Path
from .ctrader_proto import OpenApiMessages_pb2 as m,OpenApiModelMessages_pb2 as e
from . import source_history_universe as src
from . import owner_eer1_source as custody
from .owner_confirmation_readiness import classify
from .owner_readonly_auth import authenticate
from .p05_safe_transport import P05ReadOnlyTransport
from .custody_new import checked_public
from .decode import need,decode_bars
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
import hashlib
REG=Path('research/us_etf_exposed_context_1.json')
PRIVATE=Path('us-etf-context-protected');PUBLIC=Path('us-etf-context-public')
DAY=86400000
def stamp(s):return int(datetime.fromisoformat(s).replace(tzinfo=timezone.utc).timestamp()*1000)
def windows(p):
    lo,hi=stamp(p['From']),stamp(p['UntilExclusive'])
    return [(t,min(t+7*DAY,hi)) for t in range(lo,hi,7*DAY)]
def check():
    p=read(REG)
    need(p['Study']=='OWNER_US_ETF_EXPOSED_CONTEXT_1' and p['Symbols']==['QQQ.US','SPY.US'] and
        p['Timeframes']==['H1','M15'] and p['From']=='2026-10-26' and p['UntilExclusive']=='2026-11-26' and
        p['WindowDays']==7 and p['Exposure']=='EXPOSED_DEVELOPMENT_ONLY' and len(windows(p))==5 and
        p['Orders']==0 and not p['CloudActivated'] and not p['IndependentConfirmationCertified'],'ETF_CONTEXT_SCOPE')
    return p
def collect(j,account,p):
    resp,_,state=j.query(m.ProtoOASymbolsListReq(ctidTraderAccountId=account,includeArchivedSymbols=True))
    roster=resp.symbol if src.matching(resp,m.ProtoOASymbolsListRes,account) else []
    report=[];series={}
    for name in p['Symbols']:
        exact=[s for s in roster if s.symbolName==name]
        for tf in p['Timeframes']:
            period=getattr(e,tf);width=src.PERIODS[tf];bars=[]
            for lo,hi in windows(p):
                row=dict(Symbol=name,Timeframe=tf,From=lo,UntilExclusive=hi)
                if len(exact)!=1:
                    report.append(dict(row,Status='EXACT_OFFICIAL_SYMBOL_UNRESOLVED',ClosedBars=0));continue
                sid=exact[0].symbolId
                b,_,status=j.query(m.ProtoOAGetTrendbarsReq(ctidTraderAccountId=account,symbolId=sid,period=period,fromTimestamp=lo,toTimestamp=hi-1))
                state=classify(b,m.ProtoOAGetTrendbarsRes,account,status);closed=[]
                if state in ('COMPLETE_RESPONSE','TRUNCATED','COMPLETENESS_UNWITNESSED'):
                    need(b.period==period and (not b.HasField('symbolId') or b.symbolId==sid),'ETF_CONTEXT_BAR_IDENTITY')
                    closed=[x for x in decode_bars(b.trendbar,lo-width*60000,hi,width) if x[0]>=lo and x[1]<=hi]
                report.append(dict(row,Status=state,ClosedBars=len(closed)))
                bars.extend(closed)
            need([x[0] for x in bars]==sorted(set(x[0] for x in bars)),'ETF_CONTEXT_NONOVERLAP')
            series[name+'/'+tf]=bars
    need(len(report)==20,'ETF_CONTEXT_WINDOW_INVENTORY')
    return report,series
def capture():
    p=check();need(os.environ['GITHUB_EVENT_NAME']=='push' and os.environ['GITHUB_REF']=='refs/heads/main' and
        os.environ['GITHUB_RUN_ATTEMPT']=='1','ETF_CONTEXT_OWNER_EVENT')
    rid=os.environ['GITHUB_RUN_ID'];recipient=checked_public(Path('new-recipient-output'),rid)
    transport=P05ReadOnlyTransport(response_timeout=20)
    try:
        account=authenticate(transport);need(src.original_account(account),'ETF_CONTEXT_ORIGINAL_ACCOUNT')
        src.MAX_REQUESTS=32;j=src.Journal(transport,account);j.deadline=time.monotonic()+600
        rows,series=collect(j,account,p)
    finally:transport.close()
    PRIVATE.mkdir()
    seal=custody.seal(PRIVATE/'context-packets.sealed',dict(Study=p['Study'],RunId=rid,RegistrationSha256=sha(REG),
        Rows=rows,Series=series,Packets=j.packets,Orders=0,CloudActivated=False),recipient,rid)
    write(PRIVATE/'receipt.json',dict(Study=p['Study'],RunId=rid,RegistrationSha256=sha(REG),Sealed=seal,Requests=len(j.packets),Orders=0,CloudActivated=False))
def verify():
    p=check();rid=os.environ['GITHUB_RUN_ID'];rec=read(PRIVATE/'receipt.json')
    payload=custody.unpack(PRIVATE,rec['Sealed'],os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode(),rid)
    need(payload['RunId']==rec['RunId']==rid and payload['Study']==p['Study'] and
        payload['RegistrationSha256']==rec['RegistrationSha256']==sha(REG) and payload['Orders']==rec['Orders']==0 and
        not payload['CloudActivated'] and not rec['CloudActivated'],'ETF_CONTEXT_CUSTODY')
    packets=payload['Packets'];need(bool(packets),'ETF_CONTEXT_PACKETS')
    account=src.decode(packets[0]['reqType'],packets[0]['req']).ctidTraderAccountId
    need(src.original_account(account),'ETF_CONTEXT_READBACK_ACCOUNT')
    j=src.ReadbackJournal(packets);rows,series=collect(j,account,p)
    need(rows==payload['Rows'] and series==payload['Series'] and j.index==len(packets)==rec['Requests'],'ETF_CONTEXT_PACKET_PARITY')
    PUBLIC.mkdir();facts=[dict(Symbol=k.split('/')[0],Timeframe=k.split('/')[1],Rows=len(v),
        CanonicalSha256=hashlib.sha256(exact_json(v).encode()).hexdigest(),FirstOpenAt=v[0][0] if v else None,
        LastCloseAt=v[-1][1] if v else None) for k,v in sorted(series.items())]
    write(PUBLIC/'summary.json',dict(Study=p['Study'],RunId=rid,RegistrationSha256=sha(REG),VerifiedPackets=len(packets),
        SourceCipherSha256=rec['Sealed']['cipherSha256'],SourcePlainSha256=rec['Sealed']['plainSha256'],
        Rows=rows,Series=facts,TotalClosedBars=sum(x['Rows'] for x in facts),
        CompleteResponseWindows=sum(x['Status']=='COMPLETE_RESPONSE' for x in rows),PriceDataProtected=True,
        ExecutabilityCertified=False,IndependentConfirmationCertified=False,Orders=0,CloudActivated=False))
    print('ETF_CONTEXT_VERIFIED',len(packets),sum(x['Rows'] for x in facts),flush=True)
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','capture','verify']);v=a.parse_args();check()
    if v.stage=='capture':capture()
    elif v.stage=='verify':verify()
