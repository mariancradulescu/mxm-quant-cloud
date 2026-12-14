"""Exact archive access after Actions expiry, through already accepted custody.

No publication, upload, decryption, source reconstruction or broker access.
Only absence/expiry permits fallback; identity failures are never hidden.
"""
import argparse,hashlib,json,os,tempfile
from pathlib import Path
from . import owner_terminal_ciphertext_custody as remote
from .decode import need
from .github_read_transport import ReadFailure

# Locations of accepted original ciphertext archives, not another source or
# problem registry. Original run/revision/bytes/hashes remain in each study.
LOCATIONS={
    16404622523:(476663664,860372330,'research-custody-v3-joint-books-20261210','v3-joint-alternatives-16404622523-original.zip'),
    16410617028:(476759832,860654031,'research-custody-v3-wait-books-20261210','v3-regime-veto-16410617028-original.zip'),
    16414771046:(476912466,861066341,'research-custody-v3-paired-regime-books-20261210','v3-paired-regime-16414771046-original.zip'),
    16416535963:(476912785,861067345,'research-custody-v3-frontier-regime-books-20261210','v3-frontier-regime-16416535963-original.zip'),
}

def absent(error):
    # The shared GET transport reports an exact structured terminal status.
    # No generic exception string, mixed status or integrity error can
    # authorize an alternate source route.
    return isinstance(error,ReadFailure) and error.original_absent

def restore(path,p,validate,*,custody_only=False):
    path=Path(path);partial=path.with_name(path.name+'.partial')
    need(not path.exists() and not partial.exists(),'DURABLE_RESTORE_NEW_DESTINATION')
    route=None;reason='FORCED_CUSTODY_RESTORE_PROOF' if custody_only else None
    try:
        if not custody_only:
            try:artifact=remote.api(f"actions/artifacts/{p['SealedArtifact']}")
            except ReadFailure as error:
                if not absent(error):raise
                artifact=None;reason='ORIGINAL_METADATA_HTTP_404_OR_410'
            if artifact is not None:
                need(artifact['workflow_run']['id']==p['Run'] and
                    artifact['workflow_run']['head_sha']==p['Revision'] and
                    artifact['size_in_bytes']==p['ArchiveBytes'] and
                    artifact['digest']=='sha256:'+p['ArchiveSha'],'DURABLE_ORIGINAL_IDENTITY')
                if artifact['expired']:reason='ORIGINAL_ACTIONS_EXPIRED'
                else:
                    try:
                        with partial.open('xb') as out:
                            remote.gh(['api',f"repos/{remote.REPO}/actions/artifacts/{p['SealedArtifact']}/zip"],out)
                        route=dict(Kind='ACTIONS_ORIGINAL',ArtifactId=p['SealedArtifact'])
                    except ReadFailure as error:
                        if not absent(error):raise
                        partial.unlink(missing_ok=True);reason='ORIGINAL_DOWNLOAD_HTTP_404_OR_410'
        if route is None:
            need(p['SealedArtifact'] in LOCATIONS,'DURABLE_ACCEPTED_CUSTODY_NOT_REGISTERED')
            release_id,asset_id,tag,name=LOCATIONS[p['SealedArtifact']]
            release=remote.api(f'releases/{release_id}')
            need(release['id']==release_id and release['tag_name']==tag and release['draft'] is True and
                release['published_at'] is None,'DURABLE_UNPUBLISHED_RELEASE_IDENTITY')
            matches=[x for x in release['assets'] if x['id']==asset_id or x['name']==name]
            need(len(matches)==1,'DURABLE_UNIQUE_ORIGINAL_ASSET')
            asset=matches[0]
            need(asset['id']==asset_id and asset['name']==name and asset['state']=='uploaded' and
                asset['size']==p['ArchiveBytes'] and asset['digest']=='sha256:'+p['ArchiveSha'],
                'DURABLE_ASSET_IDENTITY')
            with partial.open('xb') as out:
                remote.gh(['api','-H','Accept: application/octet-stream',
                    f'repos/{remote.REPO}/releases/assets/{asset_id}'],out)
            route=dict(Kind='ACCEPTED_DRAFT_RELEASE',ReleaseId=release_id,AssetId=asset_id,Tag=tag,Name=name)
        # The caller verifies the exact original ZIP length, SHA, complete CRC,
        # member roster and sealed member SHA before bytes become usable.
        value=validate(partial)
        os.replace(partial,path)
        receipt=dict(OriginalArtifact=p['SealedArtifact'],OriginalRun=p['Run'],OriginalRevision=p['Revision'],
            ArchiveBytes=p['ArchiveBytes'],ArchiveSha256=p['ArchiveSha'],SealedMemberSha256=p['SealedSha'],
            Route=route,FallbackReason=reason,CompleteOriginalArchiveVerified=True,
            SourceDecrypted=False,Orders=0,CloudActivated=False)
        path.with_name(path.name+'.restore.json').write_text(json.dumps(receipt,sort_keys=True,indent=2)+'\n')
        return value
    finally:partial.unlink(missing_ok=True)

def prove():
    from . import owner_v3_joint_economic_readback as joint
    from . import owner_v3_wait_ciphertext_custody as wait
    from . import owner_v3_negative_adaptation_custody as adaptation
    need(not any(os.environ.get(k) for k in ('R3_CUSTODY_PRIVATE_KEY_PEM','R3_CTRADER_ACCESS_TOKEN',
        'R3_CTRADER_REFRESH_TOKEN','R3_CTRADER_CLI_PASSWORD')),'DURABLE_PROOF_CIPHERTEXT_ONLY')
    rows=[]
    with tempfile.TemporaryDirectory() as folder:
        for p,member in [(joint.check(),'joint-books.sealed'),(wait.check(),'regime-books.sealed'),
            (adaptation.check('paired')[1],'paired-regime-books.sealed'),
            (adaptation.check('frontier')[1],'frontier-regime-books.sealed')]:
            path=Path(folder)/f"{p['SealedArtifact']}.zip"
            cipher=restore(path,p,lambda f:joint.member(f,p,member),custody_only=True)
            need(hashlib.sha256(cipher).hexdigest()==p['SealedSha'],'DURABLE_PROOF_MEMBER');del cipher
            rows.append(json.loads(path.with_name(path.name+'.restore.json').read_text()));path.unlink()
    out=Path('durable-archive-restore-public');out.mkdir(exist_ok=False)
    (out/'readback.json').write_text(json.dumps(dict(Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA'],
        Restores=rows,OriginalActionsArchivesDownloaded=0,Published=False,SourceDecrypted=False,
        Orders=0,CloudActivated=False),indent=2)+'\n')

if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('stage',choices=['prove']);parser.parse_args();prove()
