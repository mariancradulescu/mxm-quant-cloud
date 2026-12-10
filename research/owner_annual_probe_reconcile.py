"""Recover excluded minute demand from authentic earlier terminal receipts.
This inventory measures request coverage, never continuous executable quotes.
"""
import argparse,collections,json,os,tempfile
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

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','inventory']);v=a.parse_args();globals()[v.stage]()
