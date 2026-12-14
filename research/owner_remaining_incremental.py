"""Conserve independent native observation/branch increments, never a lost result.

Source preparation and restore use the existing protected custody environment.
The long-lived .NET worker receives no credentials and loads the source once.
Every acknowledged output is sealed immediately; publication is a separate step.
"""
import argparse,hashlib,io,json,os,re,selectors,subprocess,tempfile,time,zipfile
from decimal import Decimal
from pathlib import Path
from . import owner_common_remaining_population as original
from . import owner_terminal_ciphertext_custody as remote
from .custody import seal_new,unseal_new
from .decode import need
from .verified_research_cache import sha,seal_files
from .owner_pav1_market_time import restore_checkpoint
from .custody_new import derive_recipient
from .bounded_exact_json import dump as exact_dump

REG=Path('ops/common-book-remaining-incremental-20261210.json')
STUDY='OWNER_COMMON_BOOK_REMAINING_INCREMENTAL_1'
PUBLIC=Path('remaining-incremental-public');SEALED=Path('remaining-incremental-sealed')
SAFE=re.compile(r'(seed|branch)-(CENTRAL|ADVERSE)-[0-9]{6}\.json')
CACHE_SAFE=re.compile(r'(part-[0-9]{6}\.sealed|manifest\.sealed|checkpoint-receipt\.json)')

def native_fingerprint(root=Path('.')):
    paths=sorted(p for p in (root/'src').rglob('*') if p.is_file() and p.suffix in ('.cs','.csproj') and
        not any(x in ('bin','obj') for x in p.parts))
    paths+=[root/'Directory.Build.props']
    return hashlib.sha256(json.dumps([(str(p.relative_to(root)),sha(p)) for p in paths],separators=(',',':')).encode()).hexdigest()

def worker_fingerprint():
    from .owner_remaining_worker import verify_installed
    return verify_installed(original.source.EVALUATOR.parent,native_fingerprint)

def worker_revision():
    receipt=original.source.EVALUATOR.parent/'remaining-worker-binding.json'
    return json.loads(receipt.read_text())['SourceRevision'] if receipt.exists() else os.environ['GITHUB_SHA']

def write(path,value):
    temporary=path.with_name(path.name+'.partial')
    with temporary.open('x') as out:
        exact_dump(value,out);out.write('\n');out.flush();os.fsync(out.fileno())
    os.replace(temporary,path)

def check():
    p=json.loads(REG.read_text());original.check()
    need(p['Study']==STUDY and p['SourceRegistration']==str(original.REG) and
        p['FailedOriginalRun']==48516796391 and p['LostOriginalResultRecovered'] is False and
        p['FailedTransportRun']==48620190158 and p['NativeAcknowledgementFraming']=='ONE_JSON_OBJECT_PER_LINE' and
        p['SourceCheckpointSchema']=='MXM_BOUNDED_FILE_CHECKPOINT_V1' and
        p['SourceConservedBeforeNativeCompute'] and p['AtomicNativeOutputConservedAfterInvalidAck'] and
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
    # materialize_replay writes these authenticated header fields before the
    # potentially very large market array; avoid loading that array again.
    with (work/'source.json').open() as source:header=source.read(4096)
    need(',"Markets":' in header,'REMAINING_INCREMENTAL_SOURCE_HEADER')
    binding=json.loads(header.split(',"Markets":',1)[0]+'}')
    binding={k:binding[k] for k in ('SourceRun','ProtocolSha256','Start','End')}
    need(binding['SourceRun']==original.source.ORIGINAL_RUN and
        (binding['Start'],binding['End'])==(original.source.FUNDED_HISTORY.start,original.source.FUNDED_HISTORY.end),
        'REMAINING_INCREMENTAL_SOURCE_CLOCK')
    cache=work/'source-checkpoint'
    seal_files([(work/'source.json','source.json'),(work/'provenance.json','provenance.json')],cache,
        (work/'recipient.pem').read_bytes(),os.environ['GITHUB_RUN_ID'],STUDY,provenance['InputSha256'])
    journal=dict(Study=STUDY,Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA'],
        InputSha256=sha(work/'source.json'),SourcePins=original.PINS,RegistrationSha256=sha(REG),
        NativeCodeSha256=worker_fingerprint(),NativeCodeRevision=worker_revision(),SourceBinding=binding,
        SourceCheckpoint=dict(ContextRun=os.environ['GITHUB_RUN_ID'],Items=[dict(Name=path.name,
            Bytes=path.stat().st_size,Sha256=sha(path)) for path in sorted(cache.iterdir())]),
        RecipientFingerprint=provenance['RecipientFingerprint'],Files=[],SeedHeads={},BranchHeads={},
        SeedGenerationComplete={},LostResultJustification=dict(Run=failed['id'],Revision=failed['head_sha'],
            Conclusion=failed['conclusion'],EconomicArtifactsPresent=False),Orders=0,SourceBrokerRequests=0,CloudActivated=False)
    write(work/'journal.json',journal)
    PUBLIC.mkdir(exist_ok=True);write(PUBLIC/'manifest.json',journal)

def bound_native_ack(path,request,journal):
    """Adopt only an atomic complete output bound to the exact persisted request."""
    need(path.name==request['Output'] and SAFE.fullmatch(path.name) is not None,
        'REMAINING_INCREMENTAL_RESULT_PATH')
    native=json.loads(path.read_text(),parse_float=Decimal);result=native['Result']
    need(native['Study']==STUDY and native['InputSha256']==journal['InputSha256'] and
        all(native[k]==v for k,v in journal['SourceBinding'].items()) and
        native['Stage']==request['Stage'] and native['CostScenario']==request['CostScenario'] and
        native['PreviousSha256']==request.get('PreviousSha256') and
        native['SeedSha256']==request.get('SeedSha256') and native['OfferIndex']==request.get('OfferIndex',0) and
        native['ConcurrentLimit']==request['ConcurrentLimit'] and native['TotalLimit']==request['TotalLimit'] and
        native['Orders']==native['BrokerRequests']==0 and not native['CloudActivated'] and
        not native['CurrentDecisionAuthorityTransferQualified'] and not native['ContinuousDrawdownCertified'] and
        isinstance(result['Complete'],bool),'REMAINING_INCREMENTAL_ORPHAN_BINDING')
    return dict(Path=path.name,Sha256=sha(path),Complete=result['Complete'],PilotBook=result.get('PilotBook'),
        Status=('OBSERVATION_COMPLETE' if result['Complete'] else 'OBSERVATION_PREFIX_CONSERVED')
            if request['Stage']=='seeds' else result['Status'])

def conserve_result(work,request,key,journal,by,ack):
    began=time.monotonic()
    path=work/request['Output'];bound=bound_native_ack(path,request,journal)
    need(all(ack[k]==bound[k] for k in bound),'REMAINING_INCREMENTAL_NATIVE_ACK')
    raw=path.read_bytes();archive=packed(raw);cipher=seal_new(archive,(work/'recipient.pem').read_bytes(),os.environ['GITHUB_RUN_ID'])
    name=request['Output']+'.sealed';(SEALED/name).write_bytes(cipher)
    row=dict(Path=request['Output'],Stage=request['Stage'],CostScenario=request['CostScenario'],ContextRun=os.environ['GITHUB_RUN_ID'],
        RawSha256=ack['Sha256'],PlainZipSha256=hashlib.sha256(archive).hexdigest(),SealedName=name,
        SealedSha256=hashlib.sha256(cipher).hexdigest(),Bytes=len(cipher),Complete=ack['Complete'],Status=ack['Status'],
        RequestedFrameBudget=request['FrameBudget'],
        ObservedNativeRequestWallMs=ack.get('ObservedNativeRequestWallMs'),
        ObservedLocalPackingSealingWallMs=int((time.monotonic()-began)*1000),
        PreviousSha256=request.get('PreviousSha256'),SeedSha256=request.get('SeedSha256'),OfferIndex=request.get('OfferIndex'))
    if request['Stage']=='seeds':row['PilotBook']=ack['PilotBook']
    journal['Files'].append(row);by[row['Path']]=row
    journal['SeedHeads' if request['Stage']=='seeds' else 'BranchHeads'][key]=row['Path']
    if request['Stage']=='seeds':journal['SeedGenerationComplete'][request['CostScenario']]=ack['Complete']
    write(work/'journal.json',journal);write(PUBLIC/'manifest.json',journal)

def conserve_atomic_output(work,request,key,journal,by):
    # A transport error must not discard a native result that was fsynced and
    # renamed before its ACK. No incomplete .partial file can be adopted.
    path=work/request['Output'];intent=path.with_name(path.name+'.request')
    if not path.exists():return False
    need(intent.exists() and json.loads(intent.read_text())==request,'REMAINING_INCREMENTAL_ORPHAN_INTENT')
    conserve_result(work,request,key,journal,by,bound_native_ack(path,request,journal));return True

def verify_journal(journal,work):
    need(journal['Study']==STUDY and journal['InputSha256']==sha(work/'source.json') and
        journal['NativeCodeSha256']==worker_fingerprint() and
        journal['RegistrationSha256']==sha(REG) and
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

def step(work,cost,phase,slices,seconds=600,frame_budget=None):
    p=check();authority()
    need(slices>=1 and seconds>0 and (frame_budget is None or frame_budget>=1),'REMAINING_INCREMENTAL_OPERATIONAL_BUDGET')
    if frame_budget is not None:
        p=dict(p);p['SeedFrameBudget' if phase=='seeds' else 'BranchFrameBudget']=frame_budget
    need(not any(os.environ.get(k) for k in ('GH_TOKEN','R3_CUSTODY_PRIVATE_KEY_PEM')),'REMAINING_INCREMENTAL_CREDENTIAL_FREE_COMPUTE')
    journal=json.loads((work/'journal.json').read_text(),parse_float=Decimal);by=verify_journal(journal,work)
    SEALED.mkdir(exist_ok=True);PUBLIC.mkdir(exist_ok=True)
    env={k:os.environ[k] for k in ('PATH','HOME','DOTNET_ROOT','DOTNET_ROOT_X64','DOTNET_CLI_TELEMETRY_OPTOUT') if k in os.environ}
    completed=0;session_began=time.monotonic()
    with (work/'native-private.log').open('a') as logs:
        worker=subprocess.Popen(['dotnet',str(original.source.EVALUATOR.resolve()),'--common-book-remaining-work-server',
            str((work/'source.json').resolve()),str(work.resolve())],env=env,stdin=subprocess.PIPE,stdout=subprocess.PIPE,
            stderr=logs,text=True,bufsize=1)
        request=None;key=None
        try:
            need(read_line(worker,600)=='REMAINING_WORK_SERVER_READY','REMAINING_INCREMENTAL_READY')
            for _ in range(slices):
                if time.monotonic()-session_began>=seconds:
                    print('REMAINING_INCREMENTAL_OPERATIONAL_PAUSE',phase,cost,completed,flush=True);break
                request,key=next_request(journal,work,cost,phase,by,p)
                if request is None:break
                path=work/request['Output'];intent=path.with_name(path.name+'.request')
                if intent.exists():need(json.loads(intent.read_text())==request,'REMAINING_INCREMENTAL_UNCERTAIN_REQUEST_CHANGED')
                else:write(intent,request)
                began=time.monotonic()
                if path.exists():
                    # The native writer committed the complete file atomically
                    # before an ACK was lost. Adopt only that exact bound result.
                    ack=bound_native_ack(path,request,journal)
                else:
                    path.with_name(path.name+'.partial').unlink(missing_ok=True)
                    worker.stdin.write(json.dumps(request)+'\n');worker.stdin.flush()
                    ack=json.loads(read_line(worker,600),parse_float=Decimal)
                ack['ObservedNativeRequestWallMs']=int((time.monotonic()-began)*1000)
                conserve_result(work,request,key,journal,by,ack);completed+=1;row=by[request['Output']]
                print('REMAINING_INCREMENTAL_SLICE_CONSERVED',request['Stage'],cost,request['Output'],
                    ack['Sha256'],ack['Complete'],ack['Status'],row['ObservedNativeRequestWallMs'],
                    row['ObservedLocalPackingSealingWallMs'],flush=True)
                request=None
        except Exception as error:
            # Stop the writer before checking its atomically committed output.
            if worker.poll() is None:worker.kill();worker.wait()
            adopted=False
            if request is not None and request['Output'] not in by:
                adopted=conserve_atomic_output(work,request,key,journal,by)
            write(PUBLIC/'compute-failure.json',dict(Study=STUDY,Run=os.environ['GITHUB_RUN_ID'],
                ErrorType=type(error).__name__,AtomicNativeOutputConserved=adopted,
                ConservedIncrements=len(journal['Files']),PrivateStderrPublished=False,Orders=0,CloudActivated=False))
            raise
        finally:
            try:worker.stdin.close()
            except BrokenPipeError:pass
            try:worker.wait(timeout=10)
            except subprocess.TimeoutExpired:worker.kill();worker.wait()
            finally:worker.stdout.close()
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
    available={a['name']:a for a in remote.assets(release['id'])}
    cache=journal['SourceCheckpoint']
    need(len({x['Name'] for x in cache['Items']})==len(cache['Items']) and
        all(CACHE_SAFE.fullmatch(x['Name']) for x in cache['Items']),'REMAINING_INCREMENTAL_CACHE_ROSTER')
    rows=[(row,work/'source-checkpoint'/row['Name'],row['Name'],row['Sha256']) for row in cache['Items']]
    rows += [(row,SEALED/row['SealedName'],row['SealedName'],row['SealedSha256']) for row in journal['Files']]
    for row,path,name,expected in rows:
        if not path.exists():
            if row.get('Custody'):
                a=remote.api(f"releases/assets/{row['Custody']['AssetId']}")
            else:a=available.get(name)
            need(a and a['size']==row['Bytes'] and a['digest']=='sha256:'+expected and a['name']==name,
                'REMAINING_INCREMENTAL_PRIOR_DURABLE_INCREMENT')
            row.setdefault('Custody',dict(ReleaseId=release['id'],Tag=tag,AssetId=a['id']))
            continue
        need(path.stat().st_size==row['Bytes'] and sha(path)==expected,'REMAINING_INCREMENTAL_SEALED_LOCAL')
        asset=remote.upload(path,release['id'],tag=tag)
        need(remote.remote_readback(asset,hashlib.sha256())==row['Bytes'],'REMAINING_INCREMENTAL_REMOTE_INCREMENT')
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
        SealedIncrements=len(journal['Files']),SourceCheckpointItems=len(cache['Items']),CompleteRemoteReadbackVerified=True,Published=False,
        SourceDecrypted=False,Orders=0,CloudActivated=False))
    for row,path,name,expected in rows:path.unlink(missing_ok=True)

def restore_source_checkpoint(cache,work,folder,key,input_sha):
    need(not work.exists(),'REMAINING_INCREMENTAL_FRESH_RESTORE_DESTINATION')
    authenticated=restore_checkpoint(folder,work,key,str(cache['ContextRun']),input_sha)
    need({x['Path'] for x in authenticated['Files']}=={'source.json','provenance.json'} and
        authenticated['ExpectedFiles']==2 and authenticated['Study']==STUDY,
        'REMAINING_INCREMENTAL_RESTORE_SOURCE_ROSTER')
    expected={'manifest.sealed','checkpoint-receipt.json'}|{p['File'] for f in authenticated['Files'] for p in f['Parts']}
    need({x['Name'] for x in cache['Items']}==expected,'REMAINING_INCREMENTAL_RESTORE_SOURCE_PARTS')
    provenance=json.loads((work/'provenance.json').read_text())
    need(provenance['Study']==original.check()['Study'] and provenance['Sources']==original.PINS and
        provenance['InputSha256']==input_sha and provenance['BrokerRequests']==provenance['Orders']==0 and
        not provenance['CloudActivated'],'REMAINING_INCREMENTAL_RESTORED_PROVENANCE')
    public,fingerprint=derive_recipient(key)
    need(fingerprint==provenance['RecipientFingerprint'],'REMAINING_INCREMENTAL_RESTORE_RECIPIENT')
    (work/'recipient.pem').write_bytes(public)

def restore(work,spec):
    check();authority();p=json.loads(spec.read_text())
    if 'Frontiers' in p:return restore_union(work,p)
    release=remote.api(f"releases/{p['ReleaseId']}")
    need(release['draft'] and release['published_at'] is None and release['tag_name']==p['Tag']==
        'research-custody-remaining-incremental-'+str(p['OriginalRun']),'REMAINING_INCREMENTAL_RESTORE_DRAFT')
    def download(asset,target):
        with target.open('xb') as out:remote.gh(['api','-H','Accept: application/octet-stream',
            f"repos/{remote.REPO}/releases/assets/{asset['AssetId']}"],out)
        need(target.stat().st_size==asset['Bytes'] and sha(target)==asset['Sha256'],'REMAINING_INCREMENTAL_REMOTE_HASH')
    with tempfile.TemporaryDirectory() as folder:
        manifest=Path(folder)/'manifest.json';download(p['Manifest'],manifest);journal=json.loads(manifest.read_text(),parse_float=Decimal)
        need(str(journal['Run'])==str(p['OriginalRun']),'REMAINING_INCREMENTAL_RESTORE_RUN')
        need(journal['SourcePins']==original.PINS and journal['NativeCodeSha256']==worker_fingerprint() and
            journal['RegistrationSha256']==sha(REG),'REMAINING_INCREMENTAL_RESTORE_SOURCE')
        cache=journal['SourceCheckpoint'];cache_folder=Path(folder)/'source-checkpoint';cache_folder.mkdir()
        need(len({x['Name'] for x in cache['Items']})==len(cache['Items']) and
            all(CACHE_SAFE.fullmatch(x['Name']) for x in cache['Items']),'REMAINING_INCREMENTAL_RESTORE_CACHE_PATHS')
        for item in cache['Items']:
            location=item['Custody'];held=remote.api(f"releases/{location['ReleaseId']}")
            need(held['draft'] and held['published_at'] is None and held['tag_name']==location['Tag'],
                'REMAINING_INCREMENTAL_ORIGINAL_SOURCE_CUSTODY')
            a=remote.api(f"releases/assets/{location['AssetId']}")
            need(a['name']==item['Name'] and a['size']==item['Bytes'] and a['digest']=='sha256:'+item['Sha256'],
                'REMAINING_INCREMENTAL_RESTORE_CACHE_ASSET')
            download(dict(AssetId=a['id'],Bytes=a['size'],Sha256=item['Sha256']),cache_folder/item['Name'])
        restore_source_checkpoint(cache,work,cache_folder,os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode(),journal['InputSha256'])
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
    journal.update(Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA'],
        NativeCodeRevision=worker_revision(),RestoredFrom=p)
    write(work/'journal.json',journal)
    PUBLIC.mkdir(exist_ok=True);write(PUBLIC/'manifest.json',journal)

def restore_union(work,spec):
    """Reuse the existing exact restore, then join only immutable native chains.

    The source is restored once. Further frontiers contribute ciphertext states,
    not a second market preparation or a replay of a common-capital pilot.
    """
    from .owner_remaining_frontier import reconcile,cache_identity,FIXED
    receipts=spec['Frontiers'];need(len(receipts)>=2 and all('Frontiers' not in r and
        all(k in r for k in ('OriginalRun','ReleaseId','Tag','Manifest')) for r in receipts),
        'REMAINING_INCREMENTAL_UNION_RECEIPTS')
    with tempfile.TemporaryDirectory() as folder:
        root=Path(folder);first_spec=root/'first.json';write(first_spec,receipts[0])
        restore(work,first_spec)
        first=json.loads((work/'journal.json').read_text(),parse_float=Decimal)
        # restore() records the current run, while the source receipt remains
        # the immutable identity against which further manifests are compared.
        first['Run']=str(receipts[0]['OriginalRun'])
        states=root/'states';states.mkdir();journals=[first]
        for row in first['Files']:
            (states/row['RawSha256']).write_bytes((work/row['Path']).read_bytes())
        for number,p in enumerate(receipts[1:],1):
            held=remote.api(f"releases/{p['ReleaseId']}")
            need(held['draft'] and held['published_at'] is None and held['tag_name']==p['Tag']==
                'research-custody-remaining-incremental-'+str(p['OriginalRun']),
                'REMAINING_INCREMENTAL_UNION_DRAFT')
            target=root/f'manifest-{number}.json';asset=p['Manifest']
            with target.open('xb') as out:remote.gh(['api','-H','Accept: application/octet-stream',
                f"repos/{remote.REPO}/releases/assets/{asset['AssetId']}"],out)
            need(target.stat().st_size==asset['Bytes'] and sha(target)==asset['Sha256'],
                'REMAINING_INCREMENTAL_UNION_MANIFEST_HASH')
            journal=json.loads(target.read_text(),parse_float=Decimal)
            need(str(journal['Run'])==str(p['OriginalRun']) and
                all(journal[k]==first[k] for k in FIXED) and
                cache_identity(journal['SourceCheckpoint'])==cache_identity(first['SourceCheckpoint']),
                'REMAINING_INCREMENTAL_UNION_SOURCE')
            for row in journal['Files']:
                need(SAFE.fullmatch(row['Path']) is not None and
                    SAFE.fullmatch(row.get('OriginalPath',row['Path'])) is not None and
                    row['SealedName']==row.get('OriginalPath',row['Path'])+'.sealed',
                    'REMAINING_INCREMENTAL_UNION_STATE_PATH')
                digest=row['RawSha256'];need(re.fullmatch(r'[0-9a-f]{64}',digest) is not None,
                    'REMAINING_INCREMENTAL_UNION_STATE_HASH')
                if (states/digest).exists():continue
                location=row['Custody'];release=remote.api(f"releases/{location['ReleaseId']}")
                need(release['draft'] and release['published_at'] is None and release['tag_name']==location['Tag'],
                    'REMAINING_INCREMENTAL_UNION_STATE_DRAFT')
                a=remote.api(f"releases/assets/{location['AssetId']}")
                need(a['name']==row['SealedName'] and a['size']==row['Bytes'] and
                    a['digest']=='sha256:'+row['SealedSha256'],'REMAINING_INCREMENTAL_UNION_STATE_ASSET')
                cipher=root/'cipher'
                with cipher.open('xb') as out:remote.gh(['api','-H','Accept: application/octet-stream',
                    f"repos/{remote.REPO}/releases/assets/{a['id']}"],out)
                need(cipher.stat().st_size==row['Bytes'] and sha(cipher)==row['SealedSha256'],
                    'REMAINING_INCREMENTAL_UNION_CIPHER_HASH')
                raw=unpacked(unseal_new(cipher.read_bytes(),os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode(),
                    str(row['ContextRun'])),row['PlainZipSha256'],digest)
                (states/digest).write_bytes(raw);cipher.unlink()
            journals.append(journal)
        merged=reconcile(journals,states,receipts)
        # Stage aliases elsewhere before replacing colliding old local names.
        for row in first['Files']:(work/row['Path']).unlink()
        for row in merged['Files']:(work/row['Path']).write_bytes((states/row['RawSha256']).read_bytes())
        merged.update(Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA'],
            NativeCodeRevision=worker_revision(),RestoredFrom=spec)
        verify_journal(merged,work);write(work/'journal.json',merged);write(PUBLIC/'manifest.json',merged)
        from .owner_remaining_state_readback import readback,NativeIdentityOracle
        with NativeIdentityOracle() as identity:
            write(PUBLIC/'native-state-readback.json',readback(merged,work,identity.hash))
        write(PUBLIC/'frontier-reconciliation.json',dict(Study=STUDY,Run=os.environ['GITHUB_RUN_ID'],
            InputSha256=merged['InputSha256'],NativeCodeSha256=merged['NativeCodeSha256'],
            **merged['FrontierReconciliation'],SourceRestorations=1,OriginalSourceRematerializations=0,
            NativeStatesRecomputed=0,Orders=0,CloudActivated=False))

def readback_existing(work,spec):
    """Reuse the completed exact union; decrypt only its diagnostic dependency set."""
    from .owner_remaining_worker import journal_blob
    from .owner_remaining_state_readback import NativeIdentityOracle,readback
    check();authority();p=json.loads(spec.read_text());journal=journal_blob(p)
    need(journal['Study']==STUDY and journal['SourcePins']==original.PINS and
        journal['RegistrationSha256']==sha(REG) and journal['NativeCodeSha256']==worker_fingerprint() and
        journal['Orders']==journal['SourceBrokerRequests']==0 and not journal['CloudActivated'],
        'REMAINING_READBACK_SOURCE_BINDING')
    by={r['Path']:r for r in journal['Files']};hashes={r['RawSha256']:r for r in journal['Files']}
    wanted=set(journal['BranchHeads'].values())
    for path in tuple(wanted):wanted.add(hashes[by[path]['SeedSha256']]['Path'])
    need(wanted and not work.exists() and len(wanted)==p['ExpectedDiagnosticStates'] and
        len(wanted)<len(journal['Files']),'REMAINING_READBACK_PROPER_SUBSET')
    work.mkdir(mode=0o700);proof=[]
    with tempfile.TemporaryDirectory() as folder:
        for path in sorted(wanted):
            row=by[path];need(SAFE.fullmatch(path) is not None,'REMAINING_READBACK_SUBSET_PATH')
            location=row['Custody'];release=remote.api(f"releases/{location['ReleaseId']}")
            need(release['draft'] and release['published_at'] is None and release['tag_name']==location['Tag'],
                'REMAINING_READBACK_SUBSET_DRAFT')
            a=remote.api(f"releases/assets/{location['AssetId']}")
            need(a['name']==row['SealedName'] and a['size']==row['Bytes'] and
                a['digest']=='sha256:'+row['SealedSha256'],'REMAINING_READBACK_SUBSET_ASSET')
            cipher=Path(folder)/'cipher'
            with cipher.open('xb') as out:remote.gh(['api','-H','Accept: application/octet-stream',
                f"repos/{remote.REPO}/releases/assets/{a['id']}"],out)
            need(cipher.stat().st_size==row['Bytes'] and sha(cipher)==row['SealedSha256'],
                'REMAINING_READBACK_SUBSET_CIPHER')
            raw=unpacked(unseal_new(cipher.read_bytes(),os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode(),
                str(row['ContextRun'])),row['PlainZipSha256'],row['RawSha256']);cipher.unlink()
            native=json.loads(raw,parse_float=Decimal)
            need(native['Study']==STUDY and native['InputSha256']==journal['InputSha256'] and
                all(native[k]==v for k,v in journal['SourceBinding'].items()) and
                native['Stage']==row['Stage'] and native['CostScenario']==row['CostScenario'] and
                native['PreviousSha256']==row['PreviousSha256'] and native['SeedSha256']==row['SeedSha256'] and
                native['OfferIndex']==(row['OfferIndex'] or 0) and native['Result']['Complete']==row['Complete'] and
                native['Orders']==native['BrokerRequests']==0 and not native['CloudActivated'],
                'REMAINING_READBACK_SUBSET_NATIVE_HEADER')
            (work/path).write_bytes(raw);proof.append(dict(Path=path,RawSha256=row['RawSha256'],
                RawBytes=len(raw),CipherBytes=row['Bytes'],ZipCrcVerified=True,Custody=location))
            print('REMAINING_READBACK_EXACT_STATE',len(proof),len(wanted),path,len(raw),flush=True)
    original_run=journal['Run'];journal.update(Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA'])
    PUBLIC.mkdir(exist_ok=True)
    write(PUBLIC/'subset-restoration.json',dict(Study=STUDY,Run=journal['Run'],
        CompletedReconciliationRun=original_run,ReadbackJournal=p['ReadbackJournal'],
        NativeStatesInCompletedUnion=len(journal['Files']),RestoredDiagnosticStates=proof,
        SourceMarketFileRestored=False,OriginalSourceRematerializations=0,NativeStatesRecomputed=0,
        ComputationContinuationAuthorized=False,Orders=0,CloudActivated=False))
    with NativeIdentityOracle() as identity:
        result=readback(journal,work,identity.hash)
        result.update(NativeIdentityMethod='Mxm.Core.NativeActionTargets.Hash(object)',
            NativeIdentityCoreBinarySha256=identity.core_sha256,NativeIdentityOracleSha256=identity.oracle_sha256)
        write(PUBLIC/'native-state-readback.json',result)

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','step','preserve','restore','readback'])
    a.add_argument('--work',type=Path);a.add_argument('--cost',choices=['CENTRAL','ADVERSE']);a.add_argument('--phase',choices=['seeds','branches'])
    a.add_argument('--slices',type=int,default=16);a.add_argument('--seconds',type=int,default=600)
    a.add_argument('--frame-budget',type=int);a.add_argument('--spec',type=Path);v=a.parse_args()
    if v.stage=='check':check()
    elif v.stage=='preserve':preserve(v.work)
    elif v.stage=='step':step(v.work,v.cost,v.phase,v.slices,v.seconds,v.frame_budget)
    elif v.stage=='restore':restore(v.work,v.spec)
    elif v.stage=='readback':readback_existing(v.work,v.spec)
    else:prepare(v.work)

