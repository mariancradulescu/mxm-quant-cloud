"""Recover excluded minute demand from authentic earlier terminal receipts.
This inventory measures request coverage, never continuous executable quotes.
"""
import argparse,collections,hashlib,json,os,shutil,tempfile,zipfile
from pathlib import Path
from . import owner_annual_view_tick_resume as resume
from . import owner_annual_context_m15_tick_extension as original
from . import owner_annual_view_tick_week as week
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
REG=Path('ops/annual-probe-reconciliation-20261210.json')
OUT=Path('annual-probe-reconciliation-public')
SEALED=Path('annual-probe-reconciliation-sealed')

def check():
    p=read(REG)
    need(p['Study']=='OWNER_ANNUAL_PROBE_RECONCILIATION_1' and p['CampaignRun']==48492022124 and
        len(p['CampaignSummaries'])==12 and p['ExpectedResidualCombinationsBefore']==348 and
        p['ExpectedResidualMillisPerInterval']==60001 and p['Orders']==p['SourceBrokerRequests']==0 and
        not p['CloudActivated'] and not p['GlobalDistinctTickEventsCertified'] and not p['AnnualEconomicQualification'],
        'ANNUAL_PROBE_RECONCILIATION_SCOPE')
    return p

def initial(summary,registration):
    day=week.ms(registration['TickDay']);coverage=collections.defaultdict(list)
    need(summary['RunId']=='48232076758' and summary['FullyVerifiedTwoSidedDays']==13 and
        {x['Symbol'] for x in summary['Symbols']}==set(registration['Symbols']),'ANNUAL_PROBE_INITIAL_BINDING')
    for row in summary['Symbols']:
        need(set(row['TickSides'])=={'BID','ASK'},'ANNUAL_PROBE_INITIAL_SIDES')
        for side,info in row['TickSides'].items():
            need(info['From']==day and info['Until']==day+week.DAY and info['AllTerminalResponsesVerified'],
                'ANNUAL_PROBE_INITIAL_TERMINAL')
            coverage[(day,row['Symbol'],side)].append([day,day+week.DAY-1])
    return coverage

def probes(spec,summary,lo,hi,symbols):
    need(summary['Study']==spec['Study'] and summary['RunId']==str(spec['Run']) and
        summary['RegistrationSha256']==sha(Path(spec['Registration'])) and summary['Orders']==0 and
        not summary['CloudActivated'] and summary['OutcomesScored']==0,'ANNUAL_PROBE_ORIGINAL_RECEIPT')
    need(summary.get('VerifiedPackets',summary.get('VerifiedPacketCount',0))>0,'ANNUAL_PROBE_VERIFIED_PACKETS')
    accepted=collections.defaultdict(list);evidence=[]
    for row in summary['Rows']:
        a=row['TickFrom'] if spec['Name']=='context' else row['From']
        b=row['TickUntil'] if spec['Name']=='context' else row['TickThrough']
        if not (lo<=a<=b<hi and row['Symbol'] in symbols):continue
        need(b-a+1==60001,'ANNUAL_PROBE_INCLUSIVE_MINUTE_SCOPE')
        for side,label in [('BID','Bid'),('ASK','Ask')]:
            status=row[label+'Status'];complete=status in ('COMPLETE_RESPONSE','PROVIDER_NO_QUOTES')
            if complete:
                need(status!='COMPLETE_RESPONSE' or isinstance(row[label+'Records'],int) and row[label+'Records']>=0,
                    'ANNUAL_PROBE_TERMINAL_RECORD_COUNT')
                accepted[(a//week.DAY*week.DAY,row['Symbol'],side)].append([a,b])
            evidence.append(dict(Symbol=row['Symbol'],Side=side,From=a,Through=b,Status=status,
                TerminalRequestCoverageSupported=complete,PublicArtifact=spec['Public'][0],ProtectedArtifact=spec['Protected'][0],
                Run=spec['Run'],RawPacketCanonicalIntegrationStillRequired=True))
    return accepted,evidence

def gaps(registration,coverage):
    return resume.remaining([dict(Day=day,Symbol=symbol,Side=side,Windows=[[day,day+week.DAY-1]])
        for day in range(registration['FromMs'],registration['UntilMs'],week.DAY)
        for symbol in registration['Symbols'] for side in ('BID','ASK')],coverage)

def inventory():
    p=check();o=original.check();prior=read(Path(p['PriorRegistration']));covered=collections.defaultdict(list);receipts=[]
    need(not any(os.environ.get(k) for k in ('R3_CUSTODY_PRIVATE_KEY_PEM','R3_CTRADER_ACCESS_TOKEN',
        'R3_CTRADER_REFRESH_TOKEN','R3_CTRADER_CLI_PASSWORD')),'ANNUAL_PROBE_PUBLIC_RECEIPTS_ONLY')
    def add(rows):
        for key,windows in rows.items():covered[key].extend(windows)
    with tempfile.TemporaryDirectory() as folder:
        root=Path(folder)
        verified_download(prior['InitialFullDayPublicArtifact'],prior['InitialFullDayRun'],prior['InitialFullDayPublicSha256'],root/'initial')
        add(initial(read(root/'initial/summary.json'),o))
        for i,spec in enumerate(prior['Prior']+p['CampaignSummaries']):
            dest=root/f'summary-{i}';verified_download(spec['Artifact'],spec['Run'],spec['Sha256'],dest)
            summary=read(dest/'summary.json');add(resume.inspect_summary(spec,summary,o))
            receipts.append(dict(spec,SummarySha256=sha(dest/'summary.json')))
        before=gaps(o,covered)
        need(len(before)==p['ExpectedResidualCombinationsBefore'] and all(len(x['Windows'])==1 and
            x['Windows'][0][1]-x['Windows'][0][0]+1==p['ExpectedResidualMillisPerInterval'] for x in before),
            'ANNUAL_PROBE_ORIGINAL_RESIDUAL_RECONCILIATION')
        evidence=[]
        for spec in p['ProbeSources']:
            dest=root/spec['Name'];verified_download(*spec['Public'],dest)
            additional,witness=probes(spec,read(dest/'summary.json'),o['FromMs'],o['UntilMs'],o['Symbols'])
            add(additional);evidence.extend(witness)
        after=gaps(o,covered)
    OUT.mkdir(exist_ok=False)
    def milliseconds(rows):return sum(b-a+1 for r in rows for a,b in r['Windows'])
    write(OUT/'original-residuals.json',before);write(OUT/'remaining-after-original-probes.json',after)
    write(OUT/'original-probe-witnesses.json',evidence)
    write(OUT/'summary.json',dict(Study=p['Study'],Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA'],
        RegistrationSha256=sha(REG),OriginalTerminalReceipts=receipts,InstrumentSideDays=365*13*2,
        ResidualCombinationsBefore=len(before),ResidualMillisBefore=milliseconds(before),
        ResidualCombinationsAfterOriginalProbes=len(after),ResidualMillisAfterOriginalProbes=milliseconds(after),
        EligibleOriginalProbeSides=sum(x['TerminalRequestCoverageSupported'] for x in evidence),
        ExistingProtectedRawSources=p['ProbeSources'],ExistingPacketCanonicalIntegrationComplete=False,
        RequestCoverageIsNotTradableQuoteContinuity=True,GlobalDistinctTickEventsCertified=False,
        AnnualEconomicQualification=False,SourceBrokerRequests=0,Orders=0,CloudActivated=False))

def protected_scope():
    need(os.environ.get('GITHUB_REPOSITORY')=='mariancradulescu/mxm-quant-cloud' and
        os.environ.get('GITHUB_REF')=='refs/heads/main' and os.environ.get('GITHUB_ACTOR_ID')=='322088485' and
        os.environ.get('GITHUB_EVENT_NAME')=='workflow_dispatch' and os.environ.get('GITHUB_RUN_ATTEMPT')=='1',
        'ANNUAL_PROBE_OWNER_MAIN_EXPLICIT_RESTORE')
    need(not any(os.environ.get(k) for k in ('R3_CTRADER_ACCESS_TOKEN','R3_CTRADER_REFRESH_TOKEN',
        'R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN','R3_CTRADER_CLI_PASSWORD','R3_CTRADER_OAUTH_PAIR_V1')),
        'ANNUAL_PROBE_NO_BROKER_CONTEXT')

def raw_integration(work):
    # Reuse the qualified canonical partition and checkpoint implementations.
    # This is an accession supplement, not a purported union of the whole year.
    from . import owner_canonical_source_ingest as canonical
    from . import owner_canonical_partition_checkpoint as checkpoint
    from . import owner_confirmation_context as context
    from . import owner_confirmation_readiness as readiness
    from . import owner_terminal_ciphertext_custody as remote
    p=check();protected_scope();o=original.check();run=os.environ['GITHUB_RUN_ID']
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    work.mkdir(parents=True,mode=0o700,exist_ok=False);OUT.mkdir(exist_ok=False)
    sources=[];all_evidence=[]
    class AnnualStore(canonical.Store):
        def add(self,domain,source,lane,lo,hi,available,complete,rows,width):
            if not (o['FromMs']<=lo<=hi<o['UntilMs']):return
            need(width==2 and domain['Semantic'] in ('TICK_BID','TICK_ASK'), 'ANNUAL_PROBE_TICK_ACCESSION_ONLY')
            super().add(domain,source,lane,lo,hi,available,complete,rows,width)
    store=AnnualStore(work/'partitions',compact=True)
    for spec in p['ProbeSources']:
        pubroot=work/(spec['Name']+'-public');root=work/(spec['Name']+'-original')
        verified_download(*spec['Public'],pubroot);verified_download(*spec['Protected'],root)
        pub=read(pubroot/'summary.json');rec=read(root/'receipt.json');rid=str(spec['Run'])
        payload=week.custody.unpack(root,rec['Sealed'],key,rid)
        module=context if spec['Name']=='context' else readiness
        registration=module.check() if spec['Name']=='context' else module.registered()
        need(payload['Study']==spec['Study'] and payload['RunId']==rec['RunId']==pub['RunId']==rid and
            payload['RegistrationSha256']==rec['RegistrationSha256']==pub['RegistrationSha256']==sha(module.REG) and
            payload['Orders']==rec['Orders']==payload['OutcomesScored']==0 and
            not payload['CloudActivated'] and not rec['CloudActivated'] and
            pub['SourceCipherSha256']==rec['Sealed']['cipherSha256'] and pub['SourcePlainSha256']==rec['Sealed']['plainSha256'],
            'ANNUAL_PROBE_ORIGINAL_RAW_BINDING')
        if spec['Name']=='context':
            need(payload['CaptureComplete'] and rec['CaptureComplete'] and payload['LocalFailureClass'] is None and
                payload['ExposureSnapshotSha256']==rec['ExposureSnapshotSha256']==pub['ExposureSnapshotSha256']==sha(context.SNAPSHOT),
                'ANNUAL_PROBE_CONTEXT_CAPTURE_BINDING')
        packets=payload['Packets'];need(bool(packets),'ANNUAL_PROBE_ORIGINAL_PACKETS')
        account=week.src.decode(packets[0]['reqType'],packets[0]['req']).ctidTraderAccountId
        journal=canonical.Journal(packets,store,spec['Protected'],'original-probe-packets')
        rows=module.collect(journal,account,registration)
        need(rows==payload['Rows']==pub['Rows'] and journal.index==rec['Requests']==len(packets)==
            pub.get('VerifiedPackets',pub.get('VerifiedPacketCount')), 'ANNUAL_PROBE_EXACT_RAW_PUBLIC_PARITY')
        accepted,witness=probes(spec,pub,o['FromMs'],o['UntilMs'],o['Symbols']);all_evidence+=witness
        sources.append(dict(Name=spec['Name'],Protected=spec['Protected'],Public=spec['Public'],
            OriginalPacketsVerified=journal.index,AnnualTerminalSides=sum(map(len,accepted.values()))))
        shutil.rmtree(root);shutil.rmtree(pubroot)
    summary=store.finish()
    accessions=sum(v['Accessions'] for v in summary['BySemantic'].values())
    need(accessions==sum(x['TerminalRequestCoverageSupported'] for x in all_evidence)==348,
        'ANNUAL_PROBE_EXACT_348_ORIGINAL_ACCESSIONS')
    ids=[s['Protected'][0] for s in p['ProbeSources']]
    receipt=checkpoint.seal_store(store.root,summary,SEALED,key,run,'ANNUAL_PROBES',ids,None)
    restored=checkpoint.restore_store(SEALED,work/'restored',key,run,'ANNUAL_PROBES',ids)
    need(restored['AggregateManifestSHA256']==summary['ManifestSHA256'], 'ANNUAL_PROBE_EXACT_CHECKPOINT_RESTORE')
    write(OUT/'raw-integration.json',dict(Study=p['Study'],Run=run,Revision=os.environ['GITHUB_SHA'],Sources=sources,
        Canonical=summary,CheckpointReceipt=receipt,AllOriginalPacketsReplayedExactly=True,
        AnnualOriginalTerminalAccessions=accessions,ExistingPacketCanonicalIntegrationComplete=True,
        SupplementOnlyWholeYearUnionStillRequired=True,GlobalDistinctTickEventsCertified=False,
        AnnualEconomicQualification=False,SourceBrokerRequests=0,Orders=0,CloudActivated=False))
    # Plaintext never enters the public artifact or a release asset.
    shutil.rmtree(work)

def preserve(work):
    from . import owner_terminal_ciphertext_custody as remote
    p=check();protected_scope()
    need(not os.environ.get('R3_CUSTODY_PRIVATE_KEY_PEM'),'ANNUAL_PROBE_CIPHERTEXT_PUBLICATION_NO_KEY')
    run=os.environ['GITHUB_RUN_ID'];tag='research-custody-annual-probes-'+run
    work.mkdir(mode=0o700,parents=True,exist_ok=False)
    request=work/'draft-request.json';write(request,dict(tag_name=tag,target_commitish='main',
        name='Encrypted annual original probe accession custody',
        body='Exact original encrypted source ZIPs and sealed canonical accession supplement. Unpublished research only.',
        draft=True,prerelease=True,make_latest='false'))
    release=json.loads(remote.gh(['api','--method','POST',f'repos/{remote.REPO}/releases','--input',str(request)]))
    need(release['draft'] and release['published_at'] is None and release['tag_name']==tag,'ANNUAL_PROBE_UNPUBLISHED_CUSTODY')
    assets=[]
    for spec in p['ProbeSources']:
        path=work/(spec['Name']+'-original-'+str(spec['Protected'][0])+'.zip')
        meta=remote.api(f"actions/artifacts/{spec['Protected'][0]}")
        need(meta['workflow_run']['id']==spec['Run'] and meta['digest']=='sha256:'+spec['Protected'][2] and not meta['expired'],
            'ANNUAL_PROBE_ORIGINAL_CIPHERTEXT_META')
        with path.open('wb') as stream:remote.gh(['api',f"repos/{remote.REPO}/actions/artifacts/{spec['Protected'][0]}/zip"],stream)
        need(sha(path)==spec['Protected'][2] and path.stat().st_size==meta['size_in_bytes'],'ANNUAL_PROBE_ORIGINAL_ZIP_EXACT')
        with zipfile.ZipFile(path) as z:
            need(z.testzip() is None and set(z.namelist()) in ({'receipt.json','packets.sealed'},{'receipt.json','context-packets.sealed'}),
                'ANNUAL_PROBE_ORIGINAL_SEALED_ONLY')
        asset=remote.upload(path,release['id'],tag=tag);remote.remote_readback(asset,hashlib.sha256());assets.append(dict(Original=spec['Protected'],Asset=asset))
    archive=work/'annual-probe-canonical-sealed.zip'
    with zipfile.ZipFile(archive,'x',compression=zipfile.ZIP_STORED) as z:
        for path in sorted(SEALED.iterdir()):z.write(path,path.name)
    asset=remote.upload(archive,release['id'],tag=tag);remote.remote_readback(asset,hashlib.sha256())
    write(OUT/'durable-custody.json',dict(Run=run,Revision=os.environ['GITHUB_SHA'],ReleaseId=release['id'],Tag=tag,
        Sources=assets,CanonicalCheckpoint=asset,OriginalContextRun=run,CompleteRemoteCiphertextReadback=True,
        SourceDecryptedInPublicationStep=False,Published=False,Orders=0,SourceBrokerRequests=0,CloudActivated=False))
    asset=remote.upload(OUT/'durable-custody.json',release['id'],tag=tag);remote.remote_readback(asset,hashlib.sha256())
    shutil.rmtree(work)

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','inventory','raw_integration','preserve']);a.add_argument('--work',type=Path)
    v=a.parse_args()
    if v.stage in ('raw_integration','preserve'):globals()[v.stage](v.work)
    else:globals()[v.stage]()
