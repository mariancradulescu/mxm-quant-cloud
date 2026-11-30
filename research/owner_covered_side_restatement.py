"""Restate immutable original books with complete latest-side proof and a fresh opposite update."""
import argparse,os
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_estate_frozen_recovery as frozen
from . import owner_estate_composed_sides as control
REG=Path('research/covered_side_restatement_1.json');OUT=Path('covered-side-restatement-public')
def check():
    p=read(REG);frozen.check()
    need(p['Study']=='OWNER_COVERED_SIDE_RESTATEMENT_1' and p['MaximumCoveredWallAgeMs']==7200000 and
        p['MaximumFreshOppositeAgeMs']==30000 and p['RequireOfficialOpenUnambiguousCalendar'] and
        p['RequireContinuousUnambiguousOpenGrid'] and p['SourceBrokerRequests']==p['Orders']==0 and not p['CloudActivated'] and not p['AdmissionPolicyReevaluated'],
        'COVERED_SIDE_RESTATEMENT_REGISTRATION')
    return p
def evaluate(work,stress):
    check();work.mkdir();aid,digest=control.PINS[stress]
    verified_download(aid,control.RUN,digest,work/'control')
    baseline=read(work/'control/summary.json')
    need(baseline['Stress']==stress and baseline['Books']==4 and baseline['Orders']==0 and
        baseline['OriginalPoliciesReplayed']==0,'COVERED_SIDE_ORIGINAL_BOOKS')
    os.environ['MXM_ECONOMIC_COMPOSE_HELD_SIDES']='1';os.environ['MXM_ECONOMIC_COVERED_SIDE_MARKS']='1'
    frozen.OUT=OUT;frozen.evaluate(work/'native',stress)
    now=read(OUT/'summary.json');need(now['RegistrySha256']==baseline['RegistrySha256'],'COVERED_SIDE_SAME_REGISTRY')
    old={x['Id']:x for x in baseline['Results']};rows=[]
    for r in now['Results']:
        a=old[r['Id']]
        need(all(r[k]==a[k] for k in ('EventChainHash','CashEur','OriginalReportSha256','CheckpointSha256','UnknownBefore')),
            'COVERED_SIDE_ORIGINAL_EVENT_CASH_IDENTITY')
        before=read(work/'control'/(r['Id']+'-equity.json'));after=read(OUT/(r['Id']+'-equity.json'))
        previous={x['At']:x['EquityEur'] for x in before['Changes']};current={x['At']:x['EquityEur'] for x in after['Changes']}
        need(all(current.get(t)==v for t,v in previous.items()),'COVERED_SIDE_PRIOR_EQUITY_PARITY')
        rows.append(dict(Id=r['Id'],PreviousRecovered=len(previous),Recovered=len(current),AdditionalRecovered=len(current)-len(previous),
            UnknownAfter=r['UnknownAfter'],SampledDrawdownWithRecoveredMarks=r['SampledDrawdownWithRecoveredMarks']))
    summary=dict(Study=check()['Study'],Stress=stress,Books=len(rows),Results=rows,
        AdditionalRecovered=sum(r['AdditionalRecovered'] for r in rows),RegistrySha256=now['RegistrySha256'],
        OriginalKnownEquityPreserved=True,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,
        NewQuoteOrExecutionInferred=False,Orders=0,CloudActivated=False,ContinuousDrawdownCertified=False)
    write(OUT/'covered-side-summary.json',summary);print('COVERED_SIDE_RESTATEMENT '+exact_json(summary),flush=True)
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path)
    a.add_argument('--stress',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.stress)
