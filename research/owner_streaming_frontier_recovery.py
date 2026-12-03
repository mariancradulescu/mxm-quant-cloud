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
from .owner_earlier_lifecycle_digest_recovery import verified_download,_gh_read

PINS={0:(15687874301,47039569231,'81dd2c2659e88d9d44b74a3b8ebf1e9dbd2000ce02c6d264611ee4bde3d85c6b'),
 1:(15693037976,47049186776,'48b626760c69a02c16a5671254df1cefb1d18d6fce937512757257e7eaf09ed6'),
 2:(15694186980,47050467244,'64bed4667b6ca1fd97c171281478355a5b14c6867836d775b49f386ca9f34172')}
INTENT=Path('ops/original-streaming-frontier-intent.json')

def checked_pin(pin):
    need(len(pin)==3 and type(pin[0]) is int and pin[0]>0 and type(pin[1]) is int and pin[1]>0 and
        isinstance(pin[2],str) and len(pin[2])==64 and all(c in '0123456789abcdef' for c in pin[2]),'STREAMING_PIN_IDENTITY')
    return tuple(pin)

def registered_intent():
    p=read(INTENT)
    need(p['Study']==original.STUDY and p['SourceSha256']==old.SOURCE and p['ProtocolSha256']==old.PROTOCOL and
        p['Orders']==0 and not p['CloudActivated'] and p['Costs'] and
        len(set(p['Costs']))==len(p['Costs']) and all(type(c) is int and c in PINS for c in p['Costs']),
        'STREAMING_REGISTERED_CONTINUATION_INTENT')
    for cost,pin in p['Pins'].items():
        need(cost in [str(c) for c in p['Costs']],'STREAMING_UNSELECTED_SCENARIO_PIN');checked_pin(pin)
    return p

def selection_rows(manifest,at):
    wanted={n+'.json' for n in original.IDS}|{'CASH_MARKET_TIME.json'}
    return {Path(r['Path']).name:r for r in manifest['Files'] if
        r['Path'].startswith('checkpoints/'+str(at)+'/') and Path(r['Path']).name in wanted}

def authenticated_manifest(folder,run,key):
    public=read(folder/'checkpoint-receipt.json');cipher=(folder/'manifest.sealed').read_bytes()
    need(hashlib.sha256(cipher).hexdigest()==public['ManifestCipherSha256'],'STREAMING_MANIFEST_CIPHER_HASH')
    manifest=json.loads(gzip.decompress(unseal_new(cipher,key,str(run))))
    need(manifest['RunId']==str(run) and manifest['Complete'] and manifest['Study']==original.STUDY and
        manifest['SourceSha256']==old.SOURCE and manifest['ProtocolSha256']==old.PROTOCOL and
        manifest['ExpectedFiles']==len(manifest['Files']) and manifest['Orders']==0 and not manifest['CloudActivated'] and
        len({r['Path'] for r in manifest['Files']})==len(manifest['Files']), 'STREAMING_AUTHENTIC_MANIFEST_BINDING')
    return manifest

def restore_rows(folder,run,key,rows,destination):
    destination.mkdir(mode=0o700,exist_ok=True)
    for name,row in rows.items():
        need(Path(name).name==name,'STREAMING_SAFE_DESTINATION')
        offset=0;h=hashlib.sha256()
        with (destination/name).open('xb') as target:
            for part in row['Parts']:
                path=Path(part['File']);need(path.name==str(path),'STREAMING_SAFE_PART_PATH')
                cipher=(folder/path).read_bytes()
                need(hashlib.sha256(cipher).hexdigest()==part['CipherSha256'],'STREAMING_PART_CIPHER_SHA')
                raw=gzip.decompress(unseal_new(cipher,key,str(run)))
                need(offset==part['Offset'] and len(raw)==part['Bytes'] and hashlib.sha256(raw).hexdigest()==part['PlainSha256'],
                    'STREAMING_PART_PLAIN_SHA')
                target.write(raw);h.update(raw);offset+=len(raw)
        need(offset==row['Bytes'] and h.hexdigest()==row['Sha256'],'STREAMING_WHOLE_CHECKPOINT_SHA')

def selection_parent(run,cost,at):
    endpoint=f"repos/{os.environ['GITHUB_REPOSITORY']}/actions/runs/{run}/artifacts?per_page=100"
    pages=json.loads(_gh_read(['gh','api','--paginate','--slurp',endpoint]))
    matches=[a for page in pages for a in page['artifacts'] if a['name']==f'original-stream-S{cost}-frontier-{at}']
    need(len(matches)<=1,'STREAMING_SELECTION_ARTIFACT_UNIQUE')
    if not matches:return PINS[cost]
    a=matches[0];need(not a['expired'] and a['workflow_run']['id']==run,'STREAMING_SELECTION_ARTIFACT_RUN')
    return checked_pin((a['id'],run,a['digest'].removeprefix('sha256:')))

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
    intent=registered_intent() if INTENT.exists() else None
    if intent:need(cost in intent['Costs'],'STREAMING_SCENARIO_NOT_REGISTERED')
    pin=checked_pin(intent['Pins'].get(str(cost),PINS[cost]) if intent else PINS[cost])
    folder=work/'sealed-parent';artifact,run,digest=pin
    verified_download(artifact,run,digest,folder)
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    manifest=authenticated_manifest(folder,run,key)
    plan=read(work/'grid-plan.json');through,rows,frontiers=inventory(manifest,plan);dest=work/'resume';dest.mkdir(mode=0o700)
    selection={};selection_pin=None
    if through>plan['EvaluationFrom']:
        wanted={n+'.json' for n in original.IDS}|{'CASH_MARKET_TIME.json'}
        selection=selection_rows(manifest,plan['EvaluationFrom']);selection_pin=pin
        selection_folder=folder;selection_run=run
        if set(selection)!=wanted:
            selection_pin=selection_parent(run,cost,plan['EvaluationFrom'])
            need(selection_pin!=pin,'STREAMING_SELECTION_PARENT_MUST_EXTEND_AVAILABLE_EVIDENCE')
            selection_folder=work/'sealed-selection-parent';verified_download(*selection_pin,selection_folder)
            selection_run=selection_pin[1]
            selection=selection_rows(authenticated_manifest(selection_folder,selection_run,key),plan['EvaluationFrom'])
        need(set(selection)==wanted,'STREAMING_ORIGINAL_SELECTION_BOUNDARY_MISSING')
        restore_rows(selection_folder,selection_run,key,selection,dest/'selection')
        if selection_folder!=folder:shutil.rmtree(selection_folder)
    restore_rows(folder,run,key,rows,dest)
    # Only verified ciphertext copies are discarded; parent Actions artifacts
    # and all original results remain immutable in GitHub.
    shutil.rmtree(folder)
    boundary=dict(Version='ORIGINAL_LEGACY_BOUNDARY_RECOVERY_1',Study=original.STUDY,OriginalRunId=str(old.RUN),
        Stress=cost/2,SourceSha256=old.SOURCE,ProtocolSha256=old.PROTOCOL,Through=through,
        Files={name:row['Sha256'] for name,row in rows.items()})
    if selection:boundary['SelectionFiles']={n:r['Sha256'] for n,r in selection.items()}
    write(dest/'original-stage-recovery.json',boundary)
    write(original.OUT/'streaming-recovery-registration.json',dict(OriginalRun=old.RUN,OriginalEconomicRevision=old.REVISION,
        ActualRun=os.environ['GITHUB_RUN_ID'],ActualRevision=os.environ['GITHUB_SHA'],Cost=cost,Archive=pin,SelectionArchive=selection_pin,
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
    for pin in PINS.values():checked_pin(pin)
    # A single-frontier archive legitimately lacks the earlier selection date.
    # Never substitute its later monetary state for original selection.
    need(not selection_rows(dict(Files=rows),10) and len(selection_rows(dict(Files=rows),20))==11,
        'STREAMING_SELECTION_DATE_IS_DISTINCT_FROM_LATEST_FRONTIER')

def intent_output():
    costs=[0,1,2] if os.environ.get('GITHUB_EVENT_NAME')=='pull_request' else registered_intent()['Costs']
    with open(os.environ['GITHUB_OUTPUT'],'a') as output:output.write('costs='+json.dumps(costs)+'\n')

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('stage',choices=['check','prepare','evaluate','publish','intent']);p.add_argument('--cost',type=int,choices=[0,1,2])
    p.add_argument('--work',type=Path);p.add_argument('--checkpoint',type=Path);a=p.parse_args()
    if a.stage=='check':check()
    if a.stage=='prepare':prepare(a.work,a.cost)
    if a.stage=='evaluate':evaluate(a.work,a.cost)
    if a.stage=='publish':publish(a.checkpoint)
    if a.stage=='intent':intent_output()
