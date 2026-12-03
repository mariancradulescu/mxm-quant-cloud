"""Resume interrupted original-stage research, never production Cloud recovery.

Reproduce the exact original registration without falsifying current execution
identity. Decrypt only the latest COMPLETE pre-selection boundary. The native
binary uses original economic source plus the separately manifested IO patch.
"""
import argparse,gzip,hashlib,json,os,subprocess
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .custody import unseal_new
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_original_stage_feedback as original

RUN=47039569231
REVISION='792e74eeb043dccb2f5f33bf7ebb224fac86a7ac'
SOURCE='585904273232d4dcee250cf00a29cdfac4799908e79873f88ff50451c4f8ba8a'
PROTOCOL='9465e1c58030d4ed75990cbecbe4f56bbab0b326fbc0ee242c03115b38d6ad25'
PINS={0:dict(Public=(15688303124,'d1b92d3e46720813db6e7417e04f453d13a91e711391e0f8d24cc59f60980a1e'),
             Sealed=(15687874301,'81dd2c2659e88d9d44b74a3b8ebf1e9dbd2000ce02c6d264611ee4bde3d85c6b')),
      1:dict(Public=(15687578214,'3ad580edf8e7ae95be59faefa94ff04d19ea5fbaa190df4e78d563d7aa2a8327'),
             Sealed=(15687454748,'5b6484150420ee3ba474366a80fcdf21793312e4f8b9ca20dc5f58befdb3397c'))}
REQUIRED=set(x+'.json' for x in original.IDS)|{'CASH_MARKET_TIME.json','CONTROL-observer.json','CONTEXT_GN-observer.json'}

def boundary_inventory(manifest,plan):
    groups={}
    for row in manifest['Files']:
        path=Path(row['Path'])
        need(not path.is_absolute() and '..' not in path.parts,'ORIGINAL_RECOVERY_SAFE_MANIFEST_PATH')
        if len(path.parts)==3 and path.parts[0]=='checkpoints' and path.parts[1].isdigit():
            groups.setdefault(int(path.parts[1]),{})[path.name]=row
    valid=[at for at,files in groups.items() if plan['SelectionFrom']<at<=plan['EvaluationFrom'] and
        REQUIRED<=files.keys() and all(files[name]['Bytes']>0 for name in REQUIRED)]
    need(bool(valid),'ORIGINAL_RECOVERY_COMPLETE_BOUNDARY_MISSING')
    at=max(valid);return at,{name:groups[at][name] for name in sorted(REQUIRED)}

def restore_boundary(folder,destination,plan):
    public=read(folder/'checkpoint-receipt.json');cipher=(folder/'manifest.sealed').read_bytes()
    need(hashlib.sha256(cipher).hexdigest()==public['ManifestCipherSha256'],'ORIGINAL_RECOVERY_MANIFEST_CIPHER_HASH')
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    manifest=json.loads(gzip.decompress(unseal_new(cipher,key,str(RUN))))
    need(manifest['RunId']==str(RUN) and manifest['Complete'] and manifest['Study']==original.STUDY and
        manifest['SourceSha256']==SOURCE and manifest['ProtocolSha256']==PROTOCOL and
        manifest['ExpectedFiles']==len(manifest['Files']) and manifest['Orders']==0 and not manifest['CloudActivated'],
        'ORIGINAL_RECOVERY_AUTHENTIC_MANIFEST_BINDING')
    through,rows=boundary_inventory(manifest,plan);destination.mkdir(mode=0o700)
    for name,row in rows.items():
        digest=hashlib.sha256();offset=0
        with (destination/name).open('xb') as target:
            for part in row['Parts']:
                path=Path(part['File']);need(path.name==str(path),'ORIGINAL_RECOVERY_SAFE_PART')
                encrypted=(folder/path).read_bytes()
                need(hashlib.sha256(encrypted).hexdigest()==part['CipherSha256'],'ORIGINAL_RECOVERY_PART_CIPHER_SHA')
                raw=gzip.decompress(unseal_new(encrypted,key,str(RUN)))
                need(offset==part['Offset'] and len(raw)==part['Bytes'] and hashlib.sha256(raw).hexdigest()==part['PlainSha256'],
                    'ORIGINAL_RECOVERY_PART_PLAINTEXT_SHA')
                target.write(raw);digest.update(raw);offset+=len(raw)
        need(offset==row['Bytes'] and digest.hexdigest()==row['Sha256'],'ORIGINAL_RECOVERY_WHOLE_FILE_SHA')
    return through,{name:row['Sha256'] for name,row in rows.items()}

def prepare(work,cost):
    original.check();pins=PINS[cost]
    original.prepare(work,origin_run=str(RUN),origin_revision=REVISION)
    need(sha(work/'grid-source.json')==SOURCE and sha(work/'grid-plan.json')==PROTOCOL,
        'ORIGINAL_RECOVERY_EXACT_SOURCE_PROTOCOL_BYTES')
    public=work.parent/'original-public';sealed=work.parent/'original-sealed'
    verified_download(pins['Public'][0],RUN,pins['Public'][1],public)
    receipt=read(public/'source-receipt.json')
    need(receipt==read(original.OUT/'source-receipt.json') and sha(public/'registered-plan.json')==PROTOCOL,
        'ORIGINAL_RECOVERY_PUBLIC_REGISTRATION_PARITY')
    verified_download(pins['Sealed'][0],RUN,pins['Sealed'][1],sealed)
    plan=read(work/'grid-plan.json');through,files=restore_boundary(sealed,work/'resume',plan)
    native=dict(Version='ORIGINAL_LEGACY_BOUNDARY_RECOVERY_1',Study=original.STUDY,OriginalRunId=str(RUN),
        Stress=cost/2,SourceSha256=SOURCE,ProtocolSha256=PROTOCOL,Through=through,Files=files)
    write(work/'resume/original-stage-recovery.json',native)
    write(original.OUT/'recovery-registration.json',dict(OriginalRun=RUN,OriginalEconomicRevision=REVISION,
        ActualRecoveryRun=os.environ['GITHUB_RUN_ID'],ActualRecoveryRevision=os.environ['GITHUB_SHA'],Cost=cost,
        Pins=pins,NativeBoundary=native,CompletedPolicyPrefixReplayed=False,
        UncommittedSuffixMayBeRecomputed=True,EarlierSourceHeldGapCountersIncomplete=True,
        SourceBrokerRequests=0,Orders=0,CloudActivated=False,CloudAutonomousRecoveryCertified=False))
    print('ORIGINAL_STAGE_COMPLETE_BOUNDARY_RESTORED',cost,through,flush=True)

def evaluate(work,cost):
    native=Path(os.environ['MXM_ORIGINAL_REPLAY_DLL']).resolve();need(native.is_file(),'ORIGINAL_RECOVERY_NATIVE_BINARY')
    old_replay=original.REPLAY
    original.REPLAY=str(native)
    os.environ['MXM_ORIGINAL_STAGE_RECOVERY_DIRECTORY']=str((work/'resume').resolve())
    try:original.evaluate(work,cost)
    finally:original.REPLAY=old_replay;os.environ.pop('MXM_ORIGINAL_STAGE_RECOVERY_DIRECTORY',None)

def check():
    original.check()
    # A partial later directory must never displace a complete earlier boundary.
    plan={'SelectionFrom':10,'EvaluationFrom':30}
    files=[dict(Path='checkpoints/20/'+name,Bytes=1) for name in REQUIRED]
    files.append(dict(Path='checkpoints/27/CONTROL.json',Bytes=2))
    at,rows=boundary_inventory(dict(Files=files),plan)
    need(at==20 and set(rows)==REQUIRED,'ORIGINAL_RECOVERY_PARTIAL_DIRECTORY_REGRESSION')
    need(set(PINS)=={0,1} and len(SOURCE)==len(PROTOCOL)==64,'ORIGINAL_RECOVERY_REGISTERED_FAILED_SCENARIOS')

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('stage',choices=['check','prepare','evaluate','conserve'])
    p.add_argument('--work',type=Path);p.add_argument('--cost',type=int,choices=[0,1]);a=p.parse_args();check()
    if a.stage=='prepare':prepare(a.work,a.cost)
    if a.stage=='evaluate':evaluate(a.work,a.cost)
    if a.stage=='conserve':original.conserve(a.work)
