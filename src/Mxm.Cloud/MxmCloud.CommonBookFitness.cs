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

    CleanSlateFitnessReceipt ComputeCleanSlateFitness(GetFitnessArgs? args)
    {
        if(args is null)
            return CleanSlateFitnessEvaluator.RejectNullArgs();

        var rawTrades=new List<(long CloseTimeUtcMs,double NetProfit)>();
        if(args.History is not null)
        {
            foreach(var t in args.History)
            {
                if(t is null)continue;
                rawTrades.Add((Stamp(t.ClosingTime),t.NetProfit));
            }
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
            rawClosedTrades:rawTrades);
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
