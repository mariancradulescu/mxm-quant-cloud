"""One new common-book risk policy from conserved forecasts and native finance.
No original forecast/model refit, broker request, original-policy rerun or Cloud.
"""
import argparse,hashlib,io,json,os,shutil,subprocess,tempfile,time,zipfile
from pathlib import Path
from decimal import Decimal,localcontext
from . import owner_v3_causal_stop_reserve as source
from . import owner_v3_stop_reserve_exact_readback as reference
from . import owner_terminal_ciphertext_custody as remote
from .bounded_evidence_custody import validate_zip
from .bounded_exact_json import write
from .custody import seal_new
from .verified_research_cache import sha
from .merge_eur_scenarios import read
from .decode import need

REG=Path('ops/v3-mature-stop-policy-20261210.json')
STUDY='OWNER_V3_MATURE_STOP_SUPPORT_COMMON_BOOK_1'
MODE='V3_JOINT_MATURE_STOP_RESERVE'
PUBLIC=Path('v3-mature-stop-policy-public');SEALED=Path('v3-mature-stop-policy-sealed')
SOURCES=('CURRENT_EXPOSED','EARLIER_13W_EXPOSED')
HOST=Path('research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll')

def check():
    p=read(REG);source.check();reference.check()
    need(p['Study']==STUDY and p['ReferenceRun']==reference.PINS['Run'] and
        p['ReferenceRawSha256']==reference.PINS['RawSha'] and p['MinimumTriggers']==24 and p['MinimumDays']==5 and
        p['OperationalPreferredSuffix']==168 and p['ExtendByAvailableClocksOnly'] and p['InitialCommonCapitalEur']==300 and
        p['Costs']==[0,2] and p['Sources']==list(SOURCES) and p['CapitalResets']==p['OriginalPoliciesReplayed']==
        p['OriginalForecastsRefitted']==p['SourceBrokerRequests']==p['Orders']==0 and
        p['AllPeriodsPreviouslyExposed'] and not p['CloudActivated'] and not p['GeneralizableAdvantageCertified'],
        'MATURE_STOP_POLICY_REGISTRATION')
    return p

def authority():
    source.residual.authority()
    need(os.environ.get('GITHUB_REPOSITORY')==remote.REPO,'MATURE_STOP_EXISTING_REPOSITORY')

def prepare(work):
    check();authority();source.prepare(work);reference.prepare(work/'reference')
    need(sha(work/'reference/new/raw.zip')==reference.PINS['RawSha'],'MATURE_STOP_ORIGINAL_BOOKS_SHA')
    root=work/'original-result';root.mkdir(mode=0o700)
    with zipfile.ZipFile(work/'reference/new/raw.zip') as archive:
        infos=validate_zip(archive)
        for name in infos:
            target=root/name;target.parent.mkdir(parents=True,exist_ok=True);target.write_bytes(archive.read(name))
    prior=read(root/'summary.json');manifest=read(work/'stop-reserve-manifest.json')
    need(prior['Study']==source.PINS['Study'] and
        {x['Source']:x['SourceSha256'] for x in prior['Sources']}=={x['Label']:x['SourceSha256'] for x in manifest['Sources']},
        'MATURE_STOP_EXACT_SOURCE_ROSTER')
    write(work/'mature-stop-manifest.json',dict(Source=manifest,OriginalResultDirectory=str(root.resolve()),
        OriginalSummarySha256=sha(root/'summary.json')))
    PUBLIC.mkdir(exist_ok=True);SEALED.mkdir(exist_ok=True)
    write(PUBLIC/'provenance.json',dict(Study=STUDY,Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA'],
        RegistrationSha256=sha(REG),ReferenceRun=reference.PINS['Run'],ReferenceRawSha256=reference.PINS['RawSha'],
        SourceProvenance=read(work/'joint-provenance.json'),ManifestSha256=sha(work/'mature-stop-manifest.json'),
        Orders=0,SourceBrokerRequests=0,CloudActivated=False,OriginalPoliciesReplayed=0,OriginalForecastsRefitted=0))

def domain(work,label,cost):
    check();authority()
    need(label in SOURCES and cost in (0,2) and not any(os.environ.get(k) for k in
        (*source.residual.DENIED,'GH_TOKEN','R3_CUSTODY_PRIVATE_KEY_PEM')),'MATURE_STOP_CREDENTIAL_FREE_DOMAIN')
    path=work/(label+'-S'+str(cost));need(not path.exists(),'MATURE_STOP_DOMAIN_NOT_REPEATED')
    began=time.monotonic()
    subprocess.run(['dotnet',str(HOST.resolve()),'--mature-stop-policy',str(work/'mature-stop-manifest.json'),
        label,str(cost),str(path)],check=True)
    s=read(path/'summary.json')
    need(s['Study']==STUDY and s['Source']==label and s['Cost']==cost and s['FrozenSelectionParity'] and
        s['ManifestSha256']==sha(work/'mature-stop-manifest.json') and s['OriginalPoliciesReplayed']==s['OriginalForecastsRefitted']==
        s['OriginalLabelsRegenerated']==s['Orders']==s['SourceBrokerRequests']==0 and not s['CloudActivated'],
        'MATURE_STOP_NATIVE_DOMAIN_RESULT')
    policies=s['Books']['Policies'];need(len(policies)==1 and policies[0]['Policy']==MODE and policies[0]['Cost']==cost,
        'MATURE_STOP_ONE_CONTINUOUS_BOOK_PER_DOMAIN')
    new=policies[0];book=read(path/new['DetailsFile'])
    old=next(c for r in read(work/'reference/new/public/summary.json')['Reports'] if r['Source']==label
        for c in r['Comparisons'] if c['Cost']==cost)
    with localcontext() as context:
        context.prec=80
        metrics=dict(NET=new['ClosedNet'],BRUT=new['ClosedGross'],FullyReconciledClosedNet=new['FullyReconciledClosedNet'],
            Closures=sum(f['CompletesRoundTrip'] for f in book['Closed']),SampledDD=new['Summary']['MaximumSampledDrawdown'],
            RiskOverruns=new['RiskOverrunCount'],UnknownEquity=new['UnknownEquityClocks'],UnknownFunding=new['UnknownFundingClocks'],
            MarginHours=new['MarginEurHours'],Weeks=list(new['ObservedIsoWeeks']),FinalHeld=new['Summary']['OpenPositions'],
            FinalPending=new['Summary']['PendingIntents'],BookSha256=sha(path/new['DetailsFile']))
        comparison=dict(Original=old,New=metrics,DeltaNET=metrics['NET']-old['NET'],DeltaBRUT=metrics['BRUT']-old['BRUT'],
            DeltaClosures=metrics['Closures']-old['Closures'],DeltaRiskOverruns=metrics['RiskOverruns']-old['RiskOverruns'])
    archive=Path(shutil.make_archive(str(path),'zip',path));cipher=seal_new(archive.read_bytes(),
        (work/'recipient.pem').read_bytes(),os.environ['GITHUB_RUN_ID'])
    name=label+'-S'+str(cost)+'.sealed';(SEALED/name).write_bytes(cipher)
    write(PUBLIC/(label+'-S'+str(cost)+'.json'),dict(Study=STUDY,Source=label,Cost=cost,
        Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA'],SourceSha256=s['SourceSha256'],
        ExactReconstructedForecasts=s['ExactReconstructedForecasts'],ExactPhysicalCandidates=s['ExactPhysicalCandidates'],
        Comparison=comparison,StopSupport=s['StopSupport'],RawArchiveSha256=sha(archive),SealedName=name,
        SealedSha256=hashlib.sha256(cipher).hexdigest(),Bytes=len(cipher),ObservedDomainWallSeconds=time.monotonic()-began,
        OriginalPoliciesReplayed=0,OriginalForecastsRefitted=0,Orders=0,SourceBrokerRequests=0,CloudActivated=False,
        ContinuousDrawdownCertified=False,GeneralizableAdvantageCertified=False))
    print('MATURE_STOP_DOMAIN_CONSERVED',label,cost,hashlib.sha256(cipher).hexdigest(),flush=True)

def preserve():
    check();authority();need(not os.environ.get('R3_CUSTODY_PRIVATE_KEY_PEM'),'MATURE_STOP_CIPHERTEXT_ONLY_PUBLICATION')
    rows=[read(p) for p in sorted(PUBLIC.glob('*-S[02].json'))] if PUBLIC.exists() else []
    if not rows:return
    tag='research-custody-v3-mature-stop-policy-'+os.environ['GITHUB_RUN_ID']
    title='Encrypted mature stop policy; unpublished common-book research'
    body='MXM_V3_MATURE_STOP_POLICY_CIPHERTEXT_ONLY_1\nNew conditional books only; no keys, plaintext sources, product, orders or Cloud.'
    matches=[r for page in json.loads(remote.gh(['api','--paginate','--slurp',f'repos/{remote.REPO}/releases?per_page=100']))
        for r in page if r['tag_name']==tag]
    need(len(matches)<=1,'MATURE_STOP_UNIQUE_DRAFT')
    if matches:release=matches[0]
    else:
        with tempfile.TemporaryDirectory() as folder:
            request=Path(folder)/'request.json';write(request,dict(tag_name=tag,target_commitish=os.environ['GITHUB_SHA'],
                name=title,body=body,draft=True,prerelease=True,make_latest='false'))
            release=json.loads(remote.gh(['api','--method','POST',f'repos/{remote.REPO}/releases','--input',str(request)]))
    need(release['draft'] and release['published_at'] is None and release['name']==title and release['body']==body,
        'MATURE_STOP_UNPUBLISHED_DRAFT_ONLY')
    for row in rows:
        path=SEALED/row['SealedName'];receipt=PUBLIC/(row['Source']+'-S'+str(row['Cost'])+'.json')
        if row.get('Custody'):
            a=remote.api(f"releases/assets/{row['Custody']['AssetId']}")
            need(a['size']==row['Bytes'] and a['digest']=='sha256:'+row['SealedSha256'],'MATURE_STOP_DURABLE_PRIOR_DOMAIN');continue
        need(path.stat().st_size==row['Bytes'] and sha(path)==row['SealedSha256'],'MATURE_STOP_LOCAL_CIPHERTEXT')
        asset=remote.upload(path,release['id'],tag=tag);remote.remote_readback(asset,hashlib.sha256())
        row['Custody']=dict(ReleaseId=release['id'],Tag=tag,AssetId=asset['AssetId'],CompleteRemoteReadbackVerified=True)
        write(receipt,row)

def combine():
    check();authority();rows=[read(p) for p in sorted(PUBLIC.glob('*-S[02].json'))]
    need({(r['Source'],r['Cost']) for r in rows}=={(s,c) for s in SOURCES for c in (0,2)} and len(rows)==4 and
        all(r.get('Custody',{}).get('CompleteRemoteReadbackVerified') for r in rows),'MATURE_STOP_ALL_DOMAINS_CONSERVED')
    write(PUBLIC/'summary.json',dict(Study=STUDY,Reports=rows,IndividualDomainCapitalEur=300,
        CapitalOrProfitSummedAcrossAlternatives=False,OriginalPoliciesReplayed=0,OriginalForecastsRefitted=0,
        Orders=0,SourceBrokerRequests=0,CloudActivated=False,ContinuousDrawdownCertified=False,
        GeneralizableAdvantageCertified=False,IndependentConfirmation=False,Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA']))

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','domain','preserve','combine'])
    a.add_argument('--work',type=Path);a.add_argument('--source',choices=SOURCES);a.add_argument('--cost',type=int,choices=(0,2));v=a.parse_args()
    if v.stage=='check':check()
    elif v.stage in ('preserve','combine'):globals()[v.stage]()
    elif v.stage=='domain':domain(v.work,v.source,v.cost)
    else:prepare(v.work)
