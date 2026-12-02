"""Fixed, rotating and deduplicated conditional-label transfer; historic estate recurrence.
Same targets, strict maturity, no policy replay, no retrospective model selection.
"""
import argparse, hashlib
from pathlib import Path
from collections import defaultdict, Counter
from decimal import Decimal as D
from zipfile import ZipFile
from .decode import need
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_rotating_observer_frozen_recovery import PINS, CONTROL, SOURCE, strict, download, labels
DAY=86400000
ESTATE=(46191491520,15283736752,'9dbef8a1358d59328ad169f21700f9aa1aa5e253060f698fd8d012b920a78bf0')
EARLIER=(45902423354,15157818327,'8916d4536d565133a0c0a42c61ac3cb54785083db5e35fcddd567367384ea28d')
class Bucket:
    def __init__(self):self.days={};self.total=D(0)
    def add(self,t,y):
        d=t//DAY;s,n=self.days.get(d,(D(0),0));self.total-=s/n if n else 0
        s+=y;n+=1;self.days[d]=(s,n);self.total+=s/n
    def mean(self):return self.total/len(self.days)
class Model:
    def __init__(self,rows):
        self.rows=sorted(rows,key=lambda x:(x['AvailableAt'],x['PositionId']));self.i=0
        self.pool=defaultdict(Bucket);self.local=defaultdict(Bucket);self.latest=-1
    def predict(self,t,k):
        while self.i<len(self.rows) and self.rows[self.i]['AvailableAt']<t:
            x=self.rows[self.i];self.i+=1;self.latest=x['AvailableAt']
            y=D(x['NetEur'])/D(x['RiskEur'])
            self.pool[x['Family'],x['Side']].add(x['AvailableAt'],y)
            self.local[x['Symbol'],x['Family'],x['Side']].add(x['AvailableAt'],y)
        need(self.latest<t,'UNION_STRICT_MATURITY')
        b=self.pool.get(k[1:]);a=self.local.get(k)
        if b is None:return None
        p=b.mean()
        return (a.total+3*p)/(len(a.days)+3) if a else p
def bound(path,pin,member,study,s):
    need(sha(path)==pin[2],'UNION_ARCHIVE_HASH')
    with ZipFile(path) as z:
        d=strict(z.read(member));p=strict(z.read('registered-plan.json'))
        need(d['Study']==study and d['Exposure']=='PROJECT_EXPOSED_CONDITIONAL_DEVELOPMENT' and
            d['ProtocolSha256']==hashlib.sha256(z.read('registered-plan.json')).hexdigest() and d['Stress']==D(s)/2 and
            d['SharedCapitalEur']==300 and d['Orders']==0 and not d['CloudActivated'] and
            not d['IndependentConfirmationCertified'] and not d['EconomicPromotionCertified'],'UNION_NATIVE_SCOPE')
    return d,p
def compare(fixed,rot,s):
    a,p=bound(fixed,CONTROL[fixed.name],'result.json','MONETARY_RESOURCE_FRONTIER_1',s)
    b,q=bound(rot,PINS[rot.name],'result.json','MONETARY_ROTATING_OBSERVER_1',s)
    need(a['SourceSha256']==b['SourceSha256']==SOURCE and
        all(p[k]==q[k] for k in ('Start','SelectionFrom','EvaluationFrom','End','OriginalInstruments','EvidenceManifestSha256')),'UNION_SOURCE_SCOPE')
    x,y=labels(a),labels(b);common=x.keys()&y.keys()
    need(all(x[k]==y[k] for k in common),'UNION_DUPLICATE_CONFLICT')
    u=x|y;models=[Model(v.values()) for v in (x,y,u)];targets=[]
    for row in u.values():
        targets.append((row['DecisionAt'],(row['Symbol'],row['Family'],row['Side']),D(row['NetEur'])/D(row['RiskEur']),'OBSERVER'))
    for d in (a,b):
        book=d['CommonBooks'][0];ads={v['PositionId']:v for v in book['Details']['Admissions']}
        for row in book['Details']['Episodes']:
            if row['NetEur'] is None:continue
            ad=ads[row['PositionId']]
            need(ad['DecisionAt']<row['OpenAt']<=row['CloseAt']<=row['ReconciledAt'] and ad['FillAt']==row['OpenAt'] and
                row['ReservedRiskAtFillEur']>0 and ad['Symbol']==row['Symbol'] and ad['Side']==row['Side'],'UNION_FUNDED_BINDING')
            targets.append((ad['DecisionAt'],(row['Symbol'],row['Family'],row['Side']),D(row['NetEur'])/D(row['ReservedRiskAtFillEur']),book['Id']))
    groups=defaultdict(lambda:defaultdict(lambda:[0,D(0),D(0),D(0),D(0),D(0),D(0)]));unknown=Counter()
    for t,k,actual,pop in sorted(targets,key=lambda x:x[0]):
        pred=[m.predict(t,k) for m in models]
        if t<p['EvaluationFrom']:continue
        for g in [(pop,'ALL'),(pop,k[1]),(pop,'PHASE_'+str(t%3600000//300000))]:
            if None in pred:unknown[g]+=1;continue
            row=groups[g][t//DAY];row[0]+=1
            for j,v in enumerate(pred):row[1+j]+=abs(v-actual);row[4+j]+=(v-actual)**2
    out=[]
    for g in sorted(groups.keys()|unknown.keys()):
        days=groups[g]
        def means(cols):return [sum((v[j]/v[0] for v in days.values()),D(0))/len(days) for j in cols] if days else None
        out.append(dict(Population=g[0],Group=g[1],N=sum(v[0] for v in days.values()),Unknown=unknown[g],Days=len(days),
            DayBalancedMAE=means((1,2,3)),DayBalancedMSE=means((4,5,6))))
    return dict(Scenario=s,Fixed=len(x),Rotating=len(y),Common=len(common),Union=len(u),
        ModelOrder=['FIXED','ROTATING','DEDUPLICATED_UNION'],Reports=out,FundedTargetsNeverTraining=True)
def recurrence(path,pin,member,study):
    books=[]
    for s in range(3):
        d,p=bound(path,pin,member.format(s),study,s)
        for b in d['CommonBooks']:
            if b['Id'].startswith('CASH'):continue
            r=b['Result'];w=r['Weeks']
            books.append(dict(Scenario=s,Id=b['Id'],SourceSha256=d['SourceSha256'],Closed=r['Closed'],
                Gross=r['ClosedGrossEur'],ClosedNet=r['ClosedNetEur'],TerminalNet=r['AllTerminalNetEur'],
                Weeks=w,PositiveGrossWeeks=sum(x['GrossEur'] is not None and x['GrossEur']>0 for x in w),
                PositiveNetWeeks=sum(x['NetEur'] is not None and x['NetEur']>0 for x in w),RegisteredWeeks=len(w),
                Hard21=r['Hard21AllFullRegisteredWeeks'],UnknownEquityClocks=r['UnknownEquityClocks'],
                ByMarketFamily=r['ByMarketFamily']))
    return dict(Study=study,ArchiveSha256=sha(path),Books=books,Count=len(books),
        GrossPositive=sum(x['Gross']>0 for x in books),KnownClosedNet=sum(x['ClosedNet'] is not None for x in books),
        ClosedNetPositive=sum(x['ClosedNet'] is not None and x['ClosedNet']>0 for x in books),
        AllRegisteredGrossWeeksPositive=sum(x['PositiveGrossWeeks']==x['RegisteredWeeks'] and x['RegisteredWeeks']>0 for x in books))
def check():
    b=Bucket();b.add(1,D(1));b.add(2,D(3));b.add(DAY,D(5));assert b.mean()==D('3.5')
    m=Model([dict(AvailableAt=3,PositionId='a',Symbol='X',Family='F',Side=1,NetEur=2,RiskEur=1)])
    assert m.predict(3,('X','F',1)) is None and m.predict(4,('X','F',1))==2
def evaluate(root,fixed,rot,earlier):
    root.mkdir(parents=True,exist_ok=False)
    e=root/'full-estate-monetary-public.zip';download(e,ESTATE)
    r=[compare(fixed/f'resource-S{s}.zip',rot/f'rotate-S{s}.zip',s) for s in range(3)]
    result=dict(Study='OWNER_OBSERVER_UNION_ESTATE_RECURRENCE_1',Comparisons=r,
        Estate=[recurrence(e,ESTATE,'S{}-result.json','MONETARY_FULL_ESTATE_COMPETITION_1'),
            recurrence(earlier/'earlier-lifecycle-economic.zip',EARLIER,'S{}.json','MONETARY_EARLIER_LIFECYCLE_ESTIMATION_1')],
        OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False,
        Note='Equal-day means of normalized conditional monetary labels; no independent observations or additive funded capital. Earlier and recent domains separate. No policy selection.')
    write(root/'summary.json',result);strict((root/'summary.json').read_bytes())
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--root',type=Path);a.add_argument('--fixed',type=Path);a.add_argument('--rotating',type=Path);a.add_argument('--earlier',type=Path);v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.root,v.fixed,v.rotating,v.earlier)
