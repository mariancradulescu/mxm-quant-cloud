"""Explicit bounded wall-time FX conversion convention, frozen event restatement only.
Do not rerun decisions or recollect already covered windows.
"""
import argparse,os,gc,subprocess
from collections import defaultdict,Counter
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_common_stage_residual_targets as residual
from . import owner_common_stage_frozen_equity as parent
from . import owner_range_frozen_equity_funding as base
from . import owner_range_hk50_targeted_recovery as target
from . import owner_estate_frozen_recovery as frozen
from .owner_pav1_market_time import REPLAY

STUDY='OWNER_COMMON_STAGE_FROZEN_FX_1'
OUT=Path('common-stage-frozen-fx-public')
LATEST=(15610621284,46886662173,'02ee67e155480628837abacac3b68e4c36211104328f78ac6d1b0b897ee15ed7')
MAX_OPEN_AGE=7200000
PARTIAL=(15615936806,46899812060,'8e7568a8951c48e404e2abb7809ab1630aabc06f6014c02a15a182a18f90c02d')

def check():
    residual.check()
    native=Path('src/Mxm.Replay/IntegratedEconomicReplay.HeldRecovery.cs').read_text()
    need(len(LATEST[2])==64 and 'AllowFrozenWallTimeFx=both&&' in native and MAX_OPEN_AGE==7200000,'FROZEN_FX_NATIVE_BINDING')

def evaluate(work):
    check();prepared,root,registry,old_dp,dp,after,requests,roster,records=residual.restore(work)
    OUT.mkdir()
    verified_download(*LATEST,work/'latest')
    latest=read(work/'latest/summary.json')
    need(latest['Study']=='OWNER_COMMON_STAGE_MARKET_TIME_PREFIX_1' and latest['AdditionalEquityRecovered']==125 and
        latest['PreviousRecovered']==1395 and latest['RemainingEquity']==39 and latest['PriorRegistrySha256']==sha(registry) and
        latest['Orders']==latest['OriginalPoliciesReplayed']==latest['FundingCeilingUnknownPoints']==0,'FROZEN_FX_LATEST_PARENT')
    verified_download(*PARTIAL,work/'partial')
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    env=dict(target.env(),MXM_ECONOMIC_BOTH_COVERED_HELD_MARKS='1',MXM_ECONOMIC_FROZEN_MARKET_TIME_PREFIX='1',MXM_ECONOMIC_FROZEN_WALL_TIME_FX='1')
    results=[];causes=Counter();funding_unknown=0;components={};reused_books=0;reused_equity=0
    for item in prepared:
        stress,i,study,run=item['Stress'],item['Index'],item['Study'],item['Run'];report=item['Report'];raw=item['Raw']
        prior_by={x['Id']:x for x in latest['Results'] if x['Scenario']==stress and x['SourceStudy']==study}
        need(set(prior_by)==set(item['Books']),'MARKET_TIME_BOOK_IDENTITY')
        wanted=[n for n in item['Books'] if prior_by[n]['Remaining']>0]
        remaining=[n for n in wanted if not (work/'partial'/f'S{stress}-{i}-{n}-equity.json').exists()]
        if remaining:
            cipher=work/f'cipher-S{stress}-{i}';verified_download(item['Protected'],run,item['ProtectedSha'],cipher)
            files=parent.manifest(cipher,key,run,study,raw)
            need(files['result.json']['Sha256']==sha(report) and files['registered-plan.json']['Sha256']==raw['ProtocolSha256'],'COVERED_PREFIX_ORIGINAL_PARITY')
        for name,b in item['Books'].items():
            if name not in wanted:
                prev=prior_by[name]
                results.append(dict(Scenario=stress,SourceStudy=study,Id=name,PreviouslyRecovered=prev['PreviouslyRecovered']+prev['AdditionalRecovered'],AdditionalRecovered=0,Remaining=0,Recomputed=False));continue
            relative='checkpoints/TERMINAL/'+name+'.json'
            out=OUT/f'S{stress}-{i}-{name}-equity.json'
            reused=name not in remaining
            if reused:
                for f in (out.name,out.name+'.residual.json'):(OUT/f).write_bytes((work/'partial'/f).read_bytes())
                reused_books+=1
            else:
                cp=work/f'checkpoint-S{stress}-{i}-{name}.json';frozen.decrypt_file(files[relative],cipher,cp,key,str(run))
                subprocess.run(['dotnet',REPLAY,'--owner-frozen-held-equity',str(root/'source.json'),str(root/'verified-protection'),
                    str(registry),str(cp),str(report),name,str(out)],env=env,check=True)
            v=read(out);old=read(work/'latest'/out.name)
            a={x['At']:(x['EquityEur'],x['UsedMarginEur']) for x in old['Changes']}
            c={x['At']:(x['EquityEur'],x['UsedMarginEur']) for x in v['Changes']}
            need(all(v[k]==old[k] for k in ('OriginalReportSha256','CheckpointSha256','EventChainHash','CashEur','UnknownBefore')) and
                v['OriginalReportSha256']==sha(report) and v['EventChainHash']==b['Result']['EventChainHash'] and
                (reused or v['CheckpointSha256']==files[relative]['Sha256']==sha(cp)) and v['RegistrySha256']==sha(registry) and
                all(c.get(t)==value for t,value in a.items()) and v['NewAdmissions']==v['OriginalPoliciesReplayed']==v['Orders']==0 and
                not v['CloudActivated'] and v['RecoveredEquityPoints']+v['UnknownAfter']==v['UnknownBefore'],'COVERED_PREFIX_NO_LOSS')
            diag=read(Path(str(out)+'.residual.json'))
            need(diag['UnknownAfter']==v['UnknownAfter']==len(diag['Residual']) and diag['ConditionalBothLatestCoveredOnly'] and
                not diag['ExecutableLiquidityCertified'] and diag['RegistrySha256']==sha(registry),'COVERED_PREFIX_DIAGNOSTICS')
            for pt in diag['Residual']:
                if not pt['FundingCeilingKnown']:funding_unknown+=1
                for mark in pt['Marks']:
                    if mark['EvidenceSha256'] is not None:continue
                    causes[mark['Status']]+=1
                    if mark['Components'] is None:continue
                    for comp in mark['Components']['Symbols']:
                        for side in comp['Sides']:
                            k=(comp['Symbol'],pt['At'],side['Side'])
                            if k in components:
                                need(components[k]==(comp['CalendarValid'],comp['VerifiedClosed'],side),'COVERED_PREFIX_COMPONENT_PARITY')
                            else:components[k]=(comp['CalendarValid'],comp['VerifiedClosed'],side)
            results.append(dict(Scenario=stress,SourceStudy=study,Id=name,PreviouslyRecovered=len(a),
                AdditionalRecovered=len(c)-len(a),Remaining=v['UnknownAfter']))
            if reused:reused_equity+=len(c)-len(a)
            else:cp.unlink()
            gc.collect()
            print('COMMON_COVERED_PREFIX_ADDITIONAL',stress,name,len(c)-len(a),flush=True)
    need(reused_books==4 and reused_equity==12,'FROZEN_FX_PARTIAL_REUSE')
    need(len(results)==30 and sum(x['PreviouslyRecovered'] for x in results)==1520 and
        sum(x['AdditionalRecovered']+x['Remaining'] for x in results)==39,'FROZEN_FX_FINAL_SCOPE')
    write(OUT/'summary.json',dict(Study=STUDY,PriorRun=LATEST[1],PriorArtifact=LATEST[0],PriorArchiveSha256=LATEST[2],
        Books=30,PreviousRecovered=1520,PreviousRemaining=39,TechnicalRecoveryOfRun=PARTIAL[1],
        PartialArtifact=PARTIAL[0],PartialArchiveSha256=PARTIAL[2],ReusedBooks=reused_books,ReusedAdditionalEquity=reused_equity,
        NewlyComputedAdditionalEquity=sum(x['AdditionalRecovered'] for x in results)-reused_equity,
        AdditionalEquityRecovered=sum(x['AdditionalRecovered'] for x in results),RemainingEquity=sum(x['Remaining'] for x in results),
        PriorRegistrySha256=sha(registry),
        FrozenFxConvention='AUTHENTIC_COMPLETE_LATEST_PREFIX_BOTH_SIDES_MAXIMUM_TWO_HOUR_WALL_AGE',
        MaximumWallAgeMs=MAX_OPEN_AGE,CalendarImputed=False,OriginalSourceModified=False,PriorKnownValuesExact=True,
        ExecutableLiquidityCertified=False,ResidualMarkCauses=dict(causes),FundingCeilingUnknownPoints=funding_unknown,
        ResidualDistinctComponents=len(components),Results=results,
        OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,ContinuousDrawdownCertified=False,
        IndependentConfirmation=False))
    print('COMMON_FROZEN_FX_COMPLETE',sum(x['AdditionalRecovered'] for x in results),sum(x['Remaining'] for x in results),flush=True)

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work)
