"""Consolidate completed exact-engine comparison without executing any policy."""
import argparse,os
from pathlib import Path
from decimal import Decimal
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .owner_earlier_lifecycle_digest_recovery import verified_download
REG=Path('research/pav1_engine_regression_consolidation_1.json')
def main():
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','consolidate']);a.add_argument('--work',type=Path);a=a.parse_args()
    p=read(REG);need(p['Study']=='PAV1_EXACT_ENGINE_REGRESSION_CONSOLIDATION_1' and len(p['Artifacts'])==3 and
        p['Orders']==p['Replays']==0 and not p['CloudActivated'],'REGRESSION_CONSOLIDATION_SCOPE')
    if a.stage=='check':return
    a.work.mkdir(mode=0o700,parents=True);rows=[];revisions=set()
    for i,s in enumerate(p['Artifacts']):
        d=a.work/f'S{i}';verified_download(s['Id'],p['Run'],s['Sha256'],d)
        r=read(d/f'S{i}-comparison.json');result=read(d/f'S{i}-current-result.json')
        need(r['Stress']==result['Stress']==[0,Decimal('.5'),1][i] and r['SourceSha256']==result['SourceSha256']==p['SourceSha256'] and
             r['ProtocolSha256']==result['ProtocolSha256']==p['ProtocolSha256'] and r['Count']==len(r['Books'])==15 and
             result['SharedPortfolioEvaluations']==15 and r['Orders']==result['Orders']==0 and not r['CloudActivated'] and not result['CloudActivated'],
             'REGRESSION_CONSOLIDATION_IDENTITY')
        revisions.add((r['OriginalRevision'],r['CurrentRevision']))
        actual={x['Id']:x['Result'] for x in result['CommonBooks']}
        for b in r['Books']:
            need(all(actual[b['Id']][k]==v for k,v in b['Current'].items()),'REGRESSION_CONSOLIDATION_BOOK_PARITY')
            rows.append(dict(Stress=r['Stress'],**b))
    need(len(rows)==45 and len(revisions)==1 and len({(r['Id'],r['Stress']) for r in rows})==45,'REGRESSION_CONSOLIDATION_ALL')
    summary=dict(Study=p['Study'],Run=p['Run'],SourceSha256=p['SourceSha256'],ProtocolSha256=p['ProtocolSha256'],
        OriginalRevision=next(iter(revisions))[0],CurrentRevision=next(iter(revisions))[1],Books=len(rows),
        ExactReportedFields=sum(b['ExactReportedFields'] for b in rows),EventChainEqual=sum(b['EventChainEqual'] for b in rows),
        KnownClosedNetPairs=sum(b['Delta']['ClosedNetEur'] is not None for b in rows),
        IncreasedClosedNet=sum(b['Delta']['ClosedNetEur'] is not None and b['Delta']['ClosedNetEur']>0 for b in rows),
        DecreasedClosedNet=sum(b['Delta']['ClosedNetEur'] is not None and b['Delta']['ClosedNetEur']<0 for b in rows),
        Rows=rows,EconomicPolicyReplays=0,IndependentConfirmation=False,EconomicPromotion=False,Orders=0,CloudActivated=False)
    out=Path('pav-regression-consolidated-public');out.mkdir();write(out/'summary.json',summary)
    print('PAV_ENGINE_CONSOLIDATION '+exact_json({k:v for k,v in summary.items() if k!='Rows'}),flush=True)
    for r in rows:
        print('PAV_ENGINE_BOOK '+exact_json(dict(Id=r['Id'],Stress=r['Stress'],
            OldNet=r['Original']['ClosedNetEur'],NewNet=r['Current']['ClosedNetEur'],Delta=r['Delta']['ClosedNetEur'],
            OldClosed=r['Original']['Closed'],NewClosed=r['Current']['Closed'],OldUnknown=r['Original']['UnknownEquityClocks'],
            NewUnknown=r['Current']['UnknownEquityClocks'],OldTerminal=r['Original']['AllTerminalNetEur'],NewTerminal=r['Current']['AllTerminalNetEur'],
            EventChainEqual=r['EventChainEqual'])),flush=True)
if __name__=='__main__':main()
