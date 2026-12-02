"""Frozen equity demand union; never equates missing marks with missing cash.
Only public, SHA-pinned archived outputs. No broker requests or policy replay.
"""
from collections import defaultdict, Counter
from pathlib import Path
import argparse
from decimal import Decimal as D
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download

STUDY='OWNER_REGIME_FROZEN_DEMAND_UNION_1'
RUN=46897760839
PINS=((15615648401,'88b778d052fa0ac1297ea4b5382391ea3979f34fdd8e0aab129ec692f20fae22'),
      (15615146899,'8e1b818dd36eb21125b02cb87c557ce80edb4d57a6ceaeae788376d72b432f4c'),
      (15611953816,'f25fee91b12329cdc73436f73eb22ce8e04e4753d927878094b3427f775b62c5'))
OLD=(15618117975,46904009831,'c541b6e3680a87052c1207698f1111217a5143df3ba45e7012f7f713d1c728cf')
SOURCE='a556a8180f2d6cc6a151627843a93814818c0182e1dfff373648f52da8adb4b2'
PROTOCOL='9d02cf5a08493e5393d4a2535f4b0a1c0cebe6a077e970a507b28688fcb20a17'

def inventory(book):
    r=book['Result'];d=book['Details']
    episodes={x['PositionId']:x for x in d['Episodes']}
    admissions={x['PositionId']:x for x in d['Admissions']}
    need(len(episodes)==len(d['Episodes'])==r['Closed'] and
         len(admissions)==len(d['Admissions']) and set(episodes)<=set(admissions) and
         r['OpenPositions']==r['PendingIntents']==0,'UNION_FROZEN_IDENTITY')
    filled=[]
    for pid,a in admissions.items():
        if a['FillAt'] is None:
            need(pid not in episodes,'UNION_UNFILLED_EPISODE')
            continue
        need(pid in episodes,'UNION_FLAT_TERMINAL_EPISODE')
        e=episodes[pid]
        need(a['Symbol']==e['Symbol'] and a['Side']==e['Side'] and
             a['DecisionAt']<=a['FillAt']==e['OpenAt']<=e['CloseAt'],'UNION_EPISODE_BINDING')
        filled.append((a['FillAt'],e['CloseAt'],pid,a['Symbol'],a['Side']))
    opens=sorted(filled);closes=sorted(filled,key=lambda x:(x[1],x[2]))
    active={};i=j=0;last=None;points=[]
    for p in d['EquityPath']:
        at=p['At']
        need(last is None or last<at,'UNION_CLOCK_ORDER')
        last=at
        while i<len(opens) and opens[i][0]<=at:
            x=opens[i];active[x[2]]=x;i+=1
        while j<len(closes) and closes[j][1]<=at:
            active.pop(closes[j][2],None);j+=1
        need(len(active)==p['Held'],'UNION_HELD_COUNT')
        if p['EquityEur'] is None:
            points.append((at,tuple(sorted((x[3],x[4]) for x in active.values())),p.get('FundingWindowsWithoutCeiling')))
    need(len(points)==r['UnknownEquityClocks'],'UNION_UNKNOWN_COUNT')
    return points

def run(work,out):
    work.mkdir(parents=True,exist_ok=False);out.mkdir(parents=True,exist_ok=False)
    clocks=defaultdict(set);marks=defaultdict(set);funding=Counter();books=[];proof=[];explicit=defaultdict(set)
    for scenario,(aid,digest) in enumerate(PINS):
        folder=work/f'S{scenario}';verified_download(aid,RUN,digest,folder)
        d=read(folder/'result.json');receipt=read(folder/'scenario-receipt.json')
        need(d['Study']=='MONETARY_EARLIER_REGIME_COMPLEMENTARITY_1' and d['Stress']==D(scenario)/2 and
             d['SourceSha256']==SOURCE and d['ProtocolSha256']==PROTOCOL==sha(folder/'registered-plan.json') and
             receipt['ResultSha256']==sha(folder/'result.json') and d['Orders']==0 and not d['CloudActivated'],
             'UNION_ARCHIVE_BINDING')
        gaps={(x['Symbol'],t) for x in read(folder/'holding-valuation-gaps.json') for t in x['Clocks']}
        cohort=[b for b in d['CommonBooks'] if not b['Id'].startswith('CASH')]
        need(len(cohort)==7,'UNION_BOOK_COUNT')
        for b in cohort:
            key=f'S{scenario}/'+b['Id'];points=inventory(b);n=0
            for at,held,unknown in points:
                clocks[at].add(key)
                if unknown is not None and unknown>0:funding[key]+=1
                for symbol,side in held:
                    marks[symbol,at].add(key)
                    if (symbol,at) in gaps:explicit[symbol,at].add(key)
                n+=len(held)
            books.append(dict(Book=key,UnknownPoints=len(points),HeldMarkReferences=n,
                FundingCeilingUnknownPoints=funding[key],EventChainHash=b['Result']['EventChainHash']))
        proof.append(dict(Scenario=scenario,Artifact=aid,ArchiveSha256=digest,ResultSha256=sha(folder/'result.json')))
    need(len(books)==21 and sum(b['UnknownPoints'] for b in books)==104990,'UNION_RAW_TOTAL')
    old=work/'old';verified_download(*OLD,old)
    s=read(old/'summary.json')
    need(s['RemainingEquity']==24 and s['Orders']==s['OriginalPoliciesReplayed']==0 and
         s['FundingCeilingUnknownPoints']==0 and not s['CloudActivated'],'UNION_OLD_BINDING')
    old_clocks=Counter();old_components={}
    for f in sorted(old.glob('*.residual.json')):
        for p in read(f)['Residual']:
            old_clocks[p['At']]+=1
            for mark in p['Marks']:
                if mark['EvidenceSha256'] is not None:continue
                need(mark['RequiredAsset']=='USD','UNION_OLD_REQUIRED_ASSET')
                for component in mark['Components']['Symbols']:
                    for side in component['Sides']:
                        k=(component['Symbol'],p['At'],side['Side'])
                        value=dict(CalendarValid=component['CalendarValid'],VerifiedClosed=component['VerifiedClosed'],**side)
                        need(k not in old_components or old_components[k]==value,'UNION_OLD_COMPONENT_CONFLICT')
                        old_components[k]=value
    need(sum(old_clocks.values())==24 and len(old_clocks)==2 and len(old_components)==8,'UNION_OLD_RESIDUAL_SCOPE')
    write(out/'demands.json',dict(Study=STUDY,SourceSha256=SOURCE,ProtocolSha256=PROTOCOL,
        CandidateHeldMarks=[dict(Symbol=s,At=t,Books=sorted(v),ExplicitGapBooks=sorted(explicit.get((s,t),())))
                            for (s,t),v in sorted(marks.items())],
        OldResidualComponents=[dict(Symbol=s,At=t,**v) for (s,t,side),v in sorted(old_components.items())],
        CandidateMarksNotCertifiedMissing=True,SeparateSourceDomains=True,Orders=0,CloudActivated=False))
    write(out/'summary.json',dict(Study=STUDY,Proof=proof,OldResidualArchive=OLD,Books=books,
        RawUnknownPoints=sum(b['UnknownPoints'] for b in books),DistinctUnknownClocks=len(clocks),
        RawHeldMarkReferences=sum(b['HeldMarkReferences'] for b in books),DistinctHeldSymbolClocks=len(marks),
        DistinctExplicitGapSymbolClocks=len(explicit),FundingCeilingUnknownPoints=sum(funding.values()),
        OldResidualClocks={str(t):n for t,n in sorted(old_clocks.items())},OldDistinctComponents=len(old_components),
        DemandSha256=sha(out/'demands.json'),RecoveredEquityPoints=0,OriginalPoliciesReplayed=0,
        SourceBrokerRequests=0,ExecutableLiquidityCertified=False,ContinuousDrawdownCertified=False,
        Orders=0,CloudActivated=False,IndependentConfirmation=False))
    summary=read(out/'summary.json')
    need(summary['DemandSha256']==sha(out/'demands.json') and read(out/'demands.json')['Study']==STUDY,
         'UNION_SERIALIZATION_READBACK')
    print('FROZEN_DEMAND_UNION_COMPLETE',len(clocks),len(marks),len(explicit),flush=True)

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('--work',type=Path,required=True);a.add_argument('--out',type=Path,required=True)
    v=a.parse_args();run(v.work,v.out)
