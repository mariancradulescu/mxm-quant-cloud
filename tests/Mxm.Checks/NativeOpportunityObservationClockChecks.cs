using Mxm.Core;

internal static class NativeOpportunityObservationClockChecks
{
    internal static void Run(Action<bool,string> check)
    {
        const long hour=3_600_000L,step=300_000L,offset=15_000L,day=86_400_000L;
        long start=10*day;
        var symbols=new[]{"EURUSD","GOOG.US-24","XAUUSD","ETHUSD"};
        check(symbols.All(s=>Enumerable.Range(0,48).All(h=>Enumerable.Range(0,12)
            .Count(p=>NativeOpportunityObservationClock.IsScheduled(s,start+h*hour+p*step+offset))==1)),
            "rotating observer preserves one scheduled phase per instrument-hour");
        check(symbols.All(s=>Enumerable.Range(0,12).Select(h=>NativeOpportunityObservationClock.Phase(s,start+h*hour)).Distinct().Count()==12),
            "all twelve intrahour phases represented by deterministic rotation");
        check(symbols.All(s=>NativeOpportunityObservationClock.Phase(s,start)!=NativeOpportunityObservationClock.Phase(s,start+day)),
            "same session hour does not remain on one fixed intrahour phase across days");
        check(!NativeOpportunityObservationClock.IsScheduled("EURUSD",start+offset+1),
            "off-grid observation is not substituted or treated as a scheduled phase");
    }
}
