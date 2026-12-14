"""Preserve original encrypted ZIP bytes through official GitHub release assets.

No decryption, custody/broker key, economic replay, .algo or published release.
Only this existing repository and the three pinned terminal artifacts are used.
"""
import argparse,hashlib,json,os,re,subprocess,tempfile,time
from pathlib import Path

REPO='mariancradulescu/mxm-quant-cloud'
TAG='research-custody-original-terminal-frontiers-20261203'
TITLE='Encrypted research custody — original terminal frontiers; no product release'
BODY='MXM_CIPHERTEXT_CUSTODY_ONLY_1\nOriginal encrypted research ZIP bytes from run47061131614. Draft remains unpublished. No .algo, keys, plaintext sources, economic promotion or Cloud dependency. Ordered manifests and whole-archive readback are mandatory; copying is not semantic recovery.'
META=Path('docs/framework-evolution-20261203/terminal-frontier-retention-metadata.json')
OUT=Path('terminal-ciphertext-custody-public')
PART_BYTES=1_900_000_000 # Below GitHub's official2GiB per-release-asset limit.
PINS=[(15700557161,4141971740,'24a61af8cffb1d3eda72fe365b5835c7501a666dc7f08d08a1c6e145585948bd'),
      (15698552641,4024631542,'936d63e7374b126d75ca13c9c23b9c7490c4b090c293e7af45e7452113738d38'),
      (15697959455,4010650902,'54bc143dcaff30c3f2d01bc67a1c20a3e3021aa240eec3f687b0751d8e11541d')]

def need(condition,reason):
    if not condition:raise RuntimeError(reason)
def write(path,value):path.write_text(json.dumps(value,indent=2,sort_keys=True)+'\n')
def sha(path):
    with path.open('rb') as stream:return hashlib.file_digest(stream,'sha256').hexdigest()
def gh(args,output=None):
    need(os.environ.get('GITHUB_REPOSITORY')==REPO,'CUSTODY_EXISTING_REPOSITORY_ONLY')
    # The legacy helper is widely consumed by already-registered custody
    # readers. Route implicit API GETs (including pagination and binary
    # streams) through the same bounded authority, without changing write
    # calls or allowing implicit mutation flags through read_scope.
    if args and args[0]=="api" and "--method" not in args:
        from .github_read_transport import read
        return read(["gh",*args],output)
    p=subprocess.run(['gh',*args],stdout=output or subprocess.PIPE,stderr=subprocess.PIPE,check=False)
    if p.returncode:raise RuntimeError('OFFICIAL_GITHUB_CUSTODY_OPERATION_FAILED '+args[0]+' '+p.stderr.decode(errors='replace')[-2000:])
    return p.stdout
def read_api(endpoint,output=None,binary=False):
    from .github_read_transport import read
    need(os.environ.get("GITHUB_REPOSITORY")==REPO,"CUSTODY_EXISTING_REPOSITORY_ONLY")
    return read(["gh","api",*(["-H","Accept: application/octet-stream"] if binary else []),
        "repos/"+REPO+"/"+endpoint],output)
def api(endpoint):return json.loads(read_api(endpoint))
def check():
    rows=json.loads(META.read_text())['Artifacts']
    need([(r['id'],r['size_in_bytes'],r['digest'].removeprefix('sha256:')) for r in rows]==PINS and
        all(r['workflow_run']['id']==47061131614 for r in rows),'CUSTODY_EXACT_TERMINAL_PINS')
    need(sum(size for _,size,_ in PINS)==12177254184 and PART_BYTES<2**31,'CUSTODY_LOSSLESS_BYTES_AND_OFFICIAL_PART_LIMIT')

def validate_release(release):
    need(release['tag_name']==TAG and release['draft'] is True and release['published_at'] is None and
        release['name']==TITLE and release['body']==BODY,'CUSTODY_UNPUBLISHED_RESEARCH_DESTINATION')
    return release

def initialize():
    check();OUT.mkdir()
    from .github_read_transport import read
    pages=json.loads(read(['gh','api','--paginate','--slurp',f'repos/{REPO}/releases?per_page=100']))
    matches=[r for page in pages for r in page if r['tag_name']==TAG]
    need(len(matches)<=1,'CUSTODY_UNIQUE_DRAFT')
    if matches:release=matches[0]
    else:
        request=OUT/'draft-request.json';write(request,dict(tag_name=TAG,target_commitish=os.environ['GITHUB_SHA'],
            name=TITLE,body=BODY,draft=True,prerelease=True,make_latest='false'))
        release=json.loads(gh(['api','--method','POST',f'repos/{REPO}/releases','--input',str(request)]))
    release=validate_release(release);write(OUT/'destination.json',dict(ReleaseId=release['id'],Tag=TAG,Draft=True,
        Published=False,HtmlUrl=release['html_url'],OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False))
    with open(os.environ['GITHUB_OUTPUT'],'a') as stream:stream.write('release_id='+str(release['id'])+'\n')
    print('UNPUBLISHED_RESEARCH_CUSTODY_DESTINATION',release['id'],flush=True)

def assets(release_id):
    from .github_read_transport import read
    pages=json.loads(read(['gh','api','--paginate','--slurp',f'repos/{REPO}/releases/{release_id}/assets?per_page=100']))
    return [r for page in pages for r in page]

def upload(path,release_id,tag=TAG):
    expected=sha(path);existing=[a for a in assets(release_id) if a['name']==path.name]
    need(len(existing)<=1,'CUSTODY_UNIQUE_ASSET_NAME')
    if not existing:
        gh(['release','upload',tag,str(path),'--repo',REPO]) # Never --clobber or publish.
        existing=[a for a in assets(release_id) if a['name']==path.name]
    need(len(existing)==1,'CUSTODY_UPLOADED_ASSET_EXISTS')
    a=existing[0];need(a['state']=='uploaded' and a['size']==path.stat().st_size and a['digest']=='sha256:'+expected,
        'CUSTODY_ASSET_METADATA_IDENTITY')
    return dict(Name=a['name'],AssetId=a['id'],Bytes=a['size'],Sha256=expected)

def remote_readback(part,whole):
    # gh handles official authenticated redirect rules; no token is placed in a URL.
    # Spool to a temporary file so a failed/retried part cannot poison
    # the caller's ordered whole hash. Bounded memory; disk costs explicit.
    with tempfile.TemporaryFile() as stream:
        read_api(f'releases/assets/{part["AssetId"]}',stream,binary=True)
        count=stream.tell();stream.seek(0)
        digest=hashlib.file_digest(stream,'sha256').hexdigest()
        need(count==part['Bytes'] and digest==part['Sha256'],'CUSTODY_COMPLETE_REMOTE_PART_READBACK')
        stream.seek(0)
        for chunk in iter(lambda:stream.read(1024*1024),b''):whole.update(chunk)
    print('CUSTODY_REMOTE_PART_SHA_VERIFIED',part['Name'],count,digest,flush=True)
    return count

def preserve(cost,release_id,work):
    check();OUT.mkdir();work.mkdir(parents=True)
    validate_release(api(f'releases/{release_id}'))
    aid,size,expected=PINS[cost];meta=api(f'actions/artifacts/{aid}')
    need(meta['workflow_run']['id']==47061131614 and meta['size_in_bytes']==size and
        meta['digest']=='sha256:'+expected and not meta['expired'],'CUSTODY_AUTHENTIC_SOURCE_METADATA')
    original=work/f'S{cost}-original-terminal.zip'
    with original.open('wb') as stream:read_api(f'actions/artifacts/{aid}/zip',stream)
    need(original.stat().st_size==size and sha(original)==expected,'CUSTODY_ORIGINAL_WHOLE_ZIP_SHA')
    print('CUSTODY_ORIGINAL_WHOLE_ZIP_VERIFIED',cost,aid,size,expected,flush=True)
    parts=[]
    with original.open('rb') as stream:
        number=0
        while stream.tell()<size:
            path=work/f'S{cost}-original-terminal.zip.part{number:03d}';left=min(PART_BYTES,size-stream.tell())
            with path.open('wb') as out:
                while left:
                    chunk=stream.read(min(1024*1024,left));need(bool(chunk),'CUSTODY_SOURCE_NOT_TRUNCATED')
                    out.write(chunk);left-=len(chunk)
            record=upload(path,release_id);record['Part']=number;parts.append(record)
            path.unlink();number+=1
    need(sum(p['Bytes'] for p in parts)==size and [p['Part'] for p in parts]==list(range(len(parts))),
        'CUSTODY_ORDERED_COMPLETE_PARTS')
    whole=hashlib.sha256();read_bytes=sum(remote_readback(part,whole) for part in parts)
    need(read_bytes==size and whole.hexdigest()==expected,'CUSTODY_REMOTE_CONCATENATED_ORIGINAL_ZIP_EXACT')
    validate_release(api(f'releases/{release_id}'))
    manifest=dict(Study='MXM_CIPHERTEXT_CUSTODY_ONLY_1',Cost=cost,Repository=REPO,CustodyTag=TAG,
        ReleaseId=release_id,Draft=True,Published=False,OriginalRun=47061131614,OriginalArtifact=aid,
        OriginalArchiveBytes=size,OriginalArchiveSha256=expected,Parts=parts,
        CompleteRemoteReadbackVerified=True,OrderedRemoteConcatenationSha256=whole.hexdigest(),
        SourceDecrypted=False,SemanticRecoveryPerformed=False,OriginalPoliciesReplayed=0,Orders=0,
        CloudActivated=False,ProductPromoted=False,ProductionDependencyIntroduced=False)
    receipt=OUT/f'S{cost}-terminal-custody.json';write(receipt,manifest)
    manifest_asset=upload(receipt,release_id);remote_readback(manifest_asset,hashlib.sha256())
    write(OUT/f'S{cost}-publication.json',dict(ActualRun=os.environ['GITHUB_RUN_ID'],ActualRevision=os.environ['GITHUB_SHA'],
        ManifestAsset=manifest_asset,ManifestSha256=sha(receipt),Complete=True))
    original.unlink();print('DURABLE_CIPHERTEXT_CUSTODY_COMPLETE',cost,expected,flush=True)

def readback_existing(cost,release_id,work):
    """Use already uploaded exact parts; never repeat the original4GB transfer.

    Official release-download CLI, explicit file size/SHA/exit diagnostics and
    commit a part to the whole-archive digest only after verifying that part.
    """
    check();OUT.mkdir();work.mkdir(parents=True)
    validate_release(api(f'releases/{release_id}'))
    aid,size,expected=PINS[cost];inventory=assets(release_id);parts=[]
    for number,start in enumerate(range(0,size,PART_BYTES)):
        name=f'S{cost}-original-terminal.zip.part{number:03d}'
        matches=[a for a in inventory if a['name']==name]
        need(len(matches)==1,'CUSTODY_EXISTING_ORDERED_PART_REQUIRED '+name)
        a=matches[0];need(a['state']=='uploaded' and a['size']==min(PART_BYTES,size-start) and
            isinstance(a.get('digest'),str) and re.fullmatch(r'sha256:[0-9a-f]{64}',a['digest']),
            'CUSTODY_EXISTING_PART_IDENTITY '+name)
        parts.append(dict(Name=name,AssetId=a['id'],Bytes=a['size'],Sha256=a['digest'][7:],Part=number))
    whole=hashlib.sha256();count=0;diagnostics=[]
    for part in parts:
        from .github_read_transport import release_download
        from .guard import CaptureContractError
        dest=work/f'part-{part["Part"]}';dest.mkdir()
        try:
            verified=release_download(TAG,part['Name'],dest)
        except CaptureContractError as err:
            record=dict(Part=part['Part'],ExpectedBytes=part['Bytes'],ExpectedSha256=part['Sha256'],
                Status="TRANSPORT_REFUSED",Error=str(err))
            diagnostics.append(record);write(OUT/f'S{cost}-download-diagnostics.json',diagnostics)
            raise
        actual_bytes=verified.stat().st_size;actual_sha=sha(verified)
        record=dict(Part=part['Part'],ExpectedBytes=part['Bytes'],ActualBytes=actual_bytes,
            ExpectedSha256=part['Sha256'],ActualSha256=actual_sha)
        diagnostics.append(record);write(OUT/f'S{cost}-download-diagnostics.json',diagnostics)
        print('CUSTODY_RELEASE_DOWNLOAD_OBSERVATION',json.dumps(record),flush=True)
        if actual_bytes!=part['Bytes'] or actual_sha!=part['Sha256']:
            verified.unlink()
            raise RuntimeError('CUSTODY_COMPLETE_REMOTE_PART_READBACK')
        with verified.open('rb') as stream:
            for chunk in iter(lambda:stream.read(1024*1024),b''):whole.update(chunk);count+=len(chunk)
        verified.unlink()
        write(OUT/f'S{cost}-verified-part-progress.json',dict(VerifiedParts=parts[:part['Part']+1],
            VerifiedConcatenatedBytes=count,PrefixSha256=whole.hexdigest(),WholeArchiveVerified=False,
            OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False))
    need(count==size and whole.hexdigest()==expected,'CUSTODY_REMOTE_CONCATENATED_ORIGINAL_ZIP_EXACT')
    validate_release(api(f'releases/{release_id}'))
    manifest=dict(Study='MXM_CIPHERTEXT_CUSTODY_ONLY_1',Cost=cost,Repository=REPO,CustodyTag=TAG,
        ReleaseId=release_id,Draft=True,Published=False,OriginalRun=47061131614,OriginalArtifact=aid,
        OriginalArchiveBytes=size,OriginalArchiveSha256=expected,Parts=parts,
        CompleteRemoteReadbackVerified=True,OrderedRemoteConcatenationSha256=whole.hexdigest(),
        SourceDecrypted=False,SemanticRecoveryPerformed=False,OriginalPoliciesReplayed=0,Orders=0,
        CloudActivated=False,ProductPromoted=False,ProductionDependencyIntroduced=False)
    receipt=OUT/f'S{cost}-terminal-custody.json';write(receipt,manifest)
    manifest_asset=upload(receipt,release_id);remote_readback(manifest_asset,hashlib.sha256())
    write(OUT/f'S{cost}-publication.json',dict(ActualRun=os.environ['GITHUB_RUN_ID'],ActualRevision=os.environ['GITHUB_SHA'],
        ManifestAsset=manifest_asset,ManifestSha256=sha(receipt),Complete=True,
        OriginalSourceArchiveRedownloaded=False,ExistingPartsReuploaded=False))
    print('DURABLE_CIPHERTEXT_CUSTODY_READBACK_COMPLETE',cost,expected,flush=True)

def complete(folder):
    files=sorted(folder.glob('*/S*-terminal-custody.json'));rows=[json.loads(p.read_text()) for p in files]
    need(len(rows)==3 and {r['Cost'] for r in rows}=={0,1,2},'CUSTODY_ALL_THREE_SCENARIOS')
    for r in rows:
        aid,size,digest=PINS[r['Cost']]
        need(r['OriginalArtifact']==aid and r['OriginalArchiveBytes']==size and r['OriginalArchiveSha256']==digest and
            r['OrderedRemoteConcatenationSha256']==digest and r['CompleteRemoteReadbackVerified'] and r['Draft'] and
            not r['Published'] and not r['SourceDecrypted'] and not r['ProductPromoted'],'CUSTODY_ALL_EXACT_ORIGINALS')
    need(len({r['ReleaseId'] for r in rows})==1,'CUSTODY_COMMON_DESTINATION')
    OUT.mkdir();write(OUT/'complete.json',dict(Study='MXM_CIPHERTEXT_CUSTODY_ONLY_1',ActualRun=os.environ['GITHUB_RUN_ID'],
        ActualRevision=os.environ['GITHUB_SHA'],ReleaseId=rows[0]['ReleaseId'],Tag=TAG,Draft=True,Published=False,
        OriginalZipBytes=sum(r['OriginalArchiveBytes'] for r in rows),ScenarioCount=3,PartAssets=sum(len(r['Parts']) for r in rows),
        WholeArchiveRemoteReadbacksExact=True,Manifests=[dict(File=p.name,Sha256=sha(p)) for p in files],
        NoActionsRetentionDependencyForTheseCiphertextCopies=True,SemanticRecoveryPerformed=False,
        OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False,ProductPromoted=False,ProductionDependencyIntroduced=False))

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('stage',choices=['check','initialize','preserve','readback','complete']);p.add_argument('--cost',type=int,choices=range(3));p.add_argument('--release-id',type=int);p.add_argument('--work',type=Path);a=p.parse_args()
    if a.stage=='check':check();print('EXACT_THREE_ENCRYPTED_TERMINAL_ZIPS_ONLY')
    elif a.stage=='initialize':initialize()
    elif a.stage=='preserve':preserve(a.cost,a.release_id,a.work)
    elif a.stage=='readback':
        from .github_read_transport import operation_budget
        with operation_budget(150*60,10*60):readback_existing(a.cost,a.release_id,a.work)
    else:complete(a.work)
