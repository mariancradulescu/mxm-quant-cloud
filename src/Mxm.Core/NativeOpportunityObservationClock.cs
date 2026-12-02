namespace Mxm.Core;

// Equal scheduled budget: one witnessed M5 decision phase per symbol/hour.
// Stable rotation is determined before outcomes, never by P/L or admission.
internal static class NativeOpportunityObservationClock
{
    internal const long Step=300_000L,Hour=3_600_000L,Day=86_400_000L,Offset=15_000L;
    internal static int Phase(string symbol,long hour)
    {
        if(string.IsNullOrWhiteSpace(symbol)||hour<0||hour%Hour!=0)throw new ArgumentException("OBSERVATION_CLOCK_INPUT");
        uint hash=2166136261u;
        foreach(char ch in symbol)hash=unchecked((hash^(uint)ch)*16777619u);
        return (int)((hash%12+hour/Hour+hour/Day)%12);
    }
    // Structural hypotheses from the original mechanism definitions, not
    // observed P/L: H1 relational and run state refresh, M15 serial/structure
    // refresh, M5 fast/multiscale and geometry-dependent offers.
    // TWC has an exact four-hour trigger in NativeRecoveryHistory.At.
    internal static int FamilyPhase(string symbol,string family,long hour)
    {
        if(family=="RECOVERED_TWC_CALENDAR")return hour%(4*Hour)==0?0:-1;
        if(family is NativeEconomicMechanisms.Intermarket or "RECOVERED_RCP_DISPERSION" or "RECOVERED_SQP_RUN")return 0;
        int phase=Phase(symbol,hour);
        if(family is "RECOVERED_HRC4" or "RECOVERED_HRC8" or "RECOVERED_HRC21" or
            "RECOVERED_RCP_COMPRESSION" or "RECOVERED_RCP_TAIL")return 3*(phase%4);
        if(family is NativeEconomicMechanisms.Follow or NativeEconomicMechanisms.Reverse or
            NativeEconomicMechanisms.Range or NativeEconomicMechanisms.Equilibrium or
            NativeEconomicMechanisms.Activity or NativeEconomicMechanisms.Transition or "RECOVERED_VIA_ABSORPTION")return phase;
        throw new ArgumentException("UNREGISTERED_FAMILY_OBSERVATION_CLOCK");
    }
    internal static bool IsFamilyScheduled(string symbol,string family,long at)
    {
        if(at<Offset||at%Step!=Offset)return false;
        long hour=at/Hour*Hour;
        int phase=FamilyPhase(symbol,family,hour);
        return phase>=0&&at==hour+phase*Step+Offset;
    }
    internal static bool AnyFamilyScheduled(string symbol,long at)
    {
        if(at<Offset||at%Step!=Offset)return false;
        int phase=Phase(symbol,at/Hour*Hour),now=(int)(at%Hour/Step);
        return now==0||now==phase||now==3*(phase%4);
    }
    internal static bool IsScheduled(string symbol,long at)
    {
        if(at<Offset||at%Step!=Offset)return false;
        long hour=at/Hour*Hour;
        return at==hour+Phase(symbol,hour)*Step+Offset;
    }
}
