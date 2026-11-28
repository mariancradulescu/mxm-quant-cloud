"""Exact receipt attribution: no reruns, no independent confirmation claim."""
import argparse
from collections import defaultdict
from decimal import Decimal,localcontext
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .verified_research_cache import sha
REG=Path('research/factorial_behavior_cost_attribution_1.json')
FIELDS=('Closed','ClosedGrossEur','ClosedNetEur','AllTerminalNetEur','CommissionEur','SpreadEur','SlippageEur','ConversionEur','FundingSettlementsEur','UnknownEquityClocks','UnknownFundingWindows','Reductions','Hard21AllFullRegisteredWeeks','SampledDrawdown')
def cost_summary(b):
    r=b['Result']; ep=b['Details']['Episodes']; known=[x for x in ep if x['NetEur'] is not None]
    need(len(ep)==r['Closed'],'ATTRIBUTION_EPISODE_COUNT')
    def group(xs):
        known=[x for x in xs if x['NetEur'] is not None]
        return dict(Rounds=len(xs),Known=len(known),Gross=sum(x['GrossEur'] for x in xs),
            KnownGross=sum(x['GrossEur'] for x in known),KnownNet=sum(x['NetEur'] for x in known),
            ExplicitCostKnownRows=sum(x['ExplicitExecutionCostsEur'] is not None for x in xs),
            ExplicitCostsSubtotal=sum(x['ExplicitExecutionCostsEur'] for x in xs if x['ExplicitExecutionCostsEur'] is not None),
            FinancingKnownRows=sum(x['ReconciledFinancingEur'] is not None for x in xs),
            FinancingSubtotal=sum(x['ReconciledFinancingEur'] for x in xs if x['ReconciledFinancingEur'] is not None),
            MeanHoldingMinutes=Decimal(sum(x['CloseAt']-x['OpenAt'] for x in xs))/len(xs)/60000 if xs else None)
    groups={}
    for key,fn in [('Symbol',lambda x:x['Symbol']),('UtcEntryHour',lambda x:str(x['OpenAt']//3600000%24)),('ExitReason',lambda x:x['ExitReason'])]:
        g=defaultdict(list)
        for x in ep:g[fn(x)].append(x)
        groups[key]={k:group(v) for k,v in sorted(g.items())}
    return dict(Id=b['Id'],EventChainHash=r['EventChainHash'],Result={k:r.get(k) for k in FIELDS},
        Decisions=r['NativeDecisions'],Summary=group(ep),Attribution=groups,Profile=b.get('Profile'))
def compare(a,b,axis):
    return dict(Axis=axis,Control=a['Id'],Alternative=b['Id'],EventChainEqual=a['EventChainHash']==b['EventChainHash'],
        ProfileDifferences={k:[a['Profile'].get(k),b['Profile'].get(k)] for k in sorted(set(a['Profile'])|set(b['Profile'])) if a['Profile'].get(k)!=b['Profile'].get(k)},
        Delta={k:b['Result'][k]-a['Result'][k] if type(a['Result'][k]) in (int,Decimal) and type(b['Result'][k]) in (int,Decimal) else None for k in FIELDS})
def main():
    a=argparse.ArgumentParser();a.add_argument('--work',type=Path,required=True);v=a.parse_args();p=read(REG)
    need(p['Orders']==p['Replays']==0 and not p['CloudActivated'],'ATTRIBUTION_SCOPE')
    v.work.mkdir(mode=0o700,parents=True);rows=[];comparisons=[];gaps=[];reg_hashes=set()
    with localcontext() as ctx:
        ctx.prec=60
        for cost in range(3):
            by={}
            for key,count in [('Parent',14),('Factorial',9)]:
                s=p[key][cost];d=v.work/f'{key}-{cost}';verified_download(s['Id'],p[key+'Run'],s['Sha256'],d)
                raw=read(d/'result.json');need(raw['SharedPortfolioEvaluations']==count and raw['Stress']==[0,Decimal('.5'),1][cost] and raw['SourceSha256']==p['SourceSha256'] and raw['Orders']==0 and not raw['CloudActivated'] and sha(d/'registered-plan.json')==raw['ProtocolSha256'],'ATTRIBUTION_SOURCE')
                if key=='Parent':reg_hashes.add(read(d/'source-binding.json')['RegistrySha256'])
                else:reg_hashes.add(read(d/'summary.json')['RegistrySha256'])
                for b in raw['CommonBooks']:
                    row=cost_summary(b);row.update(Cost=cost,Study=key);rows.append(row);by[(key,b['Id'])]=row
            for n in (25,61):
                for k,x,y in [('FAST_EQUIVALENCE','RISK_FAST','CLOCK_FAST'),('REDUCE_EQUIVALENCE','RISK_TRANSITION','RISK_REDUCE')]:
                    z=compare(by[('Factorial',f'PAV1_{x}_{n}')],by[('Factorial',f'PAV1_{y}_{n}')],k);z.update(Cost=cost,Scope=n);comparisons.append(z)
                for k,x in [('FAST','RISK_FAST'),('TRANSITION','RISK_TRANSITION')]:
                    z=compare(by[('Parent',f'PAV1_RISK_{n}')],by[('Factorial',f'PAV1_{x}_{n}')],k);z.update(Cost=cost,Scope=n);comparisons.append(z)
            for key in ('Parent','Factorial'):
                for row in [x for x in rows if x['Cost']==cost and x['Study']==key and x['Id']!='CASH_MARKET_TIME']:
                    print('ATTRIBUTION_BOOK '+exact_json(dict(Cost=cost,Study=key,Id=row['Id'],Result=row['Result'],Summary=row['Summary'])),flush=True)
        need(len(rows)==69 and len(reg_hashes)==1,'ATTRIBUTION_ALL_BOOKS')
        recovered=p['Recovered'];dest=v.work/'recovered';verified_download(recovered['Id'],p['RecoveredRun'],recovered['Sha256'],dest)
        recovered_rows=[]
        for c in range(3):
            x=read(dest/f'S{c}-result.json');need(x['SourceSha256']==p['SourceSha256'] and x['SharedPortfolioEvaluations']==5 and x['Orders']==0,'ATTRIBUTION_RECOVERED_SOURCE')
            for b in x['CommonBooks']:
                recovered_rows.append(dict(Cost=c,Id=b['Id'],Result={k:b['Result'].get(k) for k in FIELDS}))
        unique=sum(len({x['EventChainHash'] for x in rows if x['Cost']==c and x['Study']=='Factorial'}) for c in range(3))
        summary=dict(Study=p['Study'],Rows=len(rows),FactorialNominal=27,FactorialUniqueWithinScenario=unique,
            EquivalentPairs=sum(x['EventChainEqual'] for x in comparisons if x['Axis'].endswith('EQUIVALENCE')),
            ReductionCount=sum(x['Result']['Reductions'] for x in rows if x['Study']=='Factorial'),
            RecoveredBooks=recovered_rows,IndependentConfirmation=False,Orders=0,CloudActivated=False,Replays=0)
        out=Path('factorial-attribution-public');out.mkdir();write(out/'summary.json',dict(summary,Books=rows,Comparisons=comparisons))
        print('ATTRIBUTION_SUMMARY '+exact_json(summary),flush=True)
        for x in comparisons:print('ATTRIBUTION_CONTRAST '+exact_json(x),flush=True)
if __name__=='__main__':main()
