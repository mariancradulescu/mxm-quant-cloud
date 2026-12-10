"""Preserve and diagnose the exact completed selective EQ books; no broker or replay.
Public proof contains counts only. Restored books and prefix registry stay private.
"""
import argparse,collections,hashlib,io,json,os,tempfile,zipfile,time
from decimal import Decimal
from pathlib import Path
from . import owner_terminal_ciphertext_custody as remote
from . import owner_v3_held_mark_repair as repair
from . import owner_v3_held_alternative_prefix as prior
from . import owner_v3_held_prefix_continuation as continuation
from .owner_eq_prefix_index import PrefixIndex
from .owner_eq_source_provenance import scan_alternative
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody import unseal_new
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha

RUN=48522948287
AID=16397345897
SIZE=71960176
ARCHIVE_SHA='029752020b19b9d7f3260efbe7bbefc7a25a94c0e1493ca27588ec6b2b6d7c15'
SEALED_SHA='505eb2f7e33e7573b3a059b9d7bd8c984611e913bcc92ebbf7b9b497ec5b2ba2'
RAW_SHA='4f8088d0712bd3bc7b6a3b4e94cda1c874c5de038326b82cb327d2b3c483c799'
REV='3fb599cd24d0699db143f5afb8a12099bb08bb58'
EVIDENCE=Path('evidence/v3-selective-held-source/48522948287/affected-evaluation')
OUT=Path('v3-current-residual-public')
TAG='research-custody-selective-eq-books-20261210'
TITLE='Encrypted selective EQ affected books; unpublished research custody'
BODY='MXM_SELECTIVE_EQ_BOOKS_CIPHERTEXT_ONLY_1\nOriginal sealed result archive only, no keys, plaintext, product, orders or Cloud.'
ASSET='v3-selective-held-evaluation-16397345897-original.zip'
DENIED=('R3_CTRADER_ACCESS_TOKEN','R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN','R3_CTRADER_REFRESH_TOKEN',
        'R3_CTRADER_CLIENT_SECRET','R3_CTRADER_CLI_PASSWORD','R3_CTRADER_OAUTH_PAIR_V1','R3_GITHUB_OAUTH_WRITER_PRIVATE_KEY')

def check():
    s=read(EVIDENCE/'summary.json')
    need(s['Run']==str(RUN) and s['Revision']==REV and s['SealedBooksSha256']==SEALED_SHA and s['RawBooksZipSha256']==RAW_SHA and
        s['Orders']==0 and not s['CloudActivated'] and s['OriginalPredictorsRefitted']==0 and len(s['Iterations'])==3,'CURRENT_RESIDUAL_PINNED_PROOF')
    p=repair.check(repair.RESIDUAL);prior.check()
    return s,p

def authority():
    need(os.environ.get('GITHUB_EVENT_NAME')=='push' and os.environ.get('GITHUB_REF')=='refs/heads/main' and
        os.environ.get('GITHUB_ACTOR_ID')=='322088485' and os.environ.get('GITHUB_RUN_ATTEMPT')=='1' and
        not any(os.environ.get(k) for k in DENIED),'CURRENT_RESIDUAL_OWNER_EVENT')

def validate_release(r):
    need(r['tag_name']==TAG and r['draft'] and r['published_at'] is None and r['name']==TITLE and r['body']==BODY,
        'CURRENT_RESIDUAL_DRAFT_ONLY')
    return r

def sealed_member(path):
    need(path.stat().st_size==SIZE and sha(path)==ARCHIVE_SHA,'CURRENT_RESIDUAL_ARCHIVE_EXACT')
    with zipfile.ZipFile(path) as z:
        need(z.namelist()==['affected-books.sealed'] and z.testzip() is None,'CURRENT_RESIDUAL_SEALED_ONLY')
        raw=z.read('affected-books.sealed')
    need(hashlib.sha256(raw).hexdigest()==SEALED_SHA,'CURRENT_RESIDUAL_ENVELOPE_EXACT')
    return raw

def preserve():
    check();authority();need(not os.environ.get('R3_CUSTODY_PRIVATE_KEY_PEM'),'CURRENT_RESIDUAL_NO_CUSTODY_KEY')
    OUT.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory() as work:
        path=Path(work)/ASSET
        meta=remote.api(f'actions/artifacts/{AID}')
        need(meta['workflow_run']['id']==RUN and meta['workflow_run']['head_sha']==REV and
            meta['size_in_bytes']==SIZE and meta['digest']=='sha256:'+ARCHIVE_SHA and not meta['expired'],'CURRENT_RESIDUAL_ARTIFACT_BINDING')
        with path.open('wb') as f:remote.gh(['api',f'repos/{remote.REPO}/actions/artifacts/{AID}/zip'],f)
        sealed_member(path)
        releases=json.loads(remote.gh(['api','--paginate','--slurp',f'repos/{remote.REPO}/releases?per_page=100']))
        found=[x for page in releases for x in page if x['tag_name']==TAG];need(len(found)<=1,'CURRENT_RESIDUAL_UNIQUE_DRAFT')
        if found:r=found[0]
        else:
            request=Path(work)/'draft.json'
            remote.write(request,dict(tag_name=TAG,target_commitish=os.environ['GITHUB_SHA'],name=TITLE,body=BODY,draft=True,prerelease=True,make_latest='false'))
            r=json.loads(remote.gh(['api','--method','POST',f'repos/{remote.REPO}/releases','--input',str(request)]))
        validate_release(r)
        asset=remote.upload(path,r['id'],tag=TAG);whole=hashlib.sha256()
        need(remote.remote_readback(asset,whole)==SIZE and whole.hexdigest()==ARCHIVE_SHA,'CURRENT_RESIDUAL_REMOTE_EXACT')
        validate_release(remote.api(f"releases/{r['id']}"))
        remote.write(OUT/'books-custody.json',dict(OriginalRun=RUN,OriginalArtifact=AID,ArchiveSha256=ARCHIVE_SHA,
            SealedMemberSha256=SEALED_SHA,ReleaseId=r['id'],Asset=asset,CompleteRemoteReadbackVerified=True,
            Published=False,SourceDecrypted=False,Orders=0,CloudActivated=False,Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA']))
        with open(os.environ['GITHUB_OUTPUT'],'a') as f:f.write(f"release_id={r['id']}\nasset_id={asset['AssetId']}\n")

RESTORE_REG=Path('ops/v3-current-residual-restore-20261210.json')
RESTORE_RECEIPT=Path('evidence/v3-current-residual/48531663104/books-custody.json')
RESTORE_OUT=Path('v3-current-restored-ciphertext')

def restore_registration():
    p=read(RESTORE_REG);proof=read(RESTORE_RECEIPT)
    need(p==dict(Study='OWNER_V3_CURRENT_RESIDUAL_RESTORE_1',OriginalCustodyRun=48531663104,OriginalCustodyArtifact=16398049853,
        ReleaseId=476542499,AssetId=859983685,ArchiveBytes=SIZE,ArchiveSha256=ARCHIVE_SHA,Orders=0,CloudActivated=False,ReuploadReleaseAsset=False)
        and proof['Run']==str(p['OriginalCustodyRun']) and proof['ReleaseId']==p['ReleaseId'] and proof['Asset']['AssetId']==p['AssetId']
        and proof['Asset']['Bytes']==SIZE and proof['ArchiveSha256']==ARCHIVE_SHA and proof['CompleteRemoteReadbackVerified']
        and proof['Published'] is False and proof['SourceDecrypted'] is False,'CURRENT_RESIDUAL_RESUME_EXACT_CUSTODY_BINDING')
    return p

def restore():
    check();authority();need(not os.environ.get('R3_CUSTODY_PRIVATE_KEY_PEM'),'CURRENT_RESTORE_CIPHERTEXT_ONLY_NO_KEY')
    if os.environ.get('RESTORE_MODE')=='resume':
        p=restore_registration();rid=p['ReleaseId'];aid=p['AssetId']
    else:
        need(os.environ.get('RESTORE_MODE')=='initial','CURRENT_RESTORE_EXPLICIT_MODE')
        rid=int(os.environ['BOOKS_RELEASE_ID']);aid=int(os.environ['BOOKS_ASSET_ID'])
    validate_release(remote.api(f'releases/{rid}'))
    matches=[x for x in remote.assets(rid) if x['id']==aid and x['name']==ASSET]
    need(len(matches)==1 and matches[0]['size']==SIZE and matches[0]['digest']=='sha256:'+ARCHIVE_SHA,'CURRENT_RESIDUAL_RESTORE_ASSET')
    RESTORE_OUT.mkdir(mode=0o700,exist_ok=False);path=RESTORE_OUT/ASSET
    with path.open('wb') as f:remote.gh(['api','-H','Accept: application/octet-stream',f'repos/{remote.REPO}/releases/assets/{aid}'],f)
    sealed_member(path);validate_release(remote.api(f'releases/{rid}'))
    OUT.mkdir(exist_ok=True)
    record=dict(OriginalRun=RUN,OriginalArtifact=AID,ReleaseId=rid,AssetId=aid,ArchiveBytes=SIZE,ArchiveSha256=ARCHIVE_SHA,
        SealedMemberSha256=SEALED_SHA,RestoredFromDraft=True,ReuploadReleaseAsset=False,Published=False,
        SourceDecrypted=False,Orders=0,CloudActivated=False,Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA'])
    write(RESTORE_OUT/'restore-receipt.json',record);write(OUT/'restore-receipt.json',record)

DIAGNOSE_REG=Path('ops/v3-current-residual-diagnose-20261210.json')

def diagnose_registration():
    p=read(DIAGNOSE_REG)
    need(p==dict(Study='OWNER_V3_CURRENT_RESIDUAL_DIAGNOSE_1',RestoreRun=48534137261,RestoreRevision='93197b8d2502f2a401f7b40c70520b45a02652ad',
        RestoredArtifact=16401030606,RestoredArtifactSha256='ecd4d58c5a0196049764c25d16f974d50d2ef28c489cdf6e8a28b114bf4a47f6',
        RestorationProofArtifact=16400935732,RestorationProofSha256='e7960d855e68df1e42bab1c9aa6b6cd3bc4b621c9f87178e331a59e26b27e824',
        Orders=0,CloudActivated=False,RepeatRestore=False),'CURRENT_RESIDUAL_DIAGNOSE_RESUME_REGISTRATION')
    restore_registration()
    return p

def prepare(work):
    s,p=check();authority();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    if os.environ.get('DIAGNOSE_MODE')=='diagnose':
        d=diagnose_registration();restored=work/'restored';receipt=work/'restoration-proof'
        verified_download(d['RestoredArtifact'],d['RestoreRun'],d['RestoredArtifactSha256'],restored)
        verified_download(d['RestorationProofArtifact'],d['RestoreRun'],d['RestorationProofSha256'],receipt)
        proof=read(restored/'restore-receipt.json');need(proof==read(receipt/'restore-receipt.json'),'CURRENT_RESIDUAL_DUAL_RESTORE_RECEIPT')
        expected_run=str(d['RestoreRun']);expected_rev=d['RestoreRevision']
    else:
        restored=Path(os.environ['RESTORED_BOOKS_DIRECTORY']);proof=read(restored/'restore-receipt.json')
        expected_run=os.environ['GITHUB_RUN_ID'];expected_rev=os.environ['GITHUB_SHA']
    registered=restore_registration() if RESTORE_REG.exists() else None
    if registered is not None:
        need(proof['ReleaseId']==registered['ReleaseId'] and proof['AssetId']==registered['AssetId'],'CURRENT_RESIDUAL_REGISTERED_RESTORE_IDENTITY')
    need(proof['Run']==expected_run and proof['Revision']==expected_rev and
        proof['OriginalArtifact']==AID and proof['OriginalRun']==RUN and proof['ArchiveBytes']==SIZE and
        proof['ArchiveSha256']==ARCHIVE_SHA and proof['SealedMemberSha256']==SEALED_SHA and proof['RestoredFromDraft'] and
        not proof['Published'] and not proof['SourceDecrypted'] and not proof['ReuploadReleaseAsset'],'CURRENT_RESIDUAL_RESTORED_CIPHERTEXT_HANDOFF')
    rid=proof['ReleaseId'];aid=proof['AssetId'];path=restored/ASSET
    raw=unseal_new(sealed_member(path),os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode(),str(RUN))
    need(hashlib.sha256(raw).hexdigest()==RAW_SHA,'CURRENT_RESIDUAL_RAW_ZIP_EXACT')
    (work/'books.zip').write_bytes(raw)
    verified_download(p['OriginalArtifact'],p['OriginalRun'],p['OriginalZipSha256'],work/'baseline')
    verified_download(*prior.ALTERNATIVE,work/'alternative')
    write(work/'binding.json',dict(ReleaseId=rid,AssetId=aid,RawSha256=RAW_SHA,
        RegistrySha256=sha(work/'alternative/verified-valuation-registry.json')))

def checked_book(raw,expected,cost):
    need(hashlib.sha256(raw).hexdigest()==expected,'CURRENT_RESIDUAL_BOOK_SHA')
    b=json.loads(raw,parse_float=Decimal);continuation.held_demands(b,cost);return b

def filter_conflicts(matches,conflicts):
    return {k:x for k,x in matches.items() if not any((k[0],k[1])==(n,s) and
        x['Witness']['At']<=at<=x['Witness']['SearchThrough'] for n,s,at in conflicts)}

def diagnose(work):
    s,p=check();need(not any(os.environ.get(k) for k in (*DENIED,'GH_TOKEN','R3_CUSTODY_PRIVATE_KEY_PEM')),'CURRENT_RESIDUAL_CREDENTIAL_FREE')
    binding=read(work/'binding.json');registry=work/'alternative/verified-valuation-registry.json'
    need(sha(work/'books.zip')==binding['RawSha256']==RAW_SHA and sha(registry)==binding['RegistrySha256'],'CURRENT_RESIDUAL_RESTORE_BINDING')
    demands=collections.defaultdict(set)
    for t in p['Targets']:
        for side in ('BID','ASK'):
            demands[t['Symbol'],side].update(t['At']+300000*i for i in range(t['Count']))
    used=collections.defaultdict(set);books={};steps=[]
    for c in s['Iterations'][0]['Comparisons']:
        name,cost=c['Source'],c['Cost']
        path=work/'baseline/corrected'/name/f'book-V3_COHERENT_EXPERT-S{cost}.json'
        books[name,cost]=checked_book(path.read_bytes(),c['BeforeBookSha256'],cost)
    expected=prior.check()['ExpectedRegistryRows'];start=time.monotonic()
    with zipfile.ZipFile(work/'books.zip') as archive, PrefixIndex(registry,work/'prefix.sqlite',expected) as index:
        need(len(archive.namelist())==len(set(archive.namelist())) and archive.testzip() is None,'CURRENT_RESIDUAL_BOOK_ARCHIVE_CRC')
        build_seconds=time.monotonic()-start
        for iteration in s['Iterations']:
            idx=iteration['Index']
            targets={k:continuation.held_demands(b,k[1]) for k,b in books.items()}
            for rows in targets.values():
                for x in rows:
                    for side in ('BID','ASK'):demands[x['Symbol'],side].add(x['At'])
            matches,conflicts,_=index.query(demands);matches=filter_conflicts(matches,conflicts)
            paired={k:{(r['Symbol'],r['At']) for r in rows if all((r['Symbol'],side,r['At']) in matches for side in ('BID','ASK'))}
                for k,rows in targets.items()}
            expected_affected={(c['Source'],c['Cost']) for c in iteration['Comparisons']}
            if idx>0:need({k for k in books if paired[k]-used[k]}==expected_affected,'CURRENT_RESIDUAL_HISTORICAL_AFFECTED_PARITY')
            detail=[]
            for k,rows in sorted(targets.items()):
                targets_set={(r['Symbol'],r['At']) for r in rows};classes=collections.Counter()
                for symbol,at in targets_set:
                    keys=[(symbol,side,at) for side in ('BID','ASK')]
                    n=sum(key in matches for key in keys)
                    label=('NEW_PAIR' if (symbol,at) not in used[k] else 'ALREADY_USED_PAIR') if n==2 else (
                        'CONFLICT' if any(key in conflicts for key in keys) else 'ONE_SIDE_ONLY' if n==1 else 'NO_ELIGIBLE_PAIR')
                    classes[label]+=1
                detail.append(dict(Source=k[0],Cost=k[1],UnknownEquityClocks=sum(x['ConditionalEquityEur'] is None for x in books[k]['Curve']),
                    HeldSymbolClocks=len(targets_set),SupportClasses=dict(classes),NewPairedClocks=len(paired[k]-used[k]),HistoricallyReevaluated=k in expected_affected))
            for k in expected_affected:used[k]|=paired[k]
            for c in iteration['Comparisons']:
                name,cost=c['Source'],c['Cost'];path=f'{idx}/{name}/book-V3_COHERENT_EXPERT-S{cost}.json'
                books[name,cost]=checked_book(archive.read(path),c['AfterBookSha256'],cost)
            steps.append(dict(Iteration=idx,Books=detail,ConflictingDemandSides=len(conflicts)))
        # Final trajectory, including clocks not examined before the original resource stop.
        final_targets={k:continuation.held_demands(b,k[1]) for k,b in books.items()}
        for rows in final_targets.values():
            for x in rows:
                for side in ('BID','ASK'):demands[x['Symbol'],side].add(x['At'])
        indexed=index.query(demands);start=time.monotonic();legacy=scan_alternative(registry,demands,expected)
        oracle_seconds=time.monotonic()-start
        need(indexed==legacy and list(indexed[0].items())==list(legacy[0].items()),'CURRENT_RESIDUAL_AUTHENTIC_ORDERED_ORACLE_PARITY')
        matches=filter_conflicts(indexed[0],indexed[1]);final=[]
        for k,rows in sorted(final_targets.items()):
            pairs={(r['Symbol'],r['At']) for r in rows};supported={x for x in pairs if all((x[0],side,x[1]) in matches for side in ('BID','ASK'))}
            final.append(dict(Source=k[0],Cost=k[1],UnknownEquityClocks=sum(x['ConditionalEquityEur'] is None for x in books[k]['Curve']),
                HeldSymbolClocks=len(pairs),PairedClocks=len(supported),NewPairedClocks=len(supported-used[k]),
                MissingOrConflictingClocks=len(pairs-supported)))
        OUT.mkdir(exist_ok=True);write(OUT/'diagnosis.json',dict(OriginalRun=RUN,RestoredRelease=binding['ReleaseId'],
            RestoredAsset=binding['AssetId'],ExactBooksRestored=True,RegistryRowsIndexed=index.count,
            RegistryCandidateRowsCumulative=index.candidate_rows,LegacyQualificationRows=legacy[2],OrderedOracleParity=True,
            IndexBuildSeconds=round(build_seconds,3),OracleSeconds=round(oracle_seconds,3),HistoricalIterations=steps,Final=final,
            PolicyEvaluations=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,ContinuousDrawdownCertified=False,
            WholeEstateCoverageCertified=False,Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA']))

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','preserve','restore','prepare','diagnose']);a.add_argument('--work',type=Path);v=a.parse_args()
    if v.stage in ('prepare','diagnose'):globals()[v.stage](v.work)
    else:
        globals()[v.stage]()
        if v.stage=='check' and RESTORE_REG.exists():restore_registration()
        if v.stage=='check' and DIAGNOSE_REG.exists():diagnose_registration()
