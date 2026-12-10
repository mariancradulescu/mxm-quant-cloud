"""Exact original JOINT vs STOP_RESERVE monetary bridge; no economic replay."""
import argparse,collections,json,os,subprocess,tempfile,zipfile
from decimal import Decimal,localcontext
from pathlib import Path
from unittest.mock import patch
from . import owner_v3_joint_economic_readback as original
from . import owner_v3_current_residual as residual
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody import unseal_new
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
from .owner_original_readback_authority import authority
REG=Path('ops/v3-stop-reserve-exact-readback-20261210.json')
PINS=json.loads("{\"Study\":\"OWNER_V3_STOP_RESERVE_EXACT_READBACK_1\",\"Run\":48572416708,\"Revision\":\"b9af44e36c3e9c68343afaeadc3b006421b0933c\",\"PublicArtifact\":16418233463,\"PublicSha\":\"6d89297de5babba6fa4ed54f86fc4a01717779b812051fe085bd638f1f5ffe25\",\"SealedArtifact\":16418583186,\"ArchiveBytes\":49189130,\"ArchiveSha\":\"590bc024c9610a12db19453731855576aa6a71d1006223bc6a21d5bea78b713b\",\"SealedSha\":\"f795d02aa6fa24a0e7b8aaba673d6acefb9cc61682f7b7ee33fa11d872877d90\",\"RawSha\":\"b847d9fb474fff2149ac56d61898e49628f687af1527af6b52848f4aa3c62e88\",\"Control\":{\"Study\":\"OWNER_V3_JOINT_ECONOMIC_READBACK_1\",\"Run\":48540662257,\"Revision\":\"a1c14e1dbaa19749ec7a0b772ea85d0d27ab5cdc\",\"PublicArtifact\":16403913267,\"PublicSha\":\"ed21ef986af9bb4a03c44e1a798ef6bf6ebedcd96bd03f925de34e346d79db4b\",\"SealedArtifact\":16404622523,\"ArchiveBytes\":58155769,\"ArchiveSha\":\"28316f26084bebd2b2e92d723ca174284b2f521782611ac3846c7a066d48cd78\",\"SealedSha\":\"9f56ee68cdb8240fbe9bfe9873ee1d65fcb56113fac2ced7a68b56a12b696976\",\"RawSha\":\"6517147608db85af2c95c0dab8a5488bb67386367c678a0e2397ba7f3c4eb593\",\"PolicyEvaluations\":0,\"Orders\":0,\"CloudActivated\":false},\"PolicyEvaluations\":0,\"SourceBrokerRequests\":0,\"Orders\":0,\"CloudActivated\":false}")
OUT=Path('v3-stop-reserve-exact-public')
def check():
    need(read(REG)==PINS and original.check()==PINS['Control'],'STOP_RESERVE_READBACK_REGISTRATION')
    return PINS
def public(p,d):
    verified_download(p['PublicArtifact'],p['Run'],p['PublicSha'],d)
    s=read(d/'summary.json')
    need(s['Run']==str(p['Run']) and s['Revision']==p['Revision'] and s['RawBooksSha256']==p['RawSha']
        and s['SealedBooksSha256']==p['SealedSha'] and s['Orders']==0 and not s['CloudActivated'],'STOP_RESERVE_PUBLIC_BINDING')
    return s
def preserve():
    p=check();authority()
    need(not os.environ.get('R3_CUSTODY_PRIVATE_KEY_PEM'),'STOP_RESERVE_CIPHERTEXT_ONLY')
    with tempfile.TemporaryDirectory() as d:
        s=public(p,Path(d)/'public')
        need(s['OriginalRun']==p['Control']['Run'] and sum(c['RiskOverruns'] for x in s['Reports'] for c in x['Comparisons'])==2
            and not s['GuaranteedStopBound'] and not s['ContinuousDrawdownCertified'],'STOP_RESERVE_ORIGINAL_RESULT')
    with patch.multiple(original,REG=REG,PINS=PINS,OUT=OUT,TAG='research-custody-v3-stop-reserve-books-20261210',
        TITLE='Encrypted V3 stop reserve books; unpublished research custody',
        BODY='MXM_V3_STOP_RESERVE_CIPHERTEXT_ONLY_1\nOriginal sealed result archive only; no plaintext, keys, product, orders or Cloud.',
        ASSET='v3-stop-reserve-16418583186-original.zip'):
        original.preserve(member_name='stop-reserve-books.sealed')
def prepare(work):
    p=check();authority();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    for label,q,member in [('control',p['Control'],'joint-books.sealed'),('new',p,'stop-reserve-books.sealed')]:
        d=work/label;d.mkdir(mode=0o700);public(q,d/'public')
        cipher=original.download(d/'archive.zip',q,member)
        raw=unseal_new(cipher,key,str(q['Run']))
        need(original.digest(raw)==q['RawSha'],'STOP_RESERVE_RAW_SHA');(d/'raw.zip').write_bytes(raw)
        del raw,cipher
def norm(x):return original.normalized_id(x)
def key(s):
    r=s['Receipt'];return (norm(r['PositionId']),r['From'],r['Through'],r['ClosedUnits'])
def checkbook(b,summary,native):
    segments=b['ExposureSegments'];fragments=b['Closed']
    need(len(segments)==len(fragments) and len({key(s) for s in segments})==len(segments),'STOP_RESERVE_SEGMENT_ROSTER')
    by={(norm(f['PositionId']),f['ClosedAt'],f['Units']):f for f in fragments}
    need(len(by)==len(fragments),'STOP_RESERVE_FRAGMENT_ROSTER')
    need(len(native)==len(segments),'STOP_RESERVE_NATIVE_MONEY_ROSTER')
    for s,exact in zip(segments,native):
        r=s['Receipt'];f=by[(norm(r['PositionId']),r['Through'],r['ClosedUnits'])]
        need(s['FinalFragmentNetEur']==f['NetEur'] and r['ReserveEur']>=0 and s['FinalSegmentLossEur'] is not None,'STOP_RESERVE_MONEY_IDENTITY')
        need(exact['FinalLoss']==s['FinalSegmentLossEur'] and exact['FinalOverrun']==s['FinalOverrunEur'],
            'STOP_RESERVE_RECALCULATE_FINAL_NATIVE_DECIMAL')
        if r['FundingKnownAtFill']:
            need(exact['FillLoss']==s['SegmentLossAtFillEur'] and exact['FillOverrun']==s['OverrunAtFillEur'],
                'STOP_RESERVE_RECALCULATE_FILL_NATIVE_DECIMAL')
    need(sum(s['FinalOverrunEur']>0 for s in segments)==summary['RiskOverruns'] and
        abs(sum(f['NetEur'] for f in fragments)-summary['NET'])<Decimal('1e-22') and
        abs(sum(f['GrossEur'] for f in fragments)-summary['BRUT'])<Decimal('1e-22'),'STOP_RESERVE_PUBLIC_MONEY')
    return {key(s):s for s in segments},by
def detail(b,s,by):
    r=s['Receipt'];pid=norm(r['PositionId']);f=by[(pid,r['Through'],r['ClosedUnits'])]
    # Exact private fill signatures are compared below; public attribution
    # retains monetary amounts and clocks without exposing source prices.
    fills=[{k:x.get(k) for k in ('Kind','At','Side','Units','ReservedRisk','RequestedAt','NativeStop','NativeTriggerAt','FundingReconciled')} for x in b['Fills'] if norm(x['Id'])==pid]
    closing=[x for x in fills if x['Kind'] in ('CLOSE_FILL','REDUCE_FILL') and
        x['At']==r['Through'] and x['Units']==r['ClosedUnits']]
    last=closing[0] if len(closing)==1 else None
    stop_delay=(last['At']-last['NativeTriggerAt'] if last and last['NativeStop'] and
        isinstance(last['NativeTriggerAt'],int) and 0<last['NativeTriggerAt']<=last['At'] else None)
    return dict(Position=pid,Symbol=f['Symbol'],From=r['From'],Through=r['Through'],Units=r['ClosedUnits'],ReferenceBasis=r['ReferenceBasis'],
        Reserve=r['ReserveEur'],FinalLoss=s['FinalSegmentLossEur'],FinalOverrun=s['FinalOverrunEur'],
        AtFillOverrun=s['OverrunAtFillEur'],FundingKnownAtFill=r['FundingKnownAtFill'],
        LateNetDelta=f['NetEur']-r['FragmentNetAtFillEur'],Gross=f['GrossEur'],Net=f['NetEur'],
        Funding=f['FinancingEur'],Reason=f['Reason'],Fills=fills,ExactClosingFillFacts=len(closing),
        ObservedNativeStopFillDelayMs=stop_delay,OverrunAlreadyPresentAtFill=s['OverrunAtFillEur'] is not None and s['OverrunAtFillEur']>0,
        FinalNetEqualsAtFillNet=f['NetEur']==r['FragmentNetAtFillEur'],FullCauseNotInferredFromFillDelay=True)
def arithmetic_classification(book):
    counts=collections.Counter()
    for s in book['ExposureSegments']:
        r=s['Receipt']
        with localcontext() as c:
            c.prec=28
            old=max(Decimal(0),r['ReferenceLifetimeNetEur']-s['FinalFragmentNetEur']-r['ResidualLifetimeNetAtFillEur'])
            beyond=max(Decimal(0),old-r['ReserveEur'])
        counts['Segments']+=1
        counts['PythonContext28Mismatch']+=int(old!=s['FinalSegmentLossEur'] or beyond!=s['FinalOverrunEur'])
    return dict(counts)
def execution_signature(fill):
    # Reservation is decision metadata, not the modeled execution price/time.
    return tuple([norm(fill['Id'])]+[fill.get(k) for k in ('Kind','At','Side','Units','Price','Stop','Target',
        'RequestedAt','FundingReconciled','NativeStop','NativeTriggerAt')]+[fill['Quote']['Symbol']])
def decision_identity_comparison(a,b):
    # Original receipts omit side/model/geometry. Do not invent full offer IDs.
    required=('At','Symbol','H','Admitted','Reason','ProposedUnits')
    need(all(all(k in row for k in required) for rows in (a,b) for row in rows),'STOP_RESERVE_ORIGINAL_DECISION_FIELDS')
    def groups(rows):
        out=collections.defaultdict(collections.Counter)
        for r in rows:out[(r['At'],r['Symbol'],r['H'])][(r['ProposedUnits'],r['Admitted'],r['Reason'])]+=1
        return out
    A=groups(a);B=groups(b);shared=set(A)&set(B)
    return dict(ClockSymbolHGroupsOld=len(A),ClockSymbolHGroupsNew=len(B),OnlyOldGroups=len(set(A)-set(B)),
        OnlyNewGroups=len(set(B)-set(A)),SharedGroupsWithDifferentDecisionMultisets=sum(A[k]!=B[k] for k in shared),
        OldGroupsWithMultipleRows=sum(sum(v.values())>1 for v in A.values()),
        NewGroupsWithMultipleRows=sum(sum(v.values())>1 for v in B.values()),
        CompleteOpportunityIdentityAvailable=False,PerCallWitnessFailureCauseInferred=False)
def compare(a,b,aa,bb,native_a,native_b):
    A,af=checkbook(a,aa,native_a);B,bf=checkbook(b,bb,native_b);common=set(A)&set(B)
    def residuals(src,by,other,ob,obf):
        return [dict(Observed=detail(src,s,by),ExactSegmentCounterpart=detail(ob,other[k],obf) if k in other else None,
            OtherPositionSegments=[detail(ob,t,obf) for j,t in other.items() if j[0]==k[0]] if k not in other else [])
            for k,s in sorted((A if src is a else B).items()) if s['FinalOverrunEur']>0]
    def sums(rows,k):return sum((x[k] for x in rows),Decimal(0))
    def dec(b):return collections.Counter(x['Reason'] for x in b['Decisions'])
    def fill(b):return [original.fill_sig(x) for x in b['Fills']]
    old_loss=sums(A.values(),'FinalSegmentLossEur');new_loss=sums(B.values(),'FinalSegmentLossEur')
    old_res=sum((x['Receipt']['ReserveEur'] for x in A.values()),Decimal(0));new_res=sum((x['Receipt']['ReserveEur'] for x in B.values()),Decimal(0))
    return dict(OldOverruns=residuals(a,af,B,b,bf),NewOverruns=residuals(b,bf,A,a,af),
        OldReserveSum=old_res,NewReserveSum=new_res,OldSegmentLossSum=old_loss,NewSegmentLossSum=new_loss,
        OldOverrunSum=sums(A.values(),'FinalOverrunEur'),NewOverrunSum=sums(B.values(),'FinalOverrunEur'),
        ExactMatchedSegments=len(common),RemovedSegments=len(A)-len(common),AddedSegments=len(B)-len(common),
        MatchedReserveIncreased=sum(B[k]['Receipt']['ReserveEur']>A[k]['Receipt']['ReserveEur'] for k in common),
        MatchedLossChanged=sum(B[k]['FinalSegmentLossEur']!=A[k]['FinalSegmentLossEur'] for k in common),
        OriginalDecisionReasons=dict(dec(a)),NewDecisionReasons=dict(dec(b)),
        OriginalFills=len(a['Fills']),NewFills=len(b['Fills']),ExactFillReceiptSequenceIdentical=fill(a)==fill(b),
        ExactModeledExecutionSequenceIdentical=[execution_signature(x) for x in a['Fills']]==[execution_signature(x) for x in b['Fills']],
        ExactSourceQuoteAndCostFactsIdentical=[x['Quote'] for x in a['Fills']]==[x['Quote'] for x in b['Fills']],
        DecisionIdentityComparison=decision_identity_comparison(a['Decisions'],b['Decisions']),
        ClosedEconomicSequenceIdentical=[original.closed_sig(x) for x in a['Closed']]==[original.closed_sig(x) for x in b['Closed']],
        DeltaNet=bb['NET']-aa['NET'],DeltaGross=bb['BRUT']-aa['BRUT'],
        ExactNativeDecimalReadback=True,OriginalArithmeticClassification=arithmetic_classification(a),
        NewArithmeticClassification=arithmetic_classification(b),
        SumsAreExposureSegmentsNotSimultaneousCapitalOrPortfolioLoss=True,PerCallWitnessFailureCauseNotInOriginalReceipts=True)
def evaluate(work):
    with localcontext() as context:
        # Aggregate subtraction is exact at substantially greater precision;
        # individual native decimal operations are verified by .NET itself.
        context.prec=80
        evaluate_exact(work)
def evaluate_exact(work):
    p=check();need(not any(os.environ.get(k) for k in (*residual.DENIED,'GH_TOKEN','R3_CUSTODY_PRIVATE_KEY_PEM')),'STOP_RESERVE_READBACK_CREDENTIAL_FREE')
    for d,q in [('control',p['Control']),('new',p)]:need(sha(work/d/'raw.zip')==q['RawSha'],'STOP_RESERVE_LOCAL_SHA')
    old=read(work/'control/public/summary.json');new=read(work/'new/public/summary.json');out=[]
    with zipfile.ZipFile(work/'control/raw.zip') as A,zipfile.ZipFile(work/'new/raw.zip') as B:
        for z in [A,B]:need(len(z.namelist())==len(set(z.namelist())) and z.testzip() is None,'STOP_RESERVE_RAW_CRC')
        for s in new['Reports']:
            name=s['Source'];ref=next(x for x in old['Reports'] if x['Source']==name)
            need(s['SourceSha256']==ref['SourceSha256'],'STOP_RESERVE_SOURCE')
            for c in s['Comparisons']:
                cost=c['Cost'];base=next(x['Alternatives'] for x in ref['Comparisons'] if x['Cost']==cost)
                need(base==c['OriginalAlternatives'],'STOP_RESERVE_CONTROL_BOOK')
                a=original.load(A,f'{name}/book-V3_JOINT_ALTERNATIVES-S{cost}.json',base['BookSha256'])
                b=original.load(B,f'{name}/book-V3_JOINT_STOP_RESERVE-S{cost}.json',c['BookSha256'])
                rows=[]
                for book in (a,b):
                    for segment in book['ExposureSegments']:
                        r=segment['Receipt'];rows.append(dict(Reference=r['ReferenceLifetimeNetEur'],
                            Final=segment['FinalFragmentNetEur'],Residual=r['ResidualLifetimeNetAtFillEur'],
                            Reserve=r['ReserveEur'],Fill=r['FragmentNetAtFillEur'],FundingKnown=r['FundingKnownAtFill']))
                write(work/'money-input.json',rows)
                subprocess.run(['dotnet','research/RiskDecimalOracle/bin/Release/net10.0/RiskDecimalOracle.dll','--exposure-segments',
                    str(work/'money-input.json'),str(work/'money-output.json')],check=True,timeout=60)
                native=read(work/'money-output.json');split=len(a['ExposureSegments'])
                out.append(dict(Source=name,Cost=cost,Comparison=compare(a,b,base,c,native[:split],native[split:])))
    need(len(out)==4 and sum(len(x['Comparison']['NewOverruns']) for x in out)==2,'STOP_RESERVE_FINAL_RESIDUAL_ROSTER')
    OUT.mkdir(exist_ok=True);write(OUT/'readback.json',dict(Study=p['Study'],Reports=out,PolicyEvaluations=0,SourceBrokerRequests=0,
        Orders=0,CloudActivated=False,ContinuousDrawdownCertified=False,GuaranteedStopBound=False,Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA']))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','preserve','prepare','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args()
    if v.stage in ('prepare','evaluate'):globals()[v.stage](v.work)
    else:globals()[v.stage]()
