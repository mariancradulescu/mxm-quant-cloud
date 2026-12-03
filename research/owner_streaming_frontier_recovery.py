"""Authenticate latest complete S0/S1/S2 frontiers and publish each new boundary.
Only custody readback of existing source; no broker calls or account commands.
"""
import argparse,gzip,hashlib,json,os,shutil,subprocess
from pathlib import Path
from . import owner_original_stage_recovery as old
from . import owner_original_stage_feedback as original
from .bounded_exact_json import write
from .custody import unseal_new
from .decode import need
from .merge_eur_scenarios import read
from .verified_research_cache import sha,seal_files
from .custody_new import derive_recipient
from .owner_earlier_lifecycle_digest_recovery import verified_download

PINS={0:(15687874301,47039569231,'81dd2c2659e88d9d44b74a3b8ebf1e9dbd2000ce02c6d264611ee4bde3d85c6b'),
 1:(15693037976,47049186776,'48b626760c69a02c16a5671254df1cefb1d18d6fce937512757257e7eaf09ed6'),
 2:(15694186980,47050467244,'64bed4667b6ca1fd97c171281478355a5b14c6867836d775b49f386ca9f34172')}

def inventory(manifest,plan):
    groups={}
    need(len({r['Path'] for r in manifest['Files']})==len(manifest['Files']),'STREAMING_DUPLICATE_MANIFEST_PATH')
    for row in manifest['Files']:
        p=Path(row['Path']);need(not p.is_absolute() and '..' not in p.parts,'STREAMING_SAFE_FILE_PATH')
        if len(p.parts)==3 and p.parts[0]=='checkpoints' and p.parts[1].isdigit():
            groups.setdefault(int(p.parts[1]),{})[p.name]=row
    valid=[at for at,files in groups.items() if plan['SelectionFrom']<at<=plan['End'] and
        old.REQUIRED<=files.keys() and all(files[n]['Bytes']>0 for n in old.REQUIRED)]
    need(bool(valid),'STREAMING_COMPLETE_BOUNDARY_MISSING')
    through=max(valid)
    return through,{n:groups[through][n] for n in sorted(old.REQUIRED)},[
        dict(Through=at,Complete=old.REQUIRED<=files.keys(),Files=sorted(files)) for at,files in sorted(groups.items())]

def prepare(work,cost):
    original.prepare(work,origin_run=str(old.RUN),origin_revision=old.REVISION)
    need(sha(work/'grid-source.json')==old.SOURCE and sha(work/'grid-plan.json')==old.PROTOCOL,'STREAMING_ORIGINAL_SOURCE_IDENTITY')
    folder=work/'sealed-parent';artifact,run,digest=PINS[cost]
    verified_download(artifact,run,digest,folder)
    public=read(folder/'checkpoint-receipt.json');cipher=(folder/'manifest.sealed').read_bytes()
    need(hashlib.sha256(cipher).hexdigest()==public['ManifestCipherSha256'],'STREAMING_MANIFEST_CIPHER_HASH')
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    manifest=json.loads(gzip.decompress(unseal_new(cipher,key,str(run))))
    need(manifest['RunId']==str(run) and manifest['Complete'] and manifest['Study']==original.STUDY and
        manifest['SourceSha256']==old.SOURCE and manifest['ProtocolSha256']==old.PROTOCOL and
        manifest['ExpectedFiles']==len(manifest['Files']) and manifest['Orders']==0 and not manifest['CloudActivated'],
        'STREAMING_AUTHENTIC_MANIFEST_BINDING')
    plan=read(work/'grid-plan.json');through,rows,frontiers=inventory(manifest,plan);dest=work/'resume';dest.mkdir(mode=0o700)
    selection={}
    if through>plan['EvaluationFrom']:
        wanted={n+'.json' for n in original.IDS}|{'CASH_MARKET_TIME.json'}
        selection={Path(r['Path']).name:r for r in manifest['Files'] if
            r['Path'].startswith('checkpoints/'+str(plan['EvaluationFrom'])+'/') and Path(r['Path']).name in wanted}
        need(set(selection)==wanted,'STREAMING_ORIGINAL_SELECTION_BOUNDARY_MISSING')
        (dest/'selection').mkdir(mode=0o700)
    for name,row in [*rows.items(),*(('selection/'+n,r) for n,r in selection.items())]:
        offset=0;h=hashlib.sha256()
        with (dest/name).open('xb') as target:
            for part in row['Parts']:
                path=Path(part['File']);need(path.name==str(path),'STREAMING_SAFE_PART_PATH')
                cipher=(folder/path).read_bytes()
                need(hashlib.sha256(cipher).hexdigest()==part['CipherSha256'],'STREAMING_PART_CIPHER_SHA')
                raw=gzip.decompress(unseal_new(cipher,key,str(run)))
                need(offset==part['Offset'] and len(raw)==part['Bytes'] and hashlib.sha256(raw).hexdigest()==part['PlainSha256'],
                    'STREAMING_PART_PLAIN_SHA')
                target.write(raw);h.update(raw);offset+=len(raw)
        need(offset==row['Bytes'] and h.hexdigest()==row['Sha256'],'STREAMING_WHOLE_CHECKPOINT_SHA')
    # Only verified ciphertext copies are discarded; parent Actions artifacts
    # and all original results remain immutable in GitHub.
    shutil.rmtree(folder)
    boundary=dict(Version='ORIGINAL_LEGACY_BOUNDARY_RECOVERY_1',Study=original.STUDY,OriginalRunId=str(old.RUN),
        Stress=cost/2,SourceSha256=old.SOURCE,ProtocolSha256=old.PROTOCOL,Through=through,
        Files={name:row['Sha256'] for name,row in rows.items()})
    if selection:boundary['SelectionFiles']={n:r['Sha256'] for n,r in selection.items()}
    write(dest/'original-stage-recovery.json',boundary)
    write(original.OUT/'streaming-recovery-registration.json',dict(OriginalRun=old.RUN,OriginalEconomicRevision=old.REVISION,
        ActualRun=os.environ['GITHUB_RUN_ID'],ActualRevision=os.environ['GITHUB_SHA'],Cost=cost,Archive=PINS[cost],
        ArchiveBytesAuthenticated=True,ManifestAuthenticated=True,CompleteBoundaryFilesAuthenticated=True,
        NativeSemanticIdentityVerified=False,Boundary=boundary,FrontierInventory=frontiers,
        CompletedPrefixPolicyAdvances=0,IncompleteLaterFrontiersConservedInParent=True,
        UncommittedSuffixMayBeRecomputed=True,EachAlternativeCapitalEur=300,AlternativeCapitalSummed=False,
        GcHeapHardLimitIsOwnerConstraint=False,CloudAutonomousRecoveryCertified=False,
        SourceBrokerRequests=0,Orders=0,CloudActivated=False))
    print('STREAMING_LATEST_COMPLETE_FRONTIER_AUTHENTICATED',cost,through,flush=True)

def evaluate(work,cost):
    os.environ['MXM_ORIGINAL_RESOURCE_LOG']=str((original.OUT/'native-resource-usage.txt').resolve())
    os.environ['MXM_ORIGINAL_DURABLE_FRONTIERS']='1';os.environ['MXM_STREAMING_COST']=str(cost)
    old.evaluate(work,cost)

def publish(checkpoint):
    need(set(p.name for p in checkpoint.glob('*.json'))>=old.REQUIRED,'STREAMING_PUBLISH_COMPLETE_FRONTIER')
    receipt=read(original.OUT/'source-receipt.json');need(receipt['SourceSha256']==old.SOURCE and
        receipt['ProtocolSha256']==old.PROTOCOL,'STREAMING_PUBLISH_SOURCE_BINDING')
    public,_=derive_recipient(os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode())
    root=Path(os.environ['RUNNER_TEMP'])/('sealed-frontier-'+checkpoint.name)
    seal_files([(checkpoint/n,Path('checkpoints')/checkpoint.name/n) for n in sorted(old.REQUIRED)],root,public,
        os.environ['GITHUB_RUN_ID'],original.STUDY,old.SOURCE,protocol_sha=old.PROTOCOL)
    name='original-stream-S'+os.environ['MXM_STREAMING_COST']+'-frontier-'+checkpoint.name
    subprocess.run(['node','research/actions/streaming-recovery/upload.cjs',str(root),name,
        str(original.OUT/(name+'-publication.json'))],check=True)
    prefix=checkpoint.parent.parent/'original-boundary-recovery.json'
    if prefix.is_file():shutil.copyfile(prefix,original.OUT/prefix.name)
    shutil.rmtree(root)

def check():
    old.check();need(set(PINS)=={0,1,2},'STREAMING_THREE_FAILED_SCENARIOS')
    rows=[dict(Path='checkpoints/20/'+n,Bytes=1) for n in old.REQUIRED]
    rows.append(dict(Path='checkpoints/25/CONTROL.json',Bytes=2))
    through,files,frontiers=inventory(dict(Files=rows),dict(SelectionFrom=10,End=30))
    need(through==20 and set(files)==old.REQUIRED and not frontiers[-1]['Complete'],'STREAMING_PARTIAL_FRONTIER_REGRESSION')

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('stage',choices=['check','prepare','evaluate','publish']);p.add_argument('--cost',type=int,choices=[0,1,2])
    p.add_argument('--work',type=Path);p.add_argument('--checkpoint',type=Path);a=p.parse_args()
    if a.stage=='check':check()
    if a.stage=='prepare':prepare(a.work,a.cost)
    if a.stage=='evaluate':evaluate(a.work,a.cost)
    if a.stage=='publish':publish(a.checkpoint)
