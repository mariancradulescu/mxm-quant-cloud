"""Pair original admissions and complete outcomes; never infer rejection from absence."""
import argparse
from collections import defaultdict,Counter
from decimal import Decimal,localcontext
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_pav1_asymmetric_path as asym
from . import owner_pav1_normalized_transition as norm
from .owner_norm_risk_asymmetry import native_sum
D=Decimal
RUN=46501130978
PINS=[(15419046363,'e62a8496cb6f3dcddb1a9ea0ffed20a59889daffc88cfd26047de49ee1abf7cb'),
(15418382157,'f813b8b3a2aaf876e31f7a4c5609ec872b9864d2b6e3c79c6dce0630be2bd7b4'),
(15418842386,'04c9ceeb2151367e04a206f7bc6fce648df3548779015155f6af828a02137e58')]
OUT=Path('pav1-common-opportunity-public')
def admission_key(a,family):
    return a['Symbol'],family,a['Side'],a['DecisionAt']
def index(book):
    details=book['Details'];episodes={x['PositionId']:x for x in details['Episodes']}
    need(len(episodes)==len(details['Episodes'])==book['Result']['Closed'],'PAIR_EPISODE_INVENTORY')
    forecasts=defaultdict(list)
    for f in book['Forecasts']:
        forecasts[f['Symbol'],f['Family'],f['Side'],f['DecisionAt']].append(f)
    rows={};ids=set()
    for a in details['Admissions']:
        pid=a['PositionId'];need(pid not in ids,'PAIR_DUPLICATE_ADMISSION');ids.add(pid)
        ep=episodes.get(pid)
        family=book['Profile']['EconomicMechanism'];k=admission_key(a,family)
        need(k not in rows,'PAIR_DUPLICATE_KEY')
        if ep is not None:
            need(ep['Symbol']==a['Symbol'] and ep['Family']==family and ep['Side']==a['Side'] and
                a['DecisionAt']<=a['FillAt']==ep['OpenAt']<=ep['CloseAt'],'PAIR_EPISODE_BINDING')
        fs=forecasts[k];need(len(fs)<=1,'PAIR_FORECAST_AMBIGUITY')
        f=fs[0] if fs else None
        if f is not None:
            need(f['ClosedAt']==(ep['CloseAt'] if ep else None) and
                f['RealizedNetEur']==(ep['NetEur'] if ep else None),'PAIR_FORECAST_OUTCOME_BINDING')
        rows[k]=dict(Admission=a,Episode=ep,Forecast=f)
    need(set(episodes)<=ids,'PAIR_CLOSURE_WITHOUT_ADMISSION')
    values=[x['NetEur'] for x in details['Episodes']]
    need((None if any(x is None for x in values) else native_sum(values))==book['Result']['ClosedNetEur'],'PAIR_NET_RECONCILIATION')
    return rows
def sums(rows):
    filled=[x for x in rows if x['Admission']['FillAt'] is not None]
    closed=[x['Episode'] for x in filled if x['Episode'] is not None]
    known=[x['NetEur'] for x in closed if x['NetEur'] is not None]
    return dict(Admissions=len(rows),Filled=len(filled),Closed=len(closed),Known=len(known),
        KnownNetSubtotal=sum(known,D(0)),AllClosedNet=sum(known,D(0)) if len(known)==len(closed) else None,
        Positive=sum(x>0 for x in known),Negative=sum(x<0 for x in known),
        Gross=sum((x['GrossEur'] for x in closed),D(0)),ExitReasons=dict(Counter(x['ExitReason'] for x in closed)))
def compare(a,b,split):
    result=[];witnesses=[]
    for phase in ('SELECTION','LATER'):
        keys={k for k in a.keys()|b.keys() if (k[3]<split)==(phase=='SELECTION')}
        shared=keys&a.keys()&b.keys();onlya=keys&a.keys()-b.keys();onlyb=keys&b.keys()-a.keys()
        groups=defaultdict(list)
        for k in sorted(shared):
            x,y=a[k],b[k];ea,eb=x['Episode'],y['Episode']
            same=x['Admission']['FillAt']==y['Admission']['FillAt'] and x['Admission']['Units']==y['Admission']['Units']
            paired=ea is not None and eb is not None and ea['NetEur'] is not None and eb['NetEur'] is not None
            if paired:
                groups['SAME_FILL_CLOCK_AND_UNITS' if same else 'DIFFERENT_FILL_CLOCK_OR_UNITS'].append(eb['NetEur']-ea['NetEur'])
            witnesses.append(dict(Phase=phase,Key=list(k),Class='SHARED_ADMISSION',SameFillClockAndUnits=same,
                Control=x,Alternative=y))
        for keys2,side,data in [(onlya,'CONTROL_ONLY_ADMISSION',a),(onlyb,'ALTERNATIVE_ONLY_ADMISSION',b)]:
            for k in sorted(keys2):
                witnesses.append(dict(Phase=phase,Key=list(k),Class=side,Observed=data[k],OtherDecisionUnknown=True))
        result.append(dict(Phase=phase,SharedControl=sums([a[k] for k in shared]),SharedAlternative=sums([b[k] for k in shared]),
            ControlOnly=sums([a[k] for k in onlya]),AlternativeOnly=sums([b[k] for k in onlyb]),
            MatchedClosedDelta=[dict(Kind=k,Count=len(v),NetDelta=sum(v,D(0))) for k,v in sorted(groups.items())]))
    return dict(Phases=result,Witnesses=witnesses)
def check():
    asym.check()
    a=dict(Admission=dict(FillAt=11,Units=1),Episode=dict(NetEur=D(2),GrossEur=D(3),ExitReason='TARGET'),Forecast=None)
    b=dict(a,Episode=dict(a['Episode'],NetEur=D(-1)))
    k=('X','P',1,10);q=('X','P',1,12)
    z=compare({k:a,q:a},{k:b},12)
    assert z['Phases'][0]['MatchedClosedDelta'][0]['NetDelta']==-3 and z['Phases'][1]['ControlOnly']['Admissions']==1
def evaluate(work):
    check();work.mkdir();OUT.mkdir();p=asym.check();reports=[]
    for i,(aid,digest) in enumerate(PINS):
        c=p['ParentArtifacts'][i];root=work/f'control-{i}';other=work/f'alternative-{i}'
        verified_download(c['Id'],p['ParentRun'],c['Sha256'],root);verified_download(aid,RUN,digest,other)
        original=read(root/'result.json');alternative=read(other/'result.json')
        for d,folder,study in [(original,root,norm.check()['Study']),(alternative,other,p['Study'])]:
            need(d['Study']==study and d['ProtocolSha256']==sha(folder/'registered-plan.json') and
                d['SourceSha256']==norm.check()['SourceSha256'] and d['Stress']==D(i)/2 and d['Orders']==0 and not d['CloudActivated'],'PAIR_ARCHIVE_BINDING')
        need(original['SelectionFrom']==alternative['SelectionFrom'] and original['EvaluationFrom']==alternative['EvaluationFrom'] and original['End']==alternative['End'],'PAIR_CLOCK_SCOPE')
        books={x['Id']:x for x in alternative['CommonBooks']}
        ctrl=next(b for b in original['CommonBooks'] if b['Id']=='PAV1_NORM_RISK_25')
        comparisons=[(ctrl,books['PAV1_ASYMMETRIC_ENTRY_25']),(books['PAV1_ASYMMETRIC_ENTRY_25'],books['PAV1_ASYMMETRIC_HOLD_25'])]
        for a,b in comparisons:
            z=compare(index(a),index(b),original['EvaluationFrom'])
            name=f'S{i}-{b["Id"]}-pairs.json';write(OUT/name,z)
            reports.append(dict(Stress=i,Control=a['Id'],Alternative=b['Id'],WitnessFile=name,Phases=z['Phases']))
    write(OUT/'summary.json',dict(Study='PAV1_COMMON_OPPORTUNITY_ATTRIBUTION_1',Reports=reports,
        MissingAdmissionIsNotPredictorRejection=True,SameClockFillIsNotSameLifecycle=True,DescriptiveOnly=True,
        OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False))
    print('PAV1_PAIRED_REPORTS',len(reports),flush=True)
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work)
