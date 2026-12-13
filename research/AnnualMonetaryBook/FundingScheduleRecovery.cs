using Mxm.Core;
using System.Text.Json;

internal static partial class Program
{
    record FundingScheduleRecovery(string Symbol,long AvailableAt,string SourceSha256,NativeObservedContractTerms Contract);
    record ResolvedFundingWindow(FundingGap Window,long ResolvedAt,string TermsSha256,long[] Charges);
    sealed partial class EnvironmentData
    {
        readonly List<FundingScheduleRecovery> recoveredFundingSchedules=new();
        public FundingScheduleRecovery[] FundingScheduleSnapshot()=>recoveredFundingSchedules.ToArray();
        public void AcceptFundingSchedule(FundingScheduleRecovery r,long at)
        {
            Check(TermsBy.TryGetValue(r.Symbol,out var captured)&&r.AvailableAt<=at&&r.AvailableAt>0&&
                r.SourceSha256.Length==64&&r.SourceSha256.All(Uri.IsHexDigit),"FUNDING_SCHEDULE_SOURCE_AND_AVAILABILITY");
            var old=captured!.Terms.Contract;var next=r.Contract;
            // Fill genuinely unknown schedule operands only. A changed known
            // calendar/rate is a new scenario, never an in-place recovery.
            Check((old.SwapPeriodHours is null||old.SwapPeriodHours==next.SwapPeriodHours)&&
                (old.SwapTimeUtcMinute is null||old.SwapTimeUtcMinute==next.SwapTimeUtcMinute)&&
                (old.TripleSwapWeekday is null||old.TripleSwapWeekday==next.TripleSwapWeekday)&&
                (old.ChargeSwapAtWeekends is null||old.ChargeSwapAtWeekends==next.ChargeSwapAtWeekends)&&
                (old.SkipSwapPeriods is null||old.SkipSwapPeriods==next.SkipSwapPeriods)&&
                old==(next with{SwapPeriodHours=old.SwapPeriodHours,SwapTimeUtcMinute=old.SwapTimeUtcMinute,
                    TripleSwapWeekday=old.TripleSwapWeekday,ChargeSwapAtWeekends=old.ChargeSwapAtWeekends,
                    SkipSwapPeriods=old.SkipSwapPeriods}),"FUNDING_SCHEDULE_CONFLICT");
            if(recoveredFundingSchedules.Any(x=>x==r))return;
            TermsBy[r.Symbol]=captured with{Terms=captured.Terms with{Contract=next}};
            recoveredFundingSchedules.Add(r);
        }
    }
    sealed partial class Book
    {
        void ResolveFundingSchedules(long at)
        {
            foreach(var pair in fundingGaps.Where(x=>x.Value.Authority=="CONTRACTUAL_CHARGE_SCHEDULE_UNKNOWN").ToArray())
            {
                var w=pair.Value;var exposure=ledger.FundingExposureAt(w.PositionId,w.FromExclusive+1);
                if(exposure is null)continue;
                var c=env.TermsBy[w.Symbol].Terms;
                var charges=NativeBrokerContractCosts.DeclaredResearchSwapClocks(env.Scenario(w.Symbol),w.FromExclusive,
                    w.ThroughInclusive,exposure.Side,exposure.Units,c.AccountSwapFree,exposure.OpenedAt);
                if(charges is null)continue;
                foreach(long charge in charges)
                {
                    if(ledger.FundingChargeSnapshot().Any(x=>x.PositionId==w.PositionId&&x.ChargeAt==charge))continue;
                    var heldAtCharge=ledger.FundingExposureAt(w.PositionId,charge);
                    Check(heldAtCharge is not null,"RECOVERED_SCHEDULE_EXPOSURE_MUST_BE_RECONSTRUCTIBLE");
                    decimal? signed=KnownCharge(w.Symbol,charge,heldAtCharge!.Side,heldAtCharge.Units,heldAtCharge.OpenedAt,at);
                    Event(at,NativeFundedLedger.FundingChargeDueKind,w.PositionId,w.Symbol,heldAtCharge.Side,heldAtCharge.Units,
                        reason:signed.HasValue?"CONTRACT_CHARGE_OPERANDS_READY":"CONTRACT_CHARGE_OPERANDS_UNKNOWN",
                        chargeAt:charge,fundingTerms:ContractChargeHash(w.Symbol));
                    if(signed is decimal value)PostKnownCharge(ledger.FundingChargeSnapshot().Single(x=>
                        x.PositionId==w.PositionId&&x.ChargeAt==charge),at,value);
                    else unknownFunding++;
                }
                resolvedFundingWindows.Add(pair.Key,new(w,at,ContractChargeHash(w.Symbol),charges));
                fundingGaps.Remove(pair.Key);
            }
        }
    }
}
