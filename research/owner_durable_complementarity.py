"""Recover the exact seven public ZIPs and verify the full frozen receipt."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
from . import owner_economic_complementarity as analysis

EXPECTED='f6a3fe13e984f97a0302a1d56f9bf84181052ba9a453b5281a36fbff537bdcf4'
CODE='e352fd1a7e237dea18242c2fb38172ffb25572fbd78f6f0b1407157a76b4e693'
RUNS={15432102435:46531156613,15431653689:46531156613,15433390281:46531156613,
      15430872051:46527384755,15431520149:46527384755,15429643791:46527384755,
      15488209958:46651087491}

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def verify(root):
    if sha(Path(analysis.__file__))!=CODE:
        raise ValueError('FROZEN_EXECUTABLE_HASH')
    pins={name:(aid,digest) for name,(aid,digest,_) in analysis.PINS.items()}
    pins['adaptive-source-selection-public.zip']=analysis.ADAPTIVE_PIN
    if set(aid for aid,_ in pins.values())!=set(RUNS):
        raise ValueError('FROZEN_ARTIFACT_SET')
    for name,(aid,digest) in pins.items():
        path=root/name
        if not path.is_file():
            raise ValueError('MISSING_ARCHIVE '+name)
        if sha(path)!=digest:
            raise ValueError('FROZEN_ARCHIVE_HASH '+name)
    out=root/'economic_complementarity_receipt.json'
    subprocess.run(['python','-m','research.owner_economic_complementarity',str(root),str(out)],check=True)
    if sha(out)!=EXPECTED:
        raise ValueError('FROZEN_RECEIPT_HASH')
    return out

def recover(root):
    root.mkdir(parents=True,exist_ok=False)
    repo=os.environ['GITHUB_REPOSITORY']
    if repo!='mariancradulescu/mxm-quant-cloud':
        raise ValueError('WRONG_REPOSITORY')
    pins={name:(aid,digest) for name,(aid,digest,_) in analysis.PINS.items()}
    pins['adaptive-source-selection-public.zip']=analysis.ADAPTIVE_PIN
    for name,(aid,digest) in pins.items():
        meta=json.loads(subprocess.check_output(['gh','api',f'repos/{repo}/actions/artifacts/{aid}']))
        if meta['id']!=aid or meta['expired'] or meta['workflow_run']['id']!=RUNS[aid] or meta['digest']!='sha256:'+digest:
            raise ValueError('ARTIFACT_METADATA '+name)
        with (root/name).open('xb') as f:
            subprocess.run(['gh','api',f'repos/{repo}/actions/artifacts/{aid}/zip'],stdout=f,check=True)
        if sha(root/name)!=digest:
            raise ValueError('DOWNLOADED_ARCHIVE_HASH '+name)
    verify(root)
    (root/'PROVENANCE.json').write_text(json.dumps(dict(ReceiptSha256=EXPECTED,ExecutableSha256=CODE,
        FrozenMain='34f59c2441546768b8911c8fed4e5c4ee8ded3b1',ArtifactRuns=RUNS,
        Scope='PUBLIC_EXPOSED_DEVELOPMENT_ONLY',Orders=0,CloudActivated=False,IndependentConfirmation=False),indent=2)+'\n')

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('stage',choices=['recover','verify']);p.add_argument('root',type=Path);a=p.parse_args()
    (recover if a.stage=='recover' else verify)(a.root)
