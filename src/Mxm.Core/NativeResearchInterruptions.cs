namespace Mxm.Core;

// Complementary C# research only. This is not a Cloud restart scheduler.
public sealed record NativeResearchInterruptionSchedule(long FirstOffAt,long PeriodMs,long DurationMs)
{
    public void Validate()
    {
        if(FirstOffAt<=0||PeriodMs<86400000L||DurationMs<0||DurationMs>=PeriodMs)
            throw new ArgumentException("RESEARCH_INTERRUPTION_SCHEDULE_INVALID");
    }
    public bool Available(long at)=>at<FirstOffAt||DurationMs==0||(at-FirstOffAt)%PeriodMs>=DurationMs;
}
public sealed partial class NativeUnifiedPortfolioEngine
{
    NativeResearchInterruptionSchedule? researchInterruptions;
    internal long NextResearchEngineAvailability(long at)
    {
        if(researchInterruptions is not { } s||s.Available(at))return at;
        return s.FirstOffAt+(at-s.FirstOffAt)/s.PeriodMs*s.PeriodMs+s.DurationMs;
    }
    public void ConfigureResearchInterruptions(NativeResearchInterruptionSchedule schedule)
    {
        schedule.Validate();
        if(FundingScenarioId is null||!ModelsNativeStops||previousClock>=0||researchInterruptions is not null)
            throw new InvalidOperationException("RESEARCH_INTERRUPTION_REQUIRES_FRESH_NATIVE_STOP_SCENARIO_BOOK");
        researchInterruptions=schedule;
    }
}
