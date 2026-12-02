"""Funded native C# grid: explicit support history x predictive persistence state; fixed target 2.5.
Reuse the authenticated earlier seven-market source and its previously verified
40-window settlement registry. Fixed grid, weekly causal fits, no later-period
selection. All portfolios independently start at EUR300; no additive capital.
"""
import argparse, os, subprocess, hashlib
from pathlib import Path
from decimal import Decimal as D
from .decode import need
from .merge_eur_scenarios import read, exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha, seal_files
from .custody_new import derive_recipient
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_pav1_market_time import restore_checkpoint, REPLAY
from . import owner_earlier_lifecycle_estimation as earlier
from . import owner_native_funding_recovery_2 as recovery
from . import owner_lifecycle_estimation as estimator

STUDY='MONETARY_EARLIER_TRANSITION_SUPPORT_1'
SOURCE='a3bc3a335d35484a2ee77d0d11e703a181cf2576c5e3c30f46426a0aec9e3119'
FUNDING=(15172246535,45938256450,'61ef7a266613eeadf4b0c39688c77d14fba094004f819aa9db01e5d38f43ad6b')
REGISTRY='70b9584c73efa7ddad357a42346287356074c6c341c02e9642a8ae79575a007f'
OUT=Path('earlier-transition-support-public')
AXES=(24,72)
FIXED_TARGET=D('2.5')
SHORT_RUN=46852940756
SHORT_PINS=((15590910949,'517ffe7d4b88fb0da372a6e4ec3600c8f1eb91d67a6f57184b0a4317f3bff51a'),
            (15588854586,'22fd5b50b4c63ace03db76528d0f0612ddbd8fe43712ee8146786208d70cf7f7'),
            (15588314974,'459be6961d1de47014731b97bf295d3efdc5b243643d433eddb4c92997383787'))
FORECASTS=('NORMALIZED_DIRECT','NORMALIZED_PERSISTENCE')
CONTROL_RUN=46817558796
CONTROL_PINS=((15575595024,'194046eaf460f7f9c4a3c94e23eec252d14b20100ac42071225e2d4cb7f7d747'),
              (15574363892,'66400dd8f10729a022d030d02a5672d4cc63b403e538dbe1ce67a22e7e3e9001'),
              (15574029990,'31edc2ccd7f7e6de1621bf9b9432cf8a459f9017bff09f2e21d52b91d0337610'))
from .owner_capital_productivity import summarize
STRESSES=(D('0'),D('.5'),D('1'))

def variants():
    base=next(v['Profile'] for v in earlier.variants() if v['Id']=='TARGET25_DIRECT_PAV1')
    base=dict(base,ReserveMarginForStopRisk=True,UseWitnessedPortfolioDrawdownGuard=True,
        PersistWitnessedPortfolioCloseUntilExecutable=True,ReservePreventiveDrawdownHeadroom=True,
        ModelFundingAtPriorClosedSessionQuote=True)
    return [dict(Id='SUPPORT_H1_'+str(n)+'_'+m,UniverseCount=7,
        Profile=dict(base,DistributionTargetRanges=FIXED_TARGET,Pav1CompetitiveForecast=m,CompetitiveTransitionHistoryBars=n))
        for n in AXES for m in FORECASTS]

def check():
    replay=Path('src/Mxm.Replay/IntegratedEconomicReplay.CompetitiveFamilies.cs').read_text()
    need('p.Study=="'+STUDY+'"' in replay and 'EARLIER_TRANSITION_SUPPORT_AXES' in replay,'PERSISTENCE_NATIVE_BINDING')
    rows=variants()
    need(len(rows)==4 and len({v['Id'] for v in rows})==4 and
        {(v['Profile']['CompetitiveTransitionHistoryBars'],v['Profile']['Pav1CompetitiveForecast']) for v in rows}=={(n,m) for n in AXES for m in FORECASTS},
        'FUNDED_GRID_EXACT_CARTESIAN')
    need(len({exact_json({k:x for k,x in v['Profile'].items() if k not in ('CompetitiveTransitionHistoryBars','Pav1CompetitiveForecast')}) for v in rows})==1,
        'FUNDED_GRID_ONLY_TWO_AXES')
    need(all(v['Profile']['ReserveMarginForStopRisk'] and v['Profile']['UseWitnessedPortfolioDrawdownGuard'] and
        v['Profile']['ReservePreventiveDrawdownHeadroom'] and v['Profile']['PersistWitnessedPortfolioCloseUntilExecutable'] for v in rows),
        'FUNDED_GRID_PROTECTIONS')

def prepare(work):
    check();work.parent.mkdir(parents=True,exist_ok=True)
    base=work.parent/'frozen-earlier-original';reg=work.parent/'frozen-funding-recovery';cipher=work.parent/'earlier-grid-cipher'
    verified_download(*recovery.pre.EARLIER,base)
    original=read(base/'summary.json')
    need(original['SourceSha256']==SOURCE and original['SharedPortfolioEvaluations']==30 and original['Orders']==0 and not original['CloudActivated'],'GRID_ORIGINAL_SCOPE')
    verified_download(*FUNDING,reg)
    settlement=read(reg/'native-0.json');witness=reg/'verified-prefix-registry.json'
    need(sha(witness)==REGISTRY and settlement['SourceSha256']==SOURCE and
        settlement['OriginalWindows']==settlement['ReconciledWindows']==40 and len(settlement['Books'])==25 and
        settlement['Orders']==0 and not settlement['HistoricalTariffCertified'],'GRID_PREVIOUS_SETTLEMENT')
    verified_download(*recovery.pre.CACHE,cipher)
    restore_checkpoint(cipher,work,os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode(),
        str(recovery.pre.CACHE[1]),SOURCE,source_only=True)
    need(sha(work/'source.json')==SOURCE and sha(work/'pav-market-protocol.json')==original['ProtocolSha256'],
        'GRID_PARENT_SOURCE_AND_PROTOCOL')
    source=read(work/'source.json');plan=read(work/'pav-market-protocol.json')
    overlay=recovery.apply_recovered_registry(source,read(witness),SOURCE)
    need(overlay['Filled']>0,'GRID_RECOVERY_NOT_APPLIED')
    plan.update(Study=STUDY,Variants=variants())
    proof=dict(OriginalSourceSha256=SOURCE,OriginalProtocolSha256=original['ProtocolSha256'],
        RecoveryRun=FUNDING[1],RecoveryArtifact=FUNDING[0],RecoveryArchiveSha256=FUNDING[2],
        RegistrySha256=REGISTRY,Overlay=overlay,OriginalWindowsConditionallyReconciled=40,
        HistoryAxes=list(AXES),FixedTarget=FIXED_TARGET,ForecastAxes=list(FORECASTS),FixedManagement='TRANSITION_VALUE',SelectionMultiplicity=12,
        SelectionPenalty=D('2.78'),FundingForecastHorizonMs=3600000,Orders=0,SourceBrokerRequests=0,
        OriginalPoliciesReplayed=0,CloudActivated=False,IndependentConfirmation=False)
    digest=lambda x:hashlib.sha256(exact_json(x).encode()).hexdigest()
    registration=digest(plan);evidence=digest(proof)
    source.update(ProtocolSha256=registration,EvidenceManifestSha256=evidence,EngineRevision=os.environ['GITHUB_SHA'])
    plan.update(SourceProtocolSha256=registration,EvidenceManifestSha256=evidence)
    write(work/'grid-source.json',source);write(work/'grid-plan.json',plan)
    OUT.mkdir();write(OUT/'registered-plan.json',plan)
    write(OUT/'source-receipt.json',dict(Study=STUDY,SourceSha256=sha(work/'grid-source.json'),
        ProtocolSha256=sha(work/'grid-plan.json'),Proof=proof))
    write(OUT/'original-conditional-settlement.json',settlement)
    print('GRID_RECOVERY_OVERLAY',exact_json(overlay),flush=True)

def evaluate(work,cost):
    receipt=read(OUT/'source-receipt.json')
    need(sha(work/'grid-source.json')==receipt['SourceSha256'] and sha(work/'grid-plan.json')==receipt['ProtocolSha256'],'GRID_SOURCE_BINDING')
    aid,digest=CONTROL_PINS[cost];control=work.parent/'frozen-grid-control'
    verified_download(aid,CONTROL_RUN,digest,control)
    original=read(control/'result.json');old_receipt=read(control/'source-receipt.json')
    old_plan=read(control/'registered-plan.json');plan=read(work/'grid-plan.json')
    need(original['Study']=='MONETARY_EARLIER_FUNDED_GEOMETRY_GRID_1' and original['Stress']==STRESSES[cost] and
        original['SourceSha256']==old_receipt['SourceSha256'] and original['ProtocolSha256']==old_receipt['ProtocolSha256']==sha(control/'registered-plan.json') and
        original['Orders']==0 and not original['CloudActivated'] and original['SharedCapitalEur']==300 and
        all(old_plan[k]==plan[k] for k in ('Start','SelectionFrom','EvaluationFrom','End','OriginalInstruments','Stresses')) and
        all(old_receipt['Proof'][k]==receipt['Proof'][k] for k in ('OriginalSourceSha256','OriginalProtocolSha256','RegistrySha256','Overlay','RecoveryArchiveSha256','FundingForecastHorizonMs')),
        'PERSISTENCE_ORIGINAL_GRID_SOURCE')
    old_profiles={v['Id']:v['Profile'] for v in old_plan['Variants']}
    for v in variants():
        name='GRID_TARGET'+str(int(v['Profile']['DistributionTargetRanges']*10))+'_TRANSITION_VALUE'
        profile={k:x for k,x in v['Profile'].items() if k!='CompetitiveTransitionHistoryBars'}
        need(old_profiles[name]==dict(profile,Pav1CompetitiveForecast='DIRECT'),'PERSISTENCE_CONTROL_PROFILE')
    short_aid,short_digest=SHORT_PINS[cost];short_folder=work.parent/'frozen-short-window'
    verified_download(short_aid,SHORT_RUN,short_digest,short_folder)
    short=read(short_folder/'result.json');short_plan=read(short_folder/'registered-plan.json');short_receipt=read(short_folder/'source-receipt.json')
    need(short['Study']=='MONETARY_EARLIER_PREDICTIVE_PERSISTENCE_1' and short['Stress']==STRESSES[cost] and
        short['SourceSha256']==short_receipt['SourceSha256'] and short['ProtocolSha256']==short_receipt['ProtocolSha256']==sha(short_folder/'registered-plan.json') and
        short['Orders']==0 and not short['CloudActivated'] and short['SharedCapitalEur']==300 and
        all(short_plan[k]==plan[k] for k in ('Start','SelectionFrom','EvaluationFrom','End','OriginalInstruments','Stresses')) and
        all(short_receipt['Proof'][k]==receipt['Proof'][k] for k in ('OriginalSourceSha256','OriginalProtocolSha256','RegistrySha256','Overlay','RecoveryArchiveSha256','FundingForecastHorizonMs')),
        'TRANSITION_SHORT_WINDOW_SOURCE')
    short_profiles={v['Id']:v['Profile'] for v in short_plan['Variants']}
    for v in variants():
        name='GRID_TARGET25_'+v['Profile']['Pav1CompetitiveForecast']
        need(short_profiles[name]=={k:x for k,x in v['Profile'].items() if k!='CompetitiveTransitionHistoryBars'},'TRANSITION_SHORT_WINDOW_PROFILE')
    dest=work/'native-result';dest.mkdir()
    subprocess.run(['dotnet',REPLAY,'--owner-earlier-lifecycle-estimation',str(work/'grid-plan.json'),
        str(work/'grid-source.json'),str(dest),str(work/'verified-protection'),str(STRESSES[cost])],check=True)
    result=read(dest/'result.json')
    need(result['Study']==STUDY and result['Stress']==STRESSES[cost] and result['SourceSha256']==receipt['SourceSha256'] and
        result['ProtocolSha256']==receipt['ProtocolSha256'] and result['SharedCapitalEur']==300 and result['SharedPortfolioEvaluations']==5 and
        result['Orders']==0 and not result['CloudActivated'] and not result['IndependentConfirmationCertified'] and
        not result['EconomicPromotionCertified'],'GRID_NATIVE_RESULT_BINDING')
    need({b['Id'] for b in result['CommonBooks']}=={v['Id'] for v in variants()}|{'CASH_MARKET_TIME'},'GRID_EXECUTED_INVENTORY')
    for f in ('result.json','holding-valuation-gaps.json','persistent-risk-audit.json'):
        (OUT/f).write_bytes((dest/f).read_bytes())
    previous={b['Id']:b for b in original['CommonBooks']}
    short_books={b['Id']:b for b in short['CommonBooks']}
    reports=[]
    for b in result['CommonBooks']:
        if b['Id'].startswith('CASH'):continue
        v=next(x for x in variants() if x['Id']==b['Id'])
        name='GRID_TARGET'+str(int(v['Profile']['DistributionTargetRanges']*10))+'_TRANSITION_VALUE'
        control_book=previous[name]
        full=lambda book:summarize(book,plan['SelectionFrom'],plan['End'])
        later=lambda book:summarize(book,plan['EvaluationFrom'],plan['End'])
        short_name='GRID_TARGET25_'+v['Profile']['Pav1CompetitiveForecast'];short_book=short_books[short_name]
        a,c=full(control_book),full(b);s=full(short_book)
        fields=('GrossClosedEur','NetClosedEur','NetPerCalendarWeekEur','NetPerAdmissionRiskEur')
        reports.append(dict(Id=b['Id'],Control=name,Original=a,New=c,
            LaterOriginal=later(control_book),LaterNew=later(b),ShortWindowControl=short_name,ShortWindow=s,LaterShortWindow=later(short_book),
            DeltaVsShortWindow={k:c[k]-s[k] if c[k] is not None and s[k] is not None else None for k in fields},
            ShortWindowDecisions=short_book['Result']['NativeDecisions'],
            Delta={k:c[k]-a[k] if c[k] is not None and a[k] is not None else None for k in fields},
            Decisions=b['Result']['NativeDecisions']))
    write(OUT/'comparison.json',dict(Study=STUDY,ControlRun=CONTROL_RUN,ControlArtifact=aid,ControlArchiveSha256=digest,
        OriginalSourceSha256=SOURCE,RegistrySha256=REGISTRY,ShortWindowRun=SHORT_RUN,ShortWindowArtifact=short_aid,
        ShortWindowArchiveSha256=short_digest,Reports=reports,Orders=0,CloudActivated=False,IndependentConfirmation=False))
    write(OUT/'scenario-receipt.json',dict(Study=STUDY,Cost=cost,ResultSha256=sha(OUT/'result.json'),
        NativeEvaluations=4,CashControls=1,SourceSha256=receipt['SourceSha256'],ProtocolSha256=receipt['ProtocolSha256'],
        Orders=0,CloudActivated=False,IndependentConfirmation=False))
    print('GRID_NATIVE_ECONOMIC_COMPLETE',cost,flush=True)

def conserve(work):
    dest=work/'native-result'
    if not (dest/'result.json').exists():return
    files=sorted(dest.glob('checkpoints/**/*.json'))
    if not files:return
    receipt=read(OUT/'source-receipt.json')
    public,_=derive_recipient(os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode())
    seal_files([(f,f.relative_to(dest)) for f in files], 'earlier-transition-support-sealed',public,
        os.environ['GITHUB_RUN_ID'],STUDY,receipt['SourceSha256'],protocol_sha=receipt['ProtocolSha256'])

def combine(root,out):
    results=[]
    for cost in range(3):
        folder=root/('S'+str(cost));r=read(folder/'scenario-receipt.json')
        need(r['Cost']==cost and r['ResultSha256']==sha(folder/'result.json'),'GRID_COMBINE_HASH')
        d=read(folder/'result.json')
        need(d['Study']==STUDY and d['Stress']==STRESSES[cost] and d['Orders']==0 and not d['CloudActivated'] and
            d['SourceSha256']==r['SourceSha256'] and d['ProtocolSha256']==r['ProtocolSha256'],'GRID_COMBINE_SCOPE')
        results.append(d)
    need(len({d['SourceSha256'] for d in results})==len({d['ProtocolSha256'] for d in results})==1,'GRID_ALIGNED_SOURCE')
    # Selection is computed exclusively from pre-later snapshots. The same
    # configuration must be feasible under all three cost scenarios.
    rows=[r for d in results for r in d['Selection']]
    decision=estimator.corrected_selection(rows,D('2.78'))
    records=[]
    for cost,d in enumerate(results):
        for b in d['CommonBooks']:
            r=b['Result']
            records.append(dict(Scenario=cost,Id=b['Id'],Full={k:r[k] for k in (
                'Closed','ClosedGrossEur','ClosedNetEur','AllTerminalNetEur','Hard21AllFullRegisteredWeeks',
                'UnknownEquityClocks','UnknownFundingWindows','SampledDrawdown','MaxSampledHeldPendingMarginFraction','Weeks')},
                Later=b['HeldOutMonetary'],ByMarketFamily=r['ByMarketFamily']))
    out.mkdir();write(out/'summary.json',dict(Study=STUDY,SourceSha256=results[0]['SourceSha256'],
        ProtocolSha256=results[0]['ProtocolSha256'],SelectionMultiplicity=12,Selection=decision,
        NativeEvaluations=12,CashControls=3,Records=records,ChronologicalSelectionOnly=True,
        IndependentConfirmation=False,Promotion=False,Orders=0,CloudActivated=False))
    print('GRID_NATIVE_COMPLETE',exact_json(decision),flush=True)

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','evaluate','conserve','combine'])
    a.add_argument('--work',type=Path);a.add_argument('--cost',type=int,choices=range(3));a.add_argument('--output',type=Path);v=a.parse_args();check()
    if v.stage=='prepare':prepare(v.work)
    elif v.stage=='evaluate':evaluate(v.work,v.cost)
    elif v.stage=='conserve':conserve(v.work)
    elif v.stage=='combine':combine(v.work,v.output)
