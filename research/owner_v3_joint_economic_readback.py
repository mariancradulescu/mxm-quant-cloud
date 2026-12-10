"""Read the eight already executed V3 common books, not another replay.
Only aggregate receipts leave the protected runner. Original sealed ZIP custody
uses the existing draft Release upload/readback mechanism, without the key.
"""
import argparse,collections,hashlib,io,json,os,tempfile,zipfile
from decimal import Decimal
from pathlib import Path
from . import owner_terminal_ciphertext_custody as remote
from . import owner_v3_current_residual as residual
from . import owner_v3_joint_alternatives as joint
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody import unseal_new
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
REG=Path('ops/v3-joint-economic-readback-20261210.json')
PINS=json.loads("{\"Study\":\"OWNER_V3_JOINT_ECONOMIC_READBACK_1\",\"Run\":48540662257,\"Revision\":\"a1c14e1dbaa19749ec7a0b772ea85d0d27ab5cdc\",\"PublicArtifact\":16403913267,\"PublicSha\":\"ed21ef986af9bb4a03c44e1a798ef6bf6ebedcd96bd03f925de34e346d79db4b\",\"SealedArtifact\":16404622523,\"ArchiveBytes\":58155769,\"ArchiveSha\":\"28316f26084bebd2b2e92d723ca174284b2f521782611ac3846c7a066d48cd78\",\"SealedSha\":\"9f56ee68cdb8240fbe9bfe9873ee1d65fcb56113fac2ced7a68b56a12b696976\",\"RawSha\":\"6517147608db85af2c95c0dab8a5488bb67386367c678a0e2397ba7f3c4eb593\",\"PolicyEvaluations\":0,\"Orders\":0,\"CloudActivated\":false}")
OUT=Path('v3-joint-readback-public')
TAG='research-custody-v3-joint-books-20261210'
TITLE='Encrypted V3 joint books; unpublished research custody'
BODY='MXM_V3_JOINT_BOOKS_CIPHERTEXT_ONLY_1\nOriginal sealed result archive only; no plaintext, keys, product, orders or Cloud.'
ASSET='v3-joint-alternatives-16404622523-original.zip'
def check():
    p=read(REG);need(p==PINS,'V3_JOINT_READBACK_REGISTRATION');return p
def digest(b):return hashlib.sha256(b).hexdigest()
def member(path,p,member_name='joint-books.sealed'):
    need(path.stat().st_size==p['ArchiveBytes'] and sha(path)==p['ArchiveSha'],'V3_JOINT_EXACT_ORIGINAL_ARCHIVE')
    with zipfile.ZipFile(path) as z:
        need(z.namelist()==[member_name] and z.testzip() is None,'V3_JOINT_SEALED_ONLY_CRC')
        b=z.read(member_name)
    need(digest(b)==p['SealedSha'],'V3_JOINT_SEALED_MEMBER');return b
def download(path,p,member_name='joint-books.sealed'):
    a=remote.api(f"actions/artifacts/{p['SealedArtifact']}")
    need(a['workflow_run']['id']==p['Run'] and a['workflow_run']['head_sha']==p['Revision'] and
        a['size_in_bytes']==p['ArchiveBytes'] and a['digest']=='sha256:'+p['ArchiveSha'] and not a['expired'],'V3_JOINT_ARTIFACT_BINDING')
    with path.open('wb') as f:remote.gh(['api',f"repos/{remote.REPO}/actions/artifacts/{p['SealedArtifact']}/zip"],f)
    return member(path,p,member_name)
def preserve(member_name='joint-books.sealed'):
    p=check();residual.authority();need(not os.environ.get('R3_CUSTODY_PRIVATE_KEY_PEM'),'V3_JOINT_CIPHERTEXT_ONLY')
    OUT.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory() as d:
        path=Path(d)/ASSET;download(path,p,member_name)
        releases=json.loads(remote.gh(['api','--paginate','--slurp',f'repos/{remote.REPO}/releases?per_page=100']))
        found=[x for page in releases for x in page if x['tag_name']==TAG];need(len(found)<=1,'V3_JOINT_UNIQUE_DRAFT')
        if found:r=found[0]
        else:
            req=Path(d)/'draft.json';write(req,dict(tag_name=TAG,target_commitish=os.environ['GITHUB_SHA'],name=TITLE,body=BODY,draft=True,prerelease=True,make_latest='false'))
            r=json.loads(remote.gh(['api','--method','POST',f'repos/{remote.REPO}/releases','--input',str(req)]))
        def valid(r):need(r['draft'] and r['published_at'] is None and r['tag_name']==TAG and r['name']==TITLE and r['body']==BODY,'V3_JOINT_DRAFT_ONLY')
        valid(r);asset=remote.upload(path,r['id'],tag=TAG);whole=hashlib.sha256()
        need(remote.remote_readback(asset,whole)==p['ArchiveBytes'] and whole.hexdigest()==p['ArchiveSha'],'V3_JOINT_REMOTE_EXACT')
        valid(remote.api(f"releases/{r['id']}"))
        write(OUT/'custody.json',dict(OriginalRun=p['Run'],OriginalArtifact=p['SealedArtifact'],ArchiveSha256=p['ArchiveSha'],
            SealedMemberSha256=p['SealedSha'],ReleaseId=r['id'],Asset=asset,CompleteRemoteReadbackVerified=True,
            Published=False,SourceDecrypted=False,Orders=0,CloudActivated=False,Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA']))
def prepare(work):
    p=check();residual.authority();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    verified_download(p['PublicArtifact'],p['Run'],p['PublicSha'],work/'public')
    s=read(work/'public/summary.json')
    need(s['Run']==str(p['Run']) and s['Revision']==p['Revision'] and s['RawBooksSha256']==p['RawSha'] and s['SealedBooksSha256']==p['SealedSha'] and s['Orders']==0 and not s['CloudActivated'],'V3_JOINT_PUBLIC_RECEIPT')
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    cipher=download(work/ASSET,p);raw=unseal_new(cipher,key,str(p['Run']))
    need(digest(raw)==p['RawSha'],'V3_JOINT_RAW_BOOKS_SHA');(work/'joint.zip').write_bytes(raw);del raw,cipher
    j=joint.check();verified_download(*j['RestoredSelective'],work/'prior-restored')
    cipher=residual.sealed_member(work/'prior-restored'/residual.ASSET)
    raw=unseal_new(cipher,key,str(residual.RUN));need(digest(raw)==residual.RAW_SHA,'V3_JOINT_PRIOR_SELECTIVE')
    (work/'prior-selective.zip').write_bytes(raw);del raw,cipher
    verified_download(*j['EarlierS0Sealed'],work/'prior-earlier')
    s=read(Path('evidence/v3-held-prefix-continuation/16391069218/summary.json'))
    cipher=(work/'prior-earlier/affected-books.sealed').read_bytes()
    need(digest(cipher)==s['SealedBooksSha256'],'V3_JOINT_PRIOR_EARLIER_SEALED')
    raw=unseal_new(cipher,key,str(j['EarlierS0Sealed'][1]));need(digest(raw)==s['RawBooksZipSha256'],'V3_JOINT_PRIOR_EARLIER_RAW')
    (work/'prior-earlier.zip').write_bytes(raw)
def load(z,n,expected=None):
    raw=z.read(n)
    if expected is not None:need(digest(raw)==expected,'V3_JOINT_INDIVIDUAL_BOOK_SHA')
    return json.loads(raw,parse_float=Decimal)
def normalized_id(x):return x.split('/',1)[1] if '/' in x else x
def fill_sig(x):
    return tuple([normalized_id(x['Id'])]+[x.get(k) for k in ('Kind','At','Side','Units','Price','Stop','Target','RequestedAt','ReservedRisk','FundingReconciled','NativeStop','NativeTriggerAt')]+[x['Quote']['Symbol']])
def closed_sig(x):
    return tuple([normalized_id(x['PositionId'])]+[x.get(k) for k in ('Symbol','OpenedAt','ClosedAt','Units','GrossEur','SpreadEur','SlippageEur','ConversionEur','CommissionsEur','FinancingEur','NetEur','CompletesRoundTrip','Reason')])
def selected_sig(x):
    return sorted(tuple(y.get(k) for k in ('Symbol','H','ProposedUnits','DecisionValue','ReservedRisk','MarginCost')) for y in x['Selected'])
def histogram(rows,key):return dict(collections.Counter(key(r) for r in rows))
def allocation(a,b,aa,bb):
    A={r['At']:r for r in aa};B={r['At']:r for r in bb};need(len(A)==len(aa) and len(B)==len(bb) and set(A)==set(B),'V3_JOINT_ALLOCATION_CLOCKS')
    added=[at for at in A if B[at]['Offered']>A[at]['Offered']]
    need(all(B[at]['Offered']>=A[at]['Offered'] for at in A),'V3_JOINT_OFFER_SUPERSET_COUNTS')
    different=[at for at in A if selected_sig(A[at])!=selected_sig(B[at])]
    # The receipts do not contain identities for ALL unselected geometries.
    # Differences in aggregate eligibility are NOT a per-offer cause.
    return dict(OfferClocks=len(A),ExpandedOfferClocks=len(added),
        ExpandedOffers=sum(B[t]['Offered']-A[t]['Offered'] for t in added),
        ExpandedClocksWithMoreIndividuallyFeasible=sum(B[t]['IndividuallyFeasible']>A[t]['IndividuallyFeasible'] for t in added),
        ExpandedClocksWithoutMoreIndividuallyFeasible=sum(B[t]['IndividuallyFeasible']<=A[t]['IndividuallyFeasible'] for t in added),
        ExpandedClocksWithNoSelected=sum(not B[t]['Selected'] for t in added),
        SelectedReceiptChangedClocks=len(different),
        ObjectiveChangedClocks=sum(A[t]['ValueEur']!=B[t]['ValueEur'] for t in A),
        ChampionDecisionReasons=histogram(a['Decisions'],lambda x:x['Reason']),
        AlternativeDecisionReasons=histogram(b['Decisions'],lambda x:x['Reason']),
        ConfirmedFillSequenceIdentical=[fill_sig(x) for x in a['Fills']]==[fill_sig(x) for x in b['Fills']],
        ClosedFragmentSequenceIdentical=[closed_sig(x) for x in a['Closed']]==[closed_sig(x) for x in b['Closed']],
        AllUnselectedGeometryIdentitiesConserved=False)
def bridge(old,new):
    a={normalized_id(x['PositionId']):x for x in old['Closed']};b={normalized_id(x['PositionId']):x for x in new['Closed']}
    need(len(a)==len(old['Closed']) and len(b)==len(new['Closed']),'V3_JOINT_SINGLE_FRAGMENT_BRIDGE')
    common=set(a)&set(b)
    def total(xs,k):return sum((x[k] for x in xs),Decimal(0))
    def diff(k):return dict(Old=total(a.values(),k),New=total(b.values(),k),
        Removed=-total((a[x] for x in set(a)-set(b)),k),Added=total((b[x] for x in set(b)-set(a)),k),
        MatchedDelta=sum((b[x][k]-a[x][k] for x in common),Decimal(0)))
    money={k:diff(k) for k in ('GrossEur','NetEur')}
    for d in money.values():need(abs(d['New']-d['Old']-d['Removed']-d['Added']-d['MatchedDelta'])<Decimal('1e-20'),'V3_JOINT_BRIDGE_SUM')
    def grouped(rows):
        out={}
        for x in rows:
            a=out.setdefault(x['Symbol'],dict(Closed=0,Gross=Decimal(0),Net=Decimal(0)))
            a['Closed']+=1;a['Gross']+=x['GrossEur'];a['Net']+=x['NetEur']
        return out
    return dict(MatchedOriginIdentities=len(common),Removed=len(set(a)-set(b)),Added=len(set(b)-set(a)),
        MatchedChangedClose=sum(closed_sig(a[x])!=closed_sig(b[x]) for x in common),
        Money=money,OldByInstrument=grouped(old['Closed']),NewByInstrument=grouped(new['Closed']),
        OldUnknownEquity=sum(x['ConditionalEquityEur'] is None for x in old['Curve']),
        NewUnknownEquity=sum(x['ConditionalEquityEur'] is None for x in new['Curve']),
        CausalComponentAttributionCertified=False)
def calibration(z,source):
    index=load(z,source+'/calibration-index.json');groups={}
    for part in index:
        rows=load(z,source+'/'+part['File'],part['Sha256']);need(len(rows)==part['Rows'],'V3_JOINT_SHARD_ROSTER')
        for row in rows:
            x=row['Original'];f=x['Forecast'];k=x['Model']+'/'+x['Phase']
            g=groups.setdefault(k,dict(Count=0,Known=0,PositiveGate=0,PositiveGateKnown=0,
                PositiveGateGross=Decimal(0),PositiveGateNet=Decimal(0),NetSquaredError=Decimal(0),GrossSquaredError=Decimal(0),Days=set()))
            g['Count']+=1;selected=row['Gross']>0 and row['Lower']>0
            g['PositiveGate']+=selected
            if x['ActualNet'] is None or x['ActualGross'] is None:continue
            need(x['ActualAvailableAt']>x['At'] and f['LatestAvailableAt']<x['At'],'V3_JOINT_FORECAST_CAUSALITY')
            g['Known']+=1;g['Days'].add(x['At']//86400000)
            n=row['Distribution']['Net'] if row['AdjustmentAuthorized'] and row['Distribution'] is not None else f['Net']
            g['NetSquaredError']+=(n-x['ActualNet'])**2;g['GrossSquaredError']+=(row['Gross']-x['ActualGross'])**2
            if selected:
                g['PositiveGateKnown']+=1;g['PositiveGateGross']+=x['ActualGross'];g['PositiveGateNet']+=x['ActualNet']
    for g in groups.values():
        g['DistinctOriginDays']=len(g.pop('Days'))
        g['NetMSE']=g.pop('NetSquaredError')/g['Known'] if g['Known'] else None
        g['GrossMSE']=g.pop('GrossSquaredError')/g['Known'] if g['Known'] else None
    return groups
def evaluate(work):
    p=check();need(not any(os.environ.get(k) for k in (*residual.DENIED,'GH_TOKEN','R3_CUSTODY_PRIVATE_KEY_PEM')),'V3_JOINT_READBACK_CREDENTIAL_FREE')
    need(sha(work/'joint.zip')==p['RawSha'] and sha(work/'prior-selective.zip')==residual.RAW_SHA,'V3_JOINT_LOCAL_RAW_HASH')
    s=read(work/'public/summary.json');prior=read(residual.EVIDENCE/'summary.json');earlier=read(Path('evidence/v3-held-prefix-continuation/16391069218/summary.json'))
    last={}
    for it in prior['Iterations']:
        for c in it['Comparisons']:last[c['Source'],c['Cost']]=(it['Index'],c['AfterBookSha256'])
    reports=[]
    with zipfile.ZipFile(work/'joint.zip') as z,zipfile.ZipFile(work/'prior-selective.zip') as old,zipfile.ZipFile(work/'prior-earlier.zip') as old0:
        for a in (z,old,old0):need(len(a.namelist())==len(set(a.namelist())) and a.testzip() is None,'V3_JOINT_READBACK_CRC')
        for src in s['Reports']:
            name=src['Source'];pairs=[]
            for c in src['Comparisons']:
                cost=c['Cost'];A='V3_JOINT_CHAMPION';B='V3_JOINT_ALTERNATIVES'
                a=load(z,f'{name}/book-{A}-S{cost}.json',c['Champion']['BookSha256'])
                b=load(z,f'{name}/book-{B}-S{cost}.json',c['Alternatives']['BookSha256'])
                aa=load(z,f'{name}/allocation-{A}-S{cost}.json');bb=load(z,f'{name}/allocation-{B}-S{cost}.json')
                if (name,cost) in last:i,h=last[name,cost];archive=old
                else:i=earlier['Iterations'][-1]['Index'];h=earlier['Iterations'][-1]['AfterBookSha256'];archive=old0
                baseline=load(archive,f'{i}/{name}/book-V3_COHERENT_EXPERT-S{cost}.json',h)
                pairs.append(dict(Cost=cost,Allocation=allocation(a,b,aa,bb),HistoricalBridge=bridge(baseline,a)))
            reports.append(dict(Source=name,Comparisons=pairs,ForecastDiagnostics=calibration(z,name),
                ForecastRowsNotIndependentOrAdditivePortfolioProfit=True))
    OUT.mkdir(exist_ok=True);write(OUT/'readback.json',dict(Study=p['Study'],OriginalRun=p['Run'],OriginalRawSha256=p['RawSha'],
        Reports=reports,PolicyEvaluations=0,OriginalPredictorsRefitted=0,Orders=0,CloudActivated=False,
        CausalComponentAttributionCertified=False,IndependentConfirmation=False,Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA']))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','preserve','prepare','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args()
    if v.stage in ('prepare','evaluate'):globals()[v.stage](v.work)
    else:globals()[v.stage]()
