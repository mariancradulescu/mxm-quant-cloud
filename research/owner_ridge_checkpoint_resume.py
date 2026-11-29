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
        p['PhaseThrough']==1792972800000 and p['PreviousRevision']=='8aa58c7c107d411bb85af20c96cc7c3d7363d3ee' and p['SupersededRevision']=='b8a594ea514ff44cadb5342986c68b1eac6e22ed' and set(p['Artifacts'])=={'Source','Public','Books','EstatePublic'} and
        len({s['Id'] for s in p['Artifacts'].values()})==4 and all(len(s['Sha256'])==64 for s in p['Artifacts'].values()) and
        p['Orders']==p['SourceBrokerRequests']==0 and not p['CloudActivated'] and not p['RecomputeCompletedEstate'],'RIDGE_RESUME_REGISTRATION')
    return p
def fetch(p,name,dest):
    a=p['Artifacts'][name];verified_download(a['Id'],p['PreviousRun'],a['Sha256'],dest)
def validate_state(p,state,receipt,chosen,report):
    # The checkpoint RunnerRevision is GITHUB_SHA (the Actions run head),
    # not a checkout/action log's unrelated "Commit:" line.
    binding=state['Binding'];files=state['Files']
    checks=dict(Version=state['Version']=='FACTORIAL_REPLAY_V1',Through=state['Through']==p['PhaseThrough'],
        Clock=state['LastClock']<state['Through'],RunnerRevision=binding['RunnerRevision']==p['PreviousRevision'],
        Source=binding['Source']==receipt['SourceSha256'],Protocol=binding['Protocol']==receipt['ProtocolSha256'],
        Inventory=set(files)==set(chosen)-{'resume.json'},
        FileHashes=all(n in chosen and chosen[n]['Sha256']==h for n,h in files.items()))
    audit=dict(Checks=checks,ExpectedRunnerRevision=p['PreviousRevision'],ActualRunnerRevision=binding['RunnerRevision'],
        PreviousRegisteredRevision=p['SupersededRevision'],ExpectedSource=receipt['SourceSha256'],ActualSource=binding['Source'],
        ExpectedProtocol=receipt['ProtocolSha256'],ActualProtocol=binding['Protocol'],ExpectedThrough=p['PhaseThrough'],
        ActualThrough=state['Through'],LastClock=state['LastClock'],ExpectedFiles=sorted(set(chosen)-{'resume.json'}),
        ActualFiles=sorted(files),MismatchedFileHashes=sorted(n for n,h in files.items() if n not in chosen or chosen[n]['Sha256']!=h))
    write(report,audit);print('RIDGE_RESUME_BINDING_AUDIT '+exact_json(audit),flush=True)
    for key,valid in checks.items():need(valid,'RIDGE_RESUME_STATE_BINDING_'+key.upper())
def restore_phase(p,work,receipt):
    # Preserve the original source identity; only checkpoint custody moves.
    if 'RecoveryBooks' in p:
        old=p
        need(old['RecoveryRun']==46287041348 and old['RecoveryRevision']=='f723b0796d1b351304f0d5881605416af3738610' and
            old['RecoveryPhaseThrough']==1794787200000 and old['RecoveryBooks']['Id']==15321233019 and
            old['RecoveryBooks']['Sha256']=='5dd980862170c41b757800779d0a9979a2fb36da7eb0bfa4cb57c8c0e0ae3d68','RIDGE_LATER_CUSTODY_BINDING')
        p=dict(p,PreviousRun=old['RecoveryRun'],PreviousRevision=old['RecoveryRevision'],
            PhaseThrough=old['RecoveryPhaseThrough'],Artifacts=dict(old['Artifacts'],Books=old['RecoveryBooks']))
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
    validate_state(p,state,receipt,chosen,ridge.REPORT/'ridge-resume-binding-audit.json')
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
