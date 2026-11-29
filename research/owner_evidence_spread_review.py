"""Review asynchronous quote evidence and retain all instruments for reevaluation."""
import argparse,os,subprocess
from collections import Counter
from decimal import Decimal
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_evidence_feasibility_priority as prior
from . import owner_estate_staged_recovery as staged
from .owner_pav1_market_time import REPLAY
REG=Path('research/evidence_spread_review_1.json')
OUT=Path('evidence-spread-review-public')
def check():
    p=read(REG);prior.check()
    need(p['Study']=='OWNER_EVIDENCE_SPREAD_REVIEW_1' and p['ParentRun']==46197469990 and
        p['ParentArtifact']==15283264884 and len(p['ParentSha256'])==64 and p['Orders']==p['SourceBrokerRequests']==0 and
        not p['CloudActivated'] and p['DeepCollectionTarget'] is None,'SPREAD_REVIEW_REGISTRATION')
    return p
def review(row,metrics):
    r=dict(row)
    if not metrics:return r
    r['MonetarySelectionEvidence']=metrics
    r['SpreadEvidenceReview']='MATCHED_NONZERO_PROXY_PRESENT' if metrics['PositiveWithNonzeroMatchedQuote'] else 'NO_MATCHED_NONZERO_POSITIVE_PROXY'
    r['ExecutableZeroSpreadCertified']=False
    if r['EconomicResearchClass']=='DIRECT_PROMISING_EXPOSED_CONDITIONAL' and not metrics['PositiveWithNonzeroMatchedQuote']:
        r['EconomicResearchClass']='CONTEXT_OR_PRELIMINARY_RESEARCH'
        r['Reasons']=list(r['Reasons'])+['DIRECT_PRIORITY_REQUIRES_SPREAD_PROVENANCE_REVIEW_NOT_PERMANENT_EXCLUSION']
    return r
def rank(work):
    p=check();base=prior.check();root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==base['SourceSha256'] and receipt['ProtocolSha256']==base['ProtocolSha256'],'SPREAD_REVIEW_SOURCE')
    verified_download(p['ParentArtifact'],p['ParentRun'],p['ParentSha256'],work/'prior')
    original=read(work/'prior/native-feasibility.json');rows=read(work/'prior/ranked-inventory.json')
    need(original['SourceSha256']==base['SourceSha256'] and original['ProtocolSha256']==base['ProtocolSha256'] and len(rows)==5343,'SPREAD_REVIEW_PARENT')
    OUT.mkdir();native=OUT/'native-feasibility.json';env=dict(os.environ);env.pop('R3_CUSTODY_PRIVATE_KEY_PEM',None)
    subprocess.run(['dotnet',REPLAY,'--owner-selection-feasibility',str(root/'plan.json'),str(root/'source.json'),str(native),str(root/'verified-protection')],env=env,check=True)
    n=read(native)
    need(n['SourceSha256']==base['SourceSha256'] and n['ProtocolSha256']==base['ProtocolSha256'] and n['Orders']==0 and not n['CloudActivated'],'SPREAD_REVIEW_NATIVE')
    metrics={x['Symbol']:x['Metrics'] for x in n['Markets']};old={x['Symbol']:x['Metrics'] for x in original['Markets']}
    need(len(metrics)==61 and set(metrics)==set(old),'SPREAD_REVIEW_SCOPE')
    for name,m in metrics.items():
        need(all(m[k]==v for k,v in old[name].items()),'SPREAD_REVIEW_ORIGINAL_METRIC_PARITY')
        need(m['ZeroSpread']+m['NonzeroSpread']==m['Quoted'] and m['ZeroSameTimestamp']+m['ZeroDifferentTimestamp']==m['ZeroSpread'] and
            m['PositiveWithNonzeroMatchedQuote']+m['PositiveWithZeroMatchedQuote']+m['PositiveWithoutMatchedQuote']==m['Positive'],'SPREAD_REVIEW_PARTITION')
    revised=[review(r,metrics.get(r['Symbol'])) for r in rows]
    def key(r):
        m=r.get('MonetarySelectionEvidence',{});s=m.get('Scheduled',0);ratio=m.get('MedianRangeToCost')
        return (r['EconomicResearchClass']!='DIRECT_PROMISING_EXPOSED_CONDITIONAL',-Decimal(m.get('PositiveWithNonzeroMatchedQuote',0))/max(1,s),
            ratio is None,-(ratio or 0),r['EvidencePriorityRank'])
    revised.sort(key=key)
    for i,r in enumerate(revised,1):r['SpreadReviewPriorityRank']=i
    summary=dict(Study=p['Study'],SourceSha256=base['SourceSha256'],ProtocolSha256=base['ProtocolSha256'],Inventory=len(revised),
        Classes=dict(Counter(r['EconomicResearchClass'] for r in revised)),EURUSD=metrics.get('EURUSD'),
        DirectPriorities=[dict(Symbol=r['Symbol'],Metrics=r['MonetarySelectionEvidence']) for r in revised if r['EconomicResearchClass']=='DIRECT_PROMISING_EXPOSED_CONDITIONAL'],
        OriginalMetricParity=True,ExecutableZeroSpreadCertified=False,SameTimestampNotExecutionProof=True,ObservedTickActivityNotLiquidity=True,
        DeepCollectionTarget=None,Orders=0,CloudActivated=False,IndependentConfirmation=False)
    write(OUT/'ranked-inventory.json',revised);write(OUT/'summary.json',summary);print('SPREAD_REVIEW '+exact_json(summary),flush=True)
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','rank']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='rank':rank(v.work)
