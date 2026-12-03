"""Validate authentic frozen ledger reconstruction under net10, then add FX.
Only the twelve books with the exact original24 residual clocks are read.
No admission, learning, policy, source collection, new fill or capital reset.
"""
import argparse,gc,json,os,shutil,subprocess
from collections import defaultdict
from pathlib import Path
from . import owner_common_stage_frozen_equity as archive
from . import owner_range_frozen_equity_funding as base
from . import owner_estate_frozen_recovery as frozen
from . import owner_pav1_archived_mark_preflight as pav
from . import owner_range_hk50_targeted_recovery as target
from . import owner_regime_frozen_demand_union as prior
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need

REPLAY=Path('src/Mxm.Replay/bin/Release/net10.0/Mxm.Replay.dll').resolve()
SUPPLEMENT=Path('docs/framework-evolution-20261203/eurusd-prefix-47092859074/verified-valuation-registry.json')
SUPPLEMENT_SHA='7a5ef95ab3a000be9310d578fa2d6dd7e952698a416712696d79ada09cea7f8c'
OUT=Path('net10-original-equity-supplement-public')
STUDY='OWNER_NET10_FROZEN_ORIGINAL_EQUITY_SUPPLEMENT_1'

def check():
    need(sha(SUPPLEMENT)==SUPPLEMENT_SHA,'FROZEN_NET10_AUTHENTIC_FX_REGISTRY')
    registry=read(SUPPLEMENT)
    need(registry['RunId']=='47092859074' and len(registry['Rows'])==2 and
        all(r['Symbol']=='EURUSD' and r['Witness']['At']<1793570715000 and r['Witness']['SearchThrough']==1793571015000 for r in registry['Rows']) and
        {r['Side'] for r in registry['Rows']}=={'BID','ASK'},'FROZEN_NET10_ORIGINAL_CLOCKS_ONLY')
    return registry

def evaluate(work):
    supplement=check();OUT.mkdir();work.mkdir(mode=0o700,parents=True)
    need(REPLAY.is_file(),'ACTUAL_NET10_REPLAY_REQUIRED');pav.REPLAY=str(REPLAY)
    verified_download(*prior.OLD,work/'previous');old=read(work/'previous/summary.json')
    need(old['RemainingEquity']==24 and old['Orders']==old['OriginalPoliciesReplayed']==0,'FROZEN_NET10_PRIOR24')
    root,registry=base.restore(work/'source');need(sha(registry)==old['PriorRegistrySha256'],'FROZEN_NET10_SAME_BASE_REGISTRY')
    prepared=[];demands=defaultdict(set)
    # Read each public report once and release its full Python object graph.
    for stress in [0,1]:
        for index,(study,run,_,pins) in enumerate(archive.SOURCES):
            aid,digest,protected,protected_sha=pins[stress]
            folder=work/f'report-S{stress}-{index}'
            report,raw=base.download_report(folder,aid,run,digest,study,stress)
            wanted=[r['Id'] for r in old['Results'] if r['Scenario']==stress and r['SourceStudy']==study and r['Remaining']>0]
            books={b['Id']:b for b in raw['CommonBooks'] if b['Id'] in wanted}
            need(set(books)==set(wanted),'FROZEN_NET10_SELECTED_BOOKS')
            for name,b in books.items():
                for point in pav.inventory(b):
                    for symbol in point['Held']:demands[symbol,point['At']].add(study+'/'+name)
            prepared.append(dict(Stress=stress,Index=index,Study=study,Run=run,Report=report,Protected=protected,
                ProtectedSha=protected_sha,ProtocolSha=raw['ProtocolSha256'],Wanted=wanted))
            del raw,books;gc.collect()
    need(sum(len(p['Wanted']) for p in prepared)==12,'FROZEN_NET10_TWELVE_BOOKS')
    archive.restore_original_roster()
    rows=[dict(Symbol=s,At=t,Studies=sorted(names)) for (s,t),names in sorted(demands.items())]
    dp=work/'demands.json';write(dp,rows)
    assessment=pav.assessment(root,registry,dp,work/'source-before.json',rows)
    material=work/'materialized-original-quotes';material.mkdir()
    records=pav.materialize(material,root,assessment['Groups'])
    merged=read(registry);merged['Rows']+=supplement['Rows'];merged['SupplementSha256']=SUPPLEMENT_SHA
    supplemental=work/'supplemented-registry.json';write(supplemental,merged)
    env=dict(target.env(),DOTNET_ROLL_FORWARD='LatestPatch',MXM_ECONOMIC_BOTH_COVERED_HELD_MARKS='1',
        MXM_ECONOMIC_FROZEN_MARKET_TIME_PREFIX='1',MXM_ECONOMIC_FROZEN_WALL_TIME_FX='1')
    env.pop('DOTNET_TieredPGO',None) # The separate cold-process experiment is not applied here.
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode();results=[]
    for item in prepared:
        stress,index,run=item['Stress'],item['Index'],item['Run'];raw=read(item['Report'])
        original={b['Id']:b for b in raw['CommonBooks'] if b['Id'] in item['Wanted']}
        cipher=work/f'cipher-S{stress}-{index}';verified_download(item['Protected'],run,item['ProtectedSha'],cipher)
        files=archive.manifest(cipher,key,run,item['Study'],raw)
        need(files['result.json']['Sha256']==sha(item['Report']) and files['registered-plan.json']['Sha256']==item['ProtocolSha'],'FROZEN_NET10_REPORT_PROTECTED_IDENTITY')
        for name in item['Wanted']:
            label=f'S{stress}-{index}-{name}-equity.json';previous=read(work/'previous'/label)
            cp=work/(label+'.checkpoint.json');relative='checkpoints/TERMINAL/'+name+'.json'
            frozen.decrypt_file(files[relative],cipher,cp,key,str(run))
            baseline_path=OUT/(label+'.net10-baseline.json');updated_path=OUT/(label+'.net10-supplement.json')
            for reg,out in [(registry,baseline_path),(supplemental,updated_path)]:
                subprocess.run(['dotnet',str(REPLAY),'--owner-frozen-held-equity',str(root/'source.json'),str(root/'verified-protection'),
                    str(reg),str(cp),str(item['Report']),name,str(out)],env=env,check=True)
            baseline,updated=read(baseline_path),read(updated_path)
            fields=['OriginalReportSha256','CheckpointSha256','EventChainHash','CashEur','UnknownBefore','UnknownAfter','RecoveredEquityPoints','Changes',
                'SampledDrawdownWithRecoveredMarks','MaximumMeasuredHeldPendingMarginFraction']
            need(all(baseline[k]==previous[k] for k in fields),'FROZEN_NET10_AUTHENTIC_PRIOR_MONEY_VALUE_PARITY')
            need(baseline['CheckpointSha256']==files[relative]['Sha256']==sha(cp) and baseline['OriginalReportSha256']==sha(item['Report']) and
                all(updated[k]==baseline[k] for k in ['OriginalReportSha256','CheckpointSha256','EventChainHash','CashEur','UnknownBefore']) and
                all(v['Orders']==v['OriginalPoliciesReplayed']==v['NewAdmissions']==0 and not v['CloudActivated'] for v in [baseline,updated]),'FROZEN_NET10_IMMUTABLE_EVENTS_AND_CASH')
            before={r['At']:r for r in baseline['Changes']};after={r['At']:r for r in updated['Changes']}
            need(all(after.get(at)==row for at,row in before.items()) and set(after)-set(before)<={1793570715000,1793571015000} and
                updated['RecoveredEquityPoints']+updated['UnknownAfter']==updated['UnknownBefore'],'FROZEN_NET10_NO_LOST_OR_INVENTED_EQUITY')
            results.append(dict(Scenario=stress,Id=name,SourceStudy=item['Study'],BaselineNet10PriorValuesExact=True,
                OriginalReportSha256=baseline['OriginalReportSha256'],CheckpointSha256=baseline['CheckpointSha256'],
                EventChainHash=baseline['EventChainHash'],CashEur=baseline['CashEur'],PreviousRemaining=baseline['UnknownAfter'],
                AdditionalRecovered=len(after)-len(before),Remaining=updated['UnknownAfter'],NewValues=[after[t] for t in sorted(set(after)-set(before))]))
            # Seal each completed public proof before the next book advances.
            # No checkpoint plaintext or custody key enters this publication.
            book_public=OUT/(label+'.completed');book_public.mkdir()
            for path in [baseline_path,updated_path,Path(str(baseline_path)+'.residual.json'),Path(str(updated_path)+'.residual.json')]:
                if path.is_file():shutil.copyfile(path,book_public/path.name)
            write(book_public/'book-receipt.json',dict(Study=STUDY,ActualRun=os.environ['GITHUB_RUN_ID'],
                ActualRevision=os.environ['GITHUB_SHA'],SupplementSha256=SUPPLEMENT_SHA,Result=results[-1],
                Files={p.name:sha(p) for p in book_public.iterdir()},OriginalPoliciesReplayed=0,SourceBrokerRequests=0))
            subprocess.run(['node','research/actions/net10-frozen-equity/upload.cjs',str(book_public),
                f'net10-frozen-equity-S{stress}-{index}-{name}',str(OUT/(label+'.publication.json'))],check=True)
            cp.unlink();gc.collect()
        del raw,original;shutil.rmtree(cipher);gc.collect()
    need(len(results)==12 and sum(r['PreviousRemaining'] for r in results)==24,'FROZEN_NET10_EXACT_ORIGINAL24_SCOPE')
    write(OUT/'summary.json',dict(Study=STUDY,ActualRun=os.environ['GITHUB_RUN_ID'],ActualRevision=os.environ['GITHUB_SHA'],
        NativeFramework='net10.0',PreviousArchive=prior.OLD,SupplementSha256=SUPPLEMENT_SHA,
        BaseRegistrySha256=sha(registry),SupplementedRegistrySha256=sha(supplemental),OriginalQuoteMaterialization=records,
        Books=12,PreviousRemaining=24,AdditionalRecovered=sum(r['AdditionalRecovered'] for r in results),Remaining=sum(r['Remaining'] for r in results),
        Results=results,BaselineNet10AuthenticFrozenValuesExact=True,OriginalFinancialEventsAndCashExact=True,
        PolicyReevaluationOrFullCloudReconstructionCertified=False,SourceBrokerRequests=0,OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False,
        ExecutableLiquidityCertified=False,ContinuousDrawdownCertified=False,IndependentConfirmation=False))

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('stage',choices=['check','evaluate']);p.add_argument('--work',type=Path);a=p.parse_args()
    if a.stage=='check':check();print('EXACT_FROZEN_EQUITY_NET10_SUPPLEMENT_SCOPE')
    else:evaluate(a.work)
