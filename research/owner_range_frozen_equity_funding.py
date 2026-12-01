"""Immutable RANGE equity and new-study funding recovery; no policy replay."""
import argparse,gc,gzip,json,os,subprocess
from pathlib import Path
from decimal import Decimal as D
from collections import defaultdict
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .custody import unseal_new
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_estate_staged_recovery as staged
from . import owner_estate_monetary_competition as estate
from . import owner_estate_frozen_recovery as frozen
from .owner_pav1_market_time import REPLAY
from .owner_durable_trajectory_calibration import PINS,SOURCE
RANGE_RUN=46531156613
RANGE_PUBLIC=[(15432102435,'7f4fcf4fa7cef3c7124c98e4cc96c06260a0ca260d8c7cf129bd5533ea91ec8e'),
    (15431653689,'55f94e838c562f24d2052755d92789e837b72ddb22a4d7740a1c3e2ff5bb1abc'),
    (15433390281,'845624423f2f131e7322f007a6fc7f071704c362116c7bb2bed5180cb993007d')]
RANGE_PROTECTED=[(15431618520,'4c6eaf40154b2c727fc42d16aed9a14549fbdec663c5791bfa3145f9a6969cb7'),
    (15431683597,'856e27f65f758c967197e82c11ab8f5ca5d55d0c53febb556bb2b3a62726374b'),
    (15433120670,'a109b660e91601726c5e5d63b63ee8b18dce4b28b6df67f7d702a488e8823c84')]
REG=Path('research/range_frozen_equity_funding_1.json')
OUT=Path('range-frozen-equity-funding-public')
BASE_REGISTRY='41528a208fa402ce05a3277de4ccc485ed0ffb786ec456e591022ab2692111dc'
EXTENDED='f90e5fca1dbc43dfdc859f8e0f18239c42f86e96ed4521db39321e47f653741a'
WANTED={'RANGE_ORTHOGONAL_FILTER_61','RANGE_LOCAL_AMPLITUDE_61','RANGE_PEER_AMPLITUDE_61'}
def check():
    p=read(REG);frozen.check()
    need(p['Study']=='OWNER_RANGE_FROZEN_EQUITY_FUNDING_1' and p['SourceSha256']==SOURCE and
         p['OriginalRegistrySha256']==BASE_REGISTRY and p['ExtendedRegistrySha256']==EXTENDED and
         p['RangeRun']==RANGE_RUN and p['RangeBooks']==9 and p['FundingReportCount']==9 and
         p['OriginalPoliciesReplayed']==p['SourceBrokerRequests']==p['Orders']==0 and
         not p['CloudActivated'] and not p['IndependentConfirmation'],'RANGE_FROZEN_REGISTRATION')
    return p
def restore(work):
    root,receipt=staged.restore_source(work/'source')
    need(receipt['SourceSha256']==SOURCE,'RANGE_FROZEN_SOURCE')
    base=estate.risk.restore_registry(work,estate.check());need(sha(base)==BASE_REGISTRY,'RANGE_FROZEN_BASE_REGISTRY')
    verified_download(*frozen.REPORT,work/'prior');proof=read(work/'prior/registry-receipt.json')
    ext=work/'extension';ext.mkdir();registry=frozen.registry(ext,base,proof)
    need(sha(registry)==EXTENDED,'RANGE_FROZEN_EXTENDED_REGISTRY')
    return root,registry
def download_report(work,aid,run,digest,study,s):
    verified_download(aid,run,digest,work);path=work/'result.json';raw=read(path)
    need(raw['Study']==study and raw['SourceSha256']==SOURCE and raw['ProtocolSha256']==sha(work/'registered-plan.json') and
        raw['Stress']==D(s)/2 and raw['Orders']==0 and not raw['CloudActivated'] and not raw['IndependentConfirmationCertified'],
        'RANGE_FROZEN_REPORT')
    return path,raw
def terminal_paths(folder,pub,key,source,protocol,work):
    need(sha(folder/'manifest.sealed')==pub['ManifestCipherSha256'],'RANGE_FROZEN_MANIFEST_SHA')
    m=json.loads(gzip.decompress(unseal_new((folder/'manifest.sealed').read_bytes(),key,str(RANGE_RUN))))
    need(m=={k:v for k,v in pub.items() if k!='ManifestCipherSha256'} and m['RunId']==str(RANGE_RUN) and
         m['SourceSha256']==source and m['ProtocolSha256']==protocol and m['Complete'] and m['Orders']==0 and not m['CloudActivated'] and
         len(m['Files'])==m['ExpectedFiles']==len({x['Path'] for x in m['Files']}),'RANGE_FROZEN_MANIFEST_BINDING')
    files={x['Path']:x for x in m['Files']};work.mkdir()
    for name in sorted(WANTED):
        keypath='checkpoints/TERMINAL/'+name+'.json'
        need(keypath in files,'RANGE_FROZEN_TERMINAL_CHECKPOINT')
        dest=work/(name+'.json');frozen.decrypt_file(files[keypath],folder,dest,key,str(RANGE_RUN))
        yield dest,files[keypath]['Sha256']
def evaluate(work):
    check();root,registry=restore(work);OUT.mkdir()
    source=root/'source.json';tape=root/'verified-protection'
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    env=dict(os.environ,MXM_ECONOMIC_COMPOSE_HELD_SIDES='1',MXM_ECONOMIC_COVERED_SIDE_MARKS='1',
        MXM_ECONOMIC_ALTERNATE_HELD_FX='1',MXM_ECONOMIC_COMPACT_REGISTRY='1',MXM_ECONOMIC_STREAM_REGISTRY='1',
        MXM_ECONOMIC_MAPPED_PROTECTION='1',MXM_ECONOMIC_COMPACT_CLOCK_INDEX='1')
    reports=[];results=[];demands=defaultdict(set)
    for s,(aid,digest) in enumerate(RANGE_PUBLIC):
        folder=work/f'range-{s}';report,raw=download_report(folder,aid,RANGE_RUN,digest,'MONETARY_RANGE_SOURCE_GEOMETRY_1',s)
        reports.append(str(report));books={b['Id']:b for b in raw['CommonBooks'] if not b['Id'].startswith('CASH')}
        need(set(books)==WANTED,'RANGE_FROZEN_BOOK_SET')
        for g in read(folder/'holding-valuation-gaps.json'):
            for at in g['Clocks']:demands[g['Symbol'],at].add('RANGE')
        pa,ph=RANGE_PROTECTED[s];cipher=work/f'range-cipher-{s}'
        verified_download(pa,RANGE_RUN,ph,cipher)
        pub=read(cipher/'checkpoint-receipt.json')
        for path,h in terminal_paths(cipher,pub,key,SOURCE,raw['ProtocolSha256'],work/f'range-books-{s}'):
            out=OUT/f'S{s}-{path.stem}-equity.json'
            subprocess.run(['dotnet',REPLAY,'--owner-frozen-held-equity',str(source),str(tape),str(registry),
                str(path),str(report),path.stem,str(out)],env=env,check=True)
            v=read(out);b=books[path.stem]['Result']
            need(v['CheckpointSha256']==h==sha(path) and v['OriginalReportSha256']==sha(report) and v['RegistrySha256']==EXTENDED and
                v['EventChainHash']==b['EventChainHash'] and abs(v['CashEur']-b['CashEur'])<=D('.00000001') and
                v['OriginalPoliciesReplayed']==v['Orders']==0 and not v['CloudActivated'] and
                v['RecoveredEquityPoints']+v['UnknownAfter']==v['UnknownBefore'],'RANGE_FROZEN_EQUITY_PARITY')
            results.append({k:x for k,x in v.items() if k!='Changes'});path.unlink();gc.collect()
            print('RANGE_FROZEN_EQUITY',s,path.stem,v['RecoveredEquityPoints'],flush=True)
        del raw,books;gc.collect()
        for tag,study in [('resource','MONETARY_RESOURCE_FRONTIER_1'),('trajectory-geometry','MONETARY_TRAJECTORY_GEOMETRY_1')]:
            name=f'{tag}-S{s}.zip' if tag=='resource' else f'{tag}-S{s}-public.zip'
            run,aid,digest=PINS[name]
            path,raw=download_report(work/f'{tag}-{s}',aid,run,digest,study,s)
            reports.append(str(path));del raw;gc.collect()
    need(len(results)==9 and len(reports)==9,'RANGE_FROZEN_FULL_SCOPE')
    rp=work/'funding-reports.json';write(rp,reports)
    subprocess.run(['dotnet',REPLAY,'--owner-estate-funding-restatement',str(source),str(tape),str(registry),str(rp),str(OUT/'funding-restatement.json')],env=env,check=True)
    finance=read(OUT/'funding-restatement.json');need(finance['SourceSha256']==SOURCE and finance['RegistrySha256']==EXTENDED and
        finance['Orders']==finance['OriginalPoliciesReplayed']==0 and not finance['CloudActivated'],'RANGE_FUNDING_RESTATEMENT')
    # Preflight only: collect no window until native demand and prior coverage
    # have been reconciled. This retains the exact clocks for new collection.
    dp=work/'range-held-demands.json';write(dp,[dict(Symbol=n,At=at,Studies=sorted(studies)) for (n,at),studies in sorted(demands.items())])
    assessment=work/'range-assessment.json'
    subprocess.run(['dotnet',REPLAY,'--owner-held-residual-plan',str(source),str(tape),str(dp),str(registry),str(assessment)],env=env,check=True)
    a=read(assessment);need(a['SourceSha256']==SOURCE and a['RegistrySha256']==EXTENDED and a['DemandSha256']==sha(dp),'RANGE_COLLECTION_DEMAND')
    write(OUT/'range-unresolved-demand.json',dict(DemandSha256=sha(dp),DistinctSymbolClocks=a['DistinctSymbolClocks'],ResolvedBefore=a['ResolvedBefore'],
        Groups=a['Groups'],NewOfficialRequests=0,CollectionNotYetAuthorizedByCoverageReconciliation=True))
    write(OUT/'summary.json',dict(Study=check()['Study'],SourceSha256=SOURCE,RegistrySha256=EXTENDED,Books=9,
        Results=results,RecoveredEquityPoints=sum(x['RecoveredEquityPoints'] for x in results),
        UnknownBefore=sum(x['UnknownBefore'] for x in results),UnknownAfter=sum(x['UnknownAfter'] for x in results),
        FundingReports=9,FundingWindows=finance['Windows'],ConditionallyResolvedFunding=finance['ConditionallyResolved'],
        NativeUnresolvedDemandGroups=len(a['Groups']),SourceBrokerRequests=0,OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False,IndependentConfirmation=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work)
