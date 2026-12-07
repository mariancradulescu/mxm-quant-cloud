"""Authenticate and reuse BCF1 H1 history; no additional broker reads."""
import argparse,json,os,subprocess
from collections import defaultdict
from pathlib import Path
from . import bcf1_source as b
from . import owner_estate_recovery as estate
from . import owner_estate_complete_sources as complete
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody import unseal_new
from .custody_new import derive_recipient
from .verified_research_cache import sha,seal_files
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .ctrader_proto import OpenApiMessages_pb2 as m
from .decode import need,decode_bars
REG=Path('research/bcf1_curve_price_recovery_1.json')
OUT=Path('bcf1-curve-public')
def check():
    p=read(REG)
    need(p['Study']=='BCF1_CURVE_PRICE_RECOVERY_1' and p['OriginRun']==42377775316 and
        p['Symbols']==b.p_read()['instruments'] and p['HorizonsHours']==[1,3] and
        p['Methods']==['CASH','OWN_MOMENTUM','OTHER_MOMENTUM','RELATIVE_CONVERGENCE','CAUSAL_RIDGE'] and
        p['Orders']==p['SourceBrokerRequests']==0 and not p['CloudActivated'] and
        not p['PortfolioEvaluated'] and not p['IndependentConfirmation'],'BCF1_CURVE_REGISTRATION')
    return p
def restore(work):
    p=check();work.mkdir(mode=0o700,parents=True);OUT.mkdir()
    verified_download(p['PublicArtifact'],p['OriginRun'],p['PublicArchiveSha256'],work/'public')
    verified_download(p['ProtectedArtifact'],p['OriginRun'],p['ProtectedArchiveSha256'],work/'protected')
    public=work/'public/bcf1.public.json';cipher=work/'protected/source.envelope.json'
    need(sha(public)==p['PublicJsonSha256'] and sha(cipher)==p['CipherSha256'] and sha(b.P)==p['ProtocolSha256'],'BCF1_CURVE_SHA')
    receipt=read(work/'protected/receipt.public.json')
    run=str(p['OriginRun']);key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    need(receipt['runId']==run and receipt['protocolSha256']==p['ProtocolSha256'] and receipt['ciphertextSha256']==p['CipherSha256'] and receipt['complete'] and receipt['ordersSubmitted']==0,'BCF1_CURVE_RECEIPT')
    raw=json.loads(unseal_new(cipher.read_bytes(),key,run))
    need(raw['schema']==b.SCHEMA and raw['runId']==run and raw['protocolSha256']==p['ProtocolSha256'],'BCF1_CURVE_DECRYPTED_BINDING')
    result=b.reconstruct(raw['raw'],b.p_read())
    result.update(sourceRunId=p['OriginRun'],sourceEncryptedCiphertextSha256=p['CipherSha256'],protocolSha256=p['ProtocolSha256'],rawReadbackComplete=True)
    # Original readback uses floating spread statistics; compare its exact JSON
    # decoding rather than Decimal-to-binary-float equality.
    need(result==json.loads(public.read_bytes()),'BCF1_CURVE_ORIGINAL_READBACK_PARITY')
    pairs=b.wire_pairs(raw['raw']);roster={x.symbolId:x.symbolName for x in pairs[2][1].symbol}
    rows=defaultdict(list)
    for q,r in pairs:
        if not isinstance(q,m.ProtoOAGetTrendbarsReq):continue
        need(not r.hasMore and roster[q.symbolId] in p['Symbols'],'BCF1_CURVE_BAR_BINDING')
        for row in decode_bars(r.trendbar,q.fromTimestamp-b.H,q.toTimestamp+b.H,60):
            if q.fromTimestamp<=row[0] and row[1]<=q.toTimestamp:rows[roster[q.symbolId]].append(row)
    root=work/'estate';root.mkdir();counts={};markets=[]
    for symbol in p['Symbols']:
        normalized,quality=estate.merge_series(complete.declared_period_rows(rows[symbol],'H1'))
        historical=sum(x['CloseAt']<=p['HistoricalEnd'] for x in normalized)
        new=sum(x['OpenAt']>=p['HistoricalEnd'] for x in normalized)
        need(historical==result['historicalH1TimestampCountBySymbol'][symbol] and new==result['newChronologicalH1TimestampCountBySymbol'][symbol],'BCF1_CURVE_COUNT_PARITY')
        counts[symbol]=dict(Historical=historical,LaterExposed=new,Quarantine=quality)
        estate.save_series(root,symbol,'H1',normalized,'BCF1-'+run)
        markets.append(dict(Symbol=symbol,Bars=normalized))
    # Native input uses the whole restored history. Both periods are exposed
    # development here, never independent promotion evidence.
    write(work/'source.json',dict(Registration=p,Markets=markets))
    report=dict(Study=p['Study'],SourceRun=p['OriginRun'],OriginalReceiptParity=True,SourceRequests=165,
        SourceSha256=sha(work/'source.json'),RegistrationSha256=sha(REG),Series=counts,
        OriginalQuoteCoverage=result['quoteCostObservations'],HistoricalCostsCertified=False,
        IndependentConfirmation=False,SourceBrokerRequests=0,Orders=0,CloudActivated=False)
    write(OUT/'source-receipt.json',report)
    pub,_=derive_recipient(key)
    seal_files([(work/'source.json','source.json')]+[(f,'estate/'+f.name) for f in root.iterdir()],
        'bcf1-curve-sealed',pub,os.environ['GITHUB_RUN_ID'],p['Study'],report['SourceSha256'])
def evaluate(work):
    receipt=read(OUT/'source-receipt.json');need(sha(work/'source.json')==receipt['SourceSha256'],'BCF1_CURVE_NATIVE_SHA')
    result=OUT/'curve-price-result.json'
    subprocess.run(['dotnet','src/Mxm.PathResearch/bin/Release/net10.0/Mxm.PathResearch.dll','--bcf1-curve-price',str(work/'source.json'),str(result)],check=True)
    r=read(result);need(r['Study']==check()['Study'] and r['SourceSha256']==receipt['SourceSha256'] and r['Orders']==0 and not r['CloudActivated'] and not r['PortfolioEvaluated'],'BCF1_CURVE_NATIVE_RESULT')
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','restore','evaluate']);a.add_argument('--work',type=Path);p=a.parse_args()
    if p.stage=='check':check()
    elif p.stage=='restore':restore(p.work)
    else:evaluate(p.work)
