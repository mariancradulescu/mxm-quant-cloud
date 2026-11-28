"""MSP1 frozen-receipt chronological selection diagnostic, not a funded replay.

Use all 288 original groups and all three scenario books. Select on the original
13-week selection phase only, then inspect the later exposed phase. Never sum
unfunded bps across symbols or label missing outcomes as zero. This diagnostic
cannot establish independent confirmation, new forecasts, or portfolio NET.
"""
import argparse,hashlib,json,zipfile
from decimal import Decimal
from pathlib import Path
ZIP_SHA='0020db24818c91a669e316b8c4d428d102d9411824845ca79e7be80b1772b8d2'
JSON_SHA='7eecc3f8c8fce1fc1d55cf238faebe93dd538686af76a36c086ee8d39edf8d7f'
SCENARIOS=('CENTRAL','ADVERSE','STRESS')
SELECTORS=('PRIMARY_ROBUST','ALL_VARIANTS_ROBUST','CENTRAL_ONLY_DIAGNOSTIC')
def require(x,code):
    if not x:raise ValueError(code)
def verified_receipt(path):
    raw=Path(path).read_bytes();require(hashlib.sha256(raw).hexdigest()==ZIP_SHA,'MSP1_ORIGINAL_ZIP')
    with zipfile.ZipFile(path) as z:
        require(z.namelist()==['multiscale-conditional.public.json'],'MSP1_ORIGINAL_MEMBER')
        body=z.read(z.namelist()[0])
    require(hashlib.sha256(body).hexdigest()==JSON_SHA,'MSP1_ORIGINAL_JSON')
    return json.loads(body,parse_float=Decimal)
def scenario(row):
    n=row['Proposals'];missing=row['MissingOutcomes'];known=row['KnownOutcomes']
    require(n==known+missing,'MSP1_PROPOSAL_RECONCILIATION')
    value=row['ConditionalNetBpsSum']
    require((value is None)==(missing>0),'MSP1_UNKNOWN_NET')
    total=None if value is None else Decimal(str(value))
    return dict(Proposals=n,Known=known,Missing=missing,NetProxyBps=None if total is None else str(total),
        MeanProxyBps=None if total is None or not n else str(total/n))
def score(row,selector):
    if selector=='PRIMARY_ROBUST' and row['Variant']!='PRIMARY_ALL':return None
    cases=[scenario(c) for c in row['Selection']]
    selected=cases[:1] if selector=='CENTRAL_ONLY_DIAGNOSTIC' else cases
    if any(c['MeanProxyBps'] is None or Decimal(c['MeanProxyBps'])<=0 for c in selected):return None
    return min(Decimal(c['MeanProxyBps']) for c in selected)
def choose(rows,selector):
    candidates=[(score(r,selector),r) for r in rows]
    candidates=[(s,r) for s,r in candidates if s is not None]
    candidates.sort(key=lambda x:(-x[0],x[1]['Id'],x[1]['Variant']))
    return (None,len(candidates)) if not candidates else (candidates[0],len(candidates))
def evaluate(receipt):
    require(receipt['ExecutionRunId']==41790872494 and receipt['CostScenarios']==list(SCENARIOS) and
        len(receipt['Groups'])==288 and receipt['OrdersSubmitted']==0 and not receipt['CloudActivated'],'MSP1_ORIGINAL_IDENTITY')
    groups=receipt['Groups'];symbols=sorted({r['Symbol'] for r in groups});require(len(symbols)==12,'MSP1_SYMBOLS')
    require(len({(r['Id'],r['Variant']) for r in groups})==288,'MSP1_GROUP_UNIQUENESS')
    for row in groups:
        for phase in ('Selection','ExposedAudit'):
            require(len(row[phase])==3,'MSP1_SCENARIOS')
            for c in row[phase]:scenario(c)
    outputs=[]
    for selector in SELECTORS:
        decisions=[]
        for symbol in symbols:
            rows=[r for r in groups if r['Symbol']==symbol];require(len(rows)==24,'MSP1_GROUP_COVERAGE')
            selected,n=choose(rows,selector)
            if selected is None:
                decisions.append(dict(Symbol=symbol,Decision='WAIT',EligibleGroups=n));continue
            s,row=selected
            decisions.append(dict(Symbol=symbol,Decision=row['Id'],Variant=row['Variant'],EligibleGroups=n,SelectionScore=str(s),
                Selection={name:scenario(c) for name,c in zip(SCENARIOS,row['Selection'])},
                LaterExposedAudit={name:scenario(c) for name,c in zip(SCENARIOS,row['ExposedAudit'])}))
        active=[r for r in decisions if r['Decision']!='WAIT']
        counts={}
        for case in SCENARIOS:
            values=[r['LaterExposedAudit'][case] for r in active]
            counts[case]=dict(Positive=sum(v['NetProxyBps'] is not None and Decimal(v['NetProxyBps'])>0 for v in values),
                Negative=sum(v['NetProxyBps'] is not None and Decimal(v['NetProxyBps'])<0 for v in values),
                Incomplete=sum(v['NetProxyBps'] is None for v in values),
                ZeroOrCash=sum(v['NetProxyBps'] is not None and Decimal(v['NetProxyBps'])==0 for v in values))
        outputs.append(dict(Selector=selector,ActiveSymbols=len(active),WaitSymbols=len(symbols)-len(active),LaterCounts=counts,Decisions=decisions))
    return dict(Study='MSP1_CHRONOLOGICAL_RECEIPT_SELECTION_1',SourceRun=41790872494,OriginalArtifact=13303256995,
        OriginalZipSha256=ZIP_SHA,OriginalJsonSha256=JSON_SHA,Groups=288,Scenarios=3,Results=outputs,
        Exposure='PROJECT_EXPOSED_DEVELOPMENT',FundedNetEur=None,CommonBookEvaluations=0,IndependentConfirmation=False,
        EconomicPromotion=False,OriginalResultsChanged=False,Orders=0,CloudActivated=False,SourceBrokerRequests=0)
if __name__=='__main__':
    parser=argparse.ArgumentParser();parser.add_argument('archive');parser.add_argument('output');args=parser.parse_args()
    Path(args.output).write_text(json.dumps(evaluate(verified_receipt(args.archive)),indent=2)+'\n')
