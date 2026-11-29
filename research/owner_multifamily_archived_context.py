"""Read-only diagnostics on existing native monetary books; never treat retrospective cost as a predictor."""
import argparse
from collections import Counter,defaultdict
from decimal import Decimal
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_pav1_funded_calibration as funded
from . import owner_pav1_risk_marginal as marginal
from . import owner_risk_marginal_archive as recovered
from . import owner_pav1_normalized_transition as normalized
STUDY='OWNER_MULTIFAMILY_ARCHIVED_ECONOMIC_CONTEXT_1'
SOURCE='8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4'
OUT=Path('multifamily-archive-public')
ESTATE=dict(Id=15283736752,Run=46191491520,Sha256='9dbef8a1358d59328ad169f21700f9aa1aa5e253060f698fd8d012b920a78bf0')
SPREAD=dict(Id=15319229965,Run=46286264611,Sha256='3dc36d899778439764b4063900b016532323d6d69c062b8e14ac7baa2aaf54ab')
FUNDED=[dict(Id=15331478815,Sha256='a3d911467305898d6e3002816ff63a2d7b7685c70e116d4b8e8267c9f6bd7af7'),
 dict(Id=15332237011,Sha256='2d23c7f33b436da52069208b4b940c39c26fcfe6ad6cca503778fd0583d3f4b8'),
 dict(Id=15331409116,Sha256='a3705209ee8baf43e3e4b4e7d0c631cc7898c73d1f7ca0b35bd14c527323cb01')]
def bucket(x):
    if x is None:return 'UNKNOWN'
    if x==0:return 'OBSERVED_ZERO'
    if x<=Decimal('.1'):return 'LE_10_PERCENT'
    if x<=Decimal('.25'):return 'LE_25_PERCENT'
    if x<=Decimal('.5'):return 'LE_50_PERCENT'
    return 'GT_50_PERCENT'
def div(a,b):
    return Decimal(a)/Decimal(b) if a is not None and b is not None and b>0 else None
def summarize(rows):
    net=[x['Net'] for x in rows if x['Net'] is not None]
    gross=[x['Gross'] for x in rows if x['Gross'] is not None]
    costs=[x['Costs'] for x in rows if x['Costs'] is not None]
    norm=[div(x['Net'],x['Risk']) for x in rows];norm=[x for x in norm if x is not None]
    days=defaultdict(list)
    for x in rows:
        if x['AvailableAt'] is not None and x['Net'] is not None and x['Risk'] is not None and x['Risk']>0 and not x['UnknownPath']:
            days[x['AvailableAt']//86400000].append(div(x['Net'],x['Risk']))
    daily=[sum(v)/len(v) for v in days.values()]
    return dict(Episodes=len(rows),NetKnown=len(net),GrossKnown=len(gross),CostsKnown=len(costs),
        NetSubtotalEur=sum(net),GrossSubtotalEur=sum(gross),ExplicitCostSubtotalEur=sum(costs),
        PositiveNet=sum(x>0 for x in net),NegativeNet=sum(x<0 for x in net),RiskNormalizedNetKnown=len(norm),
        ReconciledKnownPathMaturityDays=len(daily),EqualDayMeanNetRisk=sum(daily)/len(daily) if daily else None,
        UnknownPath=sum(x['UnknownPath'] for x in rows),BeyondRisk=sum(x['Net'] is not None and x['Risk'] is not None and x['Risk']>0 and -x['Net']>x['Risk'] for x in rows))
def analyze(book,selection,evaluation,end):
    d=book['Details'];result=book['Result'];admissions={x['PositionId']:x for x in d['Admissions']}
    forecasts={(x['DecisionAt'],x['Symbol'],x['Family'],x['Side']):x for x in book.get('Forecasts',[])}
    groups=defaultdict(list);allrows=[]
    for e in d['Episodes']:
        a=admissions.get(e['PositionId']);at=a['DecisionAt'] if a else None
        f=forecasts.get((at,e['Symbol'],e['Family'],e['Side']),{})
        if at is not None:need(selection<=at<=e['OpenAt']<=e['CloseAt']<end,'MULTIFAMILY_EPISODE_CLOCK')
        available=e.get('ReconciledAt')
        need(available is None or available>=e['CloseAt'],'MULTIFAMILY_MATURITY')
        risk=e.get('ReservedRiskAtFillEur')
        entryrisk=f.get('ReservedRiskEur')
        admissioncost=f.get('KnownRoundTripCostEur');funding=f.get('NextManagementFundingCeilingEur')
        costratio=div(admissioncost+funding,entryrisk) if admissioncost is not None and funding is not None else None
        row=dict(Net=e.get('NetEur'),Gross=e.get('GrossEur'),Costs=e.get('ExplicitExecutionCostsEur'),
            Risk=risk,AvailableAt=available,UnknownPath=e['CrossedUnknownHistory'])
        allrows.append(row)
        period='SELECTION' if at is not None and at<evaluation else 'LATER' if at is not None else 'UNKNOWN'
        session='UNKNOWN' if at is None else str((at//3600000)%24//6*6).zfill(2)+'_UTC_6H'
        regime=f.get('H1Direction')
        keys=[('FAMILY',e['Family']),('INSTRUMENT',e['Family'],e['Symbol']),('SESSION',e['Family'],session),
              ('ADMISSION_COST_RISK',e['Family'],bucket(costratio)),('H1_DIRECTION',e['Family'],str(regime) if regime is not None else 'UNKNOWN'),
              ('REALIZED_COST_RISK_RETROSPECTIVE',e['Family'],bucket(div(row['Costs'],risk))),
              ('EXIT_REASON_RETROSPECTIVE',e['Family'],str(e.get('ExitReason')))]
        for k in keys:groups[(period,*k)].append(row)
    need(len(allrows)==result['Closed'],'MULTIFAMILY_EPISODE_COUNT')
    gapclasses=Counter();gapclocks=[]
    for row in d['EquityPath']:
        if row.get('EquityEur') is not None:continue
        if row.get('FundingWindowsWithoutCeiling') not in (None,0):kind='FUNDING_WINDOW_WITHOUT_CEILING'
        elif row.get('Held',0)>0:kind='HELD_OTHER_OR_UNRESOLVED'
        elif row.get('Pending',0)>0:kind='PENDING_OTHER_OR_UNRESOLVED'
        else:kind='NO_REPORTED_EXPOSURE_OTHER_OR_UNRESOLVED'
        gapclasses[kind]+=1;gapclocks.append((row['At'],kind))
    need(len(gapclocks)==result['UnknownEquityClocks'],'MULTIFAMILY_EQUITY_COUNT')
    decisions=result.get('NativeDecisions',{})
    return dict(Id=book['Id'],Summary=summarize(allrows),Cohorts=[dict(Key=list(k),**summarize(v)) for k,v in sorted(groups.items())],
        NativeDecisions=decisions,Admissions=len(d['Admissions']),FilledAdmissions=sum(x.get('FillAt') is not None for x in d['Admissions']),
        EquityGapClasses=dict(gapclasses),EquityGapClocks=gapclocks,OutstandingFunding=d.get('OutstandingFunding',[]),
        TerminalNetEur=result.get('AllTerminalNetEur'),SampledDrawdown=result.get('SampledDrawdown'),
        Hard21=result.get('Hard21AllFullRegisteredWeeks'))
def selftest():
    e=dict(PositionId='p',Family='V3',Symbol='S',Side=1,OpenAt=12,CloseAt=20,ReconciledAt=21,
        NetEur=Decimal('-1'),GrossEur=Decimal('1'),ReservedRiskAtFillEur=Decimal('2'),ExplicitExecutionCostsEur=Decimal('2'),CrossedUnknownHistory=False)
    d=dict(Episodes=[e],Admissions=[dict(PositionId='p',DecisionAt=10,FillAt=12)],EquityPath=[dict(At=11,EquityEur=None,Held=1)],OutstandingFunding=[])
    b=dict(Id='B',Details=d,Result=dict(Closed=1,UnknownEquityClocks=1),Forecasts=[dict(DecisionAt=10,Symbol='S',Family='V3',Side=1,
        ReservedRiskEur=Decimal('2'),KnownRoundTripCostEur=Decimal('.1'),NextManagementFundingCeilingEur=Decimal('.1'),H1Direction=1)])
    r=analyze(b,0,15,30)
    assert r['Summary']['NetSubtotalEur']==-1 and r['EquityGapClasses']=={'HELD_OTHER_OR_UNRESOLVED':1}
    assert any(x['Key']==['SELECTION','ADMISSION_COST_RISK','V3','LE_10_PERCENT'] for x in r['Cohorts'])
    assert any(x['Key']==['SELECTION','REALIZED_COST_RISK_RETROSPECTIVE','V3','GT_50_PERCENT'] for x in r['Cohorts'])
def run(work):
    work.mkdir(parents=True);OUT.mkdir()
    p=marginal.check();f=funded.check();n=normalized.check()
    verified_download(ESTATE['Id'],ESTATE['Run'],ESTATE['Sha256'],work/'estate')
    verified_download(SPREAD['Id'],SPREAD['Run'],SPREAD['Sha256'],work/'spread')
    spread=read(work/'spread/summary.json')
    need(spread['SourceSha256']==SOURCE and len(spread['Reports'])==36 and spread['Orders']==0 and not spread['CloudActivated'],'MULTIFAMILY_SPREAD_BINDING')
    spreadById={b['Id']:b for b in spread['Reports']}
    reports=[];sources=[ESTATE,SPREAD]
    for cost,stress in enumerate(p['Stresses']):
        for tag,run_id,spec,study in [('ESTATE',ESTATE['Run'],ESTATE,None),
          ('NORMALIZED',p['ParentRun'],p['ParentArtifacts'][cost],n['Study']),
          ('MARGINAL',recovered.RUN,recovered.ARTIFACTS[cost],p['Study']),
          ('FUNDED',46316204317,FUNDED[cost],f['Study'])]:
            if tag=='ESTATE':
                root=work/'estate';file=root/f'S{cost}-result.json'
            else:
                root=work/f'{tag}-{cost}';verified_download(spec['Id'],run_id,spec['Sha256'],root)
                sources.append(dict(spec,Run=run_id));file=root/'result.json'
            data=read(file);plan=read(root/'registered-plan.json')
            need(data['SourceSha256']==SOURCE and data['Stress']==stress and data['ProtocolSha256']==sha(root/'registered-plan.json') and
                data['Orders']==0 and not data['CloudActivated'] and (study is None or data['Study']==study),'MULTIFAMILY_SOURCE_BINDING')
            for b in data['CommonBooks']:
                if b['Id'].startswith('CASH'):continue
                r=analyze(b,plan['SelectionFrom'],plan['EvaluationFrom'],plan['End'])
                key=tag+'/'+str(stress)+'/'+b['Id']
                quote=spreadById.get(key)
                if tag!='FUNDED':
                    need(quote is not None and quote['Episodes']==r['Summary']['Episodes'],'MULTIFAMILY_QUOTE_MATCH')
                reports.append(dict(Tag=tag,Stress=stress,SourceArtifact=spec,QuoteEndpointAttribution=quote,**r))
    need(len(reports)==42,'MULTIFAMILY_SCOPE')
    # Clocks repeat across books; count distinct moments rather than summing as independent evidence.
    missing=defaultdict(set)
    for b in reports:
        for at,reason in b['EquityGapClocks']:missing[(at,reason)].add((b['Tag'],str(b['Stress']),b['Id']))
    gaps=[dict(At=k[0],Category=k[1],Books=len(v)) for k,v in sorted(missing.items())]
    write(OUT/'summary.json',dict(Study=STUDY,SourceSha256=SOURCE,Sources=sources,Reports=reports,
        DistinctEquityGapClockCategories=gaps,Replays=0,Orders=0,CloudActivated=False,IndependentConfirmation=False,
        RetrospectiveCostAndExitAreNotAdmissionFeatures=True,CorrelatedBooksNotPooled=True,UnknownEquityNotImputed=True,
        CollectionTargetsRequirePositionLevelOfficialWitness=True))
    print('MULTIFAMILY_ARCHIVE_CONTEXT '+exact_json(dict(Books=len(reports),GapClockCategories=len(gaps),
        Families=sorted({c['Key'][2] for b in reports for c in b['Cohorts'] if c['Key'][1]=='FAMILY'}))),flush=True)
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();selftest()
    if v.stage=='evaluate':run(v.work)
