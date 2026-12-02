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
        var families=NativeEconomicMechanisms.All.Where(x=>x!=NativeEconomicMechanisms.Scored)
            .Concat(NativeRecoveredEconomicMechanisms.Families).ToArray();
        check(families.Length==16&&families.Distinct().Count()==16,"mechanism clock enumerates all registered families");
        foreach(var family in families)
        {
            var scheduled=Enumerable.Range(0,24).SelectMany(h=>Enumerable.Range(0,12)
                .Select(p=>start+h*hour+p*step+offset))
                .Where(t=>NativeOpportunityObservationClock.IsFamilyScheduled("EURUSD",family,t)).ToArray();
            check(scheduled.Length==(family=="RECOVERED_TWC_CALENDAR"?6:24)&&
                scheduled.All(t=>NativeOpportunityObservationClock.AnyFamilyScheduled("EURUSD",t)),
                "mechanism schedule preserves natural hourly budget and discovery support "+family);
        }
        check(Enumerable.Range(0,24).All(h=>NativeOpportunityObservationClock.FamilyPhase("EURUSD","RECOVERED_TWC_CALENDAR",start+h*hour)==(h%4==0?0:-1)),
            "TWC exact four-hour trigger cannot be skipped by rotation");
        check(Enumerable.Range(0,24).All(h=>NativeOpportunityObservationClock.FamilyPhase("EURUSD",NativeEconomicMechanisms.Intermarket,start+h*hour)%3==0),
            "M15 intermarket geometry is observed on M15 close phases, not arbitrarily restricted to H1");
        check(Enumerable.Range(0,24).All(h=>NativeOpportunityObservationClock.FamilyPhase("EURUSD","RECOVERED_RCP_DISPERSION",start+h*hour)==0),
            "H1 recovered relational state is observed at H1 refresh");
        check(!NativeOpportunityObservationClock.IsScheduled("EURUSD",start+offset+1),
            "off-grid observation is not substituted or treated as a scheduled phase");
    }
}
