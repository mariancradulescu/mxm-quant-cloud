"""New conditional valuation only, using the existing both-covered-side evaluator.
Do not rerun decisions or recollect already covered windows.
"""
import argparse,os,gc,subprocess
from collections import defaultdict,Counter
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_common_stage_residual_targets as residual
from . import owner_common_stage_frozen_equity as parent
from . import owner_range_frozen_equity_funding as base
from . import owner_range_hk50_targeted_recovery as target
from . import owner_estate_frozen_recovery as frozen
from .owner_pav1_market_time import REPLAY

STUDY='OWNER_COMMON_STAGE_MARKET_TIME_PREFIX_1'
OUT=Path('common-stage-market-time-prefix-public')
PRIOR=(15597491923,46860865276,'28d904f8b68550f4142f582e1c4975def823029330326a98c08d644397dec207')
PLAN=(15594425661,46860865276,'577d4fa329584adeff31f7b3ebd9eafffcafb33101e862a5cb8ffb3d20fb4194')
LATEST=(15601324267,46874166817,'c6c306e3bf2976293b943010cee47fd56a29aa8fb5b1c909e5c8157fb38a5859')
STEP=300000
OFFSET=15000
MAX_OPEN_AGE=7200000

def check():
    residual.check()
    need(len(PRIOR[2])==len(PLAN[2])==64,'COVERED_PREFIX_PRIOR')

def open_window(at,opened,ambiguous,start):
    grid=at-(at-OFFSET)%STEP
    if grid not in opened or grid in ambiguous:return None
    lo=grid
    while lo-STEP in opened and lo-STEP not in ambiguous and lo-STEP>=max(start,at-MAX_OPEN_AGE):
        lo-=STEP
    return max(start,at-MAX_OPEN_AGE,lo),at

def evaluate(work):
    check();prepared,root,registry,old_dp,dp,after,requests,roster,records=residual.restore(work)
    OUT.mkdir()
    verified_download(*PRIOR,work/'prior-residual')
    verified_download(*PLAN,work/'prior-plan')
    prev=read(work/'prior-residual/summary.json');plan=read(work/'prior-plan/plan.json')
    need(prev['Study']==residual.STUDY and prev['AdditionalEquityRecovered']==0 and prev['PreviousRecovered']==606 and
        prev['RemainingEquity']==953 and prev['PriorRegistrySha256']==prev['ExtendedRegistrySha256']==sha(registry)==base.EXTENDED and
        prev['OfficialRequests']==prev['NewVerifiedPrefixes']==0 and plan['Targets']==0 and not requests and
        plan['ResidualDemandSha256']==sha(dp) and after['ResolvedBefore']==202 and len(after['Groups'])==80,
        'COVERED_PREFIX_FROZEN_PARENT')
    verified_download(*LATEST,work/'latest')
    latest=read(work/'latest/summary.json')
    need(latest['Study']=='OWNER_COMMON_STAGE_COVERED_PREFIX_1' and latest['AdditionalEquityRecovered']==789 and
        latest['PreviousRecovered']==606 and latest['RemainingEquity']==164 and latest['PriorRegistrySha256']==sha(registry) and
        latest['Orders']==latest['OriginalPoliciesReplayed']==latest['FundingCeilingUnknownPoints']==0,'MARKET_TIME_LATEST_PARENT')
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    env=dict(target.env(),MXM_ECONOMIC_BOTH_COVERED_HELD_MARKS='1',MXM_ECONOMIC_FROZEN_MARKET_TIME_PREFIX='1')
    results=[];causes=Counter();funding_unknown=0;components={}
    for item in prepared:
        stress,i,study,run=item['Stress'],item['Index'],item['Study'],item['Run'];report=item['Report'];raw=item['Raw']
        prior_by={x['Id']:x for x in latest['Results'] if x['Scenario']==stress and x['SourceStudy']==study}
        need(set(prior_by)==set(item['Books']),'MARKET_TIME_BOOK_IDENTITY')
        wanted=[n for n in item['Books'] if prior_by[n]['Remaining']>0]
        if wanted:
            cipher=work/f'cipher-S{stress}-{i}';verified_download(item['Protected'],run,item['ProtectedSha'],cipher)
            files=parent.manifest(cipher,key,run,study,raw)
            need(files['result.json']['Sha256']==sha(report) and files['registered-plan.json']['Sha256']==raw['ProtocolSha256'],'COVERED_PREFIX_ORIGINAL_PARITY')
        for name,b in item['Books'].items():
            if name not in wanted:
                prev=prior_by[name]
                results.append(dict(Scenario=stress,SourceStudy=study,Id=name,PreviouslyRecovered=prev['PreviouslyRecovered']+prev['AdditionalRecovered'],AdditionalRecovered=0,Remaining=0,Recomputed=False));continue
            relative='checkpoints/TERMINAL/'+name+'.json'
            cp=work/f'checkpoint-S{stress}-{i}-{name}.json';frozen.decrypt_file(files[relative],cipher,cp,key,str(run))
            out=OUT/f'S{stress}-{i}-{name}-equity.json'
            subprocess.run(['dotnet',REPLAY,'--owner-frozen-held-equity',str(root/'source.json'),str(root/'verified-protection'),
                str(registry),str(cp),str(report),name,str(out)],env=env,check=True)
            v=read(out);old=read(work/'latest'/out.name)
            a={x['At']:(x['EquityEur'],x['UsedMarginEur']) for x in old['Changes']}
            c={x['At']:(x['EquityEur'],x['UsedMarginEur']) for x in v['Changes']}
            need(all(v[k]==old[k] for k in ('OriginalReportSha256','CheckpointSha256','EventChainHash','CashEur','UnknownBefore')) and
                v['CheckpointSha256']==files[relative]['Sha256']==sha(cp) and v['RegistrySha256']==sha(registry) and
                all(c.get(t)==value for t,value in a.items()) and v['NewAdmissions']==v['OriginalPoliciesReplayed']==v['Orders']==0 and
                not v['CloudActivated'] and v['RecoveredEquityPoints']+v['UnknownAfter']==v['UnknownBefore'],'COVERED_PREFIX_NO_LOSS')
            diag=read(Path(str(out)+'.residual.json'))
            need(diag['UnknownAfter']==v['UnknownAfter']==len(diag['Residual']) and diag['ConditionalBothLatestCoveredOnly'] and
                not diag['ExecutableLiquidityCertified'] and diag['RegistrySha256']==sha(registry),'COVERED_PREFIX_DIAGNOSTICS')
            for pt in diag['Residual']:
                if not pt['FundingCeilingKnown']:funding_unknown+=1
                for mark in pt['Marks']:
                    if mark['EvidenceSha256'] is not None:continue
                    causes[mark['Status']]+=1
                    if mark['Components'] is None:continue
                    for comp in mark['Components']['Symbols']:
                        for side in comp['Sides']:
                            k=(comp['Symbol'],pt['At'],side['Side'])
                            if k in components:
                                need(components[k]==(comp['CalendarValid'],comp['VerifiedClosed'],side),'COVERED_PREFIX_COMPONENT_PARITY')
                            else:components[k]=(comp['CalendarValid'],comp['VerifiedClosed'],side)
            results.append(dict(Scenario=stress,SourceStudy=study,Id=name,PreviouslyRecovered=len(a),
                AdditionalRecovered=len(c)-len(a),Remaining=v['UnknownAfter']))
            cp.unlink();gc.collect()
            print('COMMON_COVERED_PREFIX_ADDITIONAL',stress,name,len(c)-len(a),flush=True)
    need(len(results)==30 and sum(x['PreviouslyRecovered'] for x in results)==1395 and
        sum(x['AdditionalRecovered']+x['Remaining'] for x in results)==164,'COVERED_PREFIX_FINAL_SCOPE')
    # Prior 30-second open windows may be complete but contain no last quote.
    # Extend only to the same verified continuous open session, up to the
    # already authorized two-hour conditional valuation age. Never raise it.
    source=read(root/'source.json')
    markets={m['Market']['Name']:m for m in source['Markets']}
    clocks={n:(set(m.get('ScheduledClocks') or []),set(m.get('AmbiguousCalendarClocks') or [])) for n,m in markets.items()}
    groups=[];component_status=Counter()
    for (symbol,at,side),(valid,closed,v) in sorted(components.items()):
        if not valid:component_status['INVALID_CALENDAR']+=1;continue
        if v['TapeConflict'] or v['RegistryConflict']:component_status['CONFLICT']+=1;continue
        if closed:component_status['CLOSED_EXISTING_FOUR_DAY_HORIZON']+=1;continue
        # A fresh grid update still needs an authenticated continuous prefix
        # to be combined with a slow side. Do not equate grid with coverage.
        if (v['TickCoveredPrefix'] and v['TickWallAgeMs']<=MAX_OPEN_AGE or
            v['RegistryCoveredPrefix'] and v['RegistryWallAgeMs']<=MAX_OPEN_AGE):
            component_status['PREFIX_PRESENT_AGE_ELIGIBLE']+=1;continue
        if symbol not in clocks:component_status['NO_SOURCE_CALENDAR']+=1;continue
        window=open_window(at,*clocks[symbol],source['Start'])
        if window is None:component_status['NO_CONTINUOUS_OPEN_WINDOW']+=1;continue
        lo,hi=window
        if hi-lo<=30000:component_status['NO_EARLIER_OPEN_COVERAGE']+=1;continue
        groups.append(dict(Symbol=symbol,Sides=[side],Mode='OPEN_INTERVAL',Session=at//900000,From=lo,Through=hi,Clocks=[at]))
        component_status['EARLIER_PREFIX_SCOPE']+=1
    known=target.known_spans(root,registry,read(work/'restore/prior/coverage.json'),groups)
    targets=target.targets(groups,known)
    write(OUT/'earlier-prefix-plan.json',dict(Study=STUDY,SourceSha256=sha(root/'source.json'),RegistrySha256=sha(registry),
        Components=len(components),ComponentStatuses=dict(component_status),CandidateGroups=len(groups),
        Targets=targets,TargetCount=len(targets),MaximumOpenAgeMs=MAX_OPEN_AGE,
        SameContinuousOfficialSessionOnly=True,CollectionExecuted=False,Orders=0,CloudActivated=False))
    write(OUT/'summary.json',dict(Study=STUDY,PriorRun=LATEST[1],Books=30,PreviousRecovered=1395,PreviousRemaining=164,
        AdditionalEquityRecovered=sum(x['AdditionalRecovered'] for x in results),RemainingEquity=sum(x['Remaining'] for x in results),
        PriorRegistrySha256=sha(registry),ConditionalMarketTimeLatestPrefixOnly=True,ExecutableLiquidityCertified=False,
        ResidualMarkCauses=dict(causes),FundingCeilingUnknownPoints=funding_unknown,
        ResidualDistinctComponents=len(components),EarlierPrefixTargets=len(targets),Results=results,
        OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,ContinuousDrawdownCertified=False,
        IndependentConfirmation=False))
    print('COMMON_COVERED_PREFIX_COMPLETE',sum(x['AdditionalRecovered'] for x in results),len(targets),flush=True)

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work)
