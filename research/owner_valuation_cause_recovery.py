"""Recover existing official conversion paths; distinguish coverage from usable marks."""
import argparse,os,subprocess
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_pav1_market_time import REPLAY
from . import owner_estate_unfinished_windows as previous
REG=Path('research/valuation_cause_recovery_1.json');OUT=Path('valuation-cause-recovery-public')
def check():
    p=read(REG)
    need(p['Study']=='OWNER_VALUATION_CAUSE_RECOVERY_1' and p['HeldDemands']==10334 and
        p['OriginalSourceSha256']=='8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4' and
        p['MaximumRouteHops']==4 and p['SourceBrokerRequests']==p['Orders']==0 and not p['CloudActivated'] and
        not p['OriginalPoliciesReplayed'],'VALUATION_CAUSE_REGISTRATION')
    return p
def evaluate(work):
    p=check();prev,after,funding,d,root,receipt,registry=previous.restore(work)
    need(receipt['SourceSha256']==p['OriginalSourceSha256'] and after['DistinctSymbolClocks']==p['HeldDemands'],
        'VALUATION_CAUSE_ORIGINAL_SOURCE')
    OUT.mkdir();env=dict(os.environ,MXM_ECONOMIC_COMPOSE_HELD_SIDES='1',MXM_ECONOMIC_COMPACT_REGISTRY='1',
        MXM_ECONOMIC_STREAM_REGISTRY='1',MXM_ECONOMIC_MAPPED_PROTECTION='1',MXM_ECONOMIC_COMPACT_CLOCK_INDEX='1')
    env.pop('MXM_ECONOMIC_ALTERNATE_HELD_FX',None)
    subprocess.run(['dotnet',REPLAY,'--owner-valuation-cause-recovery',str(root/'source.json'),str(root/'verified-protection'),
        str(registry),str(d/'held-demands.json'),str(OUT/'cause-recovery.json')],env=env,check=True)
    result=read(OUT/'cause-recovery.json')
    need(result['SourceSha256']==p['OriginalSourceSha256'] and result['RegistrySha256']==sha(registry) and
        result['DemandSha256']==sha(d/'held-demands.json') and result['DistinctSymbolClocks']==p['HeldDemands'] and
        result['OriginalUsableMarksPreserved'] and result['Orders']==result['SourceBrokerRequests']==0,'VALUATION_CAUSE_RESULT')
    for mode in ('original','alternative'):
        env.pop('MXM_ECONOMIC_ALTERNATE_HELD_FX',None)
        if mode=='alternative':env['MXM_ECONOMIC_ALTERNATE_HELD_FX']='1'
        subprocess.run(['dotnet',REPLAY,'--owner-estate-funding-plan',str(root/'source.json'),str(root/'verified-protection'),
            str(registry),str(d/'funding-demands.json'),str(OUT/('funding-'+mode+'.json'))],env=env,check=True)
    a=read(OUT/'funding-original.json');b=read(OUT/'funding-alternative.json')
    need(a['Demands']==b['Demands']==3 and a['RegistrySha256']==b['RegistrySha256']==sha(registry) and
        b['Supported']>=a['Supported'],'VALUATION_FUNDING_COMPARISON')
    summary={k:v for k,v in result.items() if k!='Rows'}
    summary.update(FundingSupportedBefore=a['Supported'],FundingSupportedAfter=b['Supported'],
        AdditionalFundingDemandsSupported=b['Supported']-a['Supported'],FundingLedgerRestatementCertified=False,
        NewEquityPointsCertified=0,EquityRestatementPending=result['AdditionalResolved']>0,
        NoRepeatedCollection=True,IndependentConfirmation=False)
    write(OUT/'summary.json',summary);print('VALUATION_CAUSE_RECOVERY '+exact_json(summary),flush=True)
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work)
