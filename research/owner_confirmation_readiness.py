"""Original account archive readiness only; no model, return, price or outcome is published."""
import argparse,calendar,os,time
from datetime import datetime,timezone
from pathlib import Path
from .ctrader_proto import OpenApiMessages_pb2 as m,OpenApiModelMessages_pb2 as e
from .decode import need,decode_bars
from . import source_history_universe as src
from . import owner_eer1_source as custody
from .owner_readonly_auth import authenticate
from .p05_safe_transport import P05ReadOnlyTransport
from .custody_new import checked_public
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
REG=Path('research/independent_source_readiness_1.json')
PRIVATE=Path('confirmation-readiness-protected')
PUBLIC=Path('confirmation-readiness-public')
SYMBOLS=['EURUSD','US500','XAUUSD','BTCUSD','AAPL.US','SpotBrent']
def dates():
    return [datetime(2024,month,1+(calendar.WEDNESDAY-calendar.weekday(2024,month,1))%7+7,15,tzinfo=timezone.utc) for month in range(1,13)]
def registered():
    p=read(REG);base=read(Path('research/pav1_market_time_fx_1.json'))
    need(p['Study']=='OWNER_INDEPENDENT_SOURCE_READINESS_1' and p['Symbols']==SYMBOLS and set(SYMBOLS)<=set(base['Instruments']) and
        p['Year']==2024 and p['WindowRule']=='SECOND_WEDNESDAY_15_00_UTC' and p['BarMinutes']==15 and p['TickMinutes']==1 and
        p['Exposure']=='UNKNOWN_TREAT_AS_EXPOSED_FOR_QUALIFICATION' and p['Orders']==0 and not p['CloudActivated'] and
        not p['IndependentConfirmationCertified'],'CONFIRMATION_READINESS_REGISTRATION')
    return p
def classify(resp,cls,account,status):
    if resp is None:return status
    if src.matching(resp,cls,account):
        if not resp.HasField('hasMore'):return 'COMPLETENESS_UNWITNESSED'
        return 'TRUNCATED' if resp.hasMore else 'COMPLETE_RESPONSE'
    if src.matching(resp,m.ProtoOAErrorRes,account) and resp.errorCode=='NO_QUOTES':return 'PROVIDER_NO_QUOTES'
    return 'OTHER_UNVERIFIED_PROVIDER_RESPONSE'
def collect(j,account,p):
    resp,_,state=j.query(m.ProtoOASymbolsListReq(ctidTraderAccountId=account,includeArchivedSymbols=True))
    roster=resp.symbol if src.matching(resp,m.ProtoOASymbolsListRes,account) else []
    rows=[]
    for name in p['Symbols']:
        exact=[x for x in roster if x.symbolName==name]
        for day in dates():
            at=int(day.timestamp()*1000);end=at+15*60_000
            record=dict(Symbol=name,Date=day.date().isoformat(),From=at,BarThrough=end,TickThrough=at+60_000)
            if len(exact)!=1:
                reason='ROSTER_NOT_VERIFIED' if not src.matching(resp,m.ProtoOASymbolsListRes,account) else 'EXACT_NAME_NOT_UNIQUE_OR_ABSENT'
                rows.append(dict(record,BarStatus=reason,BidStatus=reason,AskStatus=reason));continue
            sid=exact[0].symbolId
            b,_,s=j.query(m.ProtoOAGetTrendbarsReq(ctidTraderAccountId=account,symbolId=sid,period=e.M5,fromTimestamp=at,toTimestamp=end))
            bs=classify(b,m.ProtoOAGetTrendbarsRes,account,s);count=None
            if bs=='COMPLETE_RESPONSE':
                need(b.period==e.M5 and (not b.HasField('symbolId') or b.symbolId==sid),'CONFIRMATION_READINESS_BAR_IDENTITY')
                bars=decode_bars(b.trendbar,at-300_000,end,5)
                count=sum(x[0]>=at and x[1]<=end for x in bars)
            record.update(BarStatus=bs,CompletedM5Count=count)
            for side,label in [(e.BID,'Bid'),(e.ASK,'Ask')]:
                t,_,s=j.query(m.ProtoOAGetTickDataReq(ctidTraderAccountId=account,symbolId=sid,type=side,fromTimestamp=at,toTimestamp=at+60_000))
                ts=classify(t,m.ProtoOAGetTickDataRes,account,s)
                record[label+'Status']=ts
                record[label+'Records']=len(t.tickData) if ts=='COMPLETE_RESPONSE' else None
            rows.append(record)
    need(len(rows)==72,'CONFIRMATION_READINESS_SCOPE')
    return rows
def check():
    registered();ds=dates()
    assert len(ds)==12 and all(x.weekday()==calendar.WEDNESDAY and 8<=x.day<=14 and x.hour==15 for x in ds)
def capture():
    p=registered()
    need(os.environ['GITHUB_EVENT_NAME']=='push' and os.environ['GITHUB_REF']=='refs/heads/main' and os.environ['GITHUB_RUN_ATTEMPT']=='1','CONFIRMATION_READINESS_OWNER_CONTEXT')
    rid=os.environ['GITHUB_RUN_ID'];recipient=checked_public(Path('new-recipient-output'),rid)
    t=P05ReadOnlyTransport(response_timeout=20)
    try:
        account=authenticate(t);need(src.original_account(account),'CONFIRMATION_READINESS_ORIGINAL_ACCOUNT')
        src.MAX_REQUESTS=220;j=src.Journal(t,account);j.deadline=time.monotonic()+1800
        rows=collect(j,account,p)
    finally:t.close()
    PRIVATE.mkdir()
    ref=custody.seal(PRIVATE/'packets.sealed',dict(Study=p['Study'],RunId=rid,RegistrationSha256=sha(REG),Rows=rows,Packets=j.packets,
        Orders=0,CloudActivated=False,OutcomesScored=0),recipient,rid)
    write(PRIVATE/'receipt.json',dict(Study=p['Study'],RunId=rid,RegistrationSha256=sha(REG),Sealed=ref,Requests=len(j.packets),Orders=0,CloudActivated=False))
def verify():
    p=registered();rid=os.environ['GITHUB_RUN_ID'];rec=read(PRIVATE/'receipt.json')
    payload=custody.unpack(PRIVATE,rec['Sealed'],os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode(),rid)
    need(rec['RunId']==payload['RunId']==rid and rec['RegistrationSha256']==payload['RegistrationSha256']==sha(REG) and
        payload['Study']==p['Study'] and payload['Orders']==payload['OutcomesScored']==0 and not payload['CloudActivated'],'CONFIRMATION_READINESS_CUSTODY_BINDING')
    packets=payload['Packets'];need(bool(packets),'CONFIRMATION_READINESS_PACKET_INVENTORY')
    account=src.decode(packets[0]['reqType'],packets[0]['req']).ctidTraderAccountId
    need(src.original_account(account),'CONFIRMATION_READINESS_READBACK_ACCOUNT')
    j=src.ReadbackJournal(packets);rows=collect(j,account,p)
    need(rows==payload['Rows'] and j.index==len(packets)==rec['Requests'],'CONFIRMATION_READINESS_PACKET_PARITY')
    PUBLIC.mkdir();complete=[x for x in rows if x.get('CompletedM5Count')==3 and (x.get('BidRecords') or 0)>0 and (x.get('AskRecords') or 0)>0]
    write(PUBLIC/'summary.json',dict(Study=p['Study'],RunId=rid,RegistrationSha256=sha(REG),VerifiedPacketCount=len(packets),SourceCipherSha256=rec['Sealed']['cipherSha256'],
        SourcePlainSha256=rec['Sealed']['plainSha256'],ProbeWindows=len(rows),ThreeCompletedBarsAndBothTickSides=len(complete),
        Rows=rows,FullYearCoverageCertified=False,ProjectWideExposureReconciled=False,IndependentConfirmationCertified=False,
        CurrentContractOrHistoricalTariffCertified=False,OutcomesScored=0,Orders=0,CloudActivated=False))
    print('CONFIRMATION_READINESS_VERIFIED',len(packets),'PROBE_WINDOWS',len(rows),'BARS_AND_TICK_SIDES',len(complete),flush=True)
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','capture','verify']);v=a.parse_args();check()
    if v.stage=='capture':capture()
    elif v.stage=='verify':verify()
