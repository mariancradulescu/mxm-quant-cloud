"""Reconcile conserved MANAGEMENT chains by content, never by economic outcome.

Aliases address independent workers that legitimately used the same file name.
Native bytes, predecessor hashes, source bindings and custody remain immutable.
Different children of one predecessor are a conflict, not additive evidence.
"""
import copy,json,re
from decimal import Decimal
from .decode import need
from .verified_research_cache import sha

HASH=re.compile(r'[0-9a-f]{64}')
FIXED=('Study','InputSha256','SourcePins','RegistrationSha256','NativeCodeSha256',
    'SourceBinding','RecipientFingerprint','Orders','SourceBrokerRequests','CloudActivated')

def cache_identity(cache):
    return (str(cache['ContextRun']),sorted((r['Name'],r['Bytes'],r['Sha256']) for r in cache['Items']))

def reconcile(journals,states,receipts):
    need(len(journals)>=2 and len(journals)==len(receipts),'REMAINING_FRONTIER_RECEIPTS')
    first=journals[0];rows={};duplicates=0
    for journal in journals:
        need(all(journal[k]==first[k] for k in FIXED) and
            cache_identity(journal['SourceCheckpoint'])==cache_identity(first['SourceCheckpoint']),
            'REMAINING_FRONTIER_COMMON_SOURCE')
        need(len({r['Path'] for r in journal['Files']})==len(journal['Files']),
            'REMAINING_FRONTIER_MANIFEST_PATHS')
        for row in journal['Files']:
            digest=row['RawSha256'];need(HASH.fullmatch(digest) is not None and sha(states/digest)==digest,
                'REMAINING_FRONTIER_EXACT_STATE')
            raw=json.loads((states/digest).read_text(),parse_float=Decimal)
            need(raw['Study']==first['Study'] and raw['InputSha256']==first['InputSha256'] and
                all(raw[k]==v for k,v in first['SourceBinding'].items()) and
                raw['Stage']==row['Stage'] and raw['CostScenario']==row['CostScenario'] and
                raw['Stage'] in ('seeds','branches') and raw['CostScenario'] in ('CENTRAL','ADVERSE') and
                raw['PreviousSha256']==row['PreviousSha256'] and
                raw['SeedSha256']==row['SeedSha256'] and raw['OfferIndex']==(row['OfferIndex'] or 0) and
                raw['Result']['Complete']==row['Complete'] and isinstance(row['Complete'],bool) and
                raw['Orders']==raw['BrokerRequests']==0 and not raw['CloudActivated'] and
                not raw['CurrentDecisionAuthorityTransferQualified'] and not raw['ContinuousDrawdownCertified'],
                'REMAINING_FRONTIER_NATIVE_BINDING')
            if row['Stage']=='seeds':
                need(row['SeedSha256'] is None and row['PilotBook']==raw['Result']['PilotBook'],
                    'REMAINING_FRONTIER_PILOT_MONEY')
                need(row['Status']==('OBSERVATION_COMPLETE' if row['Complete'] else 'OBSERVATION_PREFIX_CONSERVED'),
                    'REMAINING_FRONTIER_PILOT_STATUS')
            else:need(row['Status']==raw['Result']['Status'],'REMAINING_FRONTIER_BRANCH_STATUS')
            if digest in rows:
                prior=rows[digest]
                need(all(prior[k]==row[k] for k in ('Stage','CostScenario','PreviousSha256',
                    'SeedSha256','OfferIndex','Complete')),'REMAINING_FRONTIER_DUPLICATE_IDENTITY')
                duplicates+=1
            else:rows[digest]=copy.deepcopy(row)
    groups={}
    for digest,row in rows.items():
        if row['Stage']=='seeds':key=('seeds',row['CostScenario'])
        else:
            seed=rows.get(row['SeedSha256'])
            need(seed is not None and seed['Stage']=='seeds' and seed['CostScenario']==row['CostScenario'] and
                isinstance(row['OfferIndex'],int) and row['OfferIndex']>=0,'REMAINING_FRONTIER_BRANCH_SEED')
            native=json.loads((states/seed['RawSha256']).read_text(),parse_float=Decimal)
            need(row['OfferIndex']<len(native['Result']['Offers']),'REMAINING_FRONTIER_BRANCH_OFFER')
            key=('branches',row['CostScenario'],row['SeedSha256'],row['OfferIndex'])
        groups.setdefault(key,{})[digest]=row
    ordered=[];heads={}
    for key,items in sorted(groups.items()):
        children={}
        for digest,row in items.items():
            parent=row['PreviousSha256']
            need(parent is None or parent in items,'REMAINING_FRONTIER_ORPHAN_OR_CROSS_DOMAIN')
            need(parent not in children,'REMAINING_FRONTIER_DIVERGENT_CONTINUATION')
            if parent is not None:need(not items[parent]['Complete'],'REMAINING_FRONTIER_AFTER_COMPLETE')
            children[parent]=digest
        need(None in children,'REMAINING_FRONTIER_NO_ROOT')
        seen=set();current=children[None]
        while True:
            need(current not in seen,'REMAINING_FRONTIER_CYCLE');seen.add(current)
            ordered.append(items[current])
            if current not in children:break
            current=children[current]
        need(len(seen)==len(items),'REMAINING_FRONTIER_DISCONNECTED_CHAIN');heads[key]=current
    # A manifest may contain an older head, but may not invent one or claim
    # completion inconsistent with the exact native state it designates.
    for journal in journals:
        by={r['Path']:r for r in journal['Files']}
        for cost,path in journal['SeedHeads'].items():
            row=by[path];need(row['Stage']=='seeds' and row['CostScenario']==cost and
                journal['SeedGenerationComplete'][cost]==row['Complete'],'REMAINING_FRONTIER_DECLARED_SEED_HEAD')
            same=[r for r in by.values() if r['Stage']=='seeds' and r['CostScenario']==cost]
            need(not any(r['PreviousSha256']==row['RawSha256'] for r in same),
                'REMAINING_FRONTIER_STALE_LOCAL_SEED_HEAD')
        for key,path in journal['BranchHeads'].items():
            row=by[path];need(row['Stage']=='branches' and key==row['SeedSha256']+'/'+str(row['OfferIndex']),
                'REMAINING_FRONTIER_DECLARED_BRANCH_HEAD')
            need(not any(r['PreviousSha256']==row['RawSha256'] for r in by.values()),
                'REMAINING_FRONTIER_STALE_LOCAL_BRANCH_HEAD')
        for row in by.values():
            key=row['CostScenario'] if row['Stage']=='seeds' else row['SeedSha256']+'/'+str(row['OfferIndex'])
            need(key in journal['SeedHeads' if row['Stage']=='seeds' else 'BranchHeads'],
                'REMAINING_FRONTIER_UNDECLARED_CHAIN')
    # Topological order within each domain is sufficient; seeds are restored
    # before branches. Canonical aliases avoid collisions without reserializing.
    rank={r['RawSha256']:i for i,r in enumerate(ordered)}
    ordered.sort(key=lambda r:(r['Stage']!='seeds',r['CostScenario'],
        r['SeedSha256'] or '',r['OfferIndex'] or 0,rank[r['RawSha256']]))
    merged=copy.deepcopy(first);merged.update(Files=[],SeedHeads={},BranchHeads={},SeedGenerationComplete={})
    aliases={}
    for i,row in enumerate(ordered):
        row.setdefault('OriginalPath',row['Path'])
        row['Path']=f"{'seed' if row['Stage']=='seeds' else 'branch'}-{row['CostScenario']}-{i:06d}.json"
        aliases[row['RawSha256']]=row['Path'];merged['Files'].append(row)
    for key,digest in heads.items():
        if key[0]=='seeds':
            merged['SeedHeads'][key[1]]=aliases[digest]
            merged['SeedGenerationComplete'][key[1]]=rows[digest]['Complete']
        else:merged['BranchHeads'][key[2]+'/'+str(key[3])]=aliases[digest]
    merged['FrontierReconciliation']=dict(Receipts=receipts,InputManifestCount=len(journals),
        InputStateReferences=sum(len(j['Files']) for j in journals),ExactDuplicateReferences=duplicates,
        UniqueNativeStates=len(rows),PilotChains=len(merged['SeedHeads']),BranchChains=len(merged['BranchHeads']),
        DivergentContinuationsAccepted=0,NativeBytesChanged=0,CapitalResets=0,CounterfactualProfitsSummed=False,
        NativeDecisionAuthorityTransferQualified=False,EntirePopulationCompleteAsserted=False)
    return merged
