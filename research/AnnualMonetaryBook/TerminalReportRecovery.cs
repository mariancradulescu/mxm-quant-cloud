using System.Security.Cryptography;
using System.Text.Json;
using Mxm.Core;
internal static partial class Program
{
    sealed partial class Book
    {
        void PreserveTerminalReportingInputs()
        {
            // Terminal economics are already final here. Report-side state
            // must survive even if a subsequent diagnostic assertion fails.
            Write(Path.Combine(work,"protected",name+"-terminal-report-inputs.json"),new{
                Schema="MXM_ANNUAL_TERMINAL_REPORT_INPUTS_1",Complete=nativeComplete,
                EconomicClock=economicClock,EventChainHash=ledger.Summary().EventChainHash,
                DecisionAuthority=annualAuthority,PeakBoundedIntervals=annualPeakBoundedIntervals,
                PeakIntervalRefusals=annualPeakRefusals,MaximumConditionalObservedUpperEur=annualMaximumObservedConditionalUpper,
                PeakAuthorityAtEnd=RiskPeak(ledger.Summary()),SampledHeldPendingMarginHours=nativeMarginHours,
                UnknownMarginDurationMs=nativeUnknownMarginMs,OpeningSourceIds=continuityFilledSources,
                SourceConsumption=continuityConsumption.Select(x=>new{x.Key.Source,x.Key.Action,Count=x.Value}).ToArray(),
                Orders=0});
        }
    }
    sealed record RecoveredAdmission(string Id,string Symbol,int H,long OriginalForecastAt,long At);
    sealed record RecoveredSourceCount(string Source,string Action,int Count);
    static int RecoverTerminalReport(string work,string output)
    {
        const string name="ADAPTIVE_NATIVE";
        const long from=1727740800000L,until=1759276800000L;
        var source=Path.Combine(work,"public");
        var protectedRoot=Path.Combine(work,"restored");
        string checkpoint=Path.Combine(protectedRoot,name+"-checkpoint.json");
        var continuation=Read<BookResume>(Path.Combine(protectedRoot,name+"-continuation.json"));
        var status=Read<JsonElement>(Path.Combine(protectedRoot,name+"-status.json"));
        var publicSummary=Read<LedgerSummary>(Path.Combine(source,name+"-summary.json"));
        Check(status.GetProperty("Complete").GetBoolean()&&!status.GetProperty("StudyComplete").GetBoolean()&&
            status.GetProperty("Orders").GetInt32()==0&&
            status.GetProperty("Summary").Deserialize<LedgerSummary>(J)==publicSummary&&
            continuation.Schema=="MXM_ANNUAL_MONETARY_CONTINUATION_V1"&&continuation.Name==name&&continuation.Complete&&
            continuation.Held.Count==0&&continuation.Pending.Count==0,
            "TERMINAL_REPORT_ORIGINAL_COMPLETE_BOOK_NOT_COMPLETE_STUDY");
        using var stream=File.OpenRead(checkpoint);
        Check(Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant()==continuation.LedgerSha256,
            "TERMINAL_REPORT_CHECKPOINT_CONTINUATION_HASH");
        stream.Position=0;var ledger=NativeFundedLedger.RestoreCheckpoint(stream);
        Check(ledger.CheckpointClock==until-1&&ledger.Summary()==publicSummary&&
            publicSummary.OpenPositions==0&&publicSummary.PendingIntents==0&&
            publicSummary.CompleteRoundTrips==205,"TERMINAL_REPORT_EXACT_LEDGER_RESTORE");
        var fragments=ledger.ClosedFragments();
        Check(fragments.SequenceEqual(Read<LedgerClosedFragment[]>(Path.Combine(source,name+"-closed.json")))&&
            fragments.Length==209&&fragments.All(x=>x.OpenedAt>=from&&x.ClosedAt<until),
            "TERMINAL_REPORT_ORIGINAL_FRAGMENT_ROSTER");
        var chosen=Read<Frozen[]>(Path.Combine(protectedRoot,"annual-causal-selected-forecasts.json"));
        Check(chosen.Length==63106&&chosen.All(f=>!string.IsNullOrEmpty(f.SelectionSource)),
            "TERMINAL_REPORT_ORIGINAL_SELECTED_FORECAST_ROSTER");
        var byOrigin=chosen.ToDictionary(f=>(f.Symbol,f.H,f.At));
        var requests=Read<RecoveredAdmission[]>(Path.Combine(work,"source-admission-identities.json"));
        Check(requests.Length==259&&requests.Select(x=>x.Id).Distinct().Count()==requests.Length&&
            requests.All(x=>x.OriginalForecastAt<=x.At&&byOrigin.ContainsKey((x.Symbol,x.H,x.OriginalForecastAt))),
            "TERMINAL_REPORT_ORIGINAL_REQUEST_ROSTER");
        var requestSources=requests.ToDictionary(x=>x.Id,x=>byOrigin[(x.Symbol,x.H,x.OriginalForecastAt)].SelectionSource!,StringComparer.Ordinal);
        var ids=fragments.Select(x=>x.PositionId).Distinct(StringComparer.Ordinal).ToArray();
        Check(ids.Length==205&&ids.All(requestSources.ContainsKey)&&
            fragments.GroupBy(x=>x.PositionId).All(g=>g.Count(x=>x.CompletesRoundTrip)==1)&&
            fragments.All(f=>requests.Single(x=>x.Id==f.PositionId).Symbol==f.Symbol),
            "TERMINAL_REPORT_FILLED_SOURCE_IDENTITIES");
        var reconstructed=requestSources.Values.GroupBy(x=>x).Select(g=>new RecoveredSourceCount(g.Key,"REQUEST_OPEN",g.Count()))
            .Concat(ids.Select(id=>requestSources[id]).GroupBy(x=>x).Select(g=>new RecoveredSourceCount(g.Key,"OPEN_FILL",g.Count())))
            .OrderBy(x=>x.Source,StringComparer.Ordinal).ThenBy(x=>x.Action,StringComparer.Ordinal).ToArray();
        var original=Read<RecoveredSourceCount[]>(Path.Combine(source,"annual-source-consumption.json"))
            .OrderBy(x=>x.Source,StringComparer.Ordinal).ThenBy(x=>x.Action,StringComparer.Ordinal).ToArray();
        Check(reconstructed.SequenceEqual(original),"TERMINAL_REPORT_EXACT_SOURCE_COUNT_READBACK");
        var report=ledger.ClosedReport(f=>requestSources[f.PositionId]);
        Directory.CreateDirectory(output);
        Write(Path.Combine(output,"source-net-reconciliation.json"),report);
        Write(Path.Combine(output,"closed-by-selected-source.json"),report.Groups.Select(g=>new{
            Source=g.Key,g.CompleteEpisodes,g.Fragments,g.GrossEur,g.ConditionalReconciledNetEur,
            g.ExactFragmentNetEur,g.ExactGrossEur}).ToArray());
        var charges=ledger.FundingChargeSnapshot();
        var gaps=ledger.UnresolvedPeakRecoveryGaps();
        var recovered=ledger.PeakRecoveryHistory();
        Write(Path.Combine(output,"terminal-funding-authority.json"),new{
            Charges=charges,ScheduleGaps=continuation.FundingGaps,OriginalCumulativeAuthorityRestored=false,
            CurrentChargeAuthorityKnown=ledger.FundingChargeAuthorityKnown,HistoricalBrokerAuthorityCertified=false,Orders=0});
        Write(Path.Combine(output,"terminal-peak-recovery-census.json"),new{
            Unresolved=gaps.Length,UnresolvedByReason=gaps.GroupBy(g=>g.Reason).Select(g=>new{
                Reason=g.Key,Count=g.Count(),MissingSource=g.Count(x=>x.Source is null),
                FirstFrom=g.Min(x=>x.From),LastThrough=g.Max(x=>x.Through)}).ToArray(),
            Reconstructed=recovered.Select(x=>new{x.RecoveredAt,x.Identity,x.PreservedUpperEur,x.ReconstructedUpperEur,
                GapCount=x.GapIdentities.Length,SettledCharges=x.SettledChargeKeys}).ToArray(),
            OriginalCumulativeAuthorityRestored=false,ContinuousDrawdownCertified=false});
        var months=Enumerable.Range(0,12).Select(i=>
        {
            long lo=DateTimeOffset.FromUnixTimeMilliseconds(from).AddMonths(i).ToUnixTimeMilliseconds();
            long hi=DateTimeOffset.FromUnixTimeMilliseconds(from).AddMonths(i+1).ToUnixTimeMilliseconds();
            var parts=fragments.Where(f=>f.ClosedAt>=lo&&f.ClosedAt<hi).ToArray();
            return new{From=lo,Until=hi,CompleteEpisodes=parts.Count(f=>f.CompletesRoundTrip),Fragments=parts.Length,
                ExactGrossEur=NativeExactMonetarySum.Sum(parts.Select(f=>f.GrossEur)),
                ExactRawFragmentNetEur=NativeExactMonetarySum.Sum(parts.Select(f=>f.NetEur)),
                ProspectivelyEligibleMonthCertified=false};
        }).ToArray();
        Write(Path.Combine(output,"terminal-monthly-closures.json"),months);
        Write(Path.Combine(output,"terminal-close-reason-reconciliation.json"),ledger.ClosedReport(f=>f.Reason));
        var weeks=ledger.ClosedReport(f=>
        {
            long day=f.ClosedAt/Day*Day;
            return (day-((int)DateTimeOffset.FromUnixTimeMilliseconds(day).DayOfWeek+6)%7*Day)
                .ToString(System.Globalization.CultureInfo.InvariantCulture);
        });
        Write(Path.Combine(output,"closed-week-reconciliation.json"),weeks);
        var symbols=ledger.ClosedReport(f=>f.Symbol);
        Write(Path.Combine(output,"closed-instrument-reconciliation.json"),symbols);
        bool originalFailed=report.LegacyGroupedNetEur!=report.LedgerNetEur;
        Write(Path.Combine(output,"terminal-result.json"),new{
            Study=CausalContinuityStudy,OriginalRun=49504657907L,From=from,Until=until,
            OriginalTerminalLedgerRestored=true,OriginalFragmentRosterMatched=true,OriginalSourceCountsMatched=true,
            OriginalAssertionReproduced=originalFailed,OriginalFailedAssertion="ANNUAL_ACTUAL_SOURCE_NET_RECONCILIATION",
            ReportOnly=true,ReplayTicksConsumed=0,OriginalForecastsRefitted=0,OriginalPoliciesReplayed=0,CapitalResets=0,Orders=0,
            publicSummary.CashEur,publicSummary.ClosedNetEur,publicSummary.LiquidationEquityEur,publicSummary.MaximumSampledDrawdown,
            publicSummary.ObservedPeakEur,publicSummary.EventChainHash,publicSummary.HistoryEvidenceIncomplete,
            GrossEur=fragments.Sum(f=>f.GrossEur),ExactGrossEur=NativeExactMonetarySum.Sum(fragments.Select(f=>f.GrossEur)),
            SpreadEur=fragments.Sum(f=>f.SpreadEur??0m),SlippageEur=fragments.Sum(f=>f.SlippageEur??0m),
            ConversionEur=fragments.Sum(f=>f.ConversionEur??0m),CommissionsEur=fragments.Sum(f=>f.CommissionsEur),
            MonetaryCostFieldsComplete=fragments.All(f=>f.SpreadEur.HasValue&&f.SlippageEur.HasValue&&f.ConversionEur.HasValue),
            FragmentFinancingEur=fragments.Sum(f=>f.FinancingEur),Fragments=fragments.Length,CompleteEpisodes=publicSummary.CompleteRoundTrips,
            LastClosedAt=fragments.Max(x=>x.ClosedAt),UniqueCharges=charges.Length,
            UnsettledCharges=charges.Count(x=>!x.SignedDeltaEur.HasValue),SignedSettledChargesEur=charges.Where(x=>x.SignedDeltaEur.HasValue).Sum(x=>x.SignedDeltaEur!.Value),
            UnresolvedFundingWindows=continuation.FundingGaps?.Count,continuation.UnknownFunding,continuation.UnknownEquity,
            continuation.ObservedGuardViolations,continuation.PartialFills,MatureOwnCycles=continuation.OwnCycles?.Length,
            DeferredCycles=continuation.DeferredFundingCycles?.Count,UnresolvedPeakRecoveryGaps=gaps.Length,ReconstructedPeakReceipts=recovered.Length,
            PeakAuthorityAtEnd=ledger.ModelRiskBudgetPeak(until-1,charges.All(x=>x.SignedDeltaEur.HasValue)&&continuation.FundingGaps?.Count==0,requireContinuousUpper:true),
            RegisteredHourlyDecisionClocks=8760,ObservedDecisionClocks=(int?)null,AdmissionAuthorityClocks=(int?)null,SampledHeldPendingMarginHours=(decimal?)null,
            UnknownMarginDurationMs=(long?)null,OriginalInMemoryAuthoritySeriesConserved=false,
            Hard21Qualified=false,AnnualQualification=false,QualifiedNetEur=(decimal?)null,
            HistoricalBrokerAuthorityCertified=false,ContinuousDrawdownCertified=false,OriginalCumulativeAuthorityRestored=false});
        Check(originalFailed,"TERMINAL_REPORT_ORIGINAL_ASSERTION_NOT_REPRODUCED");
        Console.WriteLine("TERMINAL_REPORT_ORIGINAL_FAILURE_REPRODUCED_AND_EXACT_PARTITION_RECONCILED");
        return 0;
    }
}
