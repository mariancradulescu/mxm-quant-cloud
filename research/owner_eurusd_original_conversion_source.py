"""Collect only the authentic EURUSD evidence missing at two original clocks.
Existing protected OAuth/account/transport and sealed-packet custody are reused.
No policy, order, CLI authentication, account fallback or Cloud execution.
"""
import argparse,json,os,time
from pathlib import Path
from . import owner_held_equity_recovery as held
from . import owner_eer1_source as custody
from . import source_history_universe as source
from .custody_new import checked_public
from .owner_readonly_auth import authenticate
from .p05_safe_transport import P05ReadOnlyTransport
from .verified_research_cache import sha
from .bounded_exact_json import write

STUDY='OWNER_EURUSD_ORIGINAL_CONVERSION_SOURCE_1'
DIAGNOSIS=Path('docs/RESIDUAL_EQUITY_24_SOURCE_DIAGNOSIS_20261203.json')
DIAGNOSIS_SHA='4d5fdf1b02af53079c5602f1c5a8891fe6ac64d2419105a30ce9acde0c7b4b7b'
CLOCKS=[1793570715000,1793571015000]
PROTECTED=Path('eurusd-original-source-protected');PUBLIC=Path('eurusd-original-source-public')

def targets():
    if sha(DIAGNOSIS)!=DIAGNOSIS_SHA:raise ValueError('EXACT_ORIGINAL_EQUITY_DIAGNOSIS')
    original=json.loads(DIAGNOSIS.read_text())
    if original['Remaining']!=24 or sorted({r['At'] for r in original['Details']})!=CLOCKS or original['OriginalCauseCounts']!={'MISSING_QUOTE_CONVERSION':24}:raise ValueError('EXACT_TWO_ORIGINAL_CONVERSION_CLOCKS')
    # One shared observed interval, not duplicate requests for each portfolio.
    return [dict(Symbol='EURUSD',Mode='OPEN_INTERVAL',Session='ORIGINAL_TWO_CLOCK_CONVERSION',
        From=CLOCKS[0]-300000,Through=CLOCKS[-1],Clocks=CLOCKS,Sides=['BID','ASK'])]

def capture():
    if any(os.environ.get(k)!=v for k,v in [('GITHUB_EVENT_NAME','push'),('GITHUB_REF','refs/heads/main'),('GITHUB_RUN_ATTEMPT','1')]):raise ValueError('AUTHORIZED_MAIN_ONCE_SOURCE_CONTEXT')
    rid=os.environ['GITHUB_RUN_ID'];planned=targets();PROTECTED.mkdir();transport=P05ReadOnlyTransport(response_timeout=20)
    journal=None;rows=[];coverage=[];failure=None
    try:
        account=authenticate(transport)
        if not source.original_account(account):raise ValueError('ORIGINAL_ACCOUNT_BINDING')
        journal=source.Journal(transport,account)
        rows=held.collect(journal,account,planned,coverage,page_budget=4000)
    except Exception as error:
        failure=type(error).__name__
        raise
    finally:
        transport.close();packets=journal.packets if journal is not None else []
        sealed=custody.seal(PROTECTED/'packets.sealed',dict(Study=STUDY,RunId=rid,DiagnosisSha256=DIAGNOSIS_SHA,
            Targets=planned,Rows=rows,Coverage=coverage,Packets=packets),checked_public(Path('new-recipient-output'),rid),rid)
        write(PROTECTED/'receipt.json',dict(Study=STUDY,RunId=rid,Revision=os.environ['GITHUB_SHA'],DiagnosisSha256=DIAGNOSIS_SHA,
            Sealed=sealed,HistoricalRequests=len(packets),FailureClass=failure,SourceUnavailableInferred=False,
            OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False,EquityRecovered=False))

def clock_prefixes(rows,coverage,evidence):
    selected=[];outcomes=[]
    for at in CLOCKS:
        for side in ['BID','ASK']:
            candidates=[r for r in rows if r['Symbol']=='EURUSD' and r['Side']==side and r['Witness']['Status']=='AUTHENTIC_LATEST_PREFIX'
                and r['Witness']['At']<=at<=r['Witness']['SearchThrough']]
            valid=len(candidates)==1
            outcomes.append(dict(At=at,Symbol='EURUSD',Side=side,AuthenticPrefixVerified=valid,
                QuoteAgeMs=at-candidates[0]['Witness']['At'] if valid else None))
            if valid:selected.append(dict(Symbol='EURUSD',Side=side,Witness=candidates[0]['Witness'],EvidenceSha256=evidence))
    unique={json.dumps(r,sort_keys=True):r for r in selected}
    return list(unique.values()),outcomes

def verify():
    rid=os.environ['GITHUB_RUN_ID'];receipt=json.loads((PROTECTED/'receipt.json').read_text())
    payload=custody.unpack(PROTECTED,receipt['Sealed'],os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode(),rid)
    if receipt['Study']!=STUDY or receipt['RunId']!=rid or receipt['DiagnosisSha256']!=DIAGNOSIS_SHA or payload['Targets']!=targets() or payload['Study']!=STUDY or payload['RunId']!=rid or payload['DiagnosisSha256']!=DIAGNOSIS_SHA:raise ValueError('ORIGINAL_CONVERSION_PACKET_BINDING')
    packets=payload['Packets']
    if not packets:raise ValueError('NO_AUTHENTICATED_SOURCE_PACKETS')
    account=source.decode(packets[0]['reqType'],packets[0]['req']).ctidTraderAccountId
    if not source.original_account(account):raise ValueError('ORIGINAL_CONVERSION_READBACK_ACCOUNT')
    journal=source.ReadbackJournal(packets);coverage=[]
    rows=held.collect(journal,account,targets(),coverage,page_budget=4000)
    if rows!=payload['Rows'] or coverage!=payload['Coverage'] or journal.index!=len(packets) or len(packets)!=receipt['HistoricalRequests']:raise ValueError('ORIGINAL_CONVERSION_EXACT_PACKET_RECONCILIATION')
    prefixes,outcomes=clock_prefixes(rows,coverage,receipt['Sealed']['plainSha256']);PUBLIC.mkdir()
    write(PUBLIC/'verified-valuation-registry.json',dict(Study=STUDY,RunId=rid,DiagnosisSha256=DIAGNOSIS_SHA,Rows=prefixes,
        PacketsReconciled=len(packets),OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False))
    write(PUBLIC/'source-result.json',dict(Study=STUDY,RunId=rid,Revision=os.environ['GITHUB_SHA'],DiagnosisSha256=DIAGNOSIS_SHA,
        SourceCaptureReceipt=receipt,Outcomes=outcomes,Coverage=coverage,HistoricalRequests=len(packets),
        PrefixesVerified=len(prefixes),AllFourClockSidesWitnessed=all(r['AuthenticPrefixVerified'] for r in outcomes),
        RegistrySha256=sha(PUBLIC/'verified-valuation-registry.json'),SourceUnavailableInferred=False,
        EquityRecovered=False,NativeOriginalBookRevaluationStillRequired=True,OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False))
    print('ORIGINAL_EURUSD_CONVERSION_SOURCE_VERIFIED',len(packets),len(prefixes),sum(r['AuthenticPrefixVerified'] for r in outcomes),flush=True)

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('stage',choices=['check','capture','verify']);a=p.parse_args()
    if a.stage=='check':targets();print('EXACT_EURUSD_SOURCE_SCOPE_NO_NETWORK')
    elif a.stage=='capture':capture()
    else:verify()
