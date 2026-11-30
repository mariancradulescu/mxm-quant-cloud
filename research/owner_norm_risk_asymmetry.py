"""Decompose authentic NORM_RISK asymmetry by chronology, cost and realised outcome.
Descriptive diagnostics only: never select symbols or truncate winners retrospectively.
"""
import argparse
from collections import defaultdict
from decimal import Decimal,localcontext,ROUND_HALF_EVEN
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_pav1_normalized_transition as normalized
from . import owner_pav1_risk_marginal as marginal
from . import owner_risk_marginal_archive as allocated
from . import owner_multifamily_archived_context as ctx
OUT=Path('norm-risk-asymmetry-public')
D=Decimal
# System.Decimal: signed 96-bit coefficient, scale 0..28. Addition is
# rounded only as needed to fit the coefficient. Reproduce sequential native
# summation, not a broad monetary tolerance.
def native_sum(values):
    with localcontext() as c:
        c.prec=100
        total=D(0)
        maximum=D(2**96-1)
        for value in values:
            exact=total+D(value)
            scale=min(28,max(0,-exact.as_tuple().exponent))
            while True:
                rounded=exact.quantize(D(1).scaleb(-scale),rounding=ROUND_HALF_EVEN)
                if abs(rounded.scaleb(scale))<=maximum:break
                need(scale>0,'ASYMMETRY_NATIVE_DECIMAL_OVERFLOW')
                scale-=1
            total=rounded
        return total
def reconcile(rows,result,known_subtotal=None):
    known=[D(r['Net']) for r in rows if r['Net'] is not None]
    unknown=len(rows)-len(known)
    with localcontext() as c:
        c.prec=100
        exact=sum(known,D(0))
        gross=sum((D(r['Gross']) for r in rows),D(0))
        native=native_sum(known);native_gross=native_sum(r['Gross'] for r in rows)
        reported=result['ClosedNetEur'];reported_gross=result['ClosedGrossEur']
        receipt=dict(UnknownEpisodes=unknown,ExactKnownNet=exact,NativeOrderedKnownNet=native,
            ReportedClosedNet=reported,OriginalKnownSubtotal=known_subtotal,NativeGross=native_gross,
            ExactGross=gross,ReportedGross=reported_gross,
            NativeMinusExact=native-exact,ReportedMinusExact=None if reported is None else D(reported)-exact,
            GrossReportedMinusExact=D(reported_gross)-gross)
        receipt['ClosedNetMatches']=reported is None if unknown else reported==native
        receipt['GrossMatches']=reported_gross==native_gross
        # The public known subtotal is emitted by a separate enumeration of
        # reconciliation rows, whose order need not match close order.
        receipt['KnownSubtotalOrderIndependentExactMatch']=None if known_subtotal is None else known_subtotal==exact
        print('ASYMMETRY_ACCOUNTING_RECEIPT '+__import__('research.merge_eur_scenarios',fromlist=['exact_json']).exact_json(receipt),flush=True)
        need(receipt['ClosedNetMatches'] and receipt['GrossMatches'],'ASYMMETRY_NATIVE_ORDERED_RECONCILIATION')
        return receipt
def mean(rows):return sum(rows,D(0))/len(rows) if rows else None
def ratio(a,b):return D(a)/D(b) if a is not None and b is not None and b>0 else None
def stats(rows):
    known=[r for r in rows if r['Net'] is not None]
    net=[r['Net'] for r in known];wins=[v for v in net if v>0];losses=[-v for v in net if v<0]
    risk=[D(r['Net'])/D(r['Risk']) for r in known if r['Risk'] is not None and r['Risk']>0]
    days=defaultdict(list)
    for r in known:days[r['DecisionAt']//86400000].append(r['Net'])
    top=sorted(wins,reverse=True)[:5]
    return dict(Closed=len(rows),Known=len(net),Wins=len(wins),Losses=len(losses),Zeros=len(net)-len(wins)-len(losses),
        GrossSubtotal=sum(r['Gross'] for r in rows),NetKnownSubtotal=sum(net),NetAllClosed=sum(net) if len(net)==len(rows) else None,
        WinFraction=ratio(len(wins),len(net)),AverageWin=mean(wins),AverageLoss=mean(losses),WinLossMagnitudeRatio=ratio(mean(wins),mean(losses)),
        ProfitFactor=ratio(sum(wins),sum(losses)),NetMean=mean(net),NetRiskMean=mean(risk),MeanDailyNet=mean([sum(v) for v in days.values()]),
        TopFivePositiveNet=sum(top),NetKnownWithoutTopFive=sum(net)-sum(top),TopFiveSharePositiveNet=ratio(sum(top),sum(wins)),
        MeanWinDurationMs=mean([r['DurationMs'] for r in known if r['Net']>0]),MeanLossDurationMs=mean([r['DurationMs'] for r in known if r['Net']<0]),
        KnownCostsSubtotal=sum(r['Cost'] for r in rows if r['Cost'] is not None),KnownFinancingSubtotal=sum(r['Funding'] for r in rows if r['Funding'] is not None),
        GrossPositiveNetNonpositive=sum(r['Gross']>0 and r['Net']<=0 for r in known),UnknownPath=sum(r['UnknownPath'] for r in rows))
def cost_band(v):return 'UNKNOWN' if v is None else 'LE_10' if v<=D('.1') else 'LE_25' if v<=D('.25') else 'LE_50' if v<=D('.5') else 'GT_50'
def analyze(book,plan):
    adm={x['PositionId']:x for x in book['Details']['Admissions']}
    fc=defaultdict(list)
    for f in book.get('Forecasts',[]):fc[f['DecisionAt'],f['Symbol'],f['Family'],f['Side']].append(f)
    rows=[];groups=defaultdict(list)
    for e in book['Details']['Episodes']:
        a=adm[e['PositionId']];t=a['DecisionAt'];need(t<=e['OpenAt']<=e['CloseAt']<plan['End'],'ASYMMETRY_CAUSAL_TIMES')
        f=fc[t,e['Symbol'],e['Family'],e['Side']];f=f[0] if len(f)==1 else {}
        payoff=f.get('Payoff') or {}
        cost=f.get('KnownRoundTripCostEur');carry=f.get('NextManagementFundingCeilingEur')
        costrisk=ratio(cost+carry,f.get('ReservedRiskEur')) if cost is not None and carry is not None else None
        row=dict(Id=e['PositionId'],Symbol=e['Symbol'],DecisionAt=t,CloseAt=e['CloseAt'],AvailableAt=e.get('ReconciledAt'),
            Net=e['NetEur'],Gross=e['GrossEur'],Risk=e.get('ReservedRiskAtFillEur'),Cost=e.get('ExplicitExecutionCostsEur'),
            Funding=e.get('ReconciledFinancingEur'),DurationMs=e['CloseAt']-e['OpenAt'],UnknownPath=e['CrossedUnknownHistory'],
            ForecastNetLower=payoff.get('NetLowerEur'),ForecastNetMean=payoff.get('NetMeanEur'),AdmissionCostRisk=costrisk,
            H1Direction=f.get('H1Direction'),Exit=e['ExitReason'],Side=e['Side'])
        rows.append(row)
        phase='SELECTION' if t<plan['EvaluationFrom'] else 'LATER'
        direction=f.get('H1Direction')
        keys=[('ALL','ALL'),('PHASE',phase),('SYMBOL',e['Symbol']),('PHASE_SYMBOL',phase,e['Symbol']),
            ('WEEK_UTC',str((t//86400000+3)//7)),('SESSION_UTC',str(t//3600000%24//6*6)),
            ('H1_SIDE',str(None if direction is None else direction*e['Side'])),('COST_RISK',cost_band(costrisk)),
            ('EXIT_RETROSPECTIVE',e['ExitReason'])]
        for k in keys:groups[k].append(row)
    need(len(rows)==book['Result']['Closed'],'ASYMMETRY_ORIGINAL_CLOSED')
    accounting=reconcile(rows,book['Result'],book.get('KnownClosedNetSubtotalEur'))
    overall=stats(rows)
    winners=sorted((r for r in rows if r['Net'] is not None and r['Net']>0),key=lambda x:-x['Net'])[:5]
    return dict(Id=book['Id'],Accounting=accounting,Overall=overall,Groups=[dict(Key=k,**stats(v)) for k,v in sorted(groups.items())],
        LargestWinners=winners,ForecastLinked=sum(r['ForecastNetLower'] is not None for r in rows),TerminalNet=book['Result']['AllTerminalNetEur'],
        Hard21=book['Result']['Hard21AllFullRegisteredWeeks'],UnknownEquityClocks=book['Result']['UnknownEquityClocks'],
        PathAmplitudeNotReportedInOriginal=True,NoPostHocRemoval=True)
def check():
    normalized.check();marginal.check()
    r=dict(Net=D('3'),Gross=D('4'),Risk=D('1'),Cost=D('1'),Funding=D('0'),DecisionAt=0,DurationMs=5,UnknownPath=False)
    s=stats([r,dict(r,Net=D('-1'),Gross=D('0'))]);assert s['WinLossMagnitudeRatio']==3 and s['ProfitFactor']==3 and s['NetMean']==1
    assert native_sum([D('100.00000000000000000000000001'),D('0.000000000000000000000000005')])==D('100.00000000000000000000000002')
    assert reconcile([r,dict(r,Net=None)],dict(ClosedNetEur=None,ClosedGrossEur=8))['UnknownEpisodes']==1
    assert reconcile([r],dict(ClosedNetEur=D(3),ClosedGrossEur=4))['ClosedNetMatches']
def evaluate(work):
    check();work.mkdir();OUT.mkdir();p=marginal.check();reports=[]
    for i,stress in enumerate(p['Stresses']):
        for tag,run,spec,ids in [('NORM_RISK',p['ParentRun'],p['ParentArtifacts'][i],['PAV1_NORM_RISK_25','PAV1_NORM_RISK_61']),
            ('MARGINAL',allocated.RUN,allocated.ARTIFACTS[i],['PAV1_NORM_RISK_ALLOCATE_25','PAV1_NORM_RISK_ALLOCATE_61'])]:
            root=work/f'{tag}-{i}';verified_download(spec['Id'],run,spec['Sha256'],root)
            data=read(root/'result.json');plan=read(root/'registered-plan.json')
            need(data['SourceSha256']==ctx.SOURCE and data['ProtocolSha256']==sha(root/'registered-plan.json') and
                data['Stress']==stress and data['Orders']==0 and not data['CloudActivated'],'ASYMMETRY_ARCHIVE_BINDING')
            for book in data['CommonBooks']:
                if book['Id'] in ids:reports.append(dict(Stress=stress,Study=tag,Artifact=spec['Id'],**analyze(book,plan)))
    need(len(reports)==12,'ASYMMETRY_REPORT_COUNT')
    write(OUT/'summary.json',dict(Study='OWNER_NORM_RISK_ASYMMETRY_1',SourceSha256=ctx.SOURCE,Reports=reports,
        DescriptiveOnly=True,IndependentConfirmation=False,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False))
    print('NORM_RISK_ASYMMETRY_REPORTS',len(reports),flush=True)
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work)
