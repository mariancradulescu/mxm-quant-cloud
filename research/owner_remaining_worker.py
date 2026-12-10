"""Build a version-bound research worker without freezing future development.

No algorithm account, authentication, order, cTrader worker or Cloud session.
The only remote read here is the exact committed ciphertext custody manifest.
"""
import argparse,json,os,re,shutil,subprocess,tempfile
from pathlib import Path
from decimal import Decimal
from .decode import need
from .verified_research_cache import sha
from . import owner_terminal_ciphertext_custody as remote

RECEIPT='remaining-worker-binding.json'
STUDY='OWNER_REMAINING_VERSIONED_NATIVE_WORKER_1'

def journal_blob(spec):
    """Exact Git object from the already conserved complete restoration proof."""
    p=spec['ReadbackJournal'];digest=p['GitBlobSha']
    need(re.fullmatch(r'[0-9a-f]{40}',digest) is not None,'REMAINING_WORKER_JOURNAL_BLOB_ID')
    value=remote.api('git/blobs/'+digest)
    import base64,hashlib
    raw=base64.b64decode(value['content'])
    need(value['encoding']=='base64' and value['sha']==digest and value['size']==len(raw) and
        hashlib.sha1(b'blob '+str(len(raw)).encode()+b'\0'+raw).hexdigest()==digest,
        'REMAINING_WORKER_JOURNAL_GIT_HASH')
    journal=json.loads(raw,parse_float=Decimal)
    need(str(journal['Run'])==str(p['OriginalRun']) and len(journal['Files'])==p['NativeStates'] and
        journal['InputSha256']==p['SourceSha256'] and
        journal['FrontierReconciliation']['UniqueNativeStates']==p['NativeStates'] and
        journal['FrontierReconciliation']['NativeBytesChanged']==0 and
        journal['FrontierReconciliation']['DivergentContinuationsAccepted']==0,
        'REMAINING_WORKER_RECONCILED_JOURNAL')
    return journal

def select(spec,target):
    from . import owner_remaining_incremental as host
    current=os.environ['GITHUB_SHA'];need(re.fullmatch(r'[0-9a-f]{40}',current) is not None,'REMAINING_WORKER_CURRENT_REVISION')
    selection=dict(Study=STUDY,CurrentRevision=current,SourceRevision=current,
        NativeCodeSha256=host.native_fingerprint(),CustodyReceipts=[],BrokerRequests=0,Orders=0,CloudActivated=False)
    if spec is not None:
        host.check();host.authority();document=json.loads(spec.read_text())
        receipts=document.get('Frontiers',[document]);need(receipts and all('Frontiers' not in r for r in receipts),
            'REMAINING_WORKER_EXACT_RECEIPTS')
        manifests=[]
        if 'ReadbackJournal' in document:manifests=[journal_blob(document)]
        with tempfile.TemporaryDirectory() as folder:
            for number,p in enumerate([] if manifests else receipts):
                release=remote.api(f"releases/{p['ReleaseId']}")
                need(release['draft'] and release['published_at'] is None and release['tag_name']==p['Tag']==
                    'research-custody-remaining-incremental-'+str(p['OriginalRun']),'REMAINING_WORKER_UNPUBLISHED_CUSTODY')
                a=p['Manifest'];path=Path(folder)/str(number)
                with path.open('xb') as out:remote.gh(['api','-H','Accept: application/octet-stream',
                    f"repos/{remote.REPO}/releases/assets/{a['AssetId']}"],out)
                need(path.stat().st_size==a['Bytes'] and sha(path)==a['Sha256'],'REMAINING_WORKER_MANIFEST_HASH')
                journal=json.loads(path.read_text())
                need(journal['Study']==host.STUDY and str(journal['Run'])==str(p['OriginalRun']) and
                    journal['RegistrationSha256']==sha(host.REG) and journal['SourcePins']==host.original.PINS and
                    journal['Orders']==journal['SourceBrokerRequests']==0 and not journal['CloudActivated'],
                    'REMAINING_WORKER_MANIFEST_SOURCE')
                manifests.append(journal)
        need(all(j['Study']==host.STUDY and j['RegistrationSha256']==sha(host.REG) and
            j['SourcePins']==host.original.PINS and j['Orders']==j['SourceBrokerRequests']==0 and
            not j['CloudActivated'] for j in manifests),'REMAINING_WORKER_MANIFEST_BINDING')
        digest=manifests[0]['NativeCodeSha256'];revision=manifests[0].get('NativeCodeRevision',manifests[0]['Revision'])
        need(re.fullmatch(r'[0-9a-f]{40}',revision) is not None and re.fullmatch(r'[0-9a-f]{64}',digest) is not None and
            all(m['NativeCodeSha256']==digest for m in manifests),'REMAINING_WORKER_NATIVE_IDENTITY')
        selection.update(SourceRevision=revision,NativeCodeSha256=digest,CustodyReceipts=receipts)
    target.write_text(json.dumps(selection,indent=2)+'\n')
    with Path(os.environ['GITHUB_OUTPUT']).open('a') as out:
        out.write('revision='+selection['SourceRevision']+'\n')
        out.write('frozen='+str(selection['SourceRevision']!=current).lower()+'\n')

def stage(source_root,selection_path,output):
    from .owner_remaining_incremental import native_fingerprint
    need(not any(os.environ.get(k) for k in ('GH_TOKEN','R3_CUSTODY_PRIVATE_KEY_PEM',
        'R3_CTRADER_CLI_PASSWORD','R3_CTRADER_ACCESS_TOKEN','R3_CTRADER_REFRESH_TOKEN')),
        'REMAINING_WORKER_CREDENTIAL_FREE_BUILD')
    selection=json.loads(selection_path.read_text());need(selection['Study']==STUDY and
        native_fingerprint(source_root)==selection['NativeCodeSha256'],'REMAINING_WORKER_FROZEN_SOURCE_HASH')
    revision=subprocess.run(['git','-C',str(source_root),'rev-parse','HEAD'],check=True,
        stdout=subprocess.PIPE,text=True,env={'PATH':os.defpath}).stdout.strip()
    need(revision==selection['SourceRevision'],'REMAINING_WORKER_FROZEN_GIT_REVISION')
    # This directory is the build output of the explicitly checked-out revision.
    source=source_root/'src/Mxm.Replay/bin/Release/net10.0'
    need(not output.exists() and source.is_dir(),'REMAINING_WORKER_FRESH_OUTPUT')
    output.mkdir()
    for path in sorted(source.iterdir()):
        if path.is_file() and path.name!=RECEIPT:shutil.copyfile(path,output/path.name)
    rows=[dict(Name=p.name,Bytes=p.stat().st_size,Sha256=sha(p)) for p in sorted(output.iterdir())]
    names={r['Name'] for r in rows}
    need({'Mxm.Replay.dll','Mxm.Core.dll','Mxm.Replay.deps.json','Mxm.Replay.runtimeconfig.json'}<=names,
        'REMAINING_WORKER_BINARY_ROSTER')
    runtime=json.loads((output/'Mxm.Replay.runtimeconfig.json').read_text())['runtimeOptions']
    need(runtime['tfm']=='net10.0' and runtime['framework']['name']=='Microsoft.NETCore.App' and
        runtime['framework']['version'].startswith('10.'),'REMAINING_WORKER_NET10')
    receipt=dict(selection,Files=rows,TargetFramework='net10.0',NativeSourceRestoredFromGit=True,
        RealCredentialsUsed=False,OfficialAlgorithmWorkerExecuted=False,OnStartExecuted=False,
        EconomicQualification=False,OperationalQualification=False)
    (output/RECEIPT).write_text(json.dumps(receipt,indent=2)+'\n')
    verify_installed(output,lambda:None)

def verify_installed(folder,current_fingerprint):
    path=folder/RECEIPT
    if not path.exists():return current_fingerprint() # Older qualified worker transport remains compatible.
    receipt=json.loads(path.read_text());rows=receipt['Files']
    need(receipt['Study']==STUDY and receipt['TargetFramework']=='net10.0' and
        re.fullmatch(r'[0-9a-f]{40}',receipt['SourceRevision']) is not None and
        re.fullmatch(r'[0-9a-f]{64}',receipt['NativeCodeSha256']) is not None and
        receipt['BrokerRequests']==receipt['Orders']==0 and not receipt['CloudActivated'] and
        not receipt['RealCredentialsUsed'] and not receipt['OfficialAlgorithmWorkerExecuted'] and
        len({r['Name'] for r in rows})==len(rows) and
        {'Mxm.Replay.dll','Mxm.Core.dll','Mxm.Replay.deps.json','Mxm.Replay.runtimeconfig.json'}<=
        {r['Name'] for r in rows},'REMAINING_WORKER_RECEIPT')
    for row in rows:
        name=row['Name'];need(Path(name).name==name and name not in ('.','..',RECEIPT) and
            (folder/name).is_file() and (folder/name).stat().st_size==row['Bytes'] and
            sha(folder/name)==row['Sha256'],'REMAINING_WORKER_INSTALLED_HASH')
    return receipt['NativeCodeSha256']

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('command',choices=['select','stage']);a.add_argument('--spec',type=Path)
    a.add_argument('--selection',type=Path,required=True);a.add_argument('--source-root',type=Path,default=Path('.'))
    a.add_argument('--output',type=Path,default=Path('remaining-worker-bin'));v=a.parse_args()
    if v.command=='select':select(v.spec,v.selection)
    else:stage(v.source_root,v.selection,v.output)
