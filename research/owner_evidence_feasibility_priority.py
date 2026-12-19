"""Use archived official contracts and native monetary preflight, not roster count."""
import argparse,os,subprocess,shutil
from collections import Counter,defaultdict
from decimal import Decimal
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_source_history_use as history
from . import owner_estate_staged_recovery as staged
from .verified_research_cache import sha
from .owner_pav1_market_time import REPLAY
REG=Path('research/evidence_feasibility_priority_1.json')
OUT=Path('evidence-feasibility-public')

def check():
    p=read(REG)
    need(p['Study']=='OWNER_EVIDENCE_FEASIBILITY_PRIORITY_1' and p['CapitalEur']==300 and p['DeepCollectionTarget'] is None and
        p['Orders']==p['SourceBrokerRequests']==0 and not p['CloudActivated'],'FEASIBILITY_PRIORITY_REGISTRATION')
    return p

def weekly_schedule(fields):
    raw=fields.get('schedule')
    if raw is None:return None
    if any('startSecond' not in x or 'endSecond' not in x or not 0<=x['startSecond']<x['endSecond']<=604800 for x in raw):return None
    spans=[]
    for a,b in sorted((x['startSecond'],x['endSecond']) for x in raw):
        if spans and a<=spans[-1][1]:spans[-1][1]=max(spans[-1][1],b)
        else:spans.append([a,b])
    lengths=[b-a for a,b in spans]
    if len(spans)>1 and spans[0][0]==0 and spans[-1][1]==604800:
        lengths=[lengths[0]+lengths[-1]]+lengths[1:-1]
    return dict(WeeklyOpenSeconds=sum(lengths),ContinuousSessions=len(lengths),LongestSessionSeconds=max(lengths,default=0),
        TimeZone=fields.get('scheduleTimeZone'),HistoricalContinuityCertified=False)

def classify(row,metrics):
    r=dict(row); reasons=[]
    if metrics:
        r['MonetarySelectionEvidence']=metrics
    mode=r.get('TradingMode');margin=r.get('CurrentMinimumMarginCapacityPossible')
    if mode not in (None,0):reasons.append('DATED_TRADING_MODE_NOT_FULL')
    if margin is False:reasons.append('DATED_MINIMUM_MARGIN_EXCEEDS_CAPACITY')
    if metrics and metrics['Funded']>0 and metrics['Feasible']==0:reasons.append('NO_WITNESSED_MINIMUM_RISK_CAPACITY_IN_PROBED_CLOCKS')
    positive=bool(metrics and metrics['Feasible']>0 and metrics['Positive']>0)
    if positive:reasons.append('OBSERVED_FEASIBLE_POSITIVE_COST_ADJUSTED_PROXY')
    dated_block=mode not in (None,0) or margin is False
    if positive and not dated_block:
        cls='DIRECT_PROMISING_EXPOSED_CONDITIONAL'
    elif dated_block or (metrics and metrics['Funded']>0 and metrics['Feasible']==0):
        cls='LOW_CURRENT_DIRECT_FEASIBILITY';reasons.append('REVISABLE_NOT_PERMANENT_EXCLUSION')
    elif r['CollectedHistory']:
        cls='CONTEXT_OR_PRELIMINARY_RESEARCH';reasons.append('HISTORY_EXISTS_CONTEXTUAL_VALUE_NOT_CERTIFIED')
    elif r.get('OfficialWeeklySchedule') and r['OfficialWeeklySchedule']['WeeklyOpenSeconds']>0 and r.get('MinimumVolumeProtocolCents') and r.get('StepVolumeProtocolCents'):
        cls='PRELIMINARY_PROBE_CANDIDATE';reasons.append('CONTRACT_AND_SCHEDULE_OBSERVED_SPREAD_AND_AMPLITUDE_MISSING')
    else:
        cls='INSUFFICIENT_EVIDENCE';reasons.append('NO_DEEP_COLLECTION_REQUIREMENT')
    r.update(EconomicResearchClass=cls,Reasons=reasons,ContextResearchRetained=True,DeepHistoryRequired=False,
        HistoricalPositiveProxyObserved=positive,DatedDirectConstraintObserved=dated_block,CurrentPortfolioFeasibilityCertified=False,
        HistoricalTermsCertified=False,EconomicQualification=False)
    return r

def run(work):
    p=check();root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==p['SourceSha256'] and receipt['ProtocolSha256']==p['ProtocolSha256'],'FEASIBILITY_PINNED_SOURCE')
    for key in ('Inventory','RosterPublic','RosterSealed'):
        s=p[key];verified_download(s['Id'],s['Run'],s['Sha256'],work/key)
    shutil.copyfile(work/'RosterPublic/receipt.json',work/'RosterSealed/receipt.json')
    packets,original=history.verified_original(work/'RosterSealed',os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode())
    contracts,_,_=history.extract(packets,original);by={x['Symbol']:x for x in contracts}
    rows=read(work/'Inventory/ranked-inventory.json')
    need(len(rows)==len(by)==5343 and set(by)=={x['Symbol'] for x in rows},'FEASIBILITY_FULL_ROSTER')
    OUT.mkdir();native=OUT/'native-feasibility.json'
    env=dict(os.environ);env.pop('R3_CUSTODY_PRIVATE_KEY_PEM',None)
    subprocess.run(['dotnet',REPLAY,'--owner-selection-feasibility',str(root/'plan.json'),str(root/'source.json'),str(native),str(root/'verified-protection')],env=env,check=True)
    n=read(native);need(n['SourceSha256']==p['SourceSha256'] and n['ProtocolSha256']==p['ProtocolSha256'] and n['Orders']==0,'FEASIBILITY_NATIVE_OUTPUT')
    metrics={x['Symbol']:x['Metrics'] for x in n['Markets']};need(len(metrics)==61,'FEASIBILITY_MONETARY_SCOPE')
    out=[]
    for row in rows:
        name=row['Symbol'];c=by[name];fields=c['Fields'];r=dict(row)
        r['OfficialWeeklySchedule']=weekly_schedule(fields)
        r['OfficialCommissionFields']={k:fields.get(k) for k in ('commissionType','preciseTradingCommissionRate','minCommission','minCommissionType','minCommissionAsset','preciseMinCommission')}
        r['OfficialContractObservedAt']=c['AvailableAt']
        r['OfficialContractSourceRun']=p['RosterSealed']['Run']
        out.append(classify(r,metrics.get(name)))
    def key(r):
        m=r.get('MonetarySelectionEvidence',{}); ratio=m.get('MedianRangeToCost');s=m.get('Scheduled',0)
        return (r['EconomicResearchClass']!='DIRECT_PROMISING_EXPOSED_CONDITIONAL',
            -Decimal(m.get('Positive',0))/max(1,s),ratio is None,-(ratio or 0),
            -Decimal(m.get('Quoted',0))/max(1,s),r['PriorRank'])
    out.sort(key=key)
    for i,r in enumerate(out,1):r['EvidencePriorityRank']=i
    direct=[r for r in out if r['EconomicResearchClass']=='DIRECT_PROMISING_EXPOSED_CONDITIONAL']
    # No bulk collection command: the next action is chosen from specific missing evidence.
    # Keep all others reevaluable, not queued for unconditional deep collection.
    summary=dict(Study=p['Study'],Inventory=len(out),Classes=dict(Counter(r['EconomicResearchClass'] for r in out)),
        ScheduleDurationObserved=sum(r['OfficialWeeklySchedule'] is not None for r in out),
        CommissionTypeObserved=sum(r['OfficialCommissionFields']['commissionType'] is not None for r in out),
        MonetaryMarkets=len(metrics),QuotedMarkets=sum(m['Quoted']>0 for m in metrics.values()),
        FeasibleMarkets=sum(m['Feasible']>0 for m in metrics.values()),PositiveProxyMarkets=len(direct),
        DirectPriorities=[dict(Symbol=r['Symbol'],Metrics=r['MonetarySelectionEvidence']) for r in direct],
        Scope=n['Scope'],DeepCollectionTarget=None,IndependentConfirmation=False,Orders=0,CloudActivated=False)
    write(OUT/'ranked-inventory.json',out);write(OUT/'summary.json',summary)
    print('FEASIBILITY_PRIORITY_SUMMARY '+exact_json(summary),flush=True)

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','rank']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='rank':run(v.work)
