"""Quarantined historical context preparation; never fit, score or publish outcomes."""
import argparse,calendar,os,time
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
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
REG=Path('research/confirmation_context_preparation_1.json')
SNAPSHOT=Path('research/confirmation_exposure_snapshot_20261201.json')
PRIVATE=Path('confirmation-context-protected');PUBLIC=Path('confirmation-context-public')
def windows():
    result=[]
    for i in range(12):
        month=(9+i)%12+1;year=2024+(9+i)//12
        start=datetime(year,month,1,tzinfo=timezone.utc)
        end=datetime(year+month//12,month%12+1,1,tzinfo=timezone.utc)
        day=1+(calendar.WEDNESDAY-calendar.weekday(year,month,1))%7
        probe=datetime(year,month,day,15,tzinfo=timezone.utc)
        result.append((int(start.timestamp()*1000),int(end.timestamp()*1000),int(probe.timestamp()*1000)))
    return result
def check():
    p=read(REG);old=read(Path('research/independent_source_readiness_1.json'));snapshot=read(SNAPSHOT)
    universe=read(Path('research/pav1_market_time_fx_1.json'))['Instruments']
    need(p['Study']=='OWNER_CONFIRMATION_CONTEXT_PREPARATION_1' and len(p['Symbols'])==len(set(p['Symbols']))==13 and
        set(old['Symbols'])<set(p['Symbols'])<=set(universe) and p['ExposureSnapshotSha256']==sha(SNAPSHOT) and
        snapshot['IndependentConfirmationMonthsCertified']==0 and snapshot['UnresolvedDateScopeEntries']==188 and
        p['FromMs']==windows()[0][0] and p['UntilMs']==windows()[-1][1] and p['BarPeriod']=='H1' and
        p['TickProbeMinutes']==1 and p['ProbeRule']=='FIRST_WEDNESDAY_15_00_UTC' and p['Orders']==0 and
        not p['CloudActivated'] and p['OutcomesScored']==0 and not p['IndependentConfirmationCertified'],
        'CONFIRMATION_CONTEXT_REGISTRATION')
    # This candidate lies outside the current *declared* research union. A
    # missing declaration and source-only probes still do not prove independence.
    need(all(p['UntilMs']<=r['FromMs'] or p['FromMs']>=r['UntilMs'] for r in snapshot['ProtectedCalendarUnion']),
        'CONFIRMATION_CONTEXT_KNOWN_RESEARCH_OVERLAP')
    return p
def collect(j,account,p):
    response,_,status=j.query(m.ProtoOASymbolsListReq(ctidTraderAccountId=account,includeArchivedSymbols=True))
    roster=response.symbol if src.matching(response,m.ProtoOASymbolsListRes,account) else []
    rows=[]
    for name in p['Symbols']:
        exact=[s for s in roster if s.symbolName==name]
        for lo,hi,probe in windows():
            row=dict(Symbol=name,From=lo,Until=hi,TickFrom=probe,TickUntil=probe+60_000)
            if len(exact)!=1:
                rows.append(dict(row,BarStatus='EXACT_OFFICIAL_SYMBOL_UNRESOLVED',BidStatus='NOT_REQUESTED',AskStatus='NOT_REQUESTED'));continue
            sid=exact[0].symbolId
            bars,_,state=j.query(m.ProtoOAGetTrendbarsReq(ctidTraderAccountId=account,symbolId=sid,period=e.H1,
                fromTimestamp=lo,toTimestamp=hi-1))
            bs=classify(bars,m.ProtoOAGetTrendbarsRes,account,state);row['BarStatus']=bs
            if bs=='COMPLETE_RESPONSE':
                need(bars.period==e.H1 and (not bars.HasField('symbolId') or bars.symbolId==sid),'CONFIRMATION_CONTEXT_BAR_IDENTITY')
                decoded=decode_bars(bars.trendbar,lo-3_600_000,hi,60)
                clocks=[(b[0],b[1]) for b in decoded if b[0]>=lo and b[1]<=hi]
                need(clocks==sorted(set(clocks)),'CONFIRMATION_CONTEXT_CLOSED_CLOCKS')
                row.update(ClosedH1Bars=len(clocks),FirstOpenAt=clocks[0][0] if clocks else None,LastCloseAt=clocks[-1][1] if clocks else None)
            for side,label in ((e.BID,'Bid'),(e.ASK,'Ask')):
                ticks,_,state=j.query(m.ProtoOAGetTickDataReq(ctidTraderAccountId=account,symbolId=sid,type=side,
                    fromTimestamp=probe,toTimestamp=probe+60_000))
                ts=classify(ticks,m.ProtoOAGetTickDataRes,account,state);row[label+'Status']=ts
                row[label+'Records']=len(ticks.tickData) if ts=='COMPLETE_RESPONSE' else None
            rows.append(row)
    need(len(rows)==156,'CONFIRMATION_CONTEXT_WINDOW_COUNT');return rows
def capture():
    p=check();need(os.environ['GITHUB_EVENT_NAME']=='push' and os.environ['GITHUB_REF']=='refs/heads/main' and
        os.environ['GITHUB_RUN_ATTEMPT']=='1','CONFIRMATION_CONTEXT_OWNER_EVENT')
    run=os.environ['GITHUB_RUN_ID'];recipient=checked_public(Path('new-recipient-output'),run)
    transport=P05ReadOnlyTransport(response_timeout=20);journal=None;rows=[];failure=None
    try:
        account=authenticate(transport);need(src.original_account(account),'CONFIRMATION_CONTEXT_ORIGINAL_ACCOUNT')
        journal=src.Journal(transport,account);journal.deadline=time.monotonic()+2400
        rows=collect(journal,account,p)
    except Exception as exc:failure=type(exc).__name__
    finally:transport.close()
    need(journal is not None,'CONFIRMATION_CONTEXT_AUTHENTICATION_INCOMPLETE')
    PRIVATE.mkdir();seal=custody.seal(PRIVATE/'context-packets.sealed',dict(Study=p['Study'],RunId=run,
        RegistrationSha256=sha(REG),ExposureSnapshotSha256=sha(SNAPSHOT),Rows=rows,Packets=journal.packets,
        CaptureComplete=failure is None,LocalFailureClass=failure,OutcomesScored=0,Orders=0,CloudActivated=False),recipient,run)
    write(PRIVATE/'receipt.json',dict(Study=p['Study'],RunId=run,RegistrationSha256=sha(REG),
        ExposureSnapshotSha256=sha(SNAPSHOT),Sealed=seal,Requests=len(journal.packets),CaptureComplete=failure is None,
        Orders=0,CloudActivated=False))
    need(failure is None,'CONFIRMATION_CONTEXT_INCOMPLETE_PACKETS_PRESERVED')
def verify():
    p=check();run=os.environ['GITHUB_RUN_ID'];receipt=read(PRIVATE/'receipt.json')
    payload=custody.unpack(PRIVATE,receipt['Sealed'],os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode(),run)
    need(payload['RunId']==receipt['RunId']==run and payload['Study']==p['Study'] and
        payload['RegistrationSha256']==receipt['RegistrationSha256']==sha(REG) and
        payload['ExposureSnapshotSha256']==receipt['ExposureSnapshotSha256']==sha(SNAPSHOT) and
        payload['CaptureComplete'] and receipt['CaptureComplete'] and
        payload['OutcomesScored']==payload['Orders']==receipt['Orders']==0 and
        not payload['CloudActivated'] and not receipt['CloudActivated'],'CONFIRMATION_CONTEXT_CUSTODY')
    packets=payload['Packets'];need(bool(packets),'CONFIRMATION_CONTEXT_PACKETS')
    account=src.decode(packets[0]['reqType'],packets[0]['req']).ctidTraderAccountId
    need(src.original_account(account),'CONFIRMATION_CONTEXT_READBACK_ACCOUNT')
    journal=src.ReadbackJournal(packets);rows=collect(journal,account,p)
    need(rows==payload['Rows'] and journal.index==len(packets)==receipt['Requests'],'CONFIRMATION_CONTEXT_PACKET_PARITY')
    by=[dict(Symbol=s,MonthsWithClosedH1=sum(r['Symbol']==s and (r.get('ClosedH1Bars') or 0)>0 for r in rows),
        ClosedH1Bars=sum(r.get('ClosedH1Bars',0) for r in rows if r['Symbol']==s),
        TwoSidedProbeWindows=sum(r['Symbol']==s and (r.get('BidRecords') or 0)>0 and (r.get('AskRecords') or 0)>0 for r in rows)) for s in p['Symbols']]
    PUBLIC.mkdir();write(PUBLIC/'summary.json',dict(Study=p['Study'],RunId=run,RegistrationSha256=sha(REG),
        ExposureSnapshotSha256=sha(SNAPSHOT),SourceCipherSha256=receipt['Sealed']['cipherSha256'],SourcePlainSha256=receipt['Sealed']['plainSha256'],
        VerifiedPackets=len(packets),Instruments=len(by),MonthlyWindows=len(rows),Symbols=by,Rows=rows,
        GlobalExposureUnresolvedEntries=188,PriceOutcomesPublished=False,OutcomesScored=0,
        AnnualExecutionCoverageCertified=False,IndependentConfirmationCertified=False,ContinuousCoverageCertified=False,
        HistoricalTariffsCertified=False,Orders=0,CloudActivated=False))
    print('CONFIRMATION_CONTEXT_VERIFIED',len(packets),'SYMBOLS',len(by),'CLOSED_H1',sum(x['ClosedH1Bars'] for x in by),flush=True)
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','capture','verify']);v=a.parse_args();check()
    if v.stage=='capture':capture()
    elif v.stage=='verify':verify()
