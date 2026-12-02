"""Conditional common-book capital productivity; unknown values are not zero."""
from datetime import datetime, timezone
from decimal import Decimal as D, localcontext
DAY=86_400_000
HOUR=3_600_000

def iso(at):
    return datetime.fromtimestamp(at/1000,timezone.utc).isoformat()

def summarize(book,start,end):
    if start>=end:raise ValueError('PRODUCTIVITY_PERIOD')
    rows=[e for e in book['Details']['Episodes'] if start<=e['CloseAt']<end]
    def sums(es,key):
        return sum((e[key] for e in es),D(0)) if all(e.get(key) is not None for e in es) else None
    def ratio(a,b):
        return a/b if a is not None and b is not None and b>0 else None
    with localcontext() as ctx:
        ctx.prec=80
        gross=sums(rows,'GrossEur');net=sums(rows,'NetEur');risk=sums(rows,'ReservedRiskAtAdmissionEur')
        duration_risk=None
        if risk is not None:
            duration_risk=sum((e['ReservedRiskAtAdmissionEur']*D(e['CloseAt']-e['OpenAt'])/HOUR for e in rows),D(0))
        first=start-start%DAY-((start//DAY+3)%7)*DAY
        weeks=[]
        for at in range(first,end,7*DAY):
            lo=max(start,at);hi=min(end,at+7*DAY)
            if hi<=lo:continue
            es=[e for e in rows if lo<=e['CloseAt']<hi]
            weeks.append(dict(FromUtc=iso(lo),ThroughExclusiveUtc=iso(hi),FullCalendarWeek=hi-lo==7*DAY,
                Closed=len(es),GrossEur=sums(es,'GrossEur'),NetEur=sums(es,'NetEur')))
        path=sorted(book['Details']['EquityPath'],key=lambda x:x['At'])
        known_ms=0;margin_hours=D(0)
        for a,b in zip(path,path[1:]):
            dt=b['At']-a['At']
            if not 0<dt<=300_000:continue
            lo=max(start,a['At']);hi=min(end,b['At'])
            if hi<=lo:continue
            if any(x.get(k) is None for x in (a,b) for k in ('UsedMarginEur','PendingMarginEur')):continue
            if any(x[k]<0 for x in (a,b) for k in ('UsedMarginEur','PendingMarginEur')):continue
            known_ms+=hi-lo
            margin_hours+=(a['UsedMarginEur']+a['PendingMarginEur'])*D(hi-lo)/HOUR
        return dict(FromUtc=iso(start),ThroughExclusiveUtc=iso(end),CalendarDays=D(end-start)/DAY,
            GrossClosedEur=gross,NetClosedEur=net,NetPerCalendarWeekEur=ratio(net,D(end-start)/(7*DAY)),
            NetFractionInitialCapital=ratio(net,book['Result']['InitialCapitalEur']),
            NetPerAdmissionRiskEur=ratio(net,risk),SumClosedAdmissionRiskEur=risk,
            ClosedEpisodeAdmissionRiskHoursProxy=duration_risk,NetPerClosedEpisodeAdmissionRiskHourProxy=ratio(net,duration_risk),
            SampledHeldPendingMarginHoursEur=margin_hours,SampledMarginCoverageFraction=D(known_ms)/(end-start),
            NetPerSampledMarginHourEur=ratio(net,margin_hours) if known_ms==end-start else None,
            MarginBasis='LEFT_SAMPLE_ONLY_ON_ADJACENT_KNOWN_CLOCKS; NOT_CONTINUOUS_CERTIFIED_UTILIZATION',
            RiskHourBasis='ORIGINAL_ADMISSION_RISK_TIMES_CLOSED_EPISODE_DURATION; NOT_ACTUAL_RESIDUAL_RISK',
            Weekly=weeks,PositiveFullWeeks=sum(w['FullCalendarWeek'] and w['NetEur'] is not None and w['NetEur']>0 for w in weeks),
            UnknownWeeks=sum(w['NetEur'] is None for w in weeks))
