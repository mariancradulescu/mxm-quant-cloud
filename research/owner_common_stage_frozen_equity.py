"""Recover original equity from #680/#682 terminal checkpoints, never rerun admissions."""
import argparse,gc,gzip,json,os,subprocess
from collections import defaultdict
from decimal import Decimal as D
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .custody import unseal_new
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_range_frozen_equity_funding as base
from . import owner_estate_frozen_recovery as frozen
from . import owner_pav1_archived_mark_preflight as pav
from . import owner_range_hk50_targeted_recovery as target
from .owner_pav1_market_time import REPLAY
from . import owner_official_eur_source as wire

ORIGINAL_ROSTER=(14922310335,45396314675,'d978b97e08d75a9ca92638c570d1ff77f9ceb300733244b0c9da2346a3c6faba')

def restore_original_roster():
    # The archived readback binds the original contract IDs, not the current broker inventory.
    if not wire.ORIGINAL.exists():
        verified_download(*ORIGINAL_ROSTER,wire.ORIGINAL)
    need((wire.ORIGINAL/'receipt.json').is_file(),'COMMON_STAGE_ORIGINAL_ROSTER_MISSING')
    receipt=wire.public_original() # verifies the original pinned receipt SHA-256
    need(len(receipt['contractRoster'])>0,'COMMON_STAGE_ORIGINAL_ROSTER_EMPTY')
    return dict(Artifact=ORIGINAL_ROSTER[0],Run=ORIGINAL_ROSTER[1],ArchiveSha256=ORIGINAL_ROSTER[2],ReceiptSha256=sha(wire.ORIGINAL/'receipt.json'))

STUDY='OWNER_COMMON_STAGE_FROZEN_EQUITY_1'
OUT=Path('common-stage-frozen-equity-public')
SOURCES=(
 ('MONETARY_COMMON_FAMILY_COMPONENTS_1',46834627362,4,
  ((15582635508,'b08e956b6d8758423fc43d619c6cc99d786687a7f6c72f65c4a85acd94675775',15582650498,'0cb05e76c9f822f20ab04da737c4d4b95fee3631087fe872d770814e06271ccf'),
   (15581382489,'b0c7931be561c254ec143a8a4e33a95880edaf57292f56420e64687bfb2114c0',15582465284,'a8b3ce2e8e64e485405a27e13a54879522951b888886a77ba2b43e32a3a2e619'),
   (15581798829,'c3783fe94883a89b1874413895ac8dfde787e11eefbc7f2ddacf80baff7b6911',15582112743,'fba119fb691404566316a5b25bb7cce420c21429ab40ce3e5a65d34429893e32'))),
 ('MONETARY_STAGE_SPECIFIC_INFORMATION_1',46836076784,6,
  ((15582997471,'9909cfde6a9d4b5c396d10f8d2509e7586080dd9913c5a0904df5b6b54047ec6',15583111906,'c38fc214d4c11f7ab40be9fb2099d1dcdc51242d0acb6771dc367dae0d4cc264'),
   (15583086765,'19ca54e9310afd5f7c74141ea519c13abbb7d40dfc7ec91027106625cf56d3a9',15582987258,'dc0a2573eeea775bce56b47a480deedc24e23ca7508c880545b9618bb113ee94'),
   (15582706694,'2495556ec17095eccc03d3792a8d335943aa6ab41fc276f1f18120e88a09f8e8',15583370457,'4dde02a2e1612a84567611c5579ee909c1ad8479b992a2bf75624ba5c89531b4')))
)
def check():
    pins=[p for _,_,_,ps in SOURCES for p in ps]
    need(len(pins)==6 and len({x for p in pins for x in (p[0],p[2])})==12 and
         all(len(p[1])==len(p[3])==64 for p in pins) and sum(x[2] for x in SOURCES)==10,'COMMON_STAGE_FROZEN_SCOPE')
    need(len(ORIGINAL_ROSTER[2])==64,'COMMON_STAGE_ROSTER_PIN')
    pav.check()

def manifest(folder,key,run,study,report):
    pub=read(folder/'checkpoint-receipt.json')
    need(sha(folder/'manifest.sealed')==pub['ManifestCipherSha256'],'COMMON_STAGE_MANIFEST_CIPHER')
    m=json.loads(gzip.decompress(unseal_new((folder/'manifest.sealed').read_bytes(),key,str(run))))
    need(m=={k:v for k,v in pub.items() if k!='ManifestCipherSha256'} and
         m['RunId']==str(run) and m['Study']==study and m['SourceSha256']==report['SourceSha256'] and
         m['ProtocolSha256']==report['ProtocolSha256'] and m['Complete'] and m['Orders']==0 and not m['CloudActivated'] and
         len(m['Files'])==m['ExpectedFiles']==len({x['Path'] for x in m['Files']}),'COMMON_STAGE_MANIFEST_BINDING')
    files={x['Path']:x for x in m['Files']}
    need('registered-plan.json' in files and 'result.json' in files,'COMMON_STAGE_MANIFEST_REPORT_BINDING')
    return files

def evaluate(work,stress):
    check();work.mkdir(parents=True);OUT.mkdir()
    roster=restore_original_roster()
    root,registry=base.restore(work/'restore')
    need(sha(registry)==base.EXTENDED,'COMMON_STAGE_REGISTRY')
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    prepared=[];by=defaultdict(set)
    for i,(study,run,count,pins) in enumerate(SOURCES):
        aid,digest,pa,ph=pins[stress]
        folder=work/f'report-{i}';path,raw=base.download_report(folder,aid,run,digest,study,stress)
        need(read(folder/'summary.json')['RegistrySha256']==base.BASE_REGISTRY,'COMMON_STAGE_ORIGINAL_REGISTRY')
        books={b['Id']:b for b in raw['CommonBooks'] if not b['Id'].startswith('CASH')}
        need(len(books)==count and all(b['Result']['InitialCapitalEur']==300 for b in books.values()),'COMMON_STAGE_BOOKS')
        for name,b in books.items():
            if b['Result']['Reductions']==0:
                for p in pav.inventory(b):
                    for symbol in p['Held']:by[symbol,p['At']].add(study+'/'+name)
        prepared.append((study,run,count,pa,ph,path,raw,books))
    demands=[dict(Symbol=n,At=at,Studies=sorted(names)) for (n,at),names in sorted(by.items())]
    dp=work/'demands.json';write(dp,demands);records=[]
    if demands:
        before=pav.assessment(root,registry,dp,work/'before.json',demands)
        material=work/'raw-readback';material.mkdir()
        records=pav.materialize(material,root,before['Groups'])
    write(OUT/'raw-readback-receipt.json',dict(Study=STUDY,DemandSha256=sha(dp),DistinctSymbolClocks=len(demands),Records=records,OriginalRoster=roster,
        SourceBrokerRequests=0,Orders=0,CloudActivated=False))
    env=target.env();results=[]
    for i,(study,run,count,pa,ph,path,raw,books) in enumerate(prepared):
        # If all equity points are known, no checkpoint replay is needed.
        wanted=[n for n,b in books.items() if b['Result']['UnknownEquityClocks']>0]
        if wanted:
            cipher=work/f'cipher-{i}';verified_download(pa,run,ph,cipher)
            files=manifest(cipher,key,run,study,raw)
            need(files['result.json']['Sha256']==sha(path) and
                 files['registered-plan.json']['Sha256']==raw['ProtocolSha256'],'COMMON_STAGE_PUBLIC_PROTECTED_PARITY')
        for name,b in books.items():
            result=b['Result'];terminal=b['Details']['EquityPath'][-1]
            terminal_receipt=dict(OriginalTerminalEquityEur=terminal['EquityEur'],OriginalTerminalNetEur=result['AllTerminalNetEur'],
                OriginalOpenPositions=result['OpenPositions'],OriginalPendingIntents=result['PendingIntents'],
                OriginalClosedNetEur=result['ClosedNetEur'])
            if name not in wanted:
                results.append(dict(SourceStudy=study,Id=name,UnknownBefore=0,UnknownAfter=0,RecoveredEquityPoints=0,
                    AlreadyComplete=True,OriginalPoliciesReplayed=0,**terminal_receipt));continue
            relative='checkpoints/TERMINAL/'+name+'.json'
            need(relative in files and Path(name).name==name,'COMMON_STAGE_TERMINAL_CHECKPOINT')
            cp=work/f'checkpoint-{i}-{name}.json';frozen.decrypt_file(files[relative],cipher,cp,key,str(run))
            out=OUT/f'{i}-{name}-equity.json'
            subprocess.run(['dotnet',REPLAY,'--owner-frozen-held-equity',str(root/'source.json'),str(root/'verified-protection'),
                str(registry),str(cp),str(path),name,str(out)],env=env,check=True)
            v=read(out)
            need(v['CheckpointSha256']==files[relative]['Sha256']==sha(cp) and v['OriginalReportSha256']==sha(path) and
                 v['RegistrySha256']==base.EXTENDED and v['EventChainHash']==result['EventChainHash'] and
                 abs(v['CashEur']-result['CashEur'])<=D('.00000001') and v['UnknownBefore']==result['UnknownEquityClocks'] and
                 v['RecoveredEquityPoints']+v['UnknownAfter']==v['UnknownBefore'] and
                 v['NewAdmissions']==v['Orders']==v['OriginalPoliciesReplayed']==0 and not v['CloudActivated'],
                 'COMMON_STAGE_FROZEN_ORIGINAL_CHAIN')
            results.append(dict(SourceStudy=study,**{k:x for k,x in v.items() if k!='Changes'},**terminal_receipt))
            cp.unlink();gc.collect()
            print('COMMON_STAGE_FROZEN_RECOVERED',study,name,v['RecoveredEquityPoints'],flush=True)
    need(len(results)==10,'COMMON_STAGE_COMPLETE_SCOPE')
    write(OUT/'summary.json',dict(Study=STUDY,Stress=stress,Books=len(results),Results=results,
        UnknownBefore=sum(v['UnknownBefore'] for v in results),UnknownAfter=sum(v['UnknownAfter'] for v in results),
        RecoveredEquityPoints=sum(v['RecoveredEquityPoints'] for v in results),SourceSha256=base.SOURCE,RegistrySha256=base.EXTENDED,
        OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,ContinuousDrawdownCertified=False,
        TerminalPendingNotReclassified=True,IndependentConfirmation=False))

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path)
    a.add_argument('--stress',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.stress)
