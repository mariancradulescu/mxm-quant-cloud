"""Conserve independent native observation/branch increments, never a lost result.

Source preparation and restore use the existing protected custody environment.
The long-lived .NET worker receives no credentials and loads the source once.
Every acknowledged output is sealed immediately; publication is a separate step.
"""
import argparse,hashlib,io,json,os,re,selectors,subprocess,tempfile,zipfile
from decimal import Decimal
from pathlib import Path
from . import owner_common_remaining_population as original
from . import owner_terminal_ciphertext_custody as remote
from .custody import seal_new,unseal_new
from .decode import need
from .verified_research_cache import sha
from .bounded_exact_json import dump as exact_dump

REG=Path('ops/common-book-remaining-incremental-20261210.json')
STUDY='OWNER_COMMON_BOOK_REMAINING_INCREMENTAL_1'
PUBLIC=Path('remaining-incremental-public');SEALED=Path('remaining-incremental-sealed')
SAFE=re.compile(r'(seed|branch)-(CENTRAL|ADVERSE)-[0-9]{6}\.json')

def native_fingerprint():
    paths=sorted(p for p in Path('src').rglob('*') if p.is_file() and p.suffix in ('.cs','.csproj') and
        not any(x in ('bin','obj') for x in p.parts))
    paths+=[Path('Directory.Build.props')]
    return hashlib.sha256(json.dumps([(str(p),sha(p)) for p in paths],separators=(',',':')).encode()).hexdigest()

def write(path,value):
    temporary=path.with_name(path.name+'.partial')
    with temporary.open('x') as out:
        exact_dump(value,out);out.write('\n');out.flush();os.fsync(out.fileno())
    os.replace(temporary,path)

def check():
    p=json.loads(REG.read_text());original.check()
    need(p['Study']==STUDY and p['SourceRegistration']==str(original.REG) and
        p['FailedOriginalRun']==48516796391 and p['LostOriginalResultRecovered'] is False and
        p['SeedFrameBudget']>0 and p['BranchFrameBudget']>0 and 2<=p['ConcurrentLimit']<=p['TotalDomainLimit'] and
        p['InitialCommonCapitalEur']==300 and p['CapitalResets']==p['Orders']==p['SourceBrokerRequests']==0 and
        not p['CloudActivated'] and not p['CurrentDecisionAuthorityTransferQualified'],'REMAINING_INCREMENTAL_REGISTRATION')
    return p

def authority():
    need(os.environ.get('GITHUB_REPOSITORY')==remote.REPO and os.environ.get('GITHUB_REF')=='refs/heads/main' and
        os.environ.get('GITHUB_ACTOR_ID')=='322088485' and os.environ.get('GITHUB_RUN_ATTEMPT')=='1' and
        os.environ.get('GITHUB_EVENT_NAME') in ('push','workflow_dispatch'),'REMAINING_INCREMENTAL_OWNER_MAIN')
    need(not any(os.environ.get(k) for k in ('R3_CTRADER_ACCESS_TOKEN','R3_CTRADER_REFRESH_TOKEN',
        'R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN','R3_CTRADER_CLI_PASSWORD','R3_CTRADER_OAUTH_PAIR_V1')),
        'REMAINING_INCREMENTAL_NO_BROKER_CONTEXT')

def prepare(work):
    p=check();authority()
    failed=remote.api(f"actions/runs/{p['FailedOriginalRun']}")
    artifacts=remote.api(f"actions/runs/{p['FailedOriginalRun']}/artifacts?per_page=100")
    need(failed['head_sha']=='f2897643b67c04e87a8ef55ac23dad21e72fa962' and failed['conclusion']=='failure' and
        failed['status']=='completed' and failed['run_attempt']==1 and artifacts['total_count']==len(artifacts['artifacts']) and
        not any(x['name'] in ('common-book-remaining-population','common-book-remaining-population-sealed') for x in artifacts['artifacts']),
        'REMAINING_INCREMENTAL_LOST_RESULT_NOT_CONSERVED')
    original.prepare_source(work,original.check())
    provenance=json.loads((work/'provenance.json').read_text())
    journal=dict(Study=STUDY,Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA'],
        InputSha256=sha(work/'source.json'),SourcePins=original.PINS,RegistrationSha256=sha(REG),
        NativeCodeSha256=native_fingerprint(),
        RecipientFingerprint=provenance['RecipientFingerprint'],Files=[],SeedHeads={},BranchHeads={},
        SeedGenerationComplete={},LostResultJustification=dict(Run=failed['id'],Revision=failed['head_sha'],
            Conclusion=failed['conclusion'],EconomicArtifactsPresent=False),Orders=0,SourceBrokerRequests=0,CloudActivated=False)
    write(work/'journal.json',journal)

def verify_journal(journal,work):
    need(journal['Study']==STUDY and journal['InputSha256']==sha(work/'source.json') and
        journal['NativeCodeSha256']==native_fingerprint() and
        journal['SourcePins']=={k:v for k,v in original.PINS.items()} and journal['Orders']==0 and
        journal['SourceBrokerRequests']==0 and not journal['CloudActivated'],'REMAINING_INCREMENTAL_JOURNAL_SOURCE')
    files=journal['Files'];need(len({x['Path'] for x in files})==len(files),'REMAINING_INCREMENTAL_UNIQUE_FILES')
    for row in files:
        need(SAFE.fullmatch(row['Path']) is not None and sha(work/row['Path'])==row['RawSha256'],
            'REMAINING_INCREMENTAL_EXACT_LOCAL_STATE')
    return {x['Path']:x for x in files}

def packed(raw):
    buffer=io.BytesIO()
    with zipfile.ZipFile(buffer,'w',compression=zipfile.ZIP_DEFLATED) as archive:archive.writestr('state.json',raw)
    return buffer.getvalue()

def unpacked(blob,expected_zip,expected_raw):
    need(hashlib.sha256(blob).hexdigest()==expected_zip,'REMAINING_INCREMENTAL_ZIP_HASH')
    with zipfile.ZipFile(io.BytesIO(blob)) as archive:
        need(archive.namelist()==['state.json'] and archive.testzip() is None,'REMAINING_INCREMENTAL_ZIP_CRC')
        raw=archive.read('state.json')
    need(hashlib.sha256(raw).hexdigest()==expected_raw,'REMAINING_INCREMENTAL_RAW_STATE_HASH')
    return raw

def read_line(worker,seconds):
    with selectors.DefaultSelector() as selector:
        selector.register(worker.stdout,selectors.EVENT_READ)
        need(bool(selector.select(seconds)),'REMAINING_INCREMENTAL_WORKER_DEADLINE')
        line=worker.stdout.readline()
    need(bool(line),'REMAINING_INCREMENTAL_WORKER_EXITED');return line.strip()

def next_request(journal,work,cost,phase,by,p):
    count=len(journal['Files']);stage='seeds' if phase=='seeds' else 'branches'
    result=dict(Stage=stage,CostScenario=cost,FrameBudget=p['SeedFrameBudget'] if phase=='seeds' else p['BranchFrameBudget'],
        Output=f"{'seed' if phase=='seeds' else 'branch'}-{cost}-{count:06d}.json",
        ConcurrentLimit=p['ConcurrentLimit'],TotalLimit=p['TotalDomainLimit'])
    if phase=='seeds':
        if journal['SeedGenerationComplete'].get(cost):return None,None
        previous=journal['SeedHeads'].get(cost)
        key=cost
    else:
        candidates=[]
        for row in journal['Files']:
            if row['Stage']!='seeds' or row['CostScenario']!=cost:continue
            native=json.loads((work/row['Path']).read_text())['Result']
            for i,offer in enumerate(native['Offers']):candidates.append((offer['Offer']['At'],offer['Offer']['Key'],row,i))
        for _,_,row,i in sorted(candidates,key=lambda x:(x[0],x[1])):
            key=row['RawSha256']+'/'+str(i);previous=journal['BranchHeads'].get(key)
            if previous and by[previous]['Complete']:continue
            result.update(Seed=row['Path'],SeedSha256=row['RawSha256'],OfferIndex=i);break
        else:return None,None
    if previous:result.update(Previous=previous,PreviousSha256=by[previous]['RawSha256'])
    return result,key

def step(work,cost,phase,slices):
    p=check();authority()
    need(not any(os.environ.get(k) for k in ('GH_TOKEN','R3_CUSTODY_PRIVATE_KEY_PEM')),'REMAINING_INCREMENTAL_CREDENTIAL_FREE_COMPUTE')
    journal=json.loads((work/'journal.json').read_text(),parse_float=Decimal);by=verify_journal(journal,work)
    SEALED.mkdir(exist_ok=True);PUBLIC.mkdir(exist_ok=True)
    env={k:os.environ[k] for k in ('PATH','HOME','DOTNET_ROOT','DOTNET_ROOT_X64','DOTNET_CLI_TELEMETRY_OPTOUT') if k in os.environ}
    completed=0
    with (work/'native-private.log').open('a') as logs:
        worker=subprocess.Popen(['dotnet',str(original.source.EVALUATOR.resolve()),'--common-book-remaining-work-server',
            str((work/'source.json').resolve()),str(work.resolve())],env=env,stdin=subprocess.PIPE,stdout=subprocess.PIPE,
            stderr=logs,text=True,bufsize=1)
        try:
            need(read_line(worker,600)=='REMAINING_WORK_SERVER_READY','REMAINING_INCREMENTAL_READY')
            for _ in range(slices):
                request,key=next_request(journal,work,cost,phase,by,p)
                if request is None:break
                path=work/request['Output'];intent=path.with_name(path.name+'.request')
                if intent.exists():need(json.loads(intent.read_text())==request,'REMAINING_INCREMENTAL_UNCERTAIN_REQUEST_CHANGED')
                else:write(intent,request)
                if path.exists():
                    # The native writer committed the complete file atomically
                    # before an ACK was lost. Adopt only that exact bound result.
                    native=json.loads(path.read_text(),parse_float=Decimal);result=native['Result']
                    need(native['InputSha256']==journal['InputSha256'] and native['Stage']==request['Stage'] and
                        native['CostScenario']==cost and native['PreviousSha256']==request.get('PreviousSha256') and
                        native['SeedSha256']==request.get('SeedSha256') and
                        native['OfferIndex']==request.get('OfferIndex',0),'REMAINING_INCREMENTAL_ORPHAN_BINDING')
                    ack=dict(Path=request['Output'],Sha256=sha(path),Complete=result['Complete'],
                        PilotBook=result.get('PilotBook'),
                        Status=('OBSERVATION_COMPLETE' if result['Complete'] else 'OBSERVATION_PREFIX_CONSERVED') if phase=='seeds' else result['Status'])
                else:
                    path.with_name(path.name+'.partial').unlink(missing_ok=True)
                    worker.stdin.write(json.dumps(request)+'\n');worker.stdin.flush()
                    ack=json.loads(read_line(worker,600),parse_float=Decimal)
                need(ack['Path']==request['Output'] and sha(path)==ack['Sha256'],'REMAINING_INCREMENTAL_NATIVE_ACK')
                raw=path.read_bytes();archive=packed(raw);cipher=seal_new(archive,(work/'recipient.pem').read_bytes(),os.environ['GITHUB_RUN_ID'])
                name=request['Output']+'.sealed';(SEALED/name).write_bytes(cipher)
                row=dict(Path=request['Output'],Stage=request['Stage'],CostScenario=cost,ContextRun=os.environ['GITHUB_RUN_ID'],
                    RawSha256=ack['Sha256'],PlainZipSha256=hashlib.sha256(archive).hexdigest(),SealedName=name,
                    SealedSha256=hashlib.sha256(cipher).hexdigest(),Bytes=len(cipher),Complete=ack['Complete'],Status=ack['Status'],
                    PreviousSha256=request.get('PreviousSha256'),SeedSha256=request.get('SeedSha256'),OfferIndex=request.get('OfferIndex'))
                if phase=='seeds':row['PilotBook']=ack['PilotBook']
                journal['Files'].append(row);by[row['Path']]=row
                journal['SeedHeads' if phase=='seeds' else 'BranchHeads'][key]=row['Path']
                if phase=='seeds':journal['SeedGenerationComplete'][cost]=ack['Complete']
                write(work/'journal.json',journal);completed+=1
                # The public manifest contains hashes/provenance only. Native
                # financial state, quotes and offer features remain sealed.
                write(PUBLIC/'manifest.json',journal)
        finally:
            worker.stdin.close()
            try:worker.wait(timeout=10)
            except subprocess.TimeoutExpired:worker.kill();worker.wait()
    print('REMAINING_INCREMENTAL_ACKNOWLEDGED_SLICES',phase,cost,completed,flush=True)

def preserve(work):
    check();authority();need(not os.environ.get('R3_CUSTODY_PRIVATE_KEY_PEM'),'REMAINING_INCREMENTAL_CIPHERTEXT_ONLY_CUSTODY')
    if not (PUBLIC/'manifest.json').exists():return
    journal=json.loads((PUBLIC/'manifest.json').read_text(),parse_float=Decimal);run=os.environ['GITHUB_RUN_ID']
    need(journal['Run']==run and journal['Revision']==os.environ['GITHUB_SHA'],'REMAINING_INCREMENTAL_PUBLIC_BINDING')
    tag='research-custody-remaining-incremental-'+run
    matches=[r for page in json.loads(remote.gh(['api','--paginate','--slurp',f'repos/{remote.REPO}/releases?per_page=100']))
        for r in page if r['tag_name']==tag]
    need(len(matches)<=1,'REMAINING_INCREMENTAL_UNIQUE_DRAFT')
    title='Encrypted incremental common-book MANAGEMENT; unpublished research custody'
    body='MXM_REMAINING_INCREMENTAL_CIPHERTEXT_ONLY_1\nNo raw sources, keys, product release, orders or Cloud.'
    if matches:release=matches[0]
    else:
        with tempfile.TemporaryDirectory() as folder:
            path=Path(folder)/'request.json';write(path,dict(tag_name=tag,target_commitish='main',name=title,body=body,
                draft=True,prerelease=True,make_latest='false'))
            release=json.loads(remote.gh(['api','--method','POST',f'repos/{remote.REPO}/releases','--input',str(path)]))
    need(release['draft'] and release['published_at'] is None and release['name']==title and release['body']==body,
        'REMAINING_INCREMENTAL_DRAFT_ONLY')
    available={a['name']:a for a in remote.assets(release['id'])};receipts=[]
    for row in journal['Files']:
        name=row['SealedName'];path=SEALED/name
        if not path.exists():
            if row.get('Custody'):
                a=remote.api(f"releases/assets/{row['Custody']['AssetId']}")
            else:a=available.get(name)
            need(a and a['size']==row['Bytes'] and a['digest']=='sha256:'+row['SealedSha256'] and a['name']==name,
                'REMAINING_INCREMENTAL_PRIOR_DURABLE_INCREMENT')
            row.setdefault('Custody',dict(ReleaseId=release['id'],Tag=tag,AssetId=a['id']))
            continue
        need(path.stat().st_size==row['Bytes'] and sha(path)==row['SealedSha256'],'REMAINING_INCREMENTAL_SEALED_LOCAL')
        asset=remote.upload(path,release['id'],tag=tag)
        need(remote.remote_readback(asset,hashlib.sha256())==row['Bytes'],'REMAINING_INCREMENTAL_REMOTE_INCREMENT')
        receipts.append(asset)
        row['Custody']=dict(ReleaseId=release['id'],Tag=tag,AssetId=asset['AssetId'])
    write(PUBLIC/'manifest.json',journal)
    if work is not None:
        local=json.loads((work/'journal.json').read_text(),parse_float=Decimal)
        need(local['InputSha256']==journal['InputSha256'] and
            [(x['Path'],x['RawSha256']) for x in local['Files']]==[(x['Path'],x['RawSha256']) for x in journal['Files']],
            'REMAINING_INCREMENTAL_CUSTODY_JOURNAL_ROSTER')
        write(work/'journal.json',journal)
    manifest=PUBLIC/f"manifest-{len(journal['Files']):06d}-{sha(PUBLIC/'manifest.json')[:12]}.json"
    if not manifest.exists():manifest.write_bytes((PUBLIC/'manifest.json').read_bytes())
    asset=remote.upload(manifest,release['id'],tag=tag);remote.remote_readback(asset,hashlib.sha256())
    write(PUBLIC/'latest-custody.json',dict(OriginalRun=run,ReleaseId=release['id'],Tag=tag,Manifest=asset,
        SealedIncrements=len(journal['Files']),CompleteRemoteReadbackVerified=True,Published=False,
        SourceDecrypted=False,Orders=0,CloudActivated=False))
    for row in journal['Files']:(SEALED/row['SealedName']).unlink(missing_ok=True)

def restore(work,spec):
    check();authority();p=json.loads(spec.read_text());release=remote.api(f"releases/{p['ReleaseId']}")
    need(release['draft'] and release['published_at'] is None and release['tag_name']==p['Tag']==
        'research-custody-remaining-incremental-'+str(p['OriginalRun']),'REMAINING_INCREMENTAL_RESTORE_DRAFT')
    def download(asset,target):
        with target.open('xb') as out:remote.gh(['api','-H','Accept: application/octet-stream',
            f"repos/{remote.REPO}/releases/assets/{asset['AssetId']}"],out)
        need(target.stat().st_size==asset['Bytes'] and sha(target)==asset['Sha256'],'REMAINING_INCREMENTAL_REMOTE_HASH')
    with tempfile.TemporaryDirectory() as folder:
        manifest=Path(folder)/'manifest.json';download(p['Manifest'],manifest);journal=json.loads(manifest.read_text(),parse_float=Decimal)
        need(str(journal['Run'])==str(p['OriginalRun']),'REMAINING_INCREMENTAL_RESTORE_RUN')
        need(journal['InputSha256']==sha(work/'source.json') and journal['SourcePins']==original.PINS,
            'REMAINING_INCREMENTAL_RESTORE_SOURCE')
        for row in journal['Files']:
            need(SAFE.fullmatch(row['Path']) is not None,'REMAINING_INCREMENTAL_RESTORE_PATH')
            location=row['Custody'];held=remote.api(f"releases/{location['ReleaseId']}")
            need(held['draft'] and held['published_at'] is None and held['tag_name']==location['Tag'],
                'REMAINING_INCREMENTAL_ORIGINAL_INCREMENT_CUSTODY')
            a=remote.api(f"releases/assets/{location['AssetId']}")
            need(a['size']==row['Bytes'] and a['digest']=='sha256:'+row['SealedSha256'],'REMAINING_INCREMENTAL_RESTORE_ASSET')
            cipher=Path(folder)/'cipher';download(dict(AssetId=a['id'],Bytes=a['size'],Sha256=row['SealedSha256']),cipher)
            archive=unseal_new(cipher.read_bytes(),os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode(),str(row['ContextRun']))
            raw=unpacked(archive,row['PlainZipSha256'],row['RawSha256']);(work/row['Path']).write_bytes(raw);cipher.unlink()
    verify_journal(journal,work)
    # Keep the original encrypted increments and their contexts immutable while
    # the next append-only custody generation belongs to this new execution.
    journal.update(Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA'],RestoredFrom=p)
    write(work/'journal.json',journal)

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','step','preserve','restore'])
    a.add_argument('--work',type=Path);a.add_argument('--cost',choices=['CENTRAL','ADVERSE']);a.add_argument('--phase',choices=['seeds','branches'])
    a.add_argument('--slices',type=int,default=16);a.add_argument('--spec',type=Path);v=a.parse_args()
    if v.stage=='check':check()
    elif v.stage=='preserve':preserve(v.work)
    elif v.stage=='step':step(v.work,v.cost,v.phase,v.slices)
    elif v.stage=='restore':restore(v.work,v.spec)
    else:prepare(v.work)
