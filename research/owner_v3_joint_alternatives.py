"""Use frozen V3 forecasts in two new common-book allocation variants.
No replay of original policies, new broker requests or refits.
"""
import argparse,collections,hashlib,io,json,os,shutil,subprocess,zipfile
from decimal import Decimal
from pathlib import Path
from . import owner_v3_selective_held_source as selective
from . import owner_v3_current_residual as residual
from . import owner_v3_held_mark_repair as repair
from . import owner_v3_held_alternative_prefix as prior
from . import owner_v3_held_prefix_continuation as continuation
from . import owner_eq_source_provenance as provenance
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody import unseal_new,seal_new
from .bounded_exact_json import write
from .verified_research_cache import sha
from .merge_eur_scenarios import read
from .decode import need
REG=Path('ops/v3-joint-alternative-frontier-20261210.json')
OUT=Path('v3-joint-alternatives-public')
SEALED=Path('v3-joint-alternatives-sealed')
PINS=json.loads("{\"Study\":\"OWNER_V3_JOINT_ALTERNATIVE_FRONTIER_1\",\"SearchWidth\":32,\"Costs\":[0,2],\"Sources\":[\"CURRENT_EXPOSED\",\"EARLIER_13W_EXPOSED\"],\"SelectiveRun\":48522948287,\"SelectivePlan\":[16393067022,48522948287,\"33a8fdf47807482fa584187daaa717848f5105dec027426ec7c33041273d97b5\"],\"SelectivePublic\":[16394028007,48522948287,\"7c75ab46a8935f5a7fbaf224115345becc6f6b2acf1a94b3c64527a7ee3911ff\"],\"SelectiveProtected\":[16391679985,48522948287,\"2ae796fda619a147307276e5f100ffeb9ae51530d76fda3abba9eae7feb5e763\"],\"EarlierS0Sealed\":[16391112826,48517648674,\"03fe18c1f5190fffa80171550201554918d6f8fb7133103c4172f413f7edb36a\"],\"RestoredSelective\":[16401030606,48534137261,\"ecd4d58c5a0196049764c25d16f974d50d2ef28c489cdf6e8a28b114bf4a47f6\"],\"OriginalPoliciesReplayed\":0,\"OriginalPredictorsRefitted\":0,\"Orders\":0,\"SourceBrokerRequests\":0,\"CloudActivated\":false}")
def check():
    p=read(REG);need(p==PINS,'V3_JOINT_REGISTRATION')
    selective.check();residual.diagnose_registration()
    need(read(Path('ops/native-combined-frozen-capital-20261208.json'))['SearchWidth']==p['SearchWidth'],'V3_EXISTING_FRONTIER_WIDTH')
    return p
def add_archive(raw,expected,demands):
    need(hashlib.sha256(raw).hexdigest()==expected,'V3_JOINT_PRIOR_BOOK_ARCHIVE')
    with zipfile.ZipFile(io.BytesIO(raw)) as z:
        need(len(z.namelist())==len(set(z.namelist())) and z.testzip() is None,'V3_JOINT_PRIOR_BOOK_CRC')
        count=0
        for n in z.namelist():
            if not n.endswith(('book-V3_COHERENT_EXPERT-S0.json','book-V3_COHERENT_EXPERT-S2.json')):continue
            book=json.loads(z.read(n),parse_float=Decimal)
            rows=continuation.held_demands(book,book['Cost'])+book['HeldValuationRecoveries']
            for row in rows:
                for side in ('BID','ASK'):demands[row['Symbol'],side].add(row['At'])
            count+=1
        need(count>0,'V3_JOINT_PRIOR_BOOKS_REQUIRED')
        return count
def prepare(work):
    p=check();residual.authority()
    for key,dest in [('SelectivePlan',selective.PLAN),('SelectivePublic',selective.PUBLIC),('SelectiveProtected',selective.CAP)]:
        verified_download(*p[key],dest)
    selective.prepare(work,historical_run=p['SelectiveRun'])
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    demands=collections.defaultdict(set)
    for t in repair.check(repair.RESIDUAL)['Targets']:
        for side in ('BID','ASK'):demands[t['Symbol'],side].update(t['At']+300000*i for i in range(t['Count']))
    verified_download(*p['RestoredSelective'],work/'restored-selective')
    raw=unseal_new(residual.sealed_member(work/'restored-selective'/residual.ASSET),key,str(residual.RUN))
    count=add_archive(raw,residual.RAW_SHA,demands);del raw
    verified_download(*p['EarlierS0Sealed'],work/'earlier-sealed')
    s=read(Path('evidence/v3-held-prefix-continuation/16391069218/summary.json'))
    cipher=(work/'earlier-sealed/affected-books.sealed').read_bytes()
    need(hashlib.sha256(cipher).hexdigest()==s['SealedBooksSha256'],'V3_JOINT_EARLIER_ENVELOPE')
    raw=unseal_new(cipher,key,str(p['EarlierS0Sealed'][1]))
    count+=add_archive(raw,s['RawBooksZipSha256'],demands);del raw,cipher
    registry=work/'alternative/verified-valuation-registry.json'
    matches,conflicts,rows=provenance.scan_alternative(registry,demands,prior.check()['ExpectedRegistryRows'])
    matches=residual.filter_conflicts(matches,conflicts)
    chosen=work/'joint-valuation-registry.json'
    unique={json.dumps(x,sort_keys=True,default=str):x for x in matches.values()}
    write(chosen,dict(Rows=list(unique.values())))
    manifest=read(work/'source/v3-manifest.json')
    manifest.update(Study=p['Study'],RecoverHeldCoveredValuations=True,RecoverClosedCoveredValuations=True,
        RecoveryRegistry=str(chosen.resolve()),RecoveryRegistrySha256=sha(chosen),JointSearchWidth=p['SearchWidth'])
    write(work/'joint-manifest.json',manifest)
    write(work/'joint-provenance.json',dict(Selective=read(work/'materialized.json'),RegistryRows=rows,
        DemandedSides=sum(len(a) for a in demands.values()),MatchedSides=len(matches),Conflicts=len(conflicts),
        PriorBookAppearances=count,RegistrySha256=sha(chosen),OriginalPoliciesReplayed=0,SourceBrokerRequests=0))
def evaluate(work):
    p=check()
    need(not any(os.environ.get(k) for k in ('GH_TOKEN','R3_CUSTODY_PRIVATE_KEY_PEM','R3_CTRADER_ACCESS_TOKEN',
        'R3_CTRADER_REFRESH_TOKEN','R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN','R3_CTRADER_CLI_PASSWORD')),'V3_JOINT_CREDENTIAL_FREE')
    output=work/'joint-result';dll=Path('research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll').resolve()
    subprocess.run(['dotnet',str(dll),'--v3-causal-expert',str(work/'joint-manifest.json'),str(output)],check=True)
    s=read(output/'summary.json');need(s['Study']==p['Study'] and s['ManifestSha256']==sha(work/'joint-manifest.json') and
        {x['Source'] for x in s['Sources']}==set(p['Sources']) and s['OriginalPoliciesReplayed']==s['OriginalPredictorsRefitted']==s['OriginalLabelsRegenerated']==s['Orders']==s['SourceBrokerRequests']==0 and not s['CloudActivated'],'V3_JOINT_AUTHENTIC_RESULT')
    reports=[]
    for src in s['Sources']:
        policies=src['Books']['Policies']
        need({(x['Policy'],x['Cost']) for x in policies}=={(n,c) for n in ('V3_JOINT_CHAMPION','V3_JOINT_ALTERNATIVES') for c in p['Costs']},'V3_JOINT_COMPLETE_BOOKS')
        counts=src['JointCandidateCounts'];need(counts['V3_JOINT_ALTERNATIVES']>=counts['V3_JOINT_CHAMPION'],'V3_JOINT_ALTERNATIVE_POPULATION')
        comparisons=[]
        for cost in p['Costs']:
            pair=[next(x for x in policies if x['Policy']==n and x['Cost']==cost) for n in ('V3_JOINT_CHAMPION','V3_JOINT_ALTERNATIVES')]
            def metrics(x):
                b=read(output/src['Source']/x['DetailsFile'])
                return dict(Policy=x['Policy'],NET=x['ClosedNet'],BRUT=x['ClosedGross'],FullyReconciledClosedNet=x['FullyReconciledClosedNet'],
                    Closures=sum(y['CompletesRoundTrip'] for y in b['Closed']),UnknownEquity=x['UnknownEquityClocks'],UnknownFunding=x['UnknownFundingClocks'],
                    SampledDD=x['Summary']['MaximumSampledDrawdown'],MarginHours=x['MarginEurHours'],RiskOverruns=x['RiskOverrunCount'],
                    Weeks=list(x['ObservedIsoWeeks']),FinalHeld=x['Summary']['OpenPositions'],FinalPending=x['Summary']['PendingIntents'],
                    BookSha256=sha(output/src['Source']/x['DetailsFile']))
            a,b=map(metrics,pair)
            comparisons.append(dict(Cost=cost,Champion=a,Alternatives=b,ConditionalClosedNetDelta=b['NET']-a['NET'],
                CausalAdditiveFrontierOnly=True,GeneralizableAdvantageCertified=False))
        reports.append(dict(Source=src['Source'],SourceSha256=src['SourceSha256'],CandidateCounts=counts,Comparisons=comparisons))
    OUT.mkdir(exist_ok=False);SEALED.mkdir(exist_ok=False)
    packed=Path(shutil.make_archive(str(work/'joint-result'),'zip',output))
    cipher=seal_new(packed.read_bytes(),(work/'recipient.pem').read_bytes(),os.environ['GITHUB_RUN_ID'])
    (SEALED/'joint-books.sealed').write_bytes(cipher)
    write(OUT/'summary.json',dict(Study=p['Study'],Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA'],
        Provenance=read(work/'joint-provenance.json'),Reports=reports,RawBooksSha256=sha(packed),SealedBooksSha256=hashlib.sha256(cipher).hexdigest(),
        OriginalPoliciesReplayed=0,OriginalPredictorsRefitted=0,Orders=0,SourceBrokerRequests=0,CloudActivated=False,ContinuousDrawdownCertified=False,
        IndependentConfirmation=False,DependenceValueCertified=False,ActualPortfolioAdvantageCertified=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args()
    if v.stage=='check':check()
    else:globals()[v.stage](v.work)
