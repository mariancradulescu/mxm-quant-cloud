"""Read authenticated historical outcomes. No replay, broker requests or promotion.
Matched profile comparisons are effects of the registered bundle, not universal effects.
"""
import argparse,hashlib,json,os
from decimal import Decimal,localcontext
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .owner_earlier_lifecycle_digest_recovery import verified_download
REG=Path('research/controlled_economic_regression_1.json')
FIELDS=('Closed','ClosedGrossEur','ClosedNetEur','AllTerminalNetEur','OpenPositions','PendingIntents',
        'UnknownFundingWindows','UnknownEquityClocks','SampledDrawdown','MaxSampledHeldPendingMarginFraction',
        'CommissionEur','SpreadEur','SlippageEur','ConversionEur','FundingSettlementsEur','BeyondFillRisk','Gaps','Reductions')
def check():
    p=read(REG)
    need(p['Study']=='OWNER_CONTROLLED_ECONOMIC_REGRESSION_1' and p['CapitalEur']==300 and
         p['Orders']==p['SourceBrokerRequests']==0 and not p['CloudActivated'] and not p['IndependentConfirmation'] and
         set(p['Originals'])=={'PAV1','V3','PRR1','PRR1Recovery','BCF1','Information'} and
         all(len(x['Sha256'])==64 and x['Run']>0 for x in p['Originals'].values()),'REGRESSION_REGISTRATION')
    return p
def fetch_all(p,work):
    work.mkdir(mode=0o700,parents=True)
    out={}
    for key,s in p['Originals'].items():
        verified_download(s['Artifact'],s['Run'],s['Sha256'],work/key)
        out[key]=read(work/key/s['File'])
    return out
def delta(a,b):
    return b-a if a is not None and b is not None else None
def summarize(r):
    x={k:r.get(k) for k in FIELDS}
    x['Hard21']=r.get('Hard21AllFullRegisteredWeeks')
    x['GrossMinusKnownClosedNetEur']=delta(r.get('ClosedNetEur'),r.get('ClosedGrossEur'))
    x['Weeks']=r.get('Weeks')
    return x
def pairs(rows,registered,stress):
    by={x['Id']:x for x in rows};out=[]
    need(len(by)==len(rows),'REGRESSION_DUPLICATE_TRIAL')
    for a,b,axis in registered:
        x,y=by[a],by[b];left,right=summarize(x['Result']),summarize(y['Result'])
        p,q=x['Profile'],y['Profile']
        out.append(dict(Axis=axis,Stress=stress,Control=a,Alternative=b,
            ProfileChanges={k:[p.get(k),q.get(k)] for k in sorted(set(p)|set(q)) if p.get(k)!=q.get(k)},
            UniverseCounts=[x.get('UniverseCount'),y.get('UniverseCount')],ControlResult=left,AlternativeResult=right,
            Delta={k:delta(left[k],right[k]) for k in FIELDS if isinstance(left[k],(int,Decimal)) or isinstance(right[k],(int,Decimal))},
            SameSourceAndScenario=True,UnknownNetNeverZero=True))
    return out
def information(p,info):
    need(info['SelectionMultiplicity']==84 and len(info['Selection'])==84 and info['PriceInformationOnly'] and
        info['Choice']=='CASH','REGRESSION_INFORMATION_BINDING')
    rows=info['Results'];lookup={(r['Symbol'],r['Timeframe'],r['HorizonBars'],r['Method'],r['Phase']):r for r in rows}
    need(len(lookup)==len(rows),'REGRESSION_INFORMATION_UNIQUE')
    results=[]
    for hurdle in p['ThresholdsAtr']:
        for days in p['SupportDays']:
            selected={}
            eligible=[r for r in rows if r['Phase']=='SELECTION' and r['Days']>=days and r['MeanDailyAfterIllustrativeHurdleAtr']>hurdle]
            for r in sorted(eligible,key=lambda r:(-r['MeanDailyAfterIllustrativeHurdleAtr'],r['Timeframe'],r['HorizonBars'],r['Method'])):
                selected.setdefault(r['Symbol'],r)
            later=[]
            for name,r in sorted(selected.items()):
                key=(name,r['Timeframe'],r['HorizonBars'],r['Method'])
                future=lookup.get((*key,'EXPOSED'))
                control=lookup.get((name,r['Timeframe'],r['HorizonBars'],'MOMENTUM','EXPOSED'))
                v=future['MeanDailyAfterIllustrativeHurdleAtr'] if future else None
                later.append(dict(Symbol=name,Timeframe=r['Timeframe'],Horizon=r['HorizonBars'],Method=r['Method'],
                    SelectionDays=r['Days'],SelectionMean=r['MeanDailyAfterIllustrativeHurdleAtr'],
                    LaterDays=future['Days'] if future else None,LaterMean=v,
                    DeltaVsMomentum=delta(control['MeanDailyAfterIllustrativeHurdleAtr'] if control else None,v)))
            results.append(dict(SelectionThresholdAtr=hurdle,MinimumSelectionDays=days,EligibleRows=len(eligible),
                Selected=len(selected),Wait=len(info['Markets'])-len(selected),
                LaterPositive=sum(r['LaterMean'] is not None and r['LaterMean']>0 for r in later),
                LaterNegative=sum(r['LaterMean'] is not None and r['LaterMean']<0 for r in later),
                LaterMissing=sum(r['LaterMean'] is None for r in later),
                LaterPositive20Days=sum(r['LaterMean'] is not None and r['LaterMean']>0 and r['LaterDays']>=20 for r in later),
                Rows=later))
    return dict(OfficialPositiveMeans=[r for r in info['Selection'] if r['Mean']>0],
        OfficialPositiveAdjustedLowerBounds=[r for r in info['Selection'] if r['Lower'] is not None and r['Lower']>0],
        OfficialChoice=info['Choice'],ExploratorySensitivity=results,AllThresholdsDisclosed=True,
        LaterPhaseUsedForSelection=False,MultiplicityAdjusted=False,PriceOnly=True)
def prr(original,recovery):
    need(original['SourceSha256']==recovery['SourceSha256'] and recovery['CommonBookEvaluations']==20,'REGRESSION_PRR_SOURCE')
    a=original['Receipt'];b=recovery['Results'][0]['Receipt']
    money=['ModelClosedCentralNetEur','ModelClosedAdverseNetEur']
    fields=['CompletedModelRoundTrips','OpenModelPositions','PendingModelRequests']
    rounded={k:float(a[k])==float(b[k]) for k in money}
    exact={k:a[k]==b[k] for k in money+fields}
    rows=[dict(Policy=r['Policy'],Mode=r['Mode'],Rounds=r['Receipt']['CompletedModelRoundTrips'],
        Central=r['Receipt']['ModelClosedCentralNetEur'],Adverse=r['Receipt']['ModelClosedAdverseNetEur'],
        SampledAdverseDrawdown=r['SampledAdverseDrawdown'],MissingAdverseMarks=r['MissingAdverseMarks']) for r in recovery['Results']]
    return dict(ExactJsonNumberParity=exact,OriginalBinary64PublicationParity=rounded,
        ExactDecimalDifference={k:delta(a[k],b[k]) for k in money},
        OriginalPublicationPrecisionNotEconomicRegression=all(rounded.values()) and all(exact[k] for k in fields),
        Results=rows,AllExposed=True)
def bcf(info):
    need(info['PriceInformationOnly'] and not info['HistoricalCostsCertified'] and not info['PortfolioEvaluated'],'REGRESSION_BCF_SCOPE')
    out=[]
    for r in info['Results']:
        if r['Phase']!='SELECTION':continue
        out.append(dict(Symbol=r['Symbol'],HorizonHours=r['HorizonHours'],Method=r['Method'],Selection=r['MeanPerDecisionOnKnownLabels'],
            Later=next((x['MeanPerDecisionOnKnownLabels'] for x in info['Results'] if x['Phase']=='LATER_EXPOSED' and
                (x['Symbol'],x['HorizonHours'],x['Method'])==(r['Symbol'],r['HorizonHours'],r['Method'])),None)))
    return dict(Rows=out,PriceOnly=True,HistoricalCostsCertified=False)
def analyze(p,data):
    pav=data['PAV1'];v3=data['V3']['Summary']
    need(pav['SharedPortfolioEvaluations']==45 and len(pav['Results'])==3 and v3['DeclaredScenarioTrialCount']==12
        and v3['SourceSha256']==p['Originals']['V3']['SourceSha256'],'REGRESSION_HISTORICAL_SCOPE')
    pavrows=[];vrows=[]
    for r in pav['Results']:
        need(r['SourceSha256']==p['Originals']['PAV1']['SourceSha256'] and r['ProtocolSha256']==p['Originals']['PAV1']['ProtocolSha256'],'REGRESSION_PAV_SOURCE')
        pavrows.extend(pairs(r['CommonBooks'],p['Pairs'],r['Stress']))
    for r in v3['Results']:vrows.extend(pairs(r['Trials'],p['V3Pairs'],r['SpreadMultiplier']))
    return dict(Study=p['Study'],Originals=p['Originals'],Pav1MatchedComparisons=pavrows,V3MatchedComparisons=vrows,
        PRR1=prr(data['PRR1'],data['PRR1Recovery']),BCF1=bcf(data['BCF1']),Information=information(p,data['Information']),
        EconomicPolicyReplays=0,Orders=0,CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False)
def main():
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','audit']);a.add_argument('--work',type=Path);a.add_argument('--output',type=Path);args=a.parse_args()
    p=check()
    if args.stage=='audit':
        with localcontext() as ctx:
            ctx.prec=60;report=analyze(p,fetch_all(p,args.work));write(args.output,report)
if __name__=='__main__':main()
