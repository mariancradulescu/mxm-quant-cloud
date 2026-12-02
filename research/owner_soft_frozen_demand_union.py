"""Extend the frozen demand union by the six SOFT portfolios.
Raw symbol-clock overlap is not monetary identity: preserve source and book scope.
Never re-execute a policy or request broker data.
"""
import argparse
from pathlib import Path
from collections import defaultdict, Counter
from decimal import Decimal as D
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_regime_frozen_demand_union import inventory

STUDY='OWNER_SOFT_FROZEN_DEMAND_UNION_1'
PARENT=(15649681240,46962212910,'10611013166590d371aab89786fe98c7e96c6dda761edfbf24dd1c175d0714ea')
RUN=46960305958
PINS=((15647683678,'01a2c2850a14bf42b2e6d210980f464f92556d203b73876d9e3b22d2b7aab94c'),
      (15648309487,'2f2022c4240bc1e130e83b99a7c45c346042effc8df61848116d1da536112249'),
      (15648369243,'1089505083e77254a90152da08a922cb5fcfb7ca1ff1027370a3dc0a5fff1ff6'))
SOURCE='01fc2662902abed911c232e668f4355acdb06d570cf1bc7f484817b50e2bfa0d'
PROTOCOL='1b2054124df3306e551c3d052f898a64e8cb380507b637c752ae0ad1b2e1f1c2'
ORIGINAL='a3bc3a335d35484a2ee77d0d11e703a181cf2576c5e3c30f46426a0aec9e3119'
REGISTRY='70b9584c73efa7ddad357a42346287356074c6c341c02e9642a8ae79575a007f'

def run(work,out):
    work.mkdir(parents=True,exist_ok=False);out.mkdir(parents=True,exist_ok=False)
    verified_download(*PARENT,work/'parent')
    old=read(work/'parent/demands.json');s=read(work/'parent/summary.json')
    need(s['DemandSha256']==sha(work/'parent/demands.json') and
         s['RawUnknownPoints']==104990 and s['DistinctUnknownClocks']==8752 and s['DistinctHeldSymbolClocks']==30516 and
         s['FundingCeilingUnknownPoints']==0 and s['Orders']==0 and not s['CloudActivated'],'SOFT_UNION_PARENT')
    old_keys={(x['Symbol'],x['At']) for x in old['CandidateHeldMarks']}
    old_clocks={t for _,t in old_keys}
    need(len(old_keys)==30516 and len(old_clocks)==8752,'SOFT_UNION_PARENT_CLOCKS')
    rows=defaultdict(set);sides=defaultdict(set);explicit=defaultdict(set);clocks=set();books=[];proof=[]
    funding=Counter()
    for stress,(aid,digest) in enumerate(PINS):
        f=work/f'S{stress}';verified_download(aid,RUN,digest,f)
        d=read(f/'result.json');r=read(f/'scenario-receipt.json');p=read(f/'source-receipt.json')
        need(d['Study']==r['Study']==p['Study']=='MONETARY_EARLIER_SOFT_REGIME_1' and
            d['SourceSha256']==r['SourceSha256']==p['SourceSha256']==SOURCE and
            d['ProtocolSha256']==r['ProtocolSha256']==p['ProtocolSha256']==PROTOCOL==sha(f/'registered-plan.json') and
            r['ResultSha256']==sha(f/'result.json') and d['Stress']==D(stress)/2 and r['Cost']==stress and
            p['Proof']['OriginalSourceSha256']==ORIGINAL and p['Proof']['RegistrySha256']==REGISTRY and
            d['Orders']==r['Orders']==0 and not d['CloudActivated'] and not r['CloudActivated'],'SOFT_UNION_ARCHIVE')
        gaps={(x['Symbol'],t) for x in read(f/'holding-valuation-gaps.json') for t in x['Clocks']}
        cohort=[b for b in d['CommonBooks'] if not b['Id'].startswith('CASH')]
        need({b['Id'] for b in cohort}=={'SOFT_FAST','SOFT_ALL'} and len(cohort)==2,'SOFT_UNION_BOOKS')
        for b in cohort:
            key=f'S{stress}/'+b['Id'];points=inventory(b);refs=0
            for at,held,unknown in points:
                clocks.add(at)
                if unknown is not None and unknown>0:funding[key]+=1
                for symbol,side in held:
                    k=symbol,at;rows[k].add(key);sides[k].add(side)
                    if k in gaps:explicit[k].add(key)
                refs+=len(held)
            books.append(dict(Book=key,UnknownPoints=len(points),HeldMarkReferences=refs,
                FundingCeilingUnknownPoints=funding[key],EventChainHash=b['Result']['EventChainHash']))
        proof.append(dict(Artifact=aid,ArchiveSha256=digest,ResultSha256=r['ResultSha256']))
    need(len(books)==6 and sum(b['UnknownPoints'] for b in books)==25396,'SOFT_UNION_RAW_TOTAL')
    keys=set(rows);overlap=keys&old_keys
    write(out/'demands.json',dict(Study=STUDY,SoftSourceSha256=SOURCE,SoftProtocolSha256=PROTOCOL,
        SoftOriginalSourceSha256=ORIGINAL,SoftFundingRegistrySha256=REGISTRY,
        PriorSourceSha256=old['SourceSha256'],PriorProtocolSha256=old['ProtocolSha256'],
        SoftCandidateHeldMarks=[dict(Symbol=n,At=t,Books=sorted(v),PositionSides=sorted(sides[n,t]),
            ExplicitGapBooks=sorted(explicit.get((n,t),())),PriorRawSymbolClock=(n,t) in overlap)
            for (n,t),v in sorted(rows.items())],
        PriorDemandSha256=s['DemandSha256'],CrossDomainMonetaryReuseCertified=False,
        RawSymbolClockOverlapOnly=True,Orders=0,CloudActivated=False))
    result=dict(Study=STUDY,Parent=list(PARENT),Proof=proof,Books=books,SoftRawUnknownPoints=25396,
        PriorRawUnknownPoints=104990,CombinedRawUnknownPoints=130386,
        SoftDistinctUnknownClocks=len(clocks),CombinedDistinctUnknownClocks=len(clocks|old_clocks),
        SoftHeldMarkReferences=sum(b['HeldMarkReferences'] for b in books),
        SoftDistinctSymbolClocks=len(keys),RawSymbolClockOverlap=len(overlap),
        CombinedRawSymbolClocks=len(keys|old_keys),SoftExplicitGapSymbolClocks=len(explicit),
        SeparateDomainSymbolClockCount=len(keys)+len(old_keys),FundingCeilingUnknownPoints=sum(funding.values()),
        DemandSha256=sha(out/'demands.json'),RecoveredEquityPoints=0,SourceBrokerRequests=0,
        OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False,IndependentConfirmation=False)
    write(out/'summary.json',result)
    need(read(out/'summary.json')==result and sha(out/'demands.json')==result['DemandSha256'],'SOFT_UNION_READBACK')
    print('SOFT_UNION_COMPLETE',len(clocks),len(clocks|old_clocks),len(keys),len(overlap),len(keys|old_keys),flush=True)

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('--work',type=Path,required=True);a.add_argument('--out',type=Path,required=True)
    v=a.parse_args();run(v.work,v.out)
