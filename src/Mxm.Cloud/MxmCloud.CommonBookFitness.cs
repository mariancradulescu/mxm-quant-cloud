using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using cAlgo.API;
using Mxm.Core;

namespace cAlgo.Robots;

public partial class MxmCloud
{
    [Parameter("Common-book custom fitness (research only)",DefaultValue=false)]
    public bool EnableCommonBookFitness {get;set;}
    [Parameter("Common-book fitness from UTC",DefaultValue="")]
    public string CommonBookFitnessFromUtc {get;set;}="";
    [Parameter("Common-book fitness to UTC exclusive",DefaultValue="")]
    public string CommonBookFitnessToUtc {get;set;}="";
    protected override double GetFitness(GetFitnessArgs args)
    {
        var receipt=ComputeCommonBookFitness();
        Print("MXM_COMMON_BOOK_FITNESS_V1 "+JsonSerializer.Serialize(receipt));
        if(receipt.ResearchDiagnostics is {} diagnostics)
            Print("MXM_COMMON_BOOK_RESEARCH_DIAGNOSTICS_V1 "+JsonSerializer.Serialize(diagnostics));
        return receipt.Score;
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
