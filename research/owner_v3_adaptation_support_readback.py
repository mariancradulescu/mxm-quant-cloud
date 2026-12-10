"""Read original sealed adaptive receipts; no policy rerun, refit, or new labels."""
import argparse,collections,json,os,zipfile
from pathlib import Path
from . import owner_v3_joint_economic_readback as original
from . import owner_v3_current_residual as residual
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody import unseal_new
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
from .owner_original_readback_authority import authority
REG=Path('ops/v3-adaptation-support-readback-20261210.json')
PINS=json.loads("{\"Study\":\"OWNER_V3_ADAPTATION_SUPPORT_READBACK_1\",\"Originals\":{\"paired\":{\"Study\":\"OWNER_V3_PAIRED_REGIME_CIPHERTEXT_CUSTODY_1\",\"Run\":48561829770,\"Revision\":\"31d2a7e3eb739ca8ccbb5d0f68f2ae70f2825832\",\"PublicArtifact\":16414525733,\"PublicSha\":\"a8403d30d857916a1ebd9c6615179e542681c10f88f2888f532b8cccf574ef3c\",\"SealedArtifact\":16414771046,\"ArchiveBytes\":49210637,\"ArchiveSha\":\"4efd93d4d90064be2fb628c1a492683491ccc35f87b7441c82d839d1c239a2a3\",\"SealedSha\":\"999d9a12a61987cfd1f94cbc89447cffef141f7f64bd278663c4fba029eb97fc\",\"RawSha\":\"2bc822f91c88bb4712f90faa1c5c562dcd6438537e4243b3f2e7dca24102618f\",\"PolicyEvaluations\":0,\"Orders\":0,\"CloudActivated\":false},\"frontier\":{\"Study\":\"OWNER_V3_FRONTIER_REGIME_CIPHERTEXT_CUSTODY_1\",\"Run\":48565481660,\"Revision\":\"7865f182cbbc8770471662f10b320d5373a7579a\",\"PublicArtifact\":16414988150,\"PublicSha\":\"25329d5ce7b379c4b1024eb0f28b9643ef3d0cdcaeca4c7d2c084efa4612cee5\",\"SealedArtifact\":16416535963,\"ArchiveBytes\":33436744,\"ArchiveSha\":\"d53a2c777fb3c68b148b04d6fe3ef5405d7f6e406aa526f0719f2c9c2482901f\",\"SealedSha\":\"18ddc15072632d63e0ae8d9cdfeb11f377334e0199616f905b99f114e65179e2\",\"RawSha\":\"fa38e05cf693714283f300e9794b2459702c59fba530252c13d3b80703b7ad83\",\"PolicyEvaluations\":0,\"Orders\":0,\"CloudActivated\":false}},\"PolicyEvaluations\":0,\"SourceBrokerRequests\":0,\"Orders\":0,\"CloudActivated\":false}")
OUT=Path('v3-adaptation-support-public')
def check():
    need(read(REG)==PINS,'ADAPTATION_SUPPORT_REGISTRATION')
    return PINS['Originals']
def prepare(work):
    pins=check();authority();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    for study,p in pins.items():
        d=work/study;d.mkdir(mode=0o700)
        verified_download(p['PublicArtifact'],p['Run'],p['PublicSha'],d/'public')
        s=read(d/'public/summary.json')
        need(s['Run']==str(p['Run']) and s['Revision']==p['Revision'] and s['RawBooksSha256']==p['RawSha'] and
            s['SealedBooksSha256']==p['SealedSha'] and s['Orders']==0 and not s['CloudActivated'] and
            all(c['DeltaNET']==c['DeltaBRUT']==0 for x in s['Reports'] for c in x['Comparisons']),
            'ADAPTATION_SUPPORT_ORIGINAL_RECEIPT')
        cipher=original.download(d/'archive.zip',p,f'{study}-regime-books.sealed')
        raw=unseal_new(cipher,key,str(p['Run']))
        need(original.digest(raw)==p['RawSha'],'ADAPTATION_SUPPORT_RAW_SHA')
        (d/'raw.zip').write_bytes(raw);del raw,cipher
def shards(z,source,kind):
    rows=[];names=set()
    for part in original.load(z,f'{source}/{kind}-index.json'):
        name=part['File'];need(name not in names and '/' not in name,'ADAPTATION_SUPPORT_SHARD_ROSTER')
        names.add(name);a=original.load(z,f'{source}/{name}',part['Sha256'])
        need(len(a)==part['Rows'],'ADAPTATION_SUPPORT_SHARD_COUNT');rows.extend(a)
    return rows
def modelkey(x):return tuple(x[k] for k in ('Symbol','H','At','Model','Side','Risk','Target','Role'))
def physical(x):return tuple(x[k] for k in ('Symbol','H','At','Side','Risk','Target'))
def actual(x):return all(x[k] is not None for k in ('ActualGross','ActualNet','ActualAvailableAt'))
def counts(rows,key):return dict(collections.Counter(str(key(x)) for x in rows))
def stats(rows):
    return dict(Count=len(rows),Physical=len({physical(x) for x in rows}),OriginDays=len({x['At']//86400000 for x in rows}),
        BySide=counts(rows,lambda x:x['Side']),ByModel=counts(rows,lambda x:x['Model']))
def population(z,name):
    labels=[x['Original'] for x in shards(z,name,'calibration')]
    offers=shards(z,name,'forecast-offer-identity')
    keyed={modelkey(x):x for x in labels}
    need(len(keyed)==len(labels) and len({modelkey(x) for x in offers})==len(offers) and set(keyed)=={modelkey(x) for x in offers},
        'ADAPTATION_SUPPORT_FORECAST_ROSTER')
    known=[x for x in labels if actual(x)]
    need(all(x['ActualAvailableAt']>x['At'] for x in known) and all(x['Forecast']['LatestAvailableAt']<x['At'] for x in labels),
        'ADAPTATION_SUPPORT_CAUSAL_CLOCKS')
    retained=[x for x in offers if x['RetainedForExpertRanking']]
    need(all(x['RetainedForExpertRanking']==(x['Selected'] and x['PositiveGross']) for x in offers),'ADAPTATION_SUPPORT_GATE_BINDING')
    groups=collections.defaultdict(list)
    for x in known:groups[(x['Symbol'],x['H'],x['At'],x['Side'],x['Role'])].append(x)
    geometry_conflict=sum(len({(x['Risk'],x['Target'],x['Forecast']['TargetKey']) for x in a})>1 for a in groups.values())
    physical_groups=collections.defaultdict(list)
    for x in known:physical_groups[physical(x)].append(x)
    outcome_conflict=sum(len({(x['ActualAvailableAt'],x['ActualGross'],x['ActualNet']) for x in a})>1 for a in physical_groups.values())
    out=dict(Frozen=stats(labels),KnownOutcome=stats(known),Selected=stats([x for x in offers if x['Selected']]),
        PositiveGross=stats([x for x in offers if x['PositiveGross']]),RetainedForExpertRanking=stats(retained),
        SelectionStatus=counts(offers,lambda x:x['SelectionStatus']),KnownButNotRetained=stats([keyed[modelkey(x)] for x in offers if not x['RetainedForExpertRanking'] and actual(keyed[modelkey(x)])]),
        KnownSideRoleOriginGroups=len(groups),SideRoleOriginGroupsWithMultipleGeometries=geometry_conflict,
        KnownPhysicalGroups=len(physical_groups),PhysicalGroupsWithDifferentOutcomeOrAvailability=outcome_conflict,
        FrozenRosterIsNotAllReconstructibleOpportunities=True,ConflictCandidatesAreNotDecisionSpecificConflicts=True)
    return out,offers
def frontier(z,report,offers):
    name=report['Source'];rows=shards(z,name,'frontier-regime')
    need(len(rows)==report['PhysicalOffers'] and len({physical(x) for x in rows})==len(rows) and
        {physical(x) for x in rows}=={physical(x) for x in offers if x['RetainedForExpertRanking']},'ADAPTATION_FRONTIER_EXACT_ROSTER')
    a=[x['Adjustment'] for x in rows]
    need(all(x['Status']=='RECENT_OR_EXTENDED_MATURE_SUPPORT_INSUFFICIENT' and x['Delta']==0 for x in a) and
        all(x['Adjustment']['LatestAvailableAt'] is None or x['Adjustment']['LatestAvailableAt']<x['At'] for x in rows),'ADAPTATION_FRONTIER_ORIGINAL_STATUS')
    return dict(Offers=len(a),Status=counts(a,lambda x:x['Status']),RecentRows=counts(a,lambda x:x['RecentRows']),
        RecentDays=counts(a,lambda x:x['RecentDays']),ExtendedRows=counts(a,lambda x:x['ExtendedRows']),
        ExtendedDays=counts(a,lambda x:x['ExtendedDays']),ConflictOrigins=counts(a,lambda x:x['Conflicts']),
        TransferredRows=counts(a,lambda x:x['TransferredRows']),
        JointFailurePattern=counts(a,lambda x:'/'.join(k for k,failed in [('recent_rows',x['RecentRows']<24),('recent_days',x['RecentDays']<5),
             ('extended_rows',x['ExtendedRows']<24),('extended_days',x['ExtendedDays']<5)] if failed)),
        UniquePolicyIdentities=len({x['PolicyIdentity'] for x in rows}))
def paired(z,report):
    rows=original.load(z,report['Source']+'/paired-regime.json')
    v=[c['Verdict'] for x in rows for c in x['Comparisons']]
    need(len(rows)==report['ChampionOffers'] and len(v)==report['MatchedComparisons'] and not any(x['Switched'] for x in rows) and
        not any(x['Switch'] for x in v),'ADAPTATION_PAIRED_ORIGINAL_ROSTER')
    return dict(Offers=len(rows),Comparisons=len(v),Status=counts(v,lambda x:x['Status']),
        ConflictingOrigins=counts(v,lambda x:x['ConflictingOrigins']),
        NoComparisonOffers=sum(not x['Comparisons'] for x in rows),
        MissingVerdictSupportCountsAreNotMeasuredZero=True)
def evaluate(work):
    pins=check();need(not any(os.environ.get(k) for k in (*residual.DENIED,'GH_TOKEN','R3_CUSTODY_PRIVATE_KEY_PEM')),'ADAPTATION_SUPPORT_CREDENTIAL_FREE')
    out=[]
    for study,p in pins.items():
        d=work/study;need(sha(d/'raw.zip')==p['RawSha'],'ADAPTATION_SUPPORT_LOCAL_RAW_HASH')
        s=read(d/'public/summary.json')
        with zipfile.ZipFile(d/'raw.zip') as z:
            need(len(z.namelist())==len(set(z.namelist())) and z.testzip() is None,'ADAPTATION_SUPPORT_RAW_CRC')
            for report in s['Reports']:
                pop,offers=population(z,report['Source'])
                out.append(dict(Study=study,Source=report['Source'],Population=pop,
                    Support=frontier(z,report,offers) if study=='frontier' else paired(z,report)))
    OUT.mkdir(exist_ok=True)
    write(OUT/'readback.json',dict(Study=PINS['Study'],Originals={k:dict(Run=v['Run'],RawSha=v['RawSha']) for k,v in pins.items()},
        Reports=out,PolicyEvaluations=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False,
        CausalComponentAttributionCertified=False,Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA']))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args()
    if v.stage=='check':check()
    else:globals()[v.stage](v.work)
