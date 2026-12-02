"""Cheap closed-information support diagnostics. No portfolio, future labels or broker access.
Report all potential H1 close clocks; these are not actual admission/fill clocks.
"""
from collections import Counter
from decimal import Decimal as D
from .decode import need
DAY=86400000
HOUR=3600000
def stats(bars,depth,window,at):
    rows=bars[-window:]
    if len(rows)<window:return 'WINDOW_UNAVAILABLE',0,0
    if not all(b['CloseAt']<at for b in rows):raise ValueError('PREFLIGHT_FUTURE_BAR')
    def adjacent(i):return rows[i-1]['CloseAt']==rows[i]['OpenAt']
    def sign(x):return (x>0)-(x<0)
    def tr(i):
        b=rows[i];p=rows[i-1]['Close']
        return max(b['High']-b['Low'],abs(b['High']-p),abs(b['Low']-p))
    if not adjacent(len(rows)-1) or depth==2 and not adjacent(len(rows)-2):return 'DISCONTINUOUS_STATE',0,0
    if tr(len(rows)-1)<=0:return 'NONPOSITIVE_RANGE',0,0
    state=sign(rows[-1]['Close']-rows[-2]['Close'])
    previous=sign(rows[-2]['Close']-rows[-3]['Close'])
    days=[];count=0
    for i in range(depth+1,len(rows)):
        if not adjacent(i) or not adjacent(i-1) or sign(rows[i-1]['Close']-rows[i-2]['Close'])!=state:continue
        if depth==2 and (not adjacent(i-2) or sign(rows[i-2]['Close']-rows[i-3]['Close'])!=previous):continue
        if tr(i-1)<=0:continue
        count+=1;days.append(rows[i]['CloseAt']//DAY)
    n=len(set(days))
    return ('INSUFFICIENT_SAMPLES' if count<3 else 'INSUFFICIENT_DAYS' if n<2 else 'SUPPORTED'),count,n

def probe(source,plan):
    need(source.get('ExtendedEconomicContext') is True,'PREFLIGHT_EXTENDED_CONTEXT_REQUIRED')
    report=[]
    for row in source['Markets']:
        market=row['Market'];bars=[dict(b,**{k:D(str(b[k])) for k in ('Open','High','Low','Close')}) for b in market['H1']]
        need(all(b['CloseAt']-b['OpenAt']==HOUR and b['Low']>0 and b['Low']<=min(b['Open'],b['Close'])<=max(b['Open'],b['Close'])<=b['High']
            for b in bars) and all(a['CloseAt']<=b['OpenAt'] for a,b in zip(bars,bars[1:])), 'PREFLIGHT_H1_GEOMETRY')
        counts=Counter()
        for i,b in enumerate(bars):
            at=b['CloseAt']+1
            if not plan['SelectionFrom']<=at<plan['End']:continue
            phase='SELECTION' if at<plan['EvaluationFrom'] else 'LATER_EXPOSED'
            for window in (6,24,72):
                for depth in (1,2):
                    status,n,days=stats(bars[max(0,i-window+1):i+1],depth,window,at)
                    counts[phase,window,depth,status]+=1
        report.append(dict(Symbol=market['Name'],H1Bars=len(bars),Results=[dict(Phase=k[0],Window=k[1],Depth=k[2],Outcome=k[3],Count=v)
            for k,v in sorted(counts.items())]))
    need(len(report)==len(plan['OriginalInstruments']) and {r['Symbol'] for r in report}==set(plan['OriginalInstruments']),'PREFLIGHT_MARKETS')
    return dict(Scope='POTENTIAL_H1_CLOSE_CLOCKS_NOT_ACTUAL_ADMISSION_OR_FILL',MinimumSamples=3,MinimumDays=2,
        ExtendedWindowRequested=72,StandardWindow=6,Markets=report,FutureLabelsUsed=False,
        PerformanceGate=False,Orders=0,CloudActivated=False,IndependentConfirmation=False)
