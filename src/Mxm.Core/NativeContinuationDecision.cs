namespace Mxm.Core;
// XIX-A continuation decision (research engine authority only, no execution).
// The entry admission uses a one-sided 95% LOWER bound (mean - 1.645*SE_HAC).
// Re-applying that same lower-bound barrier to an OPEN position every hour
// inverts the burden of proof: a position is closed when a gain is no longer
// proven, not when a loss is expected. The decision-symmetric rule closes an
// open position on economic continuation when the UPPER bound
// (mean + 1.645*SE_HAC, same constant, same estimator) is below zero, i.e. a
// negative expectation is itself proven at the same confidence.
// Audit MAI-3 corrections (B1/B2):
// - an undefined, non-finite or out-of-range standard error/operand NEVER
//   authorises holding: the symmetric policy falls back to the legacy rule;
// - when every scenario is negative (P(positive)=0) with a negative mean, or the
//   sample contains an insolvent tail with a negative mean, the position is
//   CLOSED even if dispersion lifts the upper bound above zero;
// - no unbounded sentinel (decimal.MaxValue) is ever returned as a summable
//   comparison value.
// Protective gates (DD<30%, Held+Pending, observed stop, fill revalidation,
// source authority) are NOT decided here and keep absolute priority.
public static class NativeContinuationDecision
{
    public const string LegacyLowerBoundPolicy="LEGACY_ENTRY_LOWER_BOUND_REAPPLIED_HOURLY";
    public const string SymmetricPolicy="DECISION_SYMMETRIC_UPPER_BOUND_CONTINUATION_V2";
    public const string RuleLegacy="LEGACY_LOWER_BOUND";
    public const string RuleSymmetricUpper="SYMMETRIC_UPPER_BOUND";
    public const string RuleUndefinedFallback="SYMMETRIC_UNDEFINED_SE_LEGACY_FALLBACK";
    public const string RuleAllNegative="SYMMETRIC_ALL_SCENARIOS_NEGATIVE_CLOSE";
    public const string RuleInsolventTail="SYMMETRIC_INSOLVENT_TAIL_NEGATIVE_MEAN_CLOSE";
    public const string RuleTailRiskDdBudget="SYMMETRIC_NEGATIVE_MEAN_TAIL_CVAR10_BREACHES_REMAINING_DD_BUDGET_CLOSE";
    public const string RuleMissingTailOperandsFallback="SYMMETRIC_NEGATIVE_MEAN_MISSING_TAIL_OPERANDS_LEGACY_FALLBACK";
    public const string RuleNegativeMeanMaterialTail="SYMMETRIC_NEGATIVE_MEAN_MATERIAL_TAIL_CVAR10_CLOSE";
    // Materiality of a continuation tail loss, as a fraction of the equity peak:
    // 10%, one third of the HARD 30% drawdown limit.
    public const decimal MaterialTailFractionOfPeak=0.10m;
    // Finite monetary range for every operand that may be summed or divided
    // (EUR). The book capital is 300 EUR; anything beyond 1e9 EUR is not a
    // meaningful continuation estimate and is treated as undefined.
    public const decimal MonetaryOperandBound=1_000_000_000m;
    static bool InRange(decimal x)=>x>=-MonetaryOperandBound&&x<=MonetaryOperandBound;
    // Same 1.645 constant and HAC width as the lower bound. Null when the
    // standard error is undefined (fewer than two day groups or the
    // decimal.MinValue sentinel) or any operand is outside the finite range.
    internal static decimal? UpperMeanEur(NativeEconomicUtility u)
    {
        if(u.Days<2||u.LowerMeanEur==decimal.MinValue||!InRange(u.MeanEur)||!InRange(u.LowerMeanEur))return null;
        decimal upper=u.MeanEur+(u.MeanEur-u.LowerMeanEur); // |upper| <= 3e9, cannot overflow
        return InRange(upper)?upper:null;
    }
    // MAI-4 B2: the P(+)=0 and insolvent-tail closes were knife edges (one
    // +0.01 EUR scenario, or -299.99 instead of -300, re-opened HOLD). Continuous
    // guard: in symmetric mode a NEGATIVE mean also closes when the weighted
    // expected shortfall of the worst 10% probability mass (CVaR/ES 10%) of the
    // continuation scenarios would consume the remaining drawdown budget to the
    // HARD 30% limit: remainingDdBudgetEur = max(0, equity - 0.70*peak).
    // Missing or undefined tail operands never authorise holding: legacy fallback.
    internal static decimal? TailCvar10Eur(decimal[]? nets,decimal[]? weights)
    {
        if(nets is null||weights is null||nets.Length==0||nets.Length!=weights.Length)return null;
        try
        {
            decimal mass=0m;
            for(int i=0;i<nets.Length;i++)
            {
                if(weights[i]<=0m||!InRange(nets[i])||weights[i]>MonetaryOperandBound)return null;
                mass+=weights[i];
            }
            if(mass<=0m)return null;
            decimal target=mass*0.10m,taken=0m,sum=0m;
            foreach(int i in Enumerable.Range(0,nets.Length).OrderBy(i=>nets[i]))
            {
                decimal take=Math.Min(weights[i],target-taken);
                if(take<=0m)break;
                sum+=nets[i]*take;taken+=take;
                if(taken>=target)break;
            }
            return taken>0m?sum/taken:null;
        }
        catch(OverflowException){return null;}
    }
    // Budget operands: null equity/peak => conservative fallback budget 0.
    internal static decimal RemainingDdBudgetEur(decimal? equity,decimal? peak)
    {
        if(equity is not decimal e||peak is not decimal pk||pk<=0m||!InRange(e)||!InRange(pk))return 0m;
        try{return Math.Max(0m,e-Mxm.Core.CleanSlate.NativeContinuousRiskAllocator.HardDrawdownFloorEur(pk));}
        catch(OverflowException){return 0m;}
    }
    // MAI-4 B2: the 30% remaining-DD budget alone (~90 EUR on a 300 EUR book) does
    // not catch the reproduced engine bypass (mean -13.67, CVaR10 -54.55). A
    // negative-mean continuation whose worst-decile expected shortfall loses at
    // least 10% of the peak is therefore also closed. Unknown peak => 0 (any
    // non-positive tail closes: conservative).
    internal static decimal MaterialTailLossEur(decimal? peak)=>
        peak is decimal pk&&pk>0m&&InRange(pk)?MaterialTailFractionOfPeak*pk:0m;
    internal static string Rule(NativeEconomicUtility u,bool decisionSymmetric,decimal? tailCvar10Eur=null,
        decimal? remainingDdBudgetEur=null,bool tailOperandsSupplied=false,decimal? materialTailLossEur=null)
    {
        if(!decisionSymmetric)return RuleLegacy;
        string rule=BaseRule(u,true);
        if(!tailOperandsSupplied||u.MeanEur>=0m||rule!=RuleSymmetricUpper)return rule;
        if(tailCvar10Eur is not decimal tail||!InRange(tail))return RuleMissingTailOperandsFallback;
        decimal budget=remainingDdBudgetEur is decimal b&&b>=0m&&InRange(b)?b:0m;
        if(tail<=-budget)return RuleTailRiskDdBudget;
        decimal material=materialTailLossEur is decimal m&&m>=0m&&InRange(m)?m:0m;
        return tail<=-material?RuleNegativeMeanMaterialTail:rule;
    }
    static string BaseRule(NativeEconomicUtility u,bool decisionSymmetric)
    {
        if(!decisionSymmetric)return RuleLegacy;
        if(UpperMeanEur(u) is null)return RuleUndefinedFallback;
        if(u.PositiveProbability<=0m&&u.MeanEur<0m)return RuleAllNegative;
        if(double.IsNegativeInfinity(u.ExpectedLog)&&u.MeanEur<0m)return RuleInsolventTail;
        return RuleSymmetricUpper;
    }
    internal static bool EconomicCloseRequired(NativeEconomicUtility u,bool decisionSymmetric,decimal? tailCvar10Eur=null,
        decimal? remainingDdBudgetEur=null,bool tailOperandsSupplied=false,decimal? materialTailLossEur=null)=>Rule(u,decisionSymmetric,tailCvar10Eur,remainingDdBudgetEur,tailOperandsSupplied,materialTailLossEur) switch
    {
        RuleSymmetricUpper=>UpperMeanEur(u)!.Value<0m,
        RuleAllNegative or RuleInsolventTail or RuleTailRiskDdBudget or RuleNegativeMeanMaterialTail=>true,
        RuleMissingTailOperandsFallback=>u.LowerMeanEur<=0m,
        _=>u.LowerMeanEur<=0m, // legacy and undefined-SE fallback
    };
    // Value compared against a releasing alternative. Symmetric: a release must
    // strictly dominate the hold UPPER bound (conservative alternative vs
    // optimistic hold). Always finite and clamped in the symmetric policy, so
    // adding an alternative value can never overflow. Legacy is unchanged.
    internal static decimal HoldComparisonValueEur(NativeEconomicUtility u,bool decisionSymmetric,decimal? tailCvar10Eur=null,
        decimal? remainingDdBudgetEur=null,bool tailOperandsSupplied=false,decimal? materialTailLossEur=null)
    {
        if(!decisionSymmetric)return u.LowerMeanEur;
        decimal value=Rule(u,true,tailCvar10Eur,remainingDdBudgetEur,tailOperandsSupplied,materialTailLossEur)==RuleSymmetricUpper?UpperMeanEur(u)!.Value:u.LowerMeanEur;
        return Math.Clamp(value,-MonetaryOperandBound,MonetaryOperandBound);
    }
}
