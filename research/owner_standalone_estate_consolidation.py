"""Consolidate all native standalone books and explicit same-source contrasts."""
import argparse
from decimal import Decimal,localcontext
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_standalone_estate_controls import variants
REG=Path('research/standalone_estate_consolidation_1.json')
FIELDS=('Closed','ClosedGrossEur','ClosedNetEur','AllTerminalNetEur','OpenPositions','PendingIntents','UnknownFundingWindows',
    'UnknownEquityClocks','SampledDrawdown','MaxSampledHeldPendingMarginFraction','Hard21AllFullRegisteredWeeks')
def main():
    a=argparse.ArgumentParser();a.add_argument('--work',type=Path,required=True);args=a.parse_args()
    p=read(REG);need(p['Orders']==p['Replays']==0 and not p['CloudActivated'] and len(p['Artifacts'])==3,'STANDALONE_CONSOLIDATION_SCOPE')
    args.work.mkdir(mode=0o700,parents=True);allrows=[];pairs=[];protocols=set();registries=set()
    with localcontext() as ctx:
        ctx.prec=60
        for i,s in enumerate(p['Artifacts']):
            d=args.work/f'S{i}';verified_download(s['Id'],p['Run'],s['Sha256'],d)
            r=read(d/'result.json');receipt=read(d/'completion.json');binding=read(d/'source-binding.json')
            need(r['Study']=='MONETARY_STANDALONE_ESTATE_CONTROLS_1' and r['Stress']==[0,Decimal('.5'),1][i] and
                r['SourceSha256']==binding['SourceSha256']==p['SourceSha256'] and r['ProtocolSha256']==binding['ProtocolSha256'] and
                sha(d/'registered-plan.json')==r['ProtocolSha256'] and sha(d/'result.json')==receipt['ResultSha256'] and
                receipt['Cost']==i and r['SharedPortfolioEvaluations']==receipt['Books']==14 and r['Orders']==0 and not r['CloudActivated'],
                'STANDALONE_CONSOLIDATION_IDENTITY')
            protocols.add(r['ProtocolSha256']);registries.add(binding['RegistrySha256'])
            by={x['Id']:x for x in r['CommonBooks']};need(set(by)=={x['Id'] for x in variants()}|{'CASH_MARKET_TIME'},'STANDALONE_ALL_MODELS')
            for x in r['CommonBooks']:
                q=x['Result'];row=dict(Id=x['Id'],Stress=r['Stress'],UniverseCount=x['UniverseCount'],Profile=x['Profile'],
                    Result={k:q.get(k) for k in FIELDS},Weeks=q.get('Weeks'))
                allrows.append(row)
                print('STANDALONE_BOOK '+exact_json({k:v for k,v in row.items() if k not in ('Profile','Weeks')}),flush=True)
            for x,y,axis in p['Pairs']:
                b,c=by[x],by[y];u,v=b['Result'],c['Result']
                pairs.append(dict(Stress=r['Stress'],Axis=axis,Control=x,Alternative=y,
                    ProfileChanges={k:[b['Profile'].get(k),c['Profile'].get(k)] for k in set(b['Profile'])|set(c['Profile']) if b['Profile'].get(k)!=c['Profile'].get(k)},
                    Delta={k:v[k]-u[k] if type(v.get(k)) in (int,Decimal) and type(u.get(k)) in (int,Decimal) else None for k in FIELDS},
                    ConditionalOnly=True))
    need(len(allrows)==42 and len(pairs)==21 and len(protocols)==len(registries)==1,'STANDALONE_ALL_SCENARIOS')
    active=[x for x in allrows if x['Id']!='CASH_MARKET_TIME']
    pos=[x for x in active if x['Result']['AllTerminalNetEur'] is not None and x['Result']['AllTerminalNetEur']>0]
    robust=[]
    for name in sorted({x['Id'] for x in active}):
        rows=[x['Result'] for x in active if x['Id']==name]
        if all(r['AllTerminalNetEur'] is not None and r['AllTerminalNetEur']>0 and r['Hard21AllFullRegisteredWeeks'] and r['SampledDrawdown'] is not None and r['SampledDrawdown']<=Decimal('.30') and r['UnknownEquityClocks']==0 for r in rows):robust.append(name)
    out=Path('standalone-consolidated-public');out.mkdir()
    summary=dict(Study=p['Study'],Rows=42,PositiveTerminal=len(pos),
        NegativeTerminal=sum(x['Result']['AllTerminalNetEur'] is not None and x['Result']['AllTerminalNetEur']<0 for x in active),
        UnknownTerminal=sum(x['Result']['AllTerminalNetEur'] is None for x in active),
        ZeroTerminalActive=sum(x['Result']['AllTerminalNetEur']==0 for x in active),Cash=3,
        Hard21=sum(x['Result']['Hard21AllFullRegisteredWeeks'] is True for x in active),
        SampledConstraintCandidates=robust,IndependentConfirmation=False,EconomicPromotion=False,Orders=0,CloudActivated=False)
    write(out/'summary.json',dict(summary,Books=allrows,MatchedComparisons=pairs,SourceSha256=p['SourceSha256']))
    print('STANDALONE_SUMMARY '+exact_json(summary),flush=True)
    for r in pairs:print('STANDALONE_CONTRAST '+exact_json(r),flush=True)
if __name__=='__main__':main()
