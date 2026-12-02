"""Recover malformed phase-map summaries from exact immutable public archives.
No new replay, no new orders, no selection from realized family returns.
"""
import argparse, hashlib, json, os, re, subprocess, tempfile
from pathlib import Path
from zipfile import ZipFile
from collections import Counter, defaultdict
from decimal import Decimal as D
from .owner_durable_trajectory_calibration import PINS as CONTROL, SOURCE
from .merge_eur_scenarios import exact_json
from .decode import need
from .guard import CaptureContractError
from .verified_research_cache import sha

PINS={
    'rotate-S0.zip':(46750801776,15543098011,'02f14575127d1bb1ed051efc867c72490c93b5846a8ae8650b963d0431f3e8e7'),
    'rotate-S1.zip':(46750801776,15544943760,'20eb432728ededc3acdb87fba9ee8b93d3a4e7fa6612080bde9d7a2cf28db7f6'),
    'rotate-S2.zip':(46750801776,15545460344,'48a00145c398df74bd61e4b3a89f0924b38fba63813523904cc185044ccb2a44'),
    'range-target-result.zip':(46748166526,15543039026,'c708dd8774e7fb20a5d2f9ec421e4c51cd8501364213e67cbea4b68145bbda34'),
    'range-target-verified.zip':(46748166526,15541398234,'61f1a9b7ba7b41d0ca24e678f9cfef95c988deec4cb849b845b6ef52cff58d9b'),
    'range-target-plan.zip':(46748166526,15542089171,'af55152217fc2d6447b43e078e385d645c7683138aa61834f8383db4989cc2ed')}
DAY=86400000
def strict(raw):
    def pairs(xs):
        a={}
        for k,v in xs:
            need(k not in a,'DUPLICATE_JSON_KEY')
            a[k]=v
        return a
    def bad(x):raise ValueError('NONFINITE_JSON '+x)
    return json.loads(raw,parse_float=D,object_pairs_hook=pairs,parse_constant=bad)
def repair(raw):
    pattern=rb'("LabelClockPhases"\s*:\s*\{)([^{}]*)(\})'
    def fix(m):
        body=m[2]
        need(re.fullmatch(rb'\s*(?:(?:[0-9]|1[01])\s*:\s*[0-9]+\s*)(?:,\s*(?:[0-9]|1[01])\s*:\s*[0-9]+\s*)*',body) is not None,'PHASE_MAP_SYNTAX')
        return m[1]+re.sub(rb'(?<![0-9])([0-9]+)(?=\s*:)',rb'"\1"',body)+m[3]
    fixed,n=re.subn(pattern,fix,raw)
    need(n==2,'PHASE_MAP_COUNT')
    strict(fixed)
    return fixed
def download(path,pin):
    run,aid,digest=pin;repo=os.environ['GITHUB_REPOSITORY']
    need(repo=='mariancradulescu/mxm-quant-cloud','REPOSITORY')
    pages=json.loads(subprocess.check_output(['gh','api','--paginate','--slurp',f'repos/{repo}/actions/runs/{run}/artifacts?per_page=100']))
    a=[x for page in pages for x in page['artifacts'] if x['id']==aid]
    need(len(a)==1 and int(a[0]['workflow_run']['id'])==run and not a[0]['expired'] and a[0]['digest']=='sha256:'+digest,'ARTIFACT_METADATA')
    with path.open('xb') as f:subprocess.run(['gh','api',f'repos/{repo}/actions/artifacts/{aid}/zip'],stdout=f,check=True)
    need(sha(path)==digest,'ARCHIVE_SHA')
def labels(d):
    rows=d['ObserverReceipts'][0]['Report']['Labels']
    key=lambda x:(x['Symbol'],x['Family'],x['Side'],x['DecisionAt'])
    ix={key(x):x for x in rows}
    need(len(ix)==len(rows) and all(0<x['DecisionAt']<x['ClosedAt']<=x['AvailableAt'] and x['RiskEur']>0 for x in rows),'LABEL_BINDING')
    return ix
def report(root,prior,s):
    p=root/f'rotate-S{s}.zip';q=prior/f'resource-S{s}.zip'
    need(sha(p)==PINS[p.name][2] and sha(q)==CONTROL[q.name][2],'SOURCE_HASH')
    with ZipFile(p) as z,ZipFile(q) as c:
        for zz in (z,c):
            for name in zz.namelist():
                if name.endswith('.json') and not (zz is z and name=='summary.json'):strict(zz.read(name))
        raw=z.read('summary.json');fixed=repair(raw);summary=strict(fixed)
        a=strict(z.read('result.json'));b=strict(c.read('result.json'));plan=strict(z.read('registered-plan.json'));cp=strict(c.read('registered-plan.json'))
        for d,zz,study in [(a,z,'MONETARY_ROTATING_OBSERVER_1'),(b,c,'MONETARY_RESOURCE_FRONTIER_1')]:
            need(d['Study']==study and d['SourceSha256']==SOURCE and d['ProtocolSha256']==hashlib.sha256(zz.read('registered-plan.json')).hexdigest() and d['Stress']==D(s)/2 and d['SharedCapitalEur']==300 and d['Orders']==0 and not d['CloudActivated'] and not d['IndependentConfirmationCertified'] and not d['EconomicPromotionCertified'],'NATIVE_SCOPE')
        need(all(plan[k]==cp[k] for k in ('Start','SelectionFrom','EvaluationFrom','End','OriginalInstruments','EvidenceManifestSha256')),'CLOCK_BINDING')
        x,y=labels(a),labels(b);common=x.keys()&y.keys()
        need(all(x[k]==y[k] for k in common),'COMMON_LABEL_CONFLICT')
        for d,field,ix in [(a,'ObserverAlternative',x),(b,'ObserverControl',y)]:
            o=summary[field]
            need(o['Labels']==len(ix) and o['LabelClockPhases']==dict(Counter(str(k[3]%3600000//300000) for k in ix)) and o['LabelCountsByFamily']==dict(Counter(k[1] for k in ix)) and o['Counts']==d['ObserverReceipts'][0]['Report']['Counts'],'PHASE_SUMMARY_BINDING')
        for d,book in [(a,summary['Alternatives'][0]),(b,summary['Control'])]:
            native=next(v for v in d['CommonBooks'] if v['Id']==book['Id'])
            need(all(native['Result'].get(k)==v for k,v in book['Result'].items()) and native['HeldOutMonetary']==book['Later'],'MONEY_SUMMARY_BINDING')
        with (root/f'rotate-S{s}-recovered-summary.json').open('xb') as f:f.write(fixed)
    fam=[]
    for family in sorted({k[1] for k in x.keys()|y.keys()}):
        ax={k for k in x if k[1]==family};by={k for k in y if k[1]==family}
        def stats(ix,keys):
            rows=[ix[k] for k in keys]
            return dict(Labels=len(rows),Days=len({r['DecisionAt']//DAY for r in rows}),Symbols=len({r['Symbol'] for r in rows}),
                Gross=sum((D(r['GrossEur']) for r in rows),D(0)),Net=sum((D(r['NetEur']) for r in rows),D(0)))
        fam.append(dict(Family=family,Fixed=stats(y,by),Rotating=stats(x,ax),IdenticalCommon=len(ax&by),
            FixedOnly=stats(y,by-ax),RotatingOnly=stats(x,ax-by),Union=len(ax|by)))
    return dict(Scenario=s,Fixed=len(y),Rotating=len(x),IdenticalCommon=len(common),Union=len(x.keys()|y.keys()),Families=fam,
        OriginalArchiveSha256=sha(p),OriginalSummarySha256=hashlib.sha256(raw).hexdigest(),RecoveredSummarySha256=hashlib.sha256(fixed).hexdigest(),
        OriginalNativeResultSha256=hashlib.sha256(ZipFile(p).read('result.json')).hexdigest())
def selftest():
    with tempfile.TemporaryDirectory() as t:
        p=Path(t)/'evidence'/'new';p.mkdir(parents=True,exist_ok=False)
        try:p.mkdir(parents=True,exist_ok=False)
        except FileExistsError:pass
        else:raise AssertionError('OVERWRITE')
        r=b'{"LabelClockPhases":{0:2},"Nested":{"LabelClockPhases":{11:3}},"Money":1.234567890123456789}'
        assert strict(repair(r))['Money']==D('1.234567890123456789')
        for bad in (r.replace(b'11:3',b'12:3'),r.replace(b'0:2',b'0:2,0:4')):
            try:repair(bad)
            except (ValueError,CaptureContractError):pass
            else:raise AssertionError('INVALID_JSON_ACCEPTED')
def evaluate(root,prior):
    root.mkdir(parents=True,exist_ok=False)
    for n,pin in PINS.items():download(root/n,pin)
    rows=[report(root,prior,s) for s in range(3)]
    result=dict(Study='OWNER_ROTATING_OBSERVER_FROZEN_RECOVERY_1',Archives=PINS,Scenarios=rows,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False,
        Note='Union and common label counts are conditional simulated episodes, not additive funded returns or independent samples.')
    # Convert tuples of pins to lists before exact serialization.
    result['Archives']={k:list(v) for k,v in PINS.items()}
    path=root/'summary.json'
    with path.open('x') as f:f.write(exact_json(result)+'\n')
    strict(path.read_bytes())
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--root',type=Path);a.add_argument('--prior',type=Path);v=a.parse_args();selftest()
    if v.stage=='evaluate':evaluate(v.root,v.prior)
