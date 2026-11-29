"""Restore original Ridge forecasts and last fully committed S0 phase, not partial writes."""
import argparse,gzip,hashlib,json,os,shutil
from pathlib import Path
from .decode import need
from .custody import unseal_new
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_estate_staged_recovery as staged
from . import owner_causal_ridge_common_book as ridge
REG=Path('research/ridge_checkpoint_resume_1.json')
def check():
    p=read(REG);ridge.check()
    need(p['Study']=='RIDGE_AUTHENTICATED_CHECKPOINT_RESUME_1' and p['PreviousRun']==46191491520 and
        p['PhaseThrough']==1792972800000 and len(p['PreviousRevision'])==40 and set(p['Artifacts'])=={'Source','Public','Books','EstatePublic'} and
        len({s['Id'] for s in p['Artifacts'].values()})==4 and all(len(s['Sha256'])==64 for s in p['Artifacts'].values()) and
        p['Orders']==p['SourceBrokerRequests']==0 and not p['CloudActivated'] and not p['RecomputeCompletedEstate'],'RIDGE_RESUME_REGISTRATION')
    return p
def fetch(p,name,dest):
    a=p['Artifacts'][name];verified_download(a['Id'],p['PreviousRun'],a['Sha256'],dest)
def restore_phase(p,work,receipt):
    run=str(p['PreviousRun']);key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    cipher=work/'checkpoint-cipher';fetch(p,'Books',cipher)
    public=read(cipher/'checkpoint-receipt.json');sealed=(cipher/'manifest.sealed').read_bytes()
    need(hashlib.sha256(sealed).hexdigest()==public['ManifestCipherSha256'],'RIDGE_RESUME_MANIFEST_SHA')
    m=json.loads(gzip.decompress(unseal_new(sealed,key,run)))
    need(m=={k:v for k,v in public.items() if k!='ManifestCipherSha256'} and m['RunId']==run and m['Study']==ridge.STUDY and
        m['SourceSha256']==receipt['SourceSha256'] and m['ProtocolSha256']==receipt['ProtocolSha256'] and
        m['Orders']==0 and not m['CloudActivated'] and len(m['Files'])==m['ExpectedFiles'] and
        len({x['Path'] for x in m['Files']})==len(m['Files']),'RIDGE_RESUME_AUTHENTIC_MANIFEST')
    prefix=f"S0/checkpoints/{p['PhaseThrough']}/"
    chosen={x['Path'][len(prefix):]:x for x in m['Files'] if x['Path'].startswith(prefix)}
    need('resume.json' in chosen and len(chosen)==10 and all(Path(n).name==n for n in chosen),'RIDGE_RESUME_PHASE_INVENTORY')
    root=work/'restored-phase';root.mkdir(mode=0o700)
    for name,row in chosen.items():
        dest=root/name;h=hashlib.sha256();offset=0
        with dest.open('xb') as out:
            for part in row['Parts']:
                n=part['File'];need(Path(n).name==n,'RIDGE_RESUME_SAFE_PART')
                raw=(cipher/n).read_bytes();need(hashlib.sha256(raw).hexdigest()==part['CipherSha256'],'RIDGE_RESUME_CIPHER_SHA')
                clear=gzip.decompress(unseal_new(raw,key,run))
                need(offset==part['Offset'] and len(clear)==part['Bytes'] and hashlib.sha256(clear).hexdigest()==part['PlainSha256'],'RIDGE_RESUME_PART_PARITY')
                out.write(clear);h.update(clear);offset+=len(clear)
        need(offset==row['Bytes'] and h.hexdigest()==row['Sha256'],'RIDGE_RESUME_FILE_SHA')
    state=read(root/'resume.json')
    need(state['Version']=='FACTORIAL_REPLAY_V1' and state['Through']==p['PhaseThrough'] and state['LastClock']<state['Through'] and
        state['Binding']['RunnerRevision']==p['PreviousRevision'] and state['Binding']['Source']==receipt['SourceSha256'] and
        state['Binding']['Protocol']==receipt['ProtocolSha256'] and set(state['Files'])==set(chosen)-{'resume.json'} and
        all(chosen[n]['Sha256']==h for n,h in state['Files'].items()),'RIDGE_RESUME_STATE_BINDING')
    # The native restore revalidates every original binding and file SHA.
    # Only the runner revision changes; no ledger, observer, clock or model bytes change.
    state['Binding']['RunnerRevision']=os.environ['GITHUB_SHA'];write(root/'resume.json',state)
    proof=dict(Study=p['Study'],PriorRun=p['PreviousRun'],PriorArtifact=p['Artifacts']['Books'],
        OriginalResumeSha256=chosen['resume.json']['Sha256'],NewResumeSha256=sha(root/'resume.json'),
        SourceSha256=receipt['SourceSha256'],ProtocolSha256=receipt['ProtocolSha256'],Through=state['Through'],
        Clocks=state['Clocks'],CalibrationFits=state['CalibrationFits'],UnchangedFiles=state['Files'],
        OriginalRevision=p['PreviousRevision'],NewRevision=os.environ['GITHUB_SHA'],Orders=0,CloudActivated=False)
    write(ridge.REPORT/'ridge-resume-receipt.json',proof);print('RIDGE_AUTHENTICATED_RESUME '+exact_json(proof),flush=True)
    shutil.rmtree(cipher)
    return root/'resume.json'
def evaluate(work):
    p=check();work.mkdir(mode=0o700,parents=True)
    fetch(p,'Public',ridge.REPORT);receipt=read(ridge.REPORT/'source-receipt.json')
    spec=dict(p['Artifacts']['Source'],RunId=p['PreviousRun'])
    source=work/'ridge-source';manifest=staged.restore_artifact(spec,source)
    need(manifest['Study']==ridge.STUDY and manifest['SourceSha256']==receipt['SourceSha256']==sha(source/'source.json') and
        manifest['ProtocolSha256']==receipt['ProtocolSha256']==sha(source/'plan.json'),'RIDGE_RESUME_SOURCE')
    for n in ('source.json','plan.json','forecasts.json'):shutil.move(source/n,work/n)
    root,estate_receipt=staged.restore_source(work/'estate-parent')
    need(estate_receipt['SourceSha256']==receipt['Evidence']['OriginalSourceSha256'] and
        estate_receipt['ProtocolSha256']==receipt['Evidence']['OriginalProtocolSha256'],'RIDGE_RESUME_ESTATE_SOURCE')
    (work/'estate').mkdir();shutil.move(root/'verified-protection',work/'estate/verified-protection')
    shutil.rmtree(work/'estate-parent')
    fetch(p,'EstatePublic',work/'original');summary=read(work/'original/summary.json')
    need(summary['CommonBookEvaluations']==15 and summary['SourceSha256']==estate_receipt['SourceSha256'] and
        summary['Orders']==0 and not summary['CloudActivated'],'RIDGE_RESUME_ESTATE_COMPLETED')
    registry=ridge.estate.risk.restore_registry(work,ridge.check())
    write(work/'prepared-paths.json',dict(Registry=str(registry),RegistrySha256=sha(registry),
        SourceSha256=receipt['SourceSha256'],ProtocolSha256=receipt['ProtocolSha256']))
    resume=restore_phase(p,work,receipt)
    ridge.evaluate(work,prepared=True,continuation=resume)
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work)
