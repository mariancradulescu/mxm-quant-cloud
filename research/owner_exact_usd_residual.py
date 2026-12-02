"""Resolve only four witnessed missing EURUSD sides at two original equity clocks.
Use the existing authorised read-only collector and verified packet readback.
Reprice immutable ledger facts; do not replay original decision policies.
"""
import argparse,os,gc,subprocess
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_common_stage_residual_targets as residual
from . import owner_common_stage_frozen_equity as parent
from . import owner_range_hk50_targeted_recovery as target
from . import owner_held_remaining_source as collector
from . import owner_estate_frozen_recovery as frozen
from .owner_pav1_market_time import REPLAY

STUDY='OWNER_EXACT_USD_RESIDUAL_1'
OLD=(15618117975,46904009831,'c541b6e3680a87052c1207698f1111217a5143df3ba45e7012f7f713d1c728cf')
UNION=(15649681240,46962212910,'10611013166590d371aab89786fe98c7e96c6dda761edfbf24dd1c175d0714ea')
CLOCKS=(1793570715000,1793571015000)
OUT=Path('exact-usd-residual-public')

def check():
    residual.check()
    need(len(OLD[2])==len(UNION[2])==64 and CLOCKS[1]-CLOCKS[0]==300000,'EXACT_USD_SCOPE')

def original(work):
    check()
    prepared,root,registry,old_dp,dp,after,ignored,roster,records=residual.restore(work)
    verified_download(*OLD,work/'latest-final')
    verified_download(*UNION,work/'union')
    old=read(work/'latest-final/summary.json');u=read(work/'union/demands.json');us=read(work/'union/summary.json')
    need(old['Study']=='OWNER_COMMON_STAGE_FROZEN_FX_1' and old['RemainingEquity']==24 and
        old['PreviousRecovered']+old['AdditionalEquityRecovered']==1535 and old['PriorRegistrySha256']==sha(registry) and
        old['FundingCeilingUnknownPoints']==0 and old['Orders']==old['OriginalPoliciesReplayed']==0 and
        us['DemandSha256']==sha(work/'union/demands.json') and us['OldDistinctComponents']==8,'EXACT_USD_PARENT')
    components=u['OldResidualComponents']
    missing=[x for x in components if x['Symbol']=='EURUSD']
    need({(x['At'],x['Side']) for x in missing}=={(t,s) for t in CLOCKS for s in ('BID','ASK')} and
        all(x['CalendarValid'] and not x['VerifiedClosed'] and not x['TickCoveredPrefix'] and
            not x['RegistryCoveredPrefix'] and not x['GridFresh'] and not x['MarketTimeSupported'] for x in missing),
        'EXACT_USD_MISSING_COMPONENTS')
    need(len(components)==8 and all(x['MarketTimeSupported'] and x['VerifiedClosed'] for x in components if x['Symbol']=='US500'),
        'EXACT_USD_US500_PRESERVE')
    # Native fresh-pair convention uses 30 seconds; request only that prefix
    # at each verified-open residual clock, subtracting already proven spans.
    groups=[dict(Symbol='EURUSD',Mode='OPEN_INTERVAL',Session=t//900000,
                 From=t-30000,Through=t,Clocks=[t],Sides=['BID','ASK']) for t in CLOCKS]
    known=target.known_spans(root,registry,read(work/'restore/prior/coverage.json'),groups)
    requests=target.targets(groups,known)
    need(all(g['Symbol']=='EURUSD' and g['Mode']=='OPEN_INTERVAL' and
        any(t-30000<=g['From']<=g['Through']<=t for t in CLOCKS) and
        len(g['Sides'])==1 and g['Sides'][0] in ('BID','ASK') for g in requests),'EXACT_USD_REQUEST_BOUND')
    return prepared,root,registry,old,requests,roster,records

def prepare(work):
    prepared,root,registry,old,requests,roster,records=original(work)
    collector.PLAN.mkdir()
    # Four small bounded windows or their uncovered fragments; never repeat
    # the original already-completed broad recovery job.
    parts=[requests] if requests else [[]]
    write(collector.PLAN/'plan.json',dict(Study=collector.STUDY,ParentStudy=STUDY,RunId=os.environ['GITHUB_RUN_ID'],
        RegistrationSha256=sha(collector.REGISTRY),PriorRegistrySha256=sha(registry),ParentArtifact=OLD[0],
        Partitions=parts,Targets=len(requests),OriginalCaptureRun=45973360072,Orders=0,CloudActivated=False))
    write(collector.PLAN/'targeted-receipt.json',dict(Study=STUDY,Clocks=list(CLOCKS),UncoveredSideWindows=len(requests),
        MissingComponents=4,PreviousRecovered=1535,Remaining=24,OriginalRoster=roster,
        OriginalReadbacks=records,Orders=0,CloudActivated=False))
    with open(os.environ['GITHUB_OUTPUT'],'a') as f:f.write('partitions=[0]\n')
    print('EXACT_USD_TARGETS',len(requests),flush=True)

def settle(work):
    prepared,root,registry,old,requests,roster,records=original(work);OUT.mkdir()
    _,plan=collector.plan()
    need(plan['ParentStudy']==STUDY and plan['ParentArtifact']==OLD[0] and
        plan['PriorRegistrySha256']==sha(registry) and plan['Partitions']==[requests],'EXACT_USD_PLAN_BINDING')
    verified=[read(p) for p in sorted(Path('remaining-verified-all').glob('*/verified.json'))]
    need(len(verified)==1 and verified[0]['Index']==0 and verified[0]['RunId']==os.environ['GITHUB_RUN_ID'] and
        verified[0]['PlanSha256']==sha(collector.PLAN/'plan.json') and
        verified[0]['Orders']==0 and not verified[0]['CloudActivated'],'EXACT_USD_VERIFIED')
    raw=residual.new_raw_readback(root,plan,verified)
    merged=work/'extended-registry.json';count=0
    with registry.open('rb') as inp,merged.open('wb') as out:
        remaining=registry.stat().st_size-3
        while remaining:
            chunk=inp.read(min(1024*1024,remaining));need(bool(chunk),'EXACT_USD_REGISTRY_STREAM');out.write(chunk);remaining-=len(chunk)
        need(inp.read()==b']}\n','EXACT_USD_REGISTRY_ENVELOPE')
        for row in verified[0]['Rows']:
            out.write(b',');out.write(exact_json(row).encode());count+=1
        out.write(b']}\n')
    write(OUT/'source-receipt.json',dict(Study=STUDY,OldArtifact=OLD[0],OriginalRegistrySha256=sha(registry),
        ExtendedRegistrySha256=sha(merged),OfficialRequests=verified[0]['PacketsReconciled'],NewVerifiedPrefixes=count,
        Coverage=verified[0]['Coverage'],RawReadbacks=raw,Orders=0,CloudActivated=False))
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    env=dict(target.env(),MXM_ECONOMIC_BOTH_COVERED_HELD_MARKS='1',MXM_ECONOMIC_FROZEN_MARKET_TIME_PREFIX='1',
        MXM_ECONOMIC_FROZEN_WALL_TIME_FX='1')
    results=[]
    for item in prepared:
        stress,i,study,run=item['Stress'],item['Index'],item['Study'],item['Run'];report=item['Report'];raw=item['Raw']
        prior={x['Id']:x for x in old['Results'] if x['Scenario']==stress and x['SourceStudy']==study}
        need(set(prior)==set(item['Books']),'EXACT_USD_BOOK_SET')
        wanted=[n for n in prior if prior[n]['Remaining']>0]
        if wanted:
            cipher=work/f'cipher-S{stress}-{i}';verified_download(item['Protected'],run,item['ProtectedSha'],cipher)
            files=parent.manifest(cipher,key,run,study,raw)
            need(files['result.json']['Sha256']==sha(report) and files['registered-plan.json']['Sha256']==raw['ProtocolSha256'],
                'EXACT_USD_ORIGINAL_PARITY')
        for name,b in item['Books'].items():
            prev=prior[name];prior_count=prev['PreviouslyRecovered']+prev['AdditionalRecovered']
            if name not in wanted:
                results.append(dict(Scenario=stress,SourceStudy=study,Id=name,PreviouslyRecovered=prior_count,
                    AdditionalRecovered=0,Remaining=0,Recomputed=False));continue
            cp=work/f'checkpoint-S{stress}-{i}-{name}.json'
            rel='checkpoints/TERMINAL/'+name+'.json'
            frozen.decrypt_file(files[rel],cipher,cp,key,str(run))
            out=OUT/f'S{stress}-{i}-{name}-equity.json'
            subprocess.run(['dotnet',REPLAY,'--owner-frozen-held-equity',str(root/'source.json'),str(root/'verified-protection'),
                str(merged),str(cp),str(report),name,str(out)],env=env,check=True)
            v=read(out);p=read(work/'latest-final'/out.name)
            a={x['At']:(x['EquityEur'],x['UsedMarginEur']) for x in p['Changes']}
            c={x['At']:(x['EquityEur'],x['UsedMarginEur']) for x in v['Changes']}
            need(len(a)==prior_count and p['UnknownAfter']==prev['Remaining']==2 and
                all(v[k]==p[k] for k in ('OriginalReportSha256','CheckpointSha256','EventChainHash','CashEur','UnknownBefore')) and
                v['OriginalReportSha256']==sha(report) and v['CheckpointSha256']==files[rel]['Sha256']==sha(cp) and
                v['EventChainHash']==b['Result']['EventChainHash'] and v['RegistrySha256']==sha(merged) and
                all(c.get(t)==value for t,value in a.items()) and (set(c)-set(a))<=set(CLOCKS) and
                v['NewAdmissions']==v['OriginalPoliciesReplayed']==v['Orders']==0 and not v['CloudActivated'] and
                v['RecoveredEquityPoints']+v['UnknownAfter']==v['UnknownBefore'],'EXACT_USD_NO_LOST_RECOVERY')
            results.append(dict(Scenario=stress,SourceStudy=study,Id=name,PreviouslyRecovered=len(a),
                AdditionalRecovered=len(c)-len(a),Remaining=v['UnknownAfter']))
            cp.unlink();gc.collect()
            print('EXACT_USD_RECOVERED',stress,name,len(c)-len(a),flush=True)
    need(len(results)==30 and sum(x['PreviouslyRecovered'] for x in results)==1535 and
        sum(x['AdditionalRecovered']+x['Remaining'] for x in results)==24,'EXACT_USD_FINAL_SCOPE')
    write(OUT/'summary.json',dict(Study=STUDY,PreviousRecovered=1535,PreviousRemaining=24,
        AdditionalEquityRecovered=sum(x['AdditionalRecovered'] for x in results),RemainingEquity=sum(x['Remaining'] for x in results),
        PriorKnownValuesExact=True,OfficialRequests=verified[0]['PacketsReconciled'],NewVerifiedPrefixes=count,
        ExtendedRegistrySha256=sha(merged),Results=results,OriginalPoliciesReplayed=0,Orders=0,CloudActivated=False,
        ExecutableLiquidityCertified=False,ContinuousDrawdownCertified=False,IndependentConfirmation=False))

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','settle']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='prepare':prepare(v.work)
    elif v.stage=='settle':settle(v.work)
