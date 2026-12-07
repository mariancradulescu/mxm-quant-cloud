"""Recover omitted original source scope; run new native funded PRR1 comparisons.
No network broker access. The public reports expose only provenance and counts.
"""
import argparse,hashlib,json,os,subprocess
from collections import defaultdict
from pathlib import Path
from . import owner_estate_recovery as estate
from . import source_history_universe as src
from . import owner_estate_complete_sources as complete
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody import unseal_new
from .custody_new import derive_recipient
from .verified_research_cache import sha,seal_files
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .decode import need,decode_bars
from .guard import require_read_only_request
from .ctrader_proto import OpenApiMessages_pb2 as m,OpenApiModelMessages_pb2 as e
REG=Path('research/supplemental_estate_prr1_eca1_qpi1_1.json')
OUT=Path('supplemental-estate-public')
def check():
    p=read(REG)
    need(p['Study']=='SUPPLEMENTAL_ESTATE_PRR1_ECA1_QPI1_1' and set(p['Originals'])=={'PRR1','ECA1','QPI1'} and
        p['CapitalEur']==300 and p['CommonBookEvaluations']==len(p['Policies'])*len(p['Modes'])==20 and
        p['ProtectiveCeilingsUnchanged'] and p['Orders']==p['SourceBrokerRequests']==0 and not p['CloudActivated'],'SUPPLEMENTAL_REGISTRATION')
    return p
def load(spec,work,key):
    work.mkdir(mode=0o700)
    verified_download(spec['Public'],spec['Run'],spec['PublicZip'],work/'public')
    verified_download(spec['Protected'],spec['Run'],spec['ProtectedZip'],work/'protected')
    public=work/'public'/spec['PublicFile'];cipher=work/'protected'/spec['CipherFile']
    need(sha(public)==spec['PublicJson'] and sha(cipher)==spec['CipherSha'],'SUPPLEMENTAL_ORIGINAL_SHA')
    raw=unseal_new(cipher.read_bytes(),key,str(spec['Run']))
    need(hashlib.sha256(raw).hexdigest()==spec['PlainSha'],'SUPPLEMENTAL_PLAIN_SHA')
    return read(public),raw
def verified_packets(records):
    account=None;roster={};packets=[]
    for rec in records:
        q=src.decode(rec['requestType'],rec['request']);r=src.decode(rec['responseType'],rec['response'])
        require_read_only_request(q)
        if account is None:account=q.ctidTraderAccountId
        need(src.original_account(account) and q.ctidTraderAccountId==r.ctidTraderAccountId==account and r.IsInitialized(),'SUPPLEMENTAL_PACKET_ACCOUNT')
        if isinstance(r,m.ProtoOASymbolsListRes):
            roster.update({x.symbolId:x.symbolName for x in r.symbol})
        packets.append((q,r))
    return packets,roster
def save(root,name,rows,origin):
    normalized,quality=estate.merge_series(rows)
    need(all(x['CloseAt']-x['OpenAt']==300000 and x['Low']>0 and x['Low']<=min(x['Open'],x['Close'])<=max(x['Open'],x['Close'])<=x['High'] and x['TickVolume']>=0 for x in normalized),'SUPPLEMENTAL_BAR_GEOMETRY')
    estate.save_series(root,name,'M5',normalized,origin)
    return dict(Rows=len(normalized),FirstOpen=normalized[0]['OpenAt'] if normalized else None,
        LastClose=normalized[-1]['CloseAt'] if normalized else None,Quarantine=quality)
def restore(work):
    p=check();work.mkdir(mode=0o700,parents=True);OUT.mkdir()
    root=work/'estate';root.mkdir();key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode();proof={}
    verified_download(p['PriorPreparedPublic'],p['PriorPreparedRun'],p['PriorPreparedPublicSha256'],work/'prior')
    previous=read(work/'prior/recovered-estate-manifest.json');prior={x['Symbol'] for x in previous}
    for name,spec in p['Originals'].items():
        public,raw=load(spec,work/name,key)
        obj=json.loads(raw)
        counts={}
        if name=='PRR1':
            need(obj['SourceLabel']=='ORIGINAL_PEPPERSTONE_PRR1_APRIL_2026' and public['SourceSha256']==spec['PlainSha'] and
                public['CiphertextSha256']==spec['CipherSha'] and public['ProtocolSha256']==sha(Path(spec['Protocol'])) and
                public['OriginalPepperstoneAccountAuthenticated'] and public['OrdersSubmitted']==0 and not public['CloudActivated'],'SUPPLEMENTAL_PRR1_BINDING')
            need(sorted(x['Symbol'] for x in obj['Bars'])==spec['Symbols'] and len(obj['Marks'])==public['OriginalBidAskAsOfMarks'],'SUPPLEMENTAL_PRR1_COUNTS')
            for rows in obj['Bars']:
                symbol=rows['Symbol'];need(len(rows['M5'])==public['OriginalBarsBySymbol'][symbol],'SUPPLEMENTAL_PRR1_BARS')
                counts[symbol]=save(root,symbol,rows['M5'],name)
            (work/'source.json').write_bytes(raw)
            detail=dict(OriginalRequests=public['PostAuthenticationReadOnlyRequests'],ExecutableGridMarks=len(obj['Marks']),
                RawPacketVerification=False,SourceType='ORIGINAL_NATIVE_TAPE_HASH_BOUND_TO_AUTHENTIC_PUBLIC_RECEIPT')
        elif name=='ECA1':
            need(obj['schema']=='MXM_ECA1_PRIVATE_ORIGINAL_BROKER_RESEARCH_SOURCE' and obj['run']==str(spec['Run']) and
                obj['accountOriginalPepperstoneEurVerified'] and public['originalRun']==spec['Run'] and
                public['originalPlaintextSourceSha256']==spec['PlainSha'] and public['originalEncryptedSourceSha256']==spec['CipherSha'] and
                public['protocolSha256']==sha(Path(spec['Protocol'])),'SUPPLEMENTAL_ECA1_BINDING')
            packets,roster=verified_packets(obj['sourceOriginalRequests'])
            need(len(packets)==obj['sourceRequests']==public['originalReadOnlyRequestsAfterAuthentication'],'SUPPLEMENTAL_ECA1_REQUESTS')
            from .eca1_index_etf_cash_open import NY
            from datetime import datetime
            rows=defaultdict(list);seen=set()
            for q,r in packets:
                if not isinstance(q,m.ProtoOAGetTrendbarsReq):continue
                symbol=roster[q.symbolId];need(symbol in spec['Symbols'] and q.period==e.M5,'SUPPLEMENTAL_ECA1_SYMBOL')
                day=datetime.fromtimestamp(q.fromTimestamp/1000,NY).date().isoformat()
                need((symbol,day) not in seen,'SUPPLEMENTAL_ECA1_DUPLICATE_REQUEST');seen.add((symbol,day))
                original=obj['originalDecodedSource']['dates'][day]['bars'][symbol]
                if isinstance(r,m.ProtoOAGetTrendbarsRes) and not r.hasMore:
                    need(r.period==e.M5 and (not r.HasField('symbolId') or r.symbolId==q.symbolId),'SUPPLEMENTAL_ECA1_BAR_IDENTITY')
                    decoded=decode_bars(r.trendbar,q.fromTimestamp-600000,q.toTimestamp+600000,5)
                    need(decoded==original,'SUPPLEMENTAL_ECA1_RAW_BAR_PARITY')
                    # Only bars fully closed within requested historical interval.
                    rows[symbol].extend(x for x in decoded if q.fromTimestamp<=x[0] and x[1]<=q.toTimestamp)
                else:need(original is None,'SUPPLEMENTAL_ECA1_MISSING_PARITY')
            need(len(seen)==len(obj['originalDecodedSource']['dates'])*len(spec['Symbols']),'SUPPLEMENTAL_ECA1_ALL_DAYS')
            for symbol,values in rows.items():
                normalized=complete.declared_period_rows(values,'M5')
                counts[symbol]=save(root,symbol,normalized,name)
            detail=dict(OriginalRequests=len(packets),RawPacketVerification=True,OriginalDays=len(obj['originalDecodedSource']['dates']),
                SourceType='AUTHENTIC_RAW_BAR_PACKETS_AND_SPARSE_QUOTE_EVENTS_NOT_CONTINUOUS_EXECUTION')
        else:
            need(obj['classification']=='ORIGINAL_PEPPERSTONE_QPI1_PROTECTED_TICK_EVENTS' and obj['run']==str(spec['Run']) and
                public['sourceRun']==spec['Run'] and public['cipherSha256']==spec['CipherSha'] and public['plainSha256']==spec['PlainSha'] and
                public['protocolSha256']==sha(Path(spec['Protocol'])),'SUPPLEMENTAL_QPI1_BINDING')
            packets,roster=verified_packets(obj['rawAuthenticatedReadOnlyMessages'])
            need(len(packets)==obj['requestCount']==public['readOnlyRequests'],'SUPPLEMENTAL_QPI1_REQUESTS')
            from .decode import decode_side
            ticks={}
            for q,r in packets:
                if not isinstance(q,m.ProtoOAGetTickDataReq):continue
                symbol=roster[q.symbolId];need(symbol in spec['Symbols'],'SUPPLEMENTAL_QPI1_SYMBOL')
                k=(symbol,q.fromTimestamp,q.toTimestamp,q.type);need(k not in ticks,'SUPPLEMENTAL_QPI1_DUPLICATE')
                ticks[k]=decode_side(r.tickData,q.fromTimestamp,q.toTimestamp) if isinstance(r,m.ProtoOAGetTickDataRes) and not r.hasMore else []
            observations=0;events=0
            for symbol,obs in obj['targets'].items():
                need(symbol in spec['Symbols'],'SUPPLEMENTAL_QPI1_TARGET')
                for o in obs:
                    t=o['decision']
                    for field,lo,hi in [('before',t-620000,t),('after',t,t+1860000)]:
                        for i,side in enumerate((e.BID,e.ASK)):
                            k=(symbol,lo,hi,side);need(k in ticks and ticks.pop(k)==o[field][i],'SUPPLEMENTAL_QPI1_TICK_PARITY')
                            events+=len(o[field][i])
                    observations+=1
            need(not ticks,'SUPPLEMENTAL_QPI1_ALL_REQUESTS')
            detail=dict(OriginalRequests=len(packets),RawPacketVerification=True,Observations=observations,QuoteEvents=events,
                SourceType='AUTHENTIC_QUOTE_EVENTS_NOT_EXECUTABLE_FILLS')
        proof[name]=dict(Original=spec,Series=counts,**detail)
        del raw,obj,public
    added=sorted({symbol for x in proof.values() for symbol,v in x['Series'].items() if v['Rows']}-prior)
    need({'US2000','SPY.US','QQQ.US'}<=set(added),'SUPPLEMENTAL_NEW_MARKET_COVERAGE')
    report=dict(Study=p['Study'],PriorPreparedRun=p['PriorPreparedRun'],PriorInformationalMarkets=len(prior),
        NewInformationalMarkets=added,UnionInformationalMarkets=len(prior|set(added)),Originals=proof,
        SourceSha256=sha(work/'source.json'),RegistrationSha256=sha(REG),SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        FullHistoricalFinancialCoverage=False,OriginalResultsChanged=False)
    write(OUT/'source-receipt.json',report);write(work/'provenance.json',report)
    public_key,_=derive_recipient(key)
    seal_files([(work/'source.json','source.json'),(work/'provenance.json','provenance.json')]+[(f,'estate/'+f.name) for f in sorted(root.iterdir())],
        'supplemental-estate-sealed',public_key,os.environ['GITHUB_RUN_ID'],p['Study'],report['SourceSha256'])
def evaluate(work):
    p=check();receipt=read(OUT/'source-receipt.json')
    need(sha(work/'source.json')==receipt['SourceSha256'],'SUPPLEMENTAL_NATIVE_INPUT_SHA')
    result=OUT/'prr1-lifecycle-result.json'
    subprocess.run(['dotnet','src/Mxm.Replay/bin/Release/net10.0/Mxm.Replay.dll',str(work/'source.json'),str(result),'--native-prr1-lifecycle-recovery'],check=True)
    r=read(result)
    need(r['Study']==p['NativeStudy'] and r['SourceSha256']==receipt['SourceSha256'] and
        r['CommonBookEvaluations']==20 and r['Orders']==0 and not r['CloudActivated'] and
        [(x['Policy'],x['Mode']) for x in r['Results']]==[(a,b) for a in p['Policies'] for b in p['Modes']],'SUPPLEMENTAL_NATIVE_COMPARISON')
    original=read(work/'PRR1/public'/p['Originals']['PRR1']['PublicFile'])
    control=r['Results'][0]['Receipt'];baseline=original['Receipt']
    fields=['CompletedModelRoundTrips','ModelClosedCentralNetEur','ModelClosedAdverseNetEur','OpenModelPositions','PendingModelRequests']
    parity={k:control[k]==baseline[k] for k in fields}
    write(OUT/'native-binding.json',dict(SourceSha256=receipt['SourceSha256'],OriginalComparatorParity=parity,
        OriginalComparatorChanged=not all(parity.values()),ResultSha256=sha(result),EconomicPromotion=False,Orders=0,CloudActivated=False))
if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('stage',choices=['check','restore','evaluate']);parser.add_argument('--work',type=Path);a=parser.parse_args()
    if a.stage=='check':check()
    elif a.stage=='restore':restore(a.work)
    else:evaluate(a.work)
