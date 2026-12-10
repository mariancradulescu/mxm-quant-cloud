"""Extend exact existing prefix evidence to gaps exposed by a corrected path.
Only the affected frozen book is evaluated, only after new paired source support.
"""
import argparse,collections,hashlib,json,os,shutil,subprocess,zipfile
from decimal import Decimal
from pathlib import Path
from . import owner_v3_held_alternative_prefix as prior
from . import owner_v3_held_mark_repair as repair
from . import owner_eq_source_provenance as provenance
from .owner_eq_prefix_index import PrefixIndex
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody_new import derive_recipient
from .custody import seal_new
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need

REG=Path('ops/v3-held-prefix-continuation-20261210.json')
OUT=Path('evidence/v3-held-prefix-continuation')
SEALED=Path('v3-held-prefix-continuation-sealed')
BOOK='corrected/EARLIER_13W_EXPOSED/book-V3_COHERENT_EXPERT-S0.json'

def check():
    p=read(REG);prior.check()
    need(p==dict(Study='OWNER_V3_HELD_PREFIX_CONTINUATION_1',PreviousRun=48506513404,
        PreviousPublicArtifact=16386881032,PreviousPublicSha256='340e70f9327f22144642c09afd59cbe09e2111632d5eb6562f99d4cfe68b04bf',
        PreviousBooksArtifact=16386396528,PreviousBooksSha256='47daf242485a125954972db1b7f3d5614835a6f58929cf2d3f481a318b5e3120',
        AffectedSource='EARLIER_13W_EXPOSED',AffectedCost=0,PreviousUnknownClocks=35,MaximumNewAffectedEvaluations=3,
        OriginalPredictorsRefitted=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,ContinuousDrawdownCertified=False),
        'V3_PREFIX_CONTINUATION_REGISTRATION')
    return p

def held_demands(book,expected_cost=0):
    """Reconcile exact held identities from confirmed fragments, never requests."""
    need(expected_cost in (0,2) and book['Cost']==expected_cost,'V3_PREFIX_BOOK_COST')
    fills=sorted(enumerate(book['Fills']),key=lambda x:(x[1]['At'],x[0]))
    curve=book['Curve'];need(all(a['At']<b['At'] for a,b in zip(curve,curve[1:])), 'V3_PREFIX_CURVE_ORDER')
    held={};cursor=0;rows=[]
    for clock in curve:
        at=clock['At']
        while cursor<len(fills) and fills[cursor][1]['At']<=at:
            f=fills[cursor][1];cursor+=1
            if f['Kind'] not in ('OPEN_FILL','CLOSE_FILL'):continue
            key=f['Id'];units=Decimal(str(f['Units']));symbol=f['Quote']['Symbol']
            need(units>0 and f['Quote']['At']==f['At'],'V3_PREFIX_CONFIRMED_FILL')
            if f['Kind']=='OPEN_FILL':
                need(key not in held,'V3_PREFIX_DUPLICATE_OPEN');held[key]=(symbol,units)
            else:
                need(key in held and held[key][0]==symbol and units<=held[key][1],'V3_PREFIX_FRAGMENT_BINDING')
                left=held[key][1]-units
                if left:held[key]=(symbol,left)
                else:del held[key]
        need(len(held)==clock['Held'],'V3_PREFIX_HELD_ROSTER')
        if clock['ConditionalEquityEur'] is None:
            rows.extend(dict(Symbol=s,At=at,Position=key) for key,(s,_) in sorted(held.items()))
    return rows

def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    need(os.environ.get('GITHUB_EVENT_NAME')=='push' and os.environ.get('GITHUB_REF')=='refs/heads/main' and
        os.environ.get('GITHUB_ACTOR_ID')=='322088485' and os.environ.get('GITHUB_RUN_ATTEMPT')=='1',
        'V3_PREFIX_OWNER_EVENT')
    verified_download(p['PreviousPublicArtifact'],p['PreviousRun'],p['PreviousPublicSha256'],work/'previous-public')
    verified_download(p['PreviousBooksArtifact'],p['PreviousRun'],p['PreviousBooksSha256'],work/'previous-books')
    result=read(work/'previous-public/result.json');book=read(work/'previous-books'/BOOK)
    need(result['CorrectedEvaluationExecuted'] and result['SameFrozenPredictions'] and len(result['Comparisons'])==1 and
        result['Comparisons'][0]['Source']==p['AffectedSource'] and result['Comparisons'][0]['Cost']==p['AffectedCost'] and
        sum(r['ConditionalEquityEur'] is None for r in book['Curve'])==p['PreviousUnknownClocks'],
        'V3_PREFIX_BASELINE_BINDING')
    held_demands(book)
    verified_download(*prior.ALTERNATIVE,work/'alternative')
    repair.prepare(work/'source',repair.RESIDUAL)
    public,_=derive_recipient(os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode())
    (work/'recipient.pem').write_bytes(public)
    write(work/'provenance.json',dict(Study=p['Study'],RegistrationSha256=sha(REG),
        BaselineBookSha256=sha(work/'previous-books'/BOOK),
        RegistrySha256=sha(work/'alternative/verified-valuation-registry.json'),Alternative=list(prior.ALTERNATIVE),
        PreviousBooksArtifact=p['PreviousBooksArtifact'],PreviousPublicArtifact=p['PreviousPublicArtifact']))

def evaluate(work):
    p=check()
    need(not any(os.environ.get(k) for k in ('GH_TOKEN','R3_CUSTODY_PRIVATE_KEY_PEM','R3_CTRADER_ACCESS_TOKEN',
        'R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN','R3_CTRADER_REFRESH_TOKEN','R3_CTRADER_CLI_PASSWORD')),'V3_PREFIX_CREDENTIAL_FREE')
    binding=read(work/'provenance.json');registry=work/'alternative/verified-valuation-registry.json'
    book_path=work/'previous-books'/BOOK
    need(binding['RegistrationSha256']==sha(REG) and binding['RegistrySha256']==sha(registry) and
        binding['BaselineBookSha256']==sha(book_path),'V3_PREFIX_PRIVATE_BINDING')
    base=read(work/'previous-public/source-readback.json')
    demands=collections.defaultdict(set)
    for r in base['Receipts']:
        for side in ('BID','ASK'):demands[r['Symbol'],side].add(r['At'])
    used={(r['Symbol'],r['At']) for r in base['Receipts'] if r['RecoveredBothCostSettings']}
    manifest=read(work/'source/v3-manifest.json');iterations=[];stop='EXPLICIT_EVALUATION_RESOURCE_LIMIT'
    raw=work/'iterations';raw.mkdir()
    with PrefixIndex(registry,work/'continuation-prefix.sqlite',prior.check()['ExpectedRegistryRows']) as indexer:
        for index in range(p['MaximumNewAffectedEvaluations']):
            book=read(book_path);targets=held_demands(book)
            for r in targets:
                for side in ('BID','ASK'):demands[r['Symbol'],side].add(r['At'])
            matches,conflicts,count=indexer.query(demands)
            matches={k:x for k,x in matches.items() if not any((k[0],k[1])==(s,d) and
                x['Witness']['At']<=t<=x['Witness']['SearchThrough'] for s,d,t in conflicts)}
            paired={(r['Symbol'],r['At']) for r in targets if all((r['Symbol'],side,r['At']) in matches for side in ('BID','ASK'))}
            new=paired-used
            if not new:stop='NO_NEW_PAIRED_AUTHENTIC_PREFIX_SUPPORT';break
            used|=paired
            unique={json.dumps(x,sort_keys=True,default=str):x for x in matches.values()}
            selected=work/f'selected-{index}.json';write(selected,dict(Rows=list(unique.values())))
            run_manifest=work/'source'/f'continuation-{index}.json'
            write(run_manifest,dict(manifest,RecoverHeldCoveredValuations=True,RecoverClosedCoveredValuations=True,
                RecoveryAffectedBooks={p['AffectedSource']:[p['AffectedCost']]},
                RecoveryRegistry=str(selected.resolve()),RecoveryRegistrySha256=sha(selected)))
            output=raw/str(index)
            subprocess.run(['dotnet',str(Path('research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll').resolve()),
                '--v3-causal-expert',str(run_manifest),str(output)],check=True)
            summary=read(output/'summary.json')
            need(summary['ManifestSha256']==sha(run_manifest) and summary['OriginalPoliciesReplayed']==
                summary['OriginalPredictorsRefitted']==summary['OriginalLabelsRegenerated']==summary['SourceBrokerRequests']==
                summary['Orders']==0 and not summary['CloudActivated'] and len(summary['Sources'])==1 and
                summary['Sources'][0]['Source']==p['AffectedSource'],'V3_PREFIX_NATIVE_RESULT_BINDING')
            changed=output/p['AffectedSource']/'book-V3_COHERENT_EXPERT-S0.json';after=read(changed)
            held_demands(after)
            def stats(b):
                return dict(Closed=len(b['Closed']),NetEur=sum(x['NetEur'] for x in b['Closed']),
                    UnknownEquityClocks=sum(x['ConditionalEquityEur'] is None for x in b['Curve']),
                    RecoveredHeldMarks=len(b['HeldValuationRecoveries']))
            iterations.append(dict(Index=index,RegistryRowsIndexed=count,RegistryCandidateRowsCumulative=indexer.candidate_rows,NewPairedDemandClocks=len(new),
                ConflictingDemandSides=len(conflicts),SelectedRegistrySha256=sha(selected),
                BeforeBookSha256=sha(book_path),AfterBookSha256=sha(changed),Before=stats(book),After=stats(after)))
            book_path=changed
            if all(r['ConditionalEquityEur'] is not None for r in after['Curve']):stop='AFFECTED_BOOK_SAMPLED_EQUITY_COMPLETE';break
    OUT.mkdir(parents=True,exist_ok=False);SEALED.mkdir(exist_ok=False)
    packed=Path(shutil.make_archive(str(work/'iteration-books'),'zip',raw))
    cipher=seal_new(packed.read_bytes(),(work/'recipient.pem').read_bytes(),os.environ['GITHUB_RUN_ID'])
    (SEALED/'affected-books.sealed').write_bytes(cipher)
    write(OUT/'summary.json',dict(Study=p['Study'],Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA'],
        Provenance=binding,Iterations=iterations,StoppingReason=stop,NewAffectedBookEvaluations=len(iterations),
        OtherBooksReplayed=0,SourceBrokerRequests=0,OriginalPredictorsRefitted=0,Orders=0,CloudActivated=False,
        SampledEquityComplete=stop=='AFFECTED_BOOK_SAMPLED_EQUITY_COMPLETE',ContinuousDrawdownCertified=False,
        HistoricalCalendarContinuityCertified=False,CommonPortfolioAdvantageCertified=False,
        RawBooksZipSha256=sha(packed),SealedBooksSha256=hashlib.sha256(cipher).hexdigest()))
    (OUT/'registration.json').write_bytes(REG.read_bytes())
    print('V3_PREFIX_CONTINUATION',len(iterations),stop,flush=True)

def main():
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args()
    if v.stage=='check':check()
    else:globals()[v.stage](v.work)
if __name__=='__main__':main()
