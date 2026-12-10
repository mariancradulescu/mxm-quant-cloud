"""One exact WAIT archive. Reuse existing verified ciphertext upload/readback.
No decryption, no economic execution, no real credentials.
"""
import argparse,json,os,tempfile
from pathlib import Path
from . import owner_v3_joint_economic_readback as existing
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .merge_eur_scenarios import read
from .decode import need
REG=Path('ops/v3-wait-ciphertext-custody-20261210.json')
PINS=json.loads("{\"Study\":\"OWNER_V3_WAIT_CIPHERTEXT_CUSTODY_1\",\"Run\":48553570283,\"Revision\":\"eb0c6f62906bd4e41193bfe771e7332032949d9a\",\"PublicArtifact\":16409313558,\"PublicSha\":\"6e4288eb3b46f0661c6feff36638e61270a9863d280a6c4aadf12f0416062254\",\"SealedArtifact\":16410617028,\"ArchiveBytes\":42728711,\"ArchiveSha\":\"7fcab5151d01977b849044a8f640d34b57bb9427e659bac9ff1f19ba86763314\",\"SealedSha\":\"538bf167fc9ef39676a7cd0c9cf12e0c76befe8c8506f14b60466acc27fcf1d9\",\"RawSha\":\"2da872e1039dbc2cb57152377590dd6bbfefddbb6c3758d645ef3bc649ea4a34\",\"PolicyEvaluations\":0,\"Orders\":0,\"CloudActivated\":false}")
def check():
    need(read(REG)==PINS,'V3_WAIT_CUSTODY_REGISTRATION')
    return PINS
def preserve():
    p=check()
    need(not os.environ.get('R3_CUSTODY_PRIVATE_KEY_PEM'),'V3_WAIT_NO_DECRYPTION')
    with tempfile.TemporaryDirectory() as d:
        path=Path(d)/'public'
        verified_download(p['PublicArtifact'],p['Run'],p['PublicSha'],path)
        s=read(path/'summary.json')
        need(s['Run']==str(p['Run']) and s['Revision']==p['Revision'] and s['SealedBooksSha256']==p['SealedSha'] and
            s['RawBooksSha256']==p['RawSha'] and s['Orders']==0 and not s['CloudActivated'] and
            sum(len(x['Comparisons']) for x in s['Reports'])==4 and
            all(c['DeltaNET']==c['DeltaBRUT']==0 for x in s['Reports'] for c in x['Comparisons']),'V3_WAIT_NEGATIVE_RESULT_BINDING')
    # Parameterize the exact previously qualified ciphertext route in this
    # one-purpose process; the original JOINT registration remains unchanged.
    existing.REG=REG;existing.PINS=PINS
    existing.OUT=Path('v3-wait-custody-public')
    existing.TAG='research-custody-v3-wait-books-20261210'
    existing.TITLE='Encrypted V3 WAIT books; unpublished research custody'
    existing.BODY='MXM_V3_WAIT_CIPHERTEXT_ONLY_1\nOriginal sealed result archive only; no plaintext, keys, product, orders or Cloud.'
    existing.ASSET='v3-regime-veto-16410617028-original.zip'
    existing.preserve(member_name='regime-books.sealed')
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','preserve']);v=a.parse_args();globals()[v.stage]()
