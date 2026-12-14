using System.Security.Cryptography;
using System.Text.Json;
namespace Mxm.Core;

public static class NativeDirectionalEligibility
{
    // Quote construction is direction-neutral. Admission is checked for each action.
    public static bool Allows(int tradingMode,bool? enabled,bool shortAllowed,int side)
        =>enabled==true&&tradingMode==0&&(side==1||side==-1&&shortAllowed);

    // Open API wire numbers: 1 permits closing existing positions; 3
    // disallows trading despite its misleading CLOSE_ONLY_MODE identifier.
    // These are NOT cAlgo SymbolTradingMode numeric values.
    // A close addresses an existing held identity and cannot reverse it.
    public static bool AllowsHeldClose(int tradingMode,bool? enabled,int heldSide)
        =>(heldSide is 1 or -1)&&(tradingMode==1||tradingMode==0&&enabled==true);

    // Distinguish provider-accepted pending orders from local model intents.
    // This is a permission classification, not a fill or a cancellation fact.
    // Symbolic Algo names only. Unknown names do not acquire any authority.
    public static int FromAlgoTradingMode(string mode)=>mode switch
    {
        "FullAccess"=>0,"CloseOnly"=>1,"DisabledWithPendingOrderExecution"=>2,"FullyDisabled"=>3,_=>-1
    };
    public static bool AllowsAcceptedPendingExecution(int tradingMode)
        =>tradingMode is 0 or 2;
    public static bool CancelsAcceptedPending(int tradingMode)=>tradingMode==3;
    public static bool AllowsReduction(int tradingMode,bool? enabled,int heldSide,
        decimal heldUnits,decimal closeUnits)
        =>AllowsHeldClose(tradingMode,enabled,heldSide)&&heldUnits>0m&&closeUnits>0m&&closeUnits<=heldUnits;
}

public sealed record NativeEconomicAction(string Symbol,long Origin,long DecisionAt,int Side,decimal Units,
    decimal Anchor,decimal Scale,decimal Stop,decimal Target,long? DiagnosticHorizonAt,int CostScenario,
    string ExecutionRecipe,string SourceIdentity)
{
    public const string Schema="NATIVE_EXECUTABLE_ACTION_1";
    public string GeometryRecipe {get;init;}="FIXED_RANGES";
    public string ComparableTargetKey=>NativeActionTargets.KeysFor(this).Target;
    public string Identity=>NativeActionTargets.KeysFor(this).Identity;
}

public sealed record NativeEconomicActionOutcome(NativeEconomicAction Action,long OpenedAt,long CloseRequestedAt,
    long ClosedAt,long AvailableAt,decimal Entry,decimal Exit,decimal Gross,decimal Spread,decimal Slippage,
    decimal Conversion,decimal Commission,decimal? SignedFunding,decimal? Net,decimal MarginEurHours,
    string ExitReason,bool ProtectionPathComplete,bool FundingComplete)
{
    public string TargetKey=>Action.ComparableTargetKey;
    public string Identity=>Action.Identity;
    public decimal HeldHours=>(ClosedAt-OpenedAt)/3600000m;
    public bool MatureAt(long at)=>AvailableAt<at&&ClosedAt<at&&Net.HasValue&&ProtectionPathComplete&&FundingComplete;
}

// One economic identity and accounting kernel. No OHLC touch is a modeled fill.
// A diagnostic horizon is optional and belongs to a registered action recipe.
public static class NativeActionTargets
{
    internal sealed record ActionKeys(string Identity,string Target);
    // Reference-keyed cache is optional within-run acceleration. A record clone
    // has a new reference; no identity from its predecessor can leak into it.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NativeEconomicAction,ActionKeys> keys=new();
    internal static ActionKeys KeysFor(NativeEconomicAction a)=>keys.GetValue(a,action=>
        new(Hash(new {NativeEconomicAction.Schema,action.Symbol,action.Origin,action.DecisionAt,action.Side,action.Units,action.Anchor,action.Scale,
                action.Stop,action.Target,action.DiagnosticHorizonAt,action.CostScenario,action.ExecutionRecipe,action.GeometryRecipe,action.SourceIdentity}),
            Hash(new {NativeEconomicAction.Schema,action.Symbol,action.Side,action.Units,action.GeometryRecipe,
                RiskRanges=action.GeometryRecipe=="FIXED_RANGES"?(decimal?)(action.Side*(action.Anchor-action.Stop)/action.Scale):null,
                TargetRanges=action.GeometryRecipe=="FIXED_RANGES"?(decimal?)(action.Side*(action.Target-action.Anchor)/action.Scale):null,
                HorizonMs=action.DiagnosticHorizonAt-action.DecisionAt,action.CostScenario,action.ExecutionRecipe})));
    public static string Hash(object value)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value))).ToLowerInvariant();
    public static bool Valid(NativeEconomicAction a)=>!string.IsNullOrWhiteSpace(a.Symbol)&&a.Origin>0&&
        a.DecisionAt>a.Origin&&(a.Side is 1 or -1)&&a.Units>0m&&a.Anchor>0m&&a.Scale>0m&&
        a.Stop>0m&&a.Target>0m&&a.Side*(a.Anchor-a.Stop)>0m&&a.Side*(a.Target-a.Anchor)>0m&&
        (a.DiagnosticHorizonAt is null||a.DiagnosticHorizonAt>a.DecisionAt)&&a.CostScenario>=0&&
        !string.IsNullOrWhiteSpace(a.GeometryRecipe)&&!string.IsNullOrWhiteSpace(a.ExecutionRecipe)&&!string.IsNullOrWhiteSpace(a.SourceIdentity);

    // An untransmitted model close can be superseded by an observed native stop.
    // The ledger retains authority to reject real/transmitted request ambiguity.
    public static string ModelCloseRequestReason(string reason,bool nativeStopEventsEnabled)
    {
        if(string.IsNullOrWhiteSpace(reason))throw new ArgumentException("ACTION_CLOSE_INTENT_REASON");
        return nativeStopEventsEnabled&&!reason.StartsWith("MODEL_UNTRANSMITTED_",StringComparison.Ordinal)
            ?"MODEL_UNTRANSMITTED_"+reason:reason;
    }

    public static string? CloseReason(int side,decimal executableSide,decimal stop,decimal target,
        bool endpointOnly,long at,long? diagnosticHorizonAt)
    {
        if(side is not (1 or -1)||executableSide<=0m)throw new ArgumentException("ACTION_EXIT_SIDE");
        if(!endpointOnly&&NativeExecutableEconomics.TradeStopReached(side,executableSide,stop))return "OBSERVED_QUOTE_ADVERSE";
        if(!endpointOnly&&side*(executableSide-target)>=0m)return "OBSERVED_QUOTE_FAVORABLE";
        return diagnosticHorizonAt is long h&&at>=h?"REGISTERED_DIAGNOSTIC_HORIZON":null;
    }

    public static NativeEconomicActionOutcome Settle(NativeEconomicAction action,LedgerQuote entry,LedgerQuote exit,
        decimal plannedEntrySlippage,decimal exitSlippage,long closeRequestedAt,string exitReason,
        decimal? signedFunding,long fundingAvailableAt,bool protectionPathComplete,decimal marginEurHours)
    {
        if(!Valid(action)||entry.Symbol!=action.Symbol||exit.Symbol!=action.Symbol||
            entry.At<=action.DecisionAt||closeRequestedAt<entry.At||exit.At<=closeRequestedAt||
            plannedEntrySlippage<0m||exitSlippage<0m||marginEurHours<0m||string.IsNullOrWhiteSpace(exitReason)||
            entry.Bid<=0m||entry.Ask<entry.Bid||exit.Bid<=0m||exit.Ask<exit.Bid||
            signedFunding.HasValue&&fundingAvailableAt<exit.At)
            throw new ArgumentException("ACTION_SETTLEMENT_IDENTITY_OR_CHRONOLOGY");
        decimal ep=NativeExecutableEconomics.EntryPrice(entry,action.Side,plannedEntrySlippage);
        decimal xp=NativeExecutableEconomics.ExitPrice(action.Side>0?exit.Bid:exit.Ask,action.Side,exitSlippage);
        var money=NativeExecutableEconomics.ClosedPriceMoney(entry,exit,action.Side,action.Units,ep,xp,
            plannedEntrySlippage,exitSlippage);
        decimal fees=NativeFundedLedger.Fee(entry,action.Units,action.Side)+NativeFundedLedger.Fee(exit,action.Units,-action.Side);
        decimal known=NativeExecutableEconomics.EstimateNet(entry,exit,action.Side,action.Units,ep,
            action.Side>0?exit.Bid:exit.Ask,exitSlippage);
        if(Math.Abs(known-(money.Gross-money.Spread-money.Slippage-money.Conversion-fees))>1e-18m)
            throw new InvalidOperationException("ACTION_COMMON_MONETARY_IDENTITY");
        return new(action,entry.At,closeRequestedAt,exit.At,Math.Max(exit.At,fundingAvailableAt),ep,xp,
            money.Gross,money.Spread,money.Slippage,money.Conversion,fees,signedFunding,
            signedFunding is decimal funding?known+funding:null,marginEurHours,exitReason,protectionPathComplete,signedFunding.HasValue);
    }
}

public sealed record NativeWeightedActionOutcome(NativeEconomicActionOutcome Outcome,decimal Weight);
public sealed record NativeEconomicActionForecast(string TargetKey,long DecisionAt,int Rows,int Days,long LatestAvailableAt,
    decimal Gross,decimal Spread,decimal Slippage,decimal Conversion,decimal Commission,decimal Funding,decimal Net,
    decimal MeanUncertainty,decimal PositiveProbability,decimal MeanGain,decimal MeanLoss,decimal Q10,decimal Q50,
    decimal Q90,decimal ObservedWorstLoss,decimal MeanHeldHours,decimal MeanMarginEurHours,decimal EffectiveRows,decimal EffectiveDays)
{
    public decimal Lower=>Net-MeanUncertainty;
    public NativeDependenceSensitivityResult? Dependence {get;init;}
}

// Rebuildable from the original causal prefix; no prior RAM or checkpoint required.
// Weights describe the chosen information representation, not realized P/L selection.
public static class NativeEconomicActionLearning
{
    public static NativeEconomicActionForecast? Estimate(IEnumerable<NativeWeightedActionOutcome> source,
        string targetKey,long decisionAt,int minimumRows=24,int minimumDays=5)
    {
        if(minimumRows<1||minimumDays<2)throw new ArgumentException("ACTION_SUPPORT_REQUIREMENT");
        var rows=source.Where(x=>x.Outcome.TargetKey==targetKey&&x.Outcome.MatureAt(decisionAt))
            .OrderBy(x=>x.Outcome.Action.DecisionAt).ThenBy(x=>x.Outcome.Identity,StringComparer.Ordinal).ToArray();
        if(rows.Any(x=>x.Weight<=0m)||rows.Select(x=>x.Outcome.Identity).Distinct().Count()!=rows.Length)
            throw new ArgumentException("ACTION_DUPLICATE_OR_INVALID_WEIGHT");
        var days=rows.GroupBy(x=>x.Outcome.AvailableAt/86400000L).ToArray();
        if(rows.Length<minimumRows||days.Length<minimumDays)return null;
        decimal mass=rows.Sum(x=>x.Weight);
        decimal Mean(Func<NativeEconomicActionOutcome,decimal> f)=>rows.Sum(x=>x.Weight*f(x.Outcome))/mass;
        decimal Quantile(decimal p)
        {
            decimal sum=0m;
            foreach(var x in rows.OrderBy(x=>x.Outcome.Net)){sum+=x.Weight;if(sum>=mass*p)return x.Outcome.Net!.Value;}
            return rows[^1].Outcome.Net!.Value;
        }
        decimal mean=Mean(x=>x.Net!.Value);
        var clusters=days.Select(g=>new {Weight=g.Sum(x=>x.Weight)/mass,
            Mean=g.Sum(x=>x.Weight*x.Outcome.Net!.Value)/g.Sum(x=>x.Weight)}).ToArray();
        decimal squares=clusters.Sum(x=>x.Weight*x.Weight);
        decimal variance=squares>=1m?0m:clusters.Sum(x=>x.Weight*(x.Mean-mean)*(x.Mean-mean))/(1m-squares);
        decimal uncertainty=(decimal)Math.Sqrt((double)(variance*squares));
        return new(targetKey,decisionAt,rows.Length,days.Length,rows.Max(x=>x.Outcome.AvailableAt),
            Mean(x=>x.Gross),Mean(x=>x.Spread),Mean(x=>x.Slippage),Mean(x=>x.Conversion),
            Mean(x=>x.Commission),Mean(x=>x.SignedFunding!.Value),mean,uncertainty,
            Mean(x=>x.Net>0m?1m:0m),Mean(x=>Math.Max(0m,x.Net!.Value)),
            Mean(x=>Math.Max(0m,-x.Net!.Value)),Quantile(.1m),Quantile(.5m),Quantile(.9m),
            rows.Max(x=>Math.Max(0m,-x.Outcome.Net!.Value)),Mean(x=>x.HeldHours),Mean(x=>x.MarginEurHours),
            mass*mass/rows.Sum(x=>x.Weight*x.Weight),1m/squares)
        {Dependence=NativeDependenceSensitivity.Assess(rows.Select(x=>new NativeDependenceObservation(
            x.Outcome.Action.Origin,x.Outcome.AvailableAt,x.Weight,x.Outcome.Net!.Value,x.Outcome.Action.Symbol)),decisionAt)};
    }
}


public enum NativeEconomicActionInformation { Prior, Local, Relational }
public static class NativeEconomicActionInformationWeights
{
    public static int[] Columns(NativeEconomicActionInformation information)=>information switch
    {
        NativeEconomicActionInformation.Prior=>Array.Empty<int>(),
        NativeEconomicActionInformation.Local=>new[]{0,1,2,3,4},
        NativeEconomicActionInformation.Relational=>new[]{0,5,6,7,8},
        _=>throw new ArgumentOutOfRangeException(nameof(information))
    };
    public static bool Supports(decimal?[]? state,NativeEconomicActionInformation information)
    {
        int[] columns=Columns(information);
        return columns.Length==0||state is not null&&columns.All(c=>c<state.Length&&state[c].HasValue);
    }
    public static decimal? Affinity(decimal?[]? past,decimal?[]? current,NativeEconomicActionInformation information)
    {
        int[] columns=Columns(information);
        if(columns.Length==0)return 1m;
        if(past is null||current is null||!Supports(past,information)||!Supports(current,information))return null;
        decimal distance=columns.Sum(c=>(decimal)Math.Abs(Math.Atan((double)past[c]!.Value)-Math.Atan((double)current[c]!.Value)));
        return 1m/(1m+(columns.Length==0?0m:distance/columns.Length));
    }
}
