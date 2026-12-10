"""Conserve both original zero-increment adaptive study archives. No replay or decryption."""
import argparse,json,os,tempfile
from pathlib import Path
from . import owner_v3_joint_economic_readback as existing
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .merge_eur_scenarios import read
from .decode import need
PINS=json.loads("{\"paired\":{\"Study\":\"OWNER_V3_PAIRED_REGIME_CIPHERTEXT_CUSTODY_1\",\"Run\":48561829770,\"Revision\":\"31d2a7e3eb739ca8ccbb5d0f68f2ae70f2825832\",\"PublicArtifact\":16414525733,\"PublicSha\":\"a8403d30d857916a1ebd9c6615179e542681c10f88f2888f532b8cccf574ef3c\",\"SealedArtifact\":16414771046,\"ArchiveBytes\":49210637,\"ArchiveSha\":\"4efd93d4d90064be2fb628c1a492683491ccc35f87b7441c82d839d1c239a2a3\",\"SealedSha\":\"999d9a12a61987cfd1f94cbc89447cffef141f7f64bd278663c4fba029eb97fc\",\"RawSha\":\"2bc822f91c88bb4712f90faa1c5c562dcd6438537e4243b3f2e7dca24102618f\",\"PolicyEvaluations\":0,\"Orders\":0,\"CloudActivated\":false},\"frontier\":{\"Study\":\"OWNER_V3_FRONTIER_REGIME_CIPHERTEXT_CUSTODY_1\",\"Run\":48565481660,\"Revision\":\"7865f182cbbc8770471662f10b320d5373a7579a\",\"PublicArtifact\":16414988150,\"PublicSha\":\"25329d5ce7b379c4b1024eb0f28b9643ef3d0cdcaeca4c7d2c084efa4612cee5\",\"SealedArtifact\":16416535963,\"ArchiveBytes\":33436744,\"ArchiveSha\":\"d53a2c777fb3c68b148b04d6fe3ef5405d7f6e406aa526f0719f2c9c2482901f\",\"SealedSha\":\"18ddc15072632d63e0ae8d9cdfeb11f377334e0199616f905b99f114e65179e2\",\"RawSha\":\"fa38e05cf693714283f300e9794b2459702c59fba530252c13d3b80703b7ad83\",\"PolicyEvaluations\":0,\"Orders\":0,\"CloudActivated\":false}}")
ROOT=Path('v3-negative-adaptation-custody-public')
def check(study):
    p=PINS[study]
    reg=Path(f'ops/v3-{study}-regime-ciphertext-custody-20261210.json')
    need(read(reg)==p,'V3_NEGATIVE_ADAPTATION_CUSTODY_REGISTRATION')
    return reg,p
def preserve(study):
    reg,p=check(study)
    need(not os.environ.get('R3_CUSTODY_PRIVATE_KEY_PEM'),'V3_NEGATIVE_ADAPTATION_NO_DECRYPTION')
    with tempfile.TemporaryDirectory() as d:
        path=Path(d)/'public'
        verified_download(p['PublicArtifact'],p['Run'],p['PublicSha'],path)
        s=read(path/'summary.json')
        need(s['Run']==str(p['Run']) and s['Revision']==p['Revision'] and
            s['SealedBooksSha256']==p['SealedSha'] and s['RawBooksSha256']==p['RawSha'] and
            s['OriginalPoliciesReplayed']==s['OriginalPredictorsRefitted']==s['SourceBrokerRequests']==s['Orders']==0 and
            not s['CloudActivated'] and not s['GeneralizableAdvantageCertified'] and
            len(s['Reports'])==2 and sum(len(x['Comparisons']) for x in s['Reports'])==4 and
            all(c['DeltaNET']==c['DeltaBRUT']==0 for x in s['Reports'] for c in x['Comparisons']),
            'V3_NEGATIVE_ADAPTATION_EXACT_RESULT_BINDING')
        if study=='paired':
            need(sum(x['MatchedComparisons'] for x in s['Reports'])==185 and
                 all(x['Switches']==x['TransferSupportedComparisons']==0 for x in s['Reports']),
                 'V3_PAIRED_NEGATIVE_RESULT')
        else:
            need(sum(x['PhysicalOffers'] for x in s['Reports'])==1650 and
                 all(x['ChangedValues']==x['TransferAdjustedOffers']==0 and
                     all(c['OriginalBookReused'] for c in x['Comparisons']) for x in s['Reports']),
                 'V3_FRONTIER_NEGATIVE_RESULT')
    ROOT.mkdir(exist_ok=True)
    existing.REG=reg;existing.PINS=p;existing.OUT=ROOT/study
    existing.TAG=f'research-custody-v3-{study}-regime-books-20261210'
    existing.TITLE=f'Encrypted V3 {study} regime books; unpublished research custody'
    existing.BODY=f'MXM_V3_{study.upper()}_REGIME_CIPHERTEXT_ONLY_1\nOriginal sealed result archive only; no plaintext, keys, product, orders or Cloud.'
    existing.ASSET=f'v3-{study}-regime-{p["SealedArtifact"]}-original.zip'
    existing.preserve(member_name=f'{study}-regime-books.sealed')
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','preserve']);a.add_argument('study',choices=sorted(PINS));v=a.parse_args();globals()[v.stage](v.study)
