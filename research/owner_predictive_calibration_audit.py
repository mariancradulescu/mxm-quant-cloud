"""Score archived causal decision forecasts against reconciled realized NET; no replay."""
import argparse
from collections import defaultdict
from decimal import Decimal
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .owner_earlier_lifecycle_digest_recovery import verified_download
REG=Path('research/predictive_calibration_audit_1.json')
OUT=Path('predictive-calibration-audit-public')
def check():
    p=read(REG)
    need(p['Study']=='OWNER_PREDICTIVE_CALIBRATION_AUDIT_1' and p['ParentRun']==46197172932 and len(p['Artifacts'])==3 and
        p['Orders']==0 and not p['CloudActivated'] and not p['IndependentConfirmation'],'PREDICTIVE_AUDIT_REGISTRATION')
    return p
def mean(values):
    return sum(values,Decimal(0))/len(values) if values else None
def metrics(rows):
    errors=[a['Payoff']['NetMeanEur']-a['RealizedNetEur'] for a in rows]
    probabilities=[(a['Payoff']['ObservedPositiveNetFraction'],Decimal(a['RealizedNetEur']>0)) for a in rows]
    bins=defaultdict(list)
    for p,y in probabilities:
        need(0<=p<=1,'PREDICTIVE_PROBABILITY_RANGE')
        bins[min(9,int(p*10))].append((p,y))
    return dict(N=len(rows),ExpectedNetMeanEur=mean([a['Payoff']['NetMeanEur'] for a in rows]),
        RealizedNetMeanEur=mean([a['RealizedNetEur'] for a in rows]),MeanForecastMinusRealizedEur=mean(errors),
        MeanAbsoluteErrorEur=mean([abs(e) for e in errors]),MeanSquaredErrorEur2=mean([e*e for e in errors]),
        EmpiricalProbabilityBrier=mean([(p-y)**2 for p,y in probabilities]),NeutralBrier=mean([(Decimal('.5')-y)**2 for _,y in probabilities]),
        FractionBelowForecastLower=mean([Decimal(a['RealizedNetEur']<a['Payoff']['NetLowerEur']) for a in rows]),
        ProbabilityBins=[dict(Bin=k,N=len(v),MeanForecast=mean([p for p,y in v]),ObservedPositive=mean([y for p,y in v])) for k,v in sorted(bins.items())])
def analyze(rows,selection,evaluation,end):
    grouped=defaultdict(list)
    for a in rows:
        grouped[(a['DecisionAt'],a['Symbol'],a['Family'],a['Side'])].append(a)
    scored=[];ambiguous=0;duplicates=0;unmatched=0;out_of_period=0
    for key,items in grouped.items():
        eligible=[a for a in items if a.get('RealizedNetEur') is not None and a.get('ClosedAt') is not None]
        if not eligible:unmatched+=1;continue
        # No repeated or inconsistent prediction is counted as a separate trade.
        signatures={exact_json({k:a.get(k) for k in ('Units','Payoff','RealizedNetEur','ClosedAt','H1Direction','CostRiskFraction')}) for a in eligible}
        if len(signatures)!=1:ambiguous+=1;continue
        a=eligible[0];duplicates+=len(eligible)-1
        if not selection<=a['DecisionAt']<a['ClosedAt']<end:out_of_period+=1;continue
        scored.append(a)
    strata=defaultdict(list)
    for a in scored:
        period='SELECTION' if a['DecisionAt']<evaluation else 'LATER_EXPOSED'
        direction=a.get('H1Direction');side=a['Side']
        regime='UNKNOWN' if direction is None else 'FLAT' if direction==0 else 'ALIGNED' if direction*side>0 else 'OPPOSED'
        cost=a.get('CostRiskFraction')
        band='UNKNOWN' if cost is None else 'LT_10_PERCENT' if cost<Decimal('.1') else '10_TO_25_PERCENT' if cost<Decimal('.25') else 'GE_25_PERCENT'
        for axis,value in [('PERIOD',period),('PERIOD_H1_DIRECTION',period+'/'+regime),('PERIOD_COST_RISK',period+'/'+band),
            ('DECISION_WEEK',str((a['DecisionAt']//86400000+3)//7))]:
            strata[(axis,value)].append(a)
    return dict(RawRows=len(rows),UniqueDecisionKeys=len(grouped),UnmatchedKeys=unmatched,AmbiguousKeys=ambiguous,
        DuplicateMatchedRows=duplicates,OutsidePeriodKeys=out_of_period,Matched=metrics(scored),
        Strata=[dict(Axis=k[0],Value=k[1],Metrics=metrics(v)) for k,v in sorted(strata.items())],
        Population='MATCHED_RECONCILED_CLOSED_TRIPS_ONLY; NOT_ALL_CANDIDATES; EMPIRICAL_FRACTION_NOT_CERTIFIED_PROBABILITY')
def run(work):
    p=check();work.mkdir(parents=True);OUT.mkdir()
    reports=[]
    for cost,artifact in enumerate(p['Artifacts']):
        target=work/f'S{cost}';verified_download(artifact['Id'],p['ParentRun'],artifact['Sha256'],target)
        r=read(target/'result.json')
        need(r['Study']=='MONETARY_PAV1_NORMALIZED_TRANSITION_1' and r['SourceSha256']==p['SourceSha256'] and
            r['Stress']==[0,Decimal('.5'),1][cost] and r['Orders']==0 and not r['CloudActivated'],'PREDICTIVE_AUDIT_PARENT')
        for book in r['CommonBooks']:
            if book['Id'].startswith('CASH'):continue
            need('Forecasts' in book,'PREDICTIVE_AUDIT_FORECAST_RECEIPT')
            reports.append(dict(Id=book['Id'],Stress=r['Stress'],Artifact=artifact,Analysis=analyze(book['Forecasts'],r['SelectionFrom'],r['EvaluationFrom'],r['End'])))
    need(len(reports)==18,'PREDICTIVE_AUDIT_SCOPE')
    write(OUT/'summary.json',dict(Study=p['Study'],Reports=reports,OriginalEconomicEvaluationsReplayed=0,
        IndependentConfirmation=False,Orders=0,CloudActivated=False))
    print('PREDICTIVE_AUDIT '+exact_json(dict(Reports=len(reports),Matched=sum(x['Analysis']['Matched']['N'] for x in reports))),flush=True)
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','audit']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='audit':run(v.work)
