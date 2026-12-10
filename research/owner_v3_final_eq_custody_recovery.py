"""Restore durable ciphertext custody of the original EQ capture and books.
No replay, capture, decryption or broker authority; the original run is immutable.
"""
import argparse,json,os,tempfile
from pathlib import Path
from unittest.mock import patch
from . import owner_v3_final_current_eq_source as final
from . import owner_v3_selective_held_source as selective
from . import owner_v3_joint_economic_readback as books
from . import owner_terminal_ciphertext_custody as remote
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .merge_eur_scenarios import read
from .decode import need
REG=Path('ops/v3-final-eq-custody-recovery-20261210.json')
PINS=json.loads("{\"Study\":\"OWNER_V3_FINAL_EQ_CUSTODY_RECOVERY_1\",\"Run\":48564117596,\"Revision\":\"518d7f05708ee47418de62f77b48a272ceffadac\",\"SourceArtifact\":16416450563,\"SourceBytes\":222341,\"SourceSha\":\"14348c7c3929c2d35faf099d43ba88fc1a86df33b9c5ce094099bbda91ca3c81\",\"VerifiedArtifact\":16416580058,\"VerifiedSha\":\"1921311851f1b7c05c16600c7b5acf660644b859f500c595a1621b706d7115bd\",\"PublicArtifact\":16416541999,\"PublicSha\":\"d3cd1bf861272a12618d058be86e13929f0e5f7cfd5a6be50624ae7e0b051b59\",\"SealedArtifact\":16414289905,\"ArchiveBytes\":16003431,\"ArchiveSha\":\"3bd48abb09d0cd580a918c2e869b4d10b7f146ac6f73ca8680ba4ab39c398ab9\",\"SealedSha\":\"94dcb5cc0b7c0aaa4e9be2cefe0cebb5146a25f7e1203490b55f2efa34360a5d\",\"RawSha\":\"683d962e8c58fed26b28f2d6a3009cb4a9930c56b98ac65744797d4cb5680c9c\",\"Orders\":0,\"CloudActivated\":false,\"PolicyEvaluations\":0,\"SourceBrokerRequests\":0}")
OUT=Path('v3-final-eq-custody-recovery-public')

def check():
    need(read(REG)==PINS,'V3_FINAL_EQ_CUSTODY_REGISTRATION')
    final.check()
    return PINS

def preserve():
    p=check()
    need(os.environ.get('GITHUB_EVENT_NAME')=='push' and os.environ.get('GITHUB_REF')=='refs/heads/main'
        and os.environ.get('GITHUB_ACTOR_ID')=='322088485' and os.environ.get('GITHUB_RUN_ATTEMPT')=='1'
        and not any(os.environ.get(k) for k in ('R3_CUSTODY_PRIVATE_KEY_PEM','R3_CTRADER_ACCESS_TOKEN',
            'R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN','R3_CTRADER_CLIENT_SECRET','R3_CTRADER_CLI_PASSWORD',
            'R3_CTRADER_REFRESH_TOKEN','R3_CTRADER_OAUTH_PAIR_V1','R3_GITHUB_OAUTH_WRITER_PRIVATE_KEY')),
        'V3_FINAL_EQ_CUSTODY_ONLY_AUTHORITY')
    with tempfile.TemporaryDirectory() as d:
        path=Path(d)
        verified_download(p['VerifiedArtifact'],p['Run'],p['VerifiedSha'],path/'verified')
        verified_download(p['PublicArtifact'],p['Run'],p['PublicSha'],path/'public')
        v=read(path/'verified/summary.json');s=read(path/'public/summary.json')
        need(v['Study']==final.PINS['Study'] and v['RunId']==str(p['Run']) and v['ScopeComplete']
            and v['ProviderViewScopeVerified'] and v['CompleteWindows']==2 and v['VerifiedPackets']==3
            and v['UnverifiedPackets']==0 and v['NewAcceptedTickRecords']==0 and v['Orders']==0
            and not v['RefreshAttempted'] and not v['CloudActivated'],'V3_FINAL_EQ_VERIFIED_ORIGINAL')
        need(s['Study']==v['Study'] and s['Run']==str(p['Run']) and s['Revision']==p['Revision']
            and s['RecoveredAppearances']==22 and s['RemainingAppearances']==2
            and s['AffectedBookEvaluations']==2 and s['RawBooksSha256']==p['RawSha']
            and s['SealedBooksSha256']==p['SealedSha'] and s['Orders']==0
            and s['SourceBrokerRequestsDuringEvaluation']==0 and not s['CloudActivated'],
            'V3_FINAL_EQ_EVALUATED_ORIGINAL')
    OUT.mkdir(exist_ok=True)
    selective.preserve_registered_source(final.PINS,OUT,final.TAG,final.TITLE,final.BODY,
        p['SourceArtifact'],p['SourceSha'],p['Run'],p['Revision'],p['SourceBytes'])
    # The independent economic ciphertext route validates its own registration.
    # Do not replace any check callback or share mutable state across jobs.
    with patch.multiple(books,REG=REG,PINS=PINS,OUT=OUT,
        TAG='research-custody-v3-final-eq-books-20261210',
        TITLE='Encrypted V3 final EQ books; unpublished research custody',
        BODY='MXM_V3_FINAL_EQ_BOOKS_CIPHERTEXT_ONLY_1\nOriginal sealed affected books; no plaintext, keys, product, orders or Cloud.',
        ASSET='v3-final-eq-16414289905-original.zip'):
        books.preserve(member_name='affected-books.sealed')
    source=read(OUT/'source-custody.json');economic=read(OUT/'custody.json')
    need(source['OriginalArtifact']==p['SourceArtifact'] and source['ArchiveSha256']==p['SourceSha']
        and economic['OriginalArtifact']==p['SealedArtifact'] and economic['ArchiveSha256']==p['ArchiveSha']
        and all(x['CompleteRemoteReadbackVerified'] and not x['Published'] and not x['SourceDecrypted']
                for x in (source,economic)),'V3_FINAL_EQ_BOTH_REMOTE_READBACKS')
    remote.write(OUT/'complete.json',dict(Study=p['Study'],OriginalRun=p['Run'],OriginalRevision=p['Revision'],
        Source=source,Economic=economic,PolicyEvaluations=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        ContinuousDrawdownCertified=False))

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','preserve']);v=a.parse_args();globals()[v.stage]()
