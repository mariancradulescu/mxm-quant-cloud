"""Frozen public result attribution only; no policy rerun, fit or selection."""
import argparse
from pathlib import Path
from collections import Counter,defaultdict
from decimal import Decimal as D
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need


def total(rows,key):
    return sum((r[key] for r in rows),D(0)) if all(r.get(key) is not None for r in rows) else None

def economic(rows):
    return dict(Closed=len(rows),Gross=total(rows,'GrossEur'),Net=total(rows,'NetEur'),
        ExplicitCosts=total(rows,'ExplicitExecutionCostsEur'),Financing=total(rows,'ReconciledFinancingEur'),
        AdmissionRisk=total(rows,'ReservedRiskAtAdmissionEur'),FillRisk=total(rows,'ReservedRiskAtFillEur'),
        PositiveNet=sum(r['NetEur'] is not None and r['NetEur']>0 for r in rows))

def paired(control,alternative):
    a={r['PositionId']:r for r in control['Details']['Episodes']}
    b={r['PositionId']:r for r in alternative['Details']['Episodes']}
    need(len(a)==len(control['Details']['Episodes']) and len(b)==len(alternative['Details']['Episodes']),'DIAG_EPISODE_IDENTITY')
    common=sorted(a.keys()&b.keys());changed=defaultdict(list)
    for key in common:
        fields=tuple(k for k in ('Units','OpenAt','CloseAt','ExitReason') if a[key][k]!=b[key][k])
        changed[fields].append(key)
    removed=economic([a[k] for k in a.keys()-b.keys()]);added=economic([b[k] for k in b.keys()-a.keys()])
    delta=sum((b[k]['NetEur']-a[k]['NetEur'] for k in common),D(0))
    measured=total(list(b.values()),'NetEur')-total(list(a.values()),'NetEur')
    need(abs(measured-(added['Net']-removed['Net']+delta))<D('1e-22'),'DIAG_NET_RECONCILIATION')
    return dict(Control=economic(list(a.values())),Alternative=economic(list(b.values())),
        Removed=removed,Added=added,Common=len(common),CommonNetDelta=delta,NetDelta=measured,
        CommonChanges=[dict(Fields=list(fields),Count=len(ids),NetDelta=sum((b[k]['NetEur']-a[k]['NetEur'] for k in ids),D(0)))
            for fields,ids in sorted(changed.items())])

def describe(book,start,end):
    rows=[r for r in book['Details']['Episodes'] if start<=r['CloseAt']<end]
    def groups(key):
        by=defaultdict(list)
        for r in rows:by[key(r)].append(r)
        return [dict(Key=list(k) if isinstance(k,tuple) else k,**economic(v)) for k,v in sorted(by.items())]
    brent=[r for r in rows if r['Symbol']=='SpotBrent' and r['Side']==1]
    families=('V33_MULTISCALE_ACTIVITY','M5_FOLLOW','PAV1_LOCAL_TRANSITION')
    sets={f:{r['OpenAt']//3600000 for r in brent if r['Family']==f} for f in families}
    return dict(**economic(rows),Families=groups(lambda r:(r['Family'],r['Symbol'],r['Side'])),
        CloseWeeks=groups(lambda r:r['CloseAt']//604800000),
        BrentLong=dict(**economic(brent),DistinctOpenHours=len({r['OpenAt']//3600000 for r in brent}),
            DistinctOpenDays=len({r['OpenAt']//86400000 for r in brent}),
            PairHourOverlap=[dict(A=a,B=b,Intersection=len(sets[a]&sets[b]),Union=len(sets[a]|sets[b]))
                for i,a in enumerate(families) for b in families[i+1:]],
            ClockInterpretation='Coarse same-hour information/exposure diagnostic; not proof of distinct price moves'))

def evaluate(root,out):
    c=read(root/'control-S1/result.json');o=read(root/'opportunity-S1/result.json');p=read(root/'opportunity-S1/registered-plan.json')
    need(c['Study']=='MONETARY_EARLIER_TRANSITION_SUPPORT_1' and o['Study']=='MONETARY_EARLIER_OPPORTUNITY_SOURCE_1' and
        c['Stress']==o['Stress']==D('.5') and c['Orders']==o['Orders']==0,'DIAG_SOURCE_SCOPE')
    control=next(b for b in c['CommonBooks'] if b['Id']=='SUPPORT_H1_72_NORMALIZED_DIRECT')
    both=next(b for b in o['CommonBooks'] if b['Id']=='BOTH')
    week35=(1787529600000,1788134400000)
    report=dict(Study='OWNER_REGIME_COMPLEMENTARITY_DIAGNOSTIC_1',
        PublicSourceArchives={f.name:sha(f) for f in sorted(root.glob('*.zip'))},
        S1Pair=paired(control,both),FullS1=describe(both,p['SelectionFrom'],p['End']),
        Week35Control=describe(control,*week35),Week35Both=describe(both,*week35),
        Selection=False,NewPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False)
    prefix=read(root/'prefix/summary.json');components={};assets=Counter()
    for f in sorted((root/'prefix').glob('*.residual.json')):
        for pt in read(f)['Residual']:
            for mark in pt['Marks']:
                if mark['EvidenceSha256'] is not None:continue
                assets[mark['RequiredAsset']]+=1
                for component in mark['Components']['Symbols']:
                    for side in component['Sides']:
                        key=(component['Symbol'],pt['At'],side['Side'])
                        value=dict(CalendarValid=component['CalendarValid'],VerifiedClosed=component['VerifiedClosed'],**side)
                        need(key not in components or components[key]==value,'DIAG_COMPONENT_IDENTITY')
                        components[key]=value
    report['MonetaryResidual']=dict(Recovered=prefix['PreviousRecovered']+prefix['AdditionalEquityRecovered'],
        Remaining=prefix['RemainingEquity'],MarkAssets=dict(assets),DistinctComponents=len(components),
        CalendarAbsentComponents=sum(not v['CalendarValid'] for v in components.values()),
        CompleteCoveredPrefixesWithoutCalendar=sum(not v['CalendarValid'] and (v['TickCoveredPrefix'] or v['RegistryCoveredPrefix']) for v in components.values()),
        Components=[dict(Symbol=s,At=t,**v) for (s,t,side),v in sorted(components.items())],
        ExecutableLiquidityCertified=False,ContinuousDrawdownCertified=False)
    write(out,report)
    print('FROZEN_ATTRIBUTION_COMPLETE',len(control['Details']['Episodes']),len(both['Details']['Episodes']))

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('--root',type=Path,required=True);a.add_argument('--output',type=Path,required=True);v=a.parse_args();evaluate(v.root,v.output)
