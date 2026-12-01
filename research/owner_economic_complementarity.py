"""Reanalyse frozen exposed-development books without replay or synthetic pooling."""
import argparse
import hashlib
import itertools
import json
from collections import defaultdict
from decimal import Decimal as D, localcontext
from pathlib import Path
from zipfile import ZipFile

SOURCE = '8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4'
PINS = {
    'range-S0.zip': (15432102435, '7f4fcf4fa7cef3c7124c98e4cc96c06260a0ca260d8c7cf129bd5533ea91ec8e', 0),
    'range-S1.zip': (15431653689, '55f94e838c562f24d2052755d92789e837b72ddb22a4d7740a1c3e2ff5bb1abc', 1),
    'range-source-geometry-S2-public.zip': (15433390281, '845624423f2f131e7322f007a6fc7f071704c362116c7bb2bed5180cb993007d', 2),
    'complementary-S0.zip': (15430872051, 'd3de38a11b203d3a17c7b0960ab3d7315a8755101895c65dbdbee84d2e1ed3fb', 0),
    'complementary-S1.zip': (15431520149, '0b3bfffb6908d3f42f368cb941cc9e334d4cc5f0dbf6a8202cca5e34bce5c074', 1),
    'complementary-S2.zip': (15429643791, 'b763be110d64b94e25e277274fbec0f8e53da9128334d0b6a4f2e150783b3b93', 2),
}
ADAPTIVE_PIN=(15488209958,'78fd932fd9ea952e8a64b481f8b6b4ef8ad7a3f06e136e7e945c854434ae6d25')
DAY=86400000

def require(ok, label):
    if not ok:
        raise ValueError(label)

def parse(raw):
    return json.loads(raw, parse_float=D)

def total(rows, field):
    vals=[r[field] for r in rows]
    return sum(vals, D(0)) if all(v is not None for v in vals) else None

def describe(rows):
    n=total(rows,'NetEur')
    return dict(Closed=len(rows), KnownNet=sum(r['NetEur'] is not None for r in rows),
                GrossEur=total(rows,'GrossEur'), NetEur=n,
                ExplicitCostsEur=total(rows,'ExplicitExecutionCostsEur'),
                ReservedRiskEur=total(rows,'ReservedRiskAtAdmissionEur'),
                MeanNetEur=n/len(rows) if n is not None and rows else None)

def prepare(book):
    eps=book['Details']['Episodes']; admissions=book['Details']['Admissions']
    ad={r['PositionId']:r for r in admissions}
    require(len(ad)==len(admissions),'DUPLICATE_ADMISSION')
    out={}
    for e in eps:
        a=ad[e['PositionId']]
        require((e['Symbol'],e['Side'],e['Units'],e['OpenAt'])==(a['Symbol'],a['Side'],a['Units'],a['FillAt']),'EPISODE_ADMISSION_BINDING')
        require(a['DecisionAt']<=e['OpenAt']<=e['CloseAt'],'CAUSAL_EPISODE')
        key=(e['Symbol'],e['Side'],a['DecisionAt'],e['OpenAt'],e['Units'])
        require(key not in out,'DUPLICATE_EXACT_FILL_KEY')
        out[key]=e
    return out, admissions

def holding_overlap(ea,eb):
    # Union of actual held intervals per symbol in each separate book.
    # No capital netting, correlation estimate or synthetic combined equity.
    events=defaultdict(list)
    for i,book in enumerate((ea,eb)):
        for e in book.values():
            if e['OpenAt']<e['CloseAt']:
                events[e['Symbol']].extend(((e['OpenAt'],i,e['Side'],1),(e['CloseAt'],i,e['Side'],-1)))
    same=opposite=both=union=0
    for ev in events.values():
        active=[defaultdict(int),defaultdict(int)]; previous=None
        for at,group in itertools.groupby(sorted(ev),key=lambda x:x[0]):
            if previous is not None:
                dt=at-previous; left={k for k,v in active[0].items() if v>0}; right={k for k,v in active[1].items() if v>0}
                if left or right: union+=dt
                if left and right: both+=dt
                if left&right: same+=dt
                if any(x==-y for x in left for y in right): opposite+=dt
            for _,i,side,change in group: active[i][side]+=change
            previous=at
    return dict(UnionSymbolMilliseconds=union,BothHeldSymbolMilliseconds=both,
                SameSideSymbolMilliseconds=same,OppositeSideSymbolMilliseconds=opposite)

def subset(prepared, lower, upper):
    es,ads=prepared
    return ({k:e for k,e in es.items() if lower<=k[2]<upper},
            [a for a in ads if lower<=a['DecisionAt']<upper])

def compare(a,b):
    ea,aa=a; eb,ab=b
    common=set(ea)&set(eb)
    ao=[ea[k] for k in ea if k not in common]; bo=[eb[k] for k in eb if k not in common]
    ac=[ea[k] for k in sorted(common)]; bc=[eb[k] for k in sorted(common)]
    def delta(x,y):
        p,q=total(x,'NetEur'),total(y,'NetEur')
        return q-p if p is not None and q is not None else None
    da,db=defaultdict(set),defaultdict(set)
    for r in aa: da[(r['Symbol'],r['DecisionAt'])].add(r['Side'])
    for r in ab: db[(r['Symbol'],r['DecisionAt'])].add(r['Side'])
    same=set(da)&set(db)
    # Pair same symbol/side/decision/fill/volume only. Distinct fill keys are
    # not a proof of absent opportunity in the other book.
    return dict(ExactMatched=len(common), SameExitClock=sum(x['CloseAt']==y['CloseAt'] for x,y in zip(ac,bc)),
                MatchedA=describe(ac), MatchedB=describe(bc), UnmatchedA=describe(ao), UnmatchedB=describe(bo),
                MatchedDeltaNetEur=delta(ac,bc), UnmatchedDeltaNetEur=delta(ao,bo),
                TotalClosedDeltaNetEur=delta(list(ea.values()),list(eb.values())),
                AdmissionSymbolClocksA=len(da),AdmissionSymbolClocksB=len(db),SharedAdmissionSymbolClocks=len(same),
                SharedClockSameSide=sum(bool(da[k]&db[k]) for k in same),
                SharedClockOppositeSide=sum(any(x==-y for x in da[k] for y in db[k]) for k in same),
                HoldingOverlap=holding_overlap(ea,eb))

def group_mean(rows, field):
    groups=defaultdict(list)
    for r in rows: groups[r['Day']].append(r[field])
    means=[sum(v,D(0))/len(v) for v in groups.values()]
    return sum(means,D(0))/len(means) if means else None

def information(info):
    require(info['SourceSha256']==SOURCE and info['SameSupportAcrossAblations'] and info['PriceProxyOnly'] and not info['IndependentConfirmation'],'INFORMATION_IDENTITY')
    groups=defaultdict(dict)
    for row in info['Daily']:
        key=(row['Phase'],row['Horizon'],row['Day'],row['Symbol'])
        require(row['Mask'] not in groups[key],'DUPLICATE_MASK_ROW')
        groups[key][row['Mask']]=row
    masks=info['Masks']; rows=[]
    for key, g in groups.items():
        require(set(g)==set(masks) and len({r['Count'] for r in g.values()})==1,'UNPAIRED_MASK_SUPPORT')
    require(sum(g[0]['Count'] for g in groups.values())==info['CommonSymbolHorizonClocks'],'SUPPORT_COUNT')
    metrics=('MeanSquaredError','MeanBrier','AllClockSignedGrossR','MeanFavorableSquaredError','MeanAdverseSquaredError')
    for phase,h in sorted({k[:2] for k in groups}):
        sub={k:g for k,g in groups.items() if k[:2]==(phase,h)}
        for mask in masks:
            if mask==0: continue
            diffs=[dict(Day=k[2],Symbol=k[3],**{m:g[mask][m]-g[0][m] for m in metrics}) for k,g in sub.items()]
            days=sorted({r['Day'] for r in diffs}); symbols=sorted({r['Symbol'] for r in diffs})
            mse_days=[group_mean([r for r in diffs if r['Day']!=d],'MeanSquaredError') for d in days] if len(days)>1 else []
            mse_symbols=[group_mean([r for r in diffs if r['Symbol']!=s],'MeanSquaredError') for s in symbols] if len(symbols)>1 else []
            rows.append(dict(Phase=phase,Horizon=h,Mask=mask,Days=len(days),Symbols=len(symbols),Observations=sum(g[0]['Count'] for g in sub.values()),
                Delta={m:group_mean(diffs,m) for m in metrics},MseOmitOneDayRange=[min(mse_days),max(mse_days)] if mse_days else None,
                MseOmitOneSymbolRange=[min(mse_symbols),max(mse_symbols)] if mse_symbols else None))
    return dict(CommonSupport=info['CommonSymbolHorizonClocks'],Missing=info['Missing'],Contrasts=rows)

def adaptive(root, original):
    p=root/'adaptive-source-selection-public.zip'; aid,digest=ADAPTIVE_PIN
    require(hashlib.sha256(p.read_bytes()).hexdigest()==digest,'ADAPTIVE_ARCHIVE_SHA256')
    with ZipFile(p) as z:
        raw=z.read('information.json'); info=parse(raw); summary=parse(z.read('summary.json'))
    require(hashlib.sha256(raw).hexdigest()==summary['InformationSha256'] and
            info['SourceSha256']==summary['SourceSha256']==SOURCE and info['ProtocolSha256']==summary['NativeProtocolSha256']==original['ProtocolSha256'] and
            not summary['EconomicPromotion'] and not summary['IndependentConfirmation'] and not summary['CloudActivated'] and
            summary['PortfolioEvaluations']==summary['Orders']==summary['SourceBrokerRequests']==0,'ADAPTIVE_IDENTITY')
    # The selector must not rewrite earlier fixed forecasts or support.
    require(all(info[k]==original[k] for k in ('Daily','Summaries','MarginalContributions','Missing','CommonSymbolHorizonClocks')),'FIXED_FORECAST_PARITY')
    a=info['AdaptiveSourceSelection']; require(not a['EconomicPolicyChanged'] and a['CommonSupport']==summary['CommonSupport']==info['CommonSymbolHorizonClocks'],'ADAPTIVE_SUPPORT')
    metrics=('DeltaMseVsLocal','DeltaMseVsPeer','DeltaBrierVsLocal','DeltaBrierVsPeer','DeltaSignedGrossVsLocal','DeltaSignedGrossVsPeer')
    grouped=defaultdict(list); seen=set()
    for r in a['Daily']:
        key=(r['Phase'],r['Horizon'],r['Day'],r['Symbol'],r['Regime']);require(key not in seen,'DUPLICATE_ADAPTIVE_ROW');seen.add(key)
        require(r['Count']>0 and sum(m['Count'] for m in r['SelectedMasks'])==r['Count'],'ADAPTIVE_MASK_COUNT')
        grouped[key[:4]].append(r)
    fixed={(r['Phase'],r['Horizon'],r['Day'],r['Symbol']):r['Count'] for r in original['Daily'] if r['Mask']==0}
    require({k:sum(r['Count'] for r in rows) for k,rows in grouped.items()}==fixed,'ADAPTIVE_PAIRED_FIXED_SUPPORT')
    rows=[]
    for phase,h in sorted({k[:2] for k in grouped}):
        sub={k:v for k,v in grouped.items() if k[:2]==(phase,h)}; deltas=[]; masks=defaultdict(int); support=0
        for k,rs in sub.items():
            count=sum(r['Count'] for r in rs);support+=count
            deltas.append(dict(Day=k[2],Symbol=k[3],**{m:sum((r[m]*r['Count'] for r in rs),D(0))/count for m in metrics}))
            for r in rs:
                for m in r['SelectedMasks']:masks[m['Mask']]+=m['Count']
        days=sorted({r['Day'] for r in deltas}); symbols=sorted({r['Symbol'] for r in deltas})
        sensitivity={}
        for m in metrics:
            ds=[group_mean([r for r in deltas if r['Day']!=d],m) for d in days] if len(days)>1 else []
            ss=[group_mean([r for r in deltas if r['Symbol']!=s],m) for s in symbols] if len(symbols)>1 else []
            sensitivity[m]=dict(OmitOneDayRange=[min(ds),max(ds)] if ds else None,OmitOneSymbolRange=[min(ss),max(ss)] if ss else None)
        rows.append(dict(Phase=phase,Horizon=h,Days=len(days),Symbols=len(symbols),Observations=support,SelectedMasks=dict(sorted(masks.items())),
                         Delta={m:group_mean(deltas,m) for m in metrics},Sensitivity=sensitivity))
    return dict(ArtifactId=aid,ArchiveSha256=digest,InformationSha256=summary['InformationSha256'],RegistrationSha256=summary['RegistrationSha256'],
                FixedForecastParity=True,CommonSupport=a['CommonSupport'],Contrasts=rows,Regimes=a['Summaries'],PortfolioEvaluated=False)

def evaluate(root):
    by_s=defaultdict(dict); archives=[]; identity=None; inf=None; original_info=None
    for name,(artifact,digest,s) in PINS.items():
        raw=(root/name).read_bytes(); require(hashlib.sha256(raw).hexdigest()==digest,'ARCHIVE_SHA256')
        with ZipFile(root/name) as z:
            d=parse(z.read('result.json')); plan=z.read('registered-plan.json')
            require(d['SourceSha256']==SOURCE and hashlib.sha256(plan).hexdigest()==d['ProtocolSha256'] and d['Stress']==D(s)/2,'RESULT_BINDING')
            require(d['Exposure']=='PROJECT_EXPOSED_CONDITIONAL_DEVELOPMENT' and d['Orders']==0 and not d['CloudActivated'] and not d['IndependentConfirmationCertified'] and not d['EconomicPromotionCertified'],'RESEARCH_SCOPE')
            ident=tuple(d[k] for k in ('Start','SelectionFrom','EvaluationFrom','End','EvidenceManifestSha256'))
            if identity is None: identity=ident
            require(identity==ident,'NONALIGNED_ESTATE')
            archives.append(dict(ArtifactId=artifact,ArchiveSha256=digest,ProtocolSha256=d['ProtocolSha256'],Scenario=s))
            for b in d['CommonBooks']:
                if b['Id'].startswith('CASH'): continue
                require(b['Id'] not in by_s[s] and b['Result']['InitialCapitalEur']==300,'COMMON_BOOK_IDENTITY')
                by_s[s][b['Id']]=b
            if 'information.json' in z.namelist():
                info=parse(z.read('information.json')); require(info['ProtocolSha256']==d['ProtocolSha256'],'INFORMATION_PROTOCOL'); inf=information(info); original_info=info
    output=[]
    for s,books in sorted(by_s.items()):
        require(len(books)==8,'EXPECTED_EIGHT_BOOKS')
        prepared={k:prepare(b) for k,b in books.items()}
        summaries=[]
        for k,b in sorted(books.items()):
            eps=list(prepared[k][0].values()); syms=defaultdict(list)
            for e in eps: syms[e['Symbol']].append(e)
            summaries.append(dict(Id=k,Closed=describe(eps),TerminalNetEur=b['Result']['AllTerminalNetEur'],UnknownEquityClocks=b['Result']['UnknownEquityClocks'],
                Symbols=[dict(Symbol=x,**describe(v)) for x,v in sorted(syms.items())]))
        pairs=[]
        for a,b in itertools.combinations(sorted(books),2):
            full=compare(prepared[a],prepared[b]); phases={}
            for label,lo,hi in (('SELECTION',identity[1],identity[2]),('LATER',identity[2],identity[3])):
                phases[label]=compare(subset(prepared[a],lo,hi),subset(prepared[b],lo,hi))
            pairs.append(dict(A=a,B=b,**full,Phases=phases))
        output.append(dict(Scenario=s,Books=summaries,Pairs=pairs))
    return dict(Study='OWNER_FROZEN_ECONOMIC_COMPLEMENTARITY_1',SourceSha256=SOURCE,Archives=archives,AlignedClocksAndEvidence=list(identity),
        Scenarios=output,FixedInformation=inf,AdaptiveInformation=adaptive(root,original_info),ReplayRuns=0,NewBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False,
        Interpretation='Descriptive exposed-development contrasts; no pooled portfolio, causal policy, independent test or selection rule.')

def main():
    p=argparse.ArgumentParser();p.add_argument('archives',type=Path);p.add_argument('output',type=Path);v=p.parse_args()
    with localcontext() as ctx:
        ctx.prec=80
        out=evaluate(v.archives)
        v.output.write_text(json.dumps(out,default=str,indent=2)+'\n')

if __name__=='__main__': main()
