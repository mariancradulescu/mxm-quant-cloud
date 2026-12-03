"""New authentic funded comparison of ORIGINAL forecasts, not the #720 diagnostic.
Read the already authorised sealed market estate. No new broker collection.
The original BOTH control and all independent EUR300 books remain distinct.
"""
import argparse, os, subprocess, hashlib, shutil
from pathlib import Path
from decimal import Decimal as D
from .decode import need
from .merge_eur_scenarios import read, exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha, seal_files
from .custody_new import derive_recipient
from . import owner_soft_regime as source
from .owner_pav1_market_time import REPLAY
from .owner_capital_productivity import summarize

STUDY='MONETARY_ORIGINAL_STAGE_FEEDBACK_1'
OUT=Path('original-stage-public')
IDS=('CONTROL','MEMORY','ADMISSION_GN','FILL_GN','BOTH_GN','GROSS_ONLY','NET_ONLY','BOTH_GNP','CONTEXT_GN','TEMPORAL_GN')
NEW_KEYS={'CaptureOriginalDecisionMemory','CompactOriginalDecisionMemory','OriginalDecisionEpochId','OriginalDecisionFeedback','CaptureRegimeTransitionContext'}

def variants(origin_run=None):
    rows=[]
    for name in IDS:
        profile=dict(source.control_profile())
        if name!='CONTROL':
            profile.update(CaptureOriginalDecisionMemory=True,CompactOriginalDecisionMemory=True,
                OriginalDecisionEpochId=STUDY+'/'+(origin_run or os.environ.get('GITHUB_RUN_ID','TECHNICAL_CHECK'))+'/'+name)
        if name not in ('CONTROL','MEMORY'):
            options=dict(LookbackDays=30,MinimumDays=5,PriorDays=5,AdjustGross=True,AdjustNet=True,
                AdjustProbability=False,Context='LOCAL',ErrorBasis='RAW_BASELINE_V2',Stages='BOTH')
            if name=='ADMISSION_GN':options['Stages']='ADMISSION'
            if name=='FILL_GN':options['Stages']='FILL'
            if name=='GROSS_ONLY':options['AdjustNet']=False
            if name=='NET_ONLY':options['AdjustGross']=False
            if name=='BOTH_GNP':options['AdjustProbability']=True
            if name=='CONTEXT_GN':
                options['Context']='REGIME';profile['CaptureRegimeTransitionContext']=True
            if name=='TEMPORAL_GN':options['LookbackDays']=14
            profile['OriginalDecisionFeedback']=options
        rows.append(dict(Id=name,UniverseCount=7,Profile=profile))
    return rows

def check():
    source.check()
    native=Path('src/Mxm.Replay/IntegratedEconomicReplay.CompetitiveFamilies.cs').read_text()
    need('p.Study=="'+STUDY+'"' in native and 'VerifyOriginalStagePlan' in native,'ORIGINAL_STAGE_NATIVE_ENTRY')
    control=source.control_profile();rows=variants()
    need(tuple(v['Id'] for v in rows)==IDS and all({k:x for k,x in v['Profile'].items() if k not in NEW_KEYS}==control for v in rows),
        'ORIGINAL_STAGE_ONLY_REGISTERED_AXES')
    need(all(control[k] for k in ('KeepAdmissionRiskAtFill','ResizeWithinAdmissionRiskAtFill','ReserveMarginForStopRisk',
        'ReservePreventiveDrawdownHeadroom','PersistWitnessedPortfolioCloseUntilExecutable','UseWitnessedPortfolioDrawdownGuard')),
        'ORIGINAL_STAGE_PROTECTIONS')

def prepare(work,origin_run=None,origin_revision=None):
    check()
    # This original preparation only restores/validates existing encrypted source
    # and settled funding evidence. It does NOT run the prior economic policies.
    source.prepare(work)
    plan=read(work/'grid-plan.json');data=read(work/'grid-source.json')
    inherited=read(source.OUT/'source-receipt.json')
    plan.update(Study=STUDY,Variants=variants(origin_run))
    proof=dict(inherited['Proof'],Study=STUDY,OriginalForecastsFromThisNewExecution=True,
        ReconstructedExperimentalBaseline=False,FeedbackBasis='RAW_BASELINE_V2',LegacyV1Preserved=True,
        TrialIds=list(IDS),TrialCount=10,EachBookInitialCapitalEur=300,CapitalNeverSummedAcrossBooks=True,
        GrossNetProbabilityAxesSeparate=True,FeedbackStagesSeparate=True,ControlMemoryFinancialParityRequired=True,
        MemoryLookbacksDays=[30,14],MinimumSupportDays=5,RegularisationDays=5,
        SourceBrokerRequests=0,OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False,IndependentConfirmation=False)
    digest=lambda x:hashlib.sha256(exact_json(x).encode()).hexdigest()
    registration=digest(plan);evidence=digest(proof)
    data.update(ProtocolSha256=registration,EvidenceManifestSha256=evidence,EngineRevision=origin_revision or os.environ['GITHUB_SHA'])
    plan.update(SourceProtocolSha256=registration,EvidenceManifestSha256=evidence)
    write(work/'grid-source.json',data);write(work/'grid-plan.json',plan)
    OUT.mkdir();write(OUT/'registered-plan.json',plan)
    write(OUT/'source-receipt.json',dict(Study=STUDY,SourceSha256=sha(work/'grid-source.json'),
        ProtocolSha256=sha(work/'grid-plan.json'),Proof=proof))
    print('ORIGINAL_STAGE_AUTHENTIC_ESTATE_RESTORED',flush=True)

def evaluate(work,cost):
    receipt=read(OUT/'source-receipt.json');plan=read(work/'grid-plan.json')
    need(sha(work/'grid-source.json')==receipt['SourceSha256'] and sha(work/'grid-plan.json')==receipt['ProtocolSha256'],
        'ORIGINAL_STAGE_SOURCE_BINDING')
    dest=work/'native-result';dest.mkdir()
    resource_log=os.environ.get('MXM_ORIGINAL_RESOURCE_LOG')
    prefix=['/usr/bin/time','-v','-o',resource_log] if resource_log else []
    subprocess.run([*prefix,'dotnet',REPLAY,'--owner-earlier-lifecycle-estimation',str(work/'grid-plan.json'),
        str(work/'grid-source.json'),str(dest),str(work/'verified-protection'),str(D(cost)/2)],check=True)
    d=read(dest/'result.json')
    need(d['Study']==STUDY and d['Stress']==D(cost)/2 and d['SourceSha256']==receipt['SourceSha256'] and
        d['ProtocolSha256']==receipt['ProtocolSha256'] and d['SharedCapitalEur']==300 and
        d['SharedPortfolioEvaluations']==11 and d['Orders']==0 and not d['CloudActivated'] and
        not d['IndependentConfirmationCertified'] and not d['EconomicPromotionCertified'],'ORIGINAL_STAGE_RESULT')
    need([b['Id'] for b in d['CommonBooks']]==list(IDS)+['CASH_MARKET_TIME'],'ORIGINAL_STAGE_BOOK_ROSTER')
    parity=read(dest/'control-memory-parity.json')
    need(all(parity[k] for k in ('LedgerSummaryExact','EquityCurveExact','FinancedEpisodeMoneyExact')),
        'ORIGINAL_STAGE_AUTHENTIC_MEMORY_PARITY')
    for f in dest.iterdir():
        if f.is_file():shutil.copyfile(f,OUT/f.name)
    books={b['Id']:dict(Full=summarize(b,plan['SelectionFrom'],plan['End']),
        Later=summarize(b,plan['EvaluationFrom'],plan['End']),Weeks=b['Result']['Weeks'],
        ByMarketFamily=b['Result']['ByMarketFamily'],Decisions=b['Result']['NativeDecisions'],
        SampledDrawdown=b['Result']['SampledDrawdown'],UnknownEquityClocks=b['Result']['UnknownEquityClocks'],
        Hard21=b['Result']['Hard21AllFullRegisteredWeeks']) for b in d['CommonBooks']}
    control=books['CONTROL']
    contrasts={name:{k:(b['Full'][k]-control['Full'][k] if b['Full'][k] is not None and control['Full'][k] is not None else None)
        for k in ('GrossClosedEur','NetClosedEur','NetPerCalendarWeekEur','NetPerAdmissionRiskEur')} for name,b in books.items()}
    write(OUT/'comparison.json',dict(Study=STUDY,Cost=cost,Books=books,Contrasts=contrasts,
        EachBookInitialCapitalEur=300,AggregateAlternativeCapital=False,SourceBrokerRequests=0,Orders=0,
        CloudActivated=False,IndependentConfirmation=False))
    write(OUT/'scenario-receipt.json',dict(Study=STUDY,Cost=cost,SourceSha256=receipt['SourceSha256'],
        ProtocolSha256=receipt['ProtocolSha256'],ResultSha256=sha(OUT/'result.json'),
        OriginalDecisionsSha256=sha(OUT/'original-decisions.jsonl.gz'),
        OriginalMemorySummarySha256=sha(OUT/'original-memory-summary.json'),
        NativeFundedEvaluations=10,CashControls=1,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        IndependentConfirmation=False))
    print('ORIGINAL_STAGE_FUNDED_EVALUATION_COMPLETE',cost,flush=True)

def conserve(work):
    dest=work/'native-result'
    if not dest.exists():return
    files=sorted(dest.glob('checkpoints/**/*.json'))
    if not files:return
    receipt=read(OUT/'source-receipt.json')
    public,_=derive_recipient(os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode())
    seal_files([(f,f.relative_to(dest)) for f in files], 'original-stage-sealed',public,
        os.environ['GITHUB_RUN_ID'],STUDY,receipt['SourceSha256'],protocol_sha=receipt['ProtocolSha256'])

def combine(root,out):
    out.mkdir()
    rows=[]
    for cost in range(3):
        folder=root/('S'+str(cost));r=read(folder/'scenario-receipt.json')
        need(r['Cost']==cost and r['ResultSha256']==sha(folder/'result.json') and
            r['OriginalDecisionsSha256']==sha(folder/'original-decisions.jsonl.gz'),'ORIGINAL_STAGE_COMBINE_PROVENANCE')
        rows.append(dict(Cost=cost,Receipt=r,Comparison=read(folder/'comparison.json'),
            Predictive=read(folder/'original-memory-summary.json')))
    write(out/'comparison.json',dict(Study=STUDY,Scenarios=rows,AlternativeBooksNotSummed=True,
        Orders=0,CloudActivated=False,IndependentConfirmation=False))

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('stage',choices=['check','prepare','evaluate','conserve','combine'])
    p.add_argument('--work',type=Path);p.add_argument('--cost',type=int,choices=[0,1,2]);p.add_argument('--output',type=Path)
    a=p.parse_args();check()
    if a.stage=='prepare':prepare(a.work)
    if a.stage=='evaluate':evaluate(a.work,a.cost)
    if a.stage=='conserve':conserve(a.work)
    if a.stage=='combine':combine(a.work,a.output)
