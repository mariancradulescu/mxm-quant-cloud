"""Use already authenticated data to diagnose exact residual trajectory and reserve losses.
No collection, original policy replay, or custody re-upload.
"""
import argparse,collections,hashlib,io,json,os,subprocess,zipfile
from decimal import Decimal
from pathlib import Path
from . import owner_v3_joint_alternatives as joint
from . import owner_v3_joint_economic_readback as readback
from . import owner_v3_current_residual as residual
from . import owner_v3_held_prefix_continuation as continuation
from . import owner_v3_held_alternative_prefix as prior
from . import owner_annual_view_tick_week as week
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody import unseal_new
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
REG=Path('ops/v3-remaining-trajectory-risk-20261210.json')
PINS=json.loads("{\"Study\":\"OWNER_V3_REMAINING_TRAJECTORY_RISK_READBACK_1\",\"OriginalJointRun\":48540662257,\"OriginalSelectiveRun\":48522948287,\"ExpectedAppearances\":24,\"ExpectedPerCost\":12,\"RegistrySha\":\"f592b3e0e884168abf7354e60c5bedbe5ae75b3030b9fecffd238baaca5e3245\",\"Orders\":0,\"PolicyEvaluations\":0,\"SourceBrokerRequests\":0,\"CloudActivated\":false}")
OUT=Path('v3-remaining-trajectory-risk-public')
def check():
    p=read(REG);need(p==PINS,'V3_TRAJECTORY_RISK_REGISTRATION');joint.check();readback.check();return p
def prepare(work):
    p=check();joint.prepare(work)
    manifest=read(work/'joint-manifest.json')
    need(manifest['RecoveryRegistrySha256']==p['RegistrySha'],'V3_TRAJECTORY_REGISTRY_IDENTITY')
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    cipher=residual.sealed_member(work/'restored-selective'/residual.ASSET)
    raw=unseal_new(cipher,key,str(residual.RUN));need(hashlib.sha256(raw).hexdigest()==residual.RAW_SHA,'V3_TRAJECTORY_SELECTIVE_RAW')
    s=read(residual.EVIDENCE/'summary.json');last={}
    for it in s['Iterations']:
        for c in it['Comparisons']:
            if c['Source']=='CURRENT_EXPOSED':last[c['Cost']]=(it['Index'],c['AfterBookSha256'])
    need(set(last)=={0,2},'V3_TRAJECTORY_BOOK_ROSTER')
    demands=[]
    with zipfile.ZipFile(io.BytesIO(raw)) as z:
        need(len(z.namelist())==len(set(z.namelist())) and z.testzip() is None,'V3_TRAJECTORY_RAW_CRC')
        for cost,(i,h) in sorted(last.items()):
            b=readback.load(z,f'{i}/CURRENT_EXPOSED/book-V3_COHERENT_EXPERT-S{cost}.json',h)
            rows=continuation.held_demands(b,cost)
            need(len(rows)==p['ExpectedPerCost'] and sum(x['ConditionalEquityEur'] is None for x in b['Curve'])==p['ExpectedPerCost'],'V3_TRAJECTORY_EXACT_GAPS')
            demands.extend(dict(r,Cost=cost) for r in rows)
    del raw,cipher
    write(work/'remaining-demands.json',demands)
    a=readback.check();verified_download(a['PublicArtifact'],a['Run'],a['PublicSha'],work/'joint-public')
    cipher=readback.download(work/readback.ASSET,a)
    raw=unseal_new(cipher,key,str(a['Run']));need(hashlib.sha256(raw).hexdigest()==a['RawSha'],'V3_TRAJECTORY_JOINT_RAW')
    (work/'joint-books.zip').write_bytes(raw)
def plan(receipts,manifest):
    directory=Path(next(x['TickDirectory'] for x in manifest['Sources'] if x['Label']=='CURRENT_EXPOSED'))
    allrows=collections.defaultdict(list);missing=[];unresolved=[]
    for r in receipts:
        if r['RecoveredValuation'] or r['OriginalMarkSupported']:continue
        for symbol in r['SourceSides']:
            for side in ('BID','ASK'):
                v=symbol[side.title()];at=r['At'];name=symbol['Symbol'];last=v['LastObservationAt']
                if v['CompleteThroughClock'] and v['DistinctLatestValues']==1:continue
                if last is None or v['DistinctLatestValues']!=1:
                    unresolved.append(dict(Symbol=name,Side=side,At=at,Reason='NO_OBSERVATION_OR_CONFLICT'))
                    continue
                prefix=hashlib.sha256(name.encode()).hexdigest()+'-'+side.lower()+'-'
                coverage=[x for lane in ('full-session','eer1') for x in prior.spans(directory/(prefix+lane+'.coverage'))]
                gaps=week.subtract(last,at,coverage)
                missing.append(dict(Symbol=name,Side=side,At=at,LastObservationAt=last,Missing=gaps))
                for lo,hi in gaps:
                    for day in range(lo//week.DAY*week.DAY,hi//week.DAY*week.DAY+week.DAY,week.DAY):
                        allrows[day,name,side].append((max(lo,day),min(hi,day+week.DAY-1)))
    rows=[]
    for (day,name,side),spans in sorted(allrows.items()):
        merged=[]
        for lo,hi in sorted(spans):
            if merged and lo<=merged[-1][1]+1:merged[-1][1]=max(hi,merged[-1][1])
            else:merged.append([lo,hi])
        rows.append(dict(Day=day,Symbol=name,Side=side,Windows=merged))
    return dict(ExactRawTapeGapCandidates=rows,PerClockMissing=missing,NoObservationOrConflict=unresolved,
        WholeEstateAbsenceCertified=False,CollectionAuthorizedByThisReceipt=False)
def risk_readback(work):
    s=read(work/'joint-public/summary.json');reports=[]
    with zipfile.ZipFile(work/'joint-books.zip') as z:
        need(len(z.namelist())==len(set(z.namelist())) and z.testzip() is None,'V3_TRAJECTORY_JOINT_CRC')
        for src in s['Reports']:
            name=src['Source']
            for c in src['Comparisons']:
                cost=c['Cost'];m=c['Champion'];b=readback.load(z,f'{name}/book-V3_JOINT_CHAMPION-S{cost}.json',m['BookSha256'])
                rows=[]
                for x in b['ExposureSegments']:
                    if x['FinalOverrunEur'] is None or x['FinalOverrunEur']<=0:continue
                    r=x['Receipt'];parts=[f for f in b['Closed'] if f['PositionId']==r['PositionId'] and f['ClosedAt']==r['Through'] and f['Units']==r['ClosedUnits']]
                    need(len(parts)==1 and parts[0]['NetEur']==x['FinalFragmentNetEur'],'V3_TRAJECTORY_RESERVE_FRAGMENT_IDENTITY')
                    f=parts[0];need(x['FinalOverrunEur']==max(0,x['FinalSegmentLossEur']-r['ReserveEur']),'V3_TRAJECTORY_RESERVE_ARITHMETIC')
                    rows.append(dict(PositionId=r['PositionId'],Symbol=f['Symbol'],From=r['From'],Through=r['Through'],Units=r['ClosedUnits'],
                        ReserveEur=r['ReserveEur'],ReferenceBasis=r['ReferenceBasis'],ReferenceLifetimeNetEur=r['ReferenceLifetimeNetEur'],
                        NetAtFill=r['FragmentNetAtFillEur'],FinalNet=f['NetEur'],FinalGross=f['GrossEur'],LateNetDelta=f['NetEur']-r['FragmentNetAtFillEur'],
                        LossAtFill=x['SegmentLossAtFillEur'],OverrunAtFill=x['OverrunAtFillEur'],FinalLoss=x['FinalSegmentLossEur'],
                        FinalOverrun=x['FinalOverrunEur'],FundingKnownAtFill=r['FundingKnownAtFill'],Reason=f['Reason']))
                need(len(rows)==m['RiskOverruns'],'V3_TRAJECTORY_RISK_COUNT')
                reports.append(dict(Source=name,Cost=cost,Segments=rows,TotalOverrun=sum(x['FinalOverrun'] for x in rows),
                    ContinuousDrawdownCertified=False))
    return reports
def evaluate(work):
    p=check();need(not any(os.environ.get(k) for k in (*residual.DENIED,'GH_TOKEN','R3_CUSTODY_PRIVATE_KEY_PEM')),'V3_TRAJECTORY_CREDENTIAL_FREE')
    need(sha(work/'joint-books.zip')==readback.check()['RawSha'],'V3_TRAJECTORY_JOINT_LOCAL_HASH')
    OUT.mkdir(exist_ok=False);target=OUT/'native-readback.json'
    dll=Path('research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll').resolve()
    subprocess.run(['dotnet',str(dll),'--v3-remaining-trajectory-readback',str(work/'joint-manifest.json'),str(work/'remaining-demands.json'),str(target)],check=True)
    s=read(target);need(s['DemandsSha256']==sha(work/'remaining-demands.json') and len(s['Receipts'])==p['ExpectedAppearances'] and s['Orders']==s['SourceBrokerRequests']==s['PolicyEvaluations']==0 and not s['CloudActivated'],'V3_TRAJECTORY_RESULT')
    write(OUT/'summary.json',dict(Study=p['Study'],DistinctSymbolClocks=len({(x['Symbol'],x['At']) for x in s['Receipts']}),
        Appearances=len(s['Receipts']),RecoveredAppearances=sum(x['RecoveredValuation'] or x['OriginalMarkSupported'] for x in s['Receipts']),
        AcquisitionPlan=plan(s['Receipts'],read(work/'joint-manifest.json')),Risk=risk_readback(work),
        PolicyEvaluations=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,ContinuousDrawdownCertified=False,
        Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA']))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args()
    if v.stage=='check':check()
    else:globals()[v.stage](v.work)
