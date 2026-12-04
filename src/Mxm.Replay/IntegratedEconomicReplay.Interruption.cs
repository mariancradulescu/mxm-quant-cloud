using System.Text.Json;
using Mxm.Core;
internal static partial class IntegratedEconomicReplay
{
    public static int RunCommonBookInterruption(string protocol,string source,string directory,string tape,
        string stress,string registry,string duration)
    {
        if(!long.TryParse(duration,out long minutes)||minutes is not (0L or 15L or 180L))
            throw new ArgumentException("INTERRUPTION_DURATION_UNREGISTERED");
        var p=JsonSerializer.Deserialize<PavMarketPlan>(File.ReadAllBytes(protocol),Json)
            ??throw new InvalidDataException("INTERRUPTION_PLAN_MISSING");
        if(p.Study!="MONETARY_COMMON_FAMILY_COMPONENTS_1")
            throw new InvalidDataException("INTERRUPTION_SOURCE_POLICY_MISMATCH");
        var schedule=new NativeResearchInterruptionSchedule(p.SelectionFrom+86400000L+36000000L,
            7*86400000L,minutes*60000L);
        return RunPavMarketTime(protocol,source,directory,tape,stress,standaloneEstateStudy:true,
            valuationRegistryPath:registry,interruptions:schedule);
    }
}
