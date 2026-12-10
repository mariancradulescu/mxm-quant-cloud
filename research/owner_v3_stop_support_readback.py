"""Reconstruct native stop-support at four exact residual entry/fill clocks.

Original per-call receipts are not invented. This observer uses authenticated
original witnesses and actual conserved fill operands, without a policy replay.
"""
import argparse,hashlib,json,os,subprocess,zipfile
from pathlib import Path,PurePosixPath
from . import owner_v3_stop_reserve_exact_readback as base
from . import owner_native_combined_frozen_capital as combined
from . import owner_terminal_ciphertext_custody as remote
from .bounded_evidence_custody import validate_zip
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need

REG=Path('ops/v3-stop-support-projection-readback-20261210.json')
HOST=Path('research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll')
CODE={
    'src/Mxm.Core/NativeAdaptiveQuoteContext.cs':'71a2d3fcce5593d5075dcfcc69a9af16d8b434d2',
    'src/Mxm.Core/NativeExecutableEconomics.cs':'a5a36459cd7717a847aef11fef2c5127d1cc4a43',
    'src/Mxm.Core/NativeFundedLedger.cs':'4b754f68e64a1df148226bbaaeb29de542c6dddc',
    'src/Mxm.Core/NativeRemainingActionEconomics.cs':'6f4942f3689a6b0a952c55948a6be5936dc7d5a6',
    'src/Mxm.Replay/IntegratedEconomicReplay.V3StopReserveEvidence.cs':'49ac7ea50fe4d3eab23941513f9c54b5e35e51a5'}

def check():
    p=read(REG);base.check();old=combined.check()
    need(p['Study']=='OWNER_V3_EXACT_RESIDUAL_STOP_SUPPORT_1' and p['OriginalStopReserveRun']==base.PINS['Run'] and
        p['OriginalWitnessRun']==old['OriginalRun'] and p['OriginalWitnessArtifact']==old['OriginalArtifact'] and
        p['OriginalWitnessArchiveSha256']==old['OriginalZipSha256'] and p['NativeGitBlobs']==CODE and
        p['ExpectedResidualAppearances']==2 and p['ExpectedClockCases']==4 and
        p['PolicyEvaluations']==p['SourceBrokerRequests']==p['Orders']==0 and not p['CloudActivated'],
        'STOP_SUPPORT_REGISTRATION')
    for path,expected in CODE.items():
        raw=Path(path).read_bytes()
        need(hashlib.sha1(b'blob '+str(len(raw)).encode()+b'\0'+raw).hexdigest()==expected,'STOP_SUPPORT_UNCHANGED_NATIVE_CODE')
    return p

def prepare(work):
    check();base.prepare(work);p=combined.check()
    run=remote.api(f"actions/runs/{p['OriginalRun']}");a=remote.api(f"actions/artifacts/{p['OriginalArtifact']}")
    need(run['head_sha']==p['OriginalRevision'] and run['conclusion']=='success' and
        a['workflow_run']['id']==p['OriginalRun'] and a['size_in_bytes']==p['OriginalZipBytes'] and
        a['digest']=='sha256:'+p['OriginalZipSha256'] and not a['expired'],'STOP_SUPPORT_WITNESS_ORIGINAL')
    archive=work/'original-witnesses.zip'
    with archive.open('xb') as out:remote.gh(['api',f"repos/{remote.REPO}/actions/artifacts/{p['OriginalArtifact']}/zip"],out)
    need(archive.stat().st_size==p['OriginalZipBytes'] and sha(archive)==p['OriginalZipSha256'],'STOP_SUPPORT_ARCHIVE_SHA')
    folder=work/'stop-witnesses';folder.mkdir(mode=0o700)
    with zipfile.ZipFile(archive) as z:
        infos=validate_zip(z)
        need(len(infos)==p['OriginalMemberCount'] and z.read('revision.txt').decode().strip()==p['OriginalRevision'],
            'STOP_SUPPORT_ORIGINAL_MEMBER_ROSTER')
        listed={}
        for line in z.read('SHA256SUMS').decode().splitlines():
            digest,name=line.split(None,1);name=name.lstrip('*').removeprefix('./')
            need(name not in listed and len(digest)==64,'STOP_SUPPORT_COMPLETE_HASH_ROSTER');listed[name]=digest
        need(set(listed)==set(infos)-{'SHA256SUMS'},'STOP_SUPPORT_ALL_HASHED_MEMBERS')
        for name in infos:
            if name!='summary.json' and not (PurePosixPath(name).name.startswith('stop-witnesses-') and name.endswith('.json')):continue
            data=z.read(name);need(hashlib.sha256(data).hexdigest()==listed[name],'STOP_SUPPORT_MEMBER_SHA')
            target=folder/name;target.parent.mkdir(parents=True,exist_ok=True);target.write_bytes(data)
    archive.unlink()

def witness_rows(folder,label):
    rows=[];names=set()
    for part in read(folder/label/'stop-witnesses-index.json'):
        name=part['File'];need('/' not in name and name not in names,'STOP_SUPPORT_SHARD_PATH');names.add(name)
        path=folder/label/name;need(sha(path)==part['Sha256'],'STOP_SUPPORT_SHARD_SHA')
        values=read(path);need(len(values)==part['Rows'],'STOP_SUPPORT_SHARD_ROWS');rows.extend(values)
    return rows

def cases(book,label,cost):
    result=[]
    for segment in book['ExposureSegments']:
        if segment['FinalOverrunEur']<=0:continue
        receipt=segment['Receipt'];pid=receipt['PositionId']
        fills=[x for x in book['Fills'] if x['Id']==pid and x['Kind']=='OPEN_FILL']
        need(len(fills)==1 and receipt['ReferenceBasis']=='ENTRY_LIFETIME' and receipt['ResidualLifetimeNetAtFillEur']==0,
            'STOP_SUPPORT_RESIDUAL_ENTRY_BASIS')
        fill=fills[0];quote=fill['Quote']
        need(fill['At']==quote['At']==receipt['From'] and fill['Units']==receipt['ClosedUnits'] and
            fill['At']>fill['RequestedAt'],'STOP_SUPPORT_ACTUAL_FILL_BINDING')
        for role,at,mark in [('ENTRY_DECISION_FIT_ONLY',fill['RequestedAt'],None),
            ('ENTRY_FILL_EXACT_PROJECTION',fill['At'],quote)]:
            result.append(dict(Identity=label+'/'+str(cost)+'/'+base.norm(pid)+'/'+role,Source=label,
                Symbol=quote['Symbol'],Side=fill['Side'],Cost=cost,At=at,Role=role,EntryAt=fill['At'],Units=fill['Units'],
                EntryPrice=fill['Price'],Stop=fill['Stop'],StoredReserve=receipt['ReserveEur'],FillQuote=mark))
    return result

def evaluate(work):
    p=check();need(not any(os.environ.get(k) for k in (*base.residual.DENIED,'GH_TOKEN','R3_CUSTODY_PRIVATE_KEY_PEM')),
        'STOP_SUPPORT_CREDENTIAL_FREE')
    need(sha(work/'new/raw.zip')==base.PINS['RawSha'],'STOP_SUPPORT_RAW_BOOK_IDENTITY')
    summary=read(work/'new/public/summary.json');frozen=read(work/'stop-witnesses/summary.json');sources=[];demands=[]
    with zipfile.ZipFile(work/'new/raw.zip') as archive:
        need(archive.testzip() is None and len(archive.namelist())==len(set(archive.namelist())),'STOP_SUPPORT_BOOK_CRC')
        for source in summary['Reports']:
            label=source['Source'];identity=source['SourceSha256']
            original=next(x for x in frozen['Sources'] if x['Source']==label)
            need(original['SourceSha256']==identity==source['StopReserveEvidence']['SourceSha256'],'STOP_SUPPORT_SOURCE_IDENTITY')
            rows=witness_rows(work/'stop-witnesses',label)
            need(len(rows)==source['StopReserveEvidence']['WitnessRows'],'STOP_SUPPORT_ORIGINAL_WITNESS_COUNT')
            sources.append(dict(Label=label,Identity=identity,Witnesses=rows))
            for c in source['Comparisons']:
                cost=c['Cost'];book=base.original.load(archive,f'{label}/book-V3_JOINT_STOP_RESERVE-S{cost}.json',c['BookSha256'])
                observed=cases(book,label,cost)
                need(len(observed)==2*c['RiskOverruns'],'STOP_SUPPORT_RESIDUAL_ROSTER');demands.extend(observed)
    need(len(demands)==p['ExpectedClockCases'],'STOP_SUPPORT_EXACT_CLOCK_CASES')
    source=work/'stop-support-input.json';write(source,dict(Sources=sources,Cases=demands))
    target=work/'stop-support-result.json'
    subprocess.run(['dotnet',str(HOST.resolve()),'--stop-support-readback',str(source),str(target)],check=True)
    native=read(target);need(native['InputSha256']==sha(source) and len(native['Reports'])==len(demands) and
        native['PolicyEvaluations']==native['SourceBrokerRequests']==native['Orders']==0 and not native['CloudActivated'],
        'STOP_SUPPORT_NATIVE_READBACK_IDENTITY')
    base.OUT.mkdir(exist_ok=True)
    write(base.OUT/'readback.json',dict(Study=p['Study'],OriginalStopReserveRun=base.PINS['Run'],
        OriginalWitnessArchiveSha256=p['OriginalWitnessArchiveSha256'],NativeGitBlobs=CODE,Native=native,
        SourcePricesPublished=False,OriginalPerCallReceiptsRecovered=False,FullPerCallCoverageCertified=False,
        PolicyEvaluations=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,ContinuousDrawdownCertified=False,
        Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA']))

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args()
    if v.stage=='check':check()
    else:globals()[v.stage](v.work)
