"""Selective VIEW source for exact remaining EQ coverage, existing collector only.
Collection, ciphertext custody, readback and native valuation are separate jobs.
"""
import argparse,collections,hashlib,json,os,re,shutil,subprocess,tempfile,zipfile
from pathlib import Path
from unittest.mock import patch
from . import owner_annual_view_tick_week as week
from . import owner_v3_held_alternative_prefix as prior
from . import owner_v3_held_mark_repair as repair
from . import owner_v3_held_prefix_continuation as continuation
from . import owner_eq_source_provenance as provenance
from .owner_eq_prefix_index import AdaptivePrefixQuery
from . import source_history_universe as src
from . import owner_eer1_source as custody
from . import owner_eur_rollover_continuity as roll
from . import owner_hk50_usdhkd_covered_gap_settlement as tape
from . import owner_terminal_ciphertext_custody as remote
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody_new import derive_recipient
from .custody import seal_new
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
from .ctrader_proto import OpenApiMessages_pb2 as m,OpenApiModelMessages_pb2 as e

REG=Path('ops/v3-selective-held-source-20261210.json')
PLAN=Path('v3-selective-held-plan');CAP=Path('v3-selective-held-protected');PUBLIC=Path('v3-selective-held-public')
OUT=Path('evidence/v3-selective-held-source');SEALED=Path('v3-selective-held-evaluation-sealed')
TAG='research-custody-selective-eq-20261210'
TITLE='Encrypted selective EQ research custody; unpublished'
BODY='MXM_SELECTIVE_EQ_CIPHERTEXT_ONLY_1\nOriginal sealed VIEW packets; unpublished research custody, no keys, plaintext, product, orders or Cloud.'
EXPECTED_ROWS=[
    dict(Day=1785888000000,Symbol='XAUUSD',Side=side,Windows=[[1785963600000,1785967199999]],AffectedSources=['EARLIER_13W_EXPOSED']) for side in ('ASK','BID')
]+[
    dict(Day=1793836800000,Symbol='US500',Side=side,Windows=[[1793916000000,1793919315000]],AffectedSources=['CURRENT_EXPOSED']) for side in ('ASK','BID')
]

def check():
    p=read(REG);prior.check()
    need(p==dict(Study='OWNER_V3_SELECTIVE_HELD_SOURCE_1',ExpectedRows=EXPECTED_ROWS,PreviousPublic=[16386881032,48506513404,
        '340e70f9327f22144642c09afd59cbe09e2111632d5eb6562f99d4cfe68b04bf'],ExpectedRemainingClocks=23,
        ExpectedRemainingAppearances=34,ExpectedSideDays=4,PageBudgetPerSymbolSideDay=16,MaximumRequestsPerDay=64,
        DayDeadlineSeconds=120,MaximumAffectedEvaluationBatches=3,AffectedBooks={'CURRENT_EXPOSED':[0,2],
        'EARLIER_13W_EXPOSED':[2]},RefreshAuthorized=False,Orders=0,CloudActivated=False,ContinuousDrawdownCertified=False),
        'V3_SELECTIVE_REGISTRATION')
    return p

def remaining_rows(report,coverage,p):
    demands=[r for r in report['Receipts'] if r['IsOriginalGap'] and not r['RecoveredBothCostSettings']]
    need(len(demands)==p['ExpectedRemainingClocks'] and sum(len(r['Costs']) for r in demands)==p['ExpectedRemainingAppearances'] and
        all(r['Source'] in p['AffectedBooks'] and set(r['Costs'])<=set(p['AffectedBooks'][r['Source']]) for r in demands),
        'V3_SELECTIVE_EXACT_UNSUPPORTED_POPULATION')
    wanted={(r['Source'],r['Symbol'],side,r['At']) for r in demands for side in ('BID','ASK')}
    intervals=collections.defaultdict(list);sources=collections.defaultdict(set);found=set()
    for r in coverage['CoverageEvidence']:
        key=r['Source'],r['Symbol'],r['Side'],r['At']
        if key not in wanted:continue
        need(key not in found and r['Missing'] and not r['AlternativePrefix'] and not r['AlternativeConflict'],
            'V3_SELECTIVE_UNRECOVERED_SOURCE_BASIS')
        found.add(key)
        for lo,hi in r['Missing']:
            need(r['ObservedAt']<=lo<=hi<=r['At'],'V3_SELECTIVE_MISSING_BOUND')
            for day in range(lo//week.DAY*week.DAY,hi//week.DAY*week.DAY+week.DAY,week.DAY):
                intervals[day,r['Symbol'],r['Side']].append((max(lo,day),min(hi,day+week.DAY-1)))
                sources[day,r['Symbol'],r['Side']].add(r['Source'])
    need(found==wanted,'V3_SELECTIVE_COMPLETE_DEMAND_BASIS')
    rows=[]
    for (day,symbol,side),spans in sorted(intervals.items()):
        merged=[]
        for lo,hi in sorted(spans):
            if merged and lo<=merged[-1][1]+1:merged[-1][1]=max(hi,merged[-1][1])
            else:merged.append([lo,hi])
        rows.append(dict(Day=day,Symbol=symbol,Side=side,Windows=merged,AffectedSources=sorted(sources[day,symbol,side])))
    need(len(rows)==p['ExpectedSideDays'],'V3_SELECTIVE_SIDE_DAY_ROSTER')
    if 'ExpectedRows' in p:need(rows==p['ExpectedRows'],'V3_SELECTIVE_REGISTERED_EXACT_WINDOWS')
    return rows

def configure():
    week.PLAN=PLAN;week.OUT=CAP;week.PUBLIC=PUBLIC

def load_plan(historical_run=None):
    p=check();v=read(PLAN/'plan.json')
    need(v['Study']==p['Study'] and v['RunId']==(str(historical_run) if historical_run is not None else os.environ['GITHUB_RUN_ID']) and v['RegistrationSha256']==sha(REG) and
        v['PriorPublicSha256']==p['PreviousPublic'][2] and v['Rows']==p['ExpectedRows'] and
        v['PlanDerivedFromExactVerifiedPrior'] and v['Orders']==0 and not v['CloudActivated'],'V3_SELECTIVE_PLAN_BINDING')
    return dict(p,PriorPublicSha256=p['PreviousPublic'][2]),v

def plan():
    p=check();PLAN.mkdir(exist_ok=False)
    verified_download(*p['PreviousPublic'],PLAN/'prior')
    rows=remaining_rows(read(PLAN/'prior/source-readback.json'),read(PLAN/'prior/coverage-plan.json'),p)
    write(PLAN/'plan.json',dict(Study=p['Study'],RunId=os.environ['GITHUB_RUN_ID'],RegistrationSha256=sha(REG),Rows=rows,
        PriorPublicSha256=p['PreviousPublic'][2],PlanDerivedFromExactVerifiedPrior=True,
        GlobalSourceInventoryComplete=False,Orders=0,CloudActivated=False))
    shutil.rmtree(PLAN/'prior')

def capture():configure();week.capture(load_plan)

def verify():
    configure();week.verify(load_plan)
    s=read(PUBLIC/'summary.json');s.pop('PriorProbeWindowsExcluded',None)
    s.update(PriorDemonstratedCoverageExcluded=True,RequestedOnlyRemainingPreparedSourceGaps=True,
        WholeEstateAbsenceOfOtherCoverageCertified=False,ValuationAndExecutionRemainSeparate=True)
    write(PUBLIC/'summary.json',s)
    with open(os.environ['GITHUB_OUTPUT'],'a') as f:f.write('complete='+str(s['ScopeComplete']).lower()+'\n')

def prepare(work,historical_run=None):
    p,v=load_plan(historical_run);s=read(PUBLIC/'summary.json')
    need(s['ScopeComplete'] and s['ProviderViewScopeVerified'] and s['UnverifiedPackets']==0 and
        s['PlanSha256']==sha(PLAN/'plan.json'),'V3_SELECTIVE_COMPLETE_PACKET_READBACK_REQUIRED')
    work.mkdir(mode=0o700,parents=True,exist_ok=False)
    repair.prepare(work/'source',repair.RESIDUAL)
    verified_download(*prior.ALTERNATIVE,work/'alternative')
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode();public,_=derive_recipient(key)
    (work/'recipient.pem').write_bytes(public)
    receipt=read(CAP/'receipt.json');materialized=[];manifest=read(work/'source/v3-manifest.json')
    for d in receipt['Days']:
        q=custody.unpack(CAP,d['Sealed'],key,str(historical_run) if historical_run is not None else os.environ['GITHUB_RUN_ID'])
        packets=q['Packets'];need(packets and q['Rows'],'V3_SELECTIVE_AUTHENTIC_PACKET_INPUT')
        account=src.decode(packets[0]['reqType'],packets[0]['req']).ctidTraderAccountId
        need(src.original_account(account),'V3_SELECTIVE_ORIGINAL_ACCOUNT')
        roster=src.decode(packets[0]['resType'],packets[0]['res'])
        need(src.matching(roster,m.ProtoOASymbolsListRes,account),'V3_SELECTIVE_ROSTER_RESPONSE')
        names={r.symbolId:r.symbolName for r in roster.symbol}
        records=collections.defaultdict(lambda:([],[]));original=roll.tick_window
        def observed(request,acct,symbol,side,lo,hi,budget):
            ticks,leaves=original(request,acct,symbol,side,lo,hi,budget)
            need(all(x[2] in week.GOOD for x in leaves),'V3_SELECTIVE_NO_UNVERIFIED_TAPE')
            k=names[symbol],'BID' if side==e.BID else 'ASK'
            records[k][0].extend(ticks);records[k][1].extend((x[0],x[1]) for x in leaves)
            return ticks,leaves
        journal=src.ReadbackJournal(packets)
        with patch.object(roll,'tick_window',observed):rows=week.collect(journal,account,p,[r for r in v['Rows'] if r['Day']==d['Day']])
        need(rows==q['Rows'] and journal.index==len(packets)==d['Requests'],'V3_SELECTIVE_TAPE_PACKET_PARITY')
        for spec in manifest['Sources']:
            if spec['Label'] not in p['AffectedBooks']:continue
            directory=Path(spec['TickDirectory'])
            for (symbol,side),(ticks,spans) in sorted(records.items()):
                sources={label for r in v['Rows'] if r['Day']==d['Day'] and r['Symbol']==symbol and r['Side']==side for label in r['AffectedSources']}
                if spec['Label'] not in sources:continue
                prefix=hashlib.sha256(symbol.encode()).hexdigest()+'-'+side.lower()+'-eer1'
                tf=directory/(prefix+'.ticks');cf=directory/(prefix+'.coverage')
                tape.append(tf,ticks);tape.append(cf,spans)
                materialized.append(dict(Source=spec['Label'],Day=d['Day'],Symbol=symbol,Side=side,
                    NewTicks=len(ticks),NewCoverageSpans=len(spans),TickSha256=sha(tf) if tf.exists() else None,CoverageSha256=sha(cf)))
    write(work/'materialized.json',dict(SourcePlanSha256=sha(PLAN/'plan.json'),VerifiedPackets=s['VerifiedPackets'],
        NewAcceptedTickRecords=s['NewAcceptedTickRecords'],Materialized=materialized))

def evaluate(work):
    p,v=load_plan()
    need(not any(os.environ.get(k) for k in ('GH_TOKEN','R3_CUSTODY_PRIVATE_KEY_PEM','R3_CTRADER_ACCESS_TOKEN',
        'R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN','R3_CTRADER_REFRESH_TOKEN','R3_CTRADER_CLI_PASSWORD')),'V3_SELECTIVE_CREDENTIAL_FREE_EVALUATION')
    OUT.mkdir(parents=True,exist_ok=False);SEALED.mkdir(exist_ok=False)
    source=work/'source';manifest=read(source/'v3-manifest.json');raw=work/'evaluations';raw.mkdir()
    dll=str(Path('research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll').resolve())
    rows=[dict(Source=t['Source'],Symbol=t['Symbol'],At=t['At']+300000*i) for t in repair.check(repair.RESIDUAL)['Targets'] for i in range(t['Count'])]
    demands=collections.defaultdict(set)
    for r in rows:
        for side in ('BID','ASK'):demands[r['Symbol'],side].add(r['At'])
    books={(name,cost):source/'original-coherent/corrected'/name/f'book-V3_COHERENT_EXPERT-S{cost}.json'
        for name,costs in p['AffectedBooks'].items() for cost in costs}
    used=collections.defaultdict(set);iterations=[];stop='EXPLICIT_AFFECTED_EVALUATION_RESOURCE_LIMIT'
    registry=work/'alternative/verified-valuation-registry.json'
    with AdaptivePrefixQuery(registry,work/'selective-prefix.sqlite',prior.check()['ExpectedRegistryRows'],p['MaximumAffectedEvaluationBatches']) as indexer:
        for index in range(p['MaximumAffectedEvaluationBatches']):
            targets={k:continuation.held_demands(read(path),k[1]) for k,path in books.items()}
            for rs in targets.values():
                for r in rs:
                    for side in ('BID','ASK'):demands[r['Symbol'],side].add(r['At'])
            matches,conflicts,count=indexer.query(demands)
            matches={k:x for k,x in matches.items() if not any((k[0],k[1])==(n,s) and x['Witness']['At']<=at<=x['Witness']['SearchThrough'] for n,s,at in conflicts)}
            unique={json.dumps(x,sort_keys=True,default=str):x for x in matches.values()}
            selected=work/f'selected-{index}.json';write(selected,dict(Rows=list(unique.values())))
            candidate=dict(manifest,RecoverHeldCoveredValuations=True,RecoverClosedCoveredValuations=True,
                RecoveryRegistry=str(selected.resolve()),RecoveryRegistrySha256=sha(selected))
            if index==0:
                path=source/'selective-readback.json';write(path,candidate)
                proof=OUT/'original-gap-readback.json'
                subprocess.run(['dotnet',dll,'--v3-held-gap-readback',str(path),str(repair.RESIDUAL),str(proof)],check=True)
                assessment=read(proof)
                affected={(r['Source'],r['Cost']) for r in assessment['AffectedBooks']} & set(books)
            else:
                paired={k:{(r['Symbol'],r['At']) for r in rs if all((r['Symbol'],side,r['At']) in matches for side in ('BID','ASK'))} for k,rs in targets.items()}
                affected={k for k in books if paired[k]-used[k]}
                for k in affected:used[k]|=paired[k]
            if not affected:stop='NO_NEW_SUPPORTED_AFFECTED_BOOK';break
            for k in affected:
                used[k].update((r['Symbol'],r['At']) for r in targets[k] if all((r['Symbol'],side,r['At']) in matches for side in ('BID','ASK')))
            candidate['RecoveryAffectedBooks']={name:sorted(cost for label,cost in affected if label==name) for name in sorted({k[0] for k in affected})}
            path=source/f'selective-{index}.json';write(path,candidate);output=raw/str(index)
            subprocess.run(['dotnet',dll,'--v3-causal-expert',str(path),str(output)],check=True)
            summary=read(output/'summary.json')
            need(summary['ManifestSha256']==sha(path) and summary['OriginalPoliciesReplayed']==summary['OriginalPredictorsRefitted']==
                summary['OriginalLabelsRegenerated']==summary['SourceBrokerRequests']==summary['Orders']==0 and not summary['CloudActivated'] and
                {r['Source'] for r in summary['Sources']}==set(candidate['RecoveryAffectedBooks']),'V3_SELECTIVE_FROZEN_RESULT')
            comparison=[]
            def stats(b):return dict(Closed=len(b['Closed']),NetEur=sum(x['NetEur'] for x in b['Closed']),
                UnknownEquityClocks=sum(x['ConditionalEquityEur'] is None for x in b['Curve']))
            for k in sorted(affected):
                changed=output/k[0]/f'book-V3_COHERENT_EXPERT-S{k[1]}.json'
                after=read(changed);continuation.held_demands(after,k[1])
                comparison.append(dict(Source=k[0],Cost=k[1],Before=stats(read(books[k])),After=stats(after),
                    BeforeBookSha256=sha(books[k]),AfterBookSha256=sha(changed)))
                books[k]=changed
            iterations.append(dict(Index=index,**indexer.receipt(),Comparisons=comparison,ConflictingDemandSides=len(conflicts)))
            if all(not continuation.held_demands(read(path),k[1]) and all(r['ConditionalEquityEur'] is not None for r in read(path)['Curve']) for k,path in books.items()):
                stop='ALL_THREE_TARGET_BOOKS_SAMPLED_EQUITY_COMPLETE';break
    packed=Path(shutil.make_archive(str(work/'affected-books'),'zip',raw))
    cipher=seal_new(packed.read_bytes(),(work/'recipient.pem').read_bytes(),os.environ['GITHUB_RUN_ID']);(SEALED/'affected-books.sealed').write_bytes(cipher)
    write(OUT/'summary.json',dict(Study=p['Study'],Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA'],
        Materialization=read(work/'materialized.json'),Iterations=iterations,StoppingReason=stop,
        OtherPreviouslyRecoveredBookReplayed=False,EvaluationSourceBrokerRequests=0,
        VerifiedSourcePackets=read(work/'materialized.json')['VerifiedPackets'],OriginalPredictorsRefitted=0,Orders=0,CloudActivated=False,
        ContinuousDrawdownCertified=False,HistoricalCalendarContinuityCertified=False,CommonPortfolioAdvantageCertified=False,
        SealedBooksSha256=hashlib.sha256(cipher).hexdigest(),RawBooksZipSha256=sha(packed)))
    print('V3_SELECTIVE_HELD_EVALUATION',len(iterations),stop,flush=True)

def preserve():
    p=check()
    return preserve_registered_source(p, OUT, TAG, TITLE, BODY, int(os.environ['CAPTURE_ARTIFACT_ID']),
        os.environ['CAPTURE_ARTIFACT_DIGEST'], int(os.environ['GITHUB_RUN_ID']), os.environ['GITHUB_SHA'])

def preserve_registered_source(p, out, tag, title, body, aid, digest, original_run, original_revision, expected_bytes=None):
    # Callers validate their immutable registration before entering this route.
    # Never replace the module's check or the identity of the executing job.
    remote.need(os.environ.get('GITHUB_EVENT_NAME')=='push' and os.environ.get('GITHUB_REF')=='refs/heads/main' and
        os.environ.get('GITHUB_ACTOR_ID')=='322088485' and not any(os.environ.get(k) for k in
        ('R3_CUSTODY_PRIVATE_KEY_PEM','R3_CTRADER_ACCESS_TOKEN','R3_CTRADER_CLIENT_SECRET','R3_CTRADER_CLI_PASSWORD',
        'R3_CTRADER_REFRESH_TOKEN','R3_CTRADER_OAUTH_PAIR_V1','R3_GITHUB_OAUTH_WRITER_PRIVATE_KEY')),
        'V3_SELECTIVE_CIPHERTEXT_CUSTODY_SCOPE')
    digest=digest.removeprefix('sha256:')
    meta=remote.api(f'actions/artifacts/{aid}')
    remote.need(meta['workflow_run']['id']==original_run and meta['workflow_run']['head_sha']==original_revision and
        meta['digest']=='sha256:'+digest and not meta['expired'] and
        (expected_bytes is None or meta['size_in_bytes']==expected_bytes),'V3_SELECTIVE_CUSTODY_SOURCE_BINDING')
    out.mkdir(parents=True,exist_ok=True)
    with tempfile.TemporaryDirectory() as work:
        path=Path(work)/('eq-selective-'+str(original_run)+'-original.zip')
        with path.open('wb') as f:remote.gh(['api',f'repos/{remote.REPO}/actions/artifacts/{aid}/zip'],f)
        remote.need(remote.sha(path)==digest and path.stat().st_size==meta['size_in_bytes'],'V3_SELECTIVE_ORIGINAL_ARCHIVE')
        with zipfile.ZipFile(path) as z:
            names=z.namelist();remote.need(z.testzip() is None and len(names)==len(set(names)) and
                'receipt.json' in names and any(re.fullmatch(r'day-\d+\.sealed',n) for n in names) and
                all(n=='receipt.json' or re.fullmatch(r'day-\d+\.sealed',n) for n in names),'V3_SELECTIVE_SEALED_ONLY_CUSTODY')
        releases=json.loads(remote.gh(['api','--paginate','--slurp',f'repos/{remote.REPO}/releases?per_page=100']))
        found=[r for page in releases for r in page if r['tag_name']==tag];remote.need(len(found)<=1,'V3_SELECTIVE_UNIQUE_DRAFT')
        if found:r=found[0]
        else:
            request=Path(work)/'draft.json';remote.write(request,dict(tag_name=tag,target_commitish=os.environ['GITHUB_SHA'],name=title,body=body,draft=True,prerelease=True,make_latest='false'))
            r=json.loads(remote.gh(['api','--method','POST',f'repos/{remote.REPO}/releases','--input',str(request)]))
        remote.need(r['draft'] and r['published_at'] is None and r['name']==title and r['body']==body,'V3_SELECTIVE_UNPUBLISHED_RESEARCH_CUSTODY')
        asset=remote.upload(path,r['id'],tag=tag);whole=hashlib.sha256()
        remote.need(remote.remote_readback(asset,whole)==meta['size_in_bytes'] and whole.hexdigest()==digest,
            'V3_SELECTIVE_COMPLETE_REMOTE_ORIGINAL')
        current=remote.api(f"releases/{r['id']}");remote.need(current['draft'] and current['published_at'] is None and current['tag_name']==tag and
            current['name']==title and current['body']==body,'V3_SELECTIVE_DRAFT_RETAINED')
        remote.write(out/'source-custody.json',dict(Study=p['Study'],Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA'],
            OriginalRun=original_run,OriginalRevision=original_revision,
            OriginalArtifact=aid,ArchiveSha256=digest,ReleaseId=r['id'],Asset=asset,CompleteRemoteReadbackVerified=True,
            SourceDecrypted=False,Published=False,Orders=0,CloudActivated=False))

def main():
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','plan','capture','verify','prepare','evaluate','preserve']);a.add_argument('--work',type=Path);v=a.parse_args()
    if v.stage in ('prepare','evaluate'):globals()[v.stage](v.work)
    else:globals()[v.stage]()
if __name__=='__main__':main()
