using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using cAlgo.API;
using Mxm.Core;
using Mxm.Core.CleanSlate;

namespace cAlgo.Robots;

public partial class MxmCloud
{
    [Parameter("Common-book custom fitness (research only)",DefaultValue=false)]
    public bool EnableCommonBookFitness {get;set;}
    [Parameter("Common-book fitness from UTC",DefaultValue="")]
    public string CommonBookFitnessFromUtc {get;set;}="";
    [Parameter("Common-book fitness to UTC exclusive",DefaultValue="")]
    public string CommonBookFitnessToUtc {get;set;}="";
    [Parameter("Clean-Slate native fitness (OWNER aligned)",DefaultValue=true)]
    public bool EnableCleanSlateFitness {get;set;}=true;

    // In-memory run window tracking (ZERO LocalStorage) so GetFitness evaluates HARD21
    // over the full backtest/runtime interval, including any dead 0-trade weeks (R1-M1).
    private long? _cleanSlateFitnessWindowStartUtcMs;
    private long? _cleanSlateFitnessWindowEndUtcMs;

    private void RecordCleanSlateFitnessClock(long utcMs)
    {
        if(!CleanSlateFitnessEvaluator.IsValidUtcTimestampMs(utcMs))
            return;
        if(!_cleanSlateFitnessWindowStartUtcMs.HasValue||utcMs<_cleanSlateFitnessWindowStartUtcMs.Value)
            _cleanSlateFitnessWindowStartUtcMs=utcMs;
        if(!_cleanSlateFitnessWindowEndUtcMs.HasValue||utcMs>_cleanSlateFitnessWindowEndUtcMs.Value)
            _cleanSlateFitnessWindowEndUtcMs=utcMs;
    }

    protected override double GetFitness(GetFitnessArgs args)
    {
        if(EnableCommonBookFitness)
        {
            var receipt=ComputeCommonBookFitness();
            Print("MXM_COMMON_BOOK_FITNESS_V1 "+JsonSerializer.Serialize(receipt));
            if(receipt.ResearchDiagnostics is {} diagnostics)
                Print("MXM_COMMON_BOOK_RESEARCH_DIAGNOSTICS_V1 "+JsonSerializer.Serialize(diagnostics));
            return receipt.Score;
        }

        if(EnableCleanSlateFitness)
        {
            var csReceipt=ComputeCleanSlateFitness(args);
            Print("MXM_CLEAN_SLATE_FITNESS_V1 "+JsonSerializer.Serialize(csReceipt));
            return csReceipt.Score;
        }

        var rejected=NativeCommonBookFitness.Reject("CUSTOM_FITNESS_NOT_ENABLED");
        Print("MXM_COMMON_BOOK_FITNESS_V1 "+JsonSerializer.Serialize(rejected));
        return rejected.Score;
    }

    CleanSlateFitnessReceipt ComputeCleanSlateFitness(
        GetFitnessArgs? args,
        long? evaluationStartUtcMs=null,
        long? evaluationEndUtcMs=null,
        IReadOnlyList<CleanSlateEligibleWeek>? systemWeeks=null)
    {
        if(args is null)
            return CleanSlateFitnessEvaluator.RejectNullArgs();

        if(Server is not null)
            RecordCleanSlateFitnessClock(Stamp(Server.TimeInUtc));

        var openPositionIds=new HashSet<string>(StringComparer.Ordinal);
        if(args.Positions is not null)
        {
            foreach(var p in args.Positions)
            {
                if(p is null)continue;
                openPositionIds.Add(p.Id.ToString(CultureInfo.InvariantCulture));
            }
        }

        long? historyMinUtcMs=null;
        long? historyMaxUtcMs=null;
        var rawTrades=new List<CleanSlateRawBrokerTrade>();
        if(args.History is not null)
        {
            foreach(var t in args.History)
            {
                if(t is null)continue;
                var entryTs=Stamp(t.EntryTime);
                var closeTs=Stamp(t.ClosingTime);
                if(CleanSlateFitnessEvaluator.IsValidUtcTimestampMs(entryTs))
                    historyMinUtcMs=historyMinUtcMs.HasValue?Math.Min(historyMinUtcMs.Value,entryTs):entryTs;
                if(CleanSlateFitnessEvaluator.IsValidUtcTimestampMs(closeTs))
                {
                    historyMinUtcMs=historyMinUtcMs.HasValue?Math.Min(historyMinUtcMs.Value,closeTs):closeTs;
                    historyMaxUtcMs=historyMaxUtcMs.HasValue?Math.Max(historyMaxUtcMs.Value,closeTs):closeTs;
                }

                var posId=t.PositionId>0?t.PositionId.ToString(CultureInfo.InvariantCulture):string.Empty;
                var funded=double.IsFinite(t.VolumeInUnits)&&t.VolumeInUnits>0d;
                var isStillOpen=!string.IsNullOrEmpty(posId)&&openPositionIds.Contains(posId);
                rawTrades.Add(new CleanSlateRawBrokerTrade(
                    CloseTimeUtcMs:closeTs,
                    NetProfit:t.NetProfit,
                    Symbol:t.SymbolName??string.Empty,
                    PositionId:posId,
                    IsCompleteRoundTrip:!isStillOpen,
                    IsLegitimatelyFunded:funded,
                    IsPartialReduction:isStillOpen,
                    IsSignalOnly:false));
            }
        }

        // Resolve full evaluation window: explicit override > observed in-memory OnStart/OnBar/GetFitness
        // clocks (widened if History spans earlier/later), so dead 0-trade weeks are never ignored (R1-M1).
        long? effectiveStart=evaluationStartUtcMs??_cleanSlateFitnessWindowStartUtcMs;
        if(historyMinUtcMs.HasValue)
            effectiveStart=effectiveStart.HasValue?Math.Min(effectiveStart.Value,historyMinUtcMs.Value):historyMinUtcMs.Value;

        long? effectiveEnd=evaluationEndUtcMs??(_cleanSlateFitnessWindowEndUtcMs.HasValue?_cleanSlateFitnessWindowEndUtcMs.Value+1L:null);
        if(historyMaxUtcMs.HasValue)
        {
            var histEnd=historyMaxUtcMs.Value+1L;
            effectiveEnd=effectiveEnd.HasValue?Math.Max(effectiveEnd.Value,histEnd):histEnd;
        }

        var fallbackBalance=Account is not null?Account.Balance:0d;
        return CleanSlateFitnessEvaluator.EvaluateFromRawDoubles(
            netProfit:args.NetProfit,
            terminalEquity:args.Equity,
            fallbackAccountBalance:fallbackBalance,
            maxEquityDrawdownPct:args.MaxEquityDrawdownPercentages,
            maxBalanceDrawdownPct:args.MaxBalanceDrawdownPercentages,
            totalTrades:args.TotalTrades,
            winningTrades:args.WinningTrades,
            losingTrades:args.LosingTrades,
            profitFactor:args.ProfitFactor,
            rawClosedTrades:rawTrades,
            systemWeeks:systemWeeks,
            openPositionIds:openPositionIds,
            evaluationStartUtcMs:effectiveStart,
            evaluationEndUtcMs:effectiveEnd);
    }

    NativeCommonBookFitnessReceipt ComputeCommonBookFitness()
    {
        if(!EnableCommonBookFitness)return NativeCommonBookFitness.Reject("CUSTOM_FITNESS_NOT_ENABLED");
        // No NetProfit, TotalTrades or native drawdown from GetFitnessArgs:
        // this observation-only cBot's single shared modeled ledger is separate.
        if(!DateTimeOffset.TryParseExact(CommonBookFitnessFromUtc,"yyyy-MM-dd'T'HH:mm:ss'Z'",
                CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var from)||
            !DateTimeOffset.TryParseExact(CommonBookFitnessToUtc,"yyyy-MM-dd'T'HH:mm:ss'Z'",
                CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out var to))
            return NativeCommonBookFitness.Reject("EXPLICIT_RESEARCH_INTERVAL_REQUIRED");
        if(_eurPolicy is not null&&_unifiedPolicy is not null)
            return NativeCommonBookFitness.Reject("AMBIGUOUS_COMMON_BOOK");
        var adapter=_eurPolicy??_unifiedPolicy;
        if(adapter is null)return NativeCommonBookFitness.Reject("SUPPORTED_COMMON_BOOK_NOT_RUNNING");
        var universe=ReadOnlyResearchUniverse.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        return adapter.CommonBookFitness(new(from.ToUnixTimeMilliseconds(),to.ToUnixTimeMilliseconds(),universe,
            DecisionOffsetMs:_eurPolicy is not null?EurNativeOffset:0));
    }
}
