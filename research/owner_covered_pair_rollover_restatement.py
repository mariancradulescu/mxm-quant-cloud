"""Reconcile immutable RANGE marks and HK50 rollover using new conditional basis only."""
import argparse, os, gc, subprocess
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read, exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_range_hk50_targeted_recovery as target
from .owner_pav1_market_time import REPLAY
PARENT=target.parent
RUN=46748166526
RESULT=(15543039026,RUN,'c708dd8774e7fb20a5d2f9ec421e4c51cd8501364213e67cbea4b68145bbda34')
VERIFIED=(15541398234,RUN,'61f1a9b7ba7b41d0ca24e678f9cfef95c988deec4cb849b845b6ef52cff58d9b')
PLAN=(15542089171,RUN,'af55152217fc2d6447b43e078e385d645c7683138aa61834f8383db4989cc2ed')
REGISTRY='d1748d0861e86be5b41d6cdf3f0661f3d640fd7eb84bc5a28045242bbdd5880b'
OUT=Path('covered-pair-rollover-restatement-public')
def check():
    target.check()
    need(all(x[1]==RUN and len(x[2])==64 for x in (RESULT,VERIFIED,PLAN)),'COVERED_PAIR_SOURCE_PINS')
def evaluate(work):
    check();root,registry,prior,groups,report,w=target.original(work)
    verified_download(*RESULT,work/'targeted-result')
    verified_download(*VERIFIED,work/'targeted-verified')
    verified_download(*PLAN,work/'targeted-plan')
    old=work/'targeted-result';summary=read(old/'summary.json');v=read(work/'targeted-verified/verified.json')
    need(summary['RegistrySha256']==REGISTRY and summary['AdditionalEquityRecovered']==0 and summary['RemainingEquity']==258 and
        summary['OfficialRequests']==2 and v['PacketsReconciled']==2 and len(v['Rows'])==4 and
        str(v['RunId'])==str(RUN) and v['PlanSha256']==sha(work/'targeted-plan/plan.json') and
        v['Orders']==0 and not v['CloudActivated'],'COVERED_PAIR_PARENT_BINDING')
    merged=work/'targeted-registry.json'
    with registry.open('rb') as inp,merged.open('xb') as out:
        remaining=registry.stat().st_size-3
        while remaining:
            b=inp.read(min(1024*1024,remaining));need(bool(b),'COVERED_PAIR_REGISTRY_STREAM');out.write(b);remaining-=len(b)
        need(inp.read()==b']}\n','COVERED_PAIR_REGISTRY_END')
        for row in v['Rows']:out.write(b',');out.write(exact_json(row).encode())
        out.write(b']}\n')
    need(sha(merged)==REGISTRY,'COVERED_PAIR_EXACT_REGISTRY')
    OUT.mkdir();e=target.env();e['MXM_ECONOMIC_BOTH_COVERED_HELD_MARKS']='1';e['MXM_ECONOMIC_FROZEN_PRIOR_CLOSED_ROLLOVER']='1'
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode();results=[];missing=[]
    for s,(aid,digest) in enumerate(PARENT.RANGE_PUBLIC):
        folder=work/f'range-{s}';rp,raw=PARENT.download_report(folder,aid,PARENT.RANGE_RUN,digest,'MONETARY_RANGE_SOURCE_GEOMETRY_1',s)
        pa,ph=PARENT.RANGE_PROTECTED[s];cipher=work/f'range-cipher-{s}';verified_download(pa,PARENT.RANGE_RUN,ph,cipher)
        for path,checkpoint in PARENT.terminal_paths(cipher,read(cipher/'checkpoint-receipt.json'),key,PARENT.SOURCE,raw['ProtocolSha256'],work/f'range-books-{s}'):
            name=f'S{s}-{path.stem}-equity.json';out=OUT/name
            subprocess.run(['dotnet',REPLAY,'--owner-frozen-held-equity',str(root/'source.json'),str(root/'verified-protection'),str(merged),str(path),str(rp),path.stem,str(out)],env=e,check=True)
            v=read(out);previous=read(old/name)
            a={x['At']:x['EquityEur'] for x in previous['Changes']};b={x['At']:x['EquityEur'] for x in v['Changes']}
            d=read(str(out)+'.residual.json')
            need(all(v[k]==previous[k] for k in ('OriginalReportSha256','CheckpointSha256','EventChainHash','CashEur','UnknownBefore')) and
                v['CheckpointSha256']==checkpoint and v['RegistrySha256']==REGISTRY and
                all(b.get(t)==value for t,value in a.items()) and v['OriginalPoliciesReplayed']==v['Orders']==0 and
                d['UnknownAfter']==v['UnknownAfter']==len(d['Residual']) and not d['ExecutableLiquidityCertified'],
                'COVERED_PAIR_ORIGINAL_PARITY')
            results.append(dict(Id=path.stem,Scenario=s,Prior=len(a),Additional=len(b)-len(a),Remaining=v['UnknownAfter']))
            missing.extend(dict(Scenario=s,Id=path.stem,**row) for row in d['Residual'])
            path.unlink();gc.collect()
    need(len(results)==9 and sum(x['Prior'] for x in results)==337 and sum(x['Additional']+x['Remaining'] for x in results)==258,'COVERED_PAIR_BOOK_SCOPE')
    rp=work/'funding-reports.json';write(rp,[str(report)])
    fp=OUT/'funding-restatement.json'
    subprocess.run(['dotnet',REPLAY,'--owner-estate-funding-restatement',str(root/'source.json'),str(root/'verified-protection'),str(merged),str(rp),str(fp)],env=e,check=True)
    f=read(fp);d=read(str(fp)+'.residual.json')
    need(f['Windows']==1 and f['RegistrySha256']==REGISTRY and f['Orders']==0 and not f['HistoricalTariffCertified'] and
        len(d['Rows'])==1 and d['Rows'][0]['Symbol']=='HK50','COVERED_PAIR_FUNDING_SCOPE')
    write(OUT/'summary.json',dict(Study='OWNER_COVERED_PAIR_ROLLOVER_RESTATEMENT_1',Results=results,RegistrySha256=REGISTRY,
        PreviousRecovered=337,AdditionalRecovered=sum(x['Additional'] for x in results),Remaining=sum(x['Remaining'] for x in results),
        ResidualReasons=[dict(Scenario=x['Scenario'],Id=x['Id'],At=x['At'],FundingCeilingKnown=x['FundingCeilingKnown'],
            MarkStatus=[dict(Symbol=m['Symbol'],Status=m['Status'],RequiredAsset=m['RequiredAsset']) for m in x['Marks']]) for x in missing],
        HK50ConditionallyResolved=f['ConditionallyResolved'],ConditionalLatestObservedMarksOnly=True,HistoricalTariffCertified=False,
        ExecutableLiquidityCertified=False,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work)
