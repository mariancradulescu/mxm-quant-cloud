"""Revalue immutable books with separately witnessed fresh sides, preserving prior values."""
import argparse,os
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_estate_frozen_recovery as base
PINS=[(15392996395,'d7e234fdb4dc0149300e3c0464825205d74fa88998fe410b9573c3b5d8c328a3'),
(15392766106,'abb6ece596e002df8b942b7e56bb5f282dcbe42f6f254587f5ca3102477c1158'),
(15393465986,'84092ab9302bb814d2a499b52ea775c26fbfd619d6a3a2e3cc4279d5f4a3c4ce')]
RUN=46445721130
OUT=Path('estate-composed-sides-public')
def check():base.check();need(len(PINS)==3 and all(len(x[1])==64 for x in PINS),'COMPOSED_SIDE_REGISTRATION')
def evaluate(work,stress):
    check();work.mkdir();aid,digest=PINS[stress];old=work/'original'
    verified_download(aid,RUN,digest,old)
    baseline=read(old/'summary.json');need(baseline['Stress']==stress and baseline['Books']==4 and
        baseline['Orders']==0 and baseline['OriginalPoliciesReplayed']==0,'COMPOSED_SIDE_CONTROL')
    base.OUT=OUT;os.environ['MXM_ECONOMIC_COMPOSE_HELD_SIDES']='1'
    base.evaluate(work/'native',stress)
    now=read(OUT/'summary.json');need(now['RegistrySha256']==baseline['RegistrySha256'],'COMPOSED_SIDE_REGISTRY')
    oldrows={r['Id']:r for r in baseline['Results']};rows=[]
    for r in now['Results']:
        p=oldrows[r['Id']];need(r['EventChainHash']==p['EventChainHash'] and r['CashEur']==p['CashEur'] and
            r['OriginalReportSha256']==p['OriginalReportSha256'] and r['CheckpointSha256']==p['CheckpointSha256'] and
            r['UnknownBefore']==p['UnknownBefore'],'COMPOSED_SIDE_ORIGINAL_BOOK')
        a=read(old/(r['Id']+'-equity.json'));b=read(OUT/(r['Id']+'-equity.json'))
        prior={x['At']:x['EquityEur'] for x in a['Changes']};current={x['At']:x['EquityEur'] for x in b['Changes']}
        # Existing already recovered values cannot be revised silently.
        need(all(current.get(t)==v for t,v in prior.items()),'COMPOSED_SIDE_PRIOR_EQUITY_PARITY')
        rows.append(dict(Id=r['Id'],PreviousRecovered=len(prior),Recovered=len(current),AdditionalRecovered=len(current)-len(prior),UnknownAfter=r['UnknownAfter']))
    write(OUT/'composition-summary.json',dict(Stress=stress,Books=len(rows),Results=rows,AdditionalRecovered=sum(r['AdditionalRecovered'] for r in rows),
        OriginalRegistryUnchanged=True,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,ContinuousDrawdownCertified=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);a.add_argument('--stress',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.stress)
